using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>How an elemental jutsu is delivered.</summary>
    public enum ElementalKind
    {
        /// <summary>One bolt, launched at the creature the caster aims at (ND20 "Target: One creature").</summary>
        Projectile,
        /// <summary>A fan of bolts straight ahead (kept for configs; the built-in jutsu now use Volley).</summary>
        Spread,
        Shield,
        Eruption,
        /// <summary>An instant line from the caster to the first thing it meets (ND20 "Target: Ray").</summary>
        Ray,
        /// <summary>Several bolts, each launched at a creature in front of the caster (ND20 extra projectiles that may pick new targets).</summary>
        Volley
    }

    /// <summary>Definition of one elemental (nature) jutsu; its tuning lives in ShinobiConfig.ElementalJutsu.</summary>
    public class ElementalJutsuDef
    {
        public string Code;

        public string Nature;

        public string Rank;

        public string English;

        public string Romaji;

        public bool NeedsSeals;

        public ElementalKind Kind;

        /// <summary>What mastery improves, as shown in the jutsu tooltip.</summary>
        public string Improves;

        /// <summary>Clan that owns the jutsu, or null when anyone can learn it.</summary>
        public string Clan;

        /// <summary>Spread jutsu: one more projectile per proficiency tier.</summary>
        public bool ExtraPerTier;

        /// <summary>Spread jutsu: most projectiles per cast (0 = no limit).</summary>
        public int MaxCount;

        /// <summary>Ninjutsu level that unlocks it: 5 for C-rank, 2 otherwise.</summary>
        /// <summary>How its bolts look in flight (fire and lightning only).</summary>
        public BoltLook Look;

        /// <summary>ND20 range band; when set, the range comes from it and the mastery tier instead of the config.</summary>
        public RangeBand Band;

        /// <summary>Hard cap on the range in blocks, from the ND20 text (0 = none), e.g. Kazegama's line "cannot reach beyond 30 ft".</summary>
        public float MaxRange;

        public int UnlockLevel => Rank == "C" ? 5 : 2;
    }

    /// <summary>The elemental jutsu, their default tuning and their catalog and ability entries.</summary>
    public static class ElementalJutsu
    {
        public static readonly ElementalJutsuDef[] All = new[]
        {
            new ElementalJutsuDef
            {
                Code = "kaenshuriken",
                Band = RangeBand.Close,
                Look = BoltLook.Shuriken,
                Nature = "fire",
                Rank = "D",
                Kind = ElementalKind.Projectile,
                English = "Blazing Shuriken",
                Romaji = "Katon: Kaen Shuriken",
                NeedsSeals = false,
                Improves = "more damage, faster, shorter cooldown, cheaper"
            },
            new ElementalJutsuDef
            {
                Code = "hisen",
                Band = RangeBand.Medium,
                Look = BoltLook.Ray,
                Nature = "fire",
                Rank = "C",
                Kind = ElementalKind.Ray,
                English = "Ray of Fire Technique",
                Romaji = "Katon: Hisen no Jutsu",
                NeedsSeals = true
            },
            new ElementalJutsuDef
            {
                Code = "housenka",
                Band = RangeBand.Medium,
                Look = BoltLook.Small,
                Nature = "fire",
                Rank = "C",
                Kind = ElementalKind.Volley,
                English = "Mythical Phoenix Fire Technique",
                Romaji = "Katon: Hōsenka no Jutsu",
                NeedsSeals = true,
                Clan = ClanJutsu.Uchiha,
                ExtraPerTier = true,
                MaxCount = 8,
                Improves = "one more fireball per tier, more damage, shorter cooldown, cheaper; seals become automatic at Adept"
            },
            new ElementalJutsuDef
            {
                Code = "mizudama",
                Band = RangeBand.Close,
                Nature = "water",
                Rank = "D",
                Kind = ElementalKind.Projectile,
                English = "Water Sphere Technique",
                Romaji = "Suiton: Mizudama no Jutsu",
                NeedsSeals = true
            },
            new ElementalJutsuDef
            {
                Code = "hakisuitoge",
                Band = RangeBand.Close,
                Nature = "water",
                Rank = "C",
                Kind = ElementalKind.Volley,
                Look = BoltLook.Needle,
                English = "Spitting Water Spines Technique",
                Romaji = "Suiton: Hakisuitoge no Jutsu",
                NeedsSeals = false,
                Improves = "more damage, faster needles, shorter cooldown, cheaper"
            },
            new ElementalJutsuDef
            {
                Code = "toujun",
                Nature = "earth",
                Rank = "D",
                Kind = ElementalKind.Shield,
                English = "Earth Shield Technique",
                Romaji = "Doton: Tōjun no Jutsu",
                NeedsSeals = false,
                Improves = "stronger armour, shorter cooldown, cheaper"
            },
            new ElementalJutsuDef
            {
                Code = "douheki",
                Nature = "earth",
                Rank = "C",
                Kind = ElementalKind.Eruption,
                English = "Earth Split Technique",
                Romaji = "Doton: Dōheki no Jutsu",
                NeedsSeals = true,
                Improves = "more damage, longer reach, shorter cooldown, cheaper; seals become automatic at Adept"
            },
            new ElementalJutsuDef
            {
                Code = "kazegama",
                Band = RangeBand.Close,
                Look = BoltLook.Blade,
                MaxRange = 6f,
                Nature = "wind",
                Rank = "D",
                Kind = ElementalKind.Projectile,
                English = "Wind Scythe Technique",
                Romaji = "Fūton: Kazegama no Jutsu",
                NeedsSeals = true
            },
            new ElementalJutsuDef
            {
                Code = "reppushou",
                Band = RangeBand.Medium,
                Nature = "wind",
                Rank = "C",
                Kind = ElementalKind.Projectile,
                English = "Gale Crusher",
                Romaji = "Fūton: Reppūshō",
                NeedsSeals = true
            },
            new ElementalJutsuDef
            {
                Code = "raishuriken",
                Band = RangeBand.Close,
                Look = BoltLook.Shuriken,
                Nature = "lightning",
                Rank = "D",
                Kind = ElementalKind.Projectile,
                English = "Lightning Shuriken Technique",
                Romaji = "Raiton: Raishuriken no Jutsu",
                NeedsSeals = false,
                Improves = "more damage, faster, shorter cooldown, cheaper"
            },
            new ElementalJutsuDef
            {
                Code = "raikousen",
                Band = RangeBand.Medium,
                Look = BoltLook.Ray,
                Nature = "lightning",
                Rank = "C",
                Kind = ElementalKind.Ray,
                English = "Ray of Lightning Technique",
                Romaji = "Raiton: Raikōsen no Jutsu",
                NeedsSeals = false,
                Improves = "more damage, faster, shorter cooldown, cheaper"
            }
        };

        public static ElementalJutsuDef Get(string code) => All.FirstOrDefault(j => j.Code == code);

        /// <summary>Default tuning per jutsu code (the config fills missing entries from these).</summary>
        public static Dictionary<string, BoltStats> DefaultStats()
        {
            return new Dictionary<string, BoltStats>
            {
                ["kaenshuriken"] = new BoltStats
                {
                    ChakraCost = 1.5f,
                    Cooldown = 0.8f,
                    Damage = 3f,
                    Speed = 35f,
                    Range = 25f,
                    Knockback = 0.1f
                },
                ["housenka"] = new BoltStats
                {
                    ChakraCost = 4.5f,
                    Cooldown = 3f,
                    Damage = 2.5f,
                    Speed = 28f,
                    Range = 30f,
                    Knockback = 0.1f,
                    Ignite = true,
                    Count = 3,
                    SpreadDegrees = 14f
                },
                ["hisen"] = new BoltStats
                {
                    ChakraCost = 4f,
                    Cooldown = 2f,
                    Damage = 5f,
                    Speed = 90f,
                    Range = 40f,
                    Knockback = 0.1f,
                    Ignite = true
                },
                ["mizudama"] = new BoltStats
                {
                    ChakraCost = 1.5f,
                    Cooldown = 1f,
                    Damage = 2f,
                    Speed = 18f,
                    Range = 25f,
                    StraightSeconds = 0.3f,
                    Gravity = 6f,
                    Knockback = 0.8f,
                    Extinguish = true
                },
                ["hakisuitoge"] = new BoltStats
                {
                    ChakraCost = 3f,
                    Cooldown = 1.8f,
                    Damage = 1.5f,
                    Speed = 30f,
                    Range = 25f,
                    Knockback = 0.2f,
                    Count = 5,
                    SpreadDegrees = 12f
                },
                ["toujun"] = new BoltStats
                {
                    ChakraCost = 2.5f,
                    Cooldown = 25f,
                    Duration = 20f,
                    DamageReduction = 0.25f,
                    FirstHitReduction = 0.75f
                },
                ["douheki"] = new BoltStats
                {
                    ChakraCost = 5f,
                    Cooldown = 3f,
                    Damage = 6f,
                    Range = 20f,
                    Radius = 2.5f,
                    Knockback = 0.5f,
                    ProneBonus = 0.5f
                },
                ["kazegama"] = new BoltStats
                {
                    ChakraCost = 1.5f,
                    Cooldown = 0.8f,
                    Damage = 3f,
                    Speed = 40f,
                    Range = 12f,
                    Knockback = 0.2f,
                    Pierce = true
                },
                ["reppushou"] = new BoltStats
                {
                    ChakraCost = 4f,
                    Cooldown = 2f,
                    Damage = 5f,
                    Speed = 28f,
                    Range = 35f,
                    Knockback = 2.5f,
                    SlowAmount = 0.8f,
                    SlowSeconds = 1f
                },
                ["raishuriken"] = new BoltStats
                {
                    ChakraCost = 1.5f,
                    Cooldown = 0.8f,
                    Damage = 3f,
                    Speed = 50f,
                    Range = 25f
                },
                ["raikousen"] = new BoltStats
                {
                    ChakraCost = 4.5f,
                    Cooldown = 2.5f,
                    Damage = 5f,
                    Speed = 100f,
                    Range = 35f,
                    SlowAmount = 1f,
                    SlowSeconds = 1.2f
                }
            };
        }

        /// <summary>Catalog entries (names, ranks, seals) for all of them.</summary>
        public static IEnumerable<JutsuInfo> CatalogEntries() => All.Select(j => new JutsuInfo
        {
            Code = j.Code,
            English = j.English,
            Romaji = j.Romaji,
            Rank = j.Rank,
            Skill = SkillSystem.Ninjutsu,
            NeedsSeals = j.NeedsSeals,
            Element = j.Nature
        });

        /// <summary>Ability entries (Ninjutsu, unlock level, nature and clan) for all of them.</summary>
        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            return All.Select((ElementalJutsuDef j) => new NinjaAbility
            {
                Code = j.Code,
                Name = j.English,
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = j.UnlockLevel,
                Kind = AbilityKind.Temporary,
                DefaultSlot = 0,
                Nature = j.Nature,
                Clan = j.Clan
            });
        }
    }

    /// <summary>
    /// Server: casts the elemental jutsu (projectiles, spreads, the earth eruption and Earth Shield), with cooldowns,
    /// chakra cost and XP.
    /// </summary>
    public class ElementalJutsuSystem : ModSystem
    {
        /// <summary>Watched attribute that is true while a player's Earth Shield holds (the client shows it on the hotbar).</summary>
        public const string ShieldAttrKey = "shinobiarts:earthshield";

        private ICoreServerAPI sapi;

        private static readonly Random rand = new();

        private ChakraSystem chakra;

        private SkillSystem skills;

        private ProficiencySystem prof;

        private readonly Dictionary<string, long> lastCastMs = new Dictionary<string, long>();

        private readonly ConditionalWeakTable<EntityPlayer, object> hooked = new ConditionalWeakTable<EntityPlayer, object>();

        private readonly Dictionary<long, (long untilMs, float reduction, float firstHit)> shields = new Dictionary<long, (long, float, float)>();

        private static readonly object HookedMark = new object();
        ShinobiConfig Config => chakra.Config;

        public override void StartClientSide(ICoreClientAPI capi)
        {
            // No "Earth Shield: on" popup: the hotbar slot stays gold while the shield holds.
        }
        public override double ExecuteOrder() => 0.08;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            prof = api.ModLoader.GetModSystem<ProficiencySystem>();
            api.Event.PlayerNowPlaying += p => Hook(p.Entity);
            api.Event.PlayerRespawn += p => Hook(p.Entity);
            api.Event.PlayerDeath += (p, ds) => EndShield(p.Entity);
            api.Event.RegisterGameTickListener(ShieldTick, 250);
        }

        /// <summary>Configured tuning for a jutsu, before proficiency and perks; null when the config has none.</summary>
        public BoltStats BaseStats(string code)
            => Config.ElementalJutsu != null && Config.ElementalJutsu.TryGetValue(code, out var s) && s != null ? s : null;

        /// <summary>Chakra one cast costs right now (also used for fizzles).</summary>
        public float CostOf(Entity e, ElementalJutsuDef j)
        {
            var s = BaseStats(j.Code);
            return s == null ? 0f : s.ChakraCost * ProficiencySystem.CostMul(e, j.Code) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);
        }

        /// <summary>
        /// Server: casts a jutsu toward the direction in the packet (the player's view when the packet has none),
        /// after the cooldown and chakra checks.
        /// </summary>
        public void Cast(IServerPlayer player, ElementalJutsuDef j, ToggleAbilityPacket packet)
        {
            EntityPlayer caster = player.Entity;
            BoltStats baseStats = BaseStats(j.Code);
            if (baseStats == null)
            {
                sapi.Logger.Warning("[shinobiarts] No tuning for {0} in config", j.Code);
                return;
            }
            BoltStats stats = j.Kind == ElementalKind.Shield ? ScaleShield(caster, j, baseStats) : AbilitySystem.BuildBoltStats(caster, j.Nature, j.Code, baseStats);
            long now = sapi.World.ElapsedMilliseconds;
            string key = player.PlayerUID + "/" + j.Code;
            if (!TestMode.On(caster) && lastCastMs.TryGetValue(key, out var lastCast) && now - lastCast < stats.Cooldown * 1000f)
            {
                player.SendIngameError("shinobiarts-cooldown", j.English + " is not ready yet.");
                return;
            }
            if (!chakra.TrySpendExact(caster, stats.ChakraCost, Config.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }
            lastCastMs[key] = now;
            JutsuCooldowns.Start(player, j.Code, stats.Cooldown);
            Vec3d dir = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
            if (dir.Length() < 0.5)
            {
                dir = caster.Pos.GetViewVector().ToVec3d();
            }
            dir.Normalize();
            ApplyRangeBand(caster, j, baseStats, stats);
            Vec3d eye = caster.Pos.XYZ.Add(caster.LocalEyePos);
            switch (j.Kind)
            {
                case ElementalKind.Projectile:
                    SpawnBolt(caster, j, stats, JutsuAim.AimAtBest(sapi.World, caster, eye, dir, stats.Range));
                    break;
                case ElementalKind.Ray:
                    FireRay(caster, j, stats, JutsuAim.AimAtBest(sapi.World, caster, eye, dir, stats.Range));
                    break;
                case ElementalKind.Volley:
                    LaunchVolley(caster, j, stats, eye, dir);
                    break;
                case ElementalKind.Spread:
                    {
                        int count = SpreadCount(caster, j, stats);
                        for (int i = 0; i < count; i++)
                        {
                            // Spread evenly from -1 (left edge) to 1 (right edge) of the fan; only the first plays a sound.
                            double offset = count == 1 ? 0.0 : ((double)i / (count - 1) - 0.5) * 2.0;
                            SpawnBolt(caster, j, stats, Fan(dir, offset * stats.SpreadDegrees * GameMath.DEG2RAD, i), i == 0);
                        }
                        break;
                    }
                case ElementalKind.Shield:
                    StartShield(caster, stats);
                    break;
                case ElementalKind.Eruption:
                    Erupt(caster, j, stats, dir);
                    break;
            }
            skills.AddSkillUse(caster, SkillSystem.Ninjutsu, Config.BoltCastXp);
            prof.Add(caster, j.Code, Config.ProficiencyPerBoltCast);
        }

        /// <summary>
        /// ND20 range: Close/Medium/Long by mastery tier, scaled by the same range perks and nature bonuses the
        /// configured range got, and capped by the jutsu's own limit.
        /// </summary>
        public static void ApplyRangeBand(Entity caster, ElementalJutsuDef j, BoltStats baseStats, BoltStats stats)
        {
            if (j.Band == RangeBand.None) return;
            float bonus = baseStats.Range > 0 ? stats.Range / baseStats.Range : 1f;
            stats.Range = JutsuRange.Blocks(j.Band, ProficiencySystem.GetTier(caster, j.Code)) * bonus;
            if (j.MaxRange > 0) stats.Range = Math.Min(stats.Range, j.MaxRange);
        }

        /// <summary>
        /// Volley (Hōsenka fireballs, Hakisuitoge needles): each projectile is launched at a creature in front of the
        /// caster, best aimed first, wrapping round when there are more projectiles than targets. With no target in
        /// sight they fan out straight ahead. Nothing homes in.
        /// </summary>
        void LaunchVolley(EntityPlayer caster, ElementalJutsuDef j, BoltStats stats, Vec3d eye, Vec3d dir)
        {
            int count = SpreadCount(caster, j, stats);
            var targets = JutsuAim.Targets(sapi.World, caster, eye, dir, stats.Range, JutsuAim.VolleyHalfAngle);
            for (int i = 0; i < count; i++)
            {
                Vec3d shot;
                if (targets.Count > 0)
                {
                    shot = (JutsuAim.BodyCentre(targets[i % targets.Count]) - eye).Normalize();
                    // A small scatter so several shots at one creature don't fly as one.
                    if (i >= targets.Count) shot = Fan(shot, (rand.NextDouble() - 0.5) * 4 * GameMath.DEG2RAD, i);
                }
                else
                {
                    double offset = count == 1 ? 0.0 : ((double)i / (count - 1) - 0.5) * 2.0;
                    shot = Fan(dir, offset * stats.SpreadDegrees * GameMath.DEG2RAD, i);
                }
                SpawnBolt(caster, j, stats, shot, i == 0);
            }
        }

        /// <summary>
        /// Ray (Hisen, Raikōsen): an instant line from the caster's hands that strikes the first creature on it, or
        /// stops at the first solid block or the end of its range. Every nearby client draws the beam.
        /// </summary>
        void FireRay(EntityPlayer caster, ElementalJutsuDef j, BoltStats stats, Vec3d dir)
        {
            const double Step = 0.25, Pad = 0.2;
            Vec3d eye = caster.Pos.XYZ.Add(caster.LocalEyePos);
            Vec3d start = eye + dir * 0.7 + new Vec3d(0, -0.2, 0);
            var candidates = sapi.World.GetEntitiesAround(eye, stats.Range + 2, stats.Range + 2, x => JutsuAim.IsTarget(caster, x));
            var ba = sapi.World.BlockAccessor;
            var pos = new BlockPos(caster.Pos.Dimension);
            Entity hit = null;
            Vec3d end = eye + dir * stats.Range;
            for (double d = 0.5; d <= stats.Range && hit == null; d += Step)
            {
                Vec3d p = eye + dir * d;
                foreach (var x in candidates)
                {
                    var box = x.SelectionBox ?? x.CollisionBox;
                    if (box == null) continue;
                    if (p.X >= x.Pos.X + box.X1 - Pad && p.X <= x.Pos.X + box.X2 + Pad
                        && p.Y >= x.Pos.Y + box.Y1 - Pad && p.Y <= x.Pos.Y + box.Y2 + Pad
                        && p.Z >= x.Pos.Z + box.Z1 - Pad && p.Z <= x.Pos.Z + box.Z2 + Pad)
                    {
                        hit = x;
                        end = p;
                        break;
                    }
                }
                if (hit != null) break;
                pos.Set((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z));
                var boxes = ba.GetBlock(pos)?.GetCollisionBoxes(ba, pos);
                if (boxes == null) continue;
                double lx = p.X - pos.X, ly = p.Y - pos.Y, lz = p.Z - pos.Z;
                bool solid = false;
                foreach (var b in boxes)
                {
                    if (b != null && b.Contains(lx, ly, lz)) { solid = true; break; }
                }
                if (solid)
                {
                    end = p - dir * Step;
                    break;
                }
            }

            if (hit != null)
            {
                float pvp = Config.PvpAdvantageBonus * (PerkSystem.GetRank(caster, PerkSystem.ElementalHarmony) > 0 ? 2f : 1f);
                EntityElementBolt.ApplyHit(sapi.World, caster, caster, j.Nature, stats, pvp, hit, stats.Damage);
                skills.AddSkillUse(caster, SkillSystem.Ninjutsu, Config.BoltHitXp);
                prof.Add(caster, j.Code, Config.ProficiencyPerBoltHit);
            }

            if (JutsuFxSystem.HasLook(j.Nature)) JutsuFxSystem.SendRay(sapi, j.Nature, start, end, hit != null);
            else EntityElementBolt.BurstParticles(sapi.World, j.Nature, end);
            string sound = j.Nature == NatureSystem.Fire ? "sounds/torch-ignite" : "sounds/effect/swoosh";
            sapi.World.PlaySoundAt(new AssetLocation("game", sound), start.X, start.Y, start.Z, null, true, 16, 1f);
            if (hit != null) sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/smallexplosion"), end.X, end.Y, end.Z, null, true, 24, 0.6f);
        }

        /// <summary>Projectiles per cast of a spread jutsu: its base count, plus one per tier where it grows, up to MaxCount.</summary>
        public static int SpreadCount(Entity e, ElementalJutsuDef j, BoltStats stats)
        {
            int count = Math.Max(1, stats.Count);
            if (j.ExtraPerTier)
            {
                count += ProficiencySystem.GetTier(e, j.Code);
            }
            if (j.MaxCount <= 0)
            {
                return count;
            }
            return Math.Min(count, j.MaxCount);
        }

        /// <summary>Turns `dir` sideways by `angle` (and a little up/down for odd needles).</summary>
        static Vec3d Fan(Vec3d dir, double angle, int i)
        {
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            var d = new Vec3d(dir.X * cos - dir.Z * sin, dir.Y + ((i % 2 == 0) ? 0.03 : -0.03), dir.X * sin + dir.Z * cos);
            d.Normalize();
            return d;
        }

        /// <summary>
        /// Server: an NPC shinobi casts a projectile jutsu toward <paramref name="dir"/>. Uses the configured tuning at
        /// Beginner with damage times <paramref name="power"/>; the NPC pays chakra and keeps its own cooldown.
        /// Returns false when the jutsu isn't a projectile or has no tuning.
        /// </summary>
        public bool NpcBolt(Entity caster, string code, Vec3d dir, float power)
        {
            var j = ElementalJutsu.Get(code);
            BoltStats baseStats = BaseStats(code);
            if (j == null || baseStats == null || j.Kind != ElementalKind.Projectile) return false;
            BoltStats stats = baseStats.Clone();
            stats.Damage *= power;
            stats.ChainDamage *= power;
            ApplyRangeBand(caster, j, baseStats, stats);
            dir = dir.Clone();
            dir.Normalize();
            SpawnBolt(caster, j, stats, dir);
            return true;
        }

        /// <summary>Configured chakra cost of one cast at Beginner, for NPC shinobi (0 when the jutsu has no tuning).</summary>
        public float NpcCost(string code) => BaseStats(code)?.ChakraCost ?? 0f;

        void SpawnBolt(Entity e, ElementalJutsuDef j, BoltStats stats, Vec3d dir, bool playSound = true)
        {
            var type = sapi.World.GetEntityType(new AssetLocation("shinobiarts", "elementbolt"));
            if (type == null) { sapi.Logger.Error("[shinobiarts] elementbolt entity type missing"); return; }

            Vec3d start = e.Pos.XYZ.Add(e.LocalEyePos).Add(dir * 0.8);
            var bolt = (EntityElementBolt)sapi.World.ClassRegistry.CreateEntity(type);
            bolt.Element = j.Nature;
            bolt.Look = j.Look;
            bolt.Caster = e;
            bolt.Tuning = stats;
            bolt.PvpAdvantageBonus = Config.PvpAdvantageBonus * (PerkSystem.GetRank(e, PerkSystem.ElementalHarmony) > 0 ? 2f : 1f);
            bolt.Velocity = dir * stats.Speed;
            if (j.Code == "kazegama" && Config.KazegamaFellsTrees)
            {
                float t = ProficiencySystem.GetTier(e, j.Code) / (float)ProficiencySystem.MaxTier;
                bolt.FellTreeBlocks = (int)GameMath.Lerp(Config.KazegamaTreeBlocks, Config.KazegamaTreeBlocksAtMaster, GameMath.Clamp(t, 0f, 1f));
            }
            if (e is EntityPlayer)
            {
                bolt.OnHitEntity = _ =>
                {
                    skills.AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltHitXp);
                    prof.Add(e, j.Code, Config.ProficiencyPerBoltHit);
                };
            }
            bolt.Pos.SetPos(start);
            bolt.Pos.Motion.Set(bolt.Velocity.X / 60, bolt.Velocity.Y / 60, bolt.Velocity.Z / 60);
            sapi.World.SpawnEntity(bolt);

            if (!playSound) return;
            string sound = j.Nature == NatureSystem.Fire ? "sounds/torch-ignite" : "sounds/effect/swoosh";
            sapi.World.PlaySoundAt(new AssetLocation("game", sound), start.X, start.Y, start.Z, null, true, 16, 1f);
        }

        /// <summary>
        /// Earth eruption: finds the spot where the view line meets the ground (or the end of the range, then drops
        /// to the ground), and throws up every creature within the radius.
        /// </summary>
        private void Erupt(EntityPlayer e, ElementalJutsuDef j, BoltStats stats, Vec3d dir)
        {
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            Vec3d target = null;
            // A creature close to the aim splits the ground under its feet (aiming at a body would otherwise carry
            // the line on past it, over its head, to the ground far behind).
            var aimed = JutsuAim.Targets(sapi.World, e, eye, dir, stats.Range, JutsuAim.SingleTargetHalfAngle);
            if (aimed.Count > 0) target = aimed[0].Pos.XYZ.Add(0, 0.3, 0);
            // Otherwise march along the view line in quarter blocks and stop just before the first solid block.
            for (double distance = 1.0; target == null && distance <= stats.Range; distance += 0.25)
            {
                Vec3d p = eye + dir * distance;
                if (SolidAt(p))
                {
                    target = eye + dir * (distance - 0.25);
                    break;
                }
            }
            if (target is null)
            {
                target = eye + dir * stats.Range;
            }
            // Drop up to 6 blocks to find ground under the spot.
            for (int i = 0; i < 24; i++)
            {
                if (SolidAt(target.AddCopy(0.0, -0.3, 0.0)))
                {
                    break;
                }
                target.Y -= 0.25;
            }
            if (!SolidAt(target.AddCopy(0.0, -0.3, 0.0)))
            {
                (e.Player as IServerPlayer)?.SendIngameError("shinobiarts-noground", "There's no ground there to split.");
                return;
            }
            float radius = stats.Radius;
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/rockslide"), target.X, target.Y, target.Z);
            bool hitAny = false;
            int hits = 0;
            Entity[] nearby = sapi.World.GetEntitiesAround(target, radius + 2f, 4f, (Entity x) => JutsuAim.IsTarget(e, x));
            foreach (Entity victim in nearby)
            {
                // Inside the circle (flat distance to the edge of its body), standing roughly at ground level.
                double reach = radius + 0.5 + (victim.CollisionBox?.Width ?? 0.6f) * 0.5;
                double dy = victim.Pos.Y - target.Y;
                if (victim.Pos.XYZ.HorizontalSquareDistanceTo(target) <= reach * reach && dy > -2.5 && dy < 2.5)
                {
                    hits++;
                    float damage = stats.Damage;
                    // Creatures slowed by another jutsu ("prone") take extra damage.
                    EntityFloatStats walkSpeed = victim.Stats.Find("walkspeed");
                    if (walkSpeed != null && walkSpeed.ValuesByKey.ContainsKey("shinobiarts-slow"))
                    {
                        damage *= 1f + stats.ProneBonus;
                    }
                    if (victim is EntityPlayer && NatureSystem.Beats(j.Nature, NatureSystem.GetPrimary(victim)))
                    {
                        damage *= 1f + Config.PvpAdvantageBonus * (PerkSystem.GetRank(e, PerkSystem.ElementalHarmony) > 0 ? 2f : 1f);
                    }
                    victim.ReceiveDamage(new DamageSource
                    {
                        Source = EnumDamageSource.Player,
                        SourceEntity = e,
                        CauseEntity = e,
                        SourcePos = target.AddCopy(0f, -1f, 0f),
                        Type = EnumDamageType.BluntAttack,
                        KnockbackStrength = KnockbackCompat.Strength(stats.Knockback)
                    }, damage);
                    if (victim is not EntityPlayer)
                    {
                        victim.Pos.Motion.Y += 0.25 + 0.1 * stats.Knockback;
                    }
                    hitAny = true;
                }
            }
            if (hitAny)
            {
                skills.AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltHitXp);
                prof.Add(e, j.Code, Config.ProficiencyPerBoltHit);
            }
            sapi.Logger.Notification("[shinobiarts] Earth Split by {0} at {1:0.#},{2:0.#},{3:0.#} (radius {4:0.#}): {5} creature(s) nearby, {6} hit", e.GetName(), target.X, target.Y, target.Z, radius, nearby.Length, hits);

            // Spires of rock left standing as real stone for a while, then the drawn crack, rocks and dust.
            var spires = RaiseSpires(e, target, radius, out int rockId);
            JutsuFxSystem.Send(sapi, new JutsuFxPacket
            {
                Kind = JutsuFxKind.Impact,
                Element = NatureSystem.Earth,
                Code = EarthFx.EruptionCode,
                FromX = target.X,
                FromY = target.Y,
                FromZ = target.Z,
                Size = radius,
                HitSomething = hitAny,
                Duration = spires == null ? 0f : Config.EarthSplitSpireSeconds,
                Columns = spires,
                BlockId = rockId
            });
        }

        /// <summary>
        /// Earth Split's spires: columns of the local stone, 1 to 4 blocks tall, in a rough ring around the spot (the
        /// middle ones tallest), placed as temporary blocks that crumble back after <see cref="ShinobiConfig.EarthSplitSpireSeconds"/>.
        /// Only fills air and plants, never a spot where a creature or player stands. Returns the columns for the
        /// clients' look as (x, top-of-ground y, z, height) groups, or null when none were placed.
        /// </summary>
        int[] RaiseSpires(EntityPlayer e, Vec3d target, float radius, out int rockId)
        {
            rockId = 0;
            if (Config.EarthSplitSpireSeconds <= 0 || e.Player == null) return null;
            var ba = sapi.World.BlockAccessor;
            int dim = e.Pos.Dimension;
            var rock = SpireRock(ba, target, dim);
            if (rock == null) return null;
            rockId = rock.Id;

            var tb = sapi.ModLoader.GetModSystem<TemporaryBlocks>();
            if (tb == null) return null;
            var people = sapi.World.GetEntitiesAround(target, radius + 3f, 6f, x => x.Alive && (x is EntityAgent));
            var builder = tb.Begin(EarthFx.EruptionCode, e.Player, Config.EarthSplitSpireSeconds);
            var columns = new List<int>();
            var used = new HashSet<long>();
            int budget = Math.Max(1, Config.EarthSplitMaxSpireBlocks);
            int count = 6 + (int)(radius * 3);
            var pos = new BlockPos(0, 0, 0, dim);
            for (int i = 0; i < count && budget > 0; i++)
            {
                double turn = (i + rand.NextDouble() * 0.5) * GameMath.TWOPI / count;
                bool middle = i < 2;
                double r = middle ? rand.NextDouble() * 0.4 * radius : radius * (0.45 + rand.NextDouble() * 0.5);
                int x = (int)Math.Floor(target.X + Math.Cos(turn) * r), z = (int)Math.Floor(target.Z + Math.Sin(turn) * r);
                if (!used.Add(((long)x << 32) ^ (uint)z)) continue;
                // The ground under that spot: the first block with a top within two blocks of the split.
                int top = int.MinValue;
                for (int y = (int)Math.Floor(target.Y) + 1; y >= (int)Math.Floor(target.Y) - 2; y--)
                {
                    pos.Set(x, y, z);
                    var b = ba.GetBlock(pos);
                    if (b != null && b.Id != 0 && b.SideSolid[BlockFacing.UP.Index]) { top = y + 1; break; }
                }
                if (top == int.MinValue) continue;
                int height = Math.Min(budget, middle ? 3 + rand.Next(2) : 1 + rand.Next(3));
                // Never close a creature or player inside the rock.
                bool occupied = false;
                foreach (var who in people)
                {
                    EarthBurrow.Body(who, who.Pos.X, who.Pos.Y, who.Pos.Z, out int x0, out int x1, out int y0, out int y1, out int z0, out int z1);
                    if (x >= x0 && x <= x1 && z >= z0 && z <= z1 && y1 >= top && y0 <= top + height - 1) { occupied = true; break; }
                }
                if (occupied) continue;
                for (int h = 0; h < height; h++) builder.Solid(new BlockPos(x, top + h, z, dim), rock);
                columns.Add(x); columns.Add(top); columns.Add(z); columns.Add(height);
                budget -= height;
            }
            if (columns.Count == 0) return null;
            var job = builder.Commit(out string error);
            if (job == null)
            {
                sapi.Logger.Debug("[shinobiarts] Earth Split spires not placed: {0}", error);
                return null;
            }
            return columns.ToArray();
        }

        /// <summary>The jutsu rock (config), else the natural stone under the spot (looking down to bedrock), else granite.</summary>
        Block SpireRock(IBlockAccessor ba, Vec3d target, int dim)
        {
            if (!string.IsNullOrEmpty(Config.EarthJutsuRockBlock))
            {
                var jutsuRock = sapi.World.GetBlock(new AssetLocation(Config.EarthJutsuRockBlock));
                if (jutsuRock != null && jutsuRock.Id != 0) return jutsuRock;
            }
            var pos = new BlockPos((int)Math.Floor(target.X), (int)Math.Floor(target.Y), (int)Math.Floor(target.Z), dim);
            for (int i = 0; i < 64 && pos.Y > 0; i++, pos.Y--)
            {
                var b = ba.GetBlock(pos);
                if (b != null && b.Id != 0 && b.BlockMaterial == EnumBlockMaterial.Stone && b.EntityClass == null
                    && b.Code?.Path != null && b.Code.Path.StartsWith("rock-")) return b;
            }
            var fallback = sapi.World.GetBlock(new AssetLocation("game", "rock-granite"));
            return fallback != null && fallback.Id != 0 ? fallback : null;
        }

        bool SolidAt(Vec3d p)
        {
            var pos = new BlockPos((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z), 0);
            var block = sapi.World.BlockAccessor.GetBlock(pos);
            var boxes = block?.GetCollisionBoxes(sapi.World.BlockAccessor, pos);
            if (boxes == null) return false;
            double lx = p.X - pos.X, ly = p.Y - pos.Y, lz = p.Z - pos.Z;
            foreach (var b in boxes) if (b != null && b.Contains(lx, ly, lz)) return true;
            return false;
        }

        // ---------------- Earth Shield ----------------

        /// <summary>Earth Shield tuning scaled by proficiency: stronger reduction, shorter cooldown, perk and proficiency cost cuts.</summary>
        public static BoltStats ScaleShield(Entity e, ElementalJutsuDef j, BoltStats b)
        {
            float power = ProficiencySystem.Power(e, j.Code);
            var s = b.Clone();
            s.DamageReduction = Math.Min(0.6f, b.DamageReduction * power);
            s.FirstHitReduction = Math.Min(1f, b.FirstHitReduction * power);
            s.Cooldown *= Math.Max(0.2f, 2f - power) * JutsuMods.CooldownMul(e, j.Code);
            s.ChakraCost *= ProficiencySystem.CostMul(e, j.Code) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);
            return s;
        }

        void Hook(EntityPlayer e)
        {
            if (e == null || hooked.TryGetValue(e, out _)) return;
            var health = e.GetBehavior<EntityBehaviorHealth>();
            if (health == null) return;
            health.onDamaged += (dmg, src) => OnDamaged(e, dmg, src);
            hooked.Add(e, HookedMark);
        }

        void StartShield(EntityPlayer e, BoltStats s)
        {
            Hook(e);
            shields[e.EntityId] = (sapi.World.ElapsedMilliseconds + (long)(s.Duration * 1000), s.DamageReduction, s.FirstHitReduction);
            e.WatchedAttributes.SetBool(ShieldAttrKey, true);
            ShieldBurst(e, 40);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/block/gravel"), e, null, true, 16, 1f);
        }

        float OnDamaged(EntityPlayer e, float dmg, DamageSource src)
        {
            if (!shields.TryGetValue(e.EntityId, out var sh)) return dmg;
            if (sapi.World.ElapsedMilliseconds > sh.untilMs) { EndShield(e); return dmg; }
            // Only attacks: not hunger, drowning, falls or healing.
            if (src == null || (src.SourceEntity == null && src.CauseEntity == null) || src.Type == EnumDamageType.Heal) return dmg;

            if (sh.firstHit > 0)
            {
                dmg *= 1f - sh.firstHit;
                shields[e.EntityId] = (sh.untilMs, sh.reduction, 0f);
                ShieldBurst(e, 15);
                sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/block/rock-hit-pickaxe"), e, null, true, 16, 1f);
                return dmg;
            }
            return dmg * (1f - sh.reduction);
        }

        void ShieldTick(float dt)
        {
            if (shields.Count == 0) return;
            long now = sapi.World.ElapsedMilliseconds;
            foreach (var id in shields.Keys.ToList())
            {
                var ent = sapi.World.GetEntityById(id) as EntityPlayer;
                if (ent == null || !ent.Alive || now > shields[id].untilMs) { EndShield(ent, id); continue; }
                // A few crumbs of earth falling off while it lasts.
                Vec3d p = ent.Pos.XYZ;
                sapi.World.SpawnParticles(new SimpleParticleProperties(1, 3, ColorUtil.ToRgba(255, 110, 95, 70),
                    p.AddCopy(-0.35, 0.2, -0.35), p.AddCopy(0.35, 1.6, 0.35), new Vec3f(-0.2f, 0, -0.2f), new Vec3f(0.2f, 0.3f, 0.2f),
                    0.8f, 1f, 0.08f, 0.16f, EnumParticleModel.Cube));
            }
        }

        /// <summary>Server (admin): drops Earth Shield and forgets this player's cooldowns.</summary>
        public void AdminClear(IServerPlayer player)
        {
            var e = player.Entity;
            EndShield(e);
            e?.WatchedAttributes.SetBool(ShieldAttrKey, false);
            string prefix = player.PlayerUID + "/";
            foreach (var k in lastCastMs.Keys.Where(k => k.StartsWith(prefix)).ToList()) lastCastMs.Remove(k);
        }

        /// <summary>True while the entity's Earth Shield holds (readable on both sides).</summary>
        public static bool HasShield(Entity e) => e?.WatchedAttributes.GetBool(ShieldAttrKey) ?? false;

        void EndShield(EntityPlayer e, long id = -1)
        {
            if (e != null) id = e.EntityId;
            if (id < 0 || !shields.Remove(id)) return;
            if (e == null) return;
            e.WatchedAttributes.SetBool(ShieldAttrKey, false);
        }

        void ShieldBurst(Entity e, int count)
        {
            Vec3d p = e.Pos.XYZ;
            sapi.World.SpawnParticles(new SimpleParticleProperties(count, count + 10, ColorUtil.ToRgba(255, 110, 95, 70),
                p.AddCopy(-0.5, 0, -0.5), p.AddCopy(0.5, 1.8, 0.5), new Vec3f(-1, 0.5f, -1), new Vec3f(1, 2, 1),
                1f, 1f, 0.15f, 0.35f, EnumParticleModel.Cube));
        }
    }
}
