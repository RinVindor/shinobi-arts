using System;
using System.Collections.Generic;
using System.Linq;

namespace ShinobiArts
{
    /// <summary>The outcome of a team or ally action, with the text for the player who did it.</summary>
    public readonly record struct BondResult(bool Ok, string Message);

    /// <summary>
    /// The rules for teams, allies and the requests between players. Holds no game objects: the caller passes
    /// player UIDs and the time, and <see cref="Notify"/> carries messages for the other players involved.
    /// </summary>
    public class TeamBook
    {
        /// <summary>Most news lines kept for one offline player.</summary>
        const int MaxNews = 5;

        readonly TeamConfig config;
        readonly System.Func<string, bool> isOnline;
        readonly Action<string, string> tell;

        public TeamSaveData Data { get; }

        /// <param name="isOnline">Whether the player with this UID is online.</param>
        /// <param name="tell">Shows a message (second argument) to the online player with this UID.</param>
        public TeamBook(TeamSaveData data, TeamConfig config, System.Func<string, bool> isOnline, Action<string, string> tell)
        {
            Data = data;
            this.config = config;
            this.isOnline = isOnline;
            this.tell = tell;
            Data.Teams ??= new();
            Data.Allies ??= new();
            Data.Requests ??= new();
            Data.Declined ??= new();
            Data.News ??= new();
        }

        static BondResult Done(string message) => new BondResult(true, message);
        static BondResult Refused(string message) => new BondResult(false, message);

        // ================= Questions =================

        public Team TeamOf(string uid) => uid == null ? null : Data.Teams.FirstOrDefault(t => t.Find(uid) != null);

        public bool SameTeam(string uid, string other) => TeamOf(uid)?.Find(other) != null;

        public bool AreAllies(string uid, string other) => Data.Allies.Any(a => a.Joins(uid, other));

        public IEnumerable<AllyBond> AlliesOf(string uid) => Data.Allies.Where(a => a.Has(uid));

        public IEnumerable<BondRequest> RequestsTo(string uid, BondKind kind) => Data.Requests.Where(r => r.ToUid == uid && r.Kind == kind);

        public IEnumerable<BondRequest> RequestsFrom(string uid, BondKind kind) => Data.Requests.Where(r => r.FromUid == uid && r.Kind == kind);

        public static string DeclineKey(BondKind kind, string from, string to) => $"{kind}|{from}|{to}";

        // ================= Requests =================

        public BondResult Ask(BondKind kind, string uid, string name, string otherUid, string otherName, long now)
        {
            if (uid == otherUid) return Refused("That is you.");
            if (Data.Requests.Any(r => r.Is(kind, uid, otherUid))) return Refused($"You have already asked {otherName}. They can answer on their {kind} tab.");
            if (kind == BondKind.Team)
            {
                Team team = TeamOf(uid);
                if (team?.Find(otherUid) != null) return Refused($"{otherName} is already on your team.");
                if (team != null && team.Members.Count >= config.MaxTeamSize) return Refused($"Your team is full ({config.MaxTeamSize} players).");
                if (Data.Requests.Any(r => r.Is(kind, otherUid, uid))) return Refused($"{otherName} has already asked you. Answer them on your Team tab.");
            }
            else
            {
                if (AreAllies(uid, otherUid)) return Refused($"{otherName} is already your ally.");
                // Both want it: no need to ask again.
                if (Data.Requests.Any(r => r.Is(kind, otherUid, uid))) return Accept(kind, uid, name, otherUid, otherName, false, now);
            }

            if (Data.Declined.TryGetValue(DeclineKey(kind, uid, otherUid), out long declined))
            {
                TimeSpan wait = TimeSpan.FromMinutes(config.DeclineCooldownMinutes) - TimeSpan.FromTicks(now - declined);
                if (wait > TimeSpan.Zero) return Refused($"{otherName} declined a moment ago. You can ask again in {Math.Ceiling(wait.TotalMinutes)} min.");
            }

            Data.Requests.Add(new BondRequest { Kind = kind, FromUid = uid, FromName = name, ToUid = otherUid, ToName = otherName, SentUtcTicks = now });
            if (isOnline(otherUid))
            {
                tell(otherUid, kind == BondKind.Team
                    ? $"{name} asks you to join their team. Answer on the Team tab of the Village Hall when you like."
                    : $"{name} asks to be your ally. Answer on the Ally tab of the Village Hall when you like.");
            }
            return Done(kind == BondKind.Team ? $"You asked {otherName} to join your team." : $"You asked {otherName} to be your ally.");
        }

