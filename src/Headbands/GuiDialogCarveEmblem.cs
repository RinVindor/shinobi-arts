using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Path = System.IO.Path;

namespace ShinobiArts
{
    /// <summary>
    /// The carving window: a 40 x 22 voxel die face on the left (left-click or drag carves, right-click restores),
    /// and on the right a live preview of the plate and of the plate on a headband, drawn from the same pixels the
    /// game uses for the worn and held headband.
    /// </summary>
    public class GuiDialogCarveEmblem : GuiDialog
    {
        readonly HeadbandSystem hb;
        readonly OpenCarvePacket pk;
        byte[] mask;
        readonly Stack<byte[]> undo = new();
        string cloth = "blue";
        bool slashedPreview;

        // drag state
        bool painting;
        bool paintValue;

        // layout (unscaled)
        const double Cell = 12;
        const double GridX = 0, GridY = 30;
        const double PrevX = 510, PrevY = 30;
        const double PlateScale = 6;
        ElementBounds gridBounds;

        int[] bandPixels; int bandW, bandH;

        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;
        public override bool DisableMouseGrab => true;

        public GuiDialogCarveEmblem(ICoreClientAPI capi, HeadbandSystem hb, OpenCarvePacket pk) : base(capi)
        {
            this.hb = hb;
            this.pk = pk;
            mask = Emblem.Valid(pk.StartMask) ? (byte[])pk.StartMask.Clone() : Emblem.NewMask();
            LoadBand();
        }

        void LoadBand()
        {
            try
            {
                var bmp = capi.Assets.TryGet(new AssetLocation("shinobiarts", $"textures/item/gear/band-{cloth}.png"))?.ToBitmap(capi);
                bandPixels = bmp?.Pixels; bandW = bmp?.Width ?? 0; bandH = bmp?.Height ?? 0;
            }
            catch { bandPixels = null; }
        }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            Compose();
        }

