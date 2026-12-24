using System;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// The path of one branch leap: up over a point a little above both ends, then down onto the landing spot from
    /// above. It always arrives after <see cref="Seconds"/>, whatever the height difference.
    /// </summary>
    public class LeapArc
    {
        const double MinSeconds = 0.35;
        const double MaxSeconds = 0.8;
        /// <summary>A leap over this many blocks (sideways plus height) takes the longest time.</summary>
        const double LongestPath = 20;
        /// <summary>How far the top of the arc is above the higher end, at least and at most.</summary>
        const double MinClearance = 0.6;
        const double MaxClearance = 1.6;
        /// <summary>Extra height of the arc tried when a branch blocks the normal one.</summary>
        public const double HighArc = 1.8;
        /// <summary>The most any arc rises above the higher end.</summary>
        public const double MaxRise = MaxClearance + HighArc;
        const double ClearancePerBlock = 0.06;

        readonly double upSpeed;
        readonly double gravity;

        public readonly Vec3d From;
        public readonly Vec3d To;
        public readonly double Seconds;

        public LeapArc(Vec3d from, Vec3d to, double extraHeight = 0)
        {
            From = from.Clone();
            To = to.Clone();
            double sideways = Math.Sqrt((to.X - from.X) * (to.X - from.X) + (to.Z - from.Z) * (to.Z - from.Z));
            double path = sideways + Math.Abs(to.Y - from.Y);
            Seconds = MinSeconds + (MaxSeconds - MinSeconds) * Math.Min(1, path / LongestPath);

            double top = Math.Max(from.Y, to.Y) + Math.Min(MaxClearance, MinClearance + ClearancePerBlock * sideways) + extraHeight;
            double rootSum = Math.Sqrt(2 * (top - from.Y)) + Math.Sqrt(2 * (top - to.Y));
            gravity = rootSum * rootSum / (Seconds * Seconds);
            upSpeed = Math.Sqrt(2 * gravity * (top - from.Y));
        }

        /// <summary>Where the feet are this long after takeoff.</summary>
        public Vec3d At(double seconds)
        {
            if (seconds >= Seconds) return To.Clone();
            double part = seconds / Seconds;
            return new Vec3d(
                From.X + (To.X - From.X) * part,
                From.Y + upSpeed * seconds - gravity * seconds * seconds / 2,
                From.Z + (To.Z - From.Z) * part);
        }
    }
}
