using System;
using System.Collections.Generic;
using System.Threading;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Finds the places in natural trees a shinobi can land on: the top of a log, the top of branchy leaves next to a
    /// log, and the side of a trunk. It looks at blocks, not at a tree list, so it works for trees of any mod that
    /// marks its logs the way the game does, slim and sloping branches included. A scan is slow enough to belong on a
    /// background thread. The finder can be handed to another thread afterwards, but only one may use it at a time.
    /// </summary>
    public class PerchFinder
    {
        public enum PerchKind
        {
            /// <summary>Standing on a log or a slim branch: a limb, or the top of a trunk.</summary>
            Log,
            /// <summary>Standing on branchy leaves that grow within <see cref="BranchyLogReach"/> blocks of a log.</summary>
            Branchy,
            /// <summary>Feet planted against the side of a trunk.</summary>
            Trunk
        }

        public class Perch
        {
            /// <summary>The log or leaves block landed on.</summary>
            public BlockPos Block;
            /// <summary>Where the player's feet go.</summary>
            public Vec3d Feet;
            public PerchKind Kind;
            /// <summary>The tip of a branch that points straight up or down: possible to stand on, but a poor place to land.</summary>
            public bool IsUprightTip;
            public Tree Tree;
        }

        /// <summary>The joined natural logs of one kind of wood. Two trees of the same wood whose logs touch count as one.</summary>
        public class Tree
        {
            public int Logs;
            public int MinY = int.MaxValue;
            public int MaxY = int.MinValue;
            /// <summary>The first lowest log found: where the tree stands.</summary>
            public BlockPos Foot;
            public int Height => MaxY - MinY + 1;
        }

        /// <summary>A landing spot is at least this many blocks above the ground.</summary>
        public const int MinAboveGround = 4;
        /// <summary>Trees shorter than this are too small to leap through.</summary>
        public const int MinTreeHeight = 8;
        /// <summary>How far from a log branchy leaves may be and still count as its branch.</summary>
        public const int BranchyLogReach = 2;
        /// <summary>Twigs thinner than this are not offered as a place to land.</summary>
        const double MinLimbWidth = 0.35;
        /// <summary>Trunk sides are offered once per this many blocks of height, so a trunk is not one solid stripe.</summary>
        const int TrunkSpacing = 3;
        /// <summary>Most logs followed for one tree.</summary>
        const int MaxTreeLogs = 6000;

        enum BlockSort : byte
        {
            Unknown,
            Passable,
            NaturalLog,
            /// <summary>A branch that fills only part of its block.</summary>
            Limb,
            Branchy,
            Solid
        }

        readonly IBlockAccessor blocks;
        readonly BlockPos centre;
        readonly int radius;
        readonly int minY, maxY;
        readonly bool quick;
        readonly BlockPos probe;
        readonly Dictionary<int, BlockSort> sortById = new Dictionary<int, BlockSort>();
        readonly Dictionary<(int x, int y, int z), Cuboidf[]> shapes = new Dictionary<(int x, int y, int z), Cuboidf[]>();
        readonly Dictionary<BlockPos, Tree> treeByLog = new Dictionary<BlockPos, Tree>();
        readonly HashSet<Tree> trees = new HashSet<Tree>();

        public readonly List<Perch> Perches = new List<Perch>();

        /// <summary>Every tree with a log in the scanned space that is tall enough, with or without a landing spot.</summary>
        public IReadOnlyCollection<Tree> Trees => trees;

        /// <summary>Prepares to scan a round column of the given radius, from <paramref name="below"/> blocks under the centre to <paramref name="above"/> over it.</summary>
        /// <param name="quick">Follow a tree only until it is known to be tall enough. Much cheaper for giant trees, but
        /// tree sizes are then lower limits and one tree can show up as several.</param>
        public PerchFinder(IBlockAccessor blocks, BlockPos centre, int radius, int below, int above, bool quick = false)
        {
            this.quick = quick;
            this.blocks = blocks;
            this.centre = centre.Copy();
            this.radius = radius;
            minY = Math.Max(1, centre.Y - below);
            maxY = Math.Min(blocks.MapSizeY - 3, centre.Y + above);
            probe = centre.Copy();
        }

        /// <summary>Finds every landing spot. Call it once, before anything else.</summary>
        public void Scan(CancellationToken cancelled)
        {
            for (int dx = -radius; dx <= radius; dx++)
            {
                cancelled.ThrowIfCancellationRequested();
                for (int dz = -radius; dz <= radius; dz++)
                {
                    if (dx * dx + dz * dz <= radius * radius) ScanColumn(centre.X + dx, centre.Z + dz);
                }
            }
        }

        void ScanColumn(int x, int z)
        {
            // Top of the last block under the current one that is not part of a tree. A column that starts in mid-air
            // or inside a tall trunk has not met the ground yet; it is then at least as deep as the scan.
            int groundTop = minY;
            for (int y = minY; y <= maxY; y++)
            {
                BlockSort sort = SortAt(x, y, z);
                if (sort == BlockSort.Passable) continue;
                if (sort == BlockSort.Solid)
                {
                    groundTop = y + 1;
                    continue;
                }

                Tree tree = IsWood(sort) ? TreeAt(new BlockPos(x, y, z, centre.dimension)) : null;
                if (tree != null && tree.Height >= MinTreeHeight) trees.Add(tree);

                if (y + 1 - groundTop < MinAboveGround) continue;
                if (sort == BlockSort.Limb)
                {
                    if (tree.Height >= MinTreeHeight && StandOnLimb(x, y, z) is Vec3d feet)
                    {
                        Add(x, y, z, feet, PerchKind.Log, tree);
                        Perches[^1].IsUprightTip = LimbShape.IsUpright(ShapeAt(x, y, z));
                    }
                }
                else if (HasRoom(new Vec3d(x + 0.5, y + 1, z + 0.5)))
                {
                    if (sort == BlockSort.Branchy) tree = NearestTree(x, y, z);
                    if (tree != null && tree.Height >= MinTreeHeight)
                    {
                        Add(x, y, z, new Vec3d(x + 0.5, y + 1, z + 0.5), sort == BlockSort.NaturalLog ? PerchKind.Log : PerchKind.Branchy, tree);
                    }
                }
                else if (sort == BlockSort.NaturalLog && tree.Height >= MinTreeHeight && y % TrunkSpacing == 0)
                {
                    AddTrunkSides(x, y, z, tree);
                }
            }
        }

        /// <summary>A trunk has a log above and below. Each side with room for a body is a place to plant the feet.</summary>
        void AddTrunkSides(int x, int y, int z, Tree tree)
        {
            if (SortAt(x, y - 1, z) != BlockSort.NaturalLog || SortAt(x, y + 1, z) != BlockSort.NaturalLog) return;
            foreach (BlockFacing side in BlockFacing.HORIZONTALS)
            {
                int sideX = x + side.Normali.X;
                int sideZ = z + side.Normali.Z;
                var feet = new Vec3d(sideX + 0.5, y, sideZ + 0.5);
                if (HasRoom(feet)) Add(x, y, z, feet, PerchKind.Trunk, tree);
            }
        }

        void Add(int x, int y, int z, Vec3d feet, PerchKind kind, Tree tree)
            => Perches.Add(new Perch { Block = new BlockPos(x, y, z, centre.dimension), Feet = feet, Kind = kind, Tree = tree });

        /// <summary>Where a player stands on a slim or sloping branch, or null when it is too thin or something is in the way.</summary>
        Vec3d StandOnLimb(int x, int y, int z)
        {
            double height = LimbShape.StandingHeight(ShapeAt(x, y, z), MinLimbWidth);
            if (height < 0) return null;
            var feet = new Vec3d(x + 0.5, y + height, z + 0.5);
            return HasRoom(feet) ? feet : null;
        }

        /// <summary>
        /// Room for a standing player with the feet at this point in the middle of a block. Plain leaves have no
        /// collision and do not count; branchy leaves do, a player landing inside them would be stuck.
        /// </summary>
        bool HasRoom(Vec3d feet) => !IsBlocked(feet, LimbShape.BodyHalfWidth, 0, LimbShape.BodyHeight, false);

        /// <summary>
        /// True when something stops a leaping body with its feet at this point: trunks, branches and everything solid
        /// except leaves and twigs.
        /// </summary>
        public bool StopsLeap(Vec3d feet, double halfWidth, double bottom, double top) => IsBlocked(feet, halfWidth, bottom, top, true);

        bool IsBlocked(Vec3d feet, double halfWidth, double bottom, double top, bool throughLeaves)
        {
            const double edge = 0.001;
            int maxX = (int)Math.Floor(feet.X + halfWidth - edge);
            int maxY = (int)Math.Floor(feet.Y + top - edge);
            int maxZ = (int)Math.Floor(feet.Z + halfWidth - edge);
            for (int x = (int)Math.Floor(feet.X - halfWidth + edge); x <= maxX; x++)
            {
                for (int y = (int)Math.Floor(feet.Y + bottom + edge); y <= maxY; y++)
                {
                    for (int z = (int)Math.Floor(feet.Z - halfWidth + edge); z <= maxZ; z++)
                    {
                        BlockSort sort = SortAt(x, y, z);
                        if (sort == BlockSort.Passable || throughLeaves && sort == BlockSort.Branchy) continue;
                        if (sort != BlockSort.Limb) return true;
                        if (throughLeaves && PlantCutting.IsNaturalLeaves(blocks.GetBlock(probe))) continue;
                        if (LimbShape.Touches(ShapeAt(x, y, z), x, y, z, feet, halfWidth, bottom, top)) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>True when a found spot can still be landed on (the tree may have been cut since).</summary>
        public bool IsStillThere(Perch perch)
        {
            BlockPos block = perch.Block;
            BlockSort sort = SortAt(block.X, block.Y, block.Z);
            if (sort == BlockSort.Limb) return StandOnLimb(block.X, block.Y, block.Z) is Vec3d feet && feet.Equals(perch.Feet);
            return sort == (perch.Kind == PerchKind.Branchy ? BlockSort.Branchy : BlockSort.NaturalLog) && HasRoom(perch.Feet);
        }

        static bool IsWood(BlockSort sort) => sort is BlockSort.NaturalLog or BlockSort.Limb;

        /// <summary>
        /// The solid parts of a branch where it stands. They depend on the branches around it, which makes them slow to
        /// ask for, so they are remembered for as long as this finder is used.
        /// </summary>
        Cuboidf[] ShapeAt(int x, int y, int z)
        {
            if (shapes.TryGetValue((x, y, z), out Cuboidf[] known)) return known;
            probe.Set(x, y, z);
            return shapes[(x, y, z)] = blocks.GetBlock(probe).GetCollisionBoxes(blocks, probe);
        }

        BlockSort SortAt(int x, int y, int z)
        {
            probe.Set(x, y, z);
            Block block = blocks.GetBlock(probe);
            if (block == null || block.Id == 0) return BlockSort.Passable;
            if (sortById.TryGetValue(block.Id, out BlockSort sort)) return sort;
            sort = SortOf(block, block.GetCollisionBoxes(blocks, probe));
            sortById[block.Id] = sort;
            return sort;
        }

        static BlockSort SortOf(Block block, Cuboidf[] boxes)
        {
            bool isLog = PlantCutting.IsNaturalLog(block);
            if (block.Code?.Path.StartsWith("snowlayer") == true) return BlockSort.Passable; // a dusting on a limb does not stop a landing
            if (!isLog && (boxes == null || boxes.Length == 0)) return BlockSort.Passable;
            bool isLeaves = PlantCutting.IsNaturalLeaves(block);
            // The thin ends of a mod's branches can count as leaves; what makes them part of the tree is the felling group.
            if ((isLog || isLeaves && FellingGroup(block) != null) && LimbShape.IsPartial(boxes)) return BlockSort.Limb;
            if (isLog) return BlockSort.NaturalLog;
            return isLeaves ? BlockSort.Branchy : BlockSort.Solid;
        }

        /// <summary>The tree of the closest log around branchy leaves, or null when no log is near.</summary>
        Tree NearestTree(int x, int y, int z)
        {
            BlockPos nearest = null;
            int nearestSq = int.MaxValue;
            for (int dx = -BranchyLogReach; dx <= BranchyLogReach; dx++)
            {
                for (int dy = -BranchyLogReach; dy <= BranchyLogReach; dy++)
                {
                    for (int dz = -BranchyLogReach; dz <= BranchyLogReach; dz++)
                    {
                        int distSq = dx * dx + dy * dy + dz * dz;
                        if (distSq >= nearestSq || distSq > BranchyLogReach * BranchyLogReach) continue;
                        if (!IsWood(SortAt(x + dx, y + dy, z + dz))) continue;
                        nearest = new BlockPos(x + dx, y + dy, z + dz, centre.dimension);
                        nearestSq = distSq;
                    }
                }
            }
            return nearest == null ? null : TreeAt(nearest);
        }

        /// <summary>The tree a natural log belongs to. The first log asked for follows the whole tree and remembers it.</summary>
        Tree TreeAt(BlockPos log)
        {
            if (treeByLog.TryGetValue(log, out Tree known)) return known;
            var tree = new Tree();
            string wood = WoodOf(log);
            var queue = new Queue<BlockPos>();
            queue.Enqueue(log);
            treeByLog[log] = tree;
            var found = new List<BlockPos> { log };
            while (queue.Count > 0)
            {
                BlockPos at = queue.Dequeue();
                tree.Logs++;
                if (at.Y < tree.MinY)
                {
                    tree.MinY = at.Y;
                    tree.Foot = at;
                }
                tree.MaxY = Math.Max(tree.MaxY, at.Y);
                if (quick && tree.Height >= MinTreeHeight) return tree;
                if (tree.Logs + queue.Count >= MaxTreeLogs) continue;
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (!IsWood(SortAt(at.X + dx, at.Y + dy, at.Z + dz))) continue;
                            var next = new BlockPos(at.X + dx, at.Y + dy, at.Z + dz, centre.dimension);
                            if (treeByLog.TryGetValue(next, out Tree other))
                            {
                                if (quick && other != tree && other.Height >= MinTreeHeight && WoodOf(next) == wood)
                                {
                                    // Part of a tree already known to be tall enough.
                                    foreach (BlockPos own in found) treeByLog[own] = other;
                                    return other;
                                }
                                continue;
                            }
                            if (WoodOf(next) != wood) continue;
                            treeByLog[next] = tree;
                            found.Add(next);
                            queue.Enqueue(next);
                        }
                    }
                }
            }
            return tree;
        }

        string WoodOf(BlockPos log) => FellingGroup(blocks.GetBlock(log));

        static string FellingGroup(Block block) => block.Attributes?["treeFellingGroupCode"].AsString();
    }
}
