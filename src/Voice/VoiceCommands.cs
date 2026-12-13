using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace ShinobiArts.Voice
{
    /// <summary>The .voice client command: on, off, calibrate, status, test, lang, mics, guide, alias.</summary>
    public static class VoiceCommands
    {
        static string L(string key, params object[] args) => Lang.Get("shinobiarts:voice-cmd-" + key, args);

        public static void Register(ICoreClientAPI capi, VoiceSystem voice)
        {
            IChatCommand cmd = capi.ChatCommands.Create("voice")
                .WithDescription(L("desc"))
                .HandleWith(_ => Status(capi, voice));

            cmd.BeginSubCommand("on").WithDescription(L("on-desc")).HandleWith(_ => SetEnabled(voice, true)).EndSubCommand();
            cmd.BeginSubCommand("off").WithDescription(L("off-desc")).HandleWith(_ => SetEnabled(voice, false)).EndSubCommand();
            cmd.BeginSubCommand("status").WithDescription(L("status-desc")).HandleWith(_ => Status(capi, voice)).EndSubCommand();
            cmd.BeginSubCommand("calibrate").WithDescription(L("calibrate-desc")).HandleWith(_ =>
            {
                voice.OpenCalibration();
                return TextCommandResult.Success();
            }).EndSubCommand();
            cmd.BeginSubCommand("test").WithDescription(L("test-desc")).HandleWith(_ =>
            {
                voice.StartTest();
                return TextCommandResult.Success();
            }).EndSubCommand();
            cmd.BeginSubCommand("lang").WithDescription(L("lang-desc"))
                .WithArgs(capi.ChatCommands.Parsers.WordRange("language", "en", "ja", "both"))
                .HandleWith(args =>
                {
                    string word = (string)args[0];
                    voice.Config.SealLanguage = word == "en" ? SealLanguage.English : word == "ja" ? SealLanguage.Japanese : SealLanguage.Both;
                    voice.SaveConfig();
                    return TextCommandResult.Success(L("lang-set", word));
                }).EndSubCommand();
            cmd.BeginSubCommand("mics").WithDescription(L("mics-desc")).HandleWith(_ => Mics(voice)).EndSubCommand();
            cmd.BeginSubCommand("guide").WithDescription(L("guide-desc")).HandleWith(_ => Guide(capi)).EndSubCommand();
            cmd.BeginSubCommand("alias").WithDescription(L("alias-desc"))
                .WithArgs(capi.ChatCommands.Parsers.Word("jutsu or seal"), capi.ChatCommands.Parsers.All("how you say it"))
                .HandleWith(args => AddAlias(capi, voice, (string)args[0], (string)args[1])).EndSubCommand();
            cmd.BeginSubCommand("unalias").WithDescription(L("unalias-desc"))
                .WithArgs(capi.ChatCommands.Parsers.Word("jutsu or seal"))
                .HandleWith(args => RemoveAlias(capi, voice, (string)args[0])).EndSubCommand();
        }

        static TextCommandResult SetEnabled(VoiceSystem voice, bool on)
        {
            voice.Config.Enabled = on;
            voice.SaveConfig();
            if (on) voice.StartLoading();
            if (!on) voice.CloseMic();
            return TextCommandResult.Success(L(on ? "on-done" : "off-done"));
        }

        static TextCommandResult Status(ICoreClientAPI capi, VoiceSystem voice)
        {
            VoiceConfig c = voice.Config;
            string state = !SpeechRuntime.Supported ? L("state-unsupported")
                : voice.LoadError != null ? L("state-failed", voice.LoadError)
                : !c.Calibrated ? L("state-uncalibrated")
                : !voice.Ready ? L("state-loading")
                : c.Enabled ? L("state-on") : L("state-off");
            string mic = string.IsNullOrEmpty(c.Device) ? L("mic-default", Microphone.DefaultDevice() ?? "?") : c.Device;
            int aliases = c.Aliases.Sum(kv => kv.Value.Count);
            return TextCommandResult.Success(L("status", state, mic, c.SealLanguage, aliases));
        }

        static TextCommandResult Mics(VoiceSystem voice)
        {
            List<string> list = Microphone.ListDevices();
            if (list.Count == 0) return TextCommandResult.Success(L("mics-none"));
            var sb = new StringBuilder(L("mics-head"));
            foreach (string m in list) sb.Append('\n').Append(m == voice.Config.Device ? "> " : "- ").Append(m);
            return TextCommandResult.Success(sb.ToString());
        }

        static TextCommandResult Guide(ICoreClientAPI capi)
        {
            var sb = new StringBuilder(L("guide-head"));
            sb.Append('\n').Append(L("guide-seals"));
            for (int i = 0; i < HandSeals.Names.Length; i++)
            {
                sb.Append('\n').Append(HandSeals.Romaji[i]).Append(" = ").Append(Pronunciation.Seals[i]).Append(" (").Append(HandSeals.Names[i]).Append(')');
            }
            IReadOnlyList<CastableJutsu> known = CastingApi.KnownJutsu(capi);
            if (known.Count > 0) sb.Append('\n').Append(L("guide-jutsu"));
            foreach (CastableJutsu j in known.OrderBy(j => j.Romaji ?? j.English))
            {
                sb.Append('\n').Append(string.IsNullOrEmpty(j.Romaji) ? j.English : Pronunciation.Summary(j.Romaji, j.English));
            }
            return TextCommandResult.Success(sb.ToString());
        }

        /// <summary>Finds an alias target: a seal (English or Japanese name), "kai", or one of the player's jutsu by code or name.</summary>
        static string Target(ICoreClientAPI capi, string word)
        {
            string w = word.ToLowerInvariant();
            if (w == PhraseBook.KaiCode) return PhraseBook.KaiCode;
            for (int i = 0; i < HandSeals.Names.Length; i++)
            {
                if (HandSeals.Names[i].Equals(w, StringComparison.OrdinalIgnoreCase) || HandSeals.Romaji[i].Equals(w, StringComparison.OrdinalIgnoreCase)) return PhraseBook.SealCode(i);
            }
            CastableJutsu hit = CastingApi.KnownJutsu(capi).FirstOrDefault(j =>
                j.Code.Equals(w, StringComparison.OrdinalIgnoreCase) || PhraseBook.NamesFor(j).Any(n => n.Split(' ').Contains(w)));
            return hit?.Code;
        }

        static TextCommandResult AddAlias(ICoreClientAPI capi, VoiceSystem voice, string word, string phrase)
        {
            string code = Target(capi, word);
            if (code == null) return TextCommandResult.Error(L("alias-unknown", word));
            if (!voice.Config.Aliases.TryGetValue(code, out var list)) voice.Config.Aliases[code] = list = new List<string>();
            string plain = Matcher.Plain(phrase).Trim();
            if (plain.Length == 0) return TextCommandResult.Error(L("alias-empty"));
            if (!list.Contains(plain)) list.Add(plain);
            voice.SaveConfig();
            return TextCommandResult.Success(L("alias-added", plain, word));
        }

        static TextCommandResult RemoveAlias(ICoreClientAPI capi, VoiceSystem voice, string word)
        {
            string code = Target(capi, word);
            if (code == null || !voice.Config.Aliases.Remove(code)) return TextCommandResult.Error(L("alias-none", word));
            voice.SaveConfig();
            return TextCommandResult.Success(L("alias-removed", word));
        }
    }
}
