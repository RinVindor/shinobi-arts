using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Nara clan Shadow Possession (Kagemane no Jutsu): the caster's shadow runs along the ground to a target, and once
    /// it arrives the target copies the caster's movements until the hold runs out, the chakra runs dry or the target
    /// struggles free. This class holds the catalog entries and the cost, range and duration formulas; the live holds
    /// are run by <see cref="ShadowPossessionSystem"/>.
    /// </summary>
    public static class ShadowPossession
    {
        public const string Code = "kagemane";

        public const string Clan = "nara";

        /// <summary>Watched attribute on a held player: the caster's name, empty when free.</summary>
        public const string HeldAttr = "shinobiarts:shadowheld";

        /// <summary>Watched attribute on a caster: true while their shadow is out.</summary>
        public const string OutAttr = "shinobiarts:shadowout";

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = Code,
                English = "Shadow Imitation Technique",
                Romaji = "Kagemane no Jutsu",
                Rank = "C",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true
            };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = Code,
                Name = "Shadow Possession",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 3,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Clan = Clan
            };
        }

        /// <summary>Text for the proficiency screen: what gets better as the jutsu is mastered (null for other codes).</summary>
        public static string Improves(string code)
        {
            if (!(code == Code))
            {
                return null;
            }
            return "longer reach, holds longer, faster shadow, shorter cooldown, cheaper; at Master you no longer share damage with the target; seals become automatic at Adept";
        }

        /// <summary>True while the entity is a player held by someone's shadow.</summary>
        public static bool IsHeld(Entity e)
        {
            return !string.IsNullOrEmpty(e?.WatchedAttributes.GetString(HeldAttr));
        }

        /// <summary>True while the entity's own shadow is out (extending or holding).</summary>
        public static bool IsOut(Entity e)
        {
            return e?.WatchedAttributes.GetBool(OutAttr) ?? false;
        }

        // Chakra cost multiplier from proficiency and Ninjutsu branch perks.
        private static float Eff(Entity e)
        {
            return ProficiencySystem.CostMul(e, Code) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);
        }

        /// <summary>Chakra to cast; each size category of the target above human size adds to it.</summary>
        public static float Cost(ShinobiConfig cfg, Entity e, int sizeCats = 0)
        {
            return (cfg.ShadowChakraCost + cfg.ShadowCostPerSize * Math.Max(0, sizeCats)) * Eff(e);
        }

        /// <summary>Chakra per second while holding; half as much again for each size category of the target.</summary>
        public static float Drain(ShinobiConfig cfg, Entity e, int sizeCats = 0)
        {
            return cfg.ShadowHoldChakraPerSecond * (1f + 0.5f * Math.Max(0, sizeCats)) * Eff(e);
        }

        /// <summary>Reach of the shadow in good light, before the light of the moment is applied.</summary>
        public static float Range(ShinobiConfig cfg, Entity e)
        {
            return (cfg.ShadowRange + cfg.ShadowRangePerTier * ProficiencySystem.GetTier(e, Code)) * JutsuMods.ReachMul(e, Code);
        }

        public static float Cooldown(ShinobiConfig cfg, Entity e)
        {
            return cfg.ShadowCooldown * Math.Max(0.2f, 2f - ProficiencySystem.Power(e, Code)) * JutsuMods.CooldownMul(e, Code);
        }

        /// <summary>How long a creature stays held.</summary>
        public static float HoldSeconds(ShinobiConfig cfg, Entity e)
        {
            return cfg.ShadowHoldSeconds * ProficiencySystem.Power(e, Code) * JutsuMods.DurationMul(e, Code);
        }

        /// <summary>
        /// How long a player stays held: a minimum that grows with the caster's tier, plus extra seconds for the chakra
        /// the caster has over the victim, capped at the creature hold time.
        /// </summary>
        public static float PlayerHoldSeconds(ShinobiConfig cfg, Entity caster, Entity victim)
        {
            float minSeconds = cfg.ShadowPlayerMinSeconds + ProficiencySystem.GetTier(caster, Code);
            float extraSeconds = (ChakraSystem.GetCurrent(caster) - ChakraSystem.GetCurrent(victim)) / Math.Max(0.1f, cfg.ShadowChakraPerExtraSecond);
            return Math.Clamp(minSeconds + Math.Max(0f, extraSeconds), minSeconds, Math.Max(minSeconds, HoldSeconds(cfg, caster)));
        }

        /// <summary>How fast the shadow runs along the ground, in blocks per second.</summary>
        public static float Speed(ShinobiConfig cfg, Entity e)
        {
            return cfg.ShadowExtendSpeed * ProficiencySystem.Power(e, Code);
        }

        /// <summary>
        /// Light level at the entity: the brighter of its feet and head block (block and sky light at full day), or the
        /// light carried by a nearby player (a held torch), fading by one level per block.
        /// </summary>
        public static int LightAt(IWorldAccessor world, Entity e)
        {
            IBlockAccessor blockAccessor = world.BlockAccessor;
            BlockPos pos = e.Pos.AsBlockPos;
            int lightLevel = blockAccessor.GetLightLevel(pos, EnumLightLevelType.MaxTimeOfDayLight);
            pos.Up();
            lightLevel = Math.Max(lightLevel, blockAccessor.GetLightLevel(pos, EnumLightLevelType.MaxTimeOfDayLight));
            IPlayer[] players = world.AllOnlinePlayers;
            for (int i = 0; i < players.Length; i++)
            {
                EntityPlayer carrier = players[i].Entity;
                if (carrier == null || carrier.Pos.Dimension != e.Pos.Dimension)
                {
                    continue;
                }
                byte[] lightHsv = carrier.LightHsv;
                if (lightHsv != null && lightHsv.Length >= 3 && lightHsv[2] != 0)
                {
                    double distance = carrier.Pos.DistanceTo(e.Pos.XYZ);
                    // lightHsv[2] is the brightness of the carried light.
                    if (!(distance > (int)lightHsv[2]))
                    {
                        lightLevel = Math.Max(lightLevel, lightHsv[2] - (int)distance);
                    }
                }
            }
            return lightLevel;
        }

        /// <summary>
        /// Reach of the shadow where the caster stands now. Too dark (at both caster and target, when a target is given)
        /// cuts it to the dark range; in open sunlight, long shadows at dawn and dusk stretch it and the short shadows at
        /// noon shrink it. <paramref name="light"/> names the case: "normal", "dark", "dusk" or "noon".
        /// </summary>
        public static float RangeHere(ShinobiConfig cfg, IWorldAccessor world, Entity e, out string light, Entity target = null)
        {
            float range = Range(cfg, e);
            light = "normal";
            BlockPos pos = e.Pos.AsBlockPos;
            IBlockAccessor blockAccessor = world.BlockAccessor;
            int lightLevel = LightAt(world, e);
            if (target != null && lightLevel < cfg.ShadowMinLight)
            {
                lightLevel = Math.Max(lightLevel, LightAt(world, target));
            }
            if (lightLevel < cfg.ShadowMinLight)
            {
                light = "dark";
                return Math.Min(range, cfg.ShadowDarkRange);
            }
            // Only under open sky: the sun's height decides how long shadows are.
            if (blockAccessor.GetLightLevel(pos, EnumLightLevelType.OnlySunLight) >= 14)
            {
                Vec3f sun = world.Calendar.GetSunPosition(e.Pos.XYZ, world.Calendar.TotalDays);
                double sunLength = Math.Sqrt(sun.X * sun.X + sun.Y * sun.Y + sun.Z * sun.Z);
                // Sine of the sun's elevation.
                double sunHeight = ((sunLength > 0.0001) ? (sun.Y / sunLength) : 0.0);
                if (sunHeight > 0.02 && sunHeight < 0.35)
                {
                    light = "dusk";
                    range *= cfg.ShadowDuskRangeMul;
                }
                else if (sunHeight > 0.85)
                {
                    light = "noon";
                    range *= cfg.ShadowNoonRangeMul;
                }
            }
            return range;
        }

        /// <summary>
        /// How many size steps the entity is above a human: each step is eight times the collision box volume of a
        /// player (0.666 cubic blocks). 0 for human size or smaller.
        /// </summary>
        public static int SizeCategories(Entity v)
        {
            Cuboidf box = v?.CollisionBox;
            if (box == null)
            {
                return 0;
            }
            double volume = Math.Max(0.01, (box.X2 - box.X1) * (box.Z2 - box.Z1) * (box.Y2 - box.Y1));
            double humanVolume = 0.666;
            return Math.Max(0, (int)Math.Round(Math.Log(volume / humanVolume, 2.0) / 3.0));
        }

        /// <summary>Horizontal facing angle in radians. Players use their view direction, since their yaw lags behind the camera.</summary>
        public static float Facing(Entity e)
        {
            if (e is EntityPlayer)
            {
                Vec3f view = e.Pos.GetViewVector();
                return (float)Math.Atan2(view.X, view.Z);
            }
            return e.Pos.Yaw;
        }

        /// <summary>Wraps an angle in radians into -pi to pi.</summary>
        public static float WrapAngle(float a)
        {
            while (a > MathF.PI)
            {
                a -= GameMath.TWOPI;
            }
            while (a < -MathF.PI)
            {
                a += GameMath.TWOPI;
            }
            return a;
        }

        /// <summary>
        /// Moves the entity sideways by (dx, dz) without walking into blocks: tries the full step, then a step up a
        /// block for an entity on the ground, then each axis alone. Returns false when nothing fits.
        /// </summary>
        public static bool TryShift(IWorldAccessor world, Entity e, double dx, double dz)
        {
            if (Math.Abs(dx) < 1E-05 && Math.Abs(dz) < 1E-05)
            {
                return false;
            }
            Cuboidf box = e.CollisionBox;
            if (box == null)
            {
                return false;
            }
            CollisionTester ct = world.CollisionTester;
            IBlockAccessor ba = world.BlockAccessor;
            EntityPos p = e.Pos;
            Vec3d newPos = Try(dx, 0.0, dz) ?? (e.OnGround ? Try(dx, 1.05, dz) : null) ?? Try(dx, 0.0, 0.0) ?? Try(0.0, 0.0, dz);
            if (newPos == null)
            {
                return false;
            }
            p.SetPos(newPos);
            return true;

            // The offset position, or null when the entity's box would collide there.
            Vec3d Try(double x, double y, double z)
            {
                Vec3d candidate = new Vec3d(p.X + x, p.Y + y, p.Z + z);
                if (!ct.IsColliding(ba, box, candidate, alsoCheckTouch: false))
                {
                    return candidate;
                }
                return null;
            }
        }
    }

    /// <summary>
    /// Runs Shadow Possession. On the server it tracks each cast from the moment the shadow leaves the caster until it
    /// is released, moves held creatures (and sends held players their moves), shares damage between caster and target,
    /// and tells nearby clients where each shadow is. On the client it keeps those shadows for <see cref="ShadowRenderer"/>,
    /// applies the moves sent to the local player and roots them in place while held.
    /// </summary>
    public class ShadowPossessionSystem : ModSystem
    {
        /// <summary>One cast on the server, from shadow out to release.</summary>
        private class Hold
        {
            public EntityPlayer Caster;

            public Entity Target;

            /// <summary>0 ended, 1 the shadow is running to the target, 2 the target is held.</summary>
            public int State;

            /// <summary>How far the shadow has run so far, in blocks.</summary>
            public double Length;

            public float Speed;

            public int SizeCats;

            public long HoldUntilMs;

            /// <summary>Caster position and facing at the last mimic step, to work out how far they moved since.</summary>
            public double LastX;

            public double LastZ;

            public float LastFacing;

            /// <summary>Target facing minus caster facing at capture; the caster's moves are turned by this angle.</summary>
            public float Theta;

            public float Range;

            public long NextRangeMs;

            public long NextPathMs;

            public long NextSyncMs;

            /// <summary>Hold chakra built up since the last payment; it is paid in half-second chunks.</summary>
            public float DrainOwed;
        }

        /// <summary>A shadow as the client knows it from <see cref="ShadowStatePacket"/>s, for drawing.</summary>
        internal class ClientShadow
        {
            public long CasterId;

            public long TargetId;

            public int State;

            public double Length;

            public float Speed;

            /// <summary>When the last length was received; the shadow is drawn as still running from there.</summary>
            public long RecvMs;

            public long SeenMs;

            /// <summary>True once released: the shadow is drawn pulling back from <see cref="EndFrom"/> since <see cref="EndMs"/>.</summary>
            public bool Ending;

            public double EndFrom;

            public long EndMs;
        }

        public const string ChannelName = "shinobiarts-shadow";

        // Stat modifier key for the walk speed lock on held players.
        private const string RootKey = "shinobiarts-shadow";

        private ICoreServerAPI sapi;

        private ICoreClientAPI capi;

        private static ShadowPossessionSystem instance;

        private readonly Dictionary<long, Hold> byCaster = new Dictionary<long, Hold>();

        private readonly Dictionary<long, Hold> byTarget = new Dictionary<long, Hold>();

        private readonly Dictionary<string, long> lastCastMs = new Dictionary<string, long>();

        // Entities whose AI task manager or health behaviour already has our handler, so it is added only once.
        private readonly ConditionalWeakTable<Entity, object> aiHooked = new ConditionalWeakTable<Entity, object>();

        private readonly ConditionalWeakTable<Entity, object> hurtHooked = new ConditionalWeakTable<Entity, object>();

        private static readonly object Mark = new object();

        private IServerNetworkChannel serverChannel;

        // Set while shared damage is being dealt, so the damage handler on the other side does not share it back.
        [ThreadStatic]
        private static bool sharing;

        internal readonly Dictionary<long, ClientShadow> shadows = new Dictionary<long, ClientShadow>();

        private ShadowRenderer renderer;

        private long clientTickId;

        private long rootTickId;

        private ShinobiConfig Config
        {
            get
            {
                ICoreAPI api = sapi;
                return (api ?? capi).ModLoader.GetModSystem<ChakraSystem>().Config;
            }
        }

        public override double ExecuteOrder()
        {
            return 0.1;
        }

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<ShadowStatePacket>().RegisterMessageType<ShadowMimicPacket>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            instance = this;
            serverChannel = api.Network.GetChannel(ChannelName);
            api.Event.RegisterGameTickListener(ServerTick, 50);
            // A player may have logged out while held or casting; clear the leftover attributes and speed lock.
            api.Event.PlayerJoin += (IServerPlayer p) =>
            {
                FreePlayer(p?.Entity);
            };
            api.Event.PlayerDeath += (IServerPlayer p, DamageSource ds) =>
            {
                EndAllFor(p?.Entity, null);
            };
            api.Event.PlayerLeave += (IServerPlayer p) =>
            {
                EndAllFor(p?.Entity, null);
            };
        }

        /// <summary>Damage multiplier for attacks by <paramref name="attacker"/>: 0 while it is held by a shadow, else 1.</summary>
        public static float DamageDealtMul(Entity attacker)
        {
            ShadowPossessionSystem system = instance;
            if (system == null || attacker == null)
            {
                return 1f;
            }
            if (!system.byTarget.TryGetValue(attacker.EntityId, out var hold) || hold.State != 2 || hold.Target != attacker)
            {
                return 1f;
            }
            return 0f;
        }

        public bool IsCasting(Entity e)
        {
            if (e != null)
            {
                return byCaster.ContainsKey(e.EntityId);
            }
            return false;
        }

        public void LetGo(IServerPlayer player)
        {
            if (player?.Entity != null && byCaster.TryGetValue(player.Entity.EntityId, out var hold))
            {
                End(hold, "You release the shadow.");
            }
        }

        /// <summary>
        /// The ability key was pressed: releases the caster's current shadow, or sends a new one at the creature or player
        /// the caster aims at (<paramref name="packet"/> carries the aim direction).
        /// </summary>
        public void Cast(IServerPlayer player, ToggleAbilityPacket packet)
        {
            EntityPlayer caster = player.Entity;
            ShinobiConfig config = Config;
            bool testMode = TestMode.On(caster);
            long now = sapi.World.ElapsedMilliseconds;
            if (byCaster.TryGetValue(caster.EntityId, out var current))
            {
                End(current, "You release the shadow.");
                return;
            }
            if (!testMode && lastCastMs.TryGetValue(player.PlayerUID, out var lastCast) && now - lastCast < ShadowPossession.Cooldown(config, caster) * 1000f)
            {
                player.SendIngameError("shinobiarts-cooldown", "Shadow Possession is not ready yet.");
                return;
            }
            float range = ShadowPossession.RangeHere(config, sapi.World, caster, out var light);
            Vec3d aim = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
            if (aim.Length() < 0.5)
            {
                aim = caster.Pos.GetViewVector().ToVec3d();
            }
            aim.Normalize();
            Entity target = FindLookedAt(caster, aim, range, config.ShadowAimDegrees);
            // Dark where the caster stands: a target standing in light still has a shadow to catch.
            if (target == null && light == "dark")
            {
                Entity litTarget = FindLookedAt(caster, aim, ShadowPossession.Range(config, caster), config.ShadowAimDegrees);
                if (litTarget != null)
                {
                    float litRange = ShadowPossession.RangeHere(config, sapi.World, caster, out var litLight, litTarget);
                    if (litLight != "dark" && litTarget.Pos.HorDistanceTo(caster.Pos.X, caster.Pos.Z) <= litRange)
                    {
                        target = litTarget;
                        range = litRange;
                        light = litLight;
                    }
                }
            }
            if (target == null)
            {
                player.SendIngameError("shinobiarts-notarget", (light == "dark") ? "It's too dark: your shadow barely leaves your feet. Find some light." : $"No one within reach of your shadow ({range:0.#} blocks here).");
                return;
            }
            if (byTarget.ContainsKey(target.EntityId))
            {
                player.SendIngameError("shinobiarts-notarget", "Their shadow is already bound.");
                return;
            }
            ShadowPath.Build(sapi.World.BlockAccessor, caster.Pos.XYZ, target.Pos.XYZ, range + 2f, caster.Pos.Dimension, out var blocked);
            if (blocked)
            {
                player.SendIngameError("shinobiarts-blocked", "Something stands in your shadow's way.");
                return;
            }
            int sizeCats = ShadowPossession.SizeCategories(target);
            if (!sapi.ModLoader.GetModSystem<ChakraSystem>().TrySpendExact(caster, ShadowPossession.Cost(config, caster, sizeCats), config.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }
            lastCastMs[player.PlayerUID] = now;
            JutsuCooldowns.Start(player, ShadowPossession.Code, ShadowPossession.Cooldown(config, caster));
            Hold hold = new Hold
            {
                Caster = caster,
                Target = target,
                State = 1,
                Length = 0.0,
                Speed = ShadowPossession.Speed(config, caster),
                SizeCats = sizeCats,
                Range = range,
                NextRangeMs = now + 500,
                NextPathMs = now + 250,
                NextSyncMs = now + 1000
            };
            byCaster[caster.EntityId] = hold;
            byTarget[target.EntityId] = hold;
            caster.WatchedAttributes.SetBool(ShadowPossession.OutAttr, value: true);
            Broadcast(hold);
            Vec3d casterPos = caster.Pos.XYZ;
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/latch"), casterPos.X, casterPos.Y, casterPos.Z, null, randomizePitch: true, 12f, 0.5f);
            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(caster, SkillSystem.Ninjutsu, config.ShadowCastXp);
            sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(caster, ShadowPossession.Code, config.ProficiencyPerBoltCast);
        }

        /// <summary>
        /// A held player pressed a jutsu key: pays chakra to cut the hold short. Returns false when the player is not
        /// held, so the key does its normal job.
        /// </summary>
        public bool TryStruggle(IServerPlayer player)
        {
            EntityPlayer victim = player?.Entity;
            if (victim == null || !byTarget.TryGetValue(victim.EntityId, out var hold) || hold.State != 2)
            {
                return false;
            }
            ShinobiConfig config = Config;
            if (!TestMode.On(victim) && !sapi.ModLoader.GetModSystem<ChakraSystem>().TrySpendExact(victim, config.ShadowStruggleChakraCost, 0f))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra to struggle free.");
                return true;
            }
            hold.HoldUntilMs -= (long)(config.ShadowStruggleSeconds * 1000f);
            player.SendIngameError("shinobiarts-struggle", "You strain against the shadow!");
            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(victim, SkillSystem.Ninjutsu, config.ShadowCastXp * 0.25f);
            return true;
        }

        // Living creatures with health and survival or adventure players; not the mod's own entities (clones and the like).
        private static bool CanCatch(Entity caster, Entity v)
        {
            if (v == null || v == caster || !v.Alive || v is not EntityAgent)
            {
                return false;
            }
            if (v.Code?.Domain == ChakraSystem.ChannelName)
            {
                return false;
            }
            if (v is EntityPlayer { Player: var targetPlayer })
            {
                EnumGameMode? gameMode = targetPlayer?.WorldData?.CurrentGameMode;
                if (gameMode != EnumGameMode.Creative)
                {
                    return gameMode != EnumGameMode.Spectator;
                }
                return false;
            }
            return v.GetBehavior<EntityBehaviorHealth>() != null;
        }

        /// <summary>
        /// The catchable entity within <paramref name="range"/> (measured flat) that lies closest to the aim direction and
        /// can be seen from the caster's eyes, or null. Close targets get a wider cone so they are not missed.
        /// </summary>
        private Entity FindLookedAt(EntityPlayer e, Vec3d dir, float range, float aimDegrees)
        {
            Vec3d eyePos = e.Pos.XYZ.Add(e.LocalEyePos);
            double minCos = Math.Cos(aimDegrees * ((float)Math.PI / 180f));
            Entity result = null;
            double bestCos = -2.0;
            Entity[] candidates = sapi.World.GetEntitiesAround(e.Pos.XYZ, range + 1f, range, (Entity v) => CanCatch(e, v));
            foreach (Entity candidate in candidates)
            {
                double dx = candidate.Pos.X - e.Pos.X;
                double dz = candidate.Pos.Z - e.Pos.Z;
                if (dx * dx + dz * dz > range * range)
                {
                    continue;
                }
                Vec3d middle = candidate.Pos.XYZ.Add(0.0, candidate.SelectionBox.Y2 / 2f, 0.0);
                Vec3d toMiddle = middle - eyePos;
                double distance = toMiddle.Length();
                if (!(distance < 0.01))
                {
                    double cos = (toMiddle.X * dir.X + toMiddle.Y * dir.Y + toMiddle.Z * dir.Z) / distance;
                    // At close range, accept anything within the angle a one-block-wide target covers.
                    double coneCos = Math.Min(minCos, Math.Cos(Math.Atan2(1.0, distance)));
                    if (!(cos < coneCos) && !(cos <= bestCos) && InSight(eyePos, middle))
                    {
                        result = candidate;
                        bestCos = cos;
                    }
                }
            }
            return result;
        }

        // False when an opaque solid block lies on the line between the two points (sampled every quarter block).
        private bool InSight(Vec3d from, Vec3d to)
        {
            IBlockAccessor blockAccessor = sapi.World.BlockAccessor;
            Vec3d line = to - from;
            int steps = (int)(line.Length() * 4.0);
            BlockPos pos = new BlockPos(0);
            for (int i = 1; i < steps; i++)
            {
                double t = (double)i / steps;
                pos.Set((int)Math.Floor(from.X + line.X * t), (int)Math.Floor(from.Y + line.Y * t), (int)Math.Floor(from.Z + line.Z * t));
                Block block = blockAccessor.GetBlock(pos);
                if (block != null && block.Id != 0)
                {
                    Cuboidf[] collisionBoxes = block.GetCollisionBoxes(blockAccessor, pos);
                    if (collisionBoxes != null && collisionBoxes.Length != 0 && block.SideOpaque.Any)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        // Every 50 ms: runs each shadow towards its target, then keeps the held targets copying their casters and
        // charges the hold chakra.
        private void ServerTick(float dt)
        {
            if (byCaster.Count == 0)
            {
                return;
            }
            ShinobiConfig config = Config;
            long now = sapi.World.ElapsedMilliseconds;
            foreach (Hold hold in byCaster.Values.ToList())
            {
                EntityPlayer caster = hold.Caster;
                Entity target = hold.Target;
                if (caster == null || target == null || !caster.Alive || !target.Alive || target.ShouldDespawn || caster.ShouldDespawn || caster.Pos.Dimension != target.Pos.Dimension)
                {
                    End(hold, null);
                    continue;
                }
                // The light changes as the caster moves and the day goes on.
                if (now >= hold.NextRangeMs)
                {
                    hold.Range = ShadowPossession.RangeHere(config, sapi.World, caster, out var _, target);
                    hold.NextRangeMs = now + 500;
                }
                double dx = target.Pos.X - caster.Pos.X;
                double dz = target.Pos.Z - caster.Pos.Z;
                double distance = Math.Sqrt(dx * dx + dz * dz);
                if (distance > hold.Range + 1.5)
                {
                    End(hold, (hold.State == 1) ? "They slipped out of your shadow's reach." : "Your target is out of reach; the shadow snaps back.");
                    continue;
                }
                if (hold.State == 1)
                {
                    hold.Length += hold.Speed * dt;
                    if (now >= hold.NextPathMs)
                    {
                        hold.NextPathMs = now + 250;
                        ShadowPath.Build(sapi.World.BlockAccessor, caster.Pos.XYZ, target.Pos.XYZ, Math.Min(hold.Length, distance), caster.Pos.Dimension, out var blocked);
                        if (blocked)
                        {
                            End(hold, "Something stands in your shadow's way.");
                            continue;
                        }
                    }
                    // Caught once the shadow reaches the edge of the target's box.
                    double targetRadius = Math.Max(0.3, (((double?)target.CollisionBox?.Width) ?? 0.6) / 2.0);
                    if (hold.Length >= distance - targetRadius)
                    {
                        Capture(hold);
                    }
                    else if (now >= hold.NextSyncMs)
                    {
                        hold.NextSyncMs = now + 1000;
                        Broadcast(hold);
                    }
                    continue;
                }
                hold.DrainOwed += ShadowPossession.Drain(config, caster, hold.SizeCats) * dt;
                if (hold.DrainOwed >= ShadowPossession.Drain(config, caster, hold.SizeCats) * 0.5f)
                {
                    bool paid;
                    using (ChakraSenseSystem.Scope(ShadowPossession.Code)) paid = sapi.ModLoader.GetModSystem<ChakraSystem>().TrySpendExact(caster, hold.DrainOwed, config.ContinuousChakraGrowthPerSecond * 0.5f);
                    if (!paid)
                    {
                        End(hold, "Out of chakra. Your shadow returns to you.");
                        continue;
                    }
                    hold.DrainOwed = 0f;
                    sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(caster, SkillSystem.Ninjutsu, config.ShadowXpPerSecond * 0.5f);
                    sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(caster, ShadowPossession.Code, config.ProficiencyPerActiveSecond * 0.5f);
                }
                if (now >= hold.HoldUntilMs)
                {
                    End(hold, "You can't hold the shadow any longer.");
                    continue;
                }
                Mimic(hold);
                if (now >= hold.NextSyncMs)
                {
                    hold.NextSyncMs = now + 1000;
                    Broadcast(hold);
                }
            }
        }

        // The shadow has reached the target: start the hold, lock a player's walking or stop a creature's AI.
        private void Capture(Hold h)
        {
            ShinobiConfig config = Config;
            EntityPlayer caster = h.Caster;
            Entity target = h.Target;
            long now = sapi.World.ElapsedMilliseconds;
            h.State = 2;
            float holdSeconds = ((target is EntityPlayer) ? ShadowPossession.PlayerHoldSeconds(config, caster, target) : ShadowPossession.HoldSeconds(config, caster));
            h.HoldUntilMs = now + (long)(holdSeconds * 1000f);
            h.LastX = caster.Pos.X;
            h.LastZ = caster.Pos.Z;
            h.LastFacing = ShadowPossession.Facing(caster);
            h.Theta = ShadowPossession.WrapAngle(ShadowPossession.Facing(target) - h.LastFacing);
            h.NextSyncMs = now + 1000;
            HookHurt(caster);
            HookHurt(target);
            if (target is EntityPlayer { WatchedAttributes: var targetAttributes } targetPlayer)
            {
                targetAttributes.SetString(ShadowPossession.HeldAttr, caster.Player?.PlayerName ?? "someone");
                targetPlayer.Stats.Set("walkspeed", RootKey, -1f);
                (targetPlayer.Player as IServerPlayer)?.SendIngameError("shinobiarts-shadowheld", "Your shadow is bound to another's! You can only copy their movements. Press any jutsu key to struggle.");
            }
            else
            {
                AiTaskManager taskManager = target.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
                if (taskManager != null)
                {
                    // The creature starts no AI task of its own while it is held.
                    if (!aiHooked.TryGetValue(target, out var _))
                    {
                        Entity v = target;
                        taskManager.OnShouldExecuteTask += (IAiTask task) => !IsHeldCreature(v);
                        aiHooked.Add(target, Mark);
                    }
                    taskManager.StopTasks();
                }
                target.Pos.Motion.Set(0.0, target.Pos.Motion.Y, 0.0);
                target.AnimManager?.StopAnimation("run");
            }
            (caster.Player as IServerPlayer)?.SendIngameError("shinobiarts-shadowcaught", "Shadow Possession complete! They move as you move.");
            Vec3d targetPos = target.Pos.XYZ;
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/latch"), targetPos.X, targetPos.Y, targetPos.Z, null, randomizePitch: true, 12f, 0.8f);
            sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(caster, ShadowPossession.Code, config.ProficiencyPerBoltHit);
            Broadcast(h);
        }

        private bool IsHeldCreature(Entity v)
        {
            if (byTarget.TryGetValue(v.EntityId, out var hold) && hold.Target == v)
            {
                return hold.State == 2;
            }
            return false;
        }

        // Copies the caster's movement and turning since the last tick onto the target, turned by the hold angle. A held
        // creature is moved here; a held player is sent the move, since the player's client owns their position.
        private void Mimic(Hold h)
        {
            EntityPlayer caster = h.Caster;
            Entity target = h.Target;
            double moveX = caster.Pos.X - h.LastX;
            double moveZ = caster.Pos.Z - h.LastZ;
            h.LastX = caster.Pos.X;
            h.LastZ = caster.Pos.Z;
            float facing = ShadowPossession.Facing(caster);
            float turn = ShadowPossession.WrapAngle(facing - h.LastFacing);
            h.LastFacing = facing;
            // A jump of more than 5 blocks is a teleport, not a step to copy.
            if (moveX * moveX + moveZ * moveZ > 25.0)
            {
                moveX = 0.0;
                moveZ = 0.0;
            }
            double cos = Math.Cos(h.Theta);
            double sin = Math.Sin(h.Theta);
            double dx = moveX * cos + moveZ * sin;
            double dz = -moveX * sin + moveZ * cos;
            bool moved = moveX * moveX + moveZ * moveZ > 1E-06;
            if (target is EntityPlayer targetPlayer)
            {
                if ((moved || Math.Abs(turn) > 0.001f) && targetPlayer.Player is IServerPlayer serverPlayer)
                {
                    serverChannel.SendPacket(new ShadowMimicPacket
                    {
                        Dx = dx,
                        Dz = dz,
                        DYaw = turn
                    }, serverPlayer);
                }
                return;
            }
            bool walked = moved && ShadowPossession.TryShift(sapi.World, target, dx, dz);
            float targetYaw = ShadowPossession.WrapAngle(facing + h.Theta);
            target.Pos.Yaw = targetYaw;
            if (target is EntityAgent agent)
            {
                agent.BodyYaw = targetYaw;
            }
            target.Pos.Motion.Set(0.0, target.Pos.Motion.Y, 0.0);
            if (walked)
            {
                target.AnimManager?.StartAnimation("walk");
            }
            else
            {
                target.AnimManager?.StopAnimation("walk");
            }
        }

        // Adds the damage sharing handler to the entity's health behaviour, once: while held, damage taken by the caster
        // or the target is also dealt to the other (not from Master tier on, or when the config turns sharing off).
        private void HookHurt(Entity v)
        {
            if (hurtHooked.TryGetValue(v, out var _))
            {
                return;
            }
            EntityBehaviorHealth health = v.GetBehavior<EntityBehaviorHealth>();
            if (health == null)
            {
                return;
            }
            health.onDamaged += (float dmg, DamageSource src) =>
            {
                if (sharing || dmg <= 0f || src == null || src.Type == EnumDamageType.Heal)
                {
                    return dmg;
                }
                Hold hold = null;
                Hold asTarget;
                if (byCaster.TryGetValue(v.EntityId, out var asCaster) && asCaster.Caster == v)
                {
                    hold = asCaster;
                }
                else if (byTarget.TryGetValue(v.EntityId, out asTarget) && asTarget.Target == v)
                {
                    hold = asTarget;
                }
                if (hold == null || hold.State != 2 || !Config.ShadowShareDamage)
                {
                    return dmg;
                }
                if (ProficiencySystem.GetTier(hold.Caster, ShadowPossession.Code) >= ProficiencySystem.TierNames.Length - 1)
                {
                    return dmg;
                }
                Entity other = ((v == hold.Caster) ? hold.Target : hold.Caster);
                if (other == null || !other.Alive)
                {
                    return dmg;
                }
                sharing = true;
                try
                {
                    other.ReceiveDamage(new DamageSource
                    {
                        Source = EnumDamageSource.Internal,
                        Type = src.Type,
                        DamageTier = src.DamageTier
                    }, dmg);
                    return dmg;
                }
                finally
                {
                    sharing = false;
                }
            };
            hurtHooked.Add(v, Mark);
        }

        private void EndAllFor(Entity e, string msg)
        {
            if (e != null)
            {
                if (byCaster.TryGetValue(e.EntityId, out var asCaster))
                {
                    End(asCaster, msg);
                }
                if (byTarget.TryGetValue(e.EntityId, out var asTarget))
                {
                    End(asTarget, msg);
                }
            }
        }

        // Ends the hold, frees the target, tells nearby clients and, when msg is given, tells the caster why.
        private void End(Hold h, string msg)
        {
            if (h.Caster != null && byCaster.TryGetValue(h.Caster.EntityId, out var casterHold) && casterHold == h)
            {
                byCaster.Remove(h.Caster.EntityId);
            }
            if (h.Target != null && byTarget.TryGetValue(h.Target.EntityId, out var targetHold) && targetHold == h)
            {
                byTarget.Remove(h.Target.EntityId);
            }
            int oldState = h.State;
            h.State = 0;
            if (h.Caster != null && ShadowPossession.IsOut(h.Caster))
            {
                h.Caster.WatchedAttributes.SetBool(ShadowPossession.OutAttr, value: false);
            }
            Broadcast(h);
            if (h.Target is EntityPlayer e)
            {
                FreePlayer(e);
            }
            else if (h.Target != null && oldState == 2)
            {
                h.Target.AnimManager?.StopAnimation("walk");
            }
            if (msg != null)
            {
                (h.Caster?.Player as IServerPlayer)?.SendIngameError("shinobiarts-shadowend", msg);
            }
        }

        // Clears a player's held and shadow-out attributes and the walk speed lock.
        private void FreePlayer(Entity e)
        {
            if (e is EntityPlayer player)
            {
                if (ShadowPossession.IsOut(player) && !byCaster.ContainsKey(player.EntityId))
                {
                    player.WatchedAttributes.SetBool(ShadowPossession.OutAttr, value: false);
                }
                if (ShadowPossession.IsHeld(player))
                {
                    player.WatchedAttributes.SetString(ShadowPossession.HeldAttr, "");
                }
                player.Stats.Remove("walkspeed", RootKey);
            }
        }

        // Sends the hold's state to every playing client within 96 blocks of the caster.
        private void Broadcast(Hold h)
        {
            EntityPlayer c = h.Caster;
            if (c != null)
            {
                ShadowStatePacket message = new ShadowStatePacket
                {
                    CasterId = c.EntityId,
                    TargetId = (h.Target?.EntityId ?? 0),
                    State = h.State,
                    Length = (float)h.Length,
                    Speed = h.Speed
                };
                IServerPlayer[] receivers = (from p in sapi.World.AllOnlinePlayers.OfType<IServerPlayer>()
                                             where p.Entity != null && p.ConnectionState == EnumClientState.Playing && p.Entity.Pos.Dimension == c.Pos.Dimension && p.Entity.Pos.SquareDistanceTo(c.Pos.X, c.Pos.Y, c.Pos.Z) < 9216f
                                             select p).ToArray();
                if (receivers.Length != 0)
                {
                    serverChannel.SendPacket(message, receivers);
                }
            }
        }

        public override void Dispose()
        {
            if (instance == this)
            {
                instance = null;
            }
            byCaster.Clear();
            byTarget.Clear();
            renderer?.Dispose();
            renderer = null;
            if (capi != null)
            {
                if (clientTickId != 0L)
                {
                    capi.Event.UnregisterGameTickListener(clientTickId);
                }
                if (rootTickId != 0L)
                {
                    capi.Event.UnregisterGameTickListener(rootTickId);
                }
                clientTickId = (rootTickId = 0L);
            }
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            IClientNetworkChannel channel = api.Network.GetChannel(ChannelName);
            channel.SetMessageHandler<ShadowStatePacket>(OnState);
            channel.SetMessageHandler<ShadowMimicPacket>(OnMimic);
            clientTickId = api.Event.RegisterGameTickListener(ClientTick, 250);
            api.Event.LeaveWorld += () =>
            {
                shadows.Clear();
                renderer?.Dispose();
                renderer = null;
            };
        }

        /// <summary>
        /// How much of the shadow to draw at <paramref name="now"/>, given the full caster-to-target distance: all of it
        /// while holding, the received length plus the run since while extending, and a shrinking length while pulling
        /// back (-1 once it is gone).
        /// </summary>
        internal double VisibleLength(ClientShadow s, double full, long now)
        {
            if (s.Ending)
            {
                double remaining = s.EndFrom - (now - s.EndMs) / 1000.0 * Math.Max(8.0, s.Speed * 2.5);
                if (!(remaining <= 0.05))
                {
                    return Math.Min(remaining, full);
                }
                return -1.0;
            }
            if (s.State == 2)
            {
                return full;
            }
            return Math.Min(full, s.Length + (now - s.RecvMs) / 1000.0 * s.Speed);
        }

        private void OnState(ShadowStatePacket p)
        {
            long now = capi.World.ElapsedMilliseconds;
            shadows.TryGetValue(p.CasterId, out var shadow);
            if (p.State == 0)
            {
                // Released: start pulling back from the length drawn right now.
                if (shadow != null && !shadow.Ending)
                {
                    Entity caster = capi.World.GetEntityById(shadow.CasterId);
                    Entity target = capi.World.GetEntityById(shadow.TargetId);
                    double full = ((caster != null && target != null) ? Math.Sqrt(Sq(target.Pos.X - caster.Pos.X) + Sq(target.Pos.Z - caster.Pos.Z)) : shadow.Length);
                    shadow.EndFrom = Math.Max(0.0, VisibleLength(shadow, full, now));
                    shadow.Ending = true;
                    shadow.EndMs = now;
                }
                return;
            }
            if (shadow == null || shadow.Ending || shadow.TargetId != p.TargetId)
            {
                shadow = new ClientShadow
                {
                    CasterId = p.CasterId,
                    TargetId = p.TargetId
                };
                shadows[p.CasterId] = shadow;
            }
            // While extending, every packet corrects the length; after that only a change of state does.
            if (shadow.State != p.State || p.State == 1)
            {
                shadow.Length = p.Length;
                shadow.RecvMs = now;
            }
            shadow.State = p.State;
            shadow.Speed = p.Speed;
            shadow.SeenMs = now;
            if (renderer == null)
            {
                renderer = new ShadowRenderer(capi, this);
            }
            renderer.Wanted(want: true);
        }

        private static double Sq(double v)
        {
            return v * v;
        }

        // The local player is held: apply the caster's move and turn the camera with them.
        private void OnMimic(ShadowMimicPacket p)
        {
            EntityPlayer self = capi.World.Player?.Entity;
            if (self != null && ShadowPossession.IsHeld(self))
            {
                ShadowPossession.TryShift(capi.World, self, p.Dx, p.Dz);
                if (Math.Abs(p.DYaw) > 0.0001f)
                {
                    capi.Input.MouseYaw += p.DYaw;
                }
            }
        }

        // Every 250 ms: starts or stops the root tick as the local player becomes held or free, and drops shadows the
        // server has not mentioned for a while or that finished pulling back.
        private void ClientTick(float dt)
        {
            EntityPlayer self = capi.World.Player?.Entity;
            bool held = self != null && ShadowPossession.IsHeld(self);
            if (held && rootTickId == 0L)
            {
                rootTickId = capi.Event.RegisterGameTickListener(RootTick, 16);
            }
            else if (!held && rootTickId != 0L)
            {
                capi.Event.UnregisterGameTickListener(rootTickId);
                rootTickId = 0L;
            }
            if (shadows.Count == 0)
            {
                return;
            }
            long now = capi.World.ElapsedMilliseconds;
            foreach (KeyValuePair<long, ClientShadow> entry in shadows.ToList())
            {
                ClientShadow shadow = entry.Value;
                bool stale = !shadow.Ending && now - shadow.SeenMs > 2500;
                bool pulledBack = shadow.Ending && now - shadow.EndMs > 3000;
                if (stale | pulledBack)
                {
                    shadows.Remove(entry.Key);
                }
            }
            if (shadows.Count == 0)
            {
                renderer?.Wanted(want: false);
            }
        }

        // Every frame while held: the local player cannot walk or jump; only the moves from OnMimic shift them.
        private void RootTick(float dt)
        {
            EntityPlayer self = capi.World.Player?.Entity;
            if (self != null)
            {
                self.Pos.Motion.X = 0.0;
                self.Pos.Motion.Z = 0.0;
                if (self.Pos.Motion.Y > 0.0)
                {
                    self.Pos.Motion.Y = 0.0;
                }
            }
        }
    }

    /// <summary>
    /// The ground path a shadow follows from caster to target: points every quarter block, each set on the surface below
    /// it (solid block top or liquid), climbing at most a little over one block per step.
    /// </summary>
    public static class ShadowPath
    {
        public const double Step = 0.25;

        public const double MaxRise = 1.2;

        /// <summary>
        /// Finds the surface at column (x, z), searching from just above <paramref name="near"/> down to four blocks below
        /// it. Returns false, with <paramref name="y"/> = near, when there is none in that range.
        /// </summary>
        public static bool Surface(IBlockAccessor ba, double x, double near, double z, int dim, BlockPos tmp, out double y)
        {
            int topY = (int)Math.Floor(near + 1.2);
            int bottomY = (int)Math.Floor(near - 4.0);
            int blockX = (int)Math.Floor(x);
            int blockZ = (int)Math.Floor(z);
            for (int blockY = topY; blockY >= bottomY; blockY--)
            {
                tmp.Set(blockX, blockY, blockZ);
                tmp.dimension = dim;
                // Layer 2 is the fluid layer: a shadow lies on top of water.
                Block fluid = ba.GetBlock(tmp, 2);
                if (fluid != null && fluid.Id != 0 && fluid.IsLiquid())
                {
                    y = blockY + 0.9;
                    return true;
                }
                Block solid = ba.GetBlock(tmp);
                if (solid != null && solid.Id != 0)
                {
                    Cuboidf[] collisionBoxes = solid.GetCollisionBoxes(ba, tmp);
                    if (collisionBoxes != null && collisionBoxes.Length != 0)
                    {
                        float boxTop = 0f;
                        Cuboidf[] boxes = collisionBoxes;
                        foreach (Cuboidf box in boxes)
                        {
                            if (box != null && box.Y2 > boxTop)
                            {
                                boxTop = box.Y2;
                            }
                        }
                        y = blockY + boxTop;
                        return true;
                    }
                }
            }
            y = near;
            return false;
        }

        /// <summary>
        /// The path from <paramref name="from"/> towards <paramref name="to"/>, at most <paramref name="maxLen"/> long
        /// (measured flat). <paramref name="blocked"/> is set, and the path cut short, where the ground rises more than
        /// <see cref="MaxRise"/> in one step.
        /// </summary>
        public static List<Vec3d> Build(IBlockAccessor ba, Vec3d from, Vec3d to, double maxLen, int dim, out bool blocked)
        {
            blocked = false;
            List<Vec3d> points = new List<Vec3d>();
            double dx = to.X - from.X;
            double dz = to.Z - from.Z;
            double distance = Math.Sqrt(dx * dx + dz * dz);
            double length = Math.Min(distance, Math.Max(0.0, maxLen));
            BlockPos tmp = new BlockPos(0);
            double lastY = from.Y;
            int steps = Math.Max(1, (int)Math.Ceiling(length / 0.25));
            for (int i = 0; i <= steps; i++)
            {
                double along = Math.Min(length, i * 0.25);
                double t = ((distance < 0.001) ? 0.0 : (along / distance));
                double x = from.X + dx * t;
                double z = from.Z + dz * t;
                double pointY = lastY;
                if (Surface(ba, x, lastY, z, dim, tmp, out var y))
                {
                    if (y - lastY > 1.2 && i > 0)
                    {
                        blocked = true;
                        break;
                    }
                    pointY = y;
                }
                points.Add(new Vec3d(x, pointY, z));
                lastY = pointY;
            }
            return points;
        }
    }

    /// <summary>
    /// Client renderer for the shadows in <see cref="ShadowPossessionSystem"/>: a dark strip along the ground from each
    /// caster, widening towards the target, with a disc under the target once it is reached. Registered only while
    /// there are shadows to draw.
    /// </summary>
    public class ShadowRenderer : IRenderer, IDisposable
    {
        private readonly ICoreClientAPI capi;

        private readonly ShadowPossessionSystem sys;

        private readonly Matrixf modelMat = new Matrixf();

        private MeshRef mesh;

        // Block-aligned mesh origin, so vertex positions stay small floats.
        private Vec3d origin = new Vec3d();

        private long lastBuildMs;

        private bool registered;

        // Set when drawing threw once; the strips stay hidden from then on.
        private bool failed;

        private int texId;

        public double RenderOrder => 0.5;

        public int RenderRange => 99;

        public ShadowRenderer(ICoreClientAPI capi, ShadowPossessionSystem sys)
        {
            this.capi = capi;
            this.sys = sys;
        }

        /// <summary>Registers the renderer when shadows need drawing and unregisters it (freeing the mesh) when none do.</summary>
        public void Wanted(bool want)
        {
            if (want && !registered && !failed)
            {
                capi.Event.RegisterRenderer(this, EnumRenderStage.Opaque, "shinobiarts-shadow");
                registered = true;
            }
            else if (!want && registered)
            {
                capi.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
                registered = false;
                mesh?.Dispose();
                mesh = null;
            }
        }

        // Builds one mesh holding the visible part of every shadow.
        private void Rebuild()
        {
            long now = capi.World.ElapsedMilliseconds;
            MeshData meshData = new MeshData(256, 384);
            bool first = true;
            IBlockAccessor blockAccessor = capi.World.BlockAccessor;
            foreach (ShadowPossessionSystem.ClientShadow shadow in sys.shadows.Values)
            {
                Entity caster = capi.World.GetEntityById(shadow.CasterId);
                Entity target = capi.World.GetEntityById(shadow.TargetId);
                if (caster == null || target == null)
                {
                    continue;
                }
                double full = Math.Sqrt((target.Pos.X - caster.Pos.X) * (target.Pos.X - caster.Pos.X) + (target.Pos.Z - caster.Pos.Z) * (target.Pos.Z - caster.Pos.Z));
                double visible = sys.VisibleLength(shadow, full, now);
                if (!(visible <= 0.05))
                {
                    if (first)
                    {
                        origin.Set(Math.Floor(caster.Pos.X), Math.Floor(caster.Pos.Y), Math.Floor(caster.Pos.Z));
                        first = false;
                    }
                    List<Vec3d> pts = ShadowPath.Build(blockAccessor, caster.Pos.XYZ, target.Pos.XYZ, visible, caster.Pos.Dimension, out var _);
                    double targetWidth = Math.Max(0.5, ((double?)target.CollisionBox?.Width) ?? 0.6);
                    AddStrip(meshData, pts, 0.35, Math.Min(1.2, targetWidth * 0.9), visible >= full - 0.3);
                }
            }
            mesh?.Dispose();
            mesh = ((meshData.VerticesCount > 0) ? capi.Render.UploadMesh(meshData) : null);
            lastBuildMs = now;
        }

        // Adds a ground strip along pts, its width going from w0 to w1. Not yet reached: the tip narrows to a point.
        // Reached: a 12-sided disc lies under the end.
        private void AddStrip(MeshData m, List<Vec3d> pts, double w0, double w1, bool reached)
        {
            if (pts.Count < 2)
            {
                return;
            }
            int color = -1;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vec3d a = pts[i];
                Vec3d b = pts[i + 1];
                double dx = b.X - a.X;
                double dz = b.Z - a.Z;
                double segmentLength = Math.Sqrt(dx * dx + dz * dz);
                if (!(segmentLength < 0.0001))
                {
                    // Flat unit normal to the segment.
                    double normalX = -dz / segmentLength;
                    double normalZ = dx / segmentLength;
                    double tA = (double)i / (pts.Count - 1);
                    double tB = (double)(i + 1) / (pts.Count - 1);
                    double halfWidthA = (w0 + (w1 - w0) * tA) / 2.0;
                    double halfWidthB = (w0 + (w1 - w0) * tB) / 2.0;
                    if (!reached && i == pts.Count - 2)
                    {
                        halfWidthB *= 0.35;
                    }
                    int firstVertex = m.VerticesCount;
                    // Lifted 0.03 above the ground so the strip does not flicker against it.
                    m.AddVertex((float)(a.X + normalX * halfWidthA - origin.X), (float)(a.Y + 0.03 - origin.Y), (float)(a.Z + normalZ * halfWidthA - origin.Z), 0f, 0f, color);
                    m.AddVertex((float)(a.X - normalX * halfWidthA - origin.X), (float)(a.Y + 0.03 - origin.Y), (float)(a.Z - normalZ * halfWidthA - origin.Z), 1f, 0f, color);
                    m.AddVertex((float)(b.X - normalX * halfWidthB - origin.X), (float)(b.Y + 0.03 - origin.Y), (float)(b.Z - normalZ * halfWidthB - origin.Z), 1f, 1f, color);
                    m.AddVertex((float)(b.X + normalX * halfWidthB - origin.X), (float)(b.Y + 0.03 - origin.Y), (float)(b.Z + normalZ * halfWidthB - origin.Z), 0f, 1f, color);
                    m.AddIndices(firstVertex, firstVertex + 1, firstVertex + 2, firstVertex, firstVertex + 2, firstVertex + 3);
                }
            }
            if (reached)
            {
                Vec3d end = pts[pts.Count - 1];
                double radius = w1 * 0.7;
                int centerVertex = m.VerticesCount;
                m.AddVertex((float)(end.X - origin.X), (float)(end.Y + 0.03 - origin.Y), (float)(end.Z - origin.Z), 0.5f, 0.5f, color);
                for (int j = 0; j <= 12; j++)
                {
                    double angle = j * Math.PI * 2.0 / 12.0;
                    m.AddVertex((float)(end.X + Math.Cos(angle) * radius - origin.X), (float)(end.Y + 0.03 + 0.002 - origin.Y), (float)(end.Z + Math.Sin(angle) * radius - origin.Z), 0.5f, 0.5f, color);
                }
                for (int k = 0; k < 12; k++)
                {
                    m.AddIndex(centerVertex);
                    m.AddIndex(centerVertex + 1 + k);
                    m.AddIndex(centerVertex + 2 + k);
                }
            }
        }

        public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
        {
            if (failed)
            {
                return;
            }
            EntityPlayer self = capi.World.Player?.Entity;
            if (self == null)
            {
                return;
            }
            // The mesh is rebuilt at most every 50 ms; shadows move slowly enough for that.
            if (capi.World.ElapsedMilliseconds - lastBuildMs >= 50 || mesh == null)
            {
                Rebuild();
            }
            if (mesh == null)
            {
                return;
            }
            IRenderAPI render = capi.Render;
            if (texId == 0)
            {
                texId = render.GetOrLoadTexture(new AssetLocation(ChakraSystem.ChannelName, "textures/effect/shadow.png"));
            }
            Vec3d cameraPos = self.CameraPos;
            // Another shader may be active in this stage; stop it for ours and restore it afterwards.
            IShaderProgram previousShader = render.CurrentActiveShader;
            try
            {
                previousShader?.Stop();
                render.GlToggleBlend(blend: false);
                render.GlDisableCullFace();
                IStandardShaderProgram shader = render.PreparedStandardShader((int)origin.X, (int)origin.Y, (int)origin.Z);
                shader.Tex2D = texId;
                shader.RgbaTint = new Vec4f(1f, 1f, 1f, 1f);
                shader.ModelMatrix = modelMat.Identity().Translate(origin.X - cameraPos.X, origin.Y - cameraPos.Y, origin.Z - cameraPos.Z).Values;
                shader.ViewMatrix = render.CameraMatrixOriginf;
                shader.ProjectionMatrix = render.CurrentProjectionMatrix;
                render.RenderMesh(mesh);
                shader.Stop();
            }
            catch (Exception ex)
            {
                failed = true;
                capi.Logger.Error("[shinobiarts] Shadow Possession strip can't be drawn, hiding it: {0}", ex);
            }
            finally
            {
                render.GlEnableCullFace();
                previousShader?.Use();
            }
        }

        public void Dispose()
        {
            Wanted(want: false);
            mesh?.Dispose();
            mesh = null;
        }
    }

    /// <summary>Server to client: a shadow's state (0 released, 1 extending, 2 holding) and its length and speed.</summary>
    [ProtoContract]
    public class ShadowStatePacket
    {
        [ProtoMember(1)]
        public long CasterId;

        [ProtoMember(2)]
        public long TargetId;

        [ProtoMember(3)]
        public int State;

        [ProtoMember(4)]
        public float Length;

        [ProtoMember(5)]
        public float Speed;
    }

    /// <summary>Server to a held player: the move (blocks) and turn (radians) to copy from the caster.</summary>
    [ProtoContract]
    public class ShadowMimicPacket
    {
        [ProtoMember(1)]
        public double Dx;

        [ProtoMember(2)]
        public double Dz;

        [ProtoMember(3)]
        public float DYaw;
    }
}
