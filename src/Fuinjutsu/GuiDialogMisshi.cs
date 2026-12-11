using System;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace ShinobiArts
{
    /// <summary>
    /// Misshi (Message Carrier, ND20 Redux v1.30 p.125): write the message (a counter shows the words left)
    /// and pick the one reader whose signature will trigger the seal.
    /// </summary>
    public class GuiDialogMisshi : GuiDialog
    {
        readonly FuinPromptPacket p;
        readonly Action<int, string[]> answer;
        int picked = -1;
        string answerText = "";
        bool answered;

        public override string ToggleKeyCombinationCode => null;

        public GuiDialogMisshi(ICoreClientAPI capi, FuinPromptPacket p, Action<int, string[]> answer) : base(capi)
        {
            this.p = p;
            this.answer = answer;
        }

        public override void OnGuiOpened() { base.OnGuiOpened(); Compose(); }

        public override void OnGuiClosed()
        {
            base.OnGuiClosed();
            if (!answered) { answered = true; answer(0, null); }
        }

        static int Words(string s) => (s ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Length;

        void Compose()
        {
            const double W = 420;
            var dlg = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            var c = capi.Gui.CreateCompo("shinobiarts-misshi", dlg)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(Lang.Get("shinobiarts:fuin-misshi-title"), () => TryClose())
                .BeginChildElements(bg)
                .AddStaticText(p.Text ?? "", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, 30, W, 40))
                .AddTextArea(ElementBounds.Fixed(0, 76, W, 110), OnText, CairoFont.TextInput().WithFontSize(16), "msg")
                .AddDynamicText("", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, 192, W, 20), "count")
                .AddStaticText(Lang.Get("shinobiarts:fuin-misshi-pick"), CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, 218, W, 20));
            double y = 242;
            var names = p.Items ?? Array.Empty<string>();
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                c.AddSmallButton((picked == i ? "[x] " : "[ ] ") + names[i], () => { picked = idx; Compose(); return true; }, ElementBounds.Fixed(0, y, W, 24));
                y += 27;
            }
            y += 6;
            c.AddSmallButton(Lang.Get("shinobiarts:fuin-misshi-send"), OnSend, ElementBounds.Fixed(0, y, 200, 28))
             .AddSmallButton(Lang.Get("shinobiarts:paintmask-cancel"), () => { TryClose(); return true; }, ElementBounds.Fixed(220, y, 200, 28));
            SingleComposer = c.EndChildElements().Compose();
            TextInputCompat.Set(SingleComposer.GetTextArea("msg"), answerText);
            UpdateCount();
        }

        void OnText(string t) { answerText = t ?? ""; UpdateCount(); }

        void UpdateCount()
        {
            int left = p.Max - Words(answerText);
            SingleComposer?.GetDynamicText("count")?.SetNewText(left >= 0
                ? Lang.Get("shinobiarts:fuin-misshi-wordsleft", left)
                : Lang.Get("shinobiarts:fuin-misshi-wordsover", -left));
        }

        bool OnSend()
        {
            int n = Words(answerText);
            if (picked < 0 || n == 0 || n > p.Max)
            {
                SingleComposer.GetDynamicText("count").SetNewText(Lang.Get(picked < 0 ? "shinobiarts:fuin-misshi-needreader" : n == 0 ? "shinobiarts:fuin-misshi-needtext" : "shinobiarts:fuin-misshi-wordsover", n - p.Max));
                return true;
            }
            answered = true;
            answer(picked + 1, new[] { answerText });
            TryClose();
            return true;
        }
    }
}
