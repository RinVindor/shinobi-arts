using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Client side of village headbands: emblem textures, the render patches that put them on worn and held headbands,
    /// the Issuer-only verdict for info boxes, and the carving window.
    ///
    /// How the emblem reaches the screen (same in 1.22.7 and 1.23):
    /// - Each emblem is drawn into a copy of plate-plain.png and registered as an in-memory asset
    ///   (shinobiarts:textures/emblem/....png), and inserted into the texture atlases by that name.
    /// - Worn: postfix on AttributeAttachableToEntity.CollectTextures points the gear shape's "plate" texture at it.
    /// - Held, inventory, ground: postfix on CollectibleBehaviorWearableAttachment.OnBeforeRender swaps in a mesh
    ///   tesselated with the emblem plate (cached per emblem).
    /// </summary>
    public partial class HeadbandSystem
    {
        ICoreClientAPI capi;
        IClientNetworkChannel clientChannel;
        static HeadbandSystem clientInstance;
        Harmony harmony;
        const string HarmonyId = "shinobiarts.headbands";

        readonly Dictionary<string, byte[]> clientMasks = new();     // "v:rev"
        readonly Dictionary<int, string> clientNames = new();
        readonly Dictionary<int, int> clientCurrent = new();
        public float ClientStrikeSeconds = 1.5f;
        IssuerViewPacket view = new();
        Dictionary<string, string> viewSerials = new();
        HashSet<string> viewRevoked = new();

        int[] plainPixels; int plainW, plainH;
        readonly HashSet<string> registered = new();
        readonly Dictionary<string, MultiTextureMeshRef> meshes = new();
        GuiDialogCarveEmblem carveDialog;

        public static HeadbandSystem Client => clientInstance;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            clientInstance = this;
            clientChannel = api.Network.GetChannel(ChannelName);
            clientChannel.SetMessageHandler<EmblemSyncPacket>(OnEmblemSync);
            clientChannel.SetMessageHandler<IssuerViewPacket>(OnIssuerView);
            clientChannel.SetMessageHandler<OpenCarvePacket>(OnOpenCarve);
            clientMasks[EmblemKey(Emblem.TestVillageId, 1)] = Emblem.TestPattern();
            clientNames[Emblem.TestVillageId] = "the test emblem";
            ApplyPatches();
        }

        public override void Dispose()
        {
            harmony?.UnpatchAll(HarmonyId);
            harmony = null;
            foreach (var m in meshes.Values) m?.Dispose();
            meshes.Clear();
            if (clientInstance == this) clientInstance = null;
            base.Dispose();
        }

        void ApplyPatches()
        {
            try
            {
                harmony = new Harmony(HarmonyId);
                var collect = typeof(AttributeAttachableToEntity).GetMethod("CollectTextures", BindingFlags.Public | BindingFlags.Instance);
                if (collect != null) harmony.Patch(collect, postfix: new HarmonyMethod(typeof(HeadbandSystem), nameof(CollectTexturesPostfix)));
                else capi.Logger.Warning("[shinobiarts] Headbands: AttributeAttachableToEntity.CollectTextures not found; worn emblems will show a plain plate.");

                // 1.23: the entity gear code also asks GetAttachedTextures (falls back to the item's own textures)
                // and writes those over the shape textures after step-parenting, so swap the plate there too.
                foreach (var m in typeof(AttributeAttachableToEntity).GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (m.Name != "GetAttachedTextures" || m.ReturnType != typeof(IDictionary<string, CompositeTexture>)) continue;
                    var ps = m.GetParameters();
                    if (ps.Length == 0 || ps[0].ParameterType != typeof(ItemStack)) continue;
                    harmony.Patch(m, postfix: new HarmonyMethod(typeof(HeadbandSystem), nameof(AttachedTexturesPostfix)));
                }

                var wa = AccessTools.TypeByName("Vintagestory.GameContent.CollectibleBehaviorWearableAttachment");
                var render = wa?.GetMethod("OnBeforeRender", BindingFlags.Public | BindingFlags.Instance);
                genFullBodyMesh = wa?.GetMethod("genFullBodyMesh", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (render != null && genFullBodyMesh != null) harmony.Patch(render, postfix: new HarmonyMethod(typeof(HeadbandSystem), nameof(OnBeforeRenderPostfix)));
                else capi.Logger.Warning("[shinobiarts] Headbands: wearable render hook not found; held emblems will show a plain plate.");
            }
            catch (Exception e)
            {
                capi.Logger.Error("[shinobiarts] Headbands: could not patch emblem rendering: {0}", e);
            }
        }

        static MethodInfo genFullBodyMesh;

        // ---------- sync ----------

        void OnEmblemSync(EmblemSyncPacket pk)
        {
            ClientStrikeSeconds = pk.StrikeSeconds;
            foreach (var e in pk.Entries ?? new List<EmblemEntry>())
            {
                if (!Emblem.Valid(e.Mask)) continue;
                clientMasks[EmblemKey(e.VillageId, e.Rev)] = e.Mask;
                clientNames[e.VillageId] = e.VillageName;
                if (e.Current) clientCurrent[e.VillageId] = e.Rev;
            }
            // Build the emblem textures here, on the main thread; render code later only looks them up.
            foreach (var key in clientMasks.Keys.ToList())
            {
                var parts = key.Split(':');
                if (parts.Length != 2 || !int.TryParse(parts[0], out int v) || !int.TryParse(parts[1], out int r)) continue;
                PlateTexture(v, r, false);
                PlateTexture(v, r, true);
            }
            // Re-tesselate worn gear so plates that drew before the emblem arrived pick it up.
            foreach (var p in capi.World.AllOnlinePlayers) p.Entity?.MarkShapeModified();
        }

        void OnIssuerView(IssuerViewPacket pk)
        {
            view = pk ?? new IssuerViewPacket();
            viewSerials = new Dictionary<string, string>();
            for (int i = 0; i < view.Serials.Count; i++) viewSerials[view.Serials[i]] = i < view.SerialInfo.Count ? view.SerialInfo[i] : "";
            viewRevoked = new HashSet<string>(view.Revoked ?? new List<string>());
        }

        public bool KnowsEmblem(int villageId, int rev) => clientMasks.ContainsKey(EmblemKey(villageId, rev));

        public byte[] MaskFor(int villageId, int rev) => clientMasks.TryGetValue(EmblemKey(villageId, rev), out var m) ? m : null;

        public string NameOf(int villageId) => clientNames.TryGetValue(villageId, out var n) ? n : null;

        /// <summary>Other villages' current emblems, for the carving window's similarity check.</summary>
        public IEnumerable<(string name, byte[] mask)> OtherCurrentEmblems(int exceptVillage)
        {
            foreach (var kv in clientCurrent)
            {
                if (kv.Key == exceptVillage || kv.Key == Emblem.TestVillageId) continue;
                var m = MaskFor(kv.Key, kv.Value);
                if (m != null) yield return (NameOf(kv.Key) ?? "another village", m);
            }
        }

        /// <summary>Info box line only a Kage, Advisor or Issuer of the emblem's village sees; null for everyone else.</summary>
        public string ClientVerdict(ItemStack s)
        {
            if (view == null || view.VillageId == 0 || !TryGetEmblem(s, out int vid, out _) || vid != view.VillageId) return null;
            if (IsDie(s.Collectible))
            {
                if (s.Collectible.Variant?["state"] != "bound") return null;
                int no = s.Attributes.GetInt(AttrDieNo);
                if (no > 0 && view.Dies.Contains(no)) return $"<font color=\"#88cc88\">Issuer's check: genuine die #{no}</font>";
                if (no > 0 && view.RevokedDies.Contains(no)) return $"<font color=\"#ffaa55\">Issuer's check: die #{no} was revoked</font>";
                return "<font color=\"#ff6666\">Issuer's check: forged die</font>";
            }
            string serial = s.Attributes.GetString(AttrSerial);
            if (serial == null) return "<font color=\"#cccc88\">Issuer's check: unregistered</font>";
            if (viewRevoked.Contains(serial)) return "<font color=\"#ffaa55\">Issuer's check: revoked</font>";
            if (viewSerials.TryGetValue(serial, out var info))
            {
                var parts = info.Split('|');
                string who = parts.Length > 0 ? parts[0] : "?";
                string die = parts.Length > 1 ? parts[1] : "?";
                string when = parts.Length > 2 && long.TryParse(parts[2], out long t) ? new DateTime(t, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd") : "";
                return $"<font color=\"#88cc88\">Issuer's check: genuine. Stamped by {who}{(die != "0" ? ", die #" + die : "")}{(when != "" ? ", " + when : "")}</font>";
            }
            return "<font color=\"#ff6666\">Issuer's check: FORGERY</font>";
        }

        // ---------- textures ----------

        bool LoadPlain()
        {
            if (plainPixels != null) return true;
            try
            {
                var asset = capi.Assets.TryGet(new AssetLocation("shinobiarts", "textures/item/gear/plate-plain.png"));
                var bmp = asset?.ToBitmap(capi);
                if (bmp == null) return false;
                plainPixels = bmp.Pixels; plainW = bmp.Width; plainH = bmp.Height;
                return plainPixels != null && plainPixels.Length == plainW * plainH;
            }
            catch (Exception e)
            {
                capi.Logger.Warning("[shinobiarts] Headbands: could not read plate-plain.png: {0}", e.Message);
                return false;
            }
        }

        /// <summary>Plate pixels with this emblem carved in (ARGB), for the carving preview.</summary>
        public int[] PreviewPlate(byte[] mask, bool slashed, out int w, out int h)
        {
            w = plainW; h = plainH;
            if (!LoadPlain()) return null;
            w = plainW; h = plainH;
            return Emblem.ComposePlate(plainPixels, plainW, plainH, mask, slashed);
        }

        public int[] PlainPixels(out int w, out int h)
        {
            LoadPlain();
            w = plainW; h = plainH;
            return plainPixels;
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

        /// <summary>Texture location of an emblem plate (registered on first use), or null if the emblem is unknown here.</summary>
        public AssetLocation PlateTexture(int villageId, int rev, bool slashed)
        {
            var mask = MaskFor(villageId, rev);
            if (mask == null) return null;
            string name = $"emblem/v{(villageId < 0 ? "m" + (-villageId) : villageId.ToString())}r{rev}{(slashed ? "s" : "")}";
            var loc = new AssetLocation("shinobiarts", name);
            if (registered.Contains(name)) return loc;
            if (!LoadPlain()) return null;
            byte[] png;
            try { png = Emblem.EncodePng(Emblem.ComposePlate(plainPixels, plainW, plainH, mask, slashed), plainW, plainH); }
            catch (Exception e) { capi.Logger.Warning("[shinobiarts] Headbands: emblem texture failed: {0}", e.Message); return null; }

            var fileLoc = new AssetLocation("shinobiarts", "textures/" + name + ".png");
            try
            {
                if (assetCtor != null && capi.Assets.TryGet(fileLoc, false) == null)
                    capi.Assets.Add(fileLoc, (IAsset)assetCtor.Invoke(new object[] { png, fileLoc, null }));
            }
            catch (Exception e) { capi.Logger.Warning("[shinobiarts] Headbands: could not register emblem asset: {0}", e.Message); }

            // Also insert it into the atlases by name, so lookups find it even if the asset could not be added.
            IBitmap Make() => capi.Render.BitmapCreateFromPng(png);
            try
            {
                capi.EntityTextureAtlas.GetOrInsertTexture(loc, out _, out _, Make);
                capi.ItemTextureAtlas.GetOrInsertTexture(loc, out _, out _, Make);
                capi.BlockTextureAtlas.GetOrInsertTexture(loc, out _, out _, Make);
            }
            catch (Exception e) { capi.Logger.Warning("[shinobiarts] Headbands: could not add emblem to atlas: {0}", e.Message); }
            registered.Add(name);
            return loc;
        }

        /// <summary>Emblem plate texture for a stamped headband stack, or null (plain plate).</summary>
        public AssetLocation PlateTextureFor(ItemStack s)
        {
            if (!IsStampedHeadband(s) || !TryGetEmblem(s, out int v, out int r)) return null;
            return PlateTexture(v, r, SymbolOf(s.Collectible) == "slashed");
        }

        // ---------- render patches ----------

        public static void CollectTexturesPostfix(ItemStack stack, Shape gearShape)
        {
            try
            {
                var me = clientInstance;
                if (me == null || gearShape == null || !IsStampedHeadband(stack)) return;
                var loc = me.PlateTextureFor(stack);
                if (loc == null) return;
                gearShape.Textures ??= new Dictionary<string, AssetLocation>();
                gearShape.Textures["plate"] = loc;
            }
            catch { }
        }

        public static void AttachedTexturesPostfix(ItemStack stack, ref IDictionary<string, CompositeTexture> __result)
        {
            try
            {
                var me = clientInstance;
                if (me == null || __result == null || !IsStampedHeadband(stack) || !__result.ContainsKey("plate")) return;
                var loc = me.PlateTextureFor(stack);
                if (loc == null) return;
                // Copy: the fallback result is the item's own texture dictionary.
                var copy = new Dictionary<string, CompositeTexture>(__result);
                copy["plate"] = new CompositeTexture(loc);
                __result = copy;
            }
            catch { }
        }

        public static void OnBeforeRenderPostfix(object __instance, ICoreClientAPI capi, ItemStack itemstack, ref ItemRenderInfo renderinfo)
        {
            try
            {
                var me = clientInstance;
                if (me == null || renderinfo == null || !IsStampedHeadband(itemstack)) return;
                var loc = me.PlateTextureFor(itemstack);
                if (loc == null) return;
                string key = itemstack.Collectible.Code + "|" + loc;
                if (!me.meshes.TryGetValue(key, out var mref))
                {
                    capi.ItemTextureAtlas.GetOrInsertTexture(loc, out _, out var platePos);
                    var src = new PlateTexSource(capi.Tesselator.GetTextureSource(itemstack.Item), platePos);
                    var mesh = genFullBodyMesh.Invoke(__instance, new object[] { capi, itemstack, src }) as MeshData;
                    mref = mesh == null ? null : capi.Render.UploadMultiTextureMesh(mesh);
                    me.meshes[key] = mref;
                }
                if (mref != null) renderinfo.ModelRef = mref;
            }
            catch (Exception e)
            {
                capi?.Logger.Warning("[shinobiarts] Headbands: held emblem render failed: {0}", e.Message);
            }
        }

        class PlateTexSource : ITexPositionSource
        {
            readonly ITexPositionSource inner;
            readonly TextureAtlasPosition plate;
            public PlateTexSource(ITexPositionSource inner, TextureAtlasPosition plate) { this.inner = inner; this.plate = plate; }
            public TextureAtlasPosition this[string textureCode] => textureCode == "plate" && plate != null ? plate : inner[textureCode];
            public Size2i AtlasSize => inner.AtlasSize;
        }

        // ---------- carving ----------

        void OnOpenCarve(OpenCarvePacket pk)
        {
            carveDialog?.TryClose();
            carveDialog = new GuiDialogCarveEmblem(capi, this, pk);
            carveDialog.TryOpen();
        }

        public void SubmitCarve(OpenCarvePacket pk, byte[] mask)
        {
            clientChannel.SendPacket(new CarveSubmitPacket { X = pk.X, Y = pk.Y, Z = pk.Z, Mask = mask });
        }
    }
}
