using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Client side of gear painting: dyed textures for worn, held and inventory items, and the dye window.
    ///
    /// Each dyed texture (one per stock texture + pigment) is drawn once from the stock PNG and added to the entity and
    /// item texture atlases under shinobiarts:gearpaint/&lt;domain&gt;/&lt;path&gt;-d&lt;pigment&gt;; nothing runs per frame.
    /// Worn: postfix on AttributeAttachableToEntity.CollectTextures (vanilla calls it on a fresh copy of the gear shape
    /// for every worn item right before it is attached to the wearer) swaps the shape's texture names.
    /// Held / inventory: postfix on CollectibleBehaviorWearableAttachment.OnBeforeRender builds a mesh with the dyed
    /// textures, cached per item + pigment. Same hooks as clay masks (ClayMaskClient), which skip non-mask items.
    /// </summary>
    public partial class GearPaintSystem
    {
        ICoreClientAPI capi;
        static GearPaintSystem clientInstance;
        Harmony clientHarmony;
        const string ClientHarmonyId = "shinobiarts.gearpaint.client";
        int mainThreadId;
        readonly object texLock = new();
        /// <summary>Texture names drawn and in both atlases.</summary>
        readonly HashSet<string> registered = new();
        /// <summary>Texture names waiting for the main thread.</summary>
        readonly HashSet<string> queued = new();
        /// <summary>Stock textures that cannot be dyed (missing PNG, blank, composite): left as they are.</summary>
        readonly HashSet<string> undyeable = new();
        readonly Dictionary<string, MultiTextureMeshRef> meshes = new();
        static MethodInfo genFullBodyMesh;
        GuiDialogDyeGear dyeDialog;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            clientInstance = this;
            mainThreadId = Environment.CurrentManagedThreadId;
            api.Network.GetChannel(ChannelName).SetMessageHandler<GearRefreshPacket>(OnRefresh);
            clientHarmony = new Harmony(ClientHarmonyId);
            PatchRender();
        }

        void DisposeClient()
        {
            clientHarmony?.UnpatchAll(ClientHarmonyId);
            clientHarmony = null;
            foreach (var m in meshes.Values) m?.Dispose();
            meshes.Clear();
            if (clientInstance == this) clientInstance = null;
        }

        void OnRefresh(GearRefreshPacket pk)
        {
            var e = capi?.World?.GetEntityById(pk.EntityId);
            e?.MarkShapeModified();
        }

        public void ClientOpenDyeWindow()
        {
            if (capi == null) return;
            if (dyeDialog != null && dyeDialog.IsOpened()) return;
            dyeDialog = new GuiDialogDyeGear(capi, this);
            dyeDialog.TryOpen();
        }

        public void SubmitDye(ItemSlot slot, int pigment)
        {
            var inv = slot?.Inventory;
            if (inv == null || slot.Itemstack == null) return;
            capi.Network.GetChannel(ChannelName).SendPacket(new GearDyePacket
            {
                InventoryId = inv.InventoryID,
                SlotId = inv.GetSlotId(slot),
                Code = slot.Itemstack.Collectible.Code.ToString(),
                Pigment = pigment,
            });
        }

        public void SubmitPaint(ItemSlot slot, string itemCode, List<GearLayerData> layers)
        {
            var inv = slot?.Inventory;
            if (inv == null || slot.Itemstack == null) return;
            capi.Network.GetChannel(ChannelName).SendPacket(new GearPaintPacket
            {
                InventoryId = inv.InventoryID,
                SlotId = inv.GetSlotId(slot),
                Code = itemCode,
                Layers = layers,
            });
        }

        // ================= hooks =================

        void PatchRender()
        {
            try
            {
                var collect = typeof(AttributeAttachableToEntity).GetMethod("CollectTextures", BindingFlags.Public | BindingFlags.Instance);
                if (collect != null) clientHarmony.Patch(collect, postfix: new HarmonyMethod(typeof(GearPaintSystem), nameof(CollectTexturesPostfix)));
                else capi.Logger.Warning("[shinobiarts] Gear painting: worn texture hook not found; dyed gear shows its stock colour when worn.");
                var wa = AccessTools.TypeByName("Vintagestory.GameContent.CollectibleBehaviorWearableAttachment");
                var render = wa?.GetMethod("OnBeforeRender", BindingFlags.Public | BindingFlags.Instance);
                genFullBodyMesh = wa?.GetMethod("genFullBodyMesh", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (render != null && genFullBodyMesh != null) clientHarmony.Patch(render, postfix: new HarmonyMethod(typeof(GearPaintSystem), nameof(OnBeforeRenderPostfix)));
                else capi.Logger.Warning("[shinobiarts] Gear painting: held render hook not found; dyed gear shows its stock colour in hand and in the inventory.");
            }
            catch (Exception e)
            {
                capi.Logger.Error("[shinobiarts] Gear painting: could not patch rendering: {0}", e);
            }
        }

        public static void CollectTexturesPostfix(ItemStack stack, Shape gearShape)
        {
            try
            {
                var me = clientInstance;
                if (me == null || gearShape?.Textures == null || !IsPainted(stack) || !IsPaintable(stack)) return;
                foreach (var kv in gearShape.Textures.ToList())
                    if (me.PaintedTexture(kv.Value, stack, out var tex)) gearShape.Textures[kv.Key] = tex;
            }
            catch { }
        }

        public static void OnBeforeRenderPostfix(object __instance, ICoreClientAPI capi, ItemStack itemstack, ref ItemRenderInfo renderinfo)
        {
            try
            {
                var me = clientInstance;
                if (me == null || renderinfo == null || itemstack?.Item?.Textures == null || !IsPainted(itemstack) || !IsPaintable(itemstack)) return;
                string key = itemstack.Collectible.Code + "|" + StackKey(itemstack);
                if (!me.meshes.TryGetValue(key, out var mref))
                {
                    var map = new Dictionary<string, TextureAtlasPosition>();
                    bool waiting = false;
                    foreach (var kv in itemstack.Item.Textures)
                    {
                        var baseTex = kv.Value?.Base;
                        if (baseTex == null) continue;
                        if (me.PaintedTexture(baseTex, itemstack, out var tex))
                        {
                            capi.ItemTextureAtlas.GetOrInsertTexture(tex, out _, out var pos);
                            if (pos != null) map[kv.Key] = pos;
                        }
                        else if (me.Changes(baseTex, itemstack) && !me.IsUndyeable(baseTex)) waiting = true;
                    }
                    if (waiting) return;   // drawn on the main thread soon; stock look until then (not cached)
                    if (map.Count == 0) { me.meshes[key] = null; return; }
                    var src = new DyedTexSource(capi.Tesselator.GetTextureSource(itemstack.Item), map);
                    var mesh = genFullBodyMesh.Invoke(__instance, new object[] { capi, itemstack, src }) as MeshData;
                    mref = mesh == null ? null : capi.Render.UploadMultiTextureMesh(mesh);
                    me.meshes[key] = mref;
                }
                if (mref != null) renderinfo.ModelRef = mref;
            }
            catch (Exception e)
            {
                capi?.Logger.Warning("[shinobiarts] Gear painting: held render failed: {0}", e.Message);
            }
        }

        class DyedTexSource : ITexPositionSource
        {
            readonly ITexPositionSource inner;
            readonly Dictionary<string, TextureAtlasPosition> dyed;
            public DyedTexSource(ITexPositionSource inner, Dictionary<string, TextureAtlasPosition> dyed) { this.inner = inner; this.dyed = dyed; }
            public TextureAtlasPosition this[string textureCode] => dyed.TryGetValue(textureCode, out var p) ? p : inner[textureCode];
            public Size2i AtlasSize => inner.AtlasSize;
        }

        // ================= dyed textures =================

        static readonly ConstructorInfo assetCtor = FindAssetCtor();

        static ConstructorInfo FindAssetCtor()
        {
            try
            {
                var t = AccessTools.TypeByName("Vintagestory.Common.Asset");
                return t?.GetConstructor(new[] { typeof(byte[]), typeof(AssetLocation), typeof(IAssetOrigin) });
            }
            catch { return null; }
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], string> hashes = new();

        /// <summary>Short stable hash of stored paint bytes (cached per byte array, so icons can ask every frame).</summary>
        static string Hash(byte[] b)
        {
            if (b == null) return "0";
            return hashes.GetValue(b, x =>
            {
                ulong h = 14695981039346656037UL;
                foreach (byte v in x) { h ^= v; h *= 1099511628211UL; }
                return h.ToString("x16");
            });
        }

        /// <summary>Everything that changes how the item looks: dye + each painted layer.</summary>
        public static string StackKey(ItemStack s)
        {
            var sb = new System.Text.StringBuilder("d").Append(DyeOf(s));
            foreach (var kv in StoredLayers(s).OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append('|').Append(kv.Key).Append('=').Append(Hash(kv.Value));
            return sb.ToString();
        }

        static bool Skip(AssetLocation stock)
        {
            string path = stock?.Path ?? "";
            // "block/transparent" hides the seraph under clothes; composite names ("a++b", "a@90") are left alone.
            return path.Length == 0 || path.Contains("transparent") || path.Contains("++") || path.Contains('@') || path.StartsWith("gearpaint/");
        }

        /// <summary>True when this stack's dye or paint changes this stock texture.</summary>
        bool Changes(AssetLocation stock, ItemStack s)
        {
            if (Skip(stock)) return false;
            return DyeOf(s) > 0 || StoredLayers(s).ContainsKey(TexKey(stock));
        }

        bool IsUndyeable(AssetLocation stock)
        {
            lock (texLock) return undyeable.Contains(TexKey(stock));
        }

        /// <summary>
        /// The dyed / painted version of a stock texture for this stack. False when the stack doesn't change it, it
        /// can't be changed (transparent, composite, missing), or it is not drawn yet: off the main thread it is
        /// queued, then every player's model is rebuilt.
        /// </summary>
        bool PaintedTexture(AssetLocation stock, ItemStack s, out AssetLocation tex)
        {
            tex = null;
            if (stock == null || Skip(stock)) return false;
            string key = TexKey(stock);
            int dye = DyeOf(s);
            StoredLayers(s).TryGetValue(key, out var layer);
            if (dye <= 0 && layer == null) return false;
            int colon = key.IndexOf(':');
            string name = "gearpaint/" + key.Substring(0, colon) + "/" + key.Substring(colon + 1) + "-d" + dye + (layer == null ? "" : "-p" + Hash(layer));
            tex = new AssetLocation("shinobiarts", name);
            lock (texLock)
            {
                if (registered.Contains(name)) return true;
                if (undyeable.Contains(key)) return false;
            }
            if (Environment.CurrentManagedThreadId == mainThreadId)
            {
                Register(stock, dye, layer, name);
                lock (texLock) return registered.Contains(name);
            }
            bool enqueue;
            lock (texLock) enqueue = queued.Add(name);
            if (enqueue)
            {
                var copy = stock.Clone();
                capi.Event.EnqueueMainThreadTask(() =>
                {
                    Register(copy, dye, layer, name);
                    lock (texLock) queued.Remove(name);
                    foreach (var p in capi.World.AllOnlinePlayers) p.Entity?.MarkShapeModified();
                }, "shinobiarts-gearpaint-tex");
            }
            return false;
        }

        /// <summary>Stock texture pixels (ARGB), or null if it can't be read. Main thread.</summary>
        public int[] LoadStock(AssetLocation stock, out int w, out int h)
        {
            w = h = 0;
            try
            {
                var loc = new AssetLocation(stock.Domain, "textures/" + TexKey(stock).Substring(TexKey(stock).IndexOf(':') + 1) + ".png");
                var bmp = capi.Assets.TryGet(loc)?.ToBitmap(capi);
                if (bmp == null || bmp.Width < 1 || bmp.Height < 1) return null;
                var px = (int[])bmp.Pixels.Clone(); w = bmp.Width; h = bmp.Height;
                (bmp as IDisposable)?.Dispose();
                return px;
            }
            catch (Exception e)
            {
                capi.Logger.Warning("[shinobiarts] Gear painting: could not read {0}: {1}", stock, e.Message);
                return null;
            }
        }

        void Register(AssetLocation stock, int dye, byte[] stored, string name)
        {
            string key = TexKey(stock);
            lock (texLock) if (registered.Contains(name) || undyeable.Contains(key)) return;
            var px = LoadStock(stock, out int w, out int h);
            if (px == null) { lock (texLock) undyeable.Add(key); return; }
            var layer = stored == null ? null : Unpack(stored);
            if (!Compose(px, w, h, dye, layer)) { lock (texLock) undyeable.Add(key); return; }
            byte[] png;
            try { png = Emblem.EncodePng(px, w, h); }
            catch (Exception e) { capi.Logger.Warning("[shinobiarts] Gear painting: texture failed: {0}", e.Message); return; }
            var loc = new AssetLocation("shinobiarts", name);
            var fileLoc = new AssetLocation("shinobiarts", "textures/" + name + ".png");
            try
            {
                // also as an asset, so the atlas can find it by name if it is ever rebuilt
                if (assetCtor != null && capi.Assets.TryGet(fileLoc, false) == null)
                    capi.Assets.Add(fileLoc, (IAsset)assetCtor.Invoke(new object[] { png, fileLoc, null }));
            }
            catch (Exception e) { capi.Logger.Warning("[shinobiarts] Gear painting: could not register texture asset: {0}", e.Message); }
            IBitmap Make() => capi.Render.BitmapCreateFromPng(png);
            try
            {
                capi.EntityTextureAtlas.GetOrInsertTexture(loc, out _, out _, Make);
                capi.ItemTextureAtlas.GetOrInsertTexture(loc, out _, out _, Make);
            }
            catch (Exception e)
            {
                capi.Logger.Warning("[shinobiarts] Gear painting: could not add texture to atlas: {0}", e.Message);
                return;
            }
            lock (texLock) registered.Add(name);
        }

        /// <summary>Average lightness of the visible pixels, or -1 for a blank texture.</summary>
        public static double MeanLum(int[] px)
        {
            double sum = 0; int n = 0;
            foreach (int c in px)
            {
                if (((c >> 24) & 255) < 40) continue;
                sum += Lum(c); n++;
            }
            return n == 0 ? -1 : Math.Max(sum / n, 8);
        }

        /// <summary>
        /// A pigment laid on a pixel of lightness <paramref name="lum"/>: the pigment, first kept between a dark and a
        /// light limit so white and black keep detail, shifted lighter or darker by how far the pixel was from the
        /// texture's average, so weave, folds, seams and rivets still show. Alpha is the caller's.
        /// </summary>
        public static int Shade(int pigment, double lum, double mean)
        {
            double pl = Lum(pigment);
            double shift = Math.Clamp(pl, 45, 215) - pl;
            double d = (lum - mean) * 0.8;
            int r = Math.Clamp((int)(((pigment >> 16) & 255) + shift + d), 0, 255);
            int g = Math.Clamp((int)(((pigment >> 8) & 255) + shift + d), 0, 255);
            int b = Math.Clamp((int)((pigment & 255) + shift + d), 0, 255);
            return (r << 16) | (g << 8) | b;
        }

        /// <summary>
        /// Stock pixels -> what the stack shows: whole-garment dye, then painted pixels (a layer of another size than
        /// the texture is ignored). False for a blank texture.
        /// </summary>
        public static bool Compose(int[] px, int w, int h, int dye, Layer layer)
        {
            double mean = MeanLum(px);
            if (mean < 0) return false;
            if (layer != null && (layer.W != w || layer.H != h)) layer = null;
            int dyeColor = dye > 0 ? Pigments.ColorOf(dye) : 0;
            for (int i = 0; i < px.Length; i++)
            {
                int c = px[i];
                int a = (c >> 24) & 255;
                if (a == 0) continue;
                int pig = layer?.Px[i] ?? 0;
                if (pig > 0 && pig <= Pigments.Count) px[i] = (a << 24) | Shade(Pigments.ColorOf(pig), Lum(c), mean);
                else if (dye > 0) px[i] = (a << 24) | Shade(dyeColor, Lum(c), mean);
            }
            return true;
        }

        /// <summary>One stock pixel as the stack shows it (paint window preview).</summary>
        public static int ShowPixel(int stockPixel, double mean, int dye, int pig)
        {
            int a = (stockPixel >> 24) & 255;
            if (a == 0) return stockPixel;
            if (pig > 0 && pig <= Pigments.Count) return (a << 24) | Shade(Pigments.ColorOf(pig), Lum(stockPixel), mean);
            if (dye > 0) return (a << 24) | Shade(Pigments.ColorOf(dye), Lum(stockPixel), mean);
            return stockPixel;
        }

        public static double Lum(int c) => 0.3 * ((c >> 16) & 255) + 0.59 * ((c >> 8) & 255) + 0.11 * (c & 255);
    }
}
