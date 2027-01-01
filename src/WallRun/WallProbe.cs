using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>The wall beside a player on one side: how far away it is and which heights of the body it covers.</summary>
    public readonly record struct WallProbe(double Gap, double Bottom, double Top)
    {
        /// <summary>The body must overlap the wall sideways by this much, so a graze past a corner is not a wall.</summary>
        const double SideOverlap = 0.1;

        /// <summary>Boxes a hair inside the body still count as beside it.</summary>
        const double Inside = 0.05;

        /// <summary>
        /// Looks for solid boxes within <paramref name="reach"/> of one side of a body standing at x, y, z. Only boxes at
        /// the height of the body count. Null when there are none.
        /// </summary>
        public static WallProbe? Find(IBlockAccessor blocks, double x, double y, double z, int dimension, Cuboidf body, BlockFacing side, double reach)
        {
            int dx = side.Normali.X, dz = side.Normali.Z;
            double x1 = x + body.X1, x2 = x + body.X2, z1 = z + body.Z1, z2 = z + body.Z2;
            double edge = dx > 0 ? x2 : dx < 0 ? x1 : dz > 0 ? z2 : z1;
            double feet = y + 0.01, head = y + body.Y2;

            // The slab of space beside the body that is searched.
            double sx1 = dx > 0 ? edge - Inside : dx < 0 ? edge - reach : x1 + SideOverlap;
            double sx2 = dx > 0 ? edge + reach : dx < 0 ? edge + Inside : x2 - SideOverlap;
            double sz1 = dz > 0 ? edge - Inside : dz < 0 ? edge - reach : z1 + SideOverlap;
            double sz2 = dz > 0 ? edge + reach : dz < 0 ? edge + Inside : z2 - SideOverlap;

            double gap = double.MaxValue, bottom = double.MaxValue, top = double.MinValue;
            var at = new BlockPos(dimension);
            // One block lower too: fences and similar blocks are taller than the block they stand in.
            for (int by = (int)Math.Floor(feet) - 1; by <= (int)Math.Floor(head); by++)
            {
                for (int bx = (int)Math.Floor(sx1); bx <= (int)Math.Floor(sx2); bx++)
                {
                    for (int bz = (int)Math.Floor(sz1); bz <= (int)Math.Floor(sz2); bz++)
                    {
                        at.Set(bx, by, bz);
                        Cuboidf[] boxes = blocks.GetBlock(at)?.GetCollisionBoxes(blocks, at);
                        if (boxes == null) continue;
                        foreach (Cuboidf box in boxes)
                        {
                            if (box == null || by + box.Y2 <= feet || by + box.Y1 >= head) continue;
                            if (bx + box.X2 <= sx1 || bx + box.X1 >= sx2 || bz + box.Z2 <= sz1 || bz + box.Z1 >= sz2) continue;
                            double face = dx > 0 ? bx + box.X1 - edge : dx < 0 ? edge - bx - box.X2 : dz > 0 ? bz + box.Z1 - edge : edge - bz - box.Z2;
                            // The body is in or past this box already, so it is not a wall on this side.
                            if (face < -Inside) continue;
                            gap = Math.Min(gap, Math.Max(0, face));
                            bottom = Math.Min(bottom, by + box.Y1);
                            top = Math.Max(top, by + box.Y2);
                        }
                    }
                }
            }
            return top == double.MinValue ? null : new WallProbe(gap, bottom, top);
        }
    }
}
