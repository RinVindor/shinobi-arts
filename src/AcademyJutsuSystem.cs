using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// The academy jutsu that react to being attacked (server):
    ///  - Kawarimi no Jutsu: once primed, the next hit is cancelled; you vanish in smoke,
    ///    reappear several blocks away, and a log falls where you stood.
    ///  - Bunshin no Jutsu: illusory clones copy your movements around you. While they're
    ///    up, an attack on you may strike a clone instead (it vanishes in smoke).
    /// </summary>
    public class AcademyJutsuSystem : ModSystem
    {
        ICoreServerAPI sapi;
        ShinobiConfig Config => sapi.ModLoader.GetModSystem<ChakraSystem>().Config;
        ProficiencySystem prof;

        /// <summary>Kawarimi primed until this time (ms), per player entity id.</summary>
        readonly Dictionary<long, long> primedUntil = new();
        /// <summary>WatchedAttribute: true while Kawarimi is primed (lights the hotbar slot).</summary>
        public const string PrimedAttrKey = "shinobiarts:kawarimiprimed";
        /// <summary>Living clones per caster entity id.</summary>
        readonly Dictionary<long, List<EntityShadowClone>> clones = new();
        readonly System.Runtime.CompilerServices.ConditionalWeakTable<EntityPlayer, object> hooked = new(); // by entity object: a relogged player is a new entity with the same id
        static readonly Random rand = new();

        public override bool ShouldLoad(EnumAppSide forSide) => true;

        HarmonyLib.Harmony cloneGearHarmony;

        public override void Start(ICoreAPI api)
        {
            api.RegisterEntity(EntityShadowClone.ClassName, typeof(EntityShadowClone));
            api.RegisterEntityBehaviorClass(EntityBehaviorCloneGear.Code, typeof(EntityBehaviorCloneGear));
            api.RegisterEntityBehaviorClass(EntityBehaviorCloneNameTag.Code, typeof(EntityBehaviorCloneNameTag));

            // Clones borrow the caster's gear for drawing only: never let the container code
            // load into (or save from) the caster's inventory through a clone.
            var h = cloneGearHarmony = new HarmonyLib.Harmony("shinobiarts.clonegear." + api.Side);
            var skip = new HarmonyLib.HarmonyMethod(typeof(EntityBehaviorCloneGear), nameof(EntityBehaviorCloneGear.SkipForClones));
            foreach (var name in new[] { "loadInv", "storeInv" })
            {
                var m = HarmonyLib.AccessTools.Method(typeof(EntityBehaviorContainer), name);
                if (m != null) h.Patch(m, prefix: skip);
            }
        }

        public override void Dispose()
        {
            // Leaving a world and joining another used to stack a second copy of these patches.
            cloneGearHarmony?.UnpatchAll(cloneGearHarmony.Id);
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            prof = api.ModLoader.GetModSystem<ProficiencySystem>();
            api.Event.PlayerNowPlaying += p => Hook(p.Entity);
            api.Event.PlayerRespawn += p => Hook(p.Entity);
            api.Event.PlayerDisconnect += p => DismissClones(p.Entity, false);
            api.Event.PlayerDeath += (p, ds) => DismissClones(p.Entity, true);
            api.Event.RegisterGameTickListener(_ => ExpirePrimed(), 500);
        }

        /// <summary>Clears the primed flag once a Body Replacement window runs out unused.</summary>
        void ExpirePrimed()
        {
            if (primedUntil.Count == 0) return;
            long now = sapi.World.ElapsedMilliseconds;
            foreach (var kv in primedUntil.Where(kv => kv.Value < now).ToList())
            {
                primedUntil.Remove(kv.Key);
                SetPrimedFlag(kv.Key, false);
            }
        }

        void SetPrimedFlag(long entityId, bool on)
        {
            var ent = sapi.World.GetEntityById(entityId);
            if (ent != null && ent.WatchedAttributes.GetBool(PrimedAttrKey) != on) ent.WatchedAttributes.SetBool(PrimedAttrKey, on);
        }

        void Hook(EntityPlayer e)
        {
            if (e == null) return;
            // The flag is saved with the player but the priming isn't: clear a stale one on join.
            if (!primedUntil.ContainsKey(e.EntityId) && e.WatchedAttributes.GetBool(PrimedAttrKey)) e.WatchedAttributes.SetBool(PrimedAttrKey, false);
            if (hooked.TryGetValue(e, out _)) return;
            var health = e.GetBehavior<EntityBehaviorHealth>();
            if (health == null) return;
            health.onDamaged += (dmg, src) => OnPlayerDamaged(e, dmg, src);
            hooked.Add(e, HookedMark);
        }
        static readonly object HookedMark = new();

        /// <summary>Damage that a ninja trick can dodge: attacks and projectiles, not hunger, falls, drowning.</summary>
        static bool IsDodgeable(DamageSource src)
            => src != null && (src.SourceEntity != null || src.CauseEntity != null)
               && src.Type != EnumDamageType.Heal && src.Type != EnumDamageType.Hunger && src.Type != EnumDamageType.Suffocation;

        float OnPlayerDamaged(EntityPlayer e, float dmg, DamageSource src)
        {
            if (dmg <= 0 || !IsDodgeable(src)) return dmg;
            long now = sapi.World.ElapsedMilliseconds;

            // Body Replacement takes priority.
            if (primedUntil.TryGetValue(e.EntityId, out long until) && now <= until)
            {
                primedUntil.Remove(e.EntityId);
                e.WatchedAttributes.SetBool(PrimedAttrKey, false);
                Substitute(e, src);
                return 0;
            }

            // Clones: the attacker can't tell you apart.
            if (clones.TryGetValue(e.EntityId, out var list))
            {
                list.RemoveAll(c => c == null || !c.Alive);
                if (list.Count > 0 && rand.NextDouble() < list.Count / (list.Count + 1.0))
                {
                    var c = list[rand.Next(list.Count)];
                    c.Poof();
                    return 0;
                }
            }
            return dmg;
        }

        // ---------------- Kawarimi ----------------

        public bool PrimeSubstitution(IServerPlayer player)
        {
            var e = player.Entity;
            int tier = ProficiencySystem.GetTier(e, AbilitySystem.Kawarimi);
            float window = JutsuMods.KawarimiWindow(Config, e, tier);
            primedUntil[e.EntityId] = sapi.World.ElapsedMilliseconds + (long)(window * 1000);
            // No chat line; the hotbar slot is gold while the substitution is primed.
            e.WatchedAttributes.SetBool(PrimedAttrKey, true);
            return true;
        }

        void Substitute(EntityPlayer e, DamageSource src)
        {
            int tier = ProficiencySystem.GetTier(e, AbilitySystem.Kawarimi);
            double dist = Config.KawarimiDistance + Config.KawarimiDistancePerTier * tier;
            SubstituteAway(e, src.CauseEntity ?? src.SourceEntity, dist);

            prof.Add(e, AbilitySystem.Kawarimi, Config.ProficiencyPerBoltHit * 2);
            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltHitXp);
        }

        /// <summary>
        /// Kawarimi's swap, for players and NPC shinobi: smoke and a log where <paramref name="e"/> stood, and
        /// <paramref name="e"/> reappears up to <paramref name="dist"/> blocks away from the attacker (or in a random direction).
        /// </summary>
        public void SubstituteAway(Entity e, Entity attacker, double dist)
        {
            Vec3d from = e.Pos.XYZ;
            double ang = attacker != null
                ? Math.Atan2(from.Z - attacker.Pos.Z, from.X - attacker.Pos.X)
                : rand.NextDouble() * Math.PI * 2;

            Vec3d to = FindSafeSpot(e, from, ang, dist) ?? from;

            Smoke(from);
            LogDecoy(from);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), from.X, from.Y, from.Z, null, true, 16, 1f);

            if (to != from)
            {
                e.TeleportToDouble(to.X, to.Y, to.Z);
                Smoke(to);
            }
        }

        /// <summary>Looks around the wanted direction for 2 free blocks with solid ground under them.</summary>
        Vec3d FindSafeSpot(Entity e, Vec3d from, double angle, double dist)
        {
            var ba = sapi.World.BlockAccessor;
            var pos = new BlockPos(e.Pos.Dimension);
            double[] angleTries = { 0, 0.5, -0.5, 1.0, -1.0, 1.6, -1.6, Math.PI };
            for (double d = dist; d >= 2; d -= 1.5)
            {
                foreach (var da in angleTries)
                {
                    double a = angle + da;
                    int x = (int)Math.Floor(from.X + Math.Cos(a) * d);
                    int z = (int)Math.Floor(from.Z + Math.Sin(a) * d);
                    for (int dy = 3; dy >= -4; dy--)
                    {
                        int y = (int)Math.Floor(from.Y) + dy;
                        if (Solid(ba, pos.Set(x, y - 1, z)) && !Solid(ba, pos.Set(x, y, z)) && !Solid(ba, pos.Set(x, y + 1, z))
                            && ba.GetBlock(pos.Set(x, y, z), BlockLayersAccess.Fluid)?.IsLiquid() != true)
                        {
                            return new Vec3d(x + 0.5, y, z + 0.5);
                        }
                    }
                }
            }
            return null;
        }

        static bool Solid(IBlockAccessor ba, BlockPos p)
        {
            var boxes = ba.GetBlock(p)?.GetCollisionBoxes(ba, p);
            return boxes != null && boxes.Length > 0;
        }

        void Smoke(Vec3d at)
        {
            sapi.World.SpawnParticles(new SimpleParticleProperties(40, 60, ColorUtil.ToRgba(200, 230, 230, 230),
                at.AddCopy(-0.5, 0, -0.5), at.AddCopy(0.5, 1.8, 0.5), new Vec3f(-0.8f, 0f, -0.8f), new Vec3f(0.8f, 0.8f, 0.8f),
                1.2f, -0.03f, 0.6f, 1.4f, EnumParticleModel.Quad)
            {
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1.2f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -120f)
            });
        }

        /// <summary>A log-shaped tumble of wood bits where you stood (purely visual).</summary>
        void LogDecoy(Vec3d at)
        {
            for (double y = 0.2; y < 1.6; y += 0.2)
            {
                var p = at.AddCopy(0, y, 0);
                sapi.World.SpawnParticles(new SimpleParticleProperties(3, 4, ColorUtil.ToRgba(255, 120, 85, 50),
                    p.AddCopy(-0.2, 0, -0.2), p.AddCopy(0.2, 0.1, 0.2), new Vec3f(-0.3f, -0.2f, -0.3f), new Vec3f(0.3f, 0.3f, 0.3f),
                    2.5f, 1f, 0.35f, 0.5f, EnumParticleModel.Cube));
            }
        }

        // ---------------- Bunshin ----------------

        public int CloneCountFor(Entity e)
        {
            int tier = ProficiencySystem.GetTier(e, AbilitySystem.Bunshin);
            return Math.Clamp(1 + tier / 2, 1, 3);
        }

        public void SummonClones(IServerPlayer player)
        {
            var e = player.Entity;
            DismissClones(e, true);

            var type = sapi.World.GetEntityType(new AssetLocation("shinobiarts", "clone"));
            if (type == null) { sapi.Logger.Error("[shinobiarts] clone entity type missing"); return; }

            int count = CloneCountFor(e);
            int tier = ProficiencySystem.GetTier(e, AbilitySystem.Bunshin);
            float seconds = (Config.BunshinSeconds + Config.BunshinSecondsPerTier * tier) * JutsuMods.DurationMul(e, AbilitySystem.Bunshin);

            // The group stands in a formation: the caster's spot, then side-by-side and behind, in the
            // caster's own frame. The caster takes a random free spot in it and the clones fill the
            // rest, so the real one isn't always in the middle.
            var slots = new List<Vec3d> { new Vec3d(0, 0, 0), new Vec3d(-1.6, 0, 0), new Vec3d(1.6, 0, 0), new Vec3d(0, 0, -1.8) };
            slots = slots.Take(count + 1).ToList();
            // World spots from where the caster stood when casting (before any move).
            var spots = slots.Select(o => WorldSpot(e, o)).ToList();
            int casterSlot = PickCasterSlot(e, spots);
            Vec3d casterOffset = slots[casterSlot];
            if (casterSlot != 0)
            {
                Smoke(e.Pos.XYZ);
                e.TeleportToDouble(spots[casterSlot].X, spots[casterSlot].Y, spots[casterSlot].Z);
            }

            var list = new List<EntityShadowClone>();
            for (int i = 0; i < slots.Count; i++)
            {
                if (i == casterSlot) continue;
                var c = (EntityShadowClone)sapi.World.ClassRegistry.CreateEntity(type);
                c.Caster = e;
                c.LocalOffset = slots[i].SubCopy(casterOffset);
                c.WatchedAttributes.SetDouble(EntityShadowClone.OffsetXAttr, c.LocalOffset.X);
                c.WatchedAttributes.SetDouble(EntityShadowClone.OffsetZAttr, c.LocalOffset.Z);
                c.ExpireMs = sapi.World.ElapsedMilliseconds + (long)(seconds * 1000);
                Vec3d at = spots[i];
                c.Pos.SetFrom(e.Pos);
                c.Pos.SetPos(at.X, at.Y, at.Z);
                c.Pos.Pitch = 0;
                c.Pos.Roll = 0;
                // Look like the caster: skin parts, eye technique; gear and held items are read live on each screen.
                c.CopyLookFrom(e);
                sapi.World.SpawnEntity(c);
                Smoke(c.Pos.XYZ);
                list.Add(c);
            }
            clones[e.EntityId] = list;
            prof.Add(e, AbilitySystem.Bunshin, Config.ProficiencyPerBoltCast);
        }

        /// <summary>A spot in the clone formation, rotated by the caster's facing, in world coordinates.</summary>
        static Vec3d WorldSpot(Entity e, Vec3d local)
        {
            double yaw = e.Pos.Yaw;
            double cos = Math.Cos(yaw), sin = Math.Sin(yaw);
            return new Vec3d(e.Pos.X + local.X * cos + local.Z * sin, e.Pos.Y, e.Pos.Z - local.X * sin + local.Z * cos);
        }

        /// <summary>A random formation spot the caster fits into (0 = stay where they are).</summary>
        int PickCasterSlot(Entity e, List<Vec3d> spots)
        {
            if (!Config.BunshinShuffleCaster) return 0;
            var free = new List<int> { 0 };
            for (int i = 1; i < spots.Count; i++)
            {
                // Only spots the caster fits into, with ground under them (no hopping off ledges).
                Vec3d at = spots[i];
                bool blocked = sapi.World.CollisionTester.IsColliding(sapi.World.BlockAccessor, e.CollisionBox, at, false);
                bool ground = sapi.World.CollisionTester.IsColliding(sapi.World.BlockAccessor, e.CollisionBox, at.AddCopy(0, -0.6, 0), false);
                if (!blocked && ground) free.Add(i);
            }
            return free[sapi.World.Rand.Next(free.Count)];
        }

        /// <summary>Server (admin): dismisses clones and an unused Kawarimi.</summary>
        public void AdminClear(IServerPlayer player)
        {
            var e = player.Entity;
            if (e == null) return;
            DismissClones(e, true);
            primedUntil.Remove(e.EntityId);
            e.WatchedAttributes.SetBool(PrimedAttrKey, false);
        }

        public int CloneCount(Entity e)
            => e != null && clones.TryGetValue(e.EntityId, out var list) ? list.Count(c => c != null && c.Alive) : 0;

        void DismissClones(Entity e, bool poof)
        {
            if (e == null || !clones.TryGetValue(e.EntityId, out var list)) return;
            foreach (var c in list) if (c != null && c.Alive) { if (poof) c.Poof(); else c.Die(EnumDespawnReason.Removed); }
            clones.Remove(e.EntityId);
        }
    }

    /// <summary>
    /// An illusory clone. It copies the caster's movement from a fixed spot beside
    /// them, can't hurt anything, and vanishes in smoke when struck or when time is up.
    /// </summary>
    public class EntityShadowClone : EntityAgent
    {
        public const string ClassName = "ShinobiClone";

        public Entity Caster;
        public Vec3d LocalOffset = new Vec3d();
        public long ExpireMs;
        bool gone;

        // Mist Servant (StarterGenjutsu.cs): the clone stays where it was put instead of
        // following the caster, and from Adept walks toward a creature the caster picked.
        public bool Anchored;
        public Entity FollowTarget;

        public override bool StoreWithChunk => false;
        public override bool IsInteractable => true;
        public override bool ApplyGravity => false;

        /// <summary>WatchedAttribute: code of the eye technique (Sharingan, Byakugan...) the caster had on when the clone appeared, "" for none.</summary>
        public const string EyeAttr = "shinobiarts:cloneeye";
        /// <summary>WatchedAttribute: the caster's mastery tier of that eye technique when the clone appeared (sets the tomoe count).</summary>
        public const string EyeTierAttr = "shinobiarts:cloneeyetier";
        /// <summary>WatchedAttribute: true for clones that stay put (Mist Servant), so they animate from their own movement.</summary>
        public const string AnchoredAttr = "shinobiarts:cloneanchored";
        /// <summary>WatchedAttributes: the clone's spot beside the caster (caster's own frame), so each screen can place it.</summary>
        public const string OffsetXAttr = "shinobiarts:cloneoffx";
        public const string OffsetZAttr = "shinobiarts:cloneoffz";

        /// <summary>
        /// Server: makes the clone look like the caster does right now: skin parts, the caster's id
        /// (gear and held items are read live from it on each screen), the caster's name tag and any eye technique that is on.
        /// </summary>
        public void CopyLookFrom(Entity caster)
        {
            if (caster.WatchedAttributes.HasAttribute("skinConfig")) WatchedAttributes["skinConfig"] = caster.WatchedAttributes["skinConfig"].Clone();
            WatchedAttributes.SetLong("casterId", caster.EntityId);
            // The caster's name tag (name, range, shown-only-when-targeted), so the clone carries the same name.
            if (caster.WatchedAttributes.HasAttribute("nametag")) WatchedAttributes["nametag"] = caster.WatchedAttributes["nametag"].Clone();
            var eye = VisionJutsu.Active(caster);
            WatchedAttributes.SetString(EyeAttr, eye?.Code ?? "");
            WatchedAttributes.SetInt(EyeTierAttr, eye == null ? 0 : ProficiencySystem.GetTier(caster, eye.Code));
        }

        /// <summary>Client: the caster as this screen knows them, or null if not loaded here.</summary>
        EntityAgent CasterOnClient => World?.Side == EnumAppSide.Client
            ? World.GetEntityById(WatchedAttributes.GetLong("casterId")) as EntityAgent
            : null;

        // Hold whatever the caster holds, drawn on each screen. The clone never owns the items:
        // on the server it holds nothing, and setting a slot does nothing.
        public override ItemSlot RightHandItemSlot { get => CasterOnClient?.RightHandItemSlot; set { } }
        public override ItemSlot LeftHandItemSlot { get => CasterOnClient?.LeftHandItemSlot; set { } }

        /// <summary>
        /// Borrow the player model: the clone uses the game's player look (body shape,
        /// skin parts, animations) with a normal shape renderer, plus a small behavior
        /// that shows whatever the caster is wearing.
        /// </summary>
        public override void Initialize(EntityProperties properties, ICoreAPI api, long InChunkIndex3d)
        {
            if (api.Side == EnumAppSide.Client) lock (ClientClones) ClientClones.Add(this);
            // Copy the caster's own properties, so race mods that change body size or model
            // (instead of the plain player defaults) carry over to the clone.
            var casterEnt = Caster ?? api.World.GetEntityById(WatchedAttributes.GetLong("casterId"));
            var playerType = casterEnt is EntityPlayer && casterEnt.Properties?.Client != null
                ? casterEnt.Properties
                : api.World.GetEntityType(new AssetLocation("game", "player"));
            if (playerType?.Client != null)
            {
                var props = properties.Clone();
                var client = (EntityClientProperties)playerType.Client.Clone();
                client.RendererName = "Shape";
                // Cloning the properties doesn't carry over the already-loaded model,
                // so the clone had nothing to draw (invisible). Share the player's.
                client.LoadedShape = playerType.Client.LoadedShape;
                client.LoadedShapeForEntity = playerType.Client.LoadedShapeForEntity;
                client.LoadedAlternateShapes = playerType.Client.LoadedAlternateShapes;
                client.Shape = playerType.Client.Shape;
                client.ShapeForEntity = playerType.Client.ShapeForEntity;
                // The skin behavior always comes from the player TYPE definition (a player
                // entity's own copy may not keep the original behavior list).
                var typeBehaviors = api.World.GetEntityType(new AssetLocation("game", "player"))?.Client?.BehaviorsAsJsonObj
                    ?? playerType.Client.BehaviorsAsJsonObj ?? Array.Empty<JsonObject>();
                var keep = typeBehaviors.Where(b => b["code"].AsString() == "extraskinnable").ToList();
                if (keep.Count == 0) api.Logger.Warning("[shinobiarts] Clone: no skin behavior found to copy, it will look generic");
                keep.Add(CloneNameTagBehavior(typeBehaviors));
                keep.Add(new JsonObject(Newtonsoft.Json.Linq.JToken.Parse("{ code: \"interpolateposition\" }")));
                keep.Add(new JsonObject(Newtonsoft.Json.Linq.JToken.Parse("{ code: \"" + EntityBehaviorCloneGear.Code + "\" }")));
                client.BehaviorsAsJsonObj = keep.ToArray();
                props.Client = client;
                props.CollisionBoxSize = playerType.CollisionBoxSize;
                props.SelectionBoxSize = playerType.SelectionBoxSize;
                // The skin system reads its list of skin parts from the entity's own attributes
                // (missing here caused the crash when a clone appeared).
                props.Attributes = playerType.Attributes;

                try
                {
                    base.Initialize(props, api, InChunkIndex3d);
                    if (api.Side == EnumAppSide.Client)
                    {
                        // Diagnostics for size issues: compare clone and caster as the game sees them.
                        api.Logger.Notification("[shinobiarts] Clone size check: caster={0} size={1} sel={2} eye={3} shape={4} | clone size={5} sel={6} eye={7} shape={8}",
                            casterEnt?.Code, casterEnt?.Properties?.Client?.Size, casterEnt?.SelectionBox?.Y2, casterEnt?.Properties?.EyeHeight, casterEnt?.Properties?.Client?.Shape?.Base,
                            Properties.Client?.Size, SelectionBox?.Y2, Properties.EyeHeight, Properties.Client?.Shape?.Base);
                    }
                    return;
                }
                catch (Exception ex)
                {
                    // Never crash the game over a clone's looks: fall back to the plain clone model.
                    api.Logger.Error("[shinobiarts] Couldn't give the clone the player's look, using the plain model instead: {0}", ex);
                }
            }
            base.Initialize(properties, api, InChunkIndex3d);
        }

        /// <summary>
        /// The player's own name tag settings (render range, shown only when targeted...) under the
        /// clone name tag's code, so the clone's tag follows the same rules as the caster's.
        /// </summary>
        static JsonObject CloneNameTagBehavior(JsonObject[] playerBehaviors)
        {
            var tag = playerBehaviors.FirstOrDefault(b => b["code"].AsString() == "nametag");
            var token = tag?.Token is Newtonsoft.Json.Linq.JObject obj
                ? (Newtonsoft.Json.Linq.JObject)obj.DeepClone()
                : new Newtonsoft.Json.Linq.JObject();
            token["code"] = EntityBehaviorCloneNameTag.Code;
            return new JsonObject(token);
        }

        /// <summary>Puts the clone at its spot beside the caster.</summary>
        public void Place()
        {
            if (Caster == null) return;
            PlaceBeside(Caster, LocalOffset.X, LocalOffset.Z);
            Pos.Yaw = Caster.Pos.Yaw;
            Pos.HeadYaw = Caster.Pos.HeadYaw;
            // Not the pitch: for creature-style models it tilts the whole body (looking down tipped clones over).
            Pos.Pitch = 0;
            Pos.Roll = 0;
        }

        /// <summary>Sets the clone's position to its spot beside the caster, the offset turned with the caster's facing.</summary>
        void PlaceBeside(Entity caster, double offX, double offZ)
        {
            double yaw = caster.Pos.Yaw;
            double cos = Math.Cos(yaw), sin = Math.Sin(yaw);
            double ox = offX * cos + offZ * sin;
            double oz = -offX * sin + offZ * cos;
            Pos.SetPos(caster.Pos.X + ox, caster.Pos.Y, caster.Pos.Z + oz);
        }

        Vec3d lastClientPos;
        string clientAnim;

        /// <summary>Client: animate from how far the clone moved since last frame (walk / sprint / idle).</summary>
        double smoothedSpeed;
        bool loggedAnim;

        /// <summary>
        /// Clones currently loaded on this client. CloneAnimator walks only these each frame
        /// (it used to scan every loaded entity in the world whenever a clone count was above zero,
        /// and a miscount could leave that scan running for the rest of the session).
        /// </summary>
        public static readonly HashSet<EntityShadowClone> ClientClones = new();

        public override void OnEntityDespawn(EntityDespawnData despawn)
        {
            base.OnEntityDespawn(despawn);
            if (World?.Side == EnumAppSide.Client) lock (ClientClones) ClientClones.Remove(this);
        }

        public void ClientAnimate(float dt)
        {
            Vec3d now = Pos.XYZ;
            if (lastClientPos != null && dt > 0)
            {
                double dx = now.X - lastClientPos.X, dz = now.Z - lastClientPos.Z;
                double speed = Math.Sqrt(dx * dx + dz * dz) / dt; // blocks per second
                smoothedSpeed += (speed - smoothedSpeed) * Math.Min(1, dt * 8);
            }
            lastClientPos = now;

            // Clones beside the caster copy what the caster is doing (walking, swinging, aiming,
            // weaving seals...), so watchers can't tell them apart.
            var caster = WatchedAttributes.GetBool(AnchoredAttr) ? null : CasterOnClient;
            if (caster != null)
            {
                // Stand beside the caster as this screen draws them, every frame. Positions sent by the
                // server arrive a few tenths of a second late, so clones started, stopped and turned after
                // the caster did, most of all on the caster's own screen.
                if (WatchedAttributes.HasAttribute(OffsetXAttr))
                {
                    PlaceBeside(caster, WatchedAttributes.GetDouble(OffsetXAttr), WatchedAttributes.GetDouble(OffsetZAttr));
                }
                MirrorTurn(caster);
                if (MirrorAnimations(caster))
                {
                    LogStatusOnce(dt, "mirror");
                    return;
                }
            }

            string want = smoothedSpeed < 0.6 ? "idle" : smoothedSpeed > 5.0 ? "sprint" : "walk";
            if (want != clientAnim && clientAnim != null) AnimManager.StopAnimation(clientAnim);
            clientAnim = want;

            // Re-assert every tick: the server's animation sync for this entity would
            // otherwise stop animations the client started (that's why clones stood stiff).
            if (!ClientAnims.Play(this, want) && !loggedAnim)
            {
                loggedAnim = true;
                Api.Logger.Warning("[shinobiarts] Clone can't play animation '{0}' (known: {1})", want,
                    string.Join(",", Properties.Client?.AnimationsByMetaCode?.Keys.Take(20) ?? Enumerable.Empty<string>()));
            }

            LogStatusOnce(dt, want);
        }

        /// <summary>One status line ~3 s after the clone appears, to see why it might stay stiff or look wrong.</summary>
        void LogStatusOnce(float dt, string want)
        {
            animStatusTimer += dt;
            if (!loggedStatus && animStatusTimer > 3)
            {
                loggedStatus = true;
                var active = AnimManager?.ActiveAnimationsByAnimCode?.Keys;
                Api.Logger.Notification("[shinobiarts] Clone anim status: wanted={0} active=[{1}] animator={2} renderer={3} ticksSeen={4}",
                    want, active == null ? "none" : string.Join(",", active), AnimManager?.Animator != null,
                    Properties.Client?.Renderer?.GetType().Name, clientTicks);
                LogLook();
            }
            clientTicks++;
        }

        readonly HashSet<string> mirrorWant = new();
        readonly List<string> mirrorStop = new();

        /// <summary>
        /// Client: plays the caster's animations on the clone, exactly as other players see them on the
        /// caster: the same animation entries (blending, weights, speed), the same frame and the same
        /// fade in/out. Stops whatever the caster isn't playing.
        /// Returns false if none of the caster's animations could be played (then the clone animates from its own movement).
        /// </summary>
        bool MirrorAnimations(EntityAgent caster)
        {
            // Third-person animations: the caster's own first-person set (arms only) is never what others see.
            var source = (caster as EntityPlayer)?.TpAnimManager ?? caster.AnimManager;
            var active = source?.ActiveAnimationsByAnimCode;
            if (active == null || active.Count == 0 || AnimManager == null) return false;

            // Keys are animation names, not entry codes: copy the caster's entry itself, not the clone's
            // entry of the same name, so every animation looks the same on both.
            mirrorWant.Clear();
            foreach (var kv in active)
            {
                if (ClientAnims.Mirror(this, kv.Key, kv.Value)) mirrorWant.Add(kv.Key);
            }
            if (mirrorWant.Count == 0) return false;

            mirrorStop.Clear();
            foreach (var c in AnimManager.ActiveAnimationsByAnimCode.Keys) if (!mirrorWant.Contains(c)) mirrorStop.Add(c);
            foreach (var c in mirrorStop) AnimManager.StopAnimation(c);
            clientAnim = null;

            // Only while the caster's animations are actually advancing on this screen: an entity the
            // game doesn't draw (behind the camera, too far) keeps its frames frozen, and the clone
            // would freeze with it. Then the clone plays the same animations on its own.
            if (caster.IsRendered || caster.IsShadowRendered) MatchFrames(source.Animator);
            return true;
        }

        /// <summary>Client: puts each of the clone's playing animations at the caster's frame and fade.</summary>
        void MatchFrames(IAnimator from)
        {
            var to = AnimManager.Animator;
            if (from?.Animations == null || to == null || ReferenceEquals(from, to)) return;
            foreach (var src in from.Animations)
            {
                if (src == null || !src.Running) continue;
                var dst = to.GetAnimationState(src.Animation.Code);
                // Not started on the clone yet (the game starts it on the clone's next frame): match it then.
                if (dst == null || !dst.Running) continue;
                dst.CurrentFrame = src.CurrentFrame;
                dst.EasingFactor = src.EasingFactor;
                dst.Iterations = src.Iterations;
                dst.ShouldRewind = src.ShouldRewind;
                dst.ShouldPlayTillEnd = src.ShouldPlayTillEnd;
            }
        }

        IAnimator headControllerFor;

        /// <summary>
        /// Client: turns the clone's body and head the way the caster's are drawn: body facing (which
        /// trails the view when the caster looks around), head turn and head tilt up or down.
        /// </summary>
        void MirrorTurn(EntityAgent caster)
        {
            Pos.Yaw = caster.BodyYaw;
            Pos.HeadYaw = caster.Pos.HeadYaw;
            Pos.HeadPitch = caster.Pos.HeadPitch;

            // The plain creature body has no head control (players get theirs from the game); give the
            // clone one, and again whenever its model is rebuilt (clothes arriving rebuild it).
            var animator = AnimManager?.Animator;
            if (animator == null || ReferenceEquals(animator, headControllerFor)) return;
            headControllerFor = animator;
            try { AnimManager.HeadController = new EntityHeadController(AnimManager, this, Properties.Client?.LoadedShapeForEntity); }
            catch (InvalidOperationException ex)
            {
                // A body without a Head or Neck part (some race mods): the head just doesn't turn.
                AnimManager.HeadController = null;
                Api.Logger.Notification("[shinobiarts] Clone head can't turn: {0}", ex.Message);
            }
        }

        /// <summary>
        /// One line on what the clone is wearing as a body: model, skin parts applied, whether the
        /// caster (and so their gear) was found. For reports of clones not looking like their caster.
        /// </summary>
        void LogLook()
        {
            try
            {
                var skin = SidedProperties?.Behaviors?.FirstOrDefault(b => b.PropertyName() == "extraskinnable");
                // EntityBehaviorExtraSkinnable.AppliedSkinParts (public, but in VSSurvivalMod, which this mod
                // doesn't reference), 1.22.7 + 1.23.0-pre3. Read once per clone for the log line; null-safe.
                object applied = skin?.GetType().GetProperty("AppliedSkinParts")?.GetValue(skin);
                int parts = applied is System.Collections.ICollection col ? col.Count : -1;
                var tree = WatchedAttributes.GetTreeAttribute("skinConfig")?.GetTreeAttribute("appliedParts");
                var caster = World.GetEntityById(WatchedAttributes.GetLong("casterId"));
                Api.Logger.Notification("[shinobiarts] Clone look: code={0} shape={1} texture={2} skinBehavior={3} skinPartsApplied={4} skinConfigParts={5} caster={6} gear={7}",
                    Code, Properties.Client?.LoadedShapeForEntity == Properties.Client?.LoadedShape ? Properties.Client?.Shape?.Base : Properties.Client?.ShapeForEntity?.Base,
                    Properties.Client?.FirstTexture?.Base, skin != null, parts, tree?.Count ?? -1,
                    caster?.Code?.ToString() ?? "not found", GetBehavior<EntityBehaviorCloneGear>()?.GearSource ?? "no gear behavior");
            }
            catch (Exception ex) { Api.Logger.Warning("[shinobiarts] Clone look check failed: {0}", ex.Message); }
        }

        float animStatusTimer;
        bool loggedStatus;
        int clientTicks;
        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (World.Side == EnumAppSide.Client) return; // animated by CloneAnimator every frame
            if (gone) return;

            if (Caster == null || !Caster.Alive || World.ElapsedMilliseconds > ExpireMs)
            {
                Poof();
                return;
            }

            if (Anchored)
            {
                var t = FollowTarget;
                if (t != null && t.Alive)
                {
                    double dx = t.Pos.X - Pos.X, dz = t.Pos.Z - Pos.Z;
                    double d = Math.Sqrt(dx * dx + dz * dz);
                    if (d > 1.4)
                    {
                        double step = Math.Min(d - 1.4, 3.5 * dt);
                        Pos.SetPos(Pos.X + dx / d * step, t.Pos.Y, Pos.Z + dz / d * step);
                    }
                    Pos.Yaw = (float)Math.Atan2(dx, dz);
                    Pos.HeadYaw = Pos.Yaw;
                }
            }
            else
            {
                Place();
            }

            // Animation is handled on each player's screen (ClientAnimate). The server has no
            // model loaded for the clone, so starting animations here only logged errors.
        }

        /// <summary>Any hit dispels it.</summary>
        public override bool ReceiveDamage(DamageSource damageSource, float damage)
        {
            if (World.Side == EnumAppSide.Server) Poof();
            return false;
        }

        public void Poof()
        {
            if (gone) return;
            gone = true;
            Vec3d at = Pos.XYZ;
            World.SpawnParticles(new SimpleParticleProperties(40, 60, ColorUtil.ToRgba(200, 230, 230, 230),
                at.AddCopy(-0.5, 0, -0.5), at.AddCopy(0.5, 1.8, 0.5), new Vec3f(-0.8f, 0f, -0.8f), new Vec3f(0.8f, 0.8f, 0.8f),
                1.2f, -0.03f, 0.6f, 1.4f, EnumParticleModel.Quad)
            {
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1.2f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -120f)
            });
            World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), at.X, at.Y, at.Z, null, true, 12, 0.6f);
            Die(EnumDespawnReason.Removed);
        }
    }
}







