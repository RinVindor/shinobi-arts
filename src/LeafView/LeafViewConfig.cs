using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>This player's own choices for see-through leaves (ModConfig/shinobiarts-leafview.json).</summary>
    public class LeafViewConfig
    {
        public const string FileName = "shinobiarts-leafview.json";
        public const int MinRange = 3;
        public const int MaxRange = 32;
        public const int MaxOpacity = 100;

        public bool Enabled = true;

        /// <summary>Leaves up to this many blocks from the player turn see-through; the last third fades back to normal.</summary>
        public int Range = 10;

        /// <summary>How much of a leaf is still drawn close by, in percent. 100 changes nothing, 0 hides nearby leaves.</summary>
        public int OpacityPercent = 30;

        public void Clamp()
        {
            Range = GameMath.Clamp(Range, MinRange, MaxRange);
            OpacityPercent = GameMath.Clamp(OpacityPercent, 0, MaxOpacity);
        }
    }
}
