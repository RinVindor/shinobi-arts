using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ProtoBuf;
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
    /// Clan techniques: Inuzuka Four Legs, Akimichi Calorie Control, and the Yamanaka Mind Body Disturbance and
    /// Psycho Mind Transmission. Holds their codes, ability and catalog entries, and their mastery-scaled numbers;
    /// the server side lives in <see cref="ClanJutsuSystem"/>.
    /// </summary>
    public static class ClanJutsu
    {
        public const string Inuzuka = "inuzuka";

        public const string Yamanaka = "yamanaka";

        public const string Uchiha = "uchiha";

        public const string Shikyaku = "shikyaku";

        public const string CalorieControl = "caloriecontrol";

        public const string Shinranshin = "shinranshin";

        public const string SaikoDenshin = "saikodenshin";

        /// <summary>True for the four clan technique codes handled here.</summary>
        public static bool Is(string code)
        {
            switch (code)
            {
                default:
                    return code == SaikoDenshin;
                case Shikyaku:
                case CalorieControl:
                case Shinranshin:
                    return true;
            }
        }

        /// <summary>Ability definitions (unlock level, kind, owning clan) for the clan techniques.</summary>
        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = Shikyaku,
                Name = "Shikyaku no Jutsu (Four Legs Technique)",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 2,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0,
                Clan = Inuzuka
            };
            yield return new NinjaAbility
            {
                Code = CalorieControl,
                Name = "Karorī Kontorōru (Calorie Control)",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 3,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0,
                Clan = ClanHooks.Akimichi
            };
            yield return new NinjaAbility
            {
                Code = Shinranshin,
                Name = "Shinranshin no Jutsu (Mind Body Disturbance Technique)",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 6,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Clan = Yamanaka
            };
            yield return new NinjaAbility
            {
                Code = SaikoDenshin,
                Name = "Saiko Denshin (Psycho Mind Transmission)",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 2,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Clan = Yamanaka
            };
        }

        /// <summary>Jutsu catalog entries (names, rank, seals) for the clan techniques.</summary>
        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = Shikyaku,
                English = "Four Legs Technique",
                Romaji = "Shikyaku no Jutsu",
                Rank = "D",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true
            };
            yield return new JutsuInfo
            {
                Code = CalorieControl,
                English = "Calorie Control",
                Romaji = "Karorī Kontorōru",
                Rank = "C",
                Skill = SkillSystem.Ninjutsu
            };
            yield return new JutsuInfo
            {
                Code = Shinranshin,
                English = "Mind Body Disturbance Technique",
                Romaji = "Shinranshin no Jutsu",
                Rank = "B",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true
            };
            yield return new JutsuInfo
            {
                Code = SaikoDenshin,
                English = "Psycho Mind Transmission",
                Romaji = "Saiko Denshin",
                Rank = "C",
                Skill = SkillSystem.Ninjutsu
            };
        }

        /// <summary>Text shown in the handbook for what mastery improves, or null for other codes.</summary>
        public static string Improves(string code)
        {
            return code switch
            {
                Shikyaku => "faster, sharper claws, keener nose, lower chakra drain; seals become automatic at Adept",
                CalorieControl => "turns food into chakra faster and more efficiently",
                Shinranshin => "controls longer, reaches further, shorter cooldown, cheaper; seals become automatic at Adept",
                SaikoDenshin => "reaches further, shorter cooldown, cheaper",
                _ => null,
            };
        }

        private static int Tier(Entity e, string code)
        {
            return ProficiencySystem.GetTier(e, code);
        }

        private static float Power(Entity e, string code)
        {
            return ProficiencySystem.Power(e, code);
        }

        /// <summary>Chakra cost multiplier from mastery and the Ninjutsu branch perks.</summary>
        private static float Cost(Entity e, string code)
        {
            return ProficiencySystem.CostMul(e, code) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);
        }

        /// <summary>Walk speed bonus while Four Legs is on.</summary>
        public static float ShikyakuSpeed(ShinobiConfig cfg, Entity e)
        {
            return cfg.ShikyakuSpeedBonus + cfg.ShikyakuSpeedPerTier * Tier(e, Shikyaku);
        }

        /// <summary>Extra unarmed damage from Four Legs claws; 0 when the technique is off.</summary>
        public static float ClawDamage(ShinobiConfig cfg, Entity e)
        {
            if (!AbilitySystem.IsActive(e, Shikyaku))
            {
                return 0f;
            }
            return cfg.ShikyakuClawDamage + cfg.ShikyakuClawPerTier * Tier(e, Shikyaku);
        }

        /// <summary>Range in blocks at which Four Legs picks up scents.</summary>
        public static float ScentRange(ShinobiConfig cfg, Entity e)
        {
            return cfg.ShikyakuScentRange + cfg.ShikyakuScentPerTier * Tier(e, Shikyaku);
        }

        /// <summary>Chakra restored per second while Calorie Control is burning food.</summary>
        public static float CalorieChakraPerSecond(ShinobiConfig cfg, Entity e)
        {
            return cfg.CalorieChakraPerSecond + cfg.CalorieChakraPerSecondPerTier * Tier(e, CalorieControl);
        }

        /// <summary>Satiety spent for each point of chakra Calorie Control restores.</summary>
        public static float CalorieSatietyPerChakra(ShinobiConfig cfg, Entity e)
        {
            return cfg.CalorieSatietyPerChakra * ProficiencySystem.CostMul(e, CalorieControl);
        }

        public static float ShinranshinCost(ShinobiConfig cfg, Entity e)
        {
            return cfg.ShinranshinChakraCost * Cost(e, Shinranshin);
        }

        public static float ShinranshinCooldown(ShinobiConfig cfg, Entity e)
        {
            return cfg.ShinranshinCooldown * Math.Max(0.2f, 2f - Power(e, Shinranshin)) * JutsuMods.CooldownMul(e, Shinranshin);
        }

        /// <summary>How long a seized creature stays under control.</summary>
        public static float ShinranshinSeconds(ShinobiConfig cfg, Entity e)
        {
            return cfg.ShinranshinSeconds * Power(e, Shinranshin) * JutsuMods.DurationMul(e, Shinranshin);
        }

        /// <summary>How long a seized player cannot use jutsu and is slowed (one extra second per tier).</summary>
        public static float ShinranshinPlayerSeconds(ShinobiConfig cfg, Entity e)
        {
            return cfg.ShinranshinPlayerSeconds + Tier(e, Shinranshin);
        }

        public static float ShinranshinRange(ShinobiConfig cfg, Entity e)
        {
            return cfg.ShinranshinRange * (0.75f + 0.25f * Power(e, Shinranshin)) * JutsuMods.ReachMul(e, Shinranshin);
        }

        public static float MindCost(ShinobiConfig cfg, Entity e)
        {
            return cfg.SaikoDenshinChakraCost * Cost(e, SaikoDenshin);
        }

        public static float MindCooldown(ShinobiConfig cfg, Entity e)
        {
            return cfg.SaikoDenshinCooldown * Math.Max(0.2f, 2f - Power(e, SaikoDenshin)) * JutsuMods.CooldownMul(e, SaikoDenshin);
        }

        public static float MindRange(ShinobiConfig cfg, Entity e)
        {
            return (cfg.SaikoDenshinRange + cfg.SaikoDenshinRangePerTier * Tier(e, SaikoDenshin)) * JutsuMods.ReachMul(e, SaikoDenshin);
        }

        /// <summary>Chakra drained per second by a continuous clan technique (only Four Legs drains).</summary>
        public static float DrainPerSecond(ShinobiConfig cfg, Entity e, string code)
        {
            if (code == Shikyaku)
            {
                return cfg.ShikyakuChakraPerSecond * Cost(e, Shikyaku);
            }
            return 0f;
        }

        /// <summary>Ninjutsu experience per second while a continuous clan technique is on.</summary>
        public static float XpPerSecond(ShinobiConfig cfg, string code)
        {
            if (!(code == Shikyaku))
            {
                if (code == CalorieControl)
                {
                    return cfg.CalorieXpPerSecond;
                }
                return 0f;
            }
            return cfg.ShikyakuXpPerSecond;
        }

        /// <summary>Chakra needed to start the technique (Four Legs asks for four seconds of drain up front).</summary>
        public static float CastCost(ShinobiConfig cfg, Entity e, string code)
        {
            return code switch
            {
                Shikyaku => DrainPerSecond(cfg, e, code) * 4f,
                Shinranshin => ShinranshinCost(cfg, e),
                SaikoDenshin => MindCost(cfg, e),
                _ => 0f,
            };
        }

        /// <summary>True when Calorie Control would burn food now: chakra is not full and satiety is above the floor.</summary>
        public static bool CalorieInUse(ShinobiConfig cfg, Entity e)
        {
            if (ChakraSystem.GetCurrent(e) < ChakraSystem.GetMax(e) - 0.01f)
            {
                return SatietyCost.Current(e) > cfg.CalorieMinSatiety;
            }
            return false;
        }
    }

    /// <summary>
    /// Server side of the clan techniques: the Four Legs speed bonus, Calorie Control's food-to-chakra conversion,
    /// Mind Body Disturbance (seizing a creature or a player) and the /mind command; on the client it opens the
    /// Mind Transmission dialog.
    /// </summary>
    public class ClanJutsuSystem : ModSystem
    {
        /// <summary>A creature seized by Mind Body Disturbance: it walks to the nearest other creature or player and attacks it.</summary>
        private class Controlled
        {
            public Entity Creature;

            public EntityPlayer Caster;

            public long UntilMs;

            public long NextHitMs;

            public Entity Target;
        }

        private const string ShikyakuStatKey = "shinobiarts-shikyaku";

        private const string SeizedStatKey = "shinobiarts-seized";

        private ICoreServerAPI sapi;

        private ICoreClientAPI capi;

        private ChakraSystem chakra;

        private SkillSystem skills;

        private ProficiencySystem prof;

        private static ClanJutsuSystem serverInstance;

        private readonly Dictionary<string, long> lastCastMs = new Dictionary<string, long>();

        private readonly Dictionary<long, (long untilMs, bool slowed)> sealedUntil = new Dictionary<long, (long, bool)>();

        private readonly Dictionary<string, (string senderUid, long untilMs)> replyTo = new Dictionary<string, (string, long)>();

        private readonly Dictionary<long, Controlled> controlled = new Dictionary<long, Controlled>();

        private readonly ConditionalWeakTable<Entity, object> aiHooked = new ConditionalWeakTable<Entity, object>();

        private static readonly object Mark = new object();

        private static readonly Dictionary<Type, FieldInfo> damageFields = new Dictionary<Type, FieldInfo>();

        private GuiDialogMindTransmission dialog;

        private ShinobiConfig Config => chakra.Config;

        public override double ExecuteOrder()
        {
            return 0.09;
        }

        public override void Start(ICoreAPI api)
        {
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            prof = api.ModLoader.GetModSystem<ProficiencySystem>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            serverInstance = this;
            api.Network.GetChannel(ChakraSystem.ChannelName).SetMessageHandler<MindMessagePacket>(OnMindPacket);
            api.Event.RegisterGameTickListener(Tick, 250);
            api.Event.PlayerDeath += (IServerPlayer p, DamageSource ds) =>
            {
                Unseal(p.Entity);
            };
            api.Event.PlayerJoin += (IServerPlayer p) =>
            {
                Unseal(p.Entity);
            };
            CommandArgumentParsers parsers = api.ChatCommands.Parsers;
            api.ChatCommands.Create("mind").WithDescription("Psycho Mind Transmission (Yamanaka): /mind <player> <message>. Anyone who just got a mind message can answer with /mind reply <message>.").RequiresPrivilege(Privilege.chat)
                .RequiresPlayer()
                .WithArgs(parsers.Word("player|reply"), parsers.All("message"))
                .HandleWith(OnMindCommand);
        }

        public override void Dispose()
        {
            if (serverInstance == this)
            {
                serverInstance = null;
            }
        }

        /// <summary>
        /// Why <paramref name="e"/> cannot use jutsu right now (chakra points sealed, or body seized), or null when nothing blocks it.
        /// </summary>
        public static string BlockedReason(Entity e)
        {
            ClanJutsuSystem system = serverInstance;
            if (system == null || e == null || !system.sealedUntil.TryGetValue(e.EntityId, out var seal))
            {
                return null;
            }
            if (system.sapi.World.ElapsedMilliseconds >= seal.untilMs)
            {
                return null;
            }
            if (!seal.slowed)
            {
                return "Your chakra points are sealed (Sixty-Four Palms).";
            }
            return "Your body won't obey you (Mind Body Disturbance).";
        }

        /// <summary>
        /// Blocks the player's jutsu for <paramref name="seconds"/>. <paramref name="closeToggles"/> also switches off every
        /// continuous ability; <paramref name="slow"/> marks a seized body and slows walking for the duration.
        /// </summary>
        public void SealChakra(EntityPlayer e, float seconds, string message, bool closeToggles, bool slow = false)
        {
            if (e == null || seconds <= 0f)
            {
                return;
            }
            long untilMs = sapi.World.ElapsedMilliseconds + (long)(seconds * 1000f);
            sealedUntil[e.EntityId] = (untilMs, slow);
            if (closeToggles)
            {
                AbilitySystem abilitySystem = sapi.ModLoader.GetModSystem<AbilitySystem>();
                NinjaAbility[] abilities = AbilitySystem.Abilities;
                foreach (NinjaAbility ability in abilities)
                {
                    if (ability.Kind == AbilityKind.Continuous && AbilitySystem.IsActive(e, ability.Code))
                    {
                        abilitySystem.Deactivate(e, ability.Code);
                    }
                }
            }
            if (slow)
            {
                e.Stats.Set("walkspeed", SeizedStatKey, 0f - Math.Clamp(Config.ShinranshinPlayerSlow, 0f, 1f));
            }
            (e.Player as IServerPlayer)?.SendIngameError("shinobiarts-sealed", message);
        }

        private void Unseal(EntityPlayer e)
        {
            if (e != null)
            {
                sealedUntil.Remove(e.EntityId);
                e.Stats.Remove("walkspeed", SeizedStatKey);
            }
        }

        /// <summary>
        /// Every 250 ms: lifts expired seals, keeps each player's Four Legs speed bonus in step, runs Calorie Control,
        /// and moves the seized creatures.
        /// </summary>
        private void Tick(float dt)
        {
            long now = sapi.World.ElapsedMilliseconds;
            if (sealedUntil.Count > 0)
            {
                foreach (long entityId in (from kv in sealedUntil
                                           where now >= kv.Value.untilMs
                                           select kv.Key).ToList())
                {
                    sealedUntil.Remove(entityId);
                    if (sapi.World.GetEntityById(entityId) is EntityPlayer e)
                    {
                        Unseal(e);
                    }
                }
            }
            IPlayer[] onlinePlayers = sapi.World.AllOnlinePlayers;
            for (int i = 0; i < onlinePlayers.Length; i++)
            {
                EntityPlayer entity = onlinePlayers[i].Entity;
                if (entity == null)
                {
                    continue;
                }
                // Only touch the walkspeed stat when the wanted bonus differs from the one already set.
                float wantedSpeed = (entity.Alive && AbilitySystem.IsActive(entity, ClanJutsu.Shikyaku)) ? ClanJutsu.ShikyakuSpeed(Config, entity) : 0f;
                EntityFloatStats walkspeed = entity.Stats.Find("walkspeed");
                if (Math.Abs(((walkspeed != null && walkspeed.ValuesByKey.TryGetValue(ShikyakuStatKey, out var current)) ? current.Value : 0f) - wantedSpeed) > 0.001f)
                {
                    if (wantedSpeed != 0f)
                    {
                        entity.Stats.Set("walkspeed", ShikyakuStatKey, wantedSpeed);
                    }
                    else
                    {
                        entity.Stats.Remove("walkspeed", ShikyakuStatKey);
                    }
                }
                if (entity.Alive && AbilitySystem.IsActive(entity, ClanJutsu.CalorieControl) && ClanJutsu.CalorieInUse(Config, entity))
                {
                    // Never restore past the chakra cap; satiety is paid for exactly what is restored.
                    float restore = Math.Min(ChakraSystem.GetMax(entity) - ChakraSystem.GetCurrent(entity), ClanJutsu.CalorieChakraPerSecond(Config, entity) * dt);
                    float amount = restore * ClanJutsu.CalorieSatietyPerChakra(Config, entity);
                    if (restore > 0f && SatietyCost.TrySpend(entity, amount))
                    {
                        chakra.Restore(entity, restore);
                    }
                }
            }
            if (controlled.Count > 0)
            {
                ControlTick(dt, now);
            }
        }

        /// <summary>Casts a temporary clan technique; Psycho Mind Transmission only tells the player how to use it.</summary>
        public void Cast(IServerPlayer player, string code, ToggleAbilityPacket packet)
        {
            if (code == ClanJutsu.Shinranshin)
            {
                CastShinranshin(player, packet);
            }
            else if (code == ClanJutsu.SaikoDenshin)
            {
                player.SendIngameError("shinobiarts-mind", "Press the jutsu key to open Mind Transmission, or type /mind <player> <message>.");
            }
        }

        /// <summary>True (and tells the player) when the technique was cast less than <paramref name="cooldown"/> seconds ago. Test mode skips it.</summary>
        private bool OnCooldown(IServerPlayer player, string code, float cooldown, string name)
        {
            long now = sapi.World.ElapsedMilliseconds;
            if (!TestMode.On(player.Entity) && lastCastMs.TryGetValue(player.PlayerUID + "/" + code, out var lastMs) && now - lastMs < cooldown * 1000f)
            {
                player.SendIngameError("shinobiarts-cooldown", name + " is not ready yet.");
                return true;
            }
            return false;
        }

        private void StartCooldown(IServerPlayer player, string code, float cooldown)
        {
            lastCastMs[player.PlayerUID + "/" + code] = sapi.World.ElapsedMilliseconds;
            JutsuCooldowns.Start(player, code, cooldown);
        }

        /// <summary>
        /// Mind Body Disturbance: seizes the creature or player the caster aims at. A player loses jutsu and is slowed;
        /// a creature is driven to attack whatever is nearest (see <see cref="ControlTick"/>).
        /// </summary>
        private void CastShinranshin(IServerPlayer player, ToggleAbilityPacket packet)
        {
            EntityPlayer caster = player.Entity;
            if (OnCooldown(player, ClanJutsu.Shinranshin, ClanJutsu.ShinranshinCooldown(Config, caster), "Mind Body Disturbance"))
            {
                return;
            }
            // Aim along the direction the client sent, or along the server's view vector when the packet has none.
            Vec3d aim = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
            if (aim.Length() < 0.5)
            {
                aim = caster.Pos.GetViewVector().ToVec3d();
            }
            aim.Normalize();
            Entity victim = LookedAt(caster, aim, ClanJutsu.ShinranshinRange(Config, caster), Config.ShinranshinAimDegrees);
            if (victim == null)
            {
                player.SendIngameError("shinobiarts-notarget", "No one there to seize.");
                return;
            }
            if (!chakra.TrySpendExact(caster, ClanJutsu.ShinranshinCost(Config, caster), Config.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }
            StartCooldown(player, ClanJutsu.Shinranshin, ClanJutsu.ShinranshinCooldown(Config, caster));
            // Green sparks around the victim's head.
            Vec3d head = victim.Pos.XYZ.Add(0.0, (victim.SelectionBox?.Y2 ?? 1f) * 0.8, 0.0);
            sapi.World.SpawnParticles(new SimpleParticleProperties(14f, 18f, ColorUtil.ToRgba(150, 230, 130, 240), head.AddCopy(-0.3, -0.2, -0.3), head.AddCopy(0.3, 0.3, 0.3), new Vec3f(-0.3f, 0.2f, -0.3f), new Vec3f(0.3f, 0.8f, 0.3f), 0.8f, -0.02f, 0.3f, 0.6f, EnumParticleModel.Quad)
            {
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -80f)
            });
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/latch"), victim, null, randomizePitch: true, 12f, 0.6f);
            if (victim is EntityPlayer victimPlayer)
            {
                SealChakra(victimPlayer, ClanJutsu.ShinranshinPlayerSeconds(Config, caster), "A foreign will seizes your body! You can't use jutsu and can barely move.", closeToggles: false, slow: true);
            }
            else
            {
                long now = sapi.World.ElapsedMilliseconds;
                controlled[victim.EntityId] = new Controlled
                {
                    Creature = victim,
                    Caster = caster,
                    UntilMs = now + (long)(ClanJutsu.ShinranshinSeconds(Config, caster) * 1000f),
                    NextHitMs = now + 500
                };
                HookAi(victim);
            }
            // A cast always lands on a target, so it earns both the cast and the hit rewards.
            skills.AddSkillUse(caster, SkillSystem.Ninjutsu, Config.BoltCastXp + Config.BoltHitXp);
            prof.Add(caster, ClanJutsu.Shinranshin, Config.ProficiencyPerBoltCast + Config.ProficiencyPerBoltHit);
        }

        /// <summary>
        /// True for a living creature or player other than the caster that can be seized: no mod entities
        /// (clones, summons), no creative or spectator players, and creatures only when they have an AI to take over.
        /// </summary>
        private bool CanSeize(EntityPlayer caster, Entity v)
        {
            if (v == null || v == caster || !v.Alive || v is not EntityAgent || v.Code?.Domain == ChakraSystem.ChannelName)
            {
                return false;
            }
            if (v is EntityPlayer { Player: var player })
            {
                EnumGameMode? gameMode = player?.WorldData?.CurrentGameMode;
                if (gameMode != EnumGameMode.Creative)
                {
                    return gameMode != EnumGameMode.Spectator;
                }
                return false;
            }
            return v.GetBehavior<EntityBehaviorTaskAI>() != null;
        }

        /// <summary>
        /// The seizable entity within <paramref name="range"/> that lies closest to the aim direction, inside a cone of
        /// <paramref name="aimDegrees"/> and with nothing solid in between, or null when there is none.
        /// </summary>
        private Entity LookedAt(EntityPlayer e, Vec3d dir, float range, float aimDegrees)
        {
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            double minCos = Math.Cos(aimDegrees * ((float)Math.PI / 180f));
            Entity result = null;
            double bestCos = -2.0;
            Entity[] candidates = sapi.World.GetEntitiesAround(eye, range, range, (Entity v) => CanSeize(e, v));
            foreach (Entity candidate in candidates)
            {
                // Aim at the middle of the body.
                Vec3d toCandidate = candidate.Pos.XYZ.Add(0.0, (candidate.SelectionBox?.Y2 ?? 1f) / 2f, 0.0) - eye;
                double distance = toCandidate.Length();
                if (!(distance > range) && !(distance < 0.01))
                {
                    double cos = (toCandidate.X * dir.X + toCandidate.Y * dir.Y + toCandidate.Z * dir.Z) / distance;
                    // Close targets get a wider cone, as if they were at least one block wide.
                    double neededCos = Math.Min(minCos, Math.Cos(Math.Atan2(1.0, distance)));
                    if (!(cos < neededCos) && !(cos <= bestCos) && !JutsuAim.Blocked(sapi.World, eye, JutsuAim.BodyCentre(candidate), e.Pos.Dimension))
                    {
                        result = candidate;
                        bestCos = cos;
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// Stops the creature's own AI while it is seized. The task veto is added once per creature and checks
        /// <see cref="controlled"/> each time, so it lets the AI run again as soon as the creature is released.
        /// </summary>
        private void HookAi(Entity v)
        {
            AiTaskManager taskManager = v.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
            if (taskManager == null)
            {
                return;
            }
            if (!aiHooked.TryGetValue(v, out var _))
            {
                taskManager.OnShouldExecuteTask += (IAiTask task) => !controlled.TryGetValue(v.EntityId, out var seized) || seized.Creature != v;
                aiHooked.Add(v, Mark);
            }
            taskManager.StopTasks();
            v.Pos.Motion.Set(0.0, v.Pos.Motion.Y, 0.0);
        }

        /// <summary>
        /// Damage a seized creature deals per hit: the damage of its own melee attack task, or the configured
        /// fallback when it has none.
        /// </summary>
        private float CreatureDamage(Entity v)
        {
            AiTaskManager taskManager = v.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
            if (taskManager?.AllTasks != null)
            {
                foreach (IAiTask task in taskManager.AllTasks)
                {
                    if (task != null)
                    {
                        // AiTaskMeleeAttack.damage (and subclasses) has no public getter; the field is looked up once per task type.
                        Type type = task.GetType();
                        if (!damageFields.TryGetValue(type, out var damageField))
                        {
                            damageField = type.Name.Contains("MeleeAttack") ? AccessTools.Field(type, "damage") : null;
                            damageFields[type] = damageField;
                        }
                        if (damageField != null && damageField.GetValue(task) is float damage && damage > 0f)
                        {
                            return damage;
                        }
                    }
                }
            }
            return Config.ShinranshinCreatureDamage;
        }

        private void Release(Controlled c)
        {
            controlled.Remove(c.Creature.EntityId);
            c.Creature.AnimManager?.StopAnimation("walk");
        }

        /// <summary>
        /// Moves each seized creature: it picks the nearest living creature or survival player (not the caster), walks
        /// up to it and hits it every <c>ShinranshinHitSeconds</c>. Released when the time runs out or it dies.
        /// </summary>
        private void ControlTick(float dt, long now)
        {
            foreach (Controlled c in controlled.Values.ToList())
            {
                Entity v = c.Creature;
                if (!v.Alive || v.ShouldDespawn || now >= c.UntilMs)
                {
                    Release(c);
                    continue;
                }
                if (c.Target == null || !c.Target.Alive || c.Target.Pos.DistanceTo(v.Pos.XYZ) > Config.ShinranshinSeekRange)
                {
                    c.Target = (from x in sapi.World.GetEntitiesAround(v.Pos.XYZ, Config.ShinranshinSeekRange, 4f, (Entity x) => x != v && x != c.Caster && x.Alive && x is EntityAgent && x.IsInteractable && x.Code?.Domain != ChakraSystem.ChannelName && (x is not EntityPlayer { Player: var player } || (player != null && player.WorldData?.CurrentGameMode == EnumGameMode.Survival)))
                                orderby x.Pos.SquareDistanceTo(v.Pos.XYZ)
                                select x).FirstOrDefault();
                }
                Entity target = c.Target;
                v.Pos.Motion.Set(0.0, v.Pos.Motion.Y, 0.0);
                if (target == null)
                {
                    v.AnimManager?.StopAnimation("walk");
                    continue;
                }
                // Face the target on the flat plane.
                Vec3d toTarget = target.Pos.XYZ - v.Pos.XYZ;
                toTarget.Y = 0.0;
                double distance = toTarget.Length();
                float yaw = (float)Math.Atan2(toTarget.X, toTarget.Z);
                v.Pos.Yaw = yaw;
                if (v is EntityAgent agent)
                {
                    agent.BodyYaw = yaw;
                }
                // Within reach when the gap between the two bodies is at most 1.2 blocks.
                double reach = 1.2 + (v.SelectionBox?.XSize ?? 0.6f) / 2f + (target.SelectionBox?.XSize ?? 0.6f) / 2f;
                if (distance > reach)
                {
                    double step = Math.Min(distance - reach + 0.1, Config.ShinranshinMoveSpeed * dt);
                    if (ShadowPossession.TryShift(sapi.World, v, toTarget.X / distance * step, toTarget.Z / distance * step))
                    {
                        v.AnimManager?.StartAnimation("walk");
                    }
                    else
                    {
                        v.AnimManager?.StopAnimation("walk");
                    }
                    continue;
                }
                v.AnimManager?.StopAnimation("walk");
                if (now >= c.NextHitMs)
                {
                    c.NextHitMs = now + (long)(Config.ShinranshinHitSeconds * 1000f);
                    v.AnimManager?.StartAnimation("attack");
                    target.ReceiveDamage(new DamageSource
                    {
                        Source = EnumDamageSource.Entity,
                        SourceEntity = v,
                        CauseEntity = v,
                        SourcePos = v.Pos.XYZ,
                        Type = EnumDamageType.BluntAttack,
                        KnockbackStrength = KnockbackCompat.Strength(0.3f)
                    }, CreatureDamage(v));
                }
            }
        }

        private void OnMindPacket(IServerPlayer player, MindMessagePacket p)
        {
            SendMind(player, p?.Target, p?.Text);
        }

        /// <summary>
        /// /mind &lt;player&gt; &lt;message&gt; sends a Psycho Mind Transmission; /mind reply &lt;message&gt; answers the last
        /// one received, for free, while the reply window is open.
        /// </summary>
        private TextCommandResult OnMindCommand(TextCommandCallingArgs args)
        {
            IServerPlayer caller = args.Caller.Player as IServerPlayer;
            string targetName = args[0] as string;
            string message = args[1] as string;
            if (caller == null)
            {
                return TextCommandResult.Error("Players only.");
            }
            if (string.Equals(targetName, "reply", StringComparison.OrdinalIgnoreCase))
            {
                if (!replyTo.TryGetValue(caller.PlayerUID, out var link) || sapi.World.ElapsedMilliseconds > link.untilMs)
                {
                    return TextCommandResult.Error("No open mind link to answer.");
                }
                if (sapi.World.PlayerByUid(link.senderUid) is not IServerPlayer { ConnectionState: EnumClientState.Playing } sender)
                {
                    return TextCommandResult.Error("The link has gone quiet.");
                }
                string cleaned = Clean(message);
                if (cleaned.Length == 0)
                {
                    return TextCommandResult.Error("Say something.");
                }
                sender.SendMessage(GlobalConstants.GeneralChatGroup, $"<font color=\"#c9a0ff\">[Mind] {caller.PlayerName}: {cleaned}</font>", EnumChatType.Notification);
                return TextCommandResult.Success($"<font color=\"#c9a0ff\">[Mind] to {sender.PlayerName}: {cleaned}</font>");
            }
            string error = SendMind(caller, targetName, message);
            if (error != null)
            {
                return TextCommandResult.Error(error);
            }
            return TextCommandResult.Success();
        }

        /// <summary>Trims a chat message, escapes VTML angle brackets and cuts it to 240 characters.</summary>
        private static string Clean(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return "";
            }
            text = text.Trim().Replace("<", "&lt;").Replace(">", "&gt;");
            if (text.Length <= 240)
            {
                return text;
            }
            return text.Substring(0, 240);
        }

        /// <summary>
        /// Sends a Psycho Mind Transmission from <paramref name="player"/> to the online player whose name matches
        /// <paramref name="targetName"/> (an exact match first, else the first name starting with it). Checks unlock,
        /// seals, range, cooldown and chakra. Returns null on success, or the error that was shown to the player.
        /// </summary>
        private string SendMind(IServerPlayer player, string targetName, string text)
        {
            EntityPlayer caster = player?.Entity;
            if (caster == null)
            {
                return "Not in the world.";
            }
            NinjaAbility a = AbilitySystem.Get(ClanJutsu.SaikoDenshin);
            if (!AbilitySystem.IsUnlocked(caster, a))
            {
                return Fail("Psycho Mind Transmission: " + AbilitySystem.LockReason(caster, a));
            }
            string blocked = BlockedReason(caster);
            if (blocked != null)
            {
                return Fail(blocked);
            }
            string cleaned = Clean(text);
            if (cleaned.Length == 0)
            {
                return Fail("Say something.");
            }
            if (string.IsNullOrWhiteSpace(targetName))
            {
                return Fail("Who should hear it?");
            }
            IServerPlayer receiver = (from p in sapi.World.AllOnlinePlayers.OfType<IServerPlayer>()
                                      where p != player && p.Entity != null
                                      orderby (!string.Equals(p.PlayerName, targetName, StringComparison.OrdinalIgnoreCase)) ? 1 : 0
                                      select p).FirstOrDefault((IServerPlayer p) => p.PlayerName.StartsWith(targetName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (receiver == null)
            {
                return Fail("No one called " + targetName + " is online.");
            }
            float range = ClanJutsu.MindRange(Config, caster);
            if (receiver.Entity.Pos.Dimension != caster.Pos.Dimension || receiver.Entity.Pos.DistanceTo(caster.Pos.XYZ) > range)
            {
                return Fail($"{receiver.PlayerName} is beyond your reach ({range:0} blocks).");
            }
            // OnCooldown has already shown its own message.
            if (OnCooldown(player, ClanJutsu.SaikoDenshin, ClanJutsu.MindCooldown(Config, caster), "Psycho Mind Transmission"))
            {
                return "Not ready yet.";
            }
            if (!chakra.TrySpendExact(caster, ClanJutsu.MindCost(Config, caster), Config.BoltChakraGrowth))
            {
                return Fail("Not enough chakra.");
            }
            StartCooldown(player, ClanJutsu.SaikoDenshin, ClanJutsu.MindCooldown(Config, caster));
            receiver.SendMessage(GlobalConstants.GeneralChatGroup, $"<font color=\"#c9a0ff\">[Mind] {player.PlayerName}: {cleaned}</font>  <font color=\"#9a88b8\">(answer with /mind reply &lt;message&gt;)</font>", EnumChatType.Notification);
            player.SendMessage(GlobalConstants.GeneralChatGroup, $"<font color=\"#c9a0ff\">[Mind] to {receiver.PlayerName}: {cleaned}</font>", EnumChatType.Notification);
            // The receiver may answer with /mind reply for a while.
            replyTo[receiver.PlayerUID] = (player.PlayerUID, sapi.World.ElapsedMilliseconds + (long)(Config.SaikoDenshinReplySeconds * 1000f));
            skills.AddSkillUse(caster, SkillSystem.Ninjutsu, Config.BoltCastXp);
            prof.Add(caster, ClanJutsu.SaikoDenshin, Config.ProficiencyPerBoltCast);
            return null;
            string Fail(string msg)
            {
                player.SendIngameError("shinobiarts-mind", msg);
                return msg;
            }
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
        }

        /// <summary>Client: opens the Mind Transmission dialog, which sends its message to the server as a packet.</summary>
        public void OpenMindDialog()
        {
            if (capi == null)
            {
                return;
            }
            if (dialog == null)
            {
                dialog = new GuiDialogMindTransmission(capi, (string who, string text) =>
                {
                    capi.Network.GetChannel(ChakraSystem.ChannelName).SendPacket(new MindMessagePacket
                    {
                        Target = who,
                        Text = text
                    });
                });
            }
            if (!dialog.IsOpened())
            {
                dialog.TryOpen();
            }
        }
    }

    /// <summary>Small dialog with a player name and a message field for Psycho Mind Transmission.</summary>
    public class GuiDialogMindTransmission : GuiDialog
    {
        private readonly Action<string, string> send;

        // Current contents of the recipient and message fields.
        private string who = "";

        private string message = "";

        public override string ToggleKeyCombinationCode => null;

        public GuiDialogMindTransmission(ICoreClientAPI capi, Action<string, string> send)
            : base(capi)
        {
            this.send = send;
        }

        public override void OnGuiOpened()
        {
            Compose();
            base.OnGuiOpened();
        }

        private void Compose()
        {
            ElementBounds background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            ElementBounds whoLabel = ElementBounds.Fixed(0.0, 30.0, 360.0, 20.0);
            ElementBounds whoInput = ElementBounds.Fixed(0.0, 52.0, 360.0, 28.0);
            ElementBounds messageLabel = ElementBounds.Fixed(0.0, 90.0, 360.0, 20.0);
            ElementBounds messageInput = ElementBounds.Fixed(0.0, 112.0, 360.0, 28.0);
            ElementBounds sendButton = ElementBounds.Fixed(260.0, 152.0, 100.0, 26.0);
            background.WithChildren(whoLabel, whoInput, messageLabel, messageInput, sendButton);
            ElementBounds bounds = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
            SingleComposer = capi.Gui.CreateCompo("shinobiarts-mind", bounds).AddShadedDialogBG(background).AddDialogTitleBar("Psycho Mind Transmission", () =>
            {
                TryClose();
            })
                .BeginChildElements(background)
                .AddStaticText("Player", CairoFont.WhiteSmallText(), whoLabel)
                .AddTextInput(whoInput, (string s) =>
                {
                    who = s;
                }, CairoFont.TextInput(), "who")
                .AddStaticText("Message", CairoFont.WhiteSmallText(), messageLabel)
                .AddTextInput(messageInput, (string s) =>
                {
                    message = s;
                }, CairoFont.TextInput(), "text")
                .AddSmallButton("Send", OnSend, sendButton)
                .EndChildElements()
                .Compose();
            TextInputCompat.Set(SingleComposer.GetTextInput("who"), who);
            // Keep the last recipient, start with an empty message, and focus whichever field needs typing.
            TextInputCompat.Set(SingleComposer.GetTextInput("text"), "");
            message = "";
            SingleComposer.FocusElement(SingleComposer.GetTextInput(string.IsNullOrEmpty(who) ? "who" : "text").TabIndex);
        }

        private bool OnSend()
        {
            if (!string.IsNullOrWhiteSpace(who) && !string.IsNullOrWhiteSpace(message))
            {
                send(who.Trim(), message.Trim());
            }
            TryClose();
            return true;
        }

        public override bool OnEscapePressed()
        {
            TryClose();
            return true;
        }
    }

    /// <summary>Client to server: a Psycho Mind Transmission typed in the dialog.</summary>
    [ProtoContract]
    public class MindMessagePacket
    {
        [ProtoMember(1)]
        public string Target;

        [ProtoMember(2)]
        public string Text;
    }
}
