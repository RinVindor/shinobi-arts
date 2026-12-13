using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Tuning for one element's bolt (saved in the config file).</summary>
    public class BoltStats
    {
        public float ChakraCost;
        public float Cooldown;
        public float Damage;
        public float Speed;          // blocks per second
        public float Range;          // blocks
        public float Gravity;        // blocks/s² pulling it down (earth arcs)
        public float StraightSeconds; // flies dead straight this long before gravity starts
        public float Knockback;      // push on hit
        public bool Pierce;          // keeps flying through enemies (wind)
        public float ChainDamage;    // jump to a second target (lightning)
        public float ChainRange;
        public float SlowAmount;     // 0..1 movement speed taken away on hit (1 = can't move)
        public float SlowSeconds;
        public bool Ignite;          // sets target burning (fire)
        public bool Extinguish;      // puts out a burning target (water)

        // Used by some of the D/C elemental jutsu (ElementalJutsu.cs).
        public int Count;            // projectiles per cast (spread)
        public float SpreadDegrees;  // fan half-width (spread)
        public float Duration;       // seconds (shield)
        public float DamageReduction;   // share of damage taken away while it lasts (shield)
        public float FirstHitReduction; // share taken from the first hit (shield)
        public float Radius;         // blast size in blocks (eruption)
        public float ProneBonus;     // extra damage to slowed/stunned targets (eruption)

        public BoltStats Clone() => (BoltStats)MemberwiseClone();
    }

    /// <summary>
    /// An elemental bolt: an invisible entity drawn in its element's style, by the
    /// effects renderer (JutsuFxSystem) for fire, lightning and water and with particles for the rest. The server moves it, checks hits and clashes with other bolts.
    /// Fire can light blocks and water douses them (config); Kazegama's blade fells the tree it hits.
    /// </summary>
    public class EntityElementBolt : Entity
    {
        public const string ClassName = "ShinobiElementBolt";

        public Entity Caster;
        public Vec3d Velocity = new Vec3d();
        public BoltStats Tuning;
        public float PvpAdvantageBonus = 0.25f;
        public Action<Entity> OnHitEntity;
        /// <summary>Kazegama: when above 0, a grown tree the blade runs into falls if it has at most this many blocks.</summary>
        public int FellTreeBlocks;

        float age;
        bool done;
        /// <summary>Client: the shared effects renderer draws this bolt (fire and lightning).</summary>
        bool drawnByFx;
        JutsuFxSystem fxSystem;
        readonly HashSet<long> alreadyHit = new();
        static readonly Random rand = new Random();

        public string Element
        {
            get => WatchedAttributes.GetString("element", NatureSystem.Fire);
            set => WatchedAttributes.SetString("element", value);
        }

        /// <summary>Water bolts put out fires within this many blocks of where they land; shark bolts within <see cref="SharkDouseRadius"/>.</summary>
        const float WaterDouseRadius = 1.5f, SharkDouseRadius = 2.5f;

        /// <summary>True for water bolts (plain water and the shark jutsu), which douse fires and burning targets.</summary>
        static bool IsWater(string element) => element == NatureSystem.Water || element == WaterFx.SharkLook;

        /// <summary>Watched attribute: how a bolt looks in flight (<see cref="BoltLook"/>).</summary>
        public const string LookAttr = "saBoltLook";

        public BoltLook Look
        {
            get => (BoltLook)WatchedAttributes.GetInt(LookAttr);
            set => WatchedAttributes.SetInt(LookAttr, (int)value);
        }

        public override bool IsInteractable => false;
        public override bool ApplyGravity => false;
        public override bool StoreWithChunk => false;

        static readonly byte[] FireLight = { 4, 6, 18 };
        static readonly byte[] SparkLight = { 42, 3, 16 };
        public override byte[] LightHsv
        {
            get => Element switch { NatureSystem.Fire => FireLight, NatureSystem.Lightning => SparkLight, _ => null };
            set { }
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (World.Side == EnumAppSide.Client) ClientTick();
            else ServerTick(dt);
        }

        // ---------------- Server ----------------

        void ServerTick(float dt)
        {
            if (done || !Alive || Tuning == null) return;

            age += dt;
            if (age > Tuning.Range / Math.Max(1f, Tuning.Speed) + 0.5f)
            {
                Burst(Pos.XYZ, false);
                return;
            }

            if (age > Tuning.StraightSeconds) Velocity.Y -= Tuning.Gravity * dt;

            Vec3d delta = Velocity * dt;
            int steps = Math.Max(1, (int)Math.Ceiling(delta.Length() / 0.25));
            Vec3d step = delta / steps;
            Vec3d p = Pos.XYZ;

            for (int i = 0; i < steps; i++)
            {
                p.Add(step);

                Entity hit = FindEntityAt(p);
                if (hit != null)
                {
                    alreadyHit.Add(hit.EntityId);
                    HitEntity(hit, Tuning.Damage, true);
                    if (!Tuning.Pierce)
                    {
                        Burst(p, true);
                        return;
                    }
                }

                if (IsSolidAt(p))
                {
                    if (FellTreeBlocks > 0) TryFellAt(p);
                    Burst(p - step, false);
                    return;
                }
            }

            Pos.SetPos(p);
            Pos.Motion.Set(Velocity.X / 60, Velocity.Y / 60, Velocity.Z / 60);

            CheckClash(p);
        }

        /// <summary>Two bolts meeting: the stronger element wins; equal ones cancel out.</summary>
        void CheckClash(Vec3d p)
        {
            var others = World.GetEntitiesAround(p, 1.2f, 1.2f, e => e is EntityElementBolt b && b != this && !b.done && b.Caster != Caster);
            foreach (EntityElementBolt other in others)
            {
                bool iWin = NatureSystem.Beats(Element, other.Element);
                bool theyWin = NatureSystem.Beats(other.Element, Element);
                if (!theyWin) other.Burst(other.Pos.XYZ, true);
                if (!iWin) { Burst(p, true); return; }
            }
        }

        /// <summary>Kazegama's blade cuts down the grown tree it runs into (claims respected, size capped by mastery).</summary>
        void TryFellAt(Vec3d p)
        {
            if (World.Api is not ICoreServerAPI sapi) return;
            var pos = new BlockPos((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z), Pos.Dimension);
            if (!PlantCutting.IsNaturalLog(World.BlockAccessor.GetBlock(pos))) return;
            PlantCutting.TryFell(sapi, (Caster as EntityPlayer)?.Player as IServerPlayer, pos, FellTreeBlocks);
        }

        bool IsSolidAt(Vec3d p)
        {
            var pos = new BlockPos((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z), Pos.Dimension);
            var block = World.BlockAccessor.GetBlock(pos);
            var boxes = block?.GetCollisionBoxes(World.BlockAccessor, pos);
            if (boxes == null) return false;

            double lx = p.X - pos.X, ly = p.Y - pos.Y, lz = p.Z - pos.Z;
            foreach (var b in boxes)
            {
                if (b != null && b.Contains(lx, ly, lz)) return true;
            }
            return false;
        }

        bool IsTarget(Entity e) => e != this && e != Caster && e.Alive && e.IsInteractable
            && e is not EntityElementBolt && !alreadyHit.Contains(e.EntityId);

        Entity FindEntityAt(Vec3d p)
        {
            return World.GetNearestEntity(p, 3, 3, e =>
            {
                if (!IsTarget(e)) return false;
                var box = e.SelectionBox ?? e.CollisionBox;
                if (box == null) return false;
                const double pad = 0.25;
                return p.X >= e.Pos.X + box.X1 - pad && p.X <= e.Pos.X + box.X2 + pad
                    && p.Y >= e.Pos.Y + box.Y1 - pad && p.Y <= e.Pos.Y + box.Y2 + pad
                    && p.Z >= e.Pos.Z + box.Z1 - pad && p.Z <= e.Pos.Z + box.Z2 + pad;
            });
        }

        void HitEntity(Entity target, float damage, bool primary)
        {
            ApplyHit(World, this, Caster, Element, Tuning, PvpAdvantageBonus, target, damage);

            if (primary)
            {
                OnHitEntity?.Invoke(target);
                if (Tuning.ChainDamage > 0) Chain(target);
            }
        }

        /// <summary>
        /// Damage and side effects (burning, soaking, slowing) of an elemental hit, shared by bolts and rays.
        /// <paramref name="source"/> is what struck (the bolt, or the caster for a ray).
        /// </summary>
        public static void ApplyHit(IWorldAccessor world, Entity source, Entity caster, string element, BoltStats tuning, float pvpAdvantageBonus, Entity target, float damage)
        {
            // Element advantage against other ninjas.
            if (target is EntityPlayer && NatureSystem.Beats(element, NatureSystem.GetPrimary(target)))
            {
                damage *= 1f + pvpAdvantageBonus;
            }

            var src = new DamageSource
            {
                Source = caster is EntityPlayer ? EnumDamageSource.Player : EnumDamageSource.Entity,
                SourceEntity = source,
                CauseEntity = caster,
                Type = element switch
                {
                    NatureSystem.Fire => EnumDamageType.Fire,
                    NatureSystem.Lightning => EnumDamageType.Electricity,
                    NatureSystem.Earth => EnumDamageType.BluntAttack,
                    NatureSystem.Wind => EnumDamageType.SlashingAttack,
                    "ice" => EnumDamageType.Frost, // Hyōtan darts
                    _ => EnumDamageType.BluntAttack
                },
                KnockbackStrength = KnockbackCompat.Strength(tuning.Knockback)
            };
            target.ReceiveDamage(src, damage);

            if (tuning.Ignite) target.Ignite();
            if (tuning.Extinguish || IsWater(element)) target.IsOnFire = false;
            if (tuning.SlowAmount > 0 && tuning.SlowSeconds > 0) Slow(world, target, tuning.SlowAmount, tuning.SlowSeconds);
        }

        static void Slow(IWorldAccessor world, Entity target, float amount, float seconds)
        {
            target.Stats.Set("walkspeed", "shinobiarts-slow", -Math.Clamp(amount, 0f, 1f), false);
            var sapi = world.Api as ICoreServerAPI;
            sapi?.Event.RegisterCallback(_ =>
            {
                if (target.Alive) target.Stats.Remove("walkspeed", "shinobiarts-slow");
            }, (int)(seconds * 1000));
        }

        /// <summary>Lightning: jump to the nearest other enemy.</summary>
        void Chain(Entity first)
        {
            var next = World.GetNearestEntity(first.Pos.XYZ, Tuning.ChainRange, Tuning.ChainRange, e => IsTarget(e) && e != first);
            if (next == null) return;

            alreadyHit.Add(next.EntityId);
            HitEntity(next, Tuning.ChainDamage, false);

            // A crackling arc between the two.
            Vec3d a = first.Pos.XYZ.Add(0, first.LocalEyePos.Y * 0.7, 0);
            Vec3d b = next.Pos.XYZ.Add(0, next.LocalEyePos.Y * 0.7, 0);
            if (World.Api is ICoreServerAPI sapi && JutsuFxSystem.HasLook(Element)) JutsuFxSystem.SendChain(sapi, Element, a, b);
            else ChainParticles(World, a, b);
        }

        /// <summary>The particle line chain lightning used before the effects renderer (now its fallback).</summary>
        public static void ChainParticles(IWorldAccessor world, Vec3d a, Vec3d b)
        {
            int n = (int)Math.Max(4, a.DistanceTo(b) * 4);
            for (int i = 0; i <= n; i++)
            {
                Vec3d q = a + (b - a) * (i / (double)n);
                world.SpawnParticles(new SimpleParticleProperties(2, 3, ColorUtil.ToRgba(255, 210, 220, 255),
                    q.AddCopy(-0.1, -0.1, -0.1), q.AddCopy(0.1, 0.1, 0.1), new Vec3f(-0.3f, -0.3f, -0.3f), new Vec3f(0.3f, 0.3f, 0.3f),
                    0.25f, 0f, 0.15f, 0.3f, EnumParticleModel.Cube)
                { VertexFlags = 255 });
            }
        }

        /// <summary>Impact effect and sound, then remove. Water puts out fires and fire can light blocks (config); nothing else changes blocks.</summary>
        void Burst(Vec3d at, bool hitSomething)
        {
            if (done) return;
            done = true;

            if (World.Api is ICoreServerAPI sapi && JutsuFxSystem.HasLook(Element)) JutsuFxSystem.SendImpact(sapi, Element, at, hitSomething);
            else BurstParticles(World, Element, at);
            IPlayer casterPlayer = (Caster as EntityPlayer)?.Player;
            if (IsWater(Element)) WaterDouse.Around(World, at, Element == WaterFx.SharkLook ? SharkDouseRadius : WaterDouseRadius, casterPlayer);
            if (Element == NatureSystem.Fire && World.Api is ICoreServerAPI fireApi)
            {
                var cfg = fireApi.ModLoader.GetModSystem<ChakraSystem>()?.Config;
                if (cfg != null)
                {
                    FireIgnite.Around(World, cfg, at, cfg.FireJutsuIgniteRadius, Caster, cfg.FireJutsuMaxFires);
                    if (cfg.FireJutsuMeltsSnow) SnowMelt.Around(World, at, cfg.FireJutsuIgniteRadius + 0.5f, casterPlayer);
                }
            }

            string sound = Element switch
            {
                NatureSystem.Water or WaterFx.SharkLook => "sounds/environment/largesplash1",
                "ice" => "sounds/block/glass",
                NatureSystem.Wind => "sounds/effect/swoosh",
                _ => hitSomething ? "sounds/effect/smallexplosion" : "sounds/effect/extinguish1"
            };
            World.PlaySoundAt(new AssetLocation("game", sound), at.X, at.Y, at.Z, null, true, 24, 0.6f);

            Die(EnumDespawnReason.Removed);
        }

        /// <summary>Impact particles for an element: used by the elements the effects renderer does not draw, and as its fallback.</summary>
        public static void BurstParticles(IWorldAccessor world, string element, Vec3d at)
        {
            var (c1, c2) = Colors(element);
            var burst = new SimpleParticleProperties(
                30, 45, c1,
                at.AddCopy(-0.4, -0.4, -0.4), at.AddCopy(0.4, 0.4, 0.4),
                new Vec3f(-3f, -1f, -3f), new Vec3f(3f, 4f, 3f),
                0.5f, element == NatureSystem.Earth || element == NatureSystem.Water ? 0.6f : -0.1f,
                0.3f, 1.0f, element == NatureSystem.Earth ? EnumParticleModel.Cube : EnumParticleModel.Quad)
            {
                VertexFlags = Glows(element) ? 255 : 0,
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -0.8f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -200f)
            };
            world.SpawnParticles(burst);

            var puff = new SimpleParticleProperties(
                10, 15, c2,
                at.AddCopy(-0.3, -0.3, -0.3), at.AddCopy(0.3, 0.3, 0.3),
                new Vec3f(-0.5f, 0.3f, -0.5f), new Vec3f(0.5f, 1.2f, 0.5f),
                1.2f, -0.05f, 0.5f, 1.2f, EnumParticleModel.Quad)
            {
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -80f)
            };
            world.SpawnParticles(puff);
        }

        // ---------------- Look (both sides use these) ----------------

        static bool Glows(string element) => element == NatureSystem.Fire || element == NatureSystem.Lightning;

        /// <summary>Main and secondary colours for an element (alpha, r, g, b).</summary>
        static (int, int) Colors(string element) => element switch
        {
            NatureSystem.Water => (ColorUtil.ToRgba(220, 80, 150, 255), ColorUtil.ToRgba(120, 200, 230, 255)),
            WaterFx.SharkLook => (ColorUtil.ToRgba(230, 70, 130, 255), ColorUtil.ToRgba(150, 210, 235, 255)),
            "ice" => (ColorUtil.ToRgba(240, 255, 250, 235), ColorUtil.ToRgba(160, 245, 220, 190)),
            NatureSystem.Earth => (ColorUtil.ToRgba(255, 120, 95, 70), ColorUtil.ToRgba(110, 150, 130, 100)),
            NatureSystem.Wind => (ColorUtil.ToRgba(140, 210, 255, 220), ColorUtil.ToRgba(70, 240, 255, 245)),
            NatureSystem.Lightning => (ColorUtil.ToRgba(255, 200, 215, 255), ColorUtil.ToRgba(140, 160, 170, 255)),
            _ => (ColorUtil.ToRgba(255, 255, 140, 30), ColorUtil.ToRgba(120, 50, 50, 50))
        };

        void ClientTick()
        {
            Vec3d p = Pos.XYZ;
            // Fire, lightning and water: the effects renderer draws the bolt; fire and lightning keep a few embers or sparks as particles.
            if (JutsuFxSystem.HasLook(Element))
            {
                var fx = fxSystem ??= World.Api.ModLoader.GetModSystem<JutsuFxSystem>();
                if (!drawnByFx && fx != null) drawnByFx = fx.TrackBolt(this);
                if (drawnByFx && fx.Active)
                {
                    if (Element == NatureSystem.Lightning) LightningFx.FlightSparks(World, p);
                    else if (Element == NatureSystem.Fire) FireFx.FlightEmbers(World, p);
                    return;
                }
            }
            switch (Element)
            {
                case NatureSystem.Water: DrawWater(p); break;
                case WaterFx.SharkLook: DrawShark(p); break;
                case "ice": DrawIce(p); break;
                case NatureSystem.Earth: DrawEarth(p); break;
                case NatureSystem.Wind: DrawWind(p); break;
                case NatureSystem.Lightning: DrawLightning(p); break;
                default: DrawFire(p); break;
            }
        }

        void Spawn(int min, int max, int color, Vec3d p, double spread, float vel, float life, float grav, float minSize, float maxSize,
            EnumParticleModel model, int glow, float sizeEvolve = -0.5f, float fade = -150f)
        {
            World.SpawnParticles(new SimpleParticleProperties(min, max, color,
                p.AddCopy(-spread, -spread, -spread), p.AddCopy(spread, spread, spread),
                new Vec3f(-vel, -vel, -vel), new Vec3f(vel, vel, vel),
                life, grav, minSize, maxSize, model)
            {
                VertexFlags = glow,
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, sizeEvolve),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, fade)
            });
        }

        void DrawFire(Vec3d p)
        {
            Spawn(4, 6, ColorUtil.ToRgba(255, 255, 210, 90), p, 0.12, 0.1f, 0.12f, 0f, 0.6f, 0.9f, EnumParticleModel.Quad, 255, -0.5f, 0);
            Spawn(6, 9, ColorUtil.ToRgba(230, 255, 110 + rand.Next(40), 20), p, 0.25, 0.4f, 0.3f, -0.05f, 0.35f, 0.7f, EnumParticleModel.Quad, 220, -0.6f, -180f);
            Spawn(1, 3, ColorUtil.ToRgba(255, 255, 170, 40), p, 0.2, 0.6f, 0.8f, 0.3f, 0.08f, 0.15f, EnumParticleModel.Cube, 255, 0, 0);
        }

        void DrawWater(Vec3d p)
        {
            Spawn(5, 7, ColorUtil.ToRgba(230, 90, 160, 255), p, 0.15, 0.1f, 0.15f, 0f, 0.5f, 0.8f, EnumParticleModel.Quad, 40, -0.4f, -100f);
            Spawn(4, 6, ColorUtil.ToRgba(160, 170, 220, 255), p, 0.25, 0.3f, 0.3f, 0f, 0.3f, 0.5f, EnumParticleModel.Quad, 20, -0.5f, -200f);
            Spawn(2, 4, ColorUtil.ToRgba(200, 120, 190, 255), p, 0.2, 0.5f, 0.6f, 1.0f, 0.06f, 0.12f, EnumParticleModel.Cube, 0, 0, 0); // dripping droplets
        }

        /// <summary>Hyōtan: a small white-blue ice dart.</summary>
        void DrawIce(Vec3d p)
        {
            Spawn(2, 3, ColorUtil.ToRgba(255, 255, 250, 235), p, 0.05, 0.02f, 0.12f, 0f, 0.25f, 0.35f, EnumParticleModel.Cube, 60, -0.3f, 0);
            Spawn(2, 4, ColorUtil.ToRgba(150, 255, 230, 200), p, 0.15, 0.2f, 0.25f, 0f, 0.15f, 0.3f, EnumParticleModel.Quad, 30, -0.5f, -200f);
        }

        /// <summary>Suikōdan: a big body of water with a dark fin and tail spray.</summary>
        void DrawShark(Vec3d p)
        {
            Vec3d dir = Pos.Motion.Length() > 0.0001 ? Pos.Motion.Clone().Normalize() : new Vec3d(1, 0, 0);
            Spawn(8, 11, ColorUtil.ToRgba(230, 70, 130, 240), p, 0.35, 0.1f, 0.15f, 0f, 0.7f, 1.0f, EnumParticleModel.Quad, 30, -0.4f, -100f); // body
            Spawn(2, 3, ColorUtil.ToRgba(240, 50, 80, 150), p.AddCopy(0, 0.55, 0), 0.08, 0.05f, 0.12f, 0f, 0.3f, 0.45f, EnumParticleModel.Cube, 0, -0.3f, 0); // fin
            Spawn(3, 5, ColorUtil.ToRgba(200, 255, 255, 255), p.AddCopy(0.3, 0.3, 0.3), 0.1, 0.2f, 0.1f, 0f, 0.25f, 0.4f, EnumParticleModel.Quad, 60, -0.5f, -200f); // eyes/teeth glint
            Spawn(5, 8, ColorUtil.ToRgba(180, 140, 200, 255), p.AddCopy(-dir.X * 0.8, -dir.Y * 0.8, -dir.Z * 0.8), 0.3, 0.6f, 0.5f, 1.0f, 0.08f, 0.16f, EnumParticleModel.Cube, 0, 0, 0); // spray
        }

        void DrawEarth(Vec3d p)
        {
            Spawn(2, 3, ColorUtil.ToRgba(255, 110, 90, 70), p, 0.12, 0.05f, 0.1f, 0f, 0.5f, 0.6f, EnumParticleModel.Cube, 0, 0, 0);       // the stone
            Spawn(1, 2, ColorUtil.ToRgba(255, 140, 120, 95), p, 0.2, 0.3f, 0.5f, 0.8f, 0.08f, 0.15f, EnumParticleModel.Cube, 0, 0, 0);  // chips
            Spawn(2, 3, ColorUtil.ToRgba(90, 160, 140, 110), p, 0.25, 0.2f, 0.8f, -0.02f, 0.3f, 0.6f, EnumParticleModel.Quad, 0, 0.6f, -60f); // dust
        }

        void DrawWind(Vec3d p)
        {
            Spawn(5, 8, ColorUtil.ToRgba(120, 215, 255, 225), p, 0.3, 0.8f, 0.25f, 0f, 0.3f, 0.6f, EnumParticleModel.Quad, 30, -0.5f, -250f);
            Spawn(3, 5, ColorUtil.ToRgba(80, 245, 255, 250), p, 0.45, 1.2f, 0.35f, 0f, 0.15f, 0.3f, EnumParticleModel.Quad, 0, 0.3f, -200f);
        }

        void DrawLightning(Vec3d p)
        {
            Spawn(4, 6, ColorUtil.ToRgba(255, 230, 235, 255), p, 0.08, 0.05f, 0.08f, 0f, 0.4f, 0.6f, EnumParticleModel.Quad, 255, -0.5f, 0);
            Spawn(6, 10, ColorUtil.ToRgba(255, 170, 190, 255), p, 0.35, 1.5f, 0.12f, 0f, 0.05f, 0.12f, EnumParticleModel.Cube, 255, 0, 0); // crackle
        }
    }
}




