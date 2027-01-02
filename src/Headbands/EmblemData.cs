using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using ProtoBuf;

namespace ShinobiArts
{
    /// <summary>
    /// Village emblems. An emblem is a 40 x 22 bit mask carved into the die face. It sits inside the rivets of
    /// the 64 x 32 plate texture at (12, 5). Everything that draws an emblem (worn plate, held item, carving preview)
    /// goes through <see cref="ComposePlate"/>, so the preview shows exactly what the game draws.
    /// </summary>
    public static class Emblem
    {
        public const int W = 40, H = 22;
        public const int PlateW = 64, PlateH = 32;
        public const int OffX = 12, OffY = 5;
        public const int Bytes = (W * H + 7) / 8; // 110

        /// <summary>Village id used by /sa emblem test (built-in pattern, never registered).</summary>
        public const int TestVillageId = -1;

        public static byte[] NewMask() => new byte[Bytes];

        public static bool Get(byte[] m, int x, int y)
        {
            if (m == null || x < 0 || y < 0 || x >= W || y >= H) return false;
            int i = y * W + x;
            return (m[i >> 3] & (1 << (i & 7))) != 0;
        }

        public static void Set(byte[] m, int x, int y, bool on)
        {
            if (m == null || x < 0 || y < 0 || x >= W || y >= H) return;
            int i = y * W + x;
            if (on) m[i >> 3] |= (byte)(1 << (i & 7));
            else m[i >> 3] &= (byte)~(1 << (i & 7));
        }

        public static int Count(byte[] m)
        {
            int n = 0;
            if (m == null) return 0;
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (Get(m, x, y)) n++;
            return n;
        }

        public static bool Valid(byte[] m) => m != null && m.Length == Bytes;

        public static byte[] Mirror(byte[] m)
        {
            var r = NewMask();
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (Get(m, x, y)) Set(r, W - 1 - x, y, true);
            return r;
        }

        /// <summary>
        /// How different two emblems are, 0 (same) to 1 (nothing shared): the share of carved voxels that don't match,
        /// at the best alignment of b against a (shifted up to 3 voxels either way, plain or mirrored).
        /// </summary>
        public static float Difference(byte[] a, byte[] b)
        {
            int ca = Count(a), cb = Count(b);
            if (ca == 0 && cb == 0) return 0f;
            float best = 1f;
            foreach (var bb in new[] { b, Mirror(b) })
            {
                for (int dy = -3; dy <= 3; dy++)
                    for (int dx = -3; dx <= 3; dx++)
                    {
                        int diff = 0;
                        for (int y = 0; y < H; y++)
                            for (int x = 0; x < W; x++)
                                if (Get(a, x, y) != Get(bb, x - dx, y - dy)) diff++;
                        float f = diff / (float)Math.Max(1, Math.Max(ca, cb));
                        if (f < best) best = f;
                    }
            }
            return Math.Min(1f, best);
        }

        /// <summary>Built-in pattern for /sa emblem test: a pine tree with a trunk.</summary>
        public static byte[] TestPattern()
        {
            var m = NewMask();
            // outline of a three-tier tree
            void Line(int x0, int y0, int x1, int y1)
            {
                int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1, dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1, err = dx + dy;
                while (true)
                {
                    Set(m, x0, y0, true);
                    if (x0 == x1 && y0 == y1) break;
                    int e2 = 2 * err;
                    if (e2 >= dy) { err += dy; x0 += sx; }
                    if (e2 <= dx) { err += dx; y0 += sy; }
                }
            }
            Line(20, 1, 12, 9); Line(20, 1, 28, 9);
            Line(12, 9, 15, 9); Line(25, 9, 28, 9);
            Line(15, 9, 9, 16); Line(25, 9, 31, 16);
            Line(9, 16, 31, 16);
            Line(20, 16, 20, 20); Line(19, 16, 19, 20);
            return m;
        }

        // ================= Plate texture =================

