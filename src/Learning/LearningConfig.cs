using System;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// Jutsu learning settings, saved to VintagestoryData\ModConfig\shinobiarts-learning.json.
    /// Each jutsu's category (Basic, Open, Secret, Forbidden) is in shinobiarts-jutsu-categories.json.
    /// Edit those files and restart the world to apply changes.
    /// </summary>
    public class LearningConfig
    {
        /// <summary>Settings version, used to apply default changes to older files once.</summary>
        public int ConfigVersion = 0;

        // ---- Discovery ----

        /// <summary>
        /// When false, jutsu unlock by skill level alone, as before 0.45 (every jutsu acts as Basic).
        /// </summary>
        public bool JutsuDiscoveryEnabled = true;

        /// <summary>A level-up can offer a jutsu on every Nth level of a skill line (2 = levels 2, 4, 6 ...).</summary>
        public int DiscoveryEveryLevels = 1;

        /// <summary>Chance (0 to 1) that one of those level-ups offers a jutsu.</summary>
        public float DiscoveryChance = 1f;

        /// <summary>How many jutsu one offer lets the player pick from (1 to 4).</summary>
        public int OffersPerPrompt = 1;

        /// <summary>How likely a Secret or Forbidden jutsu is picked compared with an Open one (Open = 1).</summary>
        public float SecretJutsuWeight = 0.3f;

        /// <summary>
        /// Skill levels' worth of XP (in the jutsu's skill line, counted from the level you accept at)
        /// needed to finish developing a jutsu, by rank.
        /// </summary>
        public int DevelopLevelsRankE = 1, DevelopLevelsRankD = 1, DevelopLevelsRankC = 2,
                   DevelopLevelsRankB = 3, DevelopLevelsRankA = 4, DevelopLevelsRankS = 5;

        /// <summary>
        /// Development points needed per ND20 rank to finish a jutsu accepted from a level-up offer (rank 3 = 3 x this).
        /// Chakra spent on jutsu of the same skill line gives that many points to every jutsu in progress in that line,
        /// and chakra regained while meditating gives that many points to every jutsu in progress when you stand up.
        /// Changing this keeps each jutsu's progress as a share of the new total.
        /// </summary>
        public float DevelopPointsPerRank = 300f;

        /// <summary>Minutes of lessons per ND20 rank (rank 4 = 80 minutes, before the teacher's mastery bonus).</summary>
        public float TeachMinutesPerRank = 20f;

        /// <summary>Minutes of meditation per ND20 rank to absorb a scroll after reading it (the scroll is destroyed when read).</summary>
        public float ScrollMinutesPerRank = 30f;

        /// <summary>Real-world days an offer or an accepted jutsu stays reserved for you. After that it returns to the pool.</summary>
        public float ReservationDays = 7f;

        /// <summary>
        /// Real-world days after which a Secret jutsu returns to the pool when every player who knows it has
        /// been offline that long (0 = never). Those players keep it; another player may then discover it too.
        /// </summary>
        public float LostJutsuAfterDays = 30f;

        /// <summary>Tell the whole server (without naming the jutsu) when a Secret jutsu is developed.</summary>
        public bool AnnounceDiscoveries = true;

        /// <summary>
        /// When updating a world from before 0.45, players who already used the mod keep every jutsu they had
        /// unlocked. When false, Secret and Forbidden jutsu are left in the pool instead.
        /// </summary>
        public bool GrandfatherSecretJutsu = true;

        // ---- Declining an offer ----

        /// <summary>Rewards a player may pick when declining an offer: any of "chakra", "health", "point".</summary>
        public string[] DeclineRewards = { "chakra", "health", "point" };

        /// <summary>Max chakra gained per "chakra" decline reward (the normal chakra cap still applies).</summary>
        public float DeclineChakra = 5f;

        /// <summary>Max health gained per "health" decline reward.</summary>
        public float DeclineHealth = 1f;

        /// <summary>Most max chakra one player can ever gain from declining (0 = no limit). Declined chakra also raises the chakra cap.</summary>
        public float DeclineChakraCap = 0f;

        /// <summary>Most max health one player can ever gain from declining (0 = no limit).</summary>
        public float DeclineHealthCap = 0f;

        /// <summary>Ability points per "point" decline reward, in the skill line that made the offer.</summary>
        public int DeclinePoints = 1;

        // ---- Teaching ----

        /// <summary>How close (blocks) teacher and student must stay during a lesson.</summary>
        public float TeachRange = 16f;

        /// <summary>Minutes of lessons a student needs to learn a jutsu, by rank (before the teacher's mastery bonus).</summary>
        public float TeachMinutesRankE = 2f, TeachMinutesRankD = 3f, TeachMinutesRankC = 5f,
                     TeachMinutesRankB = 8f, TeachMinutesRankA = 12f, TeachMinutesRankS = 20f;

        /// <summary>Chakra per minute a lesson costs the teacher and the student (each).</summary>
        public float TeachChakraPerMinute = 6f;

        /// <summary>Skill XP per minute of teaching, given to the teacher in the jutsu's skill line.</summary>
        public float TeachXpPerMinute = 3f;

        /// <summary>Lesson speed bonus per mastery rank the teacher has in the jutsu (0.2 = +20% per rank, Master = double).</summary>
        public float TeacherRankSpeed = 0.2f;

        /// <summary>A Master-rank teacher gives this much progress for free when a lesson starts (ND20's free success).</summary>
        public float MasterHeadStart = 0.25f;

        /// <summary>Only the Kage (or the discoverer, when no village owns it) may teach or write down a Secret jutsu.</summary>
        public bool TeachingKageOnly = false;

        /// <summary>Seconds a lesson survives with the two players too far apart before it ends.</summary>
        public float LessonOutOfRangeSeconds = 30f;

        // ---- Technique scrolls ----

        public bool ScrollsEnabled = true;

        /// <summary>A scroll is used up when its reader finishes learning from it.</summary>
        public bool ScrollConsumed = true;

        /// <summary>Scroll study speed compared with a lesson (0.5 = half as fast).</summary>
        public float ScrollSpeed = 0.5f;

        /// <summary>Chakra spent to write a scroll.</summary>
        public float ScrollWriteChakra = 20f;

        /// <summary>Fūinjutsu skill XP for writing a technique scroll (0.57).</summary>
        public float ScrollWriteFuinjutsuXp = 4f;

        /// <summary>Outsiders can learn a Secret jutsu from a scroll they got hold of (stolen, traded).</summary>
        public bool AllowStolenScrolls = false;

        // ---- Witnessing (Developing, ND20) ----

        public bool WitnessEnabled = false;

        /// <summary>How close (blocks) you must be to see a jutsu well enough to learn from it.</summary>
        public float WitnessRange = 20f;

        /// <summary>Times you must see an Open jutsu used before you can study it on your own.</summary>
        public int WitnessSightings = 5;

        /// <summary>
        /// Self-study after witnessing needs this many times the XP that developing an offered jutsu needs
        /// (2 = twice as slow).
        /// </summary>
        public float WitnessXpMultiplier = 2f;

        /// <summary>Study progress (lessons, scrolls, witnessing) not touched for this many real days resets (0 = never).</summary>
        public float StudyResetDays = 30f;

        /// <summary>Testing: multiplies all study speed. Set with /sa learnspeed; 1 = normal.</summary>
        public float StudySpeedMultiplier = 1f;

        // ---- More ways to learn (0.57) ----

        /// <summary>Sealed ancient scrolls (ruin loot vessels, treasure hunter traders) reveal a random Open jutsu when opened.</summary>
        public bool AncientScrollsEnabled = true;

        /// <summary>How likely an ancient scroll holds a jutsu of each rank (relative weights).</summary>
        public float AncientWeightRankE = 3f, AncientWeightRankD = 3f, AncientWeightRankC = 2f,
                     AncientWeightRankB = 1f, AncientWeightRankA = 0.4f, AncientWeightRankS = 0.15f;

        /// <summary>Ancient scrolls favour jutsu the opener can actually learn (nature known, skill level reached) by this factor.</summary>
        public float AncientFitBonus = 3f;

        /// <summary>Village and clan libraries: members donate written scrolls and study them without using them up.</summary>
        public bool LibrariesEnabled = true;

        /// <summary>Library study speed compared with a lesson (same scale as ScrollSpeed).</summary>
        public float LibrarySpeed = 0.5f;

        /// <summary>
        /// Library study only works while meditating inside your hidden village's borders (or within
        /// LibraryRange of the library spot the Kage set with /jutsu library place).
        /// </summary>
        public bool LibraryNeedsVillageGrounds = true;

        /// <summary>Blocks from the library spot (when one is set) that count as "at the library".</summary>
        public float LibraryRange = 24f;

        /// <summary>Who may donate scrolls to a village library: "member" (anyone in the village) or "officer" (Kage and Advisors).</summary>
        public string LibraryDepositRank = "member";

        /// <summary>Most students an Academy instructor (or the Kage) can teach at the same time.</summary>
        public int InstructorMaxStudents = 4;

        /// <summary>Lesson speed bonus for an instructor teaching inside their own village (0.5 = +50%).</summary>
        public float InstructorVillageSpeed = 0.5f;

        /// <summary>Instructors may teach the village's Secret jutsu even when TeachingKageOnly is on.</summary>
        public bool InstructorsTeachSecrets = true;

        /// <summary>
        /// Chakra a teacher pays per student in a group lesson, as a share of TeachChakraPerMinute
        /// (the first student always costs full price).
        /// </summary>
        public float GroupLessonChakraShare = 0.5f;

        /// <summary>Lesson minutes for a jutsu (ND20 rank x TeachMinutesPerRank).</summary>
        public float TeachMinutesFor(string code) => Math.Max(0.1f, JutsuRanks.RankOf(code) * TeachMinutesPerRank);

        /// <summary>Meditation minutes to absorb a read scroll (ND20 rank x ScrollMinutesPerRank).</summary>
        public float ScrollMinutesFor(string code) => Math.Max(0.1f, JutsuRanks.RankOf(code) * ScrollMinutesPerRank);

        public float TeachMinutes(string rank) => rank switch
        {
            "E" => TeachMinutesRankE,
            "D" => TeachMinutesRankD,
            "C" => TeachMinutesRankC,
            "B" => TeachMinutesRankB,
            "A" => TeachMinutesRankA,
            "S" => TeachMinutesRankS,
            _ => TeachMinutesRankC
        };

        public float AncientWeight(string rank) => rank switch
        {
            "E" => AncientWeightRankE,
            "D" => AncientWeightRankD,
            "C" => AncientWeightRankC,
            "B" => AncientWeightRankB,
            "A" => AncientWeightRankA,
            "S" => AncientWeightRankS,
            _ => AncientWeightRankC
        };

        public float DevelopLevels(string rank) => rank switch
        {
            "E" => DevelopLevelsRankE,
            "D" => DevelopLevelsRankD,
            "C" => DevelopLevelsRankC,
            "B" => DevelopLevelsRankB,
            "A" => DevelopLevelsRankA,
            "S" => DevelopLevelsRankS,
            _ => DevelopLevelsRankC
        };

        public static LearningConfig Load(ICoreAPI api, string file)
        {
            LearningConfig cfg = null;
            try
            {
                cfg = api.LoadModConfig<LearningConfig>(file);
            }
            catch (Exception e)
            {
                api.Logger.Warning("[shinobiarts] Could not read {0}, using defaults: {1}", file, e.Message);
            }

            cfg ??= new LearningConfig();
            cfg.DiscoveryEveryLevels = Math.Max(1, cfg.DiscoveryEveryLevels);
            cfg.DiscoveryChance = Math.Clamp(cfg.DiscoveryChance, 0f, 1f);
            cfg.OffersPerPrompt = Math.Clamp(cfg.OffersPerPrompt, 1, 4);
            cfg.SecretJutsuWeight = Math.Max(0f, cfg.SecretJutsuWeight);
            cfg.ReservationDays = Math.Max(0.01f, cfg.ReservationDays);
            cfg.LostJutsuAfterDays = Math.Max(0f, cfg.LostJutsuAfterDays);
            cfg.DeclineRewards ??= new[] { "point" };
            cfg.DeclineChakra = Math.Max(0f, cfg.DeclineChakra);
            cfg.DeclineHealth = Math.Max(0f, cfg.DeclineHealth);
            cfg.DeclinePoints = Math.Max(0, cfg.DeclinePoints);
            cfg.DeclineChakraCap = Math.Max(0f, cfg.DeclineChakraCap);
            cfg.DeclineHealthCap = Math.Max(0f, cfg.DeclineHealthCap);
            cfg.TeachRange = Math.Max(2f, cfg.TeachRange);
            cfg.TeachChakraPerMinute = Math.Max(0f, cfg.TeachChakraPerMinute);
            cfg.ScrollSpeed = Math.Max(0.01f, cfg.ScrollSpeed);
            cfg.WitnessRange = Math.Max(2f, cfg.WitnessRange);
            cfg.WitnessSightings = Math.Max(1, cfg.WitnessSightings);
            cfg.WitnessXpMultiplier = Math.Max(0.05f, cfg.WitnessXpMultiplier);
            cfg.StudySpeedMultiplier = Math.Max(0.01f, cfg.StudySpeedMultiplier);
            cfg.LessonOutOfRangeSeconds = Math.Max(2f, cfg.LessonOutOfRangeSeconds);
            cfg.LibrarySpeed = Math.Max(0.01f, cfg.LibrarySpeed);
            cfg.LibraryRange = Math.Max(2f, cfg.LibraryRange);
            cfg.LibraryDepositRank = cfg.LibraryDepositRank?.Trim().ToLowerInvariant() == "officer" ? "officer" : "member";
            cfg.InstructorMaxStudents = Math.Clamp(cfg.InstructorMaxStudents, 1, 16);
            cfg.InstructorVillageSpeed = Math.Max(0f, cfg.InstructorVillageSpeed);
            cfg.GroupLessonChakraShare = Math.Clamp(cfg.GroupLessonChakraShare, 0f, 1f);
            cfg.AncientFitBonus = Math.Max(1f, cfg.AncientFitBonus);
            // Config version 0 wrote 50 / 10 as defaults; there is no limit now.
            if (cfg.ConfigVersion < 1) { cfg.DeclineChakraCap = 0f; cfg.DeclineHealthCap = 0f; }
            if (cfg.ConfigVersion < 2)
            {
                // Config version 2: an offer on every level-up, learning by watching removed,
                // libraries lend scrolls instead of teaching from them.
                cfg.DiscoveryEveryLevels = 1;
                cfg.DiscoveryChance = 1f;
                cfg.OffersPerPrompt = 1;
                cfg.WitnessEnabled = false;
                cfg.ScrollConsumed = true;
            }
            cfg.DevelopPointsPerRank = Math.Max(1f, cfg.DevelopPointsPerRank);
            cfg.TeachMinutesPerRank = Math.Max(0.1f, cfg.TeachMinutesPerRank);
            cfg.ScrollMinutesPerRank = Math.Max(0.1f, cfg.ScrollMinutesPerRank);
            cfg.ConfigVersion = 3;

            try { api.StoreModConfig(cfg, file); } catch { }
            return cfg;
        }
    }
}
