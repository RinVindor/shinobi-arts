using System;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Recent positions of a moving effect (newest first), so a trail can be drawn behind it.
    /// Kept small: a fixed ring of points, oldest dropped first.
    /// </summary>
    public sealed class FxTrail
    {
        const int MaxPoints = 24;
        const double MinStep = 0.04;

        readonly Vec3d[] points = new Vec3d[MaxPoints];
        readonly float[] times = new float[MaxPoints];
        int count;

        /// <summary>Records the head position at <paramref name="ageMs"/> and forgets points older than <paramref name="keepMs"/>.</summary>
        public void Push(Vec3d head, float ageMs, float keepMs)
        {
            if (count == 0 || points[0].SquareDistanceTo(head) > MinStep * MinStep)
            {
                Vec3d recycled = count == MaxPoints ? points[MaxPoints - 1] : new Vec3d();
                for (int i = Math.Min(count, MaxPoints - 1); i > 0; i--)
                {
                    points[i] = points[i - 1];
                    times[i] = times[i - 1];
                }
                points[0] = recycled.Set(head);
                times[0] = ageMs;
                if (count < MaxPoints) count++;
            }
            else
            {
                points[0].Set(head);
                times[0] = ageMs;
            }
            while (count > 1 && ageMs - times[count - 1] > keepMs) count--;
        }

        /// <summary>The newest point, or null before the first push.</summary>
        public Vec3d Head => count > 0 ? points[0] : null;

        /// <summary>Length of the trail in blocks.</summary>
        public double Length
        {
            get
            {
                double len = 0;
                for (int i = 1; i < count; i++) len += points[i - 1].DistanceTo(points[i]);
                return len;
            }
        }

        /// <summary>
        /// Writes into <paramref name="result"/> the point <paramref name="distance"/> blocks back along the trail.
        /// Returns false when the trail is shorter than that.
        /// </summary>
        public bool PointBack(double distance, Vec3d result)
        {
            if (count == 0) return false;
            if (distance <= 0)
            {
                result.Set(points[0]);
                return true;
            }
            double walked = 0;
            for (int i = 1; i < count; i++)
            {
                double seg = points[i - 1].DistanceTo(points[i]);
                if (walked + seg >= distance)
                {
                    double t = seg > 1e-6 ? (distance - walked) / seg : 0;
                    Vec3d a = points[i - 1], b = points[i];
                    result.Set(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
                    return true;
                }
                walked += seg;
            }
            return false;
        }

        /// <summary>Unit direction of travel (from the trail's tail to its head), or null while it has not moved.</summary>
        public Vec3d Direction()
        {
            if (count < 2) return null;
            Vec3d d = points[0] - points[count - 1];
            double len = d.Length();
            return len < 1e-4 ? null : d / len;
        }
    }
}
