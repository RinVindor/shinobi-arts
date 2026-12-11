using System;
using System.Collections.Generic;
using ProtoBuf;

namespace ShinobiArts
{
    /// <summary>
    /// Kage hat art: the cone colours, the symbol mask painted on the white front panel, and the
    /// textures drawn from them. Everything that shows a hat (worn, held, the paint window preview) uses
    /// <see cref="ComposePanel"/> and <see cref="ComposeCone"/>, so the preview matches the game.
    ///
    /// Face texture: 72 x 45 px, one pyramid face (triangle, apex at the top centre). The bottom 3 rows are the
    /// white brim trim. The white panel is the triangle rows 14..41 with a 48 px base; the symbol grid is its
    /// 48 x 28 bounding box, only cells inside the panel triangle can be painted.
    /// </summary>
    public static class KageHatArt
    {
        public const int FaceW = 72, FaceH = 45;
        public const int TrimRows = 3;
        public const int PanelTop = 14, PanelBase = 48;
        public const int W = 48, H = 28;                 // symbol grid = panel bounding box
        public const int OffX = (FaceW - PanelBase) / 2; // 12
        public const int OffY = PanelTop;                // 14
        public const int Bytes = (W * H + 7) / 8;        // 168

        public const string DefaultColor = "red";

        /// <summary>In-game cloth colours (vanilla linen averages) a hat can be dyed with.</summary>
        public static readonly Dictionary<string, int> Colors = new()
        {
            ["red"] = Rgb(159, 73, 59),
            ["orange"] = Rgb(171, 96, 40),
            ["yellow"] = Rgb(157, 126, 24),
            ["green"] = Rgb(101, 143, 84),
            ["blue"] = Rgb(71, 106, 143),
            ["purple"] = Rgb(87, 74, 114),
            ["pink"] = Rgb(159, 80, 131),
            ["brown"] = Rgb(99, 67, 53),
            ["gray"] = Rgb(112, 111, 115),
            ["black"] = Rgb(50, 50, 50),
            ["white"] = Rgb(209, 209, 211),
            ["plain"] = Rgb(188, 173, 156),
        };

        public static bool IsColor(string c) => c != null && Colors.ContainsKey(c);

        static int Rgb(int r, int g, int b) => (255 << 24) | (r << 16) | (g << 8) | b;
        static int R(int c) => (c >> 16) & 255;
        static int G(int c) => (c >> 8) & 255;
        static int B(int c) => c & 255;
        static int Argb(int a, int r, int g, int b) => (a << 24) | (Math.Clamp(r, 0, 255) << 16) | (Math.Clamp(g, 0, 255) << 8) | Math.Clamp(b, 0, 255);

        // ================= mask =================

        public static byte[] NewMask() => new byte[Bytes];
        public static bool Valid(byte[] m) => m != null && m.Length == Bytes;

        /// <summary>True if grid cell (x, y) lies on the white panel (the only paintable cells).</summary>
        public static bool InPanel(int x, int y)
        {
            if (x < 0 || y < 0 || x >= W || y >= H) return false;
            double hw = PanelBase / 2.0 * (y + 0.5) / H;
            return Math.Abs(x + 0.5 - W / 2.0) <= hw;
        }

        public static bool Get(byte[] m, int x, int y)
        {
            if (m == null || x < 0 || y < 0 || x >= W || y >= H) return false;
            int i = y * W + x;
            return (m[i >> 3] & (1 << (i & 7))) != 0;
        }

        public static void Set(byte[] m, int x, int y, bool on)
        {
            if (m == null || !InPanel(x, y)) return;
            int i = y * W + x;
            if (on) m[i >> 3] |= (byte)(1 << (i & 7));
            else m[i >> 3] &= (byte)~(1 << (i & 7));
        }

        public static int Count(byte[] m)
        {
            int n = 0;
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (Get(m, x, y)) n++;
            return n;
        }

        /// <summary>Drops any painted cells outside the panel (masks from the network are not trusted).</summary>
        public static byte[] Clean(byte[] m)
        {
            var r = NewMask();
            if (!Valid(m)) return r;
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (Get(m, x, y)) Set(r, x, y, true);
            return r;
        }

        public static byte[] Mirror(byte[] m)
        {
            var r = NewMask();
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (Get(m, x, y)) Set(r, W - 1 - x, y, true);
            return r;
        }

        /// <summary>
        /// Fits a headband emblem (40 x 22) onto the panel: crops it to its carved cells, scales it (keeping its
        /// shape) to the largest box that fits low in the triangle, and centres it. Small emblems keep 1:1 scale.
        /// </summary>
        public static byte[] FromEmblem(byte[] emblem)
        {
            var r = NewMask();
            if (emblem == null) return r;
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            for (int y = 0; y < Emblem.H; y++)
                for (int x = 0; x < Emblem.W; x++)
                    if (Emblem.Get(emblem, x, y)) { minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y); }
            if (maxX < 0) return r;
            int ew = maxX - minX + 1, eh = maxY - minY + 1;

