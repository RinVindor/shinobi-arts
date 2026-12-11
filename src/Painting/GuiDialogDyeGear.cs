using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace ShinobiArts
{
    /// <summary>
    /// Dye window: your worn gear and your offhand item on the left, pigments from your palettes on the right.
    /// Dye recolours the chosen item in the chosen pigment (<see cref="GearPaintSystem.WholeDyeCharges"/> charges);
    /// Scrape all puts it back to stock. The server checks brush, palettes and the item again.
    /// Phase 2 adds a Paint tab with front / back / left / right views to this window.
    /// </summary>
    public class GuiDialogDyeGear : GuiDialog
    {
        readonly GearPaintSystem sys;
        List<ItemSlot> slots = new();
        int selItem = -1;
        int selPigment = 2;   // red
        int[] have = new int[Pigments.Count + 1];
        bool hasBrush, testMode;

        const double ListW = 330, RowH = 26, SideX = 350, SideW = 290, SwatchRow = 23;
        ElementBounds listBounds, swatchBounds;

        public override string ToggleKeyCombinationCode => null;

        public GuiDialogDyeGear(ICoreClientAPI capi, GearPaintSystem sys) : base(capi) { this.sys = sys; }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            Reload();
        }

        void Reload()
        {
            var plr = capi.World.Player;
            var prev = selItem >= 0 && selItem < slots.Count ? slots[selItem] : null;
            slots = GearPaintSystem.PaintableSlots(plr);
            selItem = prev != null ? slots.IndexOf(prev) : -1;
            if (selItem < 0 && slots.Count > 0) selItem = 0;
            have = PaintKit.Available(plr);
            hasBrush = PaintKit.Brushes(plr).Count > 0;
            testMode = TestMode.On(plr.Entity);
            Compose();
        }

        void Compose()
        {
            var dlg = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            double top = 30;
            double listH = Math.Max(RowH * 4, RowH * slots.Count);
            double swH = Pigments.Count * SwatchRow;
            double bodyH = Math.Max(listH, swH);
            listBounds = ElementBounds.Fixed(0, top + 22, ListW, listH);
            swatchBounds = ElementBounds.Fixed(SideX, top + 22, SideW, swH);
            double by = top + 22 + bodyH + 10;
            var c = capi.Gui.CreateCompo("shinobiarts-dyegear", dlg)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(Lang.Get("shinobiarts:gearpaint-title"), () => TryClose())
                .BeginChildElements(bg)
                .AddStaticText(Lang.Get("shinobiarts:gearpaint-hint", GearPaintSystem.WholeDyeCharges), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, top - 4, SideX + SideW, 22))
                .AddDynamicCustomDraw(listBounds, DrawList, "list")
                .AddDynamicCustomDraw(swatchBounds, DrawSwatches, "swatches")
                .AddDynamicText("", CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, by, SideX + SideW, 60), "status")
                .AddButton(Lang.Get("shinobiarts:gearpaint-dye"), OnDye, ElementBounds.Fixed(0, by + 66, 150, 34), EnumButtonStyle.Normal, "dye")
                .AddButton(Lang.Get("shinobiarts:gearpaint-scrapeall"), OnScrape, ElementBounds.Fixed(160, by + 66, 150, 34), EnumButtonStyle.Normal, "scrape")
                .AddButton(Lang.Get("shinobiarts:gearpaint-paint"), OnPaint, ElementBounds.Fixed(320, by + 66, 150, 34), EnumButtonStyle.Normal, "paint")
                .AddButton(Lang.Get("shinobiarts:gearpaint-close"), () => TryClose(), ElementBounds.Fixed(SideX + SideW - 120, by + 66, 120, 34));
            SingleComposer = c.EndChildElements().Compose();
            Changed();
        }

        ItemSlot Selected => selItem >= 0 && selItem < slots.Count ? slots[selItem] : null;

        void Changed()
        {
            var lines = new List<string>();
            var s = Selected?.Itemstack;
            int cur = GearPaintSystem.DyeOf(s);
            bool shortOf = !testMode && have[selPigment] < GearPaintSystem.WholeDyeCharges;
            if (slots.Count == 0) lines.Add(Lang.Get("shinobiarts:gearpaint-nothing"));
            if (!hasBrush) lines.Add(Lang.Get("shinobiarts:paint-err-nobrush"));
            if (s != null)
            {
                if (cur == selPigment) lines.Add(Lang.Get("shinobiarts:gearpaint-err-same", s.GetName(), Pigments.NameOf(selPigment)));
                else if (testMode) lines.Add(Lang.Get("shinobiarts:gearpaint-cost-test", s.GetName(), Pigments.NameOf(selPigment)));
                else if (shortOf) lines.Add(Lang.Get("shinobiarts:paint-err-pigment", Pigments.NameOf(selPigment), GearPaintSystem.WholeDyeCharges, have[selPigment]));
                else lines.Add(Lang.Get("shinobiarts:gearpaint-cost", s.GetName(), Pigments.NameOf(selPigment), GearPaintSystem.WholeDyeCharges, have[selPigment]));
            }
            if (!testMode && have.Sum() == 0) lines.Add(Lang.Get("shinobiarts:paintmask-nopalette"));
            SingleComposer?.GetDynamicText("status")?.SetNewText(string.Join("\n", lines));
            var dye = SingleComposer?.GetButton("dye");
            if (dye != null) dye.Enabled = s != null && hasBrush && cur != selPigment && !shortOf;
            var scrape = SingleComposer?.GetButton("scrape");
            if (scrape != null) scrape.Enabled = s != null && GearPaintSystem.IsPainted(s);
            var paint = SingleComposer?.GetButton("paint");
            if (paint != null) paint.Enabled = s != null && hasBrush;
            SingleComposer?.GetCustomDraw("list")?.Redraw();
            SingleComposer?.GetCustomDraw("swatches")?.Redraw();
        }

        bool OnDye()
        {
            var slot = Selected;
            if (slot?.Itemstack == null) return true;
            sys.SubmitDye(slot, selPigment);
            ReloadSoon();
            return true;
        }

        bool OnPaint()
        {
            var slot = Selected;
            if (slot?.Itemstack == null) return true;
            var proj = GearProjection.Build(capi, sys, slot.Itemstack, out string err);
            if (proj == null)
            {
                SingleComposer?.GetDynamicText("status")?.SetNewText(err ?? Lang.Get("shinobiarts:gearpaint-err-noshape"));
                return true;
            }
            TryClose();
            new GuiDialogPaintGear(capi, sys, slot, proj).TryOpen();
            return true;
        }

        bool OnScrape()
        {
            var slot = Selected;
            if (slot?.Itemstack == null) return true;
            sys.SubmitDye(slot, 0);
            ReloadSoon();
            return true;
        }

        /// <summary>The server answers by updating the slot; read it back shortly after.</summary>
        void ReloadSoon() => capi.Event.RegisterCallback(_ => { if (IsOpened()) Reload(); }, 400);

        // ---------- drawing ----------

        static void SetArgb(Context ctx, int c, double a = 1)
        {
            ctx.SetSourceRGBA(((c >> 16) & 255) / 255.0, ((c >> 8) & 255) / 255.0, (c & 255) / 255.0, a);
        }

        string SlotLabel(ItemSlot slot)
        {
            var mgr = capi.World.Player?.InventoryManager;
            if (slot == mgr?.OffhandHotbarSlot) return Lang.Get("shinobiarts:gearpaint-slot-offhand");
            int id = slot.Inventory?.GetSlotId(slot) ?? -1;
            return Enum.IsDefined(typeof(EnumCharacterDressType), id) ? ((EnumCharacterDressType)id).ToString() : "";
        }

        void DrawList(Context ctx, ImageSurface surface, ElementBounds b)
        {
            double rh = GuiElement.scaled(RowH);
            ctx.SelectFontFace("Sans", FontSlant.Normal, FontWeight.Normal);
            ctx.SetFontSize(GuiElement.scaled(13));
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i].Itemstack;
                if (s == null) continue;
                double y = i * rh;
                if (i == selItem)
                {
                    ctx.SetSourceRGBA(1, 0.85, 0.5, 0.25);
                    ctx.Rectangle(0, y, b.InnerWidth, rh - 2);
                    ctx.Fill();
                }
                int dye = GearPaintSystem.DyeOf(s);
                if (dye > 0)
                {
                    SetArgb(ctx, Pigments.ColorOf(dye));
                    ctx.Rectangle(4, y + 4, rh - 8, rh - 8);
                    ctx.Fill();
                }
                else
                {
                    ctx.SetSourceRGBA(0.8, 0.78, 0.72, 0.8);
                    ctx.LineWidth = 1;
                    ctx.Rectangle(4.5, y + 4.5, rh - 9, rh - 9);
                    ctx.Stroke();
                }
                ctx.SetSourceRGBA(0.95, 0.93, 0.88, 1);
                ctx.MoveTo(rh + 4, y + rh * 0.68);
                ctx.ShowText(s.GetName());
                ctx.SetSourceRGBA(0.65, 0.62, 0.58, 1);
                string lab = SlotLabel(slots[i]);
                var ext = ctx.TextExtents(lab);
                ctx.MoveTo(b.InnerWidth - ext.Width - 6, y + rh * 0.68);
                ctx.ShowText(lab);
            }
        }

        void DrawSwatches(Context ctx, ImageSurface surface, ElementBounds b)
        {
            double rh = b.InnerHeight / Pigments.Count;
            ctx.SelectFontFace("Sans", FontSlant.Normal, FontWeight.Normal);
            ctx.SetFontSize(GuiElement.scaled(13));
            for (int id = 1; id <= Pigments.Count; id++)
            {
                double y = (id - 1) * rh;
                if (id == selPigment)
                {
                    ctx.SetSourceRGBA(1, 0.85, 0.5, 0.25);
                    ctx.Rectangle(0, y, b.InnerWidth, rh - 2);
                    ctx.Fill();
                }
                SetArgb(ctx, Pigments.ColorOf(id));
                ctx.Rectangle(4, y + 3, rh - 6, rh - 6);
                ctx.Fill();
                string label = testMode ? Pigments.NameOf(id) : $"{Pigments.NameOf(id)}  {have[id]}";
                if (!testMode && have[id] < GearPaintSystem.WholeDyeCharges) ctx.SetSourceRGBA(0.6, 0.6, 0.6, 1);
                else ctx.SetSourceRGBA(0.95, 0.93, 0.88, 1);
                ctx.MoveTo(rh + 6, y + rh * 0.68);
                ctx.ShowText(label);
            }
        }

        // ---------- mouse ----------

        public override void OnMouseDown(MouseEvent args)
        {
            if (listBounds != null && listBounds.PointInside(args.X, args.Y))
            {
                int i = (int)((args.Y - listBounds.absY) / GuiElement.scaled(RowH));
                if (i >= 0 && i < slots.Count) { selItem = i; Changed(); }
                args.Handled = true;
                return;
            }
            if (swatchBounds != null && swatchBounds.PointInside(args.X, args.Y))
            {
                int id = 1 + (int)((args.Y - swatchBounds.absY) / (swatchBounds.InnerHeight / Pigments.Count));
                if (id >= 1 && id <= Pigments.Count) { selPigment = id; Changed(); }
                args.Handled = true;
                return;
            }
            base.OnMouseDown(args);
        }
    }
}
