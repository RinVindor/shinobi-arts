using System;
using System.Collections.Generic;
using System.Linq;

namespace ShinobiArts
{
    /// <summary>The twelve zodiac hand seals, with their romaji names and the keys that weave them.</summary>
    public static class HandSeals
    {
        public static readonly string[] Names = new[]
        {
            "Rat", "Ox", "Tiger", "Hare", "Dragon", "Snake", "Horse", "Ram", "Monkey", "Bird",
            "Dog", "Boar"
        };

        public static readonly string[] Romaji = new[]
        {
            "Ne", "Ushi", "Tora", "U", "Tatsu", "Mi", "Uma", "Hitsuji", "Saru", "Tori",
            "Inu", "I"
        };

        public static readonly string[] KeyLabels = new[]
        {
            "1", "2", "3", "4", "5", "6", "7", "8", "9", "0",
            "-", "="
        };

        /// <summary>Index of a seal by its English name, or -1.</summary>
        public static int IndexOf(string name) => Array.IndexOf(Names, name);
    }

    /// <summary>One catalog entry: a jutsu's names, rank, skill line, seals and tags.</summary>
    public class JutsuInfo
    {
        public string Code;

        public string English;

        public string Romaji;

        public string Rank;

        public string Skill;

        public bool NeedsSeals;

        public string[] CanonSeals;

        public string[] AssignedSeals;

        public string Element;

        /// <summary>ND20 subtypes (and the mod's sub-groups such as natures): Jutsu tab chips and perk branches.</summary>
        public string[] Subtypes = Array.Empty<string>();

        /// <summary>ND20 descriptors (see Descriptors and DescriptorRules).</summary>
        public string[] Descriptors = Array.Empty<string>();

        /// <summary>Subtypes and descriptors together (read only).</summary>
        public string[] Tags => Subtypes.Concat(Descriptors).Distinct().ToArray();

        private string[] seals;

        public string DisplayName => Romaji == null ? English : $"{Romaji} ({English})";
        public string RankLabel => Rank + "-rank";
        /// <summary>The seal sequence to weave (canon, or auto-assigned and fixed per jutsu).</summary>
        public string[] Seals => seals ??= NeedsSeals ? JutsuCatalog.ResolveSeals(this) : Array.Empty<string>();

        public bool HasTag(string tag)
        {
            return Array.IndexOf(Subtypes, tag) >= 0 || Array.IndexOf(Descriptors, tag) >= 0;
        }
    }

    /// <summary>
    /// Every jutsu the mod knows, gathered from the systems that implement them, with the seal sequences used to
    /// weave them.
    /// </summary>
    public static class JutsuCatalog
    {
        private static readonly List<JutsuInfo> all;

        private static readonly Dictionary<string, string[]> canonSeals;

        private static readonly Dictionary<string, string[]> assignedSeals;

        private static Dictionary<string, JutsuInfo> byCode;

        private static int byCodeBuiltFrom;

        private static readonly Dictionary<string, string> elementSeal;

        private static readonly Dictionary<string, string> skillOpener;

        public static IReadOnlyList<JutsuInfo> All => all;

