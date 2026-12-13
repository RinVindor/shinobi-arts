using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>What a genjutsu does to its victim while it holds.</summary>
    public enum GenjutsuEffect
    {
        /// <summary>Frozen in place by a horrifying vision.</summary>
        Terror,
        /// <summary>Blinded: creatures lose their targets, players see black.</summary>
        Darkness,
        /// <summary>Fright Technique: the victim deals less damage.</summary>
        Dread,
        // Effects used by the starter genjutsu (StarterGenjutsu.cs).
        /// <summary>Shitsukentō / Shinheki: creatures stop; players' screens swim (any jutsu key = Kai).</summary>
        Daze,
        /// <summary>Jukusui: asleep; any damage wakes the victim; no Kai while asleep.</summary>
        Sleep,
        /// <summary>Non-lethal strain reached the victim's health: knocked out, damage doesn't wake them.</summary>
        KnockedOut,
        /// <summary>Ikaku (and Shitsukentō at Expert): creatures lose interest in their targets. Creatures only.</summary>
        Ignore,
        /// <summary>Ikaku at Master: weak creatures run away from the caster. Creatures only.</summary>
        Flee,
        /// <summary>Mist Servant: creatures chase an illusory servant. Creatures only.</summary>
        Lure
    }

    /// <summary>One genjutsu: its names, rank, effect and how it is aimed.</summary>
    public class GenjutsuDef
    {
        public string Code;

        public string English;

        public string Romaji;

        public string Rank;

        public bool NeedsSeals;

        public GenjutsuEffect Effect;

        /// <summary>True: catches everyone within reach around the caster. False: catches the one creature looked at.</summary>
        public bool Area;

        public int UnlockLevel;

        /// <summary>What proficiency improves, shown in the jutsu tooltip.</summary>
        public string Improves;

        /// <summary>The victim has to meet the caster's eyes (see GenjutsuSystem.MeetsGaze).</summary>
        public bool Gaze;

        /// <summary>Kekkei genkai needed to know this genjutsu, or null.</summary>
        public string Bloodline;

        /// <summary>Kekkei genkai that must be switched on to cast it, or null.</summary>
        public string RequiresActive;
    }

    /// <summary>Genjutsu definitions and their cost, cooldown, duration and reach formulas.</summary>
    public static class Genjutsu
    {
        public const string HellViewing = "narakumi";

        public const string Darkness = "kokuangyou";

        public const string Fright = "kyougaku";

        public const string BodyBind = "taibakudou";

        public const string SharinganGenjutsu = "genjutsusharingan";

        /// <summary>Watched attribute holding a caught player's genjutsu state ("terror", "sleep" ...), empty when free.</summary>
        public const string AttrKey = "shinobiarts:genjutsu";

        public static readonly GenjutsuDef[] All = new GenjutsuDef[]
        {
            new GenjutsuDef
            {
                Code = HellViewing,
                English = "Demonic Mirage: Living Hell Technique",
                Romaji = "Magen: Narakumi no Jutsu",
                Rank = "C",
                NeedsSeals = true,
                Effect = GenjutsuEffect.Terror,
                Area = false,
                UnlockLevel = 0,
                Improves = "lasts longer, reaches further, shorter cooldown, cheaper; seals become automatic at Adept"
            },
            new GenjutsuDef
            {
                Code = Darkness,
                English = "Bringer-of-Darkness Technique",
                Romaji = "Genjutsu: Kokuangyō no Jutsu",
                Rank = "A",
                NeedsSeals = true,
                Effect = GenjutsuEffect.Darkness,
                Area = true,
                UnlockLevel = 10,
                Improves = "lasts longer, wider area, shorter cooldown, cheaper; seals become automatic at Adept"
            },
            new GenjutsuDef
            {
                Code = Fright,
                English = "Fright Technique",
                Romaji = "Kyōgaku no Jutsu",
                Rank = "D",
                NeedsSeals = false,
                Effect = GenjutsuEffect.Dread,
                Area = false,
                UnlockLevel = 2,
                Gaze = true,
                Improves = "lasts longer, reaches further, shorter cooldown, cheaper"
            },
            new GenjutsuDef
            {
                Code = BodyBind,
                English = "Body Binding Stare Technique",
                Romaji = "Taibakudō no Jutsu",
                Rank = "C",
                NeedsSeals = true,
                Effect = GenjutsuEffect.Terror,
                Area = false,
                UnlockLevel = 6,
                Gaze = true,
                Improves = "holds longer, reaches further, shorter cooldown, cheaper; seals become automatic at Adept"
            },
            new GenjutsuDef
            {
                Code = SharinganGenjutsu,
                English = "Mind Snare",
                Romaji = "Genjutsu: Sharingan",
                Rank = "C",
                NeedsSeals = true,
                Effect = GenjutsuEffect.Terror,
                Area = false,
                UnlockLevel = 3,
                Gaze = true,
                Bloodline = "sharingan",
                RequiresActive = "sharingan",
                Improves = "holds longer, reaches further, shorter cooldown, cheaper; seals become automatic at Adept"
            }
        }.Concat(StarterGenjutsu.Defs).ToArray();

        /// <summary>Added to the state when Subdued Illusion hides the genjutsu's on-screen text from the victim.</summary>
        public const string SubduedSuffix = ":subdued";

        public static GenjutsuDef Get(string code) => All.FirstOrDefault(g => g.Code == code);
        public static bool Is(string code) => Get(code) != null;
        public static string Improves(string code) => Get(code)?.Improves;

        public static IEnumerable<JutsuInfo> CatalogEntries() => All.Select(g => new JutsuInfo
        {
            Code = g.Code,
            English = g.English,
            Romaji = g.Romaji,
            Rank = g.Rank,
            Skill = SkillSystem.Genjutsu,
            NeedsSeals = g.NeedsSeals
        });

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            return All.Select((GenjutsuDef g) => new NinjaAbility
            {
                Code = g.Code,
                Name = g.English,
                Skill = SkillSystem.Genjutsu,
                UnlockLevel = g.UnlockLevel,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Bloodline = g.Bloodline
            });
        }

        private static float BaseCost(ShinobiConfig cfg, GenjutsuDef g)
        {
            return StarterGenjutsu.BaseCost(cfg, g.Code) ?? g.Code switch
            {
                Darkness => cfg.DarknessChakraCost,
                Fright => cfg.FrightChakraCost,
                BodyBind => cfg.BodyBindChakraCost,
                SharinganGenjutsu => cfg.SharinganGenjutsuChakraCost,
                _ => cfg.HellViewingChakraCost,
            };
        }

        private static float BaseCooldown(ShinobiConfig cfg, GenjutsuDef g)
        {
            return StarterGenjutsu.BaseCooldown(cfg, g.Code) ?? g.Code switch
            {
                Darkness => cfg.DarknessCooldown,
                Fright => cfg.FrightCooldown,
                BodyBind => cfg.BodyBindCooldown,
                SharinganGenjutsu => cfg.SharinganGenjutsuCooldown,
                _ => cfg.HellViewingCooldown,
            };
        }

        private static float BaseSeconds(ShinobiConfig cfg, GenjutsuDef g)
        {
            return g.Code switch
            {
                Darkness => cfg.DarknessSeconds,
                Fright => cfg.FrightSeconds,
                BodyBind => cfg.BodyBindSeconds,
                SharinganGenjutsu => cfg.SharinganGenjutsuSeconds,
                _ => cfg.HellViewingSeconds,
            };
        }

        private static float BaseReach(ShinobiConfig cfg, GenjutsuDef g)
        {
            return g.Code switch
            {
                Darkness => cfg.DarknessRadius,
                Fright => cfg.FrightRange,
                BodyBind => cfg.BodyBindRange,
                SharinganGenjutsu => cfg.SharinganGenjutsuRange,
                _ => cfg.HellViewingRange,
            };
        }

        public static float Cost(ShinobiConfig cfg, Entity e, GenjutsuDef g)
            => BaseCost(cfg, g) * ProficiencySystem.CostMul(e, g.Code) * PerkSystem.BranchCostMul(e, SkillSystem.Genjutsu);

        public static float Cooldown(ShinobiConfig cfg, Entity e, GenjutsuDef g)
            => BaseCooldown(cfg, g) * Math.Max(0.2f, 2f - ProficiencySystem.Power(e, g.Code)) * JutsuMods.CooldownMul(e, g.Code);

        /// <summary>Seconds a creature stays caught (players: times GenjutsuPlayerDurationMul, then skill difference).</summary>
        public static float Duration(ShinobiConfig cfg, Entity e, GenjutsuDef g)
            => BaseSeconds(cfg, g) * ProficiencySystem.Power(e, g.Code) * JutsuMods.DurationMul(e, g.Code);

        /// <summary>Look-at genjutsu: how far away you can catch someone's eye. Area genjutsu: radius around you.</summary>
        public static float Reach(ShinobiConfig cfg, Entity e, GenjutsuDef g)
            => BaseReach(cfg, g) * ProficiencySystem.Power(e, g.Code) * JutsuMods.ReachMul(e, g.Code)
               * (g.Gaze ? 1f : JutsuMods.AreaMul(e, g.Code));

        /// <summary>Aim cone (degrees) for look-at genjutsu: Doujutsu Proficiency widens it for gaze genjutsu.</summary>
        public static float AimDegrees(ShinobiConfig cfg, Entity e, GenjutsuDef g)
            => cfg.HellViewingAimDegrees * (g.Gaze ? 1f + PerkSystem.DoujutsuProficiencyAim * PerkSystem.GetRank(e, PerkSystem.DoujutsuProficiency) : 1f);

        /// <summary>Chakra a victim pays to break a genjutsu (Kai): more against Resilient Genjutsu, less with Genjutsu Counter or an active Sharingan.</summary>
        public static float KaiCost(ShinobiConfig cfg, Entity victim, Entity caster)
        {
            float cost = cfg.GenjutsuReleaseChakraCost;
            if (caster != null)
            {
                cost *= 1f + 0.5f * PerkSystem.GetRank(caster, PerkSystem.ResilientGenjutsu);
            }
            if (PerkSystem.GetRank(victim, PerkSystem.GenjutsuCounter) > 0)
            {
                cost *= 0.5f;
            }
            if (Sharingan.IsOn(victim))
            {
                cost *= cfg.SharinganKaiCostMul;
            }
            return cost;
        }

        /// <summary>
        /// Duration multiplier on a player victim: each Genjutsu level the victim has over the caster shortens it.
        /// Chakra Penetration cancels part of that gap for compulsion genjutsu.
        /// </summary>
        public static float PlayerMul(ShinobiConfig cfg, Entity caster, Entity victim, GenjutsuDef g = null)
        {
            int levelGap = SkillSystem.GetLevel(victim, SkillSystem.Genjutsu) - SkillSystem.GetLevel(caster, SkillSystem.Genjutsu);
            if (levelGap > 0 && g != null && PerkSystem.GenjutsuSubtype(g.Code) == JutsuTags.Compulsion)
            {
                levelGap = Math.Max(0, levelGap - 2 * PerkSystem.GetRank(caster, PerkSystem.ChakraPenetration));
            }
            return cfg.GenjutsuPlayerDurationMul * Math.Clamp(1f - cfg.GenjutsuResistPerLevel * levelGap, 0.3f, 1.5f);
        }

        /// <summary>The entity's genjutsu state (see <see cref="AttrKey"/>), "" when free.</summary>
        public static string StateOf(Entity e) => e?.WatchedAttributes.GetString(AttrKey) ?? "";
        public static bool IsCaught(Entity e) => !string.IsNullOrEmpty(StateOf(e));
    }

    /// <summary>Server: casts genjutsu, holds caught creatures and players, and lets them go when time runs out or Kai is used.</summary>
    public class GenjutsuSystem : ModSystem
    {
        /// <summary>One entity held by a genjutsu.</summary>
        private class Caught
        {
            public Entity Victim;

            public GenjutsuEffect Effect;

            public long UntilMs;

            public Entity Caster;

            /// <summary>Flee: the point the creature runs away from.</summary>
            public Vec3d FleeFrom;

            /// <summary>Lure: the illusory servant the creature chases.</summary>
            public Entity LureTo;

            /// <summary>Effect that follows when this one runs out, if any.</summary>
            public GenjutsuEffect? After;

            public float AfterSeconds;

            /// <summary>Animation started on the creature, stopped again on release.</summary>
            public string Anim;

            /// <summary>Lure: when the creature next swings at the servant.</summary>
            public long NextSwingMs;
        }

        private const string SlowKey = "shinobiarts-genjutsu";

        private ICoreServerAPI sapi;

        private ChakraSystem chakra;

        private SkillSystem skills;

        private ProficiencySystem prof;

        private static GenjutsuSystem instance;

        private readonly Dictionary<long, Caught> caught = new Dictionary<long, Caught>();

        /// <summary>Entity id to the time it can be caught again (Genjutsu Counter after a Kai).</summary>
        private readonly Dictionary<long, long> immuneUntilMs = new Dictionary<long, long>();

        /// <summary>"playerUid/code" to the time of the last cast, for cooldowns.</summary>
        private readonly Dictionary<string, long> lastCastMs = new Dictionary<string, long>();

        /// <summary>Creatures whose AI task manager already has the veto hook.</summary>
        private readonly ConditionalWeakTable<Entity, object> aiHooked = new ConditionalWeakTable<Entity, object>();

        /// <summary>Entities whose health behaviour already has the on-damage hook.</summary>
        private readonly ConditionalWeakTable<Entity, object> hurtHooked = new ConditionalWeakTable<Entity, object>();

        private static readonly object Mark = new object();

        /// <summary>Cache for <see cref="IsTargeted"/>, per AI task type.</summary>
        private static readonly Dictionary<Type, bool> targetedTaskTypes = new Dictionary<Type, bool>();

        ShinobiConfig Config => chakra.Config;

        /// <summary>Server: damage multiplier for something this entity deals (Fright Technique: less while it dreads).</summary>
        public static float DamageDealtMul(Entity attacker)
        {
            var self = instance;
            if (self == null || attacker == null || !self.caught.TryGetValue(attacker.EntityId, out var c) || c.Effect != GenjutsuEffect.Dread) return 1f;
            return Math.Clamp(1f - self.Config.FrightDamageCut, 0f, 1f);
        }

        public override double ExecuteOrder() => 0.08;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            instance = this;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            prof = api.ModLoader.GetModSystem<ProficiencySystem>();
            api.Event.RegisterGameTickListener(Tick, 250);
            api.Event.PlayerJoin += p => Release(p.Entity);       // never log in stuck in an old illusion
            api.Event.PlayerDeath += (p, ds) => Release(p.Entity);
        }

        /// <summary>Server: cast a genjutsu, either around the caster (area) or on the creature looked at.</summary>
        public void Cast(IServerPlayer player, GenjutsuDef g, ToggleAbilityPacket packet)
        {
            if (StarterGenjutsu.Is(g.Code))
            {
                sapi.ModLoader.GetModSystem<StarterGenjutsuSystem>()?.Cast(player, g, packet);
                return;
            }
            EntityPlayer entity = player.Entity;
            long castMs = sapi.World.ElapsedMilliseconds;
            string key = player.PlayerUID + "/" + g.Code;
            float cooldown = Genjutsu.Cooldown(Config, entity, g);
            if (g.RequiresActive != null && !AbilitySystem.IsActive(entity, g.RequiresActive))
            {
                player.SendIngameError("shinobiarts-requires", (g.Romaji ?? g.English) + " needs your " + KekkeiGenkai.NameOf(g.RequiresActive) + " active.");
                return;
            }
            if (!TestMode.On(entity) && lastCastMs.TryGetValue(key, out var lastMs) && castMs - lastMs < cooldown * 1000f)
            {
                player.SendIngameError("shinobiarts-cooldown", g.English + " is not ready yet.");
                return;
            }
            float reach = Genjutsu.Reach(Config, entity, g);
            bool lookedAway = false;
            List<Entity> victims;
            if (g.Area)
            {
                victims = FindAround(entity, reach);
            }
            else
            {
                // Aim along the direction the client sent; fall back to the server's view vector.
                Vec3d aim = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
                if (aim.Length() < 0.5)
                {
                    aim = entity.Pos.GetViewVector().ToVec3d();
                }
                aim.Normalize();
                Entity target = FindLookedAt(entity, aim, reach, Genjutsu.AimDegrees(Config, entity, g));
                if (target != null && g.Gaze && !MeetsGaze(entity, target))
                {
                    target = null;
                    lookedAway = true;
                }
                victims = ((target == null) ? new List<Entity>() : new List<Entity> { target });
            }
            long nowMs = sapi.World.ElapsedMilliseconds;
            // Skip anyone still immune after breaking a genjutsu.
            victims.RemoveAll(v => immuneUntilMs.TryGetValue(v.EntityId, out var until) && nowMs < until);
            if (victims.Count == 0)
            {
                string message;
                if (g.Area)
                {
                    message = "No one is close enough to be caught.";
                }
                else
                {
                    message = lookedAway ? "They aren't looking at you." : "No one meets your gaze.";
                }
                player.SendIngameError("shinobiarts-notarget", message);
                return;
            }
            if (!chakra.TrySpendExact(entity, Genjutsu.Cost(Config, entity, g), Config.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }
            lastCastMs[key] = castMs;
            JutsuCooldowns.Start(player, g.Code, cooldown);
            float duration = Genjutsu.Duration(Config, entity, g);
            foreach (Entity victim in victims)
            {
                float seconds = ((victim is EntityPlayer) ? (duration * Genjutsu.PlayerMul(Config, entity, victim, g)) : duration) * PerkSystem.GenjutsuTakenMul(victim) * Sharingan.GenjutsuTakenMul(Config, victim);
                Apply(victim, g.Effect, seconds, entity);
                prof.Add(entity, g.Code, Config.ProficiencyPerBoltHit);
            }
            Vec3d pos = entity.Pos.XYZ;
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/latch"), pos.X, pos.Y, pos.Z, null, randomizePitch: true, 12f, 0.6f);
            skills.AddSkillUse(entity, SkillSystem.Genjutsu, Config.GenjutsuCastXp + Config.GenjutsuXpPerVictim * victims.Count);
            prof.Add(entity, g.Code, Config.ProficiencyPerBoltCast);
        }

        /// <summary>Whether a genjutsu can take hold of v: living creatures with AI, and players in survival play.</summary>
        public bool CanCatch(Entity caster, Entity v)
        {
            if (v == null || v == caster || !v.Alive || v is not EntityAgent)
            {
                return false;
            }
            // Entities from this mod's own domain are never caught.
            if (v.Code?.Domain == ChakraSystem.ChannelName)
            {
                return false;
            }
            if (v is EntityPlayer { Player: var player })
            {
                EnumGameMode? mode = player?.WorldData?.CurrentGameMode;
                if (mode != EnumGameMode.Creative)
                {
                    return mode != EnumGameMode.Spectator;
                }
                return false;
            }
            return v.GetBehavior<EntityBehaviorTaskAI>() != null;
        }

        /// <summary>Everyone catchable within radius of the caster's eyes (vertical reach 0.6 of the radius).</summary>
        public List<Entity> FindAround(EntityPlayer e, float radius)
        {
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            return sapi.World.GetEntitiesAround(eye, radius, radius * 0.6f, v => CanCatch(e, v) && v.Pos.XYZ.DistanceTo(eye) <= radius).ToList();
        }

        /// <summary>
        /// Gaze genjutsu: another ninja must be looking your way (within 60 degrees) to meet your eyes;
        /// creatures can't avert their gaze. Hidden Gaze lifts the rule.
        /// </summary>
        bool MeetsGaze(EntityPlayer caster, Entity v)
        {
            if (v is not EntityPlayer vp || (PerkSystem.GetRank(caster, PerkSystem.HiddenGaze) > 0 && !PerkSystem.HasGazeCounter(v))) return true;
            var look = vp.Pos.GetViewVector().ToVec3d();
            var to = caster.Pos.XYZ.Add(caster.LocalEyePos) - vp.Pos.XYZ.Add(vp.LocalEyePos);
            double len = to.Length() * look.Length();
            if (len < 0.001) return true;
            return (look.X * to.X + look.Y * to.Y + look.Z * to.Z) / len >= Math.Cos(60 * GameMath.DEG2RAD);
        }

        /// <summary>
        /// The catchable entity best lined up with dir within range and the aim cone, with a clear line of sight.
        /// Close targets get a wider cone so a body filling the view still counts.
        /// </summary>
        public Entity FindLookedAt(EntityPlayer e, Vec3d dir, float range, float aimDegrees)
        {
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            double minCos = Math.Cos(aimDegrees * ((float)Math.PI / 180f));
            Entity best = null;
            double bestCos = minCos;
            Entity[] candidates = sapi.World.GetEntitiesAround(eye, range, range, v => CanCatch(e, v));
            foreach (Entity candidate in candidates)
            {
                Vec3d aimPoint = candidate.Pos.XYZ.Add(0.0, candidate.SelectionBox.Y2 / 2f, 0.0);
                Vec3d toCandidate = aimPoint - eye;
                double distance = toCandidate.Length();
                if (!(distance > range) && !(distance < 0.01))
                {
                    // Cosine of the angle between the aim and the candidate's middle.
                    double cos = (toCandidate.X * dir.X + toCandidate.Y * dir.Y + toCandidate.Z * dir.Z) / distance;
                    double needCos = Math.Min(minCos, Math.Cos(Math.Atan2(1.0, distance)));
                    // Keep the best lined-up candidate; on a tie the earlier one stays.
                    if (!(cos < needCos) && (!(cos <= bestCos) || best == null) && InSight(eye, aimPoint))
                    {
                        best = candidate;
                        bestCos = cos;
                    }
                }
            }
            return best;
        }

        /// <summary>No opaque solid block between the two points (sampled every quarter block).</summary>
        public bool InSight(Vec3d from, Vec3d to)
        {
            IBlockAccessor blockAccessor = sapi.World.BlockAccessor;
            Vec3d delta = to - from;
            int steps = (int)(delta.Length() * 4.0);
            BlockPos pos = new BlockPos(0);
            for (int i = 1; i < steps; i++)
            {
                double t = (double)i / steps;
                pos.Set((int)Math.Floor(from.X + delta.X * t), (int)Math.Floor(from.Y + delta.Y * t), (int)Math.Floor(from.Z + delta.Z * t));
                Block block = blockAccessor.GetBlock(pos);
                if (block != null && block.Id != 0)
                {
                    Cuboidf[] boxes = block.GetCollisionBoxes(blockAccessor, pos);
                    if (boxes != null && boxes.Length != 0 && block.SideOpaque.Any)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private void Apply(Entity v, GenjutsuEffect effect, float seconds, Entity caster)
        {
            ApplyEffect(v, effect, seconds, caster);
        }

        /// <summary>
        /// The genjutsu holding a creature right now, for creatures that run their own brain instead of
        /// task AI (NPC shinobi). Returns false when the creature is free.
        /// </summary>
        public bool CreatureState(Entity v, out GenjutsuEffect effect, out Vec3d fleeFrom, out Entity lureTo)
        {
            effect = GenjutsuEffect.Darkness;
            fleeFrom = null;
            lureTo = null;
            if (v == null || !caught.TryGetValue(v.EntityId, out var c) || c.Victim != v) return false;
            if (sapi.World.ElapsedMilliseconds > c.UntilMs) return false;
            effect = c.Effect;
            fleeFrom = c.FleeFrom ?? c.Caster?.Pos.XYZ;
            lureTo = c.LureTo;
            return true;
        }

        /// <summary>True for effects that only work on creatures (players are left alone).</summary>
        public static bool CreatureOnly(GenjutsuEffect effect)
        {
            return effect == GenjutsuEffect.Ignore || effect == GenjutsuEffect.Flee || effect == GenjutsuEffect.Lure;
        }

        /// <summary>Public entry for the starter genjutsu and strain. Returns false if nothing happened.</summary>
        public bool ApplyEffect(Entity v, GenjutsuEffect effect, float seconds, Entity caster, Vec3d fleeFrom = null, Entity lureTo = null, GenjutsuEffect? after = null, float afterSeconds = 0f)
        {
            if (v == null || !v.Alive || seconds <= 0f)
            {
                return false;
            }
            if (v is EntityPlayer && CreatureOnly(effect))
            {
                return false;
            }
            long untilMs = sapi.World.ElapsedMilliseconds + (long)(seconds * 1000f);
            // The same effect again extends it; a different one replaces it.
            if (caught.TryGetValue(v.EntityId, out var existing) && existing.Effect == effect)
            {
                existing.UntilMs = Math.Max(existing.UntilMs, untilMs);
                existing.Caster = caster ?? existing.Caster;
                existing.FleeFrom = fleeFrom ?? existing.FleeFrom;
                existing.LureTo = lureTo ?? existing.LureTo;
                if (after.HasValue)
                {
                    existing.After = after;
                    existing.AfterSeconds = afterSeconds;
                }
            }
            else
            {
                if (existing != null)
                {
                    Release(v);
                }
                caught[v.EntityId] = new Caught
                {
                    Victim = v,
                    Effect = effect,
                    UntilMs = untilMs,
                    Caster = caster,
                    FleeFrom = fleeFrom,
                    LureTo = lureTo,
                    After = after,
                    AfterSeconds = afterSeconds
                };
            }
            HookHurt(v);
            if (v is EntityPlayer victimPlayer)
            {
                bool subdued = caster != null && PerkSystem.GetRank(caster, PerkSystem.SubduedIllusion) > 0;
                string state = effect switch
                {
                    GenjutsuEffect.Terror => "terror",
                    GenjutsuEffect.Dread => "dread",
                    GenjutsuEffect.Daze => "daze",
                    GenjutsuEffect.Sleep => "sleep",
                    GenjutsuEffect.KnockedOut => "knockout",
                    _ => "darkness",
                };
                // A knock-out is always shown.
                if (effect == GenjutsuEffect.KnockedOut)
                {
                    subdued = false;
                }
                victimPlayer.WatchedAttributes.SetString(Genjutsu.AttrKey, subdued ? (state + Genjutsu.SubduedSuffix) : state);
                if (effect == GenjutsuEffect.Terror || effect == GenjutsuEffect.Sleep || effect == GenjutsuEffect.KnockedOut)
                {
                    victimPlayer.Stats.Set("walkspeed", SlowKey, -1f);
                }
                if (victimPlayer.Player is IServerPlayer sp && !subdued)
                {
                    if (effect == GenjutsuEffect.KnockedOut)
                    {
                        sp.SendIngameError(SlowKey, "The strain on your mind is too much. You black out!");
                    }
                    else if (effect == GenjutsuEffect.Sleep)
                    {
                        sp.SendIngameError(SlowKey, "Genjutsu! You fall into a deep sleep. Any hit will wake you.");
                    }
                    else
                    {
                        sp.SendIngameError(SlowKey, "Genjutsu! " + effect switch
                        {
                            GenjutsuEffect.Terror => "A horrifying vision freezes you in place!",
                            GenjutsuEffect.Dread => "Something feels terribly wrong; your blows falter!",
                            GenjutsuEffect.Daze => "Your thoughts drift and the world swims!",
                            _ => "Darkness swallows your sight!",
                        } + " Press any jutsu key to release it (Kai).");
                    }
                }
            }
            else
            {
                // Dread only weakens attacks (DamageDealtMul); the creature keeps acting.
                if (effect == GenjutsuEffect.Dread)
                {
                    return true;
                }
                AiTaskManager tasks = v.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
                if (tasks == null)
                {
                    return true;
                }
                if (!aiHooked.TryGetValue(v, out var _))
                {
                    tasks.OnShouldExecuteTask += task => !Vetoes(v, task);
                    aiHooked.Add(v, Mark);
                }
                tasks.StopTasks();
                v.Pos.Motion.Set(0.0, v.Pos.Motion.Y, 0.0);
                if (effect == GenjutsuEffect.Terror || effect == GenjutsuEffect.Daze || effect == GenjutsuEffect.Sleep || effect == GenjutsuEffect.KnockedOut)
                {
                    v.AnimManager?.StopAnimation("walk");
                    v.AnimManager?.StopAnimation("run");
                }
                if ((effect == GenjutsuEffect.Sleep || effect == GenjutsuEffect.KnockedOut) && caught.TryGetValue(v.EntityId, out var c2))
                {
                    c2.Anim = TryAnim(v, "sleep", "rest", "lie");
                }
            }
            return true;
        }

        /// <summary>Starts the first of these animations the creature has; returns its code (or null).</summary>
        private static string TryAnim(Entity v, params string[] codes)
        {
            foreach (string code in codes)
            {
                try
                {
                    var anims = v.Properties?.Client?.AnimationsByMetaCode;
                    if (anims != null && !anims.ContainsKey(code))
                    {
                        continue;
                    }
                    if (v.AnimManager != null && v.AnimManager.StartAnimation(code))
                    {
                        return code;
                    }
                }
                catch
                {
                }
            }
            return null;
        }

        /// <summary>Whether a caught creature may not start this AI task: Darkness and Ignore block only targeted tasks, Dread none.</summary>
        private bool Vetoes(Entity v, IAiTask task)
        {
            if (!caught.TryGetValue(v.EntityId, out var c) || c.Victim != v)
            {
                return false;
            }
            if (c.Effect == GenjutsuEffect.Dread)
            {
                return false;
            }
            if (c.Effect == GenjutsuEffect.Darkness || c.Effect == GenjutsuEffect.Ignore)
            {
                return IsTargeted(task);
            }
            return true;
        }

        /// <summary>Tasks that act on a target entity (they have a TargetEntity / targetEntity member).</summary>
        static bool IsTargeted(IAiTask task)
        {
            if (task == null) return false;
            var t = task.GetType();
            if (targetedTaskTypes.TryGetValue(t, out bool yes)) return yes;
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
            yes = false;
            for (var tt = t; tt != null && !yes; tt = tt.BaseType)
            {
                yes = tt.GetProperty("TargetEntity", F) != null || tt.GetField("targetEntity", F) != null;
            }
            targetedTaskTypes[t] = yes;
            return yes;
        }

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
            health.onDamaged += (dmg, src) =>
            {
                if (dmg > 0f && caught.TryGetValue(v.EntityId, out var c) && c.Victim == v && src?.Type != EnumDamageType.Heal)
                {
                    if (c.Effect == GenjutsuEffect.Sleep)
                    {
                        // Jukusui: any damage wakes the sleeper.
                        Release(v);
                        return dmg;
                    }
                    if (c.Effect == GenjutsuEffect.KnockedOut)
                    {
                        return dmg;
                    }
                    // A hit shortens what is left of the genjutsu; Sturdy Illusion halves that loss.
                    long nowMs = sapi.World.ElapsedMilliseconds;
                    float keepFraction = Math.Clamp(Config.GenjutsuTimeLeftOnHit, 0f, 1f);
                    if (c.Caster != null && PerkSystem.GetRank(c.Caster, PerkSystem.SturdyIllusion) > 0)
                    {
                        keepFraction = 1f - (1f - keepFraction) * 0.5f;
                    }
                    c.UntilMs = nowMs + (long)((c.UntilMs - nowMs) * keepFraction);
                }
                return dmg;
            };
            hurtHooked.Add(v, Mark);
        }

        private void Tick(float dt)
        {
            if (immuneUntilMs.Count > 0)
            {
                long t = sapi.World.ElapsedMilliseconds;
                foreach (long id in (from kv in immuneUntilMs
                                     where kv.Value <= t
                                     select kv.Key).ToList())
                {
                    immuneUntilMs.Remove(id);
                }
            }
            if (caught.Count == 0)
            {
                return;
            }
            long nowMs = sapi.World.ElapsedMilliseconds;
            foreach (Caught c in caught.Values.ToList())
            {
                Entity victim = c.Victim;
                if (!victim.Alive || victim.ShouldDespawn || nowMs >= c.UntilMs)
                {
                    Release(victim);
                    // Ran out (not died or despawned): start the follow-up effect, if any.
                    if (victim.Alive && !victim.ShouldDespawn && nowMs >= c.UntilMs && c.After.HasValue && c.AfterSeconds > 0f)
                    {
                        ApplyEffect(victim, c.After.Value, c.AfterSeconds, c.Caster);
                    }
                }
                else if (victim is not EntityPlayer)
                {
                    switch (c.Effect)
                    {
                        case GenjutsuEffect.Terror:
                        case GenjutsuEffect.Daze:
                        case GenjutsuEffect.Sleep:
                        case GenjutsuEffect.KnockedOut:
                            victim.Pos.Motion.Set(0.0, victim.Pos.Motion.Y, 0.0);
                            break;
                        case GenjutsuEffect.Flee:
                            if (c.FleeFrom != null)
                            {
                                Steer(c, victim, victim.Pos.X - c.FleeFrom.X, victim.Pos.Z - c.FleeFrom.Z, Config.IkakuFleeSpeed, "run");
                            }
                            break;
                        case GenjutsuEffect.Lure:
                            {
                                Entity lureTo = c.LureTo;
                                if (lureTo == null || !lureTo.Alive)
                                {
                                    Release(victim);
                                    break;
                                }
                                double dx = lureTo.Pos.X - victim.Pos.X;
                                double dz = lureTo.Pos.Z - victim.Pos.Z;
                                if (dx * dx + dz * dz > 1.8)
                                {
                                    Steer(c, victim, dx, dz, Config.MistServantLureSpeed, "walk");
                                }
                                else
                                {
                                    victim.Pos.Motion.Set(0.0, victim.Pos.Motion.Y, 0.0);
                                    victim.Pos.Yaw = (float)Math.Atan2(dx, dz);
                                    if (nowMs >= c.NextSwingMs)
                                    {
                                        // It swings at the servant; the illusion takes no harm.
                                        c.NextSwingMs = nowMs + 1500;
                                        TryAnim(victim, "attack", "bite", "melee");
                                    }
                                }
                                break;
                            }
                    }
                }
            }
        }

        /// <summary>Moves a creature under Flee/Lure along (dx,dz) at the given speed (blocks per tick-ish), facing that way.</summary>
        private void Steer(Caught c, Entity v, double dx, double dz, float speed, string anim)
        {
            double len = Math.Sqrt(dx * dx + dz * dz);
            if (len < 0.001)
            {
                return;
            }
            v.Pos.Motion.Set(dx / len * speed, v.Pos.Motion.Y, dz / len * speed);
            v.Pos.Yaw = (float)Math.Atan2(dx, dz);
            if (c.Anim == null)
            {
                c.Anim = TryAnim(v, anim, "walk");
            }
        }

        /// <summary>Admin test: catch an entity as if a genjutsu were cast on it.</summary>
        public void AdminApply(Entity v, GenjutsuEffect effect, float seconds) => Apply(v, effect, seconds, null);

        /// <summary>Freeze a creature in place (Terror) for a number of seconds; players are not affected.</summary>
        public void Stun(Entity v, float seconds, Entity caster)
        {
            if (v != null && v is not EntityPlayer && v.Alive && !(seconds <= 0f))
            {
                Apply(v, GenjutsuEffect.Terror, seconds, caster);
            }
        }

        /// <summary>Admin test: free an entity from any genjutsu.</summary>
        public void AdminRelease(Entity v) => Release(v);

        private void Release(Entity v)
        {
            if (v == null)
            {
                return;
            }
            if (caught.TryGetValue(v.EntityId, out var was) && was.Anim != null && v is not EntityPlayer)
            {
                try
                {
                    v.AnimManager?.StopAnimation(was.Anim);
                }
                catch
                {
                }
            }
            caught.Remove(v.EntityId);
            if (v is EntityPlayer player)
            {
                if (Genjutsu.IsCaught(player))
                {
                    player.WatchedAttributes.SetString(Genjutsu.AttrKey, "");
                }
                player.Stats.Remove("walkspeed", SlowKey);
            }
        }

        /// <summary>
        /// Kai: the player tries to break the genjutsu holding them. Returns true when they were caught
        /// (whether or not it broke), false when there was nothing to break.
        /// </summary>
        public bool TryRelease(IServerPlayer player)
        {
            EntityPlayer entity = player.Entity;
            if (!Genjutsu.IsCaught(entity))
            {
                return false;
            }
            string st = Genjutsu.StateOf(entity);
            if (st.StartsWith("sleep") || st.StartsWith("knockout"))
            {
                player.SendIngameError("shinobiarts-asleep", st.StartsWith("sleep") ? "You're asleep. Only a hit will wake you." : "You're knocked out. Wait for it to pass.");
                return true;
            }
            caught.TryGetValue(entity.EntityId, out var c);
            Entity caster = c?.Caster;
            if (!TestMode.On(entity) && !chakra.TrySpendExact(entity, Genjutsu.KaiCost(Config, entity, caster), 0f))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra to break the genjutsu.");
                return true;
            }
            if (caster != null && PerkSystem.GetRank(caster, PerkSystem.SturdyIllusion) > 0 && sapi.World.Rand.NextDouble() < 0.2f)
            {
                player.SendIngameError("shinobiarts-kaifail", "The illusion holds! Try Kai again.");
                return true;
            }
            Release(entity);
            if (PerkSystem.GetRank(entity, PerkSystem.GenjutsuCounter) > 0)
            {
                immuneUntilMs[entity.EntityId] = sapi.World.ElapsedMilliseconds + 3000;
            }
            skills.AddSkillUse(entity, SkillSystem.Genjutsu, Config.GenjutsuCastXp * 0.5f);
            return true;
        }
    }

    /// <summary>Client: shows the genjutsu overlay while the local player is caught.</summary>
    public class GenjutsuClient : ModSystem
    {
        private ICoreClientAPI capi;

        private GenjutsuOverlay overlay;

        private long tickId;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            tickId = api.Event.RegisterGameTickListener(_ =>
            {
                var e = capi.World.Player?.Entity;
                string state = e == null ? "" : Genjutsu.StateOf(e);
                if (string.IsNullOrEmpty(state))
                {
                    if (overlay?.IsOpened() == true)
                    {
                        overlay.TryClose();
                        capi.TriggerIngameDiscovery(this, "shinobiarts-genjutsu-end", "The genjutsu fades.");
                    }
                    return;
                }
                overlay ??= new GenjutsuOverlay(capi);
                overlay.Show(state);
            }, 250);
            api.Event.LeaveWorld += Cleanup;
        }

        void Cleanup()
        {
            if (tickId != 0) capi?.Event.UnregisterGameTickListener(tickId);
            tickId = 0;
            overlay?.TryClose();
            overlay?.Dispose();
            overlay = null;
        }

        public override void Dispose() => Cleanup();
    }

    /// <summary>Full-screen HUD that draws the look of the current genjutsu and a hint line.</summary>
    public class GenjutsuOverlay : HudElement
    {
        private string state;

        public override string ToggleKeyCombinationCode => null;
        public override bool Focusable => false;
        public override double DrawOrder => 0.01;

        public GenjutsuOverlay(ICoreClientAPI capi) : base(capi) { }
        public override bool ShouldReceiveKeyboardEvents() => false;
        public override bool ShouldReceiveMouseEvents() => false;

        /// <summary>Open the overlay for this genjutsu state, redrawing only when the state changed.</summary>
        public void Show(string newState)
        {
            if (newState == state && IsOpened()) return;
            state = newState;
            Compose();
            if (!IsOpened()) TryOpen();
        }

        public override void OnGuiOpened()
        {
            base.OnGuiOpened();
            Compose(); // screen may have been resized since last time
        }

        private void Compose()
        {
            ElementBounds fill = ElementBounds.Fill;
            ElementBounds bounds = ElementBounds.Fixed(EnumDialogArea.CenterBottom, 0.0, -190.0, 600.0, 24.0);
            SingleComposer?.Dispose();
            GuiComposer composer = capi.Gui.CreateCompo("shinobiarts-genjutsu", fill).AddStaticCustomDraw(ElementBounds.Fill, Draw);
            if (state != null && !state.EndsWith(Genjutsu.SubduedSuffix))
            {
                string line = state.StartsWith("sleep") ? "Asleep... a hit will wake you." : (state.StartsWith("knockout") ? "Knocked out..." : "Genjutsu! Press any jutsu key to release it (Kai).");
                composer.AddStaticText(line, CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Center), bounds);
            }
            SingleComposer = composer.Compose();
        }

        private void Draw(Context ctx, ImageSurface surface, ElementBounds b)
        {
            double outerWidth = b.OuterWidth;
            double outerHeight = b.OuterHeight;
            string look = state?.Replace(Genjutsu.SubduedSuffix, "");
            if (look == "dread")
            {
                // Dread: a faint purple vignette.
                double dreadRadius = Math.Sqrt(outerWidth * outerWidth + outerHeight * outerHeight) / 2.0;
                using RadialGradient dreadShade = new RadialGradient(outerWidth / 2.0, outerHeight / 2.0, dreadRadius * 0.45, outerWidth / 2.0, outerHeight / 2.0, dreadRadius);
                dreadShade.AddColorStop(0.0, new Color(0.1, 0.0, 0.15, 0.0));
                dreadShade.AddColorStop(1.0, new Color(0.12, 0.0, 0.18, 0.55));
                ctx.SetSource(dreadShade);
                ctx.Rectangle(0.0, 0.0, outerWidth, outerHeight);
                ctx.Fill();
                return;
            }
            if (look == "daze")
            {
                // Disorientation: soft swirling rings of colour.
                double cx = outerWidth / 2.0, cy = outerHeight / 2.0;
                double rmax = Math.Sqrt(outerWidth * outerWidth + outerHeight * outerHeight) / 2.0;
                ctx.SetSourceRGBA(0.2, 0.05, 0.3, 0.25);
                ctx.Rectangle(0.0, 0.0, outerWidth, outerHeight);
                ctx.Fill();
                ctx.LineWidth = 18.0;
                for (int i = 1; i <= 7; i++)
                {
                    double r = rmax * i / 7.0;
                    ctx.SetSourceRGBA(0.55, 0.3, 0.75, 0.10 + 0.03 * (i % 3));
                    ctx.Save();
                    ctx.Translate(cx, cy);
                    ctx.Scale(1.0, 0.75 + 0.05 * (i % 2));
                    ctx.Arc(0.0, 0.0, r, 0.3 * i, Math.PI * 1.6 + 0.3 * i);
                    ctx.Restore();
                    ctx.Stroke();
                }
                return;
            }
            if (look == "darkness" || look == "sleep" || look == "knockout")
            {
                ctx.SetSourceRGBA(0.0, 0.0, 0.0, 0.97);
                ctx.Rectangle(0.0, 0.0, outerWidth, outerHeight);
                ctx.Fill();
                return;
            }
            // Terror: a dark red vignette closing in.
            double outerRadius = Math.Sqrt(outerWidth * outerWidth + outerHeight * outerHeight) / 2.0;
            using RadialGradient redGlow = new RadialGradient(outerWidth / 2.0, outerHeight / 2.0, outerRadius * 0.15, outerWidth / 2.0, outerHeight / 2.0, outerRadius);
            redGlow.AddColorStop(0.0, new Color(0.25, 0.0, 0.0, 0.15));
            redGlow.AddColorStop(0.5, new Color(0.35, 0.0, 0.0, 0.6));
            redGlow.AddColorStop(1.0, new Color(0.08, 0.0, 0.0, 0.95));
            ctx.SetSource(redGlow);
            ctx.Rectangle(0.0, 0.0, outerWidth, outerHeight);
            ctx.Fill();
        }

        public override bool TryClose()
        {
            state = null;
            return base.TryClose();
        }
    }
}
