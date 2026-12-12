using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// One textured sprite of the jutsu effects renderer. It always faces the camera; with <see cref="Stretch"/> set
    /// it is drawn as a streak along its velocity instead. Colour (rgb + alpha) goes from <see cref="Start"/> through
    /// <see cref="Middle"/> to <see cref="End"/> over its life.
    /// </summary>
    public class FxParticle
    {
        public double X, Y, Z;
        public float VelX, VelY, VelZ;
        public float Age, Life;
        public float SizeStart, SizeEnd;
        public float Rotation, RotationSpeed;
        /// <summary>Blocks per second squared pulling down; negative rises (flames, smoke).</summary>
        public float Gravity;
        /// <summary>Share of its speed lost per second.</summary>
        public float Drag;
        /// <summary>When above 0, drawn as a streak from its position back along its velocity for this many seconds.</summary>
        public float Stretch;
        /// <summary>Share of its life spent fading in.</summary>
        public float FadeIn;
        public readonly Vec4f Start = new Vec4f(), Middle = new Vec4f(), End = new Vec4f();
        public FxTexture Texture;
        /// <summary>Adds light (fire, lightning) instead of covering what is behind it (smoke).</summary>
        public bool Additive;
        /// <summary>Bloom strength, 0..255.</summary>
        public int Glow;

        public void Reset()
        {
            VelX = VelY = VelZ = 0;
            Age = 0;
            Rotation = RotationSpeed = Gravity = Drag = Stretch = FadeIn = 0;
            Additive = true;
            Glow = 0;
            Texture = FxTexture.Glow;
        }

        /// <summary>Sets one colour for start, middle and end.</summary>
        public FxParticle Colors(float r, float g, float b, float a)
        {
            Start.Set(r, g, b, a);
            Middle.Set(r, g, b, a);
            End.Set(r, g, b, 0);
            return this;
        }
    }
}
