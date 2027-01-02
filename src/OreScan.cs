using System.Collections.Generic;
using System.Threading;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// The look around of Tremorsense: every ore block within range and its glow colour. It reads thousands of blocks, so
    /// it belongs on a background thread.
    /// </summary>
    public static class OreScan
    {
        /// <summary>Glow colour of a block that is no ore.</summary>
        public const int NotOre = 0;

        /// <summary>Finds the ore within a distance of a spot.</summary>
        /// <param name="colorById">The glow colour of every block id, or <see cref="NotOre"/>.</param>
        public static BlockOutlines Around(IBlockAccessor blocks, int[] colorById, BlockPos center, int radius, CancellationToken cancelled)
        {
            var ore = new BlockOutlines();
            BlockPos pos = center.Copy();
            for (int dx = -radius; dx <= radius; dx++)
            {
                cancelled.ThrowIfCancellationRequested();
                for (int dy = -radius; dy <= radius; dy++)
                {
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        if (dx * dx + dy * dy + dz * dz > radius * radius) continue;
                        pos.Set(center.X + dx, center.Y + dy, center.Z + dz);
                        int color = colorById[blocks.GetBlock(pos).Id];
                        if (color == NotOre) continue;
                        ore.Positions.Add(pos.Copy());
                        ore.Colors.Add(color);
                    }
                }
            }
            return ore;
        }

        /// <summary>The glow colour of every block the world knows, by block id.</summary>
        public static int[] ColorsOf(IList<Block> blocks, int alpha)
        {
            var colors = new int[blocks.Count];
            for (int id = 0; id < colors.Length; id++)
            {
                string path = blocks[id]?.Code?.Path ?? "";
                if (blocks[id]?.BlockMaterial != EnumBlockMaterial.Ore && !path.StartsWith("ore-")) continue;
                colors[id] = ColorOf(path, alpha);
                if (colors[id] == NotOre) colors[id] = 1; // a fully clear colour must not read as "no ore"
            }
            return colors;
        }

        /// <summary>A glow colour that hints at what the ore is.</summary>
        static int ColorOf(string path, int alpha)
        {
            (int r, int g, int b) c =
                path.Contains("copper") || path.Contains("malachite") ? (240, 130, 50) :
                path.Contains("cassiterite") ? (200, 200, 210) :
                path.Contains("gold") ? (255, 215, 40) :
                path.Contains("silver") ? (235, 240, 255) :
                path.Contains("galena") ? (110, 120, 150) :
                path.Contains("sphalerite") ? (90, 200, 180) :
                path.Contains("bismuthinite") ? (230, 140, 200) :
                path.Contains("hematite") || path.Contains("limonite") || path.Contains("magnetite") ? (200, 60, 50) :
                path.Contains("pentlandite") ? (180, 220, 80) :
                path.Contains("lignite") || path.Contains("bituminous") || path.Contains("anthracite") || path.Contains("coal") ? (70, 70, 70) :
                path.Contains("quartz") ? (220, 240, 255) :
                path.Contains("sulfur") ? (240, 240, 80) :
                path.Contains("cinnabar") ? (230, 30, 60) :
                path.Contains("lapis") ? (40, 80, 230) :
                path.Contains("olivine") ? (120, 200, 60) :
                (255, 170, 60);
            return ColorUtil.ColorFromRgba(c.r, c.g, c.b, alpha);
        }
    }
}
