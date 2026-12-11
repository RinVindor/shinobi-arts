using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Client asks for the glyph guides of the seals it knows (sent when the paint window opens).</summary>
    [ProtoContract]
    public class SealGlyphRequestPacket { [ProtoMember(1)] public bool Dummy; }

    /// <summary>Server -> client: glyphs of the painted-seal Fūinjutsu this player knows, and nothing else.</summary>
    [ProtoContract]
    public class SealGlyphsPacket
    {
        [ProtoMember(1)] public string[] Codes;
        [ProtoMember(2)] public string[] Names;
        [ProtoMember(3)] public byte[][] Glyphs;
    }

    /// <summary>Client -> server: paint (or wipe) one page of the parchment or book in the offhand.</summary>
    [ProtoContract]
    public class SealPaintPacket
    {
        [ProtoMember(1)] public int Page;
        [ProtoMember(2)] public byte[] Pixels;
    }

    /// <summary>
    /// Painting Fūinjutsu seals. Hold the fude brush, put a parchment or book in the offhand, and
    /// sneak + right-click in the air: the seal window opens on its pages. One black pigment per newly inked
    /// pixel, wiping is free. Glyph guides are sent only for the jutsu you know.
    /// </summary>
    public class FuinSealSystem : ModSystem
    {
        public const string ChannelName = "shinobiarts-fuin";

        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        GuiDialogPaintSeal dialog;
        public SealGlyphsPacket KnownGlyphs;

        ShinobiConfig Config => (sapi?.ModLoader ?? capi?.ModLoader)?.GetModSystem<ChakraSystem>()?.Config;
        public long Seed => sapi.World.Seed;

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName)
                .RegisterMessageType<SealGlyphRequestPacket>()
                .RegisterMessageType<SealGlyphsPacket>()
                .RegisterMessageType<SealPaintPacket>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api.Network.GetChannel(ChannelName)
                .SetMessageHandler<SealGlyphRequestPacket>(OnGlyphRequest)
                .SetMessageHandler<SealPaintPacket>(OnPaint);
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Network.GetChannel(ChannelName).SetMessageHandler<SealGlyphsPacket>(p =>
            {
                KnownGlyphs = p;
                dialog?.OnGlyphs();
            });
        }

        // ---------------- client ----------------

        public void ClientOpenPaint()
        {
            if (capi == null) return;
            if (dialog != null && dialog.IsOpened()) return;
            var off = capi.World.Player.InventoryManager.OffhandHotbarSlot;
            if (off?.Itemstack == null || !FuinSeals.CanHoldSeals(off.Itemstack)) return;
            dialog = new GuiDialogPaintSeal(capi, this, off);
            dialog.TryOpen();
            capi.Network.GetChannel(ChannelName).SendPacket(new SealGlyphRequestPacket());
        }

        /// <summary>Client: ask for the glyphs of the jutsu we know (the book window uses them to tell what a sealed page is).</summary>
        public void RequestGlyphs() => capi?.Network.GetChannel(ChannelName).SendPacket(new SealGlyphRequestPacket());

        public void SubmitPaint(int page, bool[] px)
        {
            capi.Network.GetChannel(ChannelName).SendPacket(new SealPaintPacket { Page = page, Pixels = FuinSeals.Pack(px) });
        }

        // ---------------- server ----------------

        void OnGlyphRequest(IServerPlayer player, SealGlyphRequestPacket p)
        {
            var e = player.Entity;
            var known = FuinSeals.Paintable.Where(d => TestMode.On(e) || JutsuLearning.Knows(e, d.Code)).ToList();
            sapi.Network.GetChannel(ChannelName).SendPacket(new SealGlyphsPacket
            {
                Codes = known.Select(d => d.Code).ToArray(),
                Names = known.Select(d => d.Romaji + " (" + d.English + ")").ToArray(),
                Glyphs = known.Select(d => FuinSeals.Pack(FuinSeals.Glyph(Seed, d.Code))).ToArray()
            }, player);
        }

        void OnPaint(IServerPlayer player, SealPaintPacket p)
        {
            var e = player.Entity;
            var off = player.InventoryManager.OffhandHotbarSlot;
            var stack = off?.Itemstack;
            if (stack == null || !FuinSeals.CanHoldSeals(stack)) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:seal-err-nopage")); return; }
            if (p.Pixels == null || p.Pixels.Length != FuinSeals.Bytes || p.Page < 0 || p.Page >= FuinSeals.PageCount(stack)) return;
            var tree = FuinSeals.Tree(stack, false);
            if (tree != null && tree.HasAttribute("use" + p.Page)) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:seal-err-inuse")); return; }

            var before = FuinSeals.Unpack(FuinSeals.PageBytes(stack, p.Page));
            var after = FuinSeals.Unpack(p.Pixels);
            int added = 0, removed = 0;
            for (int i = 0; i < after.Length; i++)
            {
                if (after[i] && !before[i]) added++;
                else if (!after[i] && before[i]) removed++;
            }
            if (added == 0 && removed == 0) return;

            var cost = new int[Pigments.Count + 1];
            cost[Pigments.IdOf("black")] = added;
            string err = PaintKit.TryCharge(player, cost);
            if (err != null) { player.SendIngameError("shinobiarts-seal", err); return; }
            if (added == 0 && PaintKit.Brushes(player).Count == 0) { player.SendIngameError("shinobiarts-seal", Lang.Get("shinobiarts:paint-err-nobrush")); return; }

            // A stack of parchment: paint one sheet off the stack.
            ItemStack target = stack;
            bool split = stack.StackSize > 1;
            if (split)
            {
                target = stack.Clone();
                target.StackSize = 1;
                stack.StackSize--;
            }
            int level = SkillSystem.GetLevel(e, SkillSystem.Fuinjutsu);
            // Repainting over someone else's ink keeps the higher creator level, so seals can't be "downgraded".
            if (FuinSeals.HasPage(target, p.Page) && FuinSeals.PainterOf(target, p.Page) != player.PlayerUID)
                level = Math.Max(level, FuinSeals.PainterLevel(target, p.Page));
            FuinSeals.SetPage(target, p.Page, p.Pixels, player.PlayerUID, level);
            if (split)
            {
                if (!player.InventoryManager.TryGiveItemstack(target, true))
                    sapi.World.SpawnItemEntity(target, e.Pos.XYZ);
            }
            off.MarkDirty();
        }
    }
}
