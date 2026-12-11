using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Phase 2 commands: /clan, /parcel and the clan/parcel/pass parts of /hvadmin.</summary>
    public partial class VillageSystem
    {
        const int ParcelHighlightSlot = 48;

        /// <summary>Command names actually registered (falls back to hvclan / hvparcel if another mod owns the short name).</summary>
        string clanCmd = "clan", parcelCmd = "parcel";

        class ParcelSelection
        {
            public BlockPos A, B;
        }

        readonly Dictionary<string, ParcelSelection> selections = new();

        void RegisterPhase2Commands(ICoreServerAPI api)
        {
            var p = api.ChatCommands.Parsers;
            if (api.ChatCommands.Get("clan") != null) clanCmd = "hvclan";
            if (api.ChatCommands.Get("parcel") != null) parcelCmd = "hvparcel";

            api.ChatCommands.Create(clanCmd)
                .WithDescription("Clans inside your hidden village: found one, invite members, manage ranks.")
                .RequiresPrivilege(Privilege.chat)
                .RequiresPlayer()
                .HandleWith(OnClanHelp)
                .BeginSubCommand("help").WithDescription("List the clan commands.").HandleWith(OnClanHelp).EndSubCommand()
                .BeginSubCommand("list").WithDescription("List the clans of a village: list [village]. Defaults to yours.").WithArgs(p.OptionalAll("village")).HandleWith(OnClanList).EndSubCommand()
                .BeginSubCommand("info").WithDescription("Show a clan: info [clan]. Defaults to yours.").WithArgs(p.OptionalAll("clan")).HandleWith(OnClanInfo).EndSubCommand()
                .BeginSubCommand("roster").WithDescription("Clan members with rank and online status: roster [clan].").WithArgs(p.OptionalAll("clan")).HandleWith(OnClanRoster).EndSubCommand()
                .BeginSubCommand("found").WithDescription("Found a clan in your village and become its head: found <name>").WithArgs(p.All("name")).HandleWith(OnClanFound).EndSubCommand()
                .BeginSubCommand("invite").WithDescription("Invite a player (head and elders). Players from other villages move to yours when they accept: invite <player>").WithArgs(p.Word("player")).HandleWith(OnClanInvite).EndSubCommand()
                .BeginSubCommand("uninvite").WithDescription("Withdraw a clan invite: uninvite <player>").WithArgs(p.Word("player")).HandleWith(OnClanUninvite).EndSubCommand()
                .BeginSubCommand("accept").WithDescription("Accept a clan invite: accept [clan]").WithArgs(p.OptionalAll("clan")).HandleWith(OnClanAccept).EndSubCommand()
                .BeginSubCommand("decline").WithDescription("Decline a clan invite: decline [clan]").WithArgs(p.OptionalAll("clan")).HandleWith(OnClanDecline).EndSubCommand()
                .BeginSubCommand("leave").WithDescription("Leave your clan (you lose your home on clan land): leave confirm").WithArgs(p.OptionalWord("confirm")).HandleWith(OnClanLeave).EndSubCommand()
                .BeginSubCommand("kick").WithDescription("Remove a member (head, or elders for regular members): kick <player>").WithArgs(p.Word("player")).HandleWith(OnClanKick).EndSubCommand()
                .BeginSubCommand("promote").WithDescription("Make a member an elder, who can invite, kick and build anywhere on clan land (head only): promote <player>").WithArgs(p.Word("player")).HandleWith(OnClanPromote).EndSubCommand()
                .BeginSubCommand("demote").WithDescription("Make an elder a regular member (head only): demote <player>").WithArgs(p.Word("player")).HandleWith(OnClanDemote).EndSubCommand()
                .BeginSubCommand("transfer").WithDescription("Hand clan leadership to another member: transfer <player> confirm").WithArgs(p.Word("player"), p.OptionalWord("confirm")).HandleWith(OnClanTransfer).EndSubCommand()
                .BeginSubCommand("set").WithDescription("Clan rules (head only): set build <on|off> (members build anywhere on clan land) | doors <on|off> (villagers open doors) | blocks <on|off> (villagers use blocks)").WithArgs(p.Word("build|doors|blocks"), p.Word("on|off")).HandleWith(OnClanSet).EndSubCommand()
                .BeginSubCommand("rename").WithDescription("Rename your clan (head only): rename <name>").WithArgs(p.All("name")).HandleWith(OnClanRename).EndSubCommand()
                .BeginSubCommand("disband").WithDescription("Dissolve your clan; its land goes back to the village (head only): disband confirm").WithArgs(p.OptionalWord("confirm")).HandleWith(OnClanDisband).EndSubCommand();

            api.ChatCommands.Create(parcelCmd)
                .WithDescription("Land parcels inside a hidden village: clan land, homes, communal buildings and permit passes.")
                .RequiresPrivilege(Privilege.chat)
                .RequiresPlayer()
                .HandleWith(OnParcelHelp)
                .BeginSubCommand("help").WithDescription("List the parcel commands.").HandleWith(OnParcelHelp).EndSubCommand()
                .BeginSubCommand("corner1").WithDescription("Mark the first corner of a selection at the block you stand on.").HandleWith(a => OnCorner(a, 1)).EndSubCommand()
                .BeginSubCommand("corner2").WithDescription("Mark the opposite corner of a selection at the block you stand on.").HandleWith(a => OnCorner(a, 2)).EndSubCommand()
                .BeginSubCommand("square").WithDescription("Select a square centred on you: square <size> [depth]").WithArgs(p.Int("size"), p.OptionalInt("depth", 0)).HandleWith(OnSquare).EndSubCommand()
                .BeginSubCommand("clear").WithDescription("Clear your selection.").HandleWith(OnSelClear).EndSubCommand()
                .BeginSubCommand("here").WithDescription("Show the parcel you are standing in and what you may do there.").HandleWith(OnParcelHere).EndSubCommand()
                .BeginSubCommand("list").WithDescription("List the parcels of your village, or of your clan: list [clan]").WithArgs(p.OptionalWord("clan")).HandleWith(OnParcelList).EndSubCommand()
                .BeginSubCommand("show").WithDescription("Highlight the parcel you are standing in (or #id): show [id]").WithArgs(p.OptionalInt("id", 0)).HandleWith(OnParcelShow).EndSubCommand()
                .BeginSubCommand("grantclan").WithDescription("Grant the selected land to a clan of your village (Kage and Advisors): grantclan <clan>").WithArgs(p.All("clan")).HandleWith(OnGrantClan).EndSubCommand()
                .BeginSubCommand("granthome").WithDescription("Grant the selected clan land to a clan member as their home (clan head): granthome <player>").WithArgs(p.Word("player")).HandleWith(OnGrantHome).EndSubCommand()
                .BeginSubCommand("communal").WithDescription("Make the selection a communal building that members and permit pass holders may use (Kage/Advisors in the village, clan head/elders on clan land): communal <name>").WithArgs(p.All("name")).HandleWith(OnMakeCommunal).EndSubCommand()
                .BeginSubCommand("revoke").WithDescription("Take back the parcel you stand in (whoever granted it; home owners may give up theirs): revoke confirm").WithArgs(p.OptionalWord("confirm")).HandleWith(OnParcelRevoke).EndSubCommand()
                .BeginSubCommand("rename").WithDescription("Rename the communal parcel you stand in: rename <name>").WithArgs(p.All("name")).HandleWith(OnParcelRename).EndSubCommand()
                .BeginSubCommand("guest").WithDescription("Let a player build in your home, or take it back: guest add|remove <player>").WithArgs(p.Word("add|remove"), p.Word("player")).HandleWith(OnParcelGuest).EndSubCommand()
                .BeginSubCommand("doors").WithDescription("Let anyone open doors in the home or communal parcel you stand in: doors on|off").WithArgs(p.Word("on|off")).HandleWith(OnParcelDoors).EndSubCommand()
                .BeginSubCommand("pass").WithDescription("Write a permit pass for the communal parcel you stand in on the blank pass in your hand (needs ink and quill): pass [days]").WithArgs(p.OptionalInt("days", 0)).HandleWith(OnIssuePass).EndSubCommand()
                .BeginSubCommand("revokepasses").WithDescription("Make every permit pass for the communal parcel you stand in invalid.").HandleWith(OnRevokePasses).EndSubCommand();

            var admin = api.ChatCommands.Get("hvadmin");
            admin
                .BeginSubCommand("clans").WithDescription("List all clans, or those of one village: clans [village]").WithArgs(p.OptionalAll("village")).HandleWith(OnAdminClans).EndSubCommand()
                .BeginSubCommand("clanfound").WithDescription("Found a clan for a player in their village: clanfound <player> <name>").WithArgs(p.Word("player"), p.All("name")).HandleWith(OnAdminClanFound).EndSubCommand()
                .BeginSubCommand("clandelete").WithDescription("Dissolve a clan and free its land: clandelete <clan>").WithArgs(p.All("clan")).HandleWith(OnAdminClanDelete).EndSubCommand()
                .BeginSubCommand("clanadd").WithDescription("Add a player to a clan (moves them into its village): clanadd <player> <clan>").WithArgs(p.Word("player"), p.All("clan")).HandleWith(OnAdminClanAdd).EndSubCommand()
                .BeginSubCommand("clanremove").WithDescription("Remove a player from their clan: clanremove <player>").WithArgs(p.Word("player")).HandleWith(OnAdminClanRemove).EndSubCommand()
                .BeginSubCommand("clanhead").WithDescription("Make a clan member the clan head: clanhead <player>").WithArgs(p.Word("player")).HandleWith(OnAdminClanHead).EndSubCommand()
                .BeginSubCommand("clanheritage").WithDescription("Link a clan to a heritage clan (uchiha, hyuuga...) or none. Display only for now: clanheritage <code|none> <clan>").WithArgs(p.Word("code"), p.All("clan")).HandleWith(OnAdminClanHeritage).EndSubCommand()
                .BeginSubCommand("parcels").WithDescription("List all parcels, or those of one village: parcels [village]").WithArgs(p.OptionalAll("village")).HandleWith(OnAdminParcels).EndSubCommand()
                .BeginSubCommand("parcelinfo").WithDescription("Details and permissions of a parcel: parcelinfo <id>").WithArgs(p.Int("id")).HandleWith(OnAdminParcelInfo).EndSubCommand()
                .BeginSubCommand("parceldelete").WithDescription("Delete a parcel (and the parcels inside it): parceldelete <id>").WithArgs(p.Int("id")).HandleWith(OnAdminParcelDelete).EndSubCommand()
                .BeginSubCommand("grantclan").WithDescription("Grant your selection to a clan, skipping rank checks: grantclan <clan>").WithArgs(p.All("clan")).HandleWith(OnAdminGrantClan).EndSubCommand()
                .BeginSubCommand("granthome").WithDescription("Grant your selection as a home to a clan member, skipping rank checks: granthome <player>").WithArgs(p.Word("player")).HandleWith(OnAdminGrantHome).EndSubCommand()
                .BeginSubCommand("communal").WithDescription("Make your selection a communal parcel (clan communal if it lies on clan land): communal <name>").WithArgs(p.All("name")).HandleWith(OnAdminCommunal).EndSubCommand()
                .BeginSubCommand("givepass").WithDescription("Give yourself a permit pass for a communal parcel, no paper or ink needed: givepass <id> [days]").WithArgs(p.Int("id"), p.OptionalInt("days", 0)).HandleWith(OnAdminGivePass).EndSubCommand()
                .BeginSubCommand("revokepasses").WithDescription("Invalidate every permit pass of a communal parcel: revokepasses <id>").WithArgs(p.Int("id")).HandleWith(OnAdminRevokePasses).EndSubCommand()
                .BeginSubCommand("access").WithDescription("What a player may do at your position (build, use, doors), and which claim decides it: access <player>").WithArgs(p.Word("player")).HandleWith(OnAdminAccess).EndSubCommand()
                .BeginSubCommand("lastseen").WithDescription("Pretend a player was last online N days ago, to test Kage succession: lastseen <player> <days>").WithArgs(p.Word("player"), p.Int("days")).HandleWith(OnAdminLastSeen).EndSubCommand();
        }

        // ================= Helpers =================

        string ClanRankName(ClanRank r) => r switch { ClanRank.Head => "Clan head", ClanRank.Elder => "Elder", _ => "Member" };

        (string uid, ClanMember m) FindClanMember(Clan c, string name)
        {
            var kv = c.Members.FirstOrDefault(x => x.Value.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (kv.Key != null) return (kv.Key, kv.Value);
            var (uid, _) = FindPlayer(name);
            if (uid != null && c.Members.TryGetValue(uid, out var m)) return (uid, m);
            return (null, null);
        }

        Clan ClanArg(TextCommandCallingArgs args, int index, out string error)
        {
            string name = args[index] as string;
            error = null;
            if (string.IsNullOrWhiteSpace(name))
            {
                var c0 = GetClanOf(Caller(args)?.PlayerUID);
                if (c0 == null) error = "You are not in a clan. Give a clan name, or see /" + clanCmd + " list.";
                return c0;
            }
            var c = GetClanByName(name);
            if (c == null) error = $"No clan named {name}.";
            return c;
        }

        string DescribeClan(Clan c)
        {
            var v = GetVillageById(c.VillageId);
            var sb = new StringBuilder();
            sb.AppendLine($"The {c.Name} clan of {v?.Name ?? "?"}{(c.Heritage != null ? $" ({ClanHooks.NameOf(c.Heritage)} bloodline)" : "")}");
            sb.AppendLine($"Head: {c.HeadName} ({LastSeenText(c.HeadUid)}). Founded by {c.FounderName} on {new DateTime(c.FoundedUtcTicks, DateTimeKind.Utc).ToLocalTime():yyyy-MM-dd}.");
            sb.AppendLine($"Members: {c.Members.Count} ({c.Members.Keys.Count(IsOnline)} online).");
            var land = ParcelsOf(c).Where(x => x.Kind == ParcelKind.Clan).ToList();
            if (land.Count == 0) sb.AppendLine("Land: none yet. The Kage grants clan land with /" + parcelCmd + " grantclan.");
            else sb.AppendLine("Land: " + string.Join("; ", land.Select(x => $"#{x.Id} {x.SizeX} x {x.SizeZ} at {MapCoords(x.CenterX, x.CenterZ)}")) + $". Homes: {ParcelsOf(c).Count(x => x.Kind == ParcelKind.Home)}.");
            sb.Append($"Rules: members {(c.MembersCanBuild ? "can" : "can't")} build on clan land; villagers {(c.VillagersUseDoors ? "can" : "can't")} open doors and {(c.VillagersUseBlocks ? "can" : "can't")} use blocks there.");
            return sb.ToString();
        }

        string DescribeParcel(Parcel p)
        {
            var v = GetVillageById(p.VillageId);
            var sb = new StringBuilder();
            sb.AppendLine($"#{p.Id} {ParcelLabel(p)} in {v?.Name ?? "?"}: {p.SizeX} x {p.SizeZ} at {MapCoords(p.CenterX, p.CenterZ)}, granted by {p.GrantedByName ?? "?"}.");
            switch (p.Kind)
            {
                case ParcelKind.Clan:
                    var c = GetClanById(p.ClanId);
                    sb.Append($"Clan members build{(c != null && !c.MembersCanBuild ? " (head and elders only)" : "")}; other villagers {(c?.VillagersUseDoors == true ? "may" : "may not")} open doors and {(c?.VillagersUseBlocks == true ? "may" : "may not")} use blocks. Inside: {ChildrenOf(p).Count()} parcels.");
                    break;
                case ParcelKind.Home:
                    sb.Append($"Only {p.OwnerName}{(p.Guests.Count > 0 ? " and guests " + string.Join(", ", p.Guests.Values) : "")} may build or use blocks here. Doors are {(p.DoorsOpen ? "open to everyone" : "private")}.");
                    break;
                default:
                    sb.Append($"{(p.ClanId == 0 ? "Villagers" : "Clan members")} and permit pass holders may use it; {(p.ClanId == 0 ? "the Kage and Advisors" : "the clan head and elders")} build. Doors are {(p.DoorsOpen ? "open to everyone" : "for members and pass holders")}. Pass serial {p.PassSerial}.");
                    break;
            }
            return sb.ToString();
        }

        Parcel ParcelHere(IServerPlayer player) => parcelOverride ?? GetParcelAt(player.Entity.Pos.X, player.Entity.Pos.Z);

        bool Selection(IServerPlayer player, out ParcelRect r, out string error)
        {
            r = default;
            error = null;
            if (!selections.TryGetValue(player.PlayerUID, out var sel) || sel.A == null || sel.B == null)
            {
                error = $"Select the land first: stand on one corner and type /{parcelCmd} corner1, then on the opposite corner /{parcelCmd} corner2 (or /{parcelCmd} square <size>).";
                return false;
            }
            r = new ParcelRect(Math.Min(sel.A.X, sel.B.X), Math.Min(sel.A.Z, sel.B.Z), Math.Max(sel.A.X, sel.B.X) + 1, Math.Max(sel.A.Z, sel.B.Z) + 1);
            return true;
        }

        void Highlight(IServerPlayer player, ParcelRect r, bool valid)
        {
            int y = (int)player.Entity.Pos.Y;
            var corners = new List<BlockPos> { new BlockPos(r.MinX, Math.Max(0, y - 4), r.MinZ), new BlockPos(r.MaxX, y + 12, r.MaxZ) };
            int color = valid ? ColorUtil.ToRgba(48, 80, 220, 80) : ColorUtil.ToRgba(48, 80, 80, 230);
            sapi.World.HighlightBlocks(player, ParcelHighlightSlot, corners, new List<int> { color }, EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cubes);
        }

        void ClearHighlight(IServerPlayer player)
        {
            sapi.World.HighlightBlocks(player, ParcelHighlightSlot, new List<BlockPos>(), EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cubes);
        }

        void ClearSelection(IServerPlayer player)
        {
            selections.Remove(player.PlayerUID);
            ClearHighlight(player);
        }

        // ================= Clan commands =================

        TextCommandResult OnClanHelp(TextCommandCallingArgs args)
        {
            string c = "/" + clanCmd;
            return Ok("Clans:\n" +
                $"{c} found <name> founds a clan in your village; you become its head.\n" +
                $"{c} info | roster | list to look around.\n" +
                $"{c} invite | uninvite | kick | promote | demote <player> to manage members; {c} accept | decline [clan] to answer an invite.\n" +
                $"{c} leave confirm, {c} transfer <player> confirm, {c} set build|doors|blocks on|off, {c} rename <name>, {c} disband confirm.\n" +
                $"Clan land, homes and permit passes: /{parcelCmd} help.");
        }

        TextCommandResult OnClanList(TextCommandCallingArgs args)
        {
            string name = args[0] as string;
            var v = string.IsNullOrWhiteSpace(name) ? GetVillageOf(Caller(args).PlayerUID) : GetVillageByName(name);
            if (v == null) return Fail(string.IsNullOrWhiteSpace(name) ? "You are not in a village. Give a village name." : $"No village named {name}.");
            var clans = ClansOf(v).OrderBy(c => c.FoundedUtcTicks).ToList();
            if (clans.Count == 0) return Ok($"{v.Name} has no clans yet. Members can found one with /{clanCmd} found <name>.");
            return Ok($"Clans of {v.Name}:\n" + string.Join("\n", clans.Select(c =>
                $"{c.Name}: head {c.HeadName}, {c.Members.Count} members ({c.Members.Keys.Count(IsOnline)} online), {ParcelsOf(c).Count(x => x.Kind == ParcelKind.Clan)} land parcels")));
        }

        TextCommandResult OnClanInfo(TextCommandCallingArgs args)
        {
            var c = ClanArg(args, 0, out string err);
            return c == null ? Fail(err) : Ok(DescribeClan(c));
        }

        TextCommandResult OnClanRoster(TextCommandCallingArgs args)
        {
            var c = ClanArg(args, 0, out string err);
            if (c == null) return Fail(err);
            var sb = new StringBuilder();
            sb.AppendLine($"{c.Name} clan roster: {c.Members.Count} members, {c.Members.Keys.Count(IsOnline)} online.");
            foreach (var kv in c.SortedMembers.OrderByDescending(kv => IsOnline(kv.Key)).ThenByDescending(kv => kv.Value.Rank))
            {
                var home = ParcelsOf(c).FirstOrDefault(x => x.Kind == ParcelKind.Home && x.OwnerUid == kv.Key);
                sb.AppendLine($"{(IsOnline(kv.Key) ? "● " : "○ ")}{kv.Value.Name}, {ClanRankName(kv.Value.Rank)}, {LastSeenText(kv.Key)}{(home != null ? $", home #{home.Id}" : "")}");
            }
            if (c.Invites.Count > 0 && c.Members.ContainsKey(Caller(args).PlayerUID)) sb.Append("Invited: " + string.Join(", ", c.InviteNames.Values));
            return Ok(sb.ToString().TrimEnd());
        }

        TextCommandResult OnClanFound(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null) return Fail("Clans live inside hidden villages. Join or found a village first (/hv help).");
            if (!v.Approved) return Fail($"{v.Name} is still waiting for admin approval.");
            var cur = GetClanOf(player.PlayerUID);
            if (cur != null) return Fail($"You are already in the {cur.Name} clan. Leave it first.");
            if (Config.MaxClansPerVillage > 0 && ClansOf(v).Count() >= Config.MaxClansPerVillage)
                return Fail($"{v.Name} already has the most clans this server allows ({Config.MaxClansPerVillage}).");
            string name = (args[0] as string)?.Trim();
            string problem = CheckClanName(name);
            if (problem != null) return Fail(problem);
            var c = CreateClan(v, name, player.PlayerUID, player.PlayerName);
            Broadcast(v, $"{player.PlayerName} founded the {c.Name} clan in {v.Name}.");
            return Ok($"You founded the {c.Name} clan and are its head. Invite members with /{clanCmd} invite <player>. Ask the Kage for clan land.");
        }

        TextCommandResult OnClanInvite(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null || !c.IsOfficer(player.PlayerUID)) return Fail("Only a clan head or elder can invite players.");
            var v = GetVillageById(c.VillageId);
            var (uid, name) = FindPlayer(args[0] as string);
            if (uid == null) return Fail($"No player named {args[0]} has played on this server.");
            if (c.Members.ContainsKey(uid)) return Fail($"{name} is already in your clan.");
            var otherVillage = GetVillageOf(uid);
            if (otherVillage != null && otherVillage != v && !Config.ClanInvitesCrossVillages) return Fail($"{name} lives in {otherVillage.Name}; this server only allows clan invites within a village.");

            c.Invites[uid] = Now + TimeSpan.FromHours(Config.InviteExpiryHours).Ticks;
            c.InviteNames[uid] = name;
            string move = otherVillage != null && otherVillage != v ? $" Accepting moves them from {otherVillage.Name} to {v.Name}." : otherVillage == null ? $" Accepting also makes them a member of {v.Name}." : "";
            var target = OnlinePlayer(uid);
            Tell(target, $"{player.PlayerName} invites you to the {c.Name} clan of {v.Name}. Type /{clanCmd} accept {c.Name} or /{clanCmd} decline {c.Name}." + move.Replace("them", "you"));
            return Ok($"Invited {name} to the {c.Name} clan{(target == null ? " (they will see it next time they log in)" : "")}.{move}");
        }

        TextCommandResult OnClanUninvite(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null || !c.IsOfficer(player.PlayerUID)) return Fail("Only a clan head or elder can withdraw invites.");
            var (uid, name) = FindPlayer(args[0] as string);
            if (uid == null || !c.Invites.Remove(uid)) return Fail($"{args[0]} has no invite to your clan.");
            c.InviteNames.Remove(uid);
            return Ok($"Withdrew the clan invite for {name}.");
        }

        Clan FindClanInvite(string uid, string clanName, out string error)
        {
            error = null;
            var invites = data.Clans.Where(x => x.Invites.TryGetValue(uid, out long exp) && exp > Now).ToList();
            if (!string.IsNullOrWhiteSpace(clanName))
            {
                var c = invites.FirstOrDefault(x => x.Name.Equals(clanName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (c == null) error = $"You have no invite from the {clanName} clan.";
                return c;
            }
            if (invites.Count == 0) { error = "You have no clan invites."; return null; }
            if (invites.Count > 1) { error = "You have invites from " + string.Join(", ", invites.Select(x => x.Name)) + ". Name the clan you mean."; return null; }
            return invites[0];
        }

        /// <summary>Moves a player into the clan, changing village if needed. Returns an error, or null on success.</summary>
        string JoinClan(Clan c, string uid, string name, bool admin = false)
        {
            var v = GetVillageById(c.VillageId);
            if (v == null) return "That clan's village no longer exists.";
            var cur = GetClanOf(uid);
            if (cur == c) return $"{name} is already in the {c.Name} clan.";
            if (!admin && BannedUntil(c.Banned, uid) is string cb) return $"{name} was exiled from the {c.Name} clan and can't rejoin until {cb}.";
            if (!admin && BannedUntil(v.Banned, uid) is string vb2) return $"{name} was exiled from {v.Name} and can't rejoin until {vb2}.";
            if (cur != null && cur.HeadUid == uid && cur.Members.Count > 1 && !admin)
                return $"You lead the {cur.Name} clan. Hand it over (/{clanCmd} transfer) before joining another.";
            var curVillage = GetVillageOf(uid);
            if (curVillage != null && curVillage != v)
            {
                if (!Config.ClanInvitesCrossVillages && !admin) return $"You live in {curVillage.Name}; this server only allows clans within a village.";
                if (curVillage.LeaderUid == uid) return $"{name} is Kage of {curVillage.Name} and can't move to another village. Hand over the title first.";
            }

            if (cur != null)
            {
                string msg = DropFromClan(cur, uid);
                if (GetClanById(cur.Id) != null) BroadcastClan(cur, $"{name} has left the {cur.Name} clan." + (msg != null ? " " + msg : ""));
            }
            if (curVillage != null && curVillage != v)
            {
                RemoveMember(curVillage, uid);
                Broadcast(curVillage, $"{name} has moved to {v.Name} to join the {c.Name} clan.");
            }
            if (!v.Members.ContainsKey(uid))
            {
                v.Members[uid] = new VillageMember { Name = name, Rank = VillageRank.Member, JoinedUtcTicks = Now };
                v.Invites.Remove(uid);
                v.InviteNames.Remove(uid);
                lastVillageAt.Remove(uid);
                Broadcast(v, $"{name} has joined {v.Name}.");
            }
            AddClanMember(c, uid, name);
            return null;
        }

        TextCommandResult OnClanAccept(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = FindClanInvite(player.PlayerUID, args[0] as string, out string error);
            if (c == null) return Fail(error);
            string problem = JoinClan(c, player.PlayerUID, player.PlayerName);
            if (problem != null) return Fail(problem);
            BroadcastClan(c, $"{player.PlayerName} has joined the {c.Name} clan.");
            return Ok($"Welcome to the {c.Name} clan.");
        }

        TextCommandResult OnClanDecline(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = FindClanInvite(player.PlayerUID, args[0] as string, out string error);
            if (c == null) return Fail(error);
            c.Invites.Remove(player.PlayerUID);
            c.InviteNames.Remove(player.PlayerUID);
            Tell(OnlinePlayer(c.HeadUid), $"{player.PlayerName} declined the invite to the {c.Name} clan.");
            return Ok($"Declined the invite to the {c.Name} clan.");
        }

        TextCommandResult OnClanLeave(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null) return Fail("You are not in a clan.");
            if (args[0] as string != "confirm")
            {
                bool head = c.HeadUid == player.PlayerUID;
                return Fail($"Type /{clanCmd} leave confirm to leave the {c.Name} clan. Your home on clan land goes back to the clan." +
                    (head ? (c.Members.Count > 1 ? " The longest-serving elder becomes clan head." : " You are the last member, so the clan dissolves and its land returns to the village.") : ""));
            }
            string msg = DropFromClan(c, player.PlayerUID);
            if (GetClanById(c.Id) != null) BroadcastClan(c, $"{player.PlayerName} has left the {c.Name} clan." + (msg != null ? " " + msg : ""));
            return Ok($"You left the {c.Name} clan.");
        }

        TextCommandResult OnClanKick(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null || !c.IsOfficer(player.PlayerUID)) return Fail("Only a clan head or elder can remove members.");
            var (uid, m) = FindClanMember(c, args[0] as string);
            if (uid == null) return Fail($"{args[0]} is not in your clan.");
            if (uid == player.PlayerUID) return Fail($"Use /{clanCmd} leave to leave.");
            if (m.Rank >= c.RankOf(player.PlayerUID)) return Fail($"You can't remove {m.Name}: only the clan head can remove elders.");
            DropFromClan(c, uid);
            Tell(OnlinePlayer(uid), $"You were removed from the {c.Name} clan by {player.PlayerName}. You stay in the village.");
            BroadcastClan(c, $"{m.Name} was removed from the {c.Name} clan.");
            return Ok($"Removed {m.Name}.");
        }

        TextCommandResult OnClanPromote(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null || c.HeadUid != player.PlayerUID) return Fail("Only the clan head can appoint elders.");
            var (uid, m) = FindClanMember(c, args[0] as string);
            if (uid == null) return Fail($"{args[0]} is not in your clan.");
            if (m.Rank != ClanRank.Member) return Fail($"{m.Name} is already {ClanRankName(m.Rank)}.");
            m.Rank = ClanRank.Elder;
            MarkDirty(GetVillageById(c.VillageId));
            BroadcastClan(c, $"{m.Name} is now an elder of the {c.Name} clan.");
            return Ok($"{m.Name} is now an elder.");
        }

        TextCommandResult OnClanDemote(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null || c.HeadUid != player.PlayerUID) return Fail("Only the clan head can demote elders.");
            var (uid, m) = FindClanMember(c, args[0] as string);
            if (uid == null) return Fail($"{args[0]} is not in your clan.");
            if (m.Rank != ClanRank.Elder) return Fail($"{m.Name} is not an elder.");
            m.Rank = ClanRank.Member;
            MarkDirty(GetVillageById(c.VillageId));
            Tell(OnlinePlayer(uid), $"You are no longer an elder of the {c.Name} clan.");
            return Ok($"{m.Name} is now a regular member.");
        }

        TextCommandResult OnClanTransfer(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null || c.HeadUid != player.PlayerUID) return Fail("Only the clan head can hand over leadership.");
            var (uid, m) = FindClanMember(c, args[0] as string);
            if (uid == null) return Fail($"{args[0]} is not in your clan.");
            if (uid == player.PlayerUID) return Fail("You already lead the clan.");
            if (args[1] as string != "confirm") return Fail($"Type /{clanCmd} transfer {m.Name} confirm to make {m.Name} head of the {c.Name} clan. You will become an elder.");
            SetClanHead(c, uid);
            BroadcastClan(c, $"{player.PlayerName} has passed leadership of the {c.Name} clan to {m.Name}.");
            return Ok($"{m.Name} now leads the clan. You are an elder.");
        }

        bool ApplyClanRule(Clan c, string rule, bool on, out string what)
        {
            switch (rule)
            {
                case "build": c.MembersCanBuild = on; what = on ? "Every clan member can build on clan land." : "Only the clan head and elders can build on clan land (owners still build in their homes)."; break;
                case "doors": c.VillagersUseDoors = on; what = on ? "Villagers can open doors on clan land." : "Only clan members can open doors on clan land."; break;
                case "blocks": c.VillagersUseBlocks = on; what = on ? "Villagers can use blocks on clan land." : "Only clan members can use blocks on clan land."; break;
                default: what = "Rule must be build, doors or blocks."; return false;
            }
            MarkDirty(GetVillageById(c.VillageId));
            return true;
        }

        TextCommandResult OnClanSet(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null || c.HeadUid != player.PlayerUID) return Fail("Only the clan head can change clan rules.");
            string setting = (args[1] as string)?.ToLowerInvariant();
            if (setting != "on" && setting != "off") return Fail("Use on or off.");
            return ApplyClanRule(c, (args[0] as string)?.ToLowerInvariant(), setting == "on", out string what) ? Ok(what) : Fail(what);
        }

        TextCommandResult OnClanRename(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null || c.HeadUid != player.PlayerUID) return Fail("Only the clan head can rename the clan.");
            string name = (args[0] as string)?.Trim();
            string problem = CheckClanName(name, c);
            if (problem != null) return Fail(problem);
            string old = c.Name;
            c.Name = name;
            MarkDirty(GetVillageById(c.VillageId));
            BroadcastClan(c, $"The {old} clan is now called the {c.Name} clan.");
            return Ok($"Renamed to {c.Name}.");
        }

        TextCommandResult OnClanDisband(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null || c.HeadUid != player.PlayerUID) return Fail("Only the clan head can disband the clan.");
            if (args[0] as string != "confirm")
                return Fail($"Type /{clanCmd} disband confirm to dissolve the {c.Name} clan. Its {ParcelsOf(c).Count()} parcels, homes included, go back to the village.");
            BroadcastClan(c, $"The {c.Name} clan has been disbanded by {player.PlayerName}.");
            DeleteClan(c);
            return Ok("Clan disbanded.");
        }

        // ================= Parcel commands =================

        TextCommandResult OnParcelHelp(TextCommandCallingArgs args)
        {
            string p = "/" + parcelCmd;
            return Ok("Parcels:\n" +
                $"Select land: stand on a corner, {p} corner1, walk to the opposite corner, {p} corner2 (or {p} square <size>). Parcels span the full world height.\n" +
                $"Kage/Advisors: {p} grantclan <clan>. Clan head: {p} granthome <player>. Either: {p} communal <name> for a shared building.\n" +
                $"{p} here | list | show [id] to look around. Standing in a parcel: {p} revoke confirm, {p} rename <name>, {p} doors on|off, {p} guest add|remove <player> (your home).\n" +
                $"Permit passes: craft blank passes from parchment, hold one with an ink and quill in your inventory and stand in a communal parcel: {p} pass [days]. {p} revokepasses invalidates them all.");
        }

        TextCommandResult OnCorner(TextCommandCallingArgs args, int which)
        {
            var player = Caller(args);
            var pos = player.Entity.Pos.AsBlockPos;
            if (!selections.TryGetValue(player.PlayerUID, out var sel)) selections[player.PlayerUID] = sel = new ParcelSelection();
            if (which == 1) sel.A = pos; else sel.B = pos;
            if (sel.A != null && sel.B != null && Selection(player, out var r, out _))
            {
                Highlight(player, r, true);
                return Ok($"Corner {which} set. Selection is {r.SizeX} x {r.SizeZ} blocks.");
            }
            return Ok($"Corner {which} set at {MapCoords(pos.X, pos.Z)}. Now set corner {(which == 1 ? 2 : 1)}.");
        }

        TextCommandResult OnSquare(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            int sx = (int)args[0], sz = (int)args[1];
            if (sz <= 0) sz = sx;
            if (sx < 1 || sz < 1 || sx > Config.MaxVillageSize || sz > Config.MaxVillageSize) return Fail("Size must be a positive number of blocks.");
            var pos = player.Entity.Pos.AsBlockPos;
            int minX = pos.X - sx / 2, minZ = pos.Z - sz / 2;
            selections[player.PlayerUID] = new ParcelSelection { A = new BlockPos(minX, pos.Y, minZ), B = new BlockPos(minX + sx - 1, pos.Y, minZ + sz - 1) };
            Selection(player, out var r, out _);
            Highlight(player, r, true);
            return Ok($"Selected {sx} x {sz} blocks centred on you.");
        }

        TextCommandResult OnSelClear(TextCommandCallingArgs args)
        {
            ClearSelection(Caller(args));
            return Ok("Selection cleared.");
        }

        TextCommandResult OnParcelHere(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var pos = player.Entity.Pos;
            var v = GetVillageAt(pos.X, pos.Z);
            if (v == null) return Ok("You are not on any village's land.");
            var p = ParcelHere(player);
            if (p == null) return Ok($"You are on the common land of {v.Name}, outside any parcel.");
            var bp = pos.AsBlockPos;
            bool build = sapi.World.Claims.TestAccess(player, bp, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted;
            bool use = sapi.World.Claims.TestAccess(player, bp, EnumBlockAccessFlags.Use) == EnumWorldAccessResponse.Granted;
            return Ok(DescribeParcel(p) + $"\nYou {(build ? "may" : "may not")} build here and {(use ? "may" : "may not")} use blocks here.");
        }

        TextCommandResult OnParcelList(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null) return Fail("You are not in a village.");
            string word = args[0] as string;
            IEnumerable<Parcel> list = ParcelsOf(v);
            if (word == "clan")
            {
                var c = GetClanOf(player.PlayerUID);
                if (c == null) return Fail("You are not in a clan.");
                list = ParcelsOf(c);
            }
            var items = list.OrderBy(x => x.ParentId == 0 ? x.Id : x.ParentId).ThenBy(x => x.ParentId).ThenBy(x => x.Id).ToList();
            if (items.Count == 0) return Ok($"{v.Name} has no parcels yet.");
            return Ok($"Parcels of {v.Name}:\n" + string.Join("\n", items.Select(x =>
                $"{(x.ParentId != 0 ? "   " : "")}#{x.Id} {ParcelLabel(x)}, {x.SizeX} x {x.SizeZ} at {MapCoords(x.CenterX, x.CenterZ)}")));
        }

        TextCommandResult OnParcelShow(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            int id = (int)args[0];
            var p = id > 0 ? GetParcelById(id) : ParcelHere(player);
            if (p == null) return Fail(id > 0 ? $"No parcel #{id}." : "You are not standing in a parcel.");
            Highlight(player, p.Rect, true);
            return Ok($"Showing {ParcelLabel(p)} (#{p.Id}). /{parcelCmd} clear hides it.");
        }

        /// <summary>Common checks for a new clan parcel; returns an error or null.</summary>
        string TryGrantClan(IServerPlayer player, Clan c, ParcelRect r, bool admin, out Parcel made)
        {
            made = null;
            var v = GetVillageById(c.VillageId);
            if (v == null || !v.Approved) return "That clan's village has no protected land.";
            if (!admin)
            {
                var mine = GetVillageOf(player.PlayerUID);
                if (mine != v || !v.IsOfficer(player.PlayerUID)) return $"Only the Kage and Advisors of {v.Name} can grant land to its clans.";
            }
            if (Config.MaxParcelsPerClan > 0 && ParcelsOf(c).Count(x => x.Kind == ParcelKind.Clan) >= Config.MaxParcelsPerClan)
                return $"The {c.Name} clan already holds {Config.MaxParcelsPerClan} parcels of land, the most this server allows.";
            string problem = CheckParcelSite(v, r, ParcelKind.Clan, null, Config.MaxClanParcelSize);
            if (problem != null) return problem;
            made = AddParcel(v, ParcelKind.Clan, r, c.Id, 0, c.Name + " clan land", null, null, player?.PlayerName ?? "an admin");
            BroadcastClan(c, $"{player?.PlayerName ?? "An admin"} granted the {c.Name} clan {r.SizeX} x {r.SizeZ} blocks of land at {MapCoords(made.CenterX, made.CenterZ)}.");
            return null;
        }

        TextCommandResult OnGrantClan(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanByName(args[0] as string);
            if (c == null) return Fail($"No clan named {args[0]}.");
            if (!Selection(player, out var r, out string err)) return Fail(err);
            string problem = TryGrantClan(player, c, r, false, out var made);
            if (problem != null) { Highlight(player, r, false); return Fail(problem); }
            ClearSelection(player);
            return Ok($"Granted parcel #{made.Id} ({r.SizeX} x {r.SizeZ}) to the {c.Name} clan.");
        }

        string TryGrantHome(IServerPlayer player, Clan c, string uid, string name, ParcelRect r, bool admin, out Parcel made)
        {
            made = null;
            var v = GetVillageById(c.VillageId);
            if (!admin && c.HeadUid != player.PlayerUID) return "Only the clan head can grant homes.";
            if (!c.Members.ContainsKey(uid)) return $"{name} is not in the {c.Name} clan.";
            int owned = data.Parcels.Count(x => x.Kind == ParcelKind.Home && x.OwnerUid == uid);
            if (owned >= Config.MaxHomesPerPlayer) return $"{name} already has {(owned == 1 ? "a home" : owned + " homes")}. Revoke it first (stand in it: /{parcelCmd} revoke confirm).";
            var parent = ClanParcelContaining(c, r);
            if (parent == null) return $"A home must lie fully inside one parcel of {c.Name} clan land.";
            string problem = CheckParcelSite(v, r, ParcelKind.Home, parent, Config.MaxHomeSize);
            if (problem != null) return problem;
            made = AddParcel(v, ParcelKind.Home, r, c.Id, parent.Id, null, uid, name, player?.PlayerName ?? "an admin");
            Tell(OnlinePlayer(uid), $"{player?.PlayerName ?? "An admin"} granted you a {r.SizeX} x {r.SizeZ} home at {MapCoords(made.CenterX, made.CenterZ)}. Only you and your guests may build there (/{parcelCmd} guest add <player>).");
            return null;
        }

        TextCommandResult OnGrantHome(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null) return Fail("You are not in a clan.");
            var (uid, m) = FindClanMember(c, args[0] as string);
            if (uid == null) return Fail($"{args[0]} is not in your clan.");
            if (!Selection(player, out var r, out string err)) return Fail(err);
            string problem = TryGrantHome(player, c, uid, m.Name, r, false, out var made);
            if (problem != null) { Highlight(player, r, false); return Fail(problem); }
            ClearSelection(player);
            return Ok($"Granted home #{made.Id} ({r.SizeX} x {r.SizeZ}) to {m.Name}.");
        }

        string TryMakeCommunal(IServerPlayer player, Village v, ParcelRect r, string name, bool admin, out Parcel made)
        {
            made = null;
            if (string.IsNullOrWhiteSpace(name) || name.Length < 3 || name.Length > 40 || name.Contains('[') || name.Contains(']'))
                return "Give the building a name of 3 to 40 characters, without [ or ].";
            // On clan land the clan owns it; elsewhere in the village the village does.
            var parent = ParcelsOf(v).FirstOrDefault(x => x.Kind == ParcelKind.Clan && r.Intersects(x.Rect));
            Clan c = parent != null ? GetClanById(parent.ClanId) : null;
            if (parent != null)
            {
                if (!r.Inside(parent.Rect)) return $"The selection crosses the border of {ParcelLabel(parent)}. Keep it fully inside or fully outside.";
                if (!admin && (c == null || !c.IsOfficer(player.PlayerUID))) return $"Only the head and elders of the {c?.Name} clan can make communal buildings on its land.";
            }
            else if (!admin && (GetVillageOf(player.PlayerUID) != v || !v.IsOfficer(player.PlayerUID)))
                return $"Only the Kage and Advisors of {v.Name} can make village communal buildings.";
            string problem = CheckParcelSite(v, r, ParcelKind.Communal, parent, Config.MaxCommunalSize);
            if (problem != null) return problem;
            made = AddParcel(v, ParcelKind.Communal, r, c?.Id ?? 0, parent?.Id ?? 0, name.Trim(), null, null, player?.PlayerName ?? "an admin");
            return null;
        }

        TextCommandResult OnMakeCommunal(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            if (!Selection(player, out var r, out string err)) return Fail(err);
            var v = GetVillageAt(r.MinX, r.MinZ);
            if (v == null) return Fail("The selection is not on village land.");
            string problem = TryMakeCommunal(player, v, r, args[0] as string, false, out var made);
            if (problem != null) { Highlight(player, r, false); return Fail(problem); }
            ClearSelection(player);
            return Ok($"{made.Name} (#{made.Id}) is now a communal building of {(made.ClanId == 0 ? v.Name : "the " + GetClanById(made.ClanId)?.Name + " clan")}. Members may use it; others need a permit pass (/{parcelCmd} pass).");
        }

        /// <summary>Whether the player may manage this parcel (revoke, rename, doors, passes).</summary>
        bool CanManage(IServerPlayer player, Parcel p, bool forRevoke = false)
        {
            string uid = player.PlayerUID;
            var v = GetVillageById(p.VillageId);
            var c = p.ClanId != 0 ? GetClanById(p.ClanId) : null;
            switch (p.Kind)
            {
                case ParcelKind.Clan: return v != null && v.IsOfficer(uid);
                case ParcelKind.Home: return p.OwnerUid == uid || (forRevoke && c?.HeadUid == uid);
                default: return c == null ? v != null && v.IsOfficer(uid) : c.IsOfficer(uid);
            }
        }

        TextCommandResult OnParcelRevoke(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var p = ParcelHere(player);
            if (p == null) return Fail("Stand in the parcel you want to take back.");
            if (!CanManage(player, p, forRevoke: true)) return Fail($"You can't take back {ParcelLabel(p)}.");
            if (args[0] as string != "confirm")
            {
                int inner = ChildrenOf(p).Count();
                return Fail($"Type /{parcelCmd} revoke confirm to take back {ParcelLabel(p)} (#{p.Id}).{(inner > 0 ? $" The {inner} parcels inside it go too." : "")} Buildings stay, but lose this parcel's protection.");
            }
            string label = ParcelLabel(p);
            if (p.Kind == ParcelKind.Home && p.OwnerUid != player.PlayerUID) Tell(OnlinePlayer(p.OwnerUid), $"{player.PlayerName} took back your home (#{p.Id}).");
            if (p.Kind == ParcelKind.Clan && GetClanById(p.ClanId) is Clan c) BroadcastClan(c, $"{player.PlayerName} took back {label} (#{p.Id}).");
            DeleteParcel(p);
            return Ok($"{label} (#{p.Id}) is no longer a parcel.");
        }

        TextCommandResult OnParcelRename(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var p = ParcelHere(player);
            if (p == null || p.Kind != ParcelKind.Communal) return Fail("Stand in a communal parcel to rename it.");
            if (!CanManage(player, p)) return Fail($"You can't rename {p.Name}.");
            string name = (args[0] as string)?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length < 3 || name.Length > 40 || name.Contains('[') || name.Contains(']'))
                return Fail("Names must be 3 to 40 characters, without [ or ].");
            p.Name = name;
            MarkDirty(GetVillageById(p.VillageId));
            return Ok($"Renamed to {name}. Passes already issued keep working.");
        }

        TextCommandResult OnParcelGuest(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var p = ParcelHere(player);
            if (p == null || p.Kind != ParcelKind.Home || p.OwnerUid != player.PlayerUID) return Fail("Stand in your home to manage its guests.");
            string mode = (args[0] as string)?.ToLowerInvariant();
            var (uid, name) = FindPlayer(args[1] as string);
            if (uid == null) return Fail($"No player named {args[1]} has played on this server.");
            if (uid == player.PlayerUID) return Fail("It's your home already.");
            if (mode == "add")
            {
                p.Guests[uid] = name;
                MarkDirty(GetVillageById(p.VillageId));
                Tell(OnlinePlayer(uid), $"{player.PlayerName} made you a guest of their home: you may build and use blocks there.");
                return Ok($"{name} may now build and use blocks in your home.");
            }
            if (mode == "remove")
            {
                if (!p.Guests.Remove(uid)) return Fail($"{name} is not a guest of your home.");
                MarkDirty(GetVillageById(p.VillageId));
                return Ok($"{name} is no longer a guest of your home.");
            }
            return Fail("Use add or remove.");
        }

        TextCommandResult OnParcelDoors(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var p = ParcelHere(player);
            if (p == null || p.Kind == ParcelKind.Clan) return Fail($"Stand in a home or communal parcel. Doors on clan land are a clan rule (/{clanCmd} set doors).");
            if (!CanManage(player, p)) return Fail($"You can't change the doors of {ParcelLabel(p)}.");
            string setting = (args[0] as string)?.ToLowerInvariant();
            if (setting != "on" && setting != "off") return Fail("Use on or off.");
            p.DoorsOpen = setting == "on";
            MarkDirty(GetVillageById(p.VillageId));
            return Ok(p.DoorsOpen ? $"Anyone may open doors in {ParcelLabel(p)}." : $"Doors in {ParcelLabel(p)} are closed to outsiders{(p.Kind == ParcelKind.Communal ? " without a pass" : "")}.");
        }

        static bool IsWritingTool(ItemStack s)
            => s?.Collectible?.Attributes?["writingTool"].AsBool(false) == true || s?.Collectible?.Code?.Path == "inkandquill";

        bool HasWritingTool(IServerPlayer sp)
        {
            foreach (string inv in new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName })
            {
                var inventory = sp.InventoryManager?.GetOwnInventory(inv);
                if (inventory == null) continue;
                foreach (var slot in inventory) if (IsWritingTool(slot?.Itemstack)) return true;
            }
            return false;
        }

        ItemStack MakePass(Parcel p, string issuer, int days)
        {
            var item = sapi.World.GetItem(new AssetLocation("shinobiarts", PermitPassSystem.IssuedCode));
            if (item == null) return null;
            var stack = new ItemStack(item);
            PermitPassSystem.Stamp(stack, p, ParcelLabel(p), GetVillageById(p.VillageId)?.Name, issuer, days);
            return stack;
        }

        TextCommandResult OnIssuePass(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var p = ParcelHere(player);
            if (p == null || p.Kind != ParcelKind.Communal) return Fail("Stand in the communal parcel the pass is for.");
            if (!CanManage(player, p)) return Fail(p.ClanId == 0 ? "Only the Kage and Advisors can issue passes for village buildings." : "Only the clan head and elders can issue passes for clan buildings.");
            int days = (int)args[0];
            if (days < 0) return Fail("Days must be 0 (no expiry) or more.");
            if (Config.MaxPassDays > 0 && (days == 0 || days > Config.MaxPassDays)) return Fail($"Passes on this server last at most {Config.MaxPassDays} days. Give a number of days.");
            var slot = player.Entity.RightHandItemSlot;
            if (slot?.Itemstack?.Collectible?.Code?.Domain != "shinobiarts" || slot.Itemstack.Collectible.Code.Path != PermitPassSystem.BlankCode)
                return Fail("Hold a blank permit pass in your hand. Craft them from parchment.");
            if (!HasWritingTool(player)) return Fail("You need an ink and quill in your inventory.");
            var stack = MakePass(p, player.PlayerName, days);
            if (stack == null) return Fail("The permit pass item is missing.");
            slot.TakeOut(1);
            slot.MarkDirty();
            if (!player.InventoryManager.TryGiveItemstack(stack, true)) sapi.World.SpawnItemEntity(stack, player.Entity.Pos.XYZ);
            return Ok($"Issued a permit pass for {ParcelLabel(p)}{(days > 0 ? $", valid {days} days" : "")}. Whoever carries it may open its doors and use its blocks.");
        }

        TextCommandResult OnRevokePasses(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var p = ParcelHere(player);
            if (p == null || p.Kind != ParcelKind.Communal) return Fail("Stand in the communal parcel whose passes you want to cancel.");
            if (!CanManage(player, p)) return Fail("You can't cancel passes for this building.");
            p.PassSerial++;
            MarkDirty(GetVillageById(p.VillageId));
            return Ok($"Every permit pass issued so far for {ParcelLabel(p)} is now invalid.");
        }

        // ================= Admin =================

        TextCommandResult OnAdminClans(TextCommandCallingArgs args)
        {
            string name = args[0] as string;
            IEnumerable<Clan> list = data.Clans;
            if (!string.IsNullOrWhiteSpace(name))
            {
                var v = GetVillageByName(name);
                if (v == null) return Fail($"No village named {name}.");
                list = ClansOf(v);
            }
            var items = list.ToList();
            if (items.Count == 0) return Ok("No clans.");
            return Ok(string.Join("\n", items.Select(c => $"{c.Name} ({GetVillageById(c.VillageId)?.Name}): head {c.HeadName}, {c.Members.Count} members, {ParcelsOf(c).Count()} parcels{(c.Heritage != null ? ", heritage " + c.Heritage : "")}")));
        }

        TextCommandResult OnAdminClanFound(TextCommandCallingArgs args)
        {
            var (uid, name) = FindPlayer(args[0] as string);
            if (uid == null) return Fail($"No player named {args[0]} has played on this server.");
            var v = GetVillageOf(uid);
            if (v == null) return Fail($"{name} is not in a village.");
            if (GetClanOf(uid) is Clan cur) return Fail($"{name} is in the {cur.Name} clan already.");
            string cname = (args[1] as string)?.Trim();
            string problem = CheckClanName(cname);
            if (problem != null) return Fail(problem);
            var c = CreateClan(v, cname, uid, name);
            return Ok($"Founded the {c.Name} clan in {v.Name} with {name} as head.");
        }

        TextCommandResult OnAdminClanDelete(TextCommandCallingArgs args)
        {
            var c = GetClanByName(args[0] as string);
            if (c == null) return Fail($"No clan named {args[0]}.");
            BroadcastClan(c, $"The {c.Name} clan has been removed by an admin.");
            DeleteClan(c);
            return Ok($"Deleted the {c.Name} clan.");
        }

        TextCommandResult OnAdminClanAdd(TextCommandCallingArgs args)
        {
            var (uid, name) = FindPlayer(args[0] as string);
            if (uid == null) return Fail($"No player named {args[0]} has played on this server.");
            var c = GetClanByName(args[1] as string);
            if (c == null) return Fail($"No clan named {args[1]}.");
            string problem = JoinClan(c, uid, name, admin: true);
            if (problem != null) return Fail(problem);
            BroadcastClan(c, $"{name} has joined the {c.Name} clan.");
            return Ok($"Added {name} to the {c.Name} clan.");
        }

        TextCommandResult OnAdminClanRemove(TextCommandCallingArgs args)
        {
            var (uid, name) = FindPlayer(args[0] as string);
            var c = uid == null ? null : GetClanOf(uid);
            if (c == null) return Fail($"{args[0]} is not in a clan.");
            string msg = DropFromClan(c, uid);
            Tell(OnlinePlayer(uid), $"An admin removed you from the {c.Name} clan.");
            return Ok($"Removed {name} from the {c.Name} clan.{(msg != null ? " " + msg : "")}{(GetClanById(c.Id) == null ? " The clan had nobody left and was dissolved." : "")}");
        }

        TextCommandResult OnAdminClanHead(TextCommandCallingArgs args)
        {
            var (uid, name) = FindPlayer(args[0] as string);
            var c = uid == null ? null : GetClanOf(uid);
            if (c == null) return Fail($"{args[0]} is not in a clan. Add them first with /hvadmin clanadd.");
            SetClanHead(c, uid);
            BroadcastClan(c, $"An admin has made {name} head of the {c.Name} clan.");
            return Ok($"{name} now leads the {c.Name} clan.");
        }

        TextCommandResult OnAdminClanHeritage(TextCommandCallingArgs args)
        {
            var c = GetClanByName(args[1] as string);
            if (c == null) return Fail($"No clan named {args[1]}.");
            string code = (args[0] as string)?.ToLowerInvariant();
            if (code == "none") { c.Heritage = null; return Ok($"The {c.Name} clan has no heritage link."); }
            if (!ClanHooks.Known.Any(k => k.Code == code)) return Fail("Heritage must be one of: " + string.Join(", ", ClanHooks.Known.Select(k => k.Code)) + ", or none.");
            c.Heritage = code;
            return Ok($"The {c.Name} clan is now linked to the {ClanHooks.NameOf(code)} bloodline (shown in /{clanCmd} info).");
        }

        TextCommandResult OnAdminParcels(TextCommandCallingArgs args)
        {
            string name = args[0] as string;
            IEnumerable<Parcel> list = data.Parcels;
            if (!string.IsNullOrWhiteSpace(name))
            {
                var v = GetVillageByName(name);
                if (v == null) return Fail($"No village named {name}.");
                list = ParcelsOf(v);
            }
            var items = list.OrderBy(x => x.Id).ToList();
            if (items.Count == 0) return Ok("No parcels.");
            return Ok(string.Join("\n", items.Select(x => $"#{x.Id} {x.Kind} {ParcelLabel(x)} in {GetVillageById(x.VillageId)?.Name}, {x.SizeX} x {x.SizeZ} at {MapCoords(x.CenterX, x.CenterZ)}{(x.ParentId != 0 ? $", inside #{x.ParentId}" : "")}")));
        }

        TextCommandResult OnAdminParcelInfo(TextCommandCallingArgs args)
        {
            var p = GetParcelById((int)args[0]);
            if (p == null) return Fail($"No parcel #{args[0]}.");
            var sb = new StringBuilder(DescribeParcel(p));
            if (liveClaims.TryGetValue(p.VillageId, out var set) && set.TryGetValue("p" + p.Id, out var claim))
            {
                sb.Append($"\nClaim: {claim.Areas.Count} areas, outsiders doors {claim.AllowTraverseEveryone}, outsiders use {claim.AllowUseEveryone}. Permits: ");
                sb.Append(string.Join(", ", claim.PermittedPlayerUids.Select(kv => $"{(claim.PermittedPlayerLastKnownPlayerName.TryGetValue(kv.Key, out var n) ? n : kv.Key)}={kv.Value}")));
            }
            else sb.Append("\nNo live claim (village not approved, or not synced yet).");
            return Ok(sb.ToString());
        }

        TextCommandResult OnAdminParcelDelete(TextCommandCallingArgs args)
        {
            var p = GetParcelById((int)args[0]);
            if (p == null) return Fail($"No parcel #{args[0]}.");
            string label = ParcelLabel(p);
            DeleteParcel(p);
            return Ok($"Deleted {label} (#{p.Id}).");
        }

        TextCommandResult OnAdminGrantClan(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            if (player == null) return Fail("Run this in game: it uses your selection.");
            var c = GetClanByName(args[0] as string);
            if (c == null) return Fail($"No clan named {args[0]}.");
            if (!Selection(player, out var r, out string err)) return Fail(err);
            string problem = TryGrantClan(player, c, r, true, out var made);
            if (problem != null) { Highlight(player, r, false); return Fail(problem); }
            ClearSelection(player);
            return Ok($"Granted parcel #{made.Id} to the {c.Name} clan.");
        }

        TextCommandResult OnAdminGrantHome(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            if (player == null) return Fail("Run this in game: it uses your selection.");
            var (uid, name) = FindPlayer(args[0] as string);
            var c = uid == null ? null : GetClanOf(uid);
            if (c == null) return Fail($"{args[0]} is not in a clan.");
            if (!Selection(player, out var r, out string err)) return Fail(err);
            string problem = TryGrantHome(player, c, uid, name, r, true, out var made);
            if (problem != null) { Highlight(player, r, false); return Fail(problem); }
            ClearSelection(player);
            return Ok($"Granted home #{made.Id} to {name}.");
        }

        TextCommandResult OnAdminCommunal(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            if (player == null) return Fail("Run this in game: it uses your selection.");
            if (!Selection(player, out var r, out string err)) return Fail(err);
            var v = GetVillageAt(r.MinX, r.MinZ);
            if (v == null) return Fail("The selection is not on village land.");
            string problem = TryMakeCommunal(player, v, r, args[0] as string, true, out var made);
            if (problem != null) { Highlight(player, r, false); return Fail(problem); }
            ClearSelection(player);
            return Ok($"Made {made.Name} (#{made.Id}) a communal parcel.");
        }

        TextCommandResult OnAdminGivePass(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            if (player == null) return Fail("Run this in game.");
            var p = GetParcelById((int)args[0]);
            if (p == null || p.Kind != ParcelKind.Communal) return Fail($"#{args[0]} is not a communal parcel.");
            var stack = MakePass(p, player.PlayerName + " (admin)", Math.Max(0, (int)args[1]));
            if (stack == null) return Fail("The permit pass item is missing.");
            if (!player.InventoryManager.TryGiveItemstack(stack, true)) sapi.World.SpawnItemEntity(stack, player.Entity.Pos.XYZ);
            return Ok($"Gave you a permit pass for {ParcelLabel(p)}.");
        }

        TextCommandResult OnAdminRevokePasses(TextCommandCallingArgs args)
        {
            var p = GetParcelById((int)args[0]);
            if (p == null || p.Kind != ParcelKind.Communal) return Fail($"#{args[0]} is not a communal parcel.");
            p.PassSerial++;
            MarkDirty(GetVillageById(p.VillageId));
            return Ok($"All passes for {ParcelLabel(p)} are now invalid.");
        }

        TextCommandResult OnAdminAccess(TextCommandCallingArgs args)
        {
            var me = Caller(args);
            if (me == null) return Fail("Run this in game: it tests at your position.");
            var target = sapi.World.AllOnlinePlayers.FirstOrDefault(x => x.PlayerName.Equals(args[0] as string, StringComparison.OrdinalIgnoreCase));
            if (target == null) return Fail($"{args[0]} must be online to test their access.");
            var pos = me.Entity.Pos.AsBlockPos;
            var claim = sapi.World.Claims.Get(pos)?.FirstOrDefault();
            string Res(EnumBlockAccessFlags f) => sapi.World.Claims.TestAccess(target, pos, f).ToString();
            return Ok($"At {MapCoords(pos.X, pos.Z)} ({(claim != null ? claim.Description : "no claim")}):\n{target.PlayerName}: build {Res(EnumBlockAccessFlags.BuildOrBreak)}, use {Res(EnumBlockAccessFlags.Use)}. (Doors use the Traverse permission: Use or doors rule.)");
        }

        TextCommandResult OnAdminLastSeen(TextCommandCallingArgs args)
        {
            var (uid, name) = FindPlayer(args[0] as string);
            if (uid == null) return Fail($"No player named {args[0]} has played on this server.");
            if (IsOnline(uid)) return Fail($"{name} is online; their last-seen time updates every 30 seconds. Test this while they are offline.");
            int days = Math.Max(0, (int)args[1]);
            data.LastSeen[uid] = Now - TimeSpan.FromDays(days).Ticks;
            foreach (var v in data.Villages.Where(v => v.LeaderUid == uid)) CheckSuccession(v);
            return Ok($"{name} now counts as last seen {days} days ago. Kage votes open on the next check (within 30 seconds).");
        }
    }
}
