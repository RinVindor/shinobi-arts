using System;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Water Walking: while the ability is on, the surface of water acts like solid
    /// ground for the local player, so they can stand, walk, run and jump on it.
    /// Hold Sneak to sink back into the water. A player who is in the water rises onto
    /// the surface by themselves when it is close (WaterWalkingRiseDepth), or from deeper
    /// while holding Jump (WaterWalkingRiseJumpDepth). Water over partial blocks (Terrain
    /// Slabs, vanilla slabs) is walkable too. Test command: .waterwalk [watch|ripple].
    /// Footstep ripples, splashes and sound: WaterRipples.cs.
    ///
    /// How: the game moves the local player on the client. During that physics step
    /// we add a solid block-shaped box on top of every surface water block near the
    /// player to the list of things they can collide with. Nothing else in the world
    /// is affected, because the flag is only set during the local player's own step
    /// (and only on that thread).
    /// </summary>
    public class WaterWalkingPatch : ModSystem
    {
        const string HarmonyId = "shinobiarts.waterwalking";

        static ICoreClientAPI capi;
        Harmony harmony;

        [ThreadStatic] static bool walkingOnWater;

        static readonly Cuboidf FullBlock = new Cuboidf(0, 0, 0, 1, 1, 1);

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            harmony = new Harmony(HarmonyId);
            RegisterCommand(api);

            var physicsType = AccessTools.TypeByName("Vintagestory.GameContent.EntityBehaviorPlayerPhysics");
            var simPhysics = physicsType == null ? null : AccessTools.Method(physicsType, "SimPhysics");
            if (simPhysics == null)
            {
                api.Logger.Error("[shinobiarts] Could not find player physics; Water Walking will not work.");
                return;
            }

            harmony.Patch(simPhysics,
                prefix: new HarmonyMethod(typeof(WaterWalkingPatch), nameof(SimPhysicsPrefix)),
                finalizer: new HarmonyMethod(typeof(WaterWalkingPatch), nameof(SimPhysicsFinalizer)));

            var postfix = new HarmonyMethod(typeof(WaterWalkingPatch), nameof(GenerateCollisionBoxListPostfix));
            foreach (var t in new[] { typeof(CollisionTester), typeof(CachingCollisionTester) })
            {
                var m = AccessTools.DeclaredMethod(t, "GenerateCollisionBoxList");
                if (m != null) harmony.Patch(m, postfix: postfix);
            }
        }

        /// <summary>What we changed for Tree Climbing during one physics step, so it can be put back.</summary>
        public class ClimbState
        {
            public EntityProperties Props;
            public bool CanClimbAnywhere;
            public float ClimbUpSpeed;
            public float ClimbDownSpeed;
        }

        static System.Reflection.FieldInfo climbUpField, climbDownField;

        static void SimPhysicsPrefix(EntityBehavior __instance, EntityPos pos, out ClimbState __state)
        {
            __state = null;
            var own = capi?.World?.Player?.Entity;
            var e = __instance.entity;
            bool isOwn = own != null && e == own;

            walkingOnWater = isOwn
                && AbilitySystem.IsActive(e, AbilitySystem.WaterWalking)
                && !own.Controls.Sneak;

            // A player in the water (swimming, or standing on a slab under shallow
            // water) rises up onto the surface instead of staying in it.
            if (walkingOnWater && pos != null)
            {
                try { TryRise(own, pos); }
                catch (Exception ex) { capi.Logger.Warning("[shinobiarts] Water Walking rise failed: {0}", ex.Message); }
            }

            // Tree Climbing: for this step only, let the player climb any surface the
            // way spiders do, and climb at walking or running pace.
            if (isOwn && AbilitySystem.IsActive(e, AbilitySystem.TreeClimbing) && e.Properties != null)
            {
                climbUpField ??= AccessTools.Field(__instance.GetType(), "climbUpSpeed");
                climbDownField ??= AccessTools.Field(__instance.GetType(), "climbDownSpeed");

                __state = new ClimbState { Props = e.Properties, CanClimbAnywhere = e.Properties.CanClimbAnywhere };
                e.Properties.CanClimbAnywhere = true;

                var cfg = capi.ModLoader.GetModSystem<ChakraSystem>().Config;
                float mul = (own.Controls.Sprint ? cfg.TreeClimbingRunSpeedMultiplier : cfg.TreeClimbingWalkSpeedMultiplier)
                    * ProficiencySystem.Power(e, AbilitySystem.TreeClimbing); // faster as proficiency grows

                if (climbUpField != null)
                {
                    __state.ClimbUpSpeed = (float)climbUpField.GetValue(__instance);
                    climbUpField.SetValue(__instance, __state.ClimbUpSpeed * mul);
                }
                if (climbDownField != null)
                {
                    __state.ClimbDownSpeed = (float)climbDownField.GetValue(__instance);
                    climbDownField.SetValue(__instance, __state.ClimbDownSpeed * mul);
                }
            }
        }

        static Exception SimPhysicsFinalizer(EntityBehavior __instance, ClimbState __state, Exception __exception)
        {
            walkingOnWater = false;

            if (__state != null)
            {
                __state.Props.CanClimbAnywhere = __state.CanClimbAnywhere;
                climbUpField?.SetValue(__instance, __state.ClimbUpSpeed);
                climbDownField?.SetValue(__instance, __state.ClimbDownSpeed);
            }
            return __exception;
        }

        static void GenerateCollisionBoxListPostfix(CollisionTester __instance, IBlockAccessor blockAccessor)
        {
            if (!walkingOnWater) return;

            BlockPos min = __instance.minPos;
            BlockPos max = __instance.maxPos;

            // The player's feet. Water only becomes a floor *below* the feet, never a
            // ceiling above them, so a player who is already in the water (sneaked in,
            // fell in, or switched the jutsu on while swimming) can still swim up.
            double feetY = __instance.entityBox.Y1;
            var pos = new BlockPos(min.dimension);
            var above = new BlockPos(min.dimension);

            for (int x = min.X; x <= max.X; x++)
                for (int y = min.Y; y <= max.Y; y++)
                    for (int z = min.Z; z <= max.Z; z++)
                    {
                        if (y + 1 > feetY + 0.1) continue; // surface is above the feet

                        pos.Set(x, y, z);
                        Block fluid = blockAccessor.GetBlock(pos, BlockLayersAccess.Fluid);
                        if (!WaterLiquids.IsWater(fluid)) continue;

                        // Only the top layer of the water is walkable.
                        above.Set(x, y + 1, z);
                        if (blockAccessor.GetBlock(above, BlockLayersAccess.Fluid)?.IsLiquid() == true) continue;

                        // Skip spots where a full solid block already has collision. A partial
                        // block under the water (a slab from Terrain Slabs, vanilla slabs,
                        // stairs, fences...) still gets the water floor on top of it.
                        if (SolidTop(blockAccessor, pos) >= FullTop) continue;

                        __instance.CollisionBoxList.Add(FullBlock, x, y, z, fluid);
                    }
        }

        /// <summary>A solid block whose collision reaches this high counts as a full block.</summary>
        const double FullTop = 0.99;

        /// <summary>Top of the solid-layer collision boxes at pos (0 = nothing solid, 1 = full block).</summary>
        public static double SolidTop(IBlockAccessor ba, BlockPos pos)
        {
            var boxes = ba.GetBlock(pos, BlockLayersAccess.Solid)?.GetCollisionBoxes(ba, pos);
            if (boxes == null || boxes.Length == 0) return 0;
            double top = 0;
            foreach (var b in boxes) if (b != null && b.Y2 > top) top = b.Y2;
            return top;
        }

        /// <summary>
        /// True if the water at pos is a walkable surface: water in the fluid layer, no
        /// liquid right above it, and no full solid block there (partial blocks such as
        /// terrain slabs are fine, the water floor sits on top of them).
        /// </summary>
        public static bool IsWalkableSurface(IBlockAccessor ba, BlockPos pos)
        {
            if (!WaterLiquids.IsWater(ba.GetBlock(pos, BlockLayersAccess.Fluid))) return false;
            var above = pos.UpCopy();
            if (ba.GetBlock(above, BlockLayersAccess.Fluid)?.IsLiquid() == true) return false;
            return SolidTop(ba, pos) < FullTop;
        }

        /// <summary>
        /// Finds the water surface over the feet. Returns false if the feet are not in
        /// water, or the water column is deeper than maxDepth. surfaceY = the height the
        /// water floor sits at (top of the highest water block).
        /// </summary>
        public static bool SurfaceAboveFeet(IBlockAccessor ba, EntityPos pos, double maxDepth, out double surfaceY, out BlockPos surfacePos)
        {
            surfaceY = 0;
            surfacePos = null;
            int x = (int)Math.Floor(pos.X), z = (int)Math.Floor(pos.Z);
            int y = (int)Math.Floor(pos.Y + 0.001);
            var p = new BlockPos(x, y, z, pos.Dimension);
            if (!WaterLiquids.IsWater(ba.GetBlock(p, BlockLayersAccess.Fluid))) return false;

            int maxUp = (int)Math.Ceiling(maxDepth) + 1;
            for (int i = 0; i <= maxUp; i++)
            {
                p.Y = y + i + 1;
                if (WaterLiquids.IsWater(ba.GetBlock(p, BlockLayersAccess.Fluid))) continue;
                p.Y = y + i;
                surfaceY = p.Y + 1;
                surfacePos = p;
                return surfaceY - pos.Y <= maxDepth;
            }
            return false;
        }

        // ---- Rising out of the water ----

        static bool watch;
        static bool wasRising;

        static void TryRise(EntityPlayer own, EntityPos pos)
        {
            if (own.Controls.IsFlying || own.Controls.NoClip || own.MountedOn != null || !own.Alive) return;

            var cfg = capi.ModLoader.GetModSystem<ChakraSystem>()?.Config;
            if (cfg == null) return;
            double limit = own.Controls.Jump ? Math.Max(cfg.WaterWalkingRiseJumpDepth, cfg.WaterWalkingRiseDepth) : cfg.WaterWalkingRiseDepth;
            var ba = capi.World.BlockAccessor;

            double surfaceY = 0;
            BlockPos surfacePos = null;
            bool rising = limit > 0
                && SurfaceAboveFeet(ba, pos, limit, out surfaceY, out surfacePos)
                && IsWalkableSurface(ba, surfacePos)
                && SolidTop(ba, surfacePos.UpCopy()) <= 0; // nothing solid right above the water (ice, a dock...)

            if (rising)
            {
                // Aim the feet a little above the surface, so they come down onto the water floor from above.
                double gap = surfaceY + 0.2 - pos.Y;
                double v = GameMath.Clamp(gap * 0.3, 0.04, Math.Max(0.04, cfg.WaterWalkingRiseSpeed));
                if (pos.Motion.Y < v) pos.Motion.Y = v;

                if (!wasRising && watch)
                    Say($"Water Walking: rising {surfaceY - pos.Y:0.00} blocks to the surface at y={surfaceY:0.##}" + DescribeUnder(ba, pos));
            }
            else if (wasRising && watch)
            {
                Say($"Water Walking: out of the water, feet at y={pos.Y:0.00}.");
            }
            wasRising = rising;
        }

        static string DescribeUnder(IBlockAccessor ba, EntityPos pos)
        {
            var p = new BlockPos((int)Math.Floor(pos.X), (int)Math.Floor(pos.Y + 0.001), (int)Math.Floor(pos.Z), pos.Dimension);
            double top = SolidTop(ba, p);
            if (top <= 0) return ".";
            return $" (partial block under the water: {ba.GetBlock(p, BlockLayersAccess.Solid)?.Code}, top {top:0.##}).";
        }

        static void Say(string msg) => capi?.ShowChatMessage(msg);

        /// <summary>
        /// .waterwalk [watch]: client test command. Reports what is under the player's
        /// feet and what Water Walking makes of it; "watch" toggles a chat line each time
        /// the jutsu lifts you out of the water.
        /// </summary>
        void RegisterCommand(ICoreClientAPI api)
        {
            api.ChatCommands.Create("waterwalk")
                .WithDescription("Shinobi Arts test: .waterwalk shows what Water Walking sees under your feet; .waterwalk watch toggles a chat line each time it lifts you out of the water; .waterwalk ripple makes a footstep ripple 2 blocks in front of you.")
                .WithArgs(api.ChatCommands.Parsers.OptionalWord("mode"))
                .HandleWith(args =>
                {
                    string mode = args.ArgCount > 0 ? args[0] as string : null;
                    if (string.Equals(mode, "ripple", StringComparison.OrdinalIgnoreCase))
                        return TextCommandResult.Success(WaterRipples.TestRipple());
                    if (string.Equals(mode, "watch", StringComparison.OrdinalIgnoreCase))
                    {
                        watch = !watch;
                        return TextCommandResult.Success("Water Walking watch " + (watch ? "on." : "off."));
                    }
                    return TextCommandResult.Success(Probe());
                });
        }

        static string Probe()
        {
            var e = capi.World.Player?.Entity;
            if (e == null) return "No player.";
            var ba = capi.World.BlockAccessor;
            var pos = e.Pos;
            var cfg = capi.ModLoader.GetModSystem<ChakraSystem>()?.Config;
            var sb = new System.Text.StringBuilder();
            sb.Append($"Water Walking {(AbilitySystem.IsActive(e, AbilitySystem.WaterWalking) ? "ON" : "off")}{(e.Controls.Sneak ? " (sneaking: sinks)" : "")}. ");
            sb.Append($"Feet y={pos.Y:0.00}, onGround={e.OnGround}, swimming={e.Swimming}, feetInLiquid={e.FeetInLiquid}.");

            int x = (int)Math.Floor(pos.X), z = (int)Math.Floor(pos.Z), fy = (int)Math.Floor(pos.Y + 0.001);
            for (int y = fy + 1; y >= fy - 1; y--)
            {
                var p = new BlockPos(x, y, z, pos.Dimension);
                var fluid = ba.GetBlock(p, BlockLayersAccess.Fluid);
                var solid = ba.GetBlock(p, BlockLayersAccess.Solid);
                double top = SolidTop(ba, p);
                sb.Append($"\n y={y}: solid {solid?.Code?.ToShortString() ?? "-"} (collision top {top:0.##}), fluid {(fluid != null && fluid.IsLiquid() ? fluid.Code.ToShortString() + " lvl " + fluid.LiquidLevel : "none")}");
                if (IsWalkableSurface(ba, p)) sb.Append(top > 0 ? " -> walkable surface over a partial block" : " -> walkable surface");
            }

            double depth = Math.Max(cfg?.WaterWalkingRiseDepth ?? 2f, cfg?.WaterWalkingRiseJumpDepth ?? 8f);
            if (SurfaceAboveFeet(ba, pos, 64, out double sy, out _))
                sb.Append($"\nIn water: surface at y={sy:0.##}, {sy - pos.Y:0.00} below it. Rises on its own within {cfg?.WaterWalkingRiseDepth ?? 2f:0.#}, holding Jump within {depth:0.#}.");
            sb.Append($"\nWatch is {(watch ? "on" : "off")}.");
            return sb.ToString();
        }

        public override void Dispose()
        {
            harmony?.UnpatchAll(HarmonyId);
        }
    }
}

