using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Ninja tools settings, saved to VintagestoryData\ModConfig\shinobiarts-tools.json.
    /// Kept apart from shinobiarts.json so tool balance can change without touching jutsu settings.
    /// </summary>
    public class NinjaToolsConfig
    {
        /// <summary>Settings version, used to apply balance changes to older config files once.</summary>
        public int ConfigVersion = 0;
        public const int CurrentConfigVersion = 3;

        // ---- Kunai ----
        // Thrown damage, damage tier and durability come from the metal (item json), like vanilla tools.
        /// <summary>Multiplies every kunai's thrown damage (1 = as set per metal).</summary>
        public float KunaiDamageMultiplier = 1f;
        /// <summary>Throw speed (a spear is about 0.65).</summary>
        public float KunaiThrowSpeed = 0.8f;
        /// <summary>Seconds you must hold right-click before letting go throws.</summary>
        public float KunaiWindupSeconds = 0.3f;

        // ---- Shuriken ----
        /// <summary>Multiplies every shuriken's thrown damage (1 = as set per metal).</summary>
        public float ShurikenDamageMultiplier = 1f;
        public float ShurikenThrowSpeed = 0.9f;
        public float ShurikenWindupSeconds = 0.1f;

        // ---- Senbon ----
        /// <summary>Multiplies every senbon's thrown damage (1 = as set per metal).</summary>
        public float SenbonDamageMultiplier = 1f;
        public float SenbonThrowSpeed = 1.0f;
        public float SenbonWindupSeconds = 0.05f;
        /// <summary>Senbon ignore the brief invulnerability after a hit, so a volley of needles all land.</summary>
        public bool SenbonIgnoreInvulnerability = true;

        // ---- Explosive tag (Kibaku Fuda) ----
        /// <summary>Chakra charged into a tag when you throw it or set it as a trap (0 = free).</summary>
        public float TagChakraCost = 1f;
        public float TagThrowSpeed = 0.55f;
        public float TagWindupSeconds = 0.25f;
        /// <summary>Seconds from throwing a tag until it goes off. A tag that hits a creature goes off at once.</summary>
        public float TagFuseSeconds = 3f;
        /// <summary>A trap tag goes off when a creature or another player comes this close (blocks).</summary>
        public float TagTrapTriggerRadius = 1.75f;
        /// <summary>Seconds between a trap being tripped and the blast.</summary>
        public float TagTrapDelaySeconds = 0.5f;
        /// <summary>Blocks broken within this radius (rock blast, like a blasting bomb).</summary>
        public float TagBlastRadius = 4f;
        /// <summary>Creatures and players within this radius get hurt.</summary>
        public float TagInjureRadius = 8f;
        /// <summary>false = tags only hurt things and never break blocks.</summary>
        public bool TagBreaksBlocks = true;
        /// <summary>Share of broken blocks that drop as items (1 = all).</summary>
        public float TagBlockDropChance = 0.5f;
        /// <summary>Fūinjutsu XP for each tag you throw or set as a trap.</summary>
        public float TagFuinjutsuXp = 0.5f;

        // ---- Smoke bomb (Kemuri Dama) ----
        public float SmokeThrowSpeed = 0.55f;
        public float SmokeWindupSeconds = 0.2f;
        /// <summary>Radius of the smoke cloud in blocks.</summary>
        public float SmokeRadius = 8f;
        /// <summary>How long the cloud lasts.</summary>
        public float SmokeSeconds = 20f;

        // ---- Fuma shuriken ----
        /// <summary>Multiplies every Fuma shuriken's thrown damage (1 = as set per metal).</summary>
        public float FumaDamageMultiplier = 1f;
        public float FumaThrowSpeed = 0.7f;
        public float FumaWindupSeconds = 0.4f;

        // ---- Flash bomb (Senko Dama) ----
        public float FlashThrowSpeed = 0.55f;
        public float FlashWindupSeconds = 0.2f;
        /// <summary>Players and creatures within this radius are affected.</summary>
        public float FlashRadius = 10f;
        /// <summary>Seconds a player looking straight at the flash is blinded (less if looking away or far off).</summary>
        public float FlashSeconds = 4f;

        // ---- Makibishi (caltrops) ----
        public float MakibishiDamage = 1f;
        /// <summary>Seconds between pricks while you keep walking through caltrops.</summary>
        public float MakibishiHitIntervalSeconds = 0.75f;

        // ---- Pills ----
        /// <summary>Share of max chakra a soldier pill restores (0.4 = 40%).</summary>
        public float SoldierPillChakraFraction = 0.4f;
        public float SoldierPillSatiety = 300f;
        public float SoldierPillCooldownSeconds = 60f;
        public float BloodPillHeal = 6f;
        public float BloodPillCooldownSeconds = 60f;

        // ---- Leg weights ----
        /// <summary>Extra Taijutsu XP while wearing leg weights (0.5 = +50%). Walk speed penalty is in the item json.</summary>
        public float LegWeightsTaijutsuXpBonus = 0.5f;

        /// <summary>Brings an older config file up to date once (keeps any other edits).</summary>
        public void Migrate()
        {
            if (ConfigVersion >= CurrentConfigVersion) return;
            if (ConfigVersion < 2)
            {
                // Bigger blasts and smoke (tested feedback).
                if (TagBlastRadius == 3f) TagBlastRadius = 4f;
                if (TagInjureRadius == 5f) TagInjureRadius = 8f;
                if (SmokeRadius == 4f) SmokeRadius = 8f;
                if (SmokeSeconds == 10f) SmokeSeconds = 20f;
            }
            ConfigVersion = CurrentConfigVersion;
        }
    }

    /// <summary>
    /// Ninja tools: kunai, shuriken, explosive tags and smoke bombs.
    ///
    /// Throws use the game's own projectile entity (EntityProjectile), so a thrown kunai or shuriken
    /// deals damage with CauseEntity = the thrower. That makes readied Taijutsu Strikes, bow/ranged
    /// damage stats and PvP rules apply exactly as they do for spears and arrows.
    ///
    /// Performance: no per-frame hooks. The smoke tick runs only while a cloud exists, and the
    /// AI "can it see this target" patch is a cheap early-out when there are no clouds.
    /// </summary>
    public class NinjaToolsSystem : ModSystem
    {
        public const string ConfigFile = "shinobiarts-tools.json";
        const string HarmonyId = "shinobiarts.ninjatools";

        public static NinjaToolsConfig Config { get; private set; } = new();

        ICoreServerAPI sapi;
        Harmony harmony;

        public override double ExecuteOrder() => 0.1;

        public override void Start(ICoreAPI api)
        {
            try
            {
                Config = api.LoadModConfig<NinjaToolsConfig>(ConfigFile) ?? new NinjaToolsConfig();
            }
            catch (Exception ex)
            {
                api.Logger.Warning("[shinobiarts] Could not read {0} ({1}); using defaults.", ConfigFile, ex.Message);
                Config = new NinjaToolsConfig();
            }
            Config.Migrate();
            try { api.StoreModConfig(Config, ConfigFile); } catch { /* read-only folder: keep going */ }

            api.RegisterItemClass("ShinobiNinjaTool", typeof(ItemNinjaTool));
            api.RegisterEntity("ShinobiExplosiveTag", typeof(EntityExplosiveTag));
            api.RegisterEntity("ShinobiSmokeBomb", typeof(EntitySmokeBomb));
        }

        // ---------------- Server ----------------

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            Instance = this;

            harmony = new Harmony(HarmonyId);
            var sense = AccessTools.DeclaredMethod(typeof(AiTaskBaseTargetableR), "CanSense");
            if (sense != null) harmony.Patch(sense, postfix: new HarmonyMethod(typeof(NinjaToolsSystem), nameof(SensePostfixR)));
            var targetable = AccessTools.DeclaredMethod(typeof(AiTaskBaseTargetable), "IsTargetableEntity", new[] { typeof(Entity), typeof(float) });
            if (targetable != null) harmony.Patch(targetable, postfix: new HarmonyMethod(typeof(NinjaToolsSystem), nameof(SensePostfixLegacy)));
            if (sense == null && targetable == null) api.Logger.Warning("[shinobiarts] Smoke bombs: could not patch creature senses; smoke will be visual only.");
        }

        public override void Dispose()
        {
            harmony?.UnpatchAll(HarmonyId);
            clouds.Clear();
            if (Instance == this) Instance = null;
        }

        static NinjaToolsSystem Instance;

        // ---------------- Smoke clouds ----------------

        class SmokeCloud
        {
            public Vec3d Center;
            public float Radius;
            public double EndsAtMs;
            public readonly HashSet<long> Confused = new();
        }

        readonly List<SmokeCloud> clouds = new();
        long cloudTickId;

        /// <summary>Server: start a smoke cloud at this spot.</summary>
        public static void AddSmoke(Vec3d center)
        {
            var self = Instance;
            if (self?.sapi == null) return;
            var cfg = Config;
            self.clouds.Add(new SmokeCloud
            {
                Center = center.Clone(),
                Radius = Math.Max(1f, cfg.SmokeRadius),
                EndsAtMs = self.sapi.World.ElapsedMilliseconds + Math.Max(1f, cfg.SmokeSeconds) * 1000.0
            });
            self.sapi.World.PlaySoundAt(new AssetLocation("game:sounds/effect/extinguish"), center.X, center.Y, center.Z, null, false, 24, 1f);
            self.Puff(self.clouds[^1], burst: true);
            if (self.cloudTickId == 0) self.cloudTickId = self.sapi.Event.RegisterGameTickListener(self.CloudTick, 400);
        }

        void CloudTick(float dt)
        {
            long now = sapi.World.ElapsedMilliseconds;
            for (int i = clouds.Count - 1; i >= 0; i--)
            {
                var c = clouds[i];
                if (now >= c.EndsAtMs) { clouds.RemoveAt(i); continue; }
                Puff(c, burst: false);

                // Creatures caught in the smoke lose whatever they were chasing (once per cloud each).
                sapi.World.GetEntitiesAround(c.Center, c.Radius, c.Radius, e =>
                {
                    if (e is EntityAgent && e is not EntityPlayer && e.Alive && c.Confused.Add(e.EntityId))
                    {
                        e.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager?.StopTasks();
                    }
                    return false;
                });
            }
            if (clouds.Count == 0 && cloudTickId != 0)
            {
                sapi.Event.UnregisterGameTickListener(cloudTickId);
                cloudTickId = 0;
            }
        }

        void Puff(SmokeCloud c, bool burst)
        {
            float r = c.Radius;
            var min = c.Center.AddCopy(-r * 0.8, -0.3, -r * 0.8);
            var max = c.Center.AddCopy(r * 0.8, r * 0.6, r * 0.8);
            int n = burst ? 90 : (int)(10 + r * 5);
            sapi.World.SpawnParticles(new SimpleParticleProperties(n, n + 10, ColorUtil.ToRgba(210, 205, 205, 200),
                min, max, new Vec3f(-0.15f, 0f, -0.15f), new Vec3f(0.15f, 0.12f, 0.15f),
                2.4f, -0.005f, 2.5f, 4.5f, EnumParticleModel.Quad)
            {
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 2f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, -30f),
                WindAffected = true
            });
        }

        static bool InSmoke(Vec3d p)
        {
            var list = Instance?.clouds;
            if (list == null || list.Count == 0) return false;
            foreach (var c in list)
            {
                if (p.SquareDistanceTo(c.Center) <= c.Radius * c.Radius) return true;
            }
            return false;
        }

        /// <summary>
        /// Creatures can't make out anything inside a smoke cloud, and a creature inside one
        /// can only sense things right next to it.
        /// </summary>
        public static bool BlockedBySmoke(Entity seer, Entity target)
        {
            var list = Instance?.clouds;
            if (list == null || list.Count == 0 || target == null) return false;
            if (seer is EntityPlayer) return false;
            if (InSmoke(target.Pos.XYZ)) return true;
            return seer != null && InSmoke(seer.Pos.XYZ) && seer.Pos.SquareDistanceTo(target.Pos) > 2.25;
        }

        static readonly AccessTools.FieldRef<AiTaskBaseR, EntityAgent> TaskEntityR = TryFieldRef();

        static AccessTools.FieldRef<AiTaskBaseR, EntityAgent> TryFieldRef()
        {
            try { return AccessTools.FieldRefAccess<AiTaskBaseR, EntityAgent>("entity"); }
            catch { return null; }
        }

        static void SensePostfixR(AiTaskBaseR __instance, Entity __0, ref bool __result)
        {
            if (!__result || Instance == null || Instance.clouds.Count == 0) return;
            var seer = TaskEntityR == null ? null : TaskEntityR(__instance);
            if (BlockedBySmoke(seer, __0)) __result = false;
        }

        static void SensePostfixLegacy(AiTaskBase __instance, Entity __0, ref bool __result)
        {
            if (!__result || Instance == null || Instance.clouds.Count == 0) return;
            var seer = __instance?.entity;
            if (BlockedBySmoke(seer, __0)) __result = false;
        }
    }

    /// <summary>
    /// One item class for all ninja tools; the item's attributes.ninjaTool picks the behaviour:
    /// "kunai", "shuriken", "tag" or "smoke". Hold right-click and let go to throw.
    /// Explosive tags: sneak + right-click a block to stick one there as a trap.
    /// </summary>
    public class ItemNinjaTool : Item
    {
        public const string KunaiKind = "kunai", ShurikenKind = "shuriken", SenbonKind = "senbon", TagKind = "tag", SmokeKind = "smoke",
            FumaKind = "fuma", FlashKind = "flash";

        string kind;
        public string Kind => kind ??= Attributes?["ninjaTool"].AsString(KunaiKind) ?? KunaiKind;

        static NinjaToolsConfig Cfg => NinjaToolsSystem.Config;

        /// <summary>Hold time before a throw goes off; Rapid Shot shortens it.</summary>
        float WindupFor(Entity byEntity) => Windup * (Kind is KunaiKind or ShurikenKind or SenbonKind or FumaKind ? PerkSystem.ThrowWindupMul(byEntity) : 1f);

        float Windup => Kind switch
        {
            ShurikenKind => Cfg.ShurikenWindupSeconds,
            SenbonKind => Cfg.SenbonWindupSeconds,
            TagKind => Cfg.TagWindupSeconds,
            SmokeKind => Cfg.SmokeWindupSeconds,
            FumaKind => Cfg.FumaWindupSeconds,
            FlashKind => Cfg.FlashWindupSeconds,
            _ => Cfg.KunaiWindupSeconds
        };

        /// <summary>Thrown damage for this metal (item json attributes.thrownDamage) times the config multiplier.</summary>
        float ThrownDamage => (Attributes?["thrownDamage"].AsFloat(3f) ?? 3f)
            * (Kind == ShurikenKind ? Cfg.ShurikenDamageMultiplier : Kind == SenbonKind ? Cfg.SenbonDamageMultiplier
               : Kind == FumaKind ? Cfg.FumaDamageMultiplier : Cfg.KunaiDamageMultiplier);

        int DamageTier => Attributes?["damageTier"].AsInt(0) ?? 0;

        /// <summary>Attack-power bonus from quenching/tempering (vanilla Buffable buffs), as a multiplier. 1 when untreated.</summary>
        public static float QuenchMultiplier(ItemStack stack)
        {
            var buffable = stack?.Collectible?.GetCollectibleBehavior<CollectibleBehaviorBuffable>(true);
            if (buffable == null) return 1f;
            float mul = 1f;
            foreach (var buff in buffable.GetItemBuffs(stack))
            {
                if (buff.StatCode == "attackpower") mul *= buff.Multiplier;
            }
            return mul;
        }

        public override string GetHeldTpUseAnimation(ItemSlot activeHotbarSlot, Entity byEntity) => null;

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (!firstEvent) return;

            if (Kind == TagKind && byEntity.Controls.ShiftKey && blockSel != null)
            {
                handling = EnumHandHandling.PreventDefault;
                byEntity.Attributes.SetInt("aimingCancel", 1);
                PlaceTrap(slot, byEntity, blockSel);
                return;
            }

            // Sneak + right-click with other tools does the normal thing (place, use blocks...).
            if (byEntity.Controls.ShiftKey)
            {
                base.OnHeldInteractStart(slot, byEntity, blockSel, entitySel, firstEvent, ref handling);
                return;
            }

            if (Kind == TagKind && !HasChakraFor(byEntity, warn: true))
            {
                handling = EnumHandHandling.PreventDefault;
                byEntity.Attributes.SetInt("aimingCancel", 1);
                return;
            }

            handling = EnumHandHandling.PreventDefault;
            byEntity.Attributes.SetInt("aiming", 1);
            byEntity.Attributes.SetInt("aimingCancel", 0);
            byEntity.StartAnimation("aim");
        }

        public override bool OnHeldInteractStep(float secondsUsed, ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel)
        {
            return byEntity.Attributes.GetInt("aimingCancel") != 1;
        }

        public override bool OnHeldInteractCancel(float secondsUsed, ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, EnumItemUseCancelReason cancelReason)
        {
            byEntity.Attributes.SetInt("aiming", 0);
            byEntity.StopAnimation("aim");
            if (cancelReason != EnumItemUseCancelReason.ReleasedMouse) byEntity.Attributes.SetInt("aimingCancel", 1);
            return true;
        }

        public override void OnHeldInteractStop(float secondsUsed, ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel)
        {
            if (byEntity.Attributes.GetInt("aimingCancel") == 1) return;
            byEntity.Attributes.SetInt("aiming", 0);
            byEntity.StopAnimation("aim");

            if (secondsUsed < WindupFor(byEntity) || slot.Empty) return;

            // The chakra for a tag is paid on the server when it leaves your hand.
            if (Kind == TagKind && byEntity.World.Side == EnumAppSide.Server && !PayChakra(byEntity)) return;

            ItemStack stack = TakeTag(slot, byEntity);
            slot.MarkDirty();

            IPlayer byPlayer = (byEntity as EntityPlayer)?.Player;
            byEntity.World.PlaySoundAt(new AssetLocation("game:sounds/player/throw"), byEntity, byPlayer, false, 8);
            byEntity.StartAnimation("throw");

            if (byEntity.World.Side == EnumAppSide.Server)
            {
                Throw(stack, byEntity);
            }

            if (byEntity is EntityPlayer) RefillSlotIfEmpty(slot, byEntity, s => s.Collectible is ItemNinjaTool t && t.Code == Code);
        }

        /// <summary>Server: throws one stack (Shurikenjutsu: Renken), turned sideways by yawDegrees.</summary>
        public void ThrowStack(ItemStack stack, EntityAgent byEntity, float yawDegrees)
        {
            var entity = Throw(stack, byEntity);
            if (entity == null || Math.Abs(yawDegrees) < 0.01f) return;
            float a = yawDegrees * GameMath.DEG2RAD, cos = (float)Math.Cos(a), sin = (float)Math.Sin(a);
            var m = entity.Pos.Motion; // (ServerPos is the same position in 1.22; rotating both would turn it twice)
            double x = m.X, z = m.Z;
            m.X = x * cos - z * sin;
            m.Z = x * sin + z * cos;
        }

        Entity Throw(ItemStack stack, EntityAgent byEntity)
        {
            var cfg = Cfg;
            string entityCode = Attributes?["thrownEntity"].AsString() ?? ("shinobiarts:thrown" + Kind);
            var type = byEntity.World.GetEntityType(new AssetLocation(entityCode));
            if (type == null)
            {
                byEntity.World.Logger.Warning("[shinobiarts] Missing thrown entity type {0}", entityCode);
                return null;
            }
            Entity entity = byEntity.World.ClassRegistry.CreateEntity(type);
            if (entity is not IProjectile projectile) return null;

            projectile.FiredBy = byEntity;
            projectile.ProjectileStack = stack;
            projectile.DamageType = EnumDamageType.PiercingAttack;
            double speed;
            switch (Kind)
            {
                case ShurikenKind:
                    projectile.Damage = ThrownDamage;
                    projectile.DamageTier = DamageTier;
                    projectile.DamageType = EnumDamageType.SlashingAttack; // bladed star: cuts rather than stabs
                    projectile.DropOnImpactChance = 1.1f; // solid metal: always left behind to pick up;
                    projectile.Weight = 0.05f;
                    speed = cfg.ShurikenThrowSpeed;
                    break;
                case SenbonKind:
                    projectile.Damage = ThrownDamage;
                    projectile.DamageTier = DamageTier;
                    projectile.DropOnImpactChance = 1.1f; // solid metal: always left behind to pick up;
                    projectile.IgnoreInvFrames = cfg.SenbonIgnoreInvulnerability;
                    projectile.Weight = 0.01f;
                    speed = cfg.SenbonThrowSpeed;
                    break;
                case TagKind:
                    projectile.Damage = 0f;
                    projectile.DropOnImpactChance = 1.1f;
                    projectile.Weight = 0.01f;
                    speed = cfg.TagThrowSpeed;
                    break;
                case SmokeKind:
                    projectile.Damage = 0f;
                    projectile.DamageType = EnumDamageType.BluntAttack;
                    projectile.DropOnImpactChance = 1.1f;
                    projectile.Weight = 0.1f;
                    speed = cfg.SmokeThrowSpeed;
                    break;
                case FlashKind:
                    projectile.Damage = 0f;
                    projectile.DamageType = EnumDamageType.BluntAttack;
                    projectile.DropOnImpactChance = 1.1f;
                    projectile.Weight = 0.1f;
                    speed = cfg.FlashThrowSpeed;
                    break;
                case FumaKind:
                    projectile.Damage = ThrownDamage;
                    projectile.DamageTier = DamageTier;
                    projectile.DamageType = EnumDamageType.SlashingAttack; // large folding blades: cuts
                    projectile.DropOnImpactChance = 1.1f; // solid metal: always left behind to pick up;
                    projectile.Weight = 0.3f;
                    speed = cfg.FumaThrowSpeed;
                    break;
                default:
                    projectile.Damage = ThrownDamage;
                    projectile.DamageTier = DamageTier;
                    projectile.DropOnImpactChance = 1.1f; // a kunai is always left behind to pick up
                    projectile.DamageStackOnImpact = false; // throws never wear the kunai down
                    projectile.Weight = 0.2f;
                    speed = cfg.KunaiThrowSpeed;
                    break;
            }
            bool weapon = Kind == KunaiKind || Kind == ShurikenKind || Kind == SenbonKind || Kind == FumaKind;
            if (projectile.Damage > 0f) projectile.Damage *= QuenchMultiplier(stack);
            // Shurikenjutsu perks: Nin Weapons Proficiency (damage) and Far Shot (speed).
            if (weapon && projectile.Damage > 0f) projectile.Damage *= PerkSystem.ThrownDamageMul(byEntity);
            if (weapon) speed *= PerkSystem.ThrownSpeedMul(byEntity);
            projectile.Collectible = weapon;

            speed *= byEntity.Stats.GetBlended("bowDrawingStrength");
            EntityProjectileBase.SpawnProjectile(entity, byEntity, speed, 0.6, 0, 0.3, -0.15, 20);
            return entity;
        }

        // ---- Explosive tag helpers ----

        /// <summary>Takes one item to throw. Tags may be kept on the server (Grandmaster Craftsman perk).</summary>
        ItemStack TakeTag(ItemSlot slot, EntityAgent byEntity)
        {
            if (Kind == TagKind && byEntity.World.Side == EnumAppSide.Server && slot.Itemstack != null)
            {
                float keep = FuinjutsuPerks.KeepTagChance(byEntity);
                if (keep > 0f && byEntity.World.Rand.NextDouble() < keep)
                {
                    var copy = slot.Itemstack.Clone();
                    copy.StackSize = 1;
                    return copy;
                }
            }
            return slot.TakeOut(1);
        }

        static bool HasChakraFor(EntityAgent byEntity, bool warn)
        {
            float cost = Cfg.TagChakraCost * FuinjutsuPerks.TagChakraMul(byEntity);
            if (cost <= 0f || TestMode.On(byEntity)) return true;
            if (ChakraSystem.GetCurrent(byEntity) >= cost) return true;
            if (warn && byEntity.World.Api is ICoreClientAPI capi)
            {
                capi.TriggerIngameError(byEntity, "shinobiarts-nochakra", Lang.Get("shinobiarts:tag-nochakra"));
            }
            return false;
        }

        static bool PayChakra(EntityAgent byEntity)
        {
            float cost = Cfg.TagChakraCost * FuinjutsuPerks.TagChakraMul(byEntity);
            // Tags are Fūinjutsu items, so priming one trains Fūinjutsu.
            if (cost <= 0f) { FuinjutsuPerks.GiveXp(byEntity.World.Api, byEntity, Cfg.TagFuinjutsuXp); return true; }
            var chakra = byEntity.World.Api.ModLoader.GetModSystem<ChakraSystem>();
            if (chakra != null && chakra.TrySpendExact(byEntity, cost, 0.002f)) { FuinjutsuPerks.GiveXp(byEntity.World.Api, byEntity, Cfg.TagFuinjutsuXp); return true; }
            ((byEntity as EntityPlayer)?.Player as IServerPlayer)?.SendIngameError("shinobiarts-nochakra", Lang.Get("shinobiarts:tag-nochakra"));
            return false;
        }

        void PlaceTrap(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel)
        {
            var world = byEntity.World;
            IPlayer byPlayer = (byEntity as EntityPlayer)?.Player;
            if (!world.Claims.TryAccess(byPlayer, blockSel.Position, EnumBlockAccessFlags.Use))
            {
                slot.MarkDirty();
                return;
            }
            if (!HasChakraFor(byEntity, warn: true)) return;
            if (world.Side != EnumAppSide.Server) return;
            if (!PayChakra(byEntity)) return;

            var type = world.GetEntityType(new AssetLocation(Attributes?["thrownEntity"].AsString() ?? "shinobiarts:throwntag"));
            if (type == null) return;
            var tag = world.ClassRegistry.CreateEntity(type) as EntityExplosiveTag;
            if (tag == null) return;

            ItemStack stack = TakeTag(slot, byEntity);
            slot.MarkDirty();

            // The tag model is a sheet centred 1/16 block above the entity's position.
            var face = blockSel.Face;
            var hit = blockSel.Position.ToVec3d().Add(blockSel.HitPosition);
            if (face == BlockFacing.UP) hit.Y += 0.002;
            else if (face == BlockFacing.DOWN) hit.Y -= 0.13;
            else
            {
                hit.Add(face.Normalf.X * 0.066, -0.0625, face.Normalf.Z * 0.066);
            }

            tag.FiredBy = byEntity;
            tag.ProjectileStack = stack;
            tag.Damage = 0f;
            tag.MakeTrap(byEntity, face);
            tag.Pos.SetPos(hit);
            if (face.IsHorizontal)
            {
                // Stand the sheet up flat against the wall.
                tag.Pos.Yaw = face.Axis == EnumAxis.X ? GameMath.PIHALF : 0f;
                tag.Pos.Roll = GameMath.PIHALF;
            }
            else
            {
                tag.Pos.Yaw = byEntity.Pos.Yaw;
                tag.Pos.Roll = 0f;
            }
            tag.Pos.Pitch = 0f;
            tag.World = world;
            world.SpawnEntity(tag);

            world.PlaySoundAt(new AssetLocation("game:sounds/effect/squish1"), hit.X, hit.Y, hit.Z, byPlayer, false, 8, 0.6f);
            if (byEntity is EntityPlayer) RefillSlotIfEmpty(slot, byEntity, s => s.Collectible is ItemNinjaTool t && t.Code == Code);
        }

        // ---- Info ----

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            var cfg = Cfg;
            switch (Kind)
            {
                case KunaiKind:
                    dsc.AppendLine(Lang.Get("shinobiarts:tool-thrown", Math.Round(ThrownDamage * QuenchMultiplier(inSlot.Itemstack), 1), DamageTier));
                    break;
                case ShurikenKind:
                    dsc.AppendLine(Lang.Get("shinobiarts:tool-thrown-slashing", Math.Round(ThrownDamage * QuenchMultiplier(inSlot.Itemstack), 1), DamageTier));
                    break;
                case SenbonKind:
                    dsc.AppendLine(Lang.Get("shinobiarts:tool-thrown", Math.Round(ThrownDamage * QuenchMultiplier(inSlot.Itemstack), 1), DamageTier));
                    if (cfg.SenbonIgnoreInvulnerability) dsc.AppendLine(Lang.Get("shinobiarts:senbon-volley"));
                    break;
                case TagKind:
                    dsc.AppendLine(Lang.Get("shinobiarts:tag-info", cfg.TagFuseSeconds, cfg.TagBlastRadius, cfg.TagInjureRadius));
                    if (cfg.TagChakraCost > 0) dsc.AppendLine(Lang.Get("shinobiarts:tag-chakra", cfg.TagChakraCost));
                    if (!cfg.TagBreaksBlocks) dsc.AppendLine(Lang.Get("shinobiarts:tag-noblocks"));
                    break;
                case SmokeKind:
                    dsc.AppendLine(Lang.Get("shinobiarts:smoke-info", cfg.SmokeRadius, cfg.SmokeSeconds));
                    break;
                case FumaKind:
                    dsc.AppendLine(Lang.Get("shinobiarts:tool-thrown-slashing", Math.Round(ThrownDamage * QuenchMultiplier(inSlot.Itemstack), 1), DamageTier));
                    break;
                case FlashKind:
                    dsc.AppendLine(Lang.Get("shinobiarts:flash-info", cfg.FlashRadius, cfg.FlashSeconds));
                    break;
            }
            dsc.AppendLine(Lang.Get("shinobiarts:tool-taijutsu"));
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
        {
            var list = new List<WorldInteraction>
            {
                new WorldInteraction { ActionLangCode = "heldhelp-throw", MouseButton = EnumMouseButton.Right }
            };
            if (Kind == TagKind)
            {
                list.Add(new WorldInteraction { ActionLangCode = "shinobiarts:heldhelp-settrap", MouseButton = EnumMouseButton.Right, HotKeyCode = "sneak" });
            }
            list.AddRange(base.GetHeldInteractionHelp(inSlot));
            return list.ToArray();
        }
    }

    /// <summary>
    /// Kibaku Fuda. Thrown: goes off TagFuseSeconds after leaving your hand, or at once if it
    /// hits a creature. Trap: stuck to a block; goes off shortly after something walks up to it.
    /// </summary>
    public class EntityExplosiveTag : EntityProjectile
    {
        const string TrapAttr = "shinobiarts:trap";
        const string OwnerAttr = "shinobiarts:owner";
        const string FuseAttr = "shinobiarts:fuse";
        // Fūinjutsu perks, stamped from the owner when the tag is primed (kept in saves).
        const string InjureMulAttr = "shinobiarts:injuremul";
        const string BlastMulAttr = "shinobiarts:blastmul";
        const string TrapRadiusMulAttr = "shinobiarts:trapradiusmul";
        const string TrapDelayMulAttr = "shinobiarts:trapdelaymul";
        const string LinkedAttr = "shinobiarts:linked";

        float fuseLeft = -1f;  // seconds until the blast; -1 = not lit (an untripped trap)
        float scanAccum;
        bool exploded;

        public bool IsTrap => WatchedAttributes.GetBool(TrapAttr);

        public void MakeTrap(EntityAgent owner, BlockFacing face)
        {
            WatchedAttributes.SetBool(TrapAttr, true);
            WatchedAttributes.SetBool("stuck", true);
            if (owner is EntityPlayer ep) WatchedAttributes.SetString(OwnerAttr, ep.PlayerUID);
            Attributes.SetFloat(FuseAttr, -1f);
        }

        public override void Initialize(EntityProperties properties, ICoreAPI api, long InChunkIndex3d)
        {
            base.Initialize(properties, api, InChunkIndex3d);
            if (api.Side != EnumAppSide.Server) return;

            if (FiredBy is EntityPlayer ep && !WatchedAttributes.HasAttribute(OwnerAttr)) WatchedAttributes.SetString(OwnerAttr, ep.PlayerUID);

            if (!Attributes.HasAttribute(InjureMulAttr) && FiredBy != null) StampPerks(FiredBy);

            if (Attributes.HasAttribute(FuseAttr)) fuseLeft = Attributes.GetFloat(FuseAttr);  // loaded from a save
            else fuseLeft = IsTrap ? -1f : Math.Max(0.2f, FiredBy != null ? FuinjutsuPerks.ThrownFuse(FiredBy, NinjaToolsSystem.Config.TagFuseSeconds) : NinjaToolsSystem.Config.TagFuseSeconds);
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (!Alive || exploded) return;

            if (World.Side == EnumAppSide.Client)
            {
                // A little fizz of sparks while lit (or a faint glint for a set trap).
                bool lit = !IsTrap || WatchedAttributes.GetBool("shinobiarts:tripped");
                if (World.Rand.NextDouble() < (lit ? 0.6 : 0.03)) Sparks();
                return;
            }

            if (fuseLeft < 0f)
            {
                scanAccum += dt;
                if (scanAccum < 0.25f) return;
                scanAccum = 0f;
                if (SomeoneNear()) Trip();
                return;
            }

            fuseLeft -= dt;
            Attributes.SetFloat(FuseAttr, fuseLeft);
            if (fuseLeft <= 0f) Explode();
        }

        void StampPerks(Entity owner)
        {
            Attributes.SetFloat(InjureMulAttr, FuinjutsuPerks.TagInjureMul(owner));
            Attributes.SetFloat(BlastMulAttr, FuinjutsuPerks.TagBlastMul(owner));
            Attributes.SetFloat(TrapRadiusMulAttr, FuinjutsuPerks.TrapRadiusMul(owner));
            Attributes.SetFloat(TrapDelayMulAttr, FuinjutsuPerks.TrapDelayMul(owner));
            Attributes.SetBool(LinkedAttr, FuinjutsuPerks.Linked(owner));
        }

        float Mul(string key) => Attributes.GetFloat(key, 1f);

        bool SomeoneNear()
        {
            float r = NinjaToolsSystem.Config.TagTrapTriggerRadius * Mul(TrapRadiusMulAttr);
            string owner = WatchedAttributes.GetString(OwnerAttr);
            var found = World.GetNearestEntity(Pos.XYZ, r, r, e =>
            {
                if (!e.Alive || e is not EntityAgent || e.EntityId == EntityId) return false;
                if (e is EntityPlayer ep)
                {
                    if (ep.PlayerUID == owner) return false;
                    var mode = ep.Player?.WorldData?.CurrentGameMode;
                    if (mode == EnumGameMode.Spectator || mode == EnumGameMode.Creative) return false;
                }
                return true;
            });
            return found != null;
        }

        void Trip()
        {
            fuseLeft = Math.Max(0.05f, NinjaToolsSystem.Config.TagTrapDelaySeconds * Mul(TrapDelayMulAttr));
            WatchedAttributes.SetBool("shinobiarts:tripped", true);
            World.PlaySoundAt(new AssetLocation("game:sounds/effect/fuse"), Pos.X, Pos.Y, Pos.Z, null, false, 16, 1f);
        }

        protected override void ImpactOnEntity(Entity target)
        {
            if (!Alive || exploded) return;
            if (World.Side == EnumAppSide.Server && !IsTrap)
            {
                EntityHit = true;
                Explode();
                return;
            }
            base.ImpactOnEntity(target);
        }

        void Explode()
        {
            if (exploded || World is not IServerWorldAccessor sworld) return;
            exploded = true;
            var cfg = NinjaToolsSystem.Config;
            string owner = WatchedAttributes.GetString(OwnerAttr);
            var pos = Pos.AsBlockPos;
            sworld.CreateExplosion(pos,
                cfg.TagBreaksBlocks ? EnumBlastType.RockBlast : EnumBlastType.EntityBlast,
                cfg.TagBreaksBlocks ? cfg.TagBlastRadius * Mul(BlastMulAttr) : 0,
                cfg.TagInjureRadius * Mul(InjureMulAttr),
                cfg.TagBlockDropChance,
                owner);
            Die(EnumDespawnReason.Death);
            if (Attributes.GetBool(LinkedAttr)) SetOffLinked(owner);
        }

        /// <summary>Linked Bombs: the owner's other untripped trap tags nearby go off too.</summary>
        void SetOffLinked(string owner)
        {
            if (string.IsNullOrEmpty(owner)) return;
            float r = FuinjutsuPerks.LinkRange;
            foreach (var other in World.GetEntitiesAround(Pos.XYZ, r, r, x => x is EntityExplosiveTag))
            {
                if (other is EntityExplosiveTag t && t != this && t.Alive && !t.exploded && t.IsTrap && t.fuseLeft < 0f
                    && t.WatchedAttributes.GetString(OwnerAttr) == owner)
                {
                    t.Trip();
                }
            }
        }

        void Sparks()
        {
            World.SpawnParticles(new SimpleParticleProperties(1, 2, ColorUtil.ToRgba(255, 255, 200, 80),
                Pos.XYZ.AddCopy(-0.05, 0, -0.05), Pos.XYZ.AddCopy(0.05, 0.1, 0.05),
                new Vec3f(-0.6f, 0.4f, -0.6f), new Vec3f(0.6f, 1.2f, 0.6f), 0.3f, 1f, 0.15f, 0.3f, EnumParticleModel.Cube)
            {
                VertexFlags = 200
            });
        }

        public override bool CanCollect(Entity byEntity) => false;

        public override ItemStack OnCollected(Entity byEntity) => null;
    }

    /// <summary>Kemuri Dama: bursts into a cloud of smoke wherever it lands.</summary>
    public class EntitySmokeBomb : EntityProjectile
    {
        bool popped;
        long spawnedMs;

        public override void Initialize(EntityProperties properties, ICoreAPI api, long InChunkIndex3d)
        {
            base.Initialize(properties, api, InChunkIndex3d);
            spawnedMs = World.ElapsedMilliseconds;
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (popped || !Alive || World.Side != EnumAppSide.Server) return;
            // Burst on landing, on hitting a creature, or after 6 s in the air (thrown off a cliff).
            if (Stuck || EntityHit || World.ElapsedMilliseconds - spawnedMs > 6000) Pop();
        }

        protected override void ImpactOnEntity(Entity target)
        {
            if (World.Side == EnumAppSide.Server && !popped)
            {
                EntityHit = true;
                Pop();
                return;
            }
            base.ImpactOnEntity(target);
        }

        void Pop()
        {
            if (popped) return;
            popped = true;
            NinjaToolsSystem.AddSmoke(Pos.XYZ.AddCopy(0, 0.5, 0));
            Die(EnumDespawnReason.Death);
        }

        public override bool CanCollect(Entity byEntity) => false;

        public override ItemStack OnCollected(Entity byEntity) => null;
    }
}
