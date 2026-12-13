using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Server: a gust of wind works a forge (or anything else that takes air from the game's bellows) the way the
    /// vanilla bellows do: it hands the block air through <see cref="IBellowsAirReceiver.BlowAirInto(IWorldAccessor, BlockPos, float, BlockFacing)"/>,
    /// so a lit forge burns hotter and faster for a few seconds. Land claims are respected (use access).
    /// </summary>
    public static class ForgeBellows
    {
        /// <summary>Air one vanilla bellows stroke gives (BlockEntityBellows.airPerStroke default).</summary>
        public const float VanillaStroke = 0.2f;

        /// <summary>
        /// Follows the aim line from <paramref name="from"/> up to <paramref name="range"/> blocks and blows
        /// <paramref name="air"/> into the first block that takes it. Stops at the first other solid block.
        /// Returns true when a block took the air.
        /// </summary>
        public static bool BlowAlong(IWorldAccessor world, IPlayer player, Vec3d from, Vec3d dir, float range, float air)
        {
            if (world.Side != EnumAppSide.Server || air <= 0 || range <= 0) return false;
            var ba = world.BlockAccessor;
            var facing = BlockFacing.FromVector(dir.X, dir.Y, dir.Z);
            var pos = new BlockPos(0, 0, 0, 0);
            var last = new BlockPos(int.MinValue, 0, 0, 0);
            for (double t = 0.5; t <= range; t += 0.25)
            {
                pos.Set((int)System.Math.Floor(from.X + dir.X * t), (int)System.Math.Floor(from.Y + dir.Y * t), (int)System.Math.Floor(from.Z + dir.Z * t));
                if (pos.Equals(last)) continue;
                last.Set(pos);
                Block block = ba.GetBlock(pos);
                if (block == null || block.BlockId == 0) continue;
                var receiver = block.GetInterface<IBellowsAirReceiver>(world, pos);
                if (receiver != null)
                {
                    if (player != null && !world.Claims.TryAccess(player, pos, EnumBlockAccessFlags.Use)) return false;
                    receiver.BlowAirInto(world, pos.Copy(), air, facing);
                    return true;
                }
                if (block.CollisionBoxes != null && block.CollisionBoxes.Length > 0) return false;
            }
            return false;
        }
    }
}