namespace ShinobiArts
{
    /// <summary>
    /// Client-side clone behavior: shows the caster's worn clothing and armor on the
    /// clone by pointing the game's standard "worn gear" rendering at the caster's gear.
    /// </summary>
    public class EntityBehaviorCloneGear : EntityBehaviorTexturedClothing
    {
        public const string Code = "shinobiclonegear";

        public EntityBehaviorCloneGear(Entity entity) : base(entity) { }

        Vintagestory.API.Common.InventoryBase CasterGear
        {
            get
            {
                long id = entity.WatchedAttributes.GetLong("casterId");
                var caster = entity.World.GetEntityById(id) as EntityPlayer;
                return caster?.Player?.InventoryManager?.GetOwnInventory(GlobalConstants.characterInvClassName) as Vintagestory.API.Common.InventoryBase;
            }
        }

        // The clone shows the caster's real gear, including clothes painted onto the skin
        // (shirts, trousers, boots). The game's container code must never load into or save
        // from that inventory through the clone, so loadInv/storeInv are switched off for
        // clones (Harmony patch in AcademyJutsuSystem), and the inventory is hidden while the
        // behavior is being set up so it can't hook the caster's items.
        bool settingUp;
        public override Vintagestory.API.Common.InventoryBase Inventory => settingUp ? null : (CasterGear ?? EmptyGear);

