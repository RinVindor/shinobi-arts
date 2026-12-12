using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Sent by a client to spend one spare ability point on a jutsu's mastery (Drill).</summary>
    [ProtoContract]
    public class DrillPacket
    {
        [ProtoMember(1)] public string Jutsu;
    }

    /// <summary>
    /// Perks scoped by what a jutsu is (skill, subtype, descriptor, nature, clan), their tabs,
    /// skill-level gates, the Drill use for spare points, and the save migration that moved the
    /// leap and run perks from Taijutsu to Chakra Control. The effects are read in <see cref="JutsuMods"/>.
    ///
    /// Sources: ND20 Redux v1.30 (PDF page numbers):
    ///   Ninjutsu / Taijutsu Adept, Harmony, Technique Focus (any subtype, Universal included): Technique Feats, p.52-53.
    ///   Extend Technique p.55, Heighten Technique p.55, Widen Technique p.56, One-Handed Seals p.56,
    ///   Blood Mage p.53, Elemental Mastery p.54, Flawless Form p.55, Innate Control p.55: meta-Chakra feats.
    ///   Improved Chakra Pool p.46; Specialist's Gaze Counter p.47; Weapon Focus: Weaponry Feats table p.49;
    ///   Superior Combat Martial Arts p.50. Names only: the numbers are the mod's own.
    /// </summary>
    public partial class PerkSystem
    {
        // ---------------- Tabs ----------------
        public const string MobilityTab = JutsuTags.Mobility;   // Chakra Control: leap and run perks
        public const string SealsTab = "seals";                 // Fūinjutsu: painted seals

        // ---------------- Codes ----------------
        // Ninjutsu
        public const string NinjutsuAdept = "ninjutsuadept";
        public const string ExtendNinjutsu = "extendninjutsu";
        public const string WidenNinjutsu = "widenninjutsu";
        public const string OneHandedSeals = "onehandedseals";
        public const string HeightenNinjutsu = "heightenninjutsu";
        public const string NinjutsuUniversalFocus = "focus-ninjutsu-universal";
        public const string QuickSwap = "quickswap";
        public const string HealingHands = "healinghands";
        public const string LongShadow = "longshadow";
        public static string NatureAffinity(string nature) => nature + "-affinity";
        public static string ElementMastery(string nature) => nature + "-mastery";
        // Taijutsu
        public const string TaijutsuAdept = "taijutsuadept";
        public const string HeightenTaijutsu = "heightentaijutsu";
        public const string FlawlessForm = "flawlessform";
        public const string CombatMartialArts = "combatmartialarts";
        public const string WhirlwindLegs = "whirlwindlegs";
        public const string WeaponFocus = "weaponfocus";
        // Genjutsu
        public const string WidenGenjutsu = "widengenjutsu";
        public const string GazeCounter = "gazecounter";
        public const string Dread = "dread";
        public static readonly string GenjutsuUniversalFocus = TechniqueFocus(JutsuTags.Universal);
        // Chakra Control
        public const string Harmony = "harmony";
        public const string ImprovedChakraPool = "improvedchakrapool";
        public const string InnateControl = "innatecontrol";
        // Fūinjutsu
        public const string LastingSeals = "lastingseals";
        public const string BloodMage = "bloodmage";
        /// <summary>Clan Heritage, one per skill line: boosts the player's own clan jutsu of that skill.</summary>
        public static string ClanHeritage(string skill) => "clanheritage-" + skill;

        /// <summary>Subtypes with a Technique Focus perk, per skill (Genjutsu uses <see cref="GenjutsuSubtypes"/> plus Universal).</summary>
        public static readonly string[] NinjutsuFocusSubtypes = { JutsuTags.Medical, JutsuTags.Shadow };
        public static readonly string[] TaijutsuFocusSubtypes = { JutsuTags.Strike, JutsuTags.Stance, JutsuTags.Mobility };
        public static readonly string[] ControlFocusSubtypes = { JutsuTags.Body, JutsuTags.Spirit };
        public static readonly string[] TaijutsuDescriptorTabs = { Descriptors.Punch, Descriptors.Kick, Descriptors.Armed };

        // ---------------- Per-rank sizes ----------------
        public const float BroadFocusCostCut = 0.05f;
        public const float BroadFocusPower = 0.05f;
        public const float MobilityFocusPower = 0.10f;
        public const float NatureAffinityCostCut = 0.05f;
        public const float ElementPowerUtility = 0.05f;
        public const float ClanHeritageCostCut = 0.05f;
        public const float ClanHeritagePower = 0.05f;
        public const float AdeptXpPerRank = 0.15f;
        public const float GenjutsuAdeptXp = 0.10f;
        public const float ExtendNinjutsuDuration = 0.25f;
        public const float WidenArea = 0.25f;
        public const float OneHandedSealsTime = 0.15f;
        public const float QuickSwapWindow = 0.25f;
        public const float HealingHandsBonus = 0.10f;
        public const float LongShadowReach = 0.15f;
        public const float SpiritFocusReach = 0.15f;
        public const float FlawlessFormDamage = 0.10f;
        public const float FlawlessFormSeconds = 3f;
        public const float CombatMartialArtsDamage = 0.10f;
        public const float PunchTechniqueDamage = 0.05f;
        public const float WhirlwindLegsBonus = 0.10f;
        public const float WeaponFocusDamage = 0.05f;
        public const float DreadDuration = 0.15f;
        public const float ImprovedChakraPoolMax = 3f;
        public const float LastingSealsDuration = 0.25f;
        /// <summary>Most health Blood Mage takes in place of missing chakra for one Fūinjutsu cast.</summary>
        public const float BloodMageMaxHealth = 5f;
        /// <summary>One Drill point = this share of the points a jutsu needs for Master (a quarter of a tier).</summary>
        public const float DrillShare = 0.05f;

        // ---------------- Level gates ----------------
        public const int GateLow = 20;
        public const int GateMid = 35;
        public const int GateHigh = 50;

        /// <summary>Perk layout version saved on the player; below <see cref="LayoutVersion"/> the moved perks are refunded once.</summary>
        const string LayoutKey = "perkv";
        const int LayoutVersion = 87;
        static readonly string[] MovedToControl = { SpringLegs, QuickGather, EfficientLeap, CloudStep, FleetFoot };

        // ---------------- Adept perks (skill XP and jutsu mastery) ----------------

        /// <summary>The perk that raises a skill's XP and its jutsu mastery, or null.</summary>
        public static string AdeptOf(string skill) => skill switch
        {
            SkillSystem.Ninjutsu => NinjutsuAdept,
            SkillSystem.Taijutsu => TaijutsuAdept,
            SkillSystem.ChakraControl => Harmony,
            SkillSystem.Genjutsu => GenjutsuAdept,
            SkillSystem.Fuinjutsu => FuinjutsuPerks.Adept,
            _ => null
        };

        /// <summary>XP and mastery gain per rank of <see cref="AdeptOf"/>.</summary>
        public static float AdeptXpOf(string skill) => skill switch
        {
            SkillSystem.Genjutsu => GenjutsuAdeptXp,
            SkillSystem.Fuinjutsu => FuinjutsuPerks.AdeptXp,
            _ => AdeptXpPerRank
        };

        /// <summary>Innate Control: no Tree Climbing or Water Walking drain while standing still.</summary>
        public static bool InnateControlHolds(Entity e)
            => GetRank(e, InnateControl) > 0 && e is EntityAgent agent && !agent.Controls.TriesToMove && !agent.Controls.Jump;

        /// <summary>Specialist's Gaze Counter: the victim's own Hidden Gaze-proof defence.</summary>
        public static bool HasGazeCounter(Entity victim) => GetRank(victim, GazeCounter) > 0;

        // ---------------- Blood Mage ----------------

        /// <summary>Health Blood Mage would pay for this Fūinjutsu cost (0 when chakra covers it, or the perk can't).</summary>
        public static float BloodMageShortfall(Entity e, float amount)
        {
            if (e == null || TestMode.On(e) || GetRank(e, BloodMage) <= 0) return 0f;
            float shortfall = amount - ChakraSystem.GetCurrent(e);
            if (shortfall <= 0f || shortfall > BloodMageMaxHealth) return 0f;
            // Never lethal: keep at least one health above the price.
            var health = e.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>();
            return health != null && health.Health > shortfall + 1f ? shortfall : 0f;
        }

        /// <summary>True when chakra, or chakra plus Blood Mage health, covers the cost.</summary>
        public static bool CanPayFuinjutsu(Entity e, float amount)
            => TestMode.On(e) || ChakraSystem.GetCurrent(e) >= amount || BloodMageShortfall(e, amount) > 0f;

        /// <summary>Server: spends a Fūinjutsu cost, taking the shortfall from health with Blood Mage.</summary>
        public static bool PayFuinjutsu(ChakraSystem chakra, Entity e, float amount, float growth)
        {
            float shortfall = BloodMageShortfall(e, amount);
            if (shortfall <= 0f) return chakra.TrySpendExact(e, amount, growth);
            float have = ChakraSystem.GetCurrent(e);
            if (have > 0f && !chakra.TrySpendExact(e, have, growth)) return false;
            e.ReceiveDamage(new DamageSource { Source = EnumDamageSource.Internal, Type = EnumDamageType.Injury }, shortfall);
            return true;
        }

        // ---------------- Perk entries ----------------

        static int Pct(float share) => (int)Math.Round(share * 100f);

        static IEnumerable<NinjaPerk> ScopedPerks()
        {
            string CC = SkillSystem.ChakraControl, TJ = SkillSystem.Taijutsu, NJ = SkillSystem.Ninjutsu, GJ = SkillSystem.Genjutsu, FJ = SkillSystem.Fuinjutsu;
            string focusBoth = $"power +{Pct(BroadFocusPower)}% and chakra cost -{Pct(BroadFocusCostCut)}% per rank.";

            // ---- Ninjutsu: General ----
            yield return new NinjaPerk
            {
                Code = NinjutsuAdept,
                Skill = NJ,
                Name = "Ninjutsu Adept",
                MaxRank = 3,
                Col = 0,
                Row = 0,
                Description = $"Ninjutsu XP and Ninjutsu mastery grow {Pct(AdeptXpPerRank)}% faster per rank."
            };
            yield return new NinjaPerk
            {
                Code = OneHandedSeals,
                Skill = NJ,
                Name = "One-Handed Seals",
                MaxRank = 2,
                Col = 4,
                Row = 0,
                MinLevel = GateLow,
                Description = $"Every hand-seal jutsu (Ninjutsu, Genjutsu, Fuinjutsu) gives you {Pct(OneHandedSealsTime)}% more time per rank to weave its seals. Rank 2: seals turn automatic one mastery rank sooner."
            };
            yield return new NinjaPerk
            {
                Code = ExtendNinjutsu,
                Skill = NJ,
                Name = "Extend Technique",
                MaxRank = 2,
                Col = 0,
                Row = 1,
                Description = $"Ninjutsu with a duration (mist, walls, clones, Body Replacement, shadow holds) last {Pct(ExtendNinjutsuDuration)}% longer per rank."
            };
            yield return new NinjaPerk
            {
                Code = WidenNinjutsu,
                Skill = NJ,
                Name = "Widen Technique",
                MaxRank = 2,
                Col = 4,
                Row = 1,
                Description = $"Ninjutsu with an area (mist, Kamaitachi swath) cover {Pct(WidenArea)}% more per rank."
            };
            yield return new NinjaPerk
            {
                Code = ClanHeritage(NJ),
                Skill = NJ,
                Name = "Clan Heritage",
                MaxRank = 3,
                Col = 0,
                Row = 2,
                Description = ClanHeritageText("Ninjutsu")
            };
            yield return new NinjaPerk
            {
                Code = HeightenNinjutsu,
                Skill = NJ,
                Name = "Heighten Technique",
                MaxRank = 1,
                Col = 4,
                Row = 2,
                MinLevel = GateMid,
                Description = "Every Ninjutsu works one mastery tier higher."
            };

            // ---- Ninjutsu: each nature ----
            foreach (var n in NatureSystem.Natures)
            {
                yield return new NinjaPerk
                {
                    Code = NatureAffinity(n.Code),
                    Skill = NJ,
                    Branch = n.Code,
                    Name = n.Name + " Affinity",
                    MaxRank = 3,
                    Col = 1,
                    Row = 1,
                    Requires = new[] { ElementPower(n.Code) },
                    Description = $"Every {n.Name} jutsu costs {Pct(NatureAffinityCostCut)}% less chakra per rank."
                };
                yield return new NinjaPerk
                {
                    Code = ElementMastery(n.Code),
                    Skill = NJ,
                    Branch = n.Code,
                    Name = "Elemental Mastery: " + n.Name,
                    MaxRank = 1,
                    Col = 2,
                    Row = 2,
                    MinLevel = GateMid,
                    Requires = new[] { ElementPower(n.Code) },
                    Description = $"Every {n.Name} jutsu works one mastery tier higher."
                };
            }

            // ---- Ninjutsu: subtype tabs ----
            yield return new NinjaPerk
            {
                Code = NinjutsuUniversalFocus,
                Skill = NJ,
                Branch = JutsuTags.Universal,
                Name = "Technique Focus: Universal",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "Ninjutsu with no nature or subtype (Clone, Transformation, Body Replacement): " + focusBoth
            };
            yield return new NinjaPerk
            {
                Code = QuickSwap,
                Skill = NJ,
                Branch = JutsuTags.Universal,
                Name = "Quick Swap",
                MaxRank = 2,
                Col = 2,
                Row = 1,
                Requires = new[] { NinjutsuUniversalFocus },
                Description = $"A primed Body Replacement stays ready {Pct(QuickSwapWindow)}% longer per rank."
            };
            yield return new NinjaPerk
            {
                Code = TechniqueFocus(JutsuTags.Medical),
                Skill = NJ,
                Branch = JutsuTags.Medical,
                Name = "Technique Focus: Medical",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "Medical ninjutsu (Mystical Palm): " + focusBoth
            };
            yield return new NinjaPerk
            {
                Code = HealingHands,
                Skill = NJ,
                Branch = JutsuTags.Medical,
                Name = "Healing Hands",
                MaxRank = 3,
                Col = 2,
                Row = 1,
                Requires = new[] { TechniqueFocus(JutsuTags.Medical) },
                Description = $"Medical ninjutsu heal {Pct(HealingHandsBonus)}% more per chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = TechniqueFocus(JutsuTags.Shadow),
                Skill = NJ,
                Branch = JutsuTags.Shadow,
                Name = "Technique Focus: Shadow",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "Shadow ninjutsu (Shadow Possession): " + focusBoth
            };
            yield return new NinjaPerk
            {
                Code = LongShadow,
                Skill = NJ,
                Branch = JutsuTags.Shadow,
                Name = "Long Shadow",
                MaxRank = 2,
                Col = 2,
                Row = 1,
                Requires = new[] { TechniqueFocus(JutsuTags.Shadow) },
                Description = $"Shadow ninjutsu reach {Pct(LongShadowReach)}% further per rank."
            };

            // ---- Taijutsu: General ----
            yield return new NinjaPerk
            {
                Code = TaijutsuAdept,
                Skill = TJ,
                Name = "Taijutsu Adept",
                MaxRank = 3,
                Col = 0,
                Row = 0,
                Description = $"Taijutsu XP and Taijutsu mastery grow {Pct(AdeptXpPerRank)}% faster per rank."
            };
            yield return new NinjaPerk
            {
                Code = ClanHeritage(TJ),
                Skill = TJ,
                Name = "Clan Heritage",
                MaxRank = 3,
                Col = 0,
                Row = 1,
                Description = ClanHeritageText("Taijutsu")
            };
            yield return new NinjaPerk
            {
                Code = HeightenTaijutsu,
                Skill = TJ,
                Name = "Heighten Technique",
                MaxRank = 1,
                Col = 2,
                Row = 3,
                MinLevel = GateMid,
                Description = "Every Taijutsu technique works one mastery tier higher."
            };

            // ---- Taijutsu: subtype tabs ----
            yield return new NinjaPerk
            {
                Code = TechniqueFocus(JutsuTags.Strike),
                Skill = TJ,
                Branch = JutsuTags.Strike,
                Name = "Technique Focus: Strike",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "Strike techniques: " + focusBoth
            };
            yield return new NinjaPerk
            {
                Code = FlawlessForm,
                Skill = TJ,
                Branch = JutsuTags.Strike,
                Name = "Flawless Form",
                MaxRank = 2,
                Col = 2,
                Row = 1,
                Requires = new[] { TechniqueFocus(JutsuTags.Strike) },
                Description = $"For {FlawlessFormSeconds:0} seconds after a Taijutsu technique lands, your hits deal {Pct(FlawlessFormDamage)}% more damage per rank."
            };
            yield return new NinjaPerk
            {
                Code = TechniqueFocus(JutsuTags.Stance),
                Skill = TJ,
                Branch = JutsuTags.Stance,
                Name = "Technique Focus: Stance",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = $"Stances (Gentle Fist, Wild Bear, Multi-Size): power +{Pct(BroadFocusPower)}% and chakra drain -{Pct(BroadFocusCostCut)}% per rank."
            };
            yield return new NinjaPerk
            {
                Code = TechniqueFocus(JutsuTags.Mobility),
                Skill = TJ,
                Branch = JutsuTags.Mobility,
                Name = "Technique Focus: Mobility",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = $"Mobility techniques (Body Flicker, Passing Fang, Human Bullet Tank): power and distance +{Pct(MobilityFocusPower)}% and chakra cost -{Pct(BroadFocusCostCut)}% per rank."
            };

            // ---- Taijutsu: descriptor tabs ([Punch] holds Hardened Fists, see PerkSystem.cs) ----
            yield return new NinjaPerk
            {
                Code = CombatMartialArts,
                Skill = TJ,
                Branch = Descriptors.Punch,
                Name = "Combat Martial Arts",
                MaxRank = 2,
                Col = 2,
                Row = 1,
                MinLevel = GateLow,
                Requires = new[] { HardenedFists },
                Description = $"Unarmed hits deal {Pct(CombatMartialArtsDamage)}% more damage per rank."
            };
            yield return new NinjaPerk
            {
                Code = WhirlwindLegs,
                Skill = TJ,
                Branch = Descriptors.Kick,
                Name = "Whirlwind Legs",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = $"[Kick] techniques (Leaf Hurricane, Leaf Whirlwind) deal {Pct(WhirlwindLegsBonus)}% more damage and knockback per rank."
            };
            yield return new NinjaPerk
            {
                Code = WeaponFocus,
                Skill = TJ,
                Branch = Descriptors.Armed,
                Name = "Weapon Focus",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = $"[Armed] techniques and hits with a held melee weapon deal {Pct(WeaponFocusDamage)}% more damage per rank."
            };

            // ---- Genjutsu ----
            yield return new NinjaPerk
            {
                Code = ClanHeritage(GJ),
                Skill = GJ,
                Name = "Clan Heritage",
                MaxRank = 3,
                Col = 0,
                Row = 0,
                Description = ClanHeritageText("Genjutsu")
            };
            yield return new NinjaPerk
            {
                Code = WidenGenjutsu,
                Skill = GJ,
                Name = "Widen Technique",
                MaxRank = 2,
                Col = 0,
                Row = 1,
                Description = $"Area genjutsu (Ikaku, Bringer-of-Darkness, Hell Viewing's spread) reach {Pct(WidenArea)}% further per rank. Gaze genjutsu are not changed."
            };
            yield return new NinjaPerk
            {
                Code = GazeCounter,
                Skill = GJ,
                Name = "Specialist's Gaze Counter",
                MaxRank = 1,
                Col = 4,
                Row = 1,
                Requires = new[] { GenjutsuKnowledge },
                Description = "Hidden Gaze does not work on you: gaze genjutsu only catch you while you look toward the caster."
            };
            yield return new NinjaPerk
            {
                Code = GenjutsuUniversalFocus,
                Skill = GJ,
                Branch = JutsuTags.Universal,
                Name = "Technique Focus: Universal",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = $"Universal genjutsu (Shitsukentou, Jukusui, Bringer-of-Darkness) last {Pct(TechniqueFocusDuration)}% longer and cost {Pct(TechniqueFocusCostCut)}% less chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = Dread,
                Skill = GJ,
                Branch = Descriptors.Fear,
                Name = "Dread",
                MaxRank = 2,
                Col = 2,
                Row = 0,
                Description = $"[Fear] genjutsu (Ikaku, Hell Viewing, Fright, Body Binding Stare) last {Pct(DreadDuration)}% longer per rank."
            };

            // ---- Chakra Control ----
            yield return new NinjaPerk
            {
                Code = Harmony,
                Skill = CC,
                Name = "Harmony",
                MaxRank = 3,
                Col = 0,
                Row = 0,
                Description = $"Chakra Control XP and Chakra Control mastery grow {Pct(AdeptXpPerRank)}% faster per rank."
            };
            yield return new NinjaPerk
            {
                Code = ImprovedChakraPool,
                Skill = CC,
                Name = "Improved Chakra Pool",
                MaxRank = 3,
                Col = 4,
                Row = 0,
                RankLevels = new[] { GateLow, GateMid, GateHigh },
                Description = $"+{ImprovedChakraPoolMax:0} max chakra per rank. One rank opens at each of Chakra Control level {GateLow}, {GateMid} and {GateHigh}."
            };
            yield return new NinjaPerk
            {
                Code = TechniqueFocus(JutsuTags.Body),
                Skill = CC,
                Branch = JutsuTags.Body,
                Name = "Technique Focus: Body",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = $"Body techniques (Tree Climbing, Water Walking, Chakra Swimming, Air Supply, Chakra Leaping) cost and drain {Pct(TechniqueFocusCostCut)}% less chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = InnateControl,
                Skill = CC,
                Branch = JutsuTags.Body,
                Name = "Innate Control",
                MaxRank = 1,
                Col = 2,
                Row = 1,
                MinLevel = GateMid,
                Requires = new[] { TechniqueFocus(JutsuTags.Body) },
                Description = "Tree Climbing and Water Walking drain no chakra while you stand still."
            };
            yield return new NinjaPerk
            {
                Code = TechniqueFocus(JutsuTags.Spirit),
                Skill = CC,
                Branch = JutsuTags.Spirit,
                Name = "Technique Focus: Spirit",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = $"Spirit techniques (Sense Chakra): range +{Pct(SpiritFocusReach)}% and chakra drain -{Pct(BroadFocusCostCut)}% per rank."
            };

            // ---- Fūinjutsu ----
            yield return new NinjaPerk
            {
                Code = TechniqueFocus(SealsTab),
                Skill = FJ,
                Branch = SealsTab,
                Name = "Technique Focus: Seals",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "Painted seals (Lock Seal, Suihado, Teiryoku, Gesoin, Tsuyome): " + focusBoth
            };
            yield return new NinjaPerk
            {
                Code = LastingSeals,
                Skill = FJ,
                Branch = SealsTab,
                Name = "Lasting Seals",
                MaxRank = 2,
                Col = 2,
                Row = 1,
                Requires = new[] { TechniqueFocus(SealsTab) },
                Description = $"Painted seals with a duration (Lock Seal days) last {Pct(LastingSealsDuration)}% longer per rank."
            };
            yield return new NinjaPerk
            {
                Code = TechniqueFocus(JutsuTags.AdvancedSeal),
                Skill = FJ,
                Branch = JutsuTags.AdvancedSeal,
                Name = "Technique Focus: Advanced Seal",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "Advanced seals (Tsuyome, Misshi): " + focusBoth
            };
            yield return new NinjaPerk
            {
                Code = BloodMage,
                Skill = FJ,
                Branch = JutsuTags.AdvancedSeal,
                Name = "Blood Mage",
                MaxRank = 1,
                Col = 2,
                Row = 1,
                MinLevel = GateMid,
                Requires = new[] { TechniqueFocus(JutsuTags.AdvancedSeal) },
                Description = $"When you are short of chakra for a Fuinjutsu, you pay the rest with health, at most {BloodMageMaxHealth:0} health per cast."
            };
        }

        static string ClanHeritageText(string skill)
            => $"Your own clan's {skill} jutsu: power +{Pct(ClanHeritagePower)}% and chakra cost -{Pct(ClanHeritageCostCut)}% per rank. Needs a clan.";

        // ---------------- Tabs ----------------

        /// <summary>Perk tabs for a skill: (null, "General") first, then the sub-trees this player can use. One entry = no tabs.</summary>
        public static IEnumerable<(string code, string name)> Branches(Entity e, string skill)
        {
            yield return (null, "General");
            IEnumerable<(string code, string name)> tabs = skill switch
            {
                SkillSystem.Ninjutsu => NinjutsuTabs(e),
                SkillSystem.Taijutsu => TaijutsuTabs(e),
                SkillSystem.Genjutsu => GenjutsuTabs(e),
                SkillSystem.ChakraControl => ControlTabs(e),
                SkillSystem.Fuinjutsu => FuinjutsuTabs(e),
                _ => Enumerable.Empty<(string, string)>()
            };
            foreach (var tab in tabs) yield return tab;
        }

        static IEnumerable<(string, string)> NinjutsuTabs(Entity e)
        {
            var known = KnownInfos(e);
            if (ShowTab(e, SkillSystem.Ninjutsu, JutsuTags.Universal, known, JutsuMods.IsUniversalNinjutsu)) yield return Tab(JutsuTags.Universal);
            foreach (string sub in NinjutsuFocusSubtypes)
                if (ShowTab(e, SkillSystem.Ninjutsu, sub, known, j => j.Skill == SkillSystem.Ninjutsu && j.HasTag(sub))) yield return Tab(sub);
            foreach (var k in NatureSystem.GetKnown(e)) yield return (k, NatureSystem.Get(k)?.Name ?? k);
        }

        static IEnumerable<(string, string)> TaijutsuTabs(Entity e)
        {
            var known = KnownInfos(e);
            foreach (string sub in TaijutsuFocusSubtypes)
                if (ShowTab(e, SkillSystem.Taijutsu, sub, known, j => j.Skill == SkillSystem.Taijutsu && j.HasTag(sub))) yield return Tab(sub);
            // Punch (bare hands) and Armed (held weapons) are always usable; Kick needs a [Kick] technique.
            yield return (Descriptors.Punch, Descriptors.Name(Descriptors.Punch));
            if (ShowTab(e, SkillSystem.Taijutsu, Descriptors.Kick, known, j => j.Skill == SkillSystem.Taijutsu && j.HasTag(Descriptors.Kick)))
                yield return (Descriptors.Kick, Descriptors.Name(Descriptors.Kick));
            yield return (Descriptors.Armed, Descriptors.Name(Descriptors.Armed));
            yield return Tab(JutsuTags.Shurikenjutsu);
        }

        static IEnumerable<(string, string)> GenjutsuTabs(Entity e)
        {
            var known = KnownInfos(e);
            if (ShowTab(e, SkillSystem.Genjutsu, JutsuTags.Universal, known, j => j.Skill == SkillSystem.Genjutsu && j.HasTag(JutsuTags.Universal))) yield return Tab(JutsuTags.Universal);
            foreach (string sub in GenjutsuSubtypes)
                if (ShowTab(e, SkillSystem.Genjutsu, sub, known, j => j.HasTag(sub))) yield return Tab(sub);
            if (ShowTab(e, SkillSystem.Genjutsu, Descriptors.Fear, known, j => j.Skill == SkillSystem.Genjutsu && j.HasTag(Descriptors.Fear)))
                yield return (Descriptors.Fear, Descriptors.Name(Descriptors.Fear));
        }

        static IEnumerable<(string, string)> ControlTabs(Entity e)
        {
            var known = KnownInfos(e);
            yield return (MobilityTab, "Mobility"); // Chakra Leaping is everyone's from the start
            foreach (string sub in ControlFocusSubtypes)
                if (ShowTab(e, SkillSystem.ChakraControl, sub, known, j => j.Skill == SkillSystem.ChakraControl && j.HasTag(sub))) yield return Tab(sub);
        }

        static IEnumerable<(string, string)> FuinjutsuTabs(Entity e)
        {
            var known = KnownInfos(e);
            if (ShowTab(e, SkillSystem.Fuinjutsu, SealsTab, known, j => JutsuMods.IsSealJutsu(j.Code))) yield return (SealsTab, "Seals");
            if (ShowTab(e, SkillSystem.Fuinjutsu, JutsuTags.AdvancedSeal, known, j => j.Skill == SkillSystem.Fuinjutsu && j.HasTag(JutsuTags.AdvancedSeal)))
                yield return Tab(JutsuTags.AdvancedSeal);
            foreach (var tab in FuinjutsuPerks.Tabs()) yield return tab;
        }

        static (string, string) Tab(string tag) => (tag, JutsuTags.Name(tag));

        /// <summary>Catalogue entries of the jutsu this player has learned and can use (every jutsu in test mode).</summary>
        static List<JutsuInfo> KnownInfos(Entity e)
            => ProficiencySystem.KnownJutsu(e)
                .Where(d => TestMode.On(e) || JutsuLearning.Knows(e, d.Code))
                .Select(d => JutsuCatalog.Get(d.Code)).Where(j => j != null).ToList();

        /// <summary>A tab shows once the player knows a jutsu it covers, or already owns ranks in it.</summary>
        static bool ShowTab(Entity e, string skill, string branch, List<JutsuInfo> known, System.Func<JutsuInfo, bool> covers)
            => known.Any(covers) || Perks.Any(p => p.Skill == skill && p.Branch == branch && GetRank(e, p.Code) > 0);

        // ---------------- State ----------------

        public enum PerkState { Owned, Maxed, Available, NeedsPoints, Locked, Placeholder, NeedsLevel, NeedsClan }

        public static PerkState GetState(Entity e, NinjaPerk p)
        {
            if (p.Placeholder) return PerkState.Placeholder;
            if (p.Branch != null && p.Skill == SkillSystem.Ninjutsu && NatureSystem.Get(p.Branch) != null && !NatureSystem.GetKnown(e).Contains(p.Branch)) return PerkState.Locked;
            int rank = GetRank(e, p.Code);
            if (rank >= p.MaxRank) return PerkState.Maxed;
            if (p.Code == ClanHeritage(p.Skill) && ClanHooks.GetClan(e) == null) return rank > 0 ? PerkState.Owned : PerkState.NeedsClan;
            if (p.Requires.Any(r => GetRank(e, r) <= 0)) return rank > 0 ? PerkState.Owned : PerkState.Locked;
            if (SkillSystem.GetLevel(e, p.Skill) < p.LevelFor(rank + 1)) return rank > 0 ? PerkState.Owned : PerkState.NeedsLevel;
            if (SkillSystem.GetPoints(e, p.Skill) <= 0) return rank > 0 ? PerkState.Owned : PerkState.NeedsPoints;
            return PerkState.Available;
        }

        // ---------------- Save migration ----------------

        /// <summary>Once per player: the leap and run perks moved from Taijutsu to Chakra Control, so their Taijutsu points come back.</summary>
        void RefundMovedPerks(IServerPlayer player)
        {
            var e = player.Entity;
            var tree = e?.WatchedAttributes.GetTreeAttribute(SkillSystem.AttrKey);
            if (tree == null || tree.GetInt(LayoutKey) >= LayoutVersion) return;

            int ranks = 0;
            foreach (string code in MovedToControl)
            {
                ranks += tree.GetInt(RankKey(code));
                tree.SetInt(RankKey(code), 0);
            }
            tree.SetInt(LayoutKey, LayoutVersion);
            if (ranks > 0) SkillSystem.AddPoints(e, SkillSystem.Taijutsu, ranks);
            e.WatchedAttributes.MarkPathDirty(SkillSystem.AttrKey);
            if (ranks > 0)
                player.SendMessage(GlobalConstants.GeneralChatGroup,
                    $"The leap and run perks moved to the Chakra Control tree (Mobility tab). Your {ranks} Taijutsu point(s) were refunded.", EnumChatType.Notification);
        }

        // ---------------- Drill ----------------

        /// <summary>Server: one spare ability point of the jutsu's skill buys a quarter tier of its mastery.</summary>
        void OnDrill(IServerPlayer player, DrillPacket packet)
        {
            var e = player.Entity;
            string code = packet?.Jutsu;
            var j = code == null ? null : JutsuCatalog.Get(code);
            if (e == null || j == null) return;

            string why = DrillBlocked(e, code);
            if (why != null)
            {
                player.SendIngameError("shinobiarts-drill", why);
                return;
            }
            SkillSystem.AddPoints(e, j.Skill, -1);
            prof ??= sapi.ModLoader.GetModSystem<ProficiencySystem>();
            prof.Add(e, code, DrillPoints(code), raw: true);
        }

        /// <summary>Mastery points one Drill point gives this jutsu.</summary>
        public static float DrillPoints(string code) => ProficiencySystem.MasterPoints(code) * DrillShare;

        /// <summary>Why Drill can't be used on this jutsu now, or null when it can.</summary>
        public static string DrillBlocked(Entity e, string code)
        {
            var j = JutsuCatalog.Get(code);
            if (j == null || j.Skill == null) return "This jutsu can't be drilled.";
            if (!TestMode.On(e) && !JutsuLearning.Knows(e, code)) return "Learn this jutsu first.";
            if (ProficiencySystem.GetTier(e, code) >= ProficiencySystem.MaxTier) return "Already mastered.";
            if (SkillSystem.GetPoints(e, j.Skill) <= 0) return $"Needs a spare {SkillSystem.Skills.FirstOrDefault(k => k.Code == j.Skill)?.Name ?? j.Skill} ability point.";
            return null;
        }

        ProficiencySystem prof;
        ICoreServerAPI sapi;
    }
}
