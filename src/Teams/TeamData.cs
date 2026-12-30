using System.Collections.Generic;
using System.Linq;

namespace ShinobiArts
{
    public class TeamMember
    {
        public string Uid;
        public string Name;
        public long JoinedUtcTicks;
    }

    /// <summary>A team of players. Lasts across logouts until one member is left.</summary>
    public class Team
    {
        public int Id;
        public string LeaderUid;

        /// <summary>Members, longest-standing first.</summary>
        public List<TeamMember> Members = new();

        public TeamMember Find(string uid) => Members.FirstOrDefault(m => m.Uid == uid);
    }

    /// <summary>Two players who are personal allies.</summary>
    public class AllyBond
    {
        public string UidA, NameA;
        public string UidB, NameB;
        public long SinceUtcTicks;

        public bool Has(string uid) => UidA == uid || UidB == uid;
        public bool Joins(string uid, string other) => (UidA == uid && UidB == other) || (UidA == other && UidB == uid);
        public string OtherUid(string uid) => UidA == uid ? UidB : UidA;
        public string OtherName(string uid) => UidA == uid ? NameB : NameA;
    }

    public enum BondKind
    {
        Team = 0,
        Ally = 1
    }

    /// <summary>An unanswered request to join the sender's team, or to become allies.</summary>
    public class BondRequest
    {
        public BondKind Kind;
        public string FromUid, FromName;
        public string ToUid, ToName;
        public long SentUtcTicks;

        public bool Is(BondKind kind, string from, string to) => Kind == kind && FromUid == from && ToUid == to;
    }

    public class TeamSaveData
    {
        public int NextTeamId = 1;
        public List<Team> Teams = new();
        public List<AllyBond> Allies = new();
        public List<BondRequest> Requests = new();

        /// <summary>Declined requests, by <see cref="TeamBook.DeclineKey"/>, with the time (UTC ticks) of the refusal.</summary>
        public Dictionary<string, long> Declined = new();

        /// <summary>News for players who were offline when it happened, by player UID. Shown at their next login.</summary>
        public Dictionary<string, List<string>> News = new();
    }
}
