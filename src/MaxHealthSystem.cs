using System;
using System.Collections.Generic;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Max health a player earns for good: a little per skill level (most from Taijutsu), the Toughness perk, and
    /// declined jutsu offers. The sum is one modifier on the player's health, worked out again whenever skills or perks change.
    /// </summary>
    public class MaxHealthSystem : ModSystem
    {
        /// <summary>Max health the server gives this player, for the Ninja Arts window.</summary>
        public const string AttrKey = "shinobiarts:maxhealthbonus";
        const string ModifierKey = "shinobiarts";
        const string HarmonyId = "shinobiarts.maxhealth";

        static ShinobiConfig config;
        Harmony harmony;

        public override double ExecuteOrder() => 0.09;

        public override void StartServerSide(ICoreServerAPI api)
        {
            config = api.ModLoader.GetModSystem<ChakraSystem>().Config;
            api.Event.PlayerJoin += OnJoin;
            try
            {
                harmony = new Harmony(HarmonyId);
                PatchLoading(harmony);
            }
            catch (Exception ex)
            {
                api.Logger.Warning("[shinobiarts] Max health is only added after joining, which can heal a wounded player: {0}", ex.Message);
            }
        }

        public override void Dispose()
        {
            harmony?.UnpatchAll(HarmonyId);
            harmony = null;
        }

        /// <summary>Makes players load with their bonus already counted.</summary>
        public static void PatchLoading(Harmony harmony)
            => harmony.Patch(AccessTools.Method(typeof(EntityBehaviorHealth), nameof(EntityBehaviorHealth.Initialize)),
                postfix: new HarmonyMethod(typeof(MaxHealthSystem), nameof(InitializePostfix)));

        /// <summary>
        /// Puts the bonus in place while the player loads, before the food bonus makes the game work out max health.
        /// Without it max health is too low for a moment, and the game then takes a wounded player for a healthy one and heals them.
        /// The field is EntityBehaviorHealth.maxHealthModifiers (protected), checked on 1.22.7 and 1.23.0-pre4.
        /// </summary>
        static void InitializePostfix(EntityBehaviorHealth __instance, ref Dictionary<string, float> ___maxHealthModifiers)
        {
            if (__instance.entity is not EntityPlayer player || player.World?.Side != EnumAppSide.Server) return;
            float bonus = Bonus(player, config ?? new ShinobiConfig());
            if (bonus == 0f) return;
            ___maxHealthModifiers ??= new Dictionary<string, float>();
            ___maxHealthModifiers[ModifierKey] = bonus;
        }

        void OnJoin(IServerPlayer player)
        {
            var e = player.Entity;
            if (e == null) return;
            // Level-ups, bought perks and admin edits all mark the skill data as changed.
            e.WatchedAttributes.RegisterModifiedListener(SkillSystem.AttrKey, () => Refresh(e));
            Refresh(e);
        }

        /// <summary>Server: brings the player's max health in step with their skills, perks and declined offers.</summary>
        public static void Refresh(Entity e)
        {
            var health = e?.GetBehavior<EntityBehaviorHealth>();
            if (health == null || config == null) return;
            float bonus = Bonus(e, config);
            health.SetMaxHealthModifiers(ModifierKey, bonus);
            // Max health can go down when an admin lowers a level.
            if (health.Health > health.MaxHealth) health.Health = health.MaxHealth;
            if (Shown(e) != bonus) e.WatchedAttributes.SetFloat(AttrKey, bonus);
        }

        /// <summary>The bonus the server last gave this player (both sides).</summary>
        public static float Shown(Entity e) => e?.WatchedAttributes.GetFloat(AttrKey) ?? 0f;

        /// <summary>All max health this player has earned.</summary>
        public static float Bonus(Entity e, ShinobiConfig cfg)
        {
            float bonus = JutsuLearning.DeclinedHealth(e) + cfg.ToughnessHealthPerRank * PerkSystem.GetRank(e, PerkSystem.Toughness);
            foreach (NinjaSkill skill in SkillSystem.Skills) bonus += PerLevel(cfg, skill.Code) * SkillSystem.GetLevel(e, skill.Code);
            return MathF.Round(bonus, 2);
        }

        /// <summary>Max health one level of this skill gives.</summary>
        public static float PerLevel(ShinobiConfig cfg, string skill)
            => skill == SkillSystem.Taijutsu ? cfg.MaxHealthPerTaijutsuLevel : cfg.MaxHealthPerOtherSkillLevel;
    }
}
