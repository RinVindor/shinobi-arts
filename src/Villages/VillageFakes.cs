using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Admin test players for the Village Hall: /hvadmin fake ...
    /// Fake players are only names and uids in the village save data. They can be put in villages and clans,
    /// shown as online, and made to run /hv, /clan, /parcel, /team and /ally commands (to vote, accept, ask to join...).
    /// </summary>
    public partial class VillageSystem
    {
        readonly HashSet<string> fakeOnline = new();

        /// <summary>While /hvadmin fake as runs a command, Caller(args) returns this stand-in.</summary>
        IServerPlayer actAs;

        void RegisterFakeCommands(ICoreServerAPI api)
        {
            var p = api.ChatCommands.Parsers;
            api.ChatCommands.Get("hvadmin")
                .BeginSubCommand("fake")
                    .WithDescription("Test players for the Village Hall: fake team|add|remove|online|as|list|clear")
                    .BeginSubCommand("team").WithDescription("Put a test player on your own team, shown online; no village needed: fake team <name>").WithArgs(p.Word("name")).RequiresPlayer().HandleWith(OnFakeTeam).EndSubCommand()
                    .BeginSubCommand("add").WithDescription("Make a test player and add them to a village: fake add <name> <village>").WithArgs(p.Word("name"), p.All("village")).HandleWith(OnFakeAdd).EndSubCommand()
                    .BeginSubCommand("remove").WithDescription("Remove a test player from everything: fake remove <name>").WithArgs(p.Word("name")).HandleWith(OnFakeRemove).EndSubCommand()
                    .BeginSubCommand("online").WithDescription("Show a test player as online or offline: fake online <name> <on|off>").WithArgs(p.Word("name"), p.Word("on|off")).HandleWith(OnFakeOnline).EndSubCommand()
                    .BeginSubCommand("as").WithDescription("Run a /hv, /clan, /parcel, /team or /ally command as a test player: fake as <name> <command>").WithArgs(p.Word("name"), p.All("command")).HandleWith(OnFakeAs).EndSubCommand()
                    .BeginSubCommand("list").WithDescription("List test players.").HandleWith(OnFakeList).EndSubCommand()
                    .BeginSubCommand("clear").WithDescription("Remove every test player.").HandleWith(_ => { int n = data.FakePlayers.Count; foreach (var uid in data.FakePlayers.Keys.ToList()) RemoveFake(uid); return Ok($"Removed {n} test players."); }).EndSubCommand()
                .EndSubCommand();
        }

        /// <summary>Whether this is one of the admin's test players rather than a real one.</summary>
        internal bool IsTestPlayer(string uid) => data.FakePlayers.ContainsKey(uid);

        string FakeUid(string name) => data.FakePlayers.FirstOrDefault(kv => kv.Value.Equals(name, StringComparison.OrdinalIgnoreCase)).Key;

        TextCommandResult OnFakeAdd(TextCommandCallingArgs args)
        {
            string name = args[0] as string;
            var v = AdminVillage(args, 1, out var err);
            if (v == null) return err;
            string uid = FindOrMakeFake(name);
            if (uid == null) return Fail($"{name} is a real player. Pick another name.");
            if (GetVillageOf(uid) is Village other) return Fail($"{name} is already in {other.Name}.");
            v.Members[uid] = new VillageMember { Name = name, Rank = VillageRank.Member, JoinedUtcTicks = Now };
            data.LastSeen[uid] = Now;
            MarkDirty(v);
            return Ok($"Test player {name} joined {v.Name}. Put them in a clan with /hvadmin clanadd {name} <clan>, show them online with /hvadmin fake online {name} on, and act as them with /hvadmin fake as {name} <command>.");
        }

        /// <summary>The uid of the test player with this name, made when there is none yet; null when a real player has the name.</summary>
        string FindOrMakeFake(string name)
        {
            string uid = FakeUid(name);
            if (uid != null) return uid;
            if (sapi.PlayerData.GetPlayerDataByLastKnownName(name) != null) return null;
            uid = "fake-" + name.ToLowerInvariant();
            data.FakePlayers[uid] = name;
            return uid;
        }

        TextCommandResult OnFakeTeam(TextCommandCallingArgs args)
        {
            string name = args[0] as string;
            bool isNew = FakeUid(name) == null;
            string uid = FindOrMakeFake(name);
            if (uid == null) return Fail($"{name} is a real player. Pick another name.");
            BondResult joined = teams.AddTestPlayer(args.Caller.Player, uid, data.FakePlayers[uid]);
            if (!joined.Ok)
            {
                if (isNew) data.FakePlayers.Remove(uid);
                return Fail(joined.Message);
            }
            fakeOnline.Add(uid);
            data.LastSeen[uid] = Now;
            hallDirty = true;
            return Ok($"{joined.Message} They are only a name on your Team tab and in the team display, not a body in the world. Take them away with /hvadmin fake remove {name}.");
        }

        void RemoveFake(string uid)
        {
            if (GetClanOf(uid) is Clan c) DropFromClan(c, uid);
            if (GetVillageOf(uid) is Village v)
            {
                if (v.LeaderUid == uid && v.Members.Count > 1)
                {
                    var next = v.Members.Where(kv => kv.Key != uid).OrderByDescending(kv => kv.Value.Rank).First();
                    next.Value.Rank = VillageRank.Kage;
                    v.LeaderUid = next.Key;
                }
                if (v.Members.Count <= 1) DeleteVillage(v);
                else RemoveMember(v, uid);
            }
            foreach (var p in data.Parcels.Where(p => p.Guests != null && p.Guests.ContainsKey(uid)))
            {
                p.Guests.Remove(uid);
                p.GuestRanks?.Remove(uid);
            }
            teams.Forget(uid);
            fakeOnline.Remove(uid);
            data.FakePlayers.Remove(uid);
            data.LastSeen.Remove(uid);
            hallDirty = true;
        }

        TextCommandResult OnFakeRemove(TextCommandCallingArgs args)
        {
            string uid = FakeUid(args[0] as string);
            if (uid == null) return Fail($"No test player named {args[0]}.");
            RemoveFake(uid);
            return Ok($"Removed test player {args[0]}.");
        }

        TextCommandResult OnFakeOnline(TextCommandCallingArgs args)
        {
            string uid = FakeUid(args[0] as string);
            if (uid == null) return Fail($"No test player named {args[0]}.");
            bool on = (args[1] as string)?.ToLowerInvariant() == "on";
            if (on) fakeOnline.Add(uid);
            else fakeOnline.Remove(uid);
            data.LastSeen[uid] = Now;
            hallDirty = true;
            return Ok($"{data.FakePlayers[uid]} now shows as {(on ? "online" : "offline")}.");
        }

        TextCommandResult OnFakeList(TextCommandCallingArgs args)
        {
            if (data.FakePlayers.Count == 0) return Ok("No test players.");
            return Ok("Test players: " + string.Join(", ", data.FakePlayers.Select(kv =>
                kv.Value + (fakeOnline.Contains(kv.Key) ? " (online)" : "") + (GetVillageOf(kv.Key) is Village v ? $" in {v.Name}" : "") + (GetClanOf(kv.Key) is Clan c ? $", clan {c.Name}" : ""))));
        }

        TextCommandResult OnFakeAs(TextCommandCallingArgs args)
        {
            string uid = FakeUid(args[0] as string);
            if (uid == null) return Fail($"No test player named {args[0]}.");
            var real = args.Caller.Player as IServerPlayer;
            if (real == null) return Fail("Run this in game.");
            string cmd = (args[1] as string)?.Trim() ?? "";
            if (!cmd.StartsWith("/")) cmd = "/" + cmd;
            string word = cmd.Substring(1).Split(' ')[0].ToLowerInvariant();
            if (word != "hv" && word != "hiddenvillage" && word != "clan" && word != "hvclan" && word != "parcel" && word != "hvparcel" && !teams.Owns(word))
                return Fail("Only /hv, /clan, /parcel, /team and /ally commands can be run as a test player.");
            if (actAs != null) return Fail("Already acting as a test player.");

            TextCommandResult result = null;
            actAs = FakePlayerProxy.Create(real, uid, data.FakePlayers[uid]);
            try
            {
                sapi.ChatCommands.ExecuteUnparsed(cmd, new TextCommandCallingArgs
                {
                    Caller = CallerCompat.ForPlayer(real, GlobalConstants.CurrentChatGroup)
                }, r => result = r);
            }
            finally
            {
                actAs = null;
            }
            hallDirty = true;
            FlushClaims();
            string msg = result?.StatusMessage;
            if (string.IsNullOrEmpty(msg)) msg = result?.Status == EnumCommandStatus.Success ? "Done." : "No answer.";
            return result?.Status == EnumCommandStatus.Success ? Ok($"[{data.FakePlayers.GetValueOrDefault(uid, args[0] as string)}] {msg}") : Fail($"[{args[0]}] {msg}");
        }
    }

    /// <summary>An IServerPlayer that answers with a test player's uid and name and passes everything else to the admin.</summary>
    public class FakePlayerProxy : DispatchProxy
    {
        IServerPlayer real;
        string uid, name;

        public static IServerPlayer Create(IServerPlayer real, string uid, string name)
        {
            var proxy = Create<IServerPlayer, FakePlayerProxy>();
            var fp = (FakePlayerProxy)(object)proxy;
            fp.real = real;
            fp.uid = uid;
            fp.name = name;
            return proxy;
        }

        protected override object Invoke(MethodInfo targetMethod, object[] args)
        {
            switch (targetMethod.Name)
            {
                case "get_PlayerUID": return uid;
                case "get_PlayerName": return name;
            }
            try
            {
                return targetMethod.Invoke(real, args);
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                throw ex.InnerException;
            }
        }
    }
}
