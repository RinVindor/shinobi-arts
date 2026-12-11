using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// Which liquids count as water for water jutsu. Vanilla liquid codes:
    /// "water" (lakes, rivers, rapids), "saltwater" (ocean), "boilingwater" (hot springs).
    /// Any other liquid whose code contains "water" (modded waters) also counts. Lava never does.
    /// </summary>
    public static class WaterLiquids
    {
        public static bool IsWater(Block fluid)
        {
            if (fluid == null || !fluid.IsLiquid()) return false;
            string code = fluid.LiquidCode;
            if (string.IsNullOrEmpty(code) || code == "lava") return false;
            return code == "water" || code == "saltwater" || code == "boilingwater" || code.Contains("water");
        }
    }
}
