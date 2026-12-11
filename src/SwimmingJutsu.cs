using System;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    /// <summary>
    /// Chakra Swimming, D-rank Chakra Control (no seals, like Water Walking): chakra pushed
    /// out of the hands and feet propels you through water. While on and in water you swim
    /// faster in every direction, surfacing included. Out of water it costs nothing and
    /// gives no XP, so it can be left on.
    /// </summary>
    public static class SwimmingJutsu
    {
        public const string Code = "chakraswim";

        public static JutsuInfo CatalogEntry()
            => new JutsuInfo { Code = Code, English = "Chakra Swimming", Rank = "D", Skill = SkillSystem.ChakraControl };

        public static NinjaAbility AbilityEntry()
            => new NinjaAbility
            {
                Code = Code,
                Name = "Chakra Swimming",
                Skill = SkillSystem.ChakraControl,
                UnlockLevel = 3,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0
            };

        public static string Improves(string code)
            => code == Code ? "faster swimming, lower chakra drain" : null;

        /// <summary>Chakra per second while swimming (Beginner; much cheaper at Master).</summary>
        public static float DrainPerSecond(ShinobiConfig cfg, Entity e)
            => cfg.ChakraSwimChakraPerSecond * ProficiencySystem.CostMul(e, Code) * PerkSystem.BranchCostMul(e, SkillSystem.ChakraControl);

        /// <summary>Extra swim speed (0.6 = +60%), growing with proficiency.</summary>
        public static float SpeedBonus(ShinobiConfig cfg, Entity e)
            => cfg.ChakraSwimSpeedBonus * ProficiencySystem.Power(e, Code);

        /// <summary>Whether the jutsu is doing anything right now (drain and XP only count then).</summary>
        public static bool InWater(Entity e) => e != null && (e.Swimming || e.FeetInLiquid);
    }

    /// <summary>
    /// Client: the game moves the local player itself, so the boost is applied there.
    /// The game's swim step (PModulePlayerInLiquid.HandleSwimming) only runs while the
    /// player is actually swimming; we scale whatever motion it adds that step. Other
    /// swim mods that patch the same step get scaled too instead of fought.
    /// The bonus is refreshed twice a second, not every frame.
    /// </summary>
    public class SwimmingJutsuPatch : ModSystem
    {
        const string HarmonyId = "shinobiarts.chakraswim";

        static ICoreClientAPI capi;
        static float extra; // 0 when off
        Harmony harmony;
        long tickId;

        [ThreadStatic] static double beforeX, beforeY, beforeZ;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            harmony = new Harmony(HarmonyId);
            var m = AccessTools.Method(typeof(PModulePlayerInLiquid), nameof(PModulePlayerInLiquid.HandleSwimming));
            if (m == null)
            {
                api.Logger.Error("[shinobiarts] Could not find the swim step; Chakra Swimming will not work.");
                return;
            }
            harmony.Patch(m,
                prefix: new HarmonyMethod(typeof(SwimmingJutsuPatch), nameof(Prefix)),
                postfix: new HarmonyMethod(typeof(SwimmingJutsuPatch), nameof(Postfix)));
            tickId = api.Event.RegisterGameTickListener(Refresh, 500);
        }

        void Refresh(float dt)
        {
            var e = capi.World.Player?.Entity;
            extra = e != null && e.Alive && AbilitySystem.IsActive(e, SwimmingJutsu.Code)
                ? SwimmingJutsu.SpeedBonus(capi.ModLoader.GetModSystem<ChakraSystem>().Config, e)
                : 0f;
        }

        static void Prefix(Entity entity, EntityPos pos, out bool __state)
        {
            __state = extra > 0f && entity == capi?.World?.Player?.Entity;
            if (!__state) return;
            beforeX = pos.Motion.X; beforeY = pos.Motion.Y; beforeZ = pos.Motion.Z;
        }

        static void Postfix(EntityPos pos, bool __state)
        {
            if (!__state) return;
            pos.Motion.X += (pos.Motion.X - beforeX) * extra;
            pos.Motion.Y += (pos.Motion.Y - beforeY) * extra;
            pos.Motion.Z += (pos.Motion.Z - beforeZ) * extra;
        }

        public override void Dispose()
        {
            if (tickId != 0) capi?.Event.UnregisterGameTickListener(tickId);
            harmony?.UnpatchAll(HarmonyId);
            extra = 0f;
            capi = null;
        }
    }
}
