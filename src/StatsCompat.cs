using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>Safe stat lookups: the game's EntityStats indexer throws for a stat the entity has never had.</summary>
    public static class StatsCompat
    {
        /// <summary>The named stat, or null when the entity has none (many creatures have no walkspeed, some players no fallDamageFactor yet).</summary>
        public static EntityFloatStats Find(this EntityStats stats, string key)
        {
            if (stats == null || key == null) return null;
            try
            {
                return stats[key];
            }
            catch (System.Exception)
            {
                return null;
            }
        }
    }
}
