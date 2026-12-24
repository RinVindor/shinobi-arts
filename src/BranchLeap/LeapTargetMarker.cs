using System;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// A ring on the screen over the limb a branch leap would go to. It is drawn on top of the picture, so it shows
    /// through leaves, and only this player sees it. Nothing is registered while there is no limb to mark.
    /// </summary>
    public class LeapTargetMarker : IRenderer
    {
        const int TextureSize = 64;
        const double RingRadius = 24;
        const double RingWidth = 5;
        const double DotRadius = 6;
        const float NearSize = 44;
        const float FarSize = 24;
        const float FarBlocks = 18;
        const double AboveFeet = 0.25;
        const float ScreenDepth = 20;
        /// <summary>Height of one dimension in the game's internal Y.</summary>
        const int DimensionHeight = 32768;

        static readonly Vec4f Ready = new Vec4f(0.45f, 0.9f, 1f, 0.75f);
        static readonly Vec4f Asked = new Vec4f(0.75f, 1f, 1f, 1f);
        static readonly Vec4f NoChakra = new Vec4f(0.6f, 0.6f, 0.6f, 0.6f);

        readonly ICoreClientAPI capi;
        readonly Vec3d spot = new Vec3d();
        Vec4f color = Ready;
        int texture;
        bool registered;

        public LeapTargetMarker(ICoreClientAPI capi) { this.capi = capi; }

        public double RenderOrder => 0.42;
        public int RenderRange => 99;

        public void Show(Vec3d feet, int dimension, bool affordable, bool asked)
        {
            spot.Set(feet.X, feet.Y + dimension * DimensionHeight + AboveFeet, feet.Z);
            color = !affordable ? NoChakra : asked ? Asked : Ready;
            if (registered) return;
            capi.Event.RegisterRenderer(this, EnumRenderStage.Ortho, "shinobiarts-branchleap");
            registered = true;
        }

        public void Hide()
        {
            if (!registered) return;
            capi.Event.UnregisterRenderer(this, EnumRenderStage.Ortho);
            registered = false;
        }

        public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
        {
            IRenderAPI rapi = capi.Render;
            Vec3d screen = MatrixToolsd.Project(spot, rapi.PerspectiveProjectionMat, rapi.PerspectiveViewMat, rapi.FrameWidth, rapi.FrameHeight);
            if (screen.Z < 0) return; // behind the camera
            if (texture == 0) texture = DrawRing();
            float far = GameMath.Clamp((float)screen.Z / FarBlocks, 0, 1);
            float size = GameMath.Lerp(NearSize, FarSize, far) * RuntimeEnv.GUIScale;
            rapi.Render2DTexture(texture, (float)screen.X - size / 2, rapi.FrameHeight - (float)screen.Y - size / 2, size, size, ScreenDepth, color);
        }

        int DrawRing()
        {
            using var surface = new ImageSurface(Format.Argb32, TextureSize, TextureSize);
            using var ctx = new Context(surface);
            const double middle = TextureSize / 2.0;
            // A dark edge keeps the ring readable against bright sky.
            ctx.SetSourceRGBA(0, 0, 0, 0.5);
            ctx.LineWidth = RingWidth + 3;
            ctx.Arc(middle, middle, RingRadius, 0, 2 * Math.PI);
            ctx.Stroke();
            ctx.SetSourceRGBA(1, 1, 1, 1);
            ctx.LineWidth = RingWidth;
            ctx.Arc(middle, middle, RingRadius, 0, 2 * Math.PI);
            ctx.Stroke();
            ctx.Arc(middle, middle, DotRadius, 0, 2 * Math.PI);
            ctx.Fill();
            return capi.Gui.LoadCairoTexture(surface, true);
        }

        public void Dispose()
        {
            Hide();
            if (texture != 0) capi.Gui.DeleteTexture(texture);
            texture = 0;
        }
    }
}
