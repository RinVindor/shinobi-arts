using System;
using System.Collections.Generic;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    /// <summary>
    /// Utility jutsu that work the world rather than fight.
    ///
    /// Katon: Tsuufuuka no Jutsu (Gout of Fire Technique). D-rank Ninjutsu (Fire), half-seals, concentration.
    /// Source: ND20 Redux v1.30 p.205 "Tsuufuuka no Jutsu (Gout of Fire Technique)": Rank 1, cost 3, range 0 ft,
    /// Line, Concentration (up to 10 rounds), Half-Seals, Concentration, Mastery: a very short stream of fire from the
    /// mouth against a creature in the same square or an object within 1 ft; flammable things catch fire and metal
    /// grows hotter each round. Here: a toggle. While it is on, a short flame plays on the block you look at
    /// (within a few blocks): metal there (an anvil's work item, a forge's contents, ingots on the ground) heats up
    /// to a ceiling set by mastery, firepits, forges and torches light, snow and ice melt, and a creature right in
    /// front is scorched. It ends by itself after ten rounds (60 seconds). Cooking is left to the firepit.
    ///
    /// Doton: Kaikon no Jutsu (Land Cultivation Technique). D-rank Ninjutsu (Earth), hand seals.
    /// Source: not in ND20 or Narutopedia (custom); named for the Japanese word for breaking new farmland, D rank and the ND20
    /// D-rank median (rank 2) chosen for a utility technique. Turns the soil around the spot you aim at into
    /// farmland that keeps its fertility, like a hoe over an area that grows with mastery. At Master it also
    /// returns some of the farmland's spent nutrients, never above what that soil holds naturally.
    /// </summary>
    public static class WorldJutsu
    {
        public const string Tsuufuuka = "tsuufuuka";
        public const string Kaikon = "kaikon";

        /// <summary>Kaikon's rank on the ND20 scale (D-rank median), so it unlocks at Ninjutsu 2.</summary>
        public const int KaikonRank = 2;

        public static bool Is(string code) => code == Tsuufuuka || code == Kaikon;

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = Tsuufuuka,
                English = "Gout of Fire Technique",
                Romaji = "Katon: Tsuufuuka no Jutsu",
                Rank = "D",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Fire
            };
            yield return new JutsuInfo
            {
                Code = Kaikon,
                English = "Land Cultivation Technique",
                Romaji = "Doton: Kaikon no Jutsu",
                Rank = "D",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true,
                Element = NatureSystem.Earth
            };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = Tsuufuuka,
                Name = "Gout of Fire",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 0,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0,
                Nature = NatureSystem.Fire
            };
            yield return new NinjaAbility
            {
                Code = Kaikon,
                Name = "Land Cultivation",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = KaikonRank,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Nature = NatureSystem.Earth
            };
        }

        public static string Improves(string code) => code switch
        {
            Tsuufuuka => "heats metal faster and hotter (copper and bronze at Beginner, iron and steel from Expert), lower chakra drain; seals become automatic at Adept",
            Kaikon => "tills a wider patch, shorter cooldown, cheaper; at Master it also restores spent soil nutrients; seals become automatic at Adept",
            _ => null
        };

        static int Tier(Entity e, string code) => ProficiencySystem.GetTier(e, code);

        static float Tier01(Entity e, string code) => Tier(e, code) / (float)(ProficiencySystem.TierNames.Length - 1);

        static bool IsMaster(Entity e, string code) => Tier(e, code) >= ProficiencySystem.TierNames.Length - 1;

        // ---- Tsuufuuka numbers ----

        public static float FlameDrain(ShinobiConfig cfg, Entity e)
            => cfg.TsuufuukaChakraPerSecond * ProficiencySystem.CostMul(e, Tsuufuuka) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);

        /// <summary>Hottest the flame makes metal at the caster's mastery tier.</summary>
        public static float MaxHeat(ShinobiConfig cfg, Entity e)
        {
            var caps = cfg.TsuufuukaMaxTempByTier;
            if (caps == null || caps.Length == 0) return 0f;
            return caps[Math.Clamp(Tier(e, Tsuufuuka), 0, caps.Length - 1)];
        }

        /// <summary>Degrees a second the flame adds to metal.</summary>
        public static float HeatPerSecond(ShinobiConfig cfg, Entity e)
            => (cfg.TsuufuukaHeatPerSecond + (cfg.TsuufuukaHeatPerSecondAtMaster - cfg.TsuufuukaHeatPerSecond) * Tier01(e, Tsuufuuka)) * JutsuMods.DamageMul(e, Tsuufuuka);

        public static float FlameReach(ShinobiConfig cfg, Entity e) => cfg.TsuufuukaReach * JutsuMods.ReachMul(e, Tsuufuuka);

        public static float FlameSeconds(ShinobiConfig cfg, Entity e) => cfg.TsuufuukaMaxSeconds * JutsuMods.DurationMul(e, Tsuufuuka);

        // ---- Kaikon numbers ----

        public static float TillCost(ShinobiConfig cfg, Entity e)
            => cfg.KaikonChakraCost * ProficiencySystem.CostMul(e, Kaikon) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);

        public static float TillCooldown(ShinobiConfig cfg, Entity e)
            => cfg.KaikonCooldown * Math.Max(0.2f, 2f - ProficiencySystem.Power(e, Kaikon)) * JutsuMods.CooldownMul(e, Kaikon);

        /// <summary>Blocks from the aimed spot to the edge of the tilled square (0 = that block only).</summary>
        public static int TillRadius(ShinobiConfig cfg, Entity e)
            => (int)Math.Round((cfg.KaikonRadius + (cfg.KaikonRadiusAtMaster - cfg.KaikonRadius) * Tier01(e, Kaikon)) * JutsuMods.AreaMul(e, Kaikon));

        public static float TillReach(ShinobiConfig cfg, Entity e) => cfg.KaikonReach * JutsuMods.ReachMul(e, Kaikon);

        /// <summary>Nutrient points a Master's cast gives back to each farmland block (0 below Master).</summary>
        public static float NutrientRestore(ShinobiConfig cfg, Entity e) => IsMaster(e, Kaikon) ? cfg.KaikonMasterNutrientRestore : 0f;
    }
}
