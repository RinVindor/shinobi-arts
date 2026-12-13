using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Builds a rogue camp out of plain vanilla blocks around a centre point: a cold fire pit, two lean-to shelters
    /// of logs and planks, log seats and a loot chest. A placeholder until camp buildings are made by hand
    /// (then this is replaced by schematics). Built at run time with the normal block accessor, once the area is
    /// loaded, so the chest gets its block entity and contents like any placed chest.
    /// </summary>
    public static class CampBuilder
    {
        /// <summary>Half the camp's width; the camp covers (2 * Radius + 1) blocks square.</summary>
        public const int Radius = 6;

        /// <summary>Why the camp can't be built at this spot, or null when it can.</summary>
        public static string Blocked(ICoreServerAPI sapi, BlockPos center)
        {
            var ba = sapi.World.BlockAccessor;
            var area = new Cuboidi(center.X - Radius, center.Y - 4, center.Z - Radius, center.X + Radius, center.Y + 8, center.Z + Radius);
            foreach (var claim in sapi.WorldManager.LandClaims)
            {
                if (claim?.Areas != null && claim.Areas.Any(a => a.Intersects(area))) return "the land is claimed";
            }
            int regionSize = sapi.WorldManager.RegionSize;
            var region = ba.GetMapRegion(center.X / regionSize, center.Z / regionSize);
            if (region?.GeneratedStructures != null && region.GeneratedStructures.Any(s => s?.Location != null && s.Location.Intersects(area)))
            {
                return "another structure is there";
            }
            var pos = new BlockPos(center.dimension);
            int minY = int.MaxValue, maxY = int.MinValue;
            for (int dx = -Radius; dx <= Radius; dx += 2)
            {
                for (int dz = -Radius; dz <= Radius; dz += 2)
                {
                    pos.Set(center.X + dx, 0, center.Z + dz);
                    int ground = ba.GetTerrainMapheightAt(pos);
                    minY = Math.Min(minY, ground);
                    maxY = Math.Max(maxY, ground);
                    pos.Y = ground + 1;
                    if (ba.GetBlock(pos, BlockLayersAccess.Fluid)?.IsLiquid() == true) return "there is water";
                }
            }
            if (maxY - minY > NpcSystem.Config.CampMaxSlope + 1) return "the ground is too steep";
            return null;
        }

        /// <summary>True when every chunk the camp touches is loaded.</summary>
        public static bool AreaLoaded(ICoreServerAPI sapi, BlockPos center)
        {
            var ba = sapi.World.BlockAccessor;
            var pos = new BlockPos(center.dimension);
            foreach (int dx in new[] { -Radius, Radius })
            {
                foreach (int dz in new[] { -Radius, Radius })
                {
                    pos.Set(center.X + dx, center.Y, center.Z + dz);
                    if (ba.GetChunkAtBlockPos(pos) == null) return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Builds the camp. <paramref name="center"/>.Y is set to the ground height at the centre (the fire pit sits
        /// one above it). Returns false (and builds nothing) when a needed vanilla block is missing.
        /// </summary>
        public static bool Build(ICoreServerAPI sapi, BlockPos center, Random rand)
        {
            var world = sapi.World;
            var ba = world.BlockAccessor;
            Block firepit = Find(world, "game:firepit-extinct", "game:firepit-cold");
            Block post = Find(world, "game:log-placed-pine-ud", "game:log-placed-oak-ud");
            Block seat = Find(world, "game:log-placed-pine-we", "game:log-placed-oak-we");
            Block roof = Find(world, "game:planks-pine-ns", "game:planks-oak-ns");
            Block chest = Find(world, "game:chest-east");
            if (firepit == null || post == null || roof == null || chest == null)
            {
                world.Logger.Warning("[shinobiarts] Rogue camp: a vanilla block is missing (fire pit, log, planks or chest); camp not built.");
                return false;
            }

            var pos = new BlockPos(center.dimension);
            int Ground(int dx, int dz) { pos.Set(center.X + dx, 0, center.Z + dz); return ba.GetTerrainMapheightAt(pos); }
            center.Y = Ground(0, 0);

            // Clear grass, flowers and bushes (not trees or anything solid) so the camp stands in a trampled clearing.
            for (int dx = -Radius; dx <= Radius; dx++)
            {
                for (int dz = -Radius; dz <= Radius; dz++)
                {
                    int ground = Ground(dx, dz);
                    for (int y = ground + 1; y <= ground + 3; y++)
                    {
                        pos.Set(center.X + dx, y, center.Z + dz);
                        var block = ba.GetBlock(pos);
                        if (block != null && block.Id != 0 && block.Replaceable >= 6000 && !block.IsLiquid()) ba.SetBlock(0, pos);
                    }
                }
            }

            Place(ba, pos, firepit, center.X, center.Y + 1, center.Z);
            if (seat != null)
            {
                Place(ba, pos, seat, center.X, Ground(0, 2) + 1, center.Z + 2);
                Place(ba, pos, seat, center.X, Ground(0, -2) + 1, center.Z - 2);
            }
            LeanTo(ba, pos, post, roof, center, -5, -3, -4, Ground);
            LeanTo(ba, pos, post, roof, center, 3, 2, 3, Ground);

            int chestY = Ground(4, -3) + 1;
            Place(ba, pos, chest, center.X + 4, chestY, center.Z - 3);
            var chestPos = new BlockPos(center.X + 4, chestY, center.Z - 3, center.dimension);
            FillChest(sapi, chestPos, chest, rand);
            return true;
        }

        /// <summary>A 3 x 2 shelter: four log posts two blocks high and a plank roof on top, starting at the given corner.</summary>
        static void LeanTo(IBlockAccessor ba, BlockPos pos, Block post, Block roof, BlockPos center, int x0, int z0, int zBack, System.Func<int, int, int> ground)
        {
            int roofY = int.MinValue;
            for (int dx = x0; dx <= x0 + 2; dx++)
            {
                for (int dz = Math.Min(z0, zBack); dz <= Math.Max(z0, zBack); dz++) roofY = Math.Max(roofY, ground(dx, dz) + 3);
            }
            foreach (int dx in new[] { x0, x0 + 2 })
            {
                foreach (int dz in new[] { z0, zBack })
                {
                    for (int y = ground(dx, dz) + 1; y < roofY; y++) Place(ba, pos, post, center.X + dx, y, center.Z + dz);
                }
            }
            for (int dx = x0; dx <= x0 + 2; dx++)
            {
                for (int dz = Math.Min(z0, zBack); dz <= Math.Max(z0, zBack); dz++) Place(ba, pos, roof, center.X + dx, roofY, center.Z + dz);
            }
        }

        static void Place(IBlockAccessor ba, BlockPos pos, Block block, int x, int y, int z)
        {
            pos.Set(x, y, z);
            ba.SetBlock(block.Id, pos);
        }

        static Block Find(IWorldAccessor world, params string[] codes)
        {
            foreach (var code in codes)
            {
                var block = world.GetBlock(new AssetLocation(code));
                if (block != null && block.Id != 0) return block;
            }
            return null;
        }

        /// <summary>Loot: ninja tools, rusty gears (the traders' currency) and sometimes a sealed technique scroll.</summary>
        static void FillChest(ICoreServerAPI sapi, BlockPos chestPos, Block chest, Random rand)
        {
            var world = sapi.World;
            var ba = world.BlockAccessor;
            if (ba.GetBlockEntity(chestPos) == null && chest.EntityClass != null) ba.SpawnBlockEntity(chest.EntityClass, chestPos);
            if (ba.GetBlockEntity(chestPos) is not Vintagestory.GameContent.BlockEntityContainer container || container.Inventory == null)
            {
                world.Logger.Warning("[shinobiarts] Rogue camp: the chest at {0} has no inventory; left empty.", chestPos);
                return;
            }
            string metal = rand.NextDouble() < 0.5 ? "copper" : "tinbronze";
            var loot = new List<ItemStack>
            {
                NpcLoadout.Stack(world, "shinobiarts:kunai-" + metal, 3 + rand.Next(4)),
                NpcLoadout.Stack(world, "shinobiarts:shuriken-" + metal, 4 + rand.Next(5)),
                NpcLoadout.Stack(world, "shinobiarts:smokebomb", 1 + rand.Next(2)),
                NpcLoadout.Stack(world, "game:gear-rusty", 2 + rand.Next(5))
            };
            if (rand.NextDouble() < 0.5) loot.Add(NpcLoadout.Stack(world, "shinobiarts:explosivetag", 1 + rand.Next(2)));
            if (rand.NextDouble() < NpcSystem.Config.CampScrollChance) loot.Add(NpcLoadout.Stack(world, "shinobiarts:" + JutsuLearning.SealedScroll, 1));

            int slot = 0;
            foreach (var stack in loot)
            {
                if (stack == null) continue;
                while (slot < container.Inventory.Count && !container.Inventory[slot].Empty) slot++;
                if (slot >= container.Inventory.Count) break;
                container.Inventory[slot].Itemstack = stack;
                container.Inventory[slot].MarkDirty();
                slot++;
            }
            container.MarkDirty(true);
        }
    }
}
