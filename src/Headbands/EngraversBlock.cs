using System;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Engraver's block: holds one blank or bound stamp die, or one headband. Hammer in the off hand plus
    /// a chisel (on a blank die) or a bound die (on a plain headband) in the main hand, held for a few strikes.
    /// Not sneaking: the block handles the click before the held item, so vanilla chisel logic never runs here.
    /// </summary>
    public class BlockEngraversBlock : Block
    {
        const string ActChisel = "chisel", ActStamp = "stamp";

        static bool HammerInOffhand(IPlayer p) => p?.Entity?.LeftHandItemSlot?.Itemstack?.Collectible?.Tool == EnumTool.Hammer;

        static string ActionFor(IPlayer byPlayer, BlockEntityEngraversBlock be)
        {
            var held = byPlayer?.InventoryManager?.ActiveHotbarSlot?.Itemstack;
            if (held == null || be?.Contents == null) return null;
            if (held.Collectible.Tool == EnumTool.Chisel && HeadbandSystem.IsBlankDie(be.Contents)) return ActChisel;
            if (HeadbandSystem.IsBoundDie(held) && HeadbandSystem.IsPlainHeadband(be.Contents)) return ActStamp;
            return null;
        }

        static float Duration(IWorldAccessor world) =>
            world.Side == EnumAppSide.Client ? (HeadbandSystem.Client?.ClientStrikeSeconds ?? 1.5f)
                : (world.Api.ModLoader.GetModSystem<VillageSystem>()?.Config?.StrikeSeconds ?? 1.5f);

        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            var be = world.BlockAccessor.GetBlockEntity(blockSel.Position) as BlockEntityEngraversBlock;
            if (be == null) return base.OnBlockInteractStart(world, byPlayer, blockSel);
            var slot = byPlayer.InventoryManager.ActiveHotbarSlot;
            var held = slot?.Itemstack;

            string act = ActionFor(byPlayer, be);
            if (act != null)
            {
                if (!HammerInOffhand(byPlayer))
                {
                    (world.Api as ICoreClientAPI)?.TriggerIngameError(this, "nohammer", "Hold a hammer in your off hand.");
                    return true;
                }
                be.StrikesPlayed = 0;
                return true;
            }

            // Take the contents out with an empty hand
            if (held == null)
            {
                if (be.Contents == null) return false;
                if (world.Side == EnumAppSide.Server)
                {
                    var s = be.Contents;
                    be.SetContents(null);
                    if (!byPlayer.InventoryManager.TryGiveItemstack(s, true)) world.SpawnItemEntity(s, blockSel.Position.ToVec3d().Add(0.5, 1.1, 0.5));
                }
                world.PlaySoundAt(new AssetLocation("game:sounds/player/build"), byPlayer, byPlayer, true, 12);
                return true;
            }

            // Put a die or headband on the block
            if (be.Contents == null && (HeadbandSystem.IsDie(held.Collectible) || HeadbandSystem.IsHeadband(held.Collectible)))
            {
                if (world.Side == EnumAppSide.Server)
                {
                    be.SetContents(slot.TakeOut(1));
                    slot.MarkDirty();
                }
                world.PlaySoundAt(new AssetLocation("game:sounds/block/plate"), byPlayer, byPlayer, true, 12);
                return true;
            }

            if (be.Contents != null && (held.Collectible.Tool == EnumTool.Chisel || HeadbandSystem.IsDie(held.Collectible)))
            {
                string why = HeadbandSystem.IsBoundDie(held)
                    ? (HeadbandSystem.IsStampedHeadband(be.Contents) ? "This headband is already stamped." : "Put a plain headband on the block to stamp it.")
                    : held.Collectible.Tool == EnumTool.Chisel ? "Put a blank stamp die on the block to carve or bind it." : "Take the item off the block first.";
                (world.Api as ICoreClientAPI)?.TriggerIngameError(this, "engrave", why);
                return true;
            }
            return base.OnBlockInteractStart(world, byPlayer, blockSel);
        }

        public override bool OnBlockInteractStep(float secondsUsed, IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            var be = world.BlockAccessor.GetBlockEntity(blockSel.Position) as BlockEntityEngraversBlock;
            if (be == null || ActionFor(byPlayer, be) == null || !HammerInOffhand(byPlayer)) return false;
            float dur = Duration(world);
            int strikes = (int)(secondsUsed / (dur / 3f));
            if (strikes > be.StrikesPlayed && be.StrikesPlayed < 3)
            {
                be.StrikesPlayed = strikes;
                if (world.Side == EnumAppSide.Client)
                {
                    world.PlaySoundAt(new AssetLocation("game:sounds/effect/anvilhit"), blockSel.Position.X + 0.5, blockSel.Position.Y + 0.8, blockSel.Position.Z + 0.5, null, true, 16);
                    SpawnSparks(world, blockSel.Position);
                }
            }
            return secondsUsed < dur;
        }

        public override void OnBlockInteractStop(float secondsUsed, IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            if (world.Side != EnumAppSide.Server) return;
            var be = world.BlockAccessor.GetBlockEntity(blockSel.Position) as BlockEntityEngraversBlock;
            if (be == null || secondsUsed < Duration(world) - 0.05f || !HammerInOffhand(byPlayer)) return;
            var hb = world.Api.ModLoader.GetModSystem<HeadbandSystem>();
            var sp = byPlayer as IServerPlayer;
            switch (ActionFor(byPlayer, be))
            {
                case ActChisel:
                    hb?.ServerChiselDie(sp, be, byPlayer.Entity.Controls.ShiftKey || byPlayer.Entity.Controls.Sneak);
                    DamageTool(world, byPlayer);
                    break;
                case ActStamp:
                    hb?.ServerStamp(sp, be, byPlayer.InventoryManager.ActiveHotbarSlot.Itemstack);
                    break;
            }
        }

        static void DamageTool(IWorldAccessor world, IPlayer byPlayer)
        {
            var slot = byPlayer.InventoryManager.ActiveHotbarSlot;
            slot?.Itemstack?.Collectible?.DamageItem(world, byPlayer.Entity, slot, 1);
        }

        static void SpawnSparks(IWorldAccessor world, BlockPos pos)
        {
            var props = new SimpleParticleProperties(4, 8, ColorUtil.ToRgba(255, 255, 220, 120),
                new Vec3d(pos.X + 0.4, pos.Y + 0.75, pos.Z + 0.4), new Vec3d(pos.X + 0.6, pos.Y + 0.8, pos.Z + 0.6),
                new Vec3f(-1.2f, 1f, -1.2f), new Vec3f(1.2f, 2.5f, 1.2f), 0.3f, 1f, 0.1f, 0.2f, EnumParticleModel.Cube);
            props.VertexFlags = 128;
            world.SpawnParticles(props);
        }

        public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection selection, IPlayer forPlayer)
        {
            return new[]
            {
                new WorldInteraction { ActionLangCode = "shinobiarts:blockhelp-engraver-place", MouseButton = EnumMouseButton.Right },
                new WorldInteraction { ActionLangCode = "shinobiarts:blockhelp-engraver-carve", MouseButton = EnumMouseButton.Right },
                new WorldInteraction { ActionLangCode = "shinobiarts:blockhelp-engraver-stamp", MouseButton = EnumMouseButton.Right },
            };
        }

        public override void OnBlockBroken(IWorldAccessor world, BlockPos pos, IPlayer byPlayer, float dropQuantityMultiplier = 1)
        {
            if (world.Side == EnumAppSide.Server && world.BlockAccessor.GetBlockEntity(pos) is BlockEntityEngraversBlock be && be.Contents != null)
            {
                world.SpawnItemEntity(be.Contents, pos.ToVec3d().Add(0.5, 0.8, 0.5));
                be.SetContents(null);
            }
            base.OnBlockBroken(world, pos, byPlayer, dropQuantityMultiplier);
        }
    }

    public class BlockEntityEngraversBlock : BlockEntity
    {
        public ItemStack Contents { get; private set; }
        public int StrikesPlayed;

        MeshData contentsMesh;
        string meshKey;

        public void SetContents(ItemStack s)
        {
            Contents = s;
            contentsMesh = null; meshKey = null;
            PrepareTextures();
            MarkDirty(true);
        }

        public override void Initialize(ICoreAPI api)
        {
            base.Initialize(api);
            Contents?.ResolveBlockOrItem(api.World);
            PrepareTextures();
        }

        /// <summary>Textures for the contents mesh, inserted into the block atlas on the main thread (tesselation runs off it).</summary>
        void PrepareTextures()
        {
            if (Api is not ICoreClientAPI capi || Contents == null) return;
            foreach (var loc in ContentsTexSource.Locations(Contents))
                if (loc != null) capi.BlockTextureAtlas.GetOrInsertTexture(loc, out _, out _);
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            if (Contents != null) tree.SetItemstack("contents", Contents);
            else tree.RemoveAttribute("contents");
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
        {
            base.FromTreeAttributes(tree, worldForResolving);
            var s = tree.GetItemstack("contents");
            s?.ResolveBlockOrItem(worldForResolving);
            Contents = s;
            contentsMesh = null; meshKey = null;
            if (Api?.Side == EnumAppSide.Client) { PrepareTextures(); MarkDirty(true); }
        }

        public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
        {
            base.GetBlockInfo(forPlayer, dsc);
            if (Contents != null) dsc.AppendLine("On the block: " + Contents.GetName());
            else dsc.AppendLine("Empty. Place a blank stamp die or a plain headband on it.");
        }

        public override void OnBlockBroken(IPlayer byPlayer = null)
        {
            // contents are dropped by the block
        }

        public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tessThreadTesselator)
        {
            if (Contents == null || Api is not ICoreClientAPI capi) return false;
            try
            {
                bool isDie = HeadbandSystem.IsDie(Contents.Collectible);
                string key = Contents.Collectible.Code + "|" + Contents.Attributes.GetInt(HeadbandSystem.AttrVillage) + "|" + Contents.Attributes.GetInt(HeadbandSystem.AttrRev);
                if (contentsMesh == null || meshKey != key)
                {
                    string shapePath = isDie ? "shapes/block/engraver-die.json" : "shapes/block/engraver-band.json";
                    var shape = Shape.TryGet(capi, new AssetLocation("shinobiarts", shapePath));
                    if (shape == null) return false;
                    var src = new ContentsTexSource(capi, Contents);
                    tessThreadTesselator.TesselateShape("shinobiarts-engraver", shape, out contentsMesh, src);
                    meshKey = key;
                }
                mesher.AddMeshData(contentsMesh);
            }
            catch (Exception e)
            {
                Api.Logger.Warning("[shinobiarts] Engraver's block mesh failed: {0}", e.Message);
            }
            return false;
        }

        /// <summary>Textures for the item lying on the block: metal for dies, cloth + (emblem) plate for headbands.</summary>
        class ContentsTexSource : ITexPositionSource
        {
            readonly ICoreClientAPI capi;
            readonly ItemStack s;
            public ContentsTexSource(ICoreClientAPI capi, ItemStack s) { this.capi = capi; this.s = s; }
            public Size2i AtlasSize => capi.BlockTextureAtlas.Size;

            static AssetLocation Loc(ItemStack s, string code)
            {
                var v = s.Collectible.Variant;
                switch (code)
                {
                    case "band": return new AssetLocation("shinobiarts", "item/gear/band-" + (v?["cloth"] ?? "blue"));
                    case "plate": return HeadbandSystem.Client?.PlateTextureFor(s) ?? new AssetLocation("shinobiarts", "item/gear/plate-plain");
                    default: return new AssetLocation("game", "block/metal/ingot/" + (v?["metal"] ?? "iron"));
                }
            }

            public static AssetLocation[] Locations(ItemStack s) =>
                HeadbandSystem.IsDie(s.Collectible) ? new[] { Loc(s, "metal") } : new[] { Loc(s, "band"), Loc(s, "plate") };

            public TextureAtlasPosition this[string code]
            {
                get
                {
                    var pos = capi.BlockTextureAtlas[Loc(s, code)];
                    return pos ?? capi.BlockTextureAtlas.UnknownTexturePosition;
                }
            }
        }
    }
}
