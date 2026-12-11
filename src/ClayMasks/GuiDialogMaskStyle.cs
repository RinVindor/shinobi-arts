using System;
using System.Collections.Generic;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace ShinobiArts
{
    /// <summary>
    /// Shape picker that opens after "Faceless mask" is chosen in the clay forming list: the 10 mask shapes
    /// drawn from their front silhouettes, with the clay each needs. Clicking one forms that shape.
    /// </summary>
    public class GuiDialogMaskStyle : GuiDialog
    {
        readonly List<string> styles;
        readonly Action<string> onPick;
        const int Cols = 5;
        const double TileW = 104, TileH = 138, Gap = 8;

        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;

        public GuiDialogMaskStyle(ICoreClientAPI capi, List<string> styles, Action<string> onPick) : base(capi)
        {
            this.styles = styles;
            this.onPick = onPick;
        }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            var dlg = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            var c = capi.Gui.CreateCompo("shinobiarts-maskstyle", dlg)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(Lang.Get("shinobiarts:maskstyle-title"), () => TryClose())
                .BeginChildElements(bg)
                .AddStaticText(Lang.Get("shinobiarts:maskstyle-hint"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, 30, Cols * (TileW + Gap), 22));
            for (int i = 0; i < styles.Count; i++)
            {
                string style = styles[i];
                double x = (i % Cols) * (TileW + Gap), y = 58 + (i / Cols) * (TileH + Gap);
                c.AddDynamicCustomDraw(ElementBounds.Fixed(x, y, TileW, TileH - 34), (ctx, surface, b) => DrawSilhouette(ctx, b, style), "sil-" + style);
                c.AddSmallButton(Lang.Get("shinobiarts:maskstyle-" + style), () => { onPick(style); TryClose(); return true; },
                    ElementBounds.Fixed(x, y + TileH - 32, TileW, 26), EnumButtonStyle.Small, "btn-" + style);
            }
            c.AddStaticText(Lang.Get("shinobiarts:maskstyle-close"), CairoFont.WhiteDetailText(),
                ElementBounds.Fixed(0, 58 + ((styles.Count + Cols - 1) / Cols) * (TileH + Gap), Cols * (TileW + Gap), 20));
            SingleComposer = c.EndChildElements().Compose();
        }

        static void DrawSilhouette(Context ctx, ElementBounds b, string style)
        {
            ctx.SetSourceRGBA(0, 0, 0, 0.25);
            ctx.Rectangle(0, 0, b.InnerWidth, b.InnerHeight);
            ctx.Fill();
            int W = ClayMaskData.W, H = ClayMaskData.H;
            double s = Math.Min(b.InnerWidth / W, (b.InnerHeight - 14) / H);
            double ox = (b.InnerWidth - W * s) / 2;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (!ClayMaskData.OnMask(style, x, y)) continue;
                    ctx.SetSourceRGBA(0.93, 0.91, 0.87, 1);
                    ctx.Rectangle(ox + x * s, y * s, s + 0.3, s + 0.3);
                    ctx.Fill();
                }
            ctx.SetSourceRGBA(0.85, 0.8, 0.65, 1);
            ctx.SelectFontFace("Sans", FontSlant.Normal, FontWeight.Normal);
            ctx.SetFontSize(GuiElement.scaled(11));
            string t = Lang.Get("shinobiarts:maskstyle-clay", ClayMaskData.ClayFor(style));
            var ext = ctx.TextExtents(t);
            ctx.MoveTo((b.InnerWidth - ext.Width) / 2, b.InnerHeight - 2);
            ctx.ShowText(t);
        }
    }
}
