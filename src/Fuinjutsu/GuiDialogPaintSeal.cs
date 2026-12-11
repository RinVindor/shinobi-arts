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
    /// Seal painting window. A 32×32 page of the parchment or book in your offhand. Left-click or drag
    /// inks, right-click wipes. If you know a painted-seal jutsu, pick it as a faint guide; otherwise paint from
    /// memory. Nothing is spent until Paint: one black pigment per newly inked pixel. The window never tells you
    /// whether the painting is a valid seal.
    /// </summary>
    public class GuiDialogPaintSeal : GuiDialog
    {
        readonly FuinSealSystem sys;
        readonly ItemSlot slot;
        int page, pageCount;
        bool[] original, px;
        readonly Stack<bool[]> undo = new();
        int guide = -1;     // index into sys.KnownGlyphs, -1 = none
        int brush = 1;
        bool painting, paintValue;
        int haveInk;
        bool hasBrush, testMode;

        const double Cell = 13;
        const double GridY = 54;
        const double SideX = 32 * Cell + 20;
        ElementBounds gridBounds;

        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;
        public override bool DisableMouseGrab => true;

        public GuiDialogPaintSeal(ICoreClientAPI capi, FuinSealSystem sys, ItemSlot slot) : base(capi)
        {
            this.sys = sys;
            this.slot = slot;
            pageCount = FuinSeals.PageCount(slot.Itemstack);
            // Start on the first blank page.
            page = Enumerable.Range(0, pageCount).FirstOrDefault(i => !FuinSeals.HasPage(slot.Itemstack, i));
            LoadPage();
        }

        void LoadPage()
        {
            original = FuinSeals.Unpack(FuinSeals.PageBytes(slot.Itemstack, page));
            px = (bool[])original.Clone();
            undo.Clear();
        }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            Compose();
        }

        public void OnGlyphs()
        {
            if (IsOpened()) Compose();
        }

        void RefreshTools()
        {
            var plr = capi.World.Player;
            haveInk = PaintKit.Available(plr)[Pigments.IdOf("black")];
            hasBrush = PaintKit.Brushes(plr).Count > 0;
            testMode = TestMode.On(plr.Entity);
        }

        string GuideName => guide >= 0 && sys.KnownGlyphs?.Names != null && guide < sys.KnownGlyphs.Names.Length
            ? sys.KnownGlyphs.Names[guide] : Lang.Get("shinobiarts:seal-guide-none");

        void Compose()
        {
            RefreshTools();
            var dlg = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            gridBounds = ElementBounds.Fixed(0, GridY, 32 * Cell, 32 * Cell);
            int known = sys.KnownGlyphs?.Codes?.Length ?? 0;
            double y = GridY;
            var c = capi.Gui.CreateCompo("shinobiarts-paintseal", dlg)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(Lang.Get("shinobiarts:seal-title", slot.Itemstack.GetName()), () => TryClose())
                .BeginChildElements(bg)
                .AddStaticText(Lang.Get("shinobiarts:seal-hint"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, 30, 32 * Cell + 300, 20))
                .AddDynamicCustomDraw(gridBounds, DrawGrid, "grid")
                // page
                .AddSmallButton("<", () => { Turn(-1); return true; }, ElementBounds.Fixed(SideX, y, 34, 28))
                .AddDynamicText("", CairoFont.WhiteSmallText(), ElementBounds.Fixed(SideX + 40, y + 5, 170, 22), "page")
                .AddSmallButton(">", () => { Turn(1); return true; }, ElementBounds.Fixed(SideX + 216, y, 34, 28));
            y += 40;
            c.AddStaticText(Lang.Get("shinobiarts:seal-guide-label"), CairoFont.WhiteDetailText(), ElementBounds.Fixed(SideX, y, 250, 20));
            y += 22;
            c.AddSmallButton(GuideName, () => { guide = known == 0 ? -1 : (guide + 2) % (known + 1) - 1; Compose(); return true; }, ElementBounds.Fixed(SideX, y, 250, 28), EnumButtonStyle.Small, "guide");
            y += 34;
            if (known == 0) { c.AddStaticText(Lang.Get("shinobiarts:seal-guide-unknown"), CairoFont.WhiteDetailText(), ElementBounds.Fixed(SideX, y, 250, 40)); y += 44; }
            c.AddSmallButton(Lang.Get(brush == 1 ? "shinobiarts:seal-brush-fine" : "shinobiarts:seal-brush-broad"), () => { brush = brush == 1 ? 2 : 1; Compose(); return true; }, ElementBounds.Fixed(SideX, y, 122, 28))
             .AddSmallButton(Lang.Get("shinobiarts:paintmask-undo"), () => { if (undo.Count > 0) { px = undo.Pop(); Changed(); } return true; }, ElementBounds.Fixed(SideX + 128, y, 122, 28));
            y += 34;
            c.AddSmallButton(Lang.Get("shinobiarts:seal-wipe"), () => { Push(); px = new bool[px.Length]; Changed(); return true; }, ElementBounds.Fixed(SideX, y, 250, 28));
            y += 40;
            c.AddDynamicText("", CairoFont.WhiteDetailText(), ElementBounds.Fixed(SideX, y, 250, 110), "status")
             .AddButton(Lang.Get("shinobiarts:paintmask-paint"), OnFinish, ElementBounds.Fixed(SideX, GridY + 32 * Cell - 34, 122, 34), EnumButtonStyle.Normal, "finish")
             .AddButton(Lang.Get("shinobiarts:paintmask-cancel"), () => TryClose(), ElementBounds.Fixed(SideX + 128, GridY + 32 * Cell - 34, 122, 34));
            SingleComposer = c.EndChildElements().Compose();
            Changed();
        }

        void Turn(int d)
        {
            int next = Math.Clamp(page + d, 0, pageCount - 1);
            if (next == page) return;
            page = next;
            LoadPage();
            Changed();
        }

        void Push()
        {
            undo.Push((bool[])px.Clone());
            if (undo.Count > 200) { var keep = undo.Take(150).Reverse().ToArray(); undo.Clear(); foreach (var k in keep) undo.Push(k); }
        }

        int Added() { int n = 0; for (int i = 0; i < px.Length; i++) if (px[i] && !original[i]) n++; return n; }
        int Removed() { int n = 0; for (int i = 0; i < px.Length; i++) if (!px[i] && original[i]) n++; return n; }

        void Changed()
        {
            int added = Added(), removed = Removed();
            var lines = new List<string>();
            bool inUse = FuinSeals.Tree(slot.Itemstack, false)?.HasAttribute("use" + page) == true;
            if (inUse) lines.Add(Lang.Get("shinobiarts:seal-err-inuse"));
            if (!hasBrush) lines.Add(Lang.Get("shinobiarts:paint-err-nobrush"));
            bool shortInk = !testMode && added > haveInk;
            if (testMode) lines.Add(Lang.Get("shinobiarts:paintmask-testmode"));
            else lines.Add(Lang.Get("shinobiarts:seal-ink", haveInk));
            if (shortInk) lines.Add(Lang.Get("shinobiarts:paint-err-pigment", Pigments.NameOf(Pigments.IdOf("black")), added, haveInk));
            if (added == 0 && removed == 0) lines.Add(Lang.Get("shinobiarts:paintmask-nochange"));
            else
            {
                if (added > 0) lines.Add(Lang.Get("shinobiarts:seal-cost", added));
                if (removed > 0) lines.Add(Lang.Get("shinobiarts:seal-wiped", removed));
            }
            if (slot.Itemstack?.StackSize > 1) lines.Add(Lang.Get("shinobiarts:seal-split"));
            SingleComposer?.GetDynamicText("status")?.SetNewText(string.Join("\n", lines));
            SingleComposer?.GetDynamicText("page")?.SetNewText(Lang.Get("shinobiarts:seal-page", page + 1, pageCount));
            var fb = SingleComposer?.GetButton("finish");
            if (fb != null) fb.Enabled = hasBrush && !inUse && !shortInk && (added > 0 || removed > 0);
            SingleComposer?.GetCustomDraw("grid")?.Redraw();
        }

        bool OnFinish()
        {
            if (slot.Itemstack == null || !FuinSeals.CanHoldSeals(slot.Itemstack)) { TryClose(); return true; }
            sys.SubmitPaint(page, (bool[])px.Clone());
            TryClose();
            return true;
        }

        // ---------- drawing ----------

        void DrawGrid(Context ctx, ImageSurface surface, ElementBounds b)
        {
            double cs = b.InnerWidth / 32;
            // paper
            ctx.SetSourceRGBA(0.93, 0.89, 0.78, 1);
            ctx.Rectangle(0, 0, b.InnerWidth, b.InnerHeight);
            ctx.Fill();
            // guide
            bool[] g = null;
            if (guide >= 0 && sys.KnownGlyphs?.Glyphs != null && guide < sys.KnownGlyphs.Glyphs.Length) g = FuinSeals.Unpack(sys.KnownGlyphs.Glyphs[guide]);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    int i = y * 32 + x;
                    if (px[i]) ctx.SetSourceRGBA(0.06, 0.05, 0.05, 1);
                    else if (g != null && g[i]) ctx.SetSourceRGBA(0.55, 0.42, 0.35, 0.45);
                    else continue;
                    ctx.Rectangle(x * cs, y * cs, cs, cs);
                    ctx.Fill();
                }
            // light grid lines every 4 cells
            ctx.SetSourceRGBA(0.4, 0.3, 0.2, 0.18);
            ctx.LineWidth = 1;
            for (int k = 4; k < 32; k += 4)
            {
                ctx.MoveTo(k * cs + 0.5, 0); ctx.LineTo(k * cs + 0.5, b.InnerHeight);
                ctx.MoveTo(0, k * cs + 0.5); ctx.LineTo(b.InnerWidth, k * cs + 0.5);
            }
            ctx.Stroke();
        }

        // ---------- mouse ----------

        bool CellAt(int mx, int my, out int cx, out int cy)
        {
            cx = cy = -1;
            if (gridBounds == null) return false;
            double rx = mx - gridBounds.absX, ry = my - gridBounds.absY;
            if (rx < 0 || ry < 0 || rx >= gridBounds.InnerWidth || ry >= gridBounds.InnerHeight) return false;
            double cs = gridBounds.InnerWidth / 32;
            cx = (int)(rx / cs); cy = (int)(ry / cs);
            return cx >= 0 && cy >= 0 && cx < 32 && cy < 32;
        }

        bool Set(int x, int y, bool v)
        {
            bool any = false;
            for (int dy = 0; dy < brush; dy++)
                for (int dx = 0; dx < brush; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx >= 32 || ny >= 32) continue;
                    int i = ny * 32 + nx;
                    if (px[i] == v) continue;
                    px[i] = v;
                    any = true;
                }
            return any;
        }

        public override void OnMouseDown(MouseEvent args)
        {
            if (CellAt(args.X, args.Y, out int cx, out int cy))
            {
                Push();
                painting = true;
                paintValue = args.Button != EnumMouseButton.Right;
                Set(cx, cy, paintValue);
                Changed();
                args.Handled = true;
                return;
            }
            base.OnMouseDown(args);
        }

        public override void OnMouseMove(MouseEvent args)
        {
            if (painting && CellAt(args.X, args.Y, out int cx, out int cy))
            {
                if (Set(cx, cy, paintValue)) SingleComposer?.GetCustomDraw("grid")?.Redraw();
                args.Handled = true;
                return;
            }
            base.OnMouseMove(args);
        }

        public override void OnMouseUp(MouseEvent args)
        {
            if (painting) { painting = false; Changed(); args.Handled = true; return; }
            base.OnMouseUp(args);
        }
    }
}
