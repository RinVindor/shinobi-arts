using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Chat commands for jutsu learning: the player's /jutsu command and the admin /shinobi learn, clan and secret subcommands.</summary>
    public static class LearningCommands
    {
        /// <summary>Server: register /jutsu and add the learning subcommands to /shinobi (skipped when /shinobi is missing).</summary>
        public static void Register(ICoreServerAPI api, JutsuLearning sys)
        {
            CommandArgumentParsers parsers = api.ChatCommands.Parsers;
            api.ChatCommands.Create("jutsu").WithDescription("Jutsu learning: offer | status | teach <player> <jutsu> | accept | decline | stop | abandon [jutsu] | write <jutsu> | approve|revoke <player> <jutsu> | check <jutsu>").RequiresPrivilege(Privilege.chat)
                .RequiresPlayer()
                .BeginSubCommand("offer")
                .WithDescription("Open the window for your pending jutsu offer (the Overview tab's Decide button does the same).")
                .HandleWith(a =>
                {
                    IServerPlayer player = a.Caller.Player as IServerPlayer;
                    if (JutsuLearning.GetOffer(player.Entity).Count == 0)
                    {
                        return TextCommandResult.Success("You have no pending offer.");
                    }
                    sys.SendOffer(player);
                    return TextCommandResult.Success();
                })
                .EndSubCommand()
                .BeginSubCommand("status")
                .WithDescription("Show what you are developing and studying.")
                .HandleWith(a => TextCommandResult.Success(Status(a.Caller.Player as IServerPlayer)))
                .EndSubCommand()
                .BeginSubCommand("teach")
                .WithDescription("Offer to teach a nearby player a jutsu you know: /jutsu teach <player> <jutsu>")
                .WithArgs(parsers.Word("player"), parsers.All("jutsu"))
                .HandleWith(a =>
                {
                    IServerPlayer teacher = a.Caller.Player as IServerPlayer;
                    IServerPlayer student = FindOnline(api, a[0] as string);
                    if (student == null)
                    {
                        return TextCommandResult.Error($"No online player named {a[0]}.");
                    }
                    string code = JutsuLearning.ResolveJutsu(a[1] as string);
                    if (code == null)
                    {
                        return TextCommandResult.Error($"Unknown jutsu '{a[1]}'.");
                    }
                    string error = sys.RequestLesson(teacher, student, code);
                    return (error == null) ? TextCommandResult.Success($"Asked {student.PlayerName} to learn {JutsuLearning.JutsuName(code)} from you.") : TextCommandResult.Error(error);
                })
                .EndSubCommand()
                .BeginSubCommand("accept")
                .WithDescription("Accept a teaching offer.")
                .HandleWith(a => Result(sys.AcceptLesson(a.Caller.Player as IServerPlayer), ""))
                .EndSubCommand()
                .BeginSubCommand("decline")
                .WithDescription("Decline a teaching offer.")
                .HandleWith(a => TextCommandResult.Success(sys.DeclineLesson(a.Caller.Player as IServerPlayer)))
                .EndSubCommand()
                .BeginSubCommand("stop")
                .WithDescription("End your lesson (as teacher or student). Progress is kept.")
                .HandleWith(a =>
                {
                    IServerPlayer player = a.Caller.Player as IServerPlayer;
                    return (!sys.StopLesson(player.PlayerUID, player.PlayerName + " ended the lesson. Progress is kept.")) ? TextCommandResult.Error("You are not in a lesson.") : TextCommandResult.Success();
                })
                .EndSubCommand()
                .BeginSubCommand("abandon")
                .WithDescription("Give up the jutsu you are learning from a teacher or a scroll (frees your study slot; its progress is lost), or /jutsu abandon <jutsu> to drop a jutsu you are developing from a level-up offer.")
                .WithArgs(api.ChatCommands.Parsers.OptionalAll("jutsu"))
                .HandleWith(a =>
                {
                    IServerPlayer sp = a.Caller.Player as IServerPlayer;
                    if (sp?.Entity == null) return TextCommandResult.Error("Run this in game.");
                    string query = a[0] as string;
                    if (!string.IsNullOrWhiteSpace(query))
                    {
                        string code = JutsuLearning.ResolveJutsu(query);
                        if (code == null) return TextCommandResult.Error($"Unknown jutsu '{query}'.");
                        if (sys.AbandonDev(sp, code)) return TextCommandResult.Success($"You stop developing {Name(code)}.");
                        if (JutsuLearning.StudySlot(sp.Entity) != code) return TextCommandResult.Error($"You are not learning {Name(code)}.");
                    }
                    string gone = sys.AbandonSlot(sp);
                    return gone == null ? TextCommandResult.Error("You are not learning a jutsu from a teacher or a scroll.") : TextCommandResult.Success($"You give up on {Name(gone)}. Your study slot is free.");
                })
                .EndSubCommand()
                .BeginSubCommand("write")
                .WithDescription("Write a jutsu you know on the blank technique scroll in your hand (needs an ink and quill).")
                .WithArgs(parsers.All("jutsu"))
                .HandleWith(a =>
                {
                    string code = JutsuLearning.ResolveJutsu(a[0] as string);
                    return (code == null) ? TextCommandResult.Error($"Unknown jutsu '{a[0]}'.") : Result(sys.WriteScroll(a.Caller.Player as IServerPlayer, code), "You wrote " + JutsuLearning.JutsuName(code) + " on the scroll.");
                })
                .EndSubCommand()
                .BeginSubCommand("approve")
                .WithDescription("Kage (or the discoverer): allow a player to learn a Forbidden jutsu.")
                .WithArgs(parsers.Word("player"), parsers.All("jutsu"))
                .HandleWith(a => Approve(api, sys, a, on: true))
                .EndSubCommand()
                .BeginSubCommand("revoke")
                .WithDescription("Kage (or the discoverer): take back an approval.")
                .WithArgs(parsers.Word("player"), parsers.All("jutsu"))
                .HandleWith(a => Approve(api, sys, a, on: false))
                .EndSubCommand()
                .BeginSubCommand("check")
                .WithDescription("What you need to learn a jutsu and who owns it.")
                .WithArgs(parsers.All("jutsu"))
                .HandleWith(a =>
                {
                    string code = JutsuLearning.ResolveJutsu(a[0] as string);
                    return (code == null) ? TextCommandResult.Error($"Unknown jutsu '{a[0]}'.") : TextCommandResult.Success(Check(sys, a.Caller.Player as IServerPlayer, code));
                })
                .EndSubCommand();
            IChatCommand shinobiCommand = api.ChatCommands.Get(ShinobiClass.ClassCode);
            if (shinobiCommand == null)
            {
                api.Logger.Warning("[shinobiarts] /shinobi command not found; /shinobi learn is unavailable.");
                return;
            }
            shinobiCommand.BeginSubCommand("learn").WithDescription("learn <player> teach|forget|offer|list|progress|lesson|witness|approve|unapprove|check ...").WithArgs(parsers.Word("player"), parsers.Word("op"), parsers.OptionalAll("args"))
                .HandleWith(a => Learn(api, sys, a))
                .EndSubCommand()
                .BeginSubCommand("clan")
                .WithDescription("clan <player> <clan|none> | clan list | clan info <clan>: set a player's heritage clan (clans come from config/shinobiarts-clans.json).")
                .WithArgs(parsers.Word("player"), parsers.OptionalWord("clan"))
                .HandleWith(a => ClanCommand(api, a))
                .EndSubCommand()
                .BeginSubCommand("scroll")
                .WithDescription("scroll <jutsu> | scroll blank [n]: give yourself a written technique scroll, or blank ones.")
                .RequiresPlayer()
                .WithArgs(parsers.All("jutsu"))
                .HandleWith(a => GiveScroll(api, sys, a))
                .EndSubCommand()
                .BeginSubCommand("secrets")
                .WithDescription("List Secret jutsu, who discovered them and who owns them.")
                .HandleWith(a => Secrets(sys))
                .EndSubCommand()
                .BeginSubCommand("secretowner")
                .WithDescription("secretowner <jutsu> <village name|none>: change which village owns a discovered Secret jutsu.")
                .WithArgs(parsers.Word("jutsu"), parsers.All("village"))
                .HandleWith(a =>
                {
                    string code = JutsuLearning.ResolveJutsu(a[0] as string);
                    if (((code == null) ? null : sys.SecretEntry(code)) == null)
                    {
                        return TextCommandResult.Error("That is not a discovered Secret jutsu (see /sa secrets).");
                    }
                    string villageName = (a[1] as string)?.Trim();
                    if (string.Equals(villageName, "none", StringComparison.OrdinalIgnoreCase))
                    {
                        sys.SetOwnerVillage(code, null);
                        return TextCommandResult.Success(JutsuLearning.JutsuName(code) + " has no owning village now.");
                    }
                    Village village = api.ModLoader.GetModSystem<VillageSystem>()?.GetVillageByName(villageName);
                    if (village == null)
                    {
                        return TextCommandResult.Error("No village named " + villageName + ".");
                    }
                    sys.SetOwnerVillage(code, village.Id);
                    return TextCommandResult.Success(JutsuLearning.JutsuName(code) + " is now a secret of " + village.Name + ".");
                })
                .EndSubCommand()
                .BeginSubCommand("secretreset")
                .WithDescription("secretreset <jutsu>: forget who discovered a Secret jutsu so it can be discovered again (players keep it).")
                .WithArgs(parsers.All("jutsu"))
                .HandleWith(a =>
                {
                    string code = JutsuLearning.ResolveJutsu(a[0] as string);
                    return (code == null || !sys.ResetSecret(code)) ? TextCommandResult.Error("That is not a discovered Secret jutsu.") : TextCommandResult.Success(JutsuLearning.JutsuName(code) + " is back in the discovery pool.");
                })
                .EndSubCommand()
                .BeginSubCommand("learnspeed")
                .WithDescription("learnspeed <x>: multiply lesson, scroll and witnessing speed (1 = normal). Saved in shinobiarts-learning.json.")
                .WithArgs(parsers.Float("x"))
                .HandleWith(a =>
                {
                    sys.Config.StudySpeedMultiplier = Math.Max(0.01f, (float)a[0]);
                    sys.SaveConfig();
                    return TextCommandResult.Success($"Study speed x{sys.Config.StudySpeedMultiplier:0.##}.");
                })
                .EndSubCommand()
                .BeginSubCommand("lessons")
                .WithDescription("List running lessons.")
                .HandleWith(a =>
                {
                    List<string> lines = sys.LessonLines().ToList();
                    return TextCommandResult.Success((lines.Count == 0) ? "No lessons running." : string.Join("\n", lines));
                })
                .EndSubCommand();
        }

        static TextCommandResult Result(string err, string ok) => err != null ? TextCommandResult.Error(err) : TextCommandResult.Success(ok);

        static IServerPlayer FindOnline(ICoreServerAPI api, string name)
            => api.World.AllOnlinePlayers.FirstOrDefault(x => string.Equals(x.PlayerName, name?.Trim(), StringComparison.OrdinalIgnoreCase)) as IServerPlayer;

        static string Name(string code) => JutsuLearning.JutsuName(code);

        /// <summary>What the player is developing, studying, learning in a lesson or teaching, one line each.</summary>
        private static string Status(IServerPlayer sp)
        {
            EntityPlayer entity = sp?.Entity;
            if (entity == null)
            {
                return "Run this in game.";
            }
            StringBuilder sb = new StringBuilder();
            var devs = JutsuLearning.GetDevelopmentPoints(entity);
            sb.Append(devs.Count == 0 ? "You are not developing a jutsu from a level-up offer." : "Developing (level-up offers): " + string.Join(", ", devs.Select(d => $"{Name(d.Code)} {d.Got:0}/{d.Need:0} points")) + ".");
            string slot = JutsuLearning.StudySlot(entity);
            sb.Append(slot == null ? "\nStudy slot (teacher or scroll): free." : $"\nStudy slot: {Name(slot)} from {(JutsuLearning.StudySlotSource(entity) == "scroll" ? "a scroll (meditate to absorb it)" : "a teacher")}, {JutsuLearning.StudyProgress(entity, slot) * 100f:0}% (/jutsu abandon gives it up).");
            List<string> offer = JutsuLearning.GetOffer(entity);
            if (offer.Count > 0)
            {
                StringBuilder target = sb;
                StringBuilder.AppendInterpolatedStringHandler line = new StringBuilder.AppendInterpolatedStringHandler(32, 1, target);
                line.AppendLiteral("\nPending offer: ");
                line.AppendFormatted(string.Join(", ", offer.Select(Name)));
                line.AppendLiteral(" (/jutsu offer).");
                target.Append(ref line);
            }
            foreach (var study in JutsuLearning.GetStudies(entity))
            {
                string studyCode = study.Code;
                if (studyCode == slot) continue;
                float progress = study.Progress;
                StringBuilder target = sb;
                StringBuilder.AppendInterpolatedStringHandler line = new StringBuilder.AppendInterpolatedStringHandler(14, 3, target);
                line.AppendLiteral("\nStudying ");
                line.AppendFormatted(Name(studyCode));
                line.AppendLiteral(": ");
                line.AppendFormatted(progress * 100f, "0");
                line.AppendLiteral("%");
                line.AppendFormatted(JutsuLearning.CanSelfStudy(entity, studyCode) ? " (working it out from XP)" : "");
                line.AppendLiteral(".");
                target.Append(ref line);
            }
            if (JutsuLearning.LibraryStudyCode(entity) is string libCode)
            {
                sb.Append("\nLibrary study: " + Name(libCode) + " (meditate at the library; /jutsu library stop ends it).");
            }
            string lessonCode = JutsuLearning.LessonCode(entity);
            if (lessonCode != null)
            {
                StringBuilder target = sb;
                StringBuilder.AppendInterpolatedStringHandler line = new StringBuilder.AppendInterpolatedStringHandler(32, 2, target);
                line.AppendLiteral("\nIn a lesson: ");
                line.AppendFormatted(JutsuLearning.LessonWith(entity));
                line.AppendLiteral(" is teaching you ");
                line.AppendFormatted(Name(lessonCode));
                line.AppendLiteral(".");
                target.Append(ref line);
            }
            string teachingCode = JutsuLearning.TeachingCode(entity);
            if (teachingCode != null)
            {
                StringBuilder target = sb;
                StringBuilder.AppendInterpolatedStringHandler line = new StringBuilder.AppendInterpolatedStringHandler(20, 2, target);
                line.AppendLiteral("\nYou are teaching ");
                line.AppendFormatted(JutsuLearning.TeachingWho(entity));
                line.AppendLiteral(" ");
                line.AppendFormatted(Name(teachingCode));
                line.AppendLiteral(".");
                target.Append(ref line);
            }
            return sb.ToString();
        }

        /// <summary>/jutsu check: the jutsu's category and owner, and what this player still needs to learn it.</summary>
        static string Check(JutsuLearning sys, IServerPlayer sp, string code)
        {
            var e = sp.Entity;
            var info = JutsuCatalog.Get(code);
            var cat = JutsuCategories.Get(code);
            var sb = new StringBuilder($"{info?.DisplayName ?? code} [{code}]: {info?.RankLabel}, {JutsuCategories.Label(cat)}");
            var ab = AbilitySystem.Get(code);
            if (ab?.Clan != null) sb.Append($", {ClanHooks.NameOf(ab.Clan)} clan technique");
            if (ab?.Bloodline != null) sb.Append($", needs {KekkeiGenkai.NameOf(ab.Bloodline)}");
            sb.Append($"\nOwner: {sys.OwnerLabel(code)}");
            if (JutsuLearning.Knows(e, code))
            {
                sb.Append($"\n{sp.PlayerName} knows it.");
                if (cat != JutsuCategory.Basic) sb.Append($" Can pass it on: {sys.TeacherBlock(sp, code) ?? "yes"}");
            }
            else
            {
                sb.Append($"\nRequirements: {sys.RequirementBlock(e, code) ?? "met"}");
                sb.Append($"\nMay be taught: {sys.OwnerBlock(sp, code, false) ?? "yes"}");
                sb.Append($"\nScroll: {sys.ScrollReadBlock(sp, code) ?? "can study one"}");
                sb.Append("\nWitnessing: " + (cat >= JutsuCategory.Secret && !ClanHooks.CanWitnessSecret(e, code)
                    ? "Secret jutsu can't be learned by watching"
                    : $"{JutsuLearning.Sightings(e, code)}/{sys.Config.WitnessSightings} sightings{(JutsuLearning.CanSelfStudy(e, code) ? ", self-study open" : "")}"));
                sb.Append($"\nProgress: {JutsuLearning.StudyProgress(e, code) * 100:0}%");
                if (cat == JutsuCategory.Forbidden) sb.Append($"\nApproved: {(sys.IsApproved(sp.PlayerUID, code) ? "yes" : "no")}");
            }
            return sb.ToString();
        }

        /// <summary>/jutsu approve and revoke: allow or stop a player learning a Forbidden jutsu (the target may be offline).</summary>
        static TextCommandResult Approve(ICoreServerAPI api, JutsuLearning sys, TextCommandCallingArgs a, bool on)
        {
            var sp = a.Caller.Player as IServerPlayer;
            var target = FindOnline(api, a[0] as string);
            string code = JutsuLearning.ResolveJutsu(a[1] as string);
            if (code == null) return TextCommandResult.Error($"Unknown jutsu '{a[1]}'.");
            if (JutsuCategories.Get(code) != JutsuCategory.Forbidden) return TextCommandResult.Error($"{Name(code)} is not Forbidden; it needs no approval.");
            if (!sys.MayApprove(sp, code)) return TextCommandResult.Error("Only the Kage of the village that owns it (or its discoverer, if no village does) can approve students.");
            string uid = target?.PlayerUID ?? api.PlayerData.GetPlayerDataByLastKnownName(a[0] as string)?.PlayerUID;
            if (uid == null) return TextCommandResult.Error($"No player named {a[0]}.");
            sys.SetApproved(uid, code, on);
            target?.SendMessage(GlobalConstants.GeneralChatGroup, on ? $"{sp.PlayerName} approved you to learn {Name(code)}." : $"{sp.PlayerName} withdrew your approval for {Name(code)}.", EnumChatType.Notification);
            return TextCommandResult.Success(on ? $"{a[0]} may now learn {Name(code)}." : $"{a[0]} may no longer learn {Name(code)}.");
        }

        /// <summary>/shinobi scroll: give the caller a written scroll of a jutsu, or "blank [n]" blank scrolls (default 4, at most 64).</summary>
        static TextCommandResult GiveScroll(ICoreServerAPI api, JutsuLearning sys, TextCommandCallingArgs a)
        {
            var sp = a.Caller.Player as IServerPlayer;
            string arg = (a[0] as string)?.Trim() ?? "";
            ItemStack stack;
            if (arg.StartsWith("blank", StringComparison.OrdinalIgnoreCase))
            {
                int n = int.TryParse(arg.Substring(5).Trim(), out int k) ? Math.Clamp(k, 1, 64) : 4;
                stack = new ItemStack(api.World.GetItem(new AssetLocation("shinobiarts", JutsuLearning.BlankScroll)), n);
            }
            else
            {
                string code = JutsuLearning.ResolveJutsu(arg);
                if (code == null) return TextCommandResult.Error($"Unknown jutsu '{arg}'.");
                stack = new ItemStack(api.World.GetItem(new AssetLocation("shinobiarts", JutsuLearning.WrittenScroll)));
                sys.StampScroll(stack, code, sp.PlayerName + " (admin)", null);
            }
            if (!sp.InventoryManager.TryGiveItemstack(stack, true)) api.World.SpawnItemEntity(stack, sp.Entity.Pos.XYZ);
            return TextCommandResult.Success("Scroll given.");
        }

        /// <summary>/shinobi learn &lt;player&gt; &lt;op&gt; [args]: admin tools to teach, forget, offer and simulate learning for an online player.</summary>
        private static TextCommandResult Learn(ICoreServerAPI api, JutsuLearning sys, TextCommandCallingArgs a)
        {
            string playerName = a[0] as string;
            string op = (a[1] as string)?.ToLowerInvariant();
            // Read the optional "args" parser directly: ArgCount is -1 whenever an All parser is present.
            string rest = (a[2] as string)?.Trim();
            if (rest == "")
            {
                rest = null;
            }
            IServerPlayer target = FindOnline(api, playerName);
            if (target?.Entity == null)
            {
                return TextCommandResult.Error("No online player named " + playerName + ".");
            }
            EntityPlayer entity = target.Entity;
            switch (op)
            {
                case "list":
                    {
                        List<string> known = JutsuLearning.GetKnown(entity);
                        return TextCommandResult.Success($"{target.PlayerName} knows {known.Count}: {((known.Count == 0) ? "none" : string.Join(", ", known.Select(Name)))}\nClan: {ClanHooks.NameOf(ClanHooks.GetClan(entity))}\n" + Status(target));
                    }
                case "offer":
                    {
                        string skill = ((rest == null) ? null : SkillSystem.Skills.FirstOrDefault(s => s.Code == rest.ToLowerInvariant())?.Code);
                        if (rest != null && skill == null)
                        {
                            return TextCommandResult.Error("Skill must be " + string.Join(", ", SkillSystem.Skills.Select(s => s.Code)) + ".");
                        }
                        if (!sys.TryOffer(target, skill, force: true))
                        {
                            return TextCommandResult.Error("Nothing left in the pool for them (check level, natures and Secret jutsu already discovered).");
                        }
                        return TextCommandResult.Success("Sent " + target.PlayerName + " an offer.");
                    }
                case "teach":
                case "forget":
                    {
                        string code = JutsuLearning.ResolveJutsu(rest);
                        if (code == null)
                        {
                            return TextCommandResult.Error(rest == null ? "Name a jutsu (code or name; see /sa info <player> jutsu)." : $"Unknown jutsu '{rest}' (code or name; see /sa info <player> jutsu).");
                        }
                        if (op == "teach")
                        {
                            sys.Learn(target, code, announce: false);
                            return TextCommandResult.Success(target.PlayerName + " learned " + Name(code) + ".");
                        }
                        sys.Forget(target, code);
                        return TextCommandResult.Success(target.PlayerName + " forgot " + Name(code) + ".");
                    }
                case "progress":
                    {
                        string code = JutsuPart(1, out var values);
                        if (code == null || values.Length < 1)
                        {
                            return TextCommandResult.Error("learn <player> progress <jutsu> <0-100>");
                        }
                        sys.SetStudyProgress(target, code, values[0] / 100f);
                        return TextCommandResult.Success($"{target.PlayerName}: {Name(code)} at {Math.Clamp(values[0], 0f, 100f):0}%{((values[0] >= 100f) ? " (learned)" : "")}.");
                    }
                case "lesson":
                    {
                        string code = JutsuPart(2, out var values);
                        if (code == null || values.Length < 1)
                        {
                            return TextCommandResult.Error("learn <player> lesson <jutsu> <minutes> [teacher rank 0-5]");
                        }
                        string blocked = sys.RequirementBlock(entity, code);
                        if (blocked != null)
                        {
                            return TextCommandResult.Error(blocked);
                        }
                        int teacherTier = ((values.Length > 1) ? ((int)values[1]) : 0);
                        return TextCommandResult.Success(sys.SimulateLesson(target, code, values[0], teacherTier) ? (target.PlayerName + " learned " + Name(code) + ".") : $"{target.PlayerName}: {Name(code)} at {JutsuLearning.StudyProgress(entity, code) * 100f:0}%.");
                    }
                case "witness":
                    {
                        string code = JutsuPart(1, out var values);
                        if (code == null)
                        {
                            return TextCommandResult.Error("learn <player> witness <jutsu> [sightings]");
                        }
                        string blocked = sys.RequirementBlock(entity, code);
                        if (blocked != null)
                        {
                            return TextCommandResult.Error(blocked);
                        }
                        int sightings = ((values.Length != 0) ? Math.Max(1, (int)values[0]) : sys.Config.WitnessSightings);
                        sys.AddSighting(target, code, sightings);
                        return TextCommandResult.Success($"{target.PlayerName}: {JutsuLearning.Sightings(entity, code)}/{sys.Config.WitnessSightings} sightings of {Name(code)}{(JutsuLearning.CanSelfStudy(entity, code) ? ", self-study open" : "")}.");
                    }
                case "approve":
                case "unapprove":
                    {
                        string code = JutsuLearning.ResolveJutsu(rest);
                        if (code == null)
                        {
                            return TextCommandResult.Error("learn <player> " + op + " <jutsu>");
                        }
                        sys.SetApproved(target.PlayerUID, code, op == "approve");
                        return TextCommandResult.Success($"{target.PlayerName} {((op == "approve") ? "may" : "may no longer")} learn {Name(code)}.");
                    }
                case "check":
                    {
                        string code = JutsuLearning.ResolveJutsu(rest);
                        if (code == null)
                        {
                            return TextCommandResult.Error("learn <player> check <jutsu>");
                        }
                        return TextCommandResult.Success(Check(sys, target, code));
                    }
                default:
                    return TextCommandResult.Error("learn <player> teach|forget|offer|list|progress|lesson|witness|approve|unapprove|check ...");
            }
            // Splits the arguments into a jutsu name and up to `numbers` trailing numbers (taken from the end),
            // so jutsu names with spaces still work.
            string JutsuPart(int numbers, out float[] reference)
            {
                List<string> words = (rest ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
                List<float> values = new List<float>();
                while (values.Count < numbers && words.Count > 1)
                {
                    if (!float.TryParse(words[words.Count - 1], NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                    {
                        break;
                    }
                    values.Insert(0, number);
                    words.RemoveAt(words.Count - 1);
                }
                reference = values.ToArray();
                return JutsuLearning.ResolveJutsu(string.Join(" ", words));
            }
        }

        /// <summary>/shinobi secrets: every Secret jutsu with its discoverer, knowers, owner and scrolls written.</summary>
        static TextCommandResult Secrets(JutsuLearning sys)
        {
            var secrets = JutsuCatalog.All.Where(j => j.Code != null && JutsuCategories.IsSecret(j.Code)).Select(j => j.Code).Distinct().ToList();
            if (secrets.Count == 0) return TextCommandResult.Success("No Secret jutsu (check shinobiarts-jutsu-categories.json).");
            var sb = new StringBuilder("Secret jutsu:");
            foreach (var c in secrets)
            {
                var s = sys.SecretEntry(c);
                sb.Append($"\n{Name(c)} [{c}, {JutsuCategories.Get(c)}]: ");
                sb.Append(s == null ? "undiscovered"
                    : $"{s.DiscovererName} on {s.DiscoveredUtc:yyyy-MM-dd}{(s.Grandfathered ? " (kept from before 0.45)" : "")}, known by {s.KnowerUids.Count}, {sys.OwnerLabel(c)}{(s.ScrollsWritten > 0 ? $", {s.ScrollsWritten} scroll(s) written" : "")}");
            }
            return TextCommandResult.Success(sb.ToString());
        }

        /// <summary>/shinobi clan: list, info, or set a heritage clan (clans come from the clan registry).</summary>
        private static TextCommandResult ClanCommand(ICoreServerAPI api, TextCommandCallingArgs a)
        {
            string first = (a[0] as string)?.Trim();
            string second = (a[1] as string)?.Trim().ToLowerInvariant();
            if (string.Equals(first, "list", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(second))
            {
                StringBuilder sb = new StringBuilder("Heritage clans (config/shinobiarts-clans.json):");
                foreach (ClanDef c in ClanRegistry.All)
                {
                    int jutsu = AbilitySystem.Abilities.Count(x => ClanHooks.ClanOfJutsu(x.Code) == c.Code);
                    sb.Append($"\n{c.Code}: {c.Name} ({c.Village ?? "?"}), {jutsu} jutsu, granted by {c.GrantedBy ?? "admin"}");
                    if (c.Bloodlines.Length > 0) sb.Append(", joining gives " + string.Join(", ", c.Bloodlines.Select(KekkeiGenkai.NameOf)));
                    if (c.Doujutsu.Length > 0) sb.Append(", holders of " + string.Join(", ", c.Doujutsu.Select(KekkeiGenkai.NameOf)) + " count as members");
                }
                return TextCommandResult.Success(sb.ToString());
            }
            if (string.Equals(first, "info", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(second))
            {
                ClanDef c = ClanRegistry.Get(second);
                if (c == null) return TextCommandResult.Error($"No clan '{second}'. Try /shinobi clan list.");
                var codes = AbilitySystem.Abilities.Where(x => ClanHooks.ClanOfJutsu(x.Code) == c.Code).ToList();
                string names = codes.Count == 0 ? "none yet" : string.Join(", ", codes.Select(x => $"{JutsuCatalog.Get(x.Code)?.Romaji ?? x.Code} ({SkillName(x.Skill)} {x.UnlockLevel})"));
                return TextCommandResult.Success($"{c.Name} ({c.Code}), {c.Village ?? "no village"}. {c.Description}\nJoining gives: {(c.Bloodlines.Length == 0 ? "no bloodline" : string.Join(", ", c.Bloodlines.Select(KekkeiGenkai.NameOf)))}.\nClan jutsu: {names}");
            }
            if (string.IsNullOrEmpty(second))
            {
                return TextCommandResult.Error("Usage: /shinobi clan <player> <clan|none>, /shinobi clan list, /shinobi clan info <clan>.");
            }
            IServerPlayer target = FindOnline(api, first);
            if (target == null)
            {
                return TextCommandResult.Error($"No online player named {first}.");
            }
            string clan = second;
            if (clan == "none" || clan == "clear" || clan == "clanless")
            {
                clan = null;
            }
            ClanDef def = ClanRegistry.Get(clan);
            if (clan != null && def == null)
            {
                return TextCommandResult.Error($"No clan '{clan}'. Clans: {string.Join(", ", ClanRegistry.All.Select(c => c.Code))}, or none.");
            }
            ClanHooks.SetClan(target.Entity, clan);
            // Switch off any active clan technique the player no longer qualifies for.
            ITreeAttribute active = target.Entity.WatchedAttributes.GetTreeAttribute(AbilitySystem.ActiveAttrKey);
            if (active != null)
            {
                foreach (NinjaAbility ability in AbilitySystem.Abilities.Where(x => x.Clan != null && !ClanHooks.InClan(target.Entity, x.Clan)))
                {
                    active.SetBool(ability.Code, value: false);
                }
            }
            target.Entity.WatchedAttributes.MarkPathDirty(AbilitySystem.ActiveAttrKey);
            var granted = new List<string>();
            foreach (string b in def?.Bloodlines ?? Array.Empty<string>())
            {
                if (!KekkeiGenkai.GetKnown(target.Entity).Contains(b))
                {
                    KekkeiGenkai.Set(target.Entity, b, on: true);
                    granted.Add(KekkeiGenkai.NameOf(b));
                }
            }
            string grantedNote = granted.Count > 0 ? " " + string.Join(", ", granted) + " bloodline granted too." : "";
            return TextCommandResult.Success($"{target.PlayerName}'s clan is now {ClanHooks.NameOf(clan)}.{grantedNote}");
        }

        private static string SkillName(string code) => SkillSystem.Skills.FirstOrDefault(s => s.Code == code)?.Name ?? code;
    }
}
