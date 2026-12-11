using System;
using System.Collections.Generic;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// Nature and release icons: textures/natures/{code}.png, 64x64,
    /// rendered from the Nature_Icon_*.svg files. The five basic natures, every nature
    /// Kekkei Genkai (Magnet and Explosion are held but have icons), plus Yin, Yang and
    /// Yin–Yang, which are assets only and not tied to any gameplay yet.
    ///
    /// Shown only in the Ninja Arts window (Overview nature rows, Bloodline,
    /// nature filter chips), the "Choose your chakra nature" window and handbook pages
    /// (VTML tag &lt;natureicon&gt;code&lt;/natureicon&gt;). NOT on jutsu icons or the
    /// Elemental Beatdown icons (confusing).
    /// </summary>
    public static class NatureIcons
    {
        public const string Yin = "yin", Yang = "yang", YinYang = "yinyang";

        public static readonly string[] Codes =
        {
            NatureSystem.Fire, NatureSystem.Water, NatureSystem.Earth, NatureSystem.Wind, NatureSystem.Lightning,
            KekkeiGenkai.Ice, KekkeiGenkai.Wood, KekkeiGenkai.Lava, KekkeiGenkai.Boil, KekkeiGenkai.Storm,
            KekkeiGenkai.Magnet, KekkeiGenkai.Explosion, KekkeiGenkai.Scorch, KekkeiGenkai.Dust,
            Yin, Yang, YinYang,
        };

        public static bool Has(string code) => code != null && Array.IndexOf(Codes, code) >= 0;

        /// <summary>Icon key for JutsuIcons ("natures/{code}"), or null when there is no icon.</summary>
        public static string Path(string code) => Has(code) ? "natures/" + code : null;
    }

    /// <summary>
    /// Registers handbook VTML tags: &lt;natureicon&gt;fire&lt;/natureicon&gt; (inline nature icon) and
    /// &lt;saimage height="220"&gt;handbook/chakra-network&lt;/saimage&gt; (a centered picture on its own
    /// line, from textures/handbook/*.png; decoration only).
    /// </summary>
    public class NatureIconsClient : ModSystem
    {
        public const string Tag = "natureicon";
        public const string ImageTag = "saimage";

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            VtmlUtil.TagConverters[Tag] = (capi, token, fontStack, didClickLink) =>
            {
                token.Attributes.TryGetValue("code", out var code);
                code ??= token.ContentText?.Trim();
                var comp = new NatureIconComponent(capi, code, fontStack.Peek());
                comp.BoundsPerLine[0].Ascent = fontStack.Peek().GetFontExtents().Ascent;
                return comp;
            };
            VtmlUtil.TagConverters[ImageTag] = (capi, token, fontStack, didClickLink) =>
            {
                token.Attributes.TryGetValue("height", out var h);
                if (!double.TryParse(h, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var height)) height = 220;
                return new HandbookImageComponent(capi, token.ContentText?.Trim(), height);
            };
        }
    }

    /// <summary>Inline nature icon in rich text, a little taller than the font.</summary>
    public class NatureIconComponent : RichTextComponentBase
    {
        readonly string code;
        readonly CairoFont font;
        readonly double size;

        public NatureIconComponent(ICoreClientAPI capi, string code, CairoFont font) : base(capi)
        {
            this.code = code;
            this.font = font;
            size = GuiElement.scaled(font.UnscaledFontsize * 1.3);
            PaddingRight = 2;
            BoundsPerLine = new[] { new LineRectangled(0, 0, size, size) };
        }

        public override void ComposeElements(Context ctx, ImageSurface surface)
        {
            double ascent = font.GetFontExtents().Ascent;
            var b = BoundsPerLine[0];
            JutsuIcons.DrawNature(api as ICoreClientAPI, ctx, code, b.X, b.Y + ascent - size + GuiElement.scaled(3), size);
        }

        public override EnumCalcBoundsResult CalcBounds(TextFlowPath[] flowPath, double currentLineHeight, double offsetX, double lineY, out double nextOffsetX)
        {
            TextFlowPath section = GetCurrentFlowPathSection(flowPath, lineY);
            offsetX += GuiElement.scaled(PaddingLeft);
            bool wrap = offsetX + BoundsPerLine[0].Width > section.X2;
            BoundsPerLine[0].X = wrap ? 0 : offsetX;
            BoundsPerLine[0].Y = lineY + (wrap ? currentLineHeight : 0);
            nextOffsetX = (wrap ? 0 : offsetX) + BoundsPerLine[0].Width + GuiElement.scaled(PaddingRight);
            return wrap ? EnumCalcBoundsResult.Nextline : EnumCalcBoundsResult.Continue;
        }
    }

    /// <summary>A picture on its own line in rich text, centered, `height` GUI units tall.</summary>
    public class HandbookImageComponent : RichTextComponentBase
    {
        readonly string key;
        readonly double w, h;

        public HandbookImageComponent(ICoreClientAPI capi, string key, double height) : base(capi)
        {
            this.key = key;
            Float = EnumFloat.None;
            var size = JutsuIcons.SizeOf(capi, key);
            h = size == null ? 0 : GuiElement.scaled(height);
            w = size == null ? 0 : h * size.Value.w / Math.Max(1, size.Value.h);
            BoundsPerLine = new[] { new LineRectangled(0, 0, w, h + GuiElement.scaled(8)) };
        }

        public override void ComposeElements(Context ctx, ImageSurface surface)
        {
            if (w <= 0) return;
            var b = BoundsPerLine[0];
            JutsuIcons.Paint(api as ICoreClientAPI, ctx, key, b.X, b.Y + GuiElement.scaled(4), w, h);
        }

        public override EnumCalcBoundsResult CalcBounds(TextFlowPath[] flowPath, double currentLineHeight, double offsetX, double lineY, out double nextOffsetX)
        {
            // Put the tag right after a <br>: it takes the next full line(s).
            TextFlowPath section = GetCurrentFlowPathSection(flowPath, lineY);
            BoundsPerLine[0].X = Math.Max(0, (section.X2 - w) / 2);
            BoundsPerLine[0].Y = lineY;
            nextOffsetX = 0;
            return EnumCalcBoundsResult.Continue;
        }
    }
}