        static int R(int c) => (c >> 16) & 255;
        static int G(int c) => (c >> 8) & 255;
        static int B(int c) => c & 255;
        static int A(int c) => (c >> 24) & 255;
        static int Argb(int a, int r, int g, int b) => (a << 24) | (Math.Clamp(r, 0, 255) << 16) | (Math.Clamp(g, 0, 255) << 8) | Math.Clamp(b, 0, 255);

        /// <summary>
        /// Carves the emblem (and the missing-nin slash) into a copy of the blank plate (ARGB pixels, 64 x 32).
        /// Carved pixels are a dark groove; the plate pixel right of or below a groove edge catches light.
        /// </summary>
        public static int[] ComposePlate(int[] plain, int pw, int ph, byte[] mask, bool slashed)
        {
            var outPx = (int[])plain.Clone();
            bool[,] carved = new bool[pw, ph];
            if (mask != null)
            {
                int sx = pw / PlateW, sy = ph / PlateH; // 1 for the shipped 64x32 texture; scales if a pack uses 128x64
                if (sx < 1) sx = 1; if (sy < 1) sy = 1;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                        if (Get(mask, x, y))
                            for (int yy = 0; yy < sy; yy++)
                                for (int xx = 0; xx < sx; xx++)
                                {
                                    int px = (OffX + x) * sx + xx, py = (OffY + y) * sy + yy;
                                    if (px < pw && py < ph) carved[px, py] = true;
                                }
            }
            if (slashed)
            {
                // a rough scratch from lower left to upper right, two pixels thick
                for (int i = 0; i <= 100; i++)
                {
                    double t = i / 100.0;
                    int px = (int)Math.Round((0.08 + 0.84 * t) * (pw - 1));
                    int py = (int)Math.Round((0.85 - 0.70 * t) * (ph - 1) + Math.Sin(t * 19) * 0.6);
                    for (int k = 0; k < 2; k++)
                        if (px >= 0 && px < pw && py + k >= 0 && py + k < ph) carved[px, py + k] = true;
                }
            }
            for (int y = 0; y < ph; y++)
                for (int x = 0; x < pw; x++)
                {
                    int c = plain[y * pw + x];
                    if (A(c) == 0) continue;
                    if (carved[x, y])
                    {
                        outPx[y * pw + x] = Argb(A(c), (int)(R(c) * 0.28), (int)(G(c) * 0.28), (int)(B(c) * 0.31));
                    }
                    else if ((x > 0 && carved[x - 1, y]) || (y > 0 && carved[x, y - 1]))
                    {
                        outPx[y * pw + x] = Argb(A(c), R(c) + 40, G(c) + 40, B(c) + 40);
                    }
                }
            return outPx;
        }

        // ================= PNG encoding (RGBA, no filter) =================

        static uint[] crcTable;

        static uint Crc(byte[] data, int start, int len)
        {
            if (crcTable == null)
            {
                var t = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    t[n] = c;
                }
                crcTable = t;
            }
            uint crc = 0xFFFFFFFFu;
            for (int i = start; i < start + len; i++) crc = crcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        static void Chunk(Stream s, string type, byte[] data)
        {
            byte[] buf = new byte[4 + data.Length];
            buf[0] = (byte)type[0]; buf[1] = (byte)type[1]; buf[2] = (byte)type[2]; buf[3] = (byte)type[3];
            Buffer.BlockCopy(data, 0, buf, 4, data.Length);
            WriteBE(s, (uint)data.Length);
            s.Write(buf, 0, buf.Length);
            WriteBE(s, Crc(buf, 0, buf.Length));
        }

        static void WriteBE(Stream s, uint v)
        {
            s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v);
        }

