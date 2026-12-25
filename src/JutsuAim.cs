using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Targeting shared by the attack jutsu. ND20 attacks are aimed at a target: a jutsu picks the creature the
    /// caster is looking at (within a small cone, in range, with nothing solid in between) and launches toward where
    /// it is now. Nothing homes in: a target that moves in time is missed.
    /// </summary>
    public static class JutsuAim
    {
        /// <summary>Half angle of the cone a single-target jutsu looks for its target in.</summary>
        public const float SingleTargetHalfAngle = 12f;
        /// <summary>Half angle of the cone a volley (several projectiles, each at a target) looks in.</summary>
        public const float VolleyHalfAngle = 35f;

        /// <summary>Middle of an entity's body, where attacks aim.</summary>
        public static Vec3d BodyCentre(Entity e) => e.Pos.XYZ.Add(0, (e.CollisionBox?.Y2 ?? 1f) * 0.5, 0);

        /// <summary>Something an attack jutsu can target: alive, interactable, a creature, not the caster or one of their clones.</summary>
        public static bool IsTarget(Entity caster, Entity x)
            => x != caster && x.Alive && x.IsInteractable && x is EntityAgent && x is not EntityElementBolt
               && (x is not EntityShadowClone clone || clone.Caster != caster);

        /// <summary>
        /// Targets in front of <paramref name="eye"/> within <paramref name="range"/> blocks and
        /// <paramref name="halfAngleDeg"/> of <paramref name="dir"/>, with line of sight, best aimed first.
        /// </summary>
        public static List<Entity> Targets(IWorldAccessor world, Entity caster, Vec3d eye, Vec3d dir, float range, float halfAngleDeg)
        {
            double cosHalf = Math.Cos(halfAngleDeg * GameMath.DEG2RAD);
            var found = new List<(Entity, double)>();
            foreach (var x in world.GetEntitiesAround(eye, range + 2, range + 2, x => IsTarget(caster, x)))
            {
                Vec3d mid = BodyCentre(x);
                Vec3d to = mid - eye;
                double dist = to.Length();
                if (dist < 0.01 || dist > range + (x.CollisionBox?.Width ?? 0.6f) * 0.5) continue;
                double cos = (to.X * dir.X + to.Y * dir.Y + to.Z * dir.Z) / dist;
                if (cos < cosHalf || Blocked(world, eye, mid, caster.Pos.Dimension)) continue;
                found.Add((x, cos));
            }
            found.Sort((a, b) => b.Item2.CompareTo(a.Item2));
            var result = new List<Entity>(found.Count);
            foreach (var (x, _) in found) result.Add(x);
            return result;
        }

        /// <summary>Unit direction from <paramref name="eye"/> to the best-aimed target, or <paramref name="dir"/> when there is none.</summary>
        public static Vec3d AimAtBest(IWorldAccessor world, Entity caster, Vec3d eye, Vec3d dir, float range)
        {
            var targets = Targets(world, caster, eye, dir, range, SingleTargetHalfAngle);
            return targets.Count == 0 ? dir : (BodyCentre(targets[0]) - eye).Normalize();
        }

        /// <summary>
        /// True when an area attack from <paramref name="from"/> can reach the target: nothing solid in the way of its
        /// body or its head. Someone looking over a low wall is still hit, someone fully behind it is not.
        /// </summary>
        public static bool Reaches(IWorldAccessor world, Vec3d from, Entity target)
        {
            int dimension = target.Pos.Dimension;
            return !Blocked(world, from, BodyCentre(target), dimension)
                || !Blocked(world, from, target.Pos.XYZ.Add(0, (target.CollisionBox?.Y2 ?? 1f) * 0.9, 0), dimension);
        }

        /// <summary>True when a solid block sits between the two points (no line of effect).</summary>
        public static bool Blocked(IWorldAccessor world, Vec3d from, Vec3d to, int dimension = 0)
        {
            Vec3d d = to - from;
            double len = d.Length();
            if (len < 0.5) return false;
            d.Normalize();
            var ba = world.BlockAccessor;
            var pos = new BlockPos(dimension);
            for (double s = 0.5; s < len - 0.3; s += 0.25)
            {
                Vec3d p = from + d * s;
                pos.Set((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z));
                var block = ba.GetBlock(pos);
                var boxes = block?.GetCollisionBoxes(ba, pos);
                if (boxes == null) continue;
                double lx = p.X - pos.X, ly = p.Y - pos.Y, lz = p.Z - pos.Z;
                foreach (var b in boxes)
                    if (b != null && b.Contains(lx, ly, lz)) return true;
            }
            return false;
        }
    }
}
