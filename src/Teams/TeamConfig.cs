using System;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>Server settings for teams, allies and who is safe from whose genjutsu (ModConfig/shinobiarts-teams.json).</summary>
    public class TeamConfig
    {
        /// <summary>Most players in one team, the leader included.</summary>
        public int MaxTeamSize = 6;

        /// <summary>Hours an unanswered team or ally request stays open.</summary>
        public int RequestExpiryHours = 72;

        /// <summary>Minutes before a player who was declined can ask the same player again.</summary>
        public int DeclineCooldownMinutes = 10;

        /// <summary>A player's genjutsu passes over their teammates.</summary>
        public bool ProtectTeamFromGenjutsu = true;

        /// <summary>A player's genjutsu passes over their allies.</summary>
        public bool ProtectAlliesFromGenjutsu = true;

        /// <summary>A player's genjutsu passes over members of their own player clan.</summary>
        public bool ProtectClanFromGenjutsu = true;

        /// <summary>A player's genjutsu passes over members of their own village.</summary>
        public bool ProtectVillageFromGenjutsu = true;

        public static TeamConfig Load(ICoreAPI api, string file)
        {
            TeamConfig cfg = null;
            try
            {
                cfg = api.LoadModConfig<TeamConfig>(file);
            }
            catch (Exception e)
            {
                // Leave the broken file as it is, so its owner can repair it.
                api.Logger.Warning("[shinobiarts] Could not read {0}, using defaults: {1}", file, e.Message);
                return new TeamConfig();
            }

            cfg ??= new TeamConfig();
            cfg.MaxTeamSize = Math.Clamp(cfg.MaxTeamSize, 2, 20);
            cfg.RequestExpiryHours = Math.Max(1, cfg.RequestExpiryHours);
            cfg.DeclineCooldownMinutes = Math.Max(0, cfg.DeclineCooldownMinutes);
            api.StoreModConfig(cfg, file);
            return cfg;
        }
    }
}
