using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Client: while a player has a doujutsu on (a vision with an EyeTexture, e.g. Byakugan),
    /// their eyes take on its look for everyone who can see them. The model's own square eyes
    /// are kept; only their pixels are recoloured, by drawing the vision's eye texture over the
    /// player's skin each time the game rebuilds it.
    ///
    /// <see cref="EntityBehaviorDoujutsuFace"/> adds what the skin can't hold: the Sharingan's
    /// tomoe (1 to 3 by mastery) and the Byakugan's veins around the eyes.
    ///
    /// Checked twice a second. The skin is rebuilt only when a player's doujutsu turns on or
    /// off, and the model only when the tomoe or veins change; nothing runs per frame.
    /// </summary>
    public class DoujutsuEyes : ModSystem
    {
        class Tracked
        {
            public Entity Entity;
            public EntityBehaviorTexturedClothing Clothing;
            public System.Action<LoadedTexture, TextureAtlasPosition, int> Handler;
            public string Shown;
            public EntityBehaviorDoujutsuFace Face;
        }

        static ShinobiConfig cfg;
        ICoreClientAPI capi;
        readonly Dictionary<long, Tracked> tracked = new();
        readonly Dictionary<string, LoadedTexture> textures = new();

        public override double ExecuteOrder() => 0.09;
        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void Start(ICoreAPI api)
        {
            cfg = api.ModLoader.GetModSystem<ChakraSystem>().Config;
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Event.RegisterGameTickListener(Tick, 500);
            api.Event.LeaveWorld += Clear;
        }

        readonly List<EntityShadowClone> clonesNow = new();

        void Tick(float dt)
        {
            var seen = new HashSet<long>();
            foreach (var p in capi.World.AllOnlinePlayers)
            {
                var e = p?.Entity;
                if (e == null) continue;
                seen.Add(e.EntityId);
                var mode = e.Alive ? VisionJutsu.Active(e) : null;
                int tier = mode == null ? 0 : ProficiencySystem.GetTier(e, mode.Code);
                Show(e, mode, tier);
            }

            // Clones show the eyes their caster had on when they appeared.
            clonesNow.Clear();
            lock (EntityShadowClone.ClientClones) clonesNow.AddRange(EntityShadowClone.ClientClones);
            foreach (var c in clonesNow)
            {
                if (c == null || !c.Alive) continue;
                seen.Add(c.EntityId);
                string code = c.WatchedAttributes.GetString(EntityShadowClone.EyeAttr);
                var mode = string.IsNullOrEmpty(code) ? null : VisionJutsu.Get(code);
                Show(c, mode, c.WatchedAttributes.GetInt(EntityShadowClone.EyeTierAttr));
            }

            // Players who left or went out of range.
            List<long> gone = null;
            foreach (var kv in tracked) if (!seen.Contains(kv.Key)) (gone ??= new()).Add(kv.Key);
            if (gone != null) foreach (var id in gone) { Untrack(tracked[id]); tracked.Remove(id); }
        }

        /// <summary>Puts the eye look of `mode` (null = none) at mastery `tier` on a player or clone, redrawing only on change.</summary>
        void Show(Entity e, VisionMode mode, int tier)
        {
            string want = cfg.DoujutsuEyes ? mode?.EyeTexture : null;

            if (tracked.TryGetValue(e.EntityId, out var t) && t.Entity != e)
            {
                Untrack(t); // same id, new entity (relog): hook the new one
                tracked.Remove(e.EntityId);
                t = null;
            }
            if (t == null)
            {
                if (want == null) return; // nothing to show, no need to hook
                t = Track(e);
                if (t == null) return;
            }

            if (t.Shown != want)
            {
                t.Shown = want;
                try { t.Clothing.reloadSkin(); }
                catch (System.Exception ex) { capi.Logger.Warning("[shinobiarts] Could not redraw eyes: {0}", ex.Message); }
            }

            string active = want != null ? mode.Code : null;
            int tomoe = active == VisionJutsu.Sharingan ? EntityBehaviorDoujutsuFace.TomoeForTier(tier) : 0;
            bool veins = active == VisionJutsu.Byakugan;
            if (t.Face.Tomoe != tomoe || t.Face.Veins != veins)
            {
                t.Face.Tomoe = tomoe;
                t.Face.Veins = veins;
                e.MarkShapeModified();
            }
        }

        Tracked Track(Entity e)
        {
            var clothing = e.GetBehavior<EntityBehaviorTexturedClothing>();
            if (clothing == null) return null;
            var t = new Tracked { Entity = e, Clothing = clothing, Face = new EntityBehaviorDoujutsuFace(e) };
            // Last in the list, so the face (added by the skin behaviour) is already on the model.
            e.AddBehavior(t.Face);
            // Added after the game's own skin parts (eye colour included), so ours draws on top.
            t.Handler = (atlas, pos, subId) => Draw(t, pos);
            clothing.OnReloadSkin += t.Handler;
            tracked[e.EntityId] = t;
            return t;
        }

        static void Untrack(Tracked t)
        {
            if (t?.Clothing != null && t.Handler != null) t.Clothing.OnReloadSkin -= t.Handler;
            if (t?.Face != null) t.Entity.RemoveBehavior(t.Face);
        }

        void Draw(Tracked t, TextureAtlasPosition pos)
        {
            if (t.Shown == null || pos == null) return;
            var tex = Texture(t.Shown);
            if (tex == null || tex.TextureId == 0) return;
            var size = capi.EntityTextureAtlas.Size;
            capi.EntityTextureAtlas.RenderTextureIntoAtlas(pos.atlasTextureId, tex, 0, 0, tex.Width, tex.Height,
                pos.x1 * size.Width, pos.y1 * size.Height, 0.005f);
        }

        LoadedTexture Texture(string path)
        {
            if (textures.TryGetValue(path, out var tex)) return tex;
            tex = new LoadedTexture(capi);
            try { capi.Render.GetOrLoadTexture(new AssetLocation(path), ref tex); }
            catch (System.Exception ex) { capi.Logger.Warning("[shinobiarts] Eye texture {0} failed to load: {1}", path, ex.Message); }
            textures[path] = tex;
            return tex;
        }

        void Clear()
        {
            foreach (var t in tracked.Values) Untrack(t);
            tracked.Clear();
            textures.Clear(); // the game owns and caches loaded textures
        }

        public override void Dispose() => Clear();
    }
}
