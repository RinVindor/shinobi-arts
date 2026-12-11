using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace ShinobiArts
{
    public enum VillageRank
    {
        Member = 0,
        /// <summary>Trusted by the Kage: can invite and kick members and build anywhere in the village.</summary>
        Advisor = 1,
        Kage = 2
    }

    public class VillageMember
    {
        public string Name;
        public VillageRank Rank;
        public long JoinedUtcTicks;
    }

    /// <summary>One hidden village. The mod owns its land claim; this record is the source of truth.</summary>
    public class Village
    {
        public int Id;
        public string Name;
        public string FounderUid;
        public string FounderName;
        public string LeaderUid;
        public long FoundedUtcTicks;

        /// <summary>False while waiting for admin approval; such a village has no land claim yet.</summary>
        public bool Approved = true;

        /// <summary>Village borders on the X/Z plane. Max is exclusive. The claim spans the full world height.</summary>
        public int MinX, MinZ, MaxX, MaxZ;

        public bool MembersCanBuild = true;
        public bool OutsidersUseDoors;
        public bool OutsidersUseBlocks;

        /// <summary>Members by player UID.</summary>
        public Dictionary<string, VillageMember> Members = new();

        /// <summary>Open invites: player UID to expiry (UTC ticks).</summary>
        public Dictionary<string, long> Invites = new();

        /// <summary>Invitee names, for listing invites.</summary>
        public Dictionary<string, string> InviteNames = new();

        /// <summary>Succession vote: voter UID to candidate UID.</summary>
        public Dictionary<string, string> Votes = new();

        /// <summary>When the current succession vote opened (UTC ticks), 0 when no vote is open.</summary>
        public long VoteOpenedUtcTicks;

        // ---- Kage hat ----

        /// <summary>Serial of the village's current Kage hat; 0 = no hat yet. Hats with an older serial are retired.</summary>
        public int HatSerial;

        /// <summary>Kage the current hat belongs to.</summary>
        public string HatOwnerUid;

        /// <summary>Hat design, copied onto the new hat when a new Kage takes office: cloth colour and symbol (base64 mask).</summary>
        public string HatColor;
        public string HatMask;

        /// <summary>The current Kage is owed a new hat (they were offline when they took office).</summary>
        public bool HatPending;

        // ---- Village Hall ----

        /// <summary>The current Kage vote was opened by a passed motion of no confidence, so the Kage's return does not cancel it.</summary>
        public bool ForcedVote;

        /// <summary>Players asking to join: UID to name, and UID to when they asked (UTC ticks).</summary>
        public Dictionary<string, string> Requests = new();
        public Dictionary<string, long> RequestTimes = new();

        /// <summary>Exiled players: UID to the time (UTC ticks) they may join again.</summary>
        public Dictionary<string, long> Banned = new();

        public List<Motion> Motions = new();
        public int NextMotionId = 1;

        /// <summary>Recent events, newest last.</summary>
        public List<LogEntry> Log = new();

        /// <summary>Vanilla player group (chat tab) the mod keeps in sync with the members; 0 = none yet.</summary>
        public int ChatGroupUid;

        [JsonIgnore] public int SizeX => MaxX - MinX;
        [JsonIgnore] public int SizeZ => MaxZ - MinZ;
        [JsonIgnore] public int CenterX => (MinX + MaxX) / 2;
        [JsonIgnore] public int CenterZ => (MinZ + MaxZ) / 2;

        public bool Contains(double x, double z) => x >= MinX && x < MaxX && z >= MinZ && z < MaxZ;

        [JsonIgnore] public VillageMember Leader => LeaderUid != null && Members.TryGetValue(LeaderUid, out var m) ? m : null;

        [JsonIgnore] public string LeaderName => Leader?.Name ?? "nobody";

        public VillageRank RankOf(string uid) => Members.TryGetValue(uid, out var m) ? m.Rank : (VillageRank)(-1);

        public bool IsOfficer(string uid) => Members.TryGetValue(uid, out var m) && m.Rank >= VillageRank.Advisor;

        /// <summary>Shortest distance in blocks between this village's border and the given rectangle (0 when they touch or overlap).</summary>
        public double DistanceTo(int minX, int minZ, int maxX, int maxZ)
        {
            int gx = Math.Max(0, Math.Max(minX - MaxX, MinX - maxX));
            int gz = Math.Max(0, Math.Max(minZ - MaxZ, MinZ - maxZ));
            return Math.Sqrt((double)gx * gx + (double)gz * gz);
        }

        [JsonIgnore]
        public IEnumerable<KeyValuePair<string, VillageMember>> SortedMembers =>
            Members.OrderByDescending(kv => kv.Value.Rank).ThenBy(kv => kv.Value.JoinedUtcTicks);
    }

    public enum MotionKind
    {
        /// <summary>Remove the leader: passing opens a leader vote at once.</summary>
        NoConfidence = 0,
        /// <summary>Remove a member and keep them out for a while.</summary>
        Exile = 1,
        /// <summary>Turn a rule on or off.</summary>
        Rule = 2
    }

    /// <summary>A yes/no vote opened by an officer (Village Hall).</summary>
    public class Motion
    {
        public int Id;
        public MotionKind Kind;
        public string TargetUid;
        public string TargetName;
        public string Rule;
        public bool RuleOn;
        public string ByUid;
        public string ByName;
        public long OpenedUtcTicks;
        public HashSet<string> Yes = new();
        public HashSet<string> No = new();
    }

    public class LogEntry
    {
        public long Ticks;
        public string Text;
    }

    public class VillageSaveData
    {
        public int NextId = 1;
        public List<Village> Villages = new();

        /// <summary>Last time each player was seen online (UTC ticks), for the roster and the inactive-Kage timer.</summary>
        public Dictionary<string, long> LastSeen = new();

        // Phase 2
        public int NextClanId = 1;
        public int NextParcelId = 1;
        public List<Clan> Clans = new();
        public List<Parcel> Parcels = new();

        // Village Hall: chat groups the mod made, so it can remove them when their village or clan is gone.
        public HashSet<int> ChatGroups = new();

        /// <summary>Test players made by /hvadmin fake (uid -> name). Uids start with "fake-".</summary>
        public Dictionary<string, string> FakePlayers = new();
    }
}
