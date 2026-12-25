using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// The front of a jutsu that rolls along the ground (ice beasts, avalanches), split into lanes one block apart.
    /// Each lane climbs one block at a time and runs downhill, and ends at anything it can't climb. So a wall stops
    /// the jutsu, a doorway lets part of it through, and a tree trunk shelters only whoever stands right behind it.
    /// </summary>
    public class JutsuLanes
    {
        /// <summary>Most blocks a lane drops in half a block of travel.</summary>
        const int MaxDrop = 2;

        readonly System.Func<int, int, int, bool> solid;
        readonly Vec3d origin, dir;
        readonly double half;
        /// <summary>Block height each lane's front stands at.</summary>
        readonly int[] floor;
        readonly bool[] open;
        /// <summary>How far from the origin each lane got.</summary>
        readonly double[] end;
        double reached;

        /// <param name="solid">Whether something solid fills the block space at (x, y, z).</param>
        /// <param name="origin">The caster's feet.</param>
        /// <param name="dir">Flat unit direction of travel.</param>
        /// <param name="half">Half the width of the front.</param>
        public JutsuLanes(System.Func<int, int, int, bool> solid, Vec3d origin, Vec3d dir, double half)
        {
            this.solid = solid;
            this.origin = origin;
            this.dir = dir;
            this.half = half;
            int count = Math.Max(1, (int)Math.Round(half * 2) + 1);
            floor = new int[count];
            open = new bool[count];
            end = new double[count];
            for (int i = 0; i < count; i++)
            {
                floor[i] = (int)Math.Floor(origin.Y + 0.01);
                open[i] = true;
            }
        }

        /// <summary>Lanes over the world's collision boxes. Low things (a slab, a snow layer) don't count as solid.</summary>
        public JutsuLanes(IWorldAccessor world, int dimension, Vec3d origin, Vec3d dir, double half)
            : this(SolidIn(world.BlockAccessor, dimension), origin, dir, half)
        {
        }

        static System.Func<int, int, int, bool> SolidIn(IBlockAccessor ba, int dimension)
        {
            var pos = new BlockPos(dimension);
            return (x, y, z) =>
            {
                pos.Set(x, y, z);
                var boxes = ba.GetBlock(pos)?.GetCollisionBoxes(ba, pos);
                if (boxes == null) return false;
                foreach (var box in boxes)
                    if (box != null && box.Y1 < 0.6f && box.Y2 > 0.6f) return true;
                return false;
            };
        }

        /// <summary>True while any lane is still moving.</summary>
        public bool AnyOpen => Array.IndexOf(open, true) >= 0;

        /// <summary>Moves the front on to this many blocks from the origin. Returns false once every lane has ended.</summary>
        public bool Advance(double distance)
        {
            while (reached < distance)
            {
                reached = Math.Min(distance, reached + 0.5);
                for (int i = 0; i < open.Length; i++)
                    if (open[i]) StepLane(i);
            }
            return AnyOpen;
        }

        void StepLane(int lane)
        {
            double side = SideOf(lane);
            int x = (int)Math.Floor(origin.X + dir.X * reached - dir.Z * side);
            int z = (int)Math.Floor(origin.Z + dir.Z * reached + dir.X * side);
            int y = floor[lane];
            if (solid(x, y, z)) y++;
            if (solid(x, y, z) || solid(x, y + 1, z))
            {
                open[lane] = false;
                return;
            }
            for (int drop = 0; drop < MaxDrop && !solid(x, y - 1, z); drop++) y--;
            floor[lane] = y;
            end[lane] = reached;
        }

        double SideOf(int lane) => open.Length == 1 ? 0 : -half + lane * (2 * half / (open.Length - 1));

        /// <summary>
        /// Whether the front got (or can still get) to a spot: <paramref name="along"/> blocks from the origin and
        /// <paramref name="side"/> blocks beside its middle, measured along (-dir.Z, dir.X). Half a block of slack
        /// covers someone standing right against the wall.
        /// </summary>
        public bool ReachedAt(double side, double along)
        {
            int lane = open.Length == 1 ? 0 : (int)Math.Round((side + half) / (2 * half) * (open.Length - 1));
            lane = GameMath.Clamp(lane, 0, open.Length - 1);
            return open[lane] || along <= end[lane] + 0.5;
        }
    }
}