        static JutsuCatalog()
        {
            all = new List<JutsuInfo>
            {
                // Enhanced Leap ("leap") is part of Chakra Leaping (ChakraLeaping.CatalogEntry); Chakra Running is a
                // Chakra Control technique.
                new JutsuInfo
                {
                    Code = AbilitySystem.ChakraRunning,
                    English = "Chakra Running",
                    Rank = "D",
                    Skill = SkillSystem.ChakraControl
                },
                new JutsuInfo
                {
                    Code = AbilitySystem.TreeClimbing,
                    English = "Tree Climbing Technique",
                    Romaji = "Kinobori",
                    Rank = "E",
                    Skill = SkillSystem.ChakraControl
                },
                new JutsuInfo
                {
                    Code = AbilitySystem.WaterWalking,
                    English = "Water Surface Walking",
                    Romaji = "Suimen Hokō no Gyō",
                    Rank = "D",
                    Skill = SkillSystem.ChakraControl
                },
                new JutsuInfo
                {
                    Code = AbilitySystem.Bunshin,
                    English = "Clone Technique",
                    Romaji = "Bunshin no Jutsu",
                    Rank = "E",
                    Skill = SkillSystem.Ninjutsu,
                    NeedsSeals = true,
                    CanonSeals = new[] { "Ram", "Snake", "Tiger" }
                },
                new JutsuInfo
                {
                    Code = AbilitySystem.Henge,
                    English = "Transformation Technique",
                    Romaji = "Henge no Jutsu",
                    Rank = "E",
                    Skill = SkillSystem.Ninjutsu,
                    NeedsSeals = true,
                    CanonSeals = new[] { "Dog", "Boar", "Ram" }
                },
                new JutsuInfo
                {
                    Code = AbilitySystem.Kawarimi,
                    English = "Body Replacement Technique",
                    Romaji = "Kawarimi no Jutsu",
                    Rank = "E",
                    Skill = SkillSystem.Ninjutsu,
                    NeedsSeals = true,
                    CanonSeals = new[] { "Tiger", "Boar", "Ox", "Dog", "Snake" }
                }
            };
            canonSeals = new Dictionary<string, string[]>
            {
                [Genjutsu.HellViewing] = S("Snake", "Rat"),
                [Genjutsu.Darkness] = S("Tiger"),
                ["reppushou"] = S("Snake", "Ram", "Boar", "Horse", "Bird"),
                [MedicalJutsu.MysticalPalm] = S("Ox", "Tiger"),
                [HiddenMistJutsu.Code] = S("Ox", "Snake", "Ram"),
                [TerrainJutsu.EarthWall] = S("Tiger", "Hare", "Boar", "Dog"),
                [WindJutsu.Kamaitachi] = S("Snake", "Dragon", "Bird"),
                [ShadowPossession.Code] = S("Rat"),
                ["housenka"] = S("Rat", "Tiger", "Dog", "Ox", "Hare", "Tiger"),
                [Summoning.Code] = S("Boar", "Dog", "Bird", "Monkey", "Ram")
            };
            assignedSeals = new Dictionary<string, string[]>
            {
                [Genjutsu.HellViewing] = S("Dog", "Snake", "Rat"),
                // Starter Fuinjutsu: ND20 lists H (hand seals) but names none; Fuinjutsu opener Boar
                [FuinSeals.LockSeal] = S("Boar", "Ram", "Snake", "Tiger", "Ox"),
                [FuinSeals.FlowingWater] = S("Boar", "Dragon", "Rat", "Ox", "Ram"),
                [FuinSeals.EnergyAnchor] = S("Boar", "Ox", "Snake"),
                [FuinSeals.StorageSeal] = S("Boar", "Dog", "Monkey", "Ram", "Bird"),
                [FuinSeals.Strengthening] = S("Boar", "Tiger", "Ox", "Snake", "Dragon"),
                [FuinSeals.ElementalSeal] = S("Boar", "Snake", "Ram", "Monkey", "Tiger"),
                [FuinSeals.Cancellation] = S("Boar", "Rat", "Ox", "Dog", "Snake"),
                // Starter genjutsu: ND20 Redux lists Hand Seals but names none; Genjutsu opener Dog
                [StarterGenjutsu.Shitsukentou] = S("Dog", "Hare", "Rat"),
                [StarterGenjutsu.Shougenzou] = S("Dog", "Monkey", "Ox"),
                [StarterGenjutsu.Shikisosou] = S("Dog", "Boar", "Snake"),
                [StarterGenjutsu.Jukusui] = S("Dog", "Ram", "Horse", "Snake", "Rat"),
                [Genjutsu.Darkness] = S("Dog", "Ox", "Horse", "Hare", "Rat", "Boar", "Snake", "Tiger"),
                [MedicalJutsu.MysticalPalm] = S("Ox", "Rat", "Hare", "Dog", "Horse", "Snake", "Ox", "Tiger"),
                [HiddenMistJutsu.Code] = S("Dragon", "Dog", "Ox", "Snake", "Ram"),
                [WindJutsu.Kamaitachi] = S("Horse", "Tiger", "Snake", "Dragon", "Bird"),
                [ShadowPossession.Code] = S("Dog", "Snake", "Hare", "Ox", "Rat"),
                [WindJutsu.Ichijin] = S("Rat", "Horse", "Boar", "Ram", "Bird"),
                // ND20 Redux p.152 lists hand seals (H) but names none: B rank, 6 seals, Wind closer Bird.
                [WindJutsu.DaiTatsumaki] = S("Tiger", "Dragon", "Snake", "Horse", "Ram", "Bird"),
                [VisionJutsu.OwlEyes] = S("Hare", "Rat", "Dog"),
                ["mizudama"] = S("Tiger", "Ox", "Ram"),
                ["kazegama"] = S("Horse", "Dog", "Bird"),
                ["hisen"] = S("Snake", "Horse", "Rat", "Dog", "Tiger"),
                // Elemental Beatdown variants, one per nature.
                ["mizurappa"] = S("Tiger", "Ox", "Rat", "Dog", "Ram"),
                ["doronami"] = S("Rat", "Boar", "Dog", "Ox", "Snake"),
                ["gufuuran"] = S("Tiger", "Ox", "Dog", "Hare", "Bird"),
                ["denha"] = S("Ram", "Ox", "Hare", "Rat", "Monkey"),
                ["douheki"] = S("Tiger", "Hare", "Boar", "Dog", "Snake"),
                [EarthJutsu.StoneMining] = S("Ox", "Rat", "Horse", "Boar", "Snake"),
                [EarthJutsu.OreSense] = S("Hare", "Dog", "Ox", "Rat", "Snake"),
                // ND20 lists Hand Seals, Narutopedia lists none
                [EarthBurrow.Burrow] = S("Tiger", "Rat", "Dog", "Ram", "Snake"),
                [EarthBurrow.Headhunter] = S("Rat", "Dog", "Snake"),
                [VisionJutsu.CatEyes] = S("Hare", "Snake", "Horse", "Ox", "Dog"),
                [AirSupplyJutsu.Code] = S("Ram", "Snake", "Horse", "Ox", "Dog", "Ram"),
                // ND20 lists Half-Seals and Narutopedia has no entry: three seals ending on Fire's closer
                [WorldJutsu.Tsuufuuka] = S("Snake", "Ram", "Tiger"),
                // No source names seals: three seals ending on Earth's closer
                [WorldJutsu.Kaikon] = S("Boar", "Dog", "Snake")
            };
            byCodeBuiltFrom = -1;
            elementSeal = new Dictionary<string, string>
            {
                ["fire"] = "Tiger",
                ["water"] = "Ram",
                ["earth"] = "Snake",
                ["wind"] = "Bird",
                ["lightning"] = "Monkey"
            };
            skillOpener = new Dictionary<string, string>
            {
                [SkillSystem.Genjutsu] = "Dog",
                [SkillSystem.ChakraControl] = "Ram",
                [SkillSystem.Fuinjutsu] = "Boar"
            };
            all.AddRange(ElementalBeatdown.CatalogEntries());
            all.AddRange(ElementalJutsu.CatalogEntries());
            all.AddRange(TaijutsuTechniques.CatalogEntries());
            all.AddRange(EarthJutsu.CatalogEntries());
            all.AddRange(EarthBurrow.CatalogEntries()); // burrowing + Headhunter
            all.AddRange(VisionJutsu.CatalogEntries());
            all.AddRange(AirSupplyJutsu.CatalogEntries());
            all.Add(SwimmingJutsu.CatalogEntry());
            all.Add(ChakraSenseSystem.CatalogEntry());
            all.AddRange(MedicalJutsu.CatalogEntries());
            all.AddRange(Genjutsu.CatalogEntries());
            all.AddRange(DoutaJutsu.CatalogEntries());
            all.AddRange(HiddenMistJutsu.CatalogEntries());
            all.AddRange(TerrainJutsu.CatalogEntries());
            all.AddRange(WindJutsu.CatalogEntries());
            all.AddRange(WorldJutsu.CatalogEntries());
            all.AddRange(ShadowPossession.CatalogEntries());
            all.AddRange(Summoning.CatalogEntries());
            all.AddRange(FuinSeals.CatalogEntries());
            all.Add(ChakraLeaping.CatalogEntry());
            all.AddRange(ClanJutsu.CatalogEntries());
            all.AddRange(ClanNinjutsu.CatalogEntries());
            foreach (JutsuInfo jutsu in all)
            {
                if (canonSeals.TryGetValue(jutsu.Code, out var canon))
                {
                    jutsu.CanonSeals = canon;
                    jutsu.NeedsSeals = true;
                }
                if (assignedSeals.TryGetValue(jutsu.Code, out var assigned))
                {
                    jutsu.AssignedSeals = assigned;
                }
                JutsuTags.Apply(jutsu);
            }
        }

