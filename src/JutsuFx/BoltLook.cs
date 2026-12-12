namespace ShinobiArts
{
    /// <summary>
    /// How a bolt looks in flight, chosen by the jutsu that fired it (ElementalJutsuDef.Look).
    /// Synced to clients as an int on the bolt entity, so keep the numbers stable.
    /// </summary>
    public enum BoltLook
    {
        /// <summary>A ball of the element (the plain nature bolt).</summary>
        Plain = 0,
        /// <summary>A spinning shuriken wrapped in the element (Kaen Shuriken, Raishuriken).</summary>
        Shuriken = 1,
        /// <summary>A thin, fast ray (Hisen, Raikōsen).</summary>
        Ray = 2,
        /// <summary>A smaller fireball, one of a volley (Hōsenka).</summary>
        Small = 3,
        /// <summary>A thin needle of water, one of a volley (Hakisuitoge).</summary>
        Needle = 4,
        /// <summary>A curved blade of wind (Kazegama).</summary>
        Blade = 5
    }
}
