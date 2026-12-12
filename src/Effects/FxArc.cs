using System.Collections.Generic;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// A jagged electric arc between two points with a few side forks. Its shape is redrawn at random every
    /// <see cref="Refresh"/> seconds so it crackles; it is drawn as a wide soft halo with a thin bright core.
    /// </summary>
    public class FxArc
    {
        public readonly Vec3d From = new Vec3d(), To = new Vec3d();
        public float Age, Life;
        public float Width = 0.06f;
        /// <summary>Largest sideways kink, as a share of each piece's length.</summary>
        public float Jag = 0.22f;
        /// <summary>Times each piece is split in two (4 = 16 pieces).</summary>
        public int Depth = 4;
        public int Forks = 2;
        public float Refresh = 0.05f;
        public float SinceRefresh = 1f;
        /// <summary>Random brightness of the current shape (flicker).</summary>
        public float Flicker = 1f;
        public readonly Vec4f Core = new Vec4f(1f, 1f, 1f, 1f);
        public readonly Vec4f Halo = new Vec4f(0.45f, 0.6f, 1f, 0.5f);
        /// <summary>Pairs of points (start, end) of every piece, with its width share in <see cref="Widths"/>.</summary>
        public readonly List<Vec3d> Pieces = new();
        public readonly List<float> Widths = new();
    }
}
