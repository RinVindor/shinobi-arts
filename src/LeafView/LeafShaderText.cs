using System;
using System.Text.RegularExpressions;

namespace ShinobiArts
{
    /// <summary>
    /// Adds the thinning of leaves to the text of the game's chunk shader. It only adds lines before and at the end of
    /// main(), so it works on every version of that shader and next to other changes made to it.
    /// </summary>
    public static class LeafShaderText
    {
        /// <summary>0 = leaves as usual, otherwise the share of the pixels of nearby leaves that is left out.</summary>
        public const string GapUniform = "shinobiLeafGapMax";
        public const string RangeUniform = "shinobiLeafRange";
        /// <summary>Season colour maps used by leaves, one bit each: maps 0 to 31, then 32 to 63.</summary>
        public const string SeasonsLowUniform = "shinobiLeafSeasonsLow";
        public const string SeasonsHighUniform = "shinobiLeafSeasonsHigh";
        /// <summary>The part of a season colour value that numbers the map; the two bits above it are flags of the game.</summary>
        public const int SeasonMapBits = 0x3F;

        const string VertexDeclarations = @"
uniform float shinobiLeafGapMax = 0.0;
uniform float shinobiLeafRange = 10.0;
uniform int shinobiLeafSeasonsLow = 0;
uniform int shinobiLeafSeasonsHigh = 0;
out float shinobiLeafGap;

";

        // worldPos is measured from the player's feet, in every camera mode.
        // Leaves are told apart by their season colours: the game drops the wind mode of leaves in deep shade, and the
        // twigs drawn inside branchy leaves have no season colours, so those stay solid.
        const string VertexCode = @"
    shinobiLeafGap = 0.0;
    if (shinobiLeafGapMax > 0.0) {
 #if USESSBO > 0
        int shinobiColors = vdata.colormapData;
 #else
        int shinobiColors = colormapData;
 #endif
        int shinobiWind = renderFlags & WindModeBitMask;
        int shinobiSeason = shinobiColors & 0x3F;
        bool shinobiIsLeaf = shinobiWind == WindModeLeavesMask && (shinobiColors & 0xFFF) != 0;
        if (shinobiWind == 0) {
            int shinobiSeasons = shinobiSeason < 32 ? shinobiLeafSeasonsLow : shinobiLeafSeasonsHigh;
            shinobiIsLeaf = ((shinobiSeasons >> (shinobiSeason & 31)) & 1) != 0;
        }
        if (shinobiIsLeaf) {
            float shinobiAboveMiddle = worldPos.y - 1.0;
            float shinobiAway = sqrt(dot(worldPos.xz, worldPos.xz) + shinobiAboveMiddle * shinobiAboveMiddle);
            float shinobiNear = 1.0 - smoothstep(shinobiLeafRange * 0.7, shinobiLeafRange, shinobiAway);
            // What the player stands on stays easier to see.
            float shinobiUnderfoot = (1.0 - smoothstep(1.0, 2.5, length(worldPos.xz))) * (1.0 - smoothstep(0.0, 0.5, worldPos.y)) * smoothstep(-2.5, -1.5, worldPos.y);
            shinobiLeafGap = shinobiLeafGapMax * shinobiNear * (1.0 - 0.6 * shinobiUnderfoot);
        }
    }
";

        const string FragmentDeclarations = @"
in float shinobiLeafGap;

";

        // The pattern is fixed to the screen, so leaves behind leaves leave out the same pixels and ten layers are as
        // see-through as one. It comes last because leaving out a pixel earlier would upset the texture lookups.
        const string FragmentCode = @"
    if (shinobiLeafGap > 0.0) {
        ivec2 shinobiCell = ivec2(gl_FragCoord.xy) & 3;
        int shinobiMix = shinobiCell.x ^ shinobiCell.y;
        int shinobiOrder = ((shinobiMix & 1) << 3) | ((shinobiCell.y & 1) << 2) | (shinobiMix & 2) | ((shinobiCell.y & 2) >> 1);
        if ((float(shinobiOrder) + 0.5) / 16.0 < shinobiLeafGap) discard;
    }
";

        static readonly Regex main = new Regex(@"^[ \t]*void\s+main\s*\(", RegexOptions.Multiline);

        /// <summary>Returns the changed vertex shader, or null when it does not look as expected.</summary>
        public static string PatchVertex(string code)
        {
            foreach (string needed in new[] { "worldPos", "colormapData", "renderFlags", "WindModeBitMask", "WindModeLeavesMask" })
            {
                if (code == null || !code.Contains(needed, StringComparison.Ordinal)) return null;
            }
            return Insert(code, VertexDeclarations, VertexCode);
        }

        /// <summary>Returns the changed fragment shader, or null when it does not look as expected.</summary>
        public static string PatchFragment(string code) => code == null ? null : Insert(code, FragmentDeclarations, FragmentCode);

        static string Insert(string code, string declarations, string atEndOfMain)
        {
            Match start = main.Match(code);
            int end = code.LastIndexOf('}');
            if (!start.Success || end < start.Index) return null;
            return code.Substring(0, start.Index) + declarations + code.Substring(start.Index, end - start.Index) + atEndOfMain + code.Substring(end);
        }
    }
}
