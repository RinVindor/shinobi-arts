using System;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>This player's own choices for the team display (ModConfig/shinobiarts-teamhud.json).</summary>
    public class TeamHudConfig
    {
        public const string FileName = "shinobiarts-teamhud.json";

        public bool Enabled = true;

        /// <summary>Show stats as numbers (12 / 15) instead of words (Injured).</summary>
        public bool Numbers = false;

        /// <summary>Show a picture of how each teammate looked when you last saw them.</summary>
        public bool Faces = true;

        /// <summary>Moves the display from the middle of the right edge: right is positive.</summary>
        public int OffsetX = 0;

        /// <summary>Moves the display from the middle of the right edge: down is positive.</summary>
        public int OffsetY = 0;

        public static TeamHudConfig Load(ICoreAPI api)
        {
            TeamHudConfig config = null;
            try
            {
                config = api.LoadModConfig<TeamHudConfig>(FileName);
            }
            catch (Exception e)
            {
                // Leave the broken file as it is, so its owner can repair it.
                api.Logger.Warning("[shinobiarts] Could not read {0}, using defaults: {1}", FileName, e.Message);
                return new TeamHudConfig();
            }
            config ??= new TeamHudConfig();
            config.Save(api);
            return config;
        }

        public void Save(ICoreAPI api)
        {
            try { api.StoreModConfig(this, FileName); }
            catch (Exception e) { api.Logger.Warning("[shinobiarts] Could not save {0}: {1}", FileName, e.Message); }
        }
    }
}
