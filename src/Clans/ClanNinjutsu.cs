using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>Tuning of one clan wave 1 ninjutsu (config section "ClanNinjutsu"). Unused fields stay 0.</summary>
    public class ClanNinjutsuStats
    {
        /// <summary>Chakra per cast: ND20 cost x 1.5, the same rule as the Elemental Beatdown.</summary>
        public float ChakraCost;
        public float Cooldown;
        /// <summary>Damage of the main hit at Beginner (ND20 base dice: average x 0.7).</summary>
        public float Damage;
        /// <summary>Extra damage at Master from ND20 empower or mastery dice (a quarter of a die's average per die, as the Beatdown does).</summary>
        public float MasterBonusDamage;
        /// <summary>"close", "medium", "long" (ND20 range bands, grow with mastery, see JutsuRange) or "fixed" (uses Range).</summary>
        public string RangeBand = "close";
        public float Range;
        /// <summary>Line width or area size in blocks.</summary>
        public float Width;
        /// <summary>Line length in blocks (0 = the range).</summary>
        public float Length;
        public float Knockback;
        /// <summary>Projectile speed, blocks per second.</summary>
        public float Speed;
        /// <summary>Projectiles at Beginner and at Master (empower extra darts, sharks).</summary>
        public int Count = 1;
        public int MaxCount = 1;
        public float SlowAmount;
        public float SlowSeconds;
        /// <summary>Tōshō: share of damage the target deals that is taken away (ND20 temporary Strength damage).</summary>
        public float WeakenAmount;
        public float WeakenSeconds;
        /// <summary>Tōshō: damage in very cold places (ND20 2d6 instead of 3d6).</summary>
        public float ColdPlaceDamage;
        /// <summary>Shōnadare: seconds the snow lies (ND20 10 minutes) and cold damage per minute while buried.</summary>
        public float Seconds;
        public float BuriedDamagePerMinute;
        public float StunSeconds;
    }

    /// <summary>One clan wave 1 ninjutsu.</summary>
    public class ClanNinjutsuDef
    {
        public string Code;
        public string Romaji;
        public string English;
        public string Rank;
        public int UnlockLevel;
        public string Nature;
        public string Bloodline;
        public string Clan;
        public string[] Subtypes;
        public string[] Descriptors;
        public string Description;
        public string Improves;
        /// <summary>Particle look: "ice" or "shark".</summary>
        public string Look;
        public string[] AssignedSeals;
    }

    /// <summary>
    /// Clan ninjutsu: the Yuki Hyōton batch, Sensatsu Suishō, and the Hoshigaki shark bolts.
    /// ND20 conversion rules: 5 ft = 1 block, Close/Medium/Long ranges grow with mastery tier,
    /// no saves, no empower (its bonus arrives with mastery), ND20 chakra cost x 1.5, ND20 dice average x 0.7,
    /// learning level = ND20 Rank x 4. Material focus ignored. Release jutsu carry their release descriptor (Ice).
    /// </summary>
    public static class ClanNinjutsu
    {
        public const string Hyoutan = "hyoutan", Toushou = "toushou", Hyoukodan = "hyoukodan", RougaNadare = "rouganadare",
            Shounadare = "shounadare", SensatsuSuishou = "sensatsusuishou", Suikoudan = "suikoudan", Suikousandan = "suikousandan";

        static string[] T(params string[] t) => t;

        public static readonly ClanNinjutsuDef[] All =
        {
            // Source: ND20 Redux v1.30 p166, Hyoutan no Jutsu (Ice Point Technique), Rank 2 (C).
            new ClanNinjutsuDef { Code = Hyoutan, Romaji = "Hyōton: Hyōtan no Jutsu", English = "Ice Point Technique", Rank = "C", UnlockLevel = 8,
                Bloodline = KekkeiGenkai.Ice, Subtypes = T("water", "wind", KekkeiGenkai.Ice), Descriptors = T(ShinobiArts.Descriptors.Ice), Look = "ice",
                Description = "Fires darts of ice at the targets in front of you. More darts as your mastery grows.",
                Improves = "more darts (the ND20 empower darts, up to 10 at Master), longer range, cheaper; seals become automatic at Adept" },
            // Source: ND20 Redux v1.30 p203, Toushou (Frostbite), Rank 4 (C).
            new ClanNinjutsuDef { Code = Toushou, Romaji = "Hyōton: Tōshō", English = "Frostbite", Rank = "C", UnlockLevel = 16,
                Bloodline = KekkeiGenkai.Ice, Subtypes = T("water", "wind", KekkeiGenkai.Ice), Descriptors = T(ShinobiArts.Descriptors.Ice), Look = "ice",
                Description = "Breathes out a short cone of freezing air. Everything caught is chilled and weakened for a while, dealing less damage.",
                Improves = "cheaper, shorter cooldown; seals become automatic at Adept" },
            // Source: ND20 Redux v1.30 p165, Hyoukodan (Ice Tiger Missile), Rank 6 (B).
            new ClanNinjutsuDef { Code = Hyoukodan, Romaji = "Hyōton: Hyōkodan", English = "Ice Tiger Missile", Rank = "B", UnlockLevel = 24,
                Bloodline = KekkeiGenkai.Ice, Subtypes = T("water", "wind", KekkeiGenkai.Ice), Descriptors = T(ShinobiArts.Descriptors.Ice), Look = "ice",
                Description = "Sends a tiger of ice and snow charging in a line, rending everything in its path.",
                Improves = "longer line, cheaper, shorter cooldown; seals become automatic at Adept" },
            // Source: ND20 Redux v1.30 p191-192, Rouga Nadare no Jutsu (Wolf Fang Avalanche Technique), Rank 10 (A).
            new ClanNinjutsuDef { Code = RougaNadare, Romaji = "Hyōton: Rōga Nadare no Jutsu", English = "Wolf Fang Avalanche Technique", Rank = "A", UnlockLevel = 40,
                Bloodline = KekkeiGenkai.Ice, Subtypes = T("water", "wind", KekkeiGenkai.Ice), Descriptors = T(ShinobiArts.Descriptors.Ice), Look = "ice",
                Description = "A pack of snow wolves tears down a wide lane in front of you, mauling and throwing back everything in it.",
                Improves = "cheaper, shorter cooldown; seals become automatic at Adept" },
            // Source: ND20 Redux v1.30 p195, Shounadare no Jutsu (Avalanche Wave Technique), Rank 12 (A).
            new ClanNinjutsuDef { Code = Shounadare, Romaji = "Hyōton: Shōnadare no Jutsu", English = "Avalanche Wave Technique", Rank = "A", UnlockLevel = 48,
                Bloodline = KekkeiGenkai.Ice, Subtypes = T("water", "wind", KekkeiGenkai.Ice), Descriptors = T(ShinobiArts.Descriptors.Ice), Look = "ice",
                Description = "Unleashes an avalanche down a wide lane: everything is thrown back and knocked down, and the lane is left buried in deep snow that slows and freezes whoever stays in it.",
                Improves = "cheaper, shorter cooldown; seals become automatic at Adept" },
            // Source: ND20 Redux v1.30 p193, Sensatsu Suishou no Jutsu (Flying Water Needles Technique), Rank 7 (A);
            // canon Haku's Hijutsu (Narutopedia "Thousand Flying Water Needles of Death"), so Yuki clan only (Hiden techniques are clan only).
            new ClanNinjutsuDef { Code = SensatsuSuishou, Romaji = "Hijutsu: Sensatsu Suishō", English = "Thousand Flying Water Needles of Death", Rank = "A", UnlockLevel = 28,
                Bloodline = KekkeiGenkai.Ice, Clan = "yuki", Subtypes = T("water", "wind", KekkeiGenkai.Ice), Descriptors = T(ShinobiArts.Descriptors.Ice, ShinobiArts.Descriptors.Hijutsu), Look = "ice",
                Description = "Yuki secret: needles of ice form all around the target you look at and fly in from every side at once.",
                Improves = "more needles and damage (the ND20 empower dice, up to 10d4 at Master), longer range, cheaper; seals become automatic at Adept" },
            // Source: ND20 Redux v1.30 p199, Suikoudan no Jutsu (Shark Water Blast Technique), Rank 8 (B). Open Suiton, not a clan secret in ND20.
            new ClanNinjutsuDef { Code = Suikoudan, Romaji = "Suiton: Suikōdan no Jutsu", English = "Shark Water Blast Technique", Rank = "B", UnlockLevel = 32,
                Nature = NatureSystem.Water, Subtypes = T("water"), Descriptors = T(ShinobiArts.Descriptors.Water), Look = WaterFx.SharkLook,
                Description = "Shapes a large shark of water that speeds at the target you look at and bursts on impact.",
                Improves = "longer range, cheaper, shorter cooldown; seals become automatic at Adept" },
            // Source: ND20 Redux v1.30 p281, Suikousandan no Jutsu (Triple Shark Water Blast Technique), Rank 10 (A), Hoshigaki Kisame Hijutsu.
            // ND20 Half-Seals (S): the mod has no half-seal system yet, so it gets a short fixed sequence of 4 (half an A-rank's 8).
            new ClanNinjutsuDef { Code = Suikousandan, Romaji = "Suiton: Suikō Sandan no Jutsu", English = "Triple Shark Water Blast Technique", Rank = "A", UnlockLevel = 40,
                Nature = NatureSystem.Water, Clan = "hoshigaki", Subtypes = T("water"), Descriptors = T(ShinobiArts.Descriptors.Water, ShinobiArts.Descriptors.Hijutsu), Look = WaterFx.SharkLook,
                AssignedSeals = T("Ram", "Tiger", "Snake", "Ram"),
                Description = "Hoshigaki secret: three water sharks, each hunting one of the targets in front of you (or all three at one).",
                Improves = "longer range, cheaper, shorter cooldown; the fifth mastery step (Master) makes each shark hit harder" },
        };

        public static Dictionary<string, ClanNinjutsuStats> DefaultStats() => new Dictionary<string, ClanNinjutsuStats>
        {
            // 1d4+1 = 3.5 x 0.7 per dart; extra darts are the empower share: 1 dart at Beginner, 10 at Master, each extra 0.875.
            [Hyoutan] = new ClanNinjutsuStats { ChakraCost = 3f, Cooldown = 1.5f, Damage = 2.45f, MasterBonusDamage = 0.875f, Count = 1, MaxCount = 10, Speed = 30f, RangeBand = "close" },
            // 3d6 = 7.35, 2d6 = 4.9 in very cold places; 1d4 Strength = 20% less damage dealt for 60 s. Range 10 ft = 2 blocks (fixed).
            [Toushou] = new ClanNinjutsuStats { ChakraCost = 6f, Cooldown = 2f, Damage = 7.35f, ColdPlaceDamage = 4.9f, RangeBand = "fixed", Range = 2f, WeakenAmount = 0.2f, WeakenSeconds = 60f },
            // 4d10 = 15.4. Close range line, 10 ft = 2 blocks wide.
            [Hyoukodan] = new ClanNinjutsuStats { ChakraCost = 12f, Cooldown = 4f, Damage = 15.4f, RangeBand = "close", Width = 2f, Knockback = 0.6f },
            // 6d8 cold + 4d8 slashing = 31.5. 25 ft x 100 ft line = 5 x 20 blocks. Push 1d6 x 5 ft (avg 3.5 blocks).
            [RougaNadare] = new ClanNinjutsuStats { ChakraCost = 21f, Cooldown = 10f, Damage = 31.5f, RangeBand = "fixed", Width = 5f, Length = 20f, Knockback = 3.5f },
            // No direct damage in ND20. 30 ft x 80 ft line = 6 x 16 blocks; push 1d4 x 5 ft (2.5 blocks), prone; snow for 10 min; 3d6 cold per minute buried (7.35).
            [Shounadare] = new ClanNinjutsuStats { ChakraCost = 18f, Cooldown = 20f, RangeBand = "fixed", Width = 6f, Length = 16f, Knockback = 2.5f, StunSeconds = 1.5f, Seconds = 600f, BuriedDamagePerMinute = 7.35f, SlowAmount = 0.7f },
            // 2d4 = 3.5 at Beginner, empower up to 10d4 at Master: 8 more dice x 0.625. Close range; the target's 5 ft square = 1 block.
            [SensatsuSuishou] = new ClanNinjutsuStats { ChakraCost = 3f, Cooldown = 2f, Damage = 3.5f, MasterBonusDamage = 5f, RangeBand = "close", Width = 1f },
            // 7d8 = 22.05. Medium range.
            [Suikoudan] = new ClanNinjutsuStats { ChakraCost = 12f, Cooldown = 6f, Damage = 22.05f, RangeBand = "medium", Speed = 18f, Knockback = 1f },
            // 7d6 = 17.15 per shark, 8d6 = 19.6 at Master (ND20 mastery step 5). Long range.
            [Suikousandan] = new ClanNinjutsuStats { ChakraCost = 15f, Cooldown = 10f, Damage = 17.15f, MasterBonusDamage = 2.45f, RangeBand = "long", Speed = 18f, Count = 3, MaxCount = 3, Knockback = 1f },
        };

        static Dictionary<string, ClanNinjutsuDef> byCode;

        public static ClanNinjutsuDef Get(string code)
        {
            if (code == null) return null;
            byCode ??= All.ToDictionary(d => d.Code);
            return byCode.TryGetValue(code, out var d) ? d : null;
        }

        public static bool Is(string code) => Get(code) != null;

        // ---------------- Numbers ----------------

        public static ClanNinjutsuStats Stats(ShinobiConfig cfg, string code)
        {
            if (cfg?.ClanNinjutsu != null && cfg.ClanNinjutsu.TryGetValue(code, out var s) && s != null) return s;
            return DefaultStats().TryGetValue(code, out var d) ? d : new ClanNinjutsuStats();
        }

        public static int Tier(Entity e, string code)
            => Math.Clamp(ProficiencySystem.GetTier(e, code) + PerkSystem.BonusTiers(e, code), 0, ProficiencySystem.TierNames.Length - 1);

        static float TierShare(Entity e, string code) => Tier(e, code) / (float)(ProficiencySystem.TierNames.Length - 1);

        /// <summary>Chakra Density and the Power perk of the best of the jutsu's natures.</summary>
        static float ElementMul(Entity e, ClanNinjutsuDef d)
            => JutsuMods.DamageMul(e, d.Code, d.Bloodline != null ? KekkeiGenkai.NaturesOf(d.Bloodline).FirstOrDefault() : d.Nature);

        /// <summary>Main hit damage at the player's mastery (mastery/empower share added; Suikō Sandan only at Master).</summary>
        public static float Damage(ShinobiConfig cfg, Entity e, ClanNinjutsuDef d)
        {
            var s = Stats(cfg, d.Code);
            float bonus = d.Code == Suikousandan ? (Tier(e, d.Code) >= 5 ? s.MasterBonusDamage : 0f)
                : d.Code == Hyoutan ? 0f : s.MasterBonusDamage * TierShare(e, d.Code);
            return (s.Damage + bonus) * ElementMul(e, d);
        }

        /// <summary>Hyōtan: damage of each extra dart.</summary>
        public static float ExtraDartDamage(ShinobiConfig cfg, Entity e, ClanNinjutsuDef d) => Stats(cfg, d.Code).MasterBonusDamage * ElementMul(e, d);

        public static int Count(ShinobiConfig cfg, Entity e, ClanNinjutsuDef d)
        {
            var s = Stats(cfg, d.Code);
            int min = Math.Max(1, s.Count), max = Math.Max(min, s.MaxCount);
            return min + (int)Math.Round((max - min) * TierShare(e, d.Code));
        }

        public static float Range(ShinobiConfig cfg, Entity e, ClanNinjutsuDef d)
        {
            var s = Stats(cfg, d.Code);
            int tier = Tier(e, d.Code);
            float r = (s.RangeBand ?? "close").ToLowerInvariant() switch
            {
                "medium" => JutsuRange.MediumBlocks(tier),
                "long" => JutsuRange.LongBlocks(tier),
                "fixed" => s.Range,
                _ => JutsuRange.CloseBlocks(tier),
            };
            return r * JutsuMods.ReachMul(e, d.Code);
        }

        public static float Length(ShinobiConfig cfg, Entity e, ClanNinjutsuDef d)
        {
            var s = Stats(cfg, d.Code);
            return s.Length > 0f ? s.Length : Range(cfg, e, d);
        }

        public static float Cost(ShinobiConfig cfg, Entity e, ClanNinjutsuDef d)
            => Stats(cfg, d.Code).ChakraCost * ProficiencySystem.CostMul(e, d.Code) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);

        public static float Cooldown(ShinobiConfig cfg, Entity e, ClanNinjutsuDef d)
            => Stats(cfg, d.Code).Cooldown * JutsuMods.CooldownMul(e, d.Code);

        // ---------------- Registration ----------------

        public static IEnumerable<JutsuInfo> CatalogEntries() => All.Select(d => new JutsuInfo
        {
            Code = d.Code,
            English = d.English,
            Romaji = d.Romaji,
            Rank = d.Rank,
            Skill = SkillSystem.Ninjutsu,
            NeedsSeals = true,
            Element = d.Nature ?? "water",
            AssignedSeals = d.AssignedSeals,
            Subtypes = d.Subtypes,
            Descriptors = d.Descriptors,
        });

        public static IEnumerable<NinjaAbility> AbilityEntries() => All.Select(d => new NinjaAbility
        {
            Code = d.Code,
            Name = d.Romaji,
            Skill = SkillSystem.Ninjutsu,
            UnlockLevel = d.UnlockLevel,
            Kind = AbilityKind.Temporary,
            DefaultSlot = 0,
            Nature = d.Nature,
            Bloodline = d.Bloodline,
            Clan = d.Clan,
        });

        /// <summary>Tooltip lines for the Ninja Arts window.</summary>
        public static void Describe(List<string> lines, ShinobiConfig cfg, Entity e, ClanNinjutsuDef d)
        {
            var s = Stats(cfg, d.Code);
            string N(float v) => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            lines.Add("Chakra: " + N(Cost(cfg, e, d)) + " per cast");
            switch (d.Code)
            {
                case Hyoutan:
                    int n = Count(cfg, e, d);
                    lines.Add($"Range: {N(Range(cfg, e, d))} blocks; {n} dart{(n == 1 ? "" : "s")} at the targets in front of you");
                    lines.Add($"Damage: {N(Damage(cfg, e, d))} cold for the first dart" + (n > 1 ? $", {N(ExtraDartDamage(cfg, e, d))} for each extra dart" : ""));
                    break;
                case Toushou:
                    lines.Add($"Area: Cone {N(Range(cfg, e, d))} blocks in front of you");
                    lines.Add($"Damage: {N(Damage(cfg, e, d))} cold ({N(s.ColdPlaceDamage * ElementMul(e, d))} where it is already freezing)");
                    lines.Add($"Effect: Targets deal {Math.Round(s.WeakenAmount * 100)}% less damage for {N(s.WeakenSeconds)} s");
                    break;
                case Hyoukodan:
                case RougaNadare:
                    lines.Add($"Area: Line {N(Length(cfg, e, d))} blocks long, {N(s.Width)} wide");
                    lines.Add($"Damage: {N(Damage(cfg, e, d))} cold to everything in the line" + (s.Knockback >= 1f ? $", thrown back about {N(s.Knockback)} blocks" : ""));
                    break;
                case Shounadare:
                    lines.Add($"Area: Line {N(Length(cfg, e, d))} blocks long, {N(s.Width)} wide");
                    lines.Add($"Effect: Everything is thrown back about {N(s.Knockback)} blocks and knocked down; the lane is buried in snow for {N(s.Seconds / 60f)} min. Anyone in the snow is slowed {Math.Round(s.SlowAmount * 100)}% and takes {N(s.BuriedDamagePerMinute)} cold per minute");
                    break;
                case SensatsuSuishou:
                    lines.Add($"Range: The target you look at, up to {N(Range(cfg, e, d))} blocks");
                    lines.Add($"Damage: {N(Damage(cfg, e, d))} to everything in the target's spot (up to {N((s.Damage + s.MasterBonusDamage) * ElementMul(e, d))} at Master)");
                    break;
                case Suikoudan:
                    lines.Add($"Range: The target you look at, up to {N(Range(cfg, e, d))} blocks");
                    lines.Add($"Damage: {N(Damage(cfg, e, d))} water when the shark bursts");
                    break;
                case Suikousandan:
                    lines.Add($"Range: Up to three targets in front of you, up to {N(Range(cfg, e, d))} blocks");
                    lines.Add($"Damage: {N(Damage(cfg, e, d))} water per shark (3 sharks)");
                    break;
            }
            string req = JutsuPrereqs.Text(d.Code);
            if (req != null) lines.Add("Needs: " + req);
            lines.Add("Cooldown: " + N(Cooldown(cfg, e, d)) + " s");
        }
    }

    /// <summary>Casts the clan wave 1 ninjutsu (server side).</summary>
    public class ClanNinjutsuSystem : ModSystem
    {
        ICoreServerAPI sapi;
        ChakraSystem chakra;
        SkillSystem skills;
        ProficiencySystem prof;
        readonly Dictionary<string, long> lastCastMs = new Dictionary<string, long>();

        static ClanNinjutsuSystem instance;
        /// <summary>Tōshō weakness: (share of damage taken away, until) per entity.</summary>
        readonly Dictionary<long, (float amount, long untilMs)> weakened = new Dictionary<long, (float, long)>();
        /// <summary>Shōnadare snow fields: area and when it melts.</summary>
        readonly List<SnowField> snowFields = new List<SnowField>();

        class SnowField
        {
            public Vec3d Start; public Vec3d Dir; public float Length; public float Width; public long UntilMs; public int Dim;
            public Entity Caster; public ClanNinjutsuStats Stats;
            /// <summary>Where the avalanche got to; behind a wall there is no snow.</summary>
            public JutsuLanes Lanes;
        }

        ShinobiConfig Config => chakra.Config;

        public override double ExecuteOrder() => 0.08;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            instance = this;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            prof = api.ModLoader.GetModSystem<ProficiencySystem>();
            api.Event.RegisterGameTickListener(SnowTick, 1000);
        }

        public override void Dispose()
        {
            if (instance == this) instance = null;
        }

        /// <summary>Damage multiplier for an attacker weakened by Frostbite (ND20 temporary Strength damage).</summary>
        public static float DamageDealtMul(Entity attacker)
        {
            var sys = instance;
            if (sys == null || attacker == null || !sys.weakened.TryGetValue(attacker.EntityId, out var w)) return 1f;
            if (sys.sapi.World.ElapsedMilliseconds > w.untilMs) { sys.weakened.Remove(attacker.EntityId); return 1f; }
            return Math.Clamp(1f - w.amount, 0f, 1f);
        }

        public void Cast(IServerPlayer player, ClanNinjutsuDef d, ToggleAbilityPacket packet)
        {
            var e = player.Entity;
            long now = sapi.World.ElapsedMilliseconds;
            string key = player.PlayerUID + "/" + d.Code;
            if (!TestMode.On(e) && lastCastMs.TryGetValue(key, out long last) && now - last < ClanNinjutsu.Cooldown(Config, e, d) * 1000f)
            {
                player.SendIngameError("shinobiarts-cooldown", d.Romaji + " is not ready yet.");
                return;
            }
            Vec3d dir = new Vec3d(packet.DirX, packet.DirY, packet.DirZ);
            if (dir.Length() < 0.5) dir = e.Pos.GetViewVector().ToVec3d();
            dir.Normalize();
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);

            // Targeted jutsu need someone to aim at before chakra is spent.
            Entity faced = null;
            if (d.Code == ClanNinjutsu.SensatsuSuishou)
            {
                faced = Faced(e, eye, dir, ClanNinjutsu.Range(Config, e, d), 15f);
                if (faced == null)
                {
                    player.SendIngameError("shinobiarts-notarget", "Look at a target within range first.");
                    return;
                }
            }
            if (!chakra.TrySpendExact(e, ClanNinjutsu.Cost(Config, e, d), Config.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }
            lastCastMs[key] = now;
            JutsuCooldowns.Start(player, d.Code, ClanNinjutsu.Cooldown(Config, e, d));
            skills.AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltCastXp);
            prof.Add(e, d.Code, Config.ProficiencyPerBoltCast);

            switch (d.Code)
            {
                case ClanNinjutsu.Hyoutan: IcePoint(e, d, eye, dir); break;
                case ClanNinjutsu.Toushou: Frostbite(e, d, eye, dir); break;
                case ClanNinjutsu.Hyoukodan:
                case ClanNinjutsu.RougaNadare: LineStrike(e, d, eye, dir); break;
                case ClanNinjutsu.Shounadare: AvalancheWave(player, d, dir); break;
                case ClanNinjutsu.SensatsuSuishou: ThousandNeedles(e, d, faced); break;
                case ClanNinjutsu.Suikoudan:
                case ClanNinjutsu.Suikousandan: Sharks(e, d, eye, dir); break;
            }
        }

        void Hit(EntityPlayer e, ClanNinjutsuDef d, Entity target, float damage, EnumDamageType type, float knockback)
        {
            if (damage > 0f)
            {
                target.ReceiveDamage(new DamageSource
                {
                    Source = EnumDamageSource.Player,
                    SourceEntity = e,
                    CauseEntity = e,
                    SourcePos = e.Pos.XYZ,
                    Type = type,
                    KnockbackStrength = KnockbackCompat.Strength(Math.Min(knockback, 1.5f))
                }, damage);
            }
            if (knockback > 0f && target is not EntityPlayer)
            {
                Vec3d push = target.Pos.XYZ - e.Pos.XYZ;
                push.Y = 0;
                if (push.Length() > 0.01)
                {
                    push.Normalize();
                    // About 1 block per 0.25 motion; the 1.22 knockback push carries the rest for players.
                    target.Pos.Motion.Add(push.X * 0.12 * knockback, 0.06 * Math.Min(knockback, 3f), push.Z * 0.12 * knockback);
                }
            }
            skills.AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltHitXp);
            prof.Add(e, d.Code, Config.ProficiencyPerBoltHit);
        }

        IEnumerable<Entity> Targets(EntityPlayer e, Vec3d at, float radius)
            => sapi.World.GetEntitiesAround(at, radius + 1, radius + 1, x => x != e && x.Alive && x.IsInteractable && x is EntityAgent && x is not EntityElementBolt);

        static Vec3d Mid(Entity t) => t.Pos.XYZ.Add(0, (t.CollisionBox?.Y2 ?? 1f) * 0.5, 0);

        Entity Faced(EntityPlayer e, Vec3d eye, Vec3d dir, float range, float coneDegrees)
        {
            double cos = Math.Cos(coneDegrees * GameMath.DEG2RAD);
            Entity best = null; double bestDot = -2;
            foreach (var t in Targets(e, eye, range))
            {
                Vec3d to = Mid(t) - eye; double dist = to.Length();
                if (dist > range + 0.5 || dist < 0.01) continue;
                double dot = (to.X * dir.X + to.Y * dir.Y + to.Z * dir.Z) / dist;
                if (dot < Math.Min(cos, Math.Cos(Math.Atan2(1.0, dist))) || dot <= bestDot || Blocked(e, eye, Mid(t))) continue;
                best = t; bestDot = dot;
            }
            return best;
        }

        /// <summary>Entities in front of the caster, best aimed first.</summary>
        List<Entity> InFront(EntityPlayer e, Vec3d eye, Vec3d dir, float range, float coneDegrees)
        {
            double cos = Math.Cos(coneDegrees * GameMath.DEG2RAD);
            return Targets(e, eye, range).Select(t =>
            {
                Vec3d to = Mid(t) - eye; double dist = to.Length();
                double dot = dist < 0.01 ? -1 : (to.X * dir.X + to.Y * dir.Y + to.Z * dir.Z) / dist;
                return (t, dist, dot);
            }).Where(x => x.dist <= range + 0.5 && x.dot >= cos && !Blocked(e, eye, Mid(x.t)))
              .OrderByDescending(x => x.dot).Select(x => x.t).ToList();
        }

        bool Blocked(EntityPlayer e, Vec3d from, Vec3d to) => JutsuAim.Blocked(sapi.World, from, to, e.Pos.Dimension);

        void Particles(Vec3d min, Vec3d max, Vec3f vmin, Vec3f vmax, int count, int color, float life, float grav, float size, bool cubes, float sizeEvolve = 0f)
        {
            sapi.World.SpawnParticles(new SimpleParticleProperties(count, count + count / 3 + 1, color, min, max, vmin, vmax, life, grav, size * 0.6f, size, cubes ? EnumParticleModel.Cube : EnumParticleModel.Quad)
            {
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, sizeEvolve),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -120f)
            });
        }

        static readonly int IceWhite = ColorUtil.ToRgba(230, 255, 250, 235);
        static readonly int IceBlue = ColorUtil.ToRgba(200, 245, 215, 170);
        static readonly int Snow = ColorUtil.ToRgba(240, 255, 255, 255);

        // ---------------- Yuki / Hyōton ----------------

        /// <summary>Hyōtan: ice darts (EntityElementBolt with the "ice" look), the first at the best-aimed target.</summary>
        void IcePoint(EntityPlayer e, ClanNinjutsuDef d, Vec3d eye, Vec3d dir)
        {
            var s = ClanNinjutsu.Stats(Config, d.Code);
            float range = ClanNinjutsu.Range(Config, e, d);
            int n = ClanNinjutsu.Count(Config, e, d);
            var targets = InFront(e, eye, dir, range, 25f);
            for (int i = 0; i < n; i++)
            {
                Vec3d aim = dir.Clone();
                if (targets.Count > 0)
                {
                    var t = targets[i % targets.Count];
                    aim = (Mid(t) - eye).Normalize();
                }
                // Small fan so several darts at one target don't overlap.
                double yaw = (i == 0 ? 0 : ((i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 2.5)) * GameMath.DEG2RAD;
                aim = new Vec3d(aim.X * Math.Cos(yaw) - aim.Z * Math.Sin(yaw), aim.Y, aim.X * Math.Sin(yaw) + aim.Z * Math.Cos(yaw));
                float dmg = i == 0 ? ClanNinjutsu.Damage(Config, e, d) : ClanNinjutsu.ExtraDartDamage(Config, e, d);
                int delay = i * 60;
                sapi.Event.RegisterCallback(_ => SpawnBolt(e, d, "ice", eye, aim, new BoltStats { Damage = dmg, Speed = s.Speed, Range = range }), Math.Max(1, delay));
            }
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/block/glass"), eye.X, eye.Y, eye.Z, null, true, 16f, 0.6f);
        }

        void SpawnBolt(EntityPlayer e, ClanNinjutsuDef d, string look, Vec3d eye, Vec3d aim, BoltStats tuning)
        {
            if (!e.Alive) return;
            var type = sapi.World.GetEntityType(new AssetLocation("shinobiarts", "elementbolt"));
            if (type == null) { sapi.Logger.Error("[shinobiarts] elementbolt entity type missing"); return; }
            var bolt = (EntityElementBolt)sapi.World.ClassRegistry.CreateEntity(type);
            bolt.Element = look;
            bolt.Caster = e;
            bolt.Tuning = tuning;
            bolt.PvpAdvantageBonus = 0f;
            bolt.Velocity = aim * tuning.Speed;
            bolt.OnHitEntity = _ =>
            {
                skills.AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltHitXp);
                prof.Add(e, d.Code, Config.ProficiencyPerBoltHit);
            };
            Vec3d start = eye.AddCopy(aim.X * 0.8, aim.Y * 0.8, aim.Z * 0.8);
            bolt.Pos.SetPos(start);
            bolt.Pos.Motion.Set(bolt.Velocity.X / 60.0, bolt.Velocity.Y / 60.0, bolt.Velocity.Z / 60.0);
            sapi.World.SpawnEntity(bolt);
        }

        /// <summary>True in very cold places (ND20 Frostbite deals less there): below -10 C.</summary>
        bool VeryCold(Vec3d at)
        {
            try
            {
                var c = sapi.World.BlockAccessor.GetClimateAt(new BlockPos((int)at.X, (int)at.Y, (int)at.Z, 0), EnumGetClimateMode.NowValues);
                return c != null && c.Temperature < -10f;
            }
            catch { return false; }
        }

        /// <summary>Tōshō: short freezing cone; targets deal less damage for a while.</summary>
        void Frostbite(EntityPlayer e, ClanNinjutsuDef d, Vec3d eye, Vec3d dir)
        {
            var s = ClanNinjutsu.Stats(Config, d.Code);
            float range = ClanNinjutsu.Range(Config, e, d);
            float speed = Math.Max(4f, range * 4f);
            float spread = (float)Math.Tan(26.6 * GameMath.DEG2RAD) * speed;
            Vec3d start = eye + dir * 0.5;
            Particles(start.AddCopy(-0.1, -0.1, -0.1), start.AddCopy(0.1, 0.1, 0.1),
                new Vec3f((float)(dir.X * speed) - spread, (float)(dir.Y * speed) - spread, (float)(dir.Z * speed) - spread),
                new Vec3f((float)(dir.X * speed) + spread, (float)(dir.Y * speed) + spread, (float)(dir.Z * speed) + spread), 50, IceWhite, 0.35f, 0f, 0.6f, false, 1.5f);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/weather/wind-low"), eye.X, eye.Y, eye.Z, null, true, 16f, 0.8f);
            float dmg = VeryCold(eye) ? s.ColdPlaceDamage * (ClanNinjutsu.Damage(Config, e, d) / Math.Max(0.01f, s.Damage)) : ClanNinjutsu.Damage(Config, e, d);
            foreach (var t in InFront(e, eye, dir, range + 0.5f, 26.6f))
            {
                Hit(e, d, t, dmg, EnumDamageType.Frost, 0.1f);
                weakened[t.EntityId] = (s.WeakenAmount, sapi.World.ElapsedMilliseconds + (long)(s.WeakenSeconds * 1000));
                Vec3d m = Mid(t);
                Particles(m.AddCopy(-0.3, -0.5, -0.3), m.AddCopy(0.3, 0.5, 0.3), new Vec3f(-0.2f, -0.1f, -0.2f), new Vec3f(0.2f, 0.3f, 0.2f), 12, IceBlue, 1f, 0.1f, 0.3f, true);
            }
        }

        /// <summary>Hyōkodan / Rōga Nadare: a charging beast of ice down a straight lane, stopped by walls.</summary>
        void LineStrike(EntityPlayer e, ClanNinjutsuDef d, Vec3d eye, Vec3d dir)
        {
            var s = ClanNinjutsu.Stats(Config, d.Code);
            float length = ClanNinjutsu.Length(Config, e, d);
            float half = Math.Max(0.5f, s.Width / 2f);
            Vec3d flat = new Vec3d(dir.X, 0, dir.Z);
            if (flat.Length() < 0.1) flat = new Vec3d(1, 0, 0);
            flat.Normalize();
            Vec3d start = e.Pos.XYZ.Add(0, 0.6, 0);
            float dmg = ClanNinjutsu.Damage(Config, e, d);
            bool wolves = d.Code == ClanNinjutsu.RougaNadare;
            var hit = new HashSet<long>();
            Vec3d origin = e.Pos.XYZ;
            var lanes = new JutsuLanes(sapi.World, e.Pos.Dimension, origin, flat, half);
            int steps = Math.Max(2, (int)Math.Ceiling(length));
            sapi.World.PlaySoundAt(new AssetLocation("game", wolves ? "sounds/creature/wolf/howl" : "sounds/block/ice"), start.X, start.Y, start.Z, null, true, 32f, 1f);
            for (int i = 1; i <= steps; i++)
            {
                int step = i;
                sapi.Event.RegisterCallback(_ =>
                {
                    if (!e.Alive && step > 1) return;
                    if (!lanes.AnyOpen) return;
                    // The step that runs into the wall still shows the impact and hits whoever stands in front of it.
                    lanes.Advance(step);
                    Vec3d at = start + flat * step;
                    // A head of ice and snow with spray to the sides.
                    Particles(at.AddCopy(-half * 0.6, -0.2, -half * 0.6), at.AddCopy(half * 0.6, wolves ? 1.2 : 1.6, half * 0.6),
                        new Vec3f((float)flat.X * 3 - 1f, 0.5f, (float)flat.Z * 3 - 1f), new Vec3f((float)flat.X * 3 + 1f, 2f, (float)flat.Z * 3 + 1f),
                        wolves ? 30 : 18, wolves ? Snow : IceWhite, 0.6f, 0.4f, wolves ? 0.5f : 0.4f, true);
                    foreach (var t in Targets(e, at, half + 1))
                    {
                        if (hit.Contains(t.EntityId)) continue;
                        Vec3d rel = t.Pos.XYZ - origin;
                        double along = rel.X * flat.X + rel.Z * flat.Z;
                        double side = rel.X * -flat.Z + rel.Z * flat.X;
                        if (along < 0 || along > step + 0.5 || Math.Abs(side) > half + 0.3 || Math.Abs(t.Pos.Y - at.Y) > 2.5) continue;
                        if (!lanes.ReachedAt(side, along)) continue;
                        hit.Add(t.EntityId);
                        // ND20 splits these between cold and slashing; one Frost hit here (a second hit in the same tick can be lost).
                        Hit(e, d, t, dmg, EnumDamageType.Frost, s.Knockback);
                    }
                }, i * 40);
            }
        }

        /// <summary>
        /// Shōnadare: throws everything in a wide lane back and down, then buries the lane in snow (temporary
        /// snow layers on the ground, gone after Seconds). Anyone in the snow is slowed and takes cold damage.
        /// </summary>
        void AvalancheWave(IServerPlayer player, ClanNinjutsuDef d, Vec3d dir)
        {
            var e = player.Entity;
            var s = ClanNinjutsu.Stats(Config, d.Code);
            float length = ClanNinjutsu.Length(Config, e, d);
            float half = Math.Max(0.5f, s.Width / 2f);
            Vec3d flat = new Vec3d(dir.X, 0, dir.Z);
            if (flat.Length() < 0.1) flat = new Vec3d(1, 0, 0);
            flat.Normalize();
            Vec3d side = new Vec3d(-flat.Z, 0, flat.X);
            Vec3d origin = e.Pos.XYZ;
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/rockslide"), origin.X, origin.Y, origin.Z, null, true, 40f, 0.6f);

            var hit = new HashSet<long>();
            var lanes = new JutsuLanes(sapi.World, e.Pos.Dimension, origin, flat, half);
            int steps = Math.Max(2, (int)Math.Ceiling(length));
            for (int i = 1; i <= steps; i++)
            {
                int step = i;
                sapi.Event.RegisterCallback(_ =>
                {
                    if (!lanes.AnyOpen) return;
                    lanes.Advance(step);
                    Vec3d at = origin + flat * step;
                    Particles(at - side * half + new Vec3d(0, 0, 0), at + side * half + new Vec3d(0, 2.5, 0),
                        new Vec3f((float)flat.X * 4 - 0.5f, 0.5f, (float)flat.Z * 4 - 0.5f), new Vec3f((float)flat.X * 6 + 0.5f, 2.5f, (float)flat.Z * 6 + 0.5f),
                        45, Snow, 1.2f, 0.6f, 0.6f, true);
                    foreach (var t in Targets(e, at, half + 1))
                    {
                        if (hit.Contains(t.EntityId)) continue;
                        Vec3d rel = t.Pos.XYZ - origin;
                        double along = rel.X * flat.X + rel.Z * flat.Z;
                        double lat = rel.X * side.X + rel.Z * side.Z;
                        if (along < 0.5 || along > step + 0.5 || Math.Abs(lat) > half + 0.3 || Math.Abs(t.Pos.Y - at.Y) > 3) continue;
                        if (!lanes.ReachedAt(lat, along)) continue;
                        hit.Add(t.EntityId);
                        // Pushed back along the avalanche and knocked down.
                        t.Pos.Motion.Add(flat.X * 0.12 * s.Knockback, 0.1, flat.Z * 0.12 * s.Knockback);
                        if (t is EntityPlayer tp)
                        {
                            tp.ReceiveDamage(new DamageSource { Source = EnumDamageSource.Player, SourceEntity = e, CauseEntity = e, Type = EnumDamageType.Frost, KnockbackStrength = KnockbackCompat.Strength(1.5f) }, 0.5f);
                            tp.Stats.Set("walkspeed", "shinobiarts-avalanche", -0.9f);
                            sapi.Event.RegisterCallback(_ => tp.Stats.Remove("walkspeed", "shinobiarts-avalanche"), (int)(s.StunSeconds * 1000));
                        }
                        else
                        {
                            sapi.ModLoader.GetModSystem<GenjutsuSystem>().Stun(t, s.StunSeconds, e);
                        }
                        skills.AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltHitXp);
                        prof.Add(e, d.Code, Config.ProficiencyPerBoltHit);
                    }
                }, i * 50);
            }

            // Bury the lane once the wave has passed.
            sapi.Event.RegisterCallback(_ => BuryLane(player, d, s, origin, flat, side, length, half, lanes), steps * 50 + 300);
        }

        void BuryLane(IServerPlayer player, ClanNinjutsuDef d, ClanNinjutsuStats s, Vec3d origin, Vec3d flat, Vec3d side, float length, float half, JutsuLanes lanes)
        {
            var e = player.Entity;
            var ba = sapi.World.BlockAccessor;
            var tb = sapi.ModLoader.GetModSystem<TemporaryBlocks>();
            Block snow = sapi.World.GetBlock(new AssetLocation("game", "snowlayer-6"));
            if (tb != null && snow != null)
            {
                var b = tb.Begin(ClanNinjutsu.Shounadare, player, s.Seconds).Rate(64);
                var seen = new HashSet<(int, int)>();
                int dim = e.Pos.Dimension;
                for (double a = 1; a <= length; a += 0.5)
                    for (double w = -half; w <= half; w += 0.5)
                    {
                        if (!lanes.ReachedAt(w, a)) continue;
                        Vec3d p = origin + flat * a + side * w;
                        int x = (int)Math.Floor(p.X), z = (int)Math.Floor(p.Z);
                        if (!seen.Add((x, z))) continue;
                        int y = SurfaceAbove(ba, x, (int)Math.Floor(origin.Y), z, dim);
                        if (y < 0) continue;
                        b.Solid(new BlockPos(x, y, z, dim), snow);
                    }
                if (b.Commit(out string err) == null && err != null)
                    sapi.Logger.Debug("[shinobiarts] Shōnadare snow: {0}", err);
            }
            snowFields.Add(new SnowField
            {
                Start = origin,
                Dir = flat,
                Lanes = lanes,
                Length = length,
                Width = half * 2,
                Dim = e.Pos.Dimension,
                Caster = e,
                Stats = s,
                UntilMs = sapi.World.ElapsedMilliseconds + (long)(s.Seconds * 1000)
            });
        }

        /// <summary>The air spot right above the ground near y (searching 4 up and 4 down), or -1.</summary>
        static int SurfaceAbove(IBlockAccessor ba, int x, int y, int z, int dim)
        {
            var pos = new BlockPos(x, y, z, dim);
            bool Solid(int yy)
            {
                pos.Set(x, yy, z);
                var b = ba.GetBlock(pos);
                var boxes = b?.GetCollisionBoxes(ba, pos);
                return boxes != null && boxes.Length > 0 && b.SideSolid[BlockFacing.UP.Index];
            }
            bool Free(int yy)
            {
                pos.Set(x, yy, z);
                var b = ba.GetBlock(pos);
                return b == null || b.Id == 0 || b.Replaceable >= 6000;
            }
            for (int dy = 4; dy >= -4; dy--)
            {
                int yy = y + dy;
                if (Solid(yy - 1) && Free(yy) && Free(yy + 1)) return yy;
            }
            return -1;
        }

        /// <summary>Buried: slowed and cold damage while standing in a Shōnadare snow field.</summary>
        void SnowTick(float dt)
        {
            if (snowFields.Count == 0) return;
            long now = sapi.World.ElapsedMilliseconds;
            snowFields.RemoveAll(f => now > f.UntilMs);
            var inSnow = new HashSet<long>();
            foreach (var f in snowFields)
            {
                Vec3d mid = f.Start + f.Dir * (f.Length / 2);
                foreach (var t in sapi.World.GetEntitiesAround(mid, f.Length / 2 + f.Width, 6, x => x.Alive && x is EntityAgent && x != f.Caster))
                {
                    if (t.Pos.Dimension != f.Dim) continue;
                    Vec3d rel = t.Pos.XYZ - f.Start;
                    double along = rel.X * f.Dir.X + rel.Z * f.Dir.Z;
                    double lat = rel.X * -f.Dir.Z + rel.Z * f.Dir.X;
                    if (along < 0.5 || along > f.Length + 0.5 || Math.Abs(lat) > f.Width / 2 + 0.3 || Math.Abs(rel.Y) > 4) continue;
                    if (!f.Lanes.ReachedAt(lat, along)) continue;
                    if (!inSnow.Add(t.EntityId)) continue;
                    t.Stats?.Set("walkspeed", "shinobiarts-buried", -Math.Clamp(f.Stats.SlowAmount, 0f, 1f));
                    float dmg = f.Stats.BuriedDamagePerMinute / 60f * dt;
                    if (dmg > 0f)
                        t.ReceiveDamage(new DamageSource { Source = EnumDamageSource.Weather, Type = EnumDamageType.Frost, CauseEntity = f.Caster }, dmg);
                }
            }
            // Lift the slow from anyone who left the snow.
            foreach (var pl in sapi.World.AllOnlinePlayers)
            {
                var pe = pl.Entity;
                if (pe != null && !inSnow.Contains(pe.EntityId)) pe.Stats?.Remove("walkspeed", "shinobiarts-buried");
            }
            foreach (var f in snowFields)
                foreach (var t in sapi.World.GetEntitiesAround(f.Start + f.Dir * (f.Length / 2), f.Length / 2 + f.Width + 4, 8, x => x is EntityAgent && x is not EntityPlayer && !inSnow.Contains(x.EntityId)))
                    t.Stats?.Remove("walkspeed", "shinobiarts-buried");
        }

        /// <summary>Admin/test: melt every Shōnadare snow field now (the snow blocks themselves go with /sa tempblocks restore).</summary>
        public int ClearSnowFields()
        {
            int n = snowFields.Count;
            snowFields.Clear();
            foreach (var pl in sapi.World.AllOnlinePlayers) pl.Entity?.Stats?.Remove("walkspeed", "shinobiarts-buried");
            return n;
        }

        /// <summary>Sensatsu Suishō: needles form in a ring all around the target and converge on it.</summary>
        void ThousandNeedles(EntityPlayer e, ClanNinjutsuDef d, Entity target)
        {
            var s = ClanNinjutsu.Stats(Config, d.Code);
            Vec3d c = Mid(target);
            float dmg = ClanNinjutsu.Damage(Config, e, d);
            // A ring of needles at 2.5 blocks, flying inward.
            for (int ring = 0; ring < 3; ring++)
            {
                double y = c.Y - 0.6 + ring * 0.6;
                for (int i = 0; i < 16; i++)
                {
                    double ang = i * Math.PI / 8 + ring * 0.2;
                    Vec3d p = new Vec3d(c.X + Math.Cos(ang) * 2.5, y, c.Z + Math.Sin(ang) * 2.5);
                    var v = new Vec3f((float)(c.X - p.X) * 4f, (float)(c.Y - p.Y) * 4f, (float)(c.Z - p.Z) * 4f);
                    Particles(p, p.AddCopy(0.05, 0.05, 0.05), v, v, 2, IceWhite, 0.25f, 0f, 0.2f, true);
                }
            }
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/block/glass"), c.X, c.Y, c.Z, null, true, 20f, 0.9f);
            sapi.Event.RegisterCallback(_ =>
            {
                float r = Math.Max(0.5f, s.Width);
                foreach (var t in Targets(e, c, r))
                {
                    if (t.Pos.XYZ.HorizontalSquareDistanceTo(c) > (r + 0.3) * (r + 0.3) || Math.Abs(Mid(t).Y - c.Y) > 2) continue;
                    // ND20: half cold, half piercing; one Frost hit here (a second hit in the same tick can be lost).
                    Hit(e, d, t, dmg, EnumDamageType.Frost, 0f);
                    Vec3d m = Mid(t);
                    Particles(m.AddCopy(-0.3, -0.5, -0.3), m.AddCopy(0.3, 0.5, 0.3), new Vec3f(-0.5f, -0.2f, -0.5f), new Vec3f(0.5f, 0.5f, 0.5f), 15, IceBlue, 0.8f, 0.5f, 0.15f, true);
                }
            }, 250);
        }

        // ---------------- Hoshigaki / sharks ----------------

        /// <summary>Suikōdan (one shark at the target you look at) and Suikō Sandan (three, one per target in front).</summary>
        void Sharks(EntityPlayer e, ClanNinjutsuDef d, Vec3d eye, Vec3d dir)
        {
            var s = ClanNinjutsu.Stats(Config, d.Code);
            float range = ClanNinjutsu.Range(Config, e, d);
            int n = ClanNinjutsu.Count(Config, e, d);
            var targets = InFront(e, eye, dir, range, n > 1 ? 35f : 12f);
            float dmg = ClanNinjutsu.Damage(Config, e, d);
            for (int i = 0; i < n; i++)
            {
                Vec3d aim = targets.Count > 0 ? (Mid(targets[i % targets.Count]) - eye).Normalize() : dir.Clone();
                if (targets.Count == 0 && n > 1)
                {
                    double yaw = (i - (n - 1) / 2.0) * 8 * GameMath.DEG2RAD;
                    aim = new Vec3d(dir.X * Math.Cos(yaw) - dir.Z * Math.Sin(yaw), dir.Y, dir.X * Math.Sin(yaw) + dir.Z * Math.Cos(yaw));
                }
                Vec3d a = aim;
                sapi.Event.RegisterCallback(_ => SpawnBolt(e, d, WaterFx.SharkLook, eye, a, new BoltStats { Damage = dmg, Speed = s.Speed, Range = range, Knockback = s.Knockback, Extinguish = true }), 1 + i * 150);
            }
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/environment/largesplash1"), eye.X, eye.Y, eye.Z, null, true, 24f);
        }
    }
}
