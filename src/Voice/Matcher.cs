using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ShinobiArts.Voice
{
    /// <summary>
    /// Scores how much a transcript sounds like a phrase. Both are turned into a rough sound-alike key
    /// (spelling rules that merge letters English writes in different ways for the same sound), then
    /// compared with an edit distance in which swapping one vowel for another costs half.
    /// </summary>
    public static class Matcher
    {
        static readonly (Regex re, string to)[] Rules = new (string, string)[]
        {
            ("^you$", "u"), ("^yu", "u"), ("ph", "f"), ("tch", "ch"), ("ck", "k"), ("qu", "kw"), ("q", "k"), ("x", "ks"),
            ("c(?=[eiy])", "s"), ("c", "k"), ("dz", "z"), ("ds", "z"), ("ee", "i"), ("ea", "i"), ("ie", "i"), ("y", "i"),
            ("oo", "u"), ("ou", "u"), ("ow", "o"), ("oa", "o"), ("ai", "ei"), ("ay", "ei"), ("gh", ""), ("wh", "w"),
            ("kn", "n"), ("j", "dj"), ("h(?![aeiou])", ""), ("(?<=..)e$", ""),
        }.Select(r => (new Regex(r.Item1, RegexOptions.Compiled), r.Item2)).ToArray();

        static readonly Regex NotLetter = new Regex("[^a-z ]", RegexOptions.Compiled);
        static readonly Regex Doubled = new Regex("(.)\\1+", RegexOptions.Compiled);

        /// <summary>Lower case, letters and spaces only, long vowel marks dropped.</summary>
        public static string Plain(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.ToLowerInvariant().Replace('ō', 'o').Replace('ū', 'u').Replace('ā', 'a').Replace('ē', 'e').Replace('ī', 'i');
            s = s.Replace(':', ' ').Replace('-', ' ');
            return NotLetter.Replace(s, "");
        }

        public static string[] Words(string s) => Plain(s).Split(' ', StringSplitOptions.RemoveEmptyEntries);

        /// <summary>Sound-alike key of one word.</summary>
        public static string WordKey(string word)
        {
            string t = word;
            foreach (var (re, to) in Rules) t = re.Replace(t, to);
            return Doubled.Replace(t, "$1");
        }

        /// <summary>Sound-alike key of a phrase (a word said twice in a row counts once).</summary>
        public static string Key(IEnumerable<string> words)
        {
            var sb = new StringBuilder();
            string last = null;
            foreach (string word in words)
            {
                if (word == last) continue;
                last = word;
                sb.Append(WordKey(word));
            }
            return sb.ToString();
        }

        public static string Key(string phrase) => Key(Words(phrase));

        static readonly string JutsuKey = WordKey("jutsu");
        static readonly string TechniqueKey = WordKey("technique");

        /// <summary>
        /// Drops a trailing "no jutsu" / "jutsu" / "technique". Many names share that ending, so leaving it in
        /// makes different names look alike (a misheard "Henge no Jutsu" scored closer to "Bunshin no Jutsu").
        /// </summary>
        public static string[] StripEnding(string[] words)
        {
            if (words.Length < 2) return words;
            string last = WordKey(words[^1]);
            if (Similar(last, JutsuKey) < 0.5f && Similar(last, TechniqueKey) < 0.6f) return words;
            int keep = words.Length - 1;
            if (keep >= 2 && WordKey(words[keep - 1]) == "no") keep--;
            return words.Take(keep).ToArray();
        }

        static float Similar(string a, string b) => a.Length == 0 || b.Length == 0 ? 0 : 1 - Lev(a, b) / Math.Max(a.Length, b.Length);

        static float Lev(string a, string b)
        {
            var prev = new float[b.Length + 1];
            var cur = new float[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    char ca = a[i - 1], cb = b[j - 1];
                    float sub = ca == cb ? 0 : (IsVowel(ca) && IsVowel(cb) ? 0.5f : 1f);
                    cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + sub);
                }
                (prev, cur) = (cur, prev);
            }
            return prev[b.Length];
        }

        static bool IsVowel(char c) => "aeiou".IndexOf(c) >= 0;

        /// <summary>Cost per letter heard outside the part that matched, so a name buried in a sentence scores lower.</summary>
        const float OutsidePenalty = 0.05f;

        /// <summary>0..1, how much the heard key sounds like the phrase key. A long phrase may sit among extra words.</summary>
        public static float Similarity(string heardKey, string phraseKey)
        {
            string h = heardKey, p = phraseKey;
            if (h.Length == 0 || p.Length == 0) return 0;
            float best = Lev(h, p);
            if (p.Length >= 5)
            {
                for (int i = 0; i < h.Length; i++)
                {
                    for (int j = i + p.Length - 1; j <= Math.Min(h.Length, i + p.Length + 2); j++)
                    {
                        if (j > i) best = Math.Min(best, Lev(h[i..j], p) + 0.5f + OutsidePenalty * (h.Length - (j - i)));
                    }
                }
            }
            float denom = p.Length >= 5 ? p.Length : Math.Max(p.Length, h.Length);
            return Math.Max(0, 1 - best / denom);
        }

        /// <summary>Whole-phrase similarity (both sides keyed, shared endings dropped).</summary>
        public static float PhraseSimilarity(string heard, string phrase) =>
            Similarity(Key(StripEnding(Words(heard))), Key(StripEnding(Words(phrase))));
    }

    /// <summary>The outcome of matching one utterance against a set of phrases.</summary>
    public readonly struct MatchResult
    {
        public readonly string Code;
        public readonly string BestCode;
        public readonly float Score;
        public readonly float Second;

        public MatchResult(string code, string bestCode, float score, float second)
        {
            Code = code;
            BestCode = bestCode;
            Score = score;
            Second = second;
        }

        public bool Matched => Code != null;
    }

    /// <summary>A set of codes, each with the phrases that mean it, pre-keyed for matching.</summary>
    public sealed class PhraseTable
    {
        readonly Dictionary<string, List<string>> keys = new();

        public IEnumerable<string> Codes => keys.Keys;

        public int Count => keys.Count;

        public void Add(string code, string phrase)
        {
            string k = Matcher.Key(Matcher.StripEnding(Matcher.Words(phrase)));
            if (k.Length == 0) return;
            if (!keys.TryGetValue(code, out var list)) keys[code] = list = new List<string>();
            if (!list.Contains(k)) list.Add(k);
        }

        /// <summary>Drops a phrase from every code that has it (used when two jutsu would share a short name).</summary>
        public void RemoveKey(string key)
        {
            foreach (var list in keys.Values) list.Remove(key);
        }

        public IEnumerable<(string code, string key)> AllKeys() => keys.SelectMany(kv => kv.Value.Select(k => (kv.Key, k)));

        public float Score(string code, string heardKey) =>
            keys.TryGetValue(code, out var list) && list.Count > 0 ? list.Max(p => Matcher.Similarity(heardKey, p)) : 0;

        /// <summary>Best code when it scores at least minSim and beats the runner-up by margin; otherwise Code is null.</summary>
        public MatchResult Pick(string heard, float minSim, float margin) => PickKey(Matcher.Key(Matcher.StripEnding(Matcher.Words(heard))), minSim, margin);

        public MatchResult PickKey(string heardKey, float minSim, float margin)
        {
            string c1 = null;
            float s1 = 0, s2 = 0;
            foreach (var kv in keys)
            {
                if (kv.Value.Count == 0) continue;
                float s = kv.Value.Max(p => Matcher.Similarity(heardKey, p));
                if (s > s1)
                {
                    s2 = s1;
                    s1 = s;
                    c1 = kv.Key;
                }
                else if (s > s2)
                {
                    s2 = s;
                }
            }
            bool ok = c1 != null && s1 >= minSim && s1 - s2 >= margin;
            return new MatchResult(ok ? c1 : null, c1, s1, s2);
        }
    }
}