        /// <summary>Encodes ARGB pixels as a PNG file. Made for speed, not size: the textures drawn with it never leave memory.</summary>
        public static byte[] EncodePng(int[] argb, int w, int h)
        {
            using var ms = new MemoryStream();
            ms.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
            using (var hdr = new MemoryStream())
            {
                WriteBE(hdr, (uint)w); WriteBE(hdr, (uint)h);
                hdr.WriteByte(8); hdr.WriteByte(6); hdr.WriteByte(0); hdr.WriteByte(0); hdr.WriteByte(0);
                Chunk(ms, "IHDR", hdr.ToArray());
            }
            byte[] raw = new byte[h * (w * 4 + 1)];
            int p = 0;
            for (int y = 0; y < h; y++)
            {
                raw[p++] = 0;
                for (int x = 0; x < w; x++)
                {
                    int c = argb[y * w + x];
                    raw[p++] = (byte)R(c); raw[p++] = (byte)G(c); raw[p++] = (byte)B(c); raw[p++] = (byte)A(c);
                }
            }
            using (var z = new MemoryStream())
            {
                using (var zs = new ZLibStream(z, CompressionLevel.Fastest, leaveOpen: true)) zs.Write(raw, 0, raw.Length);
                Chunk(ms, "IDAT", z.ToArray());
            }
            Chunk(ms, "IEND", Array.Empty<byte>());
            return ms.ToArray();
        }
    }

    // ================= Network packets =================

    [ProtoContract]
    public class EmblemEntry
    {
        [ProtoMember(1)] public int VillageId;
        [ProtoMember(2)] public int Rev;
        [ProtoMember(3)] public byte[] Mask;
        [ProtoMember(4)] public string VillageName;
        [ProtoMember(5)] public bool Current;
    }

    [ProtoContract]
    public class EmblemSyncPacket
    {
        [ProtoMember(1)] public List<EmblemEntry> Entries = new();
        [ProtoMember(2)] public float StrikeSeconds = 1.5f;
    }

    /// <summary>What a Kage, Advisor or Issuer may see about their own village's headbands and dies.</summary>
    [ProtoContract]
    public class IssuerViewPacket
    {
        [ProtoMember(1)] public int VillageId;           // 0 = not an Issuer anywhere
        [ProtoMember(2)] public List<string> Serials = new();
        [ProtoMember(3)] public List<string> SerialInfo = new(); // parallel to Serials: "stamper|die|utcTicks"
        [ProtoMember(4)] public List<string> Revoked = new();
        [ProtoMember(5)] public List<int> Dies = new();
        [ProtoMember(6)] public List<int> RevokedDies = new();
        [ProtoMember(7)] public bool CanRecarve;
    }

    [ProtoContract]
    public class OpenCarvePacket
    {
        [ProtoMember(1)] public int X;
        [ProtoMember(2)] public int Y;
        [ProtoMember(3)] public int Z;
        [ProtoMember(4)] public int VillageId;
        [ProtoMember(5)] public string VillageName;
        [ProtoMember(6)] public byte[] StartMask;
        [ProtoMember(7)] public bool Recarve;
        [ProtoMember(8)] public int MinVoxels;
        [ProtoMember(9)] public float MinDifference;
        [ProtoMember(10)] public bool SharingAllowed;
    }

    [ProtoContract]
    public class CarveSubmitPacket
    {
        [ProtoMember(1)] public int X;
        [ProtoMember(2)] public int Y;
        [ProtoMember(3)] public int Z;
        [ProtoMember(4)] public byte[] Mask;
    }

    // ================= Save data (server) =================

    public class EmblemRecord
    {
        public int VillageId;
        public int Rev;
        public string Mask; // base64
        public string CarvedBy;
        public long Utc;
    }

    public class DieRecord
    {
        public int No;
        public int Rev;
        public string BoundBy;
        public long Utc;
        public bool Revoked;
    }

    public class HeadbandRecord
    {
        public string Stamper;
        public int Die;
        public int Rev;
        public long Utc;
        public bool Revoked;
        public string RevokedBy;
    }

    public class VillageHeadbands
    {
        public int CurrentRev;
        public int NextRev = 1;
        public int NextDie = 1;
        public int Version;
        public Dictionary<string, string> Issuers = new();          // uid -> name
        public Dictionary<int, DieRecord> Dies = new();
        public Dictionary<string, HeadbandRecord> Headbands = new(); // serial -> record
    }

    public class HeadbandSaveData
    {
        public Dictionary<string, EmblemRecord> Emblems = new();   // "villageId:rev"
        public Dictionary<int, VillageHeadbands> Villages = new();
    }
}
