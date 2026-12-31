using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    public partial class VillageSystem
    {
        /// <summary>A village site a player is looking at before founding.</summary>
        class Preview
        {
            public int MinX, MinZ, MaxX, MaxZ;
        }

        readonly Dictionary<string, Preview> previews = new();

        void RegisterCommands(ICoreServerAPI api)
        {
            var p = api.ChatCommands.Parsers;

            api.ChatCommands.Create("hiddenvillage")
                .WithAlias("hv")
                .WithDescription("Hidden villages: found one, invite members, see the roster and manage leadership.")
                .RequiresPrivilege(Privilege.chat)
                .RequiresPlayer()
                .HandleWith(OnHelp)
                .BeginSubCommand("help").WithDescription("List the village commands.").HandleWith(OnHelp).EndSubCommand()
                .BeginSubCommand("list").WithDescription("List all hidden villages.").HandleWith(OnList).EndSubCommand()
                .BeginSubCommand("info")
                    .WithDescription("Show a village: info [village]. Defaults to yours.")
                    .WithArgs(p.OptionalAll("village"))
                    .HandleWith(OnInfo)
                .EndSubCommand()
                .BeginSubCommand("here").WithDescription("Which village's land you are standing on.").HandleWith(OnHere).EndSubCommand()
                .BeginSubCommand("roster")
                    .WithDescription("List members with rank and online status: roster [village]. Defaults to yours.")
                    .WithArgs(p.OptionalAll("village"))
                    .HandleWith(OnRoster)
                .EndSubCommand()
                .BeginSubCommand("preview")
                    .WithDescription("Show the land a village founded here would cover: preview [size] | off. The village is a square centred on you.")
                    .WithArgs(p.OptionalWord("size|off"))
                    .HandleWith(OnPreview)
                .EndSubCommand()
                .BeginSubCommand("found")
                    .WithDescription("Found a village on your previewed land (or default size, centred on you) and become its first Kage: found <name>")
                    .WithArgs(p.All("name"))
                    .HandleWith(OnFound)
                .EndSubCommand()
                .BeginSubCommand("invite")
                    .WithDescription("Invite a player to your village (Kage and Advisors): invite <player>")
                    .WithArgs(p.Word("player"))
                    .HandleWith(OnInvite)
                .EndSubCommand()
                .BeginSubCommand("uninvite")
                    .WithDescription("Withdraw an invite: uninvite <player>")
                    .WithArgs(p.Word("player"))
                    .HandleWith(OnUninvite)
                .EndSubCommand()
                .BeginSubCommand("accept")
                    .WithDescription("Accept an invite: accept [village]")
                    .WithArgs(p.OptionalAll("village"))
                    .HandleWith(OnAccept)
                .EndSubCommand()
                .BeginSubCommand("decline")
                    .WithDescription("Decline an invite: decline [village]")
                    .WithArgs(p.OptionalAll("village"))
                    .HandleWith(OnDecline)
                .EndSubCommand()
                .BeginSubCommand("leave")
                    .WithDescription("Leave your village. A Kage must hand over leadership first, or disband.")
                    .WithArgs(p.OptionalWord("confirm"))
                    .HandleWith(OnLeave)
                .EndSubCommand()
                .BeginSubCommand("kick")
                    .WithDescription("Remove a member (Kage, or Advisors for regular members): kick <player>")
                    .WithArgs(p.Word("player"))
                    .HandleWith(OnKick)
                .EndSubCommand()
                .BeginSubCommand("promote")
                    .WithDescription("Make a member an Advisor, who can invite and kick members and build anywhere (Kage only): promote <player>")
                    .WithArgs(p.Word("player"))
                    .HandleWith(OnPromote)
                .EndSubCommand()
                .BeginSubCommand("demote")
                    .WithDescription("Make an Advisor a regular member (Kage only): demote <player>")
                    .WithArgs(p.Word("player"))
                    .HandleWith(OnDemote)
                .EndSubCommand()
                .BeginSubCommand("transfer")
                    .WithDescription("Hand the title of Kage to another member (you become an Advisor): transfer <player> confirm")
                    .WithArgs(p.Word("player"), p.OptionalWord("confirm"))
                    .HandleWith(OnTransfer)
                .EndSubCommand()
                .BeginSubCommand("vote")
                    .WithDescription("Vote for a new Kage while the current one is inactive: vote <player>")
                    .WithArgs(p.Word("player"))
                    .HandleWith(OnVote)
                .EndSubCommand()
                .BeginSubCommand("set")
                    .WithDescription("Village rules (Kage only): set build <on|off> (members build anywhere) | doors <on|off> (outsiders open doors) | blocks <on|off> (outsiders use blocks)")
                    .WithArgs(p.Word("build|doors|blocks"), p.Word("on|off"))
                    .HandleWith(OnSet)
                .EndSubCommand()
                .BeginSubCommand("rename")
                    .WithDescription("Rename your village (Kage only): rename <name>")
                    .WithArgs(p.All("name"))
                    .HandleWith(OnRename)
                .EndSubCommand()
                .BeginSubCommand("disband")
                    .WithDescription("Dissolve your village and free its land (Kage only): disband confirm")
                    .WithArgs(p.OptionalWord("confirm"))
                    .HandleWith(OnDisband)
                .EndSubCommand();

            api.ChatCommands.Create("hvadmin")
                .WithDescription("Admin tools for hidden villages.")
                .RequiresPrivilege(AdminPrivilege)
                .BeginSubCommand("pending").WithDescription("List villages waiting for approval.").HandleWith(OnAdminPending).EndSubCommand()
                .BeginSubCommand("approve")
                    .WithDescription("Approve a pending village: approve <village>")
                    .WithArgs(p.All("village"))
                    .HandleWith(OnAdminApprove)
                .EndSubCommand()
                .BeginSubCommand("deny")
                    .WithDescription("Reject a pending village: deny <village>")
                    .WithArgs(p.All("village"))
                    .HandleWith(OnAdminDeny)
                .EndSubCommand()
                .BeginSubCommand("delete")
                    .WithDescription("Delete a village and free its land: delete <village>")
                    .WithArgs(p.All("village"))
                    .HandleWith(OnAdminDelete)
                .EndSubCommand()
                .BeginSubCommand("setleader")
                    .WithDescription("Make a player Kage of a village, adding them if needed: setleader <player> <village>")
                    .WithArgs(p.Word("player"), p.All("village"))
                    .HandleWith(OnAdminSetLeader)
                .EndSubCommand()
                .BeginSubCommand("addmember")
                    .WithDescription("Add a player to a village without an invite: addmember <player> <village>")
                    .WithArgs(p.Word("player"), p.All("village"))
                    .HandleWith(OnAdminAddMember)
                .EndSubCommand()
                .BeginSubCommand("removemember")
                    .WithDescription("Remove a player from their village: removemember <player>")
                    .WithArgs(p.Word("player"))
                    .HandleWith(OnAdminRemoveMember)
                .EndSubCommand()
                .BeginSubCommand("set")
                    .WithDescription("Change a village rule: set <build|doors|blocks> <on|off> <village>")
                    .WithArgs(p.Word("build|doors|blocks"), p.Word("on|off"), p.All("village"))
                    .HandleWith(OnAdminSet)
                .EndSubCommand()
                .BeginSubCommand("endvote")
                    .WithDescription("Decide a running Kage vote now (most votes wins): endvote <village>")
                    .WithArgs(p.All("village"))
                    .HandleWith(OnAdminEndVote)
                .EndSubCommand()
                .BeginSubCommand("reconcile")
                    .WithDescription("Rebuild every village land claim from the village records.")
                    .HandleWith(_ => { ReconcileClaims(); return TextCommandResult.Success($"Rebuilt {LiveClaimCount} village and parcel claims."); })
                .EndSubCommand();
        }

        // ================= Helpers =================

        static TextCommandResult Ok(string msg) => TextCommandResult.Success(msg);
        static TextCommandResult Fail(string msg) => TextCommandResult.Error(msg);

        /// <summary>Who runs this command: the test player an admin acts as, or the player who typed it.</summary>
        internal IServerPlayer Caller(TextCommandCallingArgs args) => actAs ?? args.Caller.Player as IServerPlayer;

        /// <summary>Finds a player, online or offline, by name. Returns uid and current name.</summary>
        internal (string uid, string name) FindPlayer(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return (null, null);
            var fake = data.FakePlayers.FirstOrDefault(kv => kv.Value.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (fake.Key != null) return (fake.Key, fake.Value);
            var online = sapi.World.AllOnlinePlayers.FirstOrDefault(pl => pl.PlayerName.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (online != null) return (online.PlayerUID, online.PlayerName);
            var pd = sapi.PlayerData.GetPlayerDataByLastKnownName(name);
            if (pd != null) return (pd.PlayerUID, pd.LastKnownPlayername);
            return (null, null);
        }

        /// <summary>Finds a member of this village by name.</summary>
        (string uid, VillageMember m) FindMember(Village v, string name)
        {
            var kv = v.Members.FirstOrDefault(x => x.Value.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (kv.Key != null) return (kv.Key, kv.Value);
            var (uid, _) = FindPlayer(name);
            if (uid != null && v.Members.TryGetValue(uid, out var m)) return (uid, m);
            return (null, null);
        }

        /// <summary>Coordinates as the player sees them on the map and in F3 (relative to the world spawn).</summary>
        string MapCoords(int x, int z)
        {
            var spawn = sapi.World.DefaultSpawnPosition;
            return $"X {x - (int)spawn.X}, Z {z - (int)spawn.Z}";
        }

        static string RankName(VillageRank r) => r switch
        {
            VillageRank.Kage => "Kage",
            VillageRank.Advisor => "Advisor",
            _ => "Member"
        };

        string Describe(Village v)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{v.Name}{(v.Approved ? "" : " (waiting for admin approval)")}");
            sb.AppendLine($"Kage: {v.LeaderName} ({LastSeenText(v.LeaderUid)}). Founded by {v.FounderName} on {new DateTime(v.FoundedUtcTicks, DateTimeKind.Utc).ToLocalTime():yyyy-MM-dd}.");
            int online = v.Members.Keys.Count(IsOnline);
            sb.AppendLine($"Members: {v.Members.Count} ({online} online). Clans: {ClansOf(v).Count()}. Parcels: {ParcelsOf(v).Count()}.");
            sb.AppendLine($"Land: {v.SizeX} x {v.SizeZ} blocks, centre at {MapCoords(v.CenterX, v.CenterZ)}.");
            sb.Append($"Rules: members {(v.MembersCanBuild ? "can" : "can't")} build anywhere; outsiders {(v.OutsidersUseDoors ? "can" : "can't")} open doors and {(v.OutsidersUseBlocks ? "can" : "can't")} use blocks.");
            if (v.VoteOpenedUtcTicks != 0) sb.Append($"\nA vote for a new Kage is open ({v.Votes.Count} of {Voters(v).Count} votes cast).");
            return sb.ToString();
        }

        void ShowPreview(IServerPlayer player, Preview pv, bool valid)
        {
            int y = (int)player.Entity.Pos.Y;
            var corners = new List<BlockPos>
            {
                new BlockPos(pv.MinX, Math.Max(0, y - 8), pv.MinZ),
                new BlockPos(pv.MaxX, y + 24, pv.MaxZ)
            };
            int color = valid ? ColorUtil.ToRgba(48, 80, 220, 80) : ColorUtil.ToRgba(48, 80, 80, 230);
            sapi.World.HighlightBlocks(player, PreviewHighlightSlot, corners, new List<int> { color }, EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cubes);
        }

        void ClearPreview(IServerPlayer player)
        {
            previews.Remove(player.PlayerUID);
            sapi.World.HighlightBlocks(player, PreviewHighlightSlot, new List<BlockPos>(), EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cubes);
        }

        // ================= Player commands =================

        TextCommandResult OnHelp(TextCommandCallingArgs args)
        {
            return Ok(
                "Hidden villages:\n" +
                "/hv preview [size], then /hv found <name> to found one and become Kage.\n" +
                "/hv info | roster | list | here to look around.\n" +
                "/hv invite | uninvite | kick | promote | demote <player> to manage members.\n" +
                "/hv accept | decline [village] to answer an invite, /hv leave to go.\n" +
                "/hv transfer <player> confirm hands over leadership. /hv vote <player> elects a new Kage when the current one is inactive.\n" +
                "/hv set build|doors|blocks on|off, /hv rename <name>, /hv disband confirm.\n" +
                $"Clans: /{clanCmd} help. Clan land, homes, communal buildings and permit passes: /{parcelCmd} help.");
        }

        TextCommandResult OnList(TextCommandCallingArgs args)
        {
            if (data.Villages.Count == 0) return Ok("There are no hidden villages yet. Found one with /hv preview and /hv found <name>.");
            var lines = data.Villages.OrderBy(v => v.FoundedUtcTicks).Select(v =>
                $"{v.Name}: Kage {v.LeaderName}, {v.Members.Count} members ({v.Members.Keys.Count(IsOnline)} online){(v.Approved ? "" : ", waiting for approval")}");
            return Ok("Hidden villages:\n" + string.Join("\n", lines));
        }

        TextCommandResult OnInfo(TextCommandCallingArgs args)
        {
            var name = args[0] as string;
            var v = string.IsNullOrWhiteSpace(name) ? GetVillageOf(Caller(args).PlayerUID) : GetVillageByName(name);
            if (v == null) return Fail(string.IsNullOrWhiteSpace(name) ? "You are not in a village. Give a village name, or see /hv list." : $"No village named {name}.");
            return Ok(Describe(v));
        }

        TextCommandResult OnHere(TextCommandCallingArgs args)
        {
            var pos = Caller(args).Entity.Pos;
            var v = GetVillageAt(pos.X, pos.Z);
            return Ok(v == null ? "You are not on any village's land." : $"You are on the land of {v.Name} (Kage {v.LeaderName}).");
        }

        TextCommandResult OnRoster(TextCommandCallingArgs args)
        {
            var name = args[0] as string;
            var v = string.IsNullOrWhiteSpace(name) ? GetVillageOf(Caller(args).PlayerUID) : GetVillageByName(name);
            if (v == null) return Fail(string.IsNullOrWhiteSpace(name) ? "You are not in a village. Give a village name, or see /hv list." : $"No village named {name}.");

            var sb = new StringBuilder();
            int online = v.Members.Keys.Count(IsOnline);
            sb.AppendLine($"{v.Name} roster: {v.Members.Count} members, {online} online.");
            foreach (var kv in v.SortedMembers.OrderByDescending(kv => IsOnline(kv.Key)).ThenByDescending(kv => kv.Value.Rank))
                sb.AppendLine($"{(IsOnline(kv.Key) ? "● " : "○ ")}{kv.Value.Name}, {RankName(kv.Value.Rank)}, {LastSeenText(kv.Key)}");
            if (v.Invites.Count > 0 && v.Members.ContainsKey(Caller(args).PlayerUID))
                sb.Append("Invited: " + string.Join(", ", v.InviteNames.Values));
            return Ok(sb.ToString().TrimEnd());
        }

        TextCommandResult OnPreview(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var word = args[0] as string;
            if (word == "off")
            {
                ClearPreview(player);
                return Ok("Preview cleared.");
            }

            int size = Config.DefaultVillageSize;
            if (!string.IsNullOrEmpty(word) && !int.TryParse(word, out size)) return Fail("Size must be a number of blocks, like /hv preview 512.");
            if (size < Config.MinVillageSize || size > Config.MaxVillageSize)
                return Fail($"Size must be between {Config.MinVillageSize} and {Config.MaxVillageSize} blocks.");

            var pos = player.Entity.Pos;
            var pv = new Preview { MinX = (int)Math.Floor(pos.X) - size / 2, MinZ = (int)Math.Floor(pos.Z) - size / 2 };
            pv.MaxX = pv.MinX + size;
            pv.MaxZ = pv.MinZ + size;
            previews[player.PlayerUID] = pv;

            string problem = CheckSite(pv.MinX, pv.MinZ, pv.MaxX, pv.MaxZ);
            ShowPreview(player, pv, problem == null);
            if (problem != null) return Fail($"Showing a {size} x {size} village centred on you, but it can't be founded here: {problem}");
            return Ok($"Showing a {size} x {size} village centred on you. Type /hv found <name> to found it, or /hv preview off to clear.");
        }

        TextCommandResult OnFound(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            string name = (args[0] as string)?.Trim();

            var existing = GetVillageOf(player.PlayerUID);
            if (existing != null) return Fail($"You are already in {existing.Name}. Leave it before founding a new village.");
            string nameProblem = CheckName(name);
            if (nameProblem != null) return Fail(nameProblem);

            if (!previews.TryGetValue(player.PlayerUID, out var pv))
            {
                int size = Config.DefaultVillageSize;
                var pos = player.Entity.Pos;
                pv = new Preview { MinX = (int)Math.Floor(pos.X) - size / 2, MinZ = (int)Math.Floor(pos.Z) - size / 2 };
                pv.MaxX = pv.MinX + size;
                pv.MaxZ = pv.MinZ + size;
            }
            string problem = CheckSite(pv.MinX, pv.MinZ, pv.MaxX, pv.MaxZ);
            if (problem != null) return Fail(problem);

            long now = Now;
            var v = new Village
            {
                Id = data.NextId++,
                Name = name,
                FounderUid = player.PlayerUID,
                FounderName = player.PlayerName,
                LeaderUid = player.PlayerUID,
                FoundedUtcTicks = now,
                Approved = !Config.RequireAdminApproval,
                MinX = pv.MinX,
                MinZ = pv.MinZ,
                MaxX = pv.MaxX,
                MaxZ = pv.MaxZ,
                MembersCanBuild = Config.MembersCanBuildByDefault,
                OutsidersUseDoors = Config.OutsidersCanUseDoorsByDefault,
                OutsidersUseBlocks = Config.OutsidersCanUseBlocksByDefault
            };
            v.Members[player.PlayerUID] = new VillageMember { Name = player.PlayerName, Rank = VillageRank.Kage, JoinedUtcTicks = now };
            data.Villages.Add(v);
            ClearPreview(player);
            MarkDirty(v);
            lastVillageAt.Remove(player.PlayerUID);
            sapi.Logger.Notification("[shinobiarts] {0} founded village {1} ({2} x {3}) at {4},{5}{6}.", player.PlayerName, v.Name, v.SizeX, v.SizeZ, v.CenterX, v.CenterZ, v.Approved ? "" : ", pending approval");

            if (!v.Approved)
            {
                TellAdmins($"{player.PlayerName} wants to found the village {v.Name}. Use /hvadmin approve {v.Name} or /hvadmin deny {v.Name}.");
                return Ok($"{v.Name} is waiting for an admin to approve it. Its land will be protected once approved.");
            }
            int npcHoles = NpcHoles(v).Count;
            string holeNote = npcHoles == 0 ? "" : $" {npcHoles} trader or ruin claim{(npcHoles == 1 ? " is" : "s are")} left out of the village claim (with a {Config.NpcClaimMargin}-block gap).";
            return Ok($"You founded {v.Name} and are its first Kage. Its {v.SizeX} x {v.SizeZ} land is now protected.{holeNote} Invite others with /hv invite <player>.");
        }

        TextCommandResult OnInvite(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null) return Fail("You are not in a village.");
            if (!v.IsOfficer(player.PlayerUID)) return Fail("Only the Kage and Advisors can invite players.");

            var (uid, name) = FindPlayer(args[0] as string);
            if (uid == null) return Fail($"No player named {args[0]} has played on this server.");
            if (v.Members.ContainsKey(uid)) return Fail($"{name} is already in {v.Name}.");
            if (BannedUntil(v.Banned, uid) is string vb) return Fail($"{name} was exiled from {v.Name} and can't rejoin until {vb}.");
            var other = GetVillageOf(uid);

            v.Invites[uid] = Now + TimeSpan.FromHours(Config.InviteExpiryHours).Ticks;
            v.InviteNames[uid] = name;
            var target = OnlinePlayer(uid);
            Tell(target, $"{player.PlayerName} invites you to join {v.Name}. Type /hv accept {v.Name} to join or /hv decline {v.Name}." +
                (other != null ? $" You would have to leave {other.Name} first." : ""));
            return Ok($"Invited {name} to {v.Name}{(target == null ? " (they will see it next time they log in)" : "")}. The invite lasts {Config.InviteExpiryHours} hours." +
                (other != null ? $" They are in {other.Name} and must leave it first." : ""));
        }

        TextCommandResult OnUninvite(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null || !v.IsOfficer(player.PlayerUID)) return Fail("Only the Kage and Advisors can withdraw invites.");
            var (uid, name) = FindPlayer(args[0] as string);
            if (uid == null || !v.Invites.Remove(uid)) return Fail($"{args[0]} has no invite to {v.Name}.");
            v.InviteNames.Remove(uid);
            return Ok($"Withdrew the invite for {name}.");
        }

        Village FindInvite(string uid, string villageName, out string error)
        {
            error = null;
            var invites = data.Villages.Where(x => x.Invites.TryGetValue(uid, out long exp) && exp > Now).ToList();
            if (!string.IsNullOrWhiteSpace(villageName))
            {
                var v = invites.FirstOrDefault(x => x.Name.Equals(villageName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (v == null) error = $"You have no invite from {villageName}.";
                return v;
            }
            if (invites.Count == 0) { error = "You have no village invites."; return null; }
            if (invites.Count > 1) { error = "You have invites from " + string.Join(", ", invites.Select(x => x.Name)) + ". Name the one you mean."; return null; }
            return invites[0];
        }

        TextCommandResult OnAccept(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = FindInvite(player.PlayerUID, args[0] as string, out string error);
            if (v == null) return Fail(error);
            var current = GetVillageOf(player.PlayerUID);
            if (current != null) return Fail($"You are in {current.Name}. Leave it with /hv leave before joining {v.Name}.");
            if (BannedUntil(v.Banned, player.PlayerUID) is string vb) return Fail($"You were exiled from {v.Name} and can't rejoin until {vb}.");

            v.Invites.Remove(player.PlayerUID);
            v.Requests.Remove(player.PlayerUID);
            v.RequestTimes.Remove(player.PlayerUID);
            v.InviteNames.Remove(player.PlayerUID);
            v.Members[player.PlayerUID] = new VillageMember { Name = player.PlayerName, Rank = VillageRank.Member, JoinedUtcTicks = Now };
            MarkDirty(v);
            lastVillageAt.Remove(player.PlayerUID);
            Broadcast(v, $"{player.PlayerName} has joined {v.Name}.");
            return Ok($"Welcome to {v.Name}.");
        }

        TextCommandResult OnDecline(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = FindInvite(player.PlayerUID, args[0] as string, out string error);
            if (v == null) return Fail(error);
            v.Invites.Remove(player.PlayerUID);
            v.InviteNames.Remove(player.PlayerUID);
            Tell(OnlinePlayer(v.LeaderUid), $"{player.PlayerName} declined the invite to {v.Name}.");
            return Ok($"Declined the invite to {v.Name}.");
        }

        TextCommandResult OnLeave(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null) return Fail("You are not in a village.");
            if (v.LeaderUid == player.PlayerUID)
            {
                if (v.Members.Count > 1) return Fail("As Kage you must hand over leadership first (/hv transfer <player> confirm), or disband the village.");
                return Fail($"You are the last member. Use /hv disband confirm to dissolve {v.Name}.");
            }
            if (args[0] as string != "confirm") return Fail($"Type /hv leave confirm to leave {v.Name}. You will lose access to its land.");

            RemoveMember(v, player.PlayerUID);
            Broadcast(v, $"{player.PlayerName} has left {v.Name}.");
            return Ok($"You left {v.Name}.");
        }

        void RemoveMember(Village v, string uid)
        {
            v.Members.Remove(uid);
            OnLeftVillage(v, uid);
            v.Votes.Remove(uid);
            foreach (var k in v.Votes.Where(kv => kv.Value == uid).Select(kv => kv.Key).ToList()) v.Votes.Remove(k);
            MarkDirty(v);
            lastVillageAt.Remove(uid);
        }

        TextCommandResult OnKick(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null || !v.IsOfficer(player.PlayerUID)) return Fail("Only the Kage and Advisors can remove members.");
            var (uid, m) = FindMember(v, args[0] as string);
            if (uid == null) return Fail($"{args[0]} is not in {v.Name}.");
            if (uid == player.PlayerUID) return Fail("Use /hv leave to leave.");
            if (m.Rank >= v.RankOf(player.PlayerUID)) return Fail($"You can't remove {m.Name}: only the Kage can remove Advisors, and nobody can remove the Kage.");

            RemoveMember(v, uid);
            Tell(OnlinePlayer(uid), $"You were removed from {v.Name} by {player.PlayerName}.");
            Broadcast(v, $"{m.Name} was removed from {v.Name}.");
            return Ok($"Removed {m.Name}.");
        }

        TextCommandResult OnPromote(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null || v.LeaderUid != player.PlayerUID) return Fail("Only the Kage can appoint Advisors.");
            var (uid, m) = FindMember(v, args[0] as string);
            if (uid == null) return Fail($"{args[0]} is not in {v.Name}.");
            if (m.Rank != VillageRank.Member) return Fail($"{m.Name} is already {RankName(m.Rank)}.");
            m.Rank = VillageRank.Advisor;
            MarkDirty(v);
            Broadcast(v, $"{m.Name} is now an Advisor of {v.Name}.");
            return Ok($"{m.Name} is now an Advisor.");
        }

        TextCommandResult OnDemote(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null || v.LeaderUid != player.PlayerUID) return Fail("Only the Kage can demote Advisors.");
            var (uid, m) = FindMember(v, args[0] as string);
            if (uid == null) return Fail($"{args[0]} is not in {v.Name}.");
            if (m.Rank != VillageRank.Advisor) return Fail($"{m.Name} is not an Advisor.");
            m.Rank = VillageRank.Member;
            MarkDirty(v);
            Tell(OnlinePlayer(uid), $"You are no longer an Advisor of {v.Name}.");
            return Ok($"{m.Name} is now a regular member.");
        }

        TextCommandResult OnTransfer(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null || v.LeaderUid != player.PlayerUID) return Fail("Only the Kage can hand over leadership.");
            var (uid, m) = FindMember(v, args[0] as string);
            if (uid == null) return Fail($"{args[0]} is not in {v.Name}.");
            if (uid == player.PlayerUID) return Fail("You are already the Kage.");
            if (args[1] as string != "confirm") return Fail($"Type /hv transfer {m.Name} confirm to make {m.Name} Kage of {v.Name}. You will become an Advisor.");

            SetLeader(v, uid);
            v.VoteOpenedUtcTicks = 0;
            v.Votes.Clear();
            Broadcast(v, $"{player.PlayerName} has passed the title of Kage of {v.Name} to {m.Name}.");
            return Ok($"{m.Name} is now Kage. You are an Advisor.");
        }

        TextCommandResult OnVote(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null) return Fail("You are not in a village.");
            if (v.VoteOpenedUtcTicks == 0)
            {
                if (Config.KageInactiveDays <= 0) return Fail("Kage votes are turned off on this server.");
                return Fail($"There is no vote. A vote opens when the Kage has been offline for {Config.KageInactiveDays} days.");
            }
            if (!CanVote(v, player.PlayerUID)) return Fail(ClanHeadVoters(v).Count > 0 ? "Only clan heads can vote for a new Kage." : "Only Advisors can vote while the village has Advisors.");
            var (uid, m) = FindMember(v, args[0] as string);
            if (uid == null) return Fail($"{args[0]} is not in {v.Name}.");
            if (uid == v.LeaderUid) return Fail($"{m.Name} is the inactive Kage. Vote for someone else.");

            v.Votes[player.PlayerUID] = uid;
            int count = v.Votes.Count(kv => kv.Value == uid);
            ResolveVote(v, timeUp: false);
            if (v.VoteOpenedUtcTicks == 0) return Ok($"Your vote decided it: {m.Name} is the new Kage.");
            return Ok($"You voted for {m.Name} ({count} of {Voters(v).Count} votes). A candidate with more than half the votes wins at once; otherwise the most votes win after {Config.SuccessionVoteDays} days.");
        }

        bool ApplyRule(Village v, string rule, bool on, out string what)
        {
            switch (rule)
            {
                case "build": v.MembersCanBuild = on; what = on ? "Members can build anywhere in the village." : "Only the Kage and Advisors can build in the village."; break;
                case "doors": v.OutsidersUseDoors = on; what = on ? "Outsiders can open doors, gates and trapdoors." : "Outsiders can't open doors, gates or trapdoors."; break;
                case "blocks": v.OutsidersUseBlocks = on; what = on ? "Outsiders can use blocks." : "Outsiders can't use blocks."; break;
                default: what = "Rule must be build, doors or blocks."; return false;
            }
            MarkDirty(v);
            return true;
        }

        TextCommandResult OnSet(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null || v.LeaderUid != player.PlayerUID) return Fail("Only the Kage can change village rules.");
            string rule = (args[0] as string)?.ToLowerInvariant();
            string setting = (args[1] as string)?.ToLowerInvariant();
            if (setting != "on" && setting != "off") return Fail("Use on or off.");
            if ((rule == "doors" || rule == "blocks") && !Config.KageCanChangeOutsiderAccess)
                return Fail("Outsider access is set by the server admins.");
            if (!ApplyRule(v, rule, setting == "on", out string what)) return Fail(what);
            return Ok(what);
        }

        TextCommandResult OnRename(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null || v.LeaderUid != player.PlayerUID) return Fail("Only the Kage can rename the village.");
            string name = (args[0] as string)?.Trim();
            string problem = CheckName(name, v);
            if (problem != null) return Fail(problem);
            string old = v.Name;
            v.Name = name;
            MarkDirty(v);
            Broadcast(v, $"{old} is now called {v.Name}.");
            return Ok($"Renamed to {v.Name}.");
        }

        TextCommandResult OnDisband(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null || v.LeaderUid != player.PlayerUID) return Fail("Only the Kage can disband the village.");
            if (args[0] as string != "confirm")
                return Fail($"Type /hv disband confirm to dissolve {v.Name}. All {v.Members.Count} members lose their membership and the land is no longer protected.");
            Broadcast(v, $"{v.Name} has been disbanded by {player.PlayerName}.");
            DeleteVillage(v);
            return Ok("Village disbanded.");
        }

        void DeleteVillage(Village v)
        {
            data.Villages.Remove(v);
            OnVillageDeleted(v);
            MarkDirty(v);
            foreach (var uid in lastVillageAt.Where(kv => kv.Value == v.Id).Select(kv => kv.Key).ToList()) lastVillageAt.Remove(uid);
            sapi.Logger.Notification("[shinobiarts] Village {0} deleted.", v.Name);
        }

        // ================= Admin commands =================

        Village AdminVillage(TextCommandCallingArgs args, int index, out TextCommandResult error)
        {
            string name = args[index] as string;
            // Help texts write <village>, so names also arrive with those brackets, or in quotes.
            var v = GetVillageByName(name) ?? GetVillageByName(name?.Trim(' ', '<', '>', '"'));
            string known = data.Villages.Count == 0 ? "There are no villages yet." : "Villages: " + string.Join(", ", data.Villages.Select(x => x.Name)) + ".";
            error = v == null ? Fail($"No village named {name}. {known}") : null;
            return v;
        }

        TextCommandResult OnAdminPending(TextCommandCallingArgs args)
        {
            var pending = data.Villages.Where(v => !v.Approved).ToList();
            if (pending.Count == 0) return Ok("No villages are waiting for approval.");
            return Ok("Waiting for approval:\n" + string.Join("\n", pending.Select(v =>
                $"{v.Name} by {v.FounderName}, {v.SizeX} x {v.SizeZ} centred at {MapCoords(v.CenterX, v.CenterZ)}")));
        }

        TextCommandResult OnAdminApprove(TextCommandCallingArgs args)
        {
            var v = AdminVillage(args, 0, out var err);
            if (v == null) return err;
            if (v.Approved) return Fail($"{v.Name} is already approved.");
            string problem = CheckSite(v.MinX, v.MinZ, v.MaxX, v.MaxZ, v);
            if (problem != null) return Fail($"Can't approve {v.Name}: {problem}");
            v.Approved = true;
            MarkDirty(v);
            Broadcast(v, $"{v.Name} has been approved. Its land is now protected.");
            return Ok($"Approved {v.Name}.");
        }

        TextCommandResult OnAdminDeny(TextCommandCallingArgs args)
        {
            var v = AdminVillage(args, 0, out var err);
            if (v == null) return err;
            if (v.Approved) return Fail($"{v.Name} is already approved. Use /hvadmin delete to remove it.");
            Broadcast(v, $"The founding of {v.Name} was not approved.");
            DeleteVillage(v);
            return Ok($"Rejected {v.Name}.");
        }

        TextCommandResult OnAdminDelete(TextCommandCallingArgs args)
        {
            var v = AdminVillage(args, 0, out var err);
            if (v == null) return err;
            Broadcast(v, $"{v.Name} has been removed by an admin.");
            DeleteVillage(v);
            return Ok($"Deleted {v.Name}.");
        }

        TextCommandResult OnAdminSetLeader(TextCommandCallingArgs args)
        {
            var v = AdminVillage(args, 1, out var err);
            if (v == null) return err;
            var (uid, name) = FindPlayer(args[0] as string);
            if (uid == null) return Fail($"No player named {args[0]} has played on this server.");
            var other = GetVillageOf(uid);
            if (other != null && other != v) return Fail($"{name} is in {other.Name}. Remove them from it first.");
            if (!v.Members.ContainsKey(uid)) v.Members[uid] = new VillageMember { Name = name, Rank = VillageRank.Member, JoinedUtcTicks = Now };
            SetLeader(v, uid);
            v.VoteOpenedUtcTicks = 0;
            v.Votes.Clear();
            Broadcast(v, $"An admin has made {name} Kage of {v.Name}.");
            return Ok($"{name} is now Kage of {v.Name}.");
        }

        TextCommandResult OnAdminAddMember(TextCommandCallingArgs args)
        {
            var v = AdminVillage(args, 1, out var err);
            if (v == null) return err;
            var (uid, name) = FindPlayer(args[0] as string);
            if (uid == null) return Fail($"No player named {args[0]} has played on this server.");
            var other = GetVillageOf(uid);
            if (other != null) return Fail($"{name} is already in {other.Name}.");
            v.Members[uid] = new VillageMember { Name = name, Rank = VillageRank.Member, JoinedUtcTicks = Now };
            v.Invites.Remove(uid);
            v.InviteNames.Remove(uid);
            MarkDirty(v);
            Broadcast(v, $"{name} has joined {v.Name}.");
            return Ok($"Added {name} to {v.Name}.");
        }

        TextCommandResult OnAdminRemoveMember(TextCommandCallingArgs args)
        {
            var (uid, name) = FindPlayer(args[0] as string);
            var v = uid == null ? null : GetVillageOf(uid);
            if (v == null) return Fail($"{args[0]} is not in a village.");
            if (v.LeaderUid == uid)
            {
                if (v.Members.Count > 1) return Fail($"{name} is Kage of {v.Name}. Make someone else Kage first (/hvadmin setleader), or delete the village.");
                DeleteVillage(v);
                return Ok($"{name} was the last member, so {v.Name} was deleted.");
            }
            RemoveMember(v, uid);
            Tell(OnlinePlayer(uid), $"An admin removed you from {v.Name}.");
            return Ok($"Removed {name} from {v.Name}.");
        }

        TextCommandResult OnAdminSet(TextCommandCallingArgs args)
        {
            var v = AdminVillage(args, 2, out var err);
            if (v == null) return err;
            string setting = (args[1] as string)?.ToLowerInvariant();
            if (setting != "on" && setting != "off") return Fail("Use on or off.");
            if (!ApplyRule(v, (args[0] as string)?.ToLowerInvariant(), setting == "on", out string what)) return Fail(what);
            return Ok($"{v.Name}: {what}");
        }

        TextCommandResult OnAdminEndVote(TextCommandCallingArgs args)
        {
            var v = AdminVillage(args, 0, out var err);
            if (v == null) return err;
            if (v.VoteOpenedUtcTicks == 0) return Fail($"{v.Name} has no vote open.");
            if (v.Votes.Count == 0) return Fail("Nobody has voted yet.");
            ResolveVote(v, timeUp: true);
            return Ok($"Vote ended. {v.LeaderName} is Kage of {v.Name}.");
        }
    }
}
