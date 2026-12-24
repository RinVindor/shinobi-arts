using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using ProtoBuf;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Server to client: reset the jutsu bar to its default layout (/shinobi clear &lt;player&gt; hotbar).</summary>
    [ProtoContract]
    public class AdminHotbarResetPacket
    {
        [ProtoMember(1)]
        public bool Reset = true;
    }

    /// <summary>
    /// The /shinobi (alias /sa) admin command: inspect and edit a player's chakra, natures, skills,
    /// perks, jutsu mastery and bloodlines. Edits for an offline player are queued in the save game
    /// and applied when they next join.
    /// </summary>
    public class AdminCommands : ModSystem
    {
        /// <summary>Edits waiting for one offline player.</summary>
        private class QueuedEdits
        {
            public string Name;

            public List<QueuedOp> Ops = new List<QueuedOp>();
        }

        /// <summary>One queued edit: its command words, who issued it, and a readable summary.</summary>
        private class QueuedOp
        {
            public string[] Args;

            public string By;

            public string Summary;
        }

        /// <summary>A checked edit, ready to run on a player.</summary>
        private class Prepared
        {
            public string Summary;

            /// <summary>The edit only makes sense for an online player and is never queued.</summary>
            public bool OnlineOnly;

            /// <summary>Applies the edit and returns the result line for the admin.</summary>
            public System.Func<EntityPlayer, IServerPlayer, string> Run;
        }

        public const string Privilege = "shinobiadmin";

        /// <summary>Save-game key of the offline edit queue.</summary>
        private const string QueueKey = "shinobiarts-adminqueue";

        private ICoreServerAPI sapi;

        private ChakraSystem chakra;

        private SkillSystem skills;

        private Dictionary<string, QueuedEdits> queue = new Dictionary<string, QueuedEdits>();
        ShinobiConfig Config => chakra.Config;

        // ---------- perks ----------

        static IEnumerable<NinjaPerk> RealPerks => PerkSystem.Perks.Where(p => !p.Placeholder);

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override double ExecuteOrder() => 0.2;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            api.Permissions.RegisterPrivilege(Privilege, "Shinobi Arts admin commands");
            api.Event.SaveGameLoaded += LoadQueue;
            api.Event.PlayerNowPlaying += ApplyQueued;
            CommandArgumentParsers parsers = api.ChatCommands.Parsers;
            api.ChatCommands.Create(ShinobiClass.ClassCode).WithAlias("sa").WithDescription("Shinobi Arts admin tools: inspect and fix a player's chakra, natures, skills, perks and jutsu.")
                .RequiresPrivilege(Privilege)
                .BeginSubCommand("info")
                .WithDescription("Show a player's Shinobi Arts stats. Add 'jutsu' for per-jutsu mastery, or 'perks' to list perk codes.")
                .WithArgs(parsers.Word("player"), parsers.OptionalWord("jutsu|perks"))
                .HandleWith(OnInfo)
                .EndSubCommand()
                .BeginSubCommand("chakra")
                .WithDescription("chakra <player> set|add|setmax <amount> | fill | unpause")
                .WithArgs(parsers.Word("player"), parsers.Word("set|add|setmax|fill|unpause"), parsers.OptionalWord("amount"))
                .HandleWith((TextCommandCallingArgs a) => OnEdit(a, "chakra"))
                .EndSubCommand()
                .BeginSubCommand("nature")
                .WithDescription("nature <player> set|add|remove <element> | attune <element> <0-100> | reset")
                .WithArgs(parsers.Word("player"), parsers.Word("set|add|remove|attune|reset"), parsers.OptionalWord("element"), parsers.OptionalWord("percent"))
                .HandleWith((TextCommandCallingArgs a) => OnEdit(a, "nature"))
                .EndSubCommand()
                .BeginSubCommand("skill")
                .WithDescription("skill <player> <ninjutsu|taijutsu|genjutsu|chakracontrol> setlevel|addxp|setpoints <n>")
                .WithArgs(parsers.Word("player"), parsers.Word("skill"), parsers.Word("setlevel|addxp|setpoints"), parsers.Word("n"))
                .HandleWith((TextCommandCallingArgs a) => OnEdit(a, "skill"))
                .EndSubCommand()
                .BeginSubCommand("perk")
                .WithDescription("perk <player> set <perk> <rank> | respec <skill|all>")
                .WithArgs(parsers.Word("player"), parsers.Word("set|respec"), parsers.Word("perk|skill|all"), parsers.OptionalWord("rank"))
                .HandleWith((TextCommandCallingArgs a) => OnEdit(a, "perk"))
                .EndSubCommand()
                .BeginSubCommand("jutsu")
                .WithDescription("jutsu <player> <jutsu|all> setpoints <n> | settier <0-5 or name> | max | reset")
                .WithArgs(parsers.Word("player"), parsers.Word("jutsu|all"), parsers.Word("setpoints|settier|max|reset"), parsers.OptionalWord("value"))
                .HandleWith((TextCommandCallingArgs a) => OnEdit(a, "jutsu"))
                .EndSubCommand()
                .BeginSubCommand("bloodline")
                .WithDescription("bloodline <player> grant|revoke <bloodline> (Kekkei Genkai: byakugan, sharingan, ice, wood, lava, boil, storm, scorch, dust)")
                .WithArgs(parsers.Word("player"), parsers.Word("grant|revoke"), parsers.Word("bloodline"))
                .HandleWith((TextCommandCallingArgs a) => OnEdit(a, "bloodline"))
                .EndSubCommand()
                .BeginSubCommand("test")
                .WithDescription("Test mode: no chakra cost, hand seals, cooldowns or unlock requirements. test <player> [on|off] (no on/off toggles).")
                .WithArgs(parsers.Word("player"), parsers.OptionalWord("on|off"))
                .HandleWith(OnTest)
                .EndSubCommand()
                .BeginSubCommand(SkillSystem.Genjutsu)
                .WithDescription("Put a genjutsu on a player to test it: genjutsu <player> darkness|terror [seconds] | off. Default 10 s.")
                .WithArgs(parsers.Word("player"), parsers.Word("darkness|terror|off"), parsers.OptionalWord("seconds"))
                .HandleWith(OnGenjutsu)
                .EndSubCommand()
                .BeginSubCommand("clear")
                .WithDescription("End stuck toggles, Transformation, clones, cooldowns and meditation. Add 'hotbar' to reset their jutsu bar instead.")
                .WithArgs(parsers.Word("player"), parsers.OptionalWord("hotbar"))
                .HandleWith((TextCommandCallingArgs a) => OnEdit(a, "clear"))
                .EndSubCommand()
                .BeginSubCommand("unstick")
                .WithDescription("unstick <player>: remove leftover speed/jump modifiers from Shinobi Arts and Verticality (crawl) and clear Verticality's saved crawl flag. Player must be online.")
                .WithArgs(parsers.Word("player"))
                .HandleWith(OnUnstick)
                .EndSubCommand()
                .BeginSubCommand("firejutsu")
                .WithDescription("firejutsu [on|off]: whether fire jutsu start wildfires (grass, wood, planks and other flammable blocks). Lighting firepits, torches and forges is FireJutsuLightsFires in the config. No argument shows the setting. Saved to shinobiarts.json.")
                .WithArgs(parsers.OptionalWord("on|off"))
                .HandleWith(OnFireJutsu)
                .EndSubCommand()
                .BeginSubCommand("queue")
                .WithDescription("Show edits waiting for an offline player, or 'cancel' them.")
                .WithArgs(parsers.Word("player"), parsers.OptionalWord("cancel"))
                .HandleWith(OnQueue)
                .EndSubCommand();
        }

        // ================= Command plumbing =================

        static string Arg(TextCommandCallingArgs args, int i) => i < args.ArgCount ? (args[i] as string)?.Trim() : null;

        static string CallerName(TextCommandCallingArgs args) => args.Caller?.Player?.PlayerName ?? "Console";

        /// <summary>Finds a player by name: online first, then anyone who has played on this server.</summary>
        bool Resolve(string name, out IServerPlayer online, out string uid, out string displayName)
        {
            online = null; uid = null; displayName = name;
            if (string.IsNullOrEmpty(name)) return false;

            online = sapi.World.AllOnlinePlayers.OfType<IServerPlayer>()
                .FirstOrDefault(pl => string.Equals(pl.PlayerName, name, StringComparison.OrdinalIgnoreCase));
            if (online != null)
            {
                uid = online.PlayerUID;
                displayName = online.PlayerName;
                return true;
            }

            var data = sapi.PlayerData.GetPlayerDataByLastKnownName(name);
            if (data == null) return false;
            uid = data.PlayerUID;
            displayName = data.LastKnownPlayername ?? name;
            return true;
        }

        /// <summary>Runs an edit on an online player now, or queues it for an offline one.</summary>
        private TextCommandResult OnEdit(TextCommandCallingArgs args, string group)
        {
            string name = Arg(args, 0);
            if (!Resolve(name, out var online, out var uid, out var displayName))
            {
                return TextCommandResult.Error("No player named '" + name + "' has played on this server.");
            }
            List<string> opArgs = new List<string> { group };
            for (int i = 1; i < args.ArgCount; i++)
            {
                string arg = Arg(args, i);
                if (!string.IsNullOrEmpty(arg))
                {
                    opArgs.Add(arg.ToLowerInvariant());
                }
            }
            Prepared prepared = Prepare(opArgs.ToArray(), out var error);
            if (prepared == null)
            {
                return TextCommandResult.Error(error);
            }
            string by = CallerName(args);
            if (online?.Entity != null)
            {
                string result = prepared.Run(online.Entity, online);
                Announce(by, online, displayName, prepared.Summary);
                return TextCommandResult.Success(displayName + ": " + result);
            }
            if (prepared.OnlineOnly)
            {
                return TextCommandResult.Error(displayName + " is offline. That only applies to an online player (it resets on its own when they log in).");
            }
            if (!queue.TryGetValue(uid, out var edits))
            {
                edits = (queue[uid] = new QueuedEdits());
            }
            edits.Name = displayName;
            edits.Ops.Add(new QueuedOp
            {
                Args = opArgs.ToArray(),
                By = by,
                Summary = prepared.Summary
            });
            SaveQueue();
            sapi.Logger.Audit("[shinobiarts] {0} queued for offline {1}: {2}", by, displayName, prepared.Summary);
            return TextCommandResult.Success($"{displayName} is offline. Queued ({edits.Ops.Count} waiting): {prepared.Summary}. It applies when they next join; see /shinobi queue {displayName}.");
        }

        void Announce(string by, IServerPlayer target, string display, string summary)
        {
            sapi.Logger.Audit("[shinobiarts] {0} changed {1}: {2}", by, display, summary);
            target.SendMessage(GlobalConstants.GeneralChatGroup, $"[Shinobi Arts] An admin changed your stats: {summary}.", EnumChatType.Notification);
        }

        // ================= Offline queue =================

        void LoadQueue()
        {
            try
            {
                var bytes = sapi.WorldManager.SaveGame.GetData(QueueKey);
                if (bytes != null && bytes.Length > 0)
                    queue = JsonConvert.DeserializeObject<Dictionary<string, QueuedEdits>>(Encoding.UTF8.GetString(bytes)) ?? new();
            }
            catch (Exception ex)
            {
                sapi.Logger.Warning("[shinobiarts] Could not read queued admin edits: {0}", ex.Message);
                queue = new();
            }
        }

        void SaveQueue()
        {
            sapi.WorldManager.SaveGame.StoreData(QueueKey, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(queue)));
        }

        /// <summary>Applies and clears a joining player's queued edits.</summary>
        void ApplyQueued(IServerPlayer player)
        {
            if (player?.Entity == null || !queue.TryGetValue(player.PlayerUID, out var q)) return;
            queue.Remove(player.PlayerUID);
            SaveQueue();

            foreach (var op in q.Ops)
            {
                var prepared = Prepare(op.Args, out string error);
                if (prepared == null)
                {
                    sapi.Logger.Warning("[shinobiarts] Skipped queued edit for {0} ({1}): {2}", player.PlayerName, string.Join(" ", op.Args), error);
                    continue;
                }
                prepared.Run(player.Entity, player);
                Announce(op.By + " (queued)", player, player.PlayerName, prepared.Summary);
            }
        }

        TextCommandResult OnQueue(TextCommandCallingArgs args)
        {
            string name = Arg(args, 0);
            if (!Resolve(name, out _, out var uid, out var display))
                return TextCommandResult.Error($"No player named '{name}' has played on this server.");
            if (!queue.TryGetValue(uid, out var q) || q.Ops.Count == 0)
                return TextCommandResult.Success($"Nothing queued for {display}.");

            if (string.Equals(Arg(args, 1), "cancel", StringComparison.OrdinalIgnoreCase))
            {
                queue.Remove(uid);
                SaveQueue();
                sapi.Logger.Audit("[shinobiarts] {0} cancelled {1} queued edit(s) for {2}", CallerName(args), q.Ops.Count, display);
                return TextCommandResult.Success($"Cancelled {q.Ops.Count} queued edit(s) for {display}.");
            }

            var sb = new StringBuilder($"Queued for {display}:");
            for (int i = 0; i < q.Ops.Count; i++) sb.Append($"\n{i + 1}. {q.Ops[i].Summary} (by {q.Ops[i].By})");
            return TextCommandResult.Success(sb.ToString());
        }

        // ================= Edits =================

        static bool TryNum(string s, out float v)
            => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v);

        static bool TryInt(string s, out int v) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

        static string At(string[] op, int i) => i < op.Length ? op[i] : null;

        static string Fmt(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>Checks an edit's words (op[0] is the group) and builds it, or returns null with an error.</summary>
        Prepared Prepare(string[] op, out string error)
        {
            error = null;
            switch (At(op, 0))
            {
                case "chakra": return PrepChakra(op, out error);
                case "nature": return PrepNature(op, out error);
                case "skill": return PrepSkill(op, out error);
                case "perk": return PrepPerk(op, out error);
                case "jutsu": return PrepJutsu(op, out error);
                case "clear": return PrepClear(op, out error);
                case "test": return PrepTest(op, out error);
                case "bloodline": return PrepBloodline(op, out error);
            }
            error = "Unknown command.";
            return null;
        }

        /// <summary>The entity's watched-attribute tree under <paramref name="key"/>, created when missing.</summary>
        static ITreeAttribute Tree(Entity e, string key)
        {
            var tree = e.WatchedAttributes.GetTreeAttribute(key);
            if (tree == null)
            {
                tree = new TreeAttribute();
                e.WatchedAttributes[key] = tree;
            }
            return tree;
        }

        // ---------- chakra ----------

        Prepared PrepChakra(string[] op, out string error)
        {
            error = null;
            string action = At(op, 1);
            float amount = 0;
            if (action is "set" or "add" or "setmax" && !TryNum(At(op, 2), out amount))
            {
                error = $"Usage: /shinobi chakra <player> {action} <amount>";
                return null;
            }

            switch (action)
            {
                case "set":
                case "add":
                    return new Prepared
                    {
                        Summary = action == "set" ? $"chakra set to {Fmt(amount)}" : $"chakra {(amount >= 0 ? "+" : "")}{Fmt(amount)}",
                        Run = (e, _) =>
                        {
                            var t = Tree(e, ChakraSystem.AttrKey);
                            float max = t.GetFloat("max", Config.ChakraStartingMax);
                            float v = Math.Clamp(action == "set" ? amount : t.GetFloat("current") + amount, 0f, max);
                            t.SetFloat("current", v);
                            e.WatchedAttributes.MarkPathDirty(ChakraSystem.AttrKey);
                            return $"chakra {Fmt(v)} / {Fmt(max)}";
                        }
                    };
                case "setmax":
                    if (amount < 1) { error = "Max chakra must be at least 1."; return null; }
                    return new Prepared
                    {
                        Summary = $"max chakra set to {Fmt(amount)}",
                        Run = (e, _) =>
                        {
                            var t = Tree(e, ChakraSystem.AttrKey);
                            t.SetFloat("max", amount);
                            t.SetFloat("current", Math.Min(t.GetFloat("current"), amount));
                            e.WatchedAttributes.MarkPathDirty(ChakraSystem.AttrKey);
                            float cap = chakra.MaxCap(e);
                            return $"max chakra {Fmt(amount)}" + (amount > cap ? $" (above their normal cap of {Fmt(cap)}; it won't grow further but stays)" : "");
                        }
                    };
                case "fill":
                    return new Prepared
                    {
                        Summary = "chakra refilled",
                        Run = (e, _) =>
                        {
                            var t = Tree(e, ChakraSystem.AttrKey);
                            float max = t.GetFloat("max", Config.ChakraStartingMax);
                            t.SetFloat("current", max);
                            e.WatchedAttributes.MarkPathDirty(ChakraSystem.AttrKey);
                            return $"chakra {Fmt(max)} / {Fmt(max)}";
                        }
                    };
                case "unpause":
                    return new Prepared
                    {
                        Summary = "chakra regen pause lifted",
                        OnlineOnly = true,
                        Run = (e, _) => { chakra.ClearCombat(e); return "regen pause lifted"; }
                    };
            }
            error = "Usage: /shinobi chakra <player> set|add|setmax <amount> | fill | unpause";
            return null;
        }

        private Prepared PrepNature(string[] op, out string error)
        {
            error = null;
            string action = At(op, 1);
            string code = At(op, 2);
            NatureDef el = NatureSystem.Get(code);
            string elementList = string.Join(", ", NatureSystem.Natures.Select((NatureDef n) => n.Code));
            bool needsElement = action is "set" or "add" or "remove" or "attune";
            if (needsElement && el == null)
            {
                error = $"Usage: /shinobi nature <player> {action} <element>{((action == "attune") ? " <0-100>" : "")}. Elements: {elementList}";
                return null;
            }
            switch (action)
            {
                case "set":
                    return new Prepared
                    {
                        Summary = "nature set to " + el.Name + " only (attunement progress cleared)",
                        Run = (EntityPlayer e, IServerPlayer _) =>
                        {
                            TreeAttribute tree = new TreeAttribute();
                            tree.SetString("first", el.Code);
                            tree.SetString("known", el.Code);
                            e.WatchedAttributes[NatureSystem.AttrKey] = tree;
                            e.WatchedAttributes.MarkPathDirty(NatureSystem.AttrKey);
                            return "natures: " + el.Name;
                        }
                    };
                case "add":
                    return new Prepared
                    {
                        Summary = el.Name + " nature added",
                        Run = (EntityPlayer e, IServerPlayer _) =>
                        {
                            ITreeAttribute tree = Tree(e, NatureSystem.AttrKey);
                            List<string> known = NatureSystem.GetKnown(e);
                            if (!known.Contains(el.Code))
                            {
                                known.Add(el.Code);
                            }
                            if (tree.GetString("first") == null)
                            {
                                tree.SetString("first", el.Code);
                            }
                            tree.SetString("known", string.Join(",", known));
                            e.WatchedAttributes.MarkPathDirty(NatureSystem.AttrKey);
                            return "natures: " + KnownNames(e);
                        }
                    };
                case "remove":
                    return new Prepared
                    {
                        Summary = el.Name + " nature removed",
                        Run = (EntityPlayer e, IServerPlayer _) =>
                        {
                            ITreeAttribute tree = Tree(e, NatureSystem.AttrKey);
                            List<string> known = NatureSystem.GetKnown(e);
                            known.Remove(el.Code);
                            tree.RemoveAttribute("attune-" + el.Code);
                            if (known.Count == 0)
                            {
                                e.WatchedAttributes.RemoveAttribute(NatureSystem.AttrKey);
                                return "no natures left, so the nature picker will open for them";
                            }
                            tree.SetString("known", string.Join(",", known));
                            if (tree.GetString("first") == el.Code)
                            {
                                tree.SetString("first", known[0]);
                            }
                            e.WatchedAttributes.MarkPathDirty(NatureSystem.AttrKey);
                            return "natures: " + KnownNames(e);
                        }
                    };
                case "attune":
                    {
                        if (!TryNum(At(op, 3), out var pct) || pct < 0f || pct > 100f)
                        {
                            error = "Usage: /shinobi nature <player> attune <element> <0-100>";
                            return null;
                        }
                        return new Prepared
                        {
                            Summary = el.Name + " attunement set to " + Fmt(pct) + "%",
                            Run = (EntityPlayer e, IServerPlayer _) =>
                            {
                                Tree(e, NatureSystem.AttrKey).SetFloat("attune-" + el.Code, Config.AttunementSecondsToLearn * pct / 100f);
                                e.WatchedAttributes.MarkPathDirty(NatureSystem.AttrKey);
                                return el.Name + " attunement " + Fmt(pct) + "% (learned while meditating if they have a free nature slot; use 'add' to grant it now)";
                            }
                        };
                    }
                case "reset":
                    return new Prepared
                    {
                        Summary = "natures reset (they choose a new first nature)",
                        Run = (EntityPlayer e, IServerPlayer _) =>
                        {
                            e.WatchedAttributes.RemoveAttribute(NatureSystem.AttrKey);
                            return "natures cleared; the nature picker opens for them";
                        }
                    };
                default:
                    error = "Usage: /shinobi nature <player> set|add|remove <element> | attune <element> <0-100> | reset";
                    return null;
            }
        }

        static string KnownNames(Entity e)
        {
            var known = NatureSystem.GetKnown(e);
            return known.Count == 0 ? "none" : string.Join(", ", known.Select(c => NatureSystem.Get(c)?.Name ?? c));
        }

        /// <summary>Skill code for a skill name or short form (nin, tj, cc, ...), or null.</summary>
        private static string ParseSkill(string s)
        {
            switch (s)
            {
                case SkillSystem.Ninjutsu:
                case "nin":
                case "nj":
                    return SkillSystem.Ninjutsu;
                case SkillSystem.Taijutsu:
                case "tai":
                case "tj":
                    return SkillSystem.Taijutsu;
                case SkillSystem.Genjutsu:
                case "gen":
                case "gj":
                    return SkillSystem.Genjutsu;
                case "cc":
                case SkillSystem.ChakraControl:
                case "chakra-control":
                case "control":
                    return SkillSystem.ChakraControl;
                case "fj":
                case SkillSystem.Fuinjutsu:
                case "fūinjutsu":
                case "fuin":
                    return SkillSystem.Fuinjutsu;
                default:
                    return null;
            }
        }

        static string SkillName(string code) => Array.Find(SkillSystem.Skills, s => s.Code == code)?.Name ?? code;

        private Prepared PrepSkill(string[] op, out string error)
        {
            error = null;
            string skill = ParseSkill(At(op, 1));
            string action = At(op, 2);
            if (skill == null)
            {
                error = "Skills: ninjutsu, taijutsu, genjutsu, chakracontrol";
                return null;
            }
            if (!TryNum(At(op, 3), out var n) || n < 0f)
            {
                error = "Usage: /shinobi skill <player> <skill> setlevel|addxp|setpoints <n> (n must be 0 or more)";
                return null;
            }
            string sn = SkillName(skill);
            switch (action)
            {
                case "setlevel":
                    {
                        int lvl = Math.Min((int)n, Config.SkillMaxLevel);
                        return new Prepared
                        {
                            Summary = $"{sn} set to level {lvl}",
                            Run = (EntityPlayer e, IServerPlayer _) =>
                            {
                                ITreeAttribute tree = Tree(e, SkillSystem.AttrKey);
                                tree.SetInt(skill + "-level", lvl);
                                tree.SetFloat(skill + "-xp", SkillSystem.XpForLevel(Config, skill, lvl));
                                e.WatchedAttributes.MarkPathDirty(SkillSystem.AttrKey);
                                return $"{sn} level {lvl}, {Fmt(SkillSystem.XpForLevel(Config, skill, lvl))} XP. Ability points unchanged ({tree.GetInt(skill + "-points")}); use setpoints if needed";
                            }
                        };
                    }
                case "addxp":
                    if (n <= 0f)
                    {
                        error = "XP to add must be more than 0.";
                        return null;
                    }
                    return new Prepared
                    {
                        Summary = $"+{Fmt(n)} {sn} XP",
                        Run = (EntityPlayer e, IServerPlayer _) =>
                        {
                            skills.AddXp(e, skill, n, raw: true);
                            return $"{sn} level {SkillSystem.GetLevel(e, skill)}, {Fmt(SkillSystem.GetXp(e, skill))} XP, {SkillSystem.GetPoints(e, skill)} point(s)";
                        }
                    };
                case "setpoints":
                    {
                        int pts = (int)n;
                        return new Prepared
                        {
                            Summary = $"{sn} ability points set to {pts}",
                            Run = (EntityPlayer e, IServerPlayer _) =>
                            {
                                Tree(e, SkillSystem.AttrKey).SetInt(skill + "-points", pts);
                                e.WatchedAttributes.MarkPathDirty(SkillSystem.AttrKey);
                                return $"{sn} points {pts}";
                            }
                        };
                    }
                default:
                    error = "Usage: /shinobi skill <player> <skill> setlevel|addxp|setpoints <n>";
                    return null;
            }
        }

        /// <summary>Deep/Boundless Reserves raise max chakra when bought; keep max in step when ranks change.</summary>
        void SetPerkRank(EntityPlayer e, NinjaPerk perk, int rank)
        {
            var t = Tree(e, SkillSystem.AttrKey);
            int old = t.GetInt("perk-" + perk.Code);
            t.SetInt("perk-" + perk.Code, rank);
            e.WatchedAttributes.MarkPathDirty(SkillSystem.AttrKey);

            float per = perk.Code == PerkSystem.DeepReserves ? Config.DeepReservesMaxPerRank
                      : perk.Code == PerkSystem.BoundlessReserves ? PerkSystem.BoundlessReservesMax : 0f;
            if (per == 0f || old == rank) return;

            var c = Tree(e, ChakraSystem.AttrKey);
            float max = c.GetFloat("max", Config.ChakraStartingMax) + per * (rank - old);
            max = Math.Clamp(max, 1f, chakra.MaxCap(e));
            c.SetFloat("max", max);
            c.SetFloat("current", Math.Min(c.GetFloat("current"), max));
            e.WatchedAttributes.MarkPathDirty(ChakraSystem.AttrKey);
        }

        private Prepared PrepPerk(string[] op, out string error)
        {
            error = null;
            string action = At(op, 1);
            string target = At(op, 2);
            if (action == "set")
            {
                NinjaPerk perk = RealPerks.FirstOrDefault((NinjaPerk p) => p.Code == target);
                if (perk == null)
                {
                    error = "Unknown perk '" + target + "'. See /shinobi info <player> perks for codes.";
                    return null;
                }
                if (!TryInt(At(op, 3), out var rank) || rank < 0)
                {
                    error = $"Usage: /shinobi perk <player> set {perk.Code} <0-{perk.MaxRank}>";
                    return null;
                }
                rank = Math.Min(rank, perk.MaxRank);
                return new Prepared
                {
                    Summary = $"{perk.Name} set to rank {rank}",
                    Run = (EntityPlayer e, IServerPlayer _) =>
                    {
                        SetPerkRank(e, perk, rank);
                        return $"{perk.Name} rank {rank}/{perk.MaxRank} (no points spent or refunded)";
                    }
                };
            }
            if (action == "respec")
            {
                string skill = ((target == "all") ? null : ParseSkill(target));
                if (target != "all" && skill == null)
                {
                    error = "Usage: /shinobi perk <player> respec <ninjutsu|taijutsu|genjutsu|chakracontrol|all>";
                    return null;
                }
                string what = ((skill == null) ? "all perks" : (SkillName(skill) + " perks"));
                return new Prepared
                {
                    Summary = what + " refunded",
                    Run = (EntityPlayer e, IServerPlayer _) =>
                    {
                        // Points refunded per skill: one point per rank removed.
                        Dictionary<string, int> refunds = new Dictionary<string, int>();
                        foreach (NinjaPerk candidate in RealPerks.Where((NinjaPerk p) => skill == null || p.Skill == skill))
                        {
                            int candidateRank = PerkSystem.GetRank(e, candidate.Code);
                            if (candidateRank > 0)
                            {
                                SetPerkRank(e, candidate, 0);
                                refunds[candidate.Skill] = refunds.GetValueOrDefault(candidate.Skill) + candidateRank;
                            }
                        }
                        ITreeAttribute tree = Tree(e, SkillSystem.AttrKey);
                        foreach (KeyValuePair<string, int> refund in refunds)
                        {
                            tree.SetInt(refund.Key + "-points", tree.GetInt(refund.Key + "-points") + refund.Value);
                        }
                        e.WatchedAttributes.MarkPathDirty(SkillSystem.AttrKey);
                        return (refunds.Count != 0) ? ("refunded " + string.Join(", ", refunds.Select((KeyValuePair<string, int> kv) => $"{kv.Value} {SkillName(kv.Key)}"))) : "no ranks to refund";
                    }
                };
            }
            error = "Usage: /shinobi perk <player> set <perk> <rank> | respec <skill|all>";
            return null;
        }

        // ---------- jutsu mastery ----------

        /// <summary>Tier index from a number or tier name, or -1.</summary>
        static int ParseTier(string s)
        {
            if (TryInt(s, out int n)) return n >= 0 && n < ProficiencySystem.TierNames.Length ? n : -1;
            return Array.FindIndex(ProficiencySystem.TierNames, t => string.Equals(t, s, StringComparison.OrdinalIgnoreCase));
        }

        private Prepared PrepJutsu(string[] op, out string error)
        {
            error = null;
            string which = At(op, 1);
            string action = At(op, 2);
            string s = At(op, 3);
            List<JutsuDef> all = ProficiencySystem.AllJutsu().ToList();
            List<JutsuDef> targets = ((which == "all") ? all : all.Where((JutsuDef j) => j.Code == which).ToList());
            if (targets.Count == 0)
            {
                error = "Unknown jutsu '" + which + "'. See /shinobi info <player> jutsu for codes.";
                return null;
            }
            string label = ((which == "all") ? "all jutsu" : targets[0].Name);
            System.Func<string, float> points;
            string what;
            switch (action)
            {
                case "setpoints":
                    {
                        if (!TryNum(s, out var p) || p < 0f)
                        {
                            error = "Usage: /shinobi jutsu <player> <jutsu|all> setpoints <n>";
                            return null;
                        }
                        points = (string _) => p;
                        what = Fmt(p) + " mastery points";
                        break;
                    }
                case "settier":
                    {
                        int tier = ParseTier(s);
                        if (tier < 0)
                        {
                            error = "Tier must be 0-5 or one of: " + string.Join(", ", ProficiencySystem.TierNames);
                            return null;
                        }
                        points = (string code) => ProficiencySystem.Threshold(code, tier);
                        what = ProficiencySystem.TierNames[tier];
                        break;
                    }
                case "max":
                    points = ProficiencySystem.MasterPoints;
                    what = "Master";
                    break;
                case "reset":
                    points = (string _) => 0f;
                    what = "Beginner (0 points)";
                    break;
                default:
                    error = "Usage: /shinobi jutsu <player> <jutsu|all> setpoints <n> | settier <tier> | max | reset";
                    return null;
            }
            return new Prepared
            {
                Summary = label + " set to " + what,
                Run = (EntityPlayer e, IServerPlayer _) =>
                {
                    ITreeAttribute tree = Tree(e, SkillSystem.AttrKey);
                    foreach (JutsuDef jutsu in targets)
                    {
                        tree.SetFloat("prof-" + jutsu.Code, points(jutsu.Code));
                    }
                    e.WatchedAttributes.MarkPathDirty(SkillSystem.AttrKey);
                    if (targets.Count != 1)
                    {
                        return $"{targets.Count} jutsu set to {what}";
                    }
                    JutsuDef only = targets[0];
                    return $"{only.Name}: {ProficiencySystem.TierNames[ProficiencySystem.GetTier(e, only.Code)]}, {Fmt(ProficiencySystem.GetPoints(e, only.Code))} / {Fmt(ProficiencySystem.MasterPoints(only.Code))}";
                }
            };
        }

        private Prepared PrepBloodline(string[] op, out string error)
        {
            error = null;
            string action = At(op, 1);
            string code = At(op, 2);
            if (!(action == "grant" || action == "revoke") || code == null)
            {
                error = "Usage: /shinobi bloodline <player> grant|revoke <bloodline>";
                return null;
            }
            if (!KekkeiGenkai.Exists(code))
            {
                error = "Unknown bloodline '" + code + "'. Known: " + string.Join(", ", KekkeiGenkai.All.Select(((string Code, string Name) b) => b.Code));
                return null;
            }
            bool on = action == "grant";
            string bloodlineName = KekkeiGenkai.NameOf(code);
            return new Prepared
            {
                Summary = (on ? (bloodlineName + " bloodline granted") : (bloodlineName + " bloodline removed")),
                Run = (EntityPlayer e, IServerPlayer _) =>
                {
                    KekkeiGenkai.Set(e, code, on);
                    if (!on)
                    {
                        ITreeAttribute active = e.WatchedAttributes.GetTreeAttribute(AbilitySystem.ActiveAttrKey);
                        if (active != null)
                        {
                            foreach (NinjaAbility ability in AbilitySystem.Abilities.Where((NinjaAbility x) => x.Bloodline == code))
                            {
                                active.SetBool(ability.Code, value: false);
                            }
                            e.WatchedAttributes.MarkPathDirty(AbilitySystem.ActiveAttrKey);
                        }
                    }
                    List<string> known = KekkeiGenkai.GetKnown(e);
                    return "bloodlines now: " + ((known.Count == 0) ? "none" : string.Join(", ", known.Select(KekkeiGenkai.NameOf)));
                }
            };
        }

        /// <summary>Puts an online player in a genjutsu for testing, or frees them.</summary>
        private TextCommandResult OnGenjutsu(TextCommandCallingArgs args)
        {
            string name = Arg(args, 0);
            string effectName = Arg(args, 1)?.ToLowerInvariant();
            if (!Resolve(name, out var online, out var _, out var displayName))
            {
                return TextCommandResult.Error("No player named '" + name + "' has played on this server.");
            }
            if (online?.Entity == null)
            {
                return TextCommandResult.Error(displayName + " is offline. Genjutsu only works on an online player.");
            }
            GenjutsuSystem genjutsu = sapi.ModLoader.GetModSystem<GenjutsuSystem>();
            GenjutsuEffect effect;
            switch (effectName)
            {
                case "off":
                    genjutsu.AdminRelease(online.Entity);
                    return TextCommandResult.Success(displayName + ": freed from any genjutsu.");
                case "darkness":
                case "dark":
                    effect = GenjutsuEffect.Darkness;
                    break;
                case "terror":
                case "hellviewing":
                case Genjutsu.HellViewing:
                    effect = GenjutsuEffect.Terror;
                    break;
                case "dread":
                case "fright":
                case Genjutsu.Fright:
                    effect = GenjutsuEffect.Dread;
                    break;
                case "daze":
                    effect = GenjutsuEffect.Daze;
                    break;
                case "sleep":
                    effect = GenjutsuEffect.Sleep;
                    break;
                case "knockout":
                case "ko":
                    effect = GenjutsuEffect.KnockedOut;
                    break;
                default:
                    return TextCommandResult.Error("Usage: /shinobi genjutsu <player> darkness|terror|dread|daze|sleep|knockout [seconds] | off");
            }
            float seconds = 10f;
            string secondsArg = Arg(args, 2);
            if (!string.IsNullOrEmpty(secondsArg) && (!float.TryParse(secondsArg, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) || seconds <= 0f || seconds > 600f))
            {
                return TextCommandResult.Error("Seconds must be a number from 0.1 to 600.");
            }
            genjutsu.AdminApply(online.Entity, effect, seconds);
            sapi.Logger.Audit("[shinobiarts] {0} put {1} in genjutsu {2} for {3}s", CallerName(args), displayName, effectName, seconds);
            return TextCommandResult.Success($"{displayName}: caught in {effect switch
            {
                GenjutsuEffect.Dread => "Fright",
                GenjutsuEffect.Darkness => "Bringer-of-Darkness",
                GenjutsuEffect.Daze => "a daze",
                GenjutsuEffect.Sleep => "sleep",
                GenjutsuEffect.KnockedOut => "a knockout",
                _ => "Living Hell",
            }} for {seconds:0.#} s. Any jutsu key releases it (Kai); /shinobi genjutsu {displayName} off ends it.");
        }

        // Verticality 0.3.2's crawl can leave a walkspeed modifier and a saved IsCrawling flag behind;
        // on game 1.23 the crawl hitbox crashes canStandUp, and with that mod removed the slowdown stays.
        private TextCommandResult OnUnstick(TextCommandCallingArgs args)
        {
            string name = Arg(args, 0);
            if (!Resolve(name, out var online, out var _, out var displayName))
            {
                return TextCommandResult.Error("No player named '" + name + "' has played on this server.");
            }
            EntityPlayer e = online?.Entity;
            if (e == null)
            {
                return TextCommandResult.Error(displayName + " must be online.");
            }
            List<string> removed = new List<string>();
            List<string> kept = new List<string>();
            List<(string, string)> toRemove = new List<(string, string)>();
            foreach (KeyValuePair<string, EntityFloatStats> stat in e.Stats)
            {
                if (stat.Value?.ValuesByKey == null) continue;
                foreach (KeyValuePair<string, EntityStat<float>> mod in stat.Value.ValuesByKey)
                {
                    string key = mod.Key ?? "";
                    string k = key.ToLowerInvariant();
                    if (k.StartsWith("verticality") || k.StartsWith(ChakraSystem.ChannelName) || k.Contains("crawl"))
                    {
                        toRemove.Add((stat.Key, key));
                        removed.Add(stat.Key + "/" + key + " (" + mod.Value.Value.ToString("0.##") + ")");
                    }
                    else if (stat.Key == "walkspeed" || stat.Key == "jumpHeightMul")
                    {
                        kept.Add(stat.Key + "/" + key + " (" + mod.Value.Value.ToString("0.##") + ")");
                    }
                }
            }
            foreach ((string cat, string key) in toRemove)
            {
                e.Stats.Remove(cat, key);
            }
            foreach (string attr in new string[] { "Verticality:IsCrawling", "verticality:IsCrawling", "IsCrawling" })
            {
                if (e.WatchedAttributes.HasAttribute(attr))
                {
                    e.WatchedAttributes.RemoveAttribute(attr);
                    removed.Add("attribute " + attr);
                }
            }
            e.WatchedAttributes.MarkAllDirty();
            string msg = displayName + ": removed " + (removed.Count == 0 ? "nothing" : string.Join(", ", removed))
                + ". Other walk/jump modifiers left alone: " + (kept.Count == 0 ? "none" : string.Join(", ", kept))
                + ". Walk speed now x" + e.Stats.GetBlended("walkspeed").ToString("0.##") + ". Relog if movement still feels slow.";
            sapi.Logger.Notification("[shinobiarts] unstick by " + CallerName(args) + ": " + msg);
            return TextCommandResult.Success(msg);
        }

        /// <summary>No on/off given: toggle, which needs the player online to read their current state.</summary>
        /// <summary>Shows or sets <see cref="ShinobiConfig.FireJutsuIgnitesBlocks"/> and saves the config file.</summary>
        TextCommandResult OnFireJutsu(TextCommandCallingArgs args)
        {
            string state = Arg(args, 0)?.ToLowerInvariant();
            if (string.IsNullOrEmpty(state))
                return TextCommandResult.Success($"Fire jutsu setting blocks alight: {(Config.FireJutsuIgnitesBlocks ? "on" : "off")}. Use /shinobi firejutsu on|off.");
            if (state != "on" && state != "off")
                return TextCommandResult.Error("Say on or off: /shinobi firejutsu on");
            Config.FireJutsuIgnitesBlocks = state == "on";
            try { sapi.StoreModConfig(Config, ChakraSystem.ConfigFile); }
            catch (Exception ex) { sapi.Logger.Warning("[shinobiarts] Could not save {0}: {1}", ChakraSystem.ConfigFile, ex.Message); }
            sapi.Logger.Audit("[shinobiarts] {0} turned fire jutsu block ignition {1}", CallerName(args), state);
            return TextCommandResult.Success($"Fire jutsu now {(Config.FireJutsuIgnitesBlocks ? "set flammable blocks alight" : "leave blocks alone")}. Saved to {ChakraSystem.ConfigFile}.");
        }

        TextCommandResult OnTest(TextCommandCallingArgs args)
        {
            string name = Arg(args, 0);
            string state = Arg(args, 1)?.ToLowerInvariant();
            if (string.IsNullOrEmpty(state))
            {
                if (!Resolve(name, out var online, out _, out var display))
                    return TextCommandResult.Error($"No player named '{name}' has played on this server.");
                if (online?.Entity == null)
                    return TextCommandResult.Error($"{display} is offline. Say on or off: /shinobi test {display} on");
            }
            return OnEdit(args, "test");
        }

        /// <summary>Test mode on, off or toggled; switching it on also fills chakra and lifts the regen pause.</summary>
        private Prepared PrepTest(string[] op, out string error)
        {
            error = null;
            string state = At(op, 1);
            if (state != null && state != "on" && state != "off" && state != "toggle")
            {
                error = "Usage: /shinobi test <player> [on|off]";
                return null;
            }
            return new Prepared
            {
                Summary = ((state == "on") ? "test mode on (no chakra cost, hand seals, cooldowns or unlock requirements)" : ((state == "off") ? "test mode off" : "test mode toggled")),
                Run = (EntityPlayer e, IServerPlayer _) =>
                {
                    bool turnOn = state == "on" || (state != "off" && !TestMode.On(e));
                    e.WatchedAttributes.SetBool(TestMode.AttrKey, turnOn);
                    if (turnOn)
                    {
                        ITreeAttribute tree = Tree(e, ChakraSystem.AttrKey);
                        tree.SetFloat("current", tree.GetFloat("max", Config.ChakraStartingMax));
                        e.WatchedAttributes.MarkPathDirty(ChakraSystem.AttrKey);
                        chakra.ClearCombat(e);
                    }
                    return (!turnOn) ? "test mode OFF: normal rules again" : "test mode ON: free chakra, no hand seals, no cooldowns, every jutsu unlocked";
                }
            };
        }

        /// <summary>Ends stuck toggles, Transformation, clones, cooldowns and meditation, or resets the jutsu bar.</summary>
        private Prepared PrepClear(string[] op, out string error)
        {
            error = null;
            string option = At(op, 1);
            if (option == "hotbar")
            {
                return new Prepared
                {
                    Summary = "jutsu bar reset to the default layout",
                    OnlineOnly = true,
                    Run = (EntityPlayer e, IServerPlayer sp) =>
                    {
                        sapi.Network.GetChannel(ChakraSystem.ChannelName).SendPacket(new AdminHotbarResetPacket(), sp);
                        return "jutsu bar reset sent to their game";
                    }
                };
            }
            if (option != null)
            {
                error = "Usage: /shinobi clear <player> [hotbar]";
                return null;
            }
            return new Prepared
            {
                Summary = "active jutsu, Transformation, clones, cooldowns and meditation cleared",
                OnlineOnly = true,
                Run = (EntityPlayer e, IServerPlayer sp) =>
                {
                    IModLoader modLoader = sapi.ModLoader;
                    modLoader.GetModSystem<AbilitySystem>()?.AdminClear(sp);
                    modLoader.GetModSystem<ElementalJutsuSystem>()?.AdminClear(sp);
                    modLoader.GetModSystem<TaijutsuSystem>()?.AdminClear(sp);
                    modLoader.GetModSystem<AcademyJutsuSystem>()?.AdminClear(sp);
                    modLoader.GetModSystem<SummoningSystem>()?.Dismiss(sp.Entity, poof: true, null);
                    if (HengeSystem.IsDisguised(e))
                    {
                        modLoader.GetModSystem<HengeSystem>()?.ToggleOff(sp);
                    }
                    chakra.StopMeditating(e);
                    chakra.ClearCombat(e);
                    return "toggles off, Transformation ended, clones dismissed, Earth Shield dropped, cooldowns and regen pause cleared, meditation stopped";
                }
            };
        }

        // ================= info =================

        TextCommandResult OnInfo(TextCommandCallingArgs args)
        {
            string name = Arg(args, 0);
            if (!Resolve(name, out var online, out var uid, out var display))
                return TextCommandResult.Error($"No player named '{name}' has played on this server.");

            string mode = Arg(args, 1)?.ToLowerInvariant();
            if (mode == "perks") return TextCommandResult.Success(PerkList(online?.Entity));

            if (online?.Entity == null)
            {
                int n = queue.TryGetValue(uid, out var q) ? q.Ops.Count : 0;
                return TextCommandResult.Success($"{display} is offline, so their stats can't be read until they log in. {n} edit(s) queued for them (/shinobi queue {display}).");
            }

            var e = online.Entity;
            return TextCommandResult.Success(mode == "jutsu" ? JutsuReport(e, display) : Overview(e, display));
        }

        /// <summary>The default /shinobi info report: chakra, bloodlines, natures, skills, perks and what is active.</summary>
        private string Overview(EntityPlayer e, string display)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append($"=== {display} ===");
            if (TestMode.On(e))
            {
                sb.Append("\nTEST MODE ON (no chakra cost, seals, cooldowns or unlock requirements)");
            }
            float current = ChakraSystem.GetCurrent(e);
            float max = ChakraSystem.GetMax(e);
            sb.Append($"\nChakra: {Fmt(current)} / {Fmt(max)} (cap {Fmt(chakra.MaxCap(e))}), regen {Fmt(chakra.RegenRate(e, ChakraSystem.IsMeditating(e)))}/s");
            if (ChakraSystem.IsMeditating(e))
            {
                sb.Append(", meditating");
            }
            if (chakra.InCombat(e))
            {
                sb.Append(", regen PAUSED");
            }
            sb.Append($"\nMax health from training, perks and declined offers: +{Fmt(MaxHealthSystem.Shown(e))}");
            List<string> known = KekkeiGenkai.GetKnown(e);
            sb.Append($"\nBloodlines: {((known.Count == 0) ? "none" : string.Join(", ", known.Select(KekkeiGenkai.NameOf)))}");
            string first = NatureSystem.GetFirst(e);
            if (first == null)
            {
                sb.Append("\nNatures: none chosen yet");
            }
            else
            {
                sb.Append($"\nNatures: {KnownNames(e)} (first {NatureSystem.Get(first)?.Name ?? first}, slots {sapi.ModLoader.GetModSystem<NatureSystem>().AllowedCount(e)})");
                // Natures not known yet that the player has started attuning to while meditating.
                List<string> knownNatures = NatureSystem.GetKnown(e);
                List<string> attuning = (from n in NatureSystem.Natures
                                         where !knownNatures.Contains(n.Code) && NatureSystem.GetAttunement(e, n.Code) > 0f
                                         select n.Name + " " + Fmt(100f * NatureSystem.GetAttunement(e, n.Code) / Config.AttunementSecondsToLearn) + "%").ToList();
                if (attuning.Count > 0)
                {
                    sb.Append($"\nAttunement: {string.Join(", ", attuning)}");
                }
            }
            NinjaSkill[] allSkills = SkillSystem.Skills;
            foreach (NinjaSkill skill in allSkills)
            {
                sb.Append($"\n{skill.Name}: level {SkillSystem.GetLevel(e, skill.Code)}, {Fmt(SkillSystem.GetXp(e, skill.Code))} XP, {SkillSystem.GetPoints(e, skill.Code)} point(s)");
            }
            List<string> perks = (from p in RealPerks
                                  select (p: p, r: PerkSystem.GetRank(e, p.Code)) into x
                                  where x.r > 0
                                  select $"{x.p.Code} {x.r}/{x.p.MaxRank}").ToList();
            sb.Append($"\nPerks: {((perks.Count == 0) ? "none" : string.Join(", ", perks))}");
            List<string> active = new List<string>();
            ITreeAttribute activeTree = e.WatchedAttributes.GetTreeAttribute(AbilitySystem.ActiveAttrKey);
            if (activeTree != null)
            {
                foreach (KeyValuePair<string, IAttribute> entry in activeTree)
                {
                    if (activeTree.GetBool(entry.Key))
                    {
                        active.Add(AbilitySystem.Get(entry.Key)?.Name ?? entry.Key);
                    }
                }
            }
            if (HengeSystem.IsDisguised(e))
            {
                string creatureCode = HengeSystem.GetCreatureCode(e);
                active.Add("Transformation" + ((creatureCode != null) ? (" (" + creatureCode + ")") : ""));
            }
            int clones = sapi.ModLoader.GetModSystem<AcademyJutsuSystem>()?.CloneCount(e) ?? 0;
            if (clones > 0)
            {
                active.Add($"{clones} clone(s)");
            }
            if (ElementalJutsuSystem.HasShield(e))
            {
                active.Add("Earth Shield");
            }
            string readied = e.WatchedAttributes.GetString(TaijutsuSystem.ReadiedAttrKey, "");
            if (!string.IsNullOrEmpty(readied))
            {
                active.Add("readied " + readied);
            }
            sb.Append($"\nActive: {((active.Count == 0) ? "nothing" : string.Join(", ", active))}");
            return sb.ToString();
        }

        /// <summary>The /shinobi info &lt;player&gt; jutsu report: tier and points for every jutsu, with lock reasons.</summary>
        string JutsuReport(EntityPlayer e, string display)
        {
            var sb = new StringBuilder($"=== {display}: jutsu (code: tier, points / master) ===");
            var available = new HashSet<string>(ProficiencySystem.KnownJutsu(e).Select(j => j.Code));
            foreach (var j in ProficiencySystem.AllJutsu())
            {
                string tier = ProficiencySystem.TierNames[ProficiencySystem.GetTier(e, j.Code)];
                sb.Append($"\n{j.Code}: {tier}, {Fmt(ProficiencySystem.GetPoints(e, j.Code))} / {Fmt(ProficiencySystem.MasterPoints(j.Code))}");
                var ab = AbilitySystem.Get(j.Code);
                if (!available.Contains(j.Code)) sb.Append(" [nature not known]");
                else if (ab != null && !AbilitySystem.IsUnlocked(e, ab)) sb.Append($" [locked: {AbilitySystem.LockReason(e, ab)}]");
            }
            return sb.ToString();
        }

        /// <summary>All perk codes by skill, with the player's ranks when an entity is given.</summary>
        static string PerkList(Entity e)
        {
            var sb = new StringBuilder("Perk codes (code: name, max rank" + (e != null ? ", their rank" : "") + "):");
            foreach (var g in RealPerks.GroupBy(p => p.Skill))
            {
                sb.Append($"\n-- {SkillName(g.Key)} --");
                foreach (var p in g)
                    sb.Append($"\n{p.Code}: {p.Name}, {p.MaxRank}" + (e != null ? $", {PerkSystem.GetRank(e, p.Code)}" : ""));
            }
            return sb.ToString();
        }
    }
}
