using System;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Lightning bolt look for <see cref="JutsuFxSystem"/>: a white-hot orb in a blue halo dragging a jagged arc
    /// along the path it just flew, with crackling side forks and sparks; a flash, a shock ring and arcs lashing
    /// out on impact; a crackling arc between targets for chain hits.
    /// </summary>
    public static class LightningFx
    {
        /// <summary>How far back (seconds of flight) the trailing arc reaches.</summary>
        const float TrailSeconds = 0.16f;

        public static void Emit(JutsuFxSystem fx, JutsuFxSystem.Trail t, Vec3d from, Vec3d to, float dt)
        {
            t.History.Add(to.Clone());
            int keep = Math.Max(2, (int)(TrailSeconds / Math.Max(0.005f, dt)));
            while (t.History.Count > keep) t.History.RemoveAt(0);

            if (t.Arc == null)
            {
                t.Arc = new FxArc { Life = float.MaxValue, Width = 0.055f, Jag = 0.2f, Depth = 4, Forks = 2, Refresh = 0.045f };
            }
            t.Arc.From.Set(t.History[0]);
            t.Arc.To.Set(to);
            fx.StepArc(t.Arc, dt);

            int sparks = fx.Budget < 0.4f ? 0 : fx.Rand.Next(3);
            for (int i = 0; i < sparks; i++) Spark(fx, to.X, to.Y, to.Z, 3f);
        }

        static void Spark(JutsuFxSystem fx, double x, double y, double z, float speed)
        {
            var p = fx.Spawn(x, y, z, fx.Range(0.15f, 0.35f));
            if (p == null) return;
            p.VelX = fx.Signed() * speed;
            p.VelY = fx.Signed() * speed;
            p.VelZ = fx.Signed() * speed;
            p.Gravity = 6f;
            p.Drag = 1.5f;
            p.Stretch = 0.035f;
            p.SizeStart = 0.05f;
            p.SizeEnd = 0.02f;
            p.Start.Set(1f, 1f, 1f, 1f);
            p.Middle.Set(0.7f, 0.82f, 1f, 0.9f);
            p.End.Set(0.4f, 0.55f, 1f, 0f);
            p.Glow = 255;
        }

        /// <summary>The orb: blue halo, flickering white centre, and the trailing arc.</summary>
        public static void DrawCore(JutsuFxSystem fx, JutsuFxSystem.Trail t)
        {
            Vec3d p = t.Last;
            float flicker = fx.Range(0.75f, 1f);
            if (t.Arc != null) fx.DrawArc(t.Arc, Math.Min(1f, t.Age * 12f));
            fx.Billboard(p.X, p.Y, p.Z, 1.5f * flicker, 0, FxTexture.Glow, 0.4f, 0.55f, 1f, 0.55f, 160);
            fx.Billboard(p.X, p.Y, p.Z, 0.55f * flicker, 0, FxTexture.Glow, 0.8f, 0.88f, 1f, 0.9f, 255);
            fx.Billboard(p.X, p.Y, p.Z, 0.28f, 0, FxTexture.Glow, 1f, 1f, 1f, 1f, 255);
        }

        /// <summary>Flash, shock ring, arcs lashing out in all directions and a spray of sparks.</summary>
        public static void Impact(JutsuFxSystem fx, Vec3d at, bool hit)
        {
            float scale = hit ? 1f : 0.8f;
            var flash = fx.Spawn(at.X, at.Y, at.Z, 0.16f);
            if (flash != null)
            {
                flash.SizeStart = 1.6f * scale;
                flash.SizeEnd = 3.4f * scale;
                flash.Start.Set(1f, 1f, 1f, 1f);
                flash.Middle.Set(0.7f, 0.8f, 1f, 0.6f);
                flash.End.Set(0.4f, 0.5f, 1f, 0f);
                flash.Glow = 255;
            }
            var ring = fx.Spawn(at.X, at.Y, at.Z, 0.28f);
            if (ring != null)
            {
                ring.Texture = FxTexture.Ring;
                ring.SizeStart = 0.3f;
                ring.SizeEnd = 2.4f * scale;
                ring.Start.Set(0.85f, 0.92f, 1f, 0.9f);
                ring.Middle.Set(0.5f, 0.65f, 1f, 0.5f);
                ring.End.Set(0.3f, 0.4f, 1f, 0f);
                ring.Glow = 255;
            }
            int lashes = hit ? 7 : 5;
            for (int i = 0; i < lashes; i++)
            {
                var dir = new Vec3d(fx.Signed(), fx.Signed(), fx.Signed()).Normalize();
                var arc = fx.AddArc(at, at + dir * fx.Range(0.9f, 2.2f) * scale, fx.Range(0.18f, 0.32f));
                arc.Width = 0.04f;
                arc.Depth = 3;
                arc.Forks = 1;
                arc.Refresh = 0.04f;
            }
            for (int i = 0; i < 22; i++) Spark(fx, at.X, at.Y, at.Z, 5f * scale);
        }

        /// <summary>Lightning jumping from one target to the next.</summary>
        public static void Chain(JutsuFxSystem fx, Vec3d from, Vec3d to)
        {
            var arc = fx.AddArc(from, to, 0.4f);
            arc.Width = 0.06f;
            arc.Jag = 0.16f;
            arc.Depth = 5;
            arc.Forks = 3;
            arc.Refresh = 0.04f;
            foreach (var end in new[] { from, to })
            {
                var glow = fx.Spawn(end.X, end.Y, end.Z, 0.35f);
                if (glow == null) continue;
                glow.SizeStart = 0.9f;
                glow.SizeEnd = 0.5f;
                glow.Start.Set(0.9f, 0.95f, 1f, 0.9f);
                glow.Middle.Set(0.5f, 0.65f, 1f, 0.6f);
                glow.End.Set(0.4f, 0.5f, 1f, 0f);
                glow.Glow = 255;
                for (int i = 0; i < 6; i++) Spark(fx, end.X, end.Y, end.Z, 3f);
            }
        }
    }
}
