using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Charged leap, part of Chakra Leaping (Chakra Control) since 0.79.0; was Enhanced Leap (Taijutsu).
    ///
    /// The first Space press is the game's normal jump, untouched. Pressing Space a
    /// second time quickly (a double tap) triggers the enhanced leap straight away:
    /// chakra pushes the player upward for as long as the second press is held, up
    /// to a maximum. Let go sooner for a shorter leap. If the player is sprinting,
    /// the leap also carries them forward.
    ///
    /// A press on a wall kicks the player off it (<see cref="WallRunSystem"/>). Any other press in mid-air belongs to branch leaping (<see cref="BranchLeapSystem"/>).
    ///
    /// The local player's movement runs on their own client, so the push happens
    /// here; the chakra payment and XP go through the server.
    /// </summary>
    public class LeapSystem : ModSystem
    {
        ICoreClientAPI capi;
        ChakraSystem chakra;
        BranchLeapSystem branchLeaps;
        WallRunSystem wallRun;
        ShinobiConfig Config => chakra.Config;

        // Normal jump speed in game motion units (blocks per 1/60 s), and gravity in blocks/s².
        static double BaseJumpMotion => GlobalConstants.BaseJumpForce / 60.0;
        static double GravityBps2 => GlobalConstants.GravityPerSecond * 60.0;

        long lastGroundJumpMs = -100000;

        // Active leap
        bool boosting;

        /// <summary>A charged leap is pushing the player up right now.</summary>
        public bool IsBoosting => boosting;

        long boostStartMs;
        float boostMaxSeconds;      // how long this leap may push (limited by chakra)
        float fullBoostSeconds;     // push time for a full leap
        double thrustMotion;        // upward speed held while pushing
        double forwardMotion;       // forward speed held while pushing (0 if not sprinting)
        double dirX, dirZ;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            branchLeaps = api.ModLoader.GetModSystem<BranchLeapSystem>();
            wallRun = api.ModLoader.GetModSystem<WallRunSystem>();

            api.Input.InWorldAction += OnInWorldAction;
            api.Event.RegisterGameTickListener(OnClientTick, 16);
        }

        bool CanLeap(EntityPlayer ep)
        {
            if (ep == null || !ep.Alive) return false;
            if (ep.Swimming || ep.FeetInLiquid) return false;
            if (ep.MountedOn != null) return false;
            if (ep.Controls.IsClimbing) return false;
            if (capi.World.Player?.WorldData?.FreeMove == true) return false; // creative/spectator flying
            return true;
        }

        void OnInWorldAction(EnumEntityAction action, bool on, ref EnumHandling handled)
        {
            if (action != EnumEntityAction.Jump) return;

            EntityPlayer ep = capi.World.Player?.Entity;
            long now = capi.World.ElapsedMilliseconds;

            if (!on)
            {
                if (boosting) EndBoost(ep);   // released early: shorter leap
                return;
            }

            if (wallRun.OnJumpPressed(ep))
            {
                // Kicked off a wall: a quick second press is a charged leap, as after a jump from the ground.
                lastGroundJumpMs = now;
                return;
            }

            if (boosting || !CanLeap(ep)) return;

            bool doubleTap = now - lastGroundJumpMs <= Config.LeapDoubleTapSeconds * 1000;

            if (branchLeaps.OnJumpPressed(ep, doubleTap))
            {
                lastGroundJumpMs = -100000;
                return;
            }

            if (doubleTap)
            {
                lastGroundJumpMs = -100000;
                StartBoost(ep, now);
                return;
            }

            // First press: let the normal jump happen; remember it if it was from the ground.
            if (ep.OnGround) lastGroundJumpMs = now;
        }

        void StartBoost(EntityPlayer ep, long now)
        {
            // Height of a full leap compared with a normal jump, after perks.
            float maxMul = Config.LeapMaxHeightMultiplier
                + Config.SpringLegsHeightPerRank * PerkSystem.GetRank(ep, PerkSystem.SpringLegs)
                + Config.CloudStepHeight * PerkSystem.GetRank(ep, PerkSystem.CloudStep);
            // Proficiency scales the extra height above a normal jump.
            maxMul = 1f + (maxMul - 1f) * ProficiencySystem.Power(ep, ProficiencySystem.Leap);

            float statMul = MathF.Sqrt(MathF.Max(1f, ep.Stats.GetBlended("jumpHeightMul")));

            // Push upward at ~1.4x normal jump speed. A full leap pushes for long enough
            // that push distance + the coast afterwards reaches maxMul x a normal jump.
            thrustMotion = BaseJumpMotion * statMul * Math.Sqrt(2);
            double thrustBps = thrustMotion * 60;
            double normalHeight = Math.Pow(BaseJumpMotion * statMul * 60, 2) / (2 * GravityBps2);
            double coastHeight = thrustBps * thrustBps / (2 * GravityBps2);
            fullBoostSeconds = (float)Math.Max(0.05, (maxMul * normalHeight - coastHeight) / thrustBps);

            // Only push as long as the player's chakra allows.
            float fullCost = chakra.LeapCost(ep, 1f);
            float affordable = fullCost > 0 ? ChakraSystem.GetCurrent(ep) / fullCost : 1f;
            if (affordable < 0.05f)
            {
                capi.TriggerIngameError(this, "shinobiarts-nochakra", "Not enough chakra to leap.");
                return;
            }
            boostMaxSeconds = fullBoostSeconds * Math.Min(1f, affordable);

            // Running leap: carry on in the direction the player is moving.
            forwardMotion = 0;
            double mx = ep.Pos.Motion.X, mz = ep.Pos.Motion.Z;
            double len = Math.Sqrt(mx * mx + mz * mz);
            if (ep.Controls.Sprint && len > 0.001)
            {
                dirX = mx / len;
                dirZ = mz / len;
                forwardMotion = Config.LeapForwardSpeed
                    * (1 + Config.QuickGatherForwardPerRank * PerkSystem.GetRank(ep, PerkSystem.QuickGather))
                    * ProficiencySystem.Power(ep, ProficiencySystem.Leap);
            }

            boosting = true;
            boostStartMs = now;
            ApplyPush(ep);
        }

        void ApplyPush(EntityPlayer ep)
        {
            if (ep.Pos.Motion.Y < thrustMotion) ep.Pos.Motion.Y = thrustMotion;

            if (forwardMotion > 0)
            {
                double along = ep.Pos.Motion.X * dirX + ep.Pos.Motion.Z * dirZ;
                if (along < forwardMotion)
                {
                    ep.Pos.Motion.X += dirX * (forwardMotion - along);
                    ep.Pos.Motion.Z += dirZ * (forwardMotion - along);
                }
            }
        }

        void OnClientTick(float dt)
        {
            if (!boosting) return;

            EntityPlayer ep = capi.World.Player?.Entity;
            float held = (capi.World.ElapsedMilliseconds - boostStartMs) / 1000f;

            if (!CanLeap(ep) || !capi.Input.IsHotKeyPressed("jump") || held >= boostMaxSeconds)
            {
                EndBoost(ep);
                return;
            }

            ApplyPush(ep);
        }

        void EndBoost(EntityPlayer ep)
        {
            if (!boosting) return;
            boosting = false;

            float held = (capi.World.ElapsedMilliseconds - boostStartMs) / 1000f;
            float strength = GameMath.Clamp(Math.Min(held, boostMaxSeconds) / fullBoostSeconds, 0f, 1f);
            if (strength <= 0.01f || ep == null) return;

            chakra.ClientSpend("leap", strength, chakra.LeapCost(ep, strength));
        }

        public override void Dispose()
        {
            if (capi != null) capi.Input.InWorldAction -= OnInWorldAction;
        }
    }
}

