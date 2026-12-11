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
    /// Kage hat paint window: the white front panel as a 48 x 28 grid (only cells inside the triangle count;
    /// left-click or drag paints, right-click erases), the village emblem as a starting point, the same trace-image
    /// helper as the emblem carving window, and a live preview of the hat's front face drawn from the same pixels
    /// the game uses.
    /// </summary>
    public class GuiDialogPaintKageHat : GuiDialog
    {
        readonly KageHatSystem sys;
        readonly KageHatOpenPaintPacket pk;
        byte[] mask;
        readonly Stack<byte[]> undo = new();

        bool painting;
        bool paintValue;

        const double Cell = 11;
        const double GridX = 0, GridY = 30;
        const double PrevX = 548, PrevY = 30;
        const double PrevScale = 4;
        ElementBounds gridBounds;

        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;
        public override bool DisableMouseGrab => true;

        public GuiDialogPaintKageHat(ICoreClientAPI capi, KageHatSystem sys, KageHatOpenPaintPacket pk) : base(capi)
        {
            this.sys = sys;
            this.pk = pk;
            mask = KageHatArt.Valid(pk.StartMask) ? KageHatArt.Clean(pk.StartMask) : KageHatArt.NewMask();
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

            gridBounds = ElementBounds.Fixed(GridX, GridY + 24, KageHatArt.W * Cell, KageHatArt.H * Cell);
            var prevBounds = ElementBounds.Fixed(PrevX, PrevY + 24, KageHatArt.FaceW * PrevScale, KageHatArt.FaceH * PrevScale + 4);
            double by = GridY + 24 + KageHatArt.H * Cell + 14;
            double oy = by + 70;
            double sy = by + 220;

            string title = (pk.Claim ? "Claim the Kage hat of " : "Paint the Kage hat of ") + pk.VillageName;
            var c = capi.Gui.CreateCompo("shinobiarts-paintkagehat", dlg)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(title, () => TryClose())
                .BeginChildElements(bg)
                .AddStaticText("Front panel, 48 x 28. Left-click or drag to paint, right-click to erase.", CairoFont.WhiteSmallText(), ElementBounds.Fixed(GridX, GridY, 530, 22))
                .AddDynamicCustomDraw(gridBounds, DrawGrid, "grid")
                .AddSmallButton("Village emblem", OnUseEmblem, ElementBounds.Fixed(GridX, by, 120, 28), EnumButtonStyle.Small, "useemblem")
                .AddSmallButton("Mirror", () => { Push(); mask = KageHatArt.Mirror(mask); Changed(); return true; }, ElementBounds.Fixed(GridX + 126, by, 76, 28))
                .AddSmallButton("Left", () => Shift(-1, 0), ElementBounds.Fixed(GridX + 208, by, 76, 28))
                .AddSmallButton("Right", () => Shift(1, 0), ElementBounds.Fixed(GridX + 290, by, 76, 28))
                .AddSmallButton("Up", () => Shift(0, -1), ElementBounds.Fixed(GridX + 372, by, 76, 28))
                .AddSmallButton("Down", () => Shift(0, 1), ElementBounds.Fixed(GridX + 454, by, 76, 28))
                .AddSmallButton("Undo", () => { if (undo.Count > 0) { mask = undo.Pop(); Changed(); } return true; }, ElementBounds.Fixed(GridX, by + 34, 90, 28))
                .AddSmallButton("Clear", () => { Push(); mask = KageHatArt.NewMask(); Changed(); return true; }, ElementBounds.Fixed(GridX + 96, by + 34, 90, 28))
                .AddStaticText("Trace an image, e.g. a kanji (PNG, JPG, BMP, WEBP or SVG; it stays on your PC):", CairoFont.WhiteDetailText(), ElementBounds.Fixed(GridX, oy + 2, 530, 20))
                .AddTextInput(ElementBounds.Fixed(GridX, oy + 24, 302, 28), t => TraceImage.LastPath = t, CairoFont.TextInput(), "overlaypath")
                .AddSmallButton("Load", OnLoadOverlay, ElementBounds.Fixed(GridX + 308, oy + 24, 78, 28))
                .AddSmallButton("Folder", OnOpenOverlayFolder, ElementBounds.Fixed(GridX + 392, oy + 24, 82, 28))
                .AddSmallButton("Fade", () => { Trace.NextFade(); OverlayChanged(); return true; }, ElementBounds.Fixed(GridX, oy + 58, 90, 28))
                .AddSmallButton("Show/Hide", () => { Trace.ToggleShown(); OverlayChanged(); return true; }, ElementBounds.Fixed(GridX + 96, oy + 58, 90, 28))
                .AddSmallButton("Fit", () => { Trace.ToggleFit(); OverlayChanged(); return true; }, ElementBounds.Fixed(GridX + 192, oy + 58, 90, 28))
                .AddSmallButton("Paint dark", OnCarveDark, ElementBounds.Fixed(GridX + 288, oy + 58, 90, 28))
                .AddSmallButton("Remove", () => { Trace.Remove(); OverlayChanged(); return true; }, ElementBounds.Fixed(GridX + 384, oy + 58, 90, 28))
                ;
            // Size and position of the traced picture
            c = TraceImage.AddViewButtons(c, GridX, oy + 92, () => Trace, OverlayChanged)
                .AddDynamicText("", CairoFont.WhiteSmallText(), ElementBounds.Fixed(GridX, oy + 126, 530, 22), "overlaystatus")
                .AddDynamicText("", CairoFont.WhiteSmallText(), ElementBounds.Fixed(GridX, sy, 530, 66), "status")
                .AddStaticText("Front of the hat (" + pk.Color + " cloth; re-dye with a cloth in the crafting grid)", CairoFont.WhiteSmallText(), ElementBounds.Fixed(PrevX, PrevY, 300, 22))
                .AddDynamicCustomDraw(prevBounds, DrawPreview, "preview")
                .AddButton(pk.Claim ? "Claim hat" : "Paint", OnFinish, ElementBounds.Fixed(PrevX, sy, 150, 34), EnumButtonStyle.Normal, "finish")
                .AddButton("Cancel", () => TryClose(), ElementBounds.Fixed(PrevX + 160, sy, 128, 34));
            SingleComposer = c.EndChildElements().Compose();
            if (TraceImage.LastPath != null) TextInputCompat.Set(SingleComposer.GetTextInput("overlaypath"), TraceImage.LastPath);
            var eb = SingleComposer.GetButton("useemblem");
            if (eb != null) eb.Enabled = pk.EmblemMask != null;
            Changed();
            OverlayChanged();
        }

        bool OnUseEmblem()
        {
            if (pk.EmblemMask == null) return true;
            Push();
            mask = KageHatArt.FromEmblem(pk.EmblemMask);
            Changed();
            return true;
        }

        bool Shift(int dx, int dy)
        {
            Push();
            var n = KageHatArt.NewMask();
            for (int y = 0; y < KageHatArt.H; y++)
                for (int x = 0; x < KageHatArt.W; x++)
                    if (KageHatArt.Get(mask, x, y)) KageHatArt.Set(n, x + dx, y + dy, true);
            mask = n;
            Changed();
            return true;
        }

        void Push()
        {
            undo.Push((byte[])mask.Clone());
            while (undo.Count > 200) { var keep = undo.Reverse().Skip(1).ToArray(); undo.Clear(); foreach (var k in keep) undo.Push(k); }
        }

        void Changed()
        {
            int n = KageHatArt.Count(mask);
            var lines = new List<string>();
            lines.Add(n == 0 ? "The panel is blank (a plain hat is allowed)." : $"Painted: {n} cells.");
            if (pk.EmblemMask == null) lines.Add("Your village has no emblem yet, so \"Village emblem\" is off. Paint a kanji or symbol instead.");
            if (pk.Claim) lines.Add(pk.ReplacesOld
                ? "Claiming this hat retires your village's old Kage hat."
                : "Claiming makes this the Kage hat of " + pk.VillageName + ". Only the Kage may wear it; it passes to the next Kage.");
            SingleComposer?.GetDynamicText("status")?.SetNewText(string.Join("\n", lines));
            Redraw();
        }

        void Redraw()
        {
            SingleComposer?.GetCustomDraw("grid")?.Redraw();
            SingleComposer?.GetCustomDraw("preview")?.Redraw();
        }

        bool OnFinish()
        {
            sys.SubmitPaint((byte[])mask.Clone());
            TryClose();
            return true;
        }

        // ---------- trace image (shared helper: TraceImage) ----------

        TraceImage trace;
        TraceImage Trace => trace ??= new TraceImage(capi, KageHatArt.W, KageHatArt.H, "filling the panel");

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
            var n = KageHatArt.NewMask();
            int carved = 0;
            for (int y = 0; y < KageHatArt.H; y++)
                for (int x = 0; x < KageHatArt.W; x++)
                    if (TraceImage.Seen(cells[y * KageHatArt.W + x]) < 0.6 && KageHatArt.InPanel(x, y)) { KageHatArt.Set(n, x, y, true); carved++; }
            mask = n;
            Changed();
            SetOverlayStatus($"Painted the {carved} darkest cells of the image. Undo to go back.");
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
            double cs = b.InnerWidth / KageHatArt.W;
            int hat = KageHatArt.ColorOf(pk.Color), sym = KageHatArt.SymbolColor(pk.Color);
            for (int y = 0; y < KageHatArt.H; y++)
                for (int x = 0; x < KageHatArt.W; x++)
                {
                    bool inside = KageHatArt.InPanel(x, y);
                    if (!inside) { SetArgb(ctx, hat); ctx.Rectangle(x * cs, y * cs, cs, cs); ctx.Fill(); continue; }
                    if (KageHatArt.Get(mask, x, y)) SetArgb(ctx, sym);
                    else ctx.SetSourceRGBA(0.9, 0.9, 0.88, 1);
                    ctx.Rectangle(x * cs, y * cs, cs - 1.5, cs - 1.5);
                    ctx.Fill();
                }
            Trace.Draw(ctx, cs, 1.5);
            ctx.SetSourceRGBA(0.9, 0.75, 0.4, 0.35);
            ctx.LineWidth = 1;
            ctx.MoveTo(KageHatArt.W / 2 * cs - 0.75, 0); ctx.LineTo(KageHatArt.W / 2 * cs - 0.75, KageHatArt.H * cs); ctx.Stroke();
        }

        void DrawPreview(Context ctx, ImageSurface surface, ElementBounds b)
        {
            var px = KageHatArt.ComposePanel(pk.Color, mask);
            int pw = KageHatArt.FaceW, ph = KageHatArt.FaceH;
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
        }

        // ---------- mouse ----------

        bool CellAt(int mx, int my, out int cx, out int cy)
        {
            cx = cy = -1;
            if (gridBounds == null) return false;
            double rx = mx - gridBounds.absX, ry = my - gridBounds.absY;
            if (rx < 0 || ry < 0 || rx >= gridBounds.InnerWidth || ry >= gridBounds.InnerHeight) return false;
            double cs = gridBounds.InnerWidth / KageHatArt.W;
            cx = (int)(rx / cs); cy = (int)(ry / cs);
            return cx >= 0 && cy >= 0 && cx < KageHatArt.W && cy < KageHatArt.H;
        }

        public override void OnMouseDown(MouseEvent args)
        {
            if (CellAt(args.X, args.Y, out int cx, out int cy))
            {
                Push();
                painting = true;
                paintValue = args.Button != EnumMouseButton.Right;
                KageHatArt.Set(mask, cx, cy, paintValue);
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
                if (KageHatArt.Get(mask, cx, cy) != paintValue && KageHatArt.InPanel(cx, cy))
                {
                    KageHatArt.Set(mask, cx, cy, paintValue);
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
