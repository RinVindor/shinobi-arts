using System;
using System.Collections.Generic;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Tree Climbing on the client: run up, down and along walls and trees, and kick off them with the jump key. The
    /// game moves the local player on their own client, so <see cref="WallRunner"/> steers that movement from inside
    /// the player's physics step. Walking past a wall does nothing; only moving into one takes hold of it. Ladders keep
    /// the game's own climbing. Test command: .wallrun.
    /// Source: ND20 Redux v1.30 p.116; Narutopedia "Tree Climbing Practice".
    /// </summary>
    public class WallRunSystem : ModSystem
    {
        const string HarmonyId = "shinobiarts.wallrun";

        const int ReportTickMs = 50;

        static readonly HashSet<long> othersOnWall = new HashSet<long>();
        static WallRunSystem instance;

        /// <summary>The local player's step is running on this thread.</summary>
        [ThreadStatic] static bool stepping;

        readonly WallRunner runner = new WallRunner();
        ICoreClientAPI capi;
        ShinobiConfig cfg;
        BranchLeapSystem branchLeaps;
        LeapSystem leaps;
        IClientNetworkChannel channel;
        Harmony harmony;
        int hurtCounter;
        bool reportedOnWall;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override double ExecuteOrder() => 0.2;

        /// <summary>Client: this player (own or someone else's) is on a wall with Tree Climbing.</summary>
        public static bool IsOnWall(Entity e)
        {
            if (instance == null || e == null) return false;
            return e == instance.capi.World.Player?.Entity ? instance.runner.OnWall : othersOnWall.Contains(e.EntityId);
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            cfg = api.ModLoader.GetModSystem<ChakraSystem>().Config;
            branchLeaps = api.ModLoader.GetModSystem<BranchLeapSystem>();
            leaps = api.ModLoader.GetModSystem<LeapSystem>();
            channel = api.Network.GetChannel(WallRunServer.ChannelName).SetMessageHandler<WallRunShownPacket>(OnOtherPlayer);
            if (!Patch())
            {
                api.Logger.Error("[shinobiarts] Could not find player physics; Tree Climbing will not work.");
                return;
            }
            instance = this;
            api.Event.RegisterGameTickListener(Report, ReportTickMs);
            api.ChatCommands.Create("wallrun")
                .WithDescription("Shinobi Arts test: what Tree Climbing is doing now, your speed on a wall and how the last wall run ended.")
                .HandleWith(_ => TextCommandResult.Success(Describe()));
        }

        bool Patch()
        {
            // Checked in 1.22.7 and 1.23.0-rc.1: EntityBehaviorPlayerPhysics.SimPhysics(float dt, EntityPos pos) runs one
            // 1/60 s step. It calls EntityBehaviorControlledPhysics.MotionAndCollision(EntityPos pos, EntityControls
            // controls, float dt), which sets the motion, and then moves the player by it.
            Type physicsType = AccessTools.TypeByName("Vintagestory.GameContent.EntityBehaviorPlayerPhysics");
            var step = physicsType == null ? null : AccessTools.Method(physicsType, "SimPhysics");
            var motion = physicsType == null ? null : AccessTools.Method(physicsType, "MotionAndCollision");
            if (step == null || motion == null) return false;

            harmony = new Harmony(HarmonyId);
            harmony.Patch(step,
                prefix: new HarmonyMethod(typeof(WallRunSystem), nameof(StepPrefix)),
                finalizer: new HarmonyMethod(typeof(WallRunSystem), nameof(StepFinalizer)));
            harmony.Patch(AccessTools.DeclaredMethod(motion.DeclaringType, motion.Name),
                postfix: new HarmonyMethod(typeof(WallRunSystem), nameof(MotionPostfix)));
            return true;
        }

        // ---------------- The physics step ----------------

        static void StepPrefix(EntityBehavior __instance)
        {
            EntityPlayer own = instance?.capi.World?.Player?.Entity;
            if (own == null || __instance.entity != own) return;
            stepping = true;
            // The game skips the rest of the step for a rider, so nothing else would let go.
            if (own.MountedOn != null) instance.runner.Release("mounted");
            // Standing on a wall is only for the rest of the game to see; the physics must not walk or jump from it.
            if (instance.runner.OnWall) own.OnGround = false;
        }

        static void MotionPostfix(EntityBehavior __instance, EntityPos pos, EntityControls controls, float dt)
        {
            if (stepping && instance != null && __instance.entity == instance.capi.World.Player?.Entity)
            {
                instance.Steer((EntityPlayer)__instance.entity, pos, controls, dt);
            }
        }

        static Exception StepFinalizer(Exception __exception)
        {
            if (!stepping) return __exception;
            stepping = false;
            EntityPlayer own = instance?.capi.World.Player?.Entity;
            if (own != null && instance.runner.AfterStep(own.OnGround))
            {
                // Firm footing: run animation, head movement and jutsu all work as on the ground.
                own.OnGround = true;
                own.PositionBeforeFalling.Set(own.Pos.X, own.Pos.Y, own.Pos.Z);
            }
            return __exception;
        }

        void Steer(EntityPlayer ep, EntityPos pos, EntityControls controls, float dt)
        {
            bool wasHurt = TookHeavyHit(ep);
            bool active = AbilitySystem.IsActive(ep, AbilitySystem.TreeClimbing);
            if (!active && !runner.OnWall) return;

            bool mayStay = active && !wasHurt && ep.Alive && !controls.Sneak && !controls.IsFlying && !controls.NoClip
                && !controls.Gliding && ep.MountedOn == null && !leaps.IsBoosting && !BranchLeapSystem.IsLeaping(ep);
            var wish = new WallRunner.Wish
            {
                MayStay = mayStay,
                // Ladders and vines stay the game's own.
                MayGrab = mayStay && controls.TriesToMove && !controls.IsClimbing && !BranchLeapRules.IsRooted(ep),
                Sprint = controls.Sprint
            };
            if (wish.MayGrab || runner.OnWall)
            {
                double length = Math.Sqrt(controls.WalkVector.X * controls.WalkVector.X + controls.WalkVector.Z * controls.WalkVector.Z);
                if (controls.TriesToMove && length > 1e-6)
                {
                    wish.X = controls.WalkVector.X / length;
                    wish.Z = controls.WalkVector.Z / length;
                }
                Vec3d look = ep.Pos.GetViewVector().ToVec3d();
                wish.LookX = look.X;
                wish.LookY = look.Y;
                wish.LookZ = look.Z;
                wish.Speed = Speed(ep, controls);
                float kick = Mastery(ep) * (controls.Sprint ? cfg.WallKickSprintMultiplier : 1f);
                wish.KickOut = cfg.WallKickSpeed * kick;
                wish.KickUp = GlobalConstants.BaseJumpForce / 60.0 * cfg.WallKickHeightMultiplier * Mastery(ep);
            }
            runner.Steer(capi.World.BlockAccessor, pos, ep.CollisionBox, ep.OnGround, dt, wish);
        }

        /// <summary>The speed the same keys give on flat ground, with Sprint and Chakra Running, times mastery.</summary>
        double Speed(EntityPlayer ep, EntityControls controls)
        {
            double push = GlobalConstants.BaseMoveSpeed * GlobalConstants.OverallSpeedMultiplier * controls.MovespeedMultiplier / 60.0;
            return WallRunner.GroundSpeed(push * ep.GetWalkSpeedMultiplier()) * cfg.WallRunSpeedMultiplier * Mastery(ep);
        }

        /// <summary>1 at Beginner, rising by half of what mastery adds to other jutsu (1.25 at Master).</summary>
        float Mastery(EntityPlayer ep)
            => 1f + Math.Max(0f, ProficiencySystem.Power(ep, AbilitySystem.TreeClimbing) - cfg.ProficiencyPowerAtBeginner) * 0.5f;

        /// <summary>A hit hard enough to knock the player off a wall since the last call.</summary>
        bool TookHeavyHit(EntityPlayer ep)
        {
            // The game counts hits in "onHurtCounter" and puts the damage of the last one in "onHurt".
            int counter = ep.WatchedAttributes.GetInt("onHurtCounter");
            bool isNew = counter != hurtCounter;
            hurtCounter = counter;
            return isNew && ep.WatchedAttributes.GetFloat("onHurt") >= cfg.WallRunBreakDamage;
        }

        // ---------------- Jump key ----------------

        /// <summary>The jump key went down. Returns true when it kicks the player off a wall.</summary>
        public bool OnJumpPressed(EntityPlayer ep)
        {
            if (ep == null || !runner.OnWall)
            {
                // A second press in the air is a charged or branch leap, which brings its own speed.
                runner.EndKick();
                return false;
            }
            if (BranchLeapRules.IsRooted(ep)) return true;
            branchLeaps.JumpedFromWall(IsOnTree(ep));
            runner.AskKick();
            ep.PlayEntitySound("jump", ep.Player);
            return true;
        }

        bool IsOnTree(EntityPlayer ep)
        {
            BlockFacing wall = runner.Wall;
            double reach = ep.CollisionBox.X2 + 0.2;
            var at = new BlockPos((int)Math.Floor(ep.Pos.X + wall.Normali.X * reach), (int)Math.Floor(ep.Pos.Y + 0.5),
                (int)Math.Floor(ep.Pos.Z + wall.Normali.Z * reach), ep.Pos.Dimension);
            return LimbShape.IsNatural(capi.World.BlockAccessor.GetBlock(at));
        }

        // ---------------- Network and test command ----------------

        /// <summary>Tells the server when the player takes hold of a wall or leaves it.</summary>
        void Report(float dt)
        {
            if (runner.OnWall == reportedOnWall || capi.World.Player?.Entity == null) return;
            reportedOnWall = runner.OnWall;
            channel.SendPacket(new WallRunPacket { OnWall = reportedOnWall });
        }

        void OnOtherPlayer(WallRunShownPacket packet)
        {
            if (packet.OnWall) othersOnWall.Add(packet.EntityId);
            else othersOnWall.Remove(packet.EntityId);
        }

        string Describe()
        {
            EntityPlayer ep = capi.World.Player.Entity;
            string on = AbilitySystem.IsActive(ep, AbilitySystem.TreeClimbing) ? "on" : "off";
            string wall = runner.OnWall ? $"on a wall to the {runner.Wall.Code}" : "not on a wall";
            return $"Tree Climbing is {on}; you are {wall}. Speed with the keys you hold now: {Speed(ep, ep.Controls) * 60:0.0} blocks per second. Last wall run: {runner.LastEnd}.";
        }

        public override void Dispose()
        {
            harmony?.UnpatchAll(HarmonyId);
            othersOnWall.Clear();
            instance = null;
        }
    }
}
