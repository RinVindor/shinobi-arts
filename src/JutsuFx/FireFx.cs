using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Fire looks for <see cref="JutsuFxSystem"/>, in the style of the anime: saturated orange and yellow cel flames
    /// with swirl curls. Fire bolts fly as a rolling ball of flame shedding curling scraps; impacts burst into a
    /// bright fireball that turns into thick dark smoke, throws flaming scraps and leaves a scorched patch with small
    /// flames burning on the ground; Gōkakyū rolls out as a wall of fireballs that leaves scorch marks and flames
    /// along the ground under it.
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

        static readonly Vec4f White = new(1f, 1f, 1f, 1f);
        /// <summary>Tint for the scorched ground: near black, a little brown.</summary>
        static readonly Vec4f ScorchTint = new(0.12f, 0.09f, 0.07f, 1f);
        const float Gravity = 9f;

        static float Rand(float min, float max) => min + (float)rand.NextDouble() * (max - min);

        /// <summary>Small flames left burning on the ground, flickering and dying down.</summary>
        sealed class GroundFlames
        {
            readonly Vec3d[] at;
            readonly float[] start, life, size;
            readonly Vec3d tmp = new();

            public GroundFlames(IWorldAccessor world, Vec3d centre, double radius, int count, float minLifeMs, float maxLifeMs, float startMs, double maxDrop = 3)
            {
                var list = new System.Collections.Generic.List<Vec3d>();
                var starts = new System.Collections.Generic.List<float>();
                var lives = new System.Collections.Generic.List<float>();
                var sizes = new System.Collections.Generic.List<float>();
                for (int i = 0; i < count; i++)
                {
                    double turn = rand.NextDouble() * GameMath.TWOPI, r = Math.Sqrt(rand.NextDouble()) * radius;
                    var p = new Vec3d(centre.X + Math.Cos(turn) * r, centre.Y + 0.5, centre.Z + Math.Sin(turn) * r);
                    double g = world == null ? double.NaN : WaterFx.GroundBelow(world, p, maxDrop + 0.5);
                    if (double.IsNaN(g)) continue;
                    p.Y = g;
                    list.Add(p);
                    starts.Add(startMs + Rand(0f, 250f));
                    lives.Add(Rand(minLifeMs, maxLifeMs));
                    sizes.Add(Rand(0.22f, 0.4f));
                }
                at = list.ToArray();
                start = starts.ToArray();
                life = lives.ToArray();
                size = sizes.ToArray();
            }

            public float EndMs
            {
                get
                {
                    float end = 0;
                    for (int i = 0; i < at.Length; i++) end = Math.Max(end, start[i] + life[i]);
                    return end;
                }
            }

            public void Render(FxBatch batch, float ageMs)
            {
                for (int i = 0; i < at.Length; i++)
                {
                    float local = ageMs - start[i];
                    if (local < 0 || local > life[i]) continue;
                    // Flares up, burns, dies down.
                    float k = local / life[i];
                    float strength = Math.Min(1f, local / 150f) * (k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f);
                    float h = size[i] * (0.5f + 0.5f * strength) * (1f + 0.12f * MathF.Sin(local / 60f + i));
                    tmp.Set(at[i].X, at[i].Y + h * 0.9, at[i].Z);
                    batch.Upright(Frame(ageMs, i), tmp, h, FlameTint, strength);
                    if ((i & 1) == 0) batch.Sprite(JutsuFxSprite.Orb, tmp, h * 1.6f, Outer, 0.25f * strength);
                }
            }
        }

        /// <summary>A scorched patch on the ground that fades away slowly.</summary>
        static void Scorch(FxBatch batch, Vec3d at, double ground, float size, float roll, float ageMs, float fadeStartMs, float fadeMs)
        {
            if (double.IsNaN(ground)) return;
            float grow = GameMath.Clamp(ageMs / 250f, 0f, 1f);
            float alpha = ageMs < fadeStartMs ? 1f : 1f - (ageMs - fadeStartMs) / fadeMs;
            if (alpha <= 0f) return;
            var p = new Vec3d(at.X, ground + 0.015, at.Z);
            batch.Flat(JutsuFxSprite.Scorch, p, size * (0.5f + 0.5f * grow), ScorchTint, 0.85f * alpha, roll);
        }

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

                // Curling scraps of flame peeling off behind the ball, drifting up and fading.
                double len = trail.Length;
                for (int c = 0; c < 4; c++)
                {
                    float phase = (ageMs / 420f + c * 0.25f) % 1f;
                    double back = phase * Math.Min(len, TrailBlocks * scale);
                    if (back < 0.2 || !trail.PointBack(back, sample)) continue;
                    double side = Math.Sin(c * 2.4 + offset) * 0.35 * scale;
                    sample.Add(side, phase * 0.5 * scale, -side);
                    batch.Sprite(JutsuFxSprite.FireCurl, sample, (0.18f + 0.1f * phase) * scale, White, 1f - phase, ageMs / 90f + c * 1.6f);
                }

                // The ball: a rolling cel fireball with a glow and a hot heart.
                float pulse = 1f + 0.08f * MathF.Sin(ageMs / 40f);
                batch.Sprite(JutsuFxSprite.Orb, pos, 0.85f * pulse * scale, Outer, 0.55f);
                batch.Sprite(JutsuFxSprite.CelFire, pos, 0.5f * pulse * scale, White, 1f, ageMs / 70f + offset);
                batch.Sprite(JutsuFxSprite.CelFire, pos, 0.32f * scale, White, 0.9f, -ageMs / 50f);
                batch.Upright(Frame(ageMs, offset), pos.AddCopy(0, 0.12 * scale, 0), 0.5f * scale, FlameTint, 0.8f);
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

        /// <summary>
        /// Impact: a white-hot flash, a ball of cel flame bursting out that turns into thick dark smoke rolling up,
        /// flaming scraps thrown out, and (near the ground) a scorched patch with small flames burning on it.
        /// </summary>
        public sealed class Impact : FxEffect
        {
            const float BurstMs = 800f;
            const float SmokeStartMs = 300f;
            const float SmokeMs = 2600f;
            const float ScorchFadeStartMs = 4500f;
            const float ScorchFadeMs = 2000f;
            const int Lumps = 7;
            const int Smokes = 6;
            const int Curls = 7;

            readonly Vec3d at;
            readonly double ground;
            readonly Vec3d[] lumpOff = new Vec3d[Lumps];
            readonly Vec3d[] smokeOff = new Vec3d[Smokes];
            readonly Vec3d[] curlVel = new Vec3d[Curls];
            readonly float roll = Rand(0f, GameMath.TWOPI);
            readonly GroundFlames flames;
            readonly float lifeMs;
            readonly Vec3d tmp = new();
            readonly float scale;

            /// <param name="world">For the ground under the blast (scorch marks, flames left burning); may be null.</param>
            /// <param name="scale">1 for a bolt; bigger for bigger blasts.</param>
            public Impact(IWorldAccessor world, Vec3d at, float scale = 1f)
            {
                this.at = at;
                this.scale = scale;
                ground = world == null ? double.NaN : WaterFx.GroundBelow(world, at, 2.5);
                for (int i = 0; i < Lumps; i++)
                    lumpOff[i] = new Vec3d(Rand(-1f, 1f), Rand(-0.3f, 1f), Rand(-1f, 1f)) * (0.45 * scale);
                for (int i = 0; i < Smokes; i++)
                    smokeOff[i] = new Vec3d(Rand(-0.6f, 0.6f), Rand(0.2f, 0.8f), Rand(-0.6f, 0.6f)) * scale;
                for (int i = 0; i < Curls; i++)
                {
                    double turn = rand.NextDouble() * GameMath.TWOPI;
                    double outward = Rand(2f, 4.5f) * scale;
                    curlVel[i] = new Vec3d(Math.Cos(turn) * outward, Rand(2.5f, 5.5f), Math.Sin(turn) * outward);
                }
                bool nearGround = !double.IsNaN(ground) && at.Y - ground < 1.8;
                flames = nearGround ? new GroundFlames(world, new Vec3d(at.X, ground, at.Z), 1.3 * scale, 4, 1500f, 4000f, 250f, 1) : null;
                lifeMs = nearGround ? Math.Max(ScorchFadeStartMs + ScorchFadeMs, flames.EndMs) : SmokeStartMs + SmokeMs;
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > lifeMs) return false;
                float s = scale;

                // Scorch first so everything else draws over it.
                if (!double.IsNaN(ground) && at.Y - ground < 1.8) Scorch(batch, at, ground, 1.5f * s, roll, ageMs, ScorchFadeStartMs, ScorchFadeMs);

                // White-hot flash.
                float flashT = GameMath.Clamp(ageMs / 220f, 0f, 1f);
                batch.Sprite(JutsuFxSprite.Orb, at, (0.8f + 2.2f * flashT) * s, Outer, 0.8f * (1f - flashT));
                batch.Sprite(JutsuFxSprite.Orb, at, (0.5f + 0.9f * flashT) * s, Core, 1f - flashT, 0f, 255);

                // The fireball: lumps of cel flame swelling out, then shrinking away into the smoke.
                if (ageMs < BurstMs)
                {
                    float t = ageMs / BurstMs;
                    float swell = t < 0.35f ? t / 0.35f : 1f - (t - 0.35f) / 0.65f * 0.7f;
                    float alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;
                    for (int i = 0; i < Lumps; i++)
                    {
                        double grow = 0.4 + 0.8 * Math.Min(1f, t * 2.5f);
                        tmp.Set(at.X + lumpOff[i].X * grow, at.Y + lumpOff[i].Y * grow + t * 0.4 * s, at.Z + lumpOff[i].Z * grow);
                        batch.Sprite(JutsuFxSprite.CelFire, tmp, (0.35f + 0.55f * swell) * s, White, alpha, roll + i * 0.9f + t * 1.5f);
                    }
                    batch.Sprite(JutsuFxSprite.CelFire, at, (0.5f + 0.7f * swell) * s, White, alpha, -roll - t * 2f);
                }

                // Thick dark smoke rolling up out of it.
                if (ageMs > SmokeStartMs && ageMs < SmokeStartMs + SmokeMs)
                {
                    float t = (ageMs - SmokeStartMs) / SmokeMs;
                    float alpha = Math.Min(1f, t * 5f) * (t < 0.55f ? 1f : 1f - (t - 0.55f) / 0.45f);
                    for (int i = 0; i < Smokes; i++)
                    {
                        double rise = (0.2 + t * 2.2) * s;
                        tmp.Set(at.X + smokeOff[i].X * (0.6 + t), at.Y + smokeOff[i].Y * 0.5 + rise, at.Z + smokeOff[i].Z * (0.6 + t));
                        batch.LitSprite(JutsuFxSprite.CelSmoke, tmp, (0.45f + 0.8f * t) * s, White, 0.95f * alpha, roll + i * 1.3f + t * 0.6f);
                    }
                }

                // Flaming scraps thrown out, curling as they fly and dropping.
                if (ageMs < 1100f)
                {
                    float tt = ageMs / 1000f;
                    float alpha = 1f - ageMs / 1100f;
                    for (int i = 0; i < Curls; i++)
                    {
                        Vec3d v = curlVel[i];
                        tmp.Set(at.X + v.X * tt, at.Y + v.Y * tt - 0.5 * Gravity * tt * tt, at.Z + v.Z * tt);
                        if (!double.IsNaN(ground) && tmp.Y < ground + 0.1) tmp.Y = ground + 0.1;
                        batch.Sprite(JutsuFxSprite.FireCurl, tmp, 0.2f * s, White, alpha, i * 1.7f + tt * 9f);
                    }
                }

                flames?.Render(batch, ageMs);
                return true;
            }
        }

        /// <summary>
        /// Katon: Gōkakyū (Grand Fireball): a wall of cel fireballs rolling out to fill the cone, with flickering flames
        /// among them, turning into dark smoke at the far end, and scorch marks with small flames left burning on the
        /// ground under it.
        /// </summary>
        public sealed class Cone : FxEffect
        {
            const float FlameMs = 900f;
            const float TravelMs = 520f;
            const int Balls = 26;
            const int Flames = 16;
            const int Smokes = 8;
            const int Scorches = 6;
            const float ScorchFadeStartMs = 4500f;
            const float ScorchFadeMs = 2000f;

            readonly Vec3d start;
            readonly Vec3d[] dirs = new Vec3d[Balls + Flames];
            readonly float[] delays = new float[Balls + Flames];
            readonly float[] rolls = new float[Balls + Flames];
            readonly double length;
            readonly double tanHalf;
            readonly Vec3d[] smokeAt = new Vec3d[Smokes];
            readonly Vec3d[] scorchAt = new Vec3d[Scorches];
            readonly double[] scorchGround = new double[Scorches];
            readonly float[] scorchSize = new float[Scorches];
            readonly GroundFlames[] flames = new GroundFlames[3];
            readonly float lifeMs;
            readonly Vec3d tmp = new();

            public Cone(IWorldAccessor world, Vec3d start, Vec3d farCentre, float halfAngleDeg)
            {
                this.start = start;
                Vec3d axis = farCentre - start;
                length = axis.Length();
                tanHalf = Math.Tan(halfAngleDeg * GameMath.DEG2RAD);
                Vec3d dir = length > 1e-4 ? axis / length : new Vec3d(1, 0, 0);
                for (int i = 0; i < dirs.Length; i++)
                {
                    dirs[i] = LightningFx.RandomInCone(dir, halfAngleDeg);
                    delays[i] = (float)(rand.NextDouble() * 180);
                    rolls[i] = Rand(0f, GameMath.TWOPI);
                }
                for (int i = 0; i < Smokes; i++)
                {
                    double along = length * Rand(0.55f, 1f);
                    var d = LightningFx.RandomInCone(dir, halfAngleDeg * 0.8f);
                    smokeAt[i] = start + d * along;
                }
                float end = FlameMs + 2400f;
                for (int i = 0; i < Scorches; i++)
                {
                    double along = length * (0.3 + 0.7 * (i + rand.NextDouble()) / Scorches);
                    var p = start + LightningFx.RandomInCone(dir, halfAngleDeg * 0.7f) * along;
                    scorchAt[i] = p;
                    scorchGround[i] = world == null ? double.NaN : WaterFx.GroundBelow(world, p, 3.5);
                    scorchSize[i] = (float)Math.Min(2.2, 0.8 + along * tanHalf * 0.6);
                    if (!double.IsNaN(scorchGround[i])) end = Math.Max(end, ScorchFadeStartMs + ScorchFadeMs);
                }
                for (int i = 0; i < flames.Length; i++)
                {
                    double along = length * (0.4 + 0.25 * i);
                    var p = start + dir * along;
                    flames[i] = new GroundFlames(world, p, Math.Max(0.8, along * tanHalf * 0.8), 3, 1800f, 4200f, 350f + i * 80f, 3.5);
                    end = Math.Max(end, flames[i].EndMs);
                }
                lifeMs = end;
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > lifeMs) return false;

                for (int i = 0; i < Scorches; i++)
                {
                    float local = ageMs - 250f - i * 40f;
                    if (local > 0) Scorch(batch, scorchAt[i], scorchGround[i], scorchSize[i], rolls[i], local, ScorchFadeStartMs, ScorchFadeMs);
                }

                if (ageMs < FlameMs)
                {
                    float flash = 1f - GameMath.Clamp(ageMs / 220f, 0f, 1f);
                    batch.Sprite(JutsuFxSprite.Orb, start, 1.1f, Outer, flash);
                    batch.Sprite(JutsuFxSprite.CelFire, start, 0.7f, White, flash, ageMs / 60f);
                    float fade = GameMath.Clamp((FlameMs - ageMs) / 250f, 0f, 1f);
                    for (int i = 0; i < dirs.Length; i++)
                    {
                        float local = ageMs - delays[i];
                        if (local < 0) continue;
                        float t = GameMath.Clamp(local / TravelMs, 0f, 1f);
                        double dist = (1 - (1 - t) * (1 - t)) * length;
                        double radius = dist * tanHalf;
                        tmp.Set(start.X + dirs[i].X * dist, start.Y + dirs[i].Y * dist + t * 0.3, start.Z + dirs[i].Z * dist);
                        float size = (float)Math.Min(2.4, 0.35 + radius * 0.5);
                        float alpha = (t < 0.75f ? 1f : 1f - (t - 0.75f) / 0.25f) * fade;
                        if (i < Balls)
                        {
                            batch.Sprite(JutsuFxSprite.CelFire, tmp, size, White, alpha, rolls[i] + t * 2.5f);
                            if ((i & 3) == 0) batch.Sprite(JutsuFxSprite.Orb, tmp, size * 1.3f, Outer, 0.3f * alpha);
                        }
                        else
                        {
                            batch.Upright(Frame(ageMs, i), tmp, size * 0.8f, FlameTint, alpha);
                            if (t > 0.3f) batch.Sprite(JutsuFxSprite.FireCurl, tmp.Add(0, size * 0.7, 0), size * 0.35f, White, alpha, rolls[i] + local / 80f);
                        }
                    }
                }

                // Dark smoke rolling up from the far half once the flames burn out.
                float smokeT = (ageMs - 450f) / 2600f;
                if (smokeT > 0f && smokeT < 1f)
                {
                    float alpha = Math.Min(1f, smokeT * 5f) * (smokeT < 0.5f ? 1f : 1f - (smokeT - 0.5f) / 0.5f);
                    for (int i = 0; i < Smokes; i++)
                    {
                        tmp.Set(smokeAt[i].X, smokeAt[i].Y + 0.3 + smokeT * 2.4, smokeAt[i].Z);
                        float size = (float)Math.Min(2.2, 0.6 + length * tanHalf * 0.35) * (0.6f + 0.6f * smokeT);
                        batch.LitSprite(JutsuFxSprite.CelSmoke, tmp, size, White, 0.9f * alpha, rolls[i] + smokeT);
                    }
                }

                foreach (var f in flames) f.Render(batch, ageMs);
                return true;
            }
        }
    }
}
