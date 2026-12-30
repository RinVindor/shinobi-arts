using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Village Hall, server side: join requests, motions (no confidence, exile, rule change), clan head
    /// succession votes, household ranks for homes, an activity log, and the snapshot/action channel for the window.
    /// Buttons in the window run the same chat commands a player could type (only /hv, /clan, /parcel, /team and /ally), so every
    /// permission check lives in one place.
    /// </summary>
    public partial class VillageSystem
    {
        public const string HallChannel = "shinobiarts-villagehall";

        IServerNetworkChannel hallChannel;
        TeamSystem teams;
        /// <summary>Players with the Village Hall open.</summary>
        readonly HashSet<string> hallWatchers = new();
        bool hallDirty;
        int hallTicks;

        /// <summary>Set while /parcel at &lt;id&gt; runs a parcel command, so "the parcel you stand in" means that parcel.</summary>
        Parcel parcelOverride;

        /// <summary>Sends everyone who has the window open a fresh snapshot within a second.</summary>
        internal void RefreshHall() => hallDirty = true;

        void StartHall(ICoreServerAPI api)
        {
            teams = api.ModLoader.GetModSystem<TeamSystem>();
            hallChannel = api.Network.RegisterChannel(HallChannel)
                .RegisterMessageType<HallOpenPacket>()
                .RegisterMessageType<HallActionPacket>()
                .RegisterMessageType<HallResultPacket>()
                .RegisterMessageType<HallSnapshot>()
                .SetMessageHandler<HallOpenPacket>(OnHallOpen)
                .SetMessageHandler<HallActionPacket>(OnHallAction);
            api.Event.RegisterGameTickListener(_ => HallTick(), 1000);
            RegisterHallCommands(api);
            RegisterFakeCommands(api);
        }

        // ================= Helpers =================

        static string DateText(long ticks) => new DateTime(ticks, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd");

        /// <summary>When an exile ends, as text, or null when the player is not banned.</summary>
        string BannedUntil(Dictionary<string, long> banned, string uid)
        {
            if (banned == null || uid == null || !banned.TryGetValue(uid, out long until)) return null;
            if (until <= Now) { banned.Remove(uid); return null; }
            return DateText(until);
        }

        void AddLog(List<LogEntry> log, string text)
        {
            if (log == null || string.IsNullOrWhiteSpace(text) || Config.ActivityLogSize <= 0) return;
            log.Add(new LogEntry { Ticks = Now, Text = text });
            while (log.Count > Config.ActivityLogSize) log.RemoveAt(0);
            hallDirty = true;
        }

        static string ClosesText(long openedTicks, int days)
        {
            var left = TimeSpan.FromTicks(openedTicks + TimeSpan.FromDays(days).Ticks - DateTime.UtcNow.Ticks);
            if (left.TotalMinutes < 1) return "closing now";
            if (left.TotalHours < 2) return $"closes in {(int)Math.Max(1, left.TotalMinutes)} minutes";
            if (left.TotalDays < 2) return $"closes in {(int)left.TotalHours} hours";
            return $"closes in {(int)left.TotalDays} days";
        }

        List<string> ClanVoters(Clan c) => c.Members.Keys.Where(uid => uid != c.HeadUid).ToList();

        /// <summary>Who may open a village motion: the Kage, Advisors and clan heads.</summary>
        bool CanStartVillageMotion(Village v, string uid) => v.IsOfficer(uid) || ClansOf(v).Any(c => c.HeadUid == uid);

        // ================= Ticks =================

        void SlowTickHall(Village v, long now)
        {
            foreach (var uid in v.RequestTimes.Where(kv => now - kv.Value > TimeSpan.FromHours(Config.JoinRequestHours).Ticks).Select(kv => kv.Key).ToList())
            {
                v.RequestTimes.Remove(uid);
                v.Requests.Remove(uid);
            }
            foreach (var uid in v.Banned.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList()) v.Banned.Remove(uid);
            foreach (var m in v.Motions.ToList()) ResolveVillageMotion(v, m, timeUp: TimeSpan.FromTicks(now - m.OpenedUtcTicks).TotalDays >= Config.MotionDays);

            foreach (var c in ClansOf(v).ToList())
            {
                foreach (var uid in c.Banned.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList()) c.Banned.Remove(uid);
                foreach (var m in c.Motions.ToList()) ResolveClanMotion(c, m, timeUp: TimeSpan.FromTicks(now - m.OpenedUtcTicks).TotalDays >= Config.MotionDays);
                CheckClanSuccession(c);
            }
            SyncChatGroups(v);
        }

        readonly HashSet<int> groupsDirty = new();
        bool groupsCleanup;

        void HallTick()
        {
            if (groupsDirty.Count > 0 && claimsReady)
            {
                foreach (int id in groupsDirty.ToList()) SyncChatGroups(GetVillageById(id));
                groupsDirty.Clear();
                groupsCleanup = true;
            }
            if (groupsCleanup && claimsReady) { groupsCleanup = false; CleanupChatGroups(); }
            if (hallWatchers.Count == 0) { hallDirty = false; return; }
            hallTicks++;
            if (!hallDirty && hallTicks % 5 != 0) return;
            hallDirty = false;
            foreach (var uid in hallWatchers.ToList())
            {
                var p = OnlinePlayer(uid);
                if (p == null) { hallWatchers.Remove(uid); continue; }
                SendSnapshot(p);
            }
        }

        void OnHallPlayerJoin(IServerPlayer player)
        {
            hallDirty = true;
            var c = GetClanOf(player.PlayerUID);
            if (c != null && c.HeadUid == player.PlayerUID && c.VoteOpenedUtcTicks != 0 && !c.ForcedVote)
            {
                c.VoteOpenedUtcTicks = 0;
                c.Votes.Clear();
                BroadcastClan(c, $"{player.PlayerName} has returned. The vote for a new clan head is cancelled.");
            }
            var v = GetVillageOf(player.PlayerUID);
            if (v != null && v.IsOfficer(player.PlayerUID) && v.Requests.Count > 0)
                Tell(player, $"{v.Requests.Count} player{(v.Requests.Count == 1 ? " asks" : "s ask")} to join {v.Name}. Open the Village Hall (L) to answer.");
            if (v != null) SyncChatGroups(v);
        }

        void OnHallPlayerLeave(IServerPlayer player)
        {
            hallWatchers.Remove(player.PlayerUID);
            hallDirty = true;
        }

        // ================= Clan head succession =================

        bool ClanHeadInactive(Clan c)
        {
            if (Config.ClanHeadInactiveDays <= 0 || c.HeadUid == null || IsOnline(c.HeadUid)) return false;
            if (!data.LastSeen.TryGetValue(c.HeadUid, out long seen)) return false;
            return TimeSpan.FromTicks(Now - seen).TotalDays >= Config.ClanHeadInactiveDays;
        }

        void CheckClanSuccession(Clan c)
        {
            if (c.Members.Count < 2) return;
            if (!(ClanHeadInactive(c) || c.ForcedVote))
            {
                if (c.VoteOpenedUtcTicks != 0) { c.VoteOpenedUtcTicks = 0; c.Votes.Clear(); }
                return;
            }
            if (c.VoteOpenedUtcTicks == 0)
            {
                c.VoteOpenedUtcTicks = Now;
                c.Votes.Clear();
                BroadcastClan(c, $"Clan head {c.HeadName} has not been seen for {Config.ClanHeadInactiveDays} days. The {c.Name} clan may now vote for a new head.");
                return;
            }
            ResolveClanVote(c, timeUp: TimeSpan.FromTicks(Now - c.VoteOpenedUtcTicks).TotalDays >= Config.SuccessionVoteDays);
        }

        void ResolveClanVote(Clan c, bool timeUp)
        {
            var voters = ClanVoters(c);
            var tally = c.Votes.Where(kv => voters.Contains(kv.Key) && c.Members.ContainsKey(kv.Value) && kv.Value != c.HeadUid)
                .GroupBy(kv => kv.Value)
                .Select(g => (uid: g.Key, votes: g.Count()))
                .OrderByDescending(t => t.votes)
                .ThenByDescending(t => c.Members[t.uid].Rank)
                .ThenBy(t => c.Members[t.uid].JoinedUtcTicks)
                .ToList();
            if (tally.Count == 0) return;
            var top = tally[0];
            if (top.votes * 2 > voters.Count || timeUp)
            {
                string oldName = c.HeadName;
                SetClanHead(c, top.uid);
                BroadcastClan(c, $"The vote is decided: {c.HeadName} is the new head of the {c.Name} clan, succeeding {oldName}.");
            }
        }

        // ================= Motions =================

        string MotionTitle(Motion m, bool clan)
        {
            switch (m.Kind)
            {
                case MotionKind.NoConfidence: return clan ? "No confidence in the clan head" : "No confidence in the Kage";
                case MotionKind.Exile: return $"Exile {m.TargetName}";
                default:
                    string what = m.Rule switch
                    {
                        "build" => clan ? "members build anywhere on clan land" : "members build anywhere in the village",
                        "doors" => clan ? "villagers open doors on clan land" : "outsiders open doors and gates",
                        _ => clan ? "villagers use chests and stations on clan land" : "outsiders use chests and stations"
                    };
                    return $"Rule: {what}, {(m.RuleOn ? "on" : "off")}";
            }
        }

        /// <summary>Checks a new motion and fills its target; returns an error or null.</summary>
        string PrepareMotion(Motion m, string kind, string a, string b, System.Func<string, (string uid, string name)> findMember, string leaderUid, bool clan)
        {
            switch ((kind ?? "").ToLowerInvariant())
            {
                case "noconfidence":
                    m.Kind = MotionKind.NoConfidence;
                    m.TargetUid = leaderUid;
                    return null;
                case "exile":
                    {
                        m.Kind = MotionKind.Exile;
                        if (string.IsNullOrWhiteSpace(a)) return "Name the member to exile.";
                        var (uid, name) = findMember(a);
                        if (uid == null) return $"{a} is not a member.";
                        if (uid == leaderUid) return clan ? "The clan head can't be exiled. Start a motion of no confidence instead." : "The Kage can't be exiled. Start a motion of no confidence instead.";
                        m.TargetUid = uid;
                        m.TargetName = name;
                        return null;
                    }
                case "rule":
                    {
                        m.Kind = MotionKind.Rule;
                        string rule = a?.ToLowerInvariant();
                        if (rule != "build" && rule != "doors" && rule != "blocks") return "Rule must be build, doors or blocks.";
                        string setting = b?.ToLowerInvariant();
                        if (setting != "on" && setting != "off") return "Say on or off.";
                        m.Rule = rule;
                        m.RuleOn = setting == "on";
                        return null;
                    }
            }
            return "Motion must be noconfidence, exile <player> or rule <build|doors|blocks> <on|off>.";
        }

        /// <summary>Passes early with a majority of yes votes, fails early once yes can't win; at the end, more yes than no passes.</summary>
        static int MotionOutcome(Motion m, List<string> voters, bool timeUp)
        {
            int yes = m.Yes.Count(voters.Contains), no = m.No.Count(voters.Contains);
            if (voters.Count == 0) return timeUp ? -1 : 0;
            if (yes * 2 > voters.Count) return 1;
            if (no * 2 >= voters.Count) return -1;
            if (timeUp) return yes > no ? 1 : -1;
            return 0;
        }

        void ResolveVillageMotion(Village v, Motion m, bool timeUp)
        {
            int outcome = MotionOutcome(m, Voters(v), timeUp);
            if (outcome == 0) return;
            v.Motions.Remove(m);
            string title = MotionTitle(m, false);
            if (outcome < 0) { Broadcast(v, $"The motion \"{title}\" failed."); return; }
            switch (m.Kind)
            {
                case MotionKind.NoConfidence:
                    if (v.LeaderUid != m.TargetUid || v.Members.Count < 2) { Broadcast(v, $"The motion \"{title}\" passed, but no longer applies."); return; }
                    v.ForcedVote = true;
                    v.VoteOpenedUtcTicks = Now;
                    v.Votes.Clear();
                    Broadcast(v, $"The motion of no confidence passed. {v.Name} now votes for a new Kage (open the Village Hall, or /hv vote <player>).");
                    break;
                case MotionKind.Exile:
                    if (!v.Members.TryGetValue(m.TargetUid, out var tm) || v.LeaderUid == m.TargetUid) { Broadcast(v, $"The motion \"{title}\" passed, but no longer applies."); return; }
                    RemoveMember(v, m.TargetUid);
                    if (Config.ExileDays > 0) v.Banned[m.TargetUid] = Now + TimeSpan.FromDays(Config.ExileDays).Ticks;
                    Tell(OnlinePlayer(m.TargetUid), $"You were exiled from {v.Name} by vote.{(Config.ExileDays > 0 ? $" You can't rejoin for {Config.ExileDays} days." : "")}");
                    Broadcast(v, $"By vote, {tm.Name} has been exiled from {v.Name}.");
                    break;
                default:
                    ApplyRule(v, m.Rule, m.RuleOn, out string what);
                    Broadcast(v, $"The motion passed. {what}");
                    break;
            }
            MarkDirty(v);
        }

        void ResolveClanMotion(Clan c, Motion m, bool timeUp)
        {
            int outcome = MotionOutcome(m, ClanVoters(c), timeUp);
            if (outcome == 0) return;
            c.Motions.Remove(m);
            string title = MotionTitle(m, true);
            if (outcome < 0) { BroadcastClan(c, $"The motion \"{title}\" failed."); return; }
            switch (m.Kind)
            {
                case MotionKind.NoConfidence:
                    if (c.HeadUid != m.TargetUid || c.Members.Count < 2) { BroadcastClan(c, $"The motion \"{title}\" passed, but no longer applies."); return; }
                    c.ForcedVote = true;
                    c.VoteOpenedUtcTicks = Now;
                    c.Votes.Clear();
                    BroadcastClan(c, $"The motion of no confidence passed. The {c.Name} clan now votes for a new head.");
                    break;
                case MotionKind.Exile:
                    if (!c.Members.TryGetValue(m.TargetUid, out var tm) || c.HeadUid == m.TargetUid) { BroadcastClan(c, $"The motion \"{title}\" passed, but no longer applies."); return; }
                    DropFromClan(c, m.TargetUid);
                    if (Config.ExileDays > 0) c.Banned[m.TargetUid] = Now + TimeSpan.FromDays(Config.ExileDays).Ticks;
                    Tell(OnlinePlayer(m.TargetUid), $"You were exiled from the {c.Name} clan by vote. You stay in the village.");
                    BroadcastClan(c, $"By vote, {tm.Name} has been exiled from the {c.Name} clan.");
                    break;
                default:
                    ApplyClanRule(c, m.Rule, m.RuleOn, out string what);
                    BroadcastClan(c, $"The motion passed. {what}");
                    break;
            }
            MarkDirty(GetVillageById(c.VillageId));
        }

        // ================= Commands =================

        void RegisterHallCommands(ICoreServerAPI api)
        {
            var p = api.ChatCommands.Parsers;
            api.ChatCommands.Get("hiddenvillage")
                .BeginSubCommand("ask").WithDescription("Ask to join a village: ask <village>. Its Kage and Advisors can accept.").WithArgs(p.All("village")).HandleWith(OnAsk).EndSubCommand()
                .BeginSubCommand("unask").WithDescription("Withdraw your request to join a village: unask <village>").WithArgs(p.All("village")).HandleWith(OnUnask).EndSubCommand()
                .BeginSubCommand("requests").WithDescription("Answer requests to join (Kage and Advisors): requests accept|decline <player>").WithArgs(p.Word("accept|decline"), p.Word("player")).HandleWith(OnRequests).EndSubCommand()
                .BeginSubCommand("motion").WithDescription("Village motions: motion start noconfidence | start exile <player> | start rule <build|doors|blocks> <on|off> (Kage, Advisors, clan heads); motion vote <id> yes|no (voters); motion cancel <id>")
                    .WithArgs(p.Word("start|vote|cancel"), p.OptionalWord("a"), p.OptionalWord("b"), p.OptionalWord("c")).HandleWith(OnVillageMotion).EndSubCommand();

            api.ChatCommands.Get(clanCmd)
                .BeginSubCommand("vote").WithDescription("Vote for a new clan head while the vote is open: vote <player>").WithArgs(p.Word("player")).HandleWith(OnClanVote).EndSubCommand()
                .BeginSubCommand("motion").WithDescription("Clan motions: motion start noconfidence | start exile <player> | start rule <build|doors|blocks> <on|off> (head and elders); motion vote <id> yes|no; motion cancel <id>")
                    .WithArgs(p.Word("start|vote|cancel"), p.OptionalWord("a"), p.OptionalWord("b"), p.OptionalWord("c")).HandleWith(OnClanMotion).EndSubCommand();

            api.ChatCommands.Get(parcelCmd)
                .BeginSubCommand("at").WithDescription("Run a parcel command on parcel #id instead of the one you stand in: at <id> revoke|rename|doors|pass|revokepasses|show ...").WithArgs(p.Int("id"), p.All("command")).HandleWith(OnParcelAt).EndSubCommand()
                .BeginSubCommand("household").WithDescription("Manage the household of home #id (owner, co-owners): household <id> add|remove <player> | rank <player> visitor|resident|coowner").WithArgs(p.Int("id"), p.Word("add|remove|rank"), p.Word("player"), p.OptionalWord("rank")).HandleWith(OnHousehold).EndSubCommand()
                .BeginSubCommand("selectat").WithDescription("Select a square of land centred on a map point (world x z), as the Village Hall map does: selectat <x> <z> <size>").WithArgs(p.Int("x"), p.Int("z"), p.Int("size")).HandleWith(OnSelectAt).EndSubCommand()
                .BeginSubCommand("homeaccess").WithDescription("Access to home #id (owner): homeaccess <id> doors|clandoors|clanblocks on|off").WithArgs(p.Int("id"), p.Word("doors|clandoors|clanblocks"), p.Word("on|off")).HandleWith(OnHomeAccess).EndSubCommand();
        }

        TextCommandResult OnAsk(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageByName(args[0] as string);
            if (v == null) return Fail($"No village named {args[0]}.");
            var cur = GetVillageOf(player.PlayerUID);
            if (cur == v) return Fail($"You are already in {v.Name}.");
            if (cur != null) return Fail($"You are in {cur.Name}. Leave it before asking to join another village.");
            if (BannedUntil(v.Banned, player.PlayerUID) is string b) return Fail($"You were exiled from {v.Name} and can't ask to join until {b}.");
            if (v.Invites.TryGetValue(player.PlayerUID, out long exp) && exp > Now) return Fail($"{v.Name} has already invited you. Accept with /hv accept {v.Name}.");
            v.Requests[player.PlayerUID] = player.PlayerName;
            v.RequestTimes[player.PlayerUID] = Now;
            hallDirty = true;
            foreach (var uid in v.Members.Keys.Where(v.IsOfficer)) Tell(OnlinePlayer(uid), $"{player.PlayerName} asks to join {v.Name}. Answer in the Village Hall (L) or with /hv requests accept|decline {player.PlayerName}.");
            return Ok($"You asked to join {v.Name}. Its Kage and Advisors will see your request for {Config.JoinRequestHours} hours.");
        }

        TextCommandResult OnUnask(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageByName(args[0] as string);
            if (v == null || !v.Requests.Remove(player.PlayerUID)) return Fail($"You have no request to join {args[0]}.");
            v.RequestTimes.Remove(player.PlayerUID);
            hallDirty = true;
            return Ok($"Withdrew your request to join {v.Name}.");
        }

        TextCommandResult OnRequests(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null || !v.IsOfficer(player.PlayerUID)) return Fail("Only the Kage and Advisors can answer requests to join.");
            string mode = (args[0] as string)?.ToLowerInvariant();
            string want = args[1] as string;
            var kv = v.Requests.FirstOrDefault(x => x.Value.Equals(want, StringComparison.OrdinalIgnoreCase));
            if (kv.Key == null) return Fail($"{want} has not asked to join {v.Name}.");
            string uid = kv.Key, name = kv.Value;
            v.Requests.Remove(uid);
            v.RequestTimes.Remove(uid);
            hallDirty = true;
            if (mode == "decline")
            {
                Tell(OnlinePlayer(uid), $"{v.Name} declined your request to join.");
                return Ok($"Declined {name}'s request.");
            }
            if (mode != "accept") return Fail("Use accept or decline.");
            var other = GetVillageOf(uid);
            if (other != null) return Fail($"{name} has joined {other.Name} in the meantime.");
            if (BannedUntil(v.Banned, uid) is string b) return Fail($"{name} is exiled from {v.Name} until {b}.");
            v.Members[uid] = new VillageMember { Name = name, Rank = VillageRank.Member, JoinedUtcTicks = Now };
            v.Invites.Remove(uid);
            v.InviteNames.Remove(uid);
            lastVillageAt.Remove(uid);
            MarkDirty(v);
            Tell(OnlinePlayer(uid), $"{player.PlayerName} accepted your request. Welcome to {v.Name}.");
            Broadcast(v, $"{name} has joined {v.Name} (request accepted by {player.PlayerName}).");
            return Ok($"{name} is now a member of {v.Name}.");
        }

        TextCommandResult OnVillageMotion(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var v = GetVillageOf(player.PlayerUID);
            if (v == null) return Fail("You are not in a village.");
            string mode = (args[0] as string)?.ToLowerInvariant();
            string a = args[1] as string, b = args[2] as string, c = args[3] as string;
            var voters = Voters(v);

            if (mode == "start")
            {
                if (!CanStartVillageMotion(v, player.PlayerUID)) return Fail("Only the Kage, Advisors and clan heads can start a motion.");
                if (v.Motions.Count >= Config.MaxOpenMotions) return Fail($"{v.Name} already has {v.Motions.Count} motions open, the most allowed.");
                var m = new Motion { ByUid = player.PlayerUID, ByName = player.PlayerName, OpenedUtcTicks = Now };
                string problem = PrepareMotion(m, a, b, c, n => { var (u, mm) = FindMember(v, n); return (u, mm?.Name); }, v.LeaderUid, false);
                if (problem != null) return Fail(problem);
                if (m.Kind == MotionKind.NoConfidence)
                {
                    if (v.LeaderUid == player.PlayerUID) return Fail("You can't call a vote of no confidence in yourself. Hand over the title instead.");
                    if (v.VoteOpenedUtcTicks != 0) return Fail("A vote for a new Kage is already open.");
                }
                if (m.Kind == MotionKind.Rule && (m.Rule == "doors" || m.Rule == "blocks") && !Config.KageCanChangeOutsiderAccess) return Fail("Outsider access is set by the server admins.");
                if (v.Motions.Any(x => x.Kind == m.Kind && x.TargetUid == m.TargetUid && x.Rule == m.Rule)) return Fail("That motion is already open.");
                m.Id = v.NextMotionId++;
                if (voters.Contains(player.PlayerUID)) m.Yes.Add(player.PlayerUID);
                v.Motions.Add(m);
                Broadcast(v, $"{player.PlayerName} opened motion #{m.Id}: {MotionTitle(m, false)}. Voters: {voters.Count} ({(ClanHeadVoters(v).Count > 0 ? "clan heads" : "Advisors or members")}). It closes in {Config.MotionDays} days.");
                ResolveVillageMotion(v, m, false);
                MarkDirty(v);
                return Ok($"Motion #{m.Id} is open.");
            }

            if (!int.TryParse(a, out int id)) return Fail("Give the motion number.");
            var mo = v.Motions.FirstOrDefault(x => x.Id == id);
            if (mo == null) return Fail($"No open motion #{id}.");
            if (mode == "cancel")
            {
                if (mo.ByUid != player.PlayerUID && v.LeaderUid != player.PlayerUID) return Fail("Only whoever opened the motion, or the Kage, can cancel it.");
                if (mo.Kind == MotionKind.NoConfidence && v.LeaderUid == player.PlayerUID && mo.ByUid != player.PlayerUID) return Fail("The Kage can't cancel a motion of no confidence.");
                v.Motions.Remove(mo);
                Broadcast(v, $"{player.PlayerName} cancelled motion #{mo.Id} ({MotionTitle(mo, false)}).");
                return Ok("Motion cancelled.");
            }
            if (mode != "vote") return Fail("Use start, vote or cancel.");
            if (!voters.Contains(player.PlayerUID)) return Fail(ClanHeadVoters(v).Count > 0 ? "Only clan heads vote on village motions." : "Only Advisors vote while the village has Advisors.");
            string vote = b?.ToLowerInvariant();
            if (vote != "yes" && vote != "no") return Fail("Vote yes or no.");
            mo.Yes.Remove(player.PlayerUID);
            mo.No.Remove(player.PlayerUID);
            (vote == "yes" ? mo.Yes : mo.No).Add(player.PlayerUID);
            hallDirty = true;
            ResolveVillageMotion(v, mo, false);
            return Ok($"You voted {vote} on motion #{mo.Id}.");
        }

        TextCommandResult OnClanMotion(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var cl = GetClanOf(player.PlayerUID);
            if (cl == null) return Fail("You are not in a clan.");
            string mode = (args[0] as string)?.ToLowerInvariant();
            string a = args[1] as string, b = args[2] as string, c = args[3] as string;
            var voters = ClanVoters(cl);

            if (mode == "start")
            {
                if (!cl.IsOfficer(player.PlayerUID)) return Fail("Only the clan head and elders can start a motion.");
                if (cl.Motions.Count >= Config.MaxOpenMotions) return Fail($"The clan already has {cl.Motions.Count} motions open, the most allowed.");
                var m = new Motion { ByUid = player.PlayerUID, ByName = player.PlayerName, OpenedUtcTicks = Now };
                string problem = PrepareMotion(m, a, b, c, n => { var (u, mm) = FindClanMember(cl, n); return (u, mm?.Name); }, cl.HeadUid, true);
                if (problem != null) return Fail(problem);
                if (m.Kind == MotionKind.NoConfidence)
                {
                    if (cl.HeadUid == player.PlayerUID) return Fail("You can't call a vote of no confidence in yourself.");
                    if (cl.VoteOpenedUtcTicks != 0) return Fail("A vote for a new clan head is already open.");
                }
                if (cl.Motions.Any(x => x.Kind == m.Kind && x.TargetUid == m.TargetUid && x.Rule == m.Rule)) return Fail("That motion is already open.");
                m.Id = cl.NextMotionId++;
                if (voters.Contains(player.PlayerUID)) m.Yes.Add(player.PlayerUID);
                cl.Motions.Add(m);
                BroadcastClan(cl, $"{player.PlayerName} opened clan motion #{m.Id}: {MotionTitle(m, true)}. Every member except the head votes. It closes in {Config.MotionDays} days.");
                ResolveClanMotion(cl, m, false);
                MarkDirty(GetVillageById(cl.VillageId));
                return Ok($"Clan motion #{m.Id} is open.");
            }

            if (!int.TryParse(a, out int id)) return Fail("Give the motion number.");
            var mo = cl.Motions.FirstOrDefault(x => x.Id == id);
            if (mo == null) return Fail($"No open clan motion #{id}.");
            if (mode == "cancel")
            {
                if (mo.ByUid != player.PlayerUID && cl.HeadUid != player.PlayerUID) return Fail("Only whoever opened the motion, or the clan head, can cancel it.");
                if (mo.Kind == MotionKind.NoConfidence && cl.HeadUid == player.PlayerUID && mo.ByUid != player.PlayerUID) return Fail("The clan head can't cancel a motion of no confidence.");
                cl.Motions.Remove(mo);
                BroadcastClan(cl, $"{player.PlayerName} cancelled clan motion #{mo.Id} ({MotionTitle(mo, true)}).");
                return Ok("Motion cancelled.");
            }
            if (mode != "vote") return Fail("Use start, vote or cancel.");
            if (!voters.Contains(player.PlayerUID)) return Fail("The clan head doesn't vote on clan motions.");
            string vote = b?.ToLowerInvariant();
            if (vote != "yes" && vote != "no") return Fail("Vote yes or no.");
            mo.Yes.Remove(player.PlayerUID);
            mo.No.Remove(player.PlayerUID);
            (vote == "yes" ? mo.Yes : mo.No).Add(player.PlayerUID);
            hallDirty = true;
            ResolveClanMotion(cl, mo, false);
            return Ok($"You voted {vote} on clan motion #{mo.Id}.");
        }

        TextCommandResult OnClanVote(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var c = GetClanOf(player.PlayerUID);
            if (c == null) return Fail("You are not in a clan.");
            if (c.VoteOpenedUtcTicks == 0) return Fail(Config.ClanHeadInactiveDays > 0 ? $"There is no vote. One opens when the clan head has been offline for {Config.ClanHeadInactiveDays} days, or after a motion of no confidence passes." : "There is no vote.");
            if (!ClanVoters(c).Contains(player.PlayerUID)) return Fail("The clan head doesn't vote.");
            var (uid, m) = FindClanMember(c, args[0] as string);
            if (uid == null) return Fail($"{args[0]} is not in the clan.");
            if (uid == c.HeadUid) return Fail($"{m.Name} is the head being replaced. Vote for someone else.");
            c.Votes[player.PlayerUID] = uid;
            hallDirty = true;
            ResolveClanVote(c, false);
            if (c.VoteOpenedUtcTicks == 0) return Ok($"Your vote decided it: {m.Name} is the new clan head.");
            return Ok($"You voted for {m.Name}.");
        }

        TextCommandResult OnParcelAt(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            int id = (int)args[0];
            string rest = (args[1] as string)?.Trim() ?? "";
            var p = GetParcelById(id);
            if (p == null) return Fail($"No parcel #{id}.");
            string word = rest.Split(' ')[0].ToLowerInvariant();
            if (word is not ("revoke" or "rename" or "doors" or "pass" or "revokepasses" or "show" or "here")) return Fail("You can run revoke, rename, doors, pass, revokepasses, show or here on a parcel by number.");
            if (word == "show") { Highlight(player, p.Rect, true); return Ok($"Showing {ParcelLabel(p)} (#{p.Id})."); }
            TextCommandResult result = null;
            parcelOverride = p;
            try
            {
                sapi.ChatCommands.ExecuteUnparsed("/" + parcelCmd + " " + rest, new TextCommandCallingArgs
                {
                    Caller = CallerCompat.ForPlayer(player, args.Caller.FromChatGroupId)
                }, r => result = r);
            }
            finally { parcelOverride = null; }
            return result ?? Fail("That parcel command did not run.");
        }

        Parcel HomeArg(int id, out string error)
        {
            var p = GetParcelById(id);
            error = p == null || p.Kind != ParcelKind.Home ? $"No home #{id}." : null;
            return error == null ? p : null;
        }

        TextCommandResult OnHousehold(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var p = HomeArg((int)args[0], out string err);
            if (p == null) return Fail(err);
            bool owner = p.OwnerUid == player.PlayerUID;
            int myRank = owner ? 3 : p.GuestRank(player.PlayerUID);
            string mode = (args[1] as string)?.ToLowerInvariant();
            var (uid, name) = FindPlayer(args[2] as string);
            if (mode == "remove" && uid == player.PlayerUID && !owner && p.Guests.Remove(uid))
            {
                p.GuestRanks.Remove(uid);
                MarkDirty(GetVillageById(p.VillageId));
                Tell(OnlinePlayer(p.OwnerUid), $"{player.PlayerName} left the household of your home.");
                return Ok($"You left the household of {ParcelLabel(p)}.");
            }
            if (myRank < 2) return Fail("Only the owner and co-owners can manage the household.");
            if (uid == null) return Fail($"No player named {args[2]} has played on this server.");
            if (uid == p.OwnerUid) return Fail($"{name} owns this home.");
            var v = GetVillageById(p.VillageId);
            switch (mode)
            {
                case "add":
                    if (p.Guests.ContainsKey(uid)) return Fail($"{name} is already in the household.");
                    p.Guests[uid] = name;
                    p.GuestRanks[uid] = 0;
                    MarkDirty(v);
                    Tell(OnlinePlayer(uid), $"{player.PlayerName} added you to the household of {ParcelLabel(p)} as a visitor: you may open doors and use blocks there.");
                    return Ok($"{name} joined the household as a visitor.");
                case "remove":
                    if (!p.Guests.ContainsKey(uid)) return Fail($"{name} is not in the household.");
                    if (!owner && p.GuestRank(uid) >= 2) return Fail("Only the owner can remove a co-owner.");
                    p.Guests.Remove(uid);
                    p.GuestRanks.Remove(uid);
                    MarkDirty(v);
                    Tell(OnlinePlayer(uid), $"You are no longer in the household of {ParcelLabel(p)}.");
                    return Ok($"{name} left the household.");
                case "rank":
                    {
                        if (!p.Guests.ContainsKey(uid)) return Fail($"{name} is not in the household.");
                        int rank = (args[3] as string)?.ToLowerInvariant() switch { "visitor" => 0, "resident" => 1, "coowner" or "co-owner" => 2, _ => -1 };
                        if (rank < 0) return Fail("Rank must be visitor, resident or coowner.");
                        if (!owner && (rank >= 2 || p.GuestRank(uid) >= 2)) return Fail("Only the owner can make or unmake co-owners.");
                        p.GuestRanks[uid] = rank;
                        MarkDirty(v);
                        string rn = HouseholdRankName(rank);
                        Tell(OnlinePlayer(uid), $"You are now a {rn.ToLowerInvariant()} of {ParcelLabel(p)}.");
                        return Ok($"{name} is now a {rn.ToLowerInvariant()}.");
                    }
            }
            return Fail("Use add, remove or rank.");
        }

        static string HouseholdRankName(int r) => r switch { 0 => "Visitor", 1 => "Resident", 2 => "Co-owner", 3 => "Owner", _ => "" };

        TextCommandResult OnSelectAt(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            int x = (int)args[0], z = (int)args[1], size = (int)args[2];
            if (size < 1 || size > Config.MaxVillageSize) return Fail("Size must be a positive number of blocks.");
            if (GetVillageAt(x + 0.5, z + 0.5) == null) return Fail("That point is not on village land.");
            int y = player.Entity.Pos.AsBlockPos.Y;
            int minX = x - size / 2, minZ = z - size / 2;
            selections[player.PlayerUID] = new ParcelSelection { A = new BlockPos(minX, y, minZ), B = new BlockPos(minX + size - 1, y, minZ + size - 1) };
            Selection(player, out var r, out _);
            Highlight(player, r, true);
            return Ok($"Selected {size} x {size} blocks around the point you picked. Grant it or make it a building.");
        }

        TextCommandResult OnHomeAccess(TextCommandCallingArgs args)
        {
            var player = Caller(args);
            var p = HomeArg((int)args[0], out string err);
            if (p == null) return Fail(err);
            if (p.OwnerUid != player.PlayerUID) return Fail("Only the owner can change who may use the home.");
            string setting = (args[2] as string)?.ToLowerInvariant();
            if (setting != "on" && setting != "off") return Fail("Use on or off.");
            bool on = setting == "on";
            string what;
            switch ((args[1] as string)?.ToLowerInvariant())
            {
                case "doors": p.DoorsOpen = on; what = on ? "Anyone may open doors in your home." : "Only your household opens doors in your home."; break;
                case "clandoors": p.ClanDoors = on; what = on ? "Your clan may open doors in your home." : "Your clan no longer opens doors in your home."; break;
                case "clanblocks": p.ClanBlocks = on; what = on ? "Your clan may use chests and stations in your home." : "Your clan no longer uses blocks in your home."; break;
                default: return Fail("Choose doors, clandoors or clanblocks.");
            }
            MarkDirty(GetVillageById(p.VillageId));
            return Ok(what);
        }

        // ================= Window channel =================

        void OnHallOpen(IServerPlayer player, HallOpenPacket packet)
        {
            if (packet.Open)
            {
                hallWatchers.Add(player.PlayerUID);
                SendSnapshot(player);
            }
            else hallWatchers.Remove(player.PlayerUID);
        }

        bool AllowedHallCommand(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd) || !cmd.StartsWith("/")) return false;
            string name = cmd.Substring(1).Split(' ')[0].ToLowerInvariant();
            return name == "hv" || name == "hiddenvillage" || name == clanCmd || name == parcelCmd || teams.Owns(name);
        }

        void OnHallAction(IServerPlayer player, HallActionPacket packet)
        {
            string cmd = packet.Command?.Trim();
            if (cmd == null || cmd.Length > 300 || !AllowedHallCommand(cmd))
            {
                hallChannel.SendPacket(new HallResultPacket { Message = "That button can't run here.", Ok = false }, player);
                return;
            }
            sapi.Logger.Audit("[shinobiarts] Village Hall: {0} runs {1}", player.PlayerName, cmd);
            TextCommandResult result = null;
            try
            {
                sapi.ChatCommands.ExecuteUnparsed(cmd, new TextCommandCallingArgs
                {
                    Caller = CallerCompat.ForPlayer(player, GlobalConstants.CurrentChatGroup)
                }, r => result = r);
            }
            catch (Exception e)
            {
                sapi.Logger.Warning("[shinobiarts] Village Hall command {0} failed: {1}", cmd, e);
                result = TextCommandResult.Error("Something went wrong: " + e.Message);
            }
            string msg = result?.StatusMessage;
            if (!string.IsNullOrEmpty(msg) && result.MessageParams != null && msg.IndexOf('\n') < 0) msg = Lang.Get(msg, result.MessageParams);
            hallChannel.SendPacket(new HallResultPacket { Message = msg ?? "", Ok = result != null && result.Status == EnumCommandStatus.Success }, player);
            FlushClaims();
            SendSnapshot(player);
            hallDirty = true;
        }

        void SendSnapshot(IServerPlayer player)
        {
            try { hallChannel.SendPacket(BuildSnapshot(player), player); }
            catch (Exception e) { sapi.Logger.Warning("[shinobiarts] Village Hall snapshot for {0} failed: {1}", player.PlayerName, e); }
        }

        // ================= Snapshot =================

        HallMember VillageRow(Village v, string uid, VillageMember m) => new HallMember
        {
            Uid = uid,
            Name = m.Name,
            Rank = (int)m.Rank,
            RankName = RankName(m.Rank),
            Online = IsOnline(uid),
            LastSeen = LastSeenText(uid),
            Extra = GetClanOf(uid)?.Name ?? ""
        };

        HallParcel ParcelRow(IServerPlayer viewer, Parcel p) => new HallParcel
        {
            Id = p.Id,
            Kind = (int)p.Kind,
            ClanId = p.ClanId,
            ParentId = p.ParentId,
            Label = ParcelLabel(p),
            OwnerName = p.OwnerName,
            MinX = p.MinX,
            MinZ = p.MinZ,
            MaxX = p.MaxX,
            MaxZ = p.MaxZ,
            DoorsOpen = p.DoorsOpen,
            CanManage = CanManage(viewer, p),
            CanRevoke = CanManage(viewer, p, forRevoke: true),
            GrantedBy = p.GrantedByName
        };

        HallMotion MotionRow(Motion m, List<string> voters, string viewer, bool clan, bool viewerIsLeader) => new HallMotion
        {
            Id = m.Id,
            Title = MotionTitle(m, clan),
            ByName = m.ByName,
            Closes = ClosesText(m.OpenedUtcTicks, Config.MotionDays),
            Yes = m.Yes.Count(voters.Contains),
            No = m.No.Count(voters.Contains),
            Voters = voters.Count,
            MyVote = m.Yes.Contains(viewer) ? 1 : m.No.Contains(viewer) ? 2 : 0,
            CanVote = voters.Contains(viewer),
            CanCancel = m.ByUid == viewer || (viewerIsLeader && m.Kind != MotionKind.NoConfidence)
        };

        static List<string> LogLines(List<LogEntry> log) =>
            log.AsEnumerable().Reverse().Select(e => $"{AgoText(DateTime.UtcNow.Ticks - e.Ticks)}: {e.Text}").ToList();

        HallSnapshot BuildSnapshot(IServerPlayer player)
        {
            string me = player.PlayerUID;
            var snap = new HallSnapshot
            {
                ClanCmd = clanCmd,
                ParcelCmd = parcelCmd,
                MinVillageSize = Config.MinVillageSize,
                MaxVillageSize = Config.MaxVillageSize,
                DefaultVillageSize = Config.DefaultVillageSize
            };
            if (Selection(player, out var sel, out _)) { snap.HasSelection = true; snap.SelectionText = $"{sel.SizeX} x {sel.SizeZ} at {MapCoords((sel.MinX + sel.MaxX) / 2, (sel.MinZ + sel.MaxZ) / 2)}"; }

            var v = GetVillageOf(me);
            foreach (var x in data.Villages.OrderBy(x => x.FoundedUtcTicks))
                snap.Villages.Add(new HallVillageListing
                {
                    Name = x.Name,
                    Kage = x.LeaderName,
                    Members = x.Members.Count,
                    Online = x.Members.Keys.Count(IsOnline),
                    Approved = x.Approved,
                    InvitedMe = x.Invites.TryGetValue(me, out long exp) && exp > Now,
                    AskedByMe = x.Requests.ContainsKey(me)
                });
            snap.ClanInvites = data.Clans.Where(c => c.Invites.TryGetValue(me, out long e) && e > Now).Select(c => c.Name).ToList();

            if (v != null)
            {
                var hv = new HallVillage
                {
                    Id = v.Id,
                    Name = v.Name,
                    Kage = v.LeaderName,
                    MyRank = (int)v.RankOf(me),
                    Founded = $"{DateText(v.FoundedUtcTicks)} by {v.FounderName}",
                    MinX = v.MinX,
                    MinZ = v.MinZ,
                    MaxX = v.MaxX,
                    MaxZ = v.MaxZ,
                    Centre = MapCoords(v.CenterX, v.CenterZ),
                    Approved = v.Approved,
                    MembersCanBuild = v.MembersCanBuild,
                    OutsidersUseDoors = v.OutsidersUseDoors,
                    OutsidersUseBlocks = v.OutsidersUseBlocks,
                    KageSetsOutsiderAccess = Config.KageCanChangeOutsiderAccess,
                    ClanHead = ClansOf(v).Any(c => c.HeadUid == me),
                    Log = LogLines(v.Log)
                };
                foreach (var kv in v.Members.OrderByDescending(kv => IsOnline(kv.Key)).ThenByDescending(kv => kv.Value.Rank).ThenBy(kv => kv.Value.Name))
                    hv.Members.Add(VillageRow(v, kv.Key, kv.Value));
                if (v.IsOfficer(me))
                {
                    foreach (var kv in v.Invites.Where(kv => kv.Value > Now))
                        hv.Pending.Add(new HallPending { Name = v.InviteNames.TryGetValue(kv.Key, out var n) ? n : kv.Key, Kind = "invite", When = $"{Math.Max(1, (int)TimeSpan.FromTicks(kv.Value - Now).TotalHours)} h left" });
                    foreach (var kv in v.Requests)
                        hv.Pending.Add(new HallPending { Name = kv.Value, Kind = "request", When = v.RequestTimes.TryGetValue(kv.Key, out long t) ? AgoText(Now - t) : "" });
                }
                foreach (var c in ClansOf(v).OrderBy(c => c.Name))
                    hv.Clans.Add(new HallClanRow
                    {
                        Id = c.Id,
                        Name = c.Name,
                        Head = c.HeadName,
                        Members = c.Members.Count,
                        Online = c.Members.Keys.Count(IsOnline),
                        LandParcels = ParcelsOf(c).Count(p => p.Kind == ParcelKind.Clan),
                        Homes = ParcelsOf(c).Count(p => p.Kind == ParcelKind.Home),
                        Heritage = c.Heritage != null ? ClanHooks.NameOf(c.Heritage) : null
                    });
                foreach (var p in ParcelsOf(v)) hv.Parcels.Add(ParcelRow(player, p));

                var voters = Voters(v);
                foreach (var m in v.Motions) hv.Motions.Add(MotionRow(m, voters, me, false, v.LeaderUid == me));
                var s = hv.Succession;
                s.Open = v.VoteOpenedUtcTicks != 0;
                s.Forced = v.ForcedVote;
                s.Voters = voters.Count;
                s.VoterText = ClanHeadVoters(v).Count > 0 ? "clan heads" : v.Members.Values.Any(m => m.Rank == VillageRank.Advisor) ? "Advisors" : "every member";
                s.CanVote = voters.Contains(me);
                if (s.Open)
                {
                    s.Closes = ClosesText(v.VoteOpenedUtcTicks, Config.SuccessionVoteDays);
                    if (v.Votes.TryGetValue(me, out var mine) && v.Members.TryGetValue(mine, out var mm)) s.MyVote = mm.Name;
                    s.Tally = v.Votes.Where(kv => voters.Contains(kv.Key) && v.Members.ContainsKey(kv.Value)).GroupBy(kv => kv.Value)
                        .Select(g => new HallTally { Name = v.Members[g.Key].Name, Votes = g.Count() }).OrderByDescending(t => t.Votes).ToList();
                }
                else s.Info = Config.KageInactiveDays > 0 ? $"Opens on its own when the Kage has been offline {Config.KageInactiveDays} days, or when a motion of no confidence passes. It lasts {Config.SuccessionVoteDays} days." : "Kage votes are off on this server, except after a motion of no confidence.";

                var hb = sapi.ModLoader.GetModSystem<HeadbandSystem>();
                if (hb != null)
                {
                    hv.Issuers = v.Members.Where(kv => hb.IsIssuer(v, kv.Key)).Select(kv => kv.Value.Name).ToList();
                    hv.CanAppointIssuers = HeadbandSystem.CanAppoint(v, me);
                }
                snap.Village = hv;
                snap.OnlineOutsiders = sapi.World.AllOnlinePlayers.Where(p => !v.Members.ContainsKey(p.PlayerUID)).Select(p => p.PlayerName).OrderBy(n => n).ToList();
            }
            else snap.OnlineOutsiders = sapi.World.AllOnlinePlayers.Where(p => p.PlayerUID != me).Select(p => p.PlayerName).OrderBy(n => n).ToList();

            var cl = GetClanOf(me);
            if (cl != null)
            {
                var hc = new HallClan
                {
                    Id = cl.Id,
                    Name = cl.Name,
                    Head = cl.HeadName,
                    MyRank = (int)cl.RankOf(me),
                    Founded = $"{DateText(cl.FoundedUtcTicks)} by {cl.FounderName}",
                    Heritage = cl.Heritage != null ? ClanHooks.NameOf(cl.Heritage) : null,
                    MembersCanBuild = cl.MembersCanBuild,
                    VillagersUseDoors = cl.VillagersUseDoors,
                    VillagersUseBlocks = cl.VillagersUseBlocks,
                    Log = LogLines(cl.Log)
                };
                foreach (var kv in cl.Members.OrderByDescending(kv => IsOnline(kv.Key)).ThenByDescending(kv => kv.Value.Rank).ThenBy(kv => kv.Value.Name))
                {
                    var home = data.Parcels.FirstOrDefault(p => p.Kind == ParcelKind.Home && p.OwnerUid == kv.Key);
                    hc.Members.Add(new HallMember
                    {
                        Uid = kv.Key,
                        Name = kv.Value.Name,
                        Rank = (int)kv.Value.Rank,
                        RankName = ClanRankName(kv.Value.Rank),
                        Online = IsOnline(kv.Key),
                        LastSeen = LastSeenText(kv.Key),
                        Extra = home != null ? $"Home #{home.Id}" : ""
                    });
                }
                if (cl.IsOfficer(me))
                    foreach (var kv in cl.Invites.Where(kv => kv.Value > Now))
                        hc.Pending.Add(new HallPending { Name = cl.InviteNames.TryGetValue(kv.Key, out var n) ? n : kv.Key, Kind = "invite", When = $"{Math.Max(1, (int)TimeSpan.FromTicks(kv.Value - Now).TotalHours)} h left" });
                var cvoters = ClanVoters(cl);
                foreach (var m in cl.Motions) hc.Motions.Add(MotionRow(m, cvoters, me, true, cl.HeadUid == me));
                var s = hc.Succession;
                s.Open = cl.VoteOpenedUtcTicks != 0;
                s.Forced = cl.ForcedVote;
                s.Voters = cvoters.Count;
                s.VoterText = "every member except the head";
                s.CanVote = cvoters.Contains(me);
                if (s.Open)
                {
                    s.Closes = ClosesText(cl.VoteOpenedUtcTicks, Config.SuccessionVoteDays);
                    if (cl.Votes.TryGetValue(me, out var mine) && cl.Members.TryGetValue(mine, out var mm)) s.MyVote = mm.Name;
                    s.Tally = cl.Votes.Where(kv => cvoters.Contains(kv.Key) && cl.Members.ContainsKey(kv.Value)).GroupBy(kv => kv.Value)
                        .Select(g => new HallTally { Name = cl.Members[g.Key].Name, Votes = g.Count() }).OrderByDescending(t => t.Votes).ToList();
                }
                else s.Info = Config.ClanHeadInactiveDays > 0 ? $"Opens on its own when the clan head has been offline {Config.ClanHeadInactiveDays} days, or when a motion of no confidence passes. It lasts {Config.SuccessionVoteDays} days." : "Opens when a motion of no confidence passes.";
                snap.Clan = hc;
                if (v != null)
                    snap.OnlineVillagersNoClan = sapi.World.AllOnlinePlayers.Where(p => v.Members.ContainsKey(p.PlayerUID) && GetClanOf(p.PlayerUID) == null).Select(p => p.PlayerName).OrderBy(n => n).ToList();
            }

            foreach (var p in data.Parcels.Where(p => p.Kind == ParcelKind.Home && (p.OwnerUid == me || p.Guests.ContainsKey(me))).OrderByDescending(p => p.OwnerUid == me))
            {
                var hh = new HallHome
                {
                    ParcelId = p.Id,
                    Label = ParcelLabel(p),
                    ClanName = GetClanById(p.ClanId)?.Name,
                    OwnerName = p.OwnerName,
                    GrantedBy = p.GrantedByName,
                    Granted = DateText(p.CreatedUtcTicks),
                    MinX = p.MinX,
                    MinZ = p.MinZ,
                    MaxX = p.MaxX,
                    MaxZ = p.MaxZ,
                    MyRank = p.OwnerUid == me ? 3 : p.GuestRank(me),
                    DoorsOpen = p.DoorsOpen,
                    ClanDoors = p.ClanDoors,
                    ClanBlocks = p.ClanBlocks
                };
                hh.Household.Add(new HallMember { Uid = p.OwnerUid, Name = p.OwnerName, Rank = 3, RankName = "Owner", Online = IsOnline(p.OwnerUid), LastSeen = LastSeenText(p.OwnerUid) });
                foreach (var g in p.Guests.OrderByDescending(g => p.GuestRank(g.Key)).ThenBy(g => g.Value))
                {
                    int r = p.GuestRank(g.Key);
                    hh.Household.Add(new HallMember { Uid = g.Key, Name = g.Value, Rank = r, RankName = HouseholdRankName(r), Online = IsOnline(g.Key), LastSeen = LastSeenText(g.Key) });
                }
                snap.Homes.Add(hh);
            }
            teams.FillSnapshot(me, snap);
            return snap;
        }
    }
}
