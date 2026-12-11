using Vintagestory.API.Client;

namespace ShinobiArts
{
    /// <summary>
    /// A deep blue chakra bar drawn just above the vanilla health bar, using the
    /// same layout the game uses for its own health, oxygen and satiety bars.
    /// </summary>
    public class ChakraHud : HudElement
    {
        // Deep blue (RGBA, 0..1)
        static readonly double[] ChakraColor = { 0.10, 0.22, 0.78, 1.0 };

        readonly ShinobiConfig config;
        GuiElementStatbar bar;
        float lastCur = -1, lastMax = -1;

        public ChakraHud(ICoreClientAPI capi, ShinobiConfig config) : base(capi)
        {
            this.config = config;
            Compose();
            capi.Event.RegisterGameTickListener(OnTick, 100);
        }

        public override string ToggleKeyCombinationCode => null;
        public override bool Focusable => false;
        public override double InputOrder => 1;

        void Compose()
        {
            // Mirrors the vanilla stat bar layout: an 850px wide strip at the
            // bottom centre, with the health bar on its left side.
            const float width = 850f;

            ElementBounds dialogBounds = new ElementBounds
            {
                Alignment = EnumDialogArea.CenterBottom,
                BothSizing = ElementSizing.Fixed,
                fixedWidth = width,
                fixedHeight = 100
            }.WithFixedAlignmentOffset(0, 5);

            ElementBounds barBounds = ElementStdBounds
                .Statbar(EnumDialogArea.LeftTop, width * 0.41)
                .WithFixedAlignmentOffset(config.HudOffsetX, config.HudOffsetY);
            barBounds.WithFixedHeight(10);

            Composers["chakrabar"] = capi.Gui
                .CreateCompo("shinobiarts-chakrabar", dialogBounds.FlatCopy().FixedGrow(0, 20))
                .BeginChildElements(dialogBounds)
                    .AddStatbar(barBounds, ChakraColor, "chakrabar")
                .EndChildElements()
                .Compose();

            bar = Composers["chakrabar"].GetStatbar("chakrabar");
            bar.ShowValueOnHover = true;
        }

        void OnTick(float dt)
        {
            var e = capi.World?.Player?.Entity;
            if (e == null || bar == null) return;

            float max = ChakraSystem.GetMax(e);
            float cur = ChakraSystem.GetCurrent(e);
            if (max <= 0) return; // not synced yet

            if (max != lastMax)
            {
                bar.SetLineInterval(max <= 30 ? 1 : max <= 100 ? 5 : 10);
            }

            if (cur != lastCur || max != lastMax)
            {
                bar.SetValues(cur, 0, max);
                lastCur = cur;
                lastMax = max;
            }
        }

        // Stay open: the HUD should never be closed by Escape or similar.
        public override bool TryClose() => false;

        // Hide the bar while the server's Shinobi-class switch locks this player's ninja arts.
        public override void OnRenderGUI(float deltaTime)
        {
            if (ShinobiClass.IsLocked(capi.World?.Player?.Entity)) return;
            base.OnRenderGUI(deltaTime);
        }
        public override bool ShouldReceiveKeyboardEvents() => false;
    }
}
