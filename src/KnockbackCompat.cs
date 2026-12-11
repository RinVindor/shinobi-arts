using System;
using System.Reflection;
using Vintagestory.API.Common.Entities;

namespace ShinobiArts
{
    /// <summary>
    /// Knockback values in this mod are tuned for game 1.22, where DamageSource.KnockbackStrength
    /// was an arbitrary push (strength / 10 as a velocity, with a fixed upward lift).
    /// Game 1.23 reads KnockbackStrength as the distance in meters the target slides.
    /// Every jutsu passes its 1.22 number through <see cref="Strength"/>: on 1.22 it is returned
    /// unchanged; on 1.23 it becomes the distance that push used to carry a creature on 1.22,
    /// so jutsu feel the same on both versions.
    /// </summary>
    public static class KnockbackCompat
    {
        static bool? inMeters;

        /// <summary>True on game versions that read knockback in meters (1.23 and later).</summary>
        public static bool InMeters => inMeters ??=
            typeof(PModuleOnGround).GetMethod("EstimateKnockback", BindingFlags.Public | BindingFlags.Static) != null;

        /// <summary>Extra multiplier on the meters distance (config KnockbackDistanceScale). 1.23 only.</summary>
        public static float Scale = 1f;

        /// <summary>
        /// Converts a 1.22-scale strength to what the running game expects.
        /// The 1.22 push of strength S carried a creature about 1.5 * S^1.75 blocks
        /// (0.5 -> 0.45 m, 1 -> 1.5 m, 1.5 -> 3 m, 2.5 -> 7.5 m), simulated from the 1.22 physics.
        /// </summary>
        public static float Strength(float legacy)
        {
            if (!InMeters || legacy <= 0f) return legacy;
            return (float)(1.5 * Math.Pow(legacy, 1.75)) * Scale;
        }
    }
}
