using System;
using System.Linq;
using Vintagestory.API.Client;

namespace ShinobiArts
{
    /// <summary>
    /// "A new technique" window: shows the offered jutsu (1 to 4) with a Develop button each, and a
    /// Decline button that switches to the reward choice (max chakra, max health or an ability point).
    /// Opened only from the Overview tab's Decide button or /jutsu offer. "Decide later", Escape or the close
    /// button leave the offer pending in the Overview tab.
    /// </summary>
    public class GuiDialogJutsuOffer : GuiDialog
    {
        readonly JutsuOfferPacket offer;
        readonly Action<string> onAccept, onDecline;
        bool declining;

        static readonly double[] Grey = { 0.7, 0.7, 0.7, 1 };
        static readonly double[] Gold = { 1.0, 0.82, 0.35, 1 };

        public GuiDialogJutsuOffer(ICoreClientAPI capi, JutsuOfferPacket offer, Action<string> onAccept, Action<string> onDecline) : base(capi)
        {
            this.offer = offer;
            this.onAccept = onAccept;
            this.onDecline = onDecline;
        }

        public override string ToggleKeyCombinationCode => null;
        public override bool PrefersUngrabbedMouse => true;
        public override bool DisableMouseGrab => true;

        public override void OnGuiOpened()
        {
            Compose();
            base.OnGuiOpened();
        }

        string SkillName => SkillSystem.Skills.FirstOrDefault(s => s.Code == offer.Skill)?.Name ?? offer.Skill;

        void Compose()
        {
            const double width = 480;
            ElementBounds dialogBounds = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            ElementBounds bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;

            var compo = capi.Gui.CreateCompo("shinobiarts-jutsuoffer", dialogBounds)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBarWithBg(declining ? "Choose another reward" : "A new technique", () => TryClose())
                .BeginChildElements(bg);

            double y = 35;
            if (!declining)
            {
                string intro = offer.Codes.Length == 1
                    ? $"While training {SkillName} you glimpse a new technique. Develop it?"
                    : $"While training {SkillName} you glimpse new techniques. Pick one to develop.";
                compo.AddStaticText(intro, CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, width, 22));
                y += 30;

                for (int i = 0; i < offer.Codes.Length; i++)
                {
                    string code = offer.Codes[i];
                    var info = JutsuCatalog.Get(code);
                    var cat = JutsuCategories.Get(code);
                    string name = info?.DisplayName ?? AbilitySystem.Get(code)?.Name ?? code;
                    string sub = (info?.RankLabel ?? "") + (cat >= JutsuCategory.Secret ? "  ·  " + JutsuCategories.Label(cat) + ": only one player on the server can discover it" : "");
                    string desc = JutsuDescriptions.Get(code) ?? "";

                    compo.AddStaticText(name, CairoFont.WhiteSmallText().WithColor(cat >= JutsuCategory.Secret ? Gold : new double[] { 1, 1, 1, 1 }),
                        ElementBounds.Fixed(0, y, width - 110, 20));
                    compo.AddStaticText(sub, CairoFont.WhiteDetailText().WithFontSize(12).WithColor(Grey), ElementBounds.Fixed(0, y + 20, width - 110, 18));
                    compo.AddStaticText(desc, CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y + 40, width - 110, 36));
                    compo.AddSmallButton("Develop", () => { onAccept(code); TryClose(); return true; },
                        ElementBounds.Fixed(width - 100, y + 8, 90, 24).WithFixedPadding(6, 2), EnumButtonStyle.Normal, "dev-" + i);
                    y += 84;
                }

                compo.AddStaticText("Developing takes points: chakra spent on jutsu of that line, or regained while meditating. Not sure yet? Decide later: the offer stays in the Overview tab.",
                    CairoFont.WhiteDetailText().WithFontSize(12).WithColor(Grey), ElementBounds.Fixed(0, y, width, 36));
                y += 42;
                compo.AddSmallButton("Decide later", () => { TryClose(); return true; },
                    ElementBounds.Fixed(0, y, 110, 24).WithFixedPadding(6, 2), EnumButtonStyle.Normal, "later");
                compo.AddSmallButton("Decline for a reward", () => { declining = true; Compose(); return true; },
                    ElementBounds.Fixed(width - 180, y, 170, 24).WithFixedPadding(6, 2), EnumButtonStyle.Normal, "decline");
                y += 34;
            }
            else
            {
                compo.AddStaticText("Set the idea aside and train something else instead. The technique returns to the pool.",
                    CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, width, 40));
                y += 46;
                var rewards = offer.Rewards ?? Array.Empty<string>();
                if (rewards.Length == 0)
                {
                    compo.AddStaticText("You have already taken every reward you can from declining.",
                        CairoFont.WhiteDetailText().WithColor(Grey), ElementBounds.Fixed(0, y, width, 20));
                    y += 30;
                }
                for (int i = 0; i < rewards.Length; i++)
                {
                    string r = rewards[i];
                    string label = r switch
                    {
                        "chakra" => $"+{offer.DeclineChakra:0.#} max chakra",
                        "health" => $"+{offer.DeclineHealth:0.#} max health",
                        _ => $"+{offer.DeclinePoints} {SkillName} ability point" + (offer.DeclinePoints == 1 ? "" : "s"),
                    };
                    compo.AddButton(label, () => { onDecline(r); TryClose(); return true; },
                        ElementBounds.Fixed(width / 2 - 130, y, 260, 30), EnumButtonStyle.Normal, "rew-" + i);
                    y += 38;
                }
                y += 6;
                compo.AddSmallButton("Back", () => { declining = false; Compose(); return true; },
                    ElementBounds.Fixed(0, y, 90, 24).WithFixedPadding(6, 2), EnumButtonStyle.Normal, "back");
                y += 34;
            }

            compo.EndChildElements();
            SingleComposer = compo.Compose();
        }
    }
}
