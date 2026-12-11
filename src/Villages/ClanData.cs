using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace ShinobiArts
{
    // Hidden Villages Phase 2: player-founded clans and land parcels inside a village.

    public enum ClanRank
    {
        Member = 0,
        /// <summary>Trusted by the clan head: can invite and kick members and build anywhere on clan land.</summary>
        Elder = 1,
        Head = 2
    }

    public class ClanMember
    {
        public string Name;
        public ClanRank Rank;
        public long JoinedUtcTicks;
    }

    /// <summary>A clan founded by players inside a hidden village. Sits on top of the heritage clan attribute (shinobiarts:clan).</summary>
    public class Clan
    {
        public int Id;
        public string Name;
        public int VillageId;
        public string HeadUid;
        public string FounderName;
        public long FoundedUtcTicks;

        /// <summary>Optional heritage clan code (uchiha, hyuuga...) an admin linked to this clan. Display only for now.</summary>
        public string Heritage;

        /// <summary>Every clan member may build anywhere on clan land (otherwise only the head and elders, plus home owners in their homes).</summary>
        public bool MembersCanBuild = true;
        /// <summary>Villagers who are not in the clan may open doors, gates and trapdoors on clan land.</summary>
        public bool VillagersUseDoors = true;
        /// <summary>Villagers who are not in the clan may use blocks (chests, stations...) on clan land.</summary>
        public bool VillagersUseBlocks;

        public Dictionary<string, ClanMember> Members = new();
        public Dictionary<string, long> Invites = new();
        public Dictionary<string, string> InviteNames = new();

        // ---- Village Hall ----

        /// <summary>Clan head vote: voter UID to candidate UID. Opens when the head is away ClanHeadInactiveDays, or by motion.</summary>
        public Dictionary<string, string> Votes = new();
        public long VoteOpenedUtcTicks;
        public bool ForcedVote;
        public Dictionary<string, long> Banned = new();
        public List<Motion> Motions = new();
        public int NextMotionId = 1;
        public List<LogEntry> Log = new();
        public int ChatGroupUid;

        [JsonIgnore] public ClanMember Head => HeadUid != null && Members.TryGetValue(HeadUid, out var m) ? m : null;
        [JsonIgnore] public string HeadName => Head?.Name ?? "nobody";

        public ClanRank RankOf(string uid) => Members.TryGetValue(uid, out var m) ? m.Rank : (ClanRank)(-1);
        public bool IsOfficer(string uid) => Members.TryGetValue(uid, out var m) && m.Rank >= ClanRank.Elder;

        [JsonIgnore]
        public IEnumerable<KeyValuePair<string, ClanMember>> SortedMembers =>
            Members.OrderByDescending(kv => kv.Value.Rank).ThenBy(kv => kv.Value.JoinedUtcTicks);
    }

    public enum ParcelKind
    {
        /// <summary>Land the Kage grants to a clan. Holds homes and clan communal buildings.</summary>
        Clan = 0,
        /// <summary>Land a clan head grants to one clan member.</summary>
        Home = 1,
        /// <summary>A communal building of the village (ClanId 0) or of a clan. Members and permit pass holders may use it.</summary>
        Communal = 2
    }

    /// <summary>
    /// A piece of land inside a village with its own land claim. Parcels nest: village > clan parcel > home or clan communal.
    /// Each claim covers its own rectangle minus the parcels inside it, so exactly one mod claim rules any spot.
    /// </summary>
    public class Parcel
    {
        public int Id;
        public ParcelKind Kind;
        public int VillageId;
        /// <summary>Owning clan; 0 for a village communal parcel.</summary>
        public int ClanId;
        /// <summary>Clan parcel this one sits in (homes and clan communals); 0 for top-level parcels.</summary>
        public int ParentId;
        /// <summary>Home owner.</summary>
        public string OwnerUid;
        public string OwnerName;
        public string Name;
        public string GrantedByName;
        public long CreatedUtcTicks;

        /// <summary>X/Z bounds, max exclusive. Claims span the full world height.</summary>
        public int MinX, MinZ, MaxX, MaxZ;

        /// <summary>Home household (guests), by player UID: name.</summary>
        public Dictionary<string, string> Guests = new();

        /// <summary>Household rank per guest: 0 Visitor (doors + blocks), 1 Resident (also builds), 2 Co-owner (also manages the household).
        /// A guest missing here is a Resident, which matches the full access guests had before.</summary>
        public Dictionary<string, int> GuestRanks = new();

        /// <summary>Home: members of the home's clan may open doors here / use blocks here.</summary>
        public bool ClanDoors;
        public bool ClanBlocks;

        public int GuestRank(string uid) => Guests.ContainsKey(uid) ? (GuestRanks.TryGetValue(uid, out int r) ? r : 1) : -1;

        /// <summary>Anyone may open doors, gates and trapdoors here (homes and communal buildings).</summary>
        public bool DoorsOpen;

        /// <summary>Bumped to invalidate every permit pass issued for this parcel.</summary>
        public int PassSerial = 1;

        [JsonIgnore] public int SizeX => MaxX - MinX;
        [JsonIgnore] public int SizeZ => MaxZ - MinZ;
        [JsonIgnore] public int CenterX => (MinX + MaxX) / 2;
        [JsonIgnore] public int CenterZ => (MinZ + MaxZ) / 2;
        [JsonIgnore] public ParcelRect Rect => new ParcelRect(MinX, MinZ, MaxX, MaxZ);

        public bool Contains(double x, double z) => x >= MinX && x < MaxX && z >= MinZ && z < MaxZ;
    }

    /// <summary>X/Z rectangle with exclusive max.</summary>
    public readonly struct ParcelRect
    {
        public readonly int MinX, MinZ, MaxX, MaxZ;
        public ParcelRect(int minX, int minZ, int maxX, int maxZ) { MinX = minX; MinZ = minZ; MaxX = maxX; MaxZ = maxZ; }

        public int SizeX => MaxX - MinX;
        public int SizeZ => MaxZ - MinZ;
        public bool Empty => MaxX <= MinX || MaxZ <= MinZ;

        public bool Intersects(ParcelRect o) => MinX < o.MaxX && o.MinX < MaxX && MinZ < o.MaxZ && o.MinZ < MaxZ;
        public bool Inside(ParcelRect outer) => MinX >= outer.MinX && MaxX <= outer.MaxX && MinZ >= outer.MinZ && MaxZ <= outer.MaxZ;

        /// <summary>Splits this rectangle into up to four pieces that cover it minus the hole.</summary>
        public IEnumerable<ParcelRect> Minus(ParcelRect hole)
        {
            if (!Intersects(hole)) { yield return this; yield break; }
            int hx0 = Math.Max(MinX, hole.MinX), hx1 = Math.Min(MaxX, hole.MaxX);
            int hz0 = Math.Max(MinZ, hole.MinZ), hz1 = Math.Min(MaxZ, hole.MaxZ);
            if (hz0 > MinZ) yield return new ParcelRect(MinX, MinZ, MaxX, hz0);           // north strip
            if (hz1 < MaxZ) yield return new ParcelRect(MinX, hz1, MaxX, MaxZ);           // south strip
            if (hx0 > MinX) yield return new ParcelRect(MinX, hz0, hx0, hz1);             // west piece
            if (hx1 < MaxX) yield return new ParcelRect(hx1, hz0, MaxX, hz1);             // east piece
        }

        /// <summary>The area of <paramref name="r"/> not covered by any hole, as disjoint rectangles.</summary>
        public static List<ParcelRect> Subtract(ParcelRect r, IEnumerable<ParcelRect> holes)
        {
            var pieces = new List<ParcelRect> { r };
            foreach (var h in holes)
            {
                var next = new List<ParcelRect>();
                foreach (var p in pieces) next.AddRange(p.Minus(h).Where(x => !x.Empty));
                pieces = next;
            }
            return pieces;
        }
    }
}
