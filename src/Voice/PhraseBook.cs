using System.Collections.Generic;
using System.Linq;

namespace ShinobiArts.Voice
{
    /// <summary>
    /// The phrases that mean each jutsu and each seal for the local player, built from the jutsu they can use now
    /// (Romaji and English names, short forms) plus the aliases learned in calibration.
    /// </summary>
    public sealed class PhraseBook
    {
        public const string KaiCode = "kai";

        public PhraseTable Jutsu { get; } = new();

        public PhraseTable Seals { get; } = new();

        public PhraseTable Kai { get; } = new();

        /// <summary>The jutsu the table was built from, by ability code.</summary>
        public Dictionary<string, CastableJutsu> Known { get; } = new();

        /// <summary>Sound-alike English words for the short Japanese seal names the recognizer may write instead.</summary>
        static readonly string[][] JapaneseSealExtras =
        {
            new[] { "neh", "nay" },
            new[] { "ushi", "ooshi" },
            new[] { "tora", "torah" },
            new[] { "oo", "ooh" },
            new[] { "tatsu", "tatsoo" },
            new[] { "me", "mee" },
            new[] { "uma", "ooma" },
            new[] { "hitsuji" },
            new[] { "saru" },
            new[] { "tori", "tory" },
            new[] { "inu", "inoo" },
            new[] { "ee", "e" },
        };

        /// <summary>Nature prefixes of Romaji names and the English word used with "Style" / "Release".</summary>
        static readonly Dictionary<string, string> Styles = new()
        {
            ["katon"] = "Fire",
            ["suiton"] = "Water",
            ["doton"] = "Earth",
            ["futon"] = "Wind",
            ["raiton"] = "Lightning",
            ["hyoton"] = "Ice",
            ["mokuton"] = "Wood",
            ["yoton"] = "Lava",
            ["futton"] = "Boil",
            ["shakuton"] = "Scorch",
            ["jiton"] = "Magnet",
            ["bakuton"] = "Explosion",
            ["ranton"] = "Storm",
            ["shoton"] = "Crystal",
        };

        public static string SealCode(int index) => "seal:" + index;

        public static int SealIndex(string code) => code != null && code.StartsWith("seal:") && int.TryParse(code[5..], out int i) ? i : -1;

        public static PhraseBook Build(IReadOnlyList<CastableJutsu> jutsu, VoiceConfig config)
        {
            var book = new PhraseBook();
            var phrasesByCode = new Dictionary<string, List<string>>();
            foreach (CastableJutsu j in jutsu)
            {
                book.Known[j.Code] = j;
                phrasesByCode[j.Code] = NamesFor(j).ToList();
            }

            // A short form (e.g. the part after "Katon:") only counts when no other jutsu has it.
            var owners = new Dictionary<string, HashSet<string>>();
            foreach (var kv in phrasesByCode)
            {
                foreach (string p in kv.Value)
                {
                    string key = Matcher.Key(Matcher.StripEnding(Matcher.Words(p)));
                    if (!owners.TryGetValue(key, out var set)) owners[key] = set = new HashSet<string>();
                    set.Add(kv.Key);
                }
            }
            foreach (var kv in phrasesByCode)
            {
                foreach (string p in kv.Value) book.Jutsu.Add(kv.Key, p);
            }
            foreach (var kv in owners.Where(o => o.Value.Count > 1)) book.Jutsu.RemoveKey(kv.Key);

            for (int i = 0; i < HandSeals.Names.Length; i++)
            {
                string code = SealCode(i);
                if (config.SealLanguage != SealLanguage.Japanese) book.Seals.Add(code, HandSeals.Names[i]);
                if (config.SealLanguage != SealLanguage.English)
                {
                    book.Seals.Add(code, HandSeals.Romaji[i]);
                    if (i < JapaneseSealExtras.Length)
                    {
                        foreach (string extra in JapaneseSealExtras[i]) book.Seals.Add(code, extra);
                    }
                }
            }

            book.Kai.Add(KaiCode, "kai");
            book.Kai.Add(KaiCode, "release");

            foreach (var kv in config.Aliases)
            {
                PhraseTable table = kv.Key == KaiCode ? book.Kai : SealIndex(kv.Key) >= 0 ? book.Seals : book.Known.ContainsKey(kv.Key) ? book.Jutsu : null;
                if (table == null) continue;
                foreach (string alias in kv.Value) table.Add(kv.Key, alias);
            }
            return book;
        }

        /// <summary>Full names and short forms: "Katon: Gōkakyū no Jutsu" also gives "Katon Gokakyu" and "Gokakyu".</summary>
        public static IEnumerable<string> NamesFor(CastableJutsu j)
        {
            var names = new List<string>();
            void AddName(string name)
            {
                if (string.IsNullOrWhiteSpace(name)) return;
                string plain = Matcher.Plain(name).Trim();
                if (plain.Length > 0 && !names.Contains(plain)) names.Add(plain);
            }

            foreach (string full in new[] { j.Romaji, j.English })
            {
                if (string.IsNullOrWhiteSpace(full)) continue;
                AddName(full);
                int colon = full.IndexOf(':');
                if (colon > 0) AddName(full[(colon + 1)..]);
                int paren = full.IndexOf('(');
                if (paren > 0) AddName(full[..paren]);
            }
            if (!string.IsNullOrWhiteSpace(j.English))
            {
                // "Clone Technique" may also be said as "Clone Jutsu".
                AddName(j.English.Replace("Technique", "Jutsu"));
                // "Katon: Gōkakyū no Jutsu" / "Grand Fireball Technique" may be said as "Fire Style Grand Fireball".
                int colon = j.Romaji?.IndexOf(':') ?? -1;
                if (colon > 0 && Styles.TryGetValue(Matcher.Plain(j.Romaji[..colon]).Trim(), out string style))
                {
                    string core = j.English.Contains(':') ? j.English[(j.English.IndexOf(':') + 1)..] : j.English;
                    AddName(style + " Style " + core);
                    AddName(style + " Release " + core);
                }
            }
            return names;
        }
    }
}
