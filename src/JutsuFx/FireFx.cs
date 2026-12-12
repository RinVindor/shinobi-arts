using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Fire looks for <see cref="JutsuFxSystem"/>: a glowing core with a trail of flickering flames behind fire bolts,
    /// a flash, ring, flame burst and smoke at impacts, and rolling flames for the Katon cone.
    /// </summary>
    public static class FireFx
    {
        /// <summary>Flame flipbook speed.</summary>
        const float FrameMs = 70f;

        public static readonly Vec4f Core = new(1f, 0.95f, 0.75f, 1f);
        public static readonly Vec4f Outer = new(1f, 0.45f, 0.1f, 1f);
        public static readonly Vec4f FlameTint = new(1f, 1f, 1f, 1f);
        public static readonly Vec4f SmokeTint = new(1f, 1f, 1f, 0.75f);
        public static readonly Vec4f ShurikenTint = new(1f, 0.5f, 0.3f, 1f);

        /// <summary>Size of each Hōsenka fireball compared with a plain fire bolt.</summary>
        public const float SmallScale = 0.6f;

        static readonly Random rand = new();

        /// <summary>Client: a few glowing embers flying from an impact (the sprites carry the rest of the look).</summary>
        public static void ImpactEmbers(IWorldAccessor world, Vec3d at)
        {
            world.SpawnParticles(new SimpleParticleProperties(10, 14, ColorUtil.ToRgba(255, 255, 170, 40),
                at.AddCopy(-0.2, -0.2, -0.2), at.AddCopy(0.2, 0.2, 0.2), new Vec3f(-2.5f, 0.5f, -2.5f), new Vec3f(2.5f, 3.5f, 2.5f),
                0.9f, 0.35f, 0.08f, 0.16f, EnumParticleModel.Cube)
            {
                VertexFlags = 255,
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -0.1f)
            });
        }

        /// <summary>Client: embers shed by a fire bolt in flight, once per game tick.</summary>
        public static void FlightEmbers(IWorldAccessor world, Vec3d at)
        {
            world.SpawnParticles(new SimpleParticleProperties(0, 2, ColorUtil.ToRgba(255, 255, 170, 40),
                at.AddCopy(-0.2, -0.2, -0.2), at.AddCopy(0.2, 0.2, 0.2), new Vec3f(-0.6f, -0.2f, -0.6f), new Vec3f(0.6f, 0.8f, 0.6f),
                0.8f, 0.3f, 0.08f, 0.14f, EnumParticleModel.Cube)
            { VertexFlags = 255 });
        }

        static JutsuFxSprite Frame(float ageMs, int offset) => JutsuFxSprites.Flame((int)(ageMs / FrameMs) + offset);

        /// <summary>A fire bolt in flight.</summary>
        public sealed class BoltTrail : FxEffect
        {
            const float KeepMs = 320f;
            const double TrailBlocks = 2.4;
            const double FlameSpacing = 0.22;

            readonly Func<Vec3d> head;
            readonly FxTrail trail = new();
            readonly int offset = rand.Next(4);
            readonly Vec3d sample = new();
            readonly float scale;

            /// <param name="head">Current position, or null once the bolt is gone.</param>
            /// <param name="scale">1 for a plain fire bolt, <see cref="SmallScale"/> for each Hōsenka fireball.</param>
            public BoltTrail(Func<Vec3d> head, float scale = 1f)
            {
                this.head = head;
                this.scale = scale;
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = head();
                if (pos == null) return false;
                trail.Push(pos, ageMs, KeepMs);

                FlameTrail(batch, trail, sample, ageMs, offset, TrailBlocks * scale, FlameSpacing * scale, 0.55f * scale);

                float pulse = 1f + 0.08f * MathF.Sin(ageMs / 40f);
                batch.Sprite(JutsuFxSprite.Orb, pos, 0.8f * pulse * scale, Outer, 0.7f);
                batch.Upright(Frame(ageMs, offset), pos, 0.6f * scale, FlameTint, 1f);
                batch.Sprite(JutsuFxSprite.Orb, pos, 0.32f * scale, Core, 1f, 0f, 255);
                return true;
            }
        }

        /// <summary>Flames along a trail, shrinking, rising and fading towards its tail.</summary>
        static void FlameTrail(FxBatch batch, FxTrail trail, Vec3d sample, float ageMs, int offset, double maxBlocks, double spacing, float headSize)
        {
            double len = Math.Min(maxBlocks, trail.Length);
            int i = 0;
            for (double dist = len; dist > spacing * 0.5; dist -= spacing, i++)
            {
                if (!trail.PointBack(dist, sample)) continue;
                float k = (float)(dist / maxBlocks);                       // 0 at the head, 1 at the tail
                sample.Y += k * 0.35 * headSize / 0.55;                    // flames rise as they fall behind
                batch.Upright(Frame(ageMs, offset + i), sample, headSize * (1f - k * 0.55f), FlameTint, 1f - k);
                if ((i & 1) == 0) batch.Sprite(JutsuFxSprite.Orb, sample, headSize * 1.1f * (1f - k * 0.4f), Outer, 0.3f * (1f - k));
            }
        }

        /// <summary>Katon: Kaen Shuriken (Blazing Shuriken): a spinning shuriken glowing red, trailing small flames.</summary>
        public sealed class ShurikenTrail : FxEffect
        {
            const float KeepMs = 220f;

            readonly Func<Vec3d> head;
            readonly FxTrail trail = new();
            readonly int offset = rand.Next(4);
            readonly Vec3d sample = new();
            float yaw;

            public ShurikenTrail(Func<Vec3d> head) { this.head = head; }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = head();
                if (pos == null) return false;
                trail.Push(pos, ageMs, KeepMs);
                Vec3d dir = trail.Direction();
                if (dir != null) yaw = (float)Math.Atan2(dir.X, dir.Z);

                batch.Model(FxModel.Shuriken, pos, yaw, 0.2f, ageMs * 0.035f, 0.9f, ShurikenTint, 170);
                batch.Sprite(JutsuFxSprite.Orb, pos, 0.7f, Outer, 0.45f);
                FlameTrail(batch, trail, sample, ageMs, offset, 1.4, 0.2, 0.32f);
                return true;
            }
        }

        /// <summary>Katon: Hisen (Ray of Fire): a long, thin streak of fire.</summary>
        public sealed class RayTrail : FxEffect
        {
            const float KeepMs = 300f;
            const double TrailBlocks = 4.5;

            readonly Func<Vec3d> head;
            readonly FxTrail trail = new();
            readonly int offset = rand.Next(4);
            readonly Vec3d tail = new();
            readonly Vec3d sample = new();

            public RayTrail(Func<Vec3d> head) { this.head = head; }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = head();
                if (pos == null) return false;
                trail.Push(pos, ageMs, KeepMs);
                double len = Math.Min(TrailBlocks, trail.Length);
                if (len > 0.15 && trail.PointBack(len, tail))
                {
                    batch.Streak(JutsuFxSprite.SoftStreak, pos, tail, 0.55f, Outer, 0.75f);
                    batch.Streak(JutsuFxSprite.HardStreak, pos, tail, 0.22f, Core, 1f, 255);
                }
                FlameTrail(batch, trail, sample, ageMs, offset, TrailBlocks, 0.6, 0.3f);
                batch.Sprite(JutsuFxSprite.Orb, pos, 0.4f, Outer, 0.8f);
                batch.Sprite(JutsuFxSprite.Orb, pos, 0.2f, Core, 1f, 0f, 255);
                return true;
            }
        }

        /// <summary>Katon: Hisen (Ray of Fire): an instant beam of flame that flares and burns out.</summary>
        public sealed class Beam : FxEffect
        {
            const float LifeMs = 450f;
            const float GrowMs = 60f;
            const double FlameSpacing = 0.6;

            readonly Vec3d from, to;
            readonly double length;
            readonly int offset = rand.Next(4);
            readonly Vec3d tmp = new();

            public Beam(Vec3d from, Vec3d to)
            {
                this.from = from;
                this.to = to;
                length = from.DistanceTo(to);
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;
                float grow = GameMath.Clamp(ageMs / GrowMs, 0f, 1f);
                float fade = ageMs < LifeMs * 0.45f ? 1f : 1f - (ageMs - LifeMs * 0.45f) / (LifeMs * 0.55f);
                batch.Streak(JutsuFxSprite.SoftStreak, from, to, 0.75f * grow, Outer, 0.8f * fade);
                batch.Streak(JutsuFxSprite.HardStreak, from, to, 0.28f * grow, Core, fade, 255);
                int i = 0;
                for (double d = FlameSpacing * 0.5; d < length; d += FlameSpacing, i++)
                {
                    double t = d / length;
                    double rise = ageMs / 1000.0 * 0.8;
                    tmp.Set(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t + rise, from.Z + (to.Z - from.Z) * t);
                    batch.Upright(Frame(ageMs, offset + i), tmp, 0.32f * grow, FlameTint, fade);
                }
                batch.Sprite(JutsuFxSprite.Orb, from, 0.45f, Outer, fade);
                batch.Sprite(JutsuFxSprite.Orb, from, 0.22f, Core, fade, 0f, 255);
                return true;
            }
        }

        /// <summary>Impact: a flash, a ring of heat, flames bursting out and a little smoke.</summary>
        public sealed class Impact : FxEffect
        {
            const float LifeMs = 900f;
            const int Flames = 9;
            const int Puffs = 4;

            readonly Vec3d at;
            readonly Vec3d[] flameDirs = new Vec3d[Flames];
            readonly Vec3d[] puffDirs = new Vec3d[Puffs];
            readonly Vec3d tmp = new();
            readonly float scale;

            /// <param name="scale">1 for a bolt; bigger for bigger blasts.</param>
            public Impact(Vec3d at, float scale = 1f)
            {
                this.at = at;
                this.scale = scale;
                for (int i = 0; i < Flames; i++)
                    flameDirs[i] = new Vec3d(rand.NextDouble() * 2 - 1, rand.NextDouble() * 0.9 + 0.1, rand.NextDouble() * 2 - 1).Normalize();
                for (int i = 0; i < Puffs; i++)
                    puffDirs[i] = new Vec3d((rand.NextDouble() * 2 - 1) * 0.4, 1, (rand.NextDouble() * 2 - 1) * 0.4);
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;
                float s = scale;

                float flashT = GameMath.Clamp(ageMs / 260f, 0f, 1f);
                batch.Sprite(JutsuFxSprite.Orb, at, (0.6f + 1.8f * flashT) * s, Outer, 0.7f * (1f - flashT));
                batch.Sprite(JutsuFxSprite.Orb, at, (0.4f + 0.6f * flashT) * s, Core, 1f - flashT);

                float ringT = GameMath.Clamp(ageMs / 450f, 0f, 1f);
                float ringGrow = 1f - (1f - ringT) * (1f - ringT);
                batch.Sprite(JutsuFxSprite.Ring, at, (0.3f + 2.3f * ringGrow) * s, Outer, 0.9f * (1f - ringT));

                float flameT = GameMath.Clamp(ageMs / 560f, 0f, 1f);
                double travel = (1 - (1 - flameT) * (1 - flameT)) * 1.6 * s;
                for (int i = 0; i < Flames; i++)
                {
                    tmp.Set(at.X + flameDirs[i].X * travel, at.Y + flameDirs[i].Y * travel, at.Z + flameDirs[i].Z * travel);
                    batch.Upright(Frame(ageMs, i), tmp, (0.45f + 0.4f * flameT) * s, FlameTint, 1f - flameT);
                }

                if (ageMs > 100)
                {
                    float smokeT = GameMath.Clamp((ageMs - 100) / (LifeMs - 100), 0f, 1f);
                    for (int i = 0; i < Puffs; i++)
                    {
                        double rise = (0.2 + smokeT * 1.4) * s;
                        tmp.Set(at.X + puffDirs[i].X * rise, at.Y + puffDirs[i].Y * rise, at.Z + puffDirs[i].Z * rise);
                        batch.Sprite(JutsuFxSprite.Smoke, tmp, (0.5f + 0.9f * smokeT) * s, SmokeTint, 0.7f * (1f - smokeT), i * 1.7f + smokeT);
                    }
                }
                return true;
            }
        }

        /// <summary>Katon: Gokakyu (Grand Fireball): flames rolling out to fill the cone.</summary>
        public sealed class Cone : FxEffect
        {
            const float LifeMs = 750f;
            const float TravelMs = 480f;
            const int Flames = 28;

            readonly Vec3d start;
            readonly Vec3d[] dirs = new Vec3d[Flames];
            readonly float[] delays = new float[Flames];
            readonly double length;
            readonly double tanHalf;
            readonly Vec3d tmp = new();

            public Cone(Vec3d start, Vec3d farCentre, float halfAngleDeg)
            {
                this.start = start;
                Vec3d axis = farCentre - start;
                length = axis.Length();
                tanHalf = Math.Tan(halfAngleDeg * GameMath.DEG2RAD);
                Vec3d dir = length > 1e-4 ? axis / length : new Vec3d(1, 0, 0);
                for (int i = 0; i < Flames; i++)
                {
                    dirs[i] = LightningFx.RandomInCone(dir, halfAngleDeg);
                    delays[i] = (float)(rand.NextDouble() * 160);
                }
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;
                float flash = 1f - GameMath.Clamp(ageMs / 220f, 0f, 1f);
                batch.Sprite(JutsuFxSprite.Orb, start, 1.0f, Outer, flash);
                batch.Sprite(JutsuFxSprite.Orb, start, 0.5f, Core, flash);

                for (int i = 0; i < Flames; i++)
                {
                    float local = ageMs - delays[i];
                    if (local < 0) continue;
                    float t = GameMath.Clamp(local / TravelMs, 0f, 1f);
                    double dist = (1 - (1 - t) * (1 - t)) * length;
                    double radius = dist * tanHalf;
                    tmp.Set(start.X + dirs[i].X * dist, start.Y + dirs[i].Y * dist + t * 0.3, start.Z + dirs[i].Z * dist);
                    float size = (float)Math.Min(2.6, 0.35 + radius * 0.55);
                    float alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
                    float fade = GameMath.Clamp((LifeMs - ageMs) / 200f, 0f, 1f);
                    batch.Upright(Frame(ageMs, i), tmp, size, FlameTint, alpha * fade);
                    if ((i & 1) == 0) batch.Sprite(JutsuFxSprite.Orb, tmp, size * 1.2f, Outer, 0.3f * alpha * fade);
                    if ((i & 3) == 0 && t > 0.5f) batch.Sprite(JutsuFxSprite.Smoke, tmp.AddCopy(0, size * 0.6, 0), size * 1.1f, SmokeTint, 0.45f * (t - 0.5f) * 2f * fade, i);
                }
                return true;
            }
        }
    }
}
