using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    /// <summary>
    /// ND20 technique requirements. Only requirements that are techniques or mastery are kept. "Shodan Dachi (3)" means that jutsu at mastery step 3; ND20 mastery
    /// steps 1-5 are the mod's tiers Novice (1) to Master (5). "(t)" means the technique must be known (tier 0).
    /// </summary>
    public static class JutsuPrereqs
    {
        static readonly Dictionary<string, (string Code, int Tier)[]> byCode = new Dictionary<string, (string, int)[]>
        {
            // ND20 Redux v1.30 p313: Nidan Dachi requires Shodan Dachi (3).
            ["juukennidan"] = new[] { ("juuken", 3) },
            // p314: Igeki Hissatsu requires Shodan Dachi (5) and Nidan Dachi (5).
            ["igekihissatsu"] = new[] { ("juuken", 5), ("juukennidan", 5) },
            // p314: Keiketsu Kyuujo requires Shodan Dachi (t).
            ["keiketsukyuujo"] = new[] { ("juuken", 0) },
            // p315: 128 Palms requires Shodan Dachi (5) and 64 Palms (t).
            ["hakkehyakunijuuhachishou"] = new[] { ("juuken", 5), ("hakkerokujuuyonshou", 0) },
            // p315: Hakke Tenkuushou requires Shodan Dachi (t).
            ["hakketenkuushou"] = new[] { ("juuken", 0) },
            // Canon techniques built on the Gentle Fist: not in ND20, they require the stance to be known.
            ["hakkekuuhekishou"] = new[] { ("hakkekuushou", 0) },
            ["soushiken"] = new[] { ("juuken", 0) },
            // p281: Suikousandan requires Suikoudan no Jutsu (3).
            ["suikousandan"] = new[] { ("suikoudan", 3) },
        };

        public static (string Code, int Tier)[] For(string code)
            => code != null && byCode.TryGetValue(code, out var r) ? r : System.Array.Empty<(string, int)>();

        /// <summary>Why the requirements are not met, or null when they are (always null in test mode).</summary>
        public static string Missing(Entity e, string code)
        {
            if (TestMode.On(e)) return null;
            var missing = new List<string>();
            // ND20 skill-rank requirements in other skills (Mystical Palm also needs Chakra Control 6),
            // not checked again once the jutsu is learned.
            if (!JutsuLearning.KnowsExplicitly(e, code) && JutsuRanks.MissingSkills(e, code, AbilitySystem.Get(code)?.Skill) is string skillMiss)
                missing.Add(skillMiss.Substring(6).TrimEnd('.'));
            foreach (var (req, tier) in For(code))
            {
                var a = AbilitySystem.Get(req);
                bool known = a != null && JutsuLearning.Knows(e, req) && AbilitySystem.HasNature(e, a) && AbilitySystem.LevelOk(e, a);
                if (!known || ProficiencySystem.GetTier(e, req) < tier)
                    missing.Add(Label(req, tier));
            }
            return missing.Count == 0 ? null : "Needs " + string.Join(" and ", missing) + ".";
        }

        public static string Label(string req, int tier)
        {
            string name = JutsuCatalog.Get(req)?.Romaji ?? req;
            return tier <= 0 ? name : $"{name} at {ProficiencySystem.TierNames[System.Math.Clamp(tier, 0, ProficiencySystem.TierNames.Length - 1)]}";
        }

        public static string Text(string code)
        {
            var r = For(code);
            var parts = r.Select(x => Label(x.Code, x.Tier)).ToList();
            if (JutsuRanks.RequiresText(code, AbilitySystem.Get(code)?.Skill) is string skills) parts.Insert(0, skills);
            return parts.Count == 0 ? null : string.Join(", ", parts);
        }
    }
}
