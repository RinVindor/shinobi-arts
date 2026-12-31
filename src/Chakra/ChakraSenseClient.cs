using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Client side of chakra sensing: the Sense Chakra read-out, the Suppress Chakra key (hold Y),
    /// See Chakra auras and residue mist (particles), See Through Chakra notes on the creature you look at.
    /// </summary>
    public class ChakraSenseClient : ModSystem
    {
        public const string SuppressHotkey = "shinobiarts-suppress";
        const int HighlightSlot = 7351;

        ICoreClientAPI capi;
        ChakraSenseHud hud;
        SenseResultPacket sense; long senseMs;
        SeeChakraPacket see; long seeMs;
        ChakraLookInfoPacket look; long lookMs;
        bool holding; long holdStartMs;
        long lastLookSentMs, lastLookId;
        bool highlighting;

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;
        public override double ExecuteOrder() => 0.35;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Network.GetChannel(ChakraSenseSystem.ChannelName)
                .SetMessageHandler<SenseResultPacket>(p => { sense = p; senseMs = api.World.ElapsedMilliseconds; })
                .SetMessageHandler<SeeChakraPacket>(p => { see = p; seeMs = api.World.ElapsedMilliseconds; })
                .SetMessageHandler<ChakraLookInfoPacket>(p => { look = p; lookMs = api.World.ElapsedMilliseconds; });
            api.Input.RegisterHotKey(SuppressHotkey, "Suppress Chakra (hold)", GlKeys.Y, HotkeyType.CharacterControls);
            api.Input.SetHotKeyHandler(SuppressHotkey, _ => true);
            hud = new ChakraSenseHud(api);
            api.Event.RegisterGameTickListener(OnTick, 250);
        }

        public override void Dispose()
        {
            hud?.Dispose();
            hud = null;
        }

        bool KeyDown()
        {
            var hk = capi.Input.GetHotKeyByCode(SuppressHotkey);
            if (hk?.CurrentMapping == null) return false;
            if (capi.Gui.OpenedGuis.Any(g => g.Focused)) return false;   // typing in chat or a window
            int kc = hk.CurrentMapping.KeyCode;
            var state = capi.Input.KeyboardKeyStateRaw;
            return kc >= 0 && kc < state.Length && state[kc];
        }

        void OnTick(float dt)
        {
            var e = capi.World.Player?.Entity;
            if (e == null || hud == null) return;
            long now = capi.World.ElapsedMilliseconds;

            // Suppress Chakra: hold the key
            bool down = e.Alive && KeyDown();
            if (down != holding)
            {
                holding = down;
                if (down) holdStartMs = now;
                capi.Network.GetChannel(ChakraSenseSystem.ChannelName).SendPacket(new SuppressHoldPacket { Holding = down });
            }

            // See Through Chakra: tell the server what we focus on
            bool through = ChakraSenseSystem.SeesThrough(e);
            long id = through ? capi.World.Player.CurrentEntitySelection?.Entity?.EntityId ?? 0 : 0;
            if (id != 0 && (id != lastLookId || now - lastLookSentMs > 1000))
            {
                capi.Network.GetChannel(ChakraSenseSystem.ChannelName).SendPacket(new ChakraLookPacket { EntityId = id });
                lastLookSentMs = now;
            }
            lastLookId = id;

            var sb = new StringBuilder();
            int natural = ChakraSenseSystem.NaturalBand(ChakraSystem.GetCurrent(e));
            int drop = e.WatchedAttributes.GetInt(ChakraSenseSystem.DropAttr);
            if (holding)
                sb.AppendLine(Lang.Get("shinobiarts:suppress-holding", (int)((now - holdStartMs) / 1000), ChakraSenseSystem.BandNames[Math.Max(0, natural - drop)]));
            else if (drop > 0)
                sb.AppendLine(Lang.Get("shinobiarts:suppress-active", ChakraSenseSystem.BandNames[Math.Max(0, natural - drop)]));

            var exact = new List<BlockPos>();
            if (sense != null && now - senseMs < 2500 && AbilitySystem.IsActive(e, ChakraSenseSystem.SenseCode))
            {
                sb.AppendLine(Lang.Get("shinobiarts:sense-header", Math.Round(sense.Range, 1)));
                var entries = sense.Entries ?? Array.Empty<SenseEntry>();
                if (entries.Length == 0) sb.AppendLine(Lang.Get("shinobiarts:sense-none"));
                foreach (var s in entries)
                {
                    sb.AppendLine(Line(e, s));
                    if (s.Band >= 4) exact.Add(new BlockPos((int)Math.Floor(s.X), (int)Math.Floor(s.Y), (int)Math.Floor(s.Z), e.Pos.Dimension));
                }
            }
            if (id != 0 && look != null && look.EntityId == id && now - lookMs < 2500)
                sb.AppendLine(look.Text);

            UpdateHighlight(exact);
            hud.Show(sb.ToString().TrimEnd(), capi.ModLoader.GetModSystem<TeamHudSystem>()?.BottomBelowMiddle ?? 0);

            if (see != null && now - seeMs < 2500 && ChakraSenseSystem.SeesChakra(e)) SpawnSee(e);
        }

        void UpdateHighlight(List<BlockPos> exact)
        {
            if (exact.Count == 0 && !highlighting) return;
            capi.World.HighlightBlocks(capi.World.Player, HighlightSlot, exact, exact.Select(_ => ColorUtil.ToRgba(110, 255, 230, 120)).ToList());
            highlighting = exact.Count > 0;
        }

        static string Line(EntityPlayer me, SenseEntry s)
        {
            string band = ChakraSenseSystem.BandNames[Math.Clamp(s.Band, 0, 4)];
            string what = s.Kind == 0 ? Lang.Get("shinobiarts:sense-signature", band) : Lang.Get("shinobiarts:sense-trace", band, s.Category ?? "");
            if (s.Name != null) what += " (" + s.Name + ")";
            string where;
            if (s.Band <= 1) where = Lang.Get("shinobiarts:sense-near");
            else
            {
                where = Direction(me, s);
                if (s.Band >= 4) where += ", " + Lang.Get("shinobiarts:sense-exact", Math.Round(s.Dist, 1));
                else if (s.Band >= 3) where += ", " + Lang.Get("shinobiarts:sense-about", Math.Round(s.Dist));
                if (s.Band >= 3 && Math.Abs(s.DY) > 4) where += ", " + Lang.Get(s.DY > 0 ? "shinobiarts:sense-above" : "shinobiarts:sense-below");
            }
            if (s.Kind == 1) where += ", " + (s.AgeHours < 1 ? Lang.Get("shinobiarts:sense-fresh") : Lang.Get("shinobiarts:sense-hours", (int)Math.Round(s.AgeHours)));
            return what + ": " + where;
        }

        static string Direction(EntityPlayer me, SenseEntry s)
        {
            var v = me.Pos.GetViewVector();
            double vx = v.X, vz = v.Z, h = Math.Sqrt(vx * vx + vz * vz);
            if (h < 1e-4 || (Math.Abs(s.DX) < 1e-4 && Math.Abs(s.DZ) < 1e-4)) return Lang.Get("shinobiarts:sense-dir-here");
            vx /= h; vz /= h;
            double dot = vx * s.DX + vz * s.DZ, cross = vx * s.DZ - vz * s.DX;
            double a = Math.Atan2(cross, dot) * GameMath.RAD2DEG;   // + = right
            string side = a > 0 ? "right" : "left";
            double abs = Math.Abs(a);
            string key = abs < 22.5 ? "ahead" : abs < 67.5 ? "ahead" + side : abs < 112.5 ? side : abs < 157.5 ? "behind" + side : "behind";
            return Lang.Get("shinobiarts:sense-dir-" + key);
        }

        // ---------------- See Chakra particles ----------------

        public static int HueColor(float hue, int alpha)
        {
            float h = (hue % 1f) * 6f, s = 0.75f, v = 1f;
            int i = (int)h; float f = h - i;
            float p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
            (float r, float g, float b) = i switch { 0 => (v, t, p), 1 => (q, v, p), 2 => (p, v, t), 3 => (p, q, v), 4 => (t, p, v), _ => (v, p, q) };
            return ColorUtil.ToRgba(alpha, (int)(r * 255), (int)(g * 255), (int)(b * 255));
        }

        void SpawnSee(EntityPlayer me)
        {
            for (int i = 0; see.EntityIds != null && i < see.EntityIds.Length; i++)
            {
                if (see.EntityIds[i] == me.EntityId) continue;
                var ent = capi.World.GetEntityById(see.EntityIds[i]);
                if (ent == null) continue;
                float hgt = ent.SelectionBox?.Y2 ?? 1.8f, w = Math.Max(0.4f, ent.SelectionBox?.XSize ?? 0.6f) * 0.6f;
                int band = see.Bands[i];
                capi.World.SpawnParticles(new SimpleParticleProperties(band, band * 2, HueColor(see.Hues[i], 150),
                    ent.Pos.XYZ.AddCopy(-w, 0.1, -w), ent.Pos.XYZ.AddCopy(w, hgt, w),
                    new Vec3f(-0.05f, 0.15f, -0.05f), new Vec3f(0.05f, 0.4f, 0.05f), 0.9f, -0.02f, 0.12f, 0.12f + 0.05f * band, EnumParticleModel.Quad)
                {
                    VertexFlags = 160,
                    OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -120f),
                });
            }
            for (int i = 0; see.TraceXyz != null && i * 3 + 2 < see.TraceXyz.Length; i++)
            {
                double x = see.TraceXyz[i * 3], y = see.TraceXyz[i * 3 + 1], z = see.TraceXyz[i * 3 + 2];
                float r = 0.3f + 0.2f * see.TraceBands[i];
                capi.World.SpawnParticles(new SimpleParticleProperties(1, 1 + see.TraceBands[i] / 2, HueColor(see.TraceHues[i], 90),
                    new Vec3d(x - r, y - 0.4, z - r), new Vec3d(x + r, y + 0.4, z + r),
                    new Vec3f(-0.03f, 0.02f, -0.03f), new Vec3f(0.03f, 0.08f, 0.03f), 1.6f, 0f, 0.3f, 0.6f, EnumParticleModel.Quad)
                {
                    VertexFlags = 96,
                    OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -50f),
                });
            }
        }
    }

    /// <summary>The text read-out for sensing, suppression and See Through Chakra (shown only when it has something to say).</summary>
    public class ChakraSenseHud : HudElement
    {
        const double Height = 240;
        string shown;
        /// <summary>How far below the middle of the screen the team display ends, 0 without one. The read-out sits below it.</summary>
        double teamBottom;

        public override string ToggleKeyCombinationCode => null;
        public override bool Focusable => false;

        public ChakraSenseHud(ICoreClientAPI capi) : base(capi)
        {
            Compose();
        }

        void Compose()
        {
            SingleComposer?.Dispose();
            double middle = teamBottom > 0 ? teamBottom + 10 + Height / 2 : -60;
            var dlg = ElementBounds.Fixed(EnumDialogArea.RightMiddle, -20, middle, 420, Height);
            var textBounds = ElementBounds.Fixed(0, 0, 420, Height);
            dlg.WithChild(textBounds);
            SingleComposer = capi.Gui.CreateCompo("shinobiarts-chakrasense", dlg)
                .AddDynamicText("", CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Right), textBounds, "text")
                .Compose();
        }

        public override bool ShouldReceiveKeyboardEvents() => false;

        public void Show(string text, double teamBottom)
        {
            if (teamBottom != this.teamBottom)
            {
                this.teamBottom = teamBottom;
                Compose();
                shown = null;
            }
            if (text == shown) return;
            shown = text;
            if (string.IsNullOrEmpty(text)) { if (IsOpened()) TryClose(); return; }
            SingleComposer.GetDynamicText("text").SetNewText(text);
            if (!IsOpened()) TryOpen();
        }
    }
}
