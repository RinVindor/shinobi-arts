using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Village Hall: every village and clan gets a vanilla player group, so its members have a chat tab of
    /// their own. The mod owns the membership: it adds and removes players to match the village or clan through the
    /// game's own /group addplayer and removeplayer commands (they update the player's client), run with admin rights
    /// on behalf of an online player. Membership changes made with /group by hand are undone on the next sync.
    /// </summary>
    public partial class VillageSystem
    {
        static readonly Regex NotGroupChar = new Regex("[^a-zA-Z0-9_]+");
        bool chatGroupsBroken;

        string GroupNameFor(string name, string suffix)
        {
            string n = NotGroupChar.Replace(name ?? "", "_").Trim('_');
            if (n.Length == 0) n = "Group";
            if (n.Length > 24) n = n.Substring(0, 24);
            return n + suffix;
        }

        /// <summary>Finds this village's or clan's group, creating or renaming it as needed. Returns null when groups can't be used.</summary>
        PlayerGroup EnsureGroup(ref int groupUid, string wantName, string ownerUid)
        {
            var groups = sapi.Groups;
            if (groups?.PlayerGroupsById == null) return null;
            if (groupUid != 0 && groups.PlayerGroupsById.TryGetValue(groupUid, out var g))
            {
                if (g.Name != wantName && groups.GetPlayerGroupByName(wantName) == null) { g.Name = wantName; MarkGroupsDirty(); }
                return g;
            }
            string name = wantName;
            for (int i = 2; groups.GetPlayerGroupByName(name) != null && i < 50; i++) name = wantName + i;
            g = new PlayerGroup { Name = name, OwnerUID = ownerUid, CreatedDate = DateTime.Now.ToString(), JoinPolicy = "inviteonly" };
            groups.AddPlayerGroup(g);
            g.Md5Identifier = GameMath.Md5Hash(g.Uid + (ownerUid ?? ""));
            groupUid = g.Uid;
            MarkGroupsDirty();
            sapi.Logger.Notification("[shinobiarts] Created chat group {0} (#{1}).", g.Name, g.Uid);
            return g;
        }

        void MarkGroupsDirty()
        {
            try
            {
                var f = sapi.Groups.GetType().GetField("playerGroupsDirty", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                f?.SetValue(sapi.Groups, true);
            }
            catch { }
        }

        void RemoveGroup(int groupUid)
        {
            if (groupUid == 0 || sapi.Groups?.PlayerGroupsById == null) return;
            if (sapi.Groups.PlayerGroupsById.TryGetValue(groupUid, out var g))
            {
                // Take everyone out first so open chat tabs close.
                foreach (var pd in sapi.PlayerData.PlayerDataByUid.Values.Where(pd => pd.PlayerGroupMemberships.ContainsKey(groupUid)).ToList())
                    RunGroupCommand($"/group removeplayer {g.Name} {pd.LastKnownPlayername}");
                sapi.Groups.RemovePlayerGroup(g);
                MarkGroupsDirty();
            }
        }

        bool RunGroupCommand(string cmd)
        {
            var runner = sapi.World.AllOnlinePlayers.FirstOrDefault() as IServerPlayer;
            if (runner == null) return false;
            bool ok = false;
            try
            {
                sapi.ChatCommands.ExecuteUnparsed(cmd, new TextCommandCallingArgs
                {
                    Caller = CallerCompat.ForPlayer(runner, GlobalConstants.ServerInfoChatGroup, new[] { "*" })
                }, r => ok = r.Status == EnumCommandStatus.Success && r.StatusMessage?.StartsWith("Error") != true);
            }
            catch (Exception e)
            {
                if (!chatGroupsBroken) sapi.Logger.Warning("[shinobiarts] Chat group command {0} failed, turning chat groups off for this session: {1}", cmd, e.Message);
                chatGroupsBroken = true;
            }
            return ok;
        }

        void SyncGroupMembers(PlayerGroup g, ICollection<string> want)
        {
            var have = sapi.PlayerData.PlayerDataByUid.Values
                .Where(pd => pd.PlayerGroupMemberships.TryGetValue(g.Uid, out var m) && m.Level != EnumPlayerGroupMemberShip.None)
                .ToDictionary(pd => pd.PlayerUID, pd => pd.LastKnownPlayername);
            foreach (var uid in want)
            {
                if (have.ContainsKey(uid)) continue;
                var pd = sapi.PlayerData.GetPlayerDataByUid(uid);
                if (pd?.LastKnownPlayername == null) continue;
                RunGroupCommand($"/group addplayer {g.Name} {pd.LastKnownPlayername} {(uid == g.OwnerUID ? 3 : 1)}");
            }
            foreach (var kv in have)
                if (!want.Contains(kv.Key) && kv.Value != null) RunGroupCommand($"/group removeplayer {g.Name} {kv.Value}");
        }

        /// <summary>Brings the chat groups of a village and its clans in line with their members. Needs one player online.</summary>
        void SyncChatGroups(Village v)
        {
            if (chatGroupsBroken || v == null || !v.Approved || !sapi.World.AllOnlinePlayers.Any()) return;
            try
            {
                if (Config.VillageChatGroups)
                {
                    int id = v.ChatGroupUid;
                    var g = EnsureGroup(ref id, GroupNameFor(v.Name, ""), v.LeaderUid);
                    v.ChatGroupUid = id;
                    if (g != null) SyncGroupMembers(g, v.Members.Keys.ToList());
                }
                if (Config.ClanChatGroups)
                    foreach (var c in ClansOf(v))
                    {
                        int id = c.ChatGroupUid;
                        var g = EnsureGroup(ref id, GroupNameFor(c.Name, "_clan"), c.HeadUid);
                        c.ChatGroupUid = id;
                        if (g != null) SyncGroupMembers(g, c.Members.Keys.ToList());
                    }
            }
            catch (Exception e)
            {
                chatGroupsBroken = true;
                sapi.Logger.Warning("[shinobiarts] Chat group sync failed, turning chat groups off for this session: {0}", e);
            }
        }

        /// <summary>Removes groups whose village or clan is gone.</summary>
        void CleanupChatGroups()
        {
            if (chatGroupsBroken || sapi.Groups?.PlayerGroupsById == null) return;
            var keep = new HashSet<int>(data.Villages.Select(v => v.ChatGroupUid).Concat(data.Clans.Select(c => c.ChatGroupUid)).Where(id => id != 0));
            if (!sapi.World.AllOnlinePlayers.Any()) return;
            foreach (var id in data.ChatGroups.Where(id => !keep.Contains(id)).ToList())
            {
                RemoveGroup(id);
                data.ChatGroups.Remove(id);
            }
            data.ChatGroups.UnionWith(keep);
        }
    }
}
