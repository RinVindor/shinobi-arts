using System;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Hand seal weaving (client). Shows the jutsu's seal sequence across the
    /// middle of the screen. Press each seal's key in order before time runs out:
    /// keys 1-9, 0, - and = are the 12 seals (Rat ... Boar). Escape cancels for free.
    /// A wrong seal or running out of time fizzles the jutsu (half its chakra is lost).
    /// </summary>
    public class SealWeaving
    {
        readonly ICoreClientAPI capi;
        readonly ShinobiConfig config;
        SealHud hud;

        JutsuInfo jutsu;
        int step;
        long startMs;
        float timeLimit;
        Action onSuccess, onFail;
        long lastInputMs;

        public bool Active => jutsu != null;

        static readonly GlKeys[] SealKeys =
        {
            GlKeys.Number1, GlKeys.Number2, GlKeys.Number3, GlKeys.Number4, GlKeys.Number5, GlKeys.Number6,
            GlKeys.Number7, GlKeys.Number8, GlKeys.Number9, GlKeys.Number0, GlKeys.Minus, GlKeys.Plus
        };

        static readonly AssetLocation SealSound = new("shinobiarts", "sounds/seal");
        const float SoundRange = 8f;
        const float CompleteVolume = 0.8f;

        public SealWeaving(ICoreClientAPI capi, ShinobiConfig config)
        {
            this.capi = capi;
            this.config = config;
            capi.Event.KeyDown += OnKeyDown;
            capi.Event.RegisterGameTickListener(OnTick, 50);
        }

        /// <summary>Start weaving. Proficiency tier gives more time per seal.</summary>
        public void Begin(JutsuInfo j, int tier, Action success, Action fail)
        {
            jutsu = j;
            step = 0;
            startMs = capi.World.ElapsedMilliseconds;
            timeLimit = j.Seals.Length * (config.SealSecondsPerSeal + config.SealExtraSecondsPerTier * tier) * JutsuMods.SealTimeMul(capi.World.Player?.Entity) + 0.5f;
            onSuccess = success;
            onFail = fail;

            hud ??= new SealHud(capi);
            hud.Show(this);
            Anims?.SealsBegin();
            CastingApi.RaiseWeaveStarted(j);
        }

        NinjaAnimations Anims => capi.ModLoader.GetModSystem<NinjaAnimations>();
        SealDisplay Display => capi.ModLoader.GetModSystem<SealDisplay>();

        /// <summary>Show nearby players the seals formed so far.</summary>
        void ReportSeals(int state)
        {
            if (jutsu == null || step == 0) return;
            Display?.Report(jutsu.Code, jutsu.Seals.Take(step), jutsu.Seals.Length, state);
        }

        public JutsuInfo Jutsu => jutsu;
        public int Step => step;
        public float TimeLeftFraction => jutsu == null ? 0 : GameMath.Clamp(1f - (capi.World.ElapsedMilliseconds - startMs) / 1000f / timeLimit, 0f, 1f);

        void OnKeyDown(KeyEvent e)
        {
            if (!Active) return;

            if (e.KeyCode == (int)GlKeys.Escape)
            {
                e.Handled = true;
                End(null);
                capi.TriggerIngameError(this, "shinobiarts-seals", "Hand seals cancelled.");
                return;
            }

            int seal = Array.IndexOf(SealKeys, (GlKeys)e.KeyCode);
            if (seal < 0) return;
            e.Handled = true; // don't also switch hotbar slots

            long now = capi.World.ElapsedMilliseconds;
            if (now - lastInputMs < 60) return; // ignore key repeat / double delivery
            lastInputMs = now;

            Submit(seal);
        }

        /// <summary>
        /// Forms one seal (index into <see cref="HandSeals.Names"/>), from a key or from another mod
        /// through <see cref="CastingApi"/>. The right seal advances the weave; a wrong one fizzles it.
        /// </summary>
        public SealInput Submit(int seal)
        {
            if (!Active || seal < 0 || seal >= HandSeals.Names.Length) return SealInput.NotWeaving;

            if (HandSeals.Names[seal] == jutsu.Seals[step])
            {
                step++;
                Anims?.SealStroke(); // one hand movement per correct seal
                ReportSeals(step >= jutsu.Seals.Length ? SealDisplay.Done : SealDisplay.Weaving);
                if (step >= jutsu.Seals.Length)
                {
                    // Sequence complete: the seal sound plays once, as the jutsu goes off.
                    PlaySealSound(capi);
                    End(onSuccess, 220);
                    return SealInput.Completed;
                }
                hud.Refresh();
                return SealInput.Accepted;
            }
            capi.TriggerIngameError(this, "shinobiarts-seals", $"Wrong seal ({HandSeals.Names[seal]}). The jutsu fizzled.");
            End(onFail);
            return SealInput.Wrong;
        }

        /// <summary>The seal the weave needs next (index into <see cref="HandSeals.Names"/>), or -1 when not weaving.</summary>
        public int ExpectedSeal => Active ? HandSeals.IndexOf(jutsu.Seals[step]) : -1;

        /// <summary>Gives the current weave extra seconds before it runs out (for slower input such as speech).</summary>
        public void AddTime(float seconds)
        {
            if (Active && seconds > 0) timeLimit += seconds;
        }

        /// <summary>
        /// The seal sound, played once when a jutsu with hand seals goes off:
        /// at the last woven seal, or at once when the seals are formed automatically.
        /// </summary>
        public static void PlaySealSound(ICoreClientAPI capi)
        {
            capi.World.PlaySoundAt(SealSound, capi.World.Player.Entity, null, false, SoundRange, CompleteVolume);
        }

        void OnTick(float dt)
        {
            if (!Active) return;
            if (TimeLeftFraction <= 0)
            {
                capi.TriggerIngameError(this, "shinobiarts-seals", "Too slow. The jutsu fizzled.");
                End(onFail);
                return;
            }
            hud.UpdateTimer();
        }

        void End(Action then, int animHoldMs = 0)
        {
            bool success = then != null && then == onSuccess;
            if (!success) ReportSeals(SealDisplay.Fizzled); // cancelled, wrong seal or too slow
            jutsu = null;
            Anims?.SealsEnd(animHoldMs);
            hud?.TryClose();
            then?.Invoke();
            CastingApi.RaiseWeaveEnded(success);
        }
    }

    /// <summary>What happened to one formed seal.</summary>
    public enum SealInput
    {
        /// <summary>No weave is running.</summary>
        NotWeaving,
        /// <summary>The right seal; more are needed.</summary>
        Accepted,
        /// <summary>The right seal and the last one: the jutsu goes off.</summary>
        Completed,
        /// <summary>A wrong seal: the jutsu fizzled.</summary>
        Wrong,
    }

    /// <summary>The seal strip shown while weaving.</summary>
    public class SealHud : HudElement
    {
        SealWeaving w;

        public SealHud(ICoreClientAPI capi) : base(capi) { }

        public override string ToggleKeyCombinationCode => null;
        public override bool Focusable => false;
        public override bool ShouldReceiveKeyboardEvents() => false;

        public void Show(SealWeaving weaving)
        {
            w = weaving;
            Compose();
            TryOpen();
        }

        public void Refresh() => Compose();

        public void UpdateTimer() => SingleComposer?.GetCustomDraw("timer")?.Redraw();

        void Compose()
        {
            var j = w.Jutsu;
            if (j == null) return;

            const double box = 54, gap = 6;
            int n = j.Seals.Length;
            double width = Math.Max(300, n * (box + gap));

            var dialogBounds = ElementBounds.Fixed(EnumDialogArea.CenterMiddle, 0, 140, width, 120);
            var compo = capi.Gui.CreateCompo("shinobiarts-seals", dialogBounds);

            compo.AddStaticText($"{j.DisplayName}  [{j.RankLabel}]", CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Center),
                ElementBounds.Fixed(0, 0, width, 20));

            double x0 = (width - n * (box + gap) + gap) / 2;
            int stepNow = w.Step;
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                string seal = j.Seals[i];
                int sealIdx = HandSeals.IndexOf(seal);
                var b = ElementBounds.Fixed(x0 + i * (box + gap), 24, box, box);
                compo.AddStaticCustomDraw(b, (ctx, s, bb) => DrawSeal(ctx, bb, idx < stepNow, idx == stepNow));
                compo.AddStaticText(seal, CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Center),
                    ElementBounds.Fixed(x0 + i * (box + gap), 30, box, 18));
                compo.AddStaticText("[" + HandSeals.KeyLabels[sealIdx] + "]", CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Center),
                    ElementBounds.Fixed(x0 + i * (box + gap), 50, box, 20));
            }

            compo.AddDynamicCustomDraw(ElementBounds.Fixed(0, 86, width, 8), DrawTimer, "timer");
            compo.AddStaticText("Keys 1-9, 0, -, = form seals.  Esc cancels.", CairoFont.WhiteDetailText().WithOrientation(EnumTextOrientation.Center),
                ElementBounds.Fixed(0, 98, width, 18));

            SingleComposer = compo.Compose();
        }

        static void DrawSeal(Context ctx, ElementBounds b, bool done, bool current)
        {
            double x = b.drawX, y = b.drawY, w = b.InnerWidth, h = b.InnerHeight;
            ctx.SetSourceRGBA(0, 0, 0, 0.55);
            ctx.Rectangle(x, y, w, h);
            ctx.Fill();

            if (done) ctx.SetSourceRGBA(0.16, 0.36, 0.92, 0.9);
            else if (current) ctx.SetSourceRGBA(0.93, 0.76, 0.32, 1);
            else ctx.SetSourceRGBA(1, 1, 1, 0.25);
            ctx.LineWidth = GuiElement.scaled(current ? 3 : 2);
            ctx.Rectangle(x + 1, y + 1, w - 2, h - 2);
            ctx.Stroke();
        }

        void DrawTimer(Context ctx, ImageSurface s, ElementBounds b)
        {
            double f = w?.TimeLeftFraction ?? 0;
            ctx.SetSourceRGBA(0, 0, 0, 0.5);
            ctx.Rectangle(0, 0, b.InnerWidth, b.InnerHeight);
            ctx.Fill();
            ctx.SetSourceRGBA(0.93, 0.76 * f + 0.2, 0.32 * f, 1);
            ctx.Rectangle(0, 0, b.InnerWidth * f, b.InnerHeight);
            ctx.Fill();
        }
    }
}