        /// <param name="leaveTeam">The player agrees to leave their present team to join the new one.</param>
        public BondResult Accept(BondKind kind, string uid, string name, string fromUid, string fromName, bool leaveTeam, long now)
        {
            BondRequest request = Data.Requests.FirstOrDefault(r => r.Is(kind, fromUid, uid));
            if (request == null) return Refused($"There is no open request from {fromName}.");
            if (kind == BondKind.Ally)
            {
                Data.Requests.Remove(request);
                if (!AreAllies(uid, fromUid)) Data.Allies.Add(new AllyBond { UidA = fromUid, NameA = fromName, UidB = uid, NameB = name, SinceUtcTicks = now });
                Notify(fromUid, $"{name} is now your ally.");
                return Done($"{fromName} is now your ally.");
            }

            Team joining = TeamOf(fromUid);
            if (joining?.Find(uid) != null)
            {
                Data.Requests.Remove(request);
                return Done($"You are already on {fromName}'s team.");
            }
            if (joining != null && joining.Members.Count >= config.MaxTeamSize) return Refused($"{fromName}'s team is full ({config.MaxTeamSize} players).");
            if (TeamOf(uid) != null)
            {
                if (!leaveTeam) return Refused($"You are on a team already. Leave it first, or add confirm to leave it and join {fromName}.");
                RemoveFromTeam(uid, $"{name} left your team.");
            }

            Data.Requests.Remove(request);
            if (joining == null)
            {
                joining = new Team { Id = Data.NextTeamId++, LeaderUid = fromUid };
                joining.Members.Add(new TeamMember { Uid = fromUid, Name = fromName, JoinedUtcTicks = now });
                Data.Teams.Add(joining);
            }
            foreach (TeamMember member in joining.Members) Notify(member.Uid, $"{name} joined your team.");
            joining.Members.Add(new TeamMember { Uid = uid, Name = name, JoinedUtcTicks = now });
            // Requests this player sent were for the team they had, or would have started.
            Data.Requests.RemoveAll(r => r.Kind == BondKind.Team && r.FromUid == uid);
            return Done($"You joined {fromName}'s team.");
        }

        public BondResult Decline(BondKind kind, string uid, string fromUid, string fromName, long now)
        {
            if (Data.Requests.RemoveAll(r => r.Is(kind, fromUid, uid)) == 0) return Refused($"There is no open request from {fromName}.");
            Data.Declined[DeclineKey(kind, fromUid, uid)] = now;
            return Done($"You declined {fromName}'s request.");
        }

        public BondResult Withdraw(BondKind kind, string uid, string toUid, string toName)
        {
            if (Data.Requests.RemoveAll(r => r.Is(kind, uid, toUid)) == 0) return Refused($"You have no open request to {toName}.");
            return Done($"You withdrew your request to {toName}.");
        }

        // ================= Ending bonds =================

        public BondResult Leave(string uid, string name)
        {
            if (TeamOf(uid) == null) return Refused("You are not on a team.");
            RemoveFromTeam(uid, $"{name} left your team.");
            return Done("You left your team.");
        }