        // Stand-in while the caster's gear can't be read (caster not loaded on this screen yet):
        // the skin, face and hair still get painted, just without clothes, instead of the clone
        // showing an unpainted skin texture.
        Vintagestory.API.Common.InventoryBase emptyGear;
        bool drewWithoutGear;
        /// <summary>For the clone look log: whose gear the clone is drawn with.</summary>
        public string GearSource => CasterGear != null ? "caster" : "none (caster not loaded)";
        Vintagestory.API.Common.InventoryBase EmptyGear
            => emptyGear ??= new InventoryGeneric(15, "shinobiarts-clonegear-empty", entity.EntityId.ToString(), entity.Api);
        public override string InventoryClassName => "shinobiarts-clonegear";
        public override string PropertyName() => Code;

        public override void Initialize(EntityProperties properties, JsonObject attributes)
        {
            settingUp = true;
            try { base.Initialize(properties, attributes); }
            finally { settingUp = false; }
        }

        // The gear belongs to the caster: never load, save or drop it through the clone.
        public override void FromBytes(bool isSync) { }
        public override void ToBytes(bool forClient) { }
        public override void OnEntityDeath(DamageSource damageSourceForDeath) { }

        public override void OnGameTick(float deltaTime)
        {
            try { if (Inventory != null) base.OnGameTick(deltaTime); } catch { }
            // Drawn before the caster's gear could be read: redraw once it can, to show the clothes.
            if (drewWithoutGear && CasterGear != null) { drewWithoutGear = false; entity.MarkShapeModified(); }
        }

