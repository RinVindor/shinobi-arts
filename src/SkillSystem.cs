using System;
using System.Collections.Concurrent;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>One ninja skill line: its code, display name and description.</summary>
    public class NinjaSkill
    {
        public string Code;

        public string Name;

        public string Description;
    }

    /// <summary>
    /// Skill XP, levels and ability points per player, stored in the player's watched attributes so the client
    /// can read them too.
    /// </summary>
    public class SkillSystem : ModSystem
    {
        public const string AttrKey = "shinobiarts:skills";

        public const string ChakraControl = "chakracontrol";

        public const string Genjutsu = "genjutsu";

        public const string Ninjutsu = "ninjutsu";

        public const string Taijutsu = "taijutsu";

        public const string Fuinjutsu = "fuinjutsu";

        public static readonly NinjaSkill[] Skills = new NinjaSkill[5]
        {
            new NinjaSkill
            {
                Code = ChakraControl,
                Name = "Chakra Control",
                Description = "Shaping and conserving your chakra."
            },
            new NinjaSkill
            {
                Code = Genjutsu,
                Name = "Genjutsu",
                Description = "Arts of illusion that cloud the senses."
            },
            new NinjaSkill
            {
                Code = Ninjutsu,
                Name = "Ninjutsu",
                Description = "Techniques that turn chakra into effects."
            },
            new NinjaSkill
            {
                Code = Taijutsu,
                Name = "Taijutsu",
                Description = "Body techniques and unarmed combat."
            },
            new NinjaSkill
            {
                Code = Fuinjutsu,
                Name = "Fūinjutsu",
                Description = "Sealing techniques: summoning contracts, and sealing things away and releasing them."
            }
        };

        private ShinobiConfig config;

        private ICoreServerAPI sapi;

        private static readonly ConcurrentDictionary<string, string[]> keys = new ConcurrentDictionary<string, string[]>();

        public event Action<Entity, string, float, int, int> OnXpGained;

        public override double ExecuteOrder() => 0.06;

        public override void Start(ICoreAPI api)
        {
            config = api.ModLoader.GetModSystem<ChakraSystem>().Config;
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api.Event.PlayerNowPlaying += (IServerPlayer p) => Resync(p?.Entity, announce: true);
        }

        /// <summary>
        /// Brings every skill level up to what the player's XP is worth on the current curve, and pays the
        /// ability points for each level gained (the same points a normal level-up gives). Runs on every join, so it
        /// also covers a server that lowers XpRequiredMultiplier later. Levels never go down (raising the multiplier
        /// only slows future levels). Returns the number of levels gained.
        /// </summary>
        public int Resync(Entity e, bool announce)
        {
            if (e == null || sapi == null)
            {
                return 0;
            }
            ITreeAttribute t = Tree(e);
            if (t == null)
            {
                return 0;
            }
            int total = 0;
            var report = new System.Collections.Generic.List<string>();
            foreach (NinjaSkill s in Skills)
            {
                string skill = s.Code;
                t.SetFloat(skill + "-xpfactor", XpFactor(config, skill));
                float xp = t.GetFloat(Key(skill, 0));
                int level = t.GetInt(Key(skill, 1));
                int gained = 0;
                while (level < config.SkillMaxLevel && xp >= XpForLevel(config, skill, level + 1))
                {
                    level++;
                    gained++;
                }
                if (gained > 0)
                {
                    t.SetInt(Key(skill, 1), level);
                    int pts = gained * config.AbilityPointsPerLevel;
                    t.SetInt(Key(skill, 2), t.GetInt(Key(skill, 2)) + pts);
                    report.Add($"{s.Name} {level - gained} -> {level} (+{pts} point(s))");
                    total += gained;
                    OnXpGained?.Invoke(e, skill, 0f, level - gained, level);
                }
            }
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            if (total > 0 && announce && e is EntityPlayer { Player: IServerPlayer player })
            {
                player.SendMessage(GlobalConstants.GeneralChatGroup, "Ninja skills now train faster, so your XP is worth more levels: " + string.Join(", ", report) + ". Spend the new ability points in the Ninja Arts window (K).", EnumChatType.Notification);
            }
            return total;
        }

        // ---------------- Reading (both sides) ----------------

        static ITreeAttribute Tree(Entity e) => e?.WatchedAttributes.GetTreeAttribute(AttrKey);

        public static float GetXp(Entity e, string skill) => Tree(e)?.GetFloat(Key(skill, 0)) ?? 0f;
        public static int GetLevel(Entity e, string skill) => Tree(e)?.GetInt(Key(skill, 1)) ?? 0;
        public static int GetPoints(Entity e, string skill) => Tree(e)?.GetInt(Key(skill, 2)) ?? 0;
        static string Key(string skill, int which)
            => keys.GetOrAdd(skill ?? "", s => new[] { s + "-xp", s + "-level", s + "-points" })[which];

        /// <summary>
        /// Built-in XP gain per skill (not a server option). Every skill trains at the same rate (about
        /// 1,250 XP per hour of steady use, so level 50 takes about 100 hours), except Fūinjutsu, which still has
        /// fewer ways to train.
        /// </summary>
        public static readonly System.Collections.Generic.Dictionary<string, float> BuiltInXpGain = new System.Collections.Generic.Dictionary<string, float>
        {
            [Ninjutsu] = 1f,
            [Taijutsu] = 1f,
            [Genjutsu] = 1f,
            [ChakraControl] = 1f,
            [Fuinjutsu] = 1.5f,
        };

        /// <summary>Built-in XP gain multiplier for a skill (1 when it has none).</summary>
        public static float GainMul(string skill)
        {
            return skill != null && BuiltInXpGain.TryGetValue(skill, out var m) ? m : 1f;
        }

        /// <summary>Server option XpRequiredMultiplier for this skill (1 = standard curve).</summary>
        public static float RequiredMul(ShinobiConfig cfg, string skill)
        {
            return cfg?.XpRequiredMultiplier != null && skill != null && cfg.XpRequiredMultiplier.TryGetValue(skill, out var m) && m > 0f ? m : 1f;
        }

        /// <summary>XP per level squared for this skill: SkillXpBase x XpRequiredMultiplier.</summary>
        public static float XpFactor(ShinobiConfig cfg, string skill)
        {
            return (cfg?.SkillXpBase ?? 50f) * RequiredMul(cfg, skill);
        }

        /// <summary>Total XP needed to reach a level in a skill (server config).</summary>
        public static float XpForLevel(ShinobiConfig cfg, string skill, int level)
        {
            return XpFactor(cfg, skill) * level * level;
        }

        /// <summary>
        /// Total XP needed to reach a level, as this player's server counts it. The server stores its factor on the
        /// player, so a client with a different local config still shows the server's numbers.
        /// </summary>
        public static float XpForLevel(Entity e, ShinobiConfig cfg, string skill, int level)
        {
            float f = Tree(e)?.GetFloat((skill ?? "") + "-xpfactor") ?? 0f;
            if (f <= 0f)
            {
                f = XpFactor(cfg, skill);
            }
            return f * level * level;
        }

        /// <summary>Hours of steady training the standard curve plans for to reach a level (100 h to level 50, at about 1,250 XP an hour).</summary>
        public static float PlannedHours(ShinobiConfig cfg, string skill, int level)
        {
            return XpForLevel(cfg, skill, level) / PlannedXpPerHour;
        }

        /// <summary>XP an hour of steady use of one skill is tuned to give.</summary>
        public const float PlannedXpPerHour = 1250f;

        /// <summary>
        /// Moves saves from before 0.83.0 to the current curve, once per player (called by JutsuLearning on join,
        /// after it has recorded which jutsu the player could use): skill XP is kept, and levels are worked out again on the 50 x L^2 curve with the 50 cap. Ability
        /// points are recounted at the new points per level; points already spent on perks stay spent (perks are kept),
        /// and unspent points never go below 0. Returns a report, or null when nothing changed.
        /// </summary>
        public string MigrateCurve(Entity e)
        {
            if (e == null || sapi == null) return null;
            ITreeAttribute t = Tree(e);
            if (t == null)
            {
                t = new TreeAttribute();
                e.WatchedAttributes[AttrKey] = t;
            }
            if (t.GetInt("curvev") >= 83) return null;
            var report = new System.Collections.Generic.List<string>();
            foreach (NinjaSkill s in Skills)
            {
                string skill = s.Code;
                float xp = t.GetFloat(Key(skill, 0));
                int oldLevel = t.GetInt(Key(skill, 1));
                int level = 0;
                while (level < config.SkillMaxLevel && xp >= XpForLevel(config, skill, level + 1)) level++;
                int unspent = t.GetInt(Key(skill, 2));
                int points = Math.Max(0, unspent + level * config.AbilityPointsPerLevel - oldLevel);
                t.SetInt(Key(skill, 1), level);
                t.SetInt(Key(skill, 2), points);
                t.SetFloat(skill + "-xpfactor", XpFactor(config, skill));
                if (oldLevel != level || points != unspent) report.Add($"{s.Name} {oldLevel} -> {level} ({points} point(s) unspent)");
            }
            t.SetInt("curvev", 83);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            return report.Count == 0 ? null : string.Join(", ", report);
        }

        // ---------------- Earning (server) ----------------

        /// <summary>
        /// Server: a skill was used. It earns `xp`, and every skill use also trains
        /// Chakra Control by a small share (Chakra Control abilities earn it directly).
        /// </summary>
        public void AddSkillUse(Entity e, string skill, float xp)
        {
            // Training with leg weights on makes Taijutsu grow faster.
            AddXp(e, skill, skill == Taijutsu ? xp * NinjaGearSystem.TaijutsuXpMul(e) : xp);
            if (skill != ChakraControl)
            {
                AddXp(e, ChakraControl, xp * config.ChakraControlShareOfOtherSkills);
            }
        }

        /// <summary>Server: gives ability points in one skill line.</summary>
        public static void AddPoints(Entity e, string skill, int n)
        {
            if (e == null || skill == null || n == 0) return;
            var tree = Tree(e);
            if (tree == null) { tree = new TreeAttribute(); e.WatchedAttributes[AttrKey] = tree; }
            tree.SetInt(Key(skill, 2), Math.Max(0, tree.GetInt(Key(skill, 2)) + n));
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        /// <summary>Server: adds skill XP with the class bonus and the built-in skill gain applied.</summary>
        public void AddXp(Entity e, string skill, float xp)
        {
            AddXp(e, skill, xp, raw: false);
        }

        /// <summary>raw = exactly this much XP (admin commands): no class bonus and no built-in skill gain.</summary>
        public void AddXp(Entity e, string skill, float xp, bool raw)
        {
            if (e == null || xp <= 0f || sapi == null || ShinobiClass.IsLocked(e))
            {
                return;
            }
            if (!raw)
            {
                // Shinobi class trait Academy Trained (stat shinobiSkillXp), the built-in gain per skill and body seals.
                // The skill's Adept perk (Ninjutsu/Taijutsu/Fuinjutsu Adept, Genjutsu Adept, Harmony).
                xp *= ShinobiClass.XpMul(e) * GainMul(skill) * BodySeals.XpMul(e) * JutsuMods.SkillXpMul(e, skill);
            }
            ITreeAttribute tree = Tree(e);
            if (tree == null)
            {
                tree = new TreeAttribute();
                e.WatchedAttributes[AttrKey] = tree;
            }
            if (!tree.HasAttribute("curvev") && tree.GetFloat(Key(skill, 0)) <= 0f && !tree.HasAttribute(Key(skill, 1)))
            {
                // Brand-new player: already on the current curve (curvev 83), so MigrateCurve has nothing to do later.
                bool fresh = true;
                foreach (NinjaSkill s in Skills) if (tree.GetFloat(Key(s.Code, 0)) > 0f) fresh = false;
                if (fresh) tree.SetInt("curvev", 83);
            }
            float totalXp = tree.GetFloat(Key(skill, 0)) + xp;
            int level = tree.GetInt(Key(skill, 1));
            int gained = 0;
            while (level < config.SkillMaxLevel && totalXp >= XpForLevel(config, skill, level + 1))
            {
                level++;
                gained++;
            }
            tree.SetFloat(Key(skill, 0), totalXp);
            tree.SetFloat(skill + "-xpfactor", XpFactor(config, skill));
            if (gained > 0)
            {
                tree.SetInt(Key(skill, 1), level);
                tree.SetInt(Key(skill, 2), tree.GetInt(Key(skill, 2)) + gained * config.AbilityPointsPerLevel);
                if (e is EntityPlayer { Player: IServerPlayer player })
                {
                    string skillName = Array.Find(Skills, (NinjaSkill s) => s.Code == skill)?.Name ?? skill;
                    player.SendMessage(GlobalConstants.GeneralChatGroup, $"{skillName} reached level {level}! You earned {gained * config.AbilityPointsPerLevel} {skillName} ability point(s).", EnumChatType.Notification);
                }
            }
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            OnXpGained?.Invoke(e, skill, xp, level - gained, level);
        }
    }
}
