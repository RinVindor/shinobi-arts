using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace ShinobiArts.Voice
{
    /// <summary>
    /// First-use calibration, required before voice casting works (and again after changing microphone):
    /// pick the microphone and check its level, measure the room's background noise, pick the seal language,
    /// then say each seal twice and a few of the player's jutsu. Words the recognizer writes down oddly are
    /// saved as extra ways to say them. Only that text is kept; the audio is dropped after each take.
    /// </summary>
    public class GuiDialogCalibration : GuiDialog
    {
        enum Stage
        {
            Setup,
            Quiet,
            Words,
            Done,
        }

        sealed class Prompt
        {
            public string Code;
            public string Say;
            public string Hint;
            public bool IsSeal;
            public readonly List<string> Heard = new();
            public readonly List<Verdict> Verdicts = new();
        }

        enum Verdict
        {
            Good,
            Okay,
            Problem,
        }

        const int TakesPerSeal = 2;
        const int JutsuToTry = 3;
        const float QuietSeconds = 2f;
        const float GoodMargin = 0.15f;
        const float NoisyLevel = 0.03f;
        const double Width = 560;

        readonly VoiceSystem voice;
        Stage stage;
        List<Prompt> prompts = new();
        int index;
        int take;
        float quietLeft;
        float noiseSum;
        int noiseCount;
        float speechPeak;
        string lastLine = "";

        public GuiDialogCalibration(ICoreClientAPI capi, VoiceSystem voice) : base(capi)
        {
            this.voice = voice;
        }

        public override string ToggleKeyCombinationCode => null;

        public override bool PrefersUngrabbedMouse => true;

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            stage = Stage.Setup;
            voice.EnsureMic();
            Compose();
        }

        public override void OnGuiClosed()
        {
            voice.UtteranceSink = null;
            base.OnGuiClosed();
        }

        static string L(string key, params object[] args) => Lang.Get("shinobiarts:voice-calib-" + key, args);

        void Compose()
        {
            SingleComposer?.Dispose();
            ElementBounds dialogBounds = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            ElementBounds bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;
            CairoFont body = CairoFont.WhiteSmallText();
            CairoFont big = CairoFont.WhiteMediumText();

            GuiComposer c = capi.Gui.CreateCompo("shinobiarts-voice-calibrate", dialogBounds)
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar(L("title"), () => TryClose())
                .BeginChildElements(bg);

            double y = 30;
            switch (stage)
            {
                case Stage.Setup:
                    {
                        c.AddStaticText(L("intro"), body, ElementBounds.Fixed(0, y, Width, 110));
                        y += 115;
                        List<string> mics = Microphone.ListDevices();
                        string[] values = new[] { "" }.Concat(mics).ToArray();
                        string[] names = new[] { L("mic-default") }.Concat(mics).ToArray();
                        int sel = Math.Max(0, Array.IndexOf(values, voice.Config.Device ?? ""));
                        c.AddStaticText(L("mic"), body, ElementBounds.Fixed(0, y + 4, 150, 25));
                        c.AddDropDown(values, names, sel, OnMicChanged, ElementBounds.Fixed(150, y, Width - 150, 28), "mic");
                        y += 38;
                        c.AddDynamicText("", body, ElementBounds.Fixed(0, y, Width, 25), "level");
                        y += 32;
                        string[] langValues = { nameof(SealLanguage.English), nameof(SealLanguage.Japanese), nameof(SealLanguage.Both) };
                        string[] langNames = { L("lang-en"), L("lang-ja"), L("lang-both") };
                        int langSel = Array.IndexOf(langValues, voice.Config.SealLanguage.ToString());
                        c.AddStaticText(L("lang"), body, ElementBounds.Fixed(0, y + 4, 150, 25));
                        c.AddDropDown(langValues, langNames, Math.Max(0, langSel), OnLangChanged, ElementBounds.Fixed(150, y, Width - 150, 28), "lang");
                        y += 45;
                        c.AddSmallButton(L("cancel"), () => TryClose(), ElementBounds.Fixed(0, y, 120, 30));
                        c.AddSmallButton(L("start"), OnStart, ElementBounds.Fixed(Width - 160, y, 160, 30));
                        break;
                    }
                case Stage.Quiet:
                    c.AddStaticText(L("quiet"), big, ElementBounds.Fixed(0, y, Width, 60));
                    y += 65;
                    c.AddDynamicText("", body, ElementBounds.Fixed(0, y, Width, 25), "level");
                    y += 40;
                    c.AddSmallButton(L("cancel"), () => TryClose(), ElementBounds.Fixed(0, y, 120, 30));
                    break;
                case Stage.Words:
                    {
                        Prompt p = prompts[index];
                        c.AddStaticText(L("progress", index + 1, prompts.Count, take + 1, TakesFor(p)), body, ElementBounds.Fixed(0, y, Width, 25));
                        y += 30;
                        c.AddStaticText(L("say", p.Say), big, ElementBounds.Fixed(0, y, Width, 35));
                        y += 38;
                        c.AddStaticText(p.Hint, body, ElementBounds.Fixed(0, y, Width, 45));
                        y += 50;
                        c.AddStaticText(L("hold", TalkKeyName()), body, ElementBounds.Fixed(0, y, Width, 25));
                        y += 30;
                        c.AddDynamicText("", body, ElementBounds.Fixed(0, y, Width, 25), "level");
                        y += 28;
                        c.AddDynamicText(lastLine, body, ElementBounds.Fixed(0, y, Width, 50), "heard");
                        y += 55;
                        c.AddSmallButton(L("stop"), () => TryClose(), ElementBounds.Fixed(0, y, 120, 30));
                        c.AddSmallButton(L("skip"), OnSkip, ElementBounds.Fixed(Width - 120, y, 120, 30));
                        break;
                    }
                case Stage.Done:
                    c.AddStaticText(Summary(), body, ElementBounds.Fixed(0, y, Width, 260));
                    y += 265;
                    c.AddSmallButton(L("again"), OnRestart, ElementBounds.Fixed(0, y, 160, 30));
                    c.AddSmallButton(L("finish"), () => TryClose(), ElementBounds.Fixed(Width - 160, y, 160, 30));
                    break;
            }

            SingleComposer = c.EndChildElements().Compose();
        }

        string TalkKeyName() => capi.Input.GetHotKeyByCode(VoiceSystem.TalkHotkey)?.CurrentMapping?.ToString() ?? "V";

        int TakesFor(Prompt p) => p.IsSeal ? TakesPerSeal : 1;

        void OnMicChanged(string code, bool selected)
        {
            voice.SetDevice(string.IsNullOrEmpty(code) ? null : code);
            if (!voice.EnsureMic()) SetLevelText(L("mic-failed"));
        }

        void OnLangChanged(string code, bool selected)
        {
            if (Enum.TryParse(code, out SealLanguage lang)) voice.Config.SealLanguage = lang;
        }

        bool OnStart()
        {
            if (!voice.CanListen(out string why))
            {
                SetLevelText(why);
                return true;
            }
            prompts = BuildPrompts();
            index = 0;
            take = 0;
            noiseSum = 0;
            noiseCount = 0;
            speechPeak = 0;
            quietLeft = QuietSeconds;
            lastLine = "";
            stage = Stage.Quiet;
            Compose();
            return true;
        }

        bool OnRestart()
        {
            stage = Stage.Setup;
            Compose();
            return true;
        }

        bool OnSkip()
        {
            Advance();
            return true;
        }

        List<Prompt> BuildPrompts()
        {
            var list = new List<Prompt>();
            SealLanguage lang = voice.Config.SealLanguage;
            for (int i = 0; i < HandSeals.Names.Length; i++)
            {
                if (lang != SealLanguage.Japanese)
                {
                    list.Add(new Prompt { Code = PhraseBook.SealCode(i), Say = HandSeals.Names[i], Hint = L("hint-seal-en", HandSeals.Romaji[i]), IsSeal = true });
                }
                if (lang != SealLanguage.English)
                {
                    list.Add(new Prompt { Code = PhraseBook.SealCode(i), Say = HandSeals.Romaji[i], Hint = L("hint-seal-ja", Pronunciation.Seals[i], HandSeals.Names[i]), IsSeal = true });
                }
            }
            IEnumerable<CastableJutsu> known = CastingApi.KnownJutsu(capi)
                .Where(j => j.NeedsSeals && !string.IsNullOrEmpty(j.Romaji))
                .OrderBy(j => j.Romaji.Length)
                .Take(JutsuToTry);
            foreach (CastableJutsu j in known)
            {
                list.Add(new Prompt { Code = j.Code, Say = j.Romaji, Hint = L("hint-jutsu", Pronunciation.Respell(j.Romaji), j.English), IsSeal = false });
            }
            return list;
        }

        public override void OnRenderGUI(float deltaTime)
        {
            Microphone mic = voice.Mic;
            if (mic != null && stage != Stage.Done)
            {
                float level = mic.Level;
                if (stage == Stage.Quiet)
                {
                    noiseSum += level;
                    noiseCount++;
                    quietLeft -= deltaTime;
                    if (quietLeft <= 0) BeginWords();
                }
                else if (voice.Talking)
                {
                    speechPeak = Math.Max(speechPeak, level);
                }
                SetLevelText(LevelBar(level));
            }
            base.OnRenderGUI(deltaTime);
        }

        void SetLevelText(string line) => SingleComposer?.GetDynamicText("level")?.SetNewText(line);

        static string LevelBar(float rms)
        {
            const int Bars = 30;
            float db = 20f * (float)Math.Log10(Math.Max(rms, 1e-5f));
            int n = GameMath.Clamp((int)((db + 60f) / 60f * Bars), 0, Bars);
            return L("level", new string('|', n) + new string('.', Bars - n));
        }

        void BeginWords()
        {
            voice.Config.NoiseLevel = noiseCount > 0 ? noiseSum / noiseCount : 0;
            lastLine = voice.Config.NoiseLevel > NoisyLevel ? L("noisy") : "";
            stage = Stage.Words;
            voice.UtteranceSink = OnHeard;
            Compose();
        }

        public override void OnKeyDown(KeyEvent args)
        {
            if (stage == Stage.Words && IsTalkKey(args.KeyCode))
            {
                if (!voice.Talking && !voice.Busy)
                {
                    voice.BeginTalk();
                    SingleComposer.GetDynamicText("heard")?.SetNewText(L("listening"));
                }
                args.Handled = true;
                return;
            }
            base.OnKeyDown(args);
        }

        public override void OnKeyUp(KeyEvent args)
        {
            if (IsTalkKey(args.KeyCode))
            {
                voice.EndTalk();
                args.Handled = true;
                return;
            }
            base.OnKeyUp(args);
        }

        bool IsTalkKey(int keyCode) => keyCode == (capi.Input.GetHotKeyByCode(VoiceSystem.TalkHotkey)?.CurrentMapping?.KeyCode ?? (int)GlKeys.V);

        void OnHeard(string heard)
        {
            if (stage != Stage.Words || index >= prompts.Count) return;
            Prompt p = prompts[index];
            PhraseBook book = PhraseBook.Build(CastingApi.KnownJutsu(capi), WithoutAliasesFor(p.Code));
            PhraseTable table = p.IsSeal ? book.Seals : book.Jutsu;
            MatchResult r = table.Pick(heard, voice.Config.JutsuMinScore, voice.Config.JutsuMargin);
            Verdict v = r.Code != p.Code ? Verdict.Problem : r.Score - r.Second >= GoodMargin ? Verdict.Good : Verdict.Okay;
            if (!string.IsNullOrWhiteSpace(heard)) p.Heard.Add(heard.ToLowerInvariant());
            p.Verdicts.Add(v);
            string shown = string.IsNullOrWhiteSpace(heard) ? L("heard-nothing") : heard.ToLowerInvariant();
            lastLine = L("heard", shown, L("verdict-" + v.ToString().ToLowerInvariant()));
            take++;
            if (take >= TakesFor(p)) Advance();
            else Compose();
        }

        /// <summary>The settings with earlier calibration aliases for this word left out, to judge the word as heard now.</summary>
        VoiceConfig WithoutAliasesFor(string code)
        {
            var copy = new VoiceConfig { SealLanguage = voice.Config.SealLanguage, Aliases = new Dictionary<string, List<string>>(voice.Config.Aliases) };
            copy.Aliases.Remove(code);
            return copy;
        }

        void Advance()
        {
            take = 0;
            index++;
            if (index < prompts.Count)
            {
                Compose();
                return;
            }
            Finish();
        }

        void Finish()
        {
            voice.UtteranceSink = null;
            VoiceConfig cfg = voice.Config;
            foreach (var group in prompts.Where(p => p.Verdicts.Count > 0).GroupBy(p => p.Code))
            {
                cfg.Aliases.Remove(group.Key);
                if (group.All(p => p.Verdicts.All(v => v == Verdict.Good))) continue;
                // Keep what the recognizer wrote for this word as another way to say it, unless that text
                // already clearly means a different word.
                var keep = new List<string>();
                bool seal = group.First().IsSeal;
                PhraseBook book = PhraseBook.Build(CastingApi.KnownJutsu(capi), WithoutAliasesFor(group.Key));
                PhraseTable table = seal ? book.Seals : book.Jutsu;
                foreach (Prompt p in group.Where(p => p.Verdicts.Any(v => v != Verdict.Good)))
                {
                    foreach (string heard in p.Heard.Distinct())
                    {
                        MatchResult r = table.Pick(heard, cfg.JutsuMinScore, GoodMargin);
                        if (r.Matched && r.Code != group.Key) continue;
                        if (Matcher.Key(heard) == Matcher.Key(p.Say) || keep.Contains(heard)) continue;
                        keep.Add(heard);
                    }
                }
                if (keep.Count > 0) cfg.Aliases[group.Key] = keep;
            }
            cfg.SpeechLevel = speechPeak;
            cfg.Calibrated = true;
            cfg.Enabled = true;
            cfg.Device = string.IsNullOrEmpty(cfg.Device) ? null : cfg.Device;
            voice.SaveConfig();
            stage = Stage.Done;
            Compose();
        }

        string Summary()
        {
            var lines = new List<string> { L("done") };
            var tested = prompts.Where(p => p.Verdicts.Count > 0).ToList();
            int good = tested.Count(p => p.Verdicts.All(v => v == Verdict.Good));
            int okay = tested.Count(p => p.Verdicts.Any(v => v != Verdict.Good) && p.Verdicts.Any(v => v != Verdict.Problem));
            var problems = tested.Where(p => p.Verdicts.All(v => v == Verdict.Problem)).ToList();
            lines.Add(L("done-counts", good, okay, problems.Count));
            foreach (Prompt p in tested.GroupBy(p => p.Code).Select(g => g.First()).Where(p => voice.Config.Aliases.ContainsKey(p.Code) && p.Verdicts.Any(v => v != Verdict.Good)).Take(8))
            {
                lines.Add(L("done-alias", p.Say, string.Join(", ", voice.Config.Aliases[p.Code])));
            }
            if (problems.Count > 0) lines.Add(L("done-problems", string.Join(", ", problems.Select(p => p.Say))));
            if (voice.Config.NoiseLevel > NoisyLevel) lines.Add(L("noisy"));
            lines.Add(L("done-how", TalkKeyName()));
            return string.Join("\n", lines);
        }
    }
}
