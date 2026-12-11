using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Front view of the player's own face for the eye hole picker: the head's front face plus the facial
    /// expression skin part (eyes, pupils, lids, brows, mouth), coloured from the player's skin texture as they look
    /// now (base skin + eye colour and other texture skin parts, from skinConfig / skinnableParts). Everything is in
    /// Head-local units like the mask cells (z = the viewer's right, y up), see <see cref="ClayMaskData.CellZ"/>.
    /// Falls back to the default seraph (first variant of every part, neutral face) when the player's own look can't
    /// be read, and returns null only if even that fails.
    /// </summary>
    public class MaskFace
    {
        public struct Quad
        {
            public double Z0, Z1, Y0, Y1, Depth;
            /// <summary>Texture rectangle (pixels) shown on the quad: u along +z, v downwards.</summary>
            public double U0, V0, U1, V1;
        }

        public int[] Px;     // ARGB
        public int TexW, TexH;
        public readonly List<Quad> Quads = new();
        public bool IsDefault;

        public int PixelAt(int x, int y) => x < 0 || y < 0 || x >= TexW || y >= TexH ? 0 : Px[y * TexW + x];

        public static MaskFace Build(ICoreClientAPI capi, Entity entity)
        {
            try { var f = TryBuild(capi, entity, own: true); if (f != null) return f; }
            catch (Exception e) { capi.Logger.Debug("[shinobiarts] Mask face preview: own face failed ({0}), using the default seraph face.", e.Message); }
            try
            {
                var f = TryBuild(capi, entity, own: false) ?? TryBuild(capi, null, own: false);
                if (f != null) f.IsDefault = true;
                return f;
            }
            catch (Exception e)
            {
                capi.Logger.Warning("[shinobiarts] Mask face preview failed: {0}", e.Message);
                return null;
            }
        }

        static MaskFace TryBuild(ICoreClientAPI capi, Entity entity, bool own)
        {
            var props = entity?.Properties ?? capi.World.GetEntityType(new AssetLocation("game", "player"));
            var parts = props?.Attributes?["skinnableParts"];
            if (parts == null || !parts.Exists) return null;
            string domain = props.Code?.Domain ?? "game";
            ITreeAttribute applied = own ? entity?.WatchedAttributes?.GetTreeAttribute("skinConfig")?.GetTreeAttribute("appliedParts") : null;
            if (own && applied == null) return null;

            var face = new MaskFace();
            JsonObject faceShapePart = null;
            string faceVariant = null;
            foreach (var part in parts.AsArray() ?? Array.Empty<JsonObject>())
            {
                string code = part["code"].AsString();
                string type = part["type"].AsString()?.ToLowerInvariant();
                var variants = part["variants"].AsArray() ?? Array.Empty<JsonObject>();
                string chosen = applied?.GetString(code) ?? (variants.Length > 0 ? variants[0]["code"].AsString() : null);
                var variant = variants.FirstOrDefault(v => v["code"].AsString() == chosen) ?? variants.FirstOrDefault();
                if (type == "texture")
                {
                    // only parts drawn into the main skin texture (not e.g. hair colour, which targets another texture)
                    if (part["textureTarget"].Exists || variant == null) continue;
                    string tex = variant["texture"].AsString();
                    if (tex == null) continue;
                    var bmp = LoadPng(capi, AssetLocation.Create(tex, domain));
                    if (bmp == null) continue;
                    int rx = part["textureRenderTo"]["x"].AsInt(0), ry = part["textureRenderTo"]["y"].AsInt(0);
                    if (face.Px == null)
                    {
                        face.TexW = bmp.Width; face.TexH = bmp.Height;
                        face.Px = new int[face.TexW * face.TexH];
                    }
                    Blend(face, bmp, rx, ry);
                    bmp.Dispose();
                }
                else if (type == "shape" && code != null && faceShapePart == null
                         && (code == "facialexpression" || (code.Contains("face") && !code.Contains("hair"))))
                {
                    faceShapePart = part;
                    faceVariant = variant == null ? null : variant["shape"]["base"].AsString() ?? ResolveTemplate(part, variant["code"].AsString());
                }
            }
            if (face.Px == null) return null;

            // head front face (step parent of the face parts and of the mask)
            var loaded = props.Client?.LoadedShape;
            var head = FindHead(loaded?.Elements);
            double hw = head == null ? 5 : head.To[2] - head.From[2], hh = head == null ? 5 : head.To[1] - head.From[1];
            double sx = face.TexW / (double)(loaded?.TextureWidth > 0 ? loaded.TextureWidth : 32);
            double sy = face.TexH / (double)(loaded?.TextureHeight > 0 ? loaded.TextureHeight : 76);
            float[] huv = WestFace(head)?.Uv ?? new float[] { 6.5f, 6, 11.5f, 11 };
            face.Quads.Add(new Quad { Z0 = 0, Z1 = hw, Y0 = 0, Y1 = hh, Depth = 1e9, U0 = huv[0] * sx, V0 = huv[1] * sy, U1 = huv[2] * sx, V1 = huv[3] * sy });

            // facial expression shape
            var shapeLoc = faceVariant == null ? new AssetLocation("game", "entity/humanoid/seraphskinparts/face/neutral") : AssetLocation.Create(faceVariant, domain);
            var shape = Shape.TryGet(capi, shapeLoc.Clone().WithPathPrefixOnce("shapes/").WithPathAppendixOnce(".json"));
            if (shape?.Elements != null)
            {
                double fsx = face.TexW / (double)(shape.TextureWidth > 0 ? shape.TextureWidth : 32);
                double fsy = face.TexH / (double)(shape.TextureHeight > 0 ? shape.TextureHeight : 76);
                foreach (var root in shape.Elements) AddElement(face, root, 0, 0, 0, fsx, fsy);
            }
            return face;
        }

        static ShapeElementFace WestFace(ShapeElement e)
        {
            if (e == null) return null;
            // Shape resolves Faces into FacesResolved when it is deserialized (Shape.TrimTextureNamesAndResolveFaces,
            // 1.22.7 and 1.23.0-pre3), so every loaded shape has FacesResolved filled in.
            var r = e.FacesResolved;
            int i = BlockFacing.WEST.Index;
            return r != null && r.Length > i ? r[i] : null;
        }

        static string ResolveTemplate(JsonObject part, string code)
        {
            string tpl = part["shapeTemplate"]["base"].AsString();
            return tpl == null || code == null ? null : tpl.Replace("{code}", code);
        }

        static ShapeElement FindHead(ShapeElement[] els)
        {
            if (els == null) return null;
            foreach (var e in els)
            {
                if (e == null) continue;
                if (e.Name == "Head" || e.Name == "head") return e;
                var c = FindHead(e.Children);
                if (c != null) return c;
            }
            return null;
        }

        /// <summary>Adds an element's front (west) face; positions are relative to the parent's From (rotations ignored).</summary>
        static void AddElement(MaskFace face, ShapeElement e, double px, double py, double pz, double sx, double sy)
        {
            if (e?.From == null || e.To == null) return;
            // top level elements of a skin part hang on their step parent (Head): their From is Head-local already
            double x0 = px + e.From[0], y0 = py + e.From[1], z0 = pz + e.From[2];
            double x1 = px + e.To[0], y1 = py + e.To[1], z1 = pz + e.To[2];
            var west = WestFace(e);
            if (west?.Uv != null && west.Enabled && west.Texture != null && west.Texture.TrimStart('#') == "seraph" && z1 > z0 && y1 > y0)
                face.Quads.Add(new Quad { Z0 = z0, Z1 = z1, Y0 = y0, Y1 = y1, Depth = x0, U0 = west.Uv[0] * sx, V0 = west.Uv[1] * sy, U1 = west.Uv[2] * sx, V1 = west.Uv[3] * sy });
            if (e.Children != null) foreach (var c in e.Children) AddElement(face, c, x0, y0, z0, sx, sy);
        }

        static BitmapExternal LoadPng(ICoreClientAPI capi, AssetLocation tex)
        {
            var asset = capi.Assets.TryGet(tex.Clone().WithPathPrefixOnce("textures/").WithPathAppendixOnce(".png"));
            return asset?.ToBitmap(capi) as BitmapExternal;
        }

        static void Blend(MaskFace face, BitmapExternal bmp, int ox, int oy)
        {
            var src = bmp.Pixels;
            for (int y = 0; y < bmp.Height; y++)
                for (int x = 0; x < bmp.Width; x++)
                {
                    int tx = ox + x, ty = oy + y;
                    if (tx < 0 || ty < 0 || tx >= face.TexW || ty >= face.TexH) continue;
                    int s = src[y * bmp.Width + x];
                    int a = (s >> 24) & 255;
                    if (a == 0) continue;
                    int i = ty * face.TexW + tx;
                    if (a == 255) { face.Px[i] = s; continue; }
                    int d = face.Px[i];
                    int da = (d >> 24) & 255;
                    int oa = a + da * (255 - a) / 255;
                    if (oa == 0) continue;
                    int Mix(int sh) => (((s >> sh) & 255) * a + ((d >> sh) & 255) * da * (255 - a) / 255) / oa;
                    face.Px[i] = (oa << 24) | (Mix(16) << 16) | (Mix(8) << 8) | Mix(0);
                }
        }

        /// <summary>Back to front (the head face first, then the parts nearest the head).</summary>
        public IEnumerable<Quad> DrawOrder() => Quads.OrderByDescending(q => q.Depth);
    }
}
