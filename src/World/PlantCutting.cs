using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>What a cutting or uprooting jutsu takes with it, besides grass and flowers.</summary>
    public readonly struct CutRules
    {
        /// <summary>Crops on farmland, at any stage (they drop what the crop drops at that stage).</summary>
        public readonly bool Crops;
        /// <summary>Berry bushes (wild and planted).</summary>
        public readonly bool Bushes;

        public CutRules(bool crops, bool bushes)
        {
            Crops = crops;
            Bushes = bushes;
        }
    }

    /// <summary>
    /// Server: shared plant cutting and tree felling for jutsu that slice or sweep through plants (Kamaitachi,
    /// Kazegama, the Colliding Wave, the tornado). Plants are the vanilla scythe's list plus the config extras;
    /// trees are found with the vanilla axe's own tree finder and drop what an axe would.
    /// </summary>
    public static class PlantCutting
    {
        /// <summary>Block code prefixes of berry bushes: 1.23 "fruitingbush", 1.22 "smallberrybush" / "bigberrybush".</summary>
        static readonly string[] BushPrefixes = { "fruitingbush-", "smallberrybush-", "bigberrybush-" };

        static readonly string[] FallbackScythePrefixes = { "tallgrass", "frostedtallgrass", "tallplant-coopersreed", "tallplant-papyrus", "tallplant-tule", "flower-horsetail" };

        static string[] cutPrefixes;
        static string[] cutExclude;
        static ItemAxe axe;
        static bool axeLooked;

        /// <summary>Forgets the cached plant list and tree finder (world unload).</summary>
        public static void Reset()
        {
            cutPrefixes = null;
            cutExclude = null;
            axe = null;
            axeLooked = false;
        }

        /// <summary>Block code prefixes the scythe cuts, plus <see cref="ShinobiConfig.KamaitachiExtraPlantPrefixes"/>; crops are handled by <see cref="CutRules"/>.</summary>
        static string[] Prefixes(IWorldAccessor world, ShinobiConfig cfg)
        {
            if (cutPrefixes != null) return cutPrefixes;
            var list = new List<string>();
            try
            {
                // Whatever the scythe cuts (mods that patch the scythe's list are included automatically).
                var scythe = world.Items.FirstOrDefault(i => i?.Code != null && i.Code.Path.StartsWith("scythe") && i.Attributes?["codePrefixes"].Exists == true);
                var fromScythe = scythe?.Attributes["codePrefixes"].AsArray<string>();
                if (fromScythe != null) list.AddRange(fromScythe);
            }
            catch (Exception)
            {
                // No readable scythe list: the built-in list below is used.
            }
            if (list.Count == 0) list.AddRange(FallbackScythePrefixes);
            if (cfg.KamaitachiExtraPlantPrefixes != null) list.AddRange(cfg.KamaitachiExtraPlantPrefixes);
            list.RemoveAll(p => p == "crop" || p.StartsWith("crop-"));
            cutPrefixes = list.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct().ToArray();
            cutExclude = (cfg.KamaitachiExcludePlantPrefixes ?? Array.Empty<string>()).Where(p => !string.IsNullOrWhiteSpace(p)).ToArray();
            return cutPrefixes;
        }

        public static bool IsCrop(Block b) => b is BlockCrop || (b?.Code != null && b.Code.Path.StartsWith("crop-"));

        public static bool IsBush(Block b)
        {
            if (b?.Code == null) return false;
            string path = b.Code.Path;
            foreach (var p in BushPrefixes) if (path.StartsWith(p)) return true;
            return false;
        }

        /// <summary>True for a plant the rules let a jutsu cut (never one buried in thick snow, like the scythe).</summary>
        public static bool IsCuttable(IWorldAccessor world, ShinobiConfig cfg, Block b, CutRules rules)
        {
            if (b == null || b.Id == 0 || b.Code == null) return false;
            string path = b.Code.Path;
            if (path.EndsWith("snow2") || path.EndsWith("snow3")) return false;
            if (IsReedRoots(b)) return false; // only roots left: nothing to cut, and cutting must never dig them up
            foreach (var x in ExcludeList(world, cfg)) if (path.StartsWith(x)) return false;
            if (IsCrop(b)) return rules.Crops;
            if (IsBush(b)) return rules.Bushes;
            foreach (var p in Prefixes(world, cfg)) if (path.StartsWith(p)) return true;
            return false;
        }

        static string[] ExcludeList(IWorldAccessor world, ShinobiConfig cfg)
        {
            Prefixes(world, cfg);
            return cutExclude;
        }

        /// <summary>A trunk block of a tree that grew in the world (not placed logs).</summary>
        public static bool IsNaturalLog(Block b)
            => b != null && b.BlockMaterial == EnumBlockMaterial.Wood
               && b.Attributes?["treeFellingGroupCode"].AsString() != null
               && (b.Attributes?["treeFellingGroupSpreadIndex"].AsInt(0) ?? 0) >= 2;

        /// <summary>
        /// Breaks the plants with their normal drops. Drops that need a knife or scythe (dry grass from tall grass)
        /// drop too when <see cref="ShinobiConfig.KamaitachiScytheDrops"/> is on: the jutsu counts as a blade.
        /// Plants that changed since the positions were picked are skipped.
        /// </summary>
        public static int Cut(ICoreServerAPI sapi, ShinobiConfig cfg, IServerPlayer player, IEnumerable<BlockPos> positions, CutRules rules, bool dust = true)
        {
            var world = sapi.World;
            var ba = world.BlockAccessor;
            var cutAt = new List<BlockPos>();
            foreach (var p in positions)
            {
                var b = ba.GetBlock(p);
                if (!IsCuttable(world, cfg, b, rules)) continue;
                bool reeds = IsReeds(b);
                List<ItemStack> extra = cfg.KamaitachiScytheDrops && !reeds ? BladeDrops(b) : null;
                BreakPlant(world, p, b, player);
                if (extra != null)
                    foreach (var s in extra) world.SpawnItemEntity(s, new Vec3d(p.X + 0.5, p.Y + 0.4, p.Z + 0.5));
                cutAt.Add(p);
            }
            if (dust && cutAt.Count > 0)
            {
                var mid = cutAt[cutAt.Count / 2];
                world.SpawnParticles(new SimpleParticleProperties(6 + cutAt.Count / 2, 10 + cutAt.Count / 2, ColorUtil.ToRgba(200, 95, 150, 60),
                    new Vec3d(mid.X - 1, mid.Y + 0.1, mid.Z - 1), new Vec3d(mid.X + 2, mid.Y + 0.9, mid.Z + 2),
                    new Vec3f(-0.8f, 0.3f, -0.8f), new Vec3f(0.8f, 1.4f, 0.8f), 1.2f, 0.4f, 0.2f, 0.5f, EnumParticleModel.Quad));
            }
            return cutAt.Count;
        }

        /// <summary>Cattails, tule, cooper's reed and papyrus: harvesting them with a blade leaves the roots to regrow.</summary>
        static bool IsReeds(Block b) => b is BlockReeds;

        /// <summary>Reeds already cut down to their roots (vanilla "harvested" state).</summary>
        static bool IsReedRoots(Block b) => b is BlockReeds && b.Variant?["state"] == "harvested";

        /// <summary>
        /// Breaks one plant the way a blade does. Reeds drop their harvest and leave their roots behind, exactly as the
        /// vanilla knife, sickle and scythe do (the vanilla reed only keeps its roots when the breaking player holds one
        /// of those, which a jutsu caster usually doesn't). Everything else breaks normally.
        /// </summary>
        public static void BreakPlant(IWorldAccessor world, BlockPos pos, Block b, IServerPlayer player)
        {
            var ba = world.BlockAccessor;
            if (IsReeds(b) && b.Variant?["state"] == "normal")
            {
                var roots = world.GetBlock(b.CodeWithVariants(new[] { "habitat", "state" }, new[] { "land", "harvested" }));
                if (roots != null && roots.Id != 0)
                {
                    bool creative = player?.WorldData.CurrentGameMode == EnumGameMode.Creative;
                    if (!creative && b.Drops != null)
                    {
                        foreach (var drop in b.Drops)
                        {
                            var stack = drop?.GetNextItemStack(1f);
                            if (stack != null) world.SpawnItemEntity(stack, new Vec3d(pos.X + 0.5, pos.Y + 0.4, pos.Z + 0.5));
                        }
                    }
                    if (b.Sounds != null) world.PlaySoundAt(b.Sounds.GetBreakSound(player), pos, -0.5, null, 1f);
                    b.SpawnBlockBrokenParticles(pos);
                    ba.SetBlock(roots.Id, pos);
                    ba.MarkBlockDirty(pos);
                    return;
                }
            }
            ba.BreakBlock(pos, player);
            ba.MarkBlockDirty(pos);
        }

        static List<ItemStack> BladeDrops(Block b)
        {
            if (b.Drops == null) return null;
            List<ItemStack> extra = null;
            var seen = new HashSet<string>();
            foreach (var drop in b.Drops)
            {
                if (drop?.Tool == null || (drop.Tool != EnumTool.Scythe && drop.Tool != EnumTool.Knife)) continue;
                string key = drop.Code?.ToString() ?? "";
                if (!seen.Add(key)) continue; // knife and scythe entries are the same drop
                var stack = drop.GetNextItemStack(1f);
                if (stack != null) (extra ??= new List<ItemStack>()).Add(stack);
            }
            return extra;
        }

        /// <summary>
        /// The tree a natural log belongs to (logs and leaves), found with the vanilla axe's own
        /// <see cref="ItemAxe.FindTree"/> (an instance method, so it runs on the first axe item), or null.
        /// </summary>
        public static Stack<BlockPos> FindTree(ICoreServerAPI sapi, BlockPos log)
        {
            if (!axeLooked)
            {
                axeLooked = true;
                axe = sapi.World.Items.OfType<ItemAxe>().FirstOrDefault();
                if (axe == null) sapi.Logger.Warning("[shinobiarts] Tree felling: no axe item found; jutsu won't fell trees.");
            }
            if (axe == null) return null;
            try
            {
                return axe.FindTree(sapi.World, log, out _, out _);
            }
            catch (Exception ex)
            {
                sapi.Logger.Warning("[shinobiarts] Tree felling: tree finder failed at {0}: {1}", log, ex.Message);
                return null;
            }
        }

        /// <summary>Breaks a whole tree with the axe's drop rules: leaves drop less the more of them there are.</summary>
        public static int Fell(ICoreServerAPI sapi, IServerPlayer player, Stack<BlockPos> tree, BlockPos at)
        {
            var world = sapi.World;
            var ba = world.BlockAccessor;
            float leavesMul = 1, branchyMul = 0.8f;
            int broken = 0;
            var felled = new HashSet<BlockPos>();
            while (tree.Count > 0)
            {
                var p = tree.Pop();
                var b = ba.GetBlock(p);
                if (b == null || b.Id == 0) continue;
                bool isLeaves = b.BlockMaterial == EnumBlockMaterial.Leaves;
                bool isBranchy = b.Code?.Path.Contains("branchy") == true;
                if (!isLeaves && b.BlockMaterial != EnumBlockMaterial.Wood) continue; // something else moved in since
                ba.BreakBlock(p, player, isLeaves ? leavesMul : (isBranchy ? branchyMul : 1));
                broken++;
                felled.Add(p);
                if (isLeaves && leavesMul > 0.03f) leavesMul *= 0.85f;
                if (isBranchy && branchyMul > 0.015f) branchyMul *= 0.7f;
            }
            if (felled.Count > 0) broken += ClearLeaves(sapi, player, felled, ref leavesMul);
            if (broken > 0)
            {
                world.PlaySoundAt(new AssetLocation("game", broken > 35 ? "sounds/effect/treefell" : "sounds/block/chop2"), at.X + 0.5, at.Y + 0.5, at.Z + 0.5, null, false, 32,
                    GameMath.Clamp(broken / 100f, 0.4f, 1f));
            }
            return broken;
        }

        /// <summary>How far, in blocks of leaves, the canopy of a felled tree is cleared from the felled blocks.</summary>
        const int LeafReach = 6;

        /// <summary>Most canopy leaves cleared for one tree, on top of what the axe's tree finder returned.</summary>
        const int MaxExtraLeaves = 1500;

        /// <summary>
        /// The axe's tree finder misses much of a canopy (leaves of other growth stages, leaves level with or below the
        /// cut). Clears the natural leaves joined to the felled blocks, up to <see cref="LeafReach"/> blocks out, leaving
        /// any leaf that touches another tree's trunk. Placed leaves and claimed land are left alone.
        /// </summary>
        static int ClearLeaves(ICoreServerAPI sapi, IServerPlayer player, HashSet<BlockPos> wood, ref float leavesMul)
        {
            var world = sapi.World;
            var ba = world.BlockAccessor;
            var seen = new HashSet<BlockPos>(wood);
            var queue = new Queue<(BlockPos pos, int depth)>();
            foreach (var w in wood) queue.Enqueue((w, 0));
            int cleared = 0;
            while (queue.Count > 0 && cleared < MaxExtraLeaves)
            {
                var (at, depth) = queue.Dequeue();
                if (depth >= LeafReach) continue;
                foreach (var d in Vec3i.DirectAndIndirectNeighbours)
                {
                    var n = new BlockPos(at.X + d.X, at.Y + d.Y, at.Z + d.Z, at.dimension);
                    if (!seen.Add(n)) continue;
                    if (!IsNaturalLeaves(ba.GetBlock(n))) continue;
                    if (TouchesOtherTrunk(ba, n, wood)) continue;
                    if (player != null && world.Claims.TestAccess(player, n, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted) continue;
                    ba.BreakBlock(n, player, leavesMul);
                    if (leavesMul > 0.03f) leavesMul *= 0.85f;
                    cleared++;
                    queue.Enqueue((n, depth + 1));
                }
            }
            return cleared;
        }

        /// <summary>Leaves that grew on a tree (not placed by a player).</summary>
        public static bool IsNaturalLeaves(Block b)
            => b != null && b.Id != 0 && b.BlockMaterial == EnumBlockMaterial.Leaves && b.Code != null && !b.Code.Path.Contains("placed");

        static bool TouchesOtherTrunk(IBlockAccessor ba, BlockPos leaf, HashSet<BlockPos> wood)
        {
            foreach (var f in BlockFacing.ALLFACES)
            {
                var n = leaf.AddCopy(f);
                if (!wood.Contains(n) && IsNaturalLog(ba.GetBlock(n))) return true;
            }
            return false;
        }

        /// <summary>
        /// Finds the tree <paramref name="log"/> belongs to and fells it, if it has at most <paramref name="maxBlocks"/>
        /// blocks and the player may break every one of them. Returns the blocks broken (0 = not felled).
        /// </summary>
        public static int TryFell(ICoreServerAPI sapi, IServerPlayer player, BlockPos log, int maxBlocks, HashSet<BlockPos> alreadyTried = null)
        {
            var tree = FindTree(sapi, log);
            if (tree == null || tree.Count == 0) return 0;
            if (alreadyTried != null) foreach (var p in tree) alreadyTried.Add(p);
            if (tree.Count > Math.Max(1, maxBlocks)) return 0;
            if (player != null && tree.Any(p => sapi.World.Claims.TestAccess(player, p, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted)) return 0;
            return Fell(sapi, player, tree, log);
        }
    }
}
