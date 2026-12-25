using System;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Client: hooks into the physics step of the local player for branch leaping. The game moves the local player on
    /// their own client, so the leap steers that movement. Nothing is changed for other entities or outside the step.
    /// </summary>
    static class BranchLeapPhysics
    {
        const string HarmonyId = "shinobiarts.branchleap";

        /// <summary>What was changed for one step, so it can be put back.</summary>
        public class StepState
        {
            public EntityControls Controls;
            public bool Jump;
            public EntityProperties Properties;
            public bool CanClimb;
        }

        static ICoreClientAPI capi;
        static BranchLeapSystem leaps;
        static Harmony harmony;

        /// <summary>The local player's step is running on this thread.</summary>
        [ThreadStatic] static bool stepping;
        [ThreadStatic] static bool throughLeaves;

        /// <summary>Returns false, changing nothing, when this game version's physics are not the expected shape.</summary>
        public static bool Patch(ICoreClientAPI api, BranchLeapSystem system)
        {
            // Checked in 1.22.7 and 1.23.0-pre3: EntityBehaviorPlayerPhysics.SimPhysics(float dt, EntityPos pos) runs one
            // 1/60 s step and calls EntityBehaviorControlledPhysics.MotionAndCollision(EntityPos pos, EntityControls
            // controls, float dt), which sets the motion the collision check then applies.
            Type physicsType = AccessTools.TypeByName("Vintagestory.GameContent.EntityBehaviorPlayerPhysics");
            var step = physicsType == null ? null : AccessTools.Method(physicsType, "SimPhysics");
            var motion = physicsType == null ? null : AccessTools.Method(physicsType, "MotionAndCollision");
            if (step == null || motion == null) return false;

            capi = api;
            leaps = system;
            harmony = new Harmony(HarmonyId);
            harmony.Patch(step,
                prefix: new HarmonyMethod(typeof(BranchLeapPhysics), nameof(StepPrefix)),
                finalizer: new HarmonyMethod(typeof(BranchLeapPhysics), nameof(StepFinalizer)));
            harmony.Patch(AccessTools.DeclaredMethod(motion.DeclaringType, motion.Name),
                postfix: new HarmonyMethod(typeof(BranchLeapPhysics), nameof(MotionPostfix)));
            foreach (Type tester in new[] { typeof(CollisionTester), typeof(CachingCollisionTester) })
            {
                var boxes = AccessTools.DeclaredMethod(tester, "GenerateCollisionBoxList");
                if (boxes != null) harmony.Patch(boxes, postfix: new HarmonyMethod(typeof(BranchLeapPhysics), nameof(BoxesPostfix)));
            }
            return true;
        }

        public static void Unpatch()
        {
            harmony?.UnpatchAll(HarmonyId);
            harmony = null;
            leaps = null;
            capi = null;
        }

        static void StepPrefix(EntityBehavior __instance, out StepState __state)
        {
            __state = null;
            EntityPlayer own = capi?.World?.Player?.Entity;
            if (own == null || __instance.entity != own) return;
            stepping = true;
            leaps.BeforeStep(own);
            throughLeaves = leaps.PassesLeaves;
            if (!leaps.OwnsJumpKey) return;

            // The held key means "keep leaping" now: no normal jump on landing, no climbing up a trunk on the way. The
            // indexer sets the flag without raising an input event, and the finalizer restores it.
            __state = new StepState { Controls = own.Controls, Jump = own.Controls.Jump, Properties = own.Properties, CanClimb = own.Properties.CanClimb };
            own.Controls[EnumEntityAction.Jump] = false;
            own.Properties.CanClimb = false;
        }

        static Exception StepFinalizer(StepState __state, Exception __exception)
        {
            stepping = false;
            throughLeaves = false;
            if (__state != null)
            {
                __state.Controls[EnumEntityAction.Jump] = __state.Jump;
                __state.Properties.CanClimb = __state.CanClimb;
            }
            return __exception;
        }

        static void MotionPostfix(EntityBehavior __instance, EntityPos pos, float dt)
        {
            if (stepping && __instance.entity == capi?.World?.Player?.Entity) leaps.Steer(pos, dt);
        }

        /// <summary>Takes branchy leaves out of the things the player can bump into. The list reuses its entries, so they are swapped, not overwritten.</summary>
        static void BoxesPostfix(CollisionTester __instance)
        {
            if (!throughLeaves) return;
            var list = __instance.CollisionBoxList;
            int kept = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (PlantCutting.IsNaturalLeaves(list.blocks[i])) continue;
                if (i != kept)
                {
                    (list.cuboids[kept], list.cuboids[i]) = (list.cuboids[i], list.cuboids[kept]);
                    (list.positions[kept], list.positions[i]) = (list.positions[i], list.positions[kept]);
                    (list.blocks[kept], list.blocks[i]) = (list.blocks[i], list.blocks[kept]);
                }
                kept++;
            }
            list.Count = kept;
        }
    }
}
