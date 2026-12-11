using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Sent by a client to buy one rank of a perk.</summary>
    [ProtoContract]
    public class BuyPerkPacket
    {
        [ProtoMember(1)] public string Perk;
    }

    /// <summary>One perk in a skill's perk tree.</summary>
    public class NinjaPerk
    {
        public string Code;
        public string Skill;
        public string Name;
        public string Description;     // what one rank does
        public int MaxRank;
        public string[] Requires = Array.Empty<string>(); // need at least 1 rank in each
        public int Col;                // tree layout: 0..4 left to right
        public int Row;                // tree layout: 0 top .. 2 bottom
        public bool Placeholder;       // shown, but cannot be bought yet
        /// <summary>Sub-tree inside a skill (an element code for Ninjutsu), or null for the general tree.</summary>
        public string Branch;
    }

    /// <summary>
    /// Perk trees. Ability points earned in a skill line buy ranks of that line's
    /// perks. Ranks are stored with the skill data on the player (server owned).
    /// </summary>
    public class PerkSystem : ModSystem
    {
        // Chakra Control
        public const string FocusedBreath = "focusedbreath";
        public const string DeepReserves = "deepreserves";
        public const string QuietMind = "quietmind";
        public const string LightFooting = "lightfooting"; // retired; ranks are refunded
        public const string StillWaters = "stillwaters";
        public const string BoundlessReserves = "boundlessreserves";
        public static string Efficiency(string skill) => "efficiency-" + skill;
        // Taijutsu
        public const string SpringLegs = "springlegs";
        public const string QuickGather = "quickgather";
        public const string EfficientLeap = "efficientleap";
        public const string CloudStep = "cloudstep";
        public const string FleetFoot = "fleetfoot";
        public const string HardenedFists = "hardenedfists";
        public const string HeavyHands = "heavyhands";
        public const string FollowThrough = "followthrough";
        public const string UnbrokenRhythm = "unbrokenrhythm";
        public const string IronSkin = "ironskin";
        public const string SecondWind = "secondwind";
        public const string SteadyStance = "steadystance";
        public const string Rooted = "rooted";
        public const float FleetFootBonus = 0.10f;
        public const float HardenedFistsDamage = 0.5f;
        public const float HeavyHandsDamage = 0.10f;
        public const float FollowThroughKnockback = 0.25f;
        public const float UnbrokenRhythmSeconds = 3f;
        public const float UnbrokenRhythmRefund = 0.5f;
        public const float IronSkinCut = 0.05f;
        public const float SecondWindChakra = 0.3f;
        public const float SteadyStanceDrainCut = 0.20f;
        // Ninjutsu (general)
        public const string SwiftSeals = "swiftseals";
        public const string LongReach = "longreach";
        public const string ChakraDensity = "chakradensity";
        public const string ElementalHarmony = "elementalharmony";
        // Ninjutsu (per element): "{element}-power" and "{element}-special"
        public static string ElementPower(string el) => el + "-power";
        public static string ElementSpecial(string el) => el + "-special";
        // Genjutsu (General tab)
        public const string GenjutsuAdept = "genjutsuadept";
        public const string GenjutsuFlow = "genjutsuflow";
        public const string QuickenIllusion = "quickenillusion";
        public const string SturdyIllusion = "sturdyillusion";
        public const string ResilientGenjutsu = "resilientgenjutsu";
        public const string GreaterMastery = "greatermastery";
        public const string GenjutsuKnowledge = "genjutsuknowledge";
        public const string GenjutsuCounter = "genjutsucounter";
        // Genjutsu (subtype tabs). Technique Focus is one perk per subtype: "focus-{tag}".
        public static string TechniqueFocus(string tag) => "focus-" + tag;
        public const string ChakraPenetration = "chakrapenetration";
        public const string EternalGenjutsu = "eternalgenjutsu";
        public const string DoujutsuProficiency = "doujutsuproficiency";
        public const string HiddenGaze = "hiddengaze";
        public const string ExtendTechnique = "extendtechnique";
        public const string SubduedIllusion = "subduedillusion";
        // Taijutsu (Shurikenjutsu tab)
        public const string NinWeapons = "ninweapons";
        public const string FarShot = "farshot";
        public const string PointBlankShot = "pointblankshot";
        public const string RapidShot = "rapidshot";
        public const string PowerCritical = "powercritical";
        public const string RangedMastery = "rangedmastery";

        /// <summary>The Genjutsu subtypes that have their own perk tab.</summary>
        public static readonly string[] GenjutsuSubtypes = { JutsuTags.Compulsion, JutsuTags.Doujutsu, JutsuTags.Phantasm };

        /// <summary>Per-rank effect sizes (kept here so descriptions and code agree).</summary>
        public const float EfficiencyPerRank = 0.10f;
        public const float BoundlessReservesMax = 10f;
        public const float SwiftSealsCooldownCut = 0.10f;
        public const float LongReachRange = 0.20f;
        public const float ChakraDensityDamage = 0.05f;
        public const float ElementPowerDamage = 0.10f;
        // Genjutsu
        public const float GenjutsuAdeptDuration = 0.10f;
        public const float GenjutsuFlowReach = 0.20f;
        public const float QuickenIllusionCooldownCut = 0.15f;
        public const float SturdyIllusionKaiFail = 0.20f;
        public const float ResilientGenjutsuKaiCost = 0.50f;
        public const float GenjutsuKnowledgeCut = 0.15f;
        public const float GenjutsuCounterImmuneSeconds = 3f;
        public const float TechniqueFocusDuration = 0.10f;
        public const float TechniqueFocusCostCut = 0.10f;
        public const int ChakraPenetrationLevels = 1; // Skills cap at 50, so one rank = one level
        public const float EternalGenjutsuDuration = 0.50f;
        public const float DoujutsuProficiencyReach = 0.25f;
        public const float DoujutsuProficiencyAim = 0.5f;   // aim cone +50% per rank
        public const float ExtendTechniqueDuration = 0.50f;
        // Shurikenjutsu
        public const float NinWeaponsDamage = 0.10f;
        public const float FarShotSpeed = 0.15f;
        public const float PointBlankDamage = 0.25f;
        public const float PointBlankRange = 5f;
        public const float RapidShotWindupCut = 0.30f;
        public const float PowerCriticalChance = 0.10f;
        public const float RangedMasteryBonus = 0.25f;

        // The Fūinjutsu tree lives in FuinjutsuPerks.cs.
        public static readonly NinjaPerk[] Perks = BuildPerks().Concat(FuinjutsuPerks.Entries()).ToArray();

        static IEnumerable<NinjaPerk> BuildPerks()
        {
            string CC = SkillSystem.ChakraControl, TJ = SkillSystem.Taijutsu, NJ = SkillSystem.Ninjutsu, GJ = SkillSystem.Genjutsu;

            // ---- Chakra Control: refill, pool size, meditation, and efficiency per branch ----
            yield return new NinjaPerk
            {
                Code = FocusedBreath,
                Skill = CC,
                Name = "Focused Breath",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "+0.01 chakra per second regen per rank."
            };
            yield return new NinjaPerk
            {
                Code = DeepReserves,
                Skill = CC,
                Name = "Deep Reserves",
                MaxRank = 3,
                Col = 1,
                Row = 1,
                Requires = new[] { FocusedBreath },
                Description = "+3 max chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = QuietMind,
                Skill = CC,
                Name = "Quiet Mind",
                MaxRank = 2,
                Col = 3,
                Row = 1,
                Requires = new[] { FocusedBreath },
                Description = "Meditation begins 3 seconds sooner per rank."
            };
            yield return new NinjaPerk
            {
                Code = Efficiency(TJ),
                Skill = CC,
                Name = "Taijutsu Efficiency",
                MaxRank = 3,
                Col = 0,
                Row = 2,
                Requires = new[] { DeepReserves },
                Description = "Taijutsu, charged leaps and Chakra Running cost 10% less chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = Efficiency(NJ),
                Skill = CC,
                Name = "Ninjutsu Efficiency",
                MaxRank = 3,
                Col = 1,
                Row = 2,
                Requires = new[] { DeepReserves },
                Description = "Ninjutsu costs 10% less chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = StillWaters,
                Skill = CC,
                Name = "Still Waters",
                MaxRank = 1,
                Col = 2,
                Row = 2,
                Requires = new[] { DeepReserves, QuietMind },
                Description = "Meditation refills chakra 8x as fast instead of 5x."
            };
            yield return new NinjaPerk
            {
                Code = Efficiency(GJ),
                Skill = CC,
                Name = "Genjutsu Efficiency",
                MaxRank = 3,
                Col = 3,
                Row = 2,
                Requires = new[] { QuietMind },
                Description = "Genjutsu costs 10% less chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = Efficiency(CC),
                Skill = CC,
                Name = "Control Efficiency",
                MaxRank = 3,
                Col = 4,
                Row = 2,
                Requires = new[] { QuietMind },
                Description = "Chakra Control jutsu (Water Walking, Tree Climbing) drain 10% less per rank."
            };
            yield return new NinjaPerk
            {
                Code = Efficiency(SkillSystem.Fuinjutsu),
                Skill = CC,
                Name = "Fūinjutsu Efficiency",
                MaxRank = 3,
                Col = 4,
                Row = 3,
                Requires = new[] { QuietMind },
                Description = "Fūinjutsu (Summoning, charging explosive tags) costs 10% less chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = BoundlessReserves,
                Skill = CC,
                Name = "Boundless Reserves",
                MaxRank = 1,
                Col = 2,
                Row = 3,
                Requires = new[] { StillWaters },
                Description = "+10 max chakra."
            };

            // ---- Taijutsu: three columns (Movement | Striking | Endurance) ----
            // Movement (the leap perks keep their codes, so owned ranks carry over)
            yield return new NinjaPerk
            {
                Code = SpringLegs,
                Skill = TJ,
                Name = "Spring Legs",
                MaxRank = 3,
                Col = 0,
                Row = 0,
                Description = "Full leaps go 0.5x normal jump height higher per rank."
            };
            yield return new NinjaPerk
            {
                Code = QuickGather,
                Skill = TJ,
                Name = "Quick Gather",
                MaxRank = 2,
                Col = 0,
                Row = 1,
                Requires = new[] { SpringLegs },
                Description = "Running leaps carry you 20% further forward per rank."
            };
            yield return new NinjaPerk
            {
                Code = EfficientLeap,
                Skill = TJ,
                Name = "Efficient Leap",
                MaxRank = 3,
                Col = 1,
                Row = 1,
                Requires = new[] { SpringLegs },
                Description = "Leaps cost 15% less chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = CloudStep,
                Skill = TJ,
                Name = "Cloud Step",
                MaxRank = 1,
                Col = 0,
                Row = 2,
                Requires = new[] { QuickGather, EfficientLeap },
                Description = "Full leaps go 1x normal jump height higher."
            };
            yield return new NinjaPerk
            {
                Code = FleetFoot,
                Skill = TJ,
                Name = "Fleet Foot",
                MaxRank = 2,
                Col = 1,
                Row = 2,
                Requires = new[] { QuickGather },
                Description = "Chakra Running is 10% faster and Shundō dashes 10% further per rank."
            };
            // Striking
            yield return new NinjaPerk
            {
                Code = HardenedFists,
                Skill = TJ,
                Name = "Hardened Fists",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "Bare-handed hits deal +0.5 damage per rank."
            };
            yield return new NinjaPerk
            {
                Code = HeavyHands,
                Skill = TJ,
                Name = "Heavy Hands",
                MaxRank = 3,
                Col = 2,
                Row = 1,
                Requires = new[] { HardenedFists },
                Description = "Taijutsu Strikes and kicks deal 10% more damage per rank."
            };
            yield return new NinjaPerk
            {
                Code = FollowThrough,
                Skill = TJ,
                Name = "Follow-Through",
                MaxRank = 2,
                Col = 2,
                Row = 2,
                Requires = new[] { HeavyHands },
                Description = "Taijutsu knockback is 25% stronger per rank."
            };
            yield return new NinjaPerk
            {
                Code = UnbrokenRhythm,
                Skill = TJ,
                Name = "Unbroken Rhythm",
                MaxRank = 1,
                Col = 2,
                Row = 3,
                Requires = new[] { FollowThrough },
                Description = "Landing a technique within 3 seconds of your last one refunds half its chakra."
            };
            // Endurance
            yield return new NinjaPerk
            {
                Code = IronSkin,
                Skill = TJ,
                Name = "Iron Skin",
                MaxRank = 3,
                Col = 4,
                Row = 0,
                Description = "You take 5% less melee damage per rank."
            };
            yield return new NinjaPerk
            {
                Code = SecondWind,
                Skill = TJ,
                Name = "Second Wind",
                MaxRank = 3,
                Col = 3,
                Row = 1,
                Requires = new[] { IronSkin },
                Description = "Each Taijutsu technique that lands restores 0.3 chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = SteadyStance,
                Skill = TJ,
                Name = "Steady Stance",
                MaxRank = 2,
                Col = 4,
                Row = 1,
                Requires = new[] { IronSkin },
                Description = "Stances drain 20% less chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = Rooted,
                Skill = TJ,
                Name = "Rooted",
                MaxRank = 1,
                Col = 4,
                Row = 2,
                Requires = new[] { SteadyStance },
                Description = "Nothing can knock you back while a stance is up."
            };

            // ---- Ninjutsu: general tree ----
            yield return new NinjaPerk
            {
                Code = SwiftSeals,
                Skill = NJ,
                Name = "Swift Seals",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "Elemental ninjutsu recharge 10% faster per rank."
            };
            yield return new NinjaPerk
            {
                Code = LongReach,
                Skill = NJ,
                Name = "Long Reach",
                MaxRank = 2,
                Col = 1,
                Row = 1,
                Requires = new[] { SwiftSeals },
                Description = "Elemental ninjutsu reach 20% further per rank."
            };
            yield return new NinjaPerk
            {
                Code = ChakraDensity,
                Skill = NJ,
                Name = "Chakra Density",
                MaxRank = 3,
                Col = 3,
                Row = 1,
                Requires = new[] { SwiftSeals },
                Description = "All elemental ninjutsu deal 5% more damage per rank."
            };
            yield return new NinjaPerk
            {
                Code = ElementalHarmony,
                Skill = NJ,
                Name = "Elemental Harmony",
                MaxRank = 1,
                Col = 2,
                Row = 2,
                Requires = new[] { LongReach, ChakraDensity },
                Description = "Your element-advantage bonus against other ninjas is doubled."
            };

            // ---- Ninjutsu: one subtree per element ----
            var special = new Dictionary<string, (string name, string desc)>
            {
                [NatureSystem.Fire] = ("Comet Flight", "Fire projectiles fly 15% faster per rank."),
                [NatureSystem.Water] = ("Riptide", "Water projectiles knock back 30% harder per rank."),
                [NatureSystem.Earth] = ("Crushing Weight", "Earth projectiles that slow stagger 0.5 seconds longer per rank."),
                [NatureSystem.Wind] = ("Gale Reach", "Wind projectiles fly 25% further per rank."),
                [NatureSystem.Lightning] = ("Forked Spark", "Lightning projectiles that chain jump 3 blocks further and deal 25% more chain damage per rank."),
            };
            var power = new Dictionary<string, string>
            {
                [NatureSystem.Fire] = "Kindled Flame",
                [NatureSystem.Water] = "Pressure Stream",
                [NatureSystem.Earth] = "Heavy Stone",
                [NatureSystem.Wind] = "Keen Edge",
                [NatureSystem.Lightning] = "Static Surge",
            };
            foreach (var n in NatureSystem.Natures)
            {
                yield return new NinjaPerk
                {
                    Code = ElementPower(n.Code),
                    Skill = NJ,
                    Branch = n.Code,
                    Name = power[n.Code],
                    MaxRank = 3,
                    Col = 2,
                    Row = 0,
                    Description = $"{n.Name} ninjutsu deal 10% more damage per rank (Elemental Beatdown and the named {n.Name} projectiles)."
                };
                yield return new NinjaPerk
                {
                    Code = ElementSpecial(n.Code),
                    Skill = NJ,
                    Branch = n.Code,
                    Name = special[n.Code].name,
                    MaxRank = 2,
                    Col = 2,
                    Row = 1,
                    Requires = new[] { ElementPower(n.Code) },
                    Description = special[n.Code].desc
                };
            }

            // ---- Genjutsu: General tab (every genjutsu) ----
            yield return new NinjaPerk
            {
                Code = GenjutsuAdept,
                Skill = GJ,
                Name = "Genjutsu Adept",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "All genjutsu last 10% longer per rank."
            };
            yield return new NinjaPerk
            {
                Code = GenjutsuKnowledge,
                Skill = GJ,
                Name = "Genjutsu Knowledge",
                MaxRank = 2,
                Col = 4,
                Row = 0,
                Description = "Genjutsu cast on you last 15% shorter per rank."
            };
            yield return new NinjaPerk
            {
                Code = GenjutsuFlow,
                Skill = GJ,
                Name = "Genjutsu Flow",
                MaxRank = 2,
                Col = 1,
                Row = 1,
                Requires = new[] { GenjutsuAdept },
                Description = "Genjutsu reach 20% further (range and radius) per rank."
            };
            yield return new NinjaPerk
            {
                Code = QuickenIllusion,
                Skill = GJ,
                Name = "Quicken Illusion",
                MaxRank = 2,
                Col = 3,
                Row = 1,
                Requires = new[] { GenjutsuAdept },
                Description = "Genjutsu recharge 15% faster per rank."
            };
            yield return new NinjaPerk
            {
                Code = GenjutsuCounter,
                Skill = GJ,
                Name = "Genjutsu Counter",
                MaxRank = 1,
                Col = 4,
                Row = 2,
                Requires = new[] { GenjutsuKnowledge },
                Description = "Genjutsu Release (Kai) costs you half, and nothing can catch you again for 3 seconds after."
            };
            yield return new NinjaPerk
            {
                Code = SturdyIllusion,
                Skill = GJ,
                Name = "Sturdy Illusion",
                MaxRank = 1,
                Col = 1,
                Row = 2,
                Requires = new[] { GenjutsuFlow },
                Description = "Pain breaks your genjutsu half as fast, and a victim's Kai fails 20% of the time."
            };
            yield return new NinjaPerk
            {
                Code = ResilientGenjutsu,
                Skill = GJ,
                Name = "Resilient Genjutsu",
                MaxRank = 2,
                Col = 3,
                Row = 2,
                Requires = new[] { QuickenIllusion },
                Description = "Your victims pay 50% more chakra per rank to break free with Kai."
            };
            yield return new NinjaPerk
            {
                Code = GreaterMastery,
                Skill = GJ,
                Name = "Greater Mastery",
                MaxRank = 1,
                Col = 2,
                Row = 3,
                Requires = new[] { SturdyIllusion, ResilientGenjutsu },
                Description = "Your genjutsu work one proficiency tier higher (Master becomes 135% power)."
            };

            // ---- Genjutsu: one tab per subtype (Branch = the subtype tag) ----
            var focusText = new Dictionary<string, string>
            {
                [JutsuTags.Compulsion] = "Compulsion genjutsu (Hell Viewing) last 10% longer and cost 10% less chakra per rank.",
                [JutsuTags.Doujutsu] = "Doujutsu genjutsu (Fright, Body Binding Stare) last 10% longer and cost 10% less per rank; eye ninjutsu (Byakugan, Owl's and Cat's Eyes) drain 10% less.",
                [JutsuTags.Phantasm] = "Phantasm genjutsu (Hand Motion Confusion) last 10% longer and cost 10% less chakra per rank.",
            };
            foreach (var sub in GenjutsuSubtypes)
                yield return new NinjaPerk
                {
                    Code = TechniqueFocus(sub),
                    Skill = GJ,
                    Branch = sub,
                    Name = "Technique Focus: " + JutsuTags.Name(sub),
                    MaxRank = 3,
                    Col = 2,
                    Row = 0,
                    Description = focusText[sub]
                };
            yield return new NinjaPerk
            {
                Code = ChakraPenetration,
                Skill = GJ,
                Branch = JutsuTags.Compulsion,
                Name = "Chakra Penetration",
                MaxRank = 2,
                Col = 2,
                Row = 1,
                Requires = new[] { TechniqueFocus(JutsuTags.Compulsion) },
                Description = "Against other ninja, your compulsions ignore 2 levels of their Genjutsu lead per rank."
            };
            yield return new NinjaPerk
            {
                Code = EternalGenjutsu,
                Skill = GJ,
                Branch = JutsuTags.Compulsion,
                Name = "Eternal Genjutsu",
                MaxRank = 1,
                Col = 2,
                Row = 2,
                Requires = new[] { ChakraPenetration },
                Description = "Compulsion genjutsu last 50% longer."
            };
            yield return new NinjaPerk
            {
                Code = DoujutsuProficiency,
                Skill = GJ,
                Branch = JutsuTags.Doujutsu,
                Name = "Doujutsu Proficiency",
                MaxRank = 2,
                Col = 2,
                Row = 1,
                Requires = new[] { TechniqueFocus(JutsuTags.Doujutsu) },
                Description = "Gaze genjutsu reach 25% further and are 50% easier to aim per rank."
            };
            yield return new NinjaPerk
            {
                Code = HiddenGaze,
                Skill = GJ,
                Branch = JutsuTags.Doujutsu,
                Name = "Hidden Gaze",
                MaxRank = 1,
                Col = 2,
                Row = 2,
                Requires = new[] { DoujutsuProficiency },
                Description = "Gaze genjutsu catch ninjas who are not looking at you."
            };
            yield return new NinjaPerk
            {
                Code = ExtendTechnique,
                Skill = GJ,
                Branch = JutsuTags.Phantasm,
                Name = "Extend Technique",
                MaxRank = 1,
                Col = 1,
                Row = 1,
                Requires = new[] { TechniqueFocus(JutsuTags.Phantasm) },
                Description = "Hand Motion Confusion covers your next two jutsu, and phantasms last 50% longer."
            };
            yield return new NinjaPerk
            {
                Code = SubduedIllusion,
                Skill = GJ,
                Branch = JutsuTags.Phantasm,
                Name = "Subdued Illusion",
                MaxRank = 1,
                Col = 3,
                Row = 1,
                Requires = new[] { TechniqueFocus(JutsuTags.Phantasm) },
                Description = "Your victims get no warning that they are in a genjutsu and no Kai hint on screen (Kai still works)."
            };

            // ---- Taijutsu: Shurikenjutsu tab (thrown weapons and thrown techniques) ----
            string SJ = JutsuTags.Shurikenjutsu;
            yield return new NinjaPerk
            {
                Code = NinWeapons,
                Skill = TJ,
                Branch = SJ,
                Name = "Nin Weapons Proficiency",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "Thrown kunai, shuriken, senbon and fuma deal 10% more damage per rank."
            };
            yield return new NinjaPerk
            {
                Code = FarShot,
                Skill = TJ,
                Branch = SJ,
                Name = "Far Shot",
                MaxRank = 2,
                Col = 1,
                Row = 1,
                Requires = new[] { NinWeapons },
                Description = "Throws fly 15% faster per rank, so they go further and drop less."
            };
            yield return new NinjaPerk
            {
                Code = PointBlankShot,
                Skill = TJ,
                Branch = SJ,
                Name = "Point Blank Shot",
                MaxRank = 1,
                Col = 3,
                Row = 1,
                Requires = new[] { NinWeapons },
                Description = "Thrown weapons deal 25% more damage to targets within 5 blocks."
            };
            yield return new NinjaPerk
            {
                Code = PowerCritical,
                Skill = TJ,
                Branch = SJ,
                Name = "Power Critical",
                MaxRank = 2,
                Col = 1,
                Row = 2,
                Requires = new[] { FarShot },
                Description = "Each thrown hit has a 10% chance per rank to deal double damage."
            };
            yield return new NinjaPerk
            {
                Code = RapidShot,
                Skill = TJ,
                Branch = SJ,
                Name = "Rapid Shot",
                MaxRank = 1,
                Col = 3,
                Row = 2,
                Requires = new[] { PointBlankShot },
                Description = "Throws are ready 30% sooner."
            };
            yield return new NinjaPerk
            {
                Code = RangedMastery,
                Skill = TJ,
                Branch = SJ,
                Name = "Ranged Mastery",
                MaxRank = 1,
                Col = 2,
                Row = 3,
                Requires = new[] { RapidShot, PowerCritical },
                Description = "Taijutsu Strikes readied onto a throw get a further 25% damage."
            };
        }

        public static NinjaPerk Get(string code) => Perks.FirstOrDefault(p => p.Code == code);

        public static int GetRank(Entity e, string perk)
            => e?.WatchedAttributes.GetTreeAttribute(SkillSystem.AttrKey)?.GetInt(RankKey(perk)) ?? 0;

        // "perk-" + code, built once per perk instead of on every read (read several times per tick).
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> rankKeys = new();
        static string RankKey(string perk) => perk == null ? "perk-" : rankKeys.GetOrAdd(perk, p => "perk-" + p);

        public enum PerkState { Owned, Maxed, Available, NeedsPoints, Locked, Placeholder }

        public static PerkState GetState(Entity e, NinjaPerk p)
        {
            if (p.Placeholder) return PerkState.Placeholder;
            if (p.Branch != null && p.Skill == SkillSystem.Ninjutsu && !NatureSystem.GetKnown(e).Contains(p.Branch)) return PerkState.Locked;
            int rank = GetRank(e, p.Code);
            if (rank >= p.MaxRank) return PerkState.Maxed;
            if (p.Requires.Any(r => GetRank(e, r) <= 0)) return rank > 0 ? PerkState.Owned : PerkState.Locked;
            if (SkillSystem.GetPoints(e, p.Skill) <= 0) return rank > 0 ? PerkState.Owned : PerkState.NeedsPoints;
            return PerkState.Available;
        }

        ChakraSystem chakra;

        public override double ExecuteOrder() => 0.08;

        public override void StartServerSide(ICoreServerAPI api)
        {
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            api.Network.GetChannel(ChakraSystem.ChannelName).SetMessageHandler<BuyPerkPacket>(OnBuyPerk);
            api.Event.PlayerJoin += RefundRetiredPerks;
        }

        /// <summary>Gives back points spent on perks that no longer exist (e.g. Light Footing).</summary>
        void RefundRetiredPerks(IServerPlayer player)
        {
            var e = player.Entity;
            var tree = e?.WatchedAttributes.GetTreeAttribute(SkillSystem.AttrKey);
            if (tree == null) return;

            int ranks = tree.GetInt("perk-" + LightFooting);
            if (ranks <= 0) return;

            tree.SetInt("perk-" + LightFooting, 0);
            tree.SetInt(SkillSystem.ChakraControl + "-points", tree.GetInt(SkillSystem.ChakraControl + "-points") + ranks);
            e.WatchedAttributes.MarkPathDirty(SkillSystem.AttrKey);
            player.SendMessage(0, $"Light Footing was replaced by Control Efficiency. Your {ranks} Chakra Control point(s) were refunded.", EnumChatType.Notification);
        }

        /// <summary>Chakra cost multiplier from the Chakra Control efficiency perk for a skill branch.</summary>
        public static float BranchCostMul(Entity e, string skill)
            => Math.Max(0f, 1f - EfficiencyPerRank * GetRank(e, Efficiency(skill)));

        /// <summary>Perk tabs for a skill: (null, "General") first, then its sub-trees. One entry = no tabs.</summary>
        public static IEnumerable<(string code, string name)> Branches(Entity e, string skill)
        {
            yield return (null, "General");
            if (skill == SkillSystem.Ninjutsu)
                foreach (var k in NatureSystem.GetKnown(e)) yield return (k, NatureSystem.Get(k)?.Name ?? k);
            else if (skill == SkillSystem.Genjutsu)
                foreach (var sub in GenjutsuSubtypes) yield return (sub, JutsuTags.Name(sub));
            else if (skill == SkillSystem.Taijutsu)
                yield return (JutsuTags.Shurikenjutsu, JutsuTags.Name(JutsuTags.Shurikenjutsu));
            else if (skill == SkillSystem.Fuinjutsu)
                foreach (var tab in FuinjutsuPerks.Tabs()) yield return tab;
        }

        // ---------------- Category (tag) effects, shared by the systems that use them ----------------

        static int Rank(Entity e, string perk) => GetRank(e, perk);

        /// <summary>The Genjutsu subtype tag of a jutsu (Compulsion, Doujutsu, Phantasm), or null.</summary>
        public static string GenjutsuSubtype(string code)
        {
            var j = JutsuCatalog.Get(code);
            if (j == null) return null;
            foreach (var sub in GenjutsuSubtypes) if (j.HasTag(sub)) return sub;
            return null;
        }

        /// <summary>Chakra cost multiplier from Technique Focus for the jutsu's subtype (genjutsu and eye ninjutsu).</summary>
        public static float TagCostMul(Entity e, string code)
        {
            string sub = GenjutsuSubtype(code);
            return sub == null ? 1f : Math.Max(0f, 1f - TechniqueFocusCostCut * Rank(e, TechniqueFocus(sub)));
        }

        /// <summary>Genjutsu duration multiplier: Genjutsu Adept, Technique Focus, Eternal Genjutsu, Extend Technique.</summary>
        public static float GenjutsuDurationMul(Entity e, string code)
        {
            string sub = GenjutsuSubtype(code);
            float mul = 1f + GenjutsuAdeptDuration * Rank(e, GenjutsuAdept);
            if (sub != null) mul += TechniqueFocusDuration * Rank(e, TechniqueFocus(sub));
            if (sub == JutsuTags.Compulsion && Rank(e, EternalGenjutsu) > 0) mul *= 1f + EternalGenjutsuDuration;
            if (sub == JutsuTags.Phantasm && Rank(e, ExtendTechnique) > 0) mul *= 1f + ExtendTechniqueDuration;
            return mul;
        }

        /// <summary>Genjutsu reach multiplier: Genjutsu Flow, plus Doujutsu Proficiency for gaze genjutsu.</summary>
        public static float GenjutsuReachMul(Entity e, string code)
        {
            float mul = 1f + GenjutsuFlowReach * Rank(e, GenjutsuFlow);
            if (GenjutsuSubtype(code) == JutsuTags.Doujutsu) mul += DoujutsuProficiencyReach * Rank(e, DoujutsuProficiency);
            return mul;
        }

        public static float GenjutsuCooldownMul(Entity e)
            => Math.Max(0.2f, 1f - QuickenIllusionCooldownCut * Rank(e, QuickenIllusion));

        /// <summary>Victim side: Genjutsu Knowledge shortens genjutsu cast on you.</summary>
        public static float GenjutsuTakenMul(Entity victim)
            => Math.Max(0.1f, 1f - GenjutsuKnowledgeCut * Rank(victim, GenjutsuKnowledge));

        /// <summary>Greater Mastery: genjutsu count one proficiency tier higher.</summary>
        public static int BonusTiers(Entity e, string code)
            => (Rank(e, GreaterMastery) > 0 && JutsuCatalog.Get(code)?.Skill == SkillSystem.Genjutsu ? 1 : 0)
             + FuinjutsuPerks.BonusTiers(e, code);

        /// <summary>Shurikenjutsu: Nin Weapons Proficiency damage multiplier for thrown tools.</summary>
        public static float ThrownDamageMul(Entity e) => 1f + NinWeaponsDamage * Rank(e, NinWeapons);
        public static float ThrownSpeedMul(Entity e) => 1f + FarShotSpeed * Rank(e, FarShot);
        public static float ThrowWindupMul(Entity e) => Math.Max(0.1f, 1f - RapidShotWindupCut * Rank(e, RapidShot));

        void OnBuyPerk(IServerPlayer player, BuyPerkPacket packet)
        {
            var e = player.Entity;
            var perk = Get(packet?.Perk);
            if (e == null || perk == null) return;

            if (GetState(e, perk) != PerkState.Available)
            {
                player.SendIngameError("shinobiarts-perk", $"Can't learn {perk.Name} right now.");
                return;
            }

            var tree = e.WatchedAttributes.GetTreeAttribute(SkillSystem.AttrKey);
            tree.SetInt(perk.Skill + "-points", tree.GetInt(perk.Skill + "-points") - 1);
            tree.SetInt("perk-" + perk.Code, tree.GetInt("perk-" + perk.Code) + 1);
            e.WatchedAttributes.MarkPathDirty(SkillSystem.AttrKey);

            if (perk.Code == DeepReserves) chakra.AddMax(e, chakra.Config.DeepReservesMaxPerRank);
            if (perk.Code == BoundlessReserves) chakra.AddMax(e, BoundlessReservesMax);
        }
    }
}