        void Compose()
        {
            var dlg = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;

            gridBounds = ElementBounds.Fixed(GridX, GridY + 24, Emblem.W * Cell, Emblem.H * Cell);
            var prevBounds = ElementBounds.Fixed(PrevX, PrevY + 24, Emblem.PlateW * PlateScale, 330);
            double by = GridY + 24 + Emblem.H * Cell + 14;

            string title = (pk.Recarve ? "Carve a new emblem for " : "Carve the emblem of ") + pk.VillageName;
            double oy = by + 70;          // trace image section
            double sy = by + 220;         // status, Strike and Cancel
            double py = PrevY + 24 + 340; // cloth buttons under the preview
            var c = capi.Gui.CreateCompo("shinobiarts-carveemblem", dlg)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(title, () => TryClose())
                .BeginChildElements(bg)
                .AddStaticText("Die face, 40 x 22. Left-click or drag to carve, right-click to restore.", CairoFont.WhiteSmallText(), ElementBounds.Fixed(GridX, GridY, 490, 22))
                .AddDynamicCustomDraw(gridBounds, DrawGrid, "grid")
                .AddSmallButton("Mirror", () => { Push(); mask = Emblem.Mirror(mask); Changed(); return true; }, ElementBounds.Fixed(GridX, by, 90, 28))
                .AddSmallButton("Shift left", () => Shift(-1, 0), ElementBounds.Fixed(GridX + 96, by, 90, 28))
                .AddSmallButton("Shift right", () => Shift(1, 0), ElementBounds.Fixed(GridX + 192, by, 90, 28))
                .AddSmallButton("Shift up", () => Shift(0, -1), ElementBounds.Fixed(GridX + 288, by, 90, 28))
                .AddSmallButton("Shift down", () => Shift(0, 1), ElementBounds.Fixed(GridX + 384, by, 90, 28))
                .AddSmallButton("Undo", () => { if (undo.Count > 0) { mask = undo.Pop(); Changed(); } return true; }, ElementBounds.Fixed(GridX, by + 34, 90, 28))
                .AddSmallButton("Clear", () => { Push(); mask = Emblem.NewMask(); Changed(); return true; }, ElementBounds.Fixed(GridX + 96, by + 34, 90, 28))
                // trace image: a picture from this computer shown over the grid; never sent to the server
                .AddStaticText("Trace an image (PNG, JPG, BMP, WEBP or SVG; it stays on your PC):", CairoFont.WhiteDetailText(), ElementBounds.Fixed(GridX, oy + 2, 500, 20))
                .AddTextInput(ElementBounds.Fixed(GridX, oy + 24, 302, 28), t => TraceImage.LastPath = t, CairoFont.TextInput(), "overlaypath")
                .AddSmallButton("Load", OnLoadOverlay, ElementBounds.Fixed(GridX + 308, oy + 24, 78, 28))
                .AddSmallButton("Folder", OnOpenOverlayFolder, ElementBounds.Fixed(GridX + 392, oy + 24, 82, 28))
                .AddSmallButton("Fade", () => { Trace.NextFade(); OverlayChanged(); return true; }, ElementBounds.Fixed(GridX, oy + 58, 90, 28))
                .AddSmallButton("Show/Hide", () => { Trace.ToggleShown(); OverlayChanged(); return true; }, ElementBounds.Fixed(GridX + 96, oy + 58, 90, 28))
                .AddSmallButton("Fit", () => { Trace.ToggleFit(); OverlayChanged(); return true; }, ElementBounds.Fixed(GridX + 192, oy + 58, 90, 28))
                .AddSmallButton("Carve dark", OnCarveDark, ElementBounds.Fixed(GridX + 288, oy + 58, 90, 28))
                .AddSmallButton("Remove", () => { Trace.Remove(); OverlayChanged(); return true; }, ElementBounds.Fixed(GridX + 384, oy + 58, 90, 28))
                ;
            // Size and position of the traced picture
            c = TraceImage.AddViewButtons(c, GridX, oy + 92, () => Trace, OverlayChanged)
                .AddDynamicText("", CairoFont.WhiteSmallText(), ElementBounds.Fixed(GridX, oy + 126, 490, 22), "overlaystatus")
                .AddDynamicText("", CairoFont.WhiteSmallText(), ElementBounds.Fixed(GridX, sy, 480, 66), "status")
                .AddStaticText("Plate preview", CairoFont.WhiteSmallText(), ElementBounds.Fixed(PrevX, PrevY, 380, 22))
                .AddDynamicCustomDraw(prevBounds, DrawPreview, "preview")
                .AddSmallButton("Blue", () => SetCloth("blue"), ElementBounds.Fixed(PrevX, py, 70, 28))
                .AddSmallButton("Black", () => SetCloth("black"), ElementBounds.Fixed(PrevX + 76, py, 70, 28))
                .AddSmallButton("Red", () => SetCloth("red"), ElementBounds.Fixed(PrevX + 152, py, 70, 28))
                .AddSmallButton("Slashed?", () => { slashedPreview = !slashedPreview; Redraw(); return true; }, ElementBounds.Fixed(PrevX + 228, py, 90, 28))
                .AddButton("Strike die", OnStrike, ElementBounds.Fixed(PrevX, sy, 220, 34), EnumButtonStyle.Normal, "strike")
                .AddButton("Cancel", () => TryClose(), ElementBounds.Fixed(PrevX + 230, sy, 150, 34));
            SingleComposer = c.EndChildElements().Compose();
            if (TraceImage.LastPath != null) TextInputCompat.Set(SingleComposer.GetTextInput("overlaypath"), TraceImage.LastPath);
            Changed();
            OverlayChanged();
        }

        bool SetCloth(string c)
        {
            cloth = c;
            LoadBand();
            Redraw();
            return true;
        }

        bool Shift(int dx, int dy)
        {
            Push();
            var n = Emblem.NewMask();
            for (int y = 0; y < Emblem.H; y++)
                for (int x = 0; x < Emblem.W; x++)
                    if (Emblem.Get(mask, x, y)) Emblem.Set(n, x + dx, y + dy, true);
            mask = n;
            Changed();
            return true;
        }

        void Push()
        {
            undo.Push((byte[])mask.Clone());
            while (undo.Count > 200) { var keep = undo.Reverse().Skip(1).ToArray(); undo.Clear(); foreach (var k in keep) undo.Push(k); }
        }

        string problem;

