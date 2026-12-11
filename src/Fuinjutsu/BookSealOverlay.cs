using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Cairo;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// A sealed page shows in the game's book window as an ink painting over that page. Someone who knows the
    /// jutsu and has at least the painter's Fūinjutsu level also gets a caption saying what the seal is and what it
    /// holds; to anyone else it's only ink. The rest of the book reads and writes as normal.
    /// (Client-side Harmony on GuiDialogReadonlyBook, which GuiDialogEditableBook extends.)
    /// </summary>
    public class BookSealOverlay : ModSystem
    {
        static ICoreClientAPI capi;
        static readonly ConditionalWeakTable<object, ItemStack> books = new();
        static Type bookType;
        static System.Reflection.FieldInfo curPageField;
        static LoadedTexture tex;
        static string texKey;
        Harmony harmony;

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            harmony = new Harmony("shinobiarts.bookseals");
            try
            {
                bookType = AccessTools.TypeByName("Vintagestory.GameContent.GuiDialogReadonlyBook");
                if (bookType == null) return;
                curPageField = AccessTools.Field(bookType, "curPage");
                var ctor = AccessTools.GetDeclaredConstructors(bookType).FirstOrDefault(c => c.GetParameters().FirstOrDefault()?.ParameterType == typeof(ItemStack));
                if (ctor != null) harmony.Patch(ctor, postfix: new HarmonyMethod(typeof(BookSealOverlay), nameof(CtorPostfix)));
                harmony.Patch(AccessTools.Method(typeof(GuiDialog), nameof(GuiDialog.OnRenderGUI)), postfix: new HarmonyMethod(typeof(BookSealOverlay), nameof(RenderPostfix)));
            }
            catch (Exception ex) { api.Logger.Error("[shinobiarts] Sealed page book overlay could not be set up: {0}", ex); }
        }

        public override void Dispose()
        {
            harmony?.UnpatchAll("shinobiarts.bookseals");
            tex?.Dispose(); tex = null; texKey = null;
            capi = null;
        }

        static void CtorPostfix(object __instance, ItemStack bookStack)
        {
            if (bookStack == null || FuinSeals.Tree(bookStack, false) == null || !FuinSeals.Pages(bookStack).Any()) return;
            books.AddOrUpdate(__instance, bookStack);
            capi?.ModLoader.GetModSystem<FuinSealSystem>()?.RequestGlyphs();
        }

        static void RenderPostfix(GuiDialog __instance)
        {
            if (capi == null || curPageField == null || !bookType.IsInstanceOfType(__instance)) return;
            var book = __instance;
            if (!books.TryGetValue(book, out var stack)) return;
            try
            {
                int page = (int)curPageField.GetValue(book);
                var bytes = FuinSeals.PageBytes(stack, page);
                if (bytes == null) return;
                var el = book.SingleComposer?.GetElement("text");
                if (el?.Bounds == null) return;
                string caption = Caption(stack, page, bytes);
                string key = Convert.ToBase64String(bytes) + "|" + caption;
                if (key != texKey) Build(bytes, caption, key);
                if (tex == null || tex.TextureId == 0) return;
                var b = el.Bounds;
                double w = b.OuterWidth, h = b.OuterHeight;
                double s = Math.Min(w / tex.Width, h / tex.Height);
                double dw = tex.Width * s, dh = tex.Height * s;
                // a parchment backing over the whole text area, then the painting
                capi.Render.RenderRectangle((float)b.renderX, (float)b.renderY, book.SingleComposer.zDepth + 20f, (float)w, (float)h, ColorUtil.ToRgba(255, 222, 205, 170));
                capi.Render.Render2DTexturePremultipliedAlpha(tex.TextureId, b.renderX + (w - dw) / 2, b.renderY + (h - dh) / 2, dw, dh, book.SingleComposer.zDepth + 25f);
            }
            catch (Exception ex) { capi.Logger.Warning("[shinobiarts] sealed page overlay: {0}", ex.Message); books.Remove(book); }
        }

        /// <summary>What a qualified reader is told about the page, or "" for everyone else.</summary>
        static string Caption(ItemStack stack, int page, byte[] bytes)
        {
            var e = capi.World.Player?.Entity;
            var known = capi.ModLoader.GetModSystem<FuinSealSystem>()?.KnownGlyphs;
            if (e == null || known?.Codes == null) return "";
            var cfg = capi.ModLoader.GetModSystem<ChakraSystem>()?.Config;
            var px = FuinSeals.Unpack(bytes);
            string code = null;
            for (int i = 0; i < known.Codes.Length; i++)
                if (FuinSeals.Matches(px, FuinSeals.Unpack(known.Glyphs[i]), cfg?.FuinSealRecall ?? 0.8f, cfg?.FuinSealPrecision ?? 0.75f)) { code = known.Codes[i]; break; }
            if (code == null) return "";
            if (!TestMode.On(e) && SkillSystem.GetLevel(e, SkillSystem.Fuinjutsu) < FuinSeals.PainterLevel(stack, page)) return "";
            var def = FuinSeals.Get(code);
            var t = FuinSeals.Tree(stack, false);
            string use = t?.GetString("use" + page);
            string info = t?.GetString("info" + page) ?? "";
            switch (use)
            {
                case "yoso":
                    {
                        var parts = info.Split('|');
                        string j = parts.Length > 0 ? JutsuCatalog.Get(parts[0])?.DisplayName ?? parts[0] : "?";
                        string el = parts.Length > 1 && parts[1].Length > 0 ? ChakraSenseSystem.CatName(parts[1]) : "";
                        return Lang.Get("shinobiarts:bookseal-yoso", j, el);
                    }
                case "kaikken": return Lang.Get("shinobiarts:bookseal-kaikken", info);
                case "misshi": return Lang.Get("shinobiarts:bookseal-misshi", info);
                case "store": return Lang.Get("shinobiarts:bookseal-store", t.GetTreeAttribute("data" + page)?.Count ?? 0);
                case null: return Lang.Get("shinobiarts:bookseal-ready", def?.Romaji ?? code, def?.English ?? "");
                default: return def?.Romaji ?? code;
            }
        }

        static void Build(byte[] bytes, string caption, string key)
        {
            texKey = key;
            const int W = 320, H = 380, G = 280;
            var px = FuinSeals.Unpack(bytes);
            using var surface = new ImageSurface(Format.Argb32, W, H);
            using var ctx = new Context(surface);
            ctx.SetSourceRGBA(0, 0, 0, 0);
            ctx.Operator = Operator.Source;
            ctx.Paint();
            ctx.Operator = Operator.Over;
            double cell = (double)G / FuinSeals.Size, ox = (W - G) / 2.0, oy = 14;
            var rnd = new Random(key.GetHashCode());
            for (int y = 0; y < FuinSeals.Size; y++)
                for (int x = 0; x < FuinSeals.Size; x++)
                {
                    if (!px[y * FuinSeals.Size + x]) continue;
                    // a soft brush blot, slightly uneven, so it reads as ink rather than pixels
                    double cx = ox + (x + 0.5) * cell + (rnd.NextDouble() - 0.5) * cell * 0.25;
                    double cy = oy + (y + 0.5) * cell + (rnd.NextDouble() - 0.5) * cell * 0.25;
                    double r = cell * (0.62 + rnd.NextDouble() * 0.12);
                    ctx.SetSourceRGBA(0.07, 0.06, 0.05, 0.78 + rnd.NextDouble() * 0.2);
                    ctx.Arc(cx, cy, r, 0, Math.PI * 2);
                    ctx.Fill();
                }
            if (!string.IsNullOrEmpty(caption))
            {
                var font = CairoFont.WhiteSmallText().WithColor(new double[] { 0.25, 0.12, 0.05, 1 });
                font.SetupContext(ctx);
                double ty = oy + G + 26;
                foreach (var line in Wrap(caption, 40).Take(3))
                {
                    var ext = ctx.TextExtents(line);
                    ctx.MoveTo((W - ext.Width) / 2, ty);
                    ctx.ShowText(line);
                    ty += 20;
                }
            }
            tex ??= new LoadedTexture(capi);
            capi.Gui.LoadOrUpdateCairoTexture(surface, true, ref tex);
        }

        static IEnumerable<string> Wrap(string s, int width)
        {
            var line = "";
            foreach (var w in s.Split(' '))
            {
                if (line.Length > 0 && line.Length + 1 + w.Length > width) { yield return line; line = w; }
                else line = line.Length == 0 ? w : line + " " + w;
            }
            if (line.Length > 0) yield return line;
        }
    }
}
