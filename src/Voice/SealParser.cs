using System;
using System.Collections.Generic;
using System.Linq;

namespace ShinobiArts.Voice
{
    /// <summary>
    /// Reads one utterance during a weave as a run of seals ("tiger snake ram", "tora mi hitsuji", or mixed).
    /// The seals the weave still needs are known, so the words are lined up against them in order: a word group
    /// that sounds enough like the next expected seal counts as that seal. A seal is only taken against the
    /// expected order when it is very clear, since a wrong seal fizzles the jutsu, just as with the keys.
    /// </summary>
    public static class SealParser
    {
        const int MaxWordsPerSeal = 3;
        const float SkipPenalty = 0.35f;
        const float RivalAllowance = 0.1f;

        public readonly struct Result
        {
            /// <summary>Expected seals heard, in order.</summary>
            public readonly int Matched;

            /// <summary>A seal other than the expected one, heard clearly (-1 for none).</summary>
            public readonly int Other;

            public Result(int matched, int other)
            {
                Matched = matched;
                Other = other;
            }
        }

        public static Result Parse(string heard, IReadOnlyList<int> expected, PhraseTable seals, VoiceConfig config)
        {
            string[] words = Matcher.Words(heard);
            if (words.Length == 0) return new Result(0, -1);
            int n = words.Length, m = expected.Count;
            var dp = new float[n + 1, m + 1];
            for (int i = 0; i <= n; i++)
            {
                for (int j = 0; j <= m; j++) dp[i, j] = float.NegativeInfinity;
            }
            dp[0, 0] = 0;
            var codes = seals.Codes.ToArray();

            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j <= m; j++)
                {
                    float here = dp[i, j];
                    if (float.IsNegativeInfinity(here)) continue;
                    dp[i + 1, j] = Math.Max(dp[i + 1, j], here - SkipPenalty);
                    if (j == m) continue;
                    string want = PhraseBook.SealCode(expected[j]);
                    for (int g = 1; g <= MaxWordsPerSeal && i + g <= n; g++)
                    {
                        string key = Matcher.Key(words.Skip(i).Take(g));
                        float s = seals.Score(want, key);
                        if (s < config.ExpectedSealMinScore) continue;
                        float rival = codes.Where(c => c != want).Select(c => seals.Score(c, key)).DefaultIfEmpty(0).Max();
                        if (s < rival - RivalAllowance) continue;
                        dp[i + g, j + 1] = Math.Max(dp[i + g, j + 1], here + s);
                    }
                }
            }

            for (int j = m; j > 0; j--)
            {
                if (!float.IsNegativeInfinity(dp[n, j]) && dp[n, j] > 0) return new Result(j, -1);
            }

            // Nothing in order. Take a clearly spoken different seal (it fizzles, as a wrong key would); else ignore.
            MatchResult other = seals.PickKey(Matcher.Key(words), config.OtherSealMinScore, config.OtherSealMargin);
            int idx = PhraseBook.SealIndex(other.Code);
            return new Result(0, m > 0 && idx == expected[0] ? -1 : idx);
        }
    }
}
