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
        Streak,
        /// <summary>Lying flat (horizontal), turned around the vertical by Roll: pools and ripples on the ground.</summary>
        Flat,
        /// <summary>
        /// In its own plane at A, facing along the normal N, with the top of the sprite pointing from A towards B:
        /// wind blades and swirl rings turned any way in the world.
        /// </summary>
        Plane
    }

    /// <summary>One sprite to draw this frame. Positions are relative to the camera.</summary>
    public struct FxDraw
    {
        public JutsuFxSprite Sprite;
        public FxShape Shape;
        public float Ax, Ay, Az;
        public float Bx, By, Bz;
        /// <summary>Plane only: unit normal of the sprite's plane.</summary>
        public float Nx, Ny, Nz;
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
        /// <summary>When above 0, draw this block (a small chunk of it, centred) instead of <see cref="Model"/>.</summary>
        public int BlockId;
        /// <summary>Stretch along the model's own up axis (tall rock spires); 0 means none.</summary>
        public float Tall;
        /// <summary>When set, the whole model matrix (camera-relative), used as is instead of position, turns and scale.</summary>
        public float[] Matrix;
        /// <summary>Position relative to the camera.</summary>
        public float X, Y, Z;
        /// <summary>Turn around the vertical axis (radians), tilt of the spin plane (radians) and spin within it (radians).</summary>
        public float Yaw, Tilt, Spin;
        public float Scale;
        public float R, G, B, A;
        public int Glow;
    }

    /// <summary>
    /// The sprites and models effects add each frame. Glowing sprites are drawn full bright with bloom; lit sprites
    /// (smoke, water) take the light of the world around them and are drawn under the glowing ones. Models are drawn
    /// first.
    /// </summary>
    public sealed class FxBatch
    {
        /// <summary>Default bloom for fire and lightning sprites.</summary>
        public const int DefaultGlow = 200;

        internal readonly List<FxDraw> Glow = new();
        internal readonly List<FxDraw> Lit = new();
        internal readonly List<FxModelDraw> Models = new();
        Vec3d cam = new();

        internal void Begin(Vec3d cameraPos)
        {
            cam = cameraPos;
            Glow.Clear();
            Lit.Clear();
            Models.Clear();
        }

        internal int Count => Glow.Count + Lit.Count + Models.Count;

        /// <summary>A model at <paramref name="at"/>, spinning flat in a plane turned to <paramref name="yaw"/> and tilted by <paramref name="tilt"/>.</summary>
        public void Model(FxModel model, Vec3d at, float yaw, float tilt, float spin, float scale, Vec4f tint, int glow, float alpha = 1f)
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
                A = GameMath.Clamp(alpha, 0f, 1f),
                Glow = glow
            });
        }

        /// <summary>
        /// A block drawn as a tumbling chunk (rocks and clods of earth): the block <paramref name="blockId"/>, centred on
        /// <paramref name="at"/>, turned by yaw, tilt and spin and shrunk to <paramref name="scale"/> blocks across.
        /// </summary>
        public void Chunk(int blockId, Vec3d at, float yaw, float tilt, float spin, float scale, Vec4f tint, float alpha = 1f, float tall = 1f)
        {
            if (blockId <= 0 || scale <= 0.001f || alpha <= 0.01f) return;
            Models.Add(new FxModelDraw
            {
                BlockId = blockId,
                Tall = tall,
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
                A = GameMath.Clamp(alpha, 0f, 1f)
            });
        }

        /// <summary>
        /// A block drawn with a ready-made camera-relative model matrix that maps the 0..1 block cube where it should
        /// go (Earth Shield's stone over each part of a body).
        /// </summary>
        public void BlockWithMatrix(int blockId, float[] matrix, Vec4f tint, float alpha = 1f)
        {
            if (blockId <= 0 || matrix == null || alpha <= 0.01f) return;
            Models.Add(new FxModelDraw { BlockId = blockId, Matrix = matrix, Scale = 1f, R = tint.R, G = tint.G, B = tint.B, A = GameMath.Clamp(alpha, 0f, 1f) });
        }

        /// <summary>A camera-facing sprite. <paramref name="size"/> is half its width in blocks.</summary>
        public void Sprite(JutsuFxSprite sprite, Vec3d at, float size, Vec4f tint, float alpha, float roll = 0f, int glow = DefaultGlow)
            => Add(sprite, FxShape.Billboard, at, at, size, roll, tint, alpha, glow, false);

        /// <summary>A camera-facing sprite lit like the world (water, spray), with a little <paramref name="glow"/>.</summary>
        public void LitSprite(JutsuFxSprite sprite, Vec3d at, float size, Vec4f tint, float alpha, float roll = 0f, int glow = 0)
            => Add(sprite, FxShape.Billboard, at, at, size, roll, tint, alpha, glow, true);

        /// <summary>An upright sprite lit like the world (splashes).</summary>
        public void LitUpright(JutsuFxSprite sprite, Vec3d at, float size, Vec4f tint, float alpha, int glow = 0)
            => Add(sprite, FxShape.Upright, at, at, size, 0f, tint, alpha, glow, true);

        /// <summary>A stretched sprite lit like the world (jets and needles of water).</summary>
        public void LitStreak(JutsuFxSprite sprite, Vec3d from, Vec3d to, float width, Vec4f tint, float alpha, int glow = 0)
            => Add(sprite, FxShape.Streak, from, to, width * 0.5f, 0f, tint, alpha, glow, true);

        /// <summary>A sprite lying flat on the ground (pools, ripples), lit like the world. <paramref name="size"/> is its radius.</summary>
        public void Flat(JutsuFxSprite sprite, Vec3d at, float size, Vec4f tint, float alpha, float roll = 0f, int glow = 0)
            => Add(sprite, FxShape.Flat, at, at, size, roll, tint, alpha, glow, true);

        /// <summary>
        /// A sprite lying in the plane through <paramref name="at"/> with unit normal <paramref name="normal"/>, its top
        /// pointing along <paramref name="forward"/> (moved into the plane), lit like the world. <paramref name="size"/> is half its width.
        /// </summary>
        public void LitPlane(JutsuFxSprite sprite, Vec3d at, Vec3d forward, Vec3d normal, float size, Vec4f tint, float alpha, int glow = 0)
        {
            if (alpha <= 0.01f || size <= 0.001f) return;
            Lit.Add(new FxDraw
            {
                Sprite = sprite,
                Shape = FxShape.Plane,
                Ax = (float)(at.X - cam.X),
                Ay = (float)(at.Y - cam.Y),
                Az = (float)(at.Z - cam.Z),
                Bx = (float)(at.X + forward.X - cam.X),
                By = (float)(at.Y + forward.Y - cam.Y),
                Bz = (float)(at.Z + forward.Z - cam.Z),
                Nx = (float)normal.X,
                Ny = (float)normal.Y,
                Nz = (float)normal.Z,
                Size = size,
                R = tint.R,
                G = tint.G,
                B = tint.B,
                A = tint.A * GameMath.Clamp(alpha, 0f, 1f),
                Glow = glow
            });
        }

        /// <summary>A camera-facing sprite that stays upright, for flames.</summary>
        public void Upright(JutsuFxSprite sprite, Vec3d at, float size, Vec4f tint, float alpha, int glow = DefaultGlow)
            => Add(sprite, FxShape.Upright, at, at, size, 0f, tint, alpha, glow, false);

        /// <summary>A sprite stretched from <paramref name="from"/> to <paramref name="to"/>, <paramref name="width"/> blocks wide.</summary>
        public void Streak(JutsuFxSprite sprite, Vec3d from, Vec3d to, float width, Vec4f tint, float alpha, int glow = DefaultGlow)
            => Add(sprite, FxShape.Streak, from, to, width * 0.5f, 0f, tint, alpha, glow, false);

        void Add(JutsuFxSprite sprite, FxShape shape, Vec3d a, Vec3d b, float size, float roll, Vec4f tint, float alpha, int glow, bool lit)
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
            if (lit || sprite == JutsuFxSprite.Smoke) Lit.Add(draw);
            else Glow.Add(draw);
        }
    }
}