        public override void OnTesselation(ref Shape entityShape, string shapePathForLogging, ref bool shapeIsCloned, ref string[] willDeleteElements)
        {
            try
            {
                if (Inventory == null) return;
                drewWithoutGear = CasterGear == null;
                base.OnTesselation(ref entityShape, shapePathForLogging, ref shapeIsCloned, ref willDeleteElements);
            }
            catch (System.Exception ex) { entity.World.Logger.Warning("[shinobiarts] Clone gear skipped: {0}", ex.Message); }
        }

        /// <summary>Harmony prefix for EntityBehaviorContainer.loadInv/storeInv: skip for clones.</summary>
        public static bool SkipForClones(object __instance) => __instance is not EntityBehaviorCloneGear;
        public override void OnEntityDespawn(EntityDespawnData despawn)
        {
            try { base.OnEntityDespawn(despawn); } catch { }
        }
    }
}

namespace ShinobiArts
{
    /// <summary>
    /// Client: the caster's name tag over a clone, drawn by the game's own name tag code with the
    /// player's settings (range, shown only when targeted). Like the caster's tag it hides while the
    /// caster sneaks or spectates, and uses the caster's name colour, so the real one can't be picked
    /// out by their tag. Hovering the clone shows the caster's name too.
    /// </summary>
    public class EntityBehaviorCloneNameTag : EntityBehaviorNameTag, Vintagestory.API.Client.IRenderer
    {
        public const string Code = "shinobiclonenametag";

