using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>How a taijutsu works: a Strike readies the next melee hit, a Stance stays on, an Instant acts at once.</summary>
    public enum TaijutsuKind
    {
        Strike,
        Stance,
        Instant
    }

    /// <summary>Fixed definition of one taijutsu: names, rank, kind and what it needs.</summary>
    public class TaijutsuDef
    {
        public string Code;

        public string Romaji;

        public string English;

        public string Rank;

        public TaijutsuKind Kind;

        public int UnlockLevel;

        public bool BareHandsOnly;

        public bool ThrownOnly;

        /// <summary>What getting better at it improves, as shown to the player.</summary>
        public string Improves;

        public string Clan;

        public string Bloodline;

        /// <summary>Code of a stance or ability that has to be active first, or null.</summary>
        public string Requires;
    }

    /// <summary>Tunable numbers of one taijutsu (from the config); unused fields stay 0.</summary>
    public class TaijutsuStats
    {
        public float ChakraCost;

        public float Cooldown;

        public float DamageBonus;

        public float Damage;

        public float Knockback;

        public float Radius;

        public float SlowAmount;

        public float SlowSeconds;

        public float FollowUpBonus;

        public float FollowUpSeconds;

        public float Distance;

        public float DrainPerSecond;

        public float SpeedBonus;

        public float DamageTakenCut;

        public float SatietyCost;

        public float SatietyPerSecond;

        public float ChakraDamage;

        public int Hits;

        public float Seconds;

        public float Range;

        /// <summary>Hakke Tenkūshō: extra damage when the knockback slams the target into a wall.</summary>
        public float SlamDamage;

        /// <summary>Keiketsu Kyūjo: extra share of chakra regeneration while resting.</summary>
        public float RegenBonus;

        /// <summary>Cone half angle in degrees (Vacuum Wall Palm).</summary>
        public float ConeDegrees;

        /// <summary>Tenketsu damage dealt by a palm flurry (ND20 16 per palm), read by Igeki Hissatsu.</summary>
        public float Tenketsu;

        public TaijutsuStats Clone() => (TaijutsuStats)MemberwiseClone();
    }

    /// <summary>The taijutsu catalog: codes, definitions and default numbers.</summary>
    public static class TaijutsuTechniques
    {
        public const string KeikaiUchi = "keikaiuchi";

        public const string YaseiKuma = "yaseikuma";

        public const string Shouja = "shouja";

        public const string Gouken = "gouken";

        public const string KonohaReppuu = "konohareppuu";

        public const string KonohaSenpuu = "konohasenpuu";

        public const string IwakuzuTaigeki = "iwakuzutaigeki";

        public const string Shundou = "shundou";

        public const string Nageriki = "nageriki";

        public const string Renken = "renken";

        public const string BubunBaika = "bubunbaika";

        public const string Baika = "baika";

        public const string NikudanSensha = "nikudansensha";

        public const string Juuken = "juuken";

        public const string HakkeKuushou = "hakkekuushou";

        public const string Kaiten = "hakkeshoukaiten";

        public const string Rokujuuyon = "hakkerokujuuyonshou";

        public const string Tsuuga = "tsuuga";

        // Hyūga clan techniques (ND20 Redux v1.30 p313-315, plus two canon techniques).
        public const string JuukenNidan = "juukennidan";

        public const string Tenkuushou = "hakketenkuushou";

        public const string Kuuhekishou = "hakkekuuhekishou";

        public const string Hyakunijuuhachi = "hakkehyakunijuuhachishou";

        public const string KeiketsuKyuujo = "keiketsukyuujo";

        public const string IgekiHissatsu = "igekihissatsu";

        public const string Soushiken = "soushiken";

        /// <summary>Gentle Fist stances: Shodan Dachi (juuken) and Nidan Dachi. Strikes that need "juuken" accept either.</summary>
        public static bool GentleFistOn(Entity e) => AbilitySystem.IsActive(e, Juuken) || AbilitySystem.IsActive(e, JuukenNidan);

        /// <summary>The Gentle Fist stance that is on (Nidan wins), or null.</summary>
        public static string GentleFistStance(Entity e) => AbilitySystem.IsActive(e, JuukenNidan) ? JuukenNidan : (AbilitySystem.IsActive(e, Juuken) ? Juuken : null);

        public const int RenkenMaxShuriken = 5;

        public static readonly TaijutsuDef[] All = new TaijutsuDef[]
        {
            new TaijutsuDef
            {
                Code = KeikaiUchi,
                Romaji = "Keikai-uchi",
                English = "Nimble Strike",
                Rank = "D",
                Kind = TaijutsuKind.Strike,
                UnlockLevel = 0,
                Improves = "more damage, shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = YaseiKuma,
                Romaji = "Hiken Dachi: Yasei Kuma",
                English = "Secret Stance: Wild Bear",
                Rank = "E",
                Kind = TaijutsuKind.Stance,
                UnlockLevel = 1,
                Improves = "bigger melee bonus, lower chakra drain"
            },
            new TaijutsuDef
            {
                Code = Shouja,
                Romaji = "Hiken Dachi: Shōja",
                English = "Secret Stance: Small Serpent",
                Rank = "E",
                Kind = TaijutsuKind.Stance,
                UnlockLevel = 1,
                Improves = "faster footwork, less damage taken, lower chakra drain"
            },
            new TaijutsuDef
            {
                Code = Gouken,
                Romaji = "Gōken",
                English = "Iron Fist",
                Rank = "D",
                Kind = TaijutsuKind.Strike,
                UnlockLevel = 2,
                BareHandsOnly = true,
                Improves = "more damage and knockback, shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = KonohaReppuu,
                Romaji = "Gōken: Konoha Reppū",
                English = "Iron Fist: Leaf's Violent Wind",
                Rank = "D",
                Kind = TaijutsuKind.Strike,
                UnlockLevel = 3,
                Improves = "longer stagger, bigger follow-up, shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = KonohaSenpuu,
                Romaji = "Gōken: Konoha Senpū",
                English = "Iron Fist: Leaf's Spinning Wind",
                Rank = "C",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 5,
                Improves = "more damage, shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = IwakuzuTaigeki,
                Romaji = "Iwakuzu Taigeki",
                English = "Rock-Shattering Strike",
                Rank = "C",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 7,
                Improves = "more damage, longer stagger, shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = Shundou,
                Romaji = "Shundō",
                English = "Instant Displacement",
                Rank = "C",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 8,
                Improves = "longer dash, shorter cooldown, much cheaper"
            },
            new TaijutsuDef
            {
                Code = Nageriki,
                Romaji = "Shurikenjutsu: Nageriki",
                English = "Shuriken Skill: Power Throw",
                Rank = "E",
                Kind = TaijutsuKind.Strike,
                UnlockLevel = 1,
                ThrownOnly = true,
                Improves = "more damage, shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = Renken,
                Romaji = "Shurikenjutsu: Renken",
                English = "Shuriken Skill: Barrage",
                Rank = "D",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 3,
                Improves = "one more shuriken per tier (up to 5), shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = BubunBaika,
                Romaji = "Bubun Baika no Jutsu",
                English = "Partial Multi-Size Technique",
                Rank = "C",
                Kind = TaijutsuKind.Strike,
                UnlockLevel = 4,
                BareHandsOnly = true,
                Clan = ClanHooks.Akimichi,
                Improves = "more damage and knockback, shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = Baika,
                Romaji = "Baika no Jutsu",
                English = "Multi-Size Technique",
                Rank = "C",
                Kind = TaijutsuKind.Stance,
                UnlockLevel = 6,
                Clan = ClanHooks.Akimichi,
                Improves = "bigger melee bonus, less damage taken, lower chakra and satiety drain"
            },
            new TaijutsuDef
            {
                Code = NikudanSensha,
                Romaji = "Nikudan Sensha",
                English = "Human Bullet Tank",
                Rank = "B",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 10,
                Clan = ClanHooks.Akimichi,
                Improves = "longer roll, more damage, shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = Juuken,
                Clan = "hyuuga",
                Romaji = "Hyūga Ryū: Jūken",
                English = "Gentle Fist",
                Rank = "C",
                Kind = TaijutsuKind.Stance,
                UnlockLevel = 2,
                Bloodline = "byakugan",
                Requires = "byakugan",
                Improves = "more chakra knocked out per hit, harder palms, lower chakra drain"
            },
            new TaijutsuDef
            {
                Code = HakkeKuushou,
                Clan = "hyuuga",
                Romaji = "Hakke Kūshō",
                English = "Eight Trigrams Vacuum Palm",
                Rank = "C",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 4,
                Bloodline = "byakugan",
                Requires = Juuken,
                Improves = "more damage, longer reach, shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = Kaiten,
                Clan = "hyuuga",
                Romaji = "Hakkeshō Kaiten",
                English = "Eight Trigrams Palms Revolving Heaven",
                Rank = "B",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 8,
                Bloodline = "byakugan",
                Requires = Juuken,
                Improves = "more damage, longer deflection, shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = Rokujuuyon,
                Clan = "hyuuga",
                Romaji = "Hakke Rokujūyon Shō",
                English = "Eight Trigrams Sixty-Four Palms",
                Rank = "A",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 14,
                Bloodline = "byakugan",
                Requires = Juuken,
                Improves = "more damage, longer chakra seal, shorter cooldown, cheaper"
            },
            new TaijutsuDef
            {
                Code = Tsuuga,
                Romaji = "Tsūga",
                English = "Passing Fang",
                Rank = "D",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 3,
                Clan = ClanJutsu.Inuzuka,
                Requires = ClanJutsu.Shikyaku,
                Improves = "longer spin, more damage, shorter cooldown, cheaper"
            },
            // ---- Hyūga clan techniques ----
            // Source: ND20 Redux v1.30 p313, Hyuuga Ryu: Jyuuken – Nidan Dachi (Rank 6 (B)).
            new TaijutsuDef
            {
                Code = JuukenNidan,
                Romaji = "Hyūga Ryū: Jūken Nidan Dachi",
                English = "Gentle Fist: Second Stance",
                Rank = "B",
                Kind = TaijutsuKind.Stance,
                UnlockLevel = 24,
                Clan = "hyuuga",
                Bloodline = "byakugan",
                Requires = "byakugan",
                Improves = "harder palms, more chakra knocked out per hit, lower chakra drain"
            },
            // Source: ND20 Redux v1.30 p315, Hyuuga Ryu: Ougi – Hakke Tenkuushou (Rank 8 (B)).
            new TaijutsuDef
            {
                Code = Tenkuushou,
                Romaji = "Hyūga Ryū Ōgi: Hakke Tenkūshō",
                English = "Eight Trigrams Heavenly Void Palm",
                Rank = "B",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 32,
                Clan = "hyuuga",
                Bloodline = "byakugan",
                Requires = Juuken,
                Improves = "more damage and knockback (up to the ND20 empower maximum at Master), longer reach, cheaper"
            },
            // Source: canon, Narutopedia "Eight Trigrams Vacuum Wall Palm" (Hakke Kūhekishō); not in ND20; rank B and level 28 chosen for balance.
            new TaijutsuDef
            {
                Code = Kuuhekishou,
                Romaji = "Hakke Kūhekishō",
                English = "Eight Trigrams Vacuum Wall Palm",
                Rank = "B",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 28,
                Clan = "hyuuga",
                Bloodline = "byakugan",
                Requires = Juuken,
                Improves = "more damage, longer reach, shorter cooldown, cheaper"
            },
            // Source: ND20 Redux v1.30 p315, Hyuuga Ryu: Ougi – Hakke Hyakunijuuhachi Shou (Rank 13 (S)).
            new TaijutsuDef
            {
                Code = Hyakunijuuhachi,
                Romaji = "Hyūga Ryū Ōgi: Hakke Hyakunijūhachi Shō",
                English = "Eight Trigrams One Hundred Twenty-Eight Palms",
                Rank = "S",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 52,
                Clan = "hyuuga",
                Bloodline = "byakugan",
                Requires = Juuken,
                Improves = "more damage, longer chakra seal, shorter cooldown, cheaper"
            },
            // Source: ND20 Redux v1.30 p314-315, Hyuuga Ryu: Keiketsu Kyuujo (Rank 6 (C)).
            new TaijutsuDef
            {
                Code = KeiketsuKyuujo,
                Romaji = "Hyūga Ryū: Keiketsu Kyūjo",
                English = "Needle Point Relief",
                Rank = "C",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 24,
                Clan = "hyuuga",
                Bloodline = "byakugan",
                Improves = "lasts longer, shorter cooldown, cheaper"
            },
            // Source: ND20 Redux v1.30 p314, Hyuuga Ryu: Jyuuken Ougi – Igeki Hissatsu (Rank 9 (A)).
            new TaijutsuDef
            {
                Code = IgekiHissatsu,
                Romaji = "Jūken Ōgi: Igeki Hissatsu",
                English = "Gentle Fist Secret Skill: One-Hit Kill",
                Rank = "A",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 36,
                Clan = "hyuuga",
                Bloodline = "byakugan",
                Requires = Juuken,
                Improves = "shorter cooldown, cheaper"
            },
            // Source: canon, Narutopedia "Gentle Step Twin Lion Fists" (Jūho Sōshiken), Hinata; not in ND20; rank A and level 36 chosen for balance.
            new TaijutsuDef
            {
                Code = Soushiken,
                Romaji = "Jūho Sōshiken",
                English = "Gentle Step Twin Lion Fists",
                Rank = "A",
                Kind = TaijutsuKind.Instant,
                UnlockLevel = 36,
                Clan = "hyuuga",
                Bloodline = "byakugan",
                Requires = Juuken,
                Improves = "harder lion palms, lasts longer, shorter cooldown, cheaper"
            }
        };
        public static IEnumerable<TaijutsuDef> Stances => All.Where(t => t.Kind == TaijutsuKind.Stance);

        public static TaijutsuDef Get(string code) => code == null ? null : All.FirstOrDefault(t => t.Code == code);
        public static bool IsStance(string code) => Get(code)?.Kind == TaijutsuKind.Stance;

        /// <summary>True for techniques whose cost grows with movement: the footwork stances and Shundō.</summary>
        public static bool UsesMovementCost(string code)
            => IsStance(code) && code != Baika && code != Juuken && code != JuukenNidan || code == Shundou;

        /// <summary>Default numbers for every taijutsu, written to the config.</summary>
        public static Dictionary<string, TaijutsuStats> DefaultStats()
        {
            return new Dictionary<string, TaijutsuStats>
            {
                [KeikaiUchi] = new TaijutsuStats
                {
                    ChakraCost = 1f,
                    Cooldown = 1f,
                    DamageBonus = 0.4f
                },
                [Gouken] = new TaijutsuStats
                {
                    ChakraCost = 1.5f,
                    Cooldown = 1.5f,
                    DamageBonus = 1f,
                    Damage = 2f,
                    Knockback = 0.6f
                },
                [KonohaReppuu] = new TaijutsuStats
                {
                    ChakraCost = 1.5f,
                    Cooldown = 2f,
                    SlowAmount = 0.6f,
                    SlowSeconds = 2f,
                    FollowUpBonus = 0.5f,
                    FollowUpSeconds = 2f
                },
                [KonohaSenpuu] = new TaijutsuStats
                {
                    ChakraCost = 4f,
                    Cooldown = 4f,
                    Damage = 4f,
                    Radius = 2.5f,
                    Knockback = 0.5f
                },
                [IwakuzuTaigeki] = new TaijutsuStats
                {
                    ChakraCost = 3f,
                    Cooldown = 5f,
                    Damage = 2f,
                    Radius = 3f,
                    SlowAmount = 0.6f,
                    SlowSeconds = 2f
                },
                [Shundou] = new TaijutsuStats
                {
                    ChakraCost = 4f,
                    Cooldown = 3f,
                    Distance = 6f
                },
                [Nageriki] = new TaijutsuStats
                {
                    ChakraCost = 1f,
                    Cooldown = 1f,
                    Damage = 1f
                },
                [Renken] = new TaijutsuStats
                {
                    ChakraCost = 2f,
                    Cooldown = 3f
                },
                [YaseiKuma] = new TaijutsuStats
                {
                    DrainPerSecond = 0.3f,
                    DamageBonus = 0.25f,
                    SpeedBonus = -0.15f
                },
                [Shouja] = new TaijutsuStats
                {
                    DrainPerSecond = 0.3f,
                    SpeedBonus = 0.1f,
                    DamageTakenCut = 0.15f
                },
                [BubunBaika] = new TaijutsuStats
                {
                    ChakraCost = 3f,
                    SatietyCost = 60f,
                    Cooldown = 4f,
                    DamageBonus = 1.5f,
                    Damage = 4f,
                    Knockback = 1.2f
                },
                [Baika] = new TaijutsuStats
                {
                    DrainPerSecond = 0.4f,
                    SatietyPerSecond = 3f,
                    DamageBonus = 0.5f,
                    DamageTakenCut = 0.25f,
                    SpeedBonus = -0.2f
                },
                [NikudanSensha] = new TaijutsuStats
                {
                    ChakraCost = 6f,
                    SatietyCost = 120f,
                    Cooldown = 8f,
                    Distance = 10f,
                    Damage = 8f,
                    Knockback = 1.5f,
                    Radius = 1.5f
                },
                [Juuken] = new TaijutsuStats
                {
                    DrainPerSecond = 0.3f,
                    DamageBonus = 0.15f,
                    ChakraDamage = 1.5f,
                    SlowAmount = 0.3f,
                    SlowSeconds = 1f
                },
                [HakkeKuushou] = new TaijutsuStats
                {
                    ChakraCost = 3f,
                    Cooldown = 3f,
                    Damage = 4f,
                    Knockback = 1.5f,
                    Range = 8f,
                    ChakraDamage = 1f
                },
                [Kaiten] = new TaijutsuStats
                {
                    ChakraCost = 6f,
                    Cooldown = 10f,
                    Damage = 3f,
                    Knockback = 2f,
                    Radius = 3f,
                    Seconds = 1f
                },
                [Rokujuuyon] = new TaijutsuStats
                {
                    ChakraCost = 10f,
                    Cooldown = 30f,
                    Damage = 1f,
                    Hits = 8,
                    ChakraDamage = 1f,
                    Seconds = 4f,
                    Range = 3f,
                    Tenketsu = 64f
                },
                // ---- Hyūga clan techniques. ND20 chakra cost x 1.5; ND20 dice x 0.7 of the average, as for the other jutsu. ----
                [JuukenNidan] = new TaijutsuStats
                {
                    DrainPerSecond = 0.45f,
                    DamageBonus = 0.35f,
                    ChakraDamage = 2f,
                    SlowAmount = 0.35f,
                    SlowSeconds = 1.2f
                },
                [Tenkuushou] = new TaijutsuStats
                {
                    ChakraCost = 3f,
                    Cooldown = 4f,
                    Damage = 5f,
                    Knockback = 2.5f,
                    Range = 8f,
                    ChakraDamage = 1f,
                    SlamDamage = 2f
                },
                [Kuuhekishou] = new TaijutsuStats
                {
                    ChakraCost = 5f,
                    Cooldown = 6f,
                    Damage = 4f,
                    Knockback = 2f,
                    Range = 6f,
                    ConeDegrees = 35f,
                    ChakraDamage = 1f
                },
                [Hyakunijuuhachi] = new TaijutsuStats
                {
                    ChakraCost = 21f,
                    Cooldown = 60f,
                    Damage = 1f,
                    Hits = 16,
                    ChakraDamage = 1f,
                    Seconds = 8f,
                    Range = 3f,
                    Tenketsu = 128f
                },
                [KeiketsuKyuujo] = new TaijutsuStats
                {
                    ChakraCost = 1.5f,
                    Cooldown = 10f,
                    Range = 3f,
                    RegenBonus = 0.5f,
                    Seconds = 300f
                },
                [IgekiHissatsu] = new TaijutsuStats
                {
                    ChakraCost = 6f,
                    Cooldown = 20f,
                    Range = 3f
                },
                [Soushiken] = new TaijutsuStats
                {
                    ChakraCost = 9f,
                    Cooldown = 30f,
                    DamageBonus = 0.5f,
                    ChakraDamage = 2f,
                    Seconds = 15f
                },
                [Tsuuga] = new TaijutsuStats
                {
                    ChakraCost = 3f,
                    Cooldown = 5f,
                    Distance = 8f,
                    Damage = 5f,
                    Knockback = 0.8f,
                    Radius = 1.2f
                }
            };
        }

        public static IEnumerable<JutsuInfo> CatalogEntries() => All.Select(t => new JutsuInfo
        {
            Code = t.Code,
            English = t.English,
            Romaji = t.Romaji,
            Rank = t.Rank,
            Skill = SkillSystem.Taijutsu,
            NeedsSeals = false
        });

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            return All.Select((TaijutsuDef t) => new NinjaAbility
            {
                Code = t.Code,
                Name = t.Romaji + " (" + t.English + ")",
                Skill = SkillSystem.Taijutsu,
                UnlockLevel = t.UnlockLevel,
                Kind = ((t.Kind != TaijutsuKind.Stance) ? AbilityKind.Temporary : AbilityKind.Continuous),
                DefaultSlot = 0,
                Clan = t.Clan,
                Bloodline = t.Bloodline
            });
        }
    }

    /// <summary>
    /// Taijutsu on both sides: stats scaling, using techniques on the server, readied Strikes, stances, and the
    /// damage hook that applies attack and defence bonuses.
    /// </summary>
    public class TaijutsuSystem : ModSystem
    {
        /// <summary>A Strike waiting for the next hit that fits it.</summary>
        private class Readied
        {
            public TaijutsuDef Def;

            public TaijutsuStats Stats;

            public long UntilMs;

            public float Cost;
        }

        /// <summary>What the damage prefix found out about a hit, passed on to the postfix.</summary>
        private class HitState
        {
            public EntityPlayer Attacker;

            public bool Melee;

            public bool Bare;

            public bool Thrown;

            public Readied Strike;

            public TaijutsuStats GentleFist;
        }

        private readonly Dictionary<long, long> kaitenUntilMs = new Dictionary<long, long>();

        public const string ReadiedAttrKey = "shinobiarts:readied";

        private const string HarmonyId = "shinobiarts.taijutsu";

        private const string StanceStatKey = "shinobiarts-stance";

        private const string SlowStatKey = "shinobiarts-slow";

        private static TaijutsuSystem instance;

        [ThreadStatic]
        private static bool ownDamage;

        private ICoreServerAPI sapi;

        private ICoreClientAPI capi;

        private ChakraSystem chakra;

        private SkillSystem skills;

        private ProficiencySystem prof;

        private Harmony harmony;

        private readonly Dictionary<long, Readied> readied = new Dictionary<long, Readied>();

        private readonly Dictionary<string, long> lastUseMs = new Dictionary<string, long>();

        private readonly Dictionary<long, (long attacker, long untilMs, float bonus)> swept = new Dictionary<long, (long, long, float)>();

        private readonly Dictionary<long, long> lastStrikeHitMs = new Dictionary<long, long>();

        private static readonly Dictionary<long, long> lastCombatMs = new Dictionary<long, long>();
        ShinobiConfig Config => chakra.Config;

        /// <summary>Display name of a required jutsu: its romaji, else its English name, else the code.</summary>
        private static string RequiresName(string code)
        {
            JutsuInfo info = JutsuCatalog.Get(code);
            string name;
            if (info != null)
            {
                name = info.Romaji;
                if (name == null)
                {
                    return info.English;
                }
            }
            else
            {
                name = code;
            }
            return name;
        }

        private bool InRevolvingHeaven(EntityPlayer e)
        {
            if (kaitenUntilMs.TryGetValue(e.EntityId, out var untilMs))
            {
                return sapi.World.ElapsedMilliseconds <= untilMs;
            }
            return false;
        }

        /// <summary>Checks before a Hyūga technique is spent: the ones that need a target refuse to start without one in reach.</summary>
        private bool ClanPrecheck(IServerPlayer player, TaijutsuDef t, ToggleAbilityPacket packet)
        {
            if (t.Code == TaijutsuTechniques.KeiketsuKyuujo)
            {
                TaijutsuStats ks = Scaled(Config, player.Entity, t);
                if (ks != null && FindFaced(player.Entity, AimOf(player.Entity, packet), ks.Range, 30f, playersOnly: true) != null)
                {
                    return true;
                }
                player.SendIngameError("shinobiarts-notarget", "Face another player within reach (Needle Point Relief can't be used on yourself).");
                return false;
            }
            if (t.Code != TaijutsuTechniques.HakkeKuushou && t.Code != TaijutsuTechniques.Rokujuuyon && t.Code != TaijutsuTechniques.Tenkuushou && t.Code != TaijutsuTechniques.Hyakunijuuhachi && t.Code != TaijutsuTechniques.IgekiHissatsu)
            {
                return true;
            }
            TaijutsuStats stats = Scaled(Config, player.Entity, t);
            if (stats == null)
            {
                return false;
            }
            bool close = t.Code == TaijutsuTechniques.Rokujuuyon || t.Code == TaijutsuTechniques.Hyakunijuuhachi || t.Code == TaijutsuTechniques.IgekiHissatsu;
            if (FindFaced(player.Entity, AimOf(player.Entity, packet), stats.Range, close ? 30f : 12f) != null)
            {
                return true;
            }
            player.SendIngameError("shinobiarts-notarget", close ? ("Get close to a target first (" + t.English + " needs someone within reach).") : "No one in reach of your palm.");
            return false;
        }

        /// <summary>Aim direction sent by the client with the packet, or the view direction when it has none.</summary>
        private static Vec3d AimOf(EntityPlayer e, ToggleAbilityPacket packet)
        {
            Vec3d aim = ((packet == null) ? new Vec3d() : new Vec3d(packet.DirX, packet.DirY, packet.DirZ));
            if (aim.Length() < 0.5)
            {
                aim = e.Pos.GetViewVector().ToVec3d();
            }
            return aim.Normalize();
        }

        /// <summary>The creature in reach closest to the aim direction, inside the cone and with a clear line of sight.</summary>
        private Entity FindFaced(EntityPlayer e, Vec3d dir, float range, float coneDegrees, bool playersOnly = false)
        {
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            double coneCos = Math.Cos(coneDegrees * GameMath.DEG2RAD);
            Entity result = null;
            double bestCos = -2.0;
            Entity[] candidates = sapi.World.GetEntitiesAround(eye, range + 1f, range + 1f, (Entity x) => x != e && x.Alive && x.IsInteractable && x is EntityAgent && !IsOurs(x) && (!playersOnly || x is EntityPlayer));
            foreach (Entity candidate in candidates)
            {
                Vec3d center = candidate.Pos.XYZ.Add(0.0, (candidate.SelectionBox?.Y2 ?? 1f) / 2f, 0.0);
                Vec3d toCenter = center - eye;
                double distance = toCenter.Length();
                if (!(distance > range + 0.5) && !(distance < 0.01))
                {
                    double cos = (toCenter.X * dir.X + toCenter.Y * dir.Y + toCenter.Z * dir.Z) / distance;
                    // Close targets fill more of the view, so the allowed angle widens to about one block at their distance.
                    double minCos = Math.Min(coneCos, Math.Cos(Math.Atan2(1.0, distance)));
                    if (!(cos < minCos) && !(cos <= bestCos) && ClearLine(eye, center))
                    {
                        result = candidate;
                        bestCos = cos;
                    }
                }
            }
            return result;
        }

        /// <summary>True when no solid, opaque block lies between the two points (sampled every quarter block).</summary>
        private bool ClearLine(Vec3d from, Vec3d to)
        {
            IBlockAccessor blocks = sapi.World.BlockAccessor;
            Vec3d delta = to - from;
            int steps = (int)(delta.Length() * 4.0);
            BlockPos pos = new BlockPos(0);
            for (int i = 1; i < steps; i++)
            {
                double f = (double)i / steps;
                pos.Set((int)Math.Floor(from.X + delta.X * f), (int)Math.Floor(from.Y + delta.Y * f), (int)Math.Floor(from.Z + delta.Z * f));
                Block block = blocks.GetBlock(pos);
                if (block != null && block.Id != 0)
                {
                    Cuboidf[] boxes = block.GetCollisionBoxes(blocks, pos);
                    if (boxes != null && boxes.Length != 0 && block.SideOpaque.Any)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private void ChakraBlueBurst(Vec3d p, int count, float spread = 0.25f)
        {
            sapi.World.SpawnParticles(new SimpleParticleProperties(count, count + 4, ColorUtil.ToRgba(170, 140, 200, 255), p.AddCopy(0f - spread, 0f - spread, 0f - spread), p.AddCopy(spread, spread, spread), new Vec3f(-1.2f, -0.4f, -1.2f), new Vec3f(1.2f, 1.2f, 1.2f), 0.5f, 0f, 0.3f, 0.6f, EnumParticleModel.Quad)
            {
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -150f)
            });
        }

        /// <summary>Chakra hit: drains a player's chakra, or slows a creature (creatures have no chakra).</summary>
        private void ChakraStrike(EntityPlayer from, Entity target, float chakraDamage, float slow, float slowSeconds)
        {
            if (target is EntityPlayer e)
            {
                if (chakraDamage > 0f)
                {
                    chakra.Spend(e, chakraDamage, 0f);
                }
            }
            else if (slow > 0f && slowSeconds > 0f)
            {
                Slow(target, slow, slowSeconds);
            }
        }

        /// <summary>A Gentle Fist hit: chakra damage or slow, plus the Twin Lion Fists bonus when that is active.</summary>
        private void GentleFistHit(EntityPlayer ap, Entity target, TaijutsuStats js)
        {
            float extra = 0f;
            TaijutsuStats lion = TwinLionStats(ap);
            if (lion != null)
            {
                extra = lion.ChakraDamage;
                ChakraBlueBurst(target.Pos.XYZ.AddCopy(0.0, (target.SelectionBox?.Y2 ?? 1f) * 0.6, 0.0), 16, 0.45f);
            }
            ChakraStrike(ap, target, js.ChakraDamage + extra, js.SlowAmount, js.SlowSeconds);
            ChakraBlueBurst(target.Pos.XYZ.AddCopy(0.0, (target.SelectionBox?.Y2 ?? 1f) * 0.6, 0.0), 8);
            prof.Add(ap, TaijutsuTechniques.GentleFistStance(ap) ?? TaijutsuTechniques.Juuken, Config.ProficiencyPerBoltHit * 0.5f);
            if (lion != null)
            {
                prof.Add(ap, TaijutsuTechniques.Soushiken, Config.ProficiencyPerBoltHit * 0.5f);
            }
            skills.AddSkillUse(ap, SkillSystem.Taijutsu, Config.TaijutsuTechniqueHitXp * 0.25f);
        }

        /// <summary>Hakke Kūshō: a chakra palm that hits the faced target at range and pushes it back.</summary>
        private void VacuumPalm(EntityPlayer e, TaijutsuDef t, TaijutsuStats s, ToggleAbilityPacket packet)
        {
            Vec3d aim = AimOf(e, packet);
            Entity target = FindFaced(e, aim, s.Range, 12f);
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            Vec3d end = ((target != null) ? target.Pos.XYZ.Add(0.0, (target.SelectionBox?.Y2 ?? 1f) / 2f, 0.0) : (eye + aim * s.Range));
            int steps = Math.Max(2, (int)(eye.DistanceTo(end) * 2f));
            for (int i = 1; i <= steps; i++)
            {
                ChakraBlueBurst(eye + (end - eye) * ((double)i / steps), 2, 0.15f);
            }
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), e, null, randomizePitch: true, 16f);
            if (target != null)
            {
                Hit(e, target, s.Damage, s.Knockback);
                if (target is not EntityPlayer)
                {
                    Push(e, target, s.Knockback);
                }
                ChakraStrike(e, target, s.ChakraDamage, 0.3f, 1f);
                ImpactPuff(target, 14);
                TechniqueHit(e, t, s.ChakraCost);
            }
        }

        /// <summary>Kaiten: a spinning chakra dome that hits and pushes everything around and deflects projectiles for a while.</summary>
        private void RevolvingHeaven(EntityPlayer e, TaijutsuDef t, TaijutsuStats s)
        {
            long nowMs = sapi.World.ElapsedMilliseconds;
            kaitenUntilMs[e.EntityId] = nowMs + (long)(s.Seconds * 1000f);
            Vec3d center = e.Pos.XYZ;
            for (int i = 0; i < 24; i++)
            {
                double angle = i * Math.PI / 12.0;
                for (int j = 0; j < 3; j++)
                {
                    double ringRadius = s.Radius * 0.7 * Math.Cos(j * 0.5);
                    Vec3d pos = center.AddCopy(Math.Cos(angle) * ringRadius, 0.3 + j * 0.8, Math.Sin(angle) * ringRadius);
                    sapi.World.SpawnParticles(new SimpleParticleProperties(1f, 2f, ColorUtil.ToRgba(150, 170, 210, 255), pos, pos.AddCopy(0.05, 0.05, 0.05), new Vec3f((float)(0.0 - Math.Sin(angle)) * 4f, 0.2f, (float)Math.Cos(angle) * 4f), new Vec3f((float)(0.0 - Math.Sin(angle)) * 5f, 0.5f, (float)Math.Cos(angle) * 5f), 0.7f, 0f, 0.5f, 0.9f, EnumParticleModel.Quad)
                    {
                        OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -120f)
                    });
                }
            }
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), e, null, randomizePitch: true, 20f, 1.2f);
            bool hitAny = false;
            foreach (Entity victim in Victims(e, center, s.Radius, 2.5f).ToList())
            {
                Hit(e, victim, s.Damage, s.Knockback);
                if (victim is not EntityPlayer)
                {
                    Push(e, victim, s.Knockback);
                }
                hitAny = true;
            }
            if (hitAny)
            {
                TechniqueHit(e, t, s.ChakraCost);
            }
            int left = Math.Max(1, (int)(s.Seconds * 10f));
            Deflect(left);
            // Every 100 ms while it lasts: destroys enemy element bolts and reverses other projectiles.
            void Deflect(int ticksLeft)
            {
                if (e.Alive && ticksLeft > 0)
                {
                    foreach (Entity missile in sapi.World.GetEntitiesAround(e.Pos.XYZ.AddCopy(0f, 1f, 0f), s.Radius + 1.5f, s.Radius + 1.5f, (Entity x) => x != e && x.Alive && (x is IProjectile || x is EntityElementBolt)).ToList())
                    {
                        if (missile is EntityElementBolt bolt)
                        {
                            if (bolt.Caster != e)
                            {
                                ChakraBlueBurst(missile.Pos.XYZ, 6);
                                missile.Die(EnumDespawnReason.Removed);
                            }
                        }
                        else if ((missile is not IProjectile projectile || projectile.FiredBy != e) && !(missile.Pos.Motion.LengthSq() < 0.0025))
                        {
                            missile.Pos.Motion.Mul(-0.35);
                            ChakraBlueBurst(missile.Pos.XYZ, 6);
                        }
                    }
                    sapi.Event.RegisterCallback((float _) =>
                    {
                        Deflect(ticksLeft - 1);
                    }, 100);
                }
            }
        }

        /// <summary>Hakke Rokujūyon Shō (and 128 Palms): a chain of palm strikes, then the target's chakra points close.</summary>
        private void SixtyFourPalms(EntityPlayer e, TaijutsuDef t, TaijutsuStats s, ToggleAbilityPacket packet)
        {
            Entity v = FindFaced(e, AimOf(e, packet), s.Range, 30f);
            int hits;
            if (v != null)
            {
                hits = Math.Max(1, s.Hits);
                sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), e, null, randomizePitch: true, 16f);
                Strike(1);
            }
            void Strike(int n)
            {
                if (e.Alive && v.Alive && !(e.Pos.XYZ.DistanceTo(v.Pos.XYZ) > s.Range + 2.5))
                {
                    Hit(e, v, s.Damage, 0.05f);
                    ChakraStrike(e, v, s.ChakraDamage, 0f, 0f);
                    ChakraBlueBurst(v.Pos.XYZ.Add(0.0, (v.SelectionBox?.Y2 ?? 1f) * 0.6, 0.0), 5);
                    if (n % 2 == 0)
                    {
                        sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/block/rock-hit-pickaxe"), v, null, randomizePitch: true, 12f, 0.4f);
                    }
                    if (n < hits)
                    {
                        sapi.Event.RegisterCallback((float _) =>
                        {
                            Strike(n + 1);
                        }, (t.Code == TaijutsuTechniques.Hyakunijuuhachi) ? 80 : 120);
                    }
                    else
                    {
                        if (v is EntityPlayer targetPlayer)
                        {
                            sapi.ModLoader.GetModSystem<ClanJutsuSystem>().SealChakra(targetPlayer, s.Seconds, t.English + " closed your chakra points! You can't use jutsu for a while.", closeToggles: true);
                        }
                        else
                        {
                            Push(e, v, 1.2f);
                            sapi.ModLoader.GetModSystem<GenjutsuSystem>().Stun(v, s.Seconds, e);
                        }
                        AddTenketsu(v, s.Tenketsu);
                        ImpactPuff(v, 25);
                        TechniqueHit(e, t, s.ChakraCost);
                    }
                }
            }
        }

        // ================= Hyūga clan techniques =================

        private readonly Dictionary<long, long> twinLionUntilMs = new Dictionary<long, long>();

        /// <summary>Tenketsu damage per entity (ND20): amount and when it heals. Only Igeki Hissatsu reads it.</summary>
        private readonly Dictionary<long, (float amount, long untilMs)> tenketsu = new Dictionary<long, (float, long)>();

        /// <summary>Needle Point Relief: (regen bonus, until) per player.</summary>
        private static readonly Dictionary<long, (float bonus, long untilMs)> keiketsu = new Dictionary<long, (float, long)>();

        /// <summary>Chakra regeneration multiplier from Needle Point Relief (applies while resting: meditating).</summary>
        public static float KeiketsuRegenMul(Entity e, bool meditating)
        {
            TaijutsuSystem t = instance;
            if (!meditating || e == null || t?.sapi == null || !keiketsu.TryGetValue(e.EntityId, out var v))
            {
                return 1f;
            }
            if (t.sapi.World.ElapsedMilliseconds > v.untilMs)
            {
                keiketsu.Remove(e.EntityId);
                return 1f;
            }
            return 1f + v.bonus;
        }

        /// <summary>Seconds of Needle Point Relief left on a player (admin/test).</summary>
        public static float KeiketsuSecondsLeft(Entity e)
        {
            TaijutsuSystem t = instance;
            if (e == null || t?.sapi == null || !keiketsu.TryGetValue(e.EntityId, out var v)) return 0f;
            return Math.Max(0f, (v.untilMs - t.sapi.World.ElapsedMilliseconds) / 1000f);
        }

        private TaijutsuStats TwinLionStats(EntityPlayer e)
        {
            if (e == null || !twinLionUntilMs.TryGetValue(e.EntityId, out var until))
            {
                return null;
            }
            if (sapi.World.ElapsedMilliseconds > until)
            {
                twinLionUntilMs.Remove(e.EntityId);
                return null;
            }
            return Scaled(Config, e, TaijutsuTechniques.Get(TaijutsuTechniques.Soushiken));
        }

        /// <summary>Current tenketsu damage of an entity (0 once it has healed).</summary>
        public float Tenketsu(Entity e)
        {
            if (e == null || !tenketsu.TryGetValue(e.EntityId, out var v))
            {
                return 0f;
            }
            if (sapi.World.ElapsedMilliseconds > v.untilMs)
            {
                tenketsu.Remove(e.EntityId);
                return 0f;
            }
            return v.amount;
        }

        /// <summary>Adds tenketsu damage and restarts its heal timer.</summary>
        public void AddTenketsu(Entity e, float amount)
        {
            if (e == null || amount <= 0f)
            {
                return;
            }
            float now = Tenketsu(e) + amount;
            tenketsu[e.EntityId] = (now, sapi.World.ElapsedMilliseconds + (long)(Math.Max(1f, Config.TenketsuHealSeconds) * 1000f));
        }

        /// <summary>Admin/test: set an entity's tenketsu damage.</summary>
        public void SetTenketsu(Entity e, float amount)
        {
            if (e == null) return;
            if (amount <= 0f) { tenketsu.Remove(e.EntityId); return; }
            tenketsu[e.EntityId] = (amount, sapi.World.ElapsedMilliseconds + (long)(Math.Max(1f, Config.TenketsuHealSeconds) * 1000f));
        }

        /// <summary>
        /// ND20 Redux v1.30 p314 Igeki Hissatsu table: ND20 cost, damage dice (d6), chakra coils damage (average) by
        /// the target's tenketsu damage. Damage = dice x 3.5 x 0.7 like the other jutsu. The 361+ row (save vs death)
        /// is left out: the mod has no saves, so it stays at the 360 row.
        /// </summary>
        public static (float Cost, int Dice, float Coils, bool Nonlethal) IgekiRow(float tenketsuDamage)
        {
            if (tenketsuDamage <= 9f) return (4f, 3, 0f, true);
            if (tenketsuDamage <= 50f) return (12f, 7, 3.5f, false);
            if (tenketsuDamage <= 99f) return (14f, 9, 4.5f, false);
            if (tenketsuDamage <= 199f) return (16f, 12, 5.5f, false);
            if (tenketsuDamage <= 359f) return (18f, 15, 6.5f, false);
            return (20f, 20, 13.5f, false);
        }

        /// <summary>Hakke Tenkūshō: a stronger Vacuum Palm; if the throw is cut short by a wall, extra damage.</summary>
        private void HeavenlyVoidPalm(EntityPlayer e, TaijutsuDef t, TaijutsuStats s, ToggleAbilityPacket packet)
        {
            Vec3d dir = AimOf(e, packet);
            Entity target = FindFaced(e, dir, s.Range, 12f);
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            Vec3d end = (target != null) ? target.Pos.XYZ.Add(0.0, (target.SelectionBox?.Y2 ?? 1f) / 2f, 0.0) : (eye + dir * s.Range);
            int n = Math.Max(2, (int)(eye.DistanceTo(end) * 3f));
            for (int i = 1; i <= n; i++)
            {
                ChakraBlueBurst(eye + (end - eye) * ((double)i / n), 3, 0.3f);
            }
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), e, null, randomizePitch: true, 20f, 1.1f);
            if (target == null)
            {
                return;
            }
            Hit(e, target, s.Damage, s.Knockback);
            if (target is not EntityPlayer)
            {
                Push(e, target, s.Knockback);
            }
            ChakraStrike(e, target, s.ChakraDamage, 0.3f, 1f);
            ImpactPuff(target, 20);
            TechniqueHit(e, t, s.ChakraCost);
            // ND20: 1d4 per 10 ft of knockback cut short by an object. Checked a moment later: a target that hit a wall.
            Entity v = target;
            float slam = s.SlamDamage;
            sapi.Event.RegisterCallback((float _) =>
            {
                if (v.Alive && slam > 0f && v.CollidedHorizontally)
                {
                    Hit(e, v, slam, 0f);
                    ImpactPuff(v, 18);
                    sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/block/rock-hit-pickaxe"), v, null, randomizePitch: true, 16f, 0.8f);
                }
            }, 250);
        }

        /// <summary>Hakke Kūhekishō: a wide wall of vacuum pressure that hits everything in a cone in front of you.</summary>
        private void VacuumWallPalm(EntityPlayer e, TaijutsuDef t, TaijutsuStats s, ToggleAbilityPacket packet)
        {
            Vec3d dir = AimOf(e, packet);
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            double cosHalf = Math.Cos(GameMath.Clamp(s.ConeDegrees, 5f, 80f) * GameMath.DEG2RAD);
            float speed = Math.Max(6f, s.Range * 3f);
            float spread = (float)Math.Tan(GameMath.Clamp(s.ConeDegrees, 5f, 80f) * GameMath.DEG2RAD) * speed;
            Vec3d start = eye + dir * 0.6;
            sapi.World.SpawnParticles(new SimpleParticleProperties(70f, 90f, ColorUtil.ToRgba(150, 170, 210, 255), start.AddCopy(-0.2, -0.2, -0.2), start.AddCopy(0.2, 0.2, 0.2), new Vec3f((float)(dir.X * speed) - spread, (float)(dir.Y * speed) - spread, (float)(dir.Z * speed) - spread), new Vec3f((float)(dir.X * speed) + spread, (float)(dir.Y * speed) + spread, (float)(dir.Z * speed) + spread), 0.3f, 0f, 0.4f, 0.9f, EnumParticleModel.Quad)
            {
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -200f),
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1.2f)
            });
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), e, null, randomizePitch: true, 24f, 1.2f);
            bool any = false;
            foreach (Entity v in sapi.World.GetEntitiesAround(eye, s.Range + 1f, s.Range + 1f, (Entity x) => x != e && x.Alive && x.IsInteractable && x is EntityAgent && !IsOurs(x)).ToList())
            {
                Vec3d mid = v.Pos.XYZ.Add(0.0, (v.SelectionBox?.Y2 ?? 1f) / 2f, 0.0);
                Vec3d to = mid - eye;
                double dist = to.Length();
                if (dist > s.Range + 0.5 || dist < 0.01 || (to.X * dir.X + to.Y * dir.Y + to.Z * dir.Z) / dist < cosHalf || !ClearLine(eye, mid))
                {
                    continue;
                }
                Hit(e, v, s.Damage, s.Knockback);
                if (v is not EntityPlayer)
                {
                    Push(e, v, s.Knockback);
                }
                ChakraStrike(e, v, s.ChakraDamage, 0.3f, 1f);
                ImpactPuff(v, 12);
                any = true;
            }
            if (any)
            {
                TechniqueHit(e, t, s.ChakraCost);
            }
        }

        /// <summary>Keiketsu Kyūjo: open a pressure point on another player; their chakra comes back faster while they rest.</summary>
        private void NeedlePointRelief(EntityPlayer e, TaijutsuDef t, TaijutsuStats s, ToggleAbilityPacket packet)
        {
            if (FindFaced(e, AimOf(e, packet), s.Range, 30f, playersOnly: true) is not EntityPlayer v)
            {
                return;
            }
            keiketsu[v.EntityId] = (s.RegenBonus, sapi.World.ElapsedMilliseconds + (long)(s.Seconds * 1000f));
            ChakraBlueBurst(v.Pos.XYZ.AddCopy(0.0, 1.2, 0.0), 12);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), v, null, randomizePitch: true, 8f, 0.5f);
            (v.Player as IServerPlayer)?.SendMessage(GlobalConstants.CurrentChatGroup, $"{e.Player?.PlayerName ?? "A Hyūga"} released a pressure point: your chakra comes back {Math.Round(s.RegenBonus * 100f)}% faster while you meditate, for {Math.Round(s.Seconds / 60f, 1)} min.", EnumChatType.Notification);
            TechniqueHit(e, t, s.ChakraCost);
        }

        /// <summary>Igeki Hissatsu: one palm that blasts chakra through the target's damaged tenketsu (ND20 table).</summary>
        private void OneHitKill(EntityPlayer e, TaijutsuDef t, TaijutsuStats s, ToggleAbilityPacket packet)
        {
            Entity v = FindFaced(e, AimOf(e, packet), s.Range, 30f);
            if (v == null)
            {
                return;
            }
            float tk = Tenketsu(v);
            var row = IgekiRow(tk);
            float dmg = row.Dice * 3.5f * 0.7f;
            if (row.Nonlethal && v.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>() is Vintagestory.GameContent.EntityBehaviorHealth hb)
            {
                dmg = Math.Min(dmg, Math.Max(0f, hb.Health - 1f));
            }
            if (dmg > 0f)
            {
                Hit(e, v, dmg, 0.6f);
            }
            if (row.Coils > 0f && v is EntityPlayer vp)
            {
                chakra.Spend(vp, row.Coils, 0f);
            }
            else if (row.Coils > 0f)
            {
                Slow(v, 0.5f, 2f);
            }
            // The chakra blasts the tenketsu open: 4d8 (18) tenketsu damage healed.
            SetTenketsu(v, tk - 18f);
            Vec3d p = v.Pos.XYZ.AddCopy(0.0, (v.SelectionBox?.Y2 ?? 1f) * 0.6, 0.0);
            ChakraBlueBurst(p, 20 + row.Dice * 3, 0.5f);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/smallexplosion"), v, null, randomizePitch: true, 16f, 0.5f);
            TechniqueHit(e, t, s.ChakraCost);
        }

        /// <summary>Jūho Sōshiken: chakra lion heads cover both fists for a while; Gentle Fist palms hit harder and drain more chakra.</summary>
        private void TwinLionFists(EntityPlayer e, TaijutsuDef t, TaijutsuStats s)
        {
            twinLionUntilMs[e.EntityId] = sapi.World.ElapsedMilliseconds + (long)(s.Seconds * 1000f);
            Vec3d p = e.Pos.XYZ.AddCopy(0.0, 1.1, 0.0);
            sapi.World.SpawnParticles(new SimpleParticleProperties(60f, 80f, ColorUtil.ToRgba(200, 255, 170, 120), p.AddCopy(-0.6, -0.3, -0.6), p.AddCopy(0.6, 0.5, 0.6), new Vec3f(-0.6f, 0.2f, -0.6f), new Vec3f(0.6f, 1.2f, 0.6f), 0.8f, -0.02f, 0.4f, 0.9f, EnumParticleModel.Quad)
            {
                VertexFlags = 160,
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -100f)
            });
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), e, null, randomizePitch: true, 16f, 0.7f);
            if (e.Player is IServerPlayer sp)
            {
                sapi.SendIngameDiscovery(sp, "shinobiarts-twinlion", $"Twin Lion Fists: your Gentle Fist palms hit harder for {N0(s.Seconds)} s");
            }
            // Lion glow on the hands while it lasts.
            long until = twinLionUntilMs[e.EntityId];
            void Glow(float _)
            {
                if (!e.Alive || sapi.World.ElapsedMilliseconds > until) return;
                Vec3d h = e.Pos.XYZ.AddCopy(0.0, 1.0, 0.0) + e.Pos.GetViewVector().ToVec3d().Mul(0.4);
                sapi.World.SpawnParticles(new SimpleParticleProperties(4f, 6f, ColorUtil.ToRgba(190, 255, 160, 110), h.AddCopy(-0.35, -0.15, -0.35), h.AddCopy(0.35, 0.15, 0.35), new Vec3f(-0.1f, 0.1f, -0.1f), new Vec3f(0.1f, 0.4f, 0.1f), 0.4f, 0f, 0.3f, 0.6f, EnumParticleModel.Quad)
                {
                    VertexFlags = 160,
                    OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -150f)
                });
                sapi.Event.RegisterCallback(Glow, 250);
            }
            Glow(0f);
        }

        private static string N0(float v) => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Tsūga: a spinning drill dash to the target point that hits everything along the way once.</summary>
        private void PassingFang(EntityPlayer e, TaijutsuDef t, TaijutsuStats s, Vec3d to)
        {
            Vec3d start = e.Pos.XYZ;
            double distance = start.DistanceTo(to);
            int steps = Math.Max(2, (int)(distance * 3.0));
            HashSet<long> hitIds = new HashSet<long>();
            bool hitAny = false;
            for (int i = 0; i <= steps; i++)
            {
                Vec3d pos = start + (to - start) * ((double)i / steps);
                double spin = i * 1.3;
                Vec3d spiral = pos.AddCopy(Math.Cos(spin) * 0.6, 0.9 + Math.Sin(spin) * 0.6, Math.Sin(spin) * 0.6);
                sapi.World.SpawnParticles(new SimpleParticleProperties(3f, 5f, ColorUtil.ToRgba(190, 150, 120, 95), spiral.AddCopy(-0.2, -0.2, -0.2), spiral.AddCopy(0.2, 0.2, 0.2), new Vec3f(-0.8f, -0.3f, -0.8f), new Vec3f(0.8f, 0.8f, 0.8f), 0.5f, 0.2f, 0.4f, 0.9f, EnumParticleModel.Quad)
                {
                    OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -100f)
                });
                foreach (Entity victim in Victims(e, pos, s.Radius, 2.5f).ToList())
                {
                    if (hitIds.Add(victim.EntityId))
                    {
                        float dmg = s.Damage + ClanJutsu.ClawDamage(Config, e);
                        Hit(e, victim, dmg, s.Knockback);
                        if (victim is not EntityPlayer)
                        {
                            Push(e, victim, s.Knockback);
                        }
                        ImpactPuff(victim, 12);
                        hitAny = true;
                    }
                }
            }
            e.TeleportToDouble(to.X, to.Y, to.Z);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), to.X, to.Y, to.Z, null, randomizePitch: true, 20f, 0.8f);
            if (hitAny)
            {
                TechniqueHit(e, t, s.ChakraCost);
            }
        }

        public override double ExecuteOrder() => 0.085;

        public override void Start(ICoreAPI api)
        {
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            prof = api.ModLoader.GetModSystem<ProficiencySystem>();
        }

        // ================= Numbers (both sides) =================

        public static TaijutsuStats BaseStats(ShinobiConfig cfg, string code)
            => cfg.Taijutsu != null && cfg.Taijutsu.TryGetValue(code, out var s) && s != null ? s : null;

        /// <summary>A technique's numbers for this player: base config scaled by proficiency and perks. Null when the config has none.</summary>
        public static TaijutsuStats Scaled(ShinobiConfig cfg, Entity e, TaijutsuDef t)
        {
            TaijutsuStats baseStats = BaseStats(cfg, t.Code);
            if (baseStats == null)
            {
                return null;
            }
            TaijutsuStats stats = baseStats.Clone();
            float power = ProficiencySystem.Power(e, t.Code);
            // Heavy Hands plus the descriptor perks ([Punch], [Kick], [Armed]); Follow-Through plus Whirlwind Legs.
            float heavyHands = JutsuMods.DamageMul(e, t.Code);
            float followThrough = JutsuMods.KnockbackMul(e, t.Code);
            stats.ChakraCost *= ProficiencySystem.CostMul(e, t.Code) * PerkSystem.BranchCostMul(e, SkillSystem.Taijutsu);
            stats.SatietyCost *= ProficiencySystem.CostMul(e, t.Code);
            stats.SatietyPerSecond *= ProficiencySystem.CostMul(e, t.Code);
            stats.DrainPerSecond *= ProficiencySystem.CostMul(e, t.Code) * PerkSystem.BranchCostMul(e, SkillSystem.Taijutsu) * Math.Max(0f, 1f - 0.2f * PerkSystem.GetRank(e, PerkSystem.SteadyStance));
            stats.Cooldown *= Math.Max(0.2f, 2f - power);
            stats.Knockback *= followThrough;
            switch (t.Kind)
            {
                case TaijutsuKind.Strike:
                case TaijutsuKind.Instant:
                    stats.DamageBonus *= power * heavyHands;
                    stats.Damage *= power * heavyHands;
                    stats.SlowSeconds *= power;
                    stats.FollowUpBonus *= power;
                    stats.Distance *= (0.5f + 0.5f * power) * (1f + 0.1f * PerkSystem.GetRank(e, PerkSystem.FleetFoot));
                    stats.ChakraDamage *= power;
                    stats.Seconds *= power;
                    stats.Range *= 0.75f + 0.25f * power;
                    break;
                case TaijutsuKind.Stance:
                    stats.DamageBonus *= power;
                    stats.ChakraDamage *= power;
                    if (stats.SpeedBonus > 0f)
                    {
                        stats.SpeedBonus *= power;
                    }
                    stats.DamageTakenCut = Math.Min(0.6f, stats.DamageTakenCut * power);
                    break;
            }
            return stats;
        }

        /// <summary>Satiety per second a stance burns (Akimichi Multi-Size), 0 for the rest.</summary>
        public static float StanceSatietyDrain(ShinobiConfig cfg, Entity e, string code)
        {
            var t = TaijutsuTechniques.Get(code);
            return t == null ? 0f : Scaled(cfg, e, t)?.SatietyPerSecond ?? 0f;
        }

        /// <summary>Chakra per second a stance drains for this player.</summary>
        public static float StanceDrain(ShinobiConfig cfg, Entity e, string code)
        {
            var t = TaijutsuTechniques.Get(code);
            return t == null ? 0f : Scaled(cfg, e, t)?.DrainPerSecond ?? 0f;
        }

        /// <summary>Extra bare-fist damage from Taijutsu level and Hardened Fists.</summary>
        public static float BareFistBonus(ShinobiConfig cfg, Entity e)
            => cfg.BareFistDamagePerLevel * SkillSystem.GetLevel(e, SkillSystem.Taijutsu)
               + PerkSystem.HardenedFistsDamage * PerkSystem.GetRank(e, PerkSystem.HardenedFists);

        /// <summary>True when the right hand holds nothing (or the entity has no hands).</summary>
        private static bool BareHanded(Entity e)
        {
            EntityAgent agent = e as EntityAgent;
            if (agent == null)
            {
                return true;
            }
            return agent.RightHandItemSlot?.Empty != false;
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            instance = this;
            MethodInfo receiveDamage = AccessTools.Method(typeof(Entity), "ReceiveDamage", new Type[2]
            {
                typeof(DamageSource),
                typeof(float)
            });
            if (receiveDamage == null)
            {
                api.Logger.Error("[shinobiarts] Could not find Entity.ReceiveDamage; Taijutsu Strikes won't trigger.");
            }
            else
            {
                harmony = new Harmony(HarmonyId);
                harmony.Patch(receiveDamage, new HarmonyMethod(typeof(TaijutsuSystem), "DamagePrefix"), new HarmonyMethod(typeof(TaijutsuSystem), "DamagePostfix"));
            }
            api.Event.RegisterGameTickListener(ServerTick, 500);
            api.Event.PlayerDeath += (IServerPlayer p, DamageSource ds) =>
            {
                ClearReadied(p.Entity);
            };
            api.Event.PlayerDisconnect += (IServerPlayer p) =>
            {
                if (p.Entity != null)
                {
                    readied.Remove(p.Entity.EntityId);
                    lastStrikeHitMs.Remove(p.Entity.EntityId);
                    twinLionUntilMs.Remove(p.Entity.EntityId);
                    lastCombatMs.Remove(p.Entity.EntityId);
                }
            };
        }

        public override void Dispose()
        {
            harmony?.UnpatchAll(HarmonyId);
            if (instance == this) instance = null;
        }

        /// <summary>
        /// Server: a player used a taijutsu. Checks cooldown, requirements, hands, room, satiety and chakra, then runs
        /// instant techniques at once or readies a Strike for the next melee hit.
        /// </summary>
        public void Use(IServerPlayer player, TaijutsuDef t, ToggleAbilityPacket packet)
        {
            EntityPlayer entity = player.Entity;
            TaijutsuStats stats = Scaled(Config, entity, t);
            if (stats == null)
            {
                sapi.Logger.Warning("[shinobiarts] No tuning for {0} in config", t.Code);
                return;
            }
            long nowMs = sapi.World.ElapsedMilliseconds;
            string key = player.PlayerUID + "/" + t.Code;
            if (!TestMode.On(entity) && lastUseMs.TryGetValue(key, out var lastMs) && nowMs - lastMs < stats.Cooldown * 1000f)
            {
                player.SendIngameError("shinobiarts-cooldown", t.English + " is not ready yet.");
            }
            else if (t.Requires != null && !(t.Requires == TaijutsuTechniques.Juuken ? TaijutsuTechniques.GentleFistOn(entity) : AbilitySystem.IsActive(entity, t.Requires)))
            {
                player.SendIngameError("shinobiarts-requires", t.English + " needs " + RequiresName(t.Requires) + " active first.");
            }
            else
            {
                if (!ClanPrecheck(player, t, packet))
                {
                    return;
                }
                if (t.Code == TaijutsuTechniques.IgekiHissatsu)
                {
                    // ND20: the cost depends on how much tenketsu damage the target carries.
                    Entity it = FindFaced(entity, AimOf(entity, packet), stats.Range, 30f);
                    var row = IgekiRow(Tenketsu(it));
                    stats.ChakraCost = row.Cost * 1.5f * ProficiencySystem.CostMul(entity, t.Code) * PerkSystem.BranchCostMul(entity, SkillSystem.Taijutsu);
                }
                if (t.BareHandsOnly && !BareHanded(entity))
                {
                    player.SendIngameError("shinobiarts-barehands", t.English + " needs empty hands.");
                    return;
                }
                Vec3d dir = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
                if (dir.Length() < 0.5)
                {
                    dir = entity.Pos.GetViewVector().ToVec3d();
                }
                dir.Normalize();
                Vec3d dashTo = null;
                if (t.Code == TaijutsuTechniques.Shundou || t.Code == TaijutsuTechniques.NikudanSensha || t.Code == TaijutsuTechniques.Tsuuga)
                {
                    dashTo = DashTarget(entity, dir, stats.Distance);
                    if (dashTo == null)
                    {
                        player.SendIngameError("shinobiarts-noroom", "No room to dash that way.");
                        return;
                    }
                }
                if (t.Code == TaijutsuTechniques.Renken && CountShuriken(player) == 0)
                {
                    player.SendIngameError("shinobiarts-noshuriken", "You have no shuriken to throw.");
                    return;
                }
                if (t.Code == TaijutsuTechniques.IwakuzuTaigeki && !entity.OnGround)
                {
                    player.SendIngameError("shinobiarts-noground", "You need to be on the ground.");
                    return;
                }
                if (!SatietyCost.Has(entity, stats.SatietyCost))
                {
                    player.SendIngameError("shinobiarts-hungry", $"Too hungry for {t.English}: it needs {stats.SatietyCost:0} satiety.");
                    return;
                }
                if (!chakra.TrySpendExact(entity, stats.ChakraCost, Config.BoltChakraGrowth))
                {
                    player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                    return;
                }
                SatietyCost.TrySpend(entity, stats.SatietyCost);
                lastUseMs[key] = nowMs;
                JutsuCooldowns.Start(player, t.Code, stats.Cooldown);
                skills.AddSkillUse(entity, SkillSystem.Taijutsu, Config.TaijutsuUseXp);
                prof.Add(entity, t.Code, Config.ProficiencyPerBoltCast);
                switch (t.Code)
                {
                    case TaijutsuTechniques.KonohaSenpuu:
                        SpinningKick(entity, t, stats);
                        return;
                    case TaijutsuTechniques.IwakuzuTaigeki:
                        GroundStrike(entity, t, stats);
                        return;
                    case TaijutsuTechniques.Shundou:
                        Dash(entity, dashTo);
                        return;
                    case TaijutsuTechniques.NikudanSensha:
                        HumanBulletTank(entity, t, stats, dashTo);
                        return;
                    case TaijutsuTechniques.Renken:
                        Barrage(player, t);
                        return;
                    case TaijutsuTechniques.Tsuuga:
                        PassingFang(entity, t, stats, dashTo);
                        return;
                    case TaijutsuTechniques.HakkeKuushou:
                        VacuumPalm(entity, t, stats, packet);
                        return;
                    case TaijutsuTechniques.Kaiten:
                        RevolvingHeaven(entity, t, stats);
                        return;
                    case TaijutsuTechniques.Rokujuuyon:
                    case TaijutsuTechniques.Hyakunijuuhachi:
                        SixtyFourPalms(entity, t, stats, packet);
                        return;
                    case TaijutsuTechniques.Tenkuushou:
                        HeavenlyVoidPalm(entity, t, stats, packet);
                        return;
                    case TaijutsuTechniques.Kuuhekishou:
                        VacuumWallPalm(entity, t, stats, packet);
                        return;
                    case TaijutsuTechniques.KeiketsuKyuujo:
                        NeedlePointRelief(entity, t, stats, packet);
                        return;
                    case TaijutsuTechniques.IgekiHissatsu:
                        OneHitKill(entity, t, stats, packet);
                        return;
                    case TaijutsuTechniques.Soushiken:
                        TwinLionFists(entity, t, stats);
                        return;
                }
                readied[entity.EntityId] = new Readied
                {
                    Def = t,
                    Stats = stats,
                    Cost = stats.ChakraCost,
                    UntilMs = nowMs + (long)(Config.StrikeReadySeconds * 1000f)
                };
                entity.WatchedAttributes.SetString(ReadiedAttrKey, t.Code);
                sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), entity, null, randomizePitch: true, 8f, 0.4f);
            }
        }

        /// <summary>Server (admin): drops a readied Strike and forgets this player's cooldowns.</summary>
        public void AdminClear(IServerPlayer player)
        {
            ClearReadied(player.Entity);
            string prefix = player.PlayerUID + "/";
            foreach (var k in lastUseMs.Keys.Where(k => k.StartsWith(prefix)).ToList()) lastUseMs.Remove(k);
        }

        void ClearReadied(Entity e)
        {
            if (e == null) return;
            readied.Remove(e.EntityId);
            if (e.WatchedAttributes.GetString(ReadiedAttrKey, "") != "") e.WatchedAttributes.SetString(ReadiedAttrKey, "");
        }

        /// <summary>Every half second: expires readied Strikes and sweeps, ends Gentle Fist without Byakugan, and applies stance walk speed.</summary>
        private void ServerTick(float dt)
        {
            long now = sapi.World.ElapsedMilliseconds;
            if (readied.Count > 0)
            {
                foreach (long entityId in (from kv in readied
                                           where now > kv.Value.UntilMs
                                           select kv.Key).ToList())
                {
                    Entity owner = sapi.World.GetEntityById(entityId);
                    ClearReadied(owner);
                    readied.Remove(entityId);
                    ((owner as EntityPlayer)?.Player as IServerPlayer)?.SendIngameError("shinobiarts-strikefaded", "Your readied strike faded.");
                }
            }
            if (swept.Count > 0)
            {
                foreach (long targetId in (from kv in swept
                                           where now > kv.Value.untilMs
                                           select kv.Key).ToList())
                {
                    swept.Remove(targetId);
                }
            }
            IPlayer[] players = sapi.World.AllOnlinePlayers;
            foreach (IPlayer player in players)
            {
                EntityPlayer entity = player.Entity;
                if (entity == null)
                {
                    continue;
                }
                string gentle = TaijutsuTechniques.GentleFistStance(entity);
                if (gentle != null && !AbilitySystem.IsActive(entity, VisionJutsu.Byakugan))
                {
                    sapi.ModLoader.GetModSystem<AbilitySystem>().Deactivate(entity, gentle);
                    (player as IServerPlayer)?.SendIngameError("shinobiarts-juuken", "Gentle Fist needs your Byakugan; the stance ends.");
                }
                float speedBonus = 0f;
                if (entity.Alive)
                {
                    foreach (TaijutsuDef stance in TaijutsuTechniques.Stances)
                    {
                        if (AbilitySystem.IsActive(entity, stance.Code))
                        {
                            speedBonus += Scaled(Config, entity, stance)?.SpeedBonus ?? 0f;
                        }
                    }
                }
                EntityFloatStats walkSpeed = entity.Stats.Find("walkspeed");
                // Only touch the stat when the stance bonus changed.
                if (!(Math.Abs(((walkSpeed != null && walkSpeed.ValuesByKey.TryGetValue(StanceStatKey, out var current)) ? current.Value : 0f) - speedBonus) < 0.001f))
                {
                    if (speedBonus != 0f)
                    {
                        entity.Stats.Set("walkspeed", StanceStatKey, speedBonus);
                    }
                    else
                    {
                        entity.Stats.Remove("walkspeed", StanceStatKey);
                    }
                }
            }
        }

        static string ActiveStance(Entity e)
        {
            foreach (var st in TaijutsuTechniques.Stances) if (AbilitySystem.IsActive(e, st.Code)) return st.Code;
            return null;
        }

        /// <summary>Slots holding shuriken: the right hand first, then hotbar and backpack.</summary>
        private static IEnumerable<ItemSlot> ShurikenSlots(IServerPlayer player)
        {
            EntityPlayer e = player.Entity;
            if (e.RightHandItemSlot?.Itemstack?.Collectible is ItemNinjaTool { Kind: "shuriken" })
            {
                yield return e.RightHandItemSlot;
            }
            string[] inventoryNames = new[] { "hotbar", "backpack" };
            foreach (string inventoryClassName in inventoryNames)
            {
                IInventory inventory = player.InventoryManager?.GetOwnInventory(inventoryClassName);
                if (inventory == null)
                {
                    continue;
                }
                foreach (ItemSlot slot in inventory)
                {
                    if (slot != e.RightHandItemSlot && slot?.Itemstack?.Collectible is ItemNinjaTool { Kind: "shuriken" })
                    {
                        yield return slot;
                    }
                }
            }
        }

        static int CountShuriken(IServerPlayer player) => ShurikenSlots(player).Sum(s => s.StackSize);

        /// <summary>Shurikenjutsu: Renken (Barrage): a fan of shuriken from your inventory, 1 plus 1 per tier, up to 5.</summary>
        void Barrage(IServerPlayer player, TaijutsuDef t)
        {
            var e = player.Entity;
            int want = Math.Min(TaijutsuTechniques.RenkenMaxShuriken, 1 + ProficiencySystem.GetTier(e, t.Code));
            var stacks = new List<ItemStack>();
            foreach (var slot in ShurikenSlots(player).ToList())
            {
                while (stacks.Count < want && !slot.Empty) stacks.Add(slot.TakeOut(1));
                slot.MarkDirty();
                if (stacks.Count >= want) break;
            }
            float spread = 6f; // degrees between shuriken
            for (int i = 0; i < stacks.Count; i++)
            {
                float yaw = (i - (stacks.Count - 1) / 2f) * spread;
                (stacks[i].Collectible as ItemNinjaTool)?.ThrowStack(stacks[i], e, yaw);
            }
            sapi.World.PlaySoundAt(new AssetLocation("game:sounds/player/throw"), e, null, true, 12);
            e.StartAnimation("throw");
        }

        /// <summary>True when the damage comes from a thrown ninja tool (shuriken, kunai).</summary>
        private static bool IsThrownTool(DamageSource src)
        {
            if (src.SourceEntity is IProjectile { ProjectileStack: var stack })
            {
                return stack?.Collectible is ItemNinjaTool;
            }
            return false;
        }

        static bool IsOurs(Entity e) => e?.Code?.Domain == "shinobiarts";

        /// <summary>Server: whether this player hit something or was hit within the last few seconds.</summary>
        public static bool InCombat(Entity e)
        {
            var self = instance;
            if (e == null || self?.sapi == null || !lastCombatMs.TryGetValue(e.EntityId, out long t)) return false;
            return self.sapi.World.ElapsedMilliseconds - t < (long)(self.Config.StanceInCombatSeconds * 1000);
        }

        /// <summary>
        /// Harmony prefix on Entity.ReceiveDamage: applies the damage multipliers of other systems, then the victim's
        /// defences and the attacker's taijutsu. The hit state goes to the postfix.
        /// </summary>
        private static void DamagePrefix(Entity __instance, DamageSource __0, ref float __1, out HitState __state)
        {
            __state = null;
            TaijutsuSystem self = instance;
            if (self == null || __0 == null || __1 <= 0f || __0.Type == EnumDamageType.Heal || !__instance.Alive)
            {
                return;
            }
            try
            {
                Entity attacker = __0.CauseEntity ?? __0.SourceEntity;
                if (attacker == null || attacker == __instance)
                {
                    return;
                }
                __1 *= GenjutsuSystem.DamageDealtMul(attacker);
                __1 *= StarterGenjutsuSystem.DamageDealtMul(attacker);
                __1 *= Teiryoku.DamageMul(attacker);
                __1 *= ShadowPossessionSystem.DamageDealtMul(attacker);
                __1 *= ClanNinjutsuSystem.DamageDealtMul(attacker);
                __1 *= SummoningSystem.OnDamage(__instance, attacker);
                if (!(__1 <= 0f))
                {
                    long nowMs = self.sapi.World.ElapsedMilliseconds;
                    if (__instance is EntityPlayer victimPlayer)
                    {
                        lastCombatMs[victimPlayer.EntityId] = nowMs;
                        __1 = self.Defend(victimPlayer, attacker, __0, __1);
                    }
                    if (attacker is EntityPlayer attackerPlayer)
                    {
                        lastCombatMs[attackerPlayer.EntityId] = nowMs;
                    }
                    // Damage dealt by this system's own techniques does not trigger strikes again.
                    if (!ownDamage && attacker is EntityPlayer ap && __instance is EntityAgent && !IsOurs(__instance) && __0.SourceEntity is not EntityElementBolt)
                    {
                        __state = self.Attack(ap, __instance, __0, ref __1);
                    }
                }
            }
            catch (Exception ex)
            {
                self.sapi?.Logger.Warning("[shinobiarts] Taijutsu damage hook error: {0}", ex.Message);
            }
        }

        static void DamagePostfix(Entity __instance, bool __result, HitState __state)
        {
            if (__state == null || !__result || instance == null) return;
            try { instance.AfterHit(__state, __instance); }
            catch (Exception ex) { instance.sapi?.Logger.Warning("[shinobiarts] Taijutsu after-hit error: {0}", ex.Message); }
        }

        /// <summary>Damage after the victim's defences: Kaiten and Sharingan evasion, stance damage cut, Iron Skin, Rooted.</summary>
        private float Defend(EntityPlayer victim, Entity attacker, DamageSource src, float dmg)
        {
            if (InRevolvingHeaven(victim))
            {
                src.KnockbackStrength = 0f;
                return 0f;
            }
            if (Sharingan.TryEvade(sapi, chakra, Config, victim, attacker, src))
            {
                src.KnockbackStrength = 0f;
                return 0f;
            }
            string stance = ActiveStance(victim);
            if (stance == TaijutsuTechniques.Shouja || stance == TaijutsuTechniques.Baika)
            {
                dmg *= 1f - (Scaled(Config, victim, TaijutsuTechniques.Get(stance))?.DamageTakenCut ?? 0f);
            }
            bool melee = src.SourceEntity == null || src.SourceEntity == attacker;
            // Iron Skin: melee hits and projectiles (thrown ninja tools, spears, arrows); not jutsu.
            bool projectile = src.SourceEntity is Vintagestory.GameContent.EntityProjectile;
            int rank = PerkSystem.GetRank(victim, PerkSystem.IronSkin);
            if ((melee || projectile) && rank > 0)
            {
                dmg *= Math.Max(0f, 1f - PerkSystem.IronSkinCut * rank);
            }
            if (stance != null && PerkSystem.GetRank(victim, PerkSystem.Rooted) > 0)
            {
                src.KnockbackStrength = 0f;
            }
            return dmg;
        }

        /// <summary>Damage after the attacker's bonuses (perks, bare fists, Gentle Fist, stances, a sweep follow-up, a readied Strike).</summary>
        private HitState Attack(EntityPlayer ap, Entity target, DamageSource src, ref float dmg)
        {
            HitState hit = new HitState
            {
                Attacker = ap
            };
            hit.Melee = src.SourceEntity == null || src.SourceEntity == ap;
            hit.Bare = hit.Melee && BareHanded(ap);
            hit.Thrown = !hit.Melee && IsThrownTool(src);
            if (hit.Thrown)
            {
                if (PerkSystem.GetRank(ap, PerkSystem.PointBlankShot) > 0 && ap.Pos.XYZ.SquareDistanceTo(target.Pos.XYZ) <= 25f)
                {
                    dmg *= 1.25f;
                }
                int rank = PerkSystem.GetRank(ap, PerkSystem.PowerCritical);
                if (rank > 0 && sapi.World.Rand.NextDouble() < 0.1f * rank)
                {
                    dmg *= 2f;
                    ImpactPuff(target, 18);
                }
            }
            if (hit.Bare)
            {
                dmg += BareFistBonus(Config, ap);
                // Combat Martial Arts: unarmed hits.
                dmg *= 1f + PerkSystem.CombatMartialArtsDamage * PerkSystem.GetRank(ap, PerkSystem.CombatMartialArts);
            }
            else if (hit.Melee)
            {
                // Weapon Focus: hits with a held melee weapon.
                dmg *= 1f + PerkSystem.WeaponFocusDamage * PerkSystem.GetRank(ap, PerkSystem.WeaponFocus);
            }
            // Flawless Form: the next hit within a few seconds of a landed Taijutsu technique.
            int flawless = PerkSystem.GetRank(ap, PerkSystem.FlawlessForm);
            if (flawless > 0 && lastStrikeHitMs.TryGetValue(ap.EntityId, out long lastTechniqueMs)
                && sapi.World.ElapsedMilliseconds - lastTechniqueMs <= PerkSystem.FlawlessFormSeconds * 1000f)
            {
                dmg *= 1f + PerkSystem.FlawlessFormDamage * flawless;
            }
            if (hit.Bare && AbilitySystem.IsActive(ap, ClanJutsu.Shikyaku))
            {
                dmg += ClanJutsu.ClawDamage(Config, ap);
            }
            string gentleStance = TaijutsuTechniques.GentleFistStance(ap);
            if (hit.Bare && gentleStance != null && AbilitySystem.IsActive(ap, VisionJutsu.Byakugan))
            {
                TaijutsuStats gentle = Scaled(Config, ap, TaijutsuTechniques.Get(gentleStance));
                if (gentle != null)
                {
                    dmg *= 1f + gentle.DamageBonus;
                    TaijutsuStats lion = TwinLionStats(ap);
                    if (lion != null)
                    {
                        dmg *= 1f + lion.DamageBonus;
                    }
                    hit.GentleFist = gentle;
                }
            }
            if (hit.Melee && AbilitySystem.IsActive(ap, TaijutsuTechniques.YaseiKuma))
            {
                dmg *= 1f + (Scaled(Config, ap, TaijutsuTechniques.Get(TaijutsuTechniques.YaseiKuma))?.DamageBonus ?? 0f);
            }
            if (hit.Melee && AbilitySystem.IsActive(ap, TaijutsuTechniques.Baika))
            {
                dmg *= 1f + (Scaled(Config, ap, TaijutsuTechniques.Get(TaijutsuTechniques.Baika))?.DamageBonus ?? 0f);
            }
            // A sweep by this attacker leaves the target open to a follow-up bonus.
            if (swept.TryGetValue(target.EntityId, out var sweep) && sweep.attacker == ap.EntityId && sapi.World.ElapsedMilliseconds <= sweep.untilMs)
            {
                dmg *= 1f + sweep.bonus;
                swept.Remove(target.EntityId);
            }
            if (readied.TryGetValue(ap.EntityId, out var strike) && sapi.World.ElapsedMilliseconds <= strike.UntilMs && (!strike.Def.BareHandsOnly || hit.Bare) && (!strike.Def.ThrownOnly || hit.Thrown))
            {
                readied.Remove(ap.EntityId);
                ap.WatchedAttributes.SetString(ReadiedAttrKey, "");
                hit.Strike = strike;
                TaijutsuStats stats = strike.Stats;
                dmg = dmg * (1f + stats.DamageBonus) + stats.Damage;
                if (hit.Thrown && PerkSystem.GetRank(ap, PerkSystem.RangedMastery) > 0)
                {
                    dmg *= 1.25f;
                }
                if (stats.Knockback > 0f)
                {
                    src.KnockbackStrength = Math.Max(src.KnockbackStrength, KnockbackCompat.Strength(stats.Knockback));
                }
            }
            return hit;
        }

        /// <summary>After a hit landed: XP, the Gentle Fist effects, and the readied Strike's knockback, slow and follow-up.</summary>
        private void AfterHit(HitState st, Entity target)
        {
            EntityPlayer attacker = st.Attacker;
            BranchLeapServer.MarkFight(attacker);
            if (st.Melee)
            {
                skills.AddSkillUse(attacker, SkillSystem.Taijutsu, Config.TaijutsuMeleeHitXp * (st.Bare ? Config.BareHandXpMultiplier : 1f));
            }
            else if (st.Thrown)
            {
                skills.AddSkillUse(attacker, SkillSystem.Taijutsu, Config.TaijutsuMeleeHitXp);
            }
            if (st.GentleFist != null)
            {
                GentleFistHit(attacker, target, st.GentleFist);
            }
            Readied strike = st.Strike;
            if (strike != null)
            {
                TaijutsuStats stats = strike.Stats;
                long nowMs = sapi.World.ElapsedMilliseconds;
                if (stats.Knockback > 0f && target is not EntityPlayer)
                {
                    Push(attacker, target, stats.Knockback);
                }
                if (stats.SlowAmount > 0f && stats.SlowSeconds > 0f)
                {
                    Slow(target, stats.SlowAmount, stats.SlowSeconds);
                }
                if (stats.FollowUpBonus > 0f)
                {
                    swept[target.EntityId] = (attacker.EntityId, nowMs + (long)(stats.FollowUpSeconds * 1000f), stats.FollowUpBonus);
                }
                ImpactPuff(target, (strike.Def.Code == TaijutsuTechniques.Gouken || strike.Def.Code == TaijutsuTechniques.BubunBaika) ? 25 : 12);
                sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/block/rock-hit-pickaxe"), target, null, randomizePitch: true, 16f, 0.6f);
                TechniqueHit(attacker, strike.Def, strike.Cost);
            }
        }

        /// <summary>XP, proficiency and the hit-related perks for a landed technique.</summary>
        void TechniqueHit(EntityPlayer ap, TaijutsuDef t, float cost)
        {
            long now = sapi.World.ElapsedMilliseconds;
            skills.AddSkillUse(ap, SkillSystem.Taijutsu, Config.TaijutsuTechniqueHitXp);
            prof.Add(ap, t.Code, Config.ProficiencyPerBoltHit);

            float restore = PerkSystem.SecondWindChakra * PerkSystem.GetRank(ap, PerkSystem.SecondWind);
            if (PerkSystem.GetRank(ap, PerkSystem.UnbrokenRhythm) > 0 && lastStrikeHitMs.TryGetValue(ap.EntityId, out long prev)
                && now - prev <= PerkSystem.UnbrokenRhythmSeconds * 1000)
                restore += cost * PerkSystem.UnbrokenRhythmRefund;
            lastStrikeHitMs[ap.EntityId] = now;
            if (restore > 0) chakra.Restore(ap, restore);
        }

        // ---------------- Instants ----------------

        /// <summary>
        /// Creatures within the horizontal radius and height around a point on the ground, never the user, the mod's own
        /// entities or anyone behind a wall.
        /// </summary>
        IEnumerable<Entity> Victims(EntityPlayer e, Vec3d at, float radius, float height)
            => sapi.World.GetEntitiesAround(at, radius + 0.5f, height, x => x != e && x.Alive && x.IsInteractable && x is EntityAgent && !IsOurs(x))
                .Where(x => x.Pos.XYZ.HorizontalSquareDistanceTo(at) <= (radius + 0.5) * (radius + 0.5)
                    && JutsuAim.Reaches(sapi.World, at.AddCopy(0, 1, 0), x));

        /// <summary>Deals technique damage as the player; flagged so the damage hook does not treat it as a new strike.</summary>
        void Hit(EntityPlayer e, Entity v, float dmg, float knockback)
        {
            ownDamage = true;
            try
            {
                v.ReceiveDamage(new DamageSource
                {
                    Source = EnumDamageSource.Player,
                    SourceEntity = e,
                    CauseEntity = e,
                    SourcePos = e.Pos.XYZ,
                    Type = EnumDamageType.BluntAttack,
                    KnockbackStrength = KnockbackCompat.Strength(knockback)
                }, dmg);
            }
            finally { ownDamage = false; }
        }

        /// <summary>Konoha Senpū: a spinning kick that hits and pushes everything around the user.</summary>
        void SpinningKick(EntityPlayer e, TaijutsuDef t, TaijutsuStats s)
        {
            Vec3d c = e.Pos.XYZ;
            // A ring of dust and wind around the kicker.
            for (int i = 0; i < 16; i++)
            {
                double a = i * Math.PI / 8;
                var p = c.AddCopy(Math.Cos(a) * s.Radius * 0.6, 0.6, Math.Sin(a) * s.Radius * 0.6);
                sapi.World.SpawnParticles(new SimpleParticleProperties(2, 3, ColorUtil.ToRgba(110, 220, 220, 210),
                    p, p.AddCopy(0.1, 0.4, 0.1), new Vec3f((float)-Math.Sin(a) * 3, 0.2f, (float)Math.Cos(a) * 3), new Vec3f((float)-Math.Sin(a) * 4, 0.6f, (float)Math.Cos(a) * 4),
                    0.6f, 0f, 0.4f, 0.8f, EnumParticleModel.Quad)
                { OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -100f) });
            }
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), e, null, true, 16, 1f);

            float dmg = s.Damage + (BareHanded(e) ? BareFistBonus(Config, e) : 0f);
            bool any = false;
            foreach (var v in Victims(e, c, s.Radius, 2.5f).ToList())
            {
                Hit(e, v, dmg, s.Knockback);
                if (v is not EntityPlayer) Push(e, v, s.Knockback);
                ImpactPuff(v, 8);
                any = true;
            }
            if (any) TechniqueHit(e, t, s.ChakraCost);
        }

        /// <summary>Iwakuzu Taigeki: a ground strike that hits, slows and lifts everything nearby on the user's level.</summary>
        void GroundStrike(EntityPlayer e, TaijutsuDef t, TaijutsuStats s)
        {
            Vec3d c = e.Pos.XYZ;
            float r = s.Radius;
            sapi.World.SpawnParticles(new SimpleParticleProperties(40, 60, ColorUtil.ToRgba(255, 110, 95, 70),
                c.AddCopy(-r * 0.8, 0, -r * 0.8), c.AddCopy(r * 0.8, 0.2, r * 0.8),
                new Vec3f(-1f, 2f, -1f), new Vec3f(1f, 5f, 1f), 1.2f, 1.2f, 0.3f, 0.9f, EnumParticleModel.Cube));
            sapi.World.SpawnParticles(new SimpleParticleProperties(15, 25, ColorUtil.ToRgba(120, 150, 130, 100),
                c.AddCopy(-r, 0, -r), c.AddCopy(r, 0.4, r),
                new Vec3f(-0.6f, 0.2f, -0.6f), new Vec3f(0.6f, 1.2f, 0.6f), 2f, -0.02f, 0.8f, 1.6f, EnumParticleModel.Quad)
            { OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -60f) });
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/rockslide"), c.X, c.Y, c.Z, null, true, 32, 0.8f);

            bool any = false;
            foreach (var v in Victims(e, c, r, 1.5f).ToList())
            {
                if (Math.Abs(v.Pos.Y - c.Y) > 1.5) continue; // only things standing near your level
                Hit(e, v, s.Damage, 0.2f);
                Slow(v, s.SlowAmount, s.SlowSeconds);
                if (v is not EntityPlayer) v.Pos.Motion.Y += 0.2;
                any = true;
            }
            if (any) TechniqueHit(e, t, s.ChakraCost);
        }

        /// <summary>Walks the dash line in small steps and stops before anything solid (2 blocks tall).</summary>
        Vec3d DashTarget(EntityPlayer e, Vec3d look, float distance)
        {
            var dir = new Vec3d(look.X, 0, look.Z);
            if (dir.Length() < 0.1) return null;
            dir.Normalize();
            var ba = sapi.World.BlockAccessor;
            var pos = new BlockPos(e.Pos.Dimension);
            Vec3d from = e.Pos.XYZ, best = null;
            for (double d = 0.5; d <= distance; d += 0.25)
            {
                var p = from + dir * d;
                bool blocked = Solid(ba, pos.Set((int)Math.Floor(p.X), (int)Math.Floor(p.Y + 0.1), (int)Math.Floor(p.Z)))
                            || Solid(ba, pos.Set((int)Math.Floor(p.X), (int)Math.Floor(p.Y + 1.1), (int)Math.Floor(p.Z)));
                if (blocked) break;
                best = p;
            }
            return best == null || best.DistanceTo(from) < 1 ? null : best;
        }

        static bool Solid(IBlockAccessor ba, BlockPos p)
        {
            var boxes = ba.GetBlock(p)?.GetCollisionBoxes(ba, p);
            return boxes != null && boxes.Length > 0;
        }

        /// <summary>Shundō: teleports to the dash target with an after-image trail.</summary>
        void Dash(EntityPlayer e, Vec3d to)
        {
            Vec3d from = e.Pos.XYZ;
            // After-image streak along the path.
            int steps = Math.Max(2, (int)(from.DistanceTo(to) * 2));
            for (int i = 0; i <= steps; i++)
            {
                var p = from + (to - from) * (i / (double)steps);
                sapi.World.SpawnParticles(new SimpleParticleProperties(2, 3, ColorUtil.ToRgba(90, 230, 230, 230),
                    p.AddCopy(-0.2, 0.2, -0.2), p.AddCopy(0.2, 1.7, 0.2), new Vec3f(-0.1f, 0, -0.1f), new Vec3f(0.1f, 0.2f, 0.1f),
                    0.5f, 0f, 0.6f, 1.0f, EnumParticleModel.Quad)
                { OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -120f) });
            }
            e.TeleportToDouble(to.X, to.Y, to.Z);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), to.X, to.Y, to.Z, null, true, 16, 1f);
        }

        /// <summary>
        /// Akimichi: Nikudan Sensha. Rolls forward as a giant ball along the dash line, hitting and
        /// throwing aside everything within the radius of the path.
        /// </summary>
        void HumanBulletTank(EntityPlayer e, TaijutsuDef t, TaijutsuStats s, Vec3d to)
        {
            Vec3d from = e.Pos.XYZ;
            double len = from.DistanceTo(to);
            int steps = Math.Max(2, (int)(len * 2));
            var hitIds = new HashSet<long>();
            bool any = false;
            for (int i = 0; i <= steps; i++)
            {
                var p = from + (to - from) * (i / (double)steps);
                sapi.World.SpawnParticles(new SimpleParticleProperties(4, 6, ColorUtil.ToRgba(200, 120, 100, 80),
                    p.AddCopy(-0.8, 0, -0.8), p.AddCopy(0.8, 0.3, 0.8), new Vec3f(-1f, 0.5f, -1f), new Vec3f(1f, 2f, 1f),
                    0.8f, 1f, 0.4f, 1.0f, EnumParticleModel.Cube));
                foreach (var v in Victims(e, p, s.Radius, 2.5f).ToList())
                {
                    if (!hitIds.Add(v.EntityId)) continue;
                    Hit(e, v, s.Damage, s.Knockback);
                    if (v is not EntityPlayer) { Push(e, v, s.Knockback); v.Pos.Motion.Y += 0.15; }
                    ImpactPuff(v, 15);
                    any = true;
                }
            }
            e.TeleportToDouble(to.X, to.Y, to.Z);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/rockslide"), to.X, to.Y, to.Z, null, true, 24, 0.7f);
            if (any) TechniqueHit(e, t, s.ChakraCost);
        }

        // ---------------- Effects ----------------

        static void Push(Entity from, Entity target, float strength)
        {
            var d = target.Pos.XYZ - from.Pos.XYZ;
            d.Y = 0;
            if (d.Length() < 0.01) return;
            d.Normalize();
            target.Pos.Motion.Add(d.X * 0.25 * strength, 0.08 * strength, d.Z * 0.25 * strength);
        }

        void Slow(Entity target, float amount, float seconds)
        {
            if (amount <= 0 || seconds <= 0 || target.Stats == null) return;
            target.Stats.Set("walkspeed", SlowStatKey, -Math.Clamp(amount, 0f, 1f), false);
            sapi.Event.RegisterCallback(_ => { if (target.Alive) target.Stats.Remove("walkspeed", SlowStatKey); }, (int)(seconds * 1000));
        }

        void ImpactPuff(Entity target, int count)
        {
            Vec3d p = target.Pos.XYZ.AddCopy(0, target.SelectionBox?.Y2 * 0.6 ?? 0.8, 0);
            sapi.World.SpawnParticles(new SimpleParticleProperties(count, count + 5, ColorUtil.ToRgba(140, 235, 235, 225),
                p.AddCopy(-0.2, -0.2, -0.2), p.AddCopy(0.2, 0.2, 0.2), new Vec3f(-1.5f, -0.5f, -1.5f), new Vec3f(1.5f, 1.5f, 1.5f),
                0.4f, 0f, 0.3f, 0.7f, EnumParticleModel.Quad)
            { OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -150f) });
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            // No "<strike> ready" popup: the hotbar slot is gold while a strike is readied.
        }
    }
}
