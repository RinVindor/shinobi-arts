using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// The real shape of tree blocks. The game's own logs and branchy leaves are full cubes, but a tree mod can grow
    /// slim or sloping branches that fill only part of their block, and that change shape with the branches next to them.
    /// </summary>
    public static class LimbShape
    {
        /// <summary>Half the width and the full height of a standing player.</summary>
        public const double BodyHalfWidth = 0.3;
        public const double BodyHeight = 1.85;
        /// <summary>Touching is not overlapping.</summary>
        const double Slack = 0.005;
        /// <summary>How far under the feet a block still counts as stood on.</summary>
        const double FootReach = 0.05;

        /// <summary>A block that grew as part of a tree and can be stood on or leapt through: a log, a branch or leaves.</summary>
        public static bool IsNatural(Block block) => PlantCutting.IsNaturalLog(block) || PlantCutting.IsNaturalLeaves(block);

        /// <summary>True when the solid part of a block is anything but one full cube.</summary>
        public static bool IsPartial(Cuboidf[] boxes)
        {
            if (boxes == null || boxes.Length == 0) return false;
            if (boxes.Length > 1) return true;
            Cuboidf only = boxes[0];
            return only.X1 > 0 || only.Y1 > 0 || only.Z1 > 0 || only.X2 < 1 || only.Y2 < 1 || only.Z2 < 1;
        }

        /// <summary>
        /// The height within its block at which a player over the middle of these boxes stands, or a negative number when
        /// the wood there is thinner than <paramref name="minWidth"/>.
        /// </summary>
        public static double StandingHeight(Cuboidf[] boxes, double minWidth)
        {
            double top = -1;
            bool wideEnough = false;
            foreach (Cuboidf box in boxes)
            {
                if (!Overlaps(box.X1, box.X2, 0.5, BodyHalfWidth) || !Overlaps(box.Z1, box.Z2, 0.5, BodyHalfWidth)) continue;
                top = Math.Max(top, box.Y2);
                wideEnough |= Math.Min(box.X2 - box.X1, box.Z2 - box.Z1) >= minWidth;
            }
            return wideEnough ? top : -1;
        }

        /// <summary>
        /// True when the wood stays in the middle of its block, away from all four sides: a branch that only goes up or
        /// down, with nothing to walk along.
        /// </summary>
        public static bool IsUpright(Cuboidf[] boxes)
        {
            foreach (Cuboidf box in boxes)
            {
                if (box.X1 <= Slack || box.Z1 <= Slack || box.X2 >= 1 - Slack || box.Z2 >= 1 - Slack) return false;
            }
            return true;
        }

        /// <summary>True when a body with its feet here would be partly inside these boxes of the block at x, y, z.</summary>
        public static bool Touches(Cuboidf[] boxes, int x, int y, int z, Vec3d feet, double halfWidth, double bottom, double top)
        {
            if (boxes == null) return false;
            foreach (Cuboidf box in boxes)
            {
                if (Overlaps(x + box.X1, x + box.X2, feet.X, halfWidth) && Overlaps(z + box.Z1, z + box.Z2, feet.Z, halfWidth)
                    && y + box.Y2 > feet.Y + bottom + Slack && y + box.Y1 < feet.Y + top - Slack) return true;
            }
            return false;
        }

        static bool Overlaps(double from, double to, double middle, double half) => to > middle - half + Slack && from < middle + half - Slack;

        /// <summary>
        /// True when a player with the feet here stands on part of a tree. On a slim branch the middle of the body can be
        /// beside the wood, so everything under the feet is looked at.
        /// </summary>
        public static bool IsUnderFeet(IBlockAccessor blocks, Vec3d feet, int dimension)
        {
            var at = new BlockPos(dimension);
            for (int x = (int)Math.Floor(feet.X - BodyHalfWidth); x <= (int)Math.Floor(feet.X + BodyHalfWidth); x++)
            {
                for (int z = (int)Math.Floor(feet.Z - BodyHalfWidth); z <= (int)Math.Floor(feet.Z + BodyHalfWidth); z++)
                {
                    at.Set(x, (int)Math.Floor(feet.Y - FootReach), z);
                    Block block = blocks.GetBlock(at);
                    if (IsNatural(block) && Touches(block.GetCollisionBoxes(blocks, at), at.X, at.Y, at.Z, feet, BodyHalfWidth, -FootReach - Slack, 0)) return true;
                }
            }
            return false;
        }
    }
}
