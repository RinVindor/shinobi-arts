using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    /// <summary>Reach, price and conditions of branch leaping, the same on client and server.</summary>
    public static class BranchLeapRules
    {
        /// <summary>Set by the server on the chakra tree while the player is trading blows; the leap then costs more.</summary>
        const string FightingKey = "fighting";

        /// <summary>At or below this walk speed (1 = normal) a player is held in place.</summary>
        const float RootedWalkSpeed = 0.05f;

        /// <summary>Furthest a branch leap may go, in blocks.</summary>
        public readonly record struct Reach(float Sideways, float Up, float Down);

        public static Reach ReachAt(ShinobiConfig cfg, int tier)
            => new Reach(cfg.BranchLeapSideways + cfg.BranchLeapSidewaysPerTier * tier, cfg.BranchLeapUp + cfg.BranchLeapUpPerTier * tier, cfg.BranchLeapDown);

        public static Reach ReachOf(ShinobiConfig cfg, Entity e) => ReachAt(cfg, ProficiencySystem.GetTier(e, ChakraLeaping.Code));

        /// <summary>Chakra for one leap. While fighting there is a minimum price, so mastery does not make escaping free.</summary>
        public static float Cost(ShinobiConfig cfg, Entity e, bool fighting)
        {
            float cost = cfg.BranchLeapChakraCost
                * ProficiencySystem.CostMul(e, ChakraLeaping.Code)
                * PerkSystem.BranchCostMul(e, SkillSystem.ChakraControl)
                * ChakraLeaping.LeapCostMul(cfg, e);
            return fighting
                ? Math.Max(cfg.BranchLeapFightMinCost, cost * cfg.BranchLeapFightCostMultiplier)
                : Math.Max(cfg.BranchLeapMinCost, cost);
        }

        public static bool IsFighting(Entity e)
            => e.WatchedAttributes.GetTreeAttribute(ChakraSystem.AttrKey)?.GetBool(FightingKey) == true;

        /// <summary>Server: tells the player's client about a change, so its price matches.</summary>
        public static void SetFighting(Entity e, bool fighting)
        {
            var tree = e.WatchedAttributes.GetTreeAttribute(ChakraSystem.AttrKey);
            if (tree == null || tree.GetBool(FightingKey) == fighting) return;
            tree.SetBool(FightingKey, fighting);
            e.WatchedAttributes.MarkPathDirty(ChakraSystem.AttrKey);
        }

        /// <summary>True when this player has the skill at all; where they are standing is checked separately.</summary>
        public static bool CanUse(ShinobiConfig cfg, EntityPlayer e)
            => cfg.BranchLeapEnabled && e.Alive && !IsRooted(e) && !ShinobiClass.IsLocked(e) && (TestMode.On(e) || JutsuLearning.Knows(e, ChakraLeaping.Code));

        /// <summary>Every jutsu that holds a player (Shadow Imitation, Terror, burial...) takes away their walk speed; leaping must not free them.</summary>
        public static bool IsRooted(Entity e) => e.Stats.GetBlended("walkspeed") <= RootedWalkSpeed;

        public static bool CanAfford(ShinobiConfig cfg, Entity e, bool fighting)
            => TestMode.On(e) || ChakraSystem.GetCurrent(e) >= Cost(cfg, e, fighting);
    }
}
