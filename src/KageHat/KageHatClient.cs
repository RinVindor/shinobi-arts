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
    /// Client side of the Kage hat: per-stack cone and panel textures (colour + painted symbol), the render patches
    /// that put them on worn and held hats (same hooks as the headband emblem), and the paint window.
    /// Textures are drawn on the main thread; a render call that finds one missing queues it and the gear is
    /// re-tesselated once it exists.
    /// </summary>
    public partial class KageHatSystem
    {
        ICoreClientAPI capi;
        static KageHatSystem clientInstance;
        Harmony renderHarmony;
        const string RenderHarmonyId = "shinobiarts.kagehat.render";
        int mainThreadId;
        readonly HashSet<string> registered = new();
        readonly HashSet<string> queued = new();
        readonly object texLock = new();
        readonly Dictionary<string, MultiTextureMeshRef> meshes = new();
        static MethodInfo genFullBodyMesh;
        GuiDialogPaintKageHat paintDialog;

        public static KageHatSystem Client => clientInstance;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            wearCapi = api;
            clientInstance = this;
            mainThreadId = Environment.CurrentManagedThreadId;
            api.Network.GetChannel(ChannelName).SetMessageHandler<KageHatOpenPaintPacket>(OnOpenPaint);
            PatchRender();
        }

        void DisposeClient()
        {
            renderHarmony?.UnpatchAll(RenderHarmonyId);
            renderHarmony = null;
            foreach (var m in meshes.Values) m?.Dispose();
            meshes.Clear();
            if (clientInstance == this) { clientInstance = null; wearCapi = null; }
        }

        void PatchRender()
        {
            try
            {
                renderHarmony = new Harmony(RenderHarmonyId);
                var collect = typeof(AttributeAttachableToEntity).GetMethod("CollectTextures", BindingFlags.Public | BindingFlags.Instance);
                if (collect != null) renderHarmony.Patch(collect, postfix: new HarmonyMethod(typeof(KageHatSystem), nameof(CollectTexturesPostfix)));
                foreach (var m in typeof(AttributeAttachableToEntity).GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (m.Name != "GetAttachedTextures" || m.ReturnType != typeof(IDictionary<string, CompositeTexture>)) continue;
                    var ps = m.GetParameters();
                    if (ps.Length == 0 || ps[0].ParameterType != typeof(ItemStack)) continue;
                    renderHarmony.Patch(m, postfix: new HarmonyMethod(typeof(KageHatSystem), nameof(AttachedTexturesPostfix)));
                }
                var wa = AccessTools.TypeByName("Vintagestory.GameContent.CollectibleBehaviorWearableAttachment");
                var render = wa?.GetMethod("OnBeforeRender", BindingFlags.Public | BindingFlags.Instance);
                genFullBodyMesh = wa?.GetMethod("genFullBodyMesh", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (render != null && genFullBodyMesh != null) renderHarmony.Patch(render, postfix: new HarmonyMethod(typeof(KageHatSystem), nameof(OnBeforeRenderPostfix)));
                else capi.Logger.Warning("[shinobiarts] Kage hat: wearable render hook not found; held hats show the default colour.");
            }
            catch (Exception e)
            {
                capi.Logger.Error("[shinobiarts] Kage hat: could not patch rendering: {0}", e);
            }
        }

        // ---------- textures ----------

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

        static string ConeName(string color) => "kagehat/cone-" + color;
        static string PanelName(string color, byte[] mask) => "kagehat/panel-" + color + "-" + KageHatArt.MaskKey(mask);

        /// <summary>Texture names for a hat stack, or false if they are not drawn yet (then they are queued).</summary>
        bool TexturesFor(ItemStack s, out AssetLocation cone, out AssetLocation panel)
        {
            string color = ItemKageHat.ColorOf(s);
            var mask = ItemKageHat.MaskOf(s);
            string cn = ConeName(color), pn = PanelName(color, mask);
            cone = new AssetLocation("shinobiarts", cn);
            panel = new AssetLocation("shinobiarts", pn);
            bool ready;
            lock (texLock) ready = registered.Contains(cn) && registered.Contains(pn);
            if (ready) return true;
            if (Environment.CurrentManagedThreadId == mainThreadId)
            {
                Register(cn, () => KageHatArt.ComposeCone(color));
                Register(pn, () => KageHatArt.ComposePanel(color, mask));
                lock (texLock) return registered.Contains(cn) && registered.Contains(pn);
            }
            bool enqueue;
            lock (texLock) enqueue = queued.Add(pn);
            if (enqueue)
            {
                capi.Event.EnqueueMainThreadTask(() =>
                {
                    Register(cn, () => KageHatArt.ComposeCone(color));
                    Register(pn, () => KageHatArt.ComposePanel(color, mask));
                    foreach (var p in capi.World.AllOnlinePlayers) p.Entity?.MarkShapeModified();
                }, "shinobiarts-kagehat-tex");
            }
            return false;
        }

        void Register(string name, Func<int[]> draw)
        {
            lock (texLock) if (registered.Contains(name)) return;
            byte[] png;
            try { png = Emblem.EncodePng(draw(), KageHatArt.FaceW, KageHatArt.FaceH); }
            catch (Exception e) { capi.Logger.Warning("[shinobiarts] Kage hat texture failed: {0}", e.Message); return; }
            var loc = new AssetLocation("shinobiarts", name);
            var fileLoc = new AssetLocation("shinobiarts", "textures/" + name + ".png");
            try
            {
                if (assetCtor != null && capi.Assets.TryGet(fileLoc, false) == null)
                    capi.Assets.Add(fileLoc, (IAsset)assetCtor.Invoke(new object[] { png, fileLoc, null }));
            }
            catch (Exception e) { capi.Logger.Warning("[shinobiarts] Kage hat: could not register texture asset: {0}", e.Message); }
            IBitmap Make() => capi.Render.BitmapCreateFromPng(png);
            try
            {
                capi.EntityTextureAtlas.GetOrInsertTexture(loc, out _, out _, Make);
                capi.ItemTextureAtlas.GetOrInsertTexture(loc, out _, out _, Make);
            }
            catch (Exception e) { capi.Logger.Warning("[shinobiarts] Kage hat: could not add texture to atlas: {0}", e.Message); }
            lock (texLock) registered.Add(name);
        }

        // ---------- render patches ----------

        public static void CollectTexturesPostfix(ItemStack stack, Shape gearShape)
        {
            try
            {
                var me = clientInstance;
                if (me == null || gearShape == null || !ItemKageHat.IsKageHat(stack)) return;
                if (!me.TexturesFor(stack, out var cone, out var panel)) return;
                gearShape.Textures ??= new Dictionary<string, AssetLocation>();
                gearShape.Textures["kagecone"] = cone;
                gearShape.Textures["kagepanel"] = panel;
            }
            catch { }
        }

        public static void AttachedTexturesPostfix(ItemStack stack, ref IDictionary<string, CompositeTexture> __result)
        {
            try
            {
                var me = clientInstance;
                if (me == null || __result == null || !ItemKageHat.IsKageHat(stack)) return;
                if (!__result.ContainsKey("kagecone") && !__result.ContainsKey("kagepanel")) return;
                if (!me.TexturesFor(stack, out var cone, out var panel)) return;
                var copy = new Dictionary<string, CompositeTexture>(__result);
                copy["kagecone"] = new CompositeTexture(cone);
                copy["kagepanel"] = new CompositeTexture(panel);
                __result = copy;
            }
            catch { }
        }

        public static void OnBeforeRenderPostfix(object __instance, ICoreClientAPI capi, ItemStack itemstack, ref ItemRenderInfo renderinfo)
        {
            try
            {
                var me = clientInstance;
                if (me == null || renderinfo == null || !ItemKageHat.IsKageHat(itemstack)) return;
                if (!me.TexturesFor(itemstack, out var cone, out var panel)) return;
                string key = cone + "|" + panel;
                if (!me.meshes.TryGetValue(key, out var mref))
                {
                    capi.ItemTextureAtlas.GetOrInsertTexture(cone, out _, out var conePos);
                    capi.ItemTextureAtlas.GetOrInsertTexture(panel, out _, out var panelPos);
                    var src = new HatTexSource(capi.Tesselator.GetTextureSource(itemstack.Item), conePos, panelPos);
                    var mesh = genFullBodyMesh.Invoke(__instance, new object[] { capi, itemstack, src }) as MeshData;
                    mref = mesh == null ? null : capi.Render.UploadMultiTextureMesh(mesh);
                    me.meshes[key] = mref;
                }
                if (mref != null) renderinfo.ModelRef = mref;
            }
            catch (Exception e)
            {
                capi?.Logger.Warning("[shinobiarts] Kage hat: held render failed: {0}", e.Message);
            }
        }

        class HatTexSource : ITexPositionSource
        {
            readonly ITexPositionSource inner;
            readonly TextureAtlasPosition cone, panel;
            public HatTexSource(ITexPositionSource inner, TextureAtlasPosition cone, TextureAtlasPosition panel) { this.inner = inner; this.cone = cone; this.panel = panel; }
            public TextureAtlasPosition this[string textureCode] =>
                textureCode == "kagecone" && cone != null ? cone :
                textureCode == "kagepanel" && panel != null ? panel : inner[textureCode];
            public Size2i AtlasSize => inner.AtlasSize;
        }

        // ---------- paint window ----------

        void OnOpenPaint(KageHatOpenPaintPacket pk)
        {
            paintDialog?.TryClose();
            paintDialog = new GuiDialogPaintKageHat(capi, this, pk);
            paintDialog.TryOpen();
        }

        public void SubmitPaint(byte[] mask)
        {
            capi.Network.GetChannel(ChannelName).SendPacket(new KageHatPaintSubmitPacket { Mask = mask });
        }
    }
}
