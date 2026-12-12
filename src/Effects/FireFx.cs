using System;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Fire bolt look for <see cref="JutsuFxSystem"/>: a spinning fireball with a hot core, a trail of soft flame licks
    /// that rise and cool from yellow to deep red, dark smoke and drifting embers; a bloom of flame, a shock ring and
    /// smoke on impact.
    /// </summary>
    public static class FireFx
    {
        const float FlameSpacing = 0.09f;

        /// <summary>Sprites along the path the bolt moved this frame.</summary>
        public static void Emit(JutsuFxSystem fx, JutsuFxSystem.Trail t, Vec3d from, Vec3d to, float dt)
        {
            Vec3d move = to - from;
            float dist = (float)move.Length();
            Vec3d dir = dist > 1e-4 ? move / dist : new Vec3d(0, 0, 0);
            float spacing = FlameSpacing * (fx.Budget < 0.4f ? 2.5f : 1f);
            t.Carry += dist;
            while (t.Carry >= spacing)
            {
                t.Carry -= spacing;
                double back = dist > 1e-4 ? t.Carry : 0;
                double x = to.X - dir.X * back, y = to.Y - dir.Y * back, z = to.Z - dir.Z * back;
                Flame(fx, x, y, z, dir);
                t.Emitted++;
                if (t.Emitted % 3 == 0) Smoke(fx, x, y, z, 0.35f, 1.1f, fx.Range(0.9f, 1.3f), 0.35f);
                if (fx.Rand.NextDouble() < 0.18) Ember(fx, x, y, z, 1.2f);
            }
            if (dist < 1e-4 && fx.Rand.NextDouble() < dt * 20) Flame(fx, to.X, to.Y, to.Z, dir);
        }

        static void Flame(JutsuFxSystem fx, double x, double y, double z, Vec3d dir)
        {
            var p = fx.Spawn(x + fx.Signed() * 0.07, y + fx.Signed() * 0.07, z + fx.Signed() * 0.07, fx.Range(0.3f, 0.5f));
            if (p == null) return;
            p.Texture = fx.Rand.Next(2) == 0 ? FxTexture.Flame : FxTexture.Flame2;
            p.VelX = (float)-dir.X * 0.6f + fx.Signed() * 0.35f;
            p.VelY = (float)-dir.Y * 0.6f + fx.Signed() * 0.25f + 0.4f;
            p.VelZ = (float)-dir.Z * 0.6f + fx.Signed() * 0.35f;
            p.Gravity = -0.9f;
            p.Drag = 1.5f;
            p.SizeStart = fx.Range(0.42f, 0.58f);
            p.SizeEnd = 0.14f;
            p.Rotation = fx.Signed() * 0.3f;
            p.RotationSpeed = fx.Signed() * 0.8f;
            p.Start.Set(1f, 0.93f, 0.68f, 0.95f);
            p.Middle.Set(1f, 0.5f, 0.1f, 0.75f);
            p.End.Set(0.55f, 0.08f, 0.02f, 0f);
            p.Glow = 200;
        }

        static void Smoke(JutsuFxSystem fx, double x, double y, double z, float sizeStart, float sizeEnd, float life, float alpha)
        {
            var p = fx.Spawn(x + fx.Signed() * 0.1, y + fx.Signed() * 0.1, z + fx.Signed() * 0.1, life);
            if (p == null) return;
            p.Texture = FxTexture.Smoke;
            p.Additive = false;
            p.VelX = fx.Signed() * 0.2f;
            p.VelY = fx.Range(0.1f, 0.4f);
            p.VelZ = fx.Signed() * 0.2f;
            p.Gravity = -0.5f;
            p.Drag = 1f;
            p.SizeStart = sizeStart;
            p.SizeEnd = sizeEnd;
            p.Rotation = fx.Signed() * 3f;
            p.RotationSpeed = fx.Signed() * 0.6f;
            p.FadeIn = 0.25f;
            p.Start.Set(0.13f, 0.11f, 0.1f, alpha);
            p.Middle.Set(0.2f, 0.19f, 0.18f, alpha * 0.8f);
            p.End.Set(0.32f, 0.32f, 0.32f, 0f);
        }

        static void Ember(JutsuFxSystem fx, double x, double y, double z, float speed)
        {
            var p = fx.Spawn(x, y, z, fx.Range(0.5f, 0.9f));
            if (p == null) return;
            p.VelX = fx.Signed() * speed;
            p.VelY = fx.Signed() * speed * 0.6f + 0.6f;
            p.VelZ = fx.Signed() * speed;
            p.Gravity = -0.3f;
            p.Drag = 0.8f;
            p.Stretch = 0.05f;
            p.SizeStart = 0.05f;
            p.SizeEnd = 0.025f;
            p.Start.Set(1f, 0.85f, 0.4f, 1f);
            p.Middle.Set(1f, 0.45f, 0.08f, 0.85f);
            p.End.Set(0.8f, 0.12f, 0f, 0f);
            p.Glow = 255;
        }

        /// <summary>The fireball itself: wide orange glow, two counter-spinning flame layers, white-hot centre.</summary>
        public static void DrawCore(JutsuFxSystem fx, JutsuFxSystem.Trail t)
        {
            Vec3d p = t.Last;
            float flicker = 0.9f + 0.1f * MathF.Sin(t.Age * 31f);
            fx.Billboard(p.X, p.Y, p.Z, 1.5f * flicker, 0, FxTexture.Glow, 1f, 0.42f, 0.08f, 0.5f, 150);
            fx.Billboard(p.X, p.Y, p.Z, 0.62f, t.Age * 9f, FxTexture.Smoke, 1f, 0.55f, 0.12f, 0.9f, 220);
            fx.Billboard(p.X, p.Y, p.Z, 0.5f, -t.Age * 7f + 1.3f, FxTexture.Smoke, 1f, 0.78f, 0.3f, 0.85f, 240);
            fx.Billboard(p.X, p.Y, p.Z, 0.42f * flicker, 0, FxTexture.Glow, 1f, 0.96f, 0.8f, 1f, 255);
        }

        /// <summary>Burst where the bolt ended: flash, flame bloom, shock ring, embers, lingering smoke.</summary>
        public static void Impact(JutsuFxSystem fx, Vec3d at, bool hit)
        {
            float scale = hit ? 1f : 0.8f;
            var flash = fx.Spawn(at.X, at.Y, at.Z, 0.2f);
            if (flash != null)
            {
                flash.SizeStart = 1.2f * scale;
                flash.SizeEnd = 3.2f * scale;
                flash.Start.Set(1f, 0.9f, 0.6f, 1f);
                flash.Middle.Set(1f, 0.55f, 0.15f, 0.6f);
                flash.End.Set(1f, 0.3f, 0.05f, 0f);
                flash.Glow = 255;
            }
            var ring = fx.Spawn(at.X, at.Y, at.Z, 0.32f);
            if (ring != null)
            {
                ring.Texture = FxTexture.Ring;
                ring.SizeStart = 0.4f;
                ring.SizeEnd = 2.6f * scale;
                ring.Start.Set(1f, 0.75f, 0.35f, 0.8f);
                ring.Middle.Set(1f, 0.45f, 0.1f, 0.45f);
                ring.End.Set(0.8f, 0.2f, 0.05f, 0f);
                ring.Glow = 200;
            }
            int flames = hit ? 18 : 13;
            for (int i = 0; i < flames; i++)
            {
                var p = fx.Spawn(at.X, at.Y, at.Z, fx.Range(0.35f, 0.65f));
                if (p == null) break;
                var dir = new Vec3d(fx.Signed(), fx.Signed() * 0.7 + 0.25, fx.Signed()).Normalize();
                float speed = fx.Range(2f, 4.2f) * scale;
                p.Texture = fx.Rand.Next(2) == 0 ? FxTexture.Flame : FxTexture.Flame2;
                p.VelX = (float)dir.X * speed;
                p.VelY = (float)dir.Y * speed;
                p.VelZ = (float)dir.Z * speed;
                p.Drag = 4f;
                p.Gravity = -1.2f;
                p.SizeStart = 0.45f;
                p.SizeEnd = fx.Range(0.7f, 1f) * scale;
                p.Rotation = fx.Signed() * 0.4f;
                p.Start.Set(1f, 0.92f, 0.65f, 0.95f);
                p.Middle.Set(1f, 0.48f, 0.1f, 0.7f);
                p.End.Set(0.5f, 0.07f, 0.02f, 0f);
                p.Glow = 220;
            }
            for (int i = 0; i < 16; i++) Ember(fx, at.X, at.Y, at.Z, 3.5f * scale);
            for (int i = 0; i < 7; i++) Smoke(fx, at.X, at.Y, at.Z, 0.5f, 1.8f * scale, fx.Range(1.5f, 2.3f), 0.45f);
        }
    }
}
