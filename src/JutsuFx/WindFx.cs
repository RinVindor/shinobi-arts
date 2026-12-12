using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Wind looks for <see cref="JutsuFxSystem"/>, in the style of the anime: wind is see-through white air, drawn as
    /// curved blades, swirling rings, curling wisps and speed lines, with tan dust and leaves thrown up where it hits.
    /// Kazegama flies as a big crescent blade leaving a trail of fading blades, Reppūshō as a ball of swirling air pushing rings ahead of it,
    /// Fūton cones (Gufūran, Kamaitachi) send blades slicing through the cone, and Ichijin is a broad gust of rings,
    /// wisps and leaves, and Dai Tatsumaki a drifting funnel of spinning rings. Everything here is lit like the world around it.
    /// </summary>
    public static class WindFx
    {
        public static readonly Vec4f AirTint = new(0.94f, 0.98f, 1f, 1f);
        public static readonly Vec4f DustTint = new(0.78f, 0.7f, 0.55f, 1f);
        static readonly Vec4f[] LeafTints =
        {
            new(0.45f, 0.72f, 0.3f, 1f),
            new(0.35f, 0.6f, 0.25f, 1f),
            new(0.62f, 0.7f, 0.3f, 1f),
            new(0.7f, 0.55f, 0.28f, 1f)
        };

        /// <summary>Cone packet <see cref="JutsuFxPacket.Code"/> values of the wind jutsu that are not Beatdown variants.</summary>
        public const string GustCode = WindJutsu.Ichijin;
        public const string SickleCode = WindJutsu.Kamaitachi;

        static readonly Random rand = new();
        static readonly Vec3d Up = new(0, 1, 0);

        static float Rand(float min, float max) => min + (float)rand.NextDouble() * (max - min);

        static Vec3d RandomUnit()
        {
            double z = rand.NextDouble() * 2 - 1, t = rand.NextDouble() * GameMath.TWOPI, r = Math.Sqrt(1 - z * z);
            return new Vec3d(r * Math.Cos(t), z, r * Math.Sin(t));
        }

        /// <summary>
        /// Normal for a blade flying along <paramref name="dir"/>: the blade lies close to level, turned by
        /// <paramref name="tilt"/> radians around its flight line (0 = flat, π/2 = upright).
        /// </summary>
        static Vec3d BladeNormal(Vec3d dir, double tilt)
        {
            LightningFx.Perpendiculars(dir, out Vec3d side, out Vec3d up);
            return (up * Math.Cos(tilt) + side * Math.Sin(tilt)).Normalize();
        }

        /// <summary>A leaf or blade of grass: tumbling and fluttering down.</summary>
        static void Leaf(FxBatch batch, Vec3d at, int i, float ageMs, float alpha, Vec3d tmp)
        {
            float flutter = MathF.Sin(ageMs / 90f + i * 1.7f);
            tmp.Set(at.X + flutter * 0.08, at.Y, at.Z + MathF.Cos(ageMs / 110f + i) * 0.08);
            batch.LitSprite(JutsuFxSprite.Leaf, tmp, 0.09f + (i % 3) * 0.02f, LeafTints[i % LeafTints.Length], alpha, ageMs / 120f + i * 2.1f, 0);
        }

        /// <summary>
        /// Fūton: Kazegama (Wind Scythe): a big crescent blade of air facing along its flight, so the caster and the
        /// target both see its full shape, with a misty haze around it and a trail of fading blades left hanging along
        /// its path for a moment after it passes (it flies very fast, so the trail is what you mostly see).
        /// </summary>
        public sealed class BladeTrail : FxEffect
        {
            /// <summary>How long the path behind the blade stays visible.</summary>
            const float KeepMs = 420f;
            /// <summary>How long the trail lingers after the blade itself is gone.</summary>
            const float LingerMs = 320f;
            const double EchoSpacing = 0.45;
            const float BladeSize = 1.05f;

            readonly Func<Vec3d> head;
            readonly FxTrail trail = new();
            readonly Vec3d dir;
            readonly double rock = Rand(-0.35f, 0.35f);
            readonly Vec3d sample = new();
            readonly Vec3d tail = new();
            Vec3d lastDir;
            float goneAt = -1f;

            public BladeTrail(Func<Vec3d> head, Vec3d flightDir)
            {
                this.head = head;
                dir = flightDir != null && flightDir.Length() > 1e-3 ? flightDir.Clone().Normalize() : null;
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = goneAt < 0 ? head() : null;
                if (pos == null && goneAt < 0) goneAt = ageMs;
                float linger = 1f;
                if (goneAt >= 0)
                {
                    linger = 1f - (ageMs - goneAt) / LingerMs;
                    if (linger <= 0f || trail.Head == null) return false;
                }
                else trail.Push(pos, ageMs, KeepMs);
                Vec3d d = trail.Direction() ?? lastDir ?? dir;
                if (d == null) return true;
                lastDir = d;

                // The blade faces along its flight, curve up, rocking a little as it cuts the air.
                LightningFx.Perpendiculars(d, out Vec3d side, out Vec3d up);
                double angle = rock + 0.12 * Math.Sin(ageMs / 60.0);
                Vec3d top = up * Math.Cos(angle) + side * Math.Sin(angle);
                if (pos != null)
                {
                    float pulse = 1f + 0.06f * MathF.Sin(ageMs / 35f);
                    batch.LitPlane(JutsuFxSprite.WindCrescent, pos, top, d, BladeSize * pulse, AirTint, 1f, 30);
                    batch.LitPlane(JutsuFxSprite.WindCrescent, pos, top, d, BladeSize * 0.7f * pulse, AirTint, 0.6f, 30);
                    batch.LitSprite(JutsuFxSprite.Smoke, pos, 0.75f, AirTint, 0.3f, ageMs / 150f);
                }

                // Fading blades left hanging along the path: the newest are biggest and brightest.
                double len = trail.Length;
                int k = 0;
                for (double back = pos != null ? EchoSpacing : 0; back < len; back += EchoSpacing, k++)
                {
                    if (!trail.PointBack(back, sample)) break;
                    float f = 1f - (float)(back / Math.Max(len, EchoSpacing));
                    batch.LitPlane(JutsuFxSprite.WindCrescent, sample, top, d, BladeSize * (0.6f + 0.35f * f), AirTint, 0.65f * f * linger, 20);
                }

                // Speed lines from the blade's tips back along the path, and a soft streak of disturbed air.
                if (len > 0.2 && trail.PointBack(len, tail))
                {
                    Vec3d front = pos ?? trail.Head;
                    Vec3d across = top.Cross(d).Normalize();
                    for (int s = -1; s <= 1; s += 2)
                    {
                        var a = front + across * (0.85 * s) - top * 0.25;
                        var b = tail + across * (0.6 * s) - top * 0.2;
                        batch.LitStreak(JutsuFxSprite.HardStreak, a, b, 0.1f, AirTint, 0.6f * linger, 20);
                    }
                    batch.LitStreak(JutsuFxSprite.SoftStreak, front + top * 0.3, tail + top * 0.3, 0.6f, AirTint, 0.3f * linger, 10);
                }
                return true;
            }
        }

        /// <summary>Fūton: Reppūshō (Gale Crusher) and plain wind bolts: a ball of swirling air pushing rings along its path.</summary>
        public sealed class GaleTrail : FxEffect
        {
            const float KeepMs = 360f;
            const double RingSpacing = 0.55;

            readonly Func<Vec3d> head;
            readonly FxTrail trail = new();
            readonly Vec3d dir;
            readonly Vec3d sample = new();
            readonly Vec3d tail = new();

            public GaleTrail(Func<Vec3d> head, Vec3d flightDir)
            {
                this.head = head;
                dir = flightDir != null && flightDir.Length() > 1e-3 ? flightDir.Clone().Normalize() : null;
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                Vec3d pos = head();
                if (pos == null) return false;
                trail.Push(pos, ageMs, KeepMs);
                Vec3d d = trail.Direction() ?? dir ?? Up;

                // The core: two swirls turning against each other.
                batch.LitSprite(JutsuFxSprite.WindRing, pos, 0.55f, AirTint, 0.85f, ageMs / 60f, 25);
                batch.LitSprite(JutsuFxSprite.WindRing, pos, 0.38f, AirTint, 0.7f, -ageMs / 45f + 1f, 25);
                batch.LitSprite(JutsuFxSprite.Smoke, pos, 0.45f, AirTint, 0.25f, ageMs / 200f);

                // Rings left behind, spreading out and fading.
                double len = trail.Length;
                int i = 0;
                for (double back = RingSpacing * 0.6; back < len; back += RingSpacing, i++)
                {
                    if (!trail.PointBack(back, sample)) break;
                    float k = (float)(back / Math.Max(len, 1e-3));
                    batch.LitPlane(JutsuFxSprite.WindRing, sample, Rotated(d, ageMs / 80f + i), d, 0.45f + 0.5f * k, AirTint, 0.6f * (1f - k), 15);
                }
                if (len > 0.3 && trail.PointBack(Math.Min(1.8, len), tail))
                {
                    LightningFx.Perpendiculars(d, out Vec3d side, out Vec3d up);
                    for (int s = 0; s < 4; s++)
                    {
                        double turn = s * Math.PI / 2 + ageMs / 300.0;
                        Vec3d off = side * (Math.Cos(turn) * 0.38) + up * (Math.Sin(turn) * 0.38);
                        batch.LitStreak(JutsuFxSprite.HardStreak, pos + off, tail + off * 1.4, 0.06f, AirTint, 0.45f, 15);
                    }
                }
                return true;
            }

            /// <summary>Any direction across <paramref name="d"/>, turned by <paramref name="angle"/>, to spin a ring in its plane.</summary>
            static Vec3d Rotated(Vec3d d, double angle)
            {
                LightningFx.Perpendiculars(d, out Vec3d side, out Vec3d up);
                return side * Math.Cos(angle) + up * Math.Sin(angle);
            }
        }

        /// <summary>
        /// A wind bolt hitting: a ring of air bursting out, two crossing slashes, tan dust thrown along the ground and
        /// leaves tumbling away.
        /// </summary>
        public sealed class Impact : FxEffect
        {
            const float LifeMs = 1600f;
            const int Dusts = 6;
            const int Leaves = 8;

            readonly Vec3d at;
            readonly double ground;
            readonly Vec3d[] slashDir = new Vec3d[2];
            readonly Vec3d[] slashNormal = new Vec3d[2];
            readonly Vec3d[] dustDir = new Vec3d[Dusts];
            readonly Vec3d[] leafVel = new Vec3d[Leaves];
            readonly float roll = Rand(0f, GameMath.TWOPI);
            readonly Vec3d tmp = new();
            readonly Vec3d tmp2 = new();

            public Impact(IWorldAccessor world, Vec3d at)
            {
                this.at = at.Clone();
                ground = WaterFx.GroundBelow(world, at, 3);
                for (int i = 0; i < 2; i++)
                {
                    slashDir[i] = RandomUnit();
                    slashNormal[i] = slashDir[i].Cross(RandomUnit()).Normalize();
                }
                for (int i = 0; i < Dusts; i++)
                {
                    double turn = (i + rand.NextDouble() * 0.6) * GameMath.TWOPI / Dusts;
                    dustDir[i] = new Vec3d(Math.Cos(turn), 0, Math.Sin(turn));
                }
                for (int i = 0; i < Leaves; i++)
                {
                    double turn = rand.NextDouble() * GameMath.TWOPI;
                    double outward = Rand(1.5f, 3.5f);
                    leafVel[i] = new Vec3d(Math.Cos(turn) * outward, Rand(2f, 4.5f), Math.Sin(turn) * outward);
                }
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;

                // Burst of air: a swirl facing you and a flat ring running out level.
                float burstT = GameMath.Clamp(ageMs / 450f, 0f, 1f);
                float grow = 1f - (1f - burstT) * (1f - burstT);
                batch.LitSprite(JutsuFxSprite.WindRing, at, 0.3f + 1.4f * grow, AirTint, 0.85f * (1f - burstT), roll + ageMs / 90f, 25);
                batch.LitPlane(JutsuFxSprite.WindRing, at, RandomlyLevel(roll), Up, 0.4f + 2.2f * grow, AirTint, 0.7f * (1f - burstT), 15);

                // Two crossing slashes, there and gone.
                float slashT = GameMath.Clamp(ageMs / 220f, 0f, 1f);
                for (int i = 0; i < 2; i++)
                {
                    tmp.Set(at.X + slashDir[i].X * 0.3 * slashT, at.Y + slashDir[i].Y * 0.3 * slashT, at.Z + slashDir[i].Z * 0.3 * slashT);
                    batch.LitPlane(JutsuFxSprite.WindCrescent, tmp, slashDir[i], slashNormal[i], 0.6f + 0.6f * slashT, AirTint, 0.9f * (1f - slashT), 25);
                }

                // Dust thrown out along the ground (only near the ground).
                if (!double.IsNaN(ground) && at.Y - ground < 1.8 && ageMs < 1300f)
                {
                    float dustT = ageMs / 1300f;
                    double travel = (1 - (1 - dustT) * (1 - dustT)) * 1.8;
                    for (int i = 0; i < Dusts; i++)
                    {
                        tmp.Set(at.X + dustDir[i].X * travel, ground + 0.3 + dustT * 0.5, at.Z + dustDir[i].Z * travel);
                        batch.LitSprite(JutsuFxSprite.Smoke, tmp, 0.35f + 0.6f * dustT, DustTint, 0.55f * (1f - dustT), i + dustT);
                    }
                }

                // Leaves tumbling away.
                float t = ageMs / 1000f;
                for (int i = 0; i < Leaves; i++)
                {
                    Vec3d v = leafVel[i];
                    // Air drag: the leaves slow quickly and drift down.
                    double fall = 1 - Math.Exp(-t * 2.5);
                    double y = at.Y + v.Y * fall / 2.5 - 1.2 * t * t;
                    if (!double.IsNaN(ground) && y < ground + 0.05) y = ground + 0.05;
                    tmp2.Set(at.X + v.X * fall / 2.5, y, at.Z + v.Z * fall / 2.5);
                    Leaf(batch, tmp2, i, ageMs, Math.Min(1f, (LifeMs - ageMs) / 400f), tmp);
                }
                return true;
            }

            static Vec3d RandomlyLevel(float angle) => new(Math.Cos(angle), 0, Math.Sin(angle));
        }

        /// <summary>
        /// Wind cones. Gufūran (Tornado Slicer) and Kamaitachi (Sickling Wind Blast) send crescent blades slicing out
        /// through the cone, with swirl rings spreading along it, speed lines, dust and leaves; Gufūran's rings spin
        /// like a tornado. Ichijin (Gust of Wind) is a softer gust: rings, curling wisps and leaves, no blades.
        /// </summary>
        public sealed class Cone : FxEffect
        {
            const float LifeMs = 1500f;
            const float TravelMs = 380f;
            const int Rings = 6;
            const int Streaks = 14;
            const int Dusts = 7;
            const int Leaves = 12;

            readonly Vec3d start;
            readonly Vec3d axis;
            readonly double length;
            readonly double tanHalf;
            readonly bool gust;
            readonly bool tornado;
            readonly int blades;
            readonly Vec3d[] bladeDir;
            readonly Vec3d[] bladeNormal;
            readonly float[] bladeDelay;
            readonly Vec3d[] streakDir = new Vec3d[Streaks];
            readonly float[] streakDelay = new float[Streaks];
            readonly Vec3d[] dustAt = new Vec3d[Dusts];
            readonly Vec3d[] leafStart = new Vec3d[Leaves];
            readonly Vec3d[] leafVel = new Vec3d[Leaves];
            readonly float[] leafDelay = new float[Leaves];
            readonly Vec3d tmp = new();
            readonly Vec3d tmp2 = new();
            readonly Vec3d side;
            readonly Vec3d up;

            /// <param name="code">The jutsu: <see cref="GustCode"/> for Ichijin, <see cref="SickleCode"/> for Kamaitachi, else a Beatdown variant (Gufūran).</param>
            public Cone(IWorldAccessor world, Vec3d start, Vec3d farCentre, float halfAngleDeg, string code)
            {
                this.start = start.Clone();
                Vec3d a = farCentre - start;
                length = Math.Max(1, a.Length());
                axis = a.Length() > 1e-4 ? a / a.Length() : new Vec3d(1, 0, 0);
                tanHalf = Math.Tan(halfAngleDeg * GameMath.DEG2RAD);
                gust = code == GustCode;
                tornado = !gust && code != SickleCode;
                LightningFx.Perpendiculars(axis, out side, out up);

                blades = gust ? 0 : 10;
                bladeDir = new Vec3d[blades];
                bladeNormal = new Vec3d[blades];
                bladeDelay = new float[blades];
                for (int i = 0; i < blades; i++)
                {
                    bladeDir[i] = LightningFx.RandomInCone(axis, halfAngleDeg * 0.85f);
                    // Kamaitachi cuts low and level (it mows the grass); the others slice at any angle.
                    double tilt = code == SickleCode ? Rand(-0.35f, 0.35f) : Rand(-1.2f, 1.2f);
                    bladeNormal[i] = BladeNormal(bladeDir[i], tilt);
                    bladeDelay[i] = i * 28f + Rand(0f, 20f);
                }
                for (int i = 0; i < Streaks; i++)
                {
                    streakDir[i] = LightningFx.RandomInCone(axis, halfAngleDeg);
                    streakDelay[i] = Rand(0f, 160f);
                }
                for (int i = 0; i < Dusts; i++)
                {
                    double along = length * (0.25 + 0.75 * i / (Dusts - 1.0));
                    Vec3d p = start + LightningFx.RandomInCone(axis, halfAngleDeg * 0.7f) * along;
                    double g = WaterFx.GroundBelow(world, p, 3);
                    dustAt[i] = double.IsNaN(g) ? null : new Vec3d(p.X, g + 0.35, p.Z);
                }
                for (int i = 0; i < Leaves; i++)
                {
                    double along = length * Rand(0.15f, 0.8f);
                    Vec3d p = start + LightningFx.RandomInCone(axis, halfAngleDeg * 0.8f) * along;
                    double g = WaterFx.GroundBelow(world, p, 3);
                    leafStart[i] = new Vec3d(p.X, double.IsNaN(g) ? p.Y : g + 0.1, p.Z);
                    leafVel[i] = axis * Rand(3f, 6f) + new Vec3d(0, Rand(2f, 4f), 0) + RandomUnit() * 0.8;
                    leafDelay[i] = (float)(along / length * TravelMs) + Rand(0f, 80f);
                }
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > LifeMs) return false;

                // A swirl at the mouth as the wind leaves the caster.
                float mouth = 1f - GameMath.Clamp(ageMs / 260f, 0f, 1f);
                batch.LitSprite(JutsuFxSprite.WindRing, start, 0.5f + 0.4f * (1f - mouth), AirTint, 0.8f * mouth, ageMs / 50f, 25);

                // Rings spreading out along the cone; Gufūran's spin as they go.
                for (int i = 0; i < Rings; i++)
                {
                    float local = ageMs - i * 45f;
                    if (local < 0 || local > TravelMs + 350f) continue;
                    float t = GameMath.Clamp(local / TravelMs, 0f, 1f);
                    double dist = (1 - (1 - t) * (1 - t)) * length * (0.35 + 0.65 * i / (Rings - 1.0));
                    tmp.Set(start.X + axis.X * dist, start.Y + axis.Y * dist, start.Z + axis.Z * dist);
                    float radius = (float)(0.4 + dist * tanHalf);
                    float alpha = local < TravelMs ? 0.65f : 0.65f * (1f - (local - TravelMs) / 350f);
                    double spin = (tornado ? local / 70.0 : local / 220.0) + i * 1.3;
                    Vec3d turn = side * Math.Cos(spin) + up * Math.Sin(spin);
                    batch.LitPlane(JutsuFxSprite.WindRing, tmp, turn, axis, radius, AirTint, alpha * (gust ? 0.8f : 1f), 15);
                }

                // Blades slicing out through the cone, growing as the cone widens.
                for (int i = 0; i < blades; i++)
                {
                    float local = ageMs - bladeDelay[i];
                    if (local < 0 || local > TravelMs + 120f) continue;
                    float t = local / TravelMs;
                    double dist = Math.Min(1.0, t) * length + Math.Max(0, t - 1) * length * 0.3;
                    tmp.Set(start.X + bladeDir[i].X * dist, start.Y + bladeDir[i].Y * dist, start.Z + bladeDir[i].Z * dist);
                    float size = (float)Math.Min(1.8, 0.5 + dist * tanHalf * 0.6);
                    float alpha = t < 0.85f ? 0.9f : 0.9f * Math.Max(0f, 1f - (t - 0.85f) / 0.45f);
                    batch.LitPlane(JutsuFxSprite.WindCrescent, tmp, bladeDir[i], bladeNormal[i], size, AirTint, alpha, 25);
                    tmp2.Set(tmp.X - bladeDir[i].X * size * 1.6, tmp.Y - bladeDir[i].Y * size * 1.6, tmp.Z - bladeDir[i].Z * size * 1.6);
                    batch.LitStreak(JutsuFxSprite.SoftStreak, tmp, tmp2, size * 0.5f, AirTint, alpha * 0.3f, 10);
                }

                // Speed lines.
                for (int i = 0; i < Streaks; i++)
                {
                    float local = ageMs - streakDelay[i];
                    if (local < 0 || local > TravelMs + 200f) continue;
                    float t = GameMath.Clamp(local / TravelMs, 0f, 1f);
                    double headDist = (1 - (1 - t) * (1 - t)) * length;
                    double tailDist = Math.Max(0, headDist - 1.6);
                    tmp.Set(start.X + streakDir[i].X * headDist, start.Y + streakDir[i].Y * headDist, start.Z + streakDir[i].Z * headDist);
                    tmp2.Set(start.X + streakDir[i].X * tailDist, start.Y + streakDir[i].Y * tailDist, start.Z + streakDir[i].Z * tailDist);
                    float alpha = local < TravelMs ? 0.55f : 0.55f * (1f - (local - TravelMs) / 200f);
                    batch.LitStreak(JutsuFxSprite.HardStreak, tmp, tmp2, 0.06f, AirTint, alpha, 15);
                }

                // Curling wisps riding the gust (Ichijin).
                if (gust)
                {
                    for (int i = 0; i < 6; i++)
                    {
                        float local = ageMs - i * 50f;
                        if (local < 0 || local > TravelMs + 300f) continue;
                        float t = GameMath.Clamp(local / TravelMs, 0f, 1f);
                        double dist = t * length * 0.9;
                        double turn = i * 1.05;
                        double r = dist * tanHalf * 0.6;
                        tmp.Set(start.X + axis.X * dist + (side.X * Math.Cos(turn) + up.X * Math.Sin(turn)) * r,
                            start.Y + axis.Y * dist + (side.Y * Math.Cos(turn) + up.Y * Math.Sin(turn)) * r,
                            start.Z + axis.Z * dist + (side.Z * Math.Cos(turn) + up.Z * Math.Sin(turn)) * r);
                        float alpha = local < TravelMs ? 0.7f : 0.7f * (1f - (local - TravelMs) / 300f);
                        batch.LitSprite(JutsuFxSprite.WindWisp, tmp, 0.4f + (float)(dist * tanHalf * 0.3), AirTint, alpha, i * 1.9f + local / 200f, 15);
                    }
                }

                // Dust kicked up along the ground behind the front of the wind.
                for (int i = 0; i < Dusts; i++)
                {
                    if (dustAt[i] == null) continue;
                    float local = ageMs - TravelMs * (0.25f + 0.75f * i / (Dusts - 1f));
                    if (local < 0 || local > 1000f) continue;
                    float t = local / 1000f;
                    tmp.Set(dustAt[i].X + axis.X * t * 1.2, dustAt[i].Y + t * 0.6, dustAt[i].Z + axis.Z * t * 1.2);
                    batch.LitSprite(JutsuFxSprite.Smoke, tmp, 0.45f + 0.8f * t, DustTint, 0.5f * (1f - t) * (gust ? 0.7f : 1f), i + t);
                }

                // Leaves and cut grass swept up and carried along.
                for (int i = 0; i < Leaves; i++)
                {
                    float local = ageMs - leafDelay[i];
                    if (local < 0) continue;
                    float t = local / 1000f;
                    double carry = (1 - Math.Exp(-t * 2.2)) / 2.2;
                    tmp2.Set(leafStart[i].X + leafVel[i].X * carry, leafStart[i].Y + leafVel[i].Y * carry - 1.1 * t * t, leafStart[i].Z + leafVel[i].Z * carry);
                    Leaf(batch, tmp2, i, ageMs, Math.Min(1f, (LifeMs - ageMs) / 350f), tmp);
                }
                return true;
            }
        }

        /// <summary>
        /// Fūton: Dai Tatsumaki no Jutsu (Great Tornado): a funnel of spinning rings of air, narrow at the ground and
        /// wide at the top and swaying as it goes, with curls of wind and speed lines spiralling up it, a ring of dust
        /// whirling round its foot and leaves and grass carried up and round. It drifts from where it formed to where
        /// it dies, grows in quickly and fades out at the end.
        /// </summary>
        public sealed class Tornado : FxEffect
        {
            const int Layers = 26;
            const int Wisps = 14;
            const int Spirals = 18;
            const int Dusts = 8;
            const int Debris = 16;
            const float GrowMs = 500f;
            const float FadeMs = 600f;

            readonly Vec3d start, end;
            readonly float radius, height, lifeMs;
            readonly float seed = Rand(0f, 100f);
            readonly Vec3d basePos = new();
            readonly Vec3d tmp = new();
            readonly Vec3d tmp2 = new();
            readonly Vec3d spinDir = new();
            readonly Vec4f haze = new();

            public Tornado(IWorldAccessor world, Vec3d start, Vec3d end, float radius, float height, float seconds)
            {
                this.start = start.Clone();
                this.end = end.Clone();
                this.radius = Math.Max(1f, radius);
                this.height = Math.Max(3f, height);
                lifeMs = Math.Max(1000f, seconds * 1000f);
            }

            /// <summary>Funnel radius at height fraction <paramref name="h01"/> (0 ground, 1 top).</summary>
            float RadiusAt(float h01) => radius * (0.3f + 0.75f * MathF.Pow(h01, 0.85f));

            /// <summary>Sideways sway of the funnel at height fraction <paramref name="h01"/>: the top leans and wanders.</summary>
            void Centre(float h01, float ageMs, Vec3d into)
            {
                float lean = h01 * h01 * radius * 0.35f;
                into.Set(basePos.X + MathF.Sin(ageMs / 700f + seed + h01 * 2.5f) * lean,
                    basePos.Y + h01 * height,
                    basePos.Z + MathF.Cos(ageMs / 900f + seed * 1.3f + h01 * 2f) * lean);
            }

            public override bool Render(FxBatch batch, float ageMs)
            {
                if (ageMs > lifeMs) return false;
                float k = ageMs / lifeMs;
                basePos.Set(start.X + (end.X - start.X) * k, start.Y + (end.Y - start.Y) * k, start.Z + (end.Z - start.Z) * k);
                float grow = GameMath.Clamp(ageMs / GrowMs, 0f, 1f);
                grow = 1f - (1f - grow) * (1f - grow);
                float fade = GameMath.Clamp((lifeMs - ageMs) / FadeMs, 0f, 1f);
                float show = grow * fade;
                // While forming, the funnel reaches up from the ground.
                float reach = 0.25f + 0.75f * grow;

                // The funnel: stacked rings spinning fast, two per layer turning at different speeds.
                for (int i = 0; i < Layers; i++)
                {
                    float h01 = i / (Layers - 1f) * reach;
                    Centre(h01, ageMs, tmp);
                    float r = RadiusAt(h01) * (0.6f + 0.4f * grow);
                    float spin = ageMs / (110f - 40f * h01) + i * 0.9f;
                    spinDir.Set(Math.Cos(spin), 0, Math.Sin(spin));
                    batch.LitPlane(JutsuFxSprite.WindRing, tmp, spinDir, Up, r, AirTint, 0.8f * show, 15);
                    spinDir.Set(Math.Cos(-spin * 0.7 + 1.3), 0, Math.Sin(-spin * 0.7 + 1.3));
                    batch.LitPlane(JutsuFxSprite.WindRing, tmp, spinDir, Up, r * 0.78f, AirTint, 0.6f * show, 10);
                    // A dusty haze so the funnel reads as a solid body of churning air, not only rings; dustier low down.
                    if ((i & 1) == 0)
                    {
                        haze.Set(AirTint.R + (DustTint.R - AirTint.R) * (1 - h01) * 0.6f, AirTint.G + (DustTint.G - AirTint.G) * (1 - h01) * 0.6f,
                            AirTint.B + (DustTint.B - AirTint.B) * (1 - h01) * 0.6f, 1f);
                        batch.LitSprite(JutsuFxSprite.Smoke, tmp, r * 0.95f, haze, 0.32f * show, spin * 0.1f);
                    }
                }

                // Curls of wind riding up and round the funnel.
                for (int i = 0; i < Wisps; i++)
                {
                    float h01 = ((i / (float)Wisps) + ageMs / 1800f) % 1f * reach;
                    float a = ageMs / 160f + i * 2.4f;
                    Centre(h01, ageMs, tmp2);
                    float r = RadiusAt(h01);
                    tmp.Set(tmp2.X + Math.Cos(a) * r, tmp2.Y, tmp2.Z + Math.Sin(a) * r);
                    float edge = MathF.Min(1f, MathF.Min(h01, reach - h01) * 6f);
                    batch.LitSprite(JutsuFxSprite.WindWisp, tmp, 0.35f + r * 0.25f, AirTint, 0.7f * show * edge, a + MathF.PI / 2f, 15);
                }

                // Speed lines spiralling up the funnel wall.
                for (int i = 0; i < Spirals; i++)
                {
                    float h01 = ((i / (float)Spirals) + ageMs / 1300f) % 1f * reach;
                    float h02 = Math.Min(reach, h01 + 0.07f);
                    float a = ageMs / 140f + i * 1.7f;
                    Centre(h01, ageMs, tmp2);
                    float r1 = RadiusAt(h01) * 1.02f;
                    tmp.Set(tmp2.X + Math.Cos(a) * r1, tmp2.Y, tmp2.Z + Math.Sin(a) * r1);
                    Centre(h02, ageMs, tmp2);
                    float r2 = RadiusAt(h02) * 1.02f;
                    tmp2.Set(tmp2.X + Math.Cos(a + 0.7) * r2, tmp2.Y, tmp2.Z + Math.Sin(a + 0.7) * r2);
                    batch.LitStreak(JutsuFxSprite.HardStreak, tmp, tmp2, 0.07f, AirTint, 0.55f * show, 15);
                }

                // Dust whirling round the foot.
                for (int i = 0; i < Dusts; i++)
                {
                    float a = -ageMs / 260f + i * GameMath.TWOPI / Dusts;
                    float r = radius * (0.7f + 0.25f * MathF.Sin(ageMs / 400f + i));
                    tmp.Set(basePos.X + Math.Cos(a) * r, basePos.Y + 0.4 + 0.3 * Math.Sin(ageMs / 300.0 + i), basePos.Z + Math.Sin(a) * r);
                    batch.LitSprite(JutsuFxSprite.Smoke, tmp, 0.8f + 0.3f * (i % 3), DustTint, 0.5f * show, a);
                }
                // A flat swirl on the ground where the wind scours it.
                tmp.Set(basePos.X, basePos.Y + 0.05, basePos.Z);
                spinDir.Set(Math.Cos(ageMs / 120.0), 0, Math.Sin(ageMs / 120.0));
                batch.LitPlane(JutsuFxSprite.WindRing, tmp, spinDir, Up, radius * 1.5f, AirTint, 0.45f * show, 10);

                // Leaves and grass carried up and round.
                for (int i = 0; i < Debris; i++)
                {
                    float h01 = ((i * 0.618f) + ageMs / 2200f) % 1f * reach;
                    float a = ageMs / 180f + i * 2.9f;
                    Centre(h01, ageMs, tmp2);
                    float r = RadiusAt(h01) * (0.5f + 0.4f * ((i * 7) % 5) / 4f);
                    tmp2.Set(tmp2.X + Math.Cos(a) * r, tmp2.Y, tmp2.Z + Math.Sin(a) * r);
                    Leaf(batch, tmp2, i, ageMs, show, tmp);
                }
                return true;
            }
        }

        /// <summary>Client: the pale particle fan the wind jutsu used before the renderer, for when it is off.</summary>
        public static void FallbackFan(IWorldAccessor world, Vec3d from, Vec3d farCentre, float halfAngleDeg)
        {
            Vec3d axis = farCentre - from;
            double range = Math.Max(1, axis.Length());
            axis.Normalize();
            float v = (float)(10 + range * 0.4);
            for (int i = 0; i < 7; i++)
            {
                Vec3d d = LightningFx.RandomInCone(axis, halfAngleDeg);
                world.SpawnParticles(new SimpleParticleProperties(10, 16, ColorUtil.ToRgba(100, 235, 245, 250),
                    from.AddCopy(-0.2, -0.2, -0.2), from.AddCopy(0.2, 0.4, 0.2),
                    new Vec3f((float)d.X * v * 0.8f, (float)d.Y * v * 0.8f, (float)d.Z * v * 0.8f), new Vec3f((float)d.X * v, (float)d.Y * v + 0.2f, (float)d.Z * v),
                    (float)(range / v * 0.9), 0f, 0.3f, 0.8f, EnumParticleModel.Quad)
                {
                    WindAffected = false,
                    OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -80f)
                });
            }
        }
    }
}
