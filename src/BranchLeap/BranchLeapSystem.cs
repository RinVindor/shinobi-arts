using System;
using System.Collections.Generic;
using System.Diagnostics;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Client: branch leaping, part of Chakra Leaping. A press of Space in mid-air (the third press after a jump and a
    /// charged leap, or the second when the jump started on a limb) leaps to the marked limb. Holding Space goes on to
    /// the next limb after each landing. Sneak lets go and drops. The server side is <see cref="BranchLeapServer"/>.
    /// </summary>
    public class BranchLeapSystem : ModSystem
    {
        enum LeapState
        {
            /// <summary>Not leaping. Limbs are marked while the player is in the air or on a limb.</summary>
            Idle,
            /// <summary>The player asked for a leap (or holds the key to go on) and it starts when a limb is in view.</summary>
            Waiting,
            Flying
        }

        const int TickMs = 16;
        /// <summary>A tap asks for a leap for this long, so tapping slightly early still works.</summary>
        const int TapMs = 250;
        /// <summary>Feet stay on a limb at least this long between two leaps.</summary>
        const int PlantMs = 100;
        /// <summary>The marked limb is chosen again this often; taking off always chooses afresh.</summary>
        const int AimMs = 48;
        const double ScanBudgetMs = 2.5;
        const int ScanMaxAgeMs = 1000;
        const double ScanMoveBlocks = 3;
        const int ScanMargin = 3;
        /// <summary>A leap that is this far off its path has hit something and ends.</summary>
        const double MaxOffPath = 0.75;
        /// <summary>Lands this far above the block, so rounding never puts the feet inside it.</summary>
        const double LandingGap = 0.01;
        /// <summary>A leap still running this long after it should have landed ends, so a player can never hang in one.</summary>
        const int OverdueMs = 1000;
        const double SneakKeepsSpeed = 0.4;

        static readonly Dictionary<long, long> othersLeapUntilMs = new Dictionary<long, long>();
        static BranchLeapSystem instance;

        ICoreClientAPI capi;
        ShinobiConfig cfg;
        ChakraSystem chakra;
        IClientNetworkChannel channel;
        LeapTargetMarker marker;
        readonly LeapTargeter targeter = new LeapTargeter();
        bool available;

        PerchFinder finder;
        PerchFinder scan;
        BlockPos scanCentre;
        long scanStartedMs;

        LeapState state;
        LeapArc arc;
        BlockPos arcBlock;
        double flownSeconds;
        long tookOffMs;
        Vec3d expected;
        long landedMs;
        long nextAimMs;
        long askedUntilMs;
        bool leavingLeaves;
        /// <summary>The key has not been let go since it was used, so the game repeating the press means nothing new.</summary>
        bool keyUsed;
        bool jumpedFromLimb;
        int hurtCounter;
        string lastResult = "none yet";
        int leapsDone;

        /// <summary>Branchy leaves do not stop the player: during a leap, and after a broken-off one until out of them.</summary>
        public bool PassesLeaves => state == LeapState.Flying || leavingLeaves;

        /// <summary>The jump key belongs to branch leaping while a leap runs or is asked for.</summary>
        public bool OwnsJumpKey => state != LeapState.Idle;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override double ExecuteOrder() => 0.2;

        /// <summary>True while this player is in a branch leap (own or someone else's), for the leap pose.</summary>
        public static bool IsLeaping(Entity e)
        {
            if (instance?.capi == null || e == null) return false;
            if (e == instance.capi.World.Player?.Entity) return instance.state == LeapState.Flying;
            return othersLeapUntilMs.TryGetValue(e.EntityId, out long until) && instance.capi.World.ElapsedMilliseconds < until;
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            instance = this;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            cfg = chakra.Config;
            channel = api.Network.GetChannel(BranchLeapServer.ChannelName).SetMessageHandler<BranchLeapShownPacket>(OnOtherLeap);
            available = BranchLeapPhysics.Patch(api, this);
            if (!available)
            {
                api.Logger.Error("[shinobiarts] Could not find player physics; branch leaping will not work.");
                return;
            }
            marker = new LeapTargetMarker(api);
            api.Event.RegisterGameTickListener(OnTick, TickMs);
        }

        void OnOtherLeap(BranchLeapShownPacket packet)
            => othersLeapUntilMs[packet.EntityId] = capi.World.ElapsedMilliseconds + (long)(packet.Seconds * 1000);

        // ---------------- Input ----------------

        /// <summary>
        /// The jump key went down. Returns true when the press belongs to branch leaping, false when it is a normal jump
        /// or a charged leap.
        /// </summary>
        /// <param name="quick">The press came quickly after a jump from the ground, which normally means a charged leap.</param>
        public bool OnJumpPressed(EntityPlayer ep, bool quick)
        {
            if (!available) return false;
            if (state != LeapState.Idle || keyUsed)
            {
                if (!keyUsed) Ask();
                return true;
            }
            if (ep.OnGround)
            {
                jumpedFromLimb = IsOnLimb(ep);
                return false;
            }
            if (!CanLeapNow(ep) || quick && !(jumpedFromLimb && targeter.Target != null)) return false;
            Ask();
            state = LeapState.Waiting;
            TryTakeOff(ep);
            return true;
        }

        /// <summary>The player kicked off a wall. Off a tree, the second press may leap to the marked limb, as from a limb.</summary>
        public void JumpedFromWall(bool tree)
        {
            jumpedFromLimb = tree;
            keyUsed = false;
        }

        void Ask()
        {
            askedUntilMs = capi.World.ElapsedMilliseconds + TapMs;
            keyUsed = true;
        }

        bool IsKeyHeld => capi.Input.IsHotKeyPressed("jump") && capi.Input.MouseGrabbed;

        bool WantsLeap => IsKeyHeld || capi.World.ElapsedMilliseconds < askedUntilMs;

        bool CanLeapNow(EntityPlayer ep)
            => BranchLeapRules.CanUse(cfg, ep) && !ep.Swimming && !ep.FeetInLiquid && ep.MountedOn == null && !ep.Controls.Gliding
                && capi.World.Player.WorldData?.FreeMove != true;

        /// <summary>Standing on a natural log, branch or branchy leaves.</summary>
        bool IsOnLimb(EntityPlayer ep) => ep.OnGround && LimbShape.IsUnderFeet(capi.World.BlockAccessor, ep.Pos.XYZ, ep.Pos.Dimension);

        // ---------------- Every tick: look for limbs, start leaps ----------------

        void OnTick(float dt)
        {
            EntityPlayer ep = capi.World.Player?.Entity;
            if (ep == null) return;
            if (!IsKeyHeld) keyUsed = false;
            bool wasHurt = TookHeavyHit(ep);

            if (!CanLeapNow(ep))
            {
                if (state != LeapState.Idle) Stop("cannot leap here");
                Rest();
                return;
            }
            if (state == LeapState.Flying && ep.Controls.Sneak)
            {
                LetGo(ep);
                return;
            }
            if (state == LeapState.Flying && wasHurt)
            {
                Stop("broken off by a hit");
                return;
            }

            if (state == LeapState.Flying && capi.World.ElapsedMilliseconds - tookOffMs > arc.Seconds * 1000 + OverdueMs)
            {
                Stop("took too long");
                return;
            }

            bool onLimb = IsOnLimb(ep);
            if (state == LeapState.Idle && ep.OnGround && !onLimb)
            {
                Rest();
                return;
            }
            Look(state == LeapState.Flying ? arc.To : ep.Pos.XYZ, ep.Pos.Dimension);
            if (state == LeapState.Flying) return;

            if (capi.World.ElapsedMilliseconds >= nextAimMs)
            {
                nextAimMs = capi.World.ElapsedMilliseconds + AimMs;
                Aim(ep);
            }
            if (state != LeapState.Waiting) return;
            bool reachedGround = ep.OnGround && !onLimb;
            if (!WantsLeap || ep.Controls.Sneak || reachedGround) state = LeapState.Idle;
            else TryTakeOff(ep);
        }

        /// <summary>Nothing to leap from: forget the limbs, so nothing is scanned or marked while walking around.</summary>
        void Rest()
        {
            finder = null;
            scan = null;
            nextAimMs = 0;
            targeter.Clear();
            targeter.Forget();
            marker.Hide();
        }

        /// <summary>Keeps the list of limbs around a point fresh, a few columns per tick.</summary>
        void Look(Vec3d around, int dimension)
        {
            long now = capi.World.ElapsedMilliseconds;
            bool moved = scanCentre == null || around.DistanceTo(scanCentre.X + 0.5, scanCentre.Y, scanCentre.Z + 0.5) > ScanMoveBlocks;
            bool nothingYet = scan == null && finder == null;
            if (nothingYet || scan == null && (moved || now - scanStartedMs > ScanMaxAgeMs))
            {
                BranchLeapRules.Reach reach = BranchLeapRules.ReachOf(cfg, capi.World.Player.Entity);
                scanCentre = new BlockPos((int)Math.Floor(around.X), (int)Math.Floor(around.Y), (int)Math.Floor(around.Z), dimension);
                scan = new PerchFinder(capi.World.BlockAccessor, scanCentre, (int)Math.Ceiling(reach.Sideways) + ScanMargin,
                    (int)Math.Ceiling(reach.Down) + ScanMargin + PerchFinder.MinAboveGround, (int)Math.Ceiling(reach.Up) + ScanMargin, quick: true);
                scanStartedMs = now;
            }
            if (scan == null) return;
            var spent = Stopwatch.StartNew();
            while (!scan.Done && spent.Elapsed.TotalMilliseconds < ScanBudgetMs) scan.Step();
            if (!scan.Done) return;
            finder = scan;
            scan = null;
        }

        void Aim(EntityPlayer ep)
        {
            if (finder == null)
            {
                marker.Hide();
                return;
            }
            Vec3d feet = ep.Pos.XYZ;
            Vec3d eyes = feet.AddCopy(ep.LocalEyePos.X, ep.LocalEyePos.Y, ep.LocalEyePos.Z);
            PerchFinder.Perch target = targeter.Pick(finder, feet, eyes, ep.Pos.GetViewVector().ToVec3d(), BranchLeapRules.ReachOf(cfg, ep), cfg.BranchLeapAimDegrees);
            if (target == null) marker.Hide();
            else marker.Show(target.Feet, ep.Pos.Dimension, BranchLeapRules.CanAfford(cfg, ep, BranchLeapRules.IsFighting(ep)), state == LeapState.Waiting);
        }

        /// <summary>A hit hard enough to knock the player out of a leap since the last call.</summary>
        bool TookHeavyHit(EntityPlayer ep)
        {
            // The game counts hits in "onHurtCounter" and puts the damage of the last one in "onHurt".
            int counter = ep.WatchedAttributes.GetInt("onHurtCounter");
            bool isNew = counter != hurtCounter;
            hurtCounter = counter;
            return isNew && ep.WatchedAttributes.GetFloat("onHurt") >= cfg.BranchLeapBreakDamage;
        }

        // ---------------- The leap ----------------

        void TryTakeOff(EntityPlayer ep)
        {
            if (capi.World.ElapsedMilliseconds - landedMs < PlantMs) return;
            Aim(ep);
            PerchFinder.Perch target = targeter.Target;
            if (target == null) return;
            bool fighting = BranchLeapRules.IsFighting(ep);
            if (!BranchLeapRules.CanAfford(cfg, ep, fighting))
            {
                state = LeapState.Idle;
                askedUntilMs = 0;
                lastResult = "not enough chakra";
                capi.TriggerIngameError(this, "shinobiarts-nochakra", "Not enough chakra to leap.");
                return;
            }

            Vec3d feet = ep.Pos.XYZ;
            arc = LeapTargeter.ClearArc(finder, feet, target.Feet.AddCopy(0, LandingGap, 0)) ?? new LeapArc(feet, target.Feet.AddCopy(0, LandingGap, 0));
            arcBlock = target.Block;
            flownSeconds = 0;
            tookOffMs = capi.World.ElapsedMilliseconds;
            expected = feet;
            askedUntilMs = 0;
            leavingLeaves = false;
            state = LeapState.Flying;
            targeter.Visited(new BlockPos((int)Math.Floor(feet.X), (int)Math.Floor(feet.Y - 0.05), (int)Math.Floor(feet.Z), ep.Pos.Dimension));
            marker.Hide();

            channel.SendPacket(new BranchLeapPacket { X = target.Block.X, Y = target.Block.Y, Z = target.Block.Z, Dimension = target.Block.dimension });
            chakra.ClientPredictSpend(BranchLeapRules.Cost(cfg, ep, fighting));
            capi.World.PlaySoundAt(BranchLeapServer.LeafSound, ep, ep.Player, true, BranchLeapServer.LeafSoundRange, BranchLeapServer.LeafSoundVolume);
        }

        /// <summary>Before each physics step of the local player.</summary>
        internal void BeforeStep(EntityPlayer ep)
        {
            if (state == LeapState.Flying)
            {
                if (ep.Pos.XYZ.DistanceTo(expected) > MaxOffPath) Stop("blocked on the way");
                else if (flownSeconds >= arc.Seconds) Land(ep);
            }
            if (leavingLeaves) leavingLeaves = IsInsideLeaves(ep);
        }

        /// <summary>Sets the motion for this step so the player follows the arc exactly, whatever wind, keys or gravity added.</summary>
        internal void Steer(EntityPos pos, float dt)
        {
            if (state != LeapState.Flying) return;
            flownSeconds += dt;
            expected = arc.At(flownSeconds);
            // Motion is in blocks per 1/60 s.
            double steps = dt * 60;
            pos.Motion.Set((expected.X - pos.X) / steps, (expected.Y - pos.Y) / steps, (expected.Z - pos.Z) / steps);
        }

        void Land(EntityPlayer ep)
        {
            ep.Pos.Motion.Set(0, 0, 0);
            // The client runs its own fall check; the server decides about damage (BranchLeapServer.IsLandingFree).
            ep.PositionBeforeFalling.Set(ep.Pos.X, ep.Pos.Y, ep.Pos.Z);
            targeter.Visited(arcBlock);
            landedMs = capi.World.ElapsedMilliseconds;
            leapsDone++;
            lastResult = $"landed after {arc.From.DistanceTo(arc.To):0.#} blocks in {arc.Seconds:0.00} s";
            jumpedFromLimb = true;
            state = WantsLeap ? LeapState.Waiting : LeapState.Idle;
        }

        /// <summary>Sneak in mid-leap: drop where you are.</summary>
        void LetGo(EntityPlayer ep)
        {
            Vec3d motion = ep.Pos.Motion;
            motion.Set(motion.X * SneakKeepsSpeed, Math.Min(0, motion.Y), motion.Z * SneakKeepsSpeed);
            Stop("let go with Sneak");
        }

        void Stop(string why)
        {
            if (state == LeapState.Flying)
            {
                leavingLeaves = true;
                lastResult = why;
            }
            state = LeapState.Idle;
            askedUntilMs = 0;
            keyUsed = true;
        }

        bool IsInsideLeaves(EntityPlayer ep)
        {
            Cuboidf box = ep.CollisionBox;
            var at = new BlockPos(ep.Pos.Dimension);
            for (int x = (int)Math.Floor(ep.Pos.X + box.X1); x <= (int)Math.Floor(ep.Pos.X + box.X2); x++)
            {
                for (int y = (int)Math.Floor(ep.Pos.Y); y <= (int)Math.Floor(ep.Pos.Y + box.Y2); y++)
                {
                    for (int z = (int)Math.Floor(ep.Pos.Z + box.Z1); z <= (int)Math.Floor(ep.Pos.Z + box.Z2); z++)
                    {
                        at.Set(x, y, z);
                        Block block = capi.World.BlockAccessor.GetBlock(at);
                        if (PlantCutting.IsNaturalLeaves(block)
                            && LimbShape.Touches(block.GetCollisionBoxes(capi.World.BlockAccessor, at), x, y, z, ep.Pos.XYZ, box.X2, 0, box.Y2)) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>For .branchleap status.</summary>
        public string DescribeStatus()
        {
            EntityPlayer ep = capi.World.Player.Entity;
            if (!available) return "Branch leaping is off: the game's player physics were not found (see the client log).";
            if (!cfg.BranchLeapEnabled) return "Branch leaping is switched off in the config (BranchLeapEnabled).";
            if (!BranchLeapRules.CanUse(cfg, ep)) return "You cannot branch leap: it needs Chakra Leaping.";
            BranchLeapRules.Reach reach = BranchLeapRules.ReachOf(cfg, ep);
            bool fighting = BranchLeapRules.IsFighting(ep);
            string spots = finder == null ? "none looked up (stand on a limb or jump)" : finder.Perches.Count.ToString();
            string target = targeter.Target == null ? "none" : $"{capi.World.BlockAccessor.GetBlock(targeter.Target.Block).Code}, {targeter.Target.Feet.DistanceTo(ep.Pos.XYZ):0.#} blocks away";
            return $"Reach: {reach.Sideways:0.#} sideways, {reach.Up:0.#} up, {reach.Down:0.#} down. Chakra per leap now: {BranchLeapRules.Cost(cfg, ep, fighting):0.##}{(fighting ? " (fighting)" : "")}{(TestMode.On(ep) ? ", free in test mode" : "")}."
                + $"\nOn a limb: {(IsOnLimb(ep) ? "yes" : "no")}. Landing spots around you: {spots}. Marked limb: {target}."
                + $"\nLeaps landed since joining: {leapsDone}. Last leap: {lastResult}.";
        }

        public override void Dispose()
        {
            BranchLeapPhysics.Unpatch();
            marker?.Dispose();
            othersLeapUntilMs.Clear();
            instance = null;
        }
    }
}