        public EntityBehaviorCloneNameTag(Entity entity) : base(entity) { }

        bool colourSet;

        EntityAgent Caster => entity.World.GetEntityById(entity.WatchedAttributes.GetLong("casterId")) as EntityAgent;

        // Re-implements IRenderer so the game calls this instead of the base class's (not virtual) method.
        void Vintagestory.API.Client.IRenderer.OnRenderFrame(float deltaTime, Vintagestory.API.Client.EnumRenderStage stage)
        {
            var caster = Caster;
            if (caster != null)
            {
                if (caster.ServerControls.Sneak) return;
                var player = (caster as EntityPlayer)?.Player;
                if (player?.WorldData?.CurrentGameMode == EnumGameMode.Spectator) return;
                if (!colourSet && player != null) UseCasterColour(player);
            }
            OnRenderFrame(deltaTime, stage);
        }

        /// <summary>
        /// The game draws some players' names in a colour of their own (by entitlement); the clone gets
        /// the same, mirroring EntityNameTagRendererRegistry.GetNameTagRenderer (internal), 1.22.7 + 1.23.0-pre3.
        /// </summary>
        void UseCasterColour(IPlayer player)
        {
            colourSet = true;
            var entitlements = player.Entitlements;
            if (entitlements == null || entitlements.Count == 0) return;
            string code = entitlements[0].Code;
            if (!GlobalConstants.playerColorByEntitlement.TryGetValue(code, out var colour)) return;
            GlobalConstants.playerTagBackgroundByEntitlement.TryGetValue(code, out var background);
            nameTagRenderHandler = new EntityNameTagRendererRegistry.DefaultEntitlementTagRenderer { color = colour, background = background }.renderTag;
            OnNameChanged();
        }
    }
}

