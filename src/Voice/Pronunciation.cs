using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ShinobiArts.Voice
{
    /// <summary>
    /// Turns romanized Japanese into an English-style "say it like this" spelling, e.g. Henge -> hen-geh,
    /// Bunshin -> boon-sheen, Raiton -> rye-tohn. Japanese gives every syllable about the same weight,
    /// every vowel is short and clear, and g is always hard (as in "get").
    /// </summary>
    public static class Pronunciation
    {
        // Consonant starts, longest first so "tsu" wins over "t".
        static readonly string[] Onsets =
        {
            "ky", "gy", "sh", "ch", "ny", "hy", "my", "ry", "by", "py", "ts", "j",
            "k", "g", "s", "z", "t", "d", "n", "h", "b", "p", "m", "y", "r", "w", "f",
        };

        static readonly Dictionary<char, string> OpenVowel = new()
        {
            ['a'] = "ah",
            ['i'] = "ee",
            ['u'] = "oo",
            ['e'] = "eh",
            ['o'] = "oh",
        };

        static readonly Dictionary<char, string> ClosedVowel = new()
        {
            ['a'] = "ah",
            ['i'] = "ee",
            ['u'] = "oo",
            ['e'] = "e",
            ['o'] = "oh",
        };

        static readonly Dictionary<string, string> WholeWords = new()
        {
            ["no"] = "noh",
            ["jutsu"] = "joot-soo",
            ["kai"] = "kye",
            ["i"] = "ee",
            ["u"] = "oo",
        };

        /// <summary>Respelling of a whole name, word by word ("Henge no Jutsu" -> "hen-geh noh joot-soo").</summary>
        public static string Respell(string romaji)
        {
            if (string.IsNullOrWhiteSpace(romaji)) return "";
            return string.Join(" ", romaji.Replace(':', ' ').Split(' ', System.StringSplitOptions.RemoveEmptyEntries).Select(RespellWord));
        }

        public static string RespellWord(string word)
        {
            string w = word.ToLowerInvariant().Replace("ō", "oh").Replace("ū", "uu").Replace("ā", "aa").Replace("ī", "ii").Replace("ē", "ee");
            w = new string(w.Where(c => char.IsLetter(c) || c == '-').ToArray()).Replace("-", "");
            if (w.Length == 0) return word;
            if (WholeWords.TryGetValue(w, out string fixedSpelling)) return fixedSpelling;
            w = w.Replace("ou", "oh").Replace("oo", "oh").Replace("uu", "u").Replace("aa", "a").Replace("ii", "i").Replace("ee", "e");

            var syllables = new List<string>();
            int i = 0;
            while (i < w.Length)
            {
                string onset = Onsets.FirstOrDefault(o => string.CompareOrdinal(w, i, o, 0, o.Length) == 0 && i + o.Length < w.Length && IsVowel(w[i + o.Length])) ?? "";
                int v = i + onset.Length;
                if (v >= w.Length || !IsVowel(w[v]))
                {
                    // A consonant with no vowel after it closes the last syllable (the n of "Bunshin", the first k of "kakki").
                    if (syllables.Count > 0) syllables[^1] += w[i] == 'n' ? "n" : w[i].ToString();
                    else syllables.Add(w[i].ToString());
                    i++;
                    continue;
                }

                char vowel = w[v];
                int end = v + 1;
                bool longO = end < w.Length && w[end] == 'h' && vowel == 'o' && (end + 1 >= w.Length || !IsVowel(w[end + 1]));
                if (longO) end++;
                string start = SpellOnset(onset);

                string sound;
                if (vowel == 'a' && end < w.Length && w[end] == 'i')
                {
                    sound = start.Length == 0 ? "eye" : start + "ye";
                    end++;
                }
                else if (vowel == 'e' && end < w.Length && w[end] == 'i')
                {
                    sound = start + "ay";
                    end++;
                }
                else
                {
                    // Closed when a consonant follows that does not start the next syllable ("hen" in Henge, "sheen" in Bunshin).
                    bool closed = end < w.Length && !IsVowel(w[end]) && (end + 1 >= w.Length || !IsVowel(w[end + 1]) && w[end + 1] != 'y');
                    sound = start + (closed ? ClosedVowel[vowel] : OpenVowel[vowel]);
                }
                syllables.Add(sound);
                i = end;
            }
            return string.Join("-", syllables);
        }

        static string SpellOnset(string onset) => onset switch
        {
            "ts" => "ts",
            "ky" => "ky",
            "gy" => "gy",
            "ry" => "ry",
            "ny" => "ny",
            "hy" => "hy",
            "my" => "my",
            "by" => "by",
            "py" => "py",
            _ => onset,
        };

        static bool IsVowel(char c) => "aeiou".IndexOf(c) >= 0;

        /// <summary>Hand-written respellings of the twelve seals (index as in HandSeals.Romaji).</summary>
        public static readonly string[] Seals =
        {
            "neh", "oo-shee", "toh-rah", "oo", "taht-soo", "mee", "oo-mah", "hee-tsoo-jee", "sah-roo", "toh-ree", "ee-noo", "ee",
        };

        public static string Summary(string romaji, string english)
        {
            var sb = new StringBuilder();
            sb.Append(romaji).Append(" = ").Append(Respell(romaji));
            if (!string.IsNullOrEmpty(english)) sb.Append(" (or say \"").Append(english).Append("\")");
            return sb.ToString();
        }
    }
}
