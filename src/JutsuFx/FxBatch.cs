using System.Collections.Generic;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>How one sprite is placed.</summary>
    public enum FxShape
    {
        /// <summary>Faces the camera fully, turned by Roll.</summary>
        Billboard,
        /// <summary>Faces the camera but stays upright (flames).</summary>
        Upright,
        /// <summary>A quad stretched from A to B, turned around that line to face the camera.</summary>
        Streak
    }

    /// <summary>One sprite to draw this frame. Positions are relative to the camera.</summary>
    public struct FxDraw
    {
        public JutsuFxSprite Sprite;
        public FxShape Shape;
        public float Ax, Ay, Az;
        public float Bx, By, Bz;
        /// <summary>Half size for sprites, half width for streaks.</summary>
        public float Size;
        public float Roll;
        public float R, G, B, A;
        /// <summary>Glow strength 0..255 (bloom); 0 for smoke.</summary>
        public int Glow;
    }

    /// <summary>A small 3D model drawn by the effects renderer, such as a thrown shuriken.</summary>
    public struct FxModelDraw
    {
        public FxModel Model;
        /// <summary>Position relative to the camera.</summary>
        public float X, Y, Z;
        /// <summary>Turn around the vertical axis (radians), tilt of the spin plane (radians) and spin within it (radians).</summary>
        public float Yaw, Tilt, Spin;
        public float Scale;
        public float R, G, B;
        public int Glow;
    }

    /// <summary>
    /// The sprites and models effects add each frame. Glowing sprites are drawn full bright with bloom; smoke is lit
    /// like the world around it and drawn under the glowing ones. Models are drawn first, solid.
    /// </summary>
    public sealed class FxBatch
    {
        /// <summary>Default bloom for fire and lightning sprites.</summary>
        public const int DefaultGlow = 200;

        internal readonly List<FxDraw> Glow = new();
        internal readonly List<FxDraw> Smoke = new();
        internal readonly List<FxModelDraw> Models = new();
        Vec3d cam = new();

        internal void Begin(Vec3d cameraPos)
        {
            cam = cameraPos;
            Glow.Clear();
            Smoke.Clear();
            Models.Clear();
        }

        internal int Count => Glow.Count + Smoke.Count + Models.Count;

        /// <summary>A model at <paramref name="at"/>, spinning flat in a plane turned to <paramref name="yaw"/> and tilted by <paramref name="tilt"/>.</summary>
        public void Model(FxModel model, Vec3d at, float yaw, float tilt, float spin, float scale, Vec4f tint, int glow)
        {
            Models.Add(new FxModelDraw
            {
                Model = model,
                X = (float)(at.X - cam.X),
                Y = (float)(at.Y - cam.Y),
                Z = (float)(at.Z - cam.Z),
                Yaw = yaw,
                Tilt = tilt,
                Spin = spin,
                Scale = scale,
                R = tint.R,
                G = tint.G,
                B = tint.B,
                Glow = glow
            });
        }

        /// <summary>A camera-facing sprite. <paramref name="size"/> is half its width in blocks.</summary>
        public void Sprite(JutsuFxSprite sprite, Vec3d at, float size, Vec4f tint, float alpha, float roll = 0f, int glow = DefaultGlow)
            => Add(sprite, FxShape.Billboard, at, at, size, roll, tint, alpha, glow);

        /// <summary>A camera-facing sprite that stays upright, for flames.</summary>
        public void Upright(JutsuFxSprite sprite, Vec3d at, float size, Vec4f tint, float alpha, int glow = DefaultGlow)
            => Add(sprite, FxShape.Upright, at, at, size, 0f, tint, alpha, glow);

        /// <summary>A sprite stretched from <paramref name="from"/> to <paramref name="to"/>, <paramref name="width"/> blocks wide.</summary>
        public void Streak(JutsuFxSprite sprite, Vec3d from, Vec3d to, float width, Vec4f tint, float alpha, int glow = DefaultGlow)
            => Add(sprite, FxShape.Streak, from, to, width * 0.5f, 0f, tint, alpha, glow);

        void Add(JutsuFxSprite sprite, FxShape shape, Vec3d a, Vec3d b, float size, float roll, Vec4f tint, float alpha, int glow)
        {
            if (alpha <= 0.01f || size <= 0.001f) return;
            var draw = new FxDraw
            {
                Sprite = sprite,
                Shape = shape,
                Ax = (float)(a.X - cam.X),
                Ay = (float)(a.Y - cam.Y),
                Az = (float)(a.Z - cam.Z),
                Bx = (float)(b.X - cam.X),
                By = (float)(b.Y - cam.Y),
                Bz = (float)(b.Z - cam.Z),
                Size = size,
                Roll = roll,
                R = tint.R,
                G = tint.G,
                B = tint.B,
                A = tint.A * GameMath.Clamp(alpha, 0f, 1f),
                Glow = sprite == JutsuFxSprite.Smoke ? 0 : glow
            };
            if (sprite == JutsuFxSprite.Smoke) Smoke.Add(draw);
            else Glow.Add(draw);
        }
    }
}
