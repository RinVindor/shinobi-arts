using Vintagestory.API.Client;

namespace ShinobiArts.Voice
{
    /// <summary>One line of voice feedback beside the jutsu bar ("Listening...", what was heard). No popups.</summary>
    public sealed class VoiceHud : HudElement
    {
        const double Width = 460;
        const double Height = 28;
        const double OffsetX = 96;

        long hideAtMs;
        string current = "";

        public VoiceHud(ICoreClientAPI capi) : base(capi)
        {
            Compose();
        }

        public override string ToggleKeyCombinationCode => null;

        public override bool Focusable => false;

        void Compose()
        {
            ElementBounds bounds = new ElementBounds
            {
                Alignment = EnumDialogArea.LeftMiddle,
                BothSizing = ElementSizing.Fixed,
                fixedWidth = Width,
                fixedHeight = Height,
            }.WithFixedAlignmentOffset(OffsetX, 0);
            CairoFont font = CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Left);
            font.StrokeWidth = 2;
            font.StrokeColor = new double[] { 0, 0, 0, 0.8 };
            SingleComposer = capi.Gui.CreateCompo("shinobiarts-voice-hud", bounds)
                .AddDynamicText("", font, ElementBounds.Fixed(0, 4, Width, Height), "line")
                .Compose();
        }

        /// <summary>Shows a line for a few seconds (0 = until replaced).</summary>
        public void Say(string line, float seconds = 3f)
        {
            current = line ?? "";
            hideAtMs = seconds <= 0 ? long.MaxValue : capi.World.ElapsedMilliseconds + (long)(seconds * 1000);
            SingleComposer.GetDynamicText("line").SetNewText(current);
            if (!IsOpened()) TryOpen();
        }

        public override void OnRenderGUI(float deltaTime)
        {
            if (current.Length > 0 && capi.World.ElapsedMilliseconds >= hideAtMs)
            {
                current = "";
                SingleComposer.GetDynamicText("line").SetNewText("");
                TryClose();
                return;
            }
            base.OnRenderGUI(deltaTime);
        }

        public override bool ShouldReceiveMouseEvents() => false;

        public override bool ShouldReceiveKeyboardEvents() => false;
    }
}
