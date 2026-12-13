using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Server: fire held on a spot heats the metal there, the way a forge heats its contents: the work item on an
    /// anvil, the contents of a forge, ingots and work pieces stacked on the ground, and metal items lying loose.
    /// Only stacks that have a melting point (metal) are heated, and never above the given ceiling.
    /// </summary>
    public static class MetalHeat
    {
        /// <summary>
        /// Raises every metal stack at <paramref name="pos"/> by <paramref name="degrees"/>, up to <paramref name="maxTemp"/>.
        /// Returns how many stacks got hotter.
        /// </summary>
        public static int HeatAt(IWorldAccessor world, BlockPos pos, float degrees, float maxTemp)
        {
            if (world.Side != EnumAppSide.Server || degrees <= 0) return 0;
            int heated = 0;
            var be = world.BlockAccessor.GetBlockEntity(pos);
            switch (be)
            {
                case BlockEntityAnvil anvil:
                    if (Heat(world, anvil.WorkItemStack, null, degrees, maxTemp)) { heated++; anvil.MarkDirty(true); }
                    break;
                case BlockEntityForge forge:
                    if (Heat(world, forge.WorkItemStack, null, degrees, maxTemp)) { heated++; forge.MarkDirty(true); }
                    break;
                case BlockEntityGroundStorage stored:
                    foreach (var slot in stored.Inventory)
                    {
                        if (Heat(world, slot?.Itemstack, slot, degrees, maxTemp)) { heated++; slot.MarkDirty(); }
                    }
                    if (heated > 0) stored.MarkDirty(true);
                    break;
            }
            // Metal lying loose on or in the block.
            var centre = new Vec3d(pos.X + 0.5, pos.Y + 0.5, pos.Z + 0.5);
            foreach (var entity in world.GetEntitiesAround(centre, 1.2f, 1.2f, x => x is EntityItem))
            {
                var item = (EntityItem)entity;
                if (Heat(world, item.Itemstack, item.Slot, degrees, maxTemp)) heated++;
            }
            return heated;
        }

        /// <summary>The temperature of the hottest metal stack at <paramref name="pos"/>, or null when there is none.</summary>
        public static float? HottestAt(IWorldAccessor world, BlockPos pos)
        {
            float? best = null;
            foreach (var stack in MetalStacks(world, pos))
            {
                float t = stack.Collectible.GetTemperature(world, stack);
                if (best == null || t > best) best = t;
            }
            return best;
        }

        static IEnumerable<ItemStack> MetalStacks(IWorldAccessor world, BlockPos pos)
        {
            var be = world.BlockAccessor.GetBlockEntity(pos);
            if (be is BlockEntityAnvil anvil && IsMetal(world, anvil.WorkItemStack, null)) yield return anvil.WorkItemStack;
            if (be is BlockEntityForge forge && IsMetal(world, forge.WorkItemStack, null)) yield return forge.WorkItemStack;
            if (be is BlockEntityGroundStorage stored)
            {
                foreach (var slot in stored.Inventory)
                    if (IsMetal(world, slot?.Itemstack, slot)) yield return slot.Itemstack;
            }
        }

        static bool IsMetal(IWorldAccessor world, ItemStack stack, ItemSlot slot)
        {
            if (stack?.Collectible == null) return false;
            return stack.Collectible.GetMeltingPoint(world, null, slot ?? new DummySlot(stack)) > 0;
        }

        static bool Heat(IWorldAccessor world, ItemStack stack, ItemSlot slot, float degrees, float maxTemp)
        {
            if (!IsMetal(world, stack, slot)) return false;
            float now = stack.Collectible.GetTemperature(world, stack);
            if (now >= maxTemp) return false;
            stack.Collectible.SetTemperature(world, stack, Math.Min(maxTemp, now + degrees));
            return true;
        }
    }
}
