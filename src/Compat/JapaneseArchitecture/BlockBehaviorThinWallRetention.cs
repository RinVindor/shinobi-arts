using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Room sealing for the two-block-tall thin walls of the Japanese Architecture mod.
    /// <para>
    /// Those walls carry the mod's ThinWallAttachable behaviour, which answers every
    /// <see cref="IMultiBlockBlockProperties"/> call for the upper half of the wall. Its
    /// <see cref="IMultiBlockBlockProperties.MBGetRetention"/> always returns 0, so the upper half
    /// lets heat through on every face and a room walled with them never counts as a room
    /// (no cellar, greenhouse or warm room).
    /// </para>
    /// <para>
    /// The compatibility patch puts this behaviour first in the wall's behaviour list.
    /// <see cref="Block.GetInterface{T}(IWorldAccessor, BlockPos)"/> returns the first behaviour
    /// that implements the interface, so the upper half now asks this class. Retention is answered
    /// the way the lower half answers it (the wall block's solid sides and material); every other
    /// call is handed on unchanged to the next behaviour that implements the interface.
    /// </para>
    /// </summary>
    public class BlockBehaviorThinWallRetention : BlockBehavior, IMultiBlockBlockProperties
    {
        /// <summary>Behaviour class name used in the JSON patches.</summary>
        public const string ClassName = "ShinobiThinWallRetention";

        private ICoreAPI api;

        private IMultiBlockBlockProperties next;

        private bool nextResolved;

        public BlockBehaviorThinWallRetention(Block block)
            : base(block)
        {
        }

        public override void OnLoaded(ICoreAPI api)
        {
            base.OnLoaded(api);
            this.api = api;
        }

        /// <summary>
        /// The behaviour after this one that implements <see cref="IMultiBlockBlockProperties"/>,
        /// or null. Resolved on first use, once every behaviour of the block exists.
        /// </summary>
        private IMultiBlockBlockProperties Next
        {
            get
            {
                if (!nextResolved)
                {
                    nextResolved = true;
                    bool passedSelf = false;
                    foreach (BlockBehavior behavior in block.BlockBehaviors)
                    {
                        if (behavior == this)
                        {
                            passedSelf = true;
                            continue;
                        }
                        if (passedSelf && behavior is IMultiBlockBlockProperties properties)
                        {
                            next = properties;
                            break;
                        }
                    }
                }
                return next;
            }
        }

        /// <summary>
        /// Heat, cold and sound retention of the upper half: the same value the wall block gives
        /// for that face at its own position.
        /// </summary>
        public int MBGetRetention(BlockPos pos, BlockFacing facing, EnumRetentionType type, Vec3i offsetInv)
        {
            BlockPos origin = pos.AddCopy(offsetInv);
            Block placed = api?.World?.BlockAccessor.GetBlock(origin);
            if (placed == null || placed.Id != block.Id)
            {
                return 0;
            }
            return block.GetRetention(origin, facing, type);
        }

        public bool MBCanAttachBlockAt(IBlockAccessor blockAccessor, Block attaching, BlockPos pos, BlockFacing blockFace, Cuboidi attachmentArea, Vec3i offsetInv)
        {
            return Next?.MBCanAttachBlockAt(blockAccessor, attaching, pos, blockFace, attachmentArea, offsetInv) ?? false;
        }

        public bool MBSideIsSolid(BlockPos pos, int faceIndex, Vec3i offsetInv)
        {
            return Next?.MBSideIsSolid(pos, faceIndex, offsetInv) ?? false;
        }

        public bool MBSideIsSolid(IBlockAccessor blockAccess, BlockPos pos, int faceIndex, Vec3i offsetInv)
        {
            return Next?.MBSideIsSolid(blockAccess, pos, faceIndex, offsetInv) ?? false;
        }

        public float MBGetLiquidBarrierHeightOnSide(BlockFacing face, BlockPos pos, Vec3i offsetInv)
        {
            return Next?.MBGetLiquidBarrierHeightOnSide(face, pos, offsetInv) ?? 0f;
        }

        public JsonObject MBGetAttributes(IBlockAccessor blockAccessor, BlockPos pos)
        {
            return Next?.MBGetAttributes(blockAccessor, pos);
        }
    }
}
