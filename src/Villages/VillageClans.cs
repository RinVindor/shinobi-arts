using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Hidden villages Phase 2: player-founded clans, clan parcels granted by the Kage, home parcels
    /// granted by the clan head, and communal parcels that permit pass holders may use.
    /// </summary>
    public partial class VillageSystem
    {
        // ================= Public API =================

        public IReadOnlyList<Clan> Clans => data.Clans;
        public IReadOnlyList<Parcel> Parcels => data.Parcels;

        /// <summary>The player-founded clan this player belongs to, or null.</summary>
        public Clan GetClanOf(string playerUid)
        {
            if (playerUid == null) return null;
            foreach (var c in data.Clans) if (c.Members.ContainsKey(playerUid)) return c;
            return null;
        }

        public Clan GetClanById(int id) => data.Clans.FirstOrDefault(c => c.Id == id);

        public Clan GetClanByName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            name = name.Trim();
            return data.Clans.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        public Parcel GetParcelById(int id) => data.Parcels.FirstOrDefault(p => p.Id == id);

        /// <summary>The innermost parcel at this position (a home or clan communal before its clan parcel), or null.</summary>
        public Parcel GetParcelAt(double x, double z)
        {
            Parcel best = null;
            foreach (var p in data.Parcels)
            {
                if (!p.Contains(x, z)) continue;
                if (best == null || p.ParentId != 0) best = p;
            }
            return best;
        }

        public IEnumerable<Clan> ClansOf(Village v) => data.Clans.Where(c => c.VillageId == v.Id);
        public IEnumerable<Parcel> ParcelsOf(Village v) => data.Parcels.Where(p => p.VillageId == v.Id);
        public IEnumerable<Parcel> ParcelsOf(Clan c) => data.Parcels.Where(p => p.ClanId == c.Id);
        IEnumerable<Parcel> ChildrenOf(Parcel p) => data.Parcels.Where(x => x.ParentId == p.Id);

        public string ParcelLabel(Parcel p)
        {
            switch (p.Kind)
            {
                case ParcelKind.Clan: return $"{GetClanById(p.ClanId)?.Name ?? "?"} clan land";
                case ParcelKind.Home: return $"{p.OwnerName}'s home";
                default: return p.ClanId == 0 ? p.Name : $"{p.Name} ({GetClanById(p.ClanId)?.Name ?? "?"} clan)";
            }
        }

        // ================= Parcel claims =================

        LandClaim BuildParcelClaim(Village v, Parcel p)
        {
            var areas = ParcelRect.Subtract(p.Rect, ChildrenOf(p).Select(c => c.Rect).Concat(NpcHoles(v)));
            string tag = ParcelClaimTag.Make(p);
            var clan = p.ClanId != 0 ? GetClanById(p.ClanId) : null;
            if (p.ClanId != 0 && clan == null) return null;

            switch (p.Kind)
            {
                case ParcelKind.Clan:
                    {
                        var claim = NewClaim($"the {clan.Name} clan of {v.Name}", $"{clan.Name} clan land {tag}", areas);
                        foreach (var kv in v.Members)
                        {
                            if (clan.Members.ContainsKey(kv.Key)) continue;
                            var flags = EnumBlockAccessFlags.None;
                            if (clan.VillagersUseDoors) flags |= EnumBlockAccessFlags.Traverse;
                            if (clan.VillagersUseBlocks) flags |= UseFlags;
                            if (Config.VillageOfficersBuildOnClanLand && kv.Value.Rank >= VillageRank.Advisor) flags = AllFlags;
                            Permit(claim, kv.Key, kv.Value.Name, flags);
                        }
                        foreach (var kv in clan.Members)
                        {
                            var flags = UseFlags;
                            if (clan.MembersCanBuild || kv.Value.Rank >= ClanRank.Elder) flags |= EnumBlockAccessFlags.BuildOrBreak;
                            Permit(claim, kv.Key, kv.Value.Name, flags);
                        }
                        claim.AllowTraverseEveryone = v.OutsidersUseDoors && clan.VillagersUseDoors;
                        claim.AllowUseEveryone = v.OutsidersUseBlocks && clan.VillagersUseBlocks;
                        return claim;
                    }
                case ParcelKind.Home:
                    {
                        var claim = NewClaim($"{p.OwnerName}'s home", $"Home of {p.OwnerName} {tag}", areas);
                        Permit(claim, p.OwnerUid, p.OwnerName, AllFlags);
                        foreach (var g in p.Guests) Permit(claim, g.Key, g.Value, p.GuestRank(g.Key) >= 1 ? AllFlags : UseFlags);
                        if (clan != null && (p.ClanDoors || p.ClanBlocks))
                        {
                            var cf = EnumBlockAccessFlags.None;
                            if (p.ClanDoors) cf |= EnumBlockAccessFlags.Traverse;
                            if (p.ClanBlocks) cf |= UseFlags;
                            foreach (var kv in clan.Members) if (kv.Key != p.OwnerUid && !p.Guests.ContainsKey(kv.Key)) Permit(claim, kv.Key, kv.Value.Name, cf);
                        }
                        if (Config.ClanHeadBuildsInHomes && clan?.HeadUid != null) Permit(claim, clan.HeadUid, clan.HeadName, AllFlags);
                        claim.AllowTraverseEveryone = p.DoorsOpen;
                        return claim;
                    }
                default:
                    {
                        var claim = NewClaim(p.Name, $"{p.Name} {tag}", areas);
                        if (clan == null)
                        {
                            foreach (var kv in v.Members) Permit(claim, kv.Key, kv.Value.Name, kv.Value.Rank >= VillageRank.Advisor ? AllFlags : UseFlags);
                        }
                        else
                        {
                            foreach (var kv in clan.Members) Permit(claim, kv.Key, kv.Value.Name, kv.Value.Rank >= ClanRank.Elder ? AllFlags : UseFlags);
                        }
                        claim.AllowTraverseEveryone = p.DoorsOpen;
                        return claim;
                    }
            }
        }

        // ================= Clan membership =================

        string CheckClanName(string name, Clan ignore = null)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Give your clan a name.";
            if (name.Length < 3 || name.Length > Config.MaxClanNameLength) return $"Clan names must be 3 to {Config.MaxClanNameLength} characters.";
            if (name.Contains('[') || name.Contains(']')) return "Clan names can't contain [ or ].";
            var dup = GetClanByName(name);
            if (dup != null && dup != ignore) return $"There is already a clan named {dup.Name}.";
            return null;
        }

        Clan CreateClan(Village v, string name, string headUid, string headName)
        {
            long now = Now;
            var c = new Clan
            {
                Id = data.NextClanId++,
                Name = name,
                VillageId = v.Id,
                HeadUid = headUid,
                FounderName = headName,
                FoundedUtcTicks = now,
                VillagersUseDoors = Config.VillagersUseClanDoorsByDefault,
                VillagersUseBlocks = Config.VillagersUseClanBlocksByDefault
            };
            c.Members[headUid] = new ClanMember { Name = headName, Rank = ClanRank.Head, JoinedUtcTicks = now };
            data.Clans.Add(c);
            MarkDirty(v);
            sapi.Logger.Notification("[shinobiarts] {0} founded clan {1} in {2}.", headName, name, v.Name);
            return c;
        }

        void AddClanMember(Clan c, string uid, string name, ClanRank rank = ClanRank.Member)
        {
            c.Members[uid] = new ClanMember { Name = name, Rank = rank, JoinedUtcTicks = Now };
            c.Invites.Remove(uid);
            c.InviteNames.Remove(uid);
            MarkDirty(GetVillageById(c.VillageId));
        }

        /// <summary>
        /// Removes a player from their clan: their homes on clan land go back to the clan, and when they led it
        /// the longest-serving elder (or member) takes over. A clan with nobody left is dissolved.
        /// Returns a message for the clan, or null.
        /// </summary>
        string DropFromClan(Clan c, string uid)
        {
            if (c == null || !c.Members.TryGetValue(uid, out var m)) return null;
            c.Members.Remove(uid);
            foreach (var home in ParcelsOf(c).Where(p => p.Kind == ParcelKind.Home && p.OwnerUid == uid).ToList()) data.Parcels.Remove(home);
            var v = GetVillageById(c.VillageId);
            MarkDirty(v);

            if (c.Members.Count == 0)
            {
                DeleteClan(c);
                return null;
            }
            if (c.HeadUid == uid)
            {
                var next = c.SortedMembers.First();
                SetClanHead(c, next.Key);
                return $"{m.Name} no longer leads the {c.Name} clan. {next.Value.Name} is the new clan head.";
            }
            return null;
        }

        void SetClanHead(Clan c, string uid)
        {
            c.VoteOpenedUtcTicks = 0;
            c.ForcedVote = false;
            c.Votes.Clear();
            if (c.HeadUid != null && c.Members.TryGetValue(c.HeadUid, out var old)) old.Rank = ClanRank.Elder;
            c.HeadUid = uid;
            if (c.Members.TryGetValue(uid, out var m)) m.Rank = ClanRank.Head;
            MarkDirty(GetVillageById(c.VillageId));
        }

        void DeleteClan(Clan c)
        {
            data.Parcels.RemoveAll(p => p.ClanId == c.Id);
            data.Clans.Remove(c);
            MarkDirty(GetVillageById(c.VillageId));
            sapi.Logger.Notification("[shinobiarts] Clan {0} dissolved.", c.Name);
        }

        /// <summary>Called by Phase 1 whenever a player stops being a village member.</summary>
        void OnLeftVillage(Village v, string uid)
        {
            var c = GetClanOf(uid);
            if (c != null && c.VillageId == v.Id)
            {
                string msg = DropFromClan(c, uid);
                if (msg != null) BroadcastClan(c, msg);
            }
            // Clan invites from this village no longer make sense for someone who is out; keep them, accepting re-joins.
        }

        /// <summary>Called by Phase 1 when a village is deleted.</summary>
        void OnVillageDeleted(Village v)
        {
            data.Parcels.RemoveAll(p => p.VillageId == v.Id);
            data.Clans.RemoveAll(c => c.VillageId == v.Id);
        }

        void BroadcastClan(Clan c, string msg)
        {
            foreach (var uid in c.Members.Keys) Tell(OnlinePlayer(uid), msg);
            AddLog(c?.Log, msg);
        }

        /// <summary>Clan heads of the village other than the Kage: the Kage's electors once clans exist.</summary>
        List<string> ClanHeadVoters(Village v) =>
            ClansOf(v).Select(c => c.HeadUid).Where(uid => uid != null && uid != v.LeaderUid && v.Members.ContainsKey(uid)).Distinct().ToList();

        // ================= Parcel geometry =================

        /// <summary>Returns null when the rectangle may become a parcel of this kind, else the reason it may not.</summary>
        string CheckParcelSite(Village v, ParcelRect r, ParcelKind kind, Parcel parent, int maxSize, Parcel ignore = null)
        {
            if (r.SizeX < Config.MinParcelSize || r.SizeZ < Config.MinParcelSize)
                return $"A parcel must be at least {Config.MinParcelSize} x {Config.MinParcelSize} blocks.";
            if (r.SizeX > maxSize || r.SizeZ > maxSize)
                return $"This kind of parcel can be at most {maxSize} x {maxSize} blocks (selection is {r.SizeX} x {r.SizeZ}).";

            if (parent == null)
            {
                if (!r.Inside(new ParcelRect(v.MinX, v.MinZ, v.MaxX, v.MaxZ))) return $"The selection must lie fully inside {v.Name}.";
                var hit = ParcelsOf(v).FirstOrDefault(p => p.ParentId == 0 && p != ignore && p.Rect.Intersects(r));
                if (hit != null) return $"The selection overlaps {ParcelLabel(hit)} (parcel #{hit.Id}).";
            }
            else
            {
                if (!r.Inside(parent.Rect)) return $"The selection must lie fully inside {ParcelLabel(parent)} (parcel #{parent.Id}).";
                var hit = ChildrenOf(parent).FirstOrDefault(p => p != ignore && p.Rect.Intersects(r));
                if (hit != null) return $"The selection overlaps {ParcelLabel(hit)} (parcel #{hit.Id}).";
            }
            return null;
        }

        /// <summary>The clan parcel of this clan that fully contains the rectangle, or null.</summary>
        Parcel ClanParcelContaining(Clan c, ParcelRect r) =>
            ParcelsOf(c).FirstOrDefault(p => p.Kind == ParcelKind.Clan && r.Inside(p.Rect));

        Parcel AddParcel(Village v, ParcelKind kind, ParcelRect r, int clanId, int parentId, string name, string ownerUid, string ownerName, string grantedBy)
        {
            var p = new Parcel
            {
                Id = data.NextParcelId++,
                Kind = kind,
                VillageId = v.Id,
                ClanId = clanId,
                ParentId = parentId,
                OwnerUid = ownerUid,
                OwnerName = ownerName,
                Name = name,
                GrantedByName = grantedBy,
                CreatedUtcTicks = Now,
                MinX = r.MinX,
                MinZ = r.MinZ,
                MaxX = r.MaxX,
                MaxZ = r.MaxZ
            };
            data.Parcels.Add(p);
            MarkDirty(v);
            sapi.Logger.Notification("[shinobiarts] Parcel #{0} ({1}) {2} x {3} created in {4} by {5}.", p.Id, kind, r.SizeX, r.SizeZ, v.Name, grantedBy);
            return p;
        }

        void DeleteParcel(Parcel p)
        {
            foreach (var child in ChildrenOf(p).ToList()) data.Parcels.Remove(child);
            data.Parcels.Remove(p);
            MarkDirty(GetVillageById(p.VillageId));
        }

        // ================= Parcel border messages =================

        readonly Dictionary<string, int> lastParcelAt = new();

        void CheckParcelBorders(IServerPlayer p, double x, double z)
        {
            if (!Config.ShowParcelMessages) return;
            var parcel = GetParcelAt(x, z);
            // Report the parcel that gets a title: clan land or communal; homes fall back to their clan land.
            if (parcel != null && parcel.Kind == ParcelKind.Home) parcel = GetParcelById(parcel.ParentId);
            int id = parcel?.Id ?? 0;
            lastParcelAt.TryGetValue(p.PlayerUID, out int was);
            if (id == was) return;
            lastParcelAt[p.PlayerUID] = id;
            if (parcel == null) return;
            // Don't re-announce the clan land when stepping back out of a communal building inside it.
            if (parcel.Kind == ParcelKind.Clan && was != 0 && GetParcelById(was)?.ParentId == parcel.Id) return;
            sapi.SendIngameDiscovery(p, "shinobiarts-parcel-" + parcel.Id, "Entering " + ParcelLabel(parcel));
        }
    }
}
