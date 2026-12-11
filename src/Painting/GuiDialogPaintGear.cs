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
    /// Paint window for clothing and armor. The grid is the garment as others see it from the front, back,
    /// left or right (GearProjection); one cell = one pixel of the item's texture. Left-click / drag paints with the
    /// chosen pigment, right-click scrapes back to the garment's own (or dyed) colour. Tools: brush 1 or 2 cells,
    /// fill, line, eyedropper, mirror (front and back), undo. The trace image (shared TraceImage, one picture per
    /// view) can be traced by hand or copied with Copy colours. Nothing is spent until Paint: then each newly
    /// painted pixel costs 1 pigment and the brush wears 1 point per 10.
    /// </summary>
    public class GuiDialogPaintGear : GuiDialog
    {
        enum Tool { Brush, Fill, Line, Pick }

        readonly GearPaintSystem sys;
        readonly ItemSlot slot;
        readonly string itemCode;
        readonly GearProjection proj;
        int viewIdx;
        GearProjection.View V => proj.Views[viewIdx];
        readonly TraceImage[] traces = new TraceImage[4];
        readonly Stack<byte[][]> undo = new();
        int selected = 2;   // red
        Tool tool = Tool.Brush;
        int brushSize = 1;
        bool mirror = true;
        bool painting; byte paintValue;
        int lineStart = -1;
        int[] have = new int[Pigments.Count + 1];
        bool hasBrush, testMode;

        double cs = 8;
        const double MaxGrid = 520, GridY = 64, SideW = 300, SwatchRow = 22, PrevH = 110;
        double SideX => Math.Max(MaxGrid, V.GW * cs) + 20;
        ElementBounds gridBounds, swatchBounds, prevBounds;

        static readonly string[] ViewKeys = { "front", "back", "left", "right" };

        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;
        public override bool DisableMouseGrab => true;

        public GuiDialogPaintGear(ICoreClientAPI capi, GearPaintSystem sys, ItemSlot slot, GearProjection proj) : base(capi)
        {
            this.sys = sys;
            this.slot = slot;
            this.proj = proj;
            itemCode = slot.Itemstack?.Collectible?.Code?.ToString();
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

        TraceImage Trace
        {
            get
            {
                var t = traces[viewIdx];
                if (t != null) return t;
                t = traces[viewIdx] = new TraceImage(capi, V.GW, V.GH, "filling the garment");
                t.SetFitArea(V.FitX, V.FitY, V.FitW, V.FitH);
                return t;
            }
        }

        void Compose()
        {
            cs = Math.Clamp(Math.Floor(MaxGrid / Math.Max(V.GW, V.GH)), 3, 14);
            var dlg = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            double gridH = Math.Max(V.GH * cs, 200);
            gridBounds = ElementBounds.Fixed(0, GridY, V.GW * cs, V.GH * cs);
            double sx = SideX;
            prevBounds = ElementBounds.Fixed(sx, GridY, SideW, PrevH);
            double swY = GridY + PrevH + 8;
            swatchBounds = ElementBounds.Fixed(sx, swY, SideW, (Pigments.Count + 1) * SwatchRow);
            double ty = swY + (Pigments.Count + 1) * SwatchRow + 8;
            double oy = GridY + Math.Max(gridH, MaxGrid) + 10;   // trace image section under the grid
            string title = Lang.Get("shinobiarts:gearpaint-paint-title", slot.Itemstack?.GetName() ?? "");
            bool side = double.IsNaN(V.MirrorCol);
            var c = capi.Gui.CreateCompo("shinobiarts-paintgear", dlg)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(title, () => TryClose())
                .BeginChildElements(bg)
                .AddStaticText(Lang.Get("shinobiarts:gearpaint-paint-hint"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, 26, sx + SideW, 22));
            for (int v = 0; v < 4; v++)
            {
                int vv = v;
                string label = (v == viewIdx ? "> " : "") + Lang.Get("shinobiarts:gearpaint-view-" + ViewKeys[v]);
                c.AddSmallButton(label, () => { SwitchView(vv); return true; }, ElementBounds.Fixed(v * 112, GridY - 32, 106, 26));
            }
            c.AddDynamicCustomDraw(gridBounds, DrawGrid, "grid")
                .AddDynamicCustomDraw(prevBounds, DrawPreview, "preview")
                .AddDynamicCustomDraw(swatchBounds, DrawSwatches, "swatches")
                .AddSmallButton(ToolLabel(), () => { tool = tool switch { Tool.Brush => Tool.Fill, Tool.Fill => Tool.Line, Tool.Line => Tool.Pick, _ => Tool.Brush }; lineStart = -1; Compose(); return true; }, ElementBounds.Fixed(sx, ty, 146, 28))
                .AddSmallButton(Lang.Get("shinobiarts:gearpaint-tool-size", brushSize), () => { brushSize = brushSize == 1 ? 2 : 1; Compose(); return true; }, ElementBounds.Fixed(sx + 154, ty, 146, 28))
                .AddSmallButton(side ? Lang.Get("shinobiarts:gearpaint-mirror-side") : Lang.Get(mirror ? "shinobiarts:paintmask-mirror-on" : "shinobiarts:paintmask-mirror-off"), () => { if (!double.IsNaN(V.MirrorCol)) { mirror = !mirror; Compose(); } return true; }, ElementBounds.Fixed(sx, ty + 34, 146, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-undo"), () => { if (undo.Count > 0) { proj.Restore(undo.Pop()); Changed(); } return true; }, ElementBounds.Fixed(sx + 154, ty + 34, 146, 28))
                .AddSmallButton(Lang.Get("shinobiarts:gearpaint-scrapeview"), OnScrapeView, ElementBounds.Fixed(sx, ty + 68, 146, 28))
                .AddSmallButton(Lang.Get("shinobiarts:gearpaint-scrapepaint"), OnScrapeAllPaint, ElementBounds.Fixed(sx + 154, ty + 68, 146, 28))
                .AddDynamicText("", CairoFont.WhiteDetailText(), ElementBounds.Fixed(sx, ty + 104, SideW, 110), "status")
                .AddButton(Lang.Get("shinobiarts:paintmask-paint"), OnFinish, ElementBounds.Fixed(sx, ty + 220, 146, 34), EnumButtonStyle.Normal, "finish")
                .AddButton(Lang.Get("shinobiarts:paintmask-cancel"), () => TryClose(), ElementBounds.Fixed(sx + 154, ty + 220, 146, 34))
                // trace image: a picture from this computer shown over the grid; never sent to the server
                .AddStaticText(Lang.Get("shinobiarts:paintmask-trace-label"), CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, oy + 2, 500, 20))
                .AddTextInput(ElementBounds.Fixed(0, oy + 24, 302, 28), t => TraceImage.LastPath = t, CairoFont.TextInput(), "overlaypath")
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-load"), OnLoadTrace, ElementBounds.Fixed(308, oy + 24, 78, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-folder"), () => { SetTraceStatus(TraceImage.OpenFolder()); return true; }, ElementBounds.Fixed(392, oy + 24, 82, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-fade"), () => { Trace.NextFade(); TraceChanged(); return true; }, ElementBounds.Fixed(0, oy + 58, 90, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-showhide"), () => { Trace.ToggleShown(); TraceChanged(); return true; }, ElementBounds.Fixed(96, oy + 58, 90, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-fit"), () => { Trace.ToggleFit(); TraceChanged(); return true; }, ElementBounds.Fixed(192, oy + 58, 90, 28))
                .AddSmallButton(Lang.Get("shinobiarts:gearpaint-trace-copy"), OnCopyColours, ElementBounds.Fixed(288, oy + 58, 112, 28))
                .AddSmallButton(Lang.Get("shinobiarts:paintmask-trace-remove"), () => { Trace.Remove(); TraceChanged(); return true; }, ElementBounds.Fixed(406, oy + 58, 90, 28));
            c = TraceImage.AddViewButtons(c, 0, oy + 92, () => Trace, TraceChanged)
                .AddDynamicText("", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, oy + 126, 500, 40), "overlaystatus");
            SingleComposer = c.EndChildElements().Compose();
            if (TraceImage.LastPath != null) TextInputCompat.Set(SingleComposer.GetTextInput("overlaypath"), TraceImage.LastPath);
            SetTraceStatus(traces[viewIdx]?.Status() ?? "");
            Changed();
        }

        string ToolLabel() => Lang.Get("shinobiarts:gearpaint-tool-" + tool.ToString().ToLowerInvariant());

        void SwitchView(int v)
        {
            if (v == viewIdx || v < 0 || v > 3) return;
            viewIdx = v;
            lineStart = -1;
            Compose();
        }

        void Push()
        {
            undo.Push(proj.Snapshot());
            if (undo.Count > 100) { var keep = undo.Take(100).Reverse().ToList(); undo.Clear(); foreach (var k in keep) undo.Push(k); }
        }

        void Changed()
        {
            var cost = proj.Cost(out int scraped);
            int total = cost.Sum();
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
                if (total > 0) lines.Add(Lang.Get("shinobiarts:gearpaint-paint-cost", total, Math.Max(1, (total + Pigments.CellsPerBrushWear - 1) / Pigments.CellsPerBrushWear)));
                if (scraped > 0) lines.Add(Lang.Get("shinobiarts:gearpaint-unpainted", scraped));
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
            SingleComposer?.GetCustomDraw("preview")?.Redraw();
            SingleComposer?.GetCustomDraw("swatches")?.Redraw();
        }

        bool OnScrapeView()
        {
            Push();
            var v = V;
            for (int i = 0; i < v.T.Length; i++) proj.SetPigment(v, i, 0);
            Changed();
            return true;
        }

        bool OnScrapeAllPaint()
        {
            Push();
            foreach (var t in proj.Textures) Array.Clear(t.Px);
            Changed();
            return true;
        }

        bool OnFinish()
        {
            var layers = new List<GearLayerData>();
            foreach (var t in proj.Textures)
                if (!t.Px.SequenceEqual(t.Orig))
                    layers.Add(new GearLayerData { Tex = t.Key, Data = GearPaintSystem.Pack(t.W, t.H, t.Px) });
            if (layers.Count > 0) sys.SubmitPaint(slot, itemCode, layers);
            TryClose();
            return true;
        }

        // ---------- painting ----------

        void Apply(int x, int y, byte pig)
        {
            var v = V;
            for (int dy = 0; dy < brushSize; dy++)
                for (int dx = 0; dx < brushSize; dx++)
                {
                    Set(x + dx, y + dy, pig);
                    if (mirror && !double.IsNaN(v.MirrorCol)) Set((int)Math.Floor(2 * v.MirrorCol - (x + dx + 0.5)), y + dy, pig);
                }
        }

        void Set(int x, int y, byte pig)
        {
            var v = V;
            if (x < 0 || y < 0 || x >= v.GW || y >= v.GH) return;
            proj.SetPigment(v, y * v.GW + x, pig);
        }

        void Line(int a, int b, byte pig)
        {
            var v = V;
            int x0 = a % v.GW, y0 = a / v.GW, x1 = b % v.GW, y1 = b / v.GW;
            int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
            while (true)
            {
                Apply(x0, y0, pig);
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        void Fill(int start, byte pig)
        {
            var v = V;
            if (v.T[start] < 0) return;
            byte from = proj.PigmentAt(v, start);
            if (from == pig) return;
            var seen = new bool[v.T.Length];
            var q = new Queue<int>();
            q.Enqueue(start); seen[start] = true;
            var cells = new List<int>();
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                cells.Add(i);
                int x = i % v.GW, y = i / v.GW;
                foreach (var (nx, ny) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                {
                    if (nx < 0 || ny < 0 || nx >= v.GW || ny >= v.GH) continue;
                    int j = ny * v.GW + nx;
                    if (seen[j] || v.T[j] < 0 || proj.PigmentAt(v, j) != from) continue;
                    seen[j] = true;
                    q.Enqueue(j);
                }
            }
            foreach (int i in cells) proj.SetPigment(v, i, pig);
        }

        int CellAt(double mx, double my)
        {
            if (gridBounds == null) return -1;
            double c = GuiElement.scaled(cs);
            int x = (int)((mx - gridBounds.absX) / c), y = (int)((my - gridBounds.absY) / c);
            if (x < 0 || y < 0 || x >= V.GW || y >= V.GH) return -1;
            return y * V.GW + x;
        }

        public override void OnMouseDown(MouseEvent args)
        {
            if (prevBounds != null && prevBounds.PointInside(args.X, args.Y))
            {
                int v = (int)((args.X - prevBounds.absX) / (prevBounds.InnerWidth / 4));
                SwitchView(Math.Clamp(v, 0, 3));
                args.Handled = true;
                return;
            }
            if (swatchBounds != null && swatchBounds.PointInside(args.X, args.Y))
            {
                int id = (int)((args.Y - swatchBounds.absY) / (swatchBounds.InnerHeight / (Pigments.Count + 1)));
                if (id >= 0 && id <= Pigments.Count) { selected = id; Redraw(); }
                args.Handled = true;
                return;
            }
            int cell = CellAt(args.X, args.Y);
            if (cell >= 0)
            {
                args.Handled = true;
                byte pig = args.Button == EnumMouseButton.Right ? (byte)0 : (byte)selected;
                switch (tool)
                {
                    case Tool.Pick:
                        if (V.T[cell] >= 0) { selected = proj.PigmentAt(V, cell); tool = Tool.Brush; Compose(); }
                        return;
                    case Tool.Fill:
                        Push(); Fill(cell, pig); Changed();
                        return;
                    case Tool.Line:
                        lineStart = cell; paintValue = pig;
                        return;
                    default:
                        Push();
                        painting = true; paintValue = pig;
                        Apply(cell % V.GW, cell / V.GW, pig);
                        Changed();
                        return;
                }
            }
            base.OnMouseDown(args);
        }

        public override void OnMouseMove(MouseEvent args)
        {
            if (painting)
            {
                int cell = CellAt(args.X, args.Y);
                if (cell >= 0 && proj.PigmentAt(V, cell) != paintValue)
                {
                    Apply(cell % V.GW, cell / V.GW, paintValue);
                    Changed();
                }
                args.Handled = true;
                return;
            }
            base.OnMouseMove(args);
        }

        public override void OnMouseUp(MouseEvent args)
        {
            if (tool == Tool.Line && lineStart >= 0)
            {
                int cell = CellAt(args.X, args.Y);
                if (cell >= 0) { Push(); Line(lineStart, cell, paintValue); Changed(); }
                lineStart = -1;
                args.Handled = true;
                return;
            }
            if (painting) { painting = false; args.Handled = true; return; }
            base.OnMouseUp(args);
        }

        // ---------- trace image ----------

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
        /// Every garment cell under the picture (mostly opaque parts only) gets the colour nearest to the picture there:
        /// unpainted, the pixel's current pigment, or a pigment you have enough of for all the pixels changed so far
        /// (test mode: any). Nothing is spent until Paint; Undo restores.
        /// </summary>
        bool OnCopyColours()
        {
            var cells = Trace.Cells;
            if (cells == null) { SetTraceStatus(Lang.Get("shinobiarts:paintmask-trace-first")); return true; }
            RefreshTools();
            var v = V;
            int n = Pigments.Count;
            var budget = new int[n + 1];
            var already = proj.Cost(out _);
            for (int id = 1; id <= n; id++) budget[id] = testMode ? int.MaxValue : have[id] - already[id];
            var done = new HashSet<long>();
            var order = new int[n + 1];
            var dist = new double[n + 1];
            int painted = 0, substituted = 0;
            Push();
            for (int i = 0; i < v.T.Length; i++)
            {
                int t = v.T[i];
                if (t < 0) continue;
                int c = cells[i];
                if (((c >> 24) & 255) < 128) continue;
                long texel = ((long)t << 32) | (uint)(v.Y[i] * proj.Textures[t].W + v.X[i]);
                if (!done.Add(texel)) continue;
                var tx = proj.Textures[t];
                int p = v.Y[i] * tx.W + v.X[i];
                int seen = TraceImage.Over(c, proj.CellColor(v, i));
                for (int id = 0; id <= n; id++) { order[id] = id; dist[id] = TraceImage.Distance(seen, proj.CellColorWith(v, i, id)); }
                Array.Sort((double[])dist.Clone(), order);
                int pick = 0;
                foreach (int id in order)
                    if (id == 0 || id == tx.Orig[p] || id == tx.Px[p] || budget[id] > 0) { pick = id; break; }
                if (pick != order[0]) substituted++;
                if (pick != tx.Px[p] && pick != 0 && pick != tx.Orig[p]) budget[pick]--;
                tx.Px[p] = (byte)pick;
                if (pick != 0) painted++;
            }
            Changed();
            SetTraceStatus(substituted > 0
                ? Lang.Get("shinobiarts:paintmask-trace-substituted", painted, substituted)
                : Lang.Get("shinobiarts:paintmask-trace-applied", painted));
            return true;
        }

        // ---------- drawing ----------

        static void SetArgb(Context ctx, int c, double a = 1)
        {
            ctx.SetSourceRGBA(((c >> 16) & 255) / 255.0, ((c >> 8) & 255) / 255.0, (c & 255) / 255.0, a * (((c >> 24) & 255) / 255.0));
        }

        void DrawView(Context ctx, GearProjection.View v, double x0, double y0, double c, bool gridLines)
        {
            for (int y = 0; y < v.GH; y++)
                for (int x = 0; x < v.GW; x++)
                {
                    int i = y * v.GW + x;
                    int t = v.T[i];
                    if (t == -1) continue;
                    if (t == -2) ctx.SetSourceRGBA(0.36, 0.33, 0.31, 1);
                    else SetArgb(ctx, proj.CellColor(v, i) | unchecked((int)0xFF000000));
                    ctx.Rectangle(x0 + x * c, y0 + y * c, c - (gridLines ? 1 : 0), c - (gridLines ? 1 : 0));
                    ctx.Fill();
                }
        }

        void DrawGrid(Context ctx, ImageSurface surface, ElementBounds b)
        {
            double c = GuiElement.scaled(cs);
            ctx.SetSourceRGBA(0.1, 0.09, 0.08, 0.6);
            ctx.Rectangle(0, 0, b.InnerWidth, b.InnerHeight);
            ctx.Fill();
            DrawView(ctx, V, 0, 0, c, cs >= 6);
            // centre line for Mirror
            if (mirror && !double.IsNaN(V.MirrorCol))
            {
                ctx.SetSourceRGBA(1, 0.85, 0.5, 0.35);
                ctx.Rectangle(V.MirrorCol * c - 0.5, 0, 1, V.GH * c);
                ctx.Fill();
            }
            Trace.Draw(ctx, c, cs >= 6 ? 1 : 0, (x, y) => V.T[y * V.GW + x] < 0);
        }

        void DrawPreview(Context ctx, ImageSurface surface, ElementBounds b)
        {
            double slotW = b.InnerWidth / 4;
            for (int k = 0; k < 4; k++)
            {
                var v = proj.Views[k];
                double c = Math.Min((slotW - 6) / v.GW, (b.InnerHeight - 4) / v.GH);
                double x0 = k * slotW + (slotW - v.GW * c) / 2, y0 = (b.InnerHeight - v.GH * c) / 2;
                if (k == viewIdx)
                {
                    ctx.SetSourceRGBA(1, 0.85, 0.5, 0.25);
                    ctx.Rectangle(k * slotW, 0, slotW - 2, b.InnerHeight);
                    ctx.Fill();
                }
                DrawView(ctx, v, x0, y0, c, false);
            }
        }

        void DrawSwatches(Context ctx, ImageSurface surface, ElementBounds b)
        {
            double rh = b.InnerHeight / (Pigments.Count + 1);
            var cost = proj.Cost(out _);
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
                if (id == 0)
                {
                    ctx.SetSourceRGBA(0.8, 0.78, 0.72, 0.9);
                    ctx.LineWidth = 1;
                    ctx.Rectangle(4.5, y + 3.5, rh - 7, rh - 7);
                    ctx.Stroke();
                }
                else
                {
                    SetArgb(ctx, Pigments.ColorOf(id));
                    ctx.Rectangle(4, y + 3, rh - 6, rh - 6);
                    ctx.Fill();
                }
                string label = id == 0 ? Lang.Get("shinobiarts:gearpaint-unpaint")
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
    }
}
