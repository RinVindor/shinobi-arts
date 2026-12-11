// Admin/test commands for the descriptors split, the XP curve and the Elemental Beatdown unlock prompt.
using System;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    public class FoundationCommands : ModSystem
    {
        ICoreServerAPI sapi;
        ChakraSystem chakra;
        SkillSystem skills;

        ShinobiConfig Config => chakra.Config;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override double ExecuteOrder() => 0.3;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            IChatCommand root = api.ChatCommands.Get("shinobi");
            if (root == null)
            {
                api.Logger.Warning("[shinobiarts] /shinobi command not found; /shinobi descriptors, xpcurve and beatdownprompt are unavailable.");
                return;
            }
            var parsers = api.ChatCommands.Parsers;
            root.BeginSubCommand("descriptors")
                .WithDescription("descriptors <jutsu>: a jutsu's subtypes, descriptors and their rules. descriptors list: every descriptor with its rule and jutsu count. descriptors <descriptor>: the jutsu that carry it.")
                .WithArgs(parsers.Word("jutsu|descriptor|list"))
                .HandleWith(OnDescriptors)
                .EndSubCommand();
            root.BeginSubCommand("xpcurve")
                .WithDescription("xpcurve: XP needed per skill (SkillXpBase x XpRequiredMultiplier x level squared), built-in XP gain and planned hours. xpcurve <player>: their levels and XP. xpcurve <player> resync: level them up to what their XP is worth now and pay the ability points.")
                .WithArgs(parsers.OptionalWord("player"), parsers.OptionalWord("resync"))
                .HandleWith(OnXpCurve)
                .EndSubCommand();
            root.BeginSubCommand("beatdownprompt")
                .WithDescription("beatdownprompt <player> [reset]: show which Elemental Beatdown variants the player was told they can use (unlock at Ninjutsu " + ElementalBeatdown.UnlockLevel + "). reset forgets them, so the prompts show again.")
                .WithArgs(parsers.Word("player"), parsers.OptionalWord("reset"))
                .HandleWith(OnBeatdownPrompt)
                .EndSubCommand();
        }

        IServerPlayer Find(string name)
        {
            name = name?.Trim();
            foreach (IPlayer pl in sapi.World.AllOnlinePlayers)
                if (string.Equals(pl.PlayerName, name, StringComparison.OrdinalIgnoreCase)) return pl as IServerPlayer;
            return null;
        }

        TextCommandResult OnDescriptors(TextCommandCallingArgs args)
        {
            string arg = (args[0] as string)?.Trim();
            var sb = new StringBuilder();
            if (string.Equals(arg, "list", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append("Descriptors (count, rule):");
                foreach (var d in Descriptors.All)
                    sb.Append($"\n{d.Name} ({DescriptorRules.With(d.Code).Count()}): {d.Rule}");
                sb.Append($"\nRules enforced: {(Config.EnforceDescriptorRules ? "yes" : "no (EnforceDescriptorRules is off)")}.");
                return TextCommandResult.Success(sb.ToString());
            }
            var j = JutsuCatalog.Get(arg?.ToLowerInvariant())
                ?? JutsuCatalog.All.FirstOrDefault(x => string.Equals(x.Romaji, arg, StringComparison.OrdinalIgnoreCase) || string.Equals(x.English, arg, StringComparison.OrdinalIgnoreCase));
            if (j != null)
            {
                sb.Append($"{j.DisplayName} ({j.Code}): {JutsuTags.TypeLine(j)}");
                sb.Append("\nSubtypes: " + (j.Subtypes.Length == 0 ? "none" : string.Join(", ", j.Subtypes.Select(JutsuTags.Name))));
                sb.Append("\nDescriptors: " + (j.Descriptors.Length == 0 ? "none" : ""));
                foreach (string d in j.Descriptors) sb.Append($"\n  {Descriptors.Name(d)}: {Descriptors.Rule(d)}");
                return TextCommandResult.Success(sb.ToString());
            }
            string code = Descriptors.Parse(arg);
            if (code != null)
            {
                var list = DescriptorRules.With(code).ToList();
                return TextCommandResult.Success($"{Descriptors.Name(code)}: {Descriptors.Rule(code)}\n{list.Count} jutsu: " + (list.Count == 0 ? "none yet" : string.Join(", ", list.Select(x => x.Code))));
            }
            return TextCommandResult.Error("No jutsu or descriptor named '" + arg + "'. Try /shinobi descriptors list.");
        }

        TextCommandResult OnXpCurve(TextCommandCallingArgs args)
        {
            string name = args[0] as string;
            string op = args[1] as string;
            var sb = new StringBuilder();
            if (string.IsNullOrWhiteSpace(name))
            {
                sb.Append($"SkillXpBase {Config.SkillXpBase:0.##}. XP needed for level L = SkillXpBase x XpRequiredMultiplier x L x L.");
                foreach (var s in SkillSystem.Skills)
                {
                    sb.Append($"\n{s.Name}: required x{SkillSystem.RequiredMul(Config, s.Code):0.##}, built-in gain x{SkillSystem.GainMul(s.Code):0.##}; " +
                        $"L10 {SkillSystem.XpForLevel(Config, s.Code, 10):0} XP (~{SkillSystem.PlannedHours(Config, s.Code, 10):0.#} h), " +
                        $"L25 {SkillSystem.XpForLevel(Config, s.Code, 25):0} (~{SkillSystem.PlannedHours(Config, s.Code, 25):0.#} h), " +
                        $"L{Config.SkillMaxLevel} {SkillSystem.XpForLevel(Config, s.Code, Config.SkillMaxLevel):0} (~{SkillSystem.PlannedHours(Config, s.Code, Config.SkillMaxLevel):0} h)");
                }
                sb.Append($"\nHours assume about {SkillSystem.PlannedXpPerHour:0} XP per hour of steady training in that skill.");
                return TextCommandResult.Success(sb.ToString());
            }
            var p = Find(name);
            EntityPlayer e = p?.Entity;
            if (e == null) return TextCommandResult.Error("No online player named '" + name + "'.");
            if (op != null && !string.Equals(op, "resync", StringComparison.OrdinalIgnoreCase)) return TextCommandResult.Error("Usage: /shinobi xpcurve <player> [resync]");
            int gained = op != null ? skills.Resync(e, announce: true) : 0;
            sb.Append(p.PlayerName + ":");
            foreach (var s in SkillSystem.Skills)
            {
                int lvl = SkillSystem.GetLevel(e, s.Code);
                sb.Append($"\n{s.Name} level {lvl}, {SkillSystem.GetXp(e, s.Code):0.#} XP (next level at {SkillSystem.XpForLevel(Config, s.Code, Math.Min(lvl + 1, Config.SkillMaxLevel)):0}), {SkillSystem.GetPoints(e, s.Code)} point(s)");
            }
            if (op != null) sb.Append($"\nResync: {gained} level(s) gained.");
            return TextCommandResult.Success(sb.ToString());
        }

        TextCommandResult OnBeatdownPrompt(TextCommandCallingArgs args)
        {
            var p = Find(args[0] as string);
            EntityPlayer e = p?.Entity;
            if (e == null) return TextCommandResult.Error("No online player named '" + (args[0] as string) + "'.");
            string op = args[1] as string;
            if (string.Equals(op, "reset", StringComparison.OrdinalIgnoreCase))
            {
                ElementalBeatdownSystem.ResetAnnounced(e);
                return TextCommandResult.Success($"{p.PlayerName}: Elemental Beatdown prompts reset; any variant they can use is announced within 5 s.");
            }
            var told = e.WatchedAttributes.GetStringArray("shinobiarts:beatdownannounced") ?? Array.Empty<string>();
            var usable = ElementalBeatdown.All.Where(v => AbilitySystem.Get(v.Code) is NinjaAbility a && AbilitySystem.IsUnlocked(e, a)).Select(v => v.Code);
            return TextCommandResult.Success($"{p.PlayerName}: Ninjutsu {SkillSystem.GetLevel(e, SkillSystem.Ninjutsu)} (unlock at {ElementalBeatdown.UnlockLevel}). Usable: {string.Join(", ", usable).NullIfEmpty() ?? "none"}. Told: {string.Join(", ", told).NullIfEmpty() ?? "none"}.");
        }
    }

    static class StringExt
    {
        public static string NullIfEmpty(this string s) => string.IsNullOrEmpty(s) ? null : s;
    }
}
