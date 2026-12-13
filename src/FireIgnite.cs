using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Server: fire jutsu light things where they land. Two separate switches:
    /// <see cref="ShinobiConfig.FireJutsuLightsFires"/> (on by default) lights firepits, forges, ovens, torches, coal
    /// piles, kilns and other lightable blocks through the game's own <see cref="IIgnitable"/> hook;
    /// <see cref="ShinobiConfig.FireJutsuIgnitesBlocks"/> (off by default) sets the world alight: grass, leaves, wood,
    /// planks and hay catch fire the way the game starts fires for lightning and lava, a fire block in an empty space
    /// next to something that burns, started through <see cref="BEBehaviorBurning.OnFirePlaced(BlockPos, BlockPos, string, bool)"/>.
    /// Whether that fire then spreads is up to the world's own fire spread setting. Land claims are respected for players.
    /// </summary>
    public static class FireIgnite
    {
        /// <summary>Seconds of "igniting" passed to <see cref="IIgnitable.OnTryIgniteBlock"/>: well past what any vanilla block needs.</summary>
        const float IgniteSeconds = 10f;

        static readonly Dictionary<int, BlockPos[]> offsetsByRadius = new();

        /// <summary>
        /// Lights up to <paramref name="maxFires"/> fires within <paramref name="radius"/> blocks of <paramref name="center"/>,
        /// nearest first, as far as the two config switches allow. Returns how many were lit.
        /// </summary>
        public static int Around(IWorldAccessor world, ShinobiConfig cfg, Vec3d center, float radius, Entity caster, int maxFires)
        {
            if (world.Side != EnumAppSide.Server || !AnyOn(cfg) || radius <= 0 || maxFires <= 0) return 0;
            Block fire = world.GetBlock(new AssetLocation("game", "fire"));
            if (fire == null) return 0;
            var ba = world.BlockAccessor;
            IPlayer player = (caster as EntityPlayer)?.Player;
            string uid = player?.PlayerUID;
            var origin = new BlockPos((int)Math.Floor(center.X), (int)Math.Floor(center.Y), (int)Math.Floor(center.Z), 0);
            var pos = new BlockPos(0, 0, 0, 0);
            int lit = 0;
            foreach (var off in Offsets(radius))
            {
                if (lit >= maxFires) break;
                pos.Set(origin.X + off.X, origin.Y + off.Y, origin.Z + off.Z);
                if (player != null && !world.Claims.TryAccess(player, pos, EnumBlockAccessFlags.BuildOrBreak)) continue;
                Block block = ba.GetBlock(pos);
                if (block == null || block.BlockId == 0 || block.Code?.Path == "fire") continue;

                // Firepits, torches, coal piles, pit kilns...: light them the way a firestarter does.
                var ignitable = block.GetInterface<IIgnitable>(world, pos);
                if (ignitable != null)
                {
                    if (cfg.FireJutsuLightsFires && caster is EntityAgent agent && ignitable.OnTryIgniteBlock(agent, pos, IgniteSeconds) == EnumIgniteState.IgniteNow)
                    {
                        var handling = EnumHandling.PassThrough;
                        ignitable.OnTryIgniteBlockOver(agent, pos, IgniteSeconds, ref handling);
                        lit++;
                    }
                    continue;
                }

                // Anything that burns (grass, leaves, logs, planks, hay): fire in an empty space beside it.
                if (!cfg.FireJutsuIgnitesBlocks || !Burns(world, block, pos)) continue;
                foreach (var face in BlockFacing.ALLFACES)
                {
                    var firePos = pos.AddCopy(face);
                    if (ba.GetBlock(firePos).BlockId != 0) continue;
                    if (player != null && !world.Claims.TryAccess(player, firePos, EnumBlockAccessFlags.BuildOrBreak)) continue;
                    ba.SetBlock(fire.BlockId, firePos);
                    ba.GetBlockEntity(firePos)?.GetBehavior<BEBehaviorBurning>()?.OnFirePlaced(firePos, pos.Copy(), uid);
                    lit++;
                    break;
                }
            }
            return lit;
        }

        /// <summary>True when fire jutsu may light anything at all.</summary>
        public static bool AnyOn(ShinobiConfig cfg) => cfg != null && (cfg.FireJutsuLightsFires || cfg.FireJutsuIgnitesBlocks);

        static bool Burns(IWorldAccessor world, Block block, BlockPos pos)
        {
            var props = block.GetCombustibleProperties(world, null, pos);
            return props != null && props.BurnDuration > 0;
        }

        /// <summary>Block offsets within the radius, nearest first.</summary>
        static BlockPos[] Offsets(float radius)
        {
            int key = (int)Math.Round(radius * 4);
            lock (offsetsByRadius)
            {
                if (offsetsByRadius.TryGetValue(key, out var cached)) return cached;
                int r = (int)Math.Ceiling(radius);
                double r2 = radius * radius;
                var list = new List<BlockPos>();
                for (int dx = -r; dx <= r; dx++)
                    for (int dy = -r; dy <= r; dy++)
                        for (int dz = -r; dz <= r; dz++)
                            if (dx * dx + dy * dy + dz * dz <= r2) list.Add(new BlockPos(dx, dy, dz, 0));
                list.Sort((a, b) => (a.X * a.X + a.Y * a.Y + a.Z * a.Z).CompareTo(b.X * b.X + b.Y * b.Y + b.Z * b.Z));
                return offsetsByRadius[key] = list.ToArray();
            }
        }
    }
}
