using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// The first jutsu built on the shared temporary-blocks system (TemporaryBlocks.cs).
    ///
    /// Doton: Doryūheki (Earth-Style Wall). ND20 Redux v1.30: Rank 8 (A), cost 12, a wall of rock and
    /// stone that melds into the rock around it, needs earth or rock nearby. Narutopedia: seals
    /// Tiger, Hare, Boar, Dog. Here: a wall rises row by row in front of you, 5 wide and 4 high at
    /// Beginner (9 x 6 at Master), made of the same mix of natural stone found around and under
    /// it, and crumbles back after a while.
    ///
    /// Suiton: Suishōha (Water Colliding Wave). ND20 Redux v1.30 "Suishouha no Jutsu (Great Water
    /// Wave Technique)": Rank 11 (A), cost 10, a wave rolling out from you that damages and pushes
    /// back everything in its path. Narutopedia: a clap of the hands (no zodiac seals). Here: a wall
    /// of rushing water rolls forward along the ground, hits each creature or player once and
    /// sweeps them along until it runs out. The water is temporary and drains behind the front.
    /// </summary>
    public static class TerrainJutsu
    {
        public const string EarthWall = "doryuheki";
        public const string WaterWave = "suishouha";
        public const int UnlockLevel = 10; // A rank, like Bringer-of-Darkness

        public static bool Is(string code) => code == EarthWall || code == WaterWave;

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = EarthWall,
                English = "Earth-Style Wall",
                Romaji = "Doton: Doryūheki",
                Rank = "A",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Earth
            };
            yield return new JutsuInfo
            {
                Code = WaterWave,
                English = "Water Colliding Wave",
                Romaji = "Suiton: Suishōha",
                Rank = "A",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Water
            };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = EarthWall,
                Name = "Earth-Style Wall",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = UnlockLevel,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Nature = NatureSystem.Earth
            };
            yield return new NinjaAbility
            {
                Code = WaterWave,
                Name = "Water Colliding Wave",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = UnlockLevel,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Nature = NatureSystem.Water
            };
        }

        public static string Improves(string code) => code switch
        {
            EarthWall => "wider and taller wall (up to 9 x 6), stands longer, shorter cooldown, cheaper; seals become automatic at Adept",
            WaterWave => "wider, taller wave that travels further and hits harder, shorter cooldown, cheaper; seals become automatic at Adept",
            _ => null
        };

        /// <summary>0..1 through the proficiency tiers.</summary>
        public static float Tier(Entity e, string code) => ProficiencySystem.GetTier(e, code) / (float)(ProficiencySystem.TierNames.Length - 1);

        static int Lerp(int a, int b, float t) => (int)Math.Round(a + (b - a) * GameMath.Clamp(t, 0, 1));

        public static float Cost(ShinobiConfig cfg, Entity e, string code)
            => (code == EarthWall ? cfg.EarthWallChakraCost : cfg.WaterWaveChakraCost)
               * ProficiencySystem.CostMul(e, code) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);

        public static float Cooldown(ShinobiConfig cfg, Entity e, string code)
            => (code == EarthWall ? cfg.EarthWallCooldown : cfg.WaterWaveCooldown) * Math.Max(0.2f, 2f - ProficiencySystem.Power(e, code))
               * JutsuMods.CooldownMul(e, code);

        public static int WallWidth(ShinobiConfig cfg, Entity e) => Math.Max(1, Lerp(cfg.EarthWallWidth, cfg.EarthWallWidthAtMaster, Tier(e, EarthWall)));
        public static int WallHeight(ShinobiConfig cfg, Entity e) => Math.Max(1, Lerp(cfg.EarthWallHeight, cfg.EarthWallHeightAtMaster, Tier(e, EarthWall)));
        public static float WallSeconds(ShinobiConfig cfg, Entity e) => Math.Max(5f, cfg.EarthWallSeconds * ProficiencySystem.Power(e, EarthWall) * JutsuMods.DurationMul(e, EarthWall));

        public static int WaveWidth(ShinobiConfig cfg, Entity e) => Math.Max(1, Lerp(cfg.WaterWaveWidth, cfg.WaterWaveWidthAtMaster, Tier(e, WaterWave)));
        public static int WaveHeight(ShinobiConfig cfg, Entity e) => Math.Max(1, Lerp(cfg.WaterWaveHeight, cfg.WaterWaveHeightAtMaster, Tier(e, WaterWave)));
        public static float WaveRange(ShinobiConfig cfg, Entity e)
            => (cfg.WaterWaveRange + (cfg.WaterWaveRangeAtMaster - cfg.WaterWaveRange) * Tier(e, WaterWave)) * JutsuMods.ReachMul(e, WaterWave);
        public static float WaveDamage(ShinobiConfig cfg, Entity e) => cfg.WaterWaveDamage * ProficiencySystem.Power(e, WaterWave) * JutsuMods.DamageMul(e, WaterWave);
        /// <summary>Biggest tree (logs and leaves) the wave uproots at the caster's mastery.</summary>
        public static int WaveTreeBlocks(ShinobiConfig cfg, Entity e) => Lerp(cfg.WaterWaveTreeBlocks, cfg.WaterWaveTreeBlocksAtMaster, Tier(e, WaterWave));
    }

    /// <summary>Server tells a caught player which way the wave is sweeping them (players move themselves on their own client).</summary>
    [ProtoContract]
    public class WaveCarryPacket
    {
        [ProtoMember(1)] public float DirX;
        [ProtoMember(2)] public float DirZ;
        [ProtoMember(3)] public float Speed;
        [ProtoMember(4)] public int Millis;
    }

    public class TerrainJutsuSystem : ModSystem
    {
        const string Channel = "shinobiarts-terrain";

        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        ShinobiConfig Config => (sapi as ICoreAPI ?? capi).ModLoader.GetModSystem<ChakraSystem>().Config;

        readonly Dictionary<string, long> lastCastMs = new();
        readonly List<Wave> waves = new();
        long waveTickId;
        readonly Random rand = new();

        public override double ExecuteOrder() => 0.22; // after TemporaryBlocks

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(Channel).RegisterMessageType<WaveCarryPacket>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
        }

        // ================= Shared cast checks =================

        bool Prepare(IServerPlayer player, string code, string name)
        {
            var e = player.Entity;
            var cfg = Config;
            long now = sapi.World.ElapsedMilliseconds;
            bool test = TestMode.On(e);
            string key = player.PlayerUID + ":" + code;
            if (!test && lastCastMs.TryGetValue(key, out long last) && now - last < TerrainJutsu.Cooldown(cfg, e, code) * 1000)
            {
                player.SendIngameError("shinobiarts-cooldown", name + " is not ready yet.");
                return false;
            }
            if (!sapi.ModLoader.GetModSystem<ChakraSystem>().TrySpendExact(e, TerrainJutsu.Cost(cfg, e, code), cfg.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return false;
            }
            lastCastMs[key] = now;
            JutsuCooldowns.Start(player, code, TerrainJutsu.Cooldown(cfg, e, code));
            sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(e, code, cfg.ProficiencyPerBoltCast);
            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(e, SkillSystem.Ninjutsu, cfg.BoltCastXp);
            return true;
        }

        static bool Open(Block b) => b == null || b.Id == 0 || b.Replaceable >= 6000;

        /// <summary>Lowest open spot at this column near <paramref name="y"/>: climbs up to <paramref name="up"/>, drops up to <paramref name="down"/>. -1 if blocked.</summary>
        static int Surface(IBlockAccessor ba, int x, int y, int z, int dim, int up, int down)
        {
            var p = new BlockPos(x, y, z, dim);
            if (!Open(ba.GetBlock(p)))
            {
                for (int i = 1; i <= up; i++) { p.Y = y + i; if (Open(ba.GetBlock(p))) return p.Y; }
                return -1;
            }
            int cy = y;
            for (int i = 0; i < down; i++)
            {
                p.Y = cy - 1;
                if (p.Y <= 0 || !Open(ba.GetBlock(p))) break;
                cy--;
            }
            return cy;
        }

        /// <summary>Block spots taken up by players (so a wall or wave never seals someone inside a block).</summary>
        HashSet<BlockPos> PlayerSpots(Vec3d around, float radius)
        {
            var set = new HashSet<BlockPos>();
            foreach (var pl in sapi.World.GetEntitiesAround(around, radius + 2, radius + 4, x => x is EntityPlayer && x.Alive))
            {
                var box = pl.CollisionBox;
                double hw = box == null ? 0.3 : Math.Max(box.XSize, box.ZSize) / 2;
                double h = box == null ? 1.8 : box.YSize;
                var pos = pl.Pos;
                for (int x = (int)Math.Floor(pos.X - hw); x <= (int)Math.Floor(pos.X + hw); x++)
                    for (int z = (int)Math.Floor(pos.Z - hw); z <= (int)Math.Floor(pos.Z + hw); z++)
                        for (int y = (int)Math.Floor(pos.Y); y <= (int)Math.Floor(pos.Y + h); y++)
                            set.Add(new BlockPos(x, y, z, pos.Dimension));
            }
            return set;
        }

        // ================= Doton: Doryūheki =================

        public void CastEarthWall(IServerPlayer player)
        {
            if (!Prepare(player, TerrainJutsu.EarthWall, "Earth-Style Wall")) return;
            var e = player.Entity;
            var cfg = Config;
            var ba = sapi.World.BlockAccessor;
            var tb = sapi.ModLoader.GetModSystem<TemporaryBlocks>();

            int width = TerrainJutsu.WallWidth(cfg, e), height = TerrainJutsu.WallHeight(cfg, e);
            var facing = TempShapes.LookFacing(e);
            var side = facing.GetCW();
            var feet = e.Pos.AsBlockPos;
            var center = feet.AddCopy(facing.Normali.X * Math.Max(1, cfg.EarthWallDistance), 0, facing.Normali.Z * Math.Max(1, cfg.EarthWallDistance));
            int dim = feet.dimension;

            // The ground under each column, so the wall follows slopes.
            int half = width / 2;
            var columns = new List<(int x, int z, int baseY)>();
            for (int s = -half; s < width - half; s++)
            {
                int x = center.X + side.Normali.X * s, z = center.Z + side.Normali.Z * s;
                int y = Surface(ba, x, center.Y, z, dim, 2, 3);
                if (y > 0) columns.Add((x, z, y));
            }
            if (columns.Count == 0)
            {
                player.SendIngameError("shinobiarts-noground", "There's no room for a wall there.");
                return;
            }

            var mix = StoneMix(ba, center, columns.Min(c => c.baseY), dim, cfg);
            var skip = PlayerSpots(center.ToVec3d().Add(0.5, 0, 0.5), width / 2f + 1);

            // Bottom row first, one row per tick: the wall visibly rises.
            var b = tb.Begin(TerrainJutsu.EarthWall, player, TerrainJutsu.WallSeconds(cfg, e)).Rate(width);
            for (int y = 0; y < height; y++)
                foreach (var c in columns)
                {
                    var pos = new BlockPos(c.x, c.baseY + y, c.z, dim);
                    if (skip.Contains(pos)) continue;
                    b.Solid(pos, Pick(mix));
                }
            var job = b.Commit(out string error);
            if (job == null)
            {
                player.SendIngameError("shinobiarts-wallfail", "The earth won't answer: " + error + ".");
                return;
            }

            // Creatures standing where the wall rises are shoved out of the way.
            var mid = center.ToVec3d().Add(0.5, 0, 0.5);
            foreach (var v in sapi.World.GetEntitiesAround(mid, width / 2f + 1, height + 1, x => x is EntityAgent && x is not EntityPlayer && x.Alive))
            {
                double along = (v.Pos.X - mid.X) * facing.Normali.X + (v.Pos.Z - mid.Z) * facing.Normali.Z;
                double lat = (v.Pos.X - mid.X) * side.Normali.X + (v.Pos.Z - mid.Z) * side.Normali.Z;
                if (Math.Abs(along) > 1 || Math.Abs(lat) > width / 2f + 0.5) continue;
                v.Pos.Motion.Add(facing.Normali.X * 0.4, 0.35, facing.Normali.Z * 0.4);
            }

            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/rockslide"), mid.X, mid.Y, mid.Z, null, true, 32, 1f);
            int color = ColorUtil.ToRgba(255, 120, 115, 110);
            sapi.World.SpawnParticles(new SimpleParticleProperties(50, 70, color,
                mid.AddCopy(-side.Normali.X * half - 0.5, 0, -side.Normali.Z * half - 0.5),
                mid.AddCopy(side.Normali.X * half + 0.5, 0.3, side.Normali.Z * half + 0.5),
                new Vec3f(-1f, 3f, -1f), new Vec3f(1f, 7f, 1f), 1.2f, 1.2f, 0.3f, 1f, EnumParticleModel.Cube));
        }

        /// <summary>
        /// The natural stone around and under the wall, with how common each kind is, so the wall is made of
        /// the same mixture (granite and andesite ground gives a granite and andesite wall).
        /// </summary>
        List<(Block block, int weight)> StoneMix(IBlockAccessor ba, BlockPos center, int baseY, int dim, ShinobiConfig cfg)
        {
            // The anime-style jutsu rock, when configured and loaded.
            if (!string.IsNullOrEmpty(cfg.EarthJutsuRockBlock))
            {
                var jutsuRock = sapi.World.GetBlock(new AssetLocation(cfg.EarthJutsuRockBlock));
                if (jutsuRock != null && jutsuRock.Id != 0) return new List<(Block block, int weight)> { (jutsuRock, 1) };
            }
            var counts = new Dictionary<int, int>();
            int r = Math.Max(1, cfg.EarthWallStoneSearchRadius);
            int depth = Math.Max(1, cfg.EarthWallStoneSearchDepth);
            var p = new BlockPos(0, 0, 0, dim);
            void Count(int x, int y, int z)
            {
                p.Set(x, y, z);
                var b = ba.GetBlock(p);
                if (IsNaturalStone(b)) counts[b.Id] = counts.TryGetValue(b.Id, out int n) ? n + 1 : 1;
            }
            for (int x = -r; x <= r; x++)
                for (int z = -r; z <= r; z++)
                    for (int y = baseY + 2; y >= Math.Max(1, baseY - depth); y--)
                        Count(center.X + x, y, center.Z + z);

            // Deep soil or sand: follow the centre column down to the bedrock under it.
            if (counts.Count == 0)
                for (int y = baseY - depth - 1; y >= Math.Max(1, baseY - 64) && counts.Count == 0; y--)
                    for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) Count(center.X + x, y, center.Z + z);

            var list = counts.Select(kv => (sapi.World.GetBlock(kv.Key), kv.Value)).Where(t => t.Item1 != null).ToList();
            if (list.Count == 0)
            {
                var fallback = sapi.World.GetBlock(new AssetLocation(cfg.EarthWallFallbackBlock ?? "game:rock-granite"));
                if (fallback != null && fallback.Id != 0) list.Add((fallback, 1));
            }
            return list;
        }

        /// <summary>Natural rock (rock-granite, rock-andesite, ...), not ores, bricks or cobble.</summary>
        static bool IsNaturalStone(Block b)
            => b != null && b.Id != 0 && b.BlockMaterial == EnumBlockMaterial.Stone && b.EntityClass == null
               && b.Code?.Path != null && b.Code.Path.StartsWith("rock-");

        Block Pick(List<(Block block, int weight)> mix)
        {
            if (mix.Count == 1) return mix[0].block;
            int total = mix.Sum(m => m.weight);
            int roll = rand.Next(total);
            foreach (var m in mix) { if (roll < m.weight) return m.block; roll -= m.weight; }
            return mix[^1].block;
        }

        // ================= Suiton: Suishōha =================

        class Wave
        {
            public IServerPlayer Caster;
            public Vec3d Origin;
            public int DirX, DirZ, SideX, SideZ;
            public int Width, Height;
            public float Range;
            public int Dist;                 // blocks the front has travelled
            public long NextStepMs;
            public int StepMs;
            public int[] LaneY;              // ground height per lane, -1 = lane blocked
            public Block Water;
            public float Damage;
            public readonly HashSet<long> Hit = new();
            public readonly Dictionary<long, Entity> Caught = new();
            public int Hits;
            public TemporaryBlocks.LiquidGuard Guard;
            public int TreeBlocks;
            /// <summary>Tree blocks already looked at, so each tree is tried once.</summary>
            public readonly HashSet<BlockPos> TreesTried = new();
        }

        /// <summary>The wave takes crops and berry bushes along with the grass.</summary>
        static readonly CutRules WaveRules = new CutRules(true, true);

        public void CastWaterWave(IServerPlayer player)
        {
            if (!Prepare(player, TerrainJutsu.WaterWave, "Water Colliding Wave")) return;
            var e = player.Entity;
            var cfg = Config;
            var facing = TempShapes.LookFacing(e);
            var side = facing.GetCW();

            var w = new Wave
            {
                Caster = player,
                Origin = e.Pos.XYZ,
                DirX = facing.Normali.X,
                DirZ = facing.Normali.Z,
                SideX = side.Normali.X,
                SideZ = side.Normali.Z,
                Width = TerrainJutsu.WaveWidth(cfg, e),
                Height = TerrainJutsu.WaveHeight(cfg, e),
                Range = TerrainJutsu.WaveRange(cfg, e),
                StepMs = (int)(1000f / Math.Max(1f, cfg.WaterWaveSpeed)),
                Damage = TerrainJutsu.WaveDamage(cfg, e),
                Water = WaterBlock(cfg, facing),
                TreeBlocks = cfg.WaterWaveUproots ? TerrainJutsu.WaveTreeBlocks(cfg, e) : 0,
                NextStepMs = sapi.World.ElapsedMilliseconds
            };
            if (w.Water == null)
            {
                sapi.Logger.Warning("[shinobiarts] Water Colliding Wave: no water block '{0}'.", cfg.WaterWaveBlock);
                return;
            }
            w.LaneY = new int[w.Width];
            var feet = e.Pos.AsBlockPos;
            for (int i = 0; i < w.Width; i++) w.LaneY[i] = feet.Y;

            // The wave's water can flow out of the spots it was placed in and settle as thin puddles.
            // Remember the water already around its path, and drain anything new once it's over.
            // Margins: loose rapid water runs up to ~7 blocks before it thins out, and the front can climb one block per step.
            int reach = (int)Math.Ceiling(w.Range) + 8, side2 = w.Width / 2 + 8;
            int ax = feet.X - w.DirX * 4, az = feet.Z - w.DirZ * 4;
            int bx = feet.X + w.DirX * reach, bz = feet.Z + w.DirZ * reach;
            var min = new BlockPos(Math.Min(ax, bx) - Math.Abs(w.SideX) * side2, feet.Y - 10, Math.Min(az, bz) - Math.Abs(w.SideZ) * side2, feet.dimension);
            var max = new BlockPos(Math.Max(ax, bx) + Math.Abs(w.SideX) * side2, feet.Y + w.Height + 4 + (int)Math.Ceiling(w.Range), Math.Max(az, bz) + Math.Abs(w.SideZ) * side2, feet.dimension);
            w.Guard = sapi.ModLoader.GetModSystem<TemporaryBlocks>().GuardLiquids(min, max, w.Water.LiquidCode ?? "water", "water");
            waves.Add(w);

            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/environment/largesplash1"), w.Origin.X, w.Origin.Y, w.Origin.Z, null, true, 32, 1f);
            if (waveTickId == 0) waveTickId = sapi.Event.RegisterGameTickListener(WaveTick, 50);
        }

        Block WaterBlock(ShinobiConfig cfg, BlockFacing facing)
        {
            string code = string.IsNullOrWhiteSpace(cfg.WaterWaveBlock) ? "game:rapidwater" : cfg.WaterWaveBlock;
            string flow = facing == BlockFacing.NORTH ? "n" : facing == BlockFacing.SOUTH ? "s" : facing == BlockFacing.EAST ? "e" : "w";
            foreach (var c in new[] { $"{code}-{flow}-7", $"{code}-still-7", code, "game:water-still-7" })
            {
                var b = sapi.World.GetBlock(new AssetLocation(c));
                if (b != null && b.Id != 0) return b;
            }
            return null;
        }

        void WaveTick(float dt)
        {
            long now = sapi.World.ElapsedMilliseconds;
            for (int i = waves.Count - 1; i >= 0; i--)
            {
                var w = waves[i];
                bool alive = w.Caster?.Entity != null;
                while (alive && now >= w.NextStepMs)
                {
                    w.NextStepMs += w.StepMs;
                    alive = Step(w);
                }
                Carry(w, alive);
                if (!alive) { Finish(w); waves.RemoveAt(i); }
            }
            if (waves.Count == 0 && waveTickId != 0) { sapi.Event.UnregisterGameTickListener(waveTickId); waveTickId = 0; }
        }

        /// <summary>Moves the front one block: water in the new slice, splashes, catches whoever is there. False when the wave is spent.</summary>
        bool Step(Wave w)
        {
            w.Dist++;
            if (w.Dist > w.Range) return false;
            var cfg = Config;
            var ba = sapi.World.BlockAccessor;
            var tb = sapi.ModLoader.GetModSystem<TemporaryBlocks>();
            int dim = w.Caster.Entity.Pos.Dimension;
            int half = w.Width / 2;
            int ox = (int)Math.Floor(w.Origin.X), oz = (int)Math.Floor(w.Origin.Z);

            // The wave is lower near its edges and at the very start, like a breaking crest.
            int height = w.Dist <= 1 ? Math.Max(1, w.Height - 1) : w.Height;
            var skip = PlayerSpots(new Vec3d(ox + w.DirX * w.Dist + 0.5, w.Origin.Y, oz + w.DirZ * w.Dist + 0.5), half + 1);
            var b = tb.Begin(TerrainJutsu.WaterWave, w.Caster, Math.Max(0.2f, cfg.WaterWaveTrailSeconds));
            int open = 0;
            for (int lane = 0; lane < w.Width; lane++)
            {
                if (w.LaneY[lane] < 0) continue;
                int s = lane - half;
                int x = ox + w.DirX * w.Dist + w.SideX * s, z = oz + w.DirZ * w.Dist + w.SideZ * s;
                if (cfg.WaterWaveUproots) Uproot(w, x, w.LaneY[lane], z, dim, height);
                int y = Surface(ba, x, w.LaneY[lane], z, dim, 1, 3);   // climbs one block, runs downhill
                if (y < 0) { w.LaneY[lane] = -1; continue; }             // hit a wall: this part of the wave breaks
                if (w.Guard != null && y - 6 < w.Guard.MinY) tb.ExtendGuardDown(w.Guard, y - 10);
                w.LaneY[lane] = y;
                open++;
                int h = Math.Abs(s) == half && w.Width > 2 ? Math.Max(1, height - 1) : height;
                for (int k = 0; k < h; k++)
                {
                    var pos = new BlockPos(x, y + k, z, dim);
                    if (!Open(ba.GetBlock(pos))) break;
                    if (!skip.Contains(pos)) b.Fluid(pos, w.Water);
                }
            }
            if (open == 0) return false;
            if (b.Count > 0) b.Commit(out _);

            // Spray along the front.
            var front = new Vec3d(ox + w.DirX * w.Dist + 0.5, w.LaneY.Where(v => v >= 0).DefaultIfEmpty((int)w.Origin.Y).Max() + height, oz + w.DirZ * w.Dist + 0.5);
            sapi.World.SpawnParticles(new SimpleParticleProperties(25, 35, ColorUtil.ToRgba(180, 200, 225, 245),
                front.AddCopy(-w.SideX * half - 0.5, -1, -w.SideZ * half - 0.5), front.AddCopy(w.SideX * half + 0.5, 0.2, w.SideZ * half + 0.5),
                new Vec3f(w.DirX * 2f - 1f, 1f, w.DirZ * 2f - 1f), new Vec3f(w.DirX * 4f + 1f, 3f, w.DirZ * 4f + 1f), 1.5f, 1f, 0.3f, 0.7f, EnumParticleModel.Quad));
            if (w.Dist % 4 == 0) sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/environment/smallsplash"), front.X, front.Y, front.Z, null, true, 24, 1f);

            // Catch whoever the front reaches, and sweep loose items (the uprooted plants' drops) along.
            var caster = w.Caster.Entity;
            if (cfg.WaterWaveUproots)
            {
                foreach (var item in sapi.World.GetEntitiesAround(front, half + 1.5f, height + 3, x => x is EntityItem && x.Alive))
                {
                    double along = (item.Pos.X - w.Origin.X) * w.DirX + (item.Pos.Z - w.Origin.Z) * w.DirZ;
                    double lat = (item.Pos.X - w.Origin.X) * w.SideX + (item.Pos.Z - w.Origin.Z) * w.SideZ;
                    if (along < w.Dist - 1.5 || along > w.Dist + 1 || Math.Abs(lat) > half + 0.8) continue;
                    w.Caught[item.EntityId] = item;
                }
            }
            foreach (var v in sapi.World.GetEntitiesAround(front, half + 1.5f, height + 3, x => x != caster && x.Alive && x.IsInteractable && x is EntityAgent))
            {
                double along = (v.Pos.X - w.Origin.X) * w.DirX + (v.Pos.Z - w.Origin.Z) * w.DirZ;
                double lat = (v.Pos.X - w.Origin.X) * w.SideX + (v.Pos.Z - w.Origin.Z) * w.SideZ;
                if (along < w.Dist - 1.5 || along > w.Dist + 1 || Math.Abs(lat) > half + 0.8) continue;
                // Whoever stands behind the wall that broke this part of the wave stays dry.
                int standsIn = ((int)Math.Floor(v.Pos.X) - ox) * w.SideX + ((int)Math.Floor(v.Pos.Z) - oz) * w.SideZ + half;
                if (w.LaneY[GameMath.Clamp(standsIn, 0, w.Width - 1)] < 0) continue;
                w.Caught[v.EntityId] = v;
                if (w.Hit.Add(v.EntityId)) HitTarget(w, v);
            }
            return true;
        }

        /// <summary>
        /// Clears the column the front is about to fill: grass, crops and berry bushes are torn out, and a tree whose
        /// trunk stands there is uprooted when it is small enough. Never rock or built blocks. Drops fall where the
        /// plants stood and are swept along by the wave.
        /// </summary>
        void Uproot(Wave w, int x, int groundY, int z, int dim, int height)
        {
            var ba = sapi.World.BlockAccessor;
            var cfg = Config;
            var plants = new List<BlockPos>();
            for (int k = -1; k <= height; k++)
            {
                var pos = new BlockPos(x, groundY + k, z, dim);
                Block b = ba.GetBlock(pos);
                if (w.TreeBlocks > 0 && PlantCutting.IsNaturalLog(b))
                {
                    if (!w.TreesTried.Contains(pos)) PlantCutting.TryFell(sapi, w.Caster, pos, w.TreeBlocks, w.TreesTried);
                    continue;
                }
                if (!PlantCutting.IsCuttable(sapi.World, cfg, b, WaveRules)) continue;
                if (sapi.World.Claims.TestAccess(w.Caster, pos, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted) continue;
                plants.Add(pos);
            }
            if (plants.Count > 0) PlantCutting.Cut(sapi, cfg, w.Caster, plants, WaveRules, dust: false);
        }

        void HitTarget(Wave w, Entity v)
        {
            var cfg = Config;
            var caster = w.Caster.Entity;
            float dmg = w.Damage;
            if (v is EntityPlayer && NatureSystem.Beats(NatureSystem.Water, NatureSystem.GetPrimary(v)))
                dmg *= 1f + cfg.PvpAdvantageBonus * (PerkSystem.GetRank(caster, PerkSystem.ElementalHarmony) > 0 ? 2f : 1f);
            v.ReceiveDamage(new DamageSource
            {
                Source = EnumDamageSource.Player,
                SourceEntity = caster,
                CauseEntity = caster,
                SourcePos = v.Pos.XYZ.AddCopy(-w.DirX, 0, -w.DirZ),
                Type = EnumDamageType.BluntAttack,
                KnockbackStrength = KnockbackCompat.Strength(0.8f)
            }, dmg);
            // Douse burning targets.
            if (v.IsOnFire) v.IsOnFire = false;
            if (w.Hits++ == 0)
            {
                sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(caster, SkillSystem.Ninjutsu, cfg.BoltHitXp);
                sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(caster, TerrainJutsu.WaterWave, cfg.ProficiencyPerBoltHit);
            }
        }

        /// <summary>Sweep caught targets along with the front. Creatures are moved here; players are told to move themselves.</summary>
        void Carry(Wave w, bool alive)
        {
            if (w.Caught.Count == 0) return;
            var cfg = Config;
            float speed = cfg.WaterWaveCarrySpeed;
            var ch = sapi.Network.GetChannel(Channel);
            foreach (var kv in w.Caught.ToList())
            {
                var v = kv.Value;
                double along = (v.Pos.X - w.Origin.X) * w.DirX + (v.Pos.Z - w.Origin.Z) * w.DirZ;
                // Left behind (stuck on something) or the wave is over: let go.
                if (!alive || !v.Alive || along < w.Dist - 3) { w.Caught.Remove(kv.Key); continue; }
                if (v is EntityPlayer ep)
                {
                    if (ep.Player is IServerPlayer sp)
                        ch.SendPacket(new WaveCarryPacket { DirX = w.DirX, DirZ = w.DirZ, Speed = speed, Millis = 150 }, sp);
                }
                else
                {
                    v.Pos.Motion.X = w.DirX * speed;
                    v.Pos.Motion.Z = w.DirZ * speed;
                    v.Pos.Motion.Y = Math.Max(v.Pos.Motion.Y, 0.02);
                }
            }
        }

        void Finish(Wave w)
        {
            // After the last slice drains: sweep several times, since loose water keeps flowing for a few seconds.
            float t = Math.Max(0.2f, Config.WaterWaveTrailSeconds);
            sapi.ModLoader.GetModSystem<TemporaryBlocks>().SweepLiquids(w.Guard, t + 1.5f, t + 5f, t + 12f, t + 25f);
            foreach (var v in w.Caught.Values) if (v is not EntityPlayer) { v.Pos.Motion.X *= 0.3; v.Pos.Motion.Z *= 0.3; }
            w.Caught.Clear();
        }

        // ================= Client: being swept by a wave =================

        float carryX, carryZ, carrySpeed;
        long carryUntilMs;
        long carryTickId;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Network.GetChannel(Channel).SetMessageHandler<WaveCarryPacket>(p =>
            {
                carryX = p.DirX; carryZ = p.DirZ; carrySpeed = p.Speed;
                carryUntilMs = capi.World.ElapsedMilliseconds + Math.Max(50, p.Millis);
                if (carryTickId == 0) carryTickId = capi.Event.RegisterGameTickListener(ClientCarry, 16);
            });
        }

        void ClientCarry(float dt)
        {
            var e = capi.World.Player?.Entity;
            if (e == null || capi.World.ElapsedMilliseconds > carryUntilMs)
            {
                capi.Event.UnregisterGameTickListener(carryTickId);
                carryTickId = 0;
                return;
            }
            e.Pos.Motion.X = carryX * carrySpeed;
            e.Pos.Motion.Z = carryZ * carrySpeed;
            if (e.Pos.Motion.Y < 0.01) e.Pos.Motion.Y = 0.01;
        }
    }
}
