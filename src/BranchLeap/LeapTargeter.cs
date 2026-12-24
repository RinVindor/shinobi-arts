using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Chooses the limb a player would leap to: the one nearest the middle of their view, with a lean towards
    /// comfortable distances, limbs that lead on to more limbs, and the limb already chosen, so the choice does not
    /// flicker. Limbs behind something solid are never chosen.
    /// </summary>
    public class LeapTargeter
    {
        /// <summary>Closer spots are a step away, not a leap.</summary>
        const double MinDistance = 2.5;
        /// <summary>The best spots by view are looked at more closely, this many at most.</summary>
        const int Shortlist = 12;
        /// <summary>When everything on the shortlist is blocked, this many more spots are tried, best first.</summary>
        const int FallbackCount = 60;
        const double DistanceWeight = 0.4;
        /// <summary>The distance that feels best, as a part of the full reach.</summary>
        const double ComfortableReach = 0.65;
        const double KeepBonus = 0.15;
        const double RecentPenalty = 0.6;
        const double DeadEndPenalty = 0.25;
        /// <summary>As much as a limb at the edge of the view loses to one in the middle.</summary>
        const double UprightTipPenalty = 1;
        /// <summary>Spots left this recently are avoided unless the player looks straight at them.</summary>
        const int RecentCount = 2;
        /// <summary>Aim at the middle of a standing body, not at its feet.</summary>
        const double AimHeight = 0.8;
        const double OnwardMinDistance = 4;
        /// <summary>When no limb in view can be reached, limbs up to this many times further from the middle of the view are used, if they lead the way the player looks.</summary>
        const double WideAim = 2;
        /// <summary>Such a limb must have another one this much further along the view.</summary>
        const double WideAimProgress = 4;
        const double ArcSampleBlocks = 0.25;
        const double BodyHalfWidth = 0.31;
        const double BodyBottom = 0.04;
        const double BodyTop = 1.87;

        readonly Queue<BlockPos> recent = new Queue<BlockPos>();

        public PerchFinder.Perch Target { get; private set; }

        public void Clear() => Target = null;

        /// <summary>Remembers a spot the player took off from or landed on.</summary>
        public void Visited(BlockPos block)
        {
            recent.Enqueue(block.Copy());
            while (recent.Count > RecentCount) recent.Dequeue();
        }

        public void Forget() => recent.Clear();

        /// <summary>Chooses again for a player with the feet and eyes here, looking this way. Null when no limb fits.</summary>
        public PerchFinder.Perch Pick(PerchFinder finder, Vec3d feet, Vec3d eyes, Vec3d look, BranchLeapRules.Reach reach, double aimDegrees)
        {
            BlockPos kept = Target?.Block;
            double aim = aimDegrees * GameMath.DEG2RAD;
            var inView = new List<(PerchFinder.Perch perch, double angle, double score)>();
            foreach (PerchFinder.Perch perch in finder.Perches)
            {
                if (perch.Kind == PerchFinder.PerchKind.Trunk || !InReach(feet, perch.Feet, reach, MinDistance)) continue;
                double angle = AngleTo(eyes, look, perch.Feet);
                if (angle > aim * WideAim) continue;
                double fromComfort = Math.Abs(perch.Feet.DistanceTo(feet) - reach.Sideways * ComfortableReach) / reach.Sideways;
                double score = angle / aim + DistanceWeight * fromComfort;
                if (perch.Block.Equals(kept)) score -= KeepBonus;
                if (recent.Contains(perch.Block)) score += RecentPenalty;
                if (perch.IsUprightTip) score += UprightTipPenalty;
                inView.Add((perch, angle, score));
            }

            var ranked = inView.Where(c => c.angle <= aim).OrderBy(c => c.score).Take(Shortlist + FallbackCount).ToList();
            Target = ranked.Take(Shortlist)
                .Select(c => (c.perch, score: c.score + (LeadsOn(finder, feet, c.perch, reach) ? 0 : DeadEndPenalty)))
                .OrderBy(c => c.score)
                .Concat(ranked.Skip(Shortlist).Select(c => (c.perch, c.score)))
                .Select(c => c.perch)
                .FirstOrDefault(CanReach);
            Target ??= inView.Where(c => c.angle > aim).OrderBy(c => c.score).Take(FallbackCount)
                .Select(c => c.perch)
                .FirstOrDefault(p => LeadsAlong(finder, feet, p, look, reach) && CanReach(p));
            return Target;

            bool CanReach(PerchFinder.Perch p) => finder.IsStillThere(p) && ClearArc(finder, feet, p.Feet) != null;
        }

        static bool InReach(Vec3d from, Vec3d to, BranchLeapRules.Reach reach, double minDistance)
        {
            double dx = to.X - from.X, dy = to.Y - from.Y, dz = to.Z - from.Z;
            double sidewaysSq = dx * dx + dz * dz;
            return sidewaysSq <= reach.Sideways * reach.Sideways && dy <= reach.Up && dy >= -reach.Down
                && sidewaysSq + dy * dy >= minDistance * minDistance;
        }

        static double AngleTo(Vec3d eyes, Vec3d look, Vec3d feet)
        {
            double dx = feet.X - eyes.X, dy = feet.Y + AimHeight - eyes.Y, dz = feet.Z - eyes.Z;
            double lengths = Math.Sqrt(dx * dx + dy * dy + dz * dz) * look.Length();
            if (lengths < 0.0001) return 0;
            return Math.Acos(GameMath.Clamp((dx * look.X + dy * look.Y + dz * look.Z) / lengths, -1, 1));
        }

        /// <summary>True when there is another limb to leap to beyond this one.</summary>
        static bool LeadsOn(PerchFinder finder, Vec3d from, PerchFinder.Perch perch, BranchLeapRules.Reach reach)
        {
            double wayX = perch.Feet.X - from.X, wayZ = perch.Feet.Z - from.Z;
            return finder.Perches.Exists(next => next.Kind != PerchFinder.PerchKind.Trunk
                && (next.Feet.X - perch.Feet.X) * wayX + (next.Feet.Z - perch.Feet.Z) * wayZ > 0
                && InReach(perch.Feet, next.Feet, reach, OnwardMinDistance));
        }

        /// <summary>True when a limb leads to another one that is further along the player's view than where they are now.</summary>
        static bool LeadsAlong(PerchFinder finder, Vec3d from, PerchFinder.Perch perch, Vec3d look, BranchLeapRules.Reach reach)
        {
            double flat = Math.Sqrt(look.X * look.X + look.Z * look.Z);
            if (flat < 0.0001) return false;
            return finder.Perches.Exists(next => next.Kind != PerchFinder.PerchKind.Trunk
                && ((next.Feet.X - from.X) * look.X + (next.Feet.Z - from.Z) * look.Z) / flat >= WideAimProgress
                && InReach(perch.Feet, next.Feet, reach, OnwardMinDistance));
        }

        /// <summary>The first path to a landing spot that nothing blocks: the normal arc, or a higher one over a branch. Null when both are blocked.</summary>
        public static LeapArc ClearArc(PerchFinder finder, Vec3d from, Vec3d to)
        {
            var arc = new LeapArc(from, to);
            if (IsClear(finder, arc)) return arc;
            arc = new LeapArc(from, to, LeapArc.HighArc);
            return IsClear(finder, arc) ? arc : null;
        }

        /// <summary>True when a body can follow the arc without meeting a trunk, a branch or any solid block. Leaves and twigs do not count.</summary>
        static bool IsClear(PerchFinder finder, LeapArc arc)
        {
            double length = arc.From.DistanceTo(arc.To);
            int samples = Math.Max(4, (int)Math.Ceiling(1.5 * length / ArcSampleBlocks));
            for (int i = 1; i <= samples; i++)
            {
                Vec3d at = arc.At(arc.Seconds * i / samples);
                if (finder.StopsLeap(at, BodyHalfWidth, BodyBottom, BodyTop)) return false;
            }
            return true;
        }
    }
}