        public BondResult Kick(string uid, string otherUid, string otherName)
        {
            Team team = TeamOf(uid);
            if (team == null) return Refused("You are not on a team.");
            if (team.LeaderUid != uid) return Refused("Only the team leader removes members.");
            if (uid == otherUid) return Refused("Use Leave team to leave.");
            if (team.Find(otherUid) == null) return Refused($"{otherName} is not on your team.");
            RemoveFromTeam(otherUid, $"{otherName} was removed from your team.");
            Notify(otherUid, "You were removed from your team.");
            return Done($"{otherName} is no longer on your team.");
        }

        public BondResult EndAlliance(string uid, string name, string otherUid, string otherName)
        {
            if (Data.Allies.RemoveAll(a => a.Joins(uid, otherUid)) == 0) return Refused($"{otherName} is not your ally.");
            Notify(otherUid, $"{name} ended your alliance.");
            return Done($"{otherName} is no longer your ally.");
        }

        void RemoveFromTeam(string uid, string news)
        {
            Team team = TeamOf(uid);
            team.Members.RemoveAll(m => m.Uid == uid);
            Data.Requests.RemoveAll(r => r.Kind == BondKind.Team && r.FromUid == uid);
            foreach (TeamMember member in team.Members) Notify(member.Uid, news);

            if (team.Members.Count == 1)
            {
                Notify(team.Members[0].Uid, "Your team has ended, because nobody else is left on it.");
                Data.Teams.Remove(team);
            }
            else if (team.LeaderUid == uid)
            {
                TeamMember next = team.Members.OrderBy(m => m.JoinedUtcTicks).First();
                team.LeaderUid = next.Uid;
                foreach (TeamMember member in team.Members) Notify(member.Uid, member == next ? "You now lead your team." : $"{next.Name} now leads your team.");
            }
        }

        // ================= Upkeep =================

        /// <summary>Tells a player something now, or keeps it for their next login.</summary>
        void Notify(string uid, string message)
        {
            if (isOnline(uid))
            {
                tell(uid, message);
                return;
            }
            if (!Data.News.TryGetValue(uid, out List<string> news)) Data.News[uid] = news = new List<string>();
            news.Add(message);
            if (news.Count > MaxNews) news.RemoveAt(0);
        }

        /// <summary>Drops requests nobody answered in time and refusals that no longer count. True when a request was dropped.</summary>
        public bool Expire(long now)
        {
            long cooldown = TimeSpan.FromMinutes(config.DeclineCooldownMinutes).Ticks;
            foreach (string key in Data.Declined.Where(kv => now - kv.Value >= cooldown).Select(kv => kv.Key).ToList()) Data.Declined.Remove(key);
            long lifetime = TimeSpan.FromHours(config.RequestExpiryHours).Ticks;
            return Data.Requests.RemoveAll(r => now - r.SentUtcTicks >= lifetime) > 0;
        }

        /// <summary>A player logged in: records their present name and returns what happened while they were away.</summary>
        public List<string> Login(string uid, string name)
        {
            TeamMember member = TeamOf(uid)?.Find(uid);
            if (member != null) member.Name = name;
            foreach (AllyBond ally in AlliesOf(uid))
            {
                if (ally.UidA == uid) ally.NameA = name;
                else ally.NameB = name;
            }
            foreach (BondRequest request in Data.Requests)
            {
                if (request.FromUid == uid) request.FromName = name;
                if (request.ToUid == uid) request.ToName = name;
            }
            return Data.News.Remove(uid, out List<string> news) ? news : new List<string>();
        }

        /// <summary>Removes every trace of a player (used for test players).</summary>
        public void Forget(string uid)
        {
            TeamMember member = TeamOf(uid)?.Find(uid);
            if (member != null) RemoveFromTeam(uid, $"{member.Name} left your team.");
            Data.Allies.RemoveAll(a => a.Has(uid));
            Data.Requests.RemoveAll(r => r.FromUid == uid || r.ToUid == uid);
            Data.News.Remove(uid);
        }
    }
}
