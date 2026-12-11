using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace ShinobiArts
{
    /// <summary>
    /// Small choice window for Fūinjutsu: Suihadō intensity, a friend's consent, which stacks to seal
    /// into a Gesōin page, and which stack to take out.
    /// </summary>
    public class GuiDialogFuinPrompt : GuiDialog
    {
        readonly FuinPromptPacket p;
        readonly Action<int, string[]> answer;
        readonly HashSet<int> picked = new();
        bool answered;

        public override string ToggleKeyCombinationCode => null;

        public GuiDialogFuinPrompt(ICoreClientAPI capi, FuinPromptPacket p, Action<int, string[]> answer) : base(capi)
        {
            this.p = p;
            this.answer = answer;
        }

        public override void OnGuiOpened() { base.OnGuiOpened(); Compose(); }

        void Answer(int choice, string[] refs = null)
        {
            if (answered) return;
            answered = true;
            answer(choice, refs);
            TryClose();
        }

        public override void OnGuiClosed()
        {
            base.OnGuiClosed();
            if (!answered) { answered = true; answer(0, null); }
        }

        void Compose()
        {
            const double W = 420;
            var dlg = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            var c = capi.Gui.CreateCompo("shinobiarts-fuinprompt", dlg)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(Lang.Get(p.Kind == "message" ? "shinobiarts:fuin-misshi-title" : "shinobiarts:fuin-prompt-title"), () => TryClose())
                .BeginChildElements(bg)
                .AddStaticText(p.Text ?? "", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, 30, W, p.Kind == "message" ? 220 : 60));
            double y = p.Kind == "message" ? 256 : 96;
            switch (p.Kind)
            {
                case "intensity":
                    for (int i = 1; i <= Math.Max(1, p.Max); i++)
                    {
                        int n = i;
                        c.AddSmallButton(Lang.Get("shinobiarts:fuin-intensity-btn", n,
                                Math.Round(BodySeals.SuihadouXp(n) * 100), Math.Round(BodySeals.SuihadouSpeed(n) * 100), Math.Round(BodySeals.SuihadouChakra(n) * 100)),
                            () => { Answer(n); return true; }, ElementBounds.Fixed(0, y, W, 26));
                        y += 30;
                    }
                    break;
                case "consent":
                    c.AddSmallButton(Lang.Get("shinobiarts:fuin-accept"), () => { Answer(1); return true; }, ElementBounds.Fixed(0, y, 200, 28))
                     .AddSmallButton(Lang.Get("shinobiarts:fuin-decline"), () => { Answer(0); return true; }, ElementBounds.Fixed(220, y, 200, 28));
                    y += 34;
                    break;
                case "store":
                    var items = p.Items ?? Array.Empty<string>();
                    for (int i = 0; i < items.Length; i++)
                    {
                        int idx = i;
                        string[] parts = items[i].Split(new[] { '|' }, 3);
                        string label = (picked.Contains(i) ? "[x] " : "[ ] ") + (parts.Length == 3 ? parts[2] : items[i]);
                        c.AddSmallButton(label, () =>
                        {
                            if (!picked.Remove(idx) && picked.Count < p.Max) picked.Add(idx);
                            Compose();
                            return true;
                        }, ElementBounds.Fixed(0, y, W, 24));
                        y += 27;
                    }
                    y += 6;
                    c.AddSmallButton(Lang.Get("shinobiarts:fuin-store-confirm", picked.Count, p.Max), () =>
                    {
                        var refs = picked.Select(i => { var parts = items[i].Split('|'); return parts[0] + "|" + parts[1]; }).ToArray();
                        Answer(refs.Length > 0 ? 1 : 0, refs);
                        return true;
                    }, ElementBounds.Fixed(0, y, W, 28));
                    y += 34;
                    break;
                case "release":
                    c.AddSmallButton(Lang.Get("shinobiarts:fuin-release-all"), () => { Answer(1); return true; }, ElementBounds.Fixed(0, y, W, 26));
                    y += 30;
                    var rel = p.Items ?? Array.Empty<string>();
                    for (int i = 0; i < rel.Length; i++)
                    {
                        int n = i + 2;
                        c.AddSmallButton(rel[i], () => { Answer(n); return true; }, ElementBounds.Fixed(0, y, W, 24));
                        y += 27;
                    }
                    break;
            }
            c.AddSmallButton(Lang.Get(p.Kind == "message" ? "shinobiarts:fuin-close" : "shinobiarts:paintmask-cancel"), () => { TryClose(); return true; }, ElementBounds.Fixed(0, y + 4, 140, 26));
            SingleComposer = c.EndChildElements().Compose();
        }
    }
}
