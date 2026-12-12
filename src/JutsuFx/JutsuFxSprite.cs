namespace ShinobiArts
{
    /// <summary>
    /// Cells of the effects sprite sheet textures/effect/jutsufx.png (8 x 8 cells, drawn by tools/gen_jutsufx_sprites.py).
    /// The numbers are cell indexes, left to right, top to bottom, and must match that script.
    /// </summary>
    public enum JutsuFxSprite
    {
        Flame0 = 0,
        Flame1 = 1,
        Flame2 = 2,
        Flame3 = 3,
        Orb = 4,
        Spark = 5,
        Ring = 6,
        Smoke = 7,
        SoftStreak = 8,
        HardStreak = 9,
        Flare = 10,
        Water = 11,
        Foam = 12,
        Splash = 13,
        Pool = 14,
        WaterSheet = 15,
        WindCrescent = 16,
        WindRing = 17,
        WindWisp = 18,
        Leaf = 19,
        Crack = 20,
        Clod = 21,
        CelFire = 22,
        FireCurl = 23,
        Scorch = 24,
        CelSmoke = 25
    }

    /// <summary>Helpers for the sprite cells.</summary>
    public static class JutsuFxSprites
    {
        public const int GridSize = 8;
        public const int CellCount = GridSize * GridSize;
        public const int FlameFrames = 4;

        /// <summary>Flame flipbook frame for an index that counts up over time.</summary>
        public static JutsuFxSprite Flame(int frame) => JutsuFxSprite.Flame0 + (((frame % FlameFrames) + FlameFrames) % FlameFrames);
    }
}
