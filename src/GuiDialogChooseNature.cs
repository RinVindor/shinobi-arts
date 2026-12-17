using System;
using Vintagestory.API.Client;

namespace ShinobiArts
{
    /// <summary>
    /// "Choose your nature" window, shown once after character creation.
    /// The player clicks an element to see it, then confirms. The choice is permanent.
    /// </summary>
    public class GuiDialogChooseNature : GuiDialog
    {
        readonly Action<string> onConfirm;
        string selected;

        public GuiDialogChooseNature(ICoreClientAPI capi, Action<string> onConfirm) : base(capi)
        {
            this.onConfirm = onConfirm;
        }

        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;
        public override bool DisableMouseGrab => true;

        /// <summary>True while this window holds the singleplayer game paused.</summary>
        bool pausedGame;

        public override void OnGuiOpened()
        {
            Compose();
            base.OnGuiOpened();

            // Keep the world paused like the class screen before it does (singleplayer only).
            if (capi.IsSinglePlayer && !capi.IsGamePaused)
            {
                capi.PauseGame(true);
                pausedGame = true;
            }
        }

        public override void OnGuiClosed()
        {
            base.OnGuiClosed();
            if (pausedGame)
            {
                capi.PauseGame(false);
                pausedGame = false;
            }
        }

        void Compose()
        {
            const double width = 460;

            ElementBounds dialogBounds = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            ElementBounds bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;

            var compo = capi.Gui.CreateCompo("shinobiarts-choosenature", dialogBounds)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBarWithBg("Choose your chakra nature", null) // no close button: a choice is required
                .BeginChildElements(bg);

            double y = 35;
            compo.AddStaticText("Every ninja's chakra leans toward one element. This choice is permanent; more natures can be attuned to later.",
                CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, width, 40));
            y += 50;

            foreach (var n in NatureSystem.Natures)
            {
                var nature = n;
                bool isSel = selected == n.Code;
                compo.AddStaticCustomDraw(ElementBounds.Fixed(0, y, 30, 30),
                    (ctx, surface, b) => JutsuIcons.DrawNature(capi, ctx, nature.Code, b.drawX, b.drawY, b.InnerWidth));
                compo.AddToggleButton(n.Name, CairoFont.ButtonText(), on => { selected = nature.Code; Compose(); },
                    ElementBounds.Fixed(36, y, 100, 30), "nat-" + n.Code);
                compo.AddStaticText(n.BoltName + ": " + n.Description,
                    CairoFont.WhiteDetailText().WithColor(isSel ? n.Color : new double[] { 0.85, 0.85, 0.85, 1 }),
                    ElementBounds.Fixed(146, y + 2, width - 146, 36));
                y += 44;
            }

            string beats = "Fire beats Wind, Wind beats Lightning, Lightning beats Earth, Earth beats Water, Water beats Fire.";
            compo.AddStaticText(beats, CairoFont.WhiteDetailText().WithColor(new double[] { 0.7, 0.7, 0.7, 1 }), ElementBounds.Fixed(0, y + 4, width, 36));
            y += 46;

            compo.AddButton(selected == null ? "Pick a nature above" : "Confirm " + NatureSystem.Get(selected).Name,
                OnConfirmClicked, ElementBounds.Fixed(width / 2 - 110, y, 220, 34), EnumButtonStyle.Normal, "confirm");

            compo.EndChildElements();
            SingleComposer = compo.Compose();

            foreach (var n in NatureSystem.Natures)
            {
                SingleComposer.GetToggleButton("nat-" + n.Code)?.SetValue(selected == n.Code);
            }
            SingleComposer.GetButton("confirm").Enabled = selected != null;
        }

        bool OnConfirmClicked()
        {
            if (selected == null) return true;
            TryClose(); // unpauses first, so the choice reaches a running server
            onConfirm(selected);
            return true;
        }

        // Escape shouldn't skip the choice; it reopens until a nature is picked.
        public override bool TryClose() => selected != null && base.TryClose();
    }
}
