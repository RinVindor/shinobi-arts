using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    // ---------------- Packets (own channel, so other systems' packet lists stay untouched) ----------------

    /// <summary>Server to client: the category map and whether discovery is on.</summary>
    [ProtoContract]
    public class LearningSyncPacket
    {
        [ProtoMember(1)] public Dictionary<string, int> Categories;
        [ProtoMember(2)] public bool DiscoveryOn;
    }

    /// <summary>Server to client: open the offer window (only when the player asked to see it).</summary>
    [ProtoContract]
    public class JutsuOfferPacket
    {
        [ProtoMember(1)] public string[] Codes;
        [ProtoMember(2)] public string Skill;
        /// <summary>Rewards the player may still pick when declining ("chakra", "health", "point").</summary>
        [ProtoMember(3)] public string[] Rewards;
        [ProtoMember(4)] public float DeclineChakra;
        [ProtoMember(5)] public float DeclineHealth;
        [ProtoMember(6)] public int DeclinePoints;
    }

    /// <summary>Client to server: accept one offered jutsu, decline and take a reward, or ask to see the offer.</summary>
    [ProtoContract]
    public class JutsuOfferAnswerPacket
    {
        [ProtoMember(1)] public string Accept;
        [ProtoMember(2)] public string DeclineReward;
        /// <summary>The player clicked the offer in the Overview tab: send it back with Open set.</summary>
        [ProtoMember(3)] public bool Show;
    }

    /// <summary>Server save data: who discovered which Secret jutsu, and what is reserved.</summary>
    public class JutsuRegistryData
    {
        public Dictionary<string, SecretJutsuEntry> Secrets = new();
        public Dictionary<string, JutsuReservation> Reservations = new();
        /// <summary>Last time each player was online (UTC), for returning lost Secret jutsu.</summary>
        public Dictionary<string, DateTime> LastSeen = new();
        /// <summary>Forbidden jutsu: students approved by the owner's Kage (jutsu code -> player uids).</summary>
        public Dictionary<string, List<string>> Approvals = new();
        /// <summary>0.57: scrolls kept in libraries, by library key ("village:3" or "clan:uchiha").</summary>
        public Dictionary<string, List<LibraryScroll>> Libraries = new();
        /// <summary>0.57: where each village's library stands (library key -> x,y,z); unset = anywhere in the village.</summary>
        public Dictionary<string, double[]> LibrarySpots = new();
        /// <summary>0.57: Academy instructors per village id ("3" -> player uids).</summary>
        public Dictionary<string, List<string>> Instructors = new();
    }

    public class LibraryScroll
    {
        public string Code;
        public string Author;
        public string DonorUid;
        public string DonorName;
        public DateTime DonatedUtc;
        public bool Ancient;
    }

    public class SecretJutsuEntry
    {
        public string DiscovererUid;
        public string DiscovererName;
        public DateTime DiscoveredUtc;
        /// <summary>Hidden village id of the discoverer when it was developed (null when they had none).</summary>
        public int? VillageId;
        /// <summary>Everyone who knows it (discoverer, grandfathered players, later students).</summary>
        public List<string> KnowerUids = new();
        public bool Grandfathered;
        /// <summary>Heritage clan that owns it instead of (or as well as) the village, or null (hook for clan jutsu).</summary>
        public string OwnerClan;
        /// <summary>Technique scrolls written of it. A Secret jutsu with scrolls about never returns to the pool.</summary>
        public int ScrollsWritten;
        /// <summary>An admin removed the owner: don't hand it to the discoverer's village again.</summary>
        public bool NoVillage;
    }

    public class JutsuReservation
    {
        public string Uid;
        public DateTime UntilUtc;
    }

    /// <summary>
    /// Jutsu learning, Phase 1: players know jutsu instead of every jutsu unlocking by level.
    /// Basic jutsu still unlock by level. Open, Secret and Forbidden jutsu are learned by discovery:
    /// some skill level-ups offer a random jutsu from the pool; accepting reserves it, and it is learned
    /// once enough XP is earned in that skill line. Secret jutsu can be discovered once per server.
    /// Declining an offer gives max chakra, max health or an ability point instead.
    ///
    /// Stored on the player in "shinobiarts:learning":
    ///   known (comma list), dev (code), devxp, devneed (float), offer (comma list), offerskill,
    ///   declchakra, declhealth (float totals), migrated (bool)
    /// Server registry: savegame key "shinobiarts-jutsuregistry" (JSON).
    /// </summary>
    public partial class JutsuLearning : ModSystem
    {
        public const string AttrKey = "shinobiarts:learning";
        public const string ChannelName = "shinobiarts-learning";
        const string SaveKey = "shinobiarts-jutsuregistry";
        const string ConfigFile = "shinobiarts-learning.json";
        const string HealthModKey = "shinobiarts:declines";

        public LearningConfig Config { get; private set; }

        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        SkillSystem skills;
        ChakraSystem chakra;
        JutsuRegistryData registry = new();
        readonly Random rand = new();
        GuiDialogJutsuOffer offerDlg;
        static JutsuLearning server;

        public override double ExecuteOrder() => 0.35; // after the catalog-owning systems and villages

        // ================= Reading (both sides) =================

        static ITreeAttribute Tree(Entity e) => e?.WatchedAttributes.GetTreeAttribute(AttrKey);

        static List<string> List(Entity e, string key)
        {
            string s = Tree(e)?.GetString(key);
            return string.IsNullOrEmpty(s) ? new List<string>() : s.Split(',').Where(x => x.Length > 0).ToList();
        }

        public static List<string> GetKnown(Entity e) => List(e, "known");

        /// <summary>Max chakra gained from declining offers; it also raises the player's chakra cap.</summary>
        public static float DeclinedChakra(Entity e) => Tree(e)?.GetFloat("declchakra") ?? 0f;

        // Knows() runs whenever a key, tooltip or hotbar slot checks a lock, so the parsed set is cached per entity.
        static readonly System.Collections.Concurrent.ConcurrentDictionary<long, (string Raw, HashSet<string> Set)> knownCache = new();
        static HashSet<string> KnownSet(Entity e)
        {
            if (e == null) return new HashSet<string>();
            string raw = Tree(e)?.GetString("known") ?? "";
            if (knownCache.TryGetValue(e.EntityId, out var c) && ReferenceEquals(c.Raw, raw) || (c.Raw == raw && c.Set != null)) return c.Set;
            var set = new HashSet<string>(raw.Split(',').Where(x => x.Length > 0));
            knownCache[e.EntityId] = (raw, set);
            return set;
        }
        public static List<string> GetOffer(Entity e) => List(e, "offer");
        public static string GetOfferSkill(Entity e) => Tree(e)?.GetString("offerskill");
        /// <summary>
        /// Jutsu accepted from level-up offers and still being developed ("devs" tree code -> points needed,
        /// "devsxp" tree code -> points earned). Many can be in progress at once.
        /// </summary>
        public static List<(string Code, float Progress)> GetDevelopments(Entity e)
            => GetDevelopmentPoints(e).Select(d => (d.Code, d.Need <= 0 ? 0f : Math.Clamp(d.Got / d.Need, 0f, 1f))).ToList();

        /// <summary>Every jutsu in development with its points earned and needed.</summary>
        public static List<(string Code, float Got, float Need)> GetDevelopmentPoints(Entity e)
        {
            var list = new List<(string, float, float)>();
            var needs = Tree(e)?.GetTreeAttribute("devs");
            var xps = Tree(e)?.GetTreeAttribute("devsxp");
            if (needs != null)
                foreach (var kv in needs)
                {
                    float need = (kv.Value as FloatAttribute)?.value ?? 0f;
                    list.Add((kv.Key, Math.Min(need, xps?.GetFloat(kv.Key) ?? 0f), need));
                }
            return list;
        }

        public static bool IsDeveloping(Entity e, string code) => code != null && Tree(e)?.GetTreeAttribute("devs")?.HasAttribute(code) == true;

        /// <summary>First jutsu in development (kept for older callers), or null.</summary>
        public static string GetDeveloping(Entity e) => GetDevelopments(e).Select(x => x.Code).FirstOrDefault();

        public static float GetDevProgress(Entity e, string code)
        {
            foreach (var d in GetDevelopments(e)) if (d.Code == code) return d.Progress;
            return 0f;
        }

        public static float GetDevProgress(Entity e) => GetDevProgress(e, GetDeveloping(e));

        /// <summary>The one jutsu being learned from a teacher or a scroll ("slot"), and where from ("slotsrc": teacher or scroll).</summary>
        public static string StudySlot(Entity e) => Tree(e)?.GetString("slot");
        public static string StudySlotSource(Entity e) => Tree(e)?.GetString("slotsrc");

        /// <summary>True when the player has learned this jutsu (Basic jutsu never need learning).</summary>
        public static bool Knows(Entity e, string code) => JutsuCategories.IsBasic(code) || KnownSet(e).Contains(code);

        /// <summary>
        /// True when the jutsu is on the player's learned list (not just Basic). A learned jutsu stays usable
        /// even when its unlock level is above the player's skill level (levels shrank in 0.83.0).
        /// </summary>
        public static bool KnowsExplicitly(Entity e, string code) => code != null && KnownSet(e).Contains(code);

        /// <summary>Whether the jutsu shows in this player's lists: Basic, learned, or being developed.</summary>
        public static bool Visible(Entity e, string code)
            => TestMode.On(e) || Knows(e, code) || IsDeveloping(e, code) || StudyProgress(e, code) > 0f || CanSelfStudy(e, code) || StudySlot(e) == code;

        /// <summary>Lock text for a jutsu the player hasn't learned, or null when it is learned.</summary>
        public static string NotLearnedReason(Entity e, string code)
        {
            if (Knows(e, code)) return null;
            if (IsDeveloping(e, code)) return $"Still developing ({GetDevProgress(e, code) * 100:0}%). Spend chakra on jutsu of its skill line, or meditate, to finish.";
            if (StudySlot(e) == code) return StudySlotSource(e) == "scroll"
                ? $"Absorbing it from a scroll ({StudyProgress(e, code) * 100:0}%). Meditate to finish."
                : $"Learning it from a teacher ({StudyProgress(e, code) * 100:0}%). Keep taking lessons.";
            if (CanSelfStudy(e, code)) return $"Studying it on your own after seeing it used ({StudyProgress(e, code) * 100:0}%). Earn XP in its skill line to finish.";
            if (StudyProgress(e, code) > 0f) return $"Partly learned ({StudyProgress(e, code) * 100:0}%). Keep taking lessons or reading its scroll.";
            return JutsuRanks.IsPool(code)
                ? "Not learned yet. It can be offered when you level up its skill, or taught by someone who knows it."
                : "Not learned yet. Learn it from a teacher, or find its scroll (ancient scrolls turn up in ruins).";
        }

        // ================= Setup =================

        public override void Start(ICoreAPI api)
        {
            api.RegisterItemClass("ShinobiTechniqueScroll", typeof(ItemTechniqueScroll));
            api.Network.RegisterChannel(ChannelName)
                .RegisterMessageType<LearningSyncPacket>()
                .RegisterMessageType<JutsuOfferPacket>()
                .RegisterMessageType<JutsuOfferAnswerPacket>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            server = this;
            Config = LearningConfig.Load(api, ConfigFile);
            JutsuCategories.DiscoveryOn = Config.JutsuDiscoveryEnabled;
            JutsuCategories.LoadServer(api);
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills.OnXpGained += OnXpGained;

            api.Network.GetChannel(ChannelName).SetMessageHandler<JutsuOfferAnswerPacket>(OnAnswer);
            api.Event.SaveGameLoaded += Load;
            api.Event.GameWorldSave += Save;
            api.Event.PlayerNowPlaying += OnJoin;
            api.Event.PlayerDisconnect += p => { Seen(p.PlayerUID); StopLesson(p.PlayerUID, $"{p.PlayerName} left, so the lesson ended. Progress is kept."); };
            api.Event.RegisterGameTickListener(OnHousekeeping, 30000);
            api.Event.RegisterGameTickListener(OnStudyTick, 2000);

            LearningCommands.Register(api, this);
            RegisterSourceCommands(api);
        }

        public override void Dispose() { if (server == this) server = null; base.Dispose(); }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Network.GetChannel(ChannelName)
                .SetMessageHandler<LearningSyncPacket>(p => JutsuCategories.ApplySync(p.Categories, p.DiscoveryOn))
                .SetMessageHandler<JutsuOfferPacket>(OnOfferPacket);
        }

        // ================= Server: save data =================

        void Load()
        {
            try
            {
                var bytes = sapi.WorldManager.SaveGame.GetData(SaveKey);
                if (bytes != null && bytes.Length > 0)
                    registry = JsonConvert.DeserializeObject<JutsuRegistryData>(Encoding.UTF8.GetString(bytes)) ?? new();
            }
            catch (Exception ex)
            {
                sapi.Logger.Error("[shinobiarts] Could not read the jutsu registry: {0}", ex.Message);
                registry = new();
            }
            registry.Secrets ??= new();
            registry.Reservations ??= new();
            registry.LastSeen ??= new();
            registry.Approvals ??= new();
            registry.Libraries ??= new();
            registry.LibrarySpots ??= new();
            registry.Instructors ??= new();
            foreach (var s in registry.Secrets.Values) s.KnowerUids ??= new();
        }

        void Save()
        {
            sapi.WorldManager.SaveGame.StoreData(SaveKey, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(registry)));
        }

        void Seen(string uid) { if (uid != null) registry.LastSeen[uid] = DateTime.UtcNow; }

        /// <summary>Who discovered a Secret jutsu, or null if it is still in the pool.</summary>
        public SecretJutsuEntry SecretEntry(string code) => registry.Secrets.TryGetValue(code, out var s) ? s : null;
        public IReadOnlyDictionary<string, SecretJutsuEntry> Secrets => registry.Secrets;

        // ================= Server: player state =================

        static ITreeAttribute EnsureTree(Entity e)
        {
            var t = Tree(e);
            if (t == null) { t = new TreeAttribute(); e.WatchedAttributes[AttrKey] = t; }
            return t;
        }

        static void SetList(Entity e, string key, IEnumerable<string> values)
        {
            EnsureTree(e).SetString(key, string.Join(",", values));
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        /// <summary>Server: the player learns a jutsu (discovery, teaching, admin). Registers Secret jutsu.</summary>
        public void Learn(IServerPlayer sp, string code, bool announce, bool grandfathered = false, string source = "admin")
        {
            var e = sp.Entity;
            var known = GetKnown(e);
            if (!known.Contains(code)) { known.Add(code); SetList(e, "known", known); }

            if (JutsuCategories.IsSecret(code))
            {
                var entry = SecretEntry(code);
                if (entry == null)
                {
                    entry = new SecretJutsuEntry
                    {
                        DiscovererUid = sp.PlayerUID,
                        DiscovererName = sp.PlayerName,
                        DiscoveredUtc = DateTime.UtcNow,
                        VillageId = VillageOf(sp.PlayerUID),
                        Grandfathered = grandfathered
                    };
                    registry.Secrets[code] = entry;
                    if (announce && Config.AnnounceDiscoveries)
                    {
                        string where = VillageName(sp.PlayerUID);
                        sapi.SendMessageToGroup(GlobalConstants.GeneralChatGroup,
                            where == null ? "A new secret technique has been developed." : $"A new secret technique has been developed in {where}.",
                            EnumChatType.Notification);
                    }
                }
                if (!entry.KnowerUids.Contains(sp.PlayerUID)) entry.KnowerUids.Add(sp.PlayerUID);
            }
            registry.Reservations.Remove(code);
            ClearStudy(e, code);
            RemoveDev(e, code);
            if (StudySlot(e) == code) ClearSlot(e);
            Save();
            ClanHooks.FireLearned(sp, code, grandfathered ? "migration" : source);
        }

        /// <summary>Server: the player forgets a jutsu (admin).</summary>
        public void Forget(IServerPlayer sp, string code)
        {
            var e = sp.Entity;
            var known = GetKnown(e);
            if (known.Remove(code)) SetList(e, "known", known);
            if (SecretEntry(code) is SecretJutsuEntry entry)
            {
                entry.KnowerUids.Remove(sp.PlayerUID);
                if (entry.KnowerUids.Count == 0) registry.Secrets.Remove(code);
            }
            RemoveDev(e, code);
            if (StudySlot(e) == code) ClearSlot(e);
            Save();
        }

        /// <summary>Before 0.83.0: the single jutsu in development.</summary>
        static void ClearOldDev(Entity e)
        {
            var t = EnsureTree(e);
            t.RemoveAttribute("dev"); t.RemoveAttribute("devxp"); t.RemoveAttribute("devneed");
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        static void AddDev(Entity e, string code, float need, float xp = 0f)
        {
            var t = EnsureTree(e);
            var needs = t.GetTreeAttribute("devs");
            if (needs == null) { needs = new TreeAttribute(); t["devs"] = needs; }
            var xps = t.GetTreeAttribute("devsxp");
            if (xps == null) { xps = new TreeAttribute(); t["devsxp"] = xps; }
            needs.SetFloat(code, Math.Max(1f, need));
            xps.SetFloat(code, Math.Max(0f, xp));
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        static void RemoveDev(Entity e, string code)
        {
            var t = Tree(e);
            if (t == null || code == null) return;
            t.GetTreeAttribute("devs")?.RemoveAttribute(code);
            t.GetTreeAttribute("devsxp")?.RemoveAttribute(code);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        static void SetSlot(Entity e, string code, string source)
        {
            var t = EnsureTree(e);
            t.SetString("slot", code);
            t.SetString("slotsrc", source);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        static void ClearSlot(Entity e)
        {
            var t = Tree(e);
            if (t == null) return;
            t.RemoveAttribute("slot"); t.RemoveAttribute("slotsrc");
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        void ClearOffer(Entity e)
        {
            foreach (var c in GetOffer(e))
                if (registry.Reservations.TryGetValue(c, out var r) && r.Uid == (e as EntityPlayer)?.PlayerUID && !IsDeveloping(e, c))
                    registry.Reservations.Remove(c);
            var t = EnsureTree(e);
            t.RemoveAttribute("offer"); t.RemoveAttribute("offerskill");
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        int? VillageOf(string uid)
        {
            try { return sapi.ModLoader.GetModSystem<VillageSystem>()?.GetVillageOf(uid)?.Id; }
            catch { return null; }
        }

        string VillageName(string uid)
        {
            try { return sapi.ModLoader.GetModSystem<VillageSystem>()?.GetVillageOf(uid)?.Name; }
            catch { return null; }
        }

        // ================= Server: joining (sync, migration, reopen offer) =================

        void OnJoin(IServerPlayer sp)
        {
            Seen(sp.PlayerUID);
            sapi.Network.GetChannel(ChannelName).SendPacket(new LearningSyncPacket
            {
                Categories = JutsuCategories.ForSync(),
                DiscoveryOn = Config.JutsuDiscoveryEnabled
            }, sp);

            var e = sp.Entity;
            if (e == null) return;
            if (!(Tree(e)?.GetBool("migrated") ?? false)) Migrate(sp);
            Migrate083(sp);
            RescaleDevs(e);
            // Skills move to the 50 x L^2 curve with a 50 cap, after Migrate083 has noted what the player could use.
            string curve = skills.MigrateCurve(e);
            if (curve != null)
            {
                skills.Resync(e, announce: false);
                sp.SendMessage(GlobalConstants.GeneralChatGroup,
                    "Ninja skills now go to level 50 and train more slowly (0.83.0). Your XP is kept: " + curve
                    + ". Perks you bought stay. Jutsu you already knew stay known.", EnumChatType.Notification);
            }
            ExpireStudy(sp);
            ApplyHealthBonus(e);

            // A Secret jutsu's reservation that ran out while they were away (Open jutsu are not reserved since 0.83.0).
            foreach (var (dev, _) in GetDevelopments(e))
            {
                if (!JutsuCategories.IsSecret(dev) || registry.Reservations.TryGetValue(dev, out var r) && r.Uid == sp.PlayerUID) continue;
                RemoveDev(e, dev);
                sp.SendMessage(GlobalConstants.GeneralChatGroup, $"Your work on {NameOf(dev)} faded while you were away; the idea returned to the pool.", EnumChatType.Notification);
            }
            var offer = GetOffer(e);
            if (offer.Count > 0)
            {
                if (offer.All(c => !JutsuCategories.IsSecret(c) || registry.Reservations.TryGetValue(c, out var rr) && rr.Uid == sp.PlayerUID))
                {
                    sp.SendMessage(GlobalConstants.GeneralChatGroup, OfferWaitingText(e), EnumChatType.Notification);
                }
                else ClearOffer(e);
            }
        }

        /// <summary>
        /// First join after the update: a player who already trained keeps every jutsu they had unlocked by
        /// level. A brand-new player starts with only Basic jutsu.
        /// </summary>
        void Migrate(IServerPlayer sp)
        {
            var e = sp.Entity;
            bool trained = SkillSystem.Skills.Any(s => SkillSystem.GetXp(e, s.Code) > 0f);
            int added = 0;
            if (trained)
            {
                foreach (var a in AbilitySystem.Abilities)
                {
                    if (JutsuCategories.IsBasic(a.Code) || JutsuCatalog.Get(a.Code) == null) continue;
                    if (!AbilitySystem.HasNature(e, a) || SkillSystem.GetLevel(e, a.Skill) < a.UnlockLevel) continue;
                    if (JutsuCategories.IsSecret(a.Code) && !Config.GrandfatherSecretJutsu) continue;
                    Learn(sp, a.Code, announce: false, grandfathered: true);
                    added++;
                }
            }
            EnsureTree(e).SetBool("migrated", true);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            if (added > 0)
                sp.SendMessage(GlobalConstants.GeneralChatGroup,
                    $"Jutsu are now learned instead of unlocking by level. You keep the {added} jutsu you had already unlocked.", EnumChatType.Notification);
        }

        /// <summary>
        /// Save migration to the 0.83.0 rules, once per player: (1) keep every jutsu that was usable under the old rules: Basic jutsu that
        /// are now learned (Chakra Swimming, Chakra Leaping ...) and jutsu above the player's new skill level
        /// stay known; (2) the old single jutsu in development moves to the new list with its progress.
        /// Runs before the skill levels shrink (SkillSystem calls the curve migration after this on join).
        /// </summary>
        void Migrate083(IServerPlayer sp)
        {
            var e = sp.Entity;
            var t = EnsureTree(e);
            if (t.GetBool("migrated083")) return;
            bool trained = SkillSystem.Skills.Any(s => SkillSystem.GetXp(e, s.Code) > 0f) || GetKnown(e).Count > 0;
            int added = 0;
            if (trained)
            {
                var known = GetKnown(e);
                foreach (var a in AbilitySystem.Abilities)
                {
                    if (known.Contains(a.Code) || JutsuCatalog.Get(a.Code) == null) continue;
                    if (!JutsuCategories.PreviousBasic.Contains(a.Code)) continue;
                    if (JutsuCategories.IsBasic(a.Code)) continue; // still Basic: nothing to keep
                    if (!AbilitySystem.HasNature(e, a)) continue;
                    int oldUnlock = JutsuRanks.OldUnlock.TryGetValue(a.Code, out int u) ? u : 0;
                    if (SkillSystem.GetLevel(e, a.Skill) < oldUnlock) continue;
                    known.Add(a.Code);
                    added++;
                }
                if (added > 0) SetList(e, "known", known);
            }
            string old = t.GetString("dev");
            if (old != null)
            {
                float frac = t.GetFloat("devneed") <= 0 ? 0f : Math.Clamp(t.GetFloat("devxp") / t.GetFloat("devneed"), 0f, 1f);
                float need = JutsuRanks.RankOf(old) * Config.DevelopPointsPerRank;
                if (!KnownSet(e).Contains(old)) AddDev(e, old, need, need * frac);
                ClearOldDev(e);
            }
            t.SetBool("migrated083", true);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            if (added > 0)
                sp.SendMessage(GlobalConstants.GeneralChatGroup,
                    $"Jutsu learning changed (0.83.0): you keep the {added} jutsu you could already use that now have to be learned.", EnumChatType.Notification);
        }

        // ================= Server: discovery =================

        static string NameOf(string code) => JutsuCatalog.Get(code)?.DisplayName ?? AbilitySystem.Get(code)?.Name ?? code;

        /// <summary>Development points a jutsu needs: its ND20 rank x DevelopPointsPerRank.</summary>
        float DevNeed(string code) => Math.Max(1f, JutsuRanks.RankOf(code) * Config.DevelopPointsPerRank);

        /// <summary>The skill line chakra spent on this jutsu develops, or null.</summary>
        static string SkillOf(string code)
            => code == null ? null : AbilitySystem.Get(code)?.Skill ?? JutsuCatalog.Get(code)?.Skill;

        /// <summary>Server: chakra was spent on a jutsu; every jutsu in development in that jutsu's skill line gains as many points.</summary>
        public static void OnJutsuChakra(Entity e, string jutsuCode, float amount)
        {
            if (server == null || amount <= 0f || e is not EntityPlayer) return;
            string skill = SkillOf(jutsuCode);
            if (skill != null) server.AddDevPoints(e, skill, amount);
        }

        /// <summary>Server: a meditation ended; every jutsu in development gains the chakra regained while seated.</summary>
        public static void OnMeditated(Entity e, float amount)
        {
            if (server == null || amount <= 0f || e is not EntityPlayer) return;
            server.AddDevPoints(e, null, amount);
        }

        /// <summary>Server: adds development points to the jutsu in progress in one skill line (null = every line) and finishes those that are done.</summary>
        void AddDevPoints(Entity e, string skill, float points)
        {
            if (!Config.JutsuDiscoveryEnabled || e is not EntityPlayer ep || ep.Player is not IServerPlayer sp) return;
            var needs = Tree(e)?.GetTreeAttribute("devs");
            var got = Tree(e)?.GetTreeAttribute("devsxp");
            if (needs == null || got == null || needs.Count == 0) return;
            points *= Config.StudySpeedMultiplier;
            var done = new List<string>();
            bool changed = false;
            foreach (var kv in needs.ToList())
            {
                if (skill != null && AbilitySystem.Get(kv.Key)?.Skill != skill) continue;
                float v = got.GetFloat(kv.Key) + points;
                got.SetFloat(kv.Key, v);
                changed = true;
                if (v >= ((kv.Value as FloatAttribute)?.value ?? 0f)) done.Add(kv.Key);
            }
            if (!changed) return;
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            foreach (var dev in done)
            {
                RemoveDev(e, dev);
                Learn(sp, dev, announce: true, source: "discovery");
                sp.SendMessage(GlobalConstants.GeneralChatGroup,
                    $"You have developed {NameOf(dev)}! It is in the Ninja Arts window (Jutsu and Hotbar tabs).", EnumChatType.Notification);
            }
        }

        /// <summary>
        /// Server, on join: brings every jutsu in development to its current target (rank x DevelopPointsPerRank),
        /// keeping its progress as a share. Moves saves from the XP-based targets (before 0.99.0) and follows config changes.
        /// </summary>
        void RescaleDevs(Entity e)
        {
            var needs = Tree(e)?.GetTreeAttribute("devs");
            var got = Tree(e)?.GetTreeAttribute("devsxp");
            if (needs == null || got == null) return;
            bool changed = false;
            foreach (var kv in needs.ToList())
            {
                float need = (kv.Value as FloatAttribute)?.value ?? 0f;
                float target = DevNeed(kv.Key);
                if (Math.Abs(need - target) < 0.01f) continue;
                float frac = need <= 0f ? 0f : Math.Clamp(got.GetFloat(kv.Key) / need, 0f, 1f);
                needs.SetFloat(kv.Key, target);
                got.SetFloat(kv.Key, frac * target);
                changed = true;
            }
            if (changed) e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        void OnXpGained(Entity e, string skill, float xp, int oldLevel, int newLevel)
        {
            if (!Config.JutsuDiscoveryEnabled || e is not EntityPlayer ep || ep.Player is not IServerPlayer sp) return;

            // Self-study of jutsu seen used nearby (witnessing).
            SelfStudyXp(sp, skill, xp);

            // A level-up may offer a new jutsu.
            if (newLevel <= oldLevel || GetOffer(e).Count > 0) return;
            bool milestone = false;
            for (int l = oldLevel + 1; l <= newLevel; l++) if (l % Config.DiscoveryEveryLevels == 0) milestone = true;
            if (!milestone || rand.NextDouble() >= Config.DiscoveryChance) return;
            TryOffer(sp, skill, force: false);
        }

        /// <summary>Jutsu this player could be offered in a skill line (null = every line).</summary>
        public List<NinjaAbility> Pool(IServerPlayer sp, string skill)
        {
            var e = sp.Entity;
            var known = GetKnown(e);
            var now = DateTime.UtcNow;
            return AbilitySystem.Abilities.Where(a =>
                (skill == null || a.Skill == skill)
                && JutsuCatalog.Get(a.Code) != null
                && JutsuRanks.IsPool(a.Code)   // Only level-up pool jutsu are offered
                && !JutsuCategories.IsBasic(a.Code)
                && !known.Contains(a.Code)
                && !IsDeveloping(e, a.Code)
                && StudySlot(e) != a.Code
                && AbilitySystem.HasNature(e, a)
                && SkillSystem.GetLevel(e, a.Skill) >= a.UnlockLevel
                && JutsuPrereqs.Missing(e, a.Code) == null
                && !(JutsuCategories.IsSecret(a.Code) && registry.Secrets.ContainsKey(a.Code))
                && !(registry.Reservations.TryGetValue(a.Code, out var r) && r.Uid != sp.PlayerUID && r.UntilUtc > now))
                .ToList();
        }

        /// <summary>Server: roll and send an offer. Returns false when the pool is empty.</summary>
        public bool TryOffer(IServerPlayer sp, string skill, bool force)
        {
            var e = sp.Entity;
            if (!force && GetOffer(e).Count > 0) return false;
            var pool = Pool(sp, skill);
            if (pool.Count == 0) return false;

            var picks = new List<NinjaAbility>();
            for (int i = 0; i < Config.OffersPerPrompt && pool.Count > 0; i++)
            {
                double total = pool.Sum(Weight), roll = rand.NextDouble() * total;
                var pick = pool[^1];
                foreach (var a in pool) { roll -= Weight(a); if (roll <= 0) { pick = a; break; } }
                picks.Add(pick);
                pool.Remove(pick);
            }

            ClearOffer(e);
            var until = DateTime.UtcNow.AddDays(Config.ReservationDays);
            foreach (var a in picks)
                if (JutsuCategories.IsSecret(a.Code)) registry.Reservations[a.Code] = new JutsuReservation { Uid = sp.PlayerUID, UntilUtc = until };
            SetList(e, "offer", picks.Select(a => a.Code));
            EnsureTree(e).SetString("offerskill", skill ?? picks[0].Skill);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            Save();
            sp.SendMessage(GlobalConstants.GeneralChatGroup, OfferWaitingText(e), EnumChatType.Notification);
            return true;
        }

        double Weight(NinjaAbility a) => JutsuCategories.IsSecret(a.Code) ? Config.SecretJutsuWeight : 1.0;

        /// <summary>Rewards this player can still pick when declining.</summary>
        string[] RewardsFor(Entity e)
        {
            var t = Tree(e);
            return Config.DeclineRewards.Select(r => r?.ToLowerInvariant()).Where(r =>
                r == "chakra" ? Config.DeclineChakra > 0 && (Config.DeclineChakraCap <= 0 || (t?.GetFloat("declchakra") ?? 0) < Config.DeclineChakraCap) :
                r == "health" ? Config.DeclineHealth > 0 && (Config.DeclineHealthCap <= 0 || (t?.GetFloat("declhealth") ?? 0) < Config.DeclineHealthCap) :
                r == "point" && Config.DeclinePoints > 0).Distinct().ToArray();
        }

        /// <summary>Chat line for a pending offer. Offers never open a window by themselves; they wait in the Overview tab.</summary>
        string OfferWaitingText(Entity e) =>
            $"While training you glimpsed a new technique: {string.Join(" or ", GetOffer(e).Select(NameOf))}. "
            + "It waits in the Ninja Arts window (K), Overview tab, until you decide.";

        /// <summary>Opens the offer window for this player (the Overview tab's button and /jutsu offer).</summary>
        public void SendOffer(IServerPlayer sp)
        {
            var e = sp.Entity;
            var offer = GetOffer(e);
            if (offer.Count == 0) return;
            sapi.Network.GetChannel(ChannelName).SendPacket(new JutsuOfferPacket
            {
                Codes = offer.ToArray(),
                Skill = GetOfferSkill(e),
                Rewards = RewardsFor(e),
                DeclineChakra = Config.DeclineChakra,
                DeclineHealth = Config.DeclineHealth,
                DeclinePoints = Config.DeclinePoints
            }, sp);
        }

        void OnAnswer(IServerPlayer sp, JutsuOfferAnswerPacket p)
        {
            var e = sp.Entity;
            if (e == null || p == null) return;
            var offer = GetOffer(e);
            if (offer.Count == 0) return;
            if (p.Show)
            {
                SendOffer(sp);
                return;
            }
            string skill = GetOfferSkill(e);

            if (p.Accept != null)
            {
                if (!offer.Contains(p.Accept)) return;
                var ab = AbilitySystem.Get(p.Accept);
                if (ab == null) return;
                // ND20 rank x DevelopPointsPerRank points; many jutsu may be in progress at once.
                float need = DevNeed(p.Accept);

                foreach (var c in offer) if (c != p.Accept) registry.Reservations.Remove(c);
                var t = EnsureTree(e);
                t.RemoveAttribute("offer"); t.RemoveAttribute("offerskill");
                AddDev(e, p.Accept, need);
                bool secret = JutsuCategories.IsSecret(p.Accept);
                if (secret) registry.Reservations[p.Accept] = new JutsuReservation { Uid = sp.PlayerUID, UntilUtc = DateTime.UtcNow.AddDays(Config.ReservationDays) };
                Save();
                string skillName = SkillSystem.Skills.FirstOrDefault(s => s.Code == ab.Skill)?.Name ?? ab.Skill;
                sp.SendMessage(GlobalConstants.GeneralChatGroup,
                    $"You begin developing {NameOf(p.Accept)}. It needs {need:0} development points"
                    + (secret ? $" within {Config.ReservationDays:0.#} days" : "")
                    + $": every point of chakra you spend on {skillName} jutsu gives 1 point to each {skillName} jutsu you are developing, and chakra regained while meditating counts for all of them.",
                    EnumChatType.Notification);
                return;
            }

            string reward = p.DeclineReward?.ToLowerInvariant();
            if (reward == null || !RewardsFor(e).Contains(reward)) return;
            ClearOffer(e);
            var tree = EnsureTree(e);
            string msg;
            switch (reward)
            {
                case "chakra":
                    float room = Config.DeclineChakraCap <= 0 ? Config.DeclineChakra : Math.Min(Config.DeclineChakra, Config.DeclineChakraCap - tree.GetFloat("declchakra"));
                    float before = ChakraSystem.GetMax(e);
                    tree.SetFloat("declchakra", tree.GetFloat("declchakra") + room); // raises the chakra cap first (ChakraSystem.MaxCap)
                    chakra.AddMax(e, room);
                    float gained = ChakraSystem.GetMax(e) - before;
                    msg = $"You set the idea aside and focus on your reserves: +{gained:0.#} max chakra.";
                    break;
                case "health":
                    float add = Config.DeclineHealthCap <= 0 ? Config.DeclineHealth : Math.Min(Config.DeclineHealth, Config.DeclineHealthCap - tree.GetFloat("declhealth"));
                    tree.SetFloat("declhealth", tree.GetFloat("declhealth") + add);
                    ApplyHealthBonus(e);
                    msg = $"You set the idea aside and harden your body: +{add:0.#} max health.";
                    break;
                default:
                    SkillSystem.AddPoints(e, skill, Config.DeclinePoints);
                    string skillName = SkillSystem.Skills.FirstOrDefault(s => s.Code == skill)?.Name ?? skill;
                    msg = $"You set the idea aside and refine what you know: +{Config.DeclinePoints} {skillName} ability point(s).";
                    break;
            }
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            Save();
            sp.SendMessage(GlobalConstants.GeneralChatGroup, msg, EnumChatType.Notification);
        }

        /// <summary>Server: apply the max health earned from declining (stored on the player, re-applied on join).</summary>
        static void ApplyHealthBonus(Entity e)
        {
            float bonus = Tree(e)?.GetFloat("declhealth") ?? 0f;
            var health = e.GetBehavior<EntityBehaviorHealth>();
            if (health == null) return;
            health.SetMaxHealthModifiers(HealthModKey, bonus);
        }

        // ================= Server: housekeeping =================

        void OnHousekeeping(float dt)
        {
            var now = DateTime.UtcNow;
            bool changed = false;
            var online = new HashSet<string>(sapi.World.AllOnlinePlayers.Select(p => p.PlayerUID));
            foreach (var uid in online) registry.LastSeen[uid] = now;

            // Expired reservations: clear them from online players too.
            foreach (var kv in registry.Reservations.Where(kv => kv.Value.UntilUtc <= now).ToList())
            {
                registry.Reservations.Remove(kv.Key);
                changed = true;
                if (sapi.World.PlayerByUid(kv.Value.Uid) is IServerPlayer sp && sp.Entity != null && online.Contains(sp.PlayerUID))
                {
                    var e = sp.Entity;
                    if (IsDeveloping(e, kv.Key))
                    {
                        RemoveDev(e, kv.Key);
                        sp.SendMessage(GlobalConstants.GeneralChatGroup, $"You ran out of time to develop {NameOf(kv.Key)}; the idea returned to the pool.", EnumChatType.Notification);
                    }
                    if (GetOffer(e).Contains(kv.Key)) ClearOffer(e);
                }
            }

            // Secret jutsu whose every knower has been away too long return to the pool.
            if (Config.LostJutsuAfterDays > 0)
            {
                foreach (var kv in registry.Secrets.ToList())
                {
                    if (kv.Value.ScrollsWritten > 0) continue; // a scroll of it is out there
                    bool lost = kv.Value.KnowerUids.All(uid => !online.Contains(uid)
                        && (!registry.LastSeen.TryGetValue(uid, out var seen) || (now - seen).TotalDays > Config.LostJutsuAfterDays));
                    if (!lost) continue;
                    registry.Secrets.Remove(kv.Key);
                    changed = true;
                    sapi.Logger.Notification("[shinobiarts] Secret jutsu {0} returned to the pool (no knower online for {1} days).", kv.Key, Config.LostJutsuAfterDays);
                }
            }
            if (changed) Save();
        }

        // ================= Client =================

        /// <summary>Client: asks the server for the pending offer, which comes back as an open offer window.</summary>
        public void RequestOfferWindow()
        {
            capi?.Network.GetChannel(ChannelName).SendPacket(new JutsuOfferAnswerPacket { Show = true });
        }

        void OnOfferPacket(JutsuOfferPacket p)
        {
            if (p?.Codes == null || p.Codes.Length == 0) return;
            offerDlg?.TryClose();
            offerDlg = new GuiDialogJutsuOffer(capi, p,
                accept => capi.Network.GetChannel(ChannelName).SendPacket(new JutsuOfferAnswerPacket { Accept = accept }),
                reward => capi.Network.GetChannel(ChannelName).SendPacket(new JutsuOfferAnswerPacket { DeclineReward = reward }));
            offerDlg.TryOpen();
        }
    }
}