namespace ShinobiArts
{
    /// <summary>Starting animations from the client that the server can't cancel.</summary>
    public static class ClientAnims
    {
        /// <summary>Makes sure `code` is playing as a client-side animation. Returns false if the model lacks it.</summary>
        public static bool Play(Entity e, string code)
        {
            if (code == null || e?.AnimManager == null) return false;
            if (e.AnimManager.IsAnimationActive(code)) return true;
            var byCode = e.Properties.Client?.AnimationsByMetaCode;
            AnimationMetaData copy;
            if (byCode != null && byCode.TryGetValue(code, out var meta))
            {
                copy = meta.Clone();
            }
            else if (ShapeHas(e, code))
            {
                // Many creatures (e.g. chickens) only list a few animations in their
                // definition; walking is played by their AI straight from the model.
                // Build the same kind of entry the AI would.
                copy = new AnimationMetaData { Code = code, Animation = code, AnimationSpeed = 1f };
            }
            else return false;
            copy.ClientSide = true;
            InitMeta?.Invoke(copy, null); // rebuild the entry's internal lookup data
            return e.AnimManager.StartAnimation(copy);
        }

        /// <summary>
        /// Makes sure the entity plays a copy of another entity's animation entry under the same key
        /// (the animation's name). Returns false if the entity's model lacks that animation.
        /// </summary>
        public static bool Mirror(Entity e, string key, AnimationMetaData from)
        {
            if (from?.Animation == null || e?.AnimManager == null) return false;
            var mine = e.AnimManager.ActiveAnimationsByAnimCode;
            if (mine.TryGetValue(key, out var playing) && playing.Code == from.Code)
            {
                playing.AnimationSpeed = from.AnimationSpeed; // some animations change speed while playing
                return true;
            }
            if (e.AnimManager.Animator?.GetAnimationState(from.Animation) == null && !ShapeHas(e, from.Animation)) return false;
            var copy = from.Clone();
            copy.ClientSide = true;
            InitMeta?.Invoke(copy, null); // rebuild the entry's internal lookup data
            e.AnimManager.StartAnimation(copy);
            return true;
        }