        void Changed()
        {
            int n = Emblem.Count(mask);
            var lines = new List<string>();
            problem = null;
            lines.Add($"Carved: {n} voxels (min {pk.MinVoxels}).");
            if (n < pk.MinVoxels) problem = $"Carve at least {pk.MinVoxels} voxels.";
            if (!pk.SharingAllowed)
            {
                float best = 1f; string bestName = null;
                foreach (var (name, other) in hb.OtherCurrentEmblems(pk.VillageId))
                {
                    float d = Emblem.Difference(mask, other);
                    if (d < best) { best = d; bestName = name; }
                }
                if (bestName != null)
                {
                    lines.Add($"Nearest other emblem: {bestName}, {(int)(best * 100)}% different (min {(int)(pk.MinDifference * 100)}%).");
                    if (best < pk.MinDifference) problem ??= $"Too close to the emblem of {bestName}.";
                }
                else lines.Add("No other village has an emblem yet.");
            }
            if (pk.Recarve) lines.Add("Striking a new emblem revokes your village's old dies. Existing headbands stay genuine.");
            SingleComposer?.GetDynamicText("status")?.SetNewText(string.Join("\n", lines) + (problem != null ? "\n" + problem : ""));
            var strike = SingleComposer?.GetButton("strike");
            if (strike != null) strike.Enabled = problem == null;
            Redraw();
        }

        void Redraw()
        {
            SingleComposer?.GetCustomDraw("grid")?.Redraw();
            SingleComposer?.GetCustomDraw("preview")?.Redraw();
        }

        bool OnStrike()
        {
            if (problem != null) return true;
            hb.SubmitCarve(pk, (byte[])mask.Clone());
            TryClose();
            return true;
        }

        // ---------- trace image (shared helper: TraceImage) ----------

        TraceImage trace;
        TraceImage Trace => trace ??= new TraceImage(capi, Emblem.W, Emblem.H, "filling the die");

        bool OnLoadOverlay()
        {
            string err = Trace.Load();
            if (err != null) SetOverlayStatus(err);
            else OverlayChanged();
            return true;
        }

        bool OnOpenOverlayFolder()
        {
            SetOverlayStatus(TraceImage.OpenFolder());
            return true;
        }

        bool OnCarveDark()
        {
            var cells = Trace.Cells;
            if (cells == null) { SetOverlayStatus("Load an image first."); return true; }
            Push();
            var n = Emblem.NewMask();
            int carved = 0;
            for (int y = 0; y < Emblem.H; y++)
                for (int x = 0; x < Emblem.W; x++)
                    if (TraceImage.Seen(cells[y * Emblem.W + x]) < 0.6) { Emblem.Set(n, x, y, true); carved++; }
            mask = n;
            Changed();
            SetOverlayStatus($"Carved the {carved} darkest cells of the image. Undo to go back.");
            return true;
        }

        void SetOverlayStatus(string text) => SingleComposer?.GetDynamicText("overlaystatus")?.SetNewText(text);

        void OverlayChanged()
        {
            SetOverlayStatus(Trace.Status());
            Redraw();
        }

        // ---------- drawing ----------

        static void SetArgb(Context ctx, int c)
        {
            ctx.SetSourceRGBA(((c >> 16) & 255) / 255.0, ((c >> 8) & 255) / 255.0, (c & 255) / 255.0, ((c >> 24) & 255) / 255.0);
        }

        void DrawGrid(Context ctx, ImageSurface surface, ElementBounds b)
        {
            double cs = b.InnerWidth / Emblem.W;
            var plain = hb.PlainPixels(out int pw, out int ph);
            for (int y = 0; y < Emblem.H; y++)
                for (int x = 0; x < Emblem.W; x++)
                {
                    if (Emblem.Get(mask, x, y)) ctx.SetSourceRGBA(0.10, 0.09, 0.08, 1);
                    else if (plain != null && pw >= Emblem.PlateW && ph >= Emblem.PlateH)
                    {
                        int c = plain[(Emblem.OffY + y) * (pw / Emblem.PlateW) * pw + (Emblem.OffX + x) * (pw / Emblem.PlateW)];
                        ctx.SetSourceRGBA(((c >> 16) & 255) / 255.0 * 0.85, ((c >> 8) & 255) / 255.0 * 0.85, (c & 255) / 255.0 * 0.85, 1);
                    }
                    else ctx.SetSourceRGBA(0.62, 0.64, 0.67, 1);
                    ctx.Rectangle(x * cs, y * cs, cs - 1.5, cs - 1.5);
                    ctx.Fill();
                }
            // trace image over the cells
            Trace.Draw(ctx, cs, 1.5);
            // centre guides
            ctx.SetSourceRGBA(0.9, 0.75, 0.4, 0.35);
            ctx.LineWidth = 1;
            ctx.MoveTo(Emblem.W / 2 * cs - 0.75, 0); ctx.LineTo(Emblem.W / 2 * cs - 0.75, Emblem.H * cs); ctx.Stroke();
            ctx.MoveTo(0, Emblem.H / 2 * cs - 0.75); ctx.LineTo(Emblem.W * cs, Emblem.H / 2 * cs - 0.75); ctx.Stroke();
        }

