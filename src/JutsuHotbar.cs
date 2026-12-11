using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    /// <summary>Saved hotbar layout: which ability sits on which Shift+# key.</summary>
    public class JutsuLoadoutData
    {
        /// <summary>Ability code per slot; index 0 = Shift+1 ... index 9 = Shift+0. Null = empty.</summary>
        public string[] Slots = new string[JutsuLoadout.SlotCount];

        /// <summary>
        /// Natures whose bolt was already put on the bar automatically, so a bolt the
        /// player took off is not put back.
        /// </summary>
        public List<string> PlacedNatures = new List<string>();
    }

    /// <summary>
    /// Client-side Shift+# assignments. The server only ever receives an ability code,
    /// so the layout lives on the client and is saved to ModConfig/shinobiarts-hotbar.json.
    /// </summary>
    public static class JutsuLoadout
    {
        public const int SlotCount = 10;
        const string FileName = "shinobiarts-hotbar.json";

        static ICoreClientAPI capi;
        static JutsuLoadoutData data;
        /// <summary>Slot (1..10) that held the old single Elemental Bolt key, or 0.</summary>
        static int legacyBoltSlot;

        /// <summary>Preferred empty slots for a newly known nature's bolt (Shift+3, Shift+4 first).</summary>
        static readonly int[] BoltSlotOrder = { 3, 4, 9, 10, 1, 2, 5, 6, 7, 8 };

        public static event Action Changed;

        public static void Init(ICoreClientAPI api)
        {
            capi = api;
            Changed = null; // drop listeners left over from a previous world
            try { data = api.LoadModConfig<JutsuLoadoutData>(FileName); }
            catch (Exception ex) { api.Logger.Warning("[shinobiarts] Could not read {0}: {1}", FileName, ex.Message); }

            if (data?.Slots == null || data.Slots.Length != SlotCount) { data = Defaults(); Save(); }
            data.PlacedNatures ??= new List<string>();
            // Before 0.63.2 one "Elemental Bolt" key cast the active nature; its slot goes to the first nature's bolt.
            legacyBoltSlot = Array.IndexOf(data.Slots, AbilitySystem.LegacyElementalBolt) + 1;
            // Save migration (0.64.0): the placeholder bolts became the Elemental Beatdown variants; keep their slots.
            for (int i = 0; i < SlotCount; i++)
            {
                string c = data.Slots[i];
                if (c == null || !AbilitySystem.IsBolt(c)) continue;
                var v = ElementalBeatdown.ForNature(c.Substring(5));
                if (v != null && Array.IndexOf(data.Slots, v.Code) < 0) data.Slots[i] = v.Code;
            }
            // Drop codes that no longer exist (renamed or removed abilities).
            for (int i = 0; i < SlotCount; i++)
                if (data.Slots[i] != null && AbilitySystem.Get(data.Slots[i]) == null) data.Slots[i] = null;
        }

        static JutsuLoadoutData Defaults()
        {
            var d = new JutsuLoadoutData();
            foreach (var a in AbilitySystem.Abilities)
                if (a.DefaultSlot >= 1 && a.DefaultSlot <= SlotCount) d.Slots[a.DefaultSlot - 1] = a.Code;
            return d;
        }

        static void Save()
        {
            try { capi?.StoreModConfig(data, FileName); }
            catch (Exception ex) { capi?.Logger.Warning("[shinobiarts] Could not save {0}: {1}", FileName, ex.Message); }
            Changed?.Invoke();
        }

        /// <summary>Ability code on a slot (1..10, 10 = the 0 key), or null.</summary>
        public static string CodeIn(int slot)
        {
            if (data == null) return AbilitySystem.Abilities.FirstOrDefault(a => a.DefaultSlot == slot)?.Code;
            return slot >= 1 && slot <= SlotCount ? data.Slots[slot - 1] : null;
        }

        public static NinjaAbility InSlot(int slot) => AbilitySystem.Get(CodeIn(slot));

        /// <summary>Slot (1..10) holding this ability, or 0 when it is not on the bar.</summary>
        public static int SlotOf(string code)
        {
            if (data == null) return 0;
            int i = Array.IndexOf(data.Slots, code);
            return i < 0 ? 0 : i + 1;
        }

        /// <summary>Put an ability on a slot. It leaves any other slot it was on.</summary>
        public static void Assign(int slot, string code)
        {
            if (data == null || slot < 1 || slot > SlotCount) return;
            if (code != null)
                for (int i = 0; i < SlotCount; i++) if (data.Slots[i] == code) data.Slots[i] = null;
            data.Slots[slot - 1] = code;
            Save();
        }

        public static void Reset() { data = Defaults(); legacyBoltSlot = 0; Save(); }

        /// <summary>
        /// Puts the Elemental Beatdown rank one jutsu of each nature the player knows (and of
        /// each nature Kekkei Genkai they hold) on an empty slot, once each. Before 0.64.0
        /// this placed the placeholder bolts.
        /// </summary>
        public static void SyncNatureBolts(Entity e)
        {
            if (data == null || e == null) return;
            var known = NatureSystem.GetKnown(e);
            if (known.Count == 0) return;
            string first = NatureSystem.GetFirst(e);
            bool changed = false;
            // Elemental Beatdown unlocks at Ninjutsu ElementalBeatdown.UnlockLevel, so wait until then.
            bool levelOk = TestMode.On(e) || SkillSystem.GetLevel(e, SkillSystem.Ninjutsu) >= ElementalBeatdown.UnlockLevel;
            foreach (string nature in known)
            {
                if (!levelOk || data.PlacedNatures.Contains(nature)) continue;
                data.PlacedNatures.Add(nature);
                changed = true;
                string code = ElementalBeatdown.ForNature(nature)?.Code;
                if (code == null) continue;
                if (AbilitySystem.Get(code) == null || SlotOf(code) > 0) continue;
                int slot = 0;
                if (nature == first && legacyBoltSlot > 0 && data.Slots[legacyBoltSlot - 1] == null) slot = legacyBoltSlot;
                if (slot == 0) slot = BoltSlotOrder.FirstOrDefault(s => data.Slots[s - 1] == null);
                if (slot > 0) data.Slots[slot - 1] = code;
            }
            // Nature Kekkei Genkai: the release's Elemental Beatdown variant, once per bloodline.
            foreach (string kg in KekkeiGenkai.GetKnown(e))
            {
                var v = ElementalBeatdown.ForBloodline(kg);
                if (!levelOk || v == null || !KekkeiGenkai.Has(e, kg) || data.PlacedNatures.Contains("kg:" + kg)) continue;
                data.PlacedNatures.Add("kg:" + kg);
                changed = true;
                if (SlotOf(v.Code) > 0) continue;
                int slot = BoltSlotOrder.FirstOrDefault(s => data.Slots[s - 1] == null);
                if (slot > 0) data.Slots[slot - 1] = v.Code;
            }
            if (changed) { legacyBoltSlot = 0; Save(); }
        }
    }

    /// <summary>Jutsu icon textures (assets/shinobiarts/textures/jutsu/*.png) drawn with Cairo.</summary>
    public static class JutsuIcons
    {
        static readonly Dictionary<string, ImageSurface> cache = new();

        /// <summary>Icon file for an ability key (textures/jutsu/{code}.png).</summary>
        public static string IconFor(NinjaAbility a, Entity e) => a?.Code;

        static ImageSurface Get(ICoreClientAPI capi, string icon)
        {
            if (icon == null) return null;
            if (cache.TryGetValue(icon, out var s)) return s;
            s = null;
            // "natures/<code>" and other paths with a folder load from textures/<path>.png.
            var loc = new AssetLocation("shinobiarts", (icon.Contains('/') ? "textures/" : "textures/jutsu/") + icon + ".png");
            if (capi.Assets.Exists(loc))
            {
                try { s = GuiElement.getImageSurfaceFromAsset(capi, loc); }
                catch (Exception ex) { capi.Logger.Warning("[shinobiarts] Icon {0} failed to load: {1}", loc, ex.Message); }
            }
            cache[icon] = s;
            return s;
        }

        /// <summary>Frees the loaded icon images (on leaving a world).</summary>
        public static void ClearCache()
        {
            foreach (var s in cache.Values) s?.Dispose();
            cache.Clear();
        }

        /// <summary>Size in pixels that jutsu icon art is drawn at; the category ring is measured in these pixels.</summary>
        const double IconArtSize = 64;

        /// <summary>Category ring colours (RGB 0..1), one per skill, drawn around every jutsu icon.</summary>
        static readonly Dictionary<string, double[]> CategoryColours = new()
        {
            [SkillSystem.ChakraControl] = new[] { 70 / 255.0, 200 / 255.0, 210 / 255.0 },
            [SkillSystem.Ninjutsu] = new[] { 235 / 255.0, 180 / 255.0, 60 / 255.0 },
            [SkillSystem.Taijutsu] = new[] { 90 / 255.0, 190 / 255.0, 90 / 255.0 },
            [SkillSystem.Genjutsu] = new[] { 170 / 255.0, 100 / 255.0, 220 / 255.0 },
            [SkillSystem.Fuinjutsu] = new[] { 215 / 255.0, 60 / 255.0, 60 / 255.0 },
        };

        /// <summary>How much of the ring colour is kept for its dark edge lines.</summary>
        const double RingEdgeShade = 0.35;

        /// <summary>Opacity of the dark cooldown sweep over an icon.</summary>
        const double CooldownShadeAlpha = 0.4;

        /// <summary>
        /// Draws a jutsu icon into a square at (x, y) of `size` pixels (already scaled), with the
        /// solid ring of its category (Chakra Control, Ninjutsu, Taijutsu, Genjutsu or Fūinjutsu).
        /// The ring is drawn even when the icon art is missing, so the slot still shows its category.
        /// </summary>
        public static bool Draw(ICoreClientAPI capi, Context ctx, string icon, double x, double y, double size, double alpha = 1)
        {
            bool drawn = Paint(capi, ctx, icon, x, y, size, size, alpha);
            DrawCategoryRing(ctx, SkillOf(icon), x, y, size, alpha);
            return drawn;
        }

        /// <summary>Skill (category) of a jutsu icon code, or null for icons that are not jutsu.</summary>
        static string SkillOf(string icon)
        {
            if (icon == null || icon.Contains('/')) return null;
            return AbilitySystem.Get(icon)?.Skill ?? JutsuCatalog.Get(icon)?.Skill;
        }

        /// <summary>
        /// Solid ring over the outer edge of an icon: a 3 px band of the category colour between
        /// two 1 px dark lines, measured in icon art pixels and scaled with the icon.
        /// </summary>
        static void DrawCategoryRing(Context ctx, string skill, double x, double y, double size, double alpha)
        {
            if (skill == null || !CategoryColours.TryGetValue(skill, out var colour)) return;
            double unit = size / IconArtSize;
            ctx.Save();
            ctx.SetSourceRGBA(colour[0] * RingEdgeShade, colour[1] * RingEdgeShade, colour[2] * RingEdgeShade, alpha);
            ctx.LineWidth = unit;
            ctx.Rectangle(x + 0.5 * unit, y + 0.5 * unit, size - unit, size - unit);
            ctx.Rectangle(x + 4.5 * unit, y + 4.5 * unit, size - 9 * unit, size - 9 * unit);
            ctx.Stroke();
            ctx.SetSourceRGBA(colour[0], colour[1], colour[2], alpha);
            ctx.LineWidth = 3 * unit;
            ctx.Rectangle(x + 2.5 * unit, y + 2.5 * unit, size - 5 * unit, size - 5 * unit);
            ctx.Stroke();
            ctx.Restore();
        }

        /// <summary>
        /// Darkens the part of an icon square whose cooldown is still running. The clear part
        /// opens clockwise from 12 o'clock as the cooldown runs out; <paramref name="remaining"/>
        /// goes from 1 (just cast) to 0 (ready).
        /// </summary>
        public static void DrawCooldownSweep(Context ctx, double x, double y, double size, double remaining)
        {
            if (remaining <= 0) return;
            double centreX = x + size / 2, centreY = y + size / 2;
            double topAngle = -Math.PI / 2;
            double startAngle = topAngle + (1 - remaining) * 2 * Math.PI;
            ctx.Save();
            ctx.Rectangle(x, y, size, size);
            ctx.Clip();
            ctx.MoveTo(centreX, centreY);
            // The radius reaches the corners so the shade fills the whole square.
            ctx.Arc(centreX, centreY, size, startAngle, topAngle + 2 * Math.PI);
            ctx.ClosePath();
            ctx.SetSourceRGBA(0, 0, 0, CooldownShadeAlpha);
            ctx.Fill();
            ctx.Restore();
        }

        /// <summary>Draws a nature or release icon (textures/natures/{code}.png).</summary>
        public static bool DrawNature(ICoreClientAPI capi, Context ctx, string nature, double x, double y, double size, double alpha = 1)
            => Paint(capi, ctx, NatureIcons.Path(nature), x, y, size, size, alpha);

        /// <summary>Size in pixels of an icon or image key (e.g. "handbook/chakra-network"), or null if missing.</summary>
        public static (int w, int h)? SizeOf(ICoreClientAPI capi, string icon)
        {
            var surf = Get(capi, icon);
            return surf == null ? null : (surf.Width, surf.Height);
        }

        /// <summary>Draws an icon or image key stretched into a w x h box.</summary>
        public static bool Paint(ICoreClientAPI capi, Context ctx, string icon, double x, double y, double w, double h, double alpha = 1)
        {
            var surf = Get(capi, icon);
            if (surf == null) return false;
            ctx.Save();
            ctx.Translate(x, y);
            ctx.Scale(w / surf.Width, h / surf.Height);
            ctx.SetSourceSurface(surf, 0, 0);
            ctx.PaintWithAlpha(alpha);
            ctx.Restore();
            return true;
        }

        /// <summary>English name, romaji (or null) and rank for an ability key.</summary>
        public static (string english, string romaji, string rank) Names(NinjaAbility a, Entity e)
        {
            var info = JutsuCatalog.Get(AbilitySystem.JutsuCodeFor(a, e));
            if (info == null) return (a.Name, null, null);
            return (info.English, info.Romaji, info.Rank);
        }

        public static string KeyLabel(int slot) => slot == 10 ? "0" : slot.ToString();
    }

    /// <summary>
    /// Ten square slots down the left edge of the screen, styled like the vanilla hotbar,
    /// showing the jutsu on each Shift+# key. Lit gold while a jutsu is switched on;
    /// dimmed while it is still locked.
    /// </summary>
    public class JutsuHotbarHud : HudElement
    {
        /// <summary>Slot size, in unscaled GUI pixels: the same as a vanilla hotbar slot.</summary>
        static double Slot => GuiElementPassiveItemSlot.unscaledSlotSize;

        /// <summary>Space between slots: the vanilla slot-grid padding.</summary>
        static double Gap => GuiElementItemSlotGridBase.unscaledSlotPadding;

        /// <summary>Space between the panel edge and the slots, as on the vanilla hotbar (HudHotbar places its grid 10 px in).</summary>
        const double Pad = 10;

        /// <summary>Gap between the bar and the left edge of the screen, and its smallest gap to the top edge.</summary>
        const double ScreenEdgeOffset = 8;

        /// <summary>Client setting holding the chat window's inner height, set with /chatsize (vanilla default 200).</summary>
        const string ChatHeightSetting = "chatWindowHeight";

        /// <summary>Vanilla chat window height when the setting is missing.</summary>
        const int DefaultChatHeight = 200;

        /// <summary>
        /// Height the vanilla chat window adds around its text area, and how far it sits above the screen bottom
        /// (HudDialogChat: tabs 23 + input 25 + three 3 px paddings, placed 100 px up). Same in 1.22.7 and 1.23.0-pre3.
        /// </summary>
        const double ChatChromeHeight = 23 + 25 + 3 * 3, ChatBottomOffset = 100;

        /// <summary>Space kept between the bottom of the bar and the top of the chat tabs.</summary>
        const double ChatClearance = 8;

        /// <summary>Outline width of the vanilla dialog panel behind the hotbar (AddShadedDialogBG default).</summary>
        const double PanelStrokeWidth = 5;

        /// <summary>Opacity of the vanilla dialog panel behind the hotbar (AddShadedDialogBG default).</summary>
        const float PanelAlpha = 0.75f;

        /// <summary>Gap between a slot's edge and its jutsu icon, so the slot's dark rim stays visible.</summary>
        const double IconInset = 3;

        /// <summary>Width of the vanilla slot rim strokes (GuiElementItemSlotGridBase.ComposeInteractiveElements).</summary>
        const double SlotRimWidth = 4.5;

        /// <summary>Blur radius of the vanilla slot rim, applied twice.</summary>
        const double SlotRimBlur = 4;

        /// <summary>Opacity of the dark inner rim of a vanilla slot.</summary>
        const double SlotRimDarkAlpha = 0.8;

        /// <summary>Font size and offset of the Shift+# key number in a slot's top-left corner.</summary>
        const double KeyFontSize = 12, KeyLabelOffsetX = 5, KeyLabelOffsetY = 2, KeyLabelSize = 14;

        /// <summary>How often the cooldown sweeps are redrawn while any cooldown runs.</summary>
        const int CooldownRedrawMs = 50;

        string lastSig;
        readonly long tickId;
        readonly long cooldownTickId;
        bool cooldownShown;

        public JutsuHotbarHud(ICoreClientAPI capi) : base(capi)
        {
            tickId = capi.Event.RegisterGameTickListener(_ => Refresh(), 250);
            cooldownTickId = capi.Event.RegisterGameTickListener(_ => RedrawCooldowns(), CooldownRedrawMs);
            JutsuLoadout.Changed += OnLoadoutChanged;
        }

        /// <summary>Redraws the sweep layer while a cooldown runs, and once more when the last one ends.</summary>
        void RedrawCooldowns()
        {
            bool running = JutsuCooldowns.AnyRunning;
            if (!running && !cooldownShown) return;
            cooldownShown = running;
            Composers["jutsuhotbar"]?.GetCustomDraw("cooldowns")?.Redraw();
        }

        void OnLoadoutChanged() { lastSig = null; Refresh(); }

        public override void Dispose()
        {
            JutsuLoadout.Changed -= OnLoadoutChanged;
            capi.Event.UnregisterGameTickListener(tickId);
            capi.Event.UnregisterGameTickListener(cooldownTickId);
            base.Dispose();
        }

        public override string ToggleKeyCombinationCode => null;
        public override bool Focusable => false;
        public override double InputOrder => 1;
        // Never closes (Escape and friends must not hide it).
        public override bool TryClose() => false;
        public override bool ShouldReceiveKeyboardEvents() => false;

        /// <summary>
        /// True when a slot should be lit gold: a toggle that is on, an active Henge, a held
        /// Earth Shield, a readied Taijutsu strike or a primed Body Replacement. This is
        /// the only on/off indicator (there are no popups).
        /// </summary>
        static bool Lit(Entity e, NinjaAbility a)
        {
            if (AbilitySystem.IsActive(e, a.Code)) return true;
            var wa = e.WatchedAttributes;
            if (a.Code == AbilitySystem.Henge) return HengeSystem.IsDisguised(e);
            if (a.Code == AbilitySystem.Kawarimi) return wa.GetBool(AcademyJutsuSystem.PrimedAttrKey);
            if (a.Code == "toujun") return wa.GetBool(ElementalJutsuSystem.ShieldAttrKey);
            string readied = wa.GetString(TaijutsuSystem.ReadiedAttrKey, "");
            return readied != "" && readied == a.Code;
        }

        /// <summary>Screen height in unscaled GUI pixels.</summary>
        double ScreenHeight => capi.Render.FrameHeight / Math.Max(0.01, RuntimeEnv.GUIScale);

        /// <summary>Top of the vanilla chat tabs, in unscaled GUI pixels from the top of the screen.</summary>
        double ChatTop()
        {
            int inner = capi.Settings.Int.Get(ChatHeightSetting, DefaultChatHeight);
            return ScreenHeight - ChatBottomOffset - ChatChromeHeight - inner;
        }

        /// <summary>
        /// Distance from the top of the screen to the top of the bar: centred on the screen as before, but raised
        /// until its bottom clears the chat tabs. On a screen too short for both it stops at the top edge.
        /// </summary>
        double TopOffset(double height)
        {
            double centred = (ScreenHeight - height) / 2;
            double aboveChat = ChatTop() - ChatClearance - height;
            return Math.Max(ScreenEdgeOffset, Math.Min(centred, aboveChat));
        }

        string Signature(Entity e)
        {
            // Screen size, GUI scale and chat size move the bar, so a change to any of them recomposes it.
            var parts = new List<string> { string.Join(",", NatureSystem.GetKnown(e)), HengeSystem.IsDisguised(e) ? "H" : "",
                $"{capi.Render.FrameHeight}x{RuntimeEnv.GUIScale}x{capi.Settings.Int.Get(ChatHeightSetting, DefaultChatHeight)}" };
            for (int s = 1; s <= JutsuLoadout.SlotCount; s++)
            {
                var a = JutsuLoadout.InSlot(s);
                parts.Add(a == null ? "_" : a.Code + (Lit(e, a) ? "+" : "") + (AbilitySystem.IsUnlocked(e, a) ? "" : "L"));
            }
            return string.Join("|", parts);
        }

        void Refresh()
        {
            var e = capi.World?.Player?.Entity;
            if (e == null) return;
            JutsuLoadout.SyncNatureBolts(e);
            string sig = Signature(e);
            if (sig != lastSig)
            {
                lastSig = sig;
                Compose(e);
            }
            // Always shown. F4 hides it with the rest of the HUD (the game skips the Ortho stage).
            if (!IsOpened()) TryOpen();
        }


        void Compose(Entity e)
        {
            int n = JutsuLoadout.SlotCount;
            double height = Pad * 2 + n * Slot + (n - 1) * Gap;
            double width = Pad * 2 + Slot;

            var dialogBounds = new ElementBounds
            {
                Alignment = EnumDialogArea.LeftTop,
                BothSizing = ElementSizing.Fixed,
                fixedWidth = width,
                fixedHeight = height
            }.WithFixedAlignmentOffset(ScreenEdgeOffset, TopOffset(height));

            var slots = Enumerable.Range(1, n).Select(s =>
            {
                var a = JutsuLoadout.InSlot(s);
                return (slot: s,
                        icon: JutsuIcons.IconFor(a, e),
                        active: a != null && Lit(e, a),
                        locked: a != null && !AbilitySystem.IsUnlocked(e, a));
            }).ToArray();

            // The same shaded, blurred panel the vanilla hotbar sits on.
            var panel = new GuiElementDialogBackground(capi, ElementBounds.Fill, false, PanelStrokeWidth, PanelAlpha) { FullBlur = true };
            var compo = capi.Gui.CreateCompo("shinobiarts-jutsuhotbar", dialogBounds)
                .AddStaticElement(panel)
                .AddStaticCustomDraw(ElementBounds.Fixed(0, 0, width, height), (ctx, surface, b) => DrawBar(ctx, b, slots))
                .AddDynamicCustomDraw(ElementBounds.Fixed(0, 0, width, height), (ctx, surface, b) => DrawCooldowns(ctx, b, slots), "cooldowns");

            var keyFont = CairoFont.WhiteDetailText().WithFontSize((float)KeyFontSize).WithStroke(new double[] { 0, 0, 0, 1 }, 2);
            for (int i = 0; i < n; i++)
            {
                double y = Pad + i * (Slot + Gap);
                compo.AddStaticText(JutsuIcons.KeyLabel(i + 1), keyFont, ElementBounds.Fixed(Pad + KeyLabelOffsetX, y + KeyLabelOffsetY, KeyLabelSize, KeyLabelSize));
            }

            Composers["jutsuhotbar"]?.Dispose();
            Composers["jutsuhotbar"] = compo.Compose();
        }

        /// <summary>Cooldown sweep layer, drawn over the icons (see JutsuIcons.DrawCooldownSweep).</summary>
        void DrawCooldowns(Context ctx, ElementBounds b, (int slot, string icon, bool active, bool locked)[] slots)
        {
            double S(double v) => GuiElement.scaled(v);
            foreach (var s in slots)
            {
                double remaining = JutsuCooldowns.RemainingFraction(s.icon);
                if (remaining <= 0) continue;
                double inset = S(IconInset);
                double x = b.drawX + S(Pad) + inset, y = b.drawY + S(Pad + (s.slot - 1) * (Slot + Gap)) + inset;
                JutsuIcons.DrawCooldownSweep(ctx, x, y, S(Slot) - 2 * inset, remaining);
            }
        }

        void DrawBar(Context ctx, ElementBounds b, (int slot, string icon, bool active, bool locked)[] slots)
        {
            double S(double v) => GuiElement.scaled(v);
            double x0 = b.drawX, y0 = b.drawY, w = S(Slot);

            using var well = SlotWell(w);
            foreach (var s in slots)
            {
                double x = x0 + S(Pad), y = y0 + S(Pad + (s.slot - 1) * (Slot + Gap));

                ctx.SetSourceSurface(well, (int)x, (int)y);
                ctx.Paint();

                if (s.icon != null)
                {
                    double inset = S(IconInset);
                    JutsuIcons.Draw(capi, ctx, s.icon, x + inset, y + inset, w - 2 * inset, s.locked ? 0.35 : 1);
                }

                if (s.active)
                {
                    GuiElement.RoundRectangle(ctx, x - S(1), y - S(1), w + S(2), w + S(2), S(3));
                    ctx.SetSourceRGBA(0.93, 0.76, 0.32, 1);
                    ctx.LineWidth = S(3);
                    ctx.Stroke();
                }
            }
        }

        /// <summary>
        /// One empty slot of <paramref name="size"/> pixels (already scaled), drawn the way the
        /// vanilla slot grid draws its slots: slot colour, a blurred wood rim, then a dark rim.
        /// </summary>
        static ImageSurface SlotWell(double size)
        {
            int px = (int)size;
            var surface = new ImageSurface(Format.Argb32, px, px);
            using (var ctx = GuiElement.GenContext(surface))
            {
                ctx.SetSourceRGBA(GuiStyle.DialogSlotBackColor);
                GuiElement.RoundRectangle(ctx, 0, 0, size, size, GuiStyle.ElementBGRadius);
                ctx.Fill();
                ctx.SetSourceRGBA(GuiStyle.DialogSlotFrontColor);
                GuiElement.RoundRectangle(ctx, 0, 0, size, size, GuiStyle.ElementBGRadius);
                ctx.LineWidth = GuiElement.scaled(SlotRimWidth);
                ctx.Stroke();
                SurfaceTransformBlur.BlurFull(surface, GuiElement.scaled(SlotRimBlur));
                SurfaceTransformBlur.BlurFull(surface, GuiElement.scaled(SlotRimBlur));
                GuiElement.RoundRectangle(ctx, 0, 0, size, size, 1);
                ctx.LineWidth = GuiElement.scaled(SlotRimWidth);
                ctx.SetSourceRGBA(0, 0, 0, SlotRimDarkAlpha);
                ctx.Stroke();
            }
            return surface;
        }
    }

    /// <summary>Client: loads the hotbar layout and shows the left-side jutsu bar.</summary>
    public class JutsuHotbarSystem : ModSystem
    {
        JutsuHotbarHud hud;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            JutsuLoadout.Init(api);
            api.Event.LevelFinalize += () => { hud?.Dispose(); hud = new JutsuHotbarHud(api); };
            api.Event.LeaveWorld += () => { hud?.Dispose(); hud = null; JutsuIcons.ClearCache(); };

            // An admin reset this player's bar (/shinobi clear <player> hotbar).
            api.Network.GetChannel(ChakraSystem.ChannelName).SetMessageHandler<AdminHotbarResetPacket>(_ =>
            {
                JutsuLoadout.Reset();
                api.ShowChatMessage("[Shinobi Arts] An admin reset your jutsu bar to the default layout.");
            });

        }

        public override void Dispose()
        {
            hud?.Dispose();
            hud = null;
            JutsuIcons.ClearCache();
        }
    }
}
