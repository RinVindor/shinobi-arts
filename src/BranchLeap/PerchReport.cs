using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>Sums up a finished scan: how many landing spots of each kind, and how many trees a player could leave for another tree.</summary>
    public static class PerchReport
    {
        public static string Describe(PerchFinder scan, BlockPos centre, int radius, BranchLeapRules.Reach beginner, BranchLeapRules.Reach master)
        {
            int logs = scan.Perches.Count(p => p.Kind == PerchFinder.PerchKind.Log);
            int branchy = scan.Perches.Count(p => p.Kind == PerchFinder.PerchKind.Branchy);
            int trunks = scan.Perches.Count(p => p.Kind == PerchFinder.PerchKind.Trunk);
            var withLog = scan.Perches.Where(p => p.Kind == PerchFinder.PerchKind.Log).Select(p => p.Tree).ToHashSet();

            var report = new StringBuilder();
            report.Append($"{scan.Trees.Count} trees of {PerchFinder.MinTreeHeight}+ blocks within {radius} blocks; {withLog.Count} have a log or branch to stand on.");
            if (scan.Trees.Count > 0) report.Append($" Tallest: {scan.Trees.Max(t => t.Height)} blocks.");
            report.Append($"\nLanding spots: {logs} on logs and branches (green), {branchy} on branchy leaves (yellow), {trunks} on trunk sides (blue).");

            // A tree near the edge may have neighbours outside the scan, so only trees a full leap inside it are judged.
            double inner = radius - master.Sideways;
            var judged = scan.Trees.Where(t => t.Foot.DistanceTo(centre.X, t.Foot.Y, centre.Z) <= inner).ToList();
            if (judged.Count == 0)
            {
                report.Append("\nNo tree close enough to you to judge leaps from; stand nearer or use a bigger radius.");
                return report.ToString();
            }
            report.Append($"\nOf the {judged.Count} trees nearest you, this many have another tree in reach (Beginner / Master):");
            AppendReach(report, "logs only", scan, judged, beginner, master, k => k == PerchFinder.PerchKind.Log);
            AppendReach(report, "logs + branchy leaves", scan, judged, beginner, master, k => k != PerchFinder.PerchKind.Trunk);
            AppendReach(report, "all three", scan, judged, beginner, master, k => true);
            return report.ToString();
        }

        static void AppendReach(StringBuilder report, string label, PerchFinder scan, List<PerchFinder.Tree> judged, BranchLeapRules.Reach beginner, BranchLeapRules.Reach master, System.Func<PerchFinder.PerchKind, bool> use)
        {
            var usable = scan.Perches.Where(p => use(p.Kind)).ToList();
            report.Append($"\n- {label}: {CountConnected(usable, judged, beginner)} / {CountConnected(usable, judged, master)}");
        }

        /// <summary>How many of the trees have a landing spot from which a spot in a different tree is within reach.</summary>
        public static int CountConnected(List<PerchFinder.Perch> perches, List<PerchFinder.Tree> judged, BranchLeapRules.Reach reach)
        {
            // Spots sorted into squares as wide as the reach, so each one is only compared with its surroundings.
            var squares = perches.GroupBy(p => Square(p.Feet, reach, 0, 0)).ToDictionary(g => g.Key, g => g.ToList());
            var connected = new HashSet<PerchFinder.Tree>();
            var wanted = judged.ToHashSet();
            foreach (PerchFinder.Perch from in perches)
            {
                if (!wanted.Contains(from.Tree) || connected.Contains(from.Tree)) continue;
                if (HasNeighbour(from, squares, reach)) connected.Add(from.Tree);
            }
            return connected.Count;
        }

        static bool HasNeighbour(PerchFinder.Perch from, Dictionary<(int, int), List<PerchFinder.Perch>> squares, BranchLeapRules.Reach reach)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (squares.TryGetValue(Square(from.Feet, reach, dx, dz), out var near) && near.Exists(to => InReach(from, to, reach))) return true;
                }
            }
            return false;
        }

        static (int, int) Square(Vec3d feet, BranchLeapRules.Reach reach, int dx, int dz)
            => ((int)Math.Floor(feet.X / reach.Sideways) + dx, (int)Math.Floor(feet.Z / reach.Sideways) + dz);

        static bool InReach(PerchFinder.Perch from, PerchFinder.Perch to, BranchLeapRules.Reach reach)
        {
            if (to.Tree == from.Tree) return false;
            double dx = to.Feet.X - from.Feet.X;
            double dy = to.Feet.Y - from.Feet.Y;
            double dz = to.Feet.Z - from.Feet.Z;
            return dx * dx + dz * dz <= reach.Sideways * reach.Sideways && dy <= reach.Up && dy >= -reach.Down;
        }
    }
}
