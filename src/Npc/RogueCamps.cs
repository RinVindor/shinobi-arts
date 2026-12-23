using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>One camp member's place on the roster.</summary>
    public class CampMember
    {
        public bool Leader;
        public string Nature;
        /// <summary>Entity id of the living member, 0 when none is in the world.</summary>
        public long EntityId;
        /// <summary>In-game hour the member fell, or -1 while alive.</summary>
        public double DiedAtHours = -1;
        /// <summary>In-game hours until the fallen member comes back (rolled when it falls).</summary>
        public double ReviveAfterHours;

        [JsonIgnore] public long MissingSinceMs;
    }

    /// <summary>A rogue camp: where it is, whether it is built yet, and who lives there.</summary>
    public class RogueCamp
    {
        public int Id;
        public int X, Y, Z;
        public int Dimension;
        public bool Built;
        public List<CampMember> Members = new();

        [JsonIgnore] public BlockPos Pos => new BlockPos(X, Y, Z, Dimension);
    }

    /// <summary>
    /// Rogue camps: picks sites while new land is generated, builds each camp once its area is loaded, spawns its
    /// roster (a Chunin leader and some Genin) and brings fallen members back after 24 to 72 in-game hours, like
    /// vanilla villagers, when no player is near. Saved in the savegame under "shinobiarts-roguecamps" as JSON.
    /// Members are saved with their chunk like any creature; the camp only remembers their entity ids.
    /// </summary>
    public class RogueCamps
    {
        public const string SaveKey = "shinobiarts-roguecamps";
        /// <summary>A member missing from a loaded camp this long is counted as fallen (wandered off and lost, or removed).</summary>
        const long MissingMs = 120000;

        class SaveData
        {
            public int NextId = 1;
            public List<RogueCamp> Camps = new();
            /// <summary>Camps that were removed: members still stored in unloaded land leave when it loads.</summary>
            public HashSet<int> RetiredIds = new();
        }

        readonly ICoreServerAPI sapi;
        readonly Random rand = new Random();
        readonly object campsLock = new object();
        SaveData data = new SaveData();

        public RogueCamps(ICoreServerAPI sapi)
        {
            this.sapi = sapi;
            sapi.Event.SaveGameLoaded += Load;
            sapi.Event.GameWorldSave += Save;
            sapi.Event.ChunkColumnGeneration(OnChunkColumn, EnumWorldGenPass.Vegetation, "standard");
            sapi.Event.RegisterGameTickListener(OnTick, 2000, 1000);
        }

        NpcConfig Cfg => NpcSystem.Config;

        public List<RogueCamp> Snapshot()
        {
            lock (campsLock) return data.Camps.ToList();
        }

        // ---------------- Saving ----------------

        void Load()
        {
            try
            {
                var bytes = sapi.WorldManager.SaveGame.GetData(SaveKey);
                if (bytes != null) data = JsonConvert.DeserializeObject<SaveData>(Encoding.UTF8.GetString(bytes)) ?? new SaveData();
            }
            catch (Exception ex)
            {
                sapi.Logger.Error("[shinobiarts] Could not read rogue camps from the savegame ({0}); starting with none.", ex.Message);
                data = new SaveData();
            }
            lock (campsLock)
            {
                // Sites picked under a smaller spacing setting and not built yet.
                int dropped = data.Camps.RemoveAll(Crowded(data.Camps, Cfg.CampMinSpacing).Where(c => !c.Built).ToHashSet().Contains);
                if (dropped > 0) sapi.Logger.Notification("[shinobiarts] Dropped {0} planned rogue camp(s) closer than {1} blocks to another.", dropped, Cfg.CampMinSpacing);
            }
        }

        void Save()
        {
            string json;
            lock (campsLock) json = JsonConvert.SerializeObject(data);
            sapi.WorldManager.SaveGame.StoreData(SaveKey, Encoding.UTF8.GetBytes(json));
        }

        // ---------------- World generation ----------------

        /// <summary>
        /// Runs on the world generation thread for each new chunk column: rolls the camp chance and, when the ground
        /// in the middle of the column is flat and dry enough, writes down a site. The camp is built later on the main
        /// thread, once the area is loaded.
        /// </summary>
        void OnChunkColumn(IChunkColumnGenerateRequest request)
        {
            var cfg = Cfg;
            if (!cfg.CampsInWorldgen || cfg.CampChancePerChunk <= 0) return;
            // Deterministic per column, so the same seed gives the same camps.
            var colRand = new Random(unchecked((int)(sapi.World.Seed ^ (request.ChunkX * 73856093) ^ (request.ChunkZ * 19349663) ^ 0x5A17)));
            if (colRand.NextDouble() >= cfg.CampChancePerChunk) return;

            var heights = request.Chunks?.FirstOrDefault()?.MapChunk?.WorldGenTerrainHeightMap;
            int size = sapi.WorldManager.ChunkSize;
            if (heights == null || heights.Length < size * size) return;
            int mid = size / 2;
            int minY = int.MaxValue, maxY = int.MinValue;
            for (int dx = -CampBuilder.Radius; dx <= CampBuilder.Radius; dx++)
            {
                for (int dz = -CampBuilder.Radius; dz <= CampBuilder.Radius; dz++)
                {
                    int h = heights[(mid + dz) * size + mid + dx];
                    minY = Math.Min(minY, h);
                    maxY = Math.Max(maxY, h);
                }
            }
            if (maxY - minY > cfg.CampMaxSlope) return;
            if (minY <= sapi.World.SeaLevel + 1) return;

            int x = request.ChunkX * size + mid, z = request.ChunkZ * size + mid;
            var spawn = sapi.World.DefaultSpawnPosition;
            if (spawn != null)
            {
                double sdx = spawn.X - x, sdz = spawn.Z - z;
                if (sdx * sdx + sdz * sdz < (double)cfg.CampMinDistanceFromSpawn * cfg.CampMinDistanceFromSpawn) return;
            }
            AddSite(x, maxY, z, 0, mustBeSpaced: true);
        }

        /// <summary>Records a camp site; with spacing, refused when another camp is within CampMinSpacing. Returns the camp or null.</summary>
        public RogueCamp AddSite(int x, int y, int z, int dimension, bool mustBeSpaced)
        {
            lock (campsLock)
            {
                if (mustBeSpaced)
                {
                    var spot = new RogueCamp { X = x, Y = y, Z = z, Dimension = dimension };
                    if (data.Camps.Any(other => TooClose(spot, other, Cfg.CampMinSpacing))) return null;
                }
                var camp = new RogueCamp { Id = data.NextId++, X = x, Y = y, Z = z, Dimension = dimension };
                data.Camps.Add(camp);
                return camp;
            }
        }

        /// <summary>
        /// Camps closer than <paramref name="spacing"/> to one that stays. Built camps are kept before planned ones, and
        /// older ones before newer.
        /// </summary>
        public static List<RogueCamp> Crowded(IEnumerable<RogueCamp> camps, int spacing)
        {
            var kept = new List<RogueCamp>();
            var crowded = new List<RogueCamp>();
            foreach (var camp in camps.OrderByDescending(c => c.Built).ThenBy(c => c.Id))
            {
                (kept.Any(other => TooClose(camp, other, spacing)) ? crowded : kept).Add(camp);
            }
            return crowded;
        }

        static bool TooClose(RogueCamp a, RogueCamp b, int spacing)
        {
            long dx = a.X - b.X, dz = a.Z - b.Z;
            return a.Dimension == b.Dimension && dx * dx + dz * dz < (long)spacing * spacing;
        }

        // ---------------- Upkeep ----------------

        void OnTick(float dt)
        {
            foreach (var camp in Snapshot())
            {
                var center = camp.Pos;
                if (sapi.World.BlockAccessor.GetChunkAtBlockPos(center) == null) continue;
                if (!camp.Built) TryBuild(camp);
                else KeepRoster(camp);
            }
        }

        /// <summary>Builds the camp once its whole area is loaded, then fills its roster. A site that can't hold a camp is dropped.</summary>
        public string TryBuild(RogueCamp camp)
        {
            var center = camp.Pos;
            if (!CampBuilder.AreaLoaded(sapi, center)) return "the area is not loaded yet";
            string blocked = CampBuilder.Blocked(sapi, center);
            if (blocked != null)
            {
                lock (campsLock) data.Camps.Remove(camp);
                return blocked;
            }
            if (!CampBuilder.Build(sapi, center, rand))
            {
                lock (campsLock) data.Camps.Remove(camp);
                return "a vanilla block it needs is missing";
            }
            camp.Y = center.Y;
            camp.Built = true;
            camp.Members.Clear();
            camp.Members.Add(new CampMember { Leader = true, Nature = NpcLoadout.RandomNature(rand) });
            int genin = Cfg.CampGeninMin + rand.Next(Math.Max(0, Cfg.CampGeninMax - Cfg.CampGeninMin) + 1);
            for (int i = 0; i < genin; i++) camp.Members.Add(new CampMember { Nature = NpcLoadout.RandomNature(rand) });
            foreach (var member in camp.Members) Spawn(camp, member);
            sapi.Logger.Notification("[shinobiarts] Rogue camp {0} built at {1} with {2} members.", camp.Id, center, camp.Members.Count);
            return null;
        }

        void KeepRoster(RogueCamp camp)
        {
            double hours = sapi.World.Calendar.TotalHours;
            long now = sapi.World.ElapsedMilliseconds;
            var center = camp.Pos.ToVec3d().Add(0.5, 1, 0.5);
            bool playerNear = sapi.World.AllOnlinePlayers.Any(p => p.Entity != null && p.Entity.Pos.Dimension == camp.Dimension
                && p.Entity.Pos.DistanceTo(center) < Cfg.ReviveNoPlayerRange);
            foreach (var member in camp.Members)
            {
                if (member.DiedAtHours < 0)
                {
                    var entity = member.EntityId == 0 ? null : sapi.World.GetEntityById(member.EntityId);
                    if (entity != null && entity.Alive) { member.MissingSinceMs = 0; continue; }
                    if (member.MissingSinceMs == 0) { member.MissingSinceMs = now; continue; }
                    if (now - member.MissingSinceMs < MissingMs) continue;
                    MarkFallen(member, hours);
                }
                else if (!playerNear && hours >= member.DiedAtHours + member.ReviveAfterHours)
                {
                    Spawn(camp, member);
                }
            }
        }

        void MarkFallen(CampMember member, double hours)
        {
            member.DiedAtHours = hours;
            member.ReviveAfterHours = Cfg.ReviveMinHours + rand.NextDouble() * (Cfg.ReviveMaxHours - Cfg.ReviveMinHours);
            member.EntityId = 0;
            member.MissingSinceMs = 0;
        }

        /// <summary>A camp member fell: it comes back after the revive time.</summary>
        public void OnMemberDied(EntityShinobiNpc npc)
        {
            if (npc.CampId < 0) return;
            lock (campsLock)
            {
                var camp = data.Camps.FirstOrDefault(c => c.Id == npc.CampId);
                var member = camp?.Members.FirstOrDefault(m => m.EntityId == npc.EntityId);
                if (member != null) MarkFallen(member, sapi.World.Calendar.TotalHours);
            }
        }

        /// <summary>Spawns (or brings back) a member near the camp fire.</summary>
        void Spawn(RogueCamp camp, CampMember member)
        {
            var npc = NpcSystem.Instance?.SpawnNpc(member.Leader ? NpcLoadout.Chunin : NpcLoadout.Genin, SpotNear(camp), member.Nature, camp.Id, member.Leader,
                camp.Pos.ToVec3d().Add(0.5, 1, 0.5));
            member.EntityId = npc?.EntityId ?? 0;
            member.DiedAtHours = npc == null ? sapi.World.Calendar.TotalHours : -1;
            member.MissingSinceMs = 0;
        }

        Vec3d SpotNear(RogueCamp camp)
        {
            var ba = sapi.World.BlockAccessor;
            double angle = rand.NextDouble() * GameMath.TWOPI;
            double r = 2 + rand.NextDouble() * 2;
            var pos = new BlockPos((int)Math.Floor(camp.X + Math.Cos(angle) * r), 0, (int)Math.Floor(camp.Z + Math.Sin(angle) * r), camp.Dimension);
            pos.Y = ba.GetTerrainMapheightAt(pos) + 1;
            return new Vec3d(pos.X + 0.5, pos.Y, pos.Z + 0.5);
        }

        /// <summary>Admin: brings every fallen member of the camp back now (players nearby or not).</summary>
        public int ReviveAll(RogueCamp camp)
        {
            int count = 0;
            foreach (var member in camp.Members.Where(m => m.DiedAtHours >= 0))
            {
                Spawn(camp, member);
                count++;
            }
            return count;
        }

        /// <summary>Admin: forgets the camp and removes its living members (the buildings stay).</summary>
        public int Remove(RogueCamp camp)
        {
            int count = 0;
            foreach (var member in camp.Members)
            {
                var entity = member.EntityId == 0 ? null : sapi.World.GetEntityById(member.EntityId);
                if (entity == null || !entity.Alive) continue;
                entity.Die(EnumDespawnReason.Removed);
                count++;
            }
            lock (campsLock)
            {
                data.Camps.Remove(camp);
                data.RetiredIds.Add(camp.Id);
            }
            return count;
        }

        /// <summary>Admin: removes every camp closer than CampMinSpacing to an older one. Returns how many went.</summary>
        public int Thin()
        {
            var crowded = Crowded(Snapshot(), Cfg.CampMinSpacing);
            foreach (var camp in crowded) Remove(camp);
            return crowded.Count;
        }

        /// <summary>True when this camp was removed, so a member that turns up later has no camp to live in.</summary>
        public bool IsRetired(int campId)
        {
            lock (campsLock) return data.RetiredIds.Contains(campId);
        }

        /// <summary>How many members are alive in the world right now.</summary>
        public int AliveCount(RogueCamp camp)
            => camp.Members.Count(m => m.DiedAtHours < 0 && m.EntityId != 0 && sapi.World.GetEntityById(m.EntityId)?.Alive == true);

        public RogueCamp Nearest(Vec3d pos, int dimension)
            => Snapshot().Where(c => c.Dimension == dimension).OrderBy(c => pos.SquareDistanceTo(c.X, c.Y, c.Z)).FirstOrDefault();
    }
}
