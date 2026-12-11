using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Client side of clay masks: painted textures on worn and held masks (same hooks as the Kage hat), the
    /// clay forming shape picker, and the paint window.
    /// </summary>
    public partial class ClayMaskSystem
    {
        ICoreClientAPI capi;
        static ClayMaskSystem clientInstance;
        Harmony clientHarmony;
        const string ClientHarmonyId = "shinobiarts.claymask.client";
        int mainThreadId;
        readonly HashSet<string> registered = new();
        readonly HashSet<string> queued = new();
        readonly object texLock = new();
        readonly Dictionary<string, MultiTextureMeshRef> meshes = new();
        static MethodInfo genFullBodyMesh;
        GuiDialogPaintMask paintDialog;
        GuiDialogMaskStyle styleDialog;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            clientInstance = this;
            mainThreadId = Environment.CurrentManagedThreadId;
            clientHarmony = new Harmony(ClientHarmonyId);
            PatchRender();
            PatchClayForming();
        }

        void DisposeClient()
        {
            clientHarmony?.UnpatchAll(ClientHarmonyId);
            clientHarmony = null;
            foreach (var m in meshes.Values) m?.Dispose();
            meshes.Clear();
            foreach (var m in groundRefs.Values) m?.Dispose();
            groundRefs.Clear();
            if (clientInstance == this) clientInstance = null;
        }

        // ================= painted textures =================

        void PatchRender()
        {
            try
            {
                var collect = typeof(AttributeAttachableToEntity).GetMethod("CollectTextures", BindingFlags.Public | BindingFlags.Instance);
                if (collect != null) clientHarmony.Patch(collect, postfix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(CollectTexturesPostfix)));
                foreach (var m in typeof(AttributeAttachableToEntity).GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (m.Name != "GetAttachedTextures" || m.ReturnType != typeof(IDictionary<string, CompositeTexture>)) continue;
                    var ps = m.GetParameters();
                    if (ps.Length == 0 || ps[0].ParameterType != typeof(ItemStack)) continue;
                    clientHarmony.Patch(m, postfix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(AttachedTexturesPostfix)));
                }
                var wa = AccessTools.TypeByName("Vintagestory.GameContent.CollectibleBehaviorWearableAttachment");
                var render = wa?.GetMethod("OnBeforeRender", BindingFlags.Public | BindingFlags.Instance);
                genFullBodyMesh = wa?.GetMethod("genFullBodyMesh", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (render != null && genFullBodyMesh != null) clientHarmony.Patch(render, postfix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(OnBeforeRenderPostfix)));
                else capi.Logger.Warning("[shinobiarts] Clay masks: wearable render hook not found; masks in hand show unpainted.");
                // raw masks with eye holes on the ground / in the pit kiln (ground storage is a BlockEntityDisplay)
                displayType = AccessTools.TypeByName("Vintagestory.GameContent.BlockEntityDisplay");
                var defMesh = displayType == null ? null : AccessTools.Method(displayType, "getDefaultMesh", new[] { typeof(ItemStack) });
                var cacheKey = displayType == null ? null : AccessTools.Method(displayType, "getMeshCacheKey", new[] { typeof(ItemSlot) });
                displayMeshCache = displayType == null ? null : AccessTools.Property(displayType, "MeshCache");
                displayUpdate = displayType == null ? null : AccessTools.Method(displayType, "updateMeshes");
                if (defMesh != null && cacheKey != null)
                {
                    clientHarmony.Patch(defMesh, postfix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(DefaultMeshPostfix)));
                    clientHarmony.Patch(cacheKey, postfix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(MeshCacheKeyPostfix)));
                }
                else capi.Logger.Warning("[shinobiarts] Clay masks: ground storage hooks not found; raw masks on the ground show without eye holes.");
                // Fired masks on the ground / in a pit kiln: the wearable behavior makes the display mesh
                // (IContainedMeshSource.GenMesh), which is the worn shape at head height. Lay them flat like raw ones.
                groundStorageType = AccessTools.TypeByName("Vintagestory.GameContent.BlockEntityGroundStorage");
                gsMeshRefs = groundStorageType == null ? null : AccessTools.Field(groundStorageType, "MeshRefs");
                var genMesh = wa == null ? null : AccessTools.Method(wa, "GenMesh", new[] { typeof(ItemSlot), typeof(ITextureAtlasAPI), typeof(BlockPos) });
                if (genMesh != null && groundStorageType != null && cacheKey != null)
                    clientHarmony.Patch(genMesh, prefix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(WearableGenMeshPrefix)));
                else capi.Logger.Warning("[shinobiarts] Clay masks: wearable display mesh hook not found; fired masks on the ground show standing up.");
                var gsMesh = groundStorageType == null ? null : AccessTools.Method(groundStorageType, "getOrCreateMesh", new[] { typeof(ItemSlot), typeof(int) });
                if (gsMesh != null && gsMeshRefs != null)
                    clientHarmony.Patch(gsMesh, postfix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(GroundStorageMeshPostfix)));
            }
            catch (Exception e)
            {
                capi.Logger.Error("[shinobiarts] Clay masks: could not patch rendering: {0}", e);
            }
        }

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

        readonly Dictionary<string, byte[]> pngs = new();

        /// <summary>
        /// Runtime texture name of a mask, or null when the stock texture fits (blank fired mask / raw mask without
        /// eye holes). Fired: paint + holes; raw: raw clay + holes.
        /// </summary>
        static string TexName(ItemStack s, out Func<int[]> compose)
        {
            compose = null;
            if (!ItemClayMask.IsMask(s)) return null;
            var holes = ItemClayMask.HolesOf(s);
            string eyes = ClayMaskData.EyeKey(ItemClayMask.EyesOf(s), ItemClayMask.SideOf(s));
            if (!ItemClayMask.IsFired(s))
            {
                if (holes == null) return null;
                compose = () => ClayMaskData.ComposeRaw(holes);
                return "claymask/r-" + eyes;
            }
            var paint = ItemClayMask.PaintOf(s);
            bool painted = paint != null && ClayMaskData.Painted(paint) > 0;
            if (!painted && holes == null) return null;
            var copy = paint == null ? null : (byte[])paint.Clone();
            compose = () => ClayMaskData.Compose(copy, holes);
            return "claymask/p-" + (painted ? ClayMaskData.Key(paint) : "blank") + (holes == null ? "" : "-e-" + eyes);
        }

        /// <summary>Runtime texture of a painted or eye-cut mask, or false for a stock one / a texture not drawn yet (then it is queued).</summary>
        bool TextureFor(ItemStack s, out AssetLocation tex)
        {
            tex = null;
            string name = TexName(s, out var compose);
            if (name == null) return false;
            tex = new AssetLocation("shinobiarts", name);
            bool ready;
            lock (texLock) ready = registered.Contains(name);
            if (ready) return true;
            if (Environment.CurrentManagedThreadId == mainThreadId)
            {
                Register(name, compose);
                lock (texLock) return registered.Contains(name);
            }
            bool enqueue;
            lock (texLock) enqueue = queued.Add(name);
            if (enqueue)
            {
                capi.Event.EnqueueMainThreadTask(() =>
                {
                    Register(name, compose);
                    foreach (var p in capi.World.AllOnlinePlayers) p.Entity?.MarkShapeModified();
                }, "shinobiarts-claymask-tex");
            }
            return false;
        }

        void Register(string name, Func<int[]> compose)
        {
            lock (texLock) if (registered.Contains(name)) return;
            byte[] png;
            try { png = Emblem.EncodePng(compose(), ClayMaskData.W, ClayMaskData.H); }
            catch (Exception e) { capi.Logger.Warning("[shinobiarts] Clay mask texture failed: {0}", e.Message); return; }
            lock (texLock) pngs[name] = png;
            var loc = new AssetLocation("shinobiarts", name);
            var fileLoc = new AssetLocation("shinobiarts", "textures/" + name + ".png");
            try
            {
                if (assetCtor != null && capi.Assets.TryGet(fileLoc, false) == null)
                    capi.Assets.Add(fileLoc, (IAsset)assetCtor.Invoke(new object[] { png, fileLoc, null }));
            }
            catch (Exception e) { capi.Logger.Warning("[shinobiarts] Clay masks: could not register texture asset: {0}", e.Message); }
            IBitmap Make() => capi.Render.BitmapCreateFromPng(png);
            try
            {
                capi.EntityTextureAtlas.GetOrInsertTexture(loc, out _, out _, Make);
                capi.ItemTextureAtlas.GetOrInsertTexture(loc, out _, out _, Make);
            }
            catch (Exception e) { capi.Logger.Warning("[shinobiarts] Clay masks: could not add texture to atlas: {0}", e.Message); }
            lock (texLock) registered.Add(name);
        }

        public static void CollectTexturesPostfix(ItemStack stack, Shape gearShape)
        {
            try
            {
                var me = clientInstance;
                if (me == null || gearShape == null || !ItemClayMask.IsFired(stack)) return;
                ApplyOffset(stack, gearShape);
                if (!me.TextureFor(stack, out var tex)) return;
                gearShape.Textures ??= new Dictionary<string, AssetLocation>();
                gearShape.Textures["mask"] = tex;
            }
            catch { }
        }

        /// <summary>
        /// Where the mask sits on the face: moves the mask's root element (step parent "Head", every cell is
        /// its child) by the item's offset. CollectTextures runs once per worn mask on a freshly loaded / deep-cloned
        /// gear shape right before vanilla step-parents it onto the wearer (EntityBehaviorContainer.addGearToShape,
        /// 1.22 and 1.23), so the move never reaches a shared shape. The held / GUI mesh (genFullBodyMesh) does not go
        /// through CollectTextures and stays centred for the inventory icon.
        /// </summary>
        static void ApplyOffset(ItemStack stack, Shape gearShape)
        {
            var (ox, oy) = ItemClayMask.OffsetOf(stack);
            if ((ox == 0 && oy == 0) || gearShape.Elements == null) return;
            double dz = ox * ClayMaskData.StepZ, dy = oy * ClayMaskData.StepY;
            foreach (var el in gearShape.Elements)
            {
                if (el?.From == null || el.To == null || string.IsNullOrEmpty(el.StepParentName)) continue;
                el.From[1] += dy; el.To[1] += dy;
                el.From[2] += dz; el.To[2] += dz;
                if (el.RotationOrigin != null) { el.RotationOrigin[1] += dy; el.RotationOrigin[2] += dz; }
            }
        }

        public static void AttachedTexturesPostfix(ItemStack stack, ref IDictionary<string, CompositeTexture> __result)
        {
            try
            {
                var me = clientInstance;
                if (me == null || __result == null || !ItemClayMask.IsFired(stack) || !__result.ContainsKey("mask")) return;
                if (!me.TextureFor(stack, out var tex)) return;
                var copy = new Dictionary<string, CompositeTexture>(__result);
                copy["mask"] = new CompositeTexture(tex);
                __result = copy;
            }
            catch { }
        }

        public static void OnBeforeRenderPostfix(object __instance, ICoreClientAPI capi, ItemStack itemstack, ref ItemRenderInfo renderinfo)
        {
            try
            {
                var me = clientInstance;
                if (me == null || renderinfo == null || !ItemClayMask.IsFired(itemstack)) return;
                if (!me.TextureFor(itemstack, out var tex)) return;
                string key = itemstack.Collectible.Code + "|" + tex;
                if (!me.meshes.TryGetValue(key, out var mref))
                {
                    capi.ItemTextureAtlas.GetOrInsertTexture(tex, out _, out var pos);
                    var src = new MaskTexSource(capi.Tesselator.GetTextureSource(itemstack.Item), pos);
                    var mesh = genFullBodyMesh.Invoke(__instance, new object[] { capi, itemstack, src }) as MeshData;
                    mref = mesh == null ? null : capi.Render.UploadMultiTextureMesh(mesh);
                    me.meshes[key] = mref;
                }
                if (mref != null) renderinfo.ModelRef = mref;
            }
            catch (Exception e)
            {
                capi?.Logger.Warning("[shinobiarts] Clay masks: held render failed: {0}", e.Message);
            }
        }

        /// <summary>Held / GUI mesh of a raw mask with eye holes (main thread only, cached per eye choice).</summary>
        public MultiTextureMeshRef RawMeshRef(ItemStack s)
        {
            try
            {
                if (Environment.CurrentManagedThreadId != mainThreadId || s?.Item == null) return null;
                if (!TextureFor(s, out var tex)) return null;
                string key = s.Collectible.Code + "|" + tex;
                if (meshes.TryGetValue(key, out var mref)) return mref;
                capi.ItemTextureAtlas.GetOrInsertTexture(tex, out _, out var pos);
                capi.Tesselator.TesselateItem(s.Item, out var mesh, new MaskTexSource(capi.Tesselator.GetTextureSource(s.Item), pos));
                mref = mesh == null ? null : capi.Render.UploadMultiTextureMesh(mesh);
                meshes[key] = mref;
                return mref;
            }
            catch (Exception e)
            {
                capi?.Logger.Warning("[shinobiarts] Clay masks: raw mask mesh failed: {0}", e.Message);
                return null;
            }
        }

        // ================= masks on the ground / in a kiln (ground storage) =================
        // Raw masks with eye holes and every fired mask are drawn with the flat raw shape
        // (shapes/item/claymask-raw/{style}.json; its #mask UVs use the same 32x44 layout as the fired texture),
        // textured with the mask's own picture: raw clay + holes, or fired clay + paint + holes (stock blank if none).

        static Type displayType;
        static PropertyInfo displayMeshCache;
        static MethodInfo displayUpdate;
        static Type groundStorageType;
        static FieldInfo gsMeshRefs;
        static readonly AssetLocation BlankTex = new("shinobiarts", "entity/gear/claymask-blank");
        /// <summary>Flat ground meshes (block atlas) per <see cref="GroundKey"/>; guarded by texLock.</summary>
        readonly Dictionary<string, MeshData> groundMeshes = new();
        /// <summary>Uploaded ground meshes for the hot-item renderer (main thread only).</summary>
        readonly Dictionary<string, MultiTextureMeshRef> groundRefs = new();
        readonly HashSet<string> groundRefresh = new();

        static bool IsGroundStorage(BlockEntity be) => be != null && groundStorageType != null && groundStorageType.IsInstanceOfType(be);

        /// <summary>
        /// Suffix that makes display mesh cache keys tell masks apart (paint + eye holes), or null when the stock mesh
        /// is right (raw mask without holes).
        /// </summary>
        static string GroundKey(ItemStack s)
        {
            if (!ItemClayMask.IsMask(s)) return null;
            string name = TexName(s, out _);
            if (ItemClayMask.IsFired(s)) return "-sa-" + ItemClayMask.StyleOf(s) + "-" + (name ?? "fired-stock");
            return name == null ? null : "-sa-" + ItemClayMask.StyleOf(s) + "-" + name;
        }

        Item RawItem(string style) => capi.World.GetItem(new AssetLocation("shinobiarts", "claymask-raw-" + style));

        /// <summary>
        /// Flat mesh of a mask for a display / ground storage, textured in <paramref name="atlas"/> (the block atlas).
        /// Any thread once built; the first build runs on the main thread (texture drawing and atlas insert), so off
        /// the main thread this returns null until then.
        /// </summary>
        MeshData GroundMesh(ItemStack s, ITextureAtlasAPI atlas)
        {
            try
            {
                string key = GroundKey(s);
                if (key == null || atlas == null) return null;
                lock (texLock) if (groundMeshes.TryGetValue(key, out var have)) return have.Clone();
                if (Environment.CurrentManagedThreadId != mainThreadId) return null;
                var raw = RawItem(ItemClayMask.StyleOf(s));
                if (raw == null) return null;
                TextureAtlasPosition pos;
                if (TextureFor(s, out var tex))
                {
                    byte[] png;
                    lock (texLock) pngs.TryGetValue(tex.Path, out png);
                    if (png == null) return null;
                    atlas.GetOrInsertTexture(tex, out _, out pos, () => capi.Render.BitmapCreateFromPng(png));
                }
                else if (TexName(s, out _) != null) return null;   // its picture could not be drawn
                else if (ItemClayMask.IsFired(s))
                {
                    atlas.GetOrInsertTexture(BlankTex, out _, out pos, () =>
                        capi.Assets.TryGet(new AssetLocation("shinobiarts", "textures/entity/gear/claymask-blank.png"))?.ToBitmap(capi));
                }
                else return null;
                if (pos == null) return null;
                capi.Tesselator.TesselateItem(raw, out var mesh, new MaskTexSource(null, pos, atlas.Size));
                if (mesh == null) return null;
                mesh.RenderPassesAndExtraBits?.Fill((short)2);
                lock (texLock) groundMeshes[key] = mesh;
                return mesh.Clone();
            }
            catch (Exception e)
            {
                capi?.Logger.Warning("[shinobiarts] Clay masks: ground mesh failed: {0}", e.Message);
                return null;
            }
        }

        /// <summary>An empty mesh (shows nothing) for a fired mask whose flat mesh is still being made.</summary>
        MeshData EmptyGroundMesh(ItemStack s, ITextureAtlasAPI atlas)
        {
            try
            {
                var raw = RawItem(ItemClayMask.StyleOf(s));
                if (raw == null || atlas == null) return null;
                capi.Tesselator.TesselateItem(raw, out var mesh, new MaskTexSource(null, new TextureAtlasPosition(), atlas.Size));
                return mesh?.Clear();
            }
            catch { return null; }
        }

        /// <summary>
        /// Off the main thread: make this mask's ground mesh on the main thread, then drop the stand-in from the
        /// display mesh cache and redraw the spot.
        /// </summary>
        void QueueGroundRefresh(BlockEntity be, ItemStack s)
        {
            string key = GroundKey(s);
            if (be?.Pos == null || key == null) return;
            string id = be.Pos + key;
            lock (texLock) if (!groundRefresh.Add(id)) return;
            capi.Event.EnqueueMainThreadTask(() =>
            {
                lock (texLock) groundRefresh.Remove(id);
                try
                {
                    if (GroundMesh(s, capi.BlockTextureAtlas) == null) return;
                    if (displayMeshCache?.GetValue(be) is Dictionary<string, MeshData> cache)
                        foreach (var k in cache.Keys.Where(k => k.EndsWith(key)).ToList()) cache.Remove(k);
                    displayUpdate?.Invoke(be, null);
                    be.MarkDirty(true);
                }
                catch { }
            }, "shinobiarts-claymask-ground");
        }

        public static void MeshCacheKeyPostfix(object[] __args, ref string __result)
        {
            try
            {
                string key = GroundKey((__args?[0] as ItemSlot)?.Itemstack);
                if (key != null) __result += key;
            }
            catch { }
        }

        /// <summary>Raw masks with eye holes (no wearable behavior: vanilla tesselates them in getDefaultMesh).</summary>
        public static void DefaultMeshPostfix(object __instance, object[] __args, ref MeshData __result)
        {
            try
            {
                var me = clientInstance;
                var s = __args?[0] as ItemStack;
                if (me == null || !ItemClayMask.IsMask(s) || ItemClayMask.IsFired(s) || GroundKey(s) == null) return;
                var mesh = me.GroundMesh(s, me.capi.BlockTextureAtlas);
                if (mesh == null)
                {
                    // not made yet: show the plain raw mesh now, redraw with holes once made
                    if (Environment.CurrentManagedThreadId != me.mainThreadId) me.QueueGroundRefresh(__instance as BlockEntity, s);
                    return;
                }
                __result = mesh;
            }
            catch { }
        }

        /// <summary>
        /// Fired masks in ground storage (also a pit kiln and beehive kiln floor): flat mesh instead of the worn
        /// shape. Elsewhere (shelves, display cases) vanilla's wearable mesh stays.
        /// </summary>
        public static bool WearableGenMeshPrefix(ItemSlot slot, ITextureAtlasAPI targetAtlas, BlockPos forBlockPos, ref MeshData __result)
        {
            try
            {
                var me = clientInstance;
                var s = slot?.Itemstack;
                if (me == null || forBlockPos == null || !ItemClayMask.IsFired(s)) return true;
                var be = me.capi.World.BlockAccessor.GetBlockEntity(forBlockPos);
                if (!IsGroundStorage(be)) return true;
                var atlas = targetAtlas ?? me.capi.BlockTextureAtlas;
                var mesh = me.GroundMesh(s, atlas);
                if (mesh == null)
                {
                    me.QueueGroundRefresh(be, s);
                    mesh = me.EmptyGroundMesh(s, atlas);
                }
                if (mesh == null) return true;
                __result = mesh;
                return false;
            }
            catch { return true; }
        }

        /// <summary>
        /// Hot items in ground storage (fresh out of a beehive kiln) are drawn by the ground storage renderer from
        /// MeshRefs (the stock item mesh). Give masks their flat mesh there too.
        /// </summary>
        public static void GroundStorageMeshPostfix(object __instance, ItemSlot slot, int index)
        {
            try
            {
                var me = clientInstance;
                var s = slot?.Itemstack;
                if (me == null || GroundKey(s) == null) return;
                if (gsMeshRefs?.GetValue(__instance) is not MultiTextureMeshRef[] refs || index < 0 || index >= refs.Length) return;
                string key = GroundKey(s);
                if (Environment.CurrentManagedThreadId == me.mainThreadId)
                {
                    var r = me.GroundMeshRef(s, key);
                    if (r != null) refs[index] = r;
                    return;
                }
                me.capi.Event.EnqueueMainThreadTask(() =>
                {
                    if (slot.Itemstack != s) return;
                    var r = me.GroundMeshRef(s, key);
                    if (r != null) refs[index] = r;
                }, "shinobiarts-claymask-groundref");
            }
            catch { }
        }

        MultiTextureMeshRef GroundMeshRef(ItemStack s, string key)
        {
            if (groundRefs.TryGetValue(key, out var r)) return r;
            var mesh = GroundMesh(s, capi.BlockTextureAtlas);
            if (mesh == null) return null;
            r = capi.Render.UploadMultiTextureMesh(mesh);
            groundRefs[key] = r;
            return r;
        }

        class MaskTexSource : ITexPositionSource
        {
            readonly ITexPositionSource inner;
            readonly TextureAtlasPosition mask;
            readonly Size2i size;   // set when the mesh goes into another atlas (then every texture is the mask)
            public MaskTexSource(ITexPositionSource inner, TextureAtlasPosition mask, Size2i otherAtlas = null) { this.inner = inner; this.mask = mask; size = otherAtlas; }
            public TextureAtlasPosition this[string textureCode] => (textureCode == "mask" || size != null) && mask != null ? mask : inner[textureCode];
            public Size2i AtlasSize => size ?? inner.AtlasSize;
        }

        // ================= clay forming: one "Faceless mask" entry + shape picker =================

        static FieldInfo beDlgField, selItemsField, selActionField;
        static MethodInfo selSetup;
        static readonly ConditionalWeakTable<object, object> filtered = new();

        void PatchClayForming()
        {
            try
            {
                var beType = AccessTools.TypeByName("Vintagestory.GameContent.BlockEntityClayForm");
                var selType = AccessTools.TypeByName("Vintagestory.GameContent.GuiDialogBlockEntityRecipeSelector");
                var open = beType == null ? null : AccessTools.Method(beType, "OpenDialog");
                beDlgField = beType == null ? null : AccessTools.Field(beType, "dlg");
                selItemsField = selType == null ? null : AccessTools.Field(selType, "skillItems");
                selActionField = selType == null ? null : AccessTools.Field(selType, "onSelectedRecipe");
                selSetup = selType == null ? null : AccessTools.Method(selType, "SetupDialog");
                if (open == null || beDlgField == null || selItemsField == null || selActionField == null || selSetup == null)
                {
                    capi.Logger.Warning("[shinobiarts] Clay masks: clay forming hooks not found; all 10 mask shapes show in the recipe list.");
                    return;
                }
                clientHarmony.Patch(open, postfix: new HarmonyMethod(typeof(ClayMaskSystem), nameof(OpenDialogPostfix)));
            }
            catch (Exception e)
            {
                capi.Logger.Error("[shinobiarts] Clay masks: could not patch clay forming: {0}", e);
            }
        }

        static string MaskStyleOfOutput(AssetLocation code)
        {
            if (code == null || code.Domain != "shinobiarts" || !code.Path.StartsWith("claymask-raw-")) return null;
            return code.Path.Substring("claymask-raw-".Length);
        }

        /// <summary>
        /// After the vanilla recipe list opens: drop the 9 other mask shapes from it, and make picking
        /// "Faceless mask" open the shape window. The chosen shape is then selected through the vanilla callback
        /// (same packet and mesh update as clicking it in the list).
        /// </summary>
        public static void OpenDialogPostfix(object __instance)
        {
            try
            {
                var me = clientInstance;
                var dlg = beDlgField?.GetValue(__instance);
                if (me == null || dlg == null || filtered.TryGetValue(dlg, out _)) return;
                filtered.Add(dlg, null);
                if (selItemsField.GetValue(dlg) is not IList items || selActionField.GetValue(dlg) is not Action<int> original) return;
                var keep = new List<object>();
                var map = new List<int>();
                var styleIndex = new Dictionary<string, int>();
                for (int i = 0; i < items.Count; i++)
                {
                    var code = (items[i] as SkillItem)?.Code;
                    string style = MaskStyleOfOutput(code);
                    if (style != null) styleIndex[style] = i;
                    if (style != null && style != "faceless") continue;
                    keep.Add(items[i]);
                    map.Add(i);
                }
                if (!styleIndex.ContainsKey("faceless") || keep.Count == items.Count) return;
                items.Clear();
                foreach (var k in keep) items.Add(k);
                Action<int> wrapped = idx =>
                {
                    int orig = idx >= 0 && idx < map.Count ? map[idx] : idx;
                    if (orig == styleIndex["faceless"]) me.OpenStylePicker(styleIndex, original, (__instance as BlockEntity)?.Pos);
                    else original(orig);
                };
                selActionField.SetValue(dlg, wrapped);
                selSetup.Invoke(dlg, null);
            }
            catch (Exception e)
            {
                clientInstance?.capi?.Logger.Warning("[shinobiarts] Clay masks: recipe list filter failed: {0}", e.Message);
            }
        }

        void OpenStylePicker(Dictionary<string, int> styleIndex, Action<int> select, BlockPos pos)
        {
            styleDialog?.TryClose();
            bool done = false;
            styleDialog = new GuiDialogMaskStyle(capi, ClayMaskData.Styles.Where(styleIndex.ContainsKey).ToList(), style =>
            {
                if (done) return;
                done = true;
                select(styleIndex.TryGetValue(style, out int i) ? i : styleIndex["faceless"]);
                // then the eye holes; closing that window forms the mask without them
                if (pos != null && ClayMaskData.Eyes.Count > 0)
                {
                    var p = pos.Copy();
                    OpenEyes(style, null, "both", null, "shinobiarts:maskeyes-ok-form", (eyes, side, ox, oy) => capi.Network.GetChannel(ChannelName).SendPacket(new ClayMaskEyesPacket
                    {
                        Mode = 1,
                        X = p.X,
                        Y = p.Y,
                        Z = p.Z,
                        Dim = p.dimension,
                        Eyes = eyes ?? "",
                        Side = side,
                        Style = style,
                        HasOffset = true,
                        OffsetX = ox,
                        OffsetY = oy,
                    }));
                }
            });
            // Closing the window without a choice keeps the plain Faceless shape (vanilla would drop the clay).
            styleDialog.OnClosed += () =>
            {
                if (done) return;
                done = true;
                select(styleIndex["faceless"]);
            };
            styleDialog.TryOpen();
        }

        // ================= eye holes =================

        GuiDialogMaskEyes eyesDialog;

        void OpenEyes(string style, string eyes, string side, (int x, int y)? offset, string confirmLang, Action<string, string, int, int> done)
        {
            eyesDialog?.TryClose();
            eyesDialog = new GuiDialogMaskEyes(capi, style, eyes, side, offset, confirmLang, done);
            eyesDialog.TryOpen();
        }

        /// <summary>Sneak + right-click a raw mask whose eye holes are not chosen yet: pick them (raw clay only).</summary>
        public void ClientOpenEyes(ItemSlot slot)
        {
            var s = slot?.Itemstack;
            if (capi == null || !ItemClayMask.IsMask(s) || ItemClayMask.IsFired(s)) return;
            if (eyesDialog != null && eyesDialog.IsOpened()) return;
            var inv = slot.Inventory;
            if (inv == null) return;
            string style = ItemClayMask.StyleOf(s);
            string invId = inv.InventoryID;
            int slotId = inv.GetSlotId(slot);
            (int x, int y)? offset = ItemClayMask.HasOffset(s) ? ItemClayMask.OffsetOf(s) : null;
            OpenEyes(style, ItemClayMask.EyesOf(s), ItemClayMask.SideOf(s), offset, "shinobiarts:maskeyes-ok-cut", (eyes, side, ox, oy) =>
                capi.Network.GetChannel(ChannelName).SendPacket(new ClayMaskEyesPacket
                {
                    Mode = 0,
                    InventoryId = invId,
                    SlotId = slotId,
                    Eyes = eyes ?? "",
                    Side = side,
                    Style = style,
                    HasOffset = true,
                    OffsetX = ox,
                    OffsetY = oy,
                }));
        }

        // ================= paint window =================

        public void ClientOpenPaint(ItemSlot slot)
        {
            if (capi == null || !ItemClayMask.IsFired(slot?.Itemstack)) return;
            string style = ItemClayMask.StyleOf(slot.Itemstack);
            if (!ClayMaskData.IsStyle(style)) return;
            if (paintDialog != null && paintDialog.IsOpened()) return;
            paintDialog = new GuiDialogPaintMask(capi, this, slot);
            paintDialog.TryOpen();
        }

        public void SubmitPaint(ItemSlot slot, string style, byte[] paint)
        {
            var inv = slot?.Inventory;
            if (inv == null) return;
            capi.Network.GetChannel(ChannelName).SendPacket(new ClayMaskPaintPacket
            {
                InventoryId = inv.InventoryID,
                SlotId = inv.GetSlotId(slot),
                Style = style,
                Paint = paint,
            });
        }
    }
}
