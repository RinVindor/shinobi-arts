using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Fūinjutsu perk tree. Three tabs: General, Summoning (Kuchiyose no Jutsu)
    /// and Explosive Tags (Kibaku Fuda). Only things that exist in the mod are boosted.
    ///
    /// Source: ND20 Redux v1.30 (PDF page numbers):
    ///   Fuinjutsu Adept, Grand Master: Technique Feats, Table 6-4, p.52.
    ///   Empower Summoning: meta-Chakra feats, p.55 (can be taken twice).
    ///   Extend / Will / Might / Pride of the Summoner: The Summoner advanced class, p.98-99.
    ///   Superior / Greater Paper Bomb, Trap Note, timed delay, linking: Explosives (paper bombs), Table 7-9, p.71.
    ///   Grandmaster Craftsman: Item Creation Feats, Table 6-8, p.59 (cheaper materials).
    /// The Chakra Control tree also gets "Fūinjutsu Efficiency" (PerkSystem.Efficiency("fuinjutsu")).
    /// </summary>
    public static class FuinjutsuPerks
    {
        // General tab
        public const string Adept = "fuinjutsuadept";
        public const string GrandMaster = "fuingrandmaster";
        // Summoning tab
        public const string EmpowerSummoning = "empowersummoning";
        public const string ExtendSummoning = "extendsummoning";
        public const string WillOfTheSummoner = "willofthesummoner";
        public const string MightOfTheSummoner = "mightofthesummoner";
        public const string PrideOfTheSummoner = "prideofthesummoner";
        // Explosive Tags tab
        public const string SuperiorPaperBomb = "superiorpaperbomb";
        public const string TrapNote = "trapnote";
        public const string TimedDelay = "timeddelay";
        public const string LinkedBombs = "linkedbombs";
        public const string GrandmasterCraftsman = "grandmastercraftsman";
        public const string GreaterPaperBomb = "greaterpaperbomb";

        /// <summary>Perk tab (Branch) codes.</summary>
        public const string SummoningTab = "summoning";
        public const string TagsTab = "explosivetags";

        // Per-rank effect sizes (descriptions and code read the same numbers)
        public const float AdeptXp = 0.15f;
        public const float EmpowerHealth = 0.25f;
        public const float EmpowerBite = 0.15f;
        public const float ExtendDuration = 0.50f;
        public const float WillCostCut = 0.15f;
        public const float MightDamage = 0.10f;
        public const float PrideCooldownCut = 0.50f;
        public const float SuperiorInjure = 0.15f;
        public const float TrapNoteRadius = 0.40f;
        public const float TrapNoteDelayCut = 0.50f;
        public const float TimedDelayCut = 0.75f;   // seconds off the thrown fuse per rank
        public const float MinFuse = 0.5f;
        public const float LinkRange = 10f;
        public const float CraftsmanKeep = 0.15f;
        public const float GreaterBlast = 0.25f;

        public static IEnumerable<(string code, string name)> Tabs()
        {
            yield return (SummoningTab, "Summoning");
            yield return (TagsTab, "Explosive Tags");
        }

        public static IEnumerable<NinjaPerk> Entries()
        {
            string FJ = SkillSystem.Fuinjutsu;

            // ---- General (every Fūinjutsu technique and sealed item) ----
            yield return new NinjaPerk
            {
                Code = Adept,
                Skill = FJ,
                Name = "Fuinjutsu Adept",
                MaxRank = 3,
                Col = 2,
                Row = 0,
                Description = "Fūinjutsu XP (summoning, explosive tags) and Fūinjutsu jutsu mastery grow 15% faster per rank."
            };
            yield return new NinjaPerk
            {
                Code = GrandMaster,
                Skill = FJ,
                Name = "Grand Master",
                MaxRank = 1,
                Col = 2,
                Row = 1,
                Requires = new[] { Adept },
                Description = "Your Fūinjutsu jutsu work one mastery tier higher (stronger, and Summoning reaches bigger sizes a tier sooner)."
            };

            // ---- Summoning (Kuchiyose no Jutsu) ----
            yield return new NinjaPerk
            {
                Code = EmpowerSummoning,
                Skill = FJ,
                Branch = SummoningTab,
                Name = "Empower Summoning",
                MaxRank = 2,
                Col = 2,
                Row = 0,
                Description = "Your summons get 25% more health and bite 15% harder per rank."
            };
            yield return new NinjaPerk
            {
                Code = ExtendSummoning,
                Skill = FJ,
                Branch = SummoningTab,
                Name = "Extend Summoning",
                MaxRank = 1,
                Col = 1,
                Row = 1,
                Requires = new[] { EmpowerSummoning },
                Description = "Your summons stay 50% longer."
            };
            yield return new NinjaPerk
            {
                Code = WillOfTheSummoner,
                Skill = FJ,
                Branch = SummoningTab,
                Name = "Will of the Summoner",
                MaxRank = 2,
                Col = 3,
                Row = 1,
                Requires = new[] { EmpowerSummoning },
                Description = "Summoning costs 15% less chakra per rank."
            };
            yield return new NinjaPerk
            {
                Code = MightOfTheSummoner,
                Skill = FJ,
                Branch = SummoningTab,
                Name = "Might of the Summoner",
                MaxRank = 2,
                Col = 1,
                Row = 2,
                Requires = new[] { ExtendSummoning },
                Description = "While your summon is out, you and it deal 10% more damage per rank."
            };
            yield return new NinjaPerk
            {
                Code = PrideOfTheSummoner,
                Skill = FJ,
                Branch = SummoningTab,
                Name = "Pride of the Summoner",
                MaxRank = 1,
                Col = 3,
                Row = 2,
                Requires = new[] { WillOfTheSummoner },
                Description = "Summoning recharges twice as fast."
            };

            // ---- Explosive Tags (Kibaku Fuda / paper bombs) ----
            yield return new NinjaPerk
            {
                Code = SuperiorPaperBomb,
                Skill = FJ,
                Branch = TagsTab,
                Name = "Superior Paper Bomb",
                MaxRank = 2,
                Col = 2,
                Row = 0,
                Description = "Your explosive tags hurt creatures 15% further out per rank (and hit harder up close)."
            };
            yield return new NinjaPerk
            {
                Code = TrapNote,
                Skill = FJ,
                Branch = TagsTab,
                Name = "Trap Note",
                MaxRank = 2,
                Col = 1,
                Row = 1,
                Requires = new[] { SuperiorPaperBomb },
                Description = "Your trap tags notice prey 40% further away and go off 50% sooner per rank."
            };
            yield return new NinjaPerk
            {
                Code = TimedDelay,
                Skill = FJ,
                Branch = TagsTab,
                Name = "Timed Delay",
                MaxRank = 2,
                Col = 3,
                Row = 1,
                Requires = new[] { SuperiorPaperBomb },
                Description = "Thrown tags go off 0.75 seconds sooner per rank (never under 0.5 s)."
            };
            yield return new NinjaPerk
            {
                Code = LinkedBombs,
                Skill = FJ,
                Branch = TagsTab,
                Name = "Linked Bombs",
                MaxRank = 1,
                Col = 1,
                Row = 2,
                Requires = new[] { TrapNote },
                Description = "When one of your tags goes off, your other trap tags within 10 blocks go off with it."
            };
            yield return new NinjaPerk
            {
                Code = GrandmasterCraftsman,
                Skill = FJ,
                Branch = TagsTab,
                Name = "Grandmaster Craftsman",
                MaxRank = 2,
                Col = 3,
                Row = 2,
                Requires = new[] { TimedDelay },
                Description = "Each tag you throw or set has a 15% chance per rank not to be used up."
            };
            yield return new NinjaPerk
            {
                Code = GreaterPaperBomb,
                Skill = FJ,
                Branch = TagsTab,
                Name = "Greater Paper Bomb",
                MaxRank = 1,
                Col = 2,
                Row = 3,
                Requires = new[] { LinkedBombs, GrandmasterCraftsman },
                Description = "Your tag blasts are 25% bigger: they break blocks and hurt creatures further out."
            };
        }

        static int Rank(Entity e, string perk) => PerkSystem.GetRank(e, perk);

        static bool IsFuinjutsu(string jutsuCode) => JutsuCatalog.Get(jutsuCode)?.Skill == SkillSystem.Fuinjutsu;

        // ---- General ----

        /// <summary>Fuinjutsu Adept: multiplier for Fūinjutsu XP and Fūinjutsu jutsu mastery.</summary>
        public static float XpMul(Entity e) => 1f + AdeptXp * Rank(e, Adept);

        /// <summary>Grand Master: one bonus mastery tier for Fūinjutsu jutsu.</summary>
        public static int BonusTiers(Entity e, string jutsuCode) => Rank(e, GrandMaster) > 0 && IsFuinjutsu(jutsuCode) ? 1 : 0;

        /// <summary>Gives Fūinjutsu XP (with Fuinjutsu Adept). Server side.</summary>
        public static void GiveXp(ICoreAPI api, Entity e, float xp)
        {
            if (api?.Side != EnumAppSide.Server || e == null || xp <= 0f) return;
            api.ModLoader.GetModSystem<SkillSystem>()?.AddSkillUse(e, SkillSystem.Fuinjutsu, xp * XpMul(e));
        }

        // ---- Summoning ----

        public static float SummonHealthMul(Entity e) => 1f + EmpowerHealth * Rank(e, EmpowerSummoning);
        public static float SummonBiteMul(Entity e) => 1f + EmpowerBite * Rank(e, EmpowerSummoning);
        public static float SummonSecondsMul(Entity e) => Rank(e, ExtendSummoning) > 0 ? 1f + ExtendDuration : 1f;
        public static float SummonCostMul(Entity e) => Math.Max(0.5f, 1f - WillCostCut * Rank(e, WillOfTheSummoner));
        public static float SummonCooldownMul(Entity e) => Rank(e, PrideOfTheSummoner) > 0 ? 1f - PrideCooldownCut : 1f;
        public static float MightMul(Entity owner) => 1f + MightDamage * Rank(owner, MightOfTheSummoner);

        // ---- Explosive tags ----

        public static float TagChakraMul(Entity e) => PerkSystem.BranchCostMul(e, SkillSystem.Fuinjutsu);
        public static float TagInjureMul(Entity e) => (1f + SuperiorInjure * Rank(e, SuperiorPaperBomb)) * TagBlastMul(e);
        public static float TagBlastMul(Entity e) => Rank(e, GreaterPaperBomb) > 0 ? 1f + GreaterBlast : 1f;
        public static float TrapRadiusMul(Entity e) => 1f + TrapNoteRadius * Rank(e, TrapNote);
        public static float TrapDelayMul(Entity e) => Math.Max(0.1f, 1f - TrapNoteDelayCut * Rank(e, TrapNote));
        public static float ThrownFuse(Entity e, float baseFuse)
        {
            int r = Rank(e, TimedDelay);
            return r <= 0 ? baseFuse : Math.Max(Math.Min(baseFuse, MinFuse), baseFuse - TimedDelayCut * r);
        }
        public static bool Linked(Entity e) => Rank(e, LinkedBombs) > 0;
        public static float KeepTagChance(Entity e) => CraftsmanKeep * Rank(e, GrandmasterCraftsman);

        // ---- Admin / test: /sa fuin <player> ----

        public static void RegisterCommand(ICoreServerAPI api)
        {
            var root = api.ChatCommands.Get("shinobi");
            if (root == null)
            {
                api.Logger.Warning("[shinobiarts] /shinobi command not found; /shinobi fuin is unavailable.");
                return;
            }
            var parsers = api.ChatCommands.Parsers;
            root.BeginSubCommand("fuin")
                .WithDescription("fuin <player>: show a player's Fūinjutsu level, points, perk ranks and what they do right now (summon and explosive tag numbers).")
                .WithArgs(parsers.Word("player"))
                .HandleWith(a =>
                {
                    string name = a[0] as string;
                    var plr = api.World.AllOnlinePlayers.FirstOrDefault(x => string.Equals(x.PlayerName, name, StringComparison.OrdinalIgnoreCase)) as IServerPlayer;
                    if (plr?.Entity == null) return TextCommandResult.Error("No online player named " + name + ".");
                    return TextCommandResult.Success(Report(api, plr.Entity));
                })
                .EndSubCommand();
        }

        public static string Report(ICoreServerAPI api, Entity e)
        {
            var cfg = api.ModLoader.GetModSystem<ChakraSystem>().Config;
            var tools = NinjaToolsSystem.Config;
            string FJ = SkillSystem.Fuinjutsu;
            var sb = new StringBuilder();
            sb.AppendLine($"Fūinjutsu level {SkillSystem.GetLevel(e, FJ)}, {SkillSystem.GetPoints(e, FJ)} point(s) unspent, contract: {Summoning.GetContract(e) ?? "none"}.");
            var owned = PerkSystem.Perks.Where(p => p.Skill == FJ || p.Code == PerkSystem.Efficiency(FJ))
                .Select(p => (p, r: PerkSystem.GetRank(e, p.Code))).Where(t => t.r > 0).Select(t => $"{t.p.Name} {t.r}/{t.p.MaxRank}");
            string list = string.Join(", ", owned);
            sb.AppendLine("Perks: " + (list.Length == 0 ? "none" : list));
            sb.AppendLine($"XP x{XpMul(e):0.00}; Kuchiyose tier {ProficiencySystem.GetTier(e, Summoning.Code)} +{BonusTiers(e, Summoning.Code)} bonus.");
            string size = Summoning.MaxSize(cfg, e);
            sb.AppendLine($"Summon: largest {size}, cost {Summoning.Cost(cfg, e, size):0.#} chakra, lasts {Summoning.Seconds(cfg, e):0} s, cooldown {Summoning.Cooldown(cfg, e):0.#} s, health x{SummonHealthMul(e):0.00}, bite {Summoning.BiteDamage(cfg, e, size):0.#}, Might x{MightMul(e):0.00}.");
            sb.Append($"Tags: cost {tools.TagChakraCost * TagChakraMul(e):0.##} chakra, fuse {ThrownFuse(e, tools.TagFuseSeconds):0.##} s, hurt radius {tools.TagInjureRadius * TagInjureMul(e):0.#}, block radius {tools.TagBlastRadius * TagBlastMul(e):0.#}, trap reach {tools.TagTrapTriggerRadius * TrapRadiusMul(e):0.##} delay {tools.TagTrapDelaySeconds * TrapDelayMul(e):0.##} s, linked {(Linked(e) ? "yes" : "no")}, keep chance {KeepTagChance(e) * 100:0}%, XP per tag {tools.TagFuinjutsuXp * XpMul(e):0.##}.");
            return sb.ToString();
        }
    }
}
