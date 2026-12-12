namespace ShinobiArts
{
    /// <summary>
    /// ND20 Redux range bands, converted for the mod. 5 ft = 1 block, and range grows
    /// with the jutsu's mastery tier (Beginner = 0 ... Master = 5), not with character level:
    /// Close 10 ft + 10 ft per tier, Medium 20 ft + 20 ft per tier, Long 30 ft + 30 ft per tier.
    /// Personal = you only, no save, no CR. ND20 saves (Reflex etc.) are not used: players dodge by moving.
    /// </summary>
    public static class JutsuRange
    {
        public const float FeetPerBlock = 5f;

        public static float CloseBlocks(int tier) => (10f + 10f * tier) / FeetPerBlock;
        public static float MediumBlocks(int tier) => (20f + 20f * tier) / FeetPerBlock;
        public static float LongBlocks(int tier) => (30f + 30f * tier) / FeetPerBlock;

        /// <summary>Range in blocks of an ND20 range band at a mastery tier; 0 for <see cref="RangeBand.None"/>.</summary>
        public static float Blocks(RangeBand band, int tier) => band switch
        {
            RangeBand.Close => CloseBlocks(tier),
            RangeBand.Medium => MediumBlocks(tier),
            RangeBand.Long => LongBlocks(tier),
            _ => 0f
        };
    }

    /// <summary>ND20 Redux range band of a jutsu ("Range: Close" and so on).</summary>
    public enum RangeBand
    {
        /// <summary>Not set: the jutsu uses its configured range.</summary>
        None,
        Close,
        Medium,
        Long
    }
}
