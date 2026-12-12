using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Water looks for <see cref="JutsuFxSystem"/>, in the style of the anime: see-through water with bright white
    /// foam and spray rather than glowing light. Water bolts are wobbling spheres shedding droplets, Hakisuitoge
    /// needles are thin glinting jets, Suikōdan is a shark made of water pushing a bow wave, impacts throw up a crown
    /// splash with droplets and leave a pool spreading on the ground, and Mizurappa is a crushing wave of water jets.
    /// Everything here is lit like the world around it, so water at night is dark and water by day is bright.
    /// </summary>
    public static class WaterFx
    {
        /// <summary>Bolt element used by the shark jutsu (Suikōdan, Suikōsandan) for their look.</summary>
        public const string SharkLook = "shark";

        /// <summary>A shark impact is this much bigger than a water bolt's.</summary>
        public const float SharkImpactScale = 1.9f;

        /// <summary>Downward pull on thrown droplets, blocks per second squared.</summary>
        const double DropGravity = 14;

        public static readonly Vec4f WaterTint = new(0.5f, 0.78f, 1f, 1f);
        public static readonly Vec4f DeepTint = new(0.3f, 0.55f, 0.9f, 1f);
        public static readonly Vec4f FoamTint = new(1f, 1f, 1f, 1f);
        public static readonly Vec4f SprayTint = new(0.88f, 0.96f, 1f, 1f);
        /// <summary>Standing water left on the ground: a deeper blue, nearly opaque, like a real puddle.</summary>
        public static readonly Vec4f PoolTint = new(0.36f, 0.6f, 0.9f, 1f);
        public static readonly Vec4f MistTint = new(0.9f, 0.95f, 1f, 0.6f);

        static readonly Random rand = new();

        static float Rand(float min, float max) => min + (float)rand.NextDouble() * (max - min);

        /// <summary>
        /// Height of the top of the ground (or water surface) below <paramref name="at"/>, searching
        /// <paramref name="maxDrop"/> blocks down; NaN when there is none that close.
        /// </summary>
        public static double GroundBelow(IWorldAccessor world, Vec3d at, double maxDrop)
        {
            var ba = world.BlockAccessor;
            var pos = new BlockPos((int)Math.Floor(at.X), (int)Math.Floor(at.Y), (int)Math.Floor(at.Z), 0);
            int bottom = (int)Math.Floor(at.Y - maxDrop);
            for (; pos.Y >= bottom; pos.Y--)
            {
                var block = ba.GetBlock(pos);
                if (block == null || block.BlockId == 0) continue;
                if (block.IsLiquid()) return pos.Y + Math.Min(1.0, (block.LiquidLevel + 1) / 8.0) - 0.1;
                var boxes = block.GetCollisionBoxes(ba, pos);
                if (boxes == null || boxes.Length == 0) continue;
                float top = 0;
                foreach (var box in boxes) top = Math.Max(top, box.Y2);
                double y = pos.Y + top;
                if (y <= at.Y + 0.01) return y;
            }
            return double.NaN;
        }

        /// <summary>Suiton: Mizudama (Water Sphere) and plain water bolts: a wobbling sphere shedding droplets.</summary>
        public sealed class BoltTrail : FxEffect
        {
            const float KeepMs = 280f;
            const double TrailBlocks = 1.6;
            const double DropSpacing = 0.2;

            readonly Func<Vec3d> head;
            readonly FxTrail trail = new();
            readonly Vec3d sample = new();
            readonly Vec3d tail = new();

            public BoltTrail(Func<Vec3d> head) { this.head = head; }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = head();
                if (pos == null) return false;
                trail.Push(pos, ageMs, KeepMs);

                double len = Math.Min(TrailBlocks, trail.Length);
                if (len > 0.2 && trail.PointBack(len, tail)) batch.LitStreak(JutsuFxSprite.WaterSheet, pos, tail, 0.42f, WaterTint, 0.45f, 20);
                int i = 0;
                for (double d = DropSpacing; d < len; d += DropSpacing, i++)
                {
                    if (!trail.PointBack(d, sample)) continue;
                    float k = (float)(d / TrailBlocks);
                    sample.Y -= k * k * 0.35;                                    // droplets sag as they fall behind
                    sample.X += Math.Sin(i * 2.3) * 0.08 * k;
                    sample.Z += Math.Cos(i * 1.7) * 0.08 * k;
                    batch.LitSprite(JutsuFxSprite.Water, sample, 0.16f * (1f - k * 0.6f), WaterTint, 0.8f * (1f - k), i * 0.9f, 20);
                }

                float wobble = 1f + 0.07f * MathF.Sin(ageMs / 55f);
                batch.LitSprite(JutsuFxSprite.Water, pos, 0.42f * wobble, WaterTint, 0.95f, ageMs * 0.003f, 30);
                batch.LitSprite(JutsuFxSprite.Water, pos, 0.32f / wobble, DeepTint, 0.5f, -ageMs * 0.004f + 1.5f, 10);
                batch.LitSprite(JutsuFxSprite.Foam, pos, 0.5f, FoamTint, 0.35f, ageMs * 0.006f, 20);
                return true;
            }
        }

        /// <summary>Suiton: Hakisuitoge (Spitting Water Spines): a thin needle of water with a glinting tip.</summary>
        public sealed class NeedleTrail : FxEffect
        {
            const float KeepMs = 160f;
            const double TrailBlocks = 0.9;

            readonly Func<Vec3d> head;
            readonly FxTrail trail = new();
            readonly Vec3d tail = new();
            readonly Vec3d sample = new();

            public NeedleTrail(Func<Vec3d> head) { this.head = head; }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = head();
                if (pos == null) return false;
                trail.Push(pos, ageMs, KeepMs);
                double len = Math.Min(TrailBlocks, trail.Length);
                if (len > 0.1 && trail.PointBack(len, tail))
                {
                    batch.LitStreak(JutsuFxSprite.SoftStreak, pos, tail, 0.2f, WaterTint, 0.55f, 20);
                    batch.LitStreak(JutsuFxSprite.HardStreak, pos, tail, 0.08f, SprayTint, 1f, 60);
                }
                if (trail.PointBack(len * 1.4, sample)) batch.LitSprite(JutsuFxSprite.Water, sample, 0.07f, WaterTint, 0.6f, 0f, 10);
                batch.LitSprite(JutsuFxSprite.Spark, pos, 0.09f, SprayTint, 1f, 0f, 80);
                return true;
            }
        }

        /// <summary>Suiton: Suikōdan (Shark Water Blast): a shark made of water, pushing a bow wave and dragging spray.</summary>
        public sealed class SharkTrail : FxEffect
        {
            const float KeepMs = 400f;
            const double WakeBlocks = 3.2;
            const float Scale = 2f;

            readonly Func<Vec3d> head;
            readonly FxTrail trail = new();
            readonly Vec3d tail = new();
            readonly Vec3d sample = new();
            readonly Vec3d bow = new();
            float yaw, tilt;
            bool aimed;

            /// <param name="flightDir">The bolt's motion when first seen; until a direction is known the shark is not drawn.</param>
            public SharkTrail(Func<Vec3d> head, Vec3d flightDir)
            {
                this.head = head;
                if (flightDir != null && flightDir.Length() > 1e-6) Aim(flightDir.Clone().Normalize());
            }

            void Aim(Vec3d dir)
            {
                yaw = (float)Math.Atan2(dir.X, dir.Z);
                tilt = (float)-Math.Asin(GameMath.Clamp(dir.Y, -1, 1));
                aimed = true;
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = head();
                if (pos == null) return false;
                trail.Push(pos, ageMs, KeepMs);
                Vec3d dir = trail.Direction();
                if (dir != null) Aim(dir);
                if (!aimed) return true;
                double fx = Math.Sin(yaw) * Math.Cos(tilt), fy = -Math.Sin(tilt), fz = Math.Cos(yaw) * Math.Cos(tilt);

                // The shark: its tail sways as it swims.
                float sway = 0.18f * MathF.Sin(ageMs / 90f);
                batch.Model(FxModel.Shark, pos, yaw, tilt, sway, Scale, WaterTint, 25, 0.82f);

                // Bow wave of foam at the snout, a sheet of water and spray streaming off the body.
                bow.Set(pos.X + fx * 1.2, pos.Y + fy * 1.2, pos.Z + fz * 1.2);
                batch.LitSprite(JutsuFxSprite.Foam, bow, 0.75f, FoamTint, 0.7f, ageMs * 0.01f, 25);
                batch.LitSprite(JutsuFxSprite.Water, pos, 1.35f, WaterTint, 0.3f, ageMs * 0.002f, 15);
                double len = Math.Min(WakeBlocks, trail.Length);
                if (len > 0.4 && trail.PointBack(len, tail)) batch.LitStreak(JutsuFxSprite.WaterSheet, pos, tail, 1.3f, WaterTint, 0.5f, 15);
                int i = 0;
                for (double d = 0.8; d < len; d += 0.45, i++)
                {
                    if (!trail.PointBack(d, sample)) continue;
                    float k = (float)(d / WakeBlocks);
                    sample.Y += Math.Sin(i * 1.9 + ageMs / 120.0) * 0.25 - k * 0.4;
                    batch.LitSprite(JutsuFxSprite.Foam, sample, 0.45f * (1f - k * 0.5f), FoamTint, 0.55f * (1f - k), i * 1.3f + ageMs * 0.004f, 15);
                    if ((i & 1) == 0) batch.LitSprite(JutsuFxSprite.Water, sample.AddCopy(0, -0.3, 0), 0.2f, WaterTint, 0.7f * (1f - k), i, 15);
                }
                return true;
            }
        }

        /// <summary>
        /// A water hit: a crown of spray thrown up, droplets arcing out and falling, foam bursting outwards, a little
        /// mist, and a pool spreading on the ground below that lingers and fades.
        /// </summary>
        public sealed class Impact : FxEffect
        {
            const float LifeMs = 6000f;
            const float PoolFadeMs = 2200f;
            const float BurstMs = 900f;
            const int Drops = 16;
            const int Foams = 6;
            const int SidePools = 3;

            readonly Vec3d at;
            readonly float scale;
            readonly double ground;
            readonly Vec3d groundAt;
            readonly Vec3d[] dropVel = new Vec3d[Drops];
            readonly float[] dropSize = new float[Drops];
            readonly Vec3d[] foamDir = new Vec3d[Foams];
            readonly float poolRoll = Rand(0f, GameMath.TWOPI);
            readonly Vec3d[] sidePoolAt = new Vec3d[SidePools];
            readonly float[] sidePoolSize = new float[SidePools];
            readonly float[] sidePoolDelay = new float[SidePools];
            readonly Vec3d tmp = new();

            /// <param name="scale">1 for a water bolt, <see cref="SharkImpactScale"/> for a shark.</param>
            public Impact(IWorldAccessor world, Vec3d at, float scale = 1f)
            {
                this.at = at.Clone();
                this.scale = scale;
                ground = GroundBelow(world, at, 3.5);
                groundAt = double.IsNaN(ground) ? null : new Vec3d(at.X, ground + 0.03, at.Z);
                for (int i = 0; i < Drops; i++)
                {
                    double turn = rand.NextDouble() * GameMath.TWOPI;
                    double outward = Rand(1.2f, 3.4f) * Math.Sqrt(scale);
                    dropVel[i] = new Vec3d(Math.Cos(turn) * outward, Rand(2.5f, 5.5f) * Math.Sqrt(scale), Math.Sin(turn) * outward);
                    dropSize[i] = Rand(0.08f, 0.17f) * scale;
                }
                for (int i = 0; i < Foams; i++)
                    foamDir[i] = new Vec3d(rand.NextDouble() * 2 - 1, rand.NextDouble() * 0.6, rand.NextDouble() * 2 - 1).Normalize();
                // Smaller pools where the thrown water lands around the main one.
                for (int i = 0; i < SidePools; i++)
                {
                    double turn = rand.NextDouble() * GameMath.TWOPI;
                    double away = Rand(0.9f, 1.5f) * scale;
                    var p = new Vec3d(at.X + Math.Cos(turn) * away, at.Y, at.Z + Math.Sin(turn) * away);
                    double g = GroundBelow(world, p, 3.5);
                    if (double.IsNaN(g)) continue;
                    sidePoolAt[i] = new Vec3d(p.X, g + 0.032 + i * 0.002, p.Z);
                    sidePoolSize[i] = Rand(0.7f, 1.1f) * scale;
                    sidePoolDelay[i] = Rand(250f, 600f);
                }
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;
                float s = scale;
                float burstT = GameMath.Clamp(ageMs / BurstMs, 0f, 1f);
                float burstFade = 1f - burstT;

                // Crown splash: shoots up fast, hangs, then falls away.
                float crownT = GameMath.Clamp(ageMs / 700f, 0f, 1f);
                float crownGrow = 1f - (1f - crownT) * (1f - crownT);
                Vec3d crownBase = groundAt != null && at.Y - ground < 1.2 ? groundAt : at;
                tmp.Set(crownBase.X, crownBase.Y + 0.55 * s * crownGrow, crownBase.Z);
                batch.LitUpright(JutsuFxSprite.Splash, tmp, (0.45f + 0.75f * crownGrow) * s, SprayTint, 0.95f * (1f - crownT * crownT), 20);

                // Flash of white spray right at the hit.
                float flashT = GameMath.Clamp(ageMs / 220f, 0f, 1f);
                batch.LitSprite(JutsuFxSprite.Water, at, (0.4f + 0.7f * flashT) * s, SprayTint, 0.8f * (1f - flashT), 0f, 40);

                // Foam bursting out.
                if (burstT < 1f)
                {
                    double travel = (1 - (1 - burstT) * (1 - burstT)) * 1.1 * s;
                    for (int i = 0; i < Foams; i++)
                    {
                        tmp.Set(at.X + foamDir[i].X * travel, at.Y + foamDir[i].Y * travel, at.Z + foamDir[i].Z * travel);
                        batch.LitSprite(JutsuFxSprite.Foam, tmp, (0.25f + 0.45f * burstT) * s, FoamTint, 0.8f * burstFade, i * 1.1f + burstT, 20);
                    }
                }

                // Droplets arcing out and falling; they stop at the ground.
                float t = ageMs / 1000f;
                if (ageMs < 1300f)
                {
                    for (int i = 0; i < Drops; i++)
                    {
                        Vec3d v = dropVel[i];
                        double y = at.Y + v.Y * t - 0.5 * DropGravity * t * t;
                        if (groundAt != null && y < ground) continue;
                        tmp.Set(at.X + v.X * t, y, at.Z + v.Z * t);
                        batch.LitSprite(JutsuFxSprite.Water, tmp, dropSize[i], WaterTint, 0.9f * (1f - ageMs / 1300f), i, 25);
                    }
                }

                // Fine mist hanging in the air.
                if (ageMs < 1500f)
                {
                    float mistT = ageMs / 1500f;
                    tmp.Set(at.X, at.Y + 0.3 * mistT * s, at.Z);
                    batch.LitSprite(JutsuFxSprite.Smoke, tmp, (0.6f + 0.9f * mistT) * s, MistTint, 0.5f * (1f - mistT), mistT);
                }

                // A pool spreading on the ground, and a foam ring running out over it.
                if (groundAt != null)
                {
                    float poolGrow = GameMath.Clamp(ageMs / 350f, 0f, 1f);
                    poolGrow = 1f - (1f - poolGrow) * (1f - poolGrow);
                    float poolFade = GameMath.Clamp((LifeMs - ageMs) / PoolFadeMs, 0f, 1f);
                    batch.Flat(JutsuFxSprite.Pool, groundAt, (0.5f + 1.6f * poolGrow) * s, PoolTint, 0.95f * poolFade, poolRoll, 4);
                    float ringT = GameMath.Clamp(ageMs / 800f, 0f, 1f);
                    tmp.Set(groundAt.X, groundAt.Y + 0.01, groundAt.Z);
                    batch.Flat(JutsuFxSprite.Ring, tmp, (0.3f + 2.4f * ringT) * s, FoamTint, 0.7f * (1f - ringT), poolRoll, 10);
                }
                for (int i = 0; i < SidePools; i++)
                {
                    if (sidePoolAt[i] == null || ageMs < sidePoolDelay[i]) continue;
                    float grow = GameMath.Clamp((ageMs - sidePoolDelay[i]) / 300f, 0f, 1f);
                    float fade = GameMath.Clamp((LifeMs - ageMs) / PoolFadeMs, 0f, 1f);
                    batch.Flat(JutsuFxSprite.Pool, sidePoolAt[i], sidePoolSize[i] * (0.3f + 0.7f * grow), PoolTint, 0.95f * fade, poolRoll + i * 2.1f, 4);
                }
                return true;
            }
        }

        /// <summary>
        /// Suiton: Mizurappa (Crushing Water Wave): streams of water gush from the caster like a fire hose, thin at the
        /// mouth and fanning out to fill the cone, sagging as they go, then crash down in splashes and leave one
        /// spreading puddle along the ground.
        /// </summary>
        public sealed class Cone : FxEffect
        {
            const float LifeMs = 6000f;
            const float PoolFadeMs = 2200f;
            /// <summary>How long the caster keeps pouring water out.</summary>
            const float EmitMs = 450f;
            /// <summary>How long one bit of water takes to reach the far end of the cone.</summary>
            const float TravelMs = 480f;
            const int Streams = 9;
            /// <summary>Points sampled along each stream; consecutive points are joined into one ribbon.</summary>
            const int Samples = 8;
            const int Pools = 12;
            /// <summary>Gentle sag of the streams in flight (the jutsu pushes the water hard), blocks per second squared.</summary>
            const double StreamSag = 5;

            readonly Vec3d start;
            readonly Vec3d[] dirs = new Vec3d[Streams];
            readonly float[] delays = new float[Streams];
            readonly double length;
            readonly double tanHalf;
            readonly Vec3d[] poolAt = new Vec3d[Pools];
            readonly float[] poolSize = new float[Pools];
            readonly Vec3d[] points = new Vec3d[Samples];
            readonly float[] widths = new float[Samples];
            readonly Vec3d tmp = new();
            readonly Vec4f streamTint, sprayTint, foamTint, poolTint;

            /// <param name="palette">Optional tints (stream, spray, foam, pool) for other liquids, such as Doton's mud; water by default.</param>
            public Cone(IWorldAccessor world, Vec3d start, Vec3d farCentre, float halfAngleDeg, Vec4f[] palette = null)
            {
                streamTint = palette?[0] ?? WaterTint;
                sprayTint = palette?[1] ?? SprayTint;
                foamTint = palette?[2] ?? FoamTint;
                poolTint = palette?[3] ?? PoolTint;
                this.start = start.Clone();
                Vec3d axis = farCentre - start;
                length = axis.Length();
                tanHalf = Math.Tan(halfAngleDeg * GameMath.DEG2RAD);
                Vec3d dir = length > 1e-4 ? axis / length : new Vec3d(1, 0, 0);
                // The first stream runs down the middle; the rest spread through the cone.
                for (int i = 0; i < Streams; i++)
                {
                    dirs[i] = i == 0 ? dir.Clone() : LightningFx.RandomInCone(dir, halfAngleDeg * 0.8f);
                    delays[i] = i == 0 ? 0f : (float)(rand.NextDouble() * 120);
                }
                for (int i = 0; i < Samples; i++) points[i] = new Vec3d();
                // Overlapping pools close to the middle line, so they join into one long puddle.
                for (int i = 0; i < Pools; i++)
                {
                    double along = length * (0.15 + 0.85 * i / (Pools - 1.0));
                    Vec3d p = start + LightningFx.RandomInCone(dir, halfAngleDeg * 0.45f) * along;
                    double g = GroundBelow(world, p, 4);
                    if (double.IsNaN(g)) continue;
                    poolAt[i] = new Vec3d(p.X, g + 0.03 + i * 0.002, p.Z);
                    poolSize[i] = (float)Math.Min(3.6, 1.2 + along * tanHalf * 0.9);
                }
            }

            /// <summary>Where water that left the caster <paramref name="ageMs"/> ago is now on stream <paramref name="i"/>.</summary>
            void PointAt(int i, float ageMs, Vec3d into)
            {
                double dist = ageMs / TravelMs * length;
                double secs = ageMs / 1000.0;
                into.Set(start.X + dirs[i].X * dist, start.Y + dirs[i].Y * dist - 0.5 * StreamSag * secs * secs, start.Z + dirs[i].Z * dist);
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;
                float spit = 1f - GameMath.Clamp(ageMs / (EmitMs + 100f), 0f, 1f);
                batch.LitSprite(JutsuFxSprite.Water, start, 0.35f, sprayTint, 0.7f * spit, ageMs * 0.01f, 30);

                for (int i = 0; i < Streams; i++)
                {
                    float local = ageMs - delays[i];
                    if (local < 0 || local > EmitMs + TravelMs) continue;
                    // The stream holds water that left the mouth between `oldest` and `newest` ms ago: the tip is
                    // the oldest water, the end at the mouth the newest (until the caster stops pouring).
                    float oldest = Math.Min(local, TravelMs);
                    float newest = Math.Max(0f, local - EmitMs);
                    if (oldest - newest < 10f) continue;
                    for (int k = 0; k < Samples; k++)
                    {
                        float age = newest + (oldest - newest) * k / (Samples - 1f);
                        PointAt(i, age, points[k]);
                        float out01 = age / TravelMs;
                        // Thin at the mouth, fanning out wide; the middle stream is the thickest.
                        widths[k] = (float)((i == 0 ? 0.2 : 0.12) + out01 * (0.25 + length * tanHalf * (i == 0 ? 0.35 : 0.2)));
                    }
                    float alpha = local < EmitMs ? 0.85f : 0.85f * (1f - (local - EmitMs) / TravelMs * 0.6f);
                    for (int k = 1; k < Samples; k++)
                    {
                        // Run each ribbon piece a little past its neighbours so the soft ends overlap with no gaps.
                        Vec3d a = points[k - 1], b = points[k];
                        tmp.Set(b.X + (b.X - a.X) * 0.35, b.Y + (b.Y - a.Y) * 0.35, b.Z + (b.Z - a.Z) * 0.35);
                        float w = (widths[k - 1] + widths[k]) * 0.5f;
                        batch.LitStreak(JutsuFxSprite.WaterSheet, tmp, a, w, streamTint, alpha, 20);
                        // A bright core down the middle reads as a solid round jet from any side.
                        batch.LitStreak(JutsuFxSprite.WaterSheet, tmp, a, w * 0.45f, sprayTint, alpha * 0.6f, 25);
                        // Droplets peeling off the outside of the stream.
                        if (((i + k) & 1) == 0)
                        {
                            double flick = Math.Sin(i * 3.1 + k * 1.7 + ageMs * 0.02) * w * 0.7;
                            double lift = Math.Cos(i * 2.3 + k * 2.9 + ageMs * 0.017) * w * 0.5;
                            tmp.Set(b.X + flick, b.Y + lift, b.Z - flick);
                            batch.LitSprite(JutsuFxSprite.Water, tmp, 0.07f + w * 0.12f, sprayTint, alpha, k, 25);
                        }
                    }
                    // The front of the stream hits the far end: spray and a splash.
                    if (local >= TravelMs * 0.85f)
                    {
                        Vec3d tip = points[Samples - 1];
                        float splashT = GameMath.Clamp((local - TravelMs * 0.85f) / 300f, 0f, 1f);
                        batch.LitSprite(JutsuFxSprite.Foam, tip, widths[Samples - 1] * 0.8f, foamTint, 0.6f * (1f - splashT), i * 1.3f, 20);
                        if ((i & 1) == 0)
                        {
                            tmp.Set(tip.X, tip.Y - 0.2, tip.Z);
                            batch.LitUpright(JutsuFxSprite.Splash, tmp, widths[Samples - 1] * 1.1f, sprayTint, 0.8f * (1f - splashT), 15);
                        }
                    }
                }

                for (int i = 0; i < Pools; i++)
                {
                    if (poolAt[i] == null) continue;
                    float local = ageMs - TravelMs * (0.3f + 0.7f * i / (Pools - 1f));
                    if (local < 0) continue;
                    float grow = GameMath.Clamp(local / 450f, 0f, 1f);
                    grow = 1f - (1f - grow) * (1f - grow);
                    float fade = GameMath.Clamp((LifeMs - ageMs) / PoolFadeMs, 0f, 1f);
                    batch.Flat(JutsuFxSprite.Pool, poolAt[i], poolSize[i] * (0.3f + 0.7f * grow), poolTint, 0.95f * fade, i * 1.9f, 4);
                }
                return true;
            }
        }
    }
}
