using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Lightning looks for <see cref="JutsuFxSystem"/>: a blue-white jagged bolt behind lightning bolts whose kinks
    /// change every 50 ms, a crackling arc for chain hits, a flash at impacts and forked bolts for the Raiton cone.
    /// </summary>
    public static class LightningFx
    {
        /// <summary>How often the jagged shape is re-rolled.</summary>
        public const float RejagMs = 50f;

        public static readonly Vec4f Core = new(0.92f, 0.96f, 1f, 1f);
        public static readonly Vec4f Glow = new(0.35f, 0.6f, 1f, 1f);
        public static readonly Vec4f Halo = new(0.25f, 0.4f, 1f, 0.6f);
        /// <summary>Raishuriken crackles yellow.</summary>
        public static readonly Vec4f YellowCore = new(1f, 1f, 0.8f, 1f);
        public static readonly Vec4f YellowGlow = new(1f, 0.82f, 0.15f, 1f);
        public static readonly Vec4f ShurikenTint = new(1f, 0.92f, 0.45f, 1f);

        static readonly Random rand = new();

        /// <summary>
        /// Adds a jagged bolt from <paramref name="from"/> to <paramref name="to"/>. The same <paramref name="seed"/>
        /// gives the same shape, so callers change it every <see cref="RejagMs"/> to make the bolt flicker.
        /// </summary>
        public static void Jagged(FxBatch batch, Vec3d from, Vec3d to, int seed, float amplitude, float coreWidth, float alpha, bool forks)
            => Jagged(batch, from, to, seed, amplitude, coreWidth, alpha, forks, Core, Glow);

        /// <summary>A jagged bolt in the given core and glow colours.</summary>
        public static void Jagged(FxBatch batch, Vec3d from, Vec3d to, int seed, float amplitude, float coreWidth, float alpha, bool forks, Vec4f core, Vec4f glow)
        {
            Vec3d d = to - from;
            double len = d.Length();
            if (len < 0.05) return;
            Vec3d dir = d / len;
            Perpendiculars(dir, out Vec3d side, out Vec3d up);

            var shape = new Random(seed);
            int segments = Math.Clamp((int)(len * 3.5), 3, 24);
            float amp = Math.Min(amplitude, (float)len * 0.25f);
            Vec3d prev = from;
            for (int i = 1; i <= segments; i++)
            {
                double t = i / (double)segments;
                Vec3d next;
                if (i == segments) next = to;
                else
                {
                    double ox = (shape.NextDouble() * 2 - 1) * amp, oy = (shape.NextDouble() * 2 - 1) * amp;
                    next = from + d * t + side * ox + up * oy;
                }
                Segment(batch, prev, next, coreWidth, alpha, core, glow);
                if (forks && i < segments && shape.NextDouble() < 0.22)
                {
                    double forkLen = len * (0.12 + shape.NextDouble() * 0.15);
                    Vec3d forkDir = (dir + side * (shape.NextDouble() * 2 - 1) * 1.2 + up * (shape.NextDouble() * 2 - 1) * 1.2).Normalize();
                    Vec3d mid = next + forkDir * (forkLen * 0.5) + side * ((shape.NextDouble() - 0.5) * amp);
                    Vec3d end = next + forkDir * forkLen;
                    Segment(batch, next, mid, coreWidth * 0.6f, alpha * 0.8f, core, glow);
                    Segment(batch, mid, end, coreWidth * 0.5f, alpha * 0.6f, core, glow);
                }
                prev = next;
            }
        }

        static void Segment(FxBatch batch, Vec3d a, Vec3d b, float coreWidth, float alpha, Vec4f core, Vec4f glow)
        {
            batch.Streak(JutsuFxSprite.SoftStreak, a, b, coreWidth * 5f, glow, alpha * 0.5f);
            batch.Streak(JutsuFxSprite.HardStreak, a, b, coreWidth * 2f, core, alpha, 255);
        }

        /// <summary>Two unit vectors at right angles to <paramref name="dir"/> and to each other.</summary>
        public static void Perpendiculars(Vec3d dir, out Vec3d side, out Vec3d up)
        {
            Vec3d refAxis = Math.Abs(dir.Y) < 0.9 ? new Vec3d(0, 1, 0) : new Vec3d(1, 0, 0);
            side = dir.Cross(refAxis).Normalize();
            up = side.Cross(dir).Normalize();
        }

        /// <summary>Client: sparks thrown out by an impact.</summary>
        public static void ImpactSparks(IWorldAccessor world, Vec3d at)
        {
            world.SpawnParticles(new SimpleParticleProperties(10, 14, ColorUtil.ToRgba(255, 210, 225, 255),
                at.AddCopy(-0.15, -0.15, -0.15), at.AddCopy(0.15, 0.15, 0.15), new Vec3f(-4f, -1f, -4f), new Vec3f(4f, 4f, 4f),
                0.35f, 0.6f, 0.05f, 0.1f, EnumParticleModel.Cube)
            { VertexFlags = 255 });
        }

        /// <summary>Client: a couple of sparks shed by a lightning bolt in flight, once per game tick.</summary>
        public static void FlightSparks(IWorldAccessor world, Vec3d at)
        {
            world.SpawnParticles(new SimpleParticleProperties(1, 3, ColorUtil.ToRgba(255, 170, 190, 255),
                at.AddCopy(-0.25, -0.25, -0.25), at.AddCopy(0.25, 0.25, 0.25), new Vec3f(-1.5f, -1.5f, -1.5f), new Vec3f(1.5f, 1.5f, 1.5f),
                0.12f, 0f, 0.05f, 0.1f, EnumParticleModel.Cube)
            { VertexFlags = 255 });
        }

        static int Seed(int salt, float ageMs) => salt * 7919 + (int)(ageMs / RejagMs);

        /// <summary>A lightning bolt in flight: flare core, jagged trail, glow.</summary>
        public sealed class BoltTrail : FxEffect
        {
            const float KeepMs = 220f;
            const double TrailBlocks = 2.6;

            readonly Func<Vec3d> head;
            readonly FxTrail trail = new();
            readonly int salt = rand.Next();
            readonly Vec3d tail = new();

            /// <param name="head">Current position, or null once the bolt is gone.</param>
            public BoltTrail(Func<Vec3d> head) { this.head = head; }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = head();
                if (pos == null) return false;
                trail.Push(pos, ageMs, KeepMs);

                int seed = Seed(salt, ageMs);
                float roll = (seed % 628) / 100f;
                batch.Sprite(JutsuFxSprite.Orb, pos, 0.85f, Halo, 0.9f);
                batch.Sprite(JutsuFxSprite.Flare, pos, 0.6f, Core, 1f, roll);
                batch.Sprite(JutsuFxSprite.Orb, pos, 0.28f, Core, 1f);

                double len = Math.Min(TrailBlocks, trail.Length);
                if (len > 0.15 && trail.PointBack(len, tail))
                    Jagged(batch, pos, tail, seed, 0.22f, 0.05f, 1f, true);
                return true;
            }
        }

        /// <summary>Raiton: Raishuriken: a spinning shuriken crackling with yellow lightning.</summary>
        public sealed class ShurikenTrail : FxEffect
        {
            const float KeepMs = 160f;
            const int Arcs = 3;

            readonly Func<Vec3d> head;
            readonly FxTrail trail = new();
            readonly int salt = rand.Next();
            readonly Vec3d tail = new();
            float yaw;

            public ShurikenTrail(Func<Vec3d> head) { this.head = head; }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = head();
                if (pos == null) return false;
                trail.Push(pos, ageMs, KeepMs);
                Vec3d dir = trail.Direction();
                if (dir != null) yaw = (float)Math.Atan2(dir.X, dir.Z);

                batch.Model(FxModel.Shuriken, pos, yaw, 0.2f, ageMs * 0.035f, 0.9f, ShurikenTint, 200);
                batch.Sprite(JutsuFxSprite.Orb, pos, 0.75f, YellowGlow, 0.45f);

                int seed = Seed(salt, ageMs);
                var shape = new Random(seed);
                for (int i = 0; i < Arcs; i++)
                {
                    var a = new Vec3d(shape.NextDouble() - 0.5, (shape.NextDouble() - 0.5) * 0.4, shape.NextDouble() - 0.5).Normalize() * (0.25 + shape.NextDouble() * 0.25);
                    var b = new Vec3d(shape.NextDouble() - 0.5, (shape.NextDouble() - 0.5) * 0.6, shape.NextDouble() - 0.5).Normalize() * (0.45 + shape.NextDouble() * 0.35);
                    Jagged(batch, pos + a, pos + b, seed + i, 0.12f, 0.025f, 1f, false, YellowCore, YellowGlow);
                }

                double len = Math.Min(1.4, trail.Length);
                if (len > 0.15 && trail.PointBack(len, tail))
                    batch.Streak(JutsuFxSprite.SoftStreak, pos, tail, 0.45f, YellowGlow, 0.5f);
                return true;
            }
        }

        /// <summary>Raiton: Raikōsen (Ray of Lightning): a long, nearly straight beam with a bright head.</summary>
        public sealed class RayTrail : FxEffect
        {
            const float KeepMs = 260f;
            const double TrailBlocks = 5.0;

            readonly Func<Vec3d> head;
            readonly FxTrail trail = new();
            readonly int salt = rand.Next();
            readonly Vec3d tail = new();

            public RayTrail(Func<Vec3d> head) { this.head = head; }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = head();
                if (pos == null) return false;
                trail.Push(pos, ageMs, KeepMs);
                int seed = Seed(salt, ageMs);
                batch.Sprite(JutsuFxSprite.Orb, pos, 0.5f, Glow, 0.8f);
                batch.Sprite(JutsuFxSprite.Flare, pos, 0.45f, Core, 1f, (seed % 628) / 100f, 255);
                double len = Math.Min(TrailBlocks, trail.Length);
                if (len > 0.15 && trail.PointBack(len, tail))
                {
                    batch.Streak(JutsuFxSprite.SoftStreak, pos, tail, 0.6f, Glow, 0.45f);
                    Jagged(batch, pos, tail, seed, 0.07f, 0.04f, 1f, false);
                }
                return true;
            }
        }

        /// <summary>Raiton: Raikōsen (Ray of Lightning): an instant jagged beam that crackles, then fades.</summary>
        public sealed class Beam : FxEffect
        {
            const float LifeMs = 420f;
            const float FadeMs = 170f;

            readonly Vec3d from, to;
            readonly int salt = rand.Next();
            readonly float amp;

            public Beam(Vec3d from, Vec3d to)
            {
                this.from = from;
                this.to = to;
                amp = GameMath.Clamp((float)from.DistanceTo(to) * 0.03f, 0.08f, 0.3f);
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;
                float alpha = ageMs < LifeMs - FadeMs ? 1f : (LifeMs - ageMs) / FadeMs;
                int seed = Seed(salt, ageMs);
                batch.Streak(JutsuFxSprite.SoftStreak, from, to, 0.7f, Glow, 0.4f * alpha);
                Jagged(batch, from, to, seed, amp, 0.06f, alpha, true);
                batch.Sprite(JutsuFxSprite.Orb, from, 0.5f, Glow, 0.8f * alpha);
                batch.Sprite(JutsuFxSprite.Flare, from, 0.5f, Core, alpha, (seed % 628) / 100f, 255);
                return true;
            }
        }

        /// <summary>Impact: a flash, a fast ring and short bolts darting out.</summary>
        public sealed class Impact : FxEffect
        {
            const float LifeMs = 360f;
            const int Darts = 5;

            readonly Vec3d at;
            readonly Vec3d[] ends = new Vec3d[Darts];
            readonly int salt = rand.Next();
            readonly float roll = (float)(rand.NextDouble() * GameMath.TWOPI);

            public Impact(Vec3d at)
            {
                this.at = at;
                for (int i = 0; i < Darts; i++)
                {
                    var dir = new Vec3d(rand.NextDouble() * 2 - 1, rand.NextDouble() * 1.4 - 0.4, rand.NextDouble() * 2 - 1).Normalize();
                    ends[i] = at + dir * (1.0 + rand.NextDouble() * 0.9);
                }
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;
                float t = ageMs / LifeMs;
                float flash = 1f - GameMath.Clamp(ageMs / 160f, 0f, 1f);
                batch.Sprite(JutsuFxSprite.Orb, at, 2.0f, Glow, 0.6f * flash);
                batch.Sprite(JutsuFxSprite.Flare, at, 1.6f + t, Core, flash, roll, 255);
                float ringT = GameMath.Clamp(ageMs / 220f, 0f, 1f);
                batch.Sprite(JutsuFxSprite.Ring, at, 0.4f + 1.8f * ringT, Glow, 1f - ringT);

                int seed = Seed(salt, ageMs);
                float alpha = 1f - t * t;
                for (int i = 0; i < Darts; i++)
                    Jagged(batch, at, ends[i], seed + i, 0.18f, 0.035f, alpha, false);
                return true;
            }
        }

        /// <summary>Chain lightning: a crackling arc between two targets.</summary>
        public sealed class Arc : FxEffect
        {
            const float LifeMs = 380f;
            const float FadeMs = 160f;

            readonly Vec3d from, to;
            readonly int salt = rand.Next();

            public Arc(Vec3d from, Vec3d to)
            {
                this.from = from;
                this.to = to;
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;
                float alpha = ageMs < LifeMs - FadeMs ? 1f : (LifeMs - ageMs) / FadeMs;
                int seed = Seed(salt, ageMs);
                float amp = GameMath.Clamp((float)from.DistanceTo(to) * 0.08f, 0.15f, 0.6f);
                Jagged(batch, from, to, seed, amp, 0.05f, alpha, true);
                batch.Sprite(JutsuFxSprite.Orb, from, 0.6f, Glow, alpha * 0.8f);
                batch.Sprite(JutsuFxSprite.Orb, to, 0.7f, Glow, alpha * 0.9f);
                batch.Sprite(JutsuFxSprite.Flare, to, 0.7f, Core, alpha, (seed % 628) / 100f);
                return true;
            }
        }

        /// <summary>Raiton: Denha (Static Burst): forked bolts fanning out across the cone.</summary>
        public sealed class Cone : FxEffect
        {
            const float LifeMs = 420f;
            const float FadeMs = 170f;
            const int Bolts = 6;

            readonly Vec3d start;
            readonly Vec3d[] ends = new Vec3d[Bolts];
            readonly float[] delays = new float[Bolts];
            readonly int salt = rand.Next();

            public Cone(Vec3d start, Vec3d farCentre, float halfAngleDeg)
            {
                this.start = start;
                Vec3d axis = farCentre - start;
                double length = axis.Length();
                Vec3d dir = length > 1e-4 ? axis / length : new Vec3d(1, 0, 0);
                for (int i = 0; i < Bolts; i++)
                {
                    double reach = length * (0.6 + rand.NextDouble() * 0.4);
                    ends[i] = start + RandomInCone(dir, halfAngleDeg) * reach;
                    delays[i] = (float)(rand.NextDouble() * 90);
                }
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;
                float flash = 1f - GameMath.Clamp(ageMs / 180f, 0f, 1f);
                batch.Sprite(JutsuFxSprite.Orb, start, 0.9f, Glow, flash);
                batch.Sprite(JutsuFxSprite.Flare, start, 0.9f, Core, flash, ageMs / 60f);
                int seed = Seed(salt, ageMs);
                for (int i = 0; i < Bolts; i++)
                {
                    float local = ageMs - delays[i];
                    if (local < 0) continue;
                    float alpha = local < LifeMs - FadeMs - delays[i] ? 1f : GameMath.Clamp((LifeMs - ageMs) / FadeMs, 0f, 1f);
                    float amp = GameMath.Clamp((float)start.DistanceTo(ends[i]) * 0.1f, 0.15f, 0.7f);
                    Jagged(batch, start, ends[i], seed + i * 31, amp, 0.045f, alpha, true);
                    batch.Sprite(JutsuFxSprite.Orb, ends[i], 0.5f, Glow, alpha * 0.7f);
                }
                return true;
            }
        }

        /// <summary>A random unit direction within <paramref name="halfAngleDeg"/> of <paramref name="dir"/>.</summary>
        public static Vec3d RandomInCone(Vec3d dir, float halfAngleDeg)
        {
            Perpendiculars(dir, out Vec3d side, out Vec3d up);
            double spread = Math.Tan(halfAngleDeg * GameMath.DEG2RAD) * Math.Sqrt(rand.NextDouble());
            double turn = rand.NextDouble() * GameMath.TWOPI;
            return (dir + side * (Math.Cos(turn) * spread) + up * (Math.Sin(turn) * spread)).Normalize();
        }
    }
}