        static string[] S(params string[] seals) => seals;

        /// <summary>Looks a jutsu up by code; the index is rebuilt when entries were added since it was built.</summary>
        public static JutsuInfo Get(string code)
        {
            if (code == null) return null;
            var map = byCode;
            if (map == null || byCodeBuiltFrom != all.Count)
            {
                map = new Dictionary<string, JutsuInfo>();
                foreach (var j in all) if (j.Code != null) map.TryAdd(j.Code, j);
                byCode = map;
                byCodeBuiltFrom = all.Count;
            }
            return map.TryGetValue(code, out var info) ? info : null;
        }

        /// <summary>Minimum (and auto-assigned) seal count for a rank.</summary>
        public static int SealsForRank(string rank) => rank switch
        {
            "E" => 3,
            "D" => 3,
            "C" => 5,
            "B" => 6,
            "A" => 8,
            "S" => 10,
            _ => 3
        };

        /// <summary>The sequence to weave: assigned, else canon (padded to the rank minimum), else auto.</summary>
        public static string[] ResolveSeals(JutsuInfo j)
        {
            int need = SealsForRank(j.Rank);
            if (j.AssignedSeals != null && j.AssignedSeals.Length >= need) return Zodiac(j.AssignedSeals);
            var canon = j.CanonSeals == null ? null : Zodiac(j.CanonSeals);
            if (canon != null && canon.Length >= need) return canon;
            return AutoSeals(j, canon ?? Array.Empty<string>());
        }

