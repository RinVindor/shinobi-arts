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
    /// Jutsu learning, Phases 2 and 3: learning from other players (ND20 "Being Taught"),
    /// technique scrolls ("Self-Teaching"), learning by watching ("Developing"), and village ownership
    /// of Secret and Forbidden jutsu.
    ///
    /// Progress is kept per player per jutsu (0 to 1) and shared by every method, so half a lesson and
    /// half a scroll make one jutsu. Stored in "shinobiarts:learning":
    ///   study (tree code -> progress), studyat (tree code -> last progress, OADate UTC),
    ///   seen (tree code -> sightings), selfstudy (comma list), selfneed (tree code -> XP needed),
    ///   lesson / lessonwith (student side), teaching / teachingcode (teacher side).
    ///
    /// Ownership: a Secret jutsu belongs to the village its discoverer was in (or joins later). Only members
    /// of that village can be taught it, write it down or read its scroll. Forbidden jutsu also need the Kage
    /// to approve each student (/jutsu approve). With no owning village (none yet, or disbanded) anyone who
    /// knows it may teach it, and the discoverer approves Forbidden students.
    /// </summary>
    public partial class JutsuLearning
    {
        // ================= Reading study state (both sides) =================

        static ITreeAttribute SubTree(Entity e, string key) => Tree(e)?.GetTreeAttribute(key);

        public static float StudyProgress(Entity e, string code)
            => code == null ? 0f : SubTree(e, "study")?.GetFloat(code) ?? 0f;

        /// <summary>Every jutsu with study progress, most advanced first.</summary>
        public static List<(string Code, float Progress)> GetStudies(Entity e)
        {
            var t = SubTree(e, "study");
            var list = new List<(string, float)>();
            if (t != null) foreach (var kv in t) if (kv.Value is FloatAttribute f && f.value > 0f) list.Add((kv.Key, f.value));
            foreach (var c in List(e, "selfstudy")) if (!list.Any(x => x.Item1 == c)) list.Add((c, 0f));
            return list.OrderByDescending(x => x.Item2).ToList();
        }

        public static int Sightings(Entity e, string code) => SubTree(e, "seen")?.GetInt(code) ?? 0;

        /// <summary>True when the player has seen this jutsu used often enough to study it from XP.</summary>
        public static bool CanSelfStudy(Entity e, string code) => List(e, "selfstudy").Contains(code);

        public static string LessonCode(Entity e) => Tree(e)?.GetString("lesson");
        public static string LessonWith(Entity e) => Tree(e)?.GetString("lessonwith");
        public static string TeachingCode(Entity e) => Tree(e)?.GetString("teachingcode");
        public static string TeachingWho(Entity e) => Tree(e)?.GetString("teaching");

        // ================= Writing study state (server) =================

        static ITreeAttribute EnsureSub(Entity e, string key)
        {
            var t = EnsureTree(e);
            var sub = t.GetTreeAttribute(key);
            if (sub == null) { sub = new TreeAttribute(); t[key] = sub; }
            return sub;
        }

        static void SetStudy(Entity e, string code, float v)
        {
            EnsureSub(e, "study").SetFloat(code, Math.Clamp(v, 0f, 1f));
            EnsureSub(e, "studyat").SetDouble(code, DateTime.UtcNow.ToOADate());
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        static void ClearStudy(Entity e, string code)
        {
            var t = Tree(e);
            if (t == null) return;
            t.GetTreeAttribute("study")?.RemoveAttribute(code);
            t.GetTreeAttribute("studyat")?.RemoveAttribute(code);
            t.GetTreeAttribute("seen")?.RemoveAttribute(code);
            t.GetTreeAttribute("selfneed")?.RemoveAttribute(code);
            var self = List(e, "selfstudy");
            if (self.Remove(code)) SetList(e, "selfstudy", self);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        /// <summary>Server (admin and tests): set progress directly; 1 or more learns it.</summary>
        public void SetStudyProgress(IServerPlayer sp, string code, float v, string source = "admin")
        {
            if (v >= 1f) { Learn(sp, code, announce: false, source: source); return; }
            if (v <= 0f) { ClearStudy(sp.Entity, code); return; }
            SetStudy(sp.Entity, code, v);
        }

        /// <summary>
        /// Server: add study progress from any method. Learns the jutsu at 100%. Returns true when it was learned.
        /// </summary>
        public bool AddStudy(IServerPlayer sp, string code, float amount, string source, string how)
        {
            var e = sp.Entity;
            if (e == null || amount <= 0f || Knows(e, code)) return false;
            float before = StudyProgress(e, code), after = before + amount;
            if (after >= 1f)
            {
                Learn(sp, code, announce: false, source: source);
                sp.SendMessage(GlobalConstants.GeneralChatGroup,
                    $"You have learned {NameOf(code)} ({how})! It is in the Ninja Arts window (Jutsu and Hotbar tabs).", EnumChatType.Notification);
                return true;
            }
            SetStudy(e, code, after);
            int stepBefore = (int)(before * 4), stepAfter = (int)(after * 4);
            if (stepAfter > stepBefore)
                sp.SendMessage(GlobalConstants.GeneralChatGroup, $"{NameOf(code)}: {after * 100:0}% learned ({how}).", EnumChatType.Notification);
            return false;
        }

        /// <summary>Server, on join: progress nobody touched for StudyResetDays fades away (ND20: one month).</summary>
        void ExpireStudy(IServerPlayer sp)
        {
            if (Config.StudyResetDays <= 0) return;
            var e = sp.Entity;
            var at = SubTree(e, "studyat");
            if (at == null) return;
            var now = DateTime.UtcNow;
            foreach (var kv in at.ToList())
            {
                if (kv.Value is not DoubleAttribute d) continue;
                if (kv.Key == StudySlot(e)) continue; // The jutsu in the study slot never fades
                if ((now - DateTime.FromOADate(d.value)).TotalDays <= Config.StudyResetDays) continue;
                if (CanSelfStudy(e, kv.Key)) { EnsureSub(e, "study").SetFloat(kv.Key, 0f); at.RemoveAttribute(kv.Key); continue; }
                ClearStudy(e, kv.Key);
                sp.SendMessage(GlobalConstants.GeneralChatGroup, $"It has been too long since you studied {NameOf(kv.Key)}; you will have to start over.", EnumChatType.Notification);
            }
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        // ================= Rules =================

        /// <summary>
        /// Why this player can't learn the jutsu at all right now (already known, Basic, wrong nature, bloodline,
        /// clan, or skill level too low), or null when they can. Ownership is checked separately.
        /// </summary>
        public string RequirementBlock(Entity e, string code)
        {
            var a = AbilitySystem.Get(code);
            var info = JutsuCatalog.Get(code);
            if (a == null || info == null) return $"{code} is not a jutsu.";
            if (JutsuCategories.IsBasic(code))
                return a.Clan != null || a.Bloodline != null
                    ? $"{NameOf(code)} can't be taught: it comes with the {(a.Clan != null ? ClanHooks.NameOf(a.Clan) + " clan" : KekkeiGenkai.NameOf(a.Bloodline) + " bloodline")}."
                    : $"{NameOf(code)} is a Basic jutsu: it unlocks by skill level and needs no teaching.";
            if (KnownSet(e).Contains(code)) return $"Already knows {NameOf(code)}.";
            if (!KekkeiGenkai.Has(e, a.Bloodline)) return $"Needs the {KekkeiGenkai.NameOf(a.Bloodline)} bloodline.";
            if (!ClanHooks.InClan(e, a.Clan)) return $"Only the {ClanHooks.NameOf(a.Clan)} clan can learn it.";
            if (a.Nature != null && !NatureSystem.GetKnown(e).Contains(a.Nature)) return $"Needs the {NatureSystem.Get(a.Nature)?.Name ?? a.Nature} nature.";
            if (SkillSystem.GetLevel(e, a.Skill) < a.UnlockLevel)
                return $"Needs {SkillSystem.Skills.FirstOrDefault(s => s.Code == a.Skill)?.Name ?? a.Skill} level {a.UnlockLevel}.";
            if (JutsuRanks.MissingSkills(e, code, a.Skill) is string skillMiss) return skillMiss;
            return null;
        }

        /// <summary>
        /// A player learns one jutsu at a time from a teacher or a scroll (they share one study slot).
        /// Why this jutsu can't take the slot, or null.
        /// </summary>
        public static string SlotBlock(Entity e, string code)
        {
            string cur = StudySlot(e);
            if (cur == null || cur == code) return null;
            return $"Already learning {NameOf(cur)} from {(StudySlotSource(e) == "scroll" ? "a scroll" : "a teacher")}. "
                + "You can learn only one jutsu at a time from a teacher or a scroll; finish it first or give it up with /jutsu abandon.";
        }

        /// <summary>Server: give up the jutsu in the study slot (its progress is lost; a read scroll is gone).</summary>
        public string AbandonSlot(IServerPlayer sp)
        {
            var e = sp.Entity;
            string cur = StudySlot(e);
            if (cur == null) return null;
            StopLesson(sp.PlayerUID, null);
            ClearStudy(e, cur);
            ClearSlot(e);
            return cur;
        }

        /// <summary>Server: give up a jutsu in development from a level-up offer.</summary>
        public bool AbandonDev(IServerPlayer sp, string code)
        {
            if (!IsDeveloping(sp.Entity, code)) return false;
            RemoveDev(sp.Entity, code);
            registry.Reservations.Remove(code);
            Save();
            return true;
        }

        /// <summary>The village that owns a Secret jutsu, or null (not secret, undiscovered, personal, or its village is gone).</summary>
        public Village OwnerVillage(string code)
        {
            var entry = SecretEntry(code);
            if (entry == null) return null;
            // A personal secret passes to the village its discoverer joins or founds.
            if (entry.VillageId == null && !entry.NoVillage && VillageOf(entry.DiscovererUid) is int vid) { entry.VillageId = vid; Save(); }
            if (entry.VillageId is not int id) return null;
            try { return sapi.ModLoader.GetModSystem<VillageSystem>()?.GetVillageById(id); }
            catch { return null; }
        }

        /// <summary>Who owns a jutsu, in words, for messages and /jutsu check.</summary>
        public string OwnerLabel(string code)
        {
            if (!JutsuCategories.IsSecret(code)) return "anyone may learn it";
            var entry = SecretEntry(code);
            if (entry == null) return "undiscovered";
            var v = OwnerVillage(code);
            string clan = entry.OwnerClan != null ? $" and the {ClanHooks.NameOf(entry.OwnerClan)} clan" : "";
            if (v != null) return $"a secret of {v.Name}{clan}";
            return entry.VillageId != null ? $"its village is gone; anyone who knows it may pass it on{clan}"
                : $"a personal secret of {entry.DiscovererName}{clan}";
        }

        /// <summary>
        /// Ownership rule for one player and a Secret or Forbidden jutsu: why they may not take part as
        /// "learn" (student or reader) or "teach" (teacher or writer), or null when they may.
        /// </summary>
        public string OwnerBlock(IServerPlayer p, string code, bool asTeacher)
        {
            var cat = JutsuCategories.Get(code);
            if (cat < JutsuCategory.Secret) return null;
            var entry = SecretEntry(code);
            if (entry == null) return null; // undiscovered (an admin handed it out): no owner yet
            if (entry.OwnerClan != null && ClanHooks.GetClan(p.Entity) != entry.OwnerClan)
                return $"{NameOf(code)} is a secret of the {ClanHooks.NameOf(entry.OwnerClan)} clan.";
            var v = OwnerVillage(code);
            if (v != null && !v.Members.ContainsKey(p.PlayerUID))
                return $"{NameOf(code)} is a secret of {v.Name}; only its members can {(asTeacher ? "pass it on" : "learn it")}.";
            if (asTeacher && Config.TeachingKageOnly)
            {
                string boss = v?.LeaderUid ?? entry.DiscovererUid;
                bool instructorOk = v != null && Config.InstructorsTeachSecrets && IsInstructor(v.Id, p.PlayerUID);
                if (boss != p.PlayerUID && !instructorOk) return v != null ? $"Only the Kage of {v.Name} may pass on its secrets." : $"Only {entry.DiscovererName} may pass on {NameOf(code)}.";
            }
            if (!asTeacher && cat == JutsuCategory.Forbidden && !IsApproved(p.PlayerUID, code))
                return v != null ? $"{NameOf(code)} is Forbidden: the Kage of {v.Name} must approve you first (/jutsu approve)."
                    : $"{NameOf(code)} is Forbidden: {entry.DiscovererName} must approve you first (/jutsu approve).";
            return null;
        }

        public bool IsApproved(string uid, string code)
            => registry.Approvals.TryGetValue(code, out var l) && l.Contains(uid);

        /// <summary>Who may approve students for a Forbidden jutsu: the owning Kage, or the discoverer without a village.</summary>
        public bool MayApprove(IServerPlayer p, string code)
        {
            var entry = SecretEntry(code);
            if (entry == null) return false;
            var v = OwnerVillage(code);
            return v != null ? v.LeaderUid == p.PlayerUID : entry.DiscovererUid == p.PlayerUID;
        }

        public void SetApproved(string uid, string code, bool on)
        {
            if (!registry.Approvals.TryGetValue(code, out var l)) registry.Approvals[code] = l = new List<string>();
            if (on && !l.Contains(uid)) l.Add(uid);
            if (!on) l.Remove(uid);
            if (l.Count == 0) registry.Approvals.Remove(code);
            Save();
        }

        /// <summary>Why this teacher can't pass the jutsu on (by lesson or scroll), or null.</summary>
        public string TeacherBlock(IServerPlayer teacher, string code)
        {
            if (JutsuCategories.IsBasic(code)) return RequirementBlock(teacher.Entity, code) ?? $"{NameOf(code)} needs no teaching.";
            if (!KnownSet(teacher.Entity).Contains(code)) return $"You don't know {NameOf(code)}.";
            return OwnerBlock(teacher, code, asTeacher: true);
        }

        // ================= Teaching (Being Taught) =================

        class TeachRequest { public string TeacherUid, Code; public long UntilMs; }

        class Lesson
        {
            public string TeacherUid, StudentUid, Code;
            public float AwaySeconds;
            public bool Paused;
        }

        readonly Dictionary<string, TeachRequest> requests = new(); // by student uid
        readonly Dictionary<string, Lesson> lessons = new();        // by student uid

        IServerPlayer Online(string uid)
            => sapi.World.PlayerByUid(uid) is IServerPlayer p && p.ConnectionState == EnumClientState.Playing && p.Entity != null ? p : null;

        public IEnumerable<string> LessonLines()
            => lessons.Values.Select(l => $"{sapi.World.PlayerByUid(l.TeacherUid)?.PlayerName} teaching {sapi.World.PlayerByUid(l.StudentUid)?.PlayerName}: {NameOf(l.Code)}");

        /// <summary>Teacher asks to teach a student. Returns an error, or null when the request was sent.</summary>
        public string RequestLesson(IServerPlayer teacher, IServerPlayer student, string code)
        {
            if (teacher.PlayerUID == student.PlayerUID) return "You can't teach yourself.";
            if (TeacherBlock(teacher, code) is string tb) return tb;
            if (RequirementBlock(student.Entity, code) is string rb) return $"{student.PlayerName}: {rb}";
            if (OwnerBlock(student, code, asTeacher: false) is string ob) return $"{student.PlayerName}: {ob}";
            if (SlotBlock(student.Entity, code) is string slot) return $"{student.PlayerName}: {slot}";
            if (lessons.ContainsKey(student.PlayerUID)) return $"{student.PlayerName} is already in a lesson.";
            if (TeacherFullBlock(teacher) is string full) return full;
            if (teacher.Entity.Pos.XYZ.DistanceTo(student.Entity.Pos.XYZ) > Config.TeachRange)
                return $"Stand within {Config.TeachRange:0} blocks of {student.PlayerName} to teach them.";

            requests[student.PlayerUID] = new TeachRequest { TeacherUid = teacher.PlayerUID, Code = code, UntilMs = sapi.World.ElapsedMilliseconds + 60000 };
            float mins = LessonMinutes(teacher.Entity, code, StudyProgress(student.Entity, code));
            student.SendMessage(GlobalConstants.GeneralChatGroup,
                $"{teacher.PlayerName} offers to teach you {NameOf(code)} (about {mins:0.#} minutes of lessons, both of you spend chakra). Type /jutsu accept or /jutsu decline.",
                EnumChatType.Notification);
            return null;
        }

        /// <summary>Minutes of lessons left with this teacher, for messages.</summary>
        float LessonMinutes(Entity teacher, string code, float done)
            => (1f - done) * Config.TeachMinutesFor(code) / TeacherSpeed(teacher, code) / Config.StudySpeedMultiplier;

        float TeacherSpeed(Entity teacher, string code)
            => (1f + Config.TeacherRankSpeed * ProficiencySystem.GetTier(teacher, code)) * InstructorBonus(teacher);

        public string AcceptLesson(IServerPlayer student)
        {
            if (!requests.TryGetValue(student.PlayerUID, out var r) || r.UntilMs < sapi.World.ElapsedMilliseconds)
            {
                requests.Remove(student.PlayerUID);
                return "Nobody has offered to teach you (offers last one minute).";
            }
            requests.Remove(student.PlayerUID);
            var teacher = Online(r.TeacherUid);
            if (teacher == null) return "Your teacher is no longer here.";
            // Re-check: things may have changed in the last minute.
            string err = TeacherBlock(teacher, r.Code) ?? RequirementBlock(student.Entity, r.Code) ?? OwnerBlock(student, r.Code, false) ?? SlotBlock(student.Entity, r.Code);
            if (err != null) return err;
            if (lessons.ContainsKey(student.PlayerUID)) return "You are already in a lesson.";
            if (TeacherFullBlock(teacher) is string full) return $"{teacher.PlayerName}: {full}";

            lessons[student.PlayerUID] = new Lesson { TeacherUid = teacher.PlayerUID, StudentUid = student.PlayerUID, Code = r.Code };
            var st = EnsureTree(student.Entity);
            st.SetString("lesson", r.Code); st.SetString("lessonwith", teacher.PlayerName);
            if (StudySlot(student.Entity) == null) SetSlot(student.Entity, r.Code, "teacher");
            student.Entity.WatchedAttributes.MarkPathDirty(AttrKey);
            RefreshTeacherAttrs(teacher.PlayerUID);

            string msg = $"Lesson started: {teacher.PlayerName} teaches {student.PlayerName} {NameOf(r.Code)}. Stay within {Config.TeachRange:0} blocks; /jutsu stop ends it.";
            teacher.SendMessage(GlobalConstants.GeneralChatGroup, msg, EnumChatType.Notification);
            student.SendMessage(GlobalConstants.GeneralChatGroup, msg, EnumChatType.Notification);

            // ND20: a master teacher gives a free success.
            if (ProficiencySystem.GetTier(teacher.Entity, r.Code) >= (ProficiencySystem.TierNames.Length - 1) && Config.MasterHeadStart > 0
                && StudyProgress(student.Entity, r.Code) < Config.MasterHeadStart)
            {
                if (AddStudy(student, r.Code, Config.MasterHeadStart - StudyProgress(student.Entity, r.Code), "teaching", $"taught by {teacher.PlayerName}"))
                    EndLesson(student.PlayerUID, null);
            }
            return null;
        }

        public string DeclineLesson(IServerPlayer student)
        {
            if (!requests.Remove(student.PlayerUID, out var r)) return "You have no teaching offer.";
            Online(r.TeacherUid)?.SendMessage(GlobalConstants.GeneralChatGroup, $"{student.PlayerName} declined your lesson.", EnumChatType.Notification);
            return "Declined.";
        }

        /// <summary>Ends the lesson this player is in (as teacher or student). Returns false when there was none.</summary>
        public bool StopLesson(string uid, string why)
        {
            var all = lessons.Values.Where(x => x.StudentUid == uid || x.TeacherUid == uid).ToList();
            if (all.Count == 0) return false;
            foreach (var l in all) EndLesson(l.StudentUid, why);
            return true;
        }

        void EndLesson(string studentUid, string why)
        {
            if (!lessons.Remove(studentUid, out var l)) return;
            var se = (sapi.World.PlayerByUid(l.StudentUid) as IServerPlayer)?.Entity;
            if (Tree(se) is ITreeAttribute st)
            {
                st.RemoveAttribute("lesson"); st.RemoveAttribute("lessonwith");
                se.WatchedAttributes.MarkPathDirty(AttrKey);
            }
            RefreshTeacherAttrs(l.TeacherUid);
            if (why != null)
                foreach (var uid in new[] { l.StudentUid, l.TeacherUid })
                    Online(uid)?.SendMessage(GlobalConstants.GeneralChatGroup, why, EnumChatType.Notification);
        }

        void LessonTick(float dt)
        {
            var paidFor = new Dictionary<string, int>(); // teacher uid -> students already paid for this tick
            foreach (var l in lessons.Values.ToList())
            {
                if (!lessons.ContainsKey(l.StudentUid)) continue; // ended earlier in this tick
                var t = Online(l.TeacherUid);
                var s = Online(l.StudentUid);
                if (t == null || s == null || !t.Entity.Alive || !s.Entity.Alive)
                {
                    EndLesson(l.StudentUid, $"The lesson on {NameOf(l.Code)} ended (someone left or fell). Progress is kept.");
                    continue;
                }
                double dist = t.Entity.Pos.XYZ.DistanceTo(s.Entity.Pos.XYZ);
                if (dist > Config.TeachRange || t.Entity.Pos.Dimension != s.Entity.Pos.Dimension)
                {
                    if (l.AwaySeconds == 0)
                        foreach (var p in new[] { t, s })
                            p.SendMessage(GlobalConstants.GeneralChatGroup, $"Too far apart for the lesson; get within {Config.TeachRange:0} blocks.", EnumChatType.Notification);
                    l.AwaySeconds += dt;
                    if (l.AwaySeconds > Config.LessonOutOfRangeSeconds)
                        EndLesson(l.StudentUid, $"The lesson on {NameOf(l.Code)} ended: you stayed apart too long. Progress is kept.");
                    continue;
                }
                l.AwaySeconds = 0;

                float cost = Config.TeachChakraPerMinute * dt / 60f;
                paidFor.TryGetValue(t.PlayerUID, out int already);
                float tcost = already == 0 ? cost : cost * Config.GroupLessonChakraShare;
                if (cost > 0 && (ChakraSystem.GetCurrent(t.Entity) < tcost && !TestMode.On(t.Entity) || ChakraSystem.GetCurrent(s.Entity) < cost && !TestMode.On(s.Entity)))
                {
                    if (!l.Paused)
                        foreach (var p in new[] { t, s })
                            p.SendMessage(GlobalConstants.GeneralChatGroup, "The lesson pauses: one of you is out of chakra. Rest or meditate, then carry on.", EnumChatType.Notification);
                    l.Paused = true;
                    continue;
                }
                l.Paused = false;
                if (cost > 0) { if (tcost > 0) chakra.Spend(t.Entity, tcost, 0f); chakra.Spend(s.Entity, cost, 0f); }
                paidFor[t.PlayerUID] = already + 1;

                skills.AddSkillUse(t.Entity, AbilitySystem.Get(l.Code)?.Skill ?? SkillSystem.Ninjutsu, Config.TeachXpPerMinute * dt / 60f);
                float minutes = Config.TeachMinutesFor(l.Code);
                float gain = dt / 60f / minutes * TeacherSpeed(t.Entity, l.Code) * Config.StudySpeedMultiplier;
                if (AddStudy(s, l.Code, gain, "teaching", $"taught by {t.PlayerName}"))
                {
                    EndLesson(l.StudentUid, null);
                    t.SendMessage(GlobalConstants.GeneralChatGroup, $"{s.PlayerName} has learned {NameOf(l.Code)} from you.", EnumChatType.Notification);
                }
            }
            foreach (var k in requests.Where(kv => kv.Value.UntilMs < sapi.World.ElapsedMilliseconds).Select(kv => kv.Key).ToList()) requests.Remove(k);
        }

        /// <summary>Admin/test: a lesson of this many minutes from an imaginary teacher of the given mastery rank (0-5).</summary>
        public bool SimulateLesson(IServerPlayer student, string code, float minutes, int teacherTier)
        {
            float per = Config.TeachMinutesFor(code);
            float gain = minutes / per * (1f + Config.TeacherRankSpeed * Math.Clamp(teacherTier, 0, (ProficiencySystem.TierNames.Length - 1))) * Config.StudySpeedMultiplier;
            if (teacherTier >= (ProficiencySystem.TierNames.Length - 1) && StudyProgress(student.Entity, code) < Config.MasterHeadStart) gain += Config.MasterHeadStart;
            return AddStudy(student, code, gain, "teaching", "test lesson");
        }

        // ================= Technique scrolls (Self-Teaching) =================

        public const string BlankScroll = "techniquescroll-blank";
        public const string WrittenScroll = "techniquescroll-written";

        static IEnumerable<ItemSlot> OwnSlots(IServerPlayer p)
        {
            foreach (string inv in new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName })
            {
                var inventory = p.InventoryManager?.GetOwnInventory(inv);
                if (inventory == null) continue;
                foreach (var slot in inventory) if (slot?.Itemstack != null) yield return slot;
            }
        }

        static bool IsWritingTool(ItemStack s)
            => s?.Collectible?.Attributes?["writingTool"].AsBool(false) == true || s?.Collectible?.Code?.Path == "inkandquill";

        /// <summary>Server: write a jutsu on the blank scroll in the player's hand. Returns an error or null.</summary>
        public string WriteScroll(IServerPlayer sp, string code)
        {
            if (!Config.ScrollsEnabled) return "Technique scrolls are switched off on this server.";
            var e = sp.Entity;
            var slot = e.RightHandItemSlot;
            if (slot?.Itemstack?.Collectible?.Code?.Path != BlankScroll || slot.Itemstack.Collectible.Code.Domain != "shinobiarts")
                return "Hold a blank technique scroll in your hand.";
            if (!OwnSlots(sp).Any(s => IsWritingTool(s.Itemstack))) return "You need an ink and quill in your inventory.";
            if (TeacherBlock(sp, code) is string tb) return tb;
            if (!chakra.TrySpendExact(e, Config.ScrollWriteChakra, 0f))
                return $"Writing a technique scroll takes {Config.ScrollWriteChakra:0} chakra.";

            var item = sapi.World.GetItem(new AssetLocation("shinobiarts", WrittenScroll));
            if (item == null) return "The written scroll item is missing.";
            var stack = new ItemStack(item);
            StampScroll(stack, code, sp.PlayerName, sp.PlayerUID);
            slot.TakeOut(1);
            slot.MarkDirty();
            if (!sp.InventoryManager.TryGiveItemstack(stack, true))
                sapi.World.SpawnItemEntity(stack, e.Pos.XYZ);
            if (SecretEntry(code) is SecretJutsuEntry entry) { entry.ScrollsWritten++; Save(); }
            if (Config.ScrollWriteFuinjutsuXp > 0) skills.AddSkillUse(e, SkillSystem.Fuinjutsu, Config.ScrollWriteFuinjutsuXp);
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/writing"), e, null, true, 8);
            return null;
        }

        /// <summary>Fill in a written scroll's attributes (also used by /sa scroll).</summary>
        public void StampScroll(ItemStack stack, string code, string author, string authorUid)
        {
            stack.Attributes.SetString("jutsu", code);
            stack.Attributes.SetString("author", author);
            if (authorUid != null) stack.Attributes.SetString("authoruid", authorUid);
            var v = OwnerVillage(code);
            if (v != null) { stack.Attributes.SetInt("village", v.Id); stack.Attributes.SetString("villagename", v.Name); }
        }

        readonly Dictionary<string, long> lastScrollNoteMs = new();

        void Note(IServerPlayer sp, string key, string msg, int everyMs = 20000)
        {
            long now = sapi.World.ElapsedMilliseconds;
            string k = sp.PlayerUID + "/" + key;
            if (lastScrollNoteMs.TryGetValue(k, out long last) && now - last < everyMs) return;
            lastScrollNoteMs[k] = now;
            sp.SendMessage(GlobalConstants.GeneralChatGroup, msg, EnumChatType.Notification);
        }

        /// <summary>Why this player can't study from a scroll of this jutsu right now, or null.</summary>
        public string ScrollReadBlock(IServerPlayer sp, string code)
        {
            if (!Config.ScrollsEnabled) return "Technique scrolls are switched off on this server.";
            if (RequirementBlock(sp.Entity, code) is string rb) return rb;
            if (SlotBlock(sp.Entity, code) is string slot) return slot;
            if (OwnerBlock(sp, code, asTeacher: false) is string ob)
            {
                bool forbiddenOnly = JutsuCategories.Get(code) == JutsuCategory.Forbidden && ob.Contains("approve");
                if (!Config.AllowStolenScrolls || forbiddenOnly) return ob + " The scroll's notes make no sense to you.";
            }
            return null;
        }

        /// <summary>
        /// Meditating with a written scroll in hand reads it: the scroll is destroyed at once and its jutsu
        /// takes the study slot. After that the player absorbs it by meditating (no scroll needed) for
        /// ND20 rank x ScrollMinutesPerRank minutes.
        /// </summary>
        void ScrollTick(float dt)
        {
            foreach (IServerPlayer sp in sapi.World.AllOnlinePlayers)
            {
                var e = sp.Entity;
                if (e == null || !e.Alive || !ChakraSystem.IsMeditating(e)) continue;

                var stack = e.RightHandItemSlot?.Itemstack;
                if (stack?.Collectible?.Code?.Path == WrittenScroll && stack.Attributes.GetString("jutsu") is string read && JutsuCatalog.Get(read) != null)
                {
                    if (Knows(e, read)) { Note(sp, "scroll", $"You already know {NameOf(read)}. Give the scroll to someone who doesn't, or to your library."); }
                    else if (ScrollReadBlock(sp, read) is string block) { Note(sp, "scroll", block); }
                    else if (StudySlot(e) == null || StudySlot(e) == read && StudySlotSource(e) != "scroll")
                    {
                        e.RightHandItemSlot.TakeOut(1);
                        e.RightHandItemSlot.MarkDirty();
                        SetSlot(e, read, "scroll");
                        if (StudyProgress(e, read) <= 0f) SetStudy(e, read, 0.0001f);
                        float mins = Config.ScrollMinutesFor(read) / Config.StudySpeedMultiplier;
                        sp.SendMessage(GlobalConstants.GeneralChatGroup,
                            $"You read the scroll of {NameOf(read)}, and it crumbles to dust. Meditate for about {mins:0.#} minutes to absorb what it taught you.",
                            EnumChatType.Notification);
                    }
                }

                string code = StudySlot(e);
                if (code == null || StudySlotSource(e) != "scroll") continue;
                if (Knows(e, code)) { ClearSlot(e); continue; }
                float minutes = Config.ScrollMinutesFor(code);
                AddStudy(sp, code, dt / 60f / minutes * Config.StudySpeedMultiplier, "scroll", "from a technique scroll");
            }
        }

        // ================= Witnessing (Developing) =================

        readonly Dictionary<string, long> lastSightingMs = new();

        /// <summary>Server: a player performed a jutsu (called from AbilitySystem). Nearby watchers may learn from it.</summary>
        public void OnJutsuPerformed(IServerPlayer caster, string code)
        {
            if (!Config.JutsuDiscoveryEnabled || !Config.WitnessEnabled || code == null || caster?.Entity == null) return;
            if (JutsuCatalog.Get(code) == null || JutsuCategories.IsBasic(code)) return;
            var ce = caster.Entity;
            bool secret = JutsuCategories.IsSecret(code);
            long now = sapi.World.ElapsedMilliseconds;

            foreach (IServerPlayer obs in sapi.World.AllOnlinePlayers)
            {
                var oe = obs.Entity;
                if (obs == caster || oe == null || !oe.Alive || oe.Pos.Dimension != ce.Pos.Dimension) continue;
                double dist = oe.Pos.XYZ.DistanceTo(ce.Pos.XYZ);
                if (dist > Config.WitnessRange || !Sees(oe, ce)) continue;
                if (KnownSet(oe).Contains(code) || CanSelfStudy(oe, code)) continue;

                ClanHooks.FireWitnessed(obs, ce, code);
                if (secret && !ClanHooks.CanWitnessSecret(oe, code)) continue;
                if (RequirementBlock(oe, code) != null) continue;

                string key = obs.PlayerUID + "/" + code;
                if (lastSightingMs.TryGetValue(key, out long last) && now - last < 4000) continue;
                lastSightingMs[key] = now;
                AddSighting(obs, code, Math.Max(1, (int)Math.Round(ClanHooks.WitnessSpeed(oe, code))));
            }
        }

        /// <summary>Server: count sightings; at WitnessSightings the jutsu opens for self-study.</summary>
        public void AddSighting(IServerPlayer obs, string code, int n)
        {
            var oe = obs.Entity;
            int seen = Sightings(oe, code) + n;
            EnsureSub(oe, "seen").SetInt(code, seen);
            oe.WatchedAttributes.MarkPathDirty(AttrKey);
            if (seen < Config.WitnessSightings)
            {
                if (seen == 1 || seen == Config.WitnessSightings - 1)
                    obs.SendMessage(GlobalConstants.GeneralChatGroup,
                        $"You watch {NameOf(code)} closely ({seen}/{Config.WitnessSightings} sightings to work it out yourself).", EnumChatType.Notification);
                return;
            }
            UnlockSelfStudy(obs, code);
        }

        public void UnlockSelfStudy(IServerPlayer obs, string code)
        {
            var oe = obs.Entity;
            var self = List(oe, "selfstudy");
            if (self.Contains(code)) return;
            self.Add(code);
            SetList(oe, "selfstudy", self);
            var ab = AbilitySystem.Get(code);
            int lvl = SkillSystem.GetLevel(oe, ab.Skill);
            float need = SkillSystem.XpForLevel(chakra.Config, ab.Skill, lvl + (int)Config.DevelopLevels(JutsuCatalog.Get(code)?.Rank)) - SkillSystem.XpForLevel(chakra.Config, ab.Skill, lvl);
            need = Math.Max(1f, need * Config.WitnessXpMultiplier);
            EnsureSub(oe, "selfneed").SetFloat(code, need);
            if (StudyProgress(oe, code) <= 0f) SetStudy(oe, code, 0.0001f);
            string skillName = SkillSystem.Skills.FirstOrDefault(s => s.Code == ab.Skill)?.Name ?? ab.Skill;
            obs.SendMessage(GlobalConstants.GeneralChatGroup,
                $"You have seen {NameOf(code)} enough to work it out on your own. Earn about {need:0} {skillName} XP to learn it (lessons and scrolls still help).",
                EnumChatType.Notification);
        }

        void SelfStudyXp(IServerPlayer sp, string skill, float xp)
        {
            var e = sp.Entity;
            foreach (var code in List(e, "selfstudy").ToList())
            {
                if (AbilitySystem.Get(code)?.Skill != skill) continue;
                float need = SubTree(e, "selfneed")?.GetFloat(code) ?? 0f;
                if (need <= 0) continue;
                AddStudy(sp, code, xp / need * ClanHooks.WitnessSpeed(e, code) * Config.StudySpeedMultiplier, "witness", "worked out from watching it used");
            }
        }

        /// <summary>The observer faces the caster (within about 60 degrees) and no solid block is in between.</summary>
        bool Sees(Entity observer, Entity target)
        {
            Vec3d eye = observer.Pos.XYZ.AddCopy(0, observer.LocalEyePos?.Y ?? 1.5, 0);
            Vec3d at = target.Pos.XYZ.AddCopy(0, (target.SelectionBox?.Y2 ?? 1.6) * 0.6, 0);
            Vec3d to = at - eye;
            double len = to.Length();
            if (len < 0.5) return true;
            to.Mul(1.0 / len);
            var view = observer.Pos.GetViewVector();
            if (view.X * to.X + view.Y * to.Y + view.Z * to.Z < 0.5) return false;
            var ba = sapi.World.BlockAccessor;
            var pos = new BlockPos(observer.Pos.Dimension);
            for (double d = 1; d < len - 0.5; d += 0.5)
            {
                var p = eye + to * d;
                pos.Set((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z));
                var boxes = ba.GetBlock(pos)?.GetCollisionBoxes(ba, pos);
                if (boxes != null && boxes.Any(b => (b.X2 - b.X1) * (b.Y2 - b.Y1) * (b.Z2 - b.Z1) > 0.5f)) return false;
            }
            return true;
        }

        // ================= Ticks =================

        void OnStudyTick(float dt)
        {
            try { LessonTick(dt); } catch (Exception ex) { sapi.Logger.Warning("[shinobiarts] lesson tick: {0}", ex.Message); }
            try { ScrollTick(dt); } catch (Exception ex) { sapi.Logger.Warning("[shinobiarts] scroll tick: {0}", ex.Message); }
            try { LibraryTick(dt); } catch (Exception ex) { sapi.Logger.Warning("[shinobiarts] library tick: {0}", ex.Message); }
        }

        /// <summary>Find a jutsu by code, English or Japanese name (case, spaces and long vowels ignored).</summary>
        public static string ResolveJutsu(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string want = Simplify(text);
            foreach (var j in JutsuCatalog.All)
            {
                if (j.Code == null) continue;
                if (Simplify(j.Code) == want || Simplify(j.English) == want || (j.Romaji != null && Simplify(j.Romaji) == want)
                    || Simplify(j.DisplayName) == want) return j.Code;
            }
            return null;
        }

        static string Simplify(string s)
        {
            if (s == null) return "";
            var sb = new System.Text.StringBuilder();
            foreach (char c0 in s.ToLowerInvariant())
            {
                char c = c0 switch { 'ō' => 'o', 'ū' => 'u', 'ā' => 'a', 'ī' => 'i', 'ē' => 'e', _ => c0 };
                if (c >= 'a' && c <= 'z' || c >= '0' && c <= '9') sb.Append(c);
            }
            return sb.ToString().Replace("ou", "o").Replace("uu", "u");
        }

        public static string JutsuName(string code) => NameOf(code);

        // ================= Admin =================

        public void SaveConfig() { try { sapi.StoreModConfig(Config, "shinobiarts-learning.json"); } catch { } }

        public void SetOwnerVillage(string code, int? villageId)
        {
            if (SecretEntry(code) is not SecretJutsuEntry entry) return;
            entry.VillageId = villageId;
            // "none" must stick: stop the discoverer's village from adopting it again.
            entry.NoVillage = villageId == null;
            Save();
        }

        /// <summary>Forget the discovery of a Secret jutsu so it can be discovered again. Players who know it keep it.</summary>
        public bool ResetSecret(string code)
        {
            if (!registry.Secrets.Remove(code)) return false;
            registry.Approvals.Remove(code);
            Save();
            return true;
        }
    }
}
