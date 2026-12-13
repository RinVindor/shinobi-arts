using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Server: water jutsu put out fires they reach, the way rain does, and water what they land on. Fire blocks
    /// (forest and grass fires) go out and are removed, burning block entities stop burning, lit torches go out,
    /// firepits and forges are doused through the game's own cooling hook (<see cref="ITemperatureSensitive.CoolNow"/>,
    /// the call rain and water buckets use), and burning coal piles are extinguished.
    /// With <see cref="ShinobiConfig.WaterJutsuQuenches"/> on, hot metal is cooled the same way wherever it sits
    /// (work items on an anvil, casts in ingot and tool molds, ingots on the ground).
    /// With <see cref="ShinobiConfig.WaterJutsuWatersFarmland"/> on, farmland is watered like with a watering can
    /// (<see cref="BlockEntitySoilNutrition.WaterFarmland(float, bool)"/>).
    /// </summary>
    public static class WaterDouse
    {
        /// <summary>Cooling passed to <see cref="ITemperatureSensitive.CoolNow"/>: what the game uses for a block standing in water.</summary>
        const float CoolAmount = 25f;

        /// <summary>
        /// Puts out every fire within <paramref name="radius"/> blocks of <paramref name="center"/>, quenches hot metal
        /// and waters farmland there. Watering and quenching respect <paramref name="player"/>'s land claims.
        /// Returns how many fires were put out.
        /// </summary>
        public static int Around(IWorldAccessor world, Vec3d center, float radius, IPlayer player = null)
        {
            if (world.Side != EnumAppSide.Server || radius <= 0) return 0;
            var cfg = world.Api.ModLoader.GetModSystem<ChakraSystem>()?.Config;
            bool quench = cfg?.WaterJutsuQuenches ?? false;
            float watering = cfg != null && cfg.WaterJutsuWatersFarmland ? cfg.WaterJutsuFarmlandWatering : 0f;
            var ba = world.BlockAccessor;
            int r = (int)Math.Ceiling(radius);
            double r2 = radius * radius;
            int cx = (int)Math.Floor(center.X), cy = (int)Math.Floor(center.Y), cz = (int)Math.Floor(center.Z);
            var pos = new BlockPos(0, 0, 0, 0);
            int doused = 0;
            bool sizzled = false;
            for (int dx = -r; dx <= r; dx++)
            {
                for (int dy = -r; dy <= r; dy++)
                {
                    for (int dz = -r; dz <= r; dz++)
                    {
                        if (dx * dx + dy * dy + dz * dz > r2) continue;
                        pos.Set(cx + dx, cy + dy, cz + dz);
                        if (DouseAt(world, ba, pos)) doused++;
                        if (quench && QuenchAt(world, ba, pos, player)) sizzled = true;
                        if (watering > 0) WaterAt(world, ba, pos, player, watering);
                    }
                }
            }
            if (doused > 0 || sizzled) world.PlaySoundAt(new AssetLocation("game", "sounds/effect/extinguish"), center.X, center.Y, center.Z, null, true, 16, 1f);
            return doused;
        }

        static bool DouseAt(IWorldAccessor world, IBlockAccessor ba, BlockPos pos)
        {
            Block block = ba.GetBlock(pos);
            if (block == null || block.BlockId == 0) return false;
            bool doused = false;
            var be = ba.GetBlockEntity(pos);

            var burning = be?.GetBehavior<BEBehaviorBurning>();
            if (burning != null && burning.IsBurning)
            {
                burning.KillFire(false);
                doused = true;
            }
            if (block.Code?.Path == "fire")
            {
                ba.SetBlock(0, pos);
                return true;
            }
            if (be is BlockEntityCoalPile pile && pile.IsBurning)
            {
                pile.Extinguish();
                doused = true;
            }
            if (be is BlockEntityGroundStorage stored && stored.IsBurning)
            {
                stored.Extinguish();
                doused = true;
            }
            // Firepits, forges and torches: the game's cooling hook, called with the strength it uses for blocks
            // standing in water. It also cools a hot work item on a forge, as water would.
            bool lit = be switch
            {
                BlockEntityFirepit firepit => firepit.IsBurning,
                BlockEntityForge forge => forge.IsBurning,
                BlockEntityTorch => block.Variant?["state"] == "lit",
                _ => false
            };
            if (lit && be is ITemperatureSensitive hot)
            {
                hot.CoolNow(CoolAmount, (slot, at, temperature, sizzle) => ITemperatureSensitive.CoolStack(world.Api, slot, at, CoolAmount, temperature, sizzle));
                doused = true;
            }
            else if (be == null && block.Variant?["state"] == "lit" && block.Code.Path.StartsWith("torch"))
            {
                // A lit torch without its block entity: swap straight to the extinct variant.
                Block extinct = world.GetBlock(block.CodeWithVariant("state", "extinct"));
                if (extinct != null)
                {
                    ba.ExchangeBlock(extinct.BlockId, pos);
                    doused = true;
                }
            }
            return doused;
        }

        /// <summary>Cools hot metal in any block that holds it (anvil, molds, ground storage, an unlit forge). True when something was hot.</summary>
        static bool QuenchAt(IWorldAccessor world, IBlockAccessor ba, BlockPos pos, IPlayer player)
        {
            if (ba.GetBlockEntity(pos) is not ITemperatureSensitive hot || !hot.IsHot) return false;
            if (player != null && !world.Claims.TryAccess(player, pos, EnumBlockAccessFlags.Use)) return false;
            hot.CoolNow(CoolAmount, (slot, at, temperature, sizzle) => ITemperatureSensitive.CoolStack(world.Api, slot, at, CoolAmount, temperature, sizzle));
            return true;
        }

        static void WaterAt(IWorldAccessor world, IBlockAccessor ba, BlockPos pos, IPlayer player, float seconds)
        {
            if (ba.GetBlockEntity(pos) is not BlockEntityFarmland farmland) return;
            if (player != null && !world.Claims.TryAccess(player, pos, EnumBlockAccessFlags.Use)) return;
            farmland.WaterFarmland(seconds, false);
        }
    }
}
