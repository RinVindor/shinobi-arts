using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using ProtoBuf;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// Clay mask data, loaded from config/claymasks.json, which tools/gen_claymasks.py writes from
    /// the mask templates in tools/claymask-templates/. The paint canvas is the front view of the mask: <see cref="W"/> x <see cref="H"/> cells,
    /// column = left to right as you face the wearer, row 0 at the top. Each style lists which cells are on the mask.
    ///
    /// A painted mask stores one byte per cell in saPaint: 0 = bare fired clay, 1..N = <see cref="Pigments"/> id.
    ///
    /// Eye holes: saEyes = eye template code (config "eyes", the 12 templates in tools/claymask-eyes/), saEyeSide = both | left |
    /// right (the wearer's left/right; the wearer's left is the right half of the canvas). Holes are cut at run time
    /// by making those cells transparent in the mask texture; the models keep a rim wall around every template.
    /// Hole cells are off the mask: they cannot be painted.
    /// </summary>
    public static class ClayMaskData
    {
        public const string AttrPaint = "saPaint";
        public static int W { get; private set; } = 32;
        public static int H { get; private set; } = 44;

        public class StyleCfg { public string code; public string[] cells; public int clay; }
        public class LegacyCfg { public string style; public string paint; }
        public class EyeCfg { public string code; public string[] cells; }
        public class Cfg
        {
            public int canvasW; public int canvasH;
            public string[] pigments;
            public List<StyleCfg> styles;
            public Dictionary<string, LegacyCfg> legacy;
            public List<EyeCfg> eyes;
        }

        public const string AttrEyes = "saEyes", AttrEyeSide = "saEyeSide";
        public static readonly string[] Sides = { "both", "left", "right" };
        /// <summary>Eye template codes in picker order.</summary>
        public static readonly List<string> Eyes = new();
        static readonly Dictionary<string, byte[]> eyeCells = new();   // 0 none, 1 wearer's left, 2 wearer's right
        static readonly Dictionary<string, bool[]> holeCache = new();

        public static readonly List<string> Styles = new();
        static readonly Dictionary<string, bool[]> cells = new();
        static readonly Dictionary<string, int> clay = new();
        public static readonly Dictionary<string, (string style, byte[] paint)> Legacy = new();
        public static bool Loaded { get; private set; }

        public static void Load(ICoreAPI api)
        {
            if (Loaded) return;
            try
            {
                var asset = api.Assets.TryGet(new AssetLocation("shinobiarts", "config/claymasks.json"));
                if (asset == null) { api.Logger.Error("[shinobiarts] Clay masks: config/claymasks.json is missing."); return; }
                var cfg = JsonConvert.DeserializeObject<Cfg>(asset.ToText());
                W = cfg.canvasW; H = cfg.canvasH;
                Styles.Clear(); cells.Clear(); clay.Clear(); Legacy.Clear();
                foreach (var s in cfg.styles)
                {
                    var m = new bool[W * H];
                    for (int y = 0; y < H && y < s.cells.Length; y++)
                        for (int x = 0; x < W && x < s.cells[y].Length; x++)
                            m[y * W + x] = s.cells[y][x] == '#';
                    Styles.Add(s.code);
                    cells[s.code] = m;
                    clay[s.code] = s.clay;
                }
                Eyes.Clear(); eyeCells.Clear();
                lock (holeCache) holeCache.Clear();
                if (cfg.eyes != null)
                    foreach (var e in cfg.eyes)
                    {
                        var m = new byte[W * H];
                        for (int y = 0; y < H && y < e.cells.Length; y++)
                            for (int x = 0; x < W && x < e.cells[y].Length; x++)
                                m[y * W + x] = e.cells[y][x] switch { 'L' => (byte)1, 'R' => (byte)2, _ => (byte)0 };
                        Eyes.Add(e.code);
                        eyeCells[e.code] = m;
                    }
                if (cfg.legacy != null)
                    foreach (var kv in cfg.legacy)
                        Legacy[kv.Key] = (kv.Value.style, Convert.FromBase64String(kv.Value.paint));
                if (cfg.pigments != null && !cfg.pigments.SequenceEqual(Pigments.Codes))
                    api.Logger.Warning("[shinobiarts] Clay masks: pigment list in claymasks.json differs from Pigments.cs; rerun tools/gen_claymasks.py.");
                Loaded = true;
            }
            catch (Exception e)
            {
                api.Logger.Error("[shinobiarts] Clay masks: could not read config/claymasks.json: {0}", e);
            }
        }

        public static bool IsStyle(string s) => s != null && cells.ContainsKey(s);
        public static int ClayFor(string style) => clay.TryGetValue(style ?? "", out int c) ? c : 0;

        public static bool OnMask(string style, int x, int y)
        {
            if (x < 0 || y < 0 || x >= W || y >= H || style == null || !cells.TryGetValue(style, out var m)) return false;
            return m[y * W + x];
        }

        /// <summary>On the mask and not cut out by its eye holes.</summary>
        public static bool OnMask(string style, int x, int y, bool[] holes)
            => OnMask(style, x, y) && (holes == null || !holes[y * W + x]);

        public static int CellCount(string style, bool[] holes = null)
        {
            int n = 0;
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (OnMask(style, x, y, holes)) n++;
            return n;
        }

        public static bool IsEye(string e) => e != null && eyeCells.ContainsKey(e);
        public static string NormSide(string side) => side == "left" || side == "right" ? side : "both";

        /// <summary>Cells cut by an eye template on the given side(s), or null for no eye holes.</summary>
        public static bool[] Holes(string eyes, string side)
        {
            if (!IsEye(eyes)) return null;
            side = NormSide(side);
            string key = eyes + "-" + side;
            lock (holeCache)
            {
                if (holeCache.TryGetValue(key, out var h)) return h;
                var src = eyeCells[eyes];
                h = new bool[W * H];
                for (int i = 0; i < h.Length; i++)
                    h[i] = src[i] != 0 && (side == "both" || (side == "left" ? src[i] == 1 : src[i] == 2));
                holeCache[key] = h;
                return h;
            }
        }

        // ================= where the mask sits on the face =================

        /// <summary>
        /// Where the mask sits on the wearer's face, in canvas cells: X = columns towards the viewer's right (the
        /// wearer's left), Y = rows up. Stored on the item as two ints; a mask without them uses
        /// <see cref="AutoOffset"/> for its eye holes.
        /// </summary>
        public const string AttrOffsetX = "saMaskOffsetX", AttrOffsetY = "saMaskOffsetY";
        public const int MaxOffsetX = 3, MaxOffsetY = 6;

        public static int ClampX(int x) => Math.Clamp(x, -MaxOffsetX, MaxOffsetX);
        public static int ClampY(int y) => Math.Clamp(y, -MaxOffsetY, MaxOffsetY);

        // Geometry of the fitted worn shapes (tools/fit-claymasks.js; keep the numbers in step), in Head-local units:
        // face is -X, the head front is z 0..5 (z = the viewer's right), y 0..5 (up).
        const double FitKZ = 0.8, FitKY = 0.72, FitEyeY = 2.15;
        const double TplSZ = 5.4 / 323.0, TplSY = 6.4 / 425.0;   // gen_claymasks.py SZ, SY
        static double TplZ(double col) => 2.5 + (32.0 + 12.5 * col - 231.5) * TplSZ;
        static double TplY(double row) => 5.3 - (-15.0 + 12.5 * row - 110.0) * TplSY;
        static readonly double FitRowY = TplY(23.5);

        /// <summary>Head-local z of a canvas column edge (fractional columns allowed), mask not moved.</summary>
        // Fit v2: wider about the face centre, taller above the eye row only (chin and offset step unchanged).
        const double FitKZ2 = 1.18, FitKU = 1.5, FitKD = 1.0;
        static double V1Z(double col) => 2.5 + FitKZ * (TplZ(col) - 2.5);
        static double V1Y(double row) => FitEyeY + FitKY * (TplY(row) - FitRowY);
        public static double CellZ(double col) => 2.5 + FitKZ2 * (V1Z(col) - 2.5);
        /// <summary>Head-local y of a canvas row edge, mask not moved.</summary>
        public static double CellY(double row) { double d = V1Y(row) - FitEyeY; return FitEyeY + (d > 0 ? FitKU : FitKD) * d; }
        /// <summary>Canvas column at head-local z (inverse of <see cref="CellZ"/>).</summary>
        public static double ColAt(double z) => ((2.5 + (z - 2.5) / FitKZ2 / FitKZ - 2.5) / TplSZ + 231.5 - 32.0) / 12.5;
        /// <summary>Canvas row at head-local y (inverse of <see cref="CellY"/>).</summary>
        public static double RowAt(double y)
        {
            double d = y - FitEyeY, y1 = FitEyeY + d / (d > 0 ? FitKU : FitKD);
            return ((5.3 - (FitRowY + (y1 - FitEyeY) / FitKY)) / TplSY + 110.0 + 15.0) / 12.5;
        }
        /// <summary>Head units one offset step moves the mask: one cell (below the eye row, same as 0.71.0, so stored offsets still fit).</summary>
        public static double StepZ => CellZ(1) - CellZ(0);
        public static double StepY => FitKD * (V1Y(30) - V1Y(31));

        /// <summary>The default seraph's eyes (seraphskinparts/face/*.json "R eye", "L eye2"): z0, z1, y0, y1.</summary>
        static readonly double[][] SeraphEyes = { new[] { 0.9, 2.1, 1.75, 2.55 }, new[] { 2.9, 4.1, 1.75, 2.55 } };

        /// <summary>
        /// Offset that puts the holes over the seraph's eyes: the vertical step (no sideways move) whose hole cells
        /// cover the most of both eyes, nearest to 0 on a tie. 0 for no eye holes. Most templates line up at 0 already
        /// (the shapes are fitted to their eye row); twin streaks and four eyes sit higher.
        /// </summary>
        public static int AutoOffset(string eyes, string side)
        {
            var holes = Holes(eyes, side);
            if (holes == null) return 0;
            int best = 0;
            double bestCover = -1;
            for (int k = 0; k <= 2 * MaxOffsetY; k++)
            {
                int dy = (k + 1) / 2 * (k % 2 == 1 ? 1 : -1);   // 0, 1, -1, 2, -2, ...
                double cover = 0;
                for (int r = 0; r < H; r++)
                    for (int c = 0; c < W; c++)
                    {
                        if (!holes[r * W + c]) continue;
                        double z0 = CellZ(c), z1 = CellZ(c + 1), y1 = CellY(r) + dy * StepY, y0 = CellY(r + 1) + dy * StepY;
                        foreach (var e in SeraphEyes)
                        {
                            double oz = Math.Min(z1, e[1]) - Math.Max(z0, e[0]), oy = Math.Min(y1, e[3]) - Math.Max(y0, e[2]);
                            if (oz > 0 && oy > 0) cover += oz * oy;
                        }
                    }
                if (cover > bestCover + 1e-6) { bestCover = cover; best = dy; }
            }
            return best;
        }

        /// <summary>"" for no holes, else "eyes-side" (texture names, mesh cache keys).</summary>
        public static string EyeKey(string eyes, string side) => IsEye(eyes) ? eyes + "-" + NormSide(side) : "";

        public static byte[] NewPaint() => new byte[W * H];
        public static bool Valid(byte[] p) => p != null && p.Length == W * H;

        /// <summary>Copy of a paint grid with unknown pigments and cells off the mask cleared.</summary>
        public static byte[] Clean(string style, byte[] p, bool[] holes = null)
        {
            var o = NewPaint();
            if (!Valid(p)) return o;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (p[i] > 0 && p[i] <= Pigments.Count && OnMask(style, x, y, holes)) o[i] = p[i];
                }
            return o;
        }

        public static int Painted(byte[] p) => Valid(p) ? p.Count(b => b != 0) : 0;

        /// <summary>Short stable key of a paint grid (texture name).</summary>
        public static string Key(byte[] p)
        {
            if (!Valid(p)) return "blank";
            unchecked
            {
                ulong h = 1469598103934665603UL;
                foreach (var b in p) { h ^= b; h *= 1099511628211UL; }
                return h.ToString("x16");
            }
        }

        public static readonly int ClayWhite = (255 << 24) | (236 << 16) | (232 << 8) | 222;

        /// <summary>
        /// The mask texture (W x H ARGB): bare fired clay with a faint grain, painted cells in their pigment with a
        /// slight brush variation. Same picture in the paint window preview and in game.
        /// </summary>
        public static int[] Compose(byte[] paint, bool[] holes = null)
        {
            var px = new int[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (holes != null && holes[i]) { px[i] = 0; continue; }
                    int id = Valid(paint) ? paint[i] : 0;
                    int c = id == 0 ? ClayWhite : Pigments.ColorOf(id);
                    int n = Noise(x, y, id == 0 ? 5 : 7);
                    px[i] = Shade(c, n);
                }
            return px;
        }

        public static readonly int ClayRaw = (255 << 24) | (150 << 16) | (112 << 8) | 96;

        /// <summary>Raw (unfired) mask texture with its eye holes cut (transparent).</summary>
        public static int[] ComposeRaw(bool[] holes)
        {
            var px = new int[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    px[i] = holes != null && holes[i] ? 0 : Shade(ClayRaw, Noise(x, y, 5));
                }
            return px;
        }

        static int Noise(int x, int y, int amp)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return (int)((uint)(h ^ (h >> 16)) % (uint)(2 * amp + 1)) - amp;
            }
        }

        static int Shade(int c, int n)
        {
            int r = Math.Clamp(((c >> 16) & 255) + n, 0, 255), g = Math.Clamp(((c >> 8) & 255) + n, 0, 255), b = Math.Clamp((c & 255) + n, 0, 255);
            return (255 << 24) | (r << 16) | (g << 8) | b;
        }
    }

    [ProtoContract]
    public class ClayMaskPaintPacket
    {
        /// <summary>Inventory id and slot of the mask being painted (must be one of the sender's own inventories).</summary>
        [ProtoMember(1)] public string InventoryId;
        [ProtoMember(2)] public int SlotId;
        [ProtoMember(3)] public byte[] Paint;
        [ProtoMember(4)] public string Style;
    }

    /// <summary>Eye hole choice: Mode 0 = cut the raw mask in InventoryId/SlotId, 1 = for the mask being clay formed at X,Y,Z.</summary>
    [ProtoContract]
    public class ClayMaskEyesPacket
    {
        [ProtoMember(1)] public int Mode;
        [ProtoMember(2)] public string InventoryId;
        [ProtoMember(3)] public int SlotId;
        [ProtoMember(4)] public int X;
        [ProtoMember(5)] public int Y;
        [ProtoMember(6)] public int Z;
        [ProtoMember(7)] public string Eyes;
        [ProtoMember(8)] public string Side;
        [ProtoMember(9)] public string Style;
        [ProtoMember(10)] public int Dim;
        /// <summary>Where the mask sits on the face (cells, see ClayMaskData.AttrOffsetX). Ignored when HasOffset is false (older clients).</summary>
        [ProtoMember(11)] public int OffsetX;
        [ProtoMember(12)] public int OffsetY;
        [ProtoMember(13)] public bool HasOffset;
    }
}
