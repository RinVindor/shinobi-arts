using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    /// <summary>
    /// Perk effects keyed by what a jutsu is, not by which jutsu it is. Every jutsu system asks
    /// these helpers for its multipliers with the jutsu's code; the helpers read the jutsu's skill,
    /// subtypes, descriptors, natures and clan from the catalogue and add up the perks that cover
    /// them. A jutsu added later gets the perks of its tags with no extra code.
    ///
    /// Shared hooks: <see cref="ProficiencySystem.CostMul"/> (chakra cost and drain),
    /// <see cref="ProficiencySystem.Power"/> and <see cref="PerkSystem.BonusTiers"/> (strength and
    /// mastery tier). Cooldown, reach, duration, area and damage are read by each system once.
    ///
    /// Stacking: a jutsu with several subtypes uses its best matching Technique Focus, never the sum.
    /// </summary>
    public static class JutsuMods
    {
        /// <summary>Lowest share of the base chakra cost that perks can bring a jutsu to (Efficiency included).</summary>
        public const float MinCostShare = 0.5f;

        static int Rank(Entity e, string perk) => PerkSystem.GetRank(e, perk);

        static JutsuInfo Info(string code) => code == null ? null : JutsuCatalog.Get(code);

        /// <summary>The jutsu's skill line; the plain nature bolts ("bolt-fire") are Ninjutsu without a catalogue entry.</summary>
        static string SkillOf(string code)
            => Info(code)?.Skill ?? (code != null && code.StartsWith(ProficiencySystem.Bolt(""), StringComparison.Ordinal) ? SkillSystem.Ninjutsu : null);

        static bool Has(JutsuInfo j, string tag) => j != null && j.HasTag(tag);

        // ---------------- What a jutsu is ----------------

        /// <summary>The basic natures a jutsu uses: its nature subtypes, the natures inside a release, or its element.</summary>
        public static IEnumerable<string> NaturesOf(string code)
        {
            var j = Info(code);
            if (j == null) yield break;
            var seen = new HashSet<string>();
            foreach (string tag in j.Subtypes)
            {
                if (NatureSystem.Get(tag) != null) { if (seen.Add(tag)) yield return tag; }
                else if (KekkeiGenkai.Exists(tag))
                    foreach (string n in KekkeiGenkai.NaturesOf(tag)) if (seen.Add(n)) yield return n;
            }
            if (j.Element != null && NatureSystem.Get(j.Element) != null && seen.Add(j.Element)) yield return j.Element;
        }

        /// <summary>True for a Ninjutsu with no subtype of its own (Clone, Transformation, Body Replacement...), which ND20 counts as Universal.</summary>
        public static bool IsUniversalNinjutsu(JutsuInfo j)
            => j != null && j.Skill == SkillSystem.Ninjutsu
               && j.Subtypes.All(t => t == JutsuTags.Universal) && j.Element == null;

        /// <summary>True for painted-seal Fūinjutsu.</summary>
        public static bool IsSealJutsu(string code) => FuinSeals.Get(code) != null;

        /// <summary>The Technique Focus perks that cover a jutsu (each a perk code), in no particular order.</summary>
        public static IEnumerable<string> FocusPerksFor(JutsuInfo j)
        {
            if (j == null) yield break;
            if (j.Skill == SkillSystem.Genjutsu || j.HasTag(JutsuTags.Doujutsu))
            {
                // Genjutsu subtypes keep their own codes; the Doujutsu focus also covers eye ninjutsu.
                foreach (string sub in PerkSystem.GenjutsuSubtypes)
                    if (j.HasTag(sub)) yield return PerkSystem.TechniqueFocus(sub);
                if (j.Skill == SkillSystem.Genjutsu && j.HasTag(JutsuTags.Universal)) yield return PerkSystem.GenjutsuUniversalFocus;
            }
            if (j.Skill == SkillSystem.Ninjutsu)
            {
                if (IsUniversalNinjutsu(j)) yield return PerkSystem.NinjutsuUniversalFocus;
                foreach (string sub in PerkSystem.NinjutsuFocusSubtypes)
                    if (j.HasTag(sub)) yield return PerkSystem.TechniqueFocus(sub);
            }
            else if (j.Skill == SkillSystem.Taijutsu)
            {
                foreach (string sub in PerkSystem.TaijutsuFocusSubtypes)
                    if (j.HasTag(sub)) yield return PerkSystem.TechniqueFocus(sub);
            }
            else if (j.Skill == SkillSystem.ChakraControl)
            {
                foreach (string sub in PerkSystem.ControlFocusSubtypes)
                    if (j.HasTag(sub)) yield return PerkSystem.TechniqueFocus(sub);
            }
            else if (j.Skill == SkillSystem.Fuinjutsu)
            {
                if (IsSealJutsu(j.Code)) yield return PerkSystem.TechniqueFocus(PerkSystem.SealsTab);
                if (j.HasTag(JutsuTags.AdvancedSeal)) yield return PerkSystem.TechniqueFocus(JutsuTags.AdvancedSeal);
            }
        }

        /// <summary>The best Technique Focus perk the player has ranks in for this jutsu, and its rank.</summary>
        static (string perk, int rank) BestFocus(Entity e, JutsuInfo j)
        {
            string best = null;
            int bestRank = 0;
            foreach (string perk in FocusPerksFor(j))
            {
                int r = Rank(e, perk);
                if (r > bestRank) { best = perk; bestRank = r; }
            }
            return (best, bestRank);
        }

        static bool IsGenjutsuFocus(string perk)
            => perk == PerkSystem.GenjutsuUniversalFocus || PerkSystem.GenjutsuSubtypes.Any(s => PerkSystem.TechniqueFocus(s) == perk);

        /// <summary>Clan Heritage rank that applies: the jutsu belongs to the player's own clan and the perk is bought in the jutsu's skill.</summary>
        static int HeritageRank(Entity e, JutsuInfo j)
        {
            if (j == null) return 0;
            string clan = ClanHooks.ClanOfJutsu(j.Code);
            if (clan == null || clan != ClanHooks.GetClan(e)) return 0;
            return Rank(e, PerkSystem.ClanHeritage(j.Skill));
        }

        /// <summary>Best nature perk rank among the jutsu's natures.</summary>
        static int BestNatureRank(Entity e, string code, System.Func<string, string> perkOf, string natureHint = null)
        {
            int best = natureHint != null ? Rank(e, perkOf(natureHint)) : 0;
            foreach (string n in NaturesOf(code)) best = Math.Max(best, Rank(e, perkOf(n)));
            return best;
        }

        /// <summary>
        /// Jutsu whose damage already takes the nature and Chakra Density perks through <see cref="DamageMul"/>.
        /// They skip the nature Power bonus on <see cref="PowerMul"/>, so damage is not counted twice.
        /// </summary>
        static bool HasOwnDamage(string code)
        {
            var ej = ElementalJutsu.Get(code);
            if (ej != null) return ej.Kind != ElementalKind.Shield;
            return ElementalBeatdown.Is(code) || ClanNinjutsu.Is(code) || code.StartsWith(ProficiencySystem.Bolt(""), StringComparison.Ordinal);
        }

        // ---------------- Shared hooks ----------------

        /// <summary>Chakra cost and drain multiplier from Technique Focus, Nature Affinity and Clan Heritage.</summary>
        public static float CostMul(Entity e, string code)
        {
            var j = Info(code);
            if (e == null || j == null) return 1f;
            float cut = 0f;
            var (focus, focusRank) = BestFocus(e, j);
            if (focusRank > 0)
            {
                float perRank = IsGenjutsuFocus(focus) || focus == PerkSystem.TechniqueFocus(JutsuTags.Body)
                    ? PerkSystem.TechniqueFocusCostCut : PerkSystem.BroadFocusCostCut;
                cut += perRank * focusRank;
            }
            cut += PerkSystem.NatureAffinityCostCut * BestNatureRank(e, code, PerkSystem.NatureAffinity);
            cut += PerkSystem.ClanHeritageCostCut * HeritageRank(e, j);
            if (cut <= 0f) return 1f;
            // Never below MinCostShare of the base cost together with the skill's Efficiency perk.
            float branch = Math.Max(0.01f, PerkSystem.BranchCostMul(e, j.Skill));
            return Math.Max(MinCostShare / branch, 1f - cut);
        }

        /// <summary>Strength multiplier (scales damage, reach and duration of jutsu that use Power).</summary>
        public static float PowerMul(Entity e, string code)
        {
            var j = Info(code);
            if (e == null || j == null) return 1f;
            float bonus = 0f;
            var (focus, focusRank) = BestFocus(e, j);
            if (focusRank > 0 && !IsGenjutsuFocus(focus) && focus != PerkSystem.TechniqueFocus(JutsuTags.Body)
                && focus != PerkSystem.TechniqueFocus(JutsuTags.Spirit))
                bonus += (focus == PerkSystem.TechniqueFocus(JutsuTags.Mobility) ? PerkSystem.MobilityFocusPower : PerkSystem.BroadFocusPower) * focusRank;
            if (!HasOwnDamage(code))
                bonus += PerkSystem.ElementPowerUtility * BestNatureRank(e, code, PerkSystem.ElementPower);
            bonus += PerkSystem.ClanHeritagePower * HeritageRank(e, j);
            return 1f + bonus;
        }

        /// <summary>Extra mastery tiers: Heighten Technique (Ninjutsu, Taijutsu) and Elemental Mastery (that nature).</summary>
        public static int BonusTiers(Entity e, string code)
        {
            var j = Info(code);
            if (e == null || j == null) return 0;
            int tiers = 0;
            if (j.Skill == SkillSystem.Ninjutsu && Rank(e, PerkSystem.HeightenNinjutsu) > 0) tiers++;
            if (j.Skill == SkillSystem.Taijutsu && Rank(e, PerkSystem.HeightenTaijutsu) > 0) tiers++;
            if (BestNatureRank(e, code, PerkSystem.ElementMastery) > 0) tiers++;
            return tiers;
        }

        /// <summary>Recharge time multiplier: Swift Seals (Ninjutsu), Quicken Illusion (Genjutsu).</summary>
        public static float CooldownMul(Entity e, string code)
        {
            string skill = SkillOf(code);
            float cut = skill switch
            {
                SkillSystem.Ninjutsu => PerkSystem.SwiftSealsCooldownCut * Rank(e, PerkSystem.SwiftSeals),
                SkillSystem.Genjutsu => PerkSystem.QuickenIllusionCooldownCut * Rank(e, PerkSystem.QuickenIllusion),
                _ => 0f
            };
            return Math.Max(0.2f, 1f - cut);
        }

        /// <summary>Range / reach multiplier: Long Reach, Long Shadow, Genjutsu Flow, Doujutsu Proficiency, Technique Focus: Spirit.</summary>
        public static float ReachMul(Entity e, string code)
        {
            var j = Info(code);
            string skill = SkillOf(code);
            if (e == null || skill == null) return 1f;
            float mul = 1f;
            if (skill == SkillSystem.Ninjutsu)
            {
                mul += PerkSystem.LongReachRange * Rank(e, PerkSystem.LongReach);
                if (Has(j, JutsuTags.Shadow)) mul += PerkSystem.LongShadowReach * Rank(e, PerkSystem.LongShadow);
            }
            else if (skill == SkillSystem.Genjutsu)
            {
                mul += PerkSystem.GenjutsuFlowReach * Rank(e, PerkSystem.GenjutsuFlow);
                if (Has(j, JutsuTags.Doujutsu)) mul += PerkSystem.DoujutsuProficiencyReach * Rank(e, PerkSystem.DoujutsuProficiency);
            }
            if (Has(j, JutsuTags.Spirit)) mul += PerkSystem.SpiritFocusReach * Rank(e, PerkSystem.TechniqueFocus(JutsuTags.Spirit));
            return mul;
        }

        /// <summary>Duration multiplier: Extend Ninjutsu, the genjutsu duration perks, Lasting Seals, Dread.</summary>
        public static float DurationMul(Entity e, string code)
        {
            var j = Info(code);
            if (e == null || j == null) return 1f;
            float mul = 1f;
            switch (j.Skill)
            {
                case SkillSystem.Ninjutsu:
                    mul += PerkSystem.ExtendNinjutsuDuration * Rank(e, PerkSystem.ExtendNinjutsu);
                    break;
                case SkillSystem.Genjutsu:
                    mul *= PerkSystem.GenjutsuDurationMul(e, code);
                    break;
                case SkillSystem.Fuinjutsu:
                    if (IsSealJutsu(code)) mul += PerkSystem.LastingSealsDuration * Rank(e, PerkSystem.LastingSeals);
                    break;
            }
            if (j.HasTag(Descriptors.Fear)) mul += PerkSystem.DreadDuration * Rank(e, PerkSystem.Dread);
            return mul;
        }

        /// <summary>Area multiplier (radius, width, length of an area): Widen Ninjutsu, Widen Illusion.</summary>
        public static float AreaMul(Entity e, string code)
        {
            string skill = SkillOf(code);
            return skill switch
            {
                SkillSystem.Ninjutsu => 1f + PerkSystem.WidenArea * Rank(e, PerkSystem.WidenNinjutsu),
                SkillSystem.Genjutsu => 1f + PerkSystem.WidenArea * Rank(e, PerkSystem.WidenGenjutsu),
                _ => 1f
            };
        }

        /// <summary>
        /// Damage (and healing) multiplier. Ninjutsu: Chakra Density and the best nature Power perk.
        /// Taijutsu: Heavy Hands and the descriptor perks (Hardened Fists for [Punch], Whirlwind Legs for
        /// [Kick], Weapon Focus for [Armed]). <paramref name="natureHint"/> names the nature of a bolt
        /// whose code is not in the catalogue.
        /// </summary>
        public static float DamageMul(Entity e, string code, string natureHint = null)
        {
            var j = Info(code);
            if (e == null) return 1f;
            string skill = SkillOf(code) ?? (natureHint != null ? SkillSystem.Ninjutsu : null);
            float mul = 1f;
            if (skill == SkillSystem.Ninjutsu)
            {
                mul += PerkSystem.ChakraDensityDamage * Rank(e, PerkSystem.ChakraDensity);
                mul += PerkSystem.ElementPowerDamage * BestNatureRank(e, code, PerkSystem.ElementPower, natureHint);
            }
            else if (skill == SkillSystem.Taijutsu)
            {
                mul += PerkSystem.HeavyHandsDamage * Rank(e, PerkSystem.HeavyHands);
                if (Has(j, Descriptors.Punch)) mul += PerkSystem.PunchTechniqueDamage * Rank(e, PerkSystem.HardenedFists);
                if (Has(j, Descriptors.Kick)) mul += PerkSystem.WhirlwindLegsBonus * Rank(e, PerkSystem.WhirlwindLegs);
                if (Has(j, Descriptors.Armed)) mul += PerkSystem.WeaponFocusDamage * Rank(e, PerkSystem.WeaponFocus);
            }
            return mul;
        }

        /// <summary>Knockback multiplier for Taijutsu: Follow-Through, Whirlwind Legs for [Kick].</summary>
        public static float KnockbackMul(Entity e, string code)
        {
            var j = Info(code);
            float mul = 1f + PerkSystem.FollowThroughKnockback * Rank(e, PerkSystem.FollowThrough);
            if (j != null && j.HasTag(Descriptors.Kick)) mul *= 1f + PerkSystem.WhirlwindLegsBonus * Rank(e, PerkSystem.WhirlwindLegs);
            return mul;
        }

        /// <summary>Health restored per chakra multiplier for medical jutsu (Healing Hands).</summary>
        public static float HealPerChakraMul(Entity e, string code)
            => Has(Info(code), JutsuTags.Medical) ? 1f + PerkSystem.HealingHandsBonus * Rank(e, PerkSystem.HealingHands) : 1f;

        /// <summary>Seconds a primed Body Replacement stays ready: tier, Extend Ninjutsu and Quick Swap.</summary>
        public static float KawarimiWindow(ShinobiConfig cfg, Entity e, int tier)
            => (cfg.KawarimiWindowSeconds + cfg.KawarimiWindowPerTier * tier) * DurationMul(e, AbilitySystem.Kawarimi)
               * (1f + PerkSystem.QuickSwapWindow * Rank(e, PerkSystem.QuickSwap));

        // ---------------- XP and mastery ----------------

        /// <summary>Skill XP multiplier from the skill's Adept perk.</summary>
        public static float SkillXpMul(Entity e, string skill)
        {
            string adept = PerkSystem.AdeptOf(skill);
            return adept == null ? 1f : 1f + PerkSystem.AdeptXpOf(skill) * Rank(e, adept);
        }

        /// <summary>Jutsu mastery multiplier from the Adept perk of the jutsu's skill.</summary>
        public static float MasteryMul(Entity e, string code)
        {
            string skill = Info(code)?.Skill;
            return skill == null ? 1f : SkillXpMul(e, skill);
        }

        // ---------------- Hand seals ----------------

        /// <summary>Mastery tier from which this player's jutsu weave their seals by themselves (One-Handed Seals rank 2: one tier sooner).</summary>
        public static int AutoSealTier(ShinobiConfig cfg, Entity e)
            => Math.Max(0, cfg.AutoSealTier - (Rank(e, PerkSystem.OneHandedSeals) >= 2 ? 1 : 0));

        /// <summary>Time to weave hand seals multiplier (One-Handed Seals).</summary>
        public static float SealTimeMul(Entity e) => 1f + PerkSystem.OneHandedSealsTime * Rank(e, PerkSystem.OneHandedSeals);
    }
}
