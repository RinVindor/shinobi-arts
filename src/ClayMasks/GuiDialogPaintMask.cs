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
    /// Mask paint window. The grid is the front of the mask (what people see when they face you), one
    /// cell = one texture pixel. Left-click or drag paints with the chosen pigment, right-click scrapes back to bare
    /// clay. Fill floods a same-coloured area, Mirror paints both halves at once. Nothing is spent until Paint:
    /// the server then takes 1 pigment from your palettes per newly painted cell and wears your brush.
    /// "trace an image" (shared <see cref="TraceImage"/>, client only) shown over the grid, and Apply image,
    /// which sets every paintable cell to the nearest colour you can paint with (an edit like any other: undoable,
    /// charged by the server only when you press Paint).
    /// </summary>
    public class GuiDialogPaintMask : GuiDialog
    {
        readonly ClayMaskSystem sys;
        readonly ItemSlot slot;
        readonly string style;
        readonly byte[] original;
        byte[] paint;
        readonly Stack<byte[]> undo = new();
        int selected = 2;          // pigment id; 0 = scrape. Default red.
        bool fill, mirror = true;
        bool painting; byte paintValue;
        int[] have = new int[Pigments.Count + 1];
        bool hasBrush, testMode;

        readonly bool[] holes;
        const double Cell = 11;
        const double GridX = 0, GridY = 30;
        const double SideX = 372, SwatchRow = 23;
        ElementBounds gridBounds, swatchBounds;

        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;
        public override bool DisableMouseGrab => true;

        public GuiDialogPaintMask(ICoreClientAPI capi, ClayMaskSystem sys, ItemSlot slot) : base(capi)
        {
            this.sys = sys;
            this.slot = slot;
            style = ItemClayMask.StyleOf(slot.Itemstack);
            holes = ItemClayMask.HolesOf(slot.Itemstack);
            original = ClayMaskData.Clean(style, ItemClayMask.PaintOf(slot.Itemstack), holes);
            paint = (byte[])original.Clone();
        }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            RefreshTools();
            Compose();
        }

        void RefreshTools()
        {
            var plr = capi.World.Player;
            have = PaintKit.Available(plr);
            hasBrush = PaintKit.Brushes(plr).Count > 0;
            testMode = TestMode.On(plr.Entity);
        }

        void Compose()
        {
            var dlg = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            gridBounds = ElementBounds.Fixed(GridX, GridY + 24, ClayMaskData.W * Cell, ClayMaskData.H * Cell);
            swatchBounds = ElementBounds.Fixed(SideX, GridY + 24, 290, (Pigments.Count + 1) * SwatchRow);
            double ty = GridY + 24 + (Pigments.Count + 1) * SwatchRow + 8;
            double sy = ty + 70;
            string title = Lang.Get("shinobiarts:paintmask-title", slot.Itemstack.GetName());
            double oy = GridY + 24 + ClayMaskData.H * Cell + 10;   // trace image section under the grid
            var trace = Trace;
            var c = capi.Gui.CreateCompo("shinobiarts-paintmask", dlg)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(title, () => TryClose())
                .BeginChildElements(bg)
                .AddStaticText(Lang.Get("shinobiarts:paintmask-hint"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(GridX, GridY, 620, 22))
                .AddDynamicCustomDraw(gridBounds, DrawGrid, "grid")
                .AddDynamicCustomDraw(swatchBounds, DrawSwatches, "swatches")
                .AddSmallButton(Lang.Get(fill ? "shinobiarts:paintmask-tool-fill" : "shinobiarts:paintmask-tool-brush"), () => { fill = !fill; Compose(); return true; }, ElementBounds.Fixed(SideX, ty, 140, 28), EnumButtonStyle.Small, "tool")
                .AddSmallButton(Lang.Get(mirror ? "shinobiarts:paintmask-mirror-on" : "shinobiarts:paintmask-mirror-off"), () => { mirror = !mirror; Compose(); return true; }, ElementBounds.Fixed(SideX + 150, ty, 140, 28), EnumButtonStyle.Small, "mirror")
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-undo"), () => { if (undo.Count > 0) { paint = undo.Pop(); Changed(); } return true; }, ElementBounds.Fixed(SideX, ty + 34, 140, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-scrapeall"), () => { Push(); paint = ClayMaskData.NewPaint(); Changed(); return true; }, ElementBounds.Fixed(SideX + 150, ty + 34, 140, 28))
                .AddDynamicText("", CairoFont.WhiteDetailText(), ElementBounds.Fixed(SideX, sy, 290, 96), "status")
                .AddButton(Lang.Get("shinobiarts:paintmask-paint"), OnFinish, ElementBounds.Fixed(SideX, GridY + 24 + ClayMaskData.H * Cell - 30, 140, 34), EnumButtonStyle.Normal, "finish")
                .AddButton(Lang.Get("shinobiarts:paintmask-cancel"), () => TryClose(), ElementBounds.Fixed(SideX + 150, GridY + 24 + ClayMaskData.H * Cell - 30, 140, 34))
                // trace image: a picture from this computer shown over the grid; never sent to the server
                .AddStaticText(Lang.Get("shinobiarts:paintmask-trace-label"), CairoFont.WhiteDetailText(), ElementBounds.Fixed(GridX, oy + 2, 662, 20))
                .AddTextInput(ElementBounds.Fixed(GridX, oy + 24, 302, 28), t => TraceImage.LastPath = t, CairoFont.TextInput(), "overlaypath")
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-load"), OnLoadTrace, ElementBounds.Fixed(GridX + 308, oy + 24, 78, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-folder"), () => { SetTraceStatus(TraceImage.OpenFolder()); return true; }, ElementBounds.Fixed(GridX + 392, oy + 24, 82, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-fade"), () => { trace.NextFade(); TraceChanged(); return true; }, ElementBounds.Fixed(GridX, oy + 58, 90, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-showhide"), () => { trace.ToggleShown(); TraceChanged(); return true; }, ElementBounds.Fixed(GridX + 96, oy + 58, 90, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-fit"), () => { trace.ToggleFit(); TraceChanged(); return true; }, ElementBounds.Fixed(GridX + 192, oy + 58, 90, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-apply"), OnApplyTrace, ElementBounds.Fixed(GridX + 288, oy + 58, 112, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-remove"), () => { trace.Remove(); TraceChanged(); return true; }, ElementBounds.Fixed(GridX + 406, oy + 58, 90, 28));
            // Size and position of the picture
            c = TraceImage.AddViewButtons(c, GridX, oy + 92, () => Trace, TraceChanged)
                .AddDynamicText("", CairoFont.WhiteSmallText(), ElementBounds.Fixed(GridX, oy + 126, 662, 40), "overlaystatus");
            SingleComposer = c.EndChildElements().Compose();
            if (TraceImage.LastPath != null) TextInputCompat.Set(SingleComposer.GetTextInput("overlaypath"), TraceImage.LastPath);
            SetTraceStatus(trace.Status());
            Changed();
        }

        void Push()
        {
            undo.Push((byte[])paint.Clone());
            while (undo.Count > 200) { var keep = undo.Reverse().Skip(1).ToArray(); undo.Clear(); foreach (var k in keep) undo.Push(k); }
        }

        int[] Cost()
        {
            var cost = new int[Pigments.Count + 1];
            for (int i = 0; i < paint.Length; i++)
                if (paint[i] != original[i] && paint[i] != 0) cost[paint[i]]++;
            return cost;
        }

        void Changed()
        {
            var cost = Cost();
            int total = cost.Sum();
            int scraped = 0;
            for (int i = 0; i < paint.Length; i++) if (paint[i] != original[i] && paint[i] == 0) scraped++;
            var lines = new List<string>();
            bool short_ = false;
            if (!hasBrush) lines.Add(Lang.Get("shinobiarts:paint-err-nobrush"));
            if (testMode) lines.Add(Lang.Get("shinobiarts:paintmask-testmode"));
            else
                for (int id = 1; id <= Pigments.Count; id++)
                    if (cost[id] > have[id]) { short_ = true; lines.Add(Lang.Get("shinobiarts:paint-err-pigment", Pigments.NameOf(id), cost[id], have[id])); }
            if (total == 0 && scraped == 0) lines.Add(Lang.Get("shinobiarts:paintmask-nochange"));
            else
            {
                if (total > 0) lines.Add(Lang.Get("shinobiarts:paintmask-cost", total, Math.Max(1, (total + Pigments.CellsPerBrushWear - 1) / Pigments.CellsPerBrushWear)));
                if (scraped > 0) lines.Add(Lang.Get("shinobiarts:paint-scraped", scraped));
            }
            if (!testMode && have.Sum() == 0) lines.Add(Lang.Get("shinobiarts:paintmask-nopalette"));
            SingleComposer?.GetDynamicText("status")?.SetNewText(string.Join("\n", lines));
            var fb = SingleComposer?.GetButton("finish");
            if (fb != null) fb.Enabled = hasBrush && !short_ && (total > 0 || scraped > 0);
            Redraw();
        }

        void Redraw()
        {
            SingleComposer?.GetCustomDraw("grid")?.Redraw();
            SingleComposer?.GetCustomDraw("swatches")?.Redraw();
        }

        bool OnFinish()
        {
            sys.SubmitPaint(slot, style, (byte[])paint.Clone());
            TryClose();
            return true;
        }

        // ---------- trace image ----------

        TraceImage trace;
        TraceImage Trace
        {
            get
            {
                if (trace != null) return trace;
                trace = new TraceImage(capi, ClayMaskData.W, ClayMaskData.H, "filling the mask");
                // Fit the picture to the mask itself (the cells this window shows), not the whole 32 x 44
                // texture canvas, which also holds unused space above and around the mask.
                int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
                for (int y = 0; y < ClayMaskData.H; y++)
                    for (int x = 0; x < ClayMaskData.W; x++)
                        if (ClayMaskData.OnMask(style, x, y))
                        {
                            x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y);
                        }
                if (x1 >= 0) trace.SetFitArea(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
                return trace;
            }
        }

        void SetTraceStatus(string text) => SingleComposer?.GetDynamicText("overlaystatus")?.SetNewText(text);

        void TraceChanged()
        {
            SetTraceStatus(Trace.Status());
            Redraw();
        }

        bool OnLoadTrace()
        {
            string err = Trace.Load();
            if (err != null) SetTraceStatus(err);
            else TraceChanged();
            return true;
        }

        /// <summary>
        /// Every paintable cell (on the mask, not cut out by the eye holes) gets the colour nearest to the image
        /// there, as seen over bare clay: bare clay, the cell's current pigment, or a pigment you have enough of for
        /// all the cells changed so far (test mode: any). Nothing is spent until Paint; Undo restores.
        /// </summary>
        bool OnApplyTrace()
        {
            var cells = Trace.Cells;
            if (cells == null) { SetTraceStatus(Lang.Get("shinobiarts:paintmask-trace-first")); return true; }
            RefreshTools();
            int W = ClayMaskData.W, H = ClayMaskData.H, n = Pigments.Count;
            var budget = new int[n + 1];
            for (int id = 1; id <= n; id++) budget[id] = testMode ? int.MaxValue : have[id];
            var colors = new int[n + 1];
            colors[0] = ClayMaskData.ClayWhite;
            for (int id = 1; id <= n; id++) colors[id] = Pigments.ColorOf(id);
            var next = (byte[])paint.Clone();
            var order = new int[n + 1];
            var dist = new double[n + 1];
            int painted = 0, substituted = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (!ClayMaskData.OnMask(style, x, y, holes)) continue;
                    int i = y * W + x;
                    int seen = TraceImage.Over(cells[i], ClayMaskData.ClayWhite);
                    for (int id = 0; id <= n; id++) { order[id] = id; dist[id] = TraceImage.Distance(seen, colors[id]); }
                    Array.Sort((double[])dist.Clone(), order);
                    int pick = 0;
                    foreach (int id in order)
                        if (id == 0 || id == original[i] || budget[id] > 0) { pick = id; break; }
                    if (pick != order[0]) substituted++;
                    if (pick != 0 && pick != original[i]) budget[pick]--;
                    next[i] = (byte)pick;
                    if (pick != 0) painted++;
                }
            if (next.SequenceEqual(paint)) { SetTraceStatus(Lang.Get("shinobiarts:paintmask-nochange")); return true; }
            Push();
            paint = next;
            Changed();
            SetTraceStatus(substituted > 0
                ? Lang.Get("shinobiarts:paintmask-trace-substituted", painted, substituted)
                : Lang.Get("shinobiarts:paintmask-trace-applied", painted));
            return true;
        }

        // ---------- drawing ----------

        static void SetArgb(Context ctx, int c, double a = 1)
        {
            ctx.SetSourceRGBA(((c >> 16) & 255) / 255.0, ((c >> 8) & 255) / 255.0, (c & 255) / 255.0, a);
        }

        void DrawGrid(Context ctx, ImageSurface surface, ElementBounds b)
        {
            int W = ClayMaskData.W, H = ClayMaskData.H;
            double cs = b.InnerWidth / W;
            var px = ClayMaskData.Compose(paint, holes);
            ctx.SetSourceRGBA(0, 0, 0, 0.35);
            ctx.Rectangle(0, 0, b.InnerWidth, b.InnerHeight);
            ctx.Fill();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (!ClayMaskData.OnMask(style, x, y, holes)) continue;
                    SetArgb(ctx, px[y * W + x]);
                    ctx.Rectangle(x * cs, y * cs, cs - 1, cs - 1);
                    ctx.Fill();
                }
            Trace.Draw(ctx, cs, 1, (x, y) => !ClayMaskData.OnMask(style, x, y, holes));
            // centre line, to help with symmetric designs
            ctx.SetSourceRGBA(0.9, 0.75, 0.4, 0.35);
            ctx.LineWidth = 1;
            ctx.MoveTo(W / 2 * cs - 0.5, 0); ctx.LineTo(W / 2 * cs - 0.5, H * cs); ctx.Stroke();
        }

        void DrawSwatches(Context ctx, ImageSurface surface, ElementBounds b)
        {
            double rh = b.InnerHeight / (Pigments.Count + 1);
            var cost = Cost();
            ctx.SelectFontFace("Sans", FontSlant.Normal, FontWeight.Normal);
            ctx.SetFontSize(GuiElement.scaled(13));
            for (int id = 0; id <= Pigments.Count; id++)
            {
                double y = id * rh;
                if (id == selected)
                {
                    ctx.SetSourceRGBA(1, 0.85, 0.5, 0.25);
                    ctx.Rectangle(0, y, b.InnerWidth, rh - 2);
                    ctx.Fill();
                }
                SetArgb(ctx, id == 0 ? ClayMaskData.ClayWhite : Pigments.ColorOf(id));
                ctx.Rectangle(4, y + 3, rh - 6, rh - 6);
                ctx.Fill();
                string label = id == 0 ? Lang.Get("shinobiarts:paintmask-scrape")
                    : testMode ? Pigments.NameOf(id)
                    : $"{Pigments.NameOf(id)}  {have[id]}" + (cost[id] > 0 ? $"  (-{cost[id]})" : "");
                bool shortOf = id > 0 && !testMode && cost[id] > have[id];
                if (shortOf) ctx.SetSourceRGBA(1, 0.45, 0.4, 1);
                else if (id > 0 && !testMode && have[id] == 0) ctx.SetSourceRGBA(0.6, 0.6, 0.6, 1);
                else ctx.SetSourceRGBA(0.95, 0.93, 0.88, 1);
                ctx.MoveTo(rh + 6, y + rh * 0.68);
                ctx.ShowText(label);
            }
        }

        // ---------- mouse ----------

        bool CellAt(int mx, int my, out int cx, out int cy)
        {
            cx = cy = -1;
            if (gridBounds == null) return false;
            double rx = mx - gridBounds.absX, ry = my - gridBounds.absY;
            if (rx < 0 || ry < 0 || rx >= gridBounds.InnerWidth || ry >= gridBounds.InnerHeight) return false;
            double cs = gridBounds.InnerWidth / ClayMaskData.W;
            cx = (int)(rx / cs); cy = (int)(ry / cs);
            return cx >= 0 && cy >= 0 && cx < ClayMaskData.W && cy < ClayMaskData.H;
        }

        bool SetCell(int x, int y, byte v)
        {
            bool any = false;
            foreach (var (px, py) in mirror ? new[] { (x, y), (ClayMaskData.W - 1 - x, y) } : new[] { (x, y) })
            {
                if (!ClayMaskData.OnMask(style, px, py, holes)) continue;
                int i = py * ClayMaskData.W + px;
                if (paint[i] == v) continue;
                paint[i] = v;
                any = true;
            }
            return any;
        }

        void Flood(int x, int y, byte v)
        {
            int W = ClayMaskData.W, H = ClayMaskData.H;
            byte from = paint[y * W + x];
            if (from == v) return;
            var q = new Queue<(int, int)>();
            var seen = new bool[W * H];
            q.Enqueue((x, y));
            if (mirror) q.Enqueue((W - 1 - x, y));
            while (q.Count > 0)
            {
                var (cx, cy) = q.Dequeue();
                if (cx < 0 || cy < 0 || cx >= W || cy >= H) continue;
                int i = cy * W + cx;
                if (seen[i] || !ClayMaskData.OnMask(style, cx, cy, holes) || paint[i] != from) continue;
                seen[i] = true;
                paint[i] = v;
                q.Enqueue((cx + 1, cy)); q.Enqueue((cx - 1, cy)); q.Enqueue((cx, cy + 1)); q.Enqueue((cx, cy - 1));
            }
        }

        public override void OnMouseDown(MouseEvent args)
        {
            if (swatchBounds != null)
            {
                double rx = args.X - swatchBounds.absX, ry = args.Y - swatchBounds.absY;
                if (rx >= 0 && ry >= 0 && rx < swatchBounds.InnerWidth && ry < swatchBounds.InnerHeight)
                {
                    selected = Math.Clamp((int)(ry / (swatchBounds.InnerHeight / (Pigments.Count + 1))), 0, Pigments.Count);
                    Changed();
                    args.Handled = true;
                    return;
                }
            }
            if (CellAt(args.X, args.Y, out int cx, out int cy))
            {
                byte v = args.Button == EnumMouseButton.Right ? (byte)0 : (byte)selected;
                Push();
                if (fill)
                {
                    if (ClayMaskData.OnMask(style, cx, cy, holes)) Flood(cx, cy, v);
                    Changed();
                }
                else
                {
                    painting = true;
                    paintValue = v;
                    SetCell(cx, cy, v);
                    Changed();
                }
                args.Handled = true;
                return;
            }
            base.OnMouseDown(args);
        }

        public override void OnMouseMove(MouseEvent args)
        {
            if (painting && CellAt(args.X, args.Y, out int cx, out int cy))
            {
                if (SetCell(cx, cy, paintValue)) Redraw();
                args.Handled = true;
                return;
            }
            base.OnMouseMove(args);
        }

        public override void OnMouseUp(MouseEvent args)
        {
            if (painting)
            {
                painting = false;
                Changed();
                args.Handled = true;
                return;
            }
            base.OnMouseUp(args);
        }
    }
}
