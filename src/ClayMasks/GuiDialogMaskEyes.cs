using System;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace ShinobiArts
{
    /// <summary>
    /// Eye hole picker: the 12 eye templates plus "No eye holes", and which side to cut (both eyes, only
    /// the wearer's left, only the wearer's right). Opens after the shape picker while clay forming, and when you
    /// sneak + right-click a raw mask in hand (raw clay can still be recut). A large front preview shows the result
    /// as others will see it (the wearer's left is on the right of the picture).
    /// The preview shows the player's own face (their skin, eyes and expression; see <see cref="MaskFace"/>)
    /// behind a see-through mask, placed the way the mask sits when worn, and Up/Down/Left/Right move the mask on the
    /// face (saved on the item as saMaskOffsetX/Y). Until moved by hand the mask follows the chosen holes so they sit
    /// over the eyes (<see cref="ClayMaskData.AutoOffset"/>). "No eye holes" can still be moved.
    /// </summary>
    public class GuiDialogMaskEyes : GuiDialog
    {
        readonly string style;
        readonly Action<string, string, int, int> onDone;
        readonly string confirmLang;
        string eyes, side;
        int offX, offY;
        bool offsetTouched;
        readonly MaskFace face;
        bool done;
        const int Cols = 5;
        const double TileW = 66, TileH = 90, Gap = 6, PreviewW = 176;

        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;

        /// <param name="offset">Where the mask sits on the face if the item stores it, else null (follow the eye holes).</param>
        /// <param name="onDone">Called once with (eyes or null, side, offset x, offset y) when the player confirms.</param>
        public GuiDialogMaskEyes(ICoreClientAPI capi, string style, string eyes, string side, (int x, int y)? offset, string confirmLang, Action<string, string, int, int> onDone) : base(capi)
        {
            this.style = style;
            this.eyes = ClayMaskData.IsEye(eyes) ? eyes : null;
            this.side = ClayMaskData.NormSide(side);
            this.confirmLang = confirmLang;
            this.onDone = onDone;
            if (offset != null) { offX = ClayMaskData.ClampX(offset.Value.x); offY = ClayMaskData.ClampY(offset.Value.y); offsetTouched = true; }
            else FollowHoles();
            face = MaskFace.Build(capi, capi.World.Player?.Entity);
        }

        void FollowHoles()
        {
            offX = 0;
            offY = ClayMaskData.AutoOffset(eyes, side);
            offsetTouched = false;
        }

        bool Move(int dx, int dy)
        {
            offX = ClayMaskData.ClampX(offX + dx);
            offY = ClayMaskData.ClampY(offY + dy);
            offsetTouched = true;
            Compose();
            return true;
        }

        public bool Confirmed => done;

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
            double gx = PreviewW + 14, gridW = Cols * (TileW + Gap);
            int n = ClayMaskData.Eyes.Count + 1;
            int rows = (n + Cols - 1) / Cols;
            double sideY = 58 + rows * (TileH + Gap) + 4;
            double previewH = PreviewW * ClayMaskData.H / ClayMaskData.W;
            var c = capi.Gui.CreateCompo("shinobiarts-maskeyes", dlg)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(Lang.Get("shinobiarts:maskeyes-title"), () => TryClose())
                .BeginChildElements(bg)
                .AddStaticText(Lang.Get("shinobiarts:maskeyes-hint"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, 30, gx + gridW, 22))
                .AddDynamicCustomDraw(ElementBounds.Fixed(0, 58, PreviewW, previewH), (ctx, surface, b) =>
                    DrawMask(ctx, b, ClayMaskData.Holes(eyes, side), null), "preview");
            // fit on the face
            double fy = 58 + previewH + 8, bw = 54, bh = 24, cx = (PreviewW - bw) / 2;
            c.AddStaticText(Lang.Get("shinobiarts:maskeyes-fit"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, fy, PreviewW, 20))
                .AddSmallButton(Lang.Get("shinobiarts:maskeyes-up"), () => Move(0, 1), ElementBounds.Fixed(cx, fy + 22, bw, bh), EnumButtonStyle.Small, "fit-up")
                .AddSmallButton(Lang.Get("shinobiarts:maskeyes-left"), () => Move(-1, 0), ElementBounds.Fixed(cx - bw - 4, fy + 22 + bh + 2, bw, bh), EnumButtonStyle.Small, "fit-left")
                .AddSmallButton(Lang.Get("shinobiarts:maskeyes-fit-reset"), () => { FollowHoles(); Compose(); return true; }, ElementBounds.Fixed(cx, fy + 22 + bh + 2, bw, bh), EnumButtonStyle.Small, "fit-reset")
                .AddSmallButton(Lang.Get("shinobiarts:maskeyes-right"), () => Move(1, 0), ElementBounds.Fixed(cx + bw + 4, fy + 22 + bh + 2, bw, bh), EnumButtonStyle.Small, "fit-right")
                .AddSmallButton(Lang.Get("shinobiarts:maskeyes-down"), () => Move(0, -1), ElementBounds.Fixed(cx, fy + 22 + 2 * (bh + 2), bw, bh), EnumButtonStyle.Small, "fit-down")
                .AddStaticText(Lang.Get("shinobiarts:maskeyes-fit-status", ItemClayMask.OffsetText(offX, offY),
                        !offsetTouched && eyes != null ? Lang.Get("shinobiarts:maskeyes-fit-auto") : ""),
                    CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, fy + 22 + 3 * (bh + 2) + 2, PreviewW, 18));
            double fitBottom = fy + 22 + 3 * (bh + 2) + 22;
            for (int i = 0; i < n; i++)
            {
                string code = i == 0 ? null : ClayMaskData.Eyes[i - 1];
                double x = gx + (i % Cols) * (TileW + Gap), y = 58 + (i / Cols) * (TileH + Gap);
                bool sel = code == eyes;
                c.AddDynamicCustomDraw(ElementBounds.Fixed(x, y, TileW, TileH - 26), (ctx, surface, b) =>
                    DrawMask(ctx, b, ClayMaskData.Holes(code, "both"), sel), "tile-" + i);
                c.AddSmallButton(Lang.Get(code == null ? "shinobiarts:maskeyes-none" : "shinobiarts:maskeyes-" + code), () =>
                {
                    eyes = code;
                    if (!offsetTouched) FollowHoles();
                    Compose();
                    return true;
                }, ElementBounds.Fixed(x, y + TileH - 24, TileW, 22), EnumButtonStyle.Small, "btn-" + i);
            }
            c.AddStaticText(Lang.Get("shinobiarts:maskeyes-side"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(gx, sideY + 4, 60, 22));
            for (int i = 0; i < ClayMaskData.Sides.Length; i++)
            {
                string sd = ClayMaskData.Sides[i];
                string label = (sd == side ? "> " : "") + Lang.Get("shinobiarts:maskeyes-side-" + sd);
                c.AddSmallButton(label, () => { side = sd; if (!offsetTouched) FollowHoles(); Compose(); return true; },
                    ElementBounds.Fixed(gx + 64 + i * 108, sideY, 102, 26), EnumButtonStyle.Small, "side-" + sd);
            }
            c.AddStaticText(Lang.Get("shinobiarts:maskeyes-fit-face", face == null || face.IsDefault ? Lang.Get("shinobiarts:maskeyes-fit-face-default") : ""),
                CairoFont.WhiteDetailText(), ElementBounds.Fixed(gx, sideY + 34, gridW, 36));
            double by = Math.Max(sideY + 76, fitBottom + 4);
            c.AddStaticText(Lang.Get("shinobiarts:maskeyes-close"), CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, by + 6, gx + gridW - 170, 20))
                .AddSmallButton(Lang.Get(confirmLang), () =>
                {
                    if (!done) { done = true; onDone(eyes, side, offX, offY); }
                    TryClose();
                    return true;
                }, ElementBounds.Fixed(gx + gridW - 160, by, 154, 28), EnumButtonStyle.Normal, "ok");
            SingleComposer = c.EndChildElements().Compose();
        }

        /// <summary>Front view of the mask with holes dark. selected: null = preview, true/false = tile highlight.</summary>
        void DrawMask(Context ctx, ElementBounds b, bool[] holes, bool? selected)
        {
            ctx.SetSourceRGBA(0, 0, 0, selected == true ? 0.1 : 0.3);
            ctx.Rectangle(0, 0, b.InnerWidth, b.InnerHeight);
            ctx.Fill();
            if (selected == true)
            {
                ctx.SetSourceRGBA(0.95, 0.8, 0.4, 1);
                ctx.LineWidth = 2;
                ctx.Rectangle(1, 1, b.InnerWidth - 2, b.InnerHeight - 2);
                ctx.Stroke();
            }
            int W = ClayMaskData.W, H = ClayMaskData.H;
            double s = Math.Min((b.InnerWidth - 4) / W, (b.InnerHeight - 4) / H);
            double ox = (b.InnerWidth - W * s) / 2, oy = (b.InnerHeight - H * s) / 2;
            bool withFace = selected == null && face != null;
            if (withFace)
            {
                ctx.Save();
                ctx.Rectangle(0, 0, b.InnerWidth, b.InnerHeight);
                ctx.Clip();
                DrawFace(ctx, ox, oy, s);
                ctx.Restore();
            }
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (!ClayMaskData.OnMask(style, x, y)) continue;
                    bool hole = holes != null && holes[y * W + x];
                    if (withFace)
                    {
                        // see-through clay over the face; holes stay clear so the eyes show through them
                        if (hole) continue;
                        ctx.SetSourceRGBA(0.93, 0.91, 0.87, 0.6);
                    }
                    else if (hole) ctx.SetSourceRGBA(0.12, 0.1, 0.09, 1);
                    else ctx.SetSourceRGBA(0.93, 0.91, 0.87, 1);
                    ctx.Rectangle(ox + x * s, oy + y * s, s + 0.3, s + 0.3);
                    ctx.Fill();
                }
            if (withFace && holes != null)
            {
                // outline the holes
                ctx.SetSourceRGBA(0.95, 0.8, 0.4, 0.9);
                ctx.LineWidth = 1;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        if (!holes[y * W + x] || !ClayMaskData.OnMask(style, x, y)) continue;
                        double px = ox + x * s, py = oy + y * s;
                        bool Hole(int xx, int yy) => xx >= 0 && yy >= 0 && xx < W && yy < H && holes[yy * W + xx];
                        if (!Hole(x - 1, y)) { ctx.MoveTo(px, py); ctx.LineTo(px, py + s); }
                        if (!Hole(x + 1, y)) { ctx.MoveTo(px + s, py); ctx.LineTo(px + s, py + s); }
                        if (!Hole(x, y - 1)) { ctx.MoveTo(px, py); ctx.LineTo(px + s, py); }
                        if (!Hole(x, y + 1)) { ctx.MoveTo(px, py + s); ctx.LineTo(px + s, py + s); }
                    }
                ctx.Stroke();
            }
        }

        /// <summary>
        /// The wearer's face as the mask sees it: head-local (z, y) to canvas cells, minus the mask's offset (moving
        /// the mask up moves the face down under the grid).
        /// </summary>
        void DrawFace(Context ctx, double ox, double oy, double s)
        {
            double dz = offX * ClayMaskData.StepZ, dy = offY * ClayMaskData.StepY;
            double X(double z) => ox + ClayMaskData.ColAt(z - dz) * s;
            double Y(double y) => oy + ClayMaskData.RowAt(y - dy) * s;
            foreach (var q in face.DrawOrder())
            {
                int nu = Math.Max(1, (int)Math.Round(Math.Abs(q.U1 - q.U0))), nv = Math.Max(1, (int)Math.Round(Math.Abs(q.V1 - q.V0)));
                for (int i = 0; i < nu; i++)
                    for (int j = 0; j < nv; j++)
                    {
                        int c = face.PixelAt((int)Math.Floor(q.U0 + (q.U1 - q.U0) * (i + 0.5) / nu), (int)Math.Floor(q.V0 + (q.V1 - q.V0) * (j + 0.5) / nv));
                        double a = ((c >> 24) & 255) / 255.0;
                        if (a <= 0.01) continue;
                        double z0 = q.Z0 + (q.Z1 - q.Z0) * i / nu, z1 = q.Z0 + (q.Z1 - q.Z0) * (i + 1) / nu;
                        double yt = q.Y1 - (q.Y1 - q.Y0) * j / nv, yb = q.Y1 - (q.Y1 - q.Y0) * (j + 1) / nv;
                        double x0 = X(z0), x1 = X(z1), y0 = Y(yt), y1 = Y(yb);
                        ctx.SetSourceRGBA(((c >> 16) & 255) / 255.0, ((c >> 8) & 255) / 255.0, (c & 255) / 255.0, a);
                        ctx.Rectangle(Math.Min(x0, x1), Math.Min(y0, y1), Math.Abs(x1 - x0) + 0.3, Math.Abs(y1 - y0) + 0.3);
                        ctx.Fill();
                    }
            }
        }
    }
}
