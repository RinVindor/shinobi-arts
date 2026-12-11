using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// Paint window geometry: the garment's 3D shape put on the seraph body (rest pose, as the game
    /// step-parents worn gear) and drawn flat from the front, back and both sides. Every grid cell remembers which
    /// pixel of which stock texture it shows, so painting a cell paints that pixel of the item's own texture, the same
    /// pixel the game draws on the worn model. One cell = one texture pixel for the densest texture (most vanilla
    /// clothes: 2 pixels per shape unit, Shinobi Arts clothing: 4).
    ///
    /// Element transforms follow ShapeElement.GetLocalTransformMatrix (rotate X, Y, Z about rotationOrigin, children
    /// relative to the parent's From); face corners and UV orientation follow CubeMeshUtil (TL, TR, BR, BL seen from
    /// outside). Built once when the window opens, on the main thread.
    /// </summary>
    public class GearProjection
    {
        public class Tex
        {
            public string Key;
            public AssetLocation Loc;
            public int W, H;
            public int[] Stock;
            public double Mean;
            public byte[] Px, Orig;
        }

        public class View
        {
            public string Name;
            public int GW, GH;
            /// <summary>Per cell: texture index, -1 empty, -2 body.</summary>
            public short[] T;
            public ushort[] X, Y;
            /// <summary>Grid column of the wearer's middle (for Mirror); NaN on the side views.</summary>
            public double MirrorCol = double.NaN;
            public int FitX, FitY, FitW, FitH;
        }

        public readonly List<Tex> Textures = new();
        public readonly View[] Views = new View[4];
        public int Dye;

        // ---------- small 3D math (shape units) ----------

        struct Frame { public double[] M; public double[] T; }   // world = M * p + T (M row-major 3x3)

        static double[] Mul(double[] a, double[] b)
        {
            var r = new double[9];
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) r[i * 3 + j] = a[i * 3] * b[j] + a[i * 3 + 1] * b[3 + j] + a[i * 3 + 2] * b[6 + j];
            return r;
        }
        static double[] Apply(double[] m, double[] v) => new[] { m[0] * v[0] + m[1] * v[1] + m[2] * v[2], m[3] * v[0] + m[4] * v[1] + m[5] * v[2], m[6] * v[0] + m[7] * v[1] + m[8] * v[2] };
        static double[] Add(double[] a, double[] b) => new[] { a[0] + b[0], a[1] + b[1], a[2] + b[2] };
        static double[] Sub(double[] a, double[] b) => new[] { a[0] - b[0], a[1] - b[1], a[2] - b[2] };

        static double[] Rot(double rx, double ry, double rz)
        {
            double cx = Math.Cos(rx * Math.PI / 180), sx = Math.Sin(rx * Math.PI / 180);
            double cy = Math.Cos(ry * Math.PI / 180), sy = Math.Sin(ry * Math.PI / 180);
            double cz = Math.Cos(rz * Math.PI / 180), sz = Math.Sin(rz * Math.PI / 180);
            var X = new double[] { 1, 0, 0, 0, cx, -sx, 0, sx, cx };
            var Y = new double[] { cy, 0, sy, 0, 1, 0, -sy, 0, cy };
            var Z = new double[] { cz, -sz, 0, sz, cz, 0, 0, 0, 1 };
            return Mul(Mul(X, Y), Z);
        }

        /// <summary>Frame of an element in its parent's frame (pm, pt): returns the frame its own corners use, and the origin frame its children use.</summary>
        static void ElemFrame(ShapeElement e, double[] pm, double[] pt, out Frame own, out Frame child)
        {
            var R = Rot(e.RotationX, e.RotationY, e.RotationZ);
            var o = e.RotationOrigin ?? new double[3];
            var M = Mul(pm, R);
            var T = Add(Apply(pm, Sub(o, Apply(R, o))), pt);
            own = new Frame { M = M, T = T };
            var from = e.From ?? new double[3];
            child = new Frame { M = M, T = Add(Apply(M, from), T) };
        }

        struct Face
        {
            public double[][] C;   // TL, TR, BR, BL world
            public float[] Uv;
            public int Rot;
            public int Tex;        // -2 = body
            public double SU, SV;  // texture pixels per uv unit
        }

        // corners per face index (BlockFacing: N, E, S, W, U, D), TL TR BR BL seen from outside (CubeMeshUtil)
        static double[][] Corners(int face, double[] f, double[] t)
        {
            double x0 = f[0], y0 = f[1], z0 = f[2], x1 = t[0], y1 = t[1], z1 = t[2];
            return face switch
            {
                0 => new[] { new[] { x1, y1, z0 }, new[] { x0, y1, z0 }, new[] { x0, y0, z0 }, new[] { x1, y0, z0 } },
                1 => new[] { new[] { x1, y1, z1 }, new[] { x1, y1, z0 }, new[] { x1, y0, z0 }, new[] { x1, y0, z1 } },
                2 => new[] { new[] { x0, y1, z1 }, new[] { x1, y1, z1 }, new[] { x1, y0, z1 }, new[] { x0, y0, z1 } },
                3 => new[] { new[] { x0, y1, z0 }, new[] { x0, y1, z1 }, new[] { x0, y0, z1 }, new[] { x0, y0, z0 } },
                4 => new[] { new[] { x0, y1, z0 }, new[] { x1, y1, z0 }, new[] { x1, y1, z1 }, new[] { x0, y1, z1 } },
                _ => new[] { new[] { x1, y0, z0 }, new[] { x0, y0, z0 }, new[] { x0, y0, z1 }, new[] { x1, y0, z1 } },
            };
        }

        static void AddFaces(ShapeElement e, Frame own, System.Func<string, (int tex, double su, double sv)?> texOf, List<Face> into)
        {
            if (e.From == null || e.To == null || e.FacesResolved == null) return;
            for (int fi = 0; fi < 6 && fi < e.FacesResolved.Length; fi++)
            {
                var face = e.FacesResolved[fi];
                if (face == null || !face.Enabled || face.Uv == null || face.Uv.Length < 4) continue;
                var t = texOf(face.Texture);
                if (t == null) continue;
                var cs = Corners(fi, e.From, e.To).Select(c => Add(Apply(own.M, c), own.T)).ToArray();
                into.Add(new Face { C = cs, Uv = face.Uv, Rot = ((int)Math.Round(face.Rotation / 90.0) % 4 + 4) % 4, Tex = t.Value.tex, SU = t.Value.su, SV = t.Value.sv });
            }
        }

        // ---------- build ----------

        public static GearProjection Build(ICoreClientAPI capi, GearPaintSystem sys, ItemStack stack, out string error)
        {
            error = null;
            var proj = new GearProjection { Dye = GearPaintSystem.DyeOf(stack) };
            var coll = stack?.Collectible;
            if (coll == null) { error = "No item."; return null; }
            var attrs = coll.Attributes;
            var props = capi.World.GetEntityType(new AssetLocation(attrs?["wearerEntityCode"].AsString() ?? "player"));
            var body = props?.Client?.LoadedShape;
            if (body?.Elements == null) { error = "The player model is not loaded."; return null; }

            // body frames by element name (gear is step-parented to these)
            var frames = new Dictionary<string, Frame>();
            var faces = new List<Face>();
            void WalkBody(ShapeElement[] els, double[] pm, double[] pt)
            {
                if (els == null) return;
                foreach (var e in els)
                {
                    ElemFrame(e, pm, pt, out var own, out var child);
                    if (e.Name != null) frames[e.Name] = child;
                    AddFaces(e, own, code => code == "seraph" || code == null ? (-2, 1, 1) : ((int, double, double)?)null, faces);
                    WalkBody(e.Children, child.M, child.T);
                }
            }
            var I = new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
            WalkBody(body.Elements, I, new double[3]);

            // the garment's shape (+ overlays), as genFullBodyMesh / the worn model use it
            CompositeShape comp = attrs?["attachShape"].Exists == true ? attrs["attachShape"].AsObject<CompositeShape>(null, coll.Code.Domain) : (stack.Class == EnumItemClass.Item ? stack.Item.Shape : stack.Block.Shape);
            if (comp?.Base == null) { error = "This item has no worn shape."; return null; }
            var shapes = new List<Shape>();
            var main = Shape.TryGet(capi, comp.Base.Clone().WithPathPrefixOnce("shapes/").WithPathAppendixOnce(".json"));
            if (main == null) { error = "Could not load the item's shape."; return null; }
            shapes.Add(main);
            if (comp.Overlays != null)
                foreach (var ov in comp.Overlays)
                {
                    var os = ov?.Base == null ? null : Shape.TryGet(capi, ov.Base.Clone().WithPathPrefixOnce("shapes/").WithPathAppendixOnce(".json"));
                    if (os != null) shapes.Add(os);
                }

            var texIndex = new Dictionary<string, int>();
            var itemTex = stack.Item?.Textures;
            foreach (var shape in shapes)
            {
                (int, double, double)? TexOf(string code)
                {
                    if (code == null) return null;
                    AssetLocation loc = itemTex != null && itemTex.TryGetValue(code, out var ct) && ct?.Base != null ? ct.Base : null;
                    if (loc == null && shape.Textures != null) shape.Textures.TryGetValue(code, out loc);
                    if (loc == null) return null;
                    string p = loc.Path ?? "";
                    if (p.Contains("transparent") || p.Contains("++") || p.Contains('@')) return null;
                    string key = GearPaintSystem.TexKey(loc);
                    if (!texIndex.TryGetValue(key, out int idx))
                    {
                        var px = sys.LoadStock(loc, out int w, out int h);
                        double mean = px == null ? -1 : GearPaintSystem.MeanLum(px);
                        if (px == null || mean < 0 || w > GearPaintSystem.MaxLayerSide || h > GearPaintSystem.MaxLayerSide) { texIndex[key] = -1; return null; }
                        idx = proj.Textures.Count;
                        proj.Textures.Add(new Tex { Key = key, Loc = loc, W = w, H = h, Stock = px, Mean = mean });
                        texIndex[key] = idx;
                    }
                    if (idx < 0) return null;
                    int tw = shape.TextureWidth, th = shape.TextureHeight;
                    if (shape.TextureSizes != null && shape.TextureSizes.TryGetValue(code, out var sz) && sz != null && sz.Length >= 2) { tw = sz[0]; th = sz[1]; }
                    var tx = proj.Textures[idx];
                    return (idx, tx.W / (double)Math.Max(1, tw), tx.H / (double)Math.Max(1, th));
                }
                void WalkGear(ShapeElement[] els, double[] pm, double[] pt, bool top)
                {
                    if (els == null) return;
                    foreach (var e in els)
                    {
                        double[] m = pm, t = pt;
                        if (top && e.StepParentName != null && frames.TryGetValue(e.StepParentName, out var pf)) { m = pf.M; t = pf.T; }
                        ElemFrame(e, m, t, out var own, out var child);
                        AddFaces(e, own, TexOf, faces);
                        WalkGear(e.Children, child.M, child.T, false);
                    }
                }
                WalkGear(shape.Elements, I, new double[3], true);
            }
            if (proj.Textures.Count == 0 || !faces.Any(f => f.Tex >= 0)) { error = "This item has no paintable texture."; return null; }

            // paint already on the item
            var stored = GearPaintSystem.StoredLayers(stack);
            foreach (var tx in proj.Textures)
            {
                var lay = stored.TryGetValue(tx.Key, out var b) ? GearPaintSystem.Unpack(b) : null;
                tx.Px = lay != null && lay.W == tx.W && lay.H == tx.H ? lay.Px : new byte[tx.W * tx.H];
                tx.Orig = (byte[])tx.Px.Clone();
            }

            // cells per shape unit: the densest texture, 1..4
            double scale = 1;
            foreach (var f in faces) if (f.Tex >= 0) scale = Math.Max(scale, Math.Max(Math.Abs(f.SU), Math.Abs(f.SV)));
            scale = Math.Clamp(Math.Round(scale), 1, 4);

            // seraph front = -X (west). Forward F = where the camera looks, R = screen right.
            var defs = new (string name, double[] F, double[] R)[]
            {
                ("front", new double[] { 1, 0, 0 }, new double[] { 0, 0, 1 }),
                ("back", new double[] { -1, 0, 0 }, new double[] { 0, 0, -1 }),
                ("left", new double[] { 0, 0, -1 }, new double[] { 1, 0, 0 }),
                ("right", new double[] { 0, 0, 1 }, new double[] { -1, 0, 0 }),
            };
            for (int v = 0; v < 4; v++) proj.Views[v] = Raster(proj, faces, defs[v].name, defs[v].F, defs[v].R, scale);
            return proj;
        }

        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

        static View Raster(GearProjection proj, List<Face> faces, string name, double[] F, double[] R, double scale)
        {
            // bounds of the garment on screen (shape units)
            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
            foreach (var f in faces)
            {
                if (f.Tex < 0) continue;
                foreach (var c in f.C)
                {
                    double sx = Dot(c, R), sy = -c[1];
                    minX = Math.Min(minX, sx); maxX = Math.Max(maxX, sx); minY = Math.Min(minY, sy); maxY = Math.Max(maxY, sy);
                }
            }
            const int Margin = 2;
            int gw = Math.Clamp((int)Math.Ceiling((maxX - minX) * scale) + 2 * Margin, 4, 200);
            int gh = Math.Clamp((int)Math.Ceiling((maxY - minY) * scale) + 2 * Margin, 4, 200);
            double ox = minX - Margin / scale, oy = minY - Margin / scale;
            var view = new View { Name = name, GW = gw, GH = gh, T = new short[gw * gh], X = new ushort[gw * gh], Y = new ushort[gw * gh] };
            Array.Fill(view.T, (short)-1);
            var depth = new double[gw * gh];
            Array.Fill(depth, double.MaxValue);

            foreach (var f in faces)
            {
                var P = f.C.Select(c => new[] { (Dot(c, R) - ox) * scale, (-c[1] - oy) * scale, Dot(c, F) }).ToArray();
                double e1x = P[1][0] - P[0][0], e1y = P[1][1] - P[0][1], e1z = P[1][2] - P[0][2];
                double e2x = P[3][0] - P[0][0], e2y = P[3][1] - P[0][1], e2z = P[3][2] - P[0][2];
                double det = e1x * e2y - e1y * e2x;
                if (det <= 1e-9) continue;   // facing away or edge-on
                int xa = Math.Max(0, (int)Math.Floor(P.Min(p => p[0]))), xb = Math.Min(gw - 1, (int)Math.Ceiling(P.Max(p => p[0])));
                int ya = Math.Max(0, (int)Math.Floor(P.Min(p => p[1]))), yb = Math.Min(gh - 1, (int)Math.Ceiling(P.Max(p => p[1])));
                Tex tex = f.Tex >= 0 ? proj.Textures[f.Tex] : null;
                for (int gy = ya; gy <= yb; gy++)
                    for (int gx = xa; gx <= xb; gx++)
                    {
                        double dx = gx + 0.5 - P[0][0], dy = gy + 0.5 - P[0][1];
                        double s = (dx * e2y - dy * e2x) / det, t = (e1x * dy - e1y * dx) / det;
                        if (s < 0 || s > 1 || t < 0 || t > 1) continue;
                        double d = P[0][2] + s * e1z + t * e2z;
                        int i = gy * gw + gx;
                        // worn gear sits a hair over the body; let it win against the body, not against itself
                        bool wins = f.Tex >= 0 && view.T[i] == -2 ? d < depth[i] + 0.35 : d < depth[i];
                        if (!wins) continue;
                        if (tex != null)
                        {
                            double ss = s, tt = t;
                            for (int r = 0; r < f.Rot; r++) { double k = ss; ss = tt; tt = 1 - k; }
                            double u = f.Uv[0] + (f.Uv[2] - f.Uv[0]) * ss, v = f.Uv[1] + (f.Uv[3] - f.Uv[1]) * tt;
                            int px = Math.Clamp((int)Math.Floor(u * f.SU), 0, tex.W - 1), py = Math.Clamp((int)Math.Floor(v * f.SV), 0, tex.H - 1);
                            if (((tex.Stock[py * tex.W + px] >> 24) & 255) < 60) continue;   // see-through part of the texture
                            view.T[i] = (short)f.Tex; view.X[i] = (ushort)px; view.Y[i] = (ushort)py;
                        }
                        else view.T[i] = -2;
                        depth[i] = d;
                    }
            }
            // the wearer's middle (x = z = 8 on the seraph) for Mirror, front and back only
            if (name == "front" || name == "back") view.MirrorCol = (Dot(new double[] { 8, 0, 8 }, R) - ox) * scale;
            // fit area for the trace image: the garment's cells
            int x0 = gw, y0 = gh, x1 = -1, y1 = -1;
            for (int y = 0; y < gh; y++) for (int x = 0; x < gw; x++) if (view.T[y * gw + x] >= 0) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
            if (x1 >= 0) { view.FitX = x0; view.FitY = y0; view.FitW = x1 - x0 + 1; view.FitH = y1 - y0 + 1; }
            else { view.FitW = gw; view.FitH = gh; }
            return view;
        }

        /// <summary>The colour a cell shows now (ARGB), or 0 for an empty / body cell.</summary>
        public int CellColor(View v, int i)
        {
            int t = v.T[i];
            if (t < 0) return 0;
            var tx = Textures[t];
            int p = v.Y[i] * tx.W + v.X[i];
            return GearPaintSystem.ShowPixel(tx.Stock[p], tx.Mean, Dye, tx.Px[p]);
        }

        /// <summary>The colour a cell would show with pigment <paramref name="pig"/> (0 = unpainted).</summary>
        public int CellColorWith(View v, int i, int pig)
        {
            int t = v.T[i];
            if (t < 0) return 0;
            var tx = Textures[t];
            int p = v.Y[i] * tx.W + v.X[i];
            return GearPaintSystem.ShowPixel(tx.Stock[p], tx.Mean, Dye, pig);
        }

        public byte PigmentAt(View v, int i)
        {
            int t = v.T[i];
            if (t < 0) return 0;
            var tx = Textures[t];
            return tx.Px[v.Y[i] * tx.W + v.X[i]];
        }

        public void SetPigment(View v, int i, byte pig)
        {
            int t = v.T[i];
            if (t < 0) return;
            var tx = Textures[t];
            tx.Px[v.Y[i] * tx.W + v.X[i]] = pig;
        }

        public byte[][] Snapshot() => Textures.Select(t => (byte[])t.Px.Clone()).ToArray();
        public void Restore(byte[][] snap) { for (int i = 0; i < Textures.Count && i < snap.Length; i++) Textures[i].Px = (byte[])snap[i].Clone(); }

        /// <summary>Pixels newly painted per pigment and pixels scraped, against what the item had.</summary>
        public int[] Cost(out int scraped)
        {
            var cost = new int[Pigments.Count + 1];
            scraped = 0;
            foreach (var t in Textures)
                for (int i = 0; i < t.Px.Length; i++)
                {
                    if (t.Px[i] == t.Orig[i]) continue;
                    if (t.Px[i] != 0) cost[t.Px[i]]++;
                    else scraped++;
                }
            return cost;
        }
    }
}
