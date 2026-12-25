using System;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// NPC shinobi and rogue camp settings, saved to VintagestoryData\ModConfig\shinobiarts-npc.json.
    /// Kept apart from shinobiarts.json so NPC balance can change without touching player jutsu settings.
    /// </summary>
    public class NpcConfig
    {
        public const string FileName = "shinobiarts-npc.json";

        /// <summary>Settings version, used to apply balance changes to older config files once.</summary>
        public int ConfigVersion = 0;
        public const int CurrentConfigVersion = 2;

        // ---- Camps in the world ----
        /// <summary>Rogue camps appear in newly generated land. Off = only admins place them (/sa npc camp place).</summary>
        public bool CampsInWorldgen = true;
        /// <summary>Chance for each newly generated 32 x 32 chunk column to hold a camp (before the spacing rules).</summary>
        public float CampChancePerChunk = 0.0004f;
        /// <summary>No two camps closer than this many blocks.</summary>
        public int CampMinSpacing = 1500;
        /// <summary>No camp closer than this to the world spawn point.</summary>
        public int CampMinDistanceFromSpawn = 250;
        /// <summary>Largest height difference (blocks) allowed across a camp's ground.</summary>
        public int CampMaxSlope = 3;
        /// <summary>Genin in a camp besides its Chunin leader (random between min and max).</summary>
        public int CampGeninMin = 2;
        public int CampGeninMax = 3;
        /// <summary>A fallen camp member comes back after this many in-game hours (random between min and max), like vanilla villagers.</summary>
        public float ReviveMinHours = 24f;
        public float ReviveMaxHours = 72f;
        /// <summary>Nobody comes back while a player is this close to the camp.</summary>
        public float ReviveNoPlayerRange = 32f;
        /// <summary>Chance that a camp's chest holds a sealed technique scroll.</summary>
        public float CampScrollChance = 0.35f;
        /// <summary>Chance that the leader carries a sealed technique scroll when defeated.</summary>
        public float LeaderScrollChance = 0.25f;

        // ---- Behaviour ----
        /// <summary>Rogues notice a player in survival mode within this many blocks (half while the player sneaks).</summary>
        public float AggroRange = 14f;
        /// <summary>Rogues give up a chase this far from their camp and walk back.</summary>
        public float LeashRange = 28f;
        /// <summary>Rogues wander this far from their camp when nobody is around.</summary>
        public float WanderRange = 8f;
        /// <summary>Walking speed (a player walks at about 0.03); sprinting in a fight is 1.6 times this.</summary>
        public float MoveSpeed = 0.032f;
        /// <summary>Seconds per hand seal while weaving: Genin, Chunin.</summary>
        public float GeninSealSeconds = 0.55f;
        public float ChuninSealSeconds = 0.4f;
        /// <summary>Seconds between kunai or shuriken throws.</summary>
        public float ThrowCooldownSeconds = 4f;
        /// <summary>Seconds between melee swings.</summary>
        public float MeleeCooldownSeconds = 1.2f;
        /// <summary>Health share below which a rogue drops a smoke bomb and backs off (once per fight).</summary>
        public float RetreatHealthShare = 0.35f;
        /// <summary>Chance that a hit is dodged with Kawarimi (once per fight).</summary>
        public float KawarimiChance = 0.5f;

        // ---- Ranks ----
        public float GeninHealth = 16f;
        public float ChuninHealth = 26f;
        public float GeninChakra = 40f;
        public float ChuninChakra = 80f;
        /// <summary>Chakra regained per second.</summary>
        public float ChakraRegenPerSecond = 0.4f;
        /// <summary>Melee damage with a held weapon.</summary>
        public float GeninMeleeDamage = 2.5f;
        public float ChuninMeleeDamage = 3.5f;
        /// <summary>Elemental jutsu damage, as a share of a player Beginner's damage.</summary>
        public float GeninJutsuPower = 0.8f;
        public float ChuninJutsuPower = 1f;
        /// <summary>Seconds a Chunin's Hell Viewing holds a player.</summary>
        public float HellViewingSeconds = 3f;
        /// <summary>Seconds between a Chunin's Hell Viewing casts.</summary>
        public float HellViewingCooldownSeconds = 25f;

        public void Migrate()
        {
            if (ReviveMaxHours < ReviveMinHours) ReviveMaxHours = ReviveMinHours;
            if (CampGeninMax < CampGeninMin) CampGeninMax = CampGeninMin;
            CampChancePerChunk = Math.Clamp(CampChancePerChunk, 0f, 1f);
            if (ConfigVersion == 1)
            {
                // Config version 2: camps are rare. Only untouched old defaults change.
                if (Math.Abs(CampChancePerChunk - 0.004f) < 0.00001f) CampChancePerChunk = 0.0004f;
                if (CampMinSpacing == 400) CampMinSpacing = 1500;
            }
            CampMinSpacing = Math.Max(0, CampMinSpacing);
            ConfigVersion = CurrentConfigVersion;
        }

        public static NpcConfig Load(ICoreAPI api)
        {
            NpcConfig cfg;
            try
            {
                cfg = api.LoadModConfig<NpcConfig>(FileName) ?? new NpcConfig();
            }
            catch (Exception ex)
            {
                api.Logger.Warning("[shinobiarts] Could not read {0} ({1}); using defaults.", FileName, ex.Message);
                cfg = new NpcConfig();
            }
            cfg.Migrate();
            try { api.StoreModConfig(cfg, FileName); } catch { /* read-only folder: keep going */ }
            return cfg;
        }
    }
}
