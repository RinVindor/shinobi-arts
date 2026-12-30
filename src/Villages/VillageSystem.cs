using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Hidden villages (Phase 1): founding, membership, roster, leadership and succession.
    /// Each approved village owns one land claim that the mod creates and keeps in sync.
    /// The claim has no player owner, so vanilla /land commands cannot change it.
    /// </summary>
    public partial class VillageSystem : ModSystem
    {
        public const string ConfigFile = "shinobiarts-villages.json";
        public const string SaveKey = "shinobiarts-villages";
        public const string AdminPrivilege = "shinobiartsvillageadmin";

        /// <summary>Marker in a claim's description that tells the mod the claim belongs to a village.</summary>
        const string ClaimTag = "[sa:village:";
        static readonly Regex ClaimTagRegex = new Regex(@"\[sa:village:(\d+)\]");

        const int PreviewHighlightSlot = 47;

        ICoreServerAPI sapi;
        public VillageConfig Config { get; private set; }
        VillageSaveData data = new();

        /// <summary>Claims this session added, by village id, then by key ("v" for the village land, "p&lt;id&gt;" per parcel).</summary>
        readonly Dictionary<int, Dictionary<string, LandClaim>> liveClaims = new();
        readonly HashSet<int> dirtyClaims = new();
        bool claimsReady;

        /// <summary>Village each online player stood in at the last border check (0 = none).</summary>
        readonly Dictionary<string, int> lastVillageAt = new();

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override double ExecuteOrder() => 0.3;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            Config = VillageConfig.Load(api, ConfigFile);

            api.Permissions.RegisterPrivilege(AdminPrivilege, "Shinobi Arts hidden village admin commands", true);

            api.Event.SaveGameLoaded += Load;
            api.Event.GameWorldSave += Save;
            api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
            {
                ReconcileClaims();
                claimsReady = true;
            });
            api.Event.PlayerNowPlaying += OnPlayerJoin;
            api.Event.PlayerDisconnect += OnPlayerLeave;

            api.Event.RegisterGameTickListener(_ => FlushClaims(), 500);
            api.Event.RegisterGameTickListener(_ => CheckBorders(), 1000);
            api.Event.RegisterGameTickListener(_ => SlowTick(), 30000);

            RegisterCommands(api);
            RegisterPhase2Commands(api);
            StartHall(api);
        }

        // ================= Public API for other systems =================

        public IReadOnlyList<Village> All => data.Villages;

        /// <summary>The village this player belongs to, or null.</summary>
        public Village GetVillageOf(string playerUid)
        {
            if (playerUid == null) return null;
            foreach (var v in data.Villages) if (v.Members.ContainsKey(playerUid)) return v;
            return null;
        }

        /// <summary>The approved village whose land contains this position, or null.</summary>
        public Village GetVillageAt(double x, double z)
        {
            foreach (var v in data.Villages) if (v.Approved && v.Contains(x, z)) return v;
            return null;
        }

        public Village GetVillageByName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            name = name.Trim();
            return data.Villages.FirstOrDefault(v => v.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        }

        public Village GetVillageById(int id) => data.Villages.FirstOrDefault(v => v.Id == id);

        // ================= Save / load =================

        void Load()
        {
            try
            {
                var bytes = sapi.WorldManager.SaveGame.GetData(SaveKey);
                if (bytes != null && bytes.Length > 0)
                    data = JsonConvert.DeserializeObject<VillageSaveData>(Encoding.UTF8.GetString(bytes)) ?? new();
            }
            catch (Exception ex)
            {
                sapi.Logger.Error("[shinobiarts] Could not read hidden village data: {0}", ex.Message);
                data = new();
            }
            data.Villages ??= new();
            data.LastSeen ??= new();
            data.FakePlayers ??= new();
            foreach (var v in data.Villages)
            {
                v.Members ??= new();
                v.Invites ??= new();
                v.InviteNames ??= new();
                v.Votes ??= new();
                v.Requests ??= new();
                v.RequestTimes ??= new();
                v.Banned ??= new();
                v.Motions ??= new();
                v.Log ??= new();
                foreach (var m in v.Motions) { m.Yes ??= new(); m.No ??= new(); }
            }
            data.Clans ??= new();
            data.Parcels ??= new();
            data.ChatGroups ??= new();
            foreach (var c in data.Clans)
            {
                c.Members ??= new();
                c.Invites ??= new();
                c.InviteNames ??= new();
                c.Votes ??= new();
                c.Banned ??= new();
                c.Motions ??= new();
                c.Log ??= new();
                foreach (var m in c.Motions) { m.Yes ??= new(); m.No ??= new(); }
            }
            foreach (var p in data.Parcels) { p.Guests ??= new(); p.GuestRanks ??= new(); }
        }

        void Save()
        {
            sapi.WorldManager.SaveGame.StoreData(SaveKey, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(data)));
        }

        // ================= Land claims =================
        // Phase 2: each village owns several claims: the village land minus its top-level parcels, and one claim per
        // parcel (its rectangle minus the parcels inside it). Exactly one mod claim rules any spot, so the innermost
        // parcel decides who may build or use there. Claims are only re-sent when their content changed.

        void MarkDirty(Village v)
        {
            if (v != null) { dirtyClaims.Add(v.Id); groupsDirty.Add(v.Id); }
            else groupsCleanup = true;
            hallDirty = true;
        }

        static int? ParseClaimTag(LandClaim claim)
        {
            if (claim?.Description == null) return null;
            var m = ClaimTagRegex.Match(claim.Description);
            if (m.Success && int.TryParse(m.Groups[1].Value, out int id)) return id;
            var pm = ParcelClaimTag.Regex.Match(claim.Description);
            if (pm.Success && int.TryParse(pm.Groups[2].Value, out int vid)) return vid;
            return null;
        }

        static string ClaimSignature(LandClaim c)
        {
            var sb = new StringBuilder();
            sb.Append(c.Description).Append('|').Append(c.LastKnownOwnerName).Append('|').Append(c.ProtectionLevel)
              .Append('|').Append(c.AllowTraverseEveryone).Append('|').Append(c.AllowUseEveryone).Append('|');
            foreach (var a in c.Areas) sb.Append(a.X1).Append(',').Append(a.Z1).Append(',').Append(a.X2).Append(',').Append(a.Z2).Append(',').Append(a.Y2).Append(';');
            sb.Append('|');
            foreach (var kv in c.PermittedPlayerUids.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append(kv.Key).Append('=').Append((int)kv.Value).Append(';');
            return sb.ToString();
        }

        LandClaim NewClaim(string ownerName, string description, IEnumerable<ParcelRect> areas)
        {
            var claim = new LandClaim
            {
                LastKnownOwnerName = ownerName,
                Description = description,
                ProtectionLevel = Config.ClaimProtectionLevel
            };
            int top = sapi.WorldManager.MapSizeY;
            foreach (var r in areas) claim.Areas.Add(new Cuboidi(r.MinX, 0, r.MinZ, r.MaxX, top, r.MaxZ));
            return claim;
        }

        static void Permit(LandClaim claim, string uid, string name, EnumBlockAccessFlags flags)
        {
            if (uid == null || flags == EnumBlockAccessFlags.None) return;
            claim.PermittedPlayerUids.TryGetValue(uid, out var had);
            claim.PermittedPlayerUids[uid] = had | flags;
            claim.PermittedPlayerLastKnownPlayerName[uid] = name ?? uid;
        }

        const EnumBlockAccessFlags UseFlags = EnumBlockAccessFlags.Use | EnumBlockAccessFlags.Traverse;
        const EnumBlockAccessFlags AllFlags = EnumBlockAccessFlags.Use | EnumBlockAccessFlags.Traverse | EnumBlockAccessFlags.BuildOrBreak;

        LandClaim BuildClaim(Village v)
        {
            var holes = ParcelsOf(v).Where(p => p.ParentId == 0).Select(p => p.Rect).Concat(NpcHoles(v));
            var areas = ParcelRect.Subtract(new ParcelRect(v.MinX, v.MinZ, v.MaxX, v.MaxZ), holes);
            var claim = NewClaim(v.Name, v.Name + " " + ClaimTag + v.Id + "]", areas);
            claim.AllowTraverseEveryone = v.OutsidersUseDoors;
            claim.AllowUseEveryone = v.OutsidersUseBlocks;

            foreach (var kv in v.Members)
            {
                var flags = UseFlags;
                if (kv.Value.Rank >= VillageRank.Advisor || v.MembersCanBuild) flags |= EnumBlockAccessFlags.BuildOrBreak;
                Permit(claim, kv.Key, kv.Value.Name, flags);
            }
            return claim;
        }

        /// <summary>Every claim a village should have right now, keyed by "v" or "p&lt;id&gt;".</summary>
        Dictionary<string, LandClaim> BuildClaims(Village v)
        {
            var result = new Dictionary<string, LandClaim>();
            if (v == null || !v.Approved) return result;
            var main = BuildClaim(v);
            if (main.Areas.Count > 0) result["v"] = main;
            foreach (var p in ParcelsOf(v))
            {
                var c = BuildParcelClaim(v, p);
                if (c != null && c.Areas.Count > 0) result["p" + p.Id] = c;
            }
            return result;
        }

        /// <summary>Makes the world's claims for one village match the records, touching only claims that changed.</summary>
        void SyncVillageClaims(int villageId)
        {
            var claimsApi = sapi.World.Claims;
            var v = GetVillageById(villageId);
            var want = BuildClaims(v);
            liveClaims.TryGetValue(villageId, out var have);
            have ??= new Dictionary<string, LandClaim>();
            var all = claimsApi.All;

            foreach (var key in have.Keys.ToList())
            {
                var old = have[key];
                if (want.TryGetValue(key, out var fresh) && all.Contains(old) && ClaimSignature(fresh) == ClaimSignature(old))
                {
                    want.Remove(key);   // unchanged, keep the live one
                    continue;
                }
                claimsApi.Remove(old);
                have.Remove(key);
            }
            // Drop strays tagged for this village that we don't track (left by a crash or another session).
            var tracked = new HashSet<LandClaim>(have.Values);
            foreach (var stray in claimsApi.All.Where(c => ParseClaimTag(c) == villageId && !tracked.Contains(c)).ToList()) claimsApi.Remove(stray);

            foreach (var kv in want)
            {
                claimsApi.Add(kv.Value);
                have[kv.Key] = kv.Value;
            }
            if (have.Count > 0) liveClaims[villageId] = have; else liveClaims.Remove(villageId);
        }

        /// <summary>Removes every village and parcel claim from the world and re-adds them from the mod's records.</summary>
        void ReconcileClaims()
        {
            var claimsApi = sapi.World.Claims;
            var tagged = claimsApi.All.Where(c => ParseClaimTag(c) != null).ToList();
            foreach (var c in tagged) claimsApi.Remove(c);
            liveClaims.Clear();
            dirtyClaims.Clear();

            int count = 0;
            foreach (var v in data.Villages.Where(v => v.Approved))
            {
                var set = BuildClaims(v);
                foreach (var c in set.Values) claimsApi.Add(c);
                if (set.Count > 0) liveClaims[v.Id] = set;
                count += set.Count;
            }
            sapi.Logger.Notification("[shinobiarts] Hidden villages: {0} village and parcel claims in sync ({1} old claims replaced).", count, tagged.Count);
        }

        int LiveClaimCount => liveClaims.Values.Sum(d => d.Count);

        void FlushClaims()
        {
            if (!claimsReady || dirtyClaims.Count == 0) return;
            foreach (int id in dirtyClaims.ToList()) SyncVillageClaims(id);
            dirtyClaims.Clear();
        }

        /// <summary>Puts back any village claim that something else (an admin's /land command, another mod) removed.</summary>
        void CheckClaimsStillThere()
        {
            if (!claimsReady) return;
            var all = new HashSet<LandClaim>(sapi.World.Claims.All);
            foreach (var v in data.Villages.Where(v => v.Approved))
            {
                bool ok = liveClaims.TryGetValue(v.Id, out var set) && set.Values.All(all.Contains) && set.ContainsKey("v");
                if (!ok)
                {
                    sapi.Logger.Warning("[shinobiarts] A land claim of village {0} was missing, restoring it.", v.Name);
                    MarkDirty(v);
                }
            }
        }

        // ================= Players =================

        static long Now => DateTime.UtcNow.Ticks;

        internal bool IsOnline(string uid) => fakeOnline.Contains(uid) || sapi.World.AllOnlinePlayers.Any(p => p.PlayerUID == uid);

        /// <summary>Names of everyone online except this player, test players included.</summary>
        internal List<string> OnlineNames(string exceptUid) => sapi.World.AllOnlinePlayers.Where(p => p.PlayerUID != exceptUid).Select(p => p.PlayerName)
            .Concat(fakeOnline.Where(data.FakePlayers.ContainsKey).Select(uid => data.FakePlayers[uid])).OrderBy(n => n).ToList();

        internal IServerPlayer OnlinePlayer(string uid) => sapi.World.AllOnlinePlayers.FirstOrDefault(p => p.PlayerUID == uid) as IServerPlayer;

        void OnPlayerJoin(IServerPlayer player)
        {
            data.LastSeen[player.PlayerUID] = Now;
            OnHallPlayerJoin(player);
            var v = GetVillageOf(player.PlayerUID);
            if (v != null && v.Members.TryGetValue(player.PlayerUID, out var m) && m.Name != player.PlayerName)
            {
                m.Name = player.PlayerName;
                MarkDirty(v);
            }
            if (v != null && v.LeaderUid == player.PlayerUID && v.VoteOpenedUtcTicks != 0 && !v.ForcedVote)
            {
                v.VoteOpenedUtcTicks = 0;
                v.Votes.Clear();
                Broadcast(v, $"{player.PlayerName} has returned. The vote for a new Kage is cancelled.");
            }

            var clan = GetClanOf(player.PlayerUID);
            if (clan != null && clan.Members.TryGetValue(player.PlayerUID, out var cm) && cm.Name != player.PlayerName)
            {
                cm.Name = player.PlayerName;
                MarkDirty(GetVillageById(clan.VillageId));
            }
            foreach (var home in data.Parcels.Where(x => x.OwnerUid == player.PlayerUID && x.OwnerName != player.PlayerName))
            {
                home.OwnerName = player.PlayerName;
                MarkDirty(GetVillageById(home.VillageId));
            }
            var clanInvites = data.Clans.Where(x => x.Invites.TryGetValue(player.PlayerUID, out long cexp) && cexp > Now).Select(x => x.Name).ToList();
            if (clanInvites.Count > 0)
                Tell(player, $"You have an invitation to join the {string.Join(", ", clanInvites)} clan. Type /{clanCmd} accept {clanInvites[0]} to join.");

            var invites = data.Villages.Where(x => x.Invites.TryGetValue(player.PlayerUID, out long exp) && exp > Now).Select(x => x.Name).ToList();
            if (invites.Count > 0)
                Tell(player, $"You have an invitation to join {string.Join(", ", invites)}. Type /hv accept {invites[0]} to join.");
            if (v != null && v.VoteOpenedUtcTicks != 0 && CanVote(v, player.PlayerUID))
                Tell(player, $"{v.Name} is voting for a new Kage. Type /hv vote <player> to cast your vote.");
        }

        void OnPlayerLeave(IServerPlayer player)
        {
            data.LastSeen[player.PlayerUID] = Now;
            OnHallPlayerLeave(player);
            lastVillageAt.Remove(player.PlayerUID);
            if (previews.Remove(player.PlayerUID)) { }
            selections.Remove(player.PlayerUID);
            lastParcelAt.Remove(player.PlayerUID);
        }

        void SlowTick()
        {
            long now = Now;
            foreach (var p in sapi.World.AllOnlinePlayers) data.LastSeen[p.PlayerUID] = now;

            foreach (var v in data.Villages)
            {
                foreach (var uid in v.Invites.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList())
                {
                    v.Invites.Remove(uid);
                    v.InviteNames.Remove(uid);
                }
                foreach (var c in ClansOf(v))
                    foreach (var uid in c.Invites.Where(kv => kv.Value <= now).Select(kv => kv.Key).ToList())
                    {
                        c.Invites.Remove(uid);
                        c.InviteNames.Remove(uid);
                    }
                CheckSuccession(v);
                SlowTickHall(v, now);
            }
            CheckClaimsStillThere();
            CleanupChatGroups();
        }

        void CheckBorders()
        {
            if (!Config.ShowBorderMessages) return;
            foreach (IServerPlayer p in sapi.World.AllOnlinePlayers)
            {
                if (p.Entity == null || p.ConnectionState != EnumClientState.Playing) continue;
                var pos = p.Entity.Pos;
                CheckParcelBorders(p, pos.X, pos.Z);
                var v = GetVillageAt(pos.X, pos.Z);
                int id = v?.Id ?? 0;
                lastVillageAt.TryGetValue(p.PlayerUID, out int was);
                if (id == was) continue;
                lastVillageAt[p.PlayerUID] = id;

                if (v != null)
                {
                    bool member = v.Members.ContainsKey(p.PlayerUID);
                    sapi.SendIngameDiscovery(p, "shinobiarts-village-" + v.Id, member ? $"Welcome home to {v.Name}" : $"Entering {v.Name}");
                }
                else if (was != 0)
                {
                    var left = GetVillageById(was);
                    if (left != null) sapi.SendIngameDiscovery(p, "shinobiarts-village-left-" + left.Id, $"Leaving {left.Name}");
                }
            }
        }

        internal static void Tell(IServerPlayer player, string msg)
        {
            player?.SendMessage(GlobalConstants.CurrentChatGroup, msg, EnumChatType.Notification);
        }

        void Broadcast(Village v, string msg)
        {
            foreach (var uid in v.Members.Keys) Tell(OnlinePlayer(uid), msg);
            AddLog(v?.Log, msg);
        }

        void TellAdmins(string msg)
        {
            foreach (IServerPlayer p in sapi.World.AllOnlinePlayers)
                if (p.HasPrivilege(AdminPrivilege)) Tell(p, msg);
        }

        internal string LastSeenText(string uid)
        {
            if (IsOnline(uid)) return "online";
            if (!data.LastSeen.TryGetValue(uid, out long ticks)) return "offline";
            return "last seen " + AgoText(Now - ticks);
        }

        internal static string AgoText(long ticks)
        {
            var span = TimeSpan.FromTicks(Math.Max(0, ticks));
            if (span.TotalMinutes < 2) return "just now";
            if (span.TotalHours < 2) return $"{(int)span.TotalMinutes} minutes ago";
            if (span.TotalDays < 2) return $"{(int)span.TotalHours} hours ago";
            return $"{(int)span.TotalDays} days ago";
        }

        // ================= Succession =================

        /// <summary>
        /// Who may vote for a new Kage: the clan heads (Phase 2). A village without clan heads falls back
        /// to its Advisors, or to every member when it has no Advisors either.
        /// </summary>
        List<string> Voters(Village v)
        {
            var heads = ClanHeadVoters(v);
            if (heads.Count > 0) return heads;
            var advisors = v.Members.Where(kv => kv.Value.Rank == VillageRank.Advisor).Select(kv => kv.Key).ToList();
            if (advisors.Count > 0) return advisors;
            return v.Members.Keys.Where(uid => uid != v.LeaderUid).ToList();
        }

        bool CanVote(Village v, string uid) => Voters(v).Contains(uid);

        bool KageInactive(Village v)
        {
            if (Config.KageInactiveDays <= 0 || v.LeaderUid == null || IsOnline(v.LeaderUid)) return false;
            if (!data.LastSeen.TryGetValue(v.LeaderUid, out long seen)) return false;
            return TimeSpan.FromTicks(Now - seen).TotalDays >= Config.KageInactiveDays;
        }

        void CheckSuccession(Village v)
        {
            if (v.Members.Count < 2) return;
            bool inactive = KageInactive(v) || v.ForcedVote;
            if (!inactive)
            {
                if (v.VoteOpenedUtcTicks != 0) { v.VoteOpenedUtcTicks = 0; v.Votes.Clear(); }
                return;
            }
            if (v.VoteOpenedUtcTicks == 0)
            {
                v.VoteOpenedUtcTicks = Now;
                v.Votes.Clear();
                sapi.Logger.Notification("[shinobiarts] Village {0}: Kage {1} inactive, succession vote opened.", v.Name, v.LeaderName);
                Broadcast(v, $"Kage {v.LeaderName} has not been seen for {Config.KageInactiveDays} days. {v.Name} may now vote for a new Kage with /hv vote <player>.");
                return;
            }
            ResolveVote(v, timeUp: TimeSpan.FromTicks(Now - v.VoteOpenedUtcTicks).TotalDays >= Config.SuccessionVoteDays);
        }

        /// <summary>Ends the vote when a candidate has a majority, or when time is up and someone has votes.</summary>
        void ResolveVote(Village v, bool timeUp)
        {
            var voters = Voters(v);
            var tally = v.Votes.Where(kv => voters.Contains(kv.Key) && v.Members.ContainsKey(kv.Value) && kv.Value != v.LeaderUid)
                .GroupBy(kv => kv.Value)
                .Select(g => (uid: g.Key, votes: g.Count()))
                .OrderByDescending(t => t.votes)
                .ThenByDescending(t => v.Members[t.uid].Rank)
                .ThenBy(t => v.Members[t.uid].JoinedUtcTicks)
                .ToList();
            if (tally.Count == 0) return;

            var top = tally[0];
            if (top.votes * 2 > voters.Count || timeUp)
            {
                string oldName = v.LeaderName;
                SetLeader(v, top.uid);
                v.VoteOpenedUtcTicks = 0;
                v.ForcedVote = false;
                v.Votes.Clear();
                Broadcast(v, $"The vote is decided: {v.LeaderName} is the new Kage of {v.Name}, succeeding {oldName}.");
                sapi.Logger.Notification("[shinobiarts] Village {0}: {1} elected Kage, replacing {2}.", v.Name, v.LeaderName, oldName);
            }
        }

        /// <summary>Raised after a village gets a new Kage (vote, transfer or admin): village, old Kage UID (may be null).</summary>
        public event Action<Village, string> LeaderChanged;

        void SetLeader(Village v, string uid)
        {
            string oldUid = v.LeaderUid;
            if (v.LeaderUid != null && v.Members.TryGetValue(v.LeaderUid, out var old)) old.Rank = VillageRank.Advisor;
            v.LeaderUid = uid;
            if (v.Members.TryGetValue(uid, out var m)) m.Rank = VillageRank.Kage;
            MarkDirty(v);
            if (oldUid != uid)
            {
                try { LeaderChanged?.Invoke(v, oldUid); }
                catch (Exception e) { sapi.Logger.Warning("[shinobiarts] Village {0}: leader change hook failed: {1}", v.Name, e.Message); }
            }
        }

        // ================= Founding checks =================

        /// <summary>A claim no player can give up: owned by an NPC entity, or made by world generation with no
        /// owner at all (trader camps "Trader Perimeter", ruins, story locations). Not a player's, a group's or this mod's.</summary>
        static bool IsNpcClaim(LandClaim c)
            => c != null && string.IsNullOrEmpty(c.OwnedByPlayerUid) && c.OwnedByPlayerGroupUid == 0 && ParseClaimTag(c) == null;

        /// <summary>Holes the village claims leave around NPC claims (traders) on its land, grown by NpcClaimMargin
        /// and clipped to the village. Worked out fresh each time the claims are built, so a trader that
        /// appears later gets its hole on the next claim rebuild (/hvadmin reconcile).</summary>
        public List<ParcelRect> NpcHoles(Village v)
        {
            var result = new List<ParcelRect>();
            if (v == null || !Config.CutHolesForNpcClaims) return result;
            var land = new ParcelRect(v.MinX, v.MinZ, v.MaxX, v.MaxZ);
            int m = Config.NpcClaimMargin;
            foreach (var claim in sapi.World.Claims.All)
            {
                if (!IsNpcClaim(claim)) continue;
                foreach (var a in claim.Areas)
                {
                    var r = new ParcelRect(Math.Max(Math.Min(a.X1, a.X2) - m, land.MinX), Math.Max(Math.Min(a.Z1, a.Z2) - m, land.MinZ),
                                           Math.Min(Math.Max(a.X1, a.X2) + m, land.MaxX), Math.Min(Math.Max(a.Z1, a.Z2) + m, land.MaxZ));
                    if (!r.Empty) result.Add(r);
                }
            }
            return result;
        }

        /// <summary>Returns null when a village may be founded on this rectangle, else the reason it may not.</summary>
        string CheckSite(int minX, int minZ, int maxX, int maxZ, Village ignore = null)
        {
            int sx = maxX - minX, sz = maxZ - minZ;
            if (sx < Config.MinVillageSize || sz < Config.MinVillageSize)
                return $"A village must be at least {Config.MinVillageSize} x {Config.MinVillageSize} blocks.";
            if (sx > Config.MaxVillageSize || sz > Config.MaxVillageSize)
                return $"A village can be at most {Config.MaxVillageSize} x {Config.MaxVillageSize} blocks.";

            foreach (var other in data.Villages)
            {
                if (other == ignore) continue;
                double d = other.DistanceTo(minX, minZ, maxX, maxZ);
                if (d < Config.MinDistanceBetweenVillages)
                    return $"Too close to {other.Name}: villages must be at least {Config.MinDistanceBetweenVillages} blocks apart, this spot is {(int)d} blocks from its border.";
            }

            var rect = new HorRectanglei(minX, minZ, maxX, maxZ);
            foreach (var claim in sapi.World.Claims.All)
            {
                if (ParseClaimTag(claim) != null) continue;
                if (Config.CutHolesForNpcClaims && IsNpcClaim(claim)) continue;
                if (claim.Intersects2d(rect))
                    return $"This area overlaps land claimed by {claim.LastKnownOwnerName}. Move the village or ask them to free their claim.";
            }
            return null;
        }

        string CheckName(string name, Village ignore = null)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Give your village a name.";
            if (name.Length < 3 || name.Length > Config.MaxNameLength) return $"Village names must be 3 to {Config.MaxNameLength} characters.";
            if (name.Contains('[') || name.Contains(']')) return "Village names can't contain [ or ].";
            var dup = GetVillageByName(name);
            if (dup != null && dup != ignore) return $"There is already a village named {dup.Name}.";
            return null;
        }
    }
}