            // Try scales from 1 down; take the first whose box fits inside the triangle, sitting 1 row above the base.
            for (double s = 1.0; s > 0.15; s -= 0.02)
            {
                int bw = Math.Max(1, (int)Math.Round(ew * s)), bh = Math.Max(1, (int)Math.Round(eh * s));
                int by1 = H - 2, by0 = by1 - bh + 1;
                if (by0 < 0) continue;
                int bx0 = (W - bw) / 2, bx1 = bx0 + bw - 1;
                if (!InPanel(bx0, by0) || !InPanel(bx1, by0)) continue;
                for (int y = 0; y < bh; y++)
                    for (int x = 0; x < bw; x++)
                    {
                        // sample the emblem cell area this cell covers; on if any carved cell falls in it at small scale
                        double sx0 = minX + x / s, sx1 = minX + (x + 1) / s, sy0 = minY + y / s, sy1 = minY + (y + 1) / s;
                        int on = 0, tot = 0;
                        for (int ey = (int)Math.Floor(sy0); ey < Math.Ceiling(sy1); ey++)
                            for (int ex = (int)Math.Floor(sx0); ex < Math.Ceiling(sx1); ex++)
                            {
                                tot++;
                                if (Emblem.Get(emblem, ex, ey)) on++;
                            }
                        if (tot > 0 && on * 2.6 >= tot) Set(r, bx0 + x, by0 + y, true);
                    }
                return r;
            }
            return r;
        }

        // ================= textures =================

        public static bool InFace(int x, int y)
        {
            double hw = FaceW / 2.0 * (y + 0.5) / FaceH;
            return Math.Abs(x + 0.5 - FaceW / 2.0) <= hw;
        }

        static bool InPanelPx(int px, int py) => py >= OffY && py < OffY + H && InPanel(px - OffX, py - OffY);

        static int Noise(int x, int y)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 15) - 7; // -7..8
            }
        }

        public static int ColorOf(string color) => Colors.TryGetValue(color ?? DefaultColor, out int c) ? c : Colors[DefaultColor];

        /// <summary>Colour the symbol is painted in: a deeper shade of the hat, dark enough to read on white.</summary>
        public static int SymbolColor(string color)
        {
            int c = ColorOf(color);
            double k = 0.72;
            int r = (int)(R(c) * k), g = (int)(G(c) * k), b = (int)(B(c) * k);
            double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
            if (lum > 0.42) { double f = 0.42 / lum; r = (int)(r * f); g = (int)(g * f); b = (int)(b * f); }
            return Argb(255, r, g, b);
        }

        /// <summary>One pyramid face in the hat colour, with the white brim trim (ARGB, FaceW x FaceH).</summary>
        public static int[] ComposeCone(string color)
        {
            int c = ColorOf(color);
            var px = new int[FaceW * FaceH];
            for (int y = 0; y < FaceH; y++)
                for (int x = 0; x < FaceW; x++)
                {
                    if (!InFace(x, y)) continue;
                    int n = Noise(x, y);
                    // slightly lighter towards the top, like light on the slope
                    int shade = (int)(10 * (1 - y / (double)FaceH)) - 4;
                    if (y >= FaceH - TrimRows) px[y * FaceW + x] = Argb(255, 226 + n / 2, 226 + n / 2, 222 + n / 2);
                    else px[y * FaceW + x] = Argb(255, R(c) + n + shade, G(c) + n + shade, B(c) + n + shade);
                }
            return px;
        }

        /// <summary>The front face: hat colour, white panel, and the symbol painted in a deeper shade of the hat colour.</summary>
        public static int[] ComposePanel(string color, byte[] mask)
        {
            var px = ComposeCone(color);
            int sym = SymbolColor(color);
            for (int y = 0; y < FaceH - TrimRows; y++)
                for (int x = 0; x < FaceW; x++)
                {
                    if (!InPanelPx(x, y)) continue;
                    int n = Noise(x, y) / 2;
                    int gx = x - OffX, gy = y - OffY;
                    if (Get(mask, gx, gy)) px[y * FaceW + x] = Argb(255, R(sym) + n, G(sym) + n, B(sym) + n);
                    else
                    {
                        // a faint grey line on the panel's edge so it reads as a separate patch of cloth
                        bool edge = !InPanel(gx - 1, gy) || !InPanel(gx + 1, gy);
                        int v = edge ? 214 : 236;
                        px[y * FaceW + x] = Argb(255, v + n, v + n, v - 3 + n);
                    }
                }
            return px;
        }

        /// <summary>Short, stable key for a mask (texture cache names).</summary>
        public static string MaskKey(byte[] m)
        {
            if (!Valid(m) || Count(m) == 0) return "0";
            ulong h = 14695981039346656037UL;
            foreach (byte b in m) { h ^= b; h *= 1099511628211UL; }
            return h.ToString("x16");
        }
    }

    // ================= packets =================

    [ProtoContract]
    public class KageHatOpenPaintPacket
    {
        [ProtoMember(1)] public int VillageId;
        [ProtoMember(2)] public string VillageName;
        [ProtoMember(3)] public string Color;
        [ProtoMember(4)] public byte[] StartMask;
        [ProtoMember(5)] public byte[] EmblemMask;
        /// <summary>The hat in hand is not bound yet: finishing will make it the village's Kage hat.</summary>
        [ProtoMember(6)] public bool Claim;
        /// <summary>The village already has a Kage hat: claiming this one retires the old one.</summary>
        [ProtoMember(7)] public bool ReplacesOld;
    }

    [ProtoContract]
    public class KageHatPaintSubmitPacket
    {
        [ProtoMember(1)] public byte[] Mask;
    }
}
