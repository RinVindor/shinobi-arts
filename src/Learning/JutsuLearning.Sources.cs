using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// More ways to learn jutsu, on top of lessons, technique scrolls and witnessing:
    ///
    /// * Academy instructors: the Kage (or an Advisor) appoints village members as instructors
    ///   (/jutsu instructor add). Instructors and the Kage can teach several students at once, teach faster
    ///   inside their own village, and may pass on the village's Secret jutsu even when TeachingKageOnly is on.
    /// * /jutsu ask: a student asks someone to teach them; the teacher gets a ready-made /jutsu teach line.
    /// * Libraries: members donate written technique scrolls to their village library or their clan library
    ///   (/jutsu library donate). Any member who meets the requirements studies them by meditating at the
    ///   library (inside the village, or near the spot set with /jutsu library place). Library scrolls are
    ///   never used up. Secret jutsu only go to the library of the village (or clan) that owns them.
    ///   Libraries are storage. A member who meets the requirements borrows the physical scroll
    ///   (/jutsu library borrow); reading it destroys it, like any scroll.
    /// * Ancient scrolls: "techniquescroll-sealed" turns up in ruin loot vessels and treasure hunter
    ///   trades. Breaking the seal (right-click) turns it into a written scroll of a random Open jutsu,
    ///   weighted by rank and towards jutsu the opener can learn.
    ///
    /// Save data lives in the jutsu registry (Libraries, LibrarySpots, Instructors).
    /// Player attribute keys (in "shinobiarts:learning"): libstudy (jutsu code), libkey (library key).
    /// </summary>
    public partial class JutsuLearning
    {
        public const string SealedScroll = "techniquescroll-sealed";

        VillageSystem Villages
        {
            get { try { return sapi?.ModLoader.GetModSystem<VillageSystem>(); } catch { return null; } }
        }

        Village VillageOfPlayer(string uid)
        {
            try { return Villages?.GetVillageOf(uid); } catch { return null; }
        }

        // ================= Academy instructors =================

        List<string> InstructorList(int villageId, bool create = false)
        {
            string k = villageId.ToString();
            if (registry.Instructors.TryGetValue(k, out var l)) return l;
            if (!create) return null;
            return registry.Instructors[k] = new List<string>();
        }

        public bool IsInstructor(int villageId, string uid) => InstructorList(villageId)?.Contains(uid) == true;

        /// <summary>Instructor (or Kage) of the village this player belongs to.</summary>
        bool TeachesForVillage(string uid, out Village v)
        {
            v = VillageOfPlayer(uid);
            return v != null && (v.LeaderUid == uid || IsInstructor(v.Id, uid));
        }

        int MaxStudents(string teacherUid) => TeachesForVillage(teacherUid, out _) ? Config.InstructorMaxStudents : 1;

        string TeacherFullBlock(IServerPlayer teacher)
        {
            int count = lessons.Values.Count(l => l.TeacherUid == teacher.PlayerUID);
            int max = MaxStudents(teacher.PlayerUID);
            if (count < max) return null;
            return max == 1 ? "You are already teaching someone (/jutsu stop ends it)."
                : $"You are already teaching {count} students, the most at once (/jutsu stop ends your lessons).";
        }

        /// <summary>Lesson speed factor for an instructor or Kage standing inside their own village.</summary>
        float InstructorBonus(Entity teacher)
        {
            if (teacher is not EntityPlayer ep || sapi == null) return 1f;
            if (!TeachesForVillage(ep.PlayerUID, out var v)) return 1f;
            return v.Contains(ep.Pos.X, ep.Pos.Z) ? 1f + Config.InstructorVillageSpeed : 1f;
        }

        /// <summary>Teacher side "teaching"/"teachingcode" attributes, rebuilt from the running lessons.</summary>
        void RefreshTeacherAttrs(string teacherUid)
        {
            var e = (sapi.World.PlayerByUid(teacherUid) as IServerPlayer)?.Entity;
            if (e == null) return;
            var mine = lessons.Values.Where(l => l.TeacherUid == teacherUid).ToList();
            var t = EnsureTree(e);
            if (mine.Count == 0) { t.RemoveAttribute("teaching"); t.RemoveAttribute("teachingcode"); }
            else
            {
                t.SetString("teaching", string.Join(", ", mine.Select(l => sapi.World.PlayerByUid(l.StudentUid)?.PlayerName ?? "?")));
                t.SetString("teachingcode", mine[0].Code);
            }
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        public string SetInstructor(IServerPlayer by, string name, bool on, bool admin = false)
        {
            var v = VillageOfPlayer(by.PlayerUID);
            if (v == null) return "You are not in a hidden village.";
            if (!admin && v.LeaderUid != by.PlayerUID && !v.IsOfficer(by.PlayerUID)) return "Only the Kage or an Advisor can appoint instructors.";
            var m = v.Members.FirstOrDefault(kv => string.Equals(kv.Value.Name, name, StringComparison.OrdinalIgnoreCase));
            if (m.Key == null) return $"{name} is not a member of {v.Name}.";
            return SetInstructorUid(v, m.Key, m.Value.Name, on);
        }

        string SetInstructorUid(Village v, string uid, string name, bool on)
        {
            var list = InstructorList(v.Id, create: true);
            if (on == list.Contains(uid)) return on ? $"{name} is already an instructor." : $"{name} is not an instructor.";
            if (on) list.Add(uid); else list.Remove(uid);
            if (list.Count == 0) registry.Instructors.Remove(v.Id.ToString());
            Save();
            (sapi.World.PlayerByUid(uid) as IServerPlayer)?.SendMessage(GlobalConstants.GeneralChatGroup,
                on ? $"You are now an Academy instructor of {v.Name}. You can teach up to {Config.InstructorMaxStudents} students at once, faster inside the village."
                   : $"You are no longer an Academy instructor of {v.Name}.", EnumChatType.Notification);
            return null;
        }

        public string InstructorLines(Village v)
        {
            var list = InstructorList(v.Id);
            var names = (list ?? new List<string>()).Select(u => v.Members.TryGetValue(u, out var m) ? m.Name : null).Where(n => n != null).ToList();
            return names.Count == 0 ? $"{v.Name} has no Academy instructors yet (the Kage teaches as one: up to {Config.InstructorMaxStudents} students)."
                : $"Academy instructors of {v.Name}: {string.Join(", ", names)}. The Kage ({v.LeaderName}) teaches as one too.";
        }

        // ================= Asking to be taught =================

        public string AskLesson(IServerPlayer student, IServerPlayer teacher, string code)
        {
            if (teacher.PlayerUID == student.PlayerUID) return "You can't ask yourself.";
            if (RequirementBlock(student.Entity, code) is string rb) return rb;
            if (OwnerBlock(student, code, asTeacher: false) is string ob) return ob;
            if (!KnownSet(teacher.Entity).Contains(code)) return $"{teacher.PlayerName} doesn't know {NameOf(code)}.";
            Note(teacher, "ask/" + student.PlayerUID,
                $"{student.PlayerName} asks you to teach them {NameOf(code)}. To agree, type: /jutsu teach {student.PlayerName} {code}", 10000);
            return null;
        }

        // ================= Libraries =================

        public static string VillageLibKey(int villageId) => "village:" + villageId;
        public static string ClanLibKey(string clan) => "clan:" + clan;

        /// <summary>The library key a player means: their village's, or with "clan" their clan's. Error text when they have none.</summary>
        public string LibKeyFor(IServerPlayer sp, bool clan, out string label)
        {
            label = null;
            if (clan)
            {
                string c = ClanHooks.GetClan(sp.Entity);
                if (c == null) { label = "You belong to no clan."; return null; }
                label = $"the {ClanHooks.NameOf(c)} clan library";
                return ClanLibKey(c);
            }
            var v = VillageOfPlayer(sp.PlayerUID);
            if (v == null) { label = "You are not in a hidden village (clan members can use /jutsu library clan)."; return null; }
            label = $"the library of {v.Name}";
            return VillageLibKey(v.Id);
        }

        List<LibraryScroll> Shelf(string key, bool create = false)
        {
            if (registry.Libraries.TryGetValue(key, out var l)) return l;
            if (!create) return null;
            return registry.Libraries[key] = new List<LibraryScroll>();
        }

        public IReadOnlyList<LibraryScroll> LibraryContents(string key) => Shelf(key) ?? new List<LibraryScroll>();
        public IReadOnlyDictionary<string, List<LibraryScroll>> AllLibraries => registry.Libraries;

        public string LibraryName(string key)
        {
            if (key.StartsWith("clan:")) return $"the {ClanHooks.NameOf(key.Substring(5))} clan library";
            if (key.StartsWith("village:") && int.TryParse(key.Substring(8), out int id))
            {
                Village v = null;
                try { v = Villages?.GetVillageById(id); } catch { }
                return v != null ? $"the library of {v.Name}" : $"a library of a village that is gone (#{id})";
            }
            return key;
        }

        /// <summary>Whether this Secret/Forbidden jutsu may be kept in that library.</summary>
        string LibraryOwnerBlock(string key, string code)
        {
            if (!JutsuCategories.IsSecret(code)) return null;
            var entry = SecretEntry(code);
            if (entry == null) return null;
            if (key.StartsWith("clan:"))
                return entry.OwnerClan == key.Substring(5) ? null : $"{NameOf(code)} is a secret that doesn't belong to this clan; it can't go on its shelves.";
            var v = OwnerVillage(code);
            if (v != null && VillageLibKey(v.Id) == key) return null;
            if (v == null && entry.OwnerClan == null) return null; // nobody owns it any more
            return $"{NameOf(code)} is a secret of {(v != null ? v.Name : "the " + ClanHooks.NameOf(entry.OwnerClan) + " clan")}; it can only be kept in its owner's library.";
        }

        public string Donate(IServerPlayer sp, bool clan)
        {
            if (!Config.LibrariesEnabled) return "Libraries are switched off on this server.";
            string key = LibKeyFor(sp, clan, out string label);
            if (key == null) return label;
            if (!clan && Config.LibraryDepositRank == "officer")
            {
                var v = VillageOfPlayer(sp.PlayerUID);
                if (v.LeaderUid != sp.PlayerUID && !v.IsOfficer(sp.PlayerUID)) return "Only the Kage and Advisors may add scrolls to the village library.";
            }
            var slot = sp.Entity.RightHandItemSlot;
            var stack = slot?.Itemstack;
            if (stack?.Collectible?.Code?.Domain != "shinobiarts" || stack.Collectible.Code.Path != WrittenScroll)
                return "Hold a written technique scroll in your hand to donate it.";
            string code = stack.Attributes.GetString("jutsu");
            if (code == null || JutsuCatalog.Get(code) == null) return "This scroll is unreadable.";
            if (LibraryOwnerBlock(key, code) is string ob) return ob;
            var shelf = Shelf(key, create: true);
            if (shelf.Any(x => x.Code == code)) return $"{Cap(label)} already has {NameOf(code)}. Keep your scroll.";
            shelf.Add(new LibraryScroll
            {
                Code = code,
                Author = stack.Attributes.GetString("author"),
                DonorUid = sp.PlayerUID,
                DonorName = sp.PlayerName,
                DonatedUtc = DateTime.UtcNow,
                Ancient = stack.Attributes.GetBool("ancient")
            });
            slot.TakeOut(1);
            slot.MarkDirty();
            Save();
            return null;
        }

        public string TakeFromLibrary(IServerPlayer sp, bool clan, string code, bool admin = false)
        {
            string key = LibKeyFor(sp, clan, out string label);
            if (key == null) return label;
            var shelf = Shelf(key);
            var entry = shelf?.FirstOrDefault(x => x.Code == code);
            if (entry == null) return $"{NameOf(code)} is not in {label}.";
            if (!admin && entry.DonorUid != sp.PlayerUID)
            {
                var v = clan ? null : VillageOfPlayer(sp.PlayerUID);
                if (v == null || v.LeaderUid != sp.PlayerUID && !v.IsOfficer(sp.PlayerUID))
                    return clan ? "Only the player who donated a scroll can take it back from the clan library."
                        : "Only the Kage, an Advisor or the donor can take a scroll out of the village library.";
            }
            var item = sapi.World.GetItem(new AssetLocation("shinobiarts", WrittenScroll));
            if (item == null) return "The written scroll item is missing.";
            var stack = new ItemStack(item);
            StampScroll(stack, code, entry.Author ?? entry.DonorName, null);
            if (entry.Ancient) stack.Attributes.SetBool("ancient", true);
            shelf.Remove(entry);
            if (shelf.Count == 0) registry.Libraries.Remove(key);
            Save();
            if (!sp.InventoryManager.TryGiveItemstack(stack, true)) sapi.World.SpawnItemEntity(stack, sp.Entity.Pos.XYZ);
            foreach (IServerPlayer p in sapi.World.AllOnlinePlayers)
                if (LibStudyKey(p.Entity) == key && LibStudyCode(p.Entity) == code) ClearLibraryStudy(p.Entity);
            return null;
        }

        public string PlaceLibrary(IServerPlayer sp, bool clan, bool clear)
        {
            string key = LibKeyFor(sp, clan, out string label);
            if (key == null) return label;
            if (!clan)
            {
                var v = VillageOfPlayer(sp.PlayerUID);
                if (v.LeaderUid != sp.PlayerUID && !v.IsOfficer(sp.PlayerUID)) return "Only the Kage or an Advisor can move the village library.";
                if (!clear && !v.Contains(sp.Entity.Pos.X, sp.Entity.Pos.Z)) return "The village library has to stand inside the village.";
            }
            if (clear) registry.LibrarySpots.Remove(key);
            else registry.LibrarySpots[key] = new[] { sp.Entity.Pos.X, sp.Entity.Pos.Y, sp.Entity.Pos.Z };
            Save();
            return null;
        }

        static string LibStudyCode(Entity e) => Tree(e)?.GetString("libstudy");
        public static string LibraryStudyCode(Entity e) => LibStudyCode(e);
        static string LibStudyKey(Entity e) => Tree(e)?.GetString("libkey");

        void ClearLibraryStudy(Entity e)
        {
            var t = Tree(e);
            if (t == null) return;
            t.RemoveAttribute("libstudy"); t.RemoveAttribute("libkey");
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        /// <summary>Why this player can't study the jutsu from that library at all (not where they are), or null.</summary>
        string LibraryReadBlock(IServerPlayer sp, string key, string code)
        {
            if (!Config.LibrariesEnabled) return "Libraries are switched off on this server.";
            if (Shelf(key)?.Any(x => x.Code == code) != true) return $"{NameOf(code)} is not in {LibraryName(key)} any more.";
            if (key.StartsWith("clan:") ? ClanHooks.GetClan(sp.Entity) != key.Substring(5) : VillageOfPlayer(sp.PlayerUID) is not Village v || VillageLibKey(v.Id) != key)
                return $"You no longer belong to {LibraryName(key)}'s owners.";
            if (RequirementBlock(sp.Entity, code) is string rb) return rb;
            return OwnerBlock(sp, code, asTeacher: false);
        }

        /// <summary>Whether the player stands where the library can be read; error text otherwise.</summary>
        string LibraryPlaceBlock(IServerPlayer sp, string key)
        {
            if (!Config.LibraryNeedsVillageGrounds) return null;
            var pos = sp.Entity.Pos;
            if (registry.LibrarySpots.TryGetValue(key, out var spot) && spot?.Length == 3)
            {
                double dx = pos.X - spot[0], dy = pos.Y - spot[1], dz = pos.Z - spot[2];
                if (dx * dx + dy * dy + dz * dz <= Config.LibraryRange * Config.LibraryRange) return null;
                if (key.StartsWith("village:"))
                    return $"Go to the village library (within {Config.LibraryRange:0} blocks of {(int)spot[0]}, {(int)spot[1]}, {(int)spot[2]}) to study.";
            }
            var v = VillageOfPlayer(sp.PlayerUID);
            if (v != null && v.Contains(pos.X, pos.Z)) return null;
            return key.StartsWith("clan:") ? "Clan library scrolls are read inside your hidden village (or at the clan library spot)."
                : "Library scrolls are read inside your village.";
        }

        /// <summary>
        /// A member who could learn the jutsu borrows the library's scroll (it leaves the shelf).
        /// Reading it destroys it, as with any technique scroll.
        /// </summary>
        public string BorrowFromLibrary(IServerPlayer sp, bool clan, string code)
        {
            string key = LibKeyFor(sp, clan, out string label);
            if (key == null) return label;
            if (Shelf(key)?.Any(x => x.Code == code) != true) return $"{NameOf(code)} is not in {label}.";
            if (Knows(sp.Entity, code)) return $"You already know {NameOf(code)}.";
            if (LibraryReadBlock(sp, key, code) is string b) return b;
            if (LibraryPlaceBlock(sp, key) is string where) return where;
            return TakeFromLibrary(sp, clan, code, admin: true);
        }

        void LibraryTick(float dt)
        {
            // Libraries lend scrolls instead of teaching by study; clear any library study saved by an older version.
            foreach (IServerPlayer sp in sapi.World.AllOnlinePlayers)
                if (sp.Entity != null && LibStudyCode(sp.Entity) != null) ClearLibraryStudy(sp.Entity);
        }

        /// <summary>Lines for /jutsu library: every scroll, with whether this player can study it.</summary>
        public List<string> LibraryLines(IServerPlayer sp, string key)
        {
            var lines = new List<string>();
            foreach (var s in LibraryContents(key).OrderBy(x => JutsuCatalog.Get(x.Code)?.English))
            {
                var info = JutsuCatalog.Get(s.Code);
                string status;
                if (Knows(sp.Entity, s.Code)) status = "known";
                else if (LibraryReadBlock(sp, key, s.Code) is string b) status = b;
                else status = "you may borrow it";
                lines.Add($"- {info?.English ?? s.Code} ({info?.Rank}) [{s.Code}], donated by {s.DonorName}: {status}");
            }
            return lines;
        }

        // ================= Ancient scrolls =================

        /// <summary>Weighted random Open jutsu for an ancient scroll opened by this player, or null when none is left.</summary>
        public string RollAncientJutsu(Entity e)
        {
            var natures = NatureSystem.GetKnown(e);
            var pool = new List<(string Code, float W)>();
            foreach (var j in JutsuCatalog.All)
            {
                var a = AbilitySystem.Get(j.Code);
                if (a == null || a.Clan != null || a.Bloodline != null || a.Contract != null) continue;
                // Ancient scrolls hold the jutsu that are never offered on level-up (scroll path), any category
                // but Basic; a Secret jutsu someone already discovered stays out.
                if (JutsuRanks.PathOf(j.Code) != JutsuPath.Scroll || JutsuCategories.IsBasic(j.Code) || KnownSet(e).Contains(j.Code)) continue;
                if (JutsuCategories.IsSecret(j.Code) && registry.Secrets.ContainsKey(j.Code)) continue;
                float w = Config.AncientWeight(j.Rank);
                if (w <= 0f) continue;
                bool natureOk = a.Nature == null || natures.Contains(a.Nature);
                bool levelOk = SkillSystem.GetLevel(e, a.Skill) >= a.UnlockLevel;
                if (natureOk) w *= Config.AncientFitBonus;
                if (levelOk) w *= 1.5f;
                pool.Add((j.Code, w));
            }
            float total = pool.Sum(p => p.W);
            if (total <= 0f) return null;
            double r = rand.NextDouble() * total;
            foreach (var p in pool) { r -= p.W; if (r <= 0) return p.Code; }
            return pool[^1].Code;
        }

        /// <summary>Server: break the seal of the ancient scroll in this slot.</summary>
        public void OpenAncientScroll(IServerPlayer sp, ItemSlot slot)
        {
            if (!Config.AncientScrollsEnabled) { Note(sp, "ancient", "Ancient scrolls are switched off on this server.", 3000); return; }
            string code = RollAncientJutsu(sp.Entity);
            if (code == null) { Note(sp, "ancient", "The scroll's seal won't break for you: there is nothing left it could teach you.", 3000); return; }
            var item = sapi.World.GetItem(new AssetLocation("shinobiarts", WrittenScroll));
            if (item == null) return;
            var stack = new ItemStack(item);
            StampScroll(stack, code, "an unknown shinobi", null);
            stack.Attributes.SetBool("ancient", true);
            slot.TakeOut(1);
            slot.MarkDirty();
            if (slot.Empty) { slot.Itemstack = stack; slot.MarkDirty(); }
            else if (!sp.InventoryManager.TryGiveItemstack(stack, true)) sapi.World.SpawnItemEntity(stack, sp.Entity.Pos.XYZ);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/writing"), sp.Entity, null, true, 8);
            var info = JutsuCatalog.Get(code);
            string skill = SkillSystem.Skills.FirstOrDefault(s => s.Code == info?.Skill)?.Name ?? info?.Skill;
            string need = RequirementBlock(sp.Entity, code);
            sp.SendMessage(GlobalConstants.GeneralChatGroup,
                $"The seal crumbles. The scroll holds {NameOf(code)} ({info?.RankLabel} {skill})."
                + (need == null ? " Meditate with it in hand to study it." : $" You can't study it yet: {need} Keep it, trade it, or give it to your library."),
                EnumChatType.Notification);
        }

        public ItemStack MakeSealedScroll(int n)
        {
            var item = sapi.World.GetItem(new AssetLocation("shinobiarts", SealedScroll));
            return item == null ? null : new ItemStack(item, Math.Max(1, n));
        }

        // ================= Commands =================

        void RegisterSourceCommands(ICoreServerAPI api)
        {
            var parsers = api.ChatCommands.Parsers;
            var jutsu = api.ChatCommands.Get("jutsu");
            if (jutsu == null) { api.Logger.Warning("[shinobiarts] /jutsu not found; library and instructor commands unavailable."); return; }

            jutsu
                .BeginSubCommand("ask")
                    .WithDescription("Ask an online player to teach you a jutsu they know: /jutsu ask <player> <jutsu>")
                    .WithArgs(parsers.Word("player"), parsers.All("jutsu"))
                    .HandleWith(a =>
                    {
                        var me = a.Caller.Player as IServerPlayer;
                        var t = FindOnlinePlayer(a[0] as string);
                        if (t == null) return TextCommandResult.Error($"No online player named {a[0]}.");
                        string code = ResolveJutsu(a[1] as string);
                        if (code == null) return TextCommandResult.Error($"Unknown jutsu '{a[1]}'.");
                        string err = AskLesson(me, t, code);
                        return err == null ? TextCommandResult.Success($"Asked {t.PlayerName} to teach you {NameOf(code)}.") : TextCommandResult.Error(err);
                    })
                .EndSubCommand()
                .BeginSubCommand("instructor")
                    .WithDescription("Academy instructors: /jutsu instructor list | add <player> | remove <player> (Kage or Advisor)")
                    .WithArgs(parsers.Word("op"), parsers.OptionalWord("player"))
                    .HandleWith(a =>
                    {
                        var me = a.Caller.Player as IServerPlayer;
                        string op = (a[0] as string)?.ToLowerInvariant();
                        var v = VillageOfPlayer(me.PlayerUID);
                        if (v == null) return TextCommandResult.Error("You are not in a hidden village.");
                        if (op == "list") return TextCommandResult.Success(InstructorLines(v));
                        if (op != "add" && op != "remove") return TextCommandResult.Error("Use list, add <player> or remove <player>.");
                        if (a[1] is not string name || name.Length == 0) return TextCommandResult.Error("Name a village member.");
                        string err = SetInstructor(me, name, op == "add");
                        return err == null ? TextCommandResult.Success(op == "add" ? $"{name} is now an Academy instructor." : $"{name} is no longer an instructor.") : TextCommandResult.Error(err);
                    })
                .EndSubCommand()
                .BeginSubCommand("library")
                    .WithDescription("Libraries: /jutsu library [clan] list | donate | borrow <jutsu> | take <jutsu> | place | unplace")
                    .WithArgs(parsers.OptionalAll("args"))
                    .HandleWith(a => LibraryCommand(a.Caller.Player as IServerPlayer, a[0] as string))
                .EndSubCommand();

            var sa = api.ChatCommands.Get("shinobi");
            if (sa == null) return;
            sa
                .BeginSubCommand("ancient")
                    .WithDescription("ancient [n]: give yourself sealed ancient scrolls. ancient roll <player>: show 10 jutsu an ancient scroll could give that player.")
                    .RequiresPlayer()
                    .WithArgs(parsers.OptionalWord("n"), parsers.OptionalWord("player"))
                    .HandleWith(a =>
                    {
                        var me = a.Caller.Player as IServerPlayer;
                        if ((a[0] as string) == "roll")
                        {
                            var who = a[1] is string pn ? FindOnlinePlayer(pn) : me;
                            if (who == null) return TextCommandResult.Error($"No online player named {a[1]}.");
                            var rolls = Enumerable.Range(0, 10).Select(_ => RollAncientJutsu(who.Entity)).Where(c => c != null).Select(NameOf);
                            return TextCommandResult.Success($"Ancient scroll rolls for {who.PlayerName}: {string.Join("; ", rolls)}");
                        }
                        int n = int.TryParse(a[0] as string, out int x) ? Math.Clamp(x, 1, 64) : 1;
                        var st = MakeSealedScroll(n);
                        if (st == null) return TextCommandResult.Error("The sealed scroll item is missing.");
                        if (!me.InventoryManager.TryGiveItemstack(st, true)) sapi.World.SpawnItemEntity(st, me.Entity.Pos.XYZ);
                        return TextCommandResult.Success($"Gave {n} sealed ancient scroll(s). Right-click one to break the seal.");
                    })
                .EndSubCommand()
                .BeginSubCommand("libraryadd")
                    .WithDescription("libraryadd <jutsu> [clan]: put a jutsu straight into your village (or clan) library, without a scroll.")
                    .RequiresPlayer()
                    .WithArgs(parsers.Word("jutsu"), parsers.OptionalWord("clan"))
                    .HandleWith(a =>
                    {
                        var me = a.Caller.Player as IServerPlayer;
                        string code = ResolveJutsu(a[0] as string);
                        if (code == null) return TextCommandResult.Error($"Unknown jutsu '{a[0]}'.");
                        string key = LibKeyFor(me, (a[1] as string) == "clan", out string label);
                        if (key == null) return TextCommandResult.Error(label);
                        var shelf = Shelf(key, create: true);
                        if (shelf.Any(s => s.Code == code)) return TextCommandResult.Error($"{NameOf(code)} is already in {label}.");
                        shelf.Add(new LibraryScroll { Code = code, Author = "admin", DonorUid = me.PlayerUID, DonorName = me.PlayerName, DonatedUtc = DateTime.UtcNow });
                        Save();
                        return TextCommandResult.Success($"Added {NameOf(code)} to {label} (ownership rules skipped).");
                    })
                .EndSubCommand()
                .BeginSubCommand("libraries")
                    .WithDescription("libraries [clear <key>]: list every library and its scrolls, or empty one (keys look like village:1 or clan:uchiha).")
                    .WithArgs(parsers.OptionalWord("op"), parsers.OptionalWord("key"))
                    .HandleWith(a =>
                    {
                        if ((a[0] as string) == "clear")
                        {
                            string key = a[1] as string;
                            if (key == null || !registry.Libraries.Remove(key)) return TextCommandResult.Error("No library with that key (see /sa libraries).");
                            registry.LibrarySpots.Remove(key);
                            Save();
                            return TextCommandResult.Success($"Emptied {key}.");
                        }
                        if (registry.Libraries.Count == 0) return TextCommandResult.Success("No library holds any scroll yet.");
                        return TextCommandResult.Success(string.Join("\n", registry.Libraries.Select(kv =>
                            $"{kv.Key} ({LibraryName(kv.Key)}){(registry.LibrarySpots.TryGetValue(kv.Key, out var sp) ? $" at {(int)sp[0]},{(int)sp[1]},{(int)sp[2]}" : "")}: "
                            + string.Join(", ", kv.Value.Select(s => NameOf(s.Code))))));
                    })
                .EndSubCommand()
                .BeginSubCommand("instructor")
                    .WithDescription("instructor <player> on|off: make a player an Academy instructor of their village (skips the Kage check).")
                    .WithArgs(parsers.Word("player"), parsers.Word("onoff"))
                    .HandleWith(a =>
                    {
                        var p = FindOnlinePlayer(a[0] as string);
                        if (p == null) return TextCommandResult.Error($"No online player named {a[0]}.");
                        var v = VillageOfPlayer(p.PlayerUID);
                        if (v == null) return TextCommandResult.Error($"{p.PlayerName} is not in a hidden village.");
                        bool on = (a[1] as string)?.ToLowerInvariant() is "on" or "true" or "yes" or "add";
                        string err = SetInstructorUid(v, p.PlayerUID, p.PlayerName, on);
                        return err == null ? TextCommandResult.Success($"{p.PlayerName}: instructor of {v.Name} {(on ? "on" : "off")}.") : TextCommandResult.Error(err);
                    })
                .EndSubCommand();
        }

        IServerPlayer FindOnlinePlayer(string name)
            => name == null ? null : sapi.World.AllOnlinePlayers.OfType<IServerPlayer>()
                .FirstOrDefault(p => string.Equals(p.PlayerName, name, StringComparison.OrdinalIgnoreCase));

        TextCommandResult LibraryCommand(IServerPlayer sp, string args)
        {
            var words = (args ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            bool clan = false;
            if (words.Count > 0 && words[0].Equals("clan", StringComparison.OrdinalIgnoreCase)) { clan = true; words.RemoveAt(0); }
            string op = words.Count > 0 ? words[0].ToLowerInvariant() : "list";
            string rest = string.Join(" ", words.Skip(1));
            string Code() => ResolveJutsu(rest);

            switch (op)
            {
                case "list":
                    {
                        string key = LibKeyFor(sp, clan, out string label);
                        if (key == null) return TextCommandResult.Error(label);
                        var lines = LibraryLines(sp, key);
                        string where = registry.LibrarySpots.TryGetValue(key, out var s) ? $" It stands at {(int)s[0]}, {(int)s[1]}, {(int)s[2]}." : "";
                        if (lines.Count == 0) return TextCommandResult.Success($"{Cap(label)} is empty. Hold a written technique scroll and type /jutsu library {(clan ? "clan " : "")}donate.{where}");
                        return TextCommandResult.Success($"{Cap(label)}:{where}\n{string.Join("\n", lines)}\nBorrow one with /jutsu library {(clan ? "clan " : "")}borrow <jutsu>{(Config.LibraryNeedsVillageGrounds ? " at the library" : "")}. Reading a scroll destroys it.");
                    }
                case "donate":
                case "deposit":
                    {
                        string code = sp.Entity.RightHandItemSlot?.Itemstack?.Attributes?.GetString("jutsu");
                        string err = Donate(sp, clan);
                        if (err != null) return TextCommandResult.Error(err);
                        LibKeyFor(sp, clan, out string label);
                        return TextCommandResult.Success($"You gave {NameOf(code)} to {label}. A member who can learn it may borrow it.");
                    }
                case "borrow":
                case "study":
                case "read":
                    {
                        string code = Code();
                        if (code == null) return TextCommandResult.Error($"Unknown jutsu '{rest}'.");
                        string err = BorrowFromLibrary(sp, clan, code);
                        if (err != null) return TextCommandResult.Error(err);
                        LibKeyFor(sp, clan, out string label);
                        return TextCommandResult.Success($"You borrowed the {NameOf(code)} scroll from {label}. Meditate with it in hand to read it; reading destroys it.");
                    }
                case "take":
                case "withdraw":
                    {
                        string code = Code();
                        if (code == null) return TextCommandResult.Error($"Unknown jutsu '{rest}'.");
                        string err = TakeFromLibrary(sp, clan, code);
                        return err == null ? TextCommandResult.Success($"You took the {NameOf(code)} scroll out of the library.") : TextCommandResult.Error(err);
                    }
                case "place":
                case "unplace":
                    {
                        string err = PlaceLibrary(sp, clan, op == "unplace");
                        if (err != null) return TextCommandResult.Error(err);
                        return TextCommandResult.Success(op == "unplace"
                            ? "The library has no fixed spot now: members study anywhere inside the village."
                            : $"The library now stands here. Members study within {Config.LibraryRange:0} blocks of this spot.");
                    }
                default:
                    return TextCommandResult.Error("Use: /jutsu library [clan] list | donate | borrow <jutsu> | take <jutsu> | place | unplace");
            }
        }

        static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);
    }
}
