using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Earth looks for <see cref="JutsuFxSystem"/>, in the style of the anime: real chunks of rock and soil (the ground's
    /// own blocks, drawn small and tumbling), thick tan dust, clods of dirt raining back down and dark cracks left in the
    /// ground. Earth bolts fly as a tumbling boulder shedding dirt, impacts burst into rocks that bounce and settle,
    /// Doton: Dōheki's Earth Split heaves slabs of ground up in a ring, and Doronami pours out a wave of mud.
    /// Everything here is lit like the world around it.
    /// </summary>
    public static class EarthFx
    {
        public static readonly Vec4f DustTint = new(0.66f, 0.56f, 0.43f, 1f);
        public static readonly Vec4f DarkDustTint = new(0.5f, 0.42f, 0.33f, 1f);
        public static readonly Vec4f CrackTint = new(0.17f, 0.13f, 0.1f, 1f);
        public static readonly Vec4f ClodTint = new(0.5f, 0.38f, 0.26f, 1f);
        static readonly Vec4f RockTint = new(1f, 1f, 1f, 1f);

        /// <summary>Doronami's mud for <see cref="WaterFx.Cone"/>: stream, spray, foam and pool tints.</summary>
        public static readonly Vec4f[] MudPalette =
        {
            new(0.45f, 0.33f, 0.22f, 1f),
            new(0.55f, 0.45f, 0.32f, 1f),
            new(0.5f, 0.4f, 0.3f, 1f),
            new(0.35f, 0.26f, 0.18f, 1f)
        };

        /// <summary>Cone and impact packet <see cref="JutsuFxPacket.Code"/> of Earth Split.</summary>
        public const string EruptionCode = "douheki";

        const float Gravity = 16f;

        static readonly Random rand = new();
        static readonly Vec3d Up = new(0, 1, 0);
        static int fallbackBlock = -1;
        static int jutsuRockBlock = -1;

        /// <summary>Forgets the cached block ids (they differ between worlds).</summary>
        public static void ResetCache() { fallbackBlock = -1; jutsuRockBlock = -1; }

        static float Rand(float min, float max) => min + (float)rand.NextDouble() * (max - min);

        /// <summary>
        /// The block to break chunks off for an effect at <paramref name="at"/>: the soil, sand, gravel or stone under
        /// it, or plain granite when the ground there is something else (or too far down). With
        /// <paramref name="rock"/>: the mod's anime-style jutsu rock (else the local stone, looking deeper), for boulders, thrown rocks, spires and Earth Shield.
        /// </summary>
        public static int ChunkBlock(IWorldAccessor world, Vec3d at, bool rock = false)
        {
            // Boulders, spires and Earth Shield are the mod's anime-style jutsu rock when it is loaded.
            if (rock)
            {
                if (jutsuRockBlock < 0) jutsuRockBlock = world.GetBlock(new AssetLocation("shinobiarts", "jutsurock"))?.BlockId ?? 0;
                if (jutsuRockBlock > 0) return jutsuRockBlock;
            }
            var ba = world.BlockAccessor;
            var pos = new BlockPos((int)Math.Floor(at.X), (int)Math.Floor(at.Y), (int)Math.Floor(at.Z), 0);
            for (int i = 0; i < (rock ? 10 : 4); i++, pos.Y--)
            {
                var block = ba.GetBlock(pos);
                if (block == null || block.BlockId == 0) continue;
                if (rock)
                {
                    if (block.BlockMaterial == EnumBlockMaterial.Stone) return block.BlockId;
                    continue;
                }
                switch (block.BlockMaterial)
                {
                    case EnumBlockMaterial.Soil:
                    case EnumBlockMaterial.Gravel:
                    case EnumBlockMaterial.Sand:
                    case EnumBlockMaterial.Stone:
                    case EnumBlockMaterial.Ore:
                        return block.BlockId;
                }
            }
            if (fallbackBlock < 0)
            {
                var granite = world.GetBlock(new AssetLocation("game", "rock-granite")) ?? world.GetBlock(new AssetLocation("game", "rock-andesite"));
                fallbackBlock = granite?.BlockId ?? 0;
            }
            return fallbackBlock;
        }

        /// <summary>
        /// A thrown chunk: flies, lands, bounces once and settles. Worked out up front, so its place at any moment is
        /// a formula (effects only get their age).
        /// </summary>
        sealed class Tumbler
        {
            readonly Vec3d start, vel;
            readonly double t1 = double.PositiveInfinity, t2;
            readonly Vec3d p1, v1, p2;
            readonly float spinRate, yaw, tilt;
            public readonly float Size;
            public readonly int Block;

            public Tumbler(Vec3d start, Vec3d vel, double ground, float size, int block)
            {
                this.start = start.Clone();
                this.vel = vel;
                Size = size;
                Block = block;
                spinRate = Rand(5f, 12f) * (rand.Next(2) == 0 ? -1 : 1);
                yaw = Rand(0f, GameMath.TWOPI);
                tilt = Rand(0.3f, 1.3f);
                if (double.IsNaN(ground)) return;
                double floor = ground + size * 0.4;
                double drop = Math.Max(0, start.Y - floor);
                t1 = (vel.Y + Math.Sqrt(vel.Y * vel.Y + 2 * Gravity * drop)) / Gravity;
                p1 = new Vec3d(start.X + vel.X * t1, floor, start.Z + vel.Z * t1);
                double landVy = vel.Y - Gravity * t1;
                v1 = new Vec3d(vel.X * 0.4, -landVy * 0.3, vel.Z * 0.4);
                t2 = 2 * v1.Y / Gravity;
                p2 = new Vec3d(p1.X + v1.X * t2, floor, p1.Z + v1.Z * t2);
            }

            /// <summary>Where the chunk is <paramref name="t"/> seconds after it was thrown; true once it lies still.</summary>
            public bool At(double t, Vec3d into)
            {
                if (t < t1)
                {
                    into.Set(start.X + vel.X * t, start.Y + vel.Y * t - 0.5 * Gravity * t * t, start.Z + vel.Z * t);
                    return false;
                }
                double b = t - t1;
                if (b < t2)
                {
                    into.Set(p1.X + v1.X * b, p1.Y + v1.Y * b - 0.5 * Gravity * b * b, p1.Z + v1.Z * b);
                    return false;
                }
                into.Set(p2);
                return true;
            }

            public void Draw(FxBatch batch, double t, Vec3d tmp, float alpha, float shrink = 1f)
            {
                At(t, tmp);
                double spinT = Math.Min(t, t1 + t2);
                batch.Chunk(Block, tmp, yaw, tilt, (float)(spinRate * spinT), Size * shrink, RockTint, alpha);
            }
        }

        /// <summary>A clod of dirt flung out: falls under gravity, stops on the ground.</summary>
        static void Clod(FxBatch batch, Vec3d from, Vec3d vel, double ground, double t, int i, float alpha, Vec3d tmp)
        {
            double y = from.Y + vel.Y * t - 0.5 * Gravity * t * t;
            double k = t;
            if (!double.IsNaN(ground) && y < ground + 0.04)
            {
                y = ground + 0.04;
                // Time it hit the ground, so it stops sliding.
                double disc = vel.Y * vel.Y + 2 * Gravity * Math.Max(0, from.Y - ground - 0.04);
                k = Math.Min(t, (vel.Y + Math.Sqrt(disc)) / Gravity);
            }
            tmp.Set(from.X + vel.X * k, y, from.Z + vel.Z * k);
            batch.LitSprite(JutsuFxSprite.Clod, tmp, 0.06f + (i % 3) * 0.025f, ClodTint, alpha, i * 1.7f + (float)k * 6f);
        }

        static Vec3d Outward(double turn, double outward, double up) => new(Math.Cos(turn) * outward, up, Math.Sin(turn) * outward);

        /// <summary>Earth nature bolts: a tumbling boulder trailing dust and dropping clods of dirt.</summary>
        public sealed class BoltTrail : FxEffect
        {
            const float KeepMs = 380f;
            const float LingerMs = 700f;
            const int MaxClods = 18;
            const float ClodEveryMs = 70f;
            const float ClodLifeMs = 650f;

            readonly Func<Vec3d> head;
            readonly IWorldAccessor world;
            readonly FxTrail trail = new();
            readonly Vec3d sample = new();
            readonly Vec3d tmp = new();
            readonly Vec3d[] clodFrom = new Vec3d[MaxClods];
            readonly Vec3d[] clodVel = new Vec3d[MaxClods];
            readonly float[] clodAt = new float[MaxClods];
            readonly float yaw = Rand(0f, GameMath.TWOPI);
            int block = -1;
            int nextClod;
            float lastClod = -1000f;
            float goneAt = -1f;

            public BoltTrail(IWorldAccessor world, Func<Vec3d> head)
            {
                this.world = world;
                this.head = head;
                for (int i = 0; i < MaxClods; i++) clodAt[i] = -10000f;
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = goneAt < 0 ? head() : null;
                if (pos == null && goneAt < 0) goneAt = ageMs;
                float linger = 1f;
                if (goneAt >= 0)
                {
                    linger = 1f - (ageMs - goneAt) / LingerMs;
                    if (linger <= 0f) return false;
                }
                else
                {
                    trail.Push(pos, ageMs, KeepMs);
                    if (block < 0) block = ChunkBlock(world, pos, true);
                    // The boulder, tumbling end over end, with a skin of dust around it.
                    batch.Chunk(block, pos, yaw, 1.1f, ageMs / 70f, 0.65f, RockTint);
                    batch.LitSprite(JutsuFxSprite.Smoke, pos, 0.6f, DustTint, 0.35f, ageMs / 200f);
                    if (ageMs - lastClod >= ClodEveryMs)
                    {
                        lastClod = ageMs;
                        int c = nextClod++ % MaxClods;
                        clodFrom[c] = pos.Clone();
                        clodVel[c] = new Vec3d(Rand(-0.8f, 0.8f), Rand(0f, 1.2f), Rand(-0.8f, 0.8f));
                        clodAt[c] = ageMs;
                    }
                }

                // Dust hanging along the path, thickest just behind the boulder.
                double len = trail.Length;
                int k = 0;
                for (double back = 0.35; back < len; back += 0.4, k++)
                {
                    if (!trail.PointBack(back, sample)) break;
                    float f = 1f - (float)(back / Math.Max(len, 0.4));
                    batch.LitSprite(JutsuFxSprite.Smoke, sample, 0.25f + 0.35f * (1f - f), DustTint, 0.45f * f * linger, k * 0.9f + ageMs / 400f);
                }

                // Clods of dirt falling off it.
                for (int i = 0; i < MaxClods; i++)
                {
                    float life = ageMs - clodAt[i];
                    if (life < 0 || life > ClodLifeMs) continue;
                    double t = life / 1000.0;
                    Clod(batch, clodFrom[i], clodVel[i], double.NaN, t, i, 1f - life / ClodLifeMs, tmp);
                }
                return true;
            }
        }

        /// <summary>An earth bolt hitting: a burst of rock chunks that bounce and settle, dust, flying clods and a crack.</summary>
        public sealed class Impact : FxEffect
        {
            const float LifeMs = 3400f;
            const float FadeMs = 700f;
            const int Rocks = 7;
            const int Clods = 14;
            const int Dusts = 8;

            readonly Vec3d at;
            readonly double ground;
            readonly bool nearGround;
            readonly Tumbler[] rocks = new Tumbler[Rocks];
            readonly Vec3d[] clodVel = new Vec3d[Clods];
            readonly Vec3d[] dustDir = new Vec3d[Dusts];
            readonly float roll = Rand(0f, GameMath.TWOPI);
            readonly Vec3d tmp = new();
            readonly Vec3d tmp2 = new();
            readonly float scale;

            public Impact(IWorldAccessor world, Vec3d at, float scale = 1f)
            {
                this.at = at.Clone();
                this.scale = scale;
                ground = WaterFx.GroundBelow(world, at, 3);
                nearGround = !double.IsNaN(ground) && at.Y - ground < 1.6;
                int block = ChunkBlock(world, at, true);
                for (int i = 0; i < Rocks; i++)
                {
                    double turn = (i + rand.NextDouble() * 0.7) * GameMath.TWOPI / Rocks;
                    rocks[i] = new Tumbler(at, Outward(turn, Rand(1.5f, 3.5f) * scale, Rand(3f, 6.5f)), ground, Rand(0.16f, 0.3f) * scale, block);
                }
                for (int i = 0; i < Clods; i++)
                {
                    clodVel[i] = Outward(rand.NextDouble() * GameMath.TWOPI, Rand(1.5f, 4.5f) * scale, Rand(2.5f, 7f));
                }
                for (int i = 0; i < Dusts; i++)
                {
                    double turn = (i + rand.NextDouble() * 0.6) * GameMath.TWOPI / Dusts;
                    dustDir[i] = new Vec3d(Math.Cos(turn), 0, Math.Sin(turn));
                }
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;
                double t = ageMs / 1000.0;
                float fade = GameMath.Clamp((LifeMs - ageMs) / FadeMs, 0f, 1f);

                // A dark crack in the ground where it struck.
                if (nearGround)
                {
                    float open = GameMath.Clamp(ageMs / 120f, 0f, 1f);
                    tmp.Set(at.X, ground + 0.02, at.Z);
                    batch.Flat(JutsuFxSprite.Crack, tmp, 1.3f * scale * (0.6f + 0.4f * open), CrackTint, 0.9f * fade, roll);
                }

                // Rocks thrown out, bouncing and settling, then sinking out of sight.
                foreach (var rock in rocks) rock.Draw(batch, t, tmp, 1f, 0.3f + 0.7f * fade);

                // A burst of dust: a billow at the point and a ring rolling out along the ground.
                float burstT = GameMath.Clamp(ageMs / 1800f, 0f, 1f);
                float grow = 1f - (1f - burstT) * (1f - burstT);
                batch.LitSprite(JutsuFxSprite.Smoke, at, (0.5f + 1.3f * grow) * scale, DustTint, 0.75f * (1f - burstT), roll + ageMs / 600f);
                if (nearGround)
                {
                    for (int i = 0; i < Dusts; i++)
                    {
                        double travel = grow * 2.2 * scale;
                        tmp.Set(at.X + dustDir[i].X * travel, ground + 0.3 + burstT * 0.6, at.Z + dustDir[i].Z * travel);
                        batch.LitSprite(JutsuFxSprite.Smoke, tmp, (0.35f + 0.7f * grow) * scale, i % 2 == 0 ? DustTint : DarkDustTint, 0.6f * (1f - burstT), i + burstT);
                    }
                }

                // Clods of dirt raining back down.
                if (ageMs < 2200f)
                {
                    float clodAlpha = Math.Min(1f, (2200f - ageMs) / 500f);
                    for (int i = 0; i < Clods; i++) Clod(batch, at, clodVel[i], ground, t, i, clodAlpha, tmp2);
                }
                return true;
            }
        }

        /// <summary>
        /// Doton: Dōheki's Earth Split: the ground cracks open, jagged spires of rock burst up leaning outward in a
        /// ring and sink back, rocks shoot up and rain down, and a wall of dust rolls out.
        /// </summary>
        public sealed class Eruption : FxEffect
        {
            const float LifeMs = 4200f;
            const float FadeMs = 800f;
            const float SlabRiseMs = 180f;
            const float SlabHoldMs = 1900f;
            const float SlabSinkMs = 900f;

            readonly Vec3d at;
            readonly double ground;
            readonly float radius;
            readonly int block, rockBlock;
            readonly Tumbler[] rocks;
            readonly Vec3d[] slabAt;
            readonly float[] slabYaw, slabTilt, slabSize, slabTall, slabDelay;
            readonly Vec3d[] clodFrom, clodVel;
            readonly Vec3d[] dustDir;
            readonly float roll = Rand(0f, GameMath.TWOPI);
            readonly Vec3d tmp = new();
            readonly Vec3d tmp2 = new();

            const float ColumnRiseMs = 220f;
            const float ColumnShowMs = 380f;
            const float CrumbleMs = 1400f;

            /// <summary>Spires the server placed as real blocks: (x, ground-top y, z, height) groups, or null.</summary>
            readonly int[] columns;
            readonly int columnBlock;
            readonly float standMs;
            readonly float[] columnDelay;

            /// <param name="columns">Spires placed as real blocks (from the packet); null draws the leaning spires of the look only.</param>
            /// <param name="standSeconds">How long the real spires stand before they crumble.</param>
            public Eruption(IWorldAccessor world, Vec3d at, float radius, int[] columns = null, int columnBlock = 0, float standSeconds = 0f)
            {
                this.at = at.Clone();
                if (columns != null && columns.Length >= 4 && columnBlock > 0)
                {
                    this.columns = columns;
                    this.columnBlock = columnBlock;
                    standMs = Math.Max(0f, standSeconds) * 1000f;
                    columnDelay = new float[columns.Length / 4];
                    for (int c = 0; c < columnDelay.Length; c++)
                    {
                        double dx = columns[c * 4] + 0.5 - at.X, dz = columns[c * 4 + 2] + 0.5 - at.Z;
                        columnDelay[c] = (float)Math.Min(1.0, Math.Sqrt(dx * dx + dz * dz) / Math.Max(1f, radius)) * 160f;
                    }
                }
                this.radius = Math.Max(1f, radius);
                double g = WaterFx.GroundBelow(world, at.AddCopy(0, 0.5, 0), 2);
                ground = double.IsNaN(g) ? at.Y : g;
                block = ChunkBlock(world, new Vec3d(at.X, ground - 0.5, at.Z), true);
                rockBlock = ChunkBlock(world, new Vec3d(at.X, ground - 0.5, at.Z), true);

                // Spires of rock jutting up, in a rough ring with one or two in the middle.
                int slabs = 6 + (int)(this.radius * 3);
                slabAt = new Vec3d[slabs];
                slabYaw = new float[slabs];
                slabTilt = new float[slabs];
                slabSize = new float[slabs];
                slabTall = new float[slabs];
                slabDelay = new float[slabs];
                for (int i = 0; i < slabs; i++)
                {
                    double turn = (i + rand.NextDouble() * 0.5) * GameMath.TWOPI / slabs;
                    double r = i < 2 ? rand.NextDouble() * 0.4 * this.radius : this.radius * Rand(0.45f, 0.95f);
                    slabAt[i] = new Vec3d(at.X + Math.Cos(turn) * r, ground, at.Z + Math.Sin(turn) * r);
                    // Yaw that turns the spire's lean toward the outside: its up axis leans along (sin yaw, cos yaw) in x, z.
                    slabYaw[i] = GameMath.PIHALF - (float)turn + Rand(-0.35f, 0.35f);
                    // Leaning outward, like ground pushed up from below; the middle ones stand straighter.
                    slabTilt[i] = i < 2 ? Rand(0.05f, 0.25f) : Rand(0.3f, 0.7f);
                    slabSize[i] = Rand(0.45f, 0.75f);
                    slabTall[i] = Rand(2.2f, 3.6f);
                    // The middle goes first and the split runs outward.
                    slabDelay[i] = (float)(r / this.radius) * 160f;
                }

                int rockCount = 8 + (int)(this.radius * 3);
                rocks = new Tumbler[rockCount];
                for (int i = 0; i < rockCount; i++)
                {
                    double turn = rand.NextDouble() * GameMath.TWOPI;
                    double r = Math.Sqrt(rand.NextDouble()) * this.radius;
                    var from = new Vec3d(at.X + Math.Cos(turn) * r, ground + 0.1, at.Z + Math.Sin(turn) * r);
                    rocks[i] = new Tumbler(from, Outward(turn, Rand(0.5f, 2.5f), Rand(5f, 10f)), ground, Rand(0.2f, 0.45f), block);
                }

                int clods = 26;
                clodFrom = new Vec3d[clods];
                clodVel = new Vec3d[clods];
                for (int i = 0; i < clods; i++)
                {
                    double turn = rand.NextDouble() * GameMath.TWOPI;
                    double r = Math.Sqrt(rand.NextDouble()) * this.radius;
                    clodFrom[i] = new Vec3d(at.X + Math.Cos(turn) * r, ground + 0.1, at.Z + Math.Sin(turn) * r);
                    clodVel[i] = Outward(turn, Rand(1f, 3.5f), Rand(4f, 9f));
                }

                dustDir = new Vec3d[12];
                for (int i = 0; i < dustDir.Length; i++)
                {
                    double turn = (i + rand.NextDouble() * 0.6) * GameMath.TWOPI / dustDir.Length;
                    dustDir[i] = new Vec3d(Math.Cos(turn), 0, Math.Sin(turn));
                }
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (columns != null)
                {
                    RenderColumns(batch, ageMs);
                    if (ageMs > LifeMs) return ageMs < standMs + CrumbleMs;
                }
                else if (ageMs > LifeMs) return false;
                double t = ageMs / 1000.0;
                float fade = GameMath.Clamp((LifeMs - ageMs) / FadeMs, 0f, 1f);

                // The split: a big crack and a smaller one across it.
                float open = GameMath.Clamp(ageMs / 200f, 0f, 1f);
                tmp.Set(at.X, ground + 0.02, at.Z);
                batch.Flat(JutsuFxSprite.Crack, tmp, radius * 1.25f * (0.4f + 0.6f * open), CrackTint, 0.95f * fade, roll);
                tmp.Y += 0.005;
                batch.Flat(JutsuFxSprite.Crack, tmp, radius * 0.8f * open, CrackTint, 0.8f * fade, roll + 1.9f);

                // Without real spires: slabs of rock heaving up, holding, then sinking back.
                for (int i = 0; columns == null && i < slabAt.Length; i++)
                {
                    float local = ageMs - slabDelay[i];
                    if (local < 0) continue;
                    float up;
                    if (local < SlabRiseMs) up = local / SlabRiseMs;
                    else if (local < SlabRiseMs + SlabHoldMs) up = 1f;
                    else up = 1f - (local - SlabRiseMs - SlabHoldMs) / SlabSinkMs;
                    if (up <= 0f) continue;
                    // Overshoot a little as it bursts up.
                    float jolt = local < SlabRiseMs * 2 ? 1f + 0.12f * MathF.Sin(local / SlabRiseMs * MathF.PI) : 1f;
                    // A tall block of rock with a narrower, twisted cap on it: a rough, pointed spire.
                    float s = slabSize[i];
                    float height = s * slabTall[i];
                    double lean = Math.Cos(slabTilt[i]);
                    double rise = (up * jolt - 1) * height * 0.9;
                    // Where the spire's up axis points, so it stands on its base (tilt about x, then yaw about y).
                    double outX = Math.Sin(slabYaw[i]) * Math.Sin(slabTilt[i]), outZ = Math.Cos(slabYaw[i]) * Math.Sin(slabTilt[i]);
                    double baseY = ground - 0.25 + rise;
                    tmp.Set(slabAt[i].X + outX * height * 0.5, baseY + lean * height * 0.5, slabAt[i].Z + outZ * height * 0.5);
                    batch.Chunk(rockBlock, tmp, slabYaw[i], slabTilt[i], 0.6f + i, s, RockTint, 1f, slabTall[i]);
                    float cap = s * 0.6f, capTall = slabTall[i] * 0.45f;
                    double capAlong = height + cap * capTall * 0.3;
                    tmp.Set(slabAt[i].X + outX * capAlong, baseY + lean * capAlong, slabAt[i].Z + outZ * capAlong);
                    batch.Chunk(rockBlock, tmp, slabYaw[i], slabTilt[i] + 0.12f, 1.4f + i, cap, RockTint, 1f, capTall);
                }

                // Rocks shooting up and raining down.
                foreach (var rock in rocks) rock.Draw(batch, t, tmp, 1f, 0.3f + 0.7f * fade);

                // Dust: a column over the middle and a wall rolling outward.
                float burstT = GameMath.Clamp(ageMs / 2600f, 0f, 1f);
                float grow = 1f - (1f - burstT) * (1f - burstT);
                for (int h = 0; h < 3; h++)
                {
                    tmp.Set(at.X, ground + 0.5 + h * (0.6 + 1.2 * grow), at.Z);
                    batch.LitSprite(JutsuFxSprite.Smoke, tmp, (0.8f + radius * 0.5f * grow) * (1f - h * 0.2f), h == 0 ? DarkDustTint : DustTint, 0.7f * (1f - burstT), roll + h + ageMs / 700f);
                }
                for (int i = 0; i < dustDir.Length; i++)
                {
                    double travel = radius * (0.5 + 0.9 * grow);
                    tmp.Set(at.X + dustDir[i].X * travel, ground + 0.4 + burstT * 0.8, at.Z + dustDir[i].Z * travel);
                    batch.LitSprite(JutsuFxSprite.Smoke, tmp, 0.6f + 0.9f * grow, i % 2 == 0 ? DustTint : DarkDustTint, 0.65f * (1f - burstT), i + burstT * 2f);
                }

                // Clods of dirt.
                if (ageMs < 2600f)
                {
                    float clodAlpha = Math.Min(1f, (2600f - ageMs) / 500f);
                    for (int i = 0; i < clodFrom.Length; i++) Clod(batch, clodFrom[i], clodVel[i], ground, t, i, clodAlpha, tmp2);
                }
                return true;
            }

            /// <summary>
            /// The real spires: drawn rising out of the ground until the server's blocks are in, then (when their time
            /// is up) sinking back while they crumble into dust and falling stones.
            /// </summary>
            void RenderColumns(FxBatch batch, float ageMs)
            {
                for (int c = 0; c < columnDelay.Length; c++)
                {
                    int x = columns[c * 4], top = columns[c * 4 + 1], z = columns[c * 4 + 2], height = columns[c * 4 + 3];
                    if (height <= 0) continue;
                    float local = ageMs - columnDelay[c];
                    float up;
                    if (local < 0) continue;
                    if (local < ColumnShowMs) up = Math.Min(1f, local / ColumnRiseMs);
                    else if (ageMs >= standMs && ageMs < standMs + CrumbleMs * 0.5f) up = 1f - (ageMs - standMs) / (CrumbleMs * 0.5f);
                    else up = 0f;
                    // Slightly thinner than the blocks so the two never flicker against each other.
                    if (up > 0f)
                    {
                        tmp.Set(x + 0.5, top + height * 0.5 - (1f - up) * height, z + 0.5);
                        batch.Chunk(columnBlock, tmp, 0f, 0f, 0f, 0.97f, RockTint, 1f, height);
                    }
                    // Dust bursting out of the ground as it rises, and again as it crumbles.
                    float dustA = local < 600f ? 1f - local / 600f : (ageMs >= standMs && ageMs < standMs + CrumbleMs ? 1f - (ageMs - standMs) / CrumbleMs : 0f);
                    if (dustA > 0f)
                    {
                        float k = local < 600f ? local / 600f : (ageMs - standMs) / CrumbleMs;
                        tmp.Set(x + 0.5, top + 0.3 + k * 0.6, z + 0.5);
                        batch.LitSprite(JutsuFxSprite.Smoke, tmp, 0.5f + 0.8f * k, c % 2 == 0 ? DustTint : DarkDustTint, 0.6f * dustA, c + k);
                    }
                    // Stones tumbling off the top as it crumbles.
                    if (ageMs >= standMs && ageMs < standMs + CrumbleMs)
                    {
                        double ft = (ageMs - standMs) / 1000.0;
                        for (int s = 0; s < 3; s++)
                        {
                            double ang = c * 2.1 + s * 2.09;
                            double y = top + height - 0.2 + 2.0 * ft - 0.5 * Gravity * ft * ft;
                            if (y < top + 0.1) y = top + 0.1;
                            tmp.Set(x + 0.5 + Math.Cos(ang) * (0.3 + 1.2 * ft), y, z + 0.5 + Math.Sin(ang) * (0.3 + 1.2 * ft));
                            batch.Chunk(columnBlock, tmp, (float)ang, 0.7f, (float)(ft * 8 + s), 0.22f, RockTint, Math.Min(1f, (float)((CrumbleMs / 1000.0 - ft) * 3)));
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Doronami (Mud Wave) on top of its mud cone: lumps of earth and clods carried out in the wave, tumbling and
        /// landing along it.
        /// </summary>
        public sealed class MudChunks : FxEffect
        {
            const float LifeMs = 2600f;
            const float FadeMs = 600f;
            const int Rocks = 9;
            const int Clods = 22;

            readonly Tumbler[] rocks = new Tumbler[Rocks];
            readonly float[] rockDelay = new float[Rocks];
            readonly Vec3d[] clodFrom = new Vec3d[Clods];
            readonly Vec3d[] clodVel = new Vec3d[Clods];
            readonly double[] clodGround = new double[Clods];
            readonly float[] clodDelay = new float[Clods];
            readonly Vec3d tmp = new();

            public MudChunks(IWorldAccessor world, Vec3d start, Vec3d farCentre, float halfAngleDeg)
            {
                Vec3d axis = farCentre - start;
                double length = Math.Max(1, axis.Length());
                axis.Normalize();
                LightningFx.Perpendiculars(axis, out Vec3d side, out Vec3d up);
                double spread = Math.Tan(halfAngleDeg * GameMath.DEG2RAD);
                int block = ChunkBlock(world, start.AddCopy(0, -1.6, 0));
                // Fast enough to reach about the end of the cone before landing.
                double speed = length / 0.55;
                for (int i = 0; i < Rocks; i++)
                {
                    var d = (axis + side * (Rand(-1f, 1f) * spread) + up * (Rand(0f, 0.6f) * spread)).Normalize();
                    var landAt = start + d * length * Rand(0.5f, 1f);
                    rocks[i] = new Tumbler(start, d * speed * Rand(0.6f, 1f), WaterFx.GroundBelow(world, landAt, 5), Rand(0.15f, 0.32f), block);
                    rockDelay[i] = Rand(0f, 300f);
                }
                for (int i = 0; i < Clods; i++)
                {
                    var d = (axis + side * (Rand(-1f, 1f) * spread) + up * (Rand(-0.3f, 0.8f) * spread)).Normalize();
                    clodFrom[i] = start;
                    clodVel[i] = d * speed * Rand(0.5f, 1f);
                    clodGround[i] = WaterFx.GroundBelow(world, start + d * length * 0.8, 5);
                    clodDelay[i] = Rand(0f, 380f);
                }
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;
                float fade = GameMath.Clamp((LifeMs - ageMs) / FadeMs, 0f, 1f);
                for (int i = 0; i < Rocks; i++)
                {
                    float local = ageMs - rockDelay[i];
                    if (local < 0) continue;
                    rocks[i].Draw(batch, local / 1000.0, tmp, 1f, 0.3f + 0.7f * fade);
                }
                for (int i = 0; i < Clods; i++)
                {
                    float local = ageMs - clodDelay[i];
                    if (local < 0 || local > 2000f) continue;
                    Clod(batch, clodFrom[i], clodVel[i], clodGround[i], local / 1000.0, i, Math.Min(1f, (2000f - local) / 400f), tmp);
                }
                return true;
            }
        }

        /// <summary>
        /// Doton: Tōjun (Earth Shield) on a player: a thin layer of stone over every part of the body, following its
        /// animation, for as long as the shield holds. Each body part gets a stone block shaped to it and a little
        /// bigger, so the player looks carved out of rock. Not drawn on yourself in first person.
        /// </summary>
        public sealed class StoneSkin : FxEffect
        {
            /// <summary>The player body parts (seraph shape elements) the stone covers.</summary>
            static readonly string[] Parts =
            {
                "LowerTorso", "UpperTorso", "Neck", "Head",
                "UpperArmL", "LowerArmL", "UpperArmR", "LowerArmR",
                "UpperFootL", "LowerFootL", "UpperFootR", "LowerFootR"
            };
            const float FormMs = 350f;
            /// <summary>
            /// How much bigger than the body part the stone is, in blocks on each side: thick enough on the body to
            /// cover clothes, belts, sashes and necklaces drawn over it, thinner on the limbs.
            /// </summary>
            static float SkinFor(string part) => part switch
            {
                "LowerTorso" or "UpperTorso" => 0.075f,
                "Neck" => 0.08f,
                "Head" => 0.055f,
                _ => 0.05f
            };

            readonly ICoreClientAPI capi;
            readonly Entity entity;
            readonly Action onEnd;
            readonly float[][] matrices = new float[Parts.Length][];
            readonly Matrixf work = new();
            readonly Vec4f tint = new(0.9f, 0.86f, 0.8f, 1f);
            int block = -1;

            public StoneSkin(ICoreClientAPI capi, Entity entity, Action onEnd)
            {
                this.capi = capi;
                this.entity = entity;
                this.onEnd = onEnd;
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (entity == null || !entity.Alive || entity.State != EnumEntityState.Active || !ElementalJutsuSystem.HasShield(entity))
                {
                    onEnd?.Invoke();
                    return false;
                }
                var me = capi.World.Player;
                if (entity == me?.Entity && me.CameraMode == EnumCameraMode.FirstPerson) return true;
                if (entity.Properties?.Client?.Renderer is not EntityShapeRenderer renderer || renderer.ModelMat == null) return true;
                var animator = entity.AnimManager?.Animator;
                if (animator == null) return true;
                if (block < 0) block = ChunkBlock(capi.World, entity.Pos.XYZ, true);

                // The stone spreads over the body as it forms: a touch thinner at first.
                float form = GameMath.Clamp(ageMs / FormMs, 0f, 1f);
                for (int i = 0; i < Parts.Length; i++)
                {
                    var pose = animator.GetPosebyName(Parts[i]);
                    var el = pose?.ForElement;
                    if (el?.From == null || el.To == null || pose.AnimModelMatrix == null) continue;
                    float sx = (float)Math.Abs(el.To[0] - el.From[0]) / 16f;
                    float sy = (float)Math.Abs(el.To[1] - el.From[1]) / 16f;
                    float sz = (float)Math.Abs(el.To[2] - el.From[2]) / 16f;
                    if (sx < 0.01f || sy < 0.01f || sz < 0.01f) continue;
                    float grow = (SkinFor(Parts[i]) * 2f) * (0.5f + 0.5f * form);
                    // Body part space starts at its "from" corner, in blocks: centre the stone on the part.
                    work.Set(renderer.ModelMat)
                        .Mul(pose.AnimModelMatrix)
                        .Translate(sx * 0.5f, sy * 0.5f, sz * 0.5f)
                        .Scale(sx + grow, sy + grow, sz + grow)
                        .Translate(-0.5f, -0.5f, -0.5f);
                    var m = matrices[i] ??= new float[16];
                    Array.Copy(work.Values, m, 16);
                    batch.BlockWithMatrix(block, m, tint, 0.4f + 0.6f * form);
                }
                return true;
            }
        }

        /// <summary>Earth Split with particles, for when the effects renderer is off (the look it had before).</summary>
        public static void FallbackEruption(IWorldAccessor world, Vec3d target, float radius)
        {
            int color = ColorUtil.ToRgba(255, 110, 95, 70);
            world.SpawnParticles(new SimpleParticleProperties(60f, 80f, color, target.AddCopy(-radius * 0.7, 0.0, -radius * 0.7), target.AddCopy(radius * 0.7, 0.2, radius * 0.7), new Vec3f(-1.5f, 5f, -1.5f), new Vec3f(1.5f, 9f, 1.5f), 1.5f, 1.2f, 0.4f, 1.2f));
            world.SpawnParticles(new SimpleParticleProperties(20f, 30f, ColorUtil.ToRgba(120, 150, 130, 100), target.AddCopy(-radius, 0f, -radius), target.AddCopy(radius, 0.5, radius), new Vec3f(-0.6f, 0.4f, -0.6f), new Vec3f(0.6f, 1.6f, 0.6f), 2f, -0.02f, 0.8f, 1.6f, EnumParticleModel.Quad)
            {
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -60f)
            });
        }
    }
}