        static string[] Zodiac(string[] seals) => seals.Where(s => HandSeals.IndexOf(s) >= 0).ToArray();

        /// <summary>
        /// Builds a seal sequence of the rank's length that is the same every time for a jutsu: an opener for its
        /// skill line, random seals seeded from the code, then `tail` (or the seal of its element).
        /// </summary>
        public static string[] AutoSeals(JutsuInfo j, string[] tail)
        {
            // Stable string hash (string.GetHashCode changes between runs).
            int seed = 17;
            string code = j.Code;
            foreach (char c in code)
            {
                seed = seed * 31 + c;
            }
            Random rng = new Random(seed);
            int length = SealsForRank(j.Rank);
            List<string> ending = new List<string>(tail);
            if (ending.Count == 0 && j.Element != null && elementSeal.TryGetValue(j.Element, out var natureSeal))
            {
                ending.Add(natureSeal);
            }
            List<string> sequence = new List<string>();
            if (j.Skill != null && skillOpener.TryGetValue(j.Skill, out var opener) && (ending.Count == 0 || ending[0] != opener))
            {
                sequence.Add(opener);
            }
            while (sequence.Count + ending.Count < length)
            {
                // Last seal picked so far, if any.
                object last;
                if (sequence.Count <= 0)
                {
                    last = null;
                }
                else
                {
                    last = sequence[sequence.Count - 1];
                }
                string previous = (string)last;
                string firstOfEnding = ending.Count > 0 ? ending[0] : null;
                int tries = 0;
                string pick;
                // No seal twice in a row (also across the join with the ending), and none more than twice in all.
                do
                {
                    pick = HandSeals.Names[rng.Next(HandSeals.Names.Length)];
                }
                while (tries++ < 100 && (pick == previous || pick == firstOfEnding || sequence.Count(x => x == pick) + ending.Count(x => x == pick) >= 2));
                sequence.Add(pick);
            }
            sequence.AddRange(ending);
            return sequence.ToArray();
        }
    }
}