        void DrawPreview(Context ctx, ImageSurface surface, ElementBounds b)
        {
            var px = hb.PreviewPlate(mask, slashedPreview, out int pw, out int ph);
            if (px == null) return;
            double s = b.InnerWidth / pw;
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++)
                {
                    int c = px[y * pw + x];
                    if (((c >> 24) & 255) == 0) continue;
                    SetArgb(ctx, c);
                    ctx.Rectangle(x * s, y * s, s + 0.4, s + 0.4);
                    ctx.Fill();
                }

            // the plate on a strip of band cloth
            double stripTop = ph * s + 34;
            double k = s / PlateScale;
            double stripW = b.InnerWidth, stripH = 48 * k;
            double stripY = stripTop + 16 * k;
            ctx.SetSourceRGBA(1, 1, 1, 0.85);
            ctx.SelectFontFace("Sans", FontSlant.Normal, FontWeight.Normal);
            ctx.SetFontSize(13 * k);
            ctx.MoveTo(0, stripTop);
            ctx.ShowText($"On the headband ({cloth} cloth{(slashedPreview ? ", slashed" : "")})");
            if (bandPixels != null && bandW > 0 && bandH > 0)
            {
                double unit = stripH / bandH;
                int cols = (int)Math.Ceiling(stripW / unit);
                for (int cx = 0; cx < cols; cx++)
                    for (int ty = 0; ty < bandH; ty++)
                    {
                        int c = bandPixels[ty * bandW + (cx % bandW)];
                        if (((c >> 24) & 255) == 0) continue;
                        SetArgb(ctx, c);
                        ctx.Rectangle(cx * unit, stripY + ty * unit, unit + 0.4, unit + 0.4);
                        ctx.Fill();
                    }
            }
            double ps = 2 * k * (64.0 / pw);
            double plateX = (stripW - pw * ps) / 2, plateY = stripY + stripH / 2 - ph * ps / 2;
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++)
                {
                    int c = px[y * pw + x];
                    if (((c >> 24) & 255) == 0) continue;
                    SetArgb(ctx, c);
                    ctx.Rectangle(plateX + x * ps, plateY + y * ps, ps + 0.3, ps + 0.3);
                    ctx.Fill();
                }
        }

        // ---------- mouse ----------

        bool CellAt(int mx, int my, out int cx, out int cy)
        {
            cx = cy = -1;
            if (gridBounds == null) return false;
            double rx = mx - gridBounds.absX, ry = my - gridBounds.absY;
            if (rx < 0 || ry < 0 || rx >= gridBounds.InnerWidth || ry >= gridBounds.InnerHeight) return false;
            double cs = gridBounds.InnerWidth / Emblem.W;
            cx = (int)(rx / cs); cy = (int)(ry / cs);
            return cx >= 0 && cy >= 0 && cx < Emblem.W && cy < Emblem.H;
        }

        public override void OnMouseDown(MouseEvent args)
        {
            if (CellAt(args.X, args.Y, out int cx, out int cy))
            {
                Push();
                painting = true;
                paintValue = args.Button != EnumMouseButton.Right;
                Emblem.Set(mask, cx, cy, paintValue);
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
                if (Emblem.Get(mask, cx, cy) != paintValue)
                {
                    Emblem.Set(mask, cx, cy, paintValue);
                    Redraw();
                }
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
