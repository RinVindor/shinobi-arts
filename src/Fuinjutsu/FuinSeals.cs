using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace ShinobiArts
{
    /// <summary>One Fūinjutsu of the starter set .</summary>
    public class FuinDef
    {
        public string Code, English, Romaji, Rank, Source;
        public int UnlockLevel;
        /// <summary>Uses up one painted seal (ND20 Scribe line or Advanced Seal).</summary>
        public bool Painted = true;
        /// <summary>Built and castable in this version (seals not yet built already have glyphs).</summary>
        public bool Ready;
        public string Improves;
    }

    /// <summary>
    /// Painted seals. Every Fūinjutsu that needs a painted seal has one 32×32 glyph, generated from the
    /// world seed (same for every player on a server, different on another). Seals are painted ahead of time with the
    /// fude brush and black pigment on a vanilla parchment (2 pages) or book (90 pages). The painting is stored on the
    /// item in the attribute tree <see cref="AttrTree"/> as plain pixels; which jutsu it is (if any) is worked out
    /// only on the server when a jutsu looks for a seal to use, so the item itself never says what it is.
    /// </summary>
    public static class FuinSeals
    {
        public const int Size = 32;
        public const int Bytes = Size * Size / 8;
        public const string AttrTree = "saSeals";

        // Codes (stable: saved in proficiency and hotbars)
        public const string LockSeal = "jounoin";
        public const string LockRelease = "jounoinkai";
        public const string ElementalSeal = "yousofuuin";
        public const string FlowingWater = "suihadou";
        public const string EnergyAnchor = "teiryoku";
        public const string StorageSeal = "gesouin";
        public const string Strengthening = "tsuyome";
        public const string MessageCarrier = "misshi";
        public const string Cancellation = "kaikken";

        public static readonly FuinDef[] All =
        {
            // Source: ND20 Redux v1.30 p.124 (Scribe line). Components H, E.
            new FuinDef { Code = LockSeal, English = "Locking Seal", Romaji = "Jō no In", Rank = "C", UnlockLevel = 12, Ready = true, Source = "ND20 Redux v1.30 p.124",
                Improves = "lasts longer (1 to 7 days); double doors and chest pairs from Adept; one named player may pass at Master; cheaper" },
            // Source: ND20 Redux v1.30 p.124. Components C (no hand seals, no painted seal).
            new FuinDef { Code = LockRelease, English = "Locking Seal Release", Romaji = "Jō no In Kai", Rank = "D", UnlockLevel = 0, Painted = false, Ready = true, Source = "ND20 Redux v1.30 p.124",
                Improves = "breaks seals faster; cheaper" },
            // Source: ND20 Redux v1.30 p.127. Components C, F, H.
            new FuinDef { Code = ElementalSeal, English = "Elemental Seal Technique", Romaji = "Yōso Fūin no Jutsu", Rank = "C", UnlockLevel = 0, Ready = true, Source = "ND20 Redux v1.30 p.127",
                Improves = "reaches further back (2 to 12 in-game hours) and further out (6 to 15 blocks); studying the page is faster (x1 to x2); from Expert the page keeps the caster's signature colour; cheaper" },
            // Source: ND20 Redux v1.30 p.126 (Scribe line). Components C, H.
            new FuinDef { Code = FlowingWater, English = "Way of Flowing Water", Romaji = "Suihadō", Rank = "C", UnlockLevel = 16, Ready = true, Source = "ND20 Redux v1.30 p.126",
                Improves = "higher intensities (up to tier + 1); seal a willing friend from Adept; cheaper" },
            // Source: ND20 Redux v1.30 p.126 (Scribe line). Components C, F, H.
            new FuinDef { Code = EnergyAnchor, English = "Energy Anchor Seal", Romaji = "Teiryoku no In", Rank = "D", UnlockLevel = 8, Ready = true, Source = "ND20 Redux v1.30 p.126",
                Improves = "holds more chakra (6 to 18); cheaper" },
            // Source: ND20 Redux v1.30 p.123. Components C, H.
            new FuinDef { Code = StorageSeal, English = "Minor Storage Seal", Romaji = "Gesōin", Rank = "C", UnlockLevel = 20, Ready = true, Source = "ND20 Redux v1.30 p.123",
                Improves = "more stacks per page (2 to 7) and more sealed pages (5 to 10); take out one stack from Adept; cheaper" },
            // Source: ND20 Redux v1.30 p.127 (Advanced Seal). Components F, H.
            new FuinDef { Code = Strengthening, English = "Strengthening Seal", Romaji = "Tsuyome no In", Rank = "C", UnlockLevel = 20, Ready = true, Source = "ND20 Redux v1.30 p.127",
                Improves = "bigger patch (3×3 to 13×13), lasts longer (1 to 6 days), blocks much harder to break; two on one spot from Expert; cheaper" },
            // Source: ND20 Redux v1.30 p.125 (Advanced Seal).
            new FuinDef { Code = MessageCarrier, English = "Message Carrier", Romaji = "Misshi", Rank = "C", UnlockLevel = 16, Ready = true, Source = "ND20 Redux v1.30 p.125",
                Improves = "longer messages (20 to 60 words) that wait longer (1 to 7 days); cheaper" },
            // Source: ND20 Redux v1.30 p.124. Components C, F, H.
            new FuinDef { Code = Cancellation, English = "Cancellation Seal", Romaji = "Kaikken no In", Rank = "C", UnlockLevel = 16, Ready = true, Source = "ND20 Redux v1.30 p.124",
                Improves = "wider area (6 to 12 blocks) and reaches further back (2 to 12 in-game hours); cheaper" },
        };

        /// <summary>Hand seals: ND20 lists H for all of them except Jō no In Kai (C only).</summary>
        public static bool NeedsHandSeals(string code) => code != LockRelease && code != MessageCarrier;   // Misshi: C, M, S (p.125)

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            foreach (var d in All.Where(x => x.Ready))
                yield return new JutsuInfo { Code = d.Code, English = d.English, Romaji = d.Romaji, Rank = d.Rank, Skill = SkillSystem.Fuinjutsu, NeedsSeals = NeedsHandSeals(d.Code) };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            foreach (var d in All.Where(x => x.Ready))
                yield return new NinjaAbility { Code = d.Code, Name = d.Romaji, Skill = SkillSystem.Fuinjutsu, UnlockLevel = d.UnlockLevel, Kind = AbilityKind.Temporary, DefaultSlot = 0 };
        }

        static readonly Dictionary<string, FuinDef> byCode = All.ToDictionary(d => d.Code);
        public static FuinDef Get(string code) => code != null && byCode.TryGetValue(code, out var d) ? d : null;
        public static bool Is(string code) => Get(code)?.Ready == true;
        public static IEnumerable<FuinDef> Paintable => All.Where(d => d.Painted);

        // ---------------- glyphs ----------------

        static readonly Dictionary<(long, string), bool[]> cache = new();

        static ulong Fnv(string s)
        {
            ulong h = 14695981039346656037UL;
            foreach (char c in s) { h ^= c; h *= 1099511628211UL; }
            return h;
        }

        /// <summary>The 32×32 glyph of a jutsu for a world seed. Row-major, true = ink.</summary>
        public static bool[] Glyph(long seed, string code)
        {
            lock (cache)
            {
                if (cache.TryGetValue((seed, code), out var g)) return g;
                g = MakeGlyph(new Random((int)((ulong)seed * 2654435761UL ^ Fnv("shinobiarts-seal:" + code)) & 0x7fffffff));
                cache[(seed, code)] = g;
                return g;
            }
        }

        static bool[] MakeGlyph(Random r)
        {
            var px = new bool[Size * Size];
            var strokes = new List<(double, double, double, double, double)>(); // x1,y1,x2,y2,width
            // Frame: circle, square or none.
            int frame = r.Next(3);
            if (frame == 0) Ring(px, 15.5, 15.5, 14.2, 1.1);
            else if (frame == 1) { strokes.Add((2, 2, 29, 2, 1.0)); strokes.Add((29, 2, 29, 29, 1.0)); strokes.Add((29, 29, 2, 29, 1.0)); strokes.Add((2, 29, 2, 2, 1.0)); }
            bool mirror = r.Next(2) == 0;
            // Strokes between points of a 5×5 lattice inside the frame (6..26).
            int n = 4 + r.Next(3);
            int lastX = r.Next(5), lastY = r.Next(5);
            for (int i = 0; i < n; i++)
            {
                int x2, y2;
                do
                {
                    x2 = Math.Clamp(lastX + r.Next(-2, 3), 0, 4);
                    y2 = Math.Clamp(lastY + r.Next(-2, 3), 0, 4);
                } while (x2 == lastX && y2 == lastY);
                strokes.Add((6 + lastX * 5, 6 + lastY * 5, 6 + x2 * 5, 6 + y2 * 5, 1.2));
                if (r.Next(3) == 0) { lastX = r.Next(5); lastY = r.Next(5); } else { lastX = x2; lastY = y2; }
            }
            // A dot or a small ring for character.
            if (r.Next(2) == 0) Ring(px, 6 + r.Next(5) * 5 + 0.5, 6 + r.Next(5) * 5 + 0.5, 2.2, 0.9);
            foreach (var (x1, y1, x2, y2, w) in strokes)
            {
                Line(px, x1, y1, x2, y2, w);
                if (mirror) Line(px, 31 - x1, y1, 31 - x2, y2, w);
            }
            return px;
        }

        static void Line(bool[] px, double x1, double y1, double x2, double y2, double w)
        {
            double dx = x2 - x1, dy = y2 - y1, len2 = dx * dx + dy * dy;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    double t = len2 < 1e-6 ? 0 : Math.Clamp(((x - x1) * dx + (y - y1) * dy) / len2, 0, 1);
                    double ex = x1 + t * dx - x, ey = y1 + t * dy - y;
                    if (ex * ex + ey * ey <= w * w * 0.62) px[y * Size + x] = true;
                }
        }

        static void Ring(bool[] px, double cx, double cy, double rad, double w)
        {
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (Math.Abs(d - rad) <= w * 0.75) px[y * Size + x] = true;
                }
        }

        // ---------------- matching ----------------

        static bool[] Dilate(bool[] p)
        {
            var o = new bool[p.Length];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (!p[y * Size + x]) continue;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx >= 0 && ny >= 0 && nx < Size && ny < Size) o[ny * Size + nx] = true;
                        }
                }
            return o;
        }

        /// <summary>
        /// Does a painting count as this glyph? Every glyph pixel must be inked within 1 pixel (recall) and
        /// the ink must lie within 1 pixel of the glyph (precision). A seal painted very wrong is just ink.
        /// </summary>
        public static bool Matches(bool[] painted, bool[] glyph, float recallMin, float precisionMin)
        {
            int gN = 0, gHit = 0, pN = 0, pHit = 0;
            var p1 = Dilate(painted);
            var g1 = Dilate(glyph);
            for (int i = 0; i < painted.Length; i++)
            {
                if (glyph[i]) { gN++; if (p1[i]) gHit++; }
                if (painted[i]) { pN++; if (g1[i]) pHit++; }
            }
            if (gN == 0 || pN == 0) return false;
            return gHit / (float)gN >= recallMin && pHit / (float)pN >= precisionMin;
        }

        // ---------------- pixels <-> bytes ----------------

        public static byte[] Pack(bool[] px)
        {
            var b = new byte[Bytes];
            for (int i = 0; i < px.Length && i < Size * Size; i++) if (px[i]) b[i >> 3] |= (byte)(1 << (i & 7));
            return b;
        }

        public static bool[] Unpack(byte[] b)
        {
            var px = new bool[Size * Size];
            if (b == null) return px;
            for (int i = 0; i < px.Length && (i >> 3) < b.Length; i++) px[i] = (b[i >> 3] & (1 << (i & 7))) != 0;
            return px;
        }

        // ---------------- seals on items ----------------

        /// <summary>Vanilla parchment and books (class ItemBook, or anything with maxPageCount) can carry seals.</summary>
        public static bool CanHoldSeals(ItemStack s)
        {
            if (s?.Collectible == null) return false;
            for (Type t = s.Collectible.GetType(); t != null; t = t.BaseType) if (t.Name == "ItemBook") return true;
            return s.Collectible.Attributes?["maxPageCount"].Exists == true;
        }

        public static int PageCount(ItemStack s) => Math.Clamp(s?.Collectible?.Attributes?["maxPageCount"].AsInt(90) ?? 90, 1, 90);

        public static ITreeAttribute Tree(ItemStack s, bool create)
        {
            if (s == null) return null;
            var t = s.Attributes.GetTreeAttribute(AttrTree);
            if (t == null && create) { t = new TreeAttribute(); s.Attributes[AttrTree] = t; }
            return t;
        }

        public static byte[] PageBytes(ItemStack s, int page) => Tree(s, false)?.GetBytes("p" + page);
        public static bool HasPage(ItemStack s, int page) => PageBytes(s, page) != null;
        public static IEnumerable<int> Pages(ItemStack s)
        {
            var t = Tree(s, false);
            if (t == null) yield break;
            int n = PageCount(s);
            for (int i = 0; i < n; i++) if (t.HasAttribute("p" + i)) yield return i;
        }

        public static string PainterOf(ItemStack s, int page) => Tree(s, false)?.GetString("by" + page);
        public static int PainterLevel(ItemStack s, int page)
        {
            var t = Tree(s, false);
            if (t == null) return 0;
            int lv = t.GetInt("lv" + page);
            // 0.83.0: seals painted before the 0-50 skill scale stored a level on the old curve (12 x L^2);
            // the same XP on the new curve (50 x L^2) is about 0.49 x that level.
            return t.HasAttribute("v83_" + page) ? lv : (int)Math.Floor(lv * Math.Sqrt(12.0 / 50.0));
        }

        public static void SetPage(ItemStack s, int page, byte[] bytes, string painterUid, int painterLevel)
        {
            var t = Tree(s, true);
            if (bytes == null || bytes.All(b => b == 0))
            {
                ClearPage(s, page);
                return;
            }
            t.SetBytes("p" + page, bytes);
            t.SetString("by" + page, painterUid ?? "");
            t.SetInt("lv" + page, painterLevel);
            t.SetBool("v83_" + page, true);
        }

        public static void ClearPage(ItemStack s, int page)
        {
            var t = Tree(s, false);
            if (t == null) return;
            foreach (var k in new[] { "p", "by", "lv", "use", "data", "storeby", "info", "rec" }) t.RemoveAttribute(k + page);
            if (!Pages(s).Any() && !t.Values.Any()) s.Attributes.RemoveAttribute(AttrTree);
        }

        /// <summary>Which painted-seal jutsu this page is, or null. Server only (needs the real seed).</summary>
        public static string Identify(long seed, ItemStack s, int page, ShinobiConfig cfg)
        {
            var b = PageBytes(s, page);
            if (b == null) return null;
            var px = Unpack(b);
            foreach (var d in Paintable)
                if (Matches(px, Glyph(seed, d.Code), cfg.FuinSealRecall, cfg.FuinSealPrecision)) return d.Code;
            return null;
        }

        /// <summary>Server: every inventory slot (hotbar, backpack, offhand) of a player.</summary>
        public static IEnumerable<ItemSlot> PlayerSlots(IPlayer player)
        {
            var mgr = player?.InventoryManager;
            if (mgr == null) yield break;
            var off = mgr.OffhandHotbarSlot;
            if (off?.Itemstack != null) yield return off;
            foreach (var key in new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName })
            {
                var inv = mgr.GetOwnInventory(key);
                if (inv == null) continue;
                for (int i = 0; i < inv.Count; i++)
                    if (inv[i]?.Itemstack != null) yield return inv[i];
            }
        }

        /// <summary>
        /// Server: finds an unused painted seal of <paramref name="code"/> the player carries (offhand first).
        /// Only pages that hold nothing else (no stored items, no message) count.
        /// </summary>
        public static bool FindSeal(IPlayer player, long seed, string code, ShinobiConfig cfg, out ItemSlot slot, out int page)
        {
            foreach (var s in PlayerSlots(player))
            {
                if (!CanHoldSeals(s.Itemstack)) continue;
                var t = Tree(s.Itemstack, false);
                foreach (int p in Pages(s.Itemstack))
                {
                    if (t.HasAttribute("use" + p)) continue;
                    if (Identify(seed, s.Itemstack, p, cfg) == code) { slot = s; page = p; return true; }
                }
            }
            slot = null; page = -1;
            return false;
        }

        /// <summary>Uses up a painted seal: the ink is spent, the page is blank again.</summary>
        public static void Consume(ItemSlot slot, int page)
        {
            ClearPage(slot.Itemstack, page);
            slot.MarkDirty();
        }

        /// <summary>Marks a page as an active seal of some kind (storage, message): it stays painted but can't be used again.</summary>
        public static void MarkUsed(ItemSlot slot, int page, string use)
        {
            Tree(slot.Itemstack, true).SetString("use" + page, use);
            slot.MarkDirty();
        }

        /// <summary>Can this player read (and use) what a sealed page holds: knows the jutsu and has the creator's Fūinjutsu level.</summary>
        public static bool CanRead(Entity e, ItemStack s, int page, string code)
        {
            if (TestMode.On(e)) return true;
            return JutsuLearning.Knows(e, code) && SkillSystem.GetLevel(e, SkillSystem.Fuinjutsu) >= PainterLevel(s, page);
        }
    }
}