        /// <summary>True if the entity's 3D model itself contains an animation with this code.</summary>
        public static bool ShapeHas(Entity e, string code)
        {
            var anims = e?.Properties.Client?.LoadedShapeForEntity?.Animations;
            if (anims == null) return false;
            foreach (var a in anims) if (string.Equals(a.Code, code, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>All animation codes the model has, for logging.</summary>
        public static string ShapeAnimCodes(Entity e)
            => string.Join(",", (e?.Properties.Client?.LoadedShapeForEntity?.Animations ?? Array.Empty<Animation>()).Select(a => a.Code).Take(30));

        static readonly System.Reflection.MethodInfo InitMeta =
            HarmonyLib.AccessTools.Method(typeof(AnimationMetaData), "Init");

        /// <summary>The first of these animation codes the entity's model has, or null.</summary>
        public static string First(Entity e, params string[] codes)
        {
            var byCode = e?.Properties.Client?.AnimationsByMetaCode;
            if (byCode == null) return null;
            foreach (var c in codes) if (byCode.ContainsKey(c)) return c;
            foreach (var c in codes) if (ShapeHas(e, c)) return c;
            return null;
        }
    }
}

namespace ShinobiArts
{
    /// <summary>
    /// Client: animates every clone each frame from how it moves (idle / walk / sprint).
    /// Driven from the render loop because clone entities weren't getting their own
    /// client ticks reliably (they stood stiff).
    /// </summary>
    public class CloneAnimator : ModSystem, Vintagestory.API.Client.IRenderer
    {
        Vintagestory.API.Client.ICoreClientAPI capi;
        public double RenderOrder => 0.1;
        public int RenderRange => 0;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(Vintagestory.API.Client.ICoreClientAPI api)
        {
            capi = api;
            api.Event.RegisterRenderer(this, Vintagestory.API.Client.EnumRenderStage.Before, "shinobiarts-clones");
        }

        readonly List<EntityShadowClone> frameClones = new();

        public void OnRenderFrame(float dt, Vintagestory.API.Client.EnumRenderStage stage)
        {
            var set = EntityShadowClone.ClientClones;
            if (set.Count == 0) return; // usual case: no clones, no work
            frameClones.Clear();
            lock (set)
            {
                // Drop clones the client no longer has (unloaded without a despawn call).
                set.RemoveWhere(c => !c.Alive && capi.World?.GetEntityById(c.EntityId) != c);
                frameClones.AddRange(set);
            }
            foreach (var c in frameClones)
            {
                if (!c.Alive) continue;
                try { c.ClientAnimate(dt); } catch (Exception ex) { capi.Logger.Warning("[shinobiarts] Clone animate: {0}", ex.Message); }
            }
        }

        public override void Dispose()
        {
            lock (EntityShadowClone.ClientClones) EntityShadowClone.ClientClones.Clear();
            frameClones.Clear();
        }
    }
}






