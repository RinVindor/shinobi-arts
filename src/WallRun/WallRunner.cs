using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// The movement of wall running, without any game input or network: once per physics step it is given what the player
    /// wants and sets their motion. Speeds are in blocks per 1/60 s, like the game's motion.
    ///
    /// On a wall, the movement keys work in the direction the player looks: toward the wall is up, away from it is down,
    /// and sideways is along it. No keys means standing still on the wall.
    /// </summary>
    public class WallRunner
    {
        /// <summary>What the player wants and may do in one step.</summary>
        public struct Wish
        {
            /// <summary>The player may take hold of a wall now.</summary>
            public bool MayGrab;
            /// <summary>The player may stay on the wall they are on.</summary>
            public bool MayStay;
            /// <summary>Direction of the movement keys in the world: length 1, or 0 with no keys.</summary>
            public double X, Z;
            /// <summary>Where the player looks, length 1.</summary>
            public double LookX, LookY, LookZ;
            /// <summary>Speed on the wall.</summary>
            public double Speed;
            public bool Sprint;
            /// <summary>Sideways and upward speed of a kick off the wall.</summary>
            public double KickOut, KickUp;
        }

        /// <summary>Keys must point at least this straight into a wall to take hold of it (cosine of 60 degrees).</summary>
        const double GrabDirection = 0.5;
        /// <summary>Keys this close to straight up or straight along the wall count as exactly that (sine of 15 degrees).</summary>
        const double StraightenBelow = 0.26;
        /// <summary>How far from the wall the body may be while on it, for walls that are not flat.</summary>
        const double HoldReach = 0.35;
        const double GrabReach = 0.03;
        /// <summary>Fastest the body is pulled the rest of the way to the wall.</summary>
        const double PullSpeed = 0.1;
        /// <summary>Share of the way to the wanted speed covered in each step: about 0.1 s to full speed.</summary>
        const double Response = 0.35;
        /// <summary>From a walk, only walls higher than this are run up; lower ones need a jump or a sprint as usual.</summary>
        const double WalkGrabHeight = 1.2;
        /// <summary>The game steps over anything up to this high by itself.</summary>
        const double StepHeight = 0.65;
        /// <summary>A wall that starts higher above the feet than this is an overhang, not something to run up.</summary>
        const double MaxGrabBottom = 1;
        const double CrestLift = 0.03;
        const double MinCrestSpeed = 0.08;
        /// <summary>For this many steps nothing slows a kick down.</summary>
        const int KickSteps = 9;
        /// <summary>The wall just kicked off cannot be taken again for this many steps.</summary>
        const int RegrabSteps = 20;
        /// <summary>The least of a kick that goes straight away from the wall, so it always clears it.</summary>
        const double MinKickAway = 0.4;

        /// <summary>The side of the player the wall is on, or null when not on a wall.</summary>
        public BlockFacing Wall { get; private set; }

        public bool OnWall => Wall != null;

        /// <summary>How the last run ended, for the test command.</summary>
        public string LastEnd { get; private set; } = "none yet";

        /// <summary>
        /// The speed walking on flat ground settles at when each step pushes this much: the game then slows all motion by
        /// its ground drag of 0.3 (PModuleOnGround) and its air drag (PModuleMotionDrag).
        /// </summary>
        public static double GroundSpeed(double push)
        {
            double kept = 0.7 * Math.Pow(GlobalConstants.AirDragAlways, 33 / 60.0);
            return push * kept / (1 - kept);
        }

        double up, along;
        bool goingDown;
        bool kickAsked;
        int kickStepsLeft;
        double kickX, kickZ, kickY;
        BlockFacing kickedFrom;
        int regrabStepsLeft;

        /// <summary>Jump was pressed on the wall: kick off in the next step.</summary>
        public void AskKick() => kickAsked = OnWall;

        /// <summary>Hands the movement back at once, for a charged or branch leap that follows a kick.</summary>
        public void EndKick() => kickStepsLeft = 0;

        public void Release(string why)
        {
            if (!OnWall) return;
            Wall = null;
            kickAsked = false;
            LastEnd = why;
        }

        /// <summary>After the game has worked out this step's motion, before it moves the player.</summary>
        public void Steer(IBlockAccessor blocks, EntityPos pos, Cuboidf body, bool onGround, float dt, in Wish wish)
        {
            double steps = dt * 60;
            if (regrabStepsLeft > 0) regrabStepsLeft--;
            if (kickStepsLeft > 0) HoldKick(pos.Motion);
            if (OnWall && !wish.MayStay) Release("let go");
            if (!OnWall && wish.MayGrab) TryGrab(blocks, pos, body, onGround, steps, wish);
            if (!OnWall) return;
            if (kickAsked) Kick(pos.Motion, wish);
            else Run(blocks, pos, body, steps, wish);
        }

        /// <summary>After the game has moved the player. Returns true while on the wall.</summary>
        public bool AfterStep(bool onGround)
        {
            if (OnWall && onGround && goingDown) Release("ran down to the ground");
            return OnWall;
        }

        void TryGrab(IBlockAccessor blocks, EntityPos pos, Cuboidf body, bool onGround, double steps, in Wish wish)
        {
            BlockFacing side = null;
            double best = GrabDirection;
            foreach (BlockFacing facing in BlockFacing.HORIZONTALS)
            {
                double into = wish.X * facing.Normali.X + wish.Z * facing.Normali.Z;
                if (into < best || facing == kickedFrom && regrabStepsLeft > 0) continue;
                best = into;
                side = facing;
            }
            if (side == null) return;

            Vec3d motion = pos.Motion;
            double toward = Math.Max(0, motion.X * side.Normali.X + motion.Z * side.Normali.Z);
            if (WallProbe.Find(blocks, pos.X, pos.Y, pos.Z, pos.Dimension, body, side, toward * steps + GrabReach) is not { } wall) return;
            if (wall.Bottom - pos.Y > MaxGrabBottom) return;
            if (onGround && wall.Top - pos.Y < (wish.Sprint ? StepHeight : WalkGrabHeight)) return;

            Wall = side;
            kickStepsLeft = 0;
            // The speed toward the wall becomes speed up it.
            up = motion.Y < 0 && !onGround ? motion.Y : Math.Max(motion.Y, toward);
            along = motion.X * side.Normali.Z - motion.Z * side.Normali.X;
        }

        void Run(IBlockAccessor blocks, EntityPos pos, Cuboidf body, double steps, in Wish wish)
        {
            int nx = Wall.Normali.X, nz = Wall.Normali.Z;
            double wantUp = wish.X * nx + wish.Z * nz;
            double wantAlong = wish.X * nz - wish.Z * nx;
            if (Math.Abs(wantUp) < StraightenBelow)
            {
                wantUp = 0;
                wantAlong = Math.Sign(wantAlong);
            }
            else if (Math.Abs(wantAlong) < StraightenBelow)
            {
                wantAlong = 0;
                wantUp = Math.Sign(wantUp);
            }
            double ease = 1 - Math.Pow(1 - Response, steps);
            up += (wantUp * wish.Speed - up) * ease;
            along += (wantAlong * wish.Speed - along) * ease;
            goingDown = up < 0;

            if (WallProbe.Find(blocks, pos.X, pos.Y, pos.Z, pos.Dimension, body, Wall, HoldReach) is not { } wall)
            {
                if (wantUp > 0) Crest(pos.Motion);
                else Release("the wall ended");
                return;
            }

            // Stay on the wall: stop at its side edges and, going up, level with its top so the next step goes over it.
            double x = pos.X + along * nz * steps, z = pos.Z - along * nx * steps;
            if (along != 0 && WallProbe.Find(blocks, x, pos.Y, z, pos.Dimension, body, Wall, HoldReach) == null) along = 0;
            double rise = Math.Min(up * steps, Math.Max(0, wall.Top + CrestLift - pos.Y)) / steps;

            double pull = Math.Min(wall.Gap / steps, PullSpeed);
            pos.Motion.Set(nx * pull + along * nz, rise, nz * pull - along * nx);
        }

        /// <summary>Feet are level with the top: carry the speed forward onto it.</summary>
        void Crest(Vec3d motion)
        {
            double speed = Math.Max(up, MinCrestSpeed);
            motion.Set(Wall.Normali.X * speed + along * Wall.Normali.Z, CrestLift, Wall.Normali.Z * speed - along * Wall.Normali.X);
            Release("ran over the top");
        }

        void Kick(Vec3d motion, in Wish wish)
        {
            int nx = Wall.Normali.X, nz = Wall.Normali.Z;
            // The way the player looks; a look into the wall bounces off it like a mirror.
            double flat = Math.Sqrt(wish.LookX * wish.LookX + wish.LookZ * wish.LookZ);
            double x = flat > 0.01 ? wish.LookX / flat : -nx, z = flat > 0.01 ? wish.LookZ / flat : -nz;
            double side = x * nz - z * nx;
            double away = Math.Max(MinKickAway, Math.Abs(x * nx + z * nz));
            double length = Math.Sqrt(side * side + away * away);
            side /= length;
            away /= length;

            kickX = (side * nz - away * nx) * wish.KickOut;
            kickZ = (-side * nx - away * nz) * wish.KickOut;
            // Looking up or down tilts the kick.
            kickY = wish.KickUp * GameMath.Clamp(1 + wish.LookY * 0.5, 0.5, 1.4);
            motion.Set(kickX, kickY, kickZ);
            kickStepsLeft = KickSteps;
            kickedFrom = Wall;
            regrabStepsLeft = RegrabSteps;
            Release("kicked off");
        }

        /// <summary>
        /// For a moment after leaving the ground the game still brakes and jumps as if on it. This keeps a kick that
        /// follows soon after at its full speed.
        /// </summary>
        void HoldKick(Vec3d motion)
        {
            kickStepsLeft--;
            kickY = Math.Min(motion.Y, kickY);
            motion.Set(kickX, kickY, kickZ);
        }
    }
}
