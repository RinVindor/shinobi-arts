using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Painting clothing and armor with dyes.
    ///
    /// Any worn item that uses the game's Wearable behaviour (vanilla clothes in all 12 slots, vanilla armor of every
    /// material, Shinobi Arts clothing and gear, most mod clothing) can carry a paint layer in its stack attribute
    /// tree <see cref="AttrTree"/>. Phase 1 stores one value, <c>dye</c> = a <see cref="Pigments"/> id: the whole
    /// garment recoloured in that pigment, keeping the light and dark detail of its own texture. Phase 2 will add
    /// per-pixel layers in the same tree.
    ///
    /// Clay masks, Kage hats and hitai-ate keep their own painters / engraving and are left out.
    ///
    /// Flow: hold a fude brush, sneak + right-click in the air: the dye window lists your worn gear and your offhand
    /// item. Dye spends <see cref="WholeDyeCharges"/> charges of one pigment from your palettes (test mode: free) and
    /// wears the brush; Scrape all is free and refunds nothing. Clients draw the dyed textures themselves from the
    /// stack attribute (GearPaintClient), the same hooks the clay masks use, so it shows worn, held and in the inventory.
    /// </summary>
    public partial class GearPaintSystem : ModSystem
    {
        public const string ChannelName = "shinobiarts-gearpaint";
        public const string AttrTree = "saGearPaint";
        /// <summary>2 L of dye, as vanilla spends to dye one piece of cloth.</summary>
        public const int WholeDyeCharges = 200;

        ICoreAPI api;
        ICoreServerAPI sapi;
        IServerNetworkChannel serverChannel;

        public override double ExecuteOrder() => 0.47;

        public override void Start(ICoreAPI api)
        {
            this.api = api;
            api.RegisterCollectibleBehaviorClass("ShinobiGearPaintBrush", typeof(CollectibleBehaviorGearPaintBrush));
            api.Network.RegisterChannel(ChannelName)
                .RegisterMessageType<GearDyePacket>()
                .RegisterMessageType<GearRefreshPacket>()
                .RegisterMessageType<GearPaintPacket>();
        }

        public override void Dispose()
        {
            DisposeClient();
            base.Dispose();
        }

        // ================= what can be painted =================

        /// <summary>True for a worn item (Wearable behaviour) that is not one of the mod's own painted / engraved pieces.</summary>
        public static bool IsPaintable(ItemStack s)
        {
            var c = s?.Collectible;
            if (c?.Code == null || c is ItemClayMask) return false;
            if (c.Code.Domain == "shinobiarts")
            {
                string p = c.Code.Path;
                if (p.StartsWith("claymask") || p.StartsWith("kagehat") || p.StartsWith("hitaiate")) return false;
            }
            if (c.CollectibleBehaviors == null) return false;
            foreach (var b in c.CollectibleBehaviors)
            {
                // CollectibleBehaviorWearable and CollectibleBehaviorWearableAttachment (looked up by name so a
                // game update that moves them does not break loading)
                var t = b?.GetType();
                while (t != null && t != typeof(object))
                {
                    if (t.Name == "CollectibleBehaviorWearableAttachment") return true;
                    t = t.BaseType;
                }
            }
            return false;
        }

        /// <summary>Whole-garment dye pigment id, 0 = none.</summary>
        public static int DyeOf(ItemStack s) => s?.Attributes?.GetTreeAttribute(AttrTree)?.GetInt("dye") ?? 0;

        /// <summary>Dyed or with any painted pixels.</summary>
        public static bool IsPainted(ItemStack s) => DyeOf(s) > 0 || (s?.Attributes?.GetTreeAttribute(AttrTree)?.GetTreeAttribute("px")?.Count ?? 0) > 0;

        // ---------- painted pixels ----------
        // saGearPaint/px/<texture> = bytes: width (u16 LE), height (u16 LE), then the deflated grid of width x height
        // pigment ids (0 = unpainted), one per pixel of that stock texture. <texture> is the stock texture as
        // domain:path without "textures/" and ".png" (TexKey), so every texture code that uses the same picture shares
        // the paint, as the pixels themselves are shared.

        public const int MaxLayerSide = 512, MaxLayers = 12, MaxStoredBytes = 48 * 1024;

        public static string TexKey(AssetLocation loc)
        {
            if (loc == null) return null;
            string path = loc.Path ?? "";
            if (path.StartsWith("textures/")) path = path.Substring(9);
            if (path.EndsWith(".png")) path = path.Substring(0, path.Length - 4);
            return (loc.Domain ?? "game") + ":" + path;
        }

        public class Layer { public int W, H; public byte[] Px; }

        /// <summary>Stored (deflated) layers by texture key, without unpacking. Empty when none.</summary>
        public static Dictionary<string, byte[]> StoredLayers(ItemStack s)
        {
            var d = new Dictionary<string, byte[]>();
            var t = s?.Attributes?.GetTreeAttribute(AttrTree)?.GetTreeAttribute("px");
            if (t == null) return d;
            foreach (var kv in t)
                if (kv.Value is ByteArrayAttribute b && b.value != null && b.value.Length > 4) d[kv.Key] = b.value;
            return d;
        }

        public static Layer Unpack(byte[] stored)
        {
            try
            {
                if (stored == null || stored.Length < 5) return null;
                int w = stored[0] | (stored[1] << 8), h = stored[2] | (stored[3] << 8);
                if (w < 1 || h < 1 || w > MaxLayerSide || h > MaxLayerSide) return null;
                var px = new byte[w * h];
                using var ms = new System.IO.MemoryStream(stored, 4, stored.Length - 4);
                using var z = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Decompress);
                int read = 0, n;
                while (read < px.Length && (n = z.Read(px, read, px.Length - read)) > 0) read += n;
                if (read != px.Length) return null;
                return new Layer { W = w, H = h, Px = px };
            }
            catch { return null; }
        }

        public static byte[] Pack(int w, int h, byte[] px)
        {
            using var ms = new System.IO.MemoryStream();
            ms.WriteByte((byte)(w & 255)); ms.WriteByte((byte)(w >> 8)); ms.WriteByte((byte)(h & 255)); ms.WriteByte((byte)(h >> 8));
            using (var z = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true)) z.Write(px, 0, px.Length);
            return ms.ToArray();
        }

        static bool AnyPaint(byte[] px) { foreach (var b in px) if (b != 0) return true; return false; }

        static void SetDye(ItemStack s, int id)
        {
            if (id <= 0) { s.Attributes.RemoveAttribute(AttrTree); return; }   // Scrape all: dye and paint
            s.Attributes.GetOrAddTreeAttribute(AttrTree).SetInt("dye", id);
        }

        /// <summary>Slots the dye window offers: worn gear (character inventory) and the offhand, paintable items only.</summary>
        public static List<ItemSlot> PaintableSlots(IPlayer player)
        {
            var list = new List<ItemSlot>();
            var mgr = player?.InventoryManager;
            if (mgr == null) return list;
            var chr = mgr.GetOwnInventory(GlobalConstants.characterInvClassName);
            if (chr != null)
                for (int i = 0; i < chr.Count; i++)
                    if (IsPaintable(chr[i]?.Itemstack)) list.Add(chr[i]);
            var off = mgr.OffhandHotbarSlot;
            if (IsPaintable(off?.Itemstack)) list.Add(off);
            return list;
        }

        // ================= server =================

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            serverChannel = api.Network.GetChannel(ChannelName);
            serverChannel.SetMessageHandler<GearDyePacket>(OnDye);
            serverChannel.SetMessageHandler<GearPaintPacket>(OnPaint);
            api.Event.SaveGameLoaded += () => RegisterCommands(api);
        }

        static void Tell(IServerPlayer p, string msg) => p?.SendMessage(GlobalConstants.GeneralChatGroup, msg, EnumChatType.Notification);
        static void Error(IServerPlayer p, string msg) => p?.SendIngameError("gearpaint", msg);

        void OnDye(IServerPlayer p, GearDyePacket pk)
        {
            if (p == null || pk == null) return;
            var inv = p.InventoryManager.GetInventory(pk.InventoryId ?? "");
            if (inv == null || !p.InventoryManager.Inventories.Values.Contains(inv) || pk.SlotId < 0 || pk.SlotId >= inv.Count)
            {
                Error(p, Lang.Get("shinobiarts:gearpaint-err-moved"));
                return;
            }
            var slot = inv[pk.SlotId];
            var stack = slot?.Itemstack;
            if (!IsPaintable(stack) || stack.Collectible.Code.ToString() != pk.Code)
            {
                Error(p, Lang.Get("shinobiarts:gearpaint-err-moved"));
                return;
            }
            string name = stack.GetName();
            if (pk.Pigment <= 0)
            {
                if (!IsPainted(stack)) return;
                SetDye(stack, 0);
                slot.MarkDirty();
                Refresh(p);
                Tell(p, Lang.Get("shinobiarts:gearpaint-scraped", name));
                return;
            }
            if (pk.Pigment > Pigments.Count) return;
            if (DyeOf(stack) == pk.Pigment) { Error(p, Lang.Get("shinobiarts:gearpaint-err-same", name, Pigments.NameOf(pk.Pigment))); return; }
            var cost = new int[Pigments.Count + 1];
            cost[pk.Pigment] = WholeDyeCharges;
            string err = PaintKit.TryCharge(p, cost);
            if (err != null) { Error(p, err); return; }
            SetDye(stack, pk.Pigment);
            slot.MarkDirty();
            Refresh(p);
            Tell(p, Lang.Get("shinobiarts:gearpaint-dyed", name, Pigments.NameOf(pk.Pigment), WholeDyeCharges));
        }

        /// <summary>
        /// Painted pixels from the paint window: the full new layer of every texture the item's paint touches. Each
        /// newly painted pixel costs 1 charge of its pigment, scraping is free (PaintKit.TryCharge also wears the brush).
        /// </summary>
        void OnPaint(IServerPlayer p, GearPaintPacket pk)
        {
            if (p == null || pk?.Layers == null) return;
            var inv = p.InventoryManager.GetInventory(pk.InventoryId ?? "");
            if (inv == null || !p.InventoryManager.Inventories.Values.Contains(inv) || pk.SlotId < 0 || pk.SlotId >= inv.Count)
            {
                Error(p, Lang.Get("shinobiarts:gearpaint-err-moved"));
                return;
            }
            var slot = inv[pk.SlotId];
            var stack = slot?.Itemstack;
            if (!IsPaintable(stack) || stack.Collectible.Code.ToString() != pk.Code)
            {
                Error(p, Lang.Get("shinobiarts:gearpaint-err-moved"));
                return;
            }
            if (pk.Layers.Count > MaxLayers) return;
            var old = StoredLayers(stack);
            var next = new Dictionary<string, byte[]>(old);
            var cost = new int[Pigments.Count + 1];
            int scraped = 0;
            foreach (var l in pk.Layers)
            {
                if (l?.Tex == null || l.Data == null) return;
                var lay = Unpack(l.Data);
                if (lay == null) { Error(p, Lang.Get("shinobiarts:gearpaint-err-bad")); return; }
                // the texture must exist (keeps junk keys out of the item)
                var loc = new AssetLocation(l.Tex);
                if (sapi.Assets.TryGet(new AssetLocation(loc.Domain, "textures/" + loc.Path + ".png"), false) == null) { Error(p, Lang.Get("shinobiarts:gearpaint-err-bad")); return; }
                Layer prev = old.TryGetValue(l.Tex, out var ob) ? Unpack(ob) : null;
                if (prev != null && (prev.W != lay.W || prev.H != lay.H)) prev = null;
                for (int i = 0; i < lay.Px.Length; i++)
                {
                    int v = lay.Px[i];
                    if (v > Pigments.Count) { Error(p, Lang.Get("shinobiarts:gearpaint-err-bad")); return; }
                    int was = prev?.Px[i] ?? 0;
                    if (v == was) continue;
                    if (v != 0) cost[v]++;
                    else scraped++;
                }
                if (AnyPaint(lay.Px)) next[l.Tex] = Pack(lay.W, lay.H, lay.Px);
                else next.Remove(l.Tex);
            }
            int total = cost.Sum();
            if (total == 0 && scraped == 0) return;
            if (next.Values.Sum(b => b.Length) > MaxStoredBytes) { Error(p, Lang.Get("shinobiarts:gearpaint-err-toobig")); return; }
            string err = PaintKit.TryCharge(p, cost);
            if (err != null) { Error(p, err); return; }
            var tree = stack.Attributes.GetOrAddTreeAttribute(AttrTree);
            tree.RemoveAttribute("px");
            if (next.Count > 0)
            {
                var pxTree = tree.GetOrAddTreeAttribute("px");
                foreach (var kv in next) pxTree.SetBytes(kv.Key, kv.Value);
            }
            if (tree.Count == 0) stack.Attributes.RemoveAttribute(AttrTree);
            slot.MarkDirty();
            Refresh(p);
            var used = Enumerable.Range(1, Pigments.Count).Where(id => cost[id] > 0).Select(id => $"{cost[id]} {Pigments.NameOf(id)}");
            Tell(p, total > 0
                ? Lang.Get("shinobiarts:gearpaint-painted", stack.GetName(), total, string.Join(", ", used)) + (scraped > 0 ? " " + Lang.Get("shinobiarts:gearpaint-unpainted", scraped) : "")
                : Lang.Get("shinobiarts:gearpaint-unpainted", scraped));
        }

        /// <summary>Tells every client to rebuild this player's model, so worn gear shows its new colour.</summary>
        void Refresh(IServerPlayer p)
        {
            if (p?.Entity == null) return;
            serverChannel.BroadcastPacket(new GearRefreshPacket { EntityId = p.Entity.EntityId });
        }

        // ================= admin commands =================

        void RegisterCommands(ICoreServerAPI api)
        {
            var root = api.ChatCommands.Get("shinobi");
            if (root == null) { api.Logger.Warning("[shinobiarts] Gear painting: /shinobi missing, no dye commands."); return; }
            var parsers = api.ChatCommands.Parsers;
            root.BeginSubCommand("dye").WithDescription(
                    "Gear dye tests (free): dye <player> list | dye <player> <slot|all|offhand> <pigment|clear>. Slots are the worn gear slot numbers from 'list'. Pigments: " + string.Join(", ", Pigments.Codes) + ".")
                .WithArgs(parsers.Word("player"), parsers.Word("slot"), parsers.OptionalWord("pigment"))
                .HandleWith(OnDyeCmd).EndSubCommand();
        }

        TextCommandResult OnDyeCmd(TextCommandCallingArgs a)
        {
            string who = (string)a[0], which = (string)a[1], pig = (string)a[2];
            var plr = sapi.World.AllOnlinePlayers.FirstOrDefault(x => string.Equals(x.PlayerName, who, StringComparison.OrdinalIgnoreCase)) as IServerPlayer;
            if (plr == null) return TextCommandResult.Error("No online player named " + who + ".");
            var chr = plr.InventoryManager.GetOwnInventory(GlobalConstants.characterInvClassName);
            if (which == "list")
            {
                var lines = new List<string>();
                if (chr != null)
                    for (int i = 0; i < chr.Count; i++)
                    {
                        var s = chr[i]?.Itemstack;
                        if (s == null) continue;
                        lines.Add($"{i}: {s.GetName()}" + (IsPaintable(s) ? (DyeOf(s) > 0 ? " [dyed " + Pigments.NameOf(DyeOf(s)) + "]" : "") + (StoredLayers(s).Count > 0 ? " [painted]" : "") : " (not paintable)"));
                    }
                var off = plr.InventoryManager.OffhandHotbarSlot?.Itemstack;
                if (off != null) lines.Add("offhand: " + off.GetName() + (IsPaintable(off) ? "" : " (not paintable)"));
                return TextCommandResult.Success(lines.Count == 0 ? "Nothing worn." : string.Join("\n", lines));
            }
            if (pig == null) return TextCommandResult.Error("Give a pigment (" + string.Join(", ", Pigments.Codes) + ") or clear.");
            int id = pig == "clear" ? 0 : Pigments.IdOf(pig);
            if (pig != "clear" && id == 0) return TextCommandResult.Error("Unknown pigment " + pig + ".");
            var slots = new List<ItemSlot>();
            if (which == "all") slots.AddRange(PaintableSlots(plr).Where(s => s.Inventory == chr));
            else if (which == "offhand") slots.Add(plr.InventoryManager.OffhandHotbarSlot);
            else if (int.TryParse(which, out int n) && chr != null && n >= 0 && n < chr.Count) slots.Add(chr[n]);
            else return TextCommandResult.Error("Slot must be a number from 'list', all or offhand.");
            int done = 0;
            foreach (var slot in slots)
            {
                if (!IsPaintable(slot?.Itemstack)) continue;
                SetDye(slot.Itemstack, id);
                slot.MarkDirty();
                done++;
            }
            if (done == 0) return TextCommandResult.Error("Nothing paintable there.");
            Refresh(plr);
            return TextCommandResult.Success(id == 0 ? $"Cleared the dye on {done} item(s)." : $"Dyed {done} item(s) {Pigments.NameOf(id)}.");
        }
    }

    /// <summary>Fude brush: sneak + right-click in the air opens the dye window for your worn gear.</summary>
    public class CollectibleBehaviorGearPaintBrush : CollectibleBehavior
    {
        public CollectibleBehaviorGearPaintBrush(CollectibleObject collObj) : base(collObj) { }

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handHandling, ref EnumHandling handling)
        {
            if (!firstEvent || blockSel != null || entitySel != null || byEntity?.Controls?.ShiftKey != true) return;
            handHandling = EnumHandHandling.PreventDefault;
            handling = EnumHandling.PreventSubsequent;
            if (byEntity.World.Side != EnumAppSide.Client) return;
            // With a parchment or book in the offhand, the brush paints Fūinjutsu seals instead.
            var off = (byEntity as EntityPlayer)?.Player?.InventoryManager?.OffhandHotbarSlot;
            if (off?.Itemstack != null && FuinSeals.CanHoldSeals(off.Itemstack))
                byEntity.World.Api.ModLoader.GetModSystem<FuinSealSystem>()?.ClientOpenPaint();
            else
                byEntity.World.Api.ModLoader.GetModSystem<GearPaintSystem>()?.ClientOpenDyeWindow();
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot, ref EnumHandling handling)
        {
            return new[]
            {
                new WorldInteraction { ActionLangCode = "shinobiarts:heldhelp-gearpaint", HotKeyCode = "shift", MouseButton = EnumMouseButton.Right }
            };
        }
    }

    /// <summary>Dye (Pigment 1..N) or scrape (Pigment 0) the item in InventoryId / SlotId, which must hold Code.</summary>
    [ProtoContract]
    public class GearDyePacket
    {
        [ProtoMember(1)] public string InventoryId;
        [ProtoMember(2)] public int SlotId;
        [ProtoMember(3)] public string Code;
        [ProtoMember(4)] public int Pigment;
    }

    /// <summary>Painted pixels for the item in InventoryId / SlotId (which must hold Code): new full layers, deflated (GearPaintSystem.Pack).</summary>
    [ProtoContract]
    public class GearPaintPacket
    {
        [ProtoMember(1)] public string InventoryId;
        [ProtoMember(2)] public int SlotId;
        [ProtoMember(3)] public string Code;
        [ProtoMember(4)] public List<GearLayerData> Layers;
    }

    [ProtoContract]
    public class GearLayerData
    {
        [ProtoMember(1)] public string Tex;
        [ProtoMember(2)] public byte[] Data;
    }

    /// <summary>Server to clients: rebuild this entity's model (its worn gear changed colour).</summary>
    [ProtoContract]
    public class GearRefreshPacket
    {
        [ProtoMember(1)] public long EntityId;
    }
}
