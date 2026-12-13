using System;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Server: turns soil into farmland the way the vanilla hoe does (<c>ItemHoe.DoTill</c>): soil of any fertility
    /// becomes <c>farmland-dry-&lt;fertility&gt;</c> and keeps the soil's own nutrient data, and plants growing on it
    /// (tall grass) are cleared with their drops. Can also give spent farmland back some of its nutrients, never above
    /// what that soil holds naturally (<see cref="BlockEntitySoilNutrition.OriginalFertility"/>).
    /// Land claims are respected.
    /// </summary>
    public static class SoilTilling
    {
        /// <summary>Result of one tilling pass.</summary>
        public readonly struct Result
        {
            public readonly int Tilled;
            public readonly int Restored;
            public readonly int Denied;

            public Result(int tilled, int restored, int denied)
            {
                Tilled = tilled;
                Restored = restored;
                Denied = denied;
            }
        }

        /// <summary>
        /// Tills a square of <paramref name="radius"/> blocks around <paramref name="center"/> (the ground block aimed at;
        /// the surface is looked for one block up or down from it). With <paramref name="nutrients"/> above 0, farmland
        /// in the square also gets that many nutrient points back.
        /// </summary>
        public static Result Around(IWorldAccessor world, IPlayer player, BlockPos center, int radius, float nutrients)
        {
            if (world.Side != EnumAppSide.Server) return default;
            var ba = world.BlockAccessor;
            int tilled = 0, restored = 0, denied = 0;
            var pos = new BlockPos(0, 0, 0, center.dimension);
            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dz = -radius; dz <= radius; dz++)
                {
                    for (int dy = 1; dy >= -1; dy--)
                    {
                        pos.Set(center.X + dx, center.Y + dy, center.Z + dz);
                        Block block = ba.GetBlock(pos);
                        bool soil = IsSoil(block);
                        bool farmland = ba.GetBlockEntity(pos) is BlockEntityFarmland;
                        if (!soil && !farmland) continue;
                        if (player != null && !world.Claims.TryAccess(player, pos, EnumBlockAccessFlags.BuildOrBreak)) { denied++; break; }
                        if (soil && Till(world, ba, player, pos, block)) tilled++;
                        if (nutrients > 0 && ba.GetBlockEntity(pos) is BlockEntityFarmland land && Restore(land, nutrients)) restored++;
                        break;
                    }
                }
            }
            if (tilled > 0)
            {
                world.PlaySoundAt(new AssetLocation("game", "sounds/block/dirt1"), center.X + 0.5, center.Y + 1, center.Z + 0.5, null, true, 16, 1f);
            }
            return new Result(tilled, restored, denied);
        }

        static bool IsSoil(Block block) => block?.Code != null && block.Code.Path.StartsWith("soil");

        static bool Till(IWorldAccessor world, IBlockAccessor ba, IPlayer player, BlockPos pos, Block soil)
        {
            // Only ground with open air or a plant above it, like a hoe.
            var above = pos.UpCopy();
            Block over = ba.GetBlock(above);
            if (over.BlockId != 0)
            {
                if (over.Replaceable < 6000) return false;
                ba.BreakBlock(above, player);
            }
            string fertility = soil.LastCodePart(1);
            Block farmland = world.GetBlock(new AssetLocation("game", "farmland-dry-" + fertility));
            if (farmland == null) return false;
            TreeAttribute soilData = null;
            if (ba.GetBlockEntity(pos) is BlockEntitySoilNutrition oldSoil)
            {
                soilData = new TreeAttribute();
                oldSoil.ToTreeAttributes(soilData);
            }
            ba.SetBlock(farmland.BlockId, pos);
            if (ba.GetBlockEntity(pos) is BlockEntityFarmland created) created.OnCreatedFromSoil(soil, soilData);
            ba.MarkBlockDirty(pos);
            return true;
        }

        /// <summary>Adds up to <paramref name="points"/> to each nutrient (N, P, K) that is below the soil's natural level.</summary>
        static bool Restore(BlockEntitySoilNutrition land, float points)
        {
            float[] now = land.Nutrients;
            int[] natural = land.OriginalFertility;
            if (now == null || natural == null) return false;
            bool changed = false;
            for (int i = 0; i < Math.Min(now.Length, natural.Length); i++)
            {
                if (now[i] >= natural[i]) continue;
                now[i] = Math.Min(natural[i], now[i] + points);
                changed = true;
            }
            if (changed) land.MarkDirty(true);
            return changed;
        }
    }
}
