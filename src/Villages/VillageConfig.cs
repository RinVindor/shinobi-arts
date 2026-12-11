using System;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// Hidden village settings, saved to VintagestoryData\ModConfig\shinobiarts-villages.json.
    /// Edit that file and restart the world to apply changes.
    /// </summary>
    public class VillageConfig
    {
        // ---- Founding ----

        /// <summary>When true, a new village waits for an admin (/hvadmin approve) before its land is protected.</summary>
        public bool RequireAdminApproval = false;

        /// <summary>Side length in blocks of a new village when /hv preview gives no size.</summary>
        public int DefaultVillageSize = 512;

        /// <summary>Smallest side length a village may have.</summary>
        public int MinVillageSize = 64;

        /// <summary>Largest side length a village may have.</summary>
        public int MaxVillageSize = 1024;

        /// <summary>Minimum distance in blocks between the borders of two villages.</summary>
        public int MinDistanceBetweenVillages = 5000;

        /// <summary>NPC land claims (traders) inside a new village don't block founding: the village claim
        /// leaves a hole around each one, NpcClaimMargin blocks wider than the NPC's own claim.</summary>
        public bool CutHolesForNpcClaims = true;

        /// <summary>Blocks of free space kept around each NPC claim hole.</summary>
        public int NpcClaimMargin = 1;

        /// <summary>Longest allowed village name.</summary>
        public int MaxNameLength = 32;

        // ---- Access ----

        /// <summary>New villages let every member build anywhere in the village. The Kage can change it with /hv set build.</summary>
        public bool MembersCanBuildByDefault = true;

        /// <summary>New villages let outsiders open doors, gates and trapdoors. The Kage can change it with /hv set doors.</summary>
        public bool OutsidersCanUseDoorsByDefault = false;

        /// <summary>New villages let outsiders use blocks (chests, crafting stations, levers...). The Kage can change it with /hv set blocks.</summary>
        public bool OutsidersCanUseBlocksByDefault = false;

        /// <summary>When false, only admins can change outsider door and block access (for servers that want one rule everywhere).</summary>
        public bool KageCanChangeOutsiderAccess = true;

        /// <summary>Protection level of village land claims. Players with a higher privilege level in creative mode can still build.</summary>
        public int ClaimProtectionLevel = 1;

        // ---- Members ----

        /// <summary>Hours before an unanswered invite expires.</summary>
        public int InviteExpiryHours = 72;

        /// <summary>Show "Entering Konohagakure" when a player crosses a village border.</summary>
        public bool ShowBorderMessages = true;

        // ---- Succession ----

        /// <summary>Real-world days a Kage may stay offline before the village can vote for a new one. 0 turns voting off.</summary>
        public int KageInactiveDays = 30;

        /// <summary>
        /// Real-world days a succession vote stays open. A candidate with votes from more than half the voters wins at once;
        /// when this time runs out, the candidate with the most votes wins.
        /// </summary>
        public int SuccessionVoteDays = 3;

        // ---- Clans (Phase 2) ----

        /// <summary>Longest allowed clan name.</summary>
        public int MaxClanNameLength = 24;

        /// <summary>Most clans one village may hold. 0 = no limit.</summary>
        public int MaxClansPerVillage = 0;

        /// <summary>
        /// Accepting a clan invite from another village moves the player into that village (marriage, moving in).
        /// When false, clans may only invite members of their own village.
        /// </summary>
        public bool ClanInvitesCrossVillages = true;

        /// <summary>New clans let villagers outside the clan open doors on clan land. The clan head can change it with /clan set doors.</summary>
        public bool VillagersUseClanDoorsByDefault = true;

        /// <summary>New clans let villagers outside the clan use blocks on clan land. The clan head can change it with /clan set blocks.</summary>
        public bool VillagersUseClanBlocksByDefault = false;

        // ---- Parcels (Phase 2) ----

        /// <summary>Smallest side length of any parcel.</summary>
        public int MinParcelSize = 4;

        /// <summary>Largest side length of a clan parcel.</summary>
        public int MaxClanParcelSize = 256;

        /// <summary>Most parcels one clan may hold. 0 = no limit.</summary>
        public int MaxParcelsPerClan = 3;

        /// <summary>Largest side length of a home parcel.</summary>
        public int MaxHomeSize = 64;

        /// <summary>Most homes one player may own.</summary>
        public int MaxHomesPerPlayer = 1;

        /// <summary>Largest side length of a communal parcel (village or clan building).</summary>
        public int MaxCommunalSize = 128;

        /// <summary>When true, the Kage and Advisors may also build on clan land (they never can inside homes).</summary>
        public bool VillageOfficersBuildOnClanLand = false;

        /// <summary>When true, a clan head may build inside the homes on their clan's land.</summary>
        public bool ClanHeadBuildsInHomes = false;

        /// <summary>Show a title when a player walks onto clan land or into a communal parcel.</summary>
        public bool ShowParcelMessages = true;

        // ---- Permit passes (Phase 2) ----

        /// <summary>Longest a permit pass may last, in real-world days. 0 = passes may be issued without an expiry.</summary>
        public int MaxPassDays = 0;

        // ---- Village headbands ----

        /// <summary>When true, two villages may carve the same or a near-identical emblem.</summary>
        public bool AllowSharedEmblems = false;

        /// <summary>When true, a genuine die used by someone who is not an Issuer of its village still makes genuine headbands.</summary>
        public bool StolenDieMakesGenuine = false;

        /// <summary>Fewest voxels an emblem must have carved.</summary>
        public int EmblemMinVoxels = 20;

        /// <summary>How different (0 to 1, share of carved voxels) an emblem must be from every other village's emblem.</summary>
        public float EmblemMinDifference = 0.25f;

        /// <summary>Seconds of hammering to bind a die or stamp a headband.</summary>
        public float StrikeSeconds = 1.5f;

        // ---- Village Hall ----

        /// <summary>Real-world days a clan head may stay offline before the clan can vote for a new head. 0 turns it off.</summary>
        public int ClanHeadInactiveDays = 30;

        /// <summary>Real-world days a motion stays open. It passes early with yes votes from more than half the voters,
        /// and at the end when it has more yes than no votes.</summary>
        public int MotionDays = 3;

        /// <summary>Days an exiled player can't rejoin the village or clan.</summary>
        public int ExileDays = 30;

        /// <summary>Most motions a village or clan may have open at once.</summary>
        public int MaxOpenMotions = 3;

        /// <summary>Hours a request to join a village stays open.</summary>
        public int JoinRequestHours = 72;

        /// <summary>Keep a vanilla player group (its own chat tab) for every village and every clan, with the members kept in sync.</summary>
        public bool VillageChatGroups = true;
        public bool ClanChatGroups = true;

        /// <summary>How many recent events each village and clan remembers for the Village Hall activity log.</summary>
        public int ActivityLogSize = 20;

        public static VillageConfig Load(ICoreAPI api, string file)
        {
            VillageConfig cfg = null;
            try
            {
                cfg = api.LoadModConfig<VillageConfig>(file);
            }
            catch (Exception e)
            {
                api.Logger.Warning("[shinobiarts] Could not read {0}, using defaults: {1}", file, e.Message);
            }

            cfg ??= new VillageConfig();
            cfg.MinVillageSize = Math.Max(16, cfg.MinVillageSize);
            cfg.MaxVillageSize = Math.Max(cfg.MinVillageSize, cfg.MaxVillageSize);
            cfg.DefaultVillageSize = Math.Clamp(cfg.DefaultVillageSize, cfg.MinVillageSize, cfg.MaxVillageSize);
            cfg.MinDistanceBetweenVillages = Math.Max(0, cfg.MinDistanceBetweenVillages);
            cfg.MaxNameLength = Math.Clamp(cfg.MaxNameLength, 3, 64);
            cfg.NpcClaimMargin = Math.Clamp(cfg.NpcClaimMargin, 0, 32);
            cfg.InviteExpiryHours = Math.Max(1, cfg.InviteExpiryHours);
            cfg.KageInactiveDays = Math.Max(0, cfg.KageInactiveDays);
            cfg.SuccessionVoteDays = Math.Max(1, cfg.SuccessionVoteDays);

            cfg.EmblemMinVoxels = Math.Clamp(cfg.EmblemMinVoxels, 1, 400);
            cfg.EmblemMinDifference = Math.Clamp(cfg.EmblemMinDifference, 0f, 1f);
            cfg.StrikeSeconds = Math.Clamp(cfg.StrikeSeconds, 0.2f, 10f);

            cfg.MaxClanNameLength = Math.Clamp(cfg.MaxClanNameLength, 3, 64);
            cfg.MaxClansPerVillage = Math.Max(0, cfg.MaxClansPerVillage);
            cfg.MinParcelSize = Math.Max(1, cfg.MinParcelSize);
            cfg.MaxClanParcelSize = Math.Max(cfg.MinParcelSize, cfg.MaxClanParcelSize);
            cfg.MaxParcelsPerClan = Math.Max(0, cfg.MaxParcelsPerClan);
            cfg.MaxHomeSize = Math.Max(cfg.MinParcelSize, cfg.MaxHomeSize);
            cfg.MaxHomesPerPlayer = Math.Max(1, cfg.MaxHomesPerPlayer);
            cfg.MaxCommunalSize = Math.Max(cfg.MinParcelSize, cfg.MaxCommunalSize);
            cfg.MaxPassDays = Math.Max(0, cfg.MaxPassDays);
            cfg.ClanHeadInactiveDays = Math.Max(0, cfg.ClanHeadInactiveDays);
            cfg.MotionDays = Math.Max(1, cfg.MotionDays);
            cfg.ExileDays = Math.Max(0, cfg.ExileDays);
            cfg.MaxOpenMotions = Math.Clamp(cfg.MaxOpenMotions, 1, 20);
            cfg.JoinRequestHours = Math.Max(1, cfg.JoinRequestHours);
            cfg.ActivityLogSize = Math.Clamp(cfg.ActivityLogSize, 0, 200);

            try { api.StoreModConfig(cfg, file); } catch { }
            return cfg;
        }
    }
}
