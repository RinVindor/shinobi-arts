using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Server: fire melts snow and ice it reaches. Snow layers go, snow-covered plants and ground lose their snow,
    /// and lake ice turns back into water through the ice block's own break (<see cref="BlockLakeIce"/>, which leaves
    /// still water). Glacier ice and packed snow blocks stay. Land claims are respected for players.
    /// </summary>
    public static class SnowMelt
    {
        /// <summary>Melts snow and ice within <paramref name="radius"/> blocks of <paramref name="center"/>. Returns how many blocks changed.</summary>
        public static int Around(IWorldAccessor world, Vec3d center, float radius, IPlayer player, int maxBlocks = 64)
        {
            if (world.Side != EnumAppSide.Server || radius <= 0 || maxBlocks <= 0) return 0;
            var ba = world.BlockAccessor;
            int r = (int)Math.Ceiling(radius);
            double r2 = radius * radius;
            int cx = (int)Math.Floor(center.X), cy = (int)Math.Floor(center.Y), cz = (int)Math.Floor(center.Z);
            var pos = new BlockPos(0, 0, 0, 0);
            int melted = 0;
            for (int dy = -r; dy <= r && melted < maxBlocks; dy++)
            {
                for (int dx = -r; dx <= r && melted < maxBlocks; dx++)
                {
                    for (int dz = -r; dz <= r && melted < maxBlocks; dz++)
                    {
                        if (dx * dx + dy * dy + dz * dz > r2) continue;
                        pos.Set(cx + dx, cy + dy, cz + dz);
                        if (player != null && !world.Claims.TryAccess(player, pos, EnumBlockAccessFlags.BuildOrBreak)) continue;
                        if (MeltAt(world, ba, pos)) melted++;
                    }
                }
            }
            if (melted > 0) world.PlaySoundAt(new AssetLocation("game", "sounds/effect/extinguish"), center.X, center.Y, center.Z, null, true, 16, 0.5f);
            return melted;
        }

        static bool MeltAt(IWorldAccessor world, IBlockAccessor ba, BlockPos pos)
        {
            // Lake ice sits in the fluid layer.
            Block fluid = ba.GetBlock(pos, BlockLayersAccess.Fluid);
            if (fluid is BlockLakeIce)
            {
                fluid.OnBlockBroken(world, pos.Copy(), null, 0f);
                return true;
            }
            Block block = ba.GetBlock(pos);
            if (block == null || block.BlockId == 0 || block.Code == null) return false;
            if (block.Code.Path.StartsWith("snowlayer"))
            {
                ba.SetBlock(0, pos);
                ba.TriggerNeighbourBlockUpdate(pos);
                return true;
            }
            // Snow-covered plants, ground and leaves: the same block without its snow.
            if (block.snowLevel > 0)
            {
                Block bare = block.GetSnowCoveredVariant(pos, 0f);
                if (bare != null && bare.BlockId != block.BlockId && bare.BlockId != 0)
                {
                    ba.ExchangeBlock(bare.BlockId, pos);
                    return true;
                }
            }
            return false;
        }
    }
}
