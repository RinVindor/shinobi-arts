using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>One line of a teammate's condition in the team display, such as Health.</summary>
    public sealed class TeamStat
    {
        /// <summary>Unique code with your mod id in front, e.g. "mymod:stamina".</summary>
        public string Code { get; init; }

        /// <summary>What players read, e.g. "Stamina".</summary>
        public string Name { get; init; }

        /// <summary>Lower comes first. Health is 0, Chakra Pool 10 and Satiety 20.</summary>
        public int Order { get; init; } = 100;

        /// <summary>Server: the player's current and maximum value, or null to leave the stat out for them. Called about once a second.</summary>
        public System.Func<IServerPlayer, (float current, float max)?> Read { get; init; }

        /// <summary>The lowest share of the maximum (0 to 1) each word stands for. Null uses Full, High, Half, Low and Empty.</summary>
        public IReadOnlyList<(float share, string word)> Words { get; init; }
    }

    /// <summary>
    /// Server-side hook for other mods: a stat registered here shows for every teammate in the team display.
    /// Shinobi Arts sends it to the team, draws it and switches it between words and numbers.
    /// Register in StartServerSide; the list is emptied when the server stops.
    /// </summary>
    public static class TeamStatsApi
    {
        /// <summary>API version; goes up when the API changes in a way callers must notice.</summary>
        public const int Version = 1;

        static readonly (float share, string word)[] DefaultWords = { (0.95f, "Full"), (0.65f, "High"), (0.35f, "Half"), (0.05f, "Low"), (0f, "Empty") };

        static readonly Dictionary<string, TeamStat> Stats = new Dictionary<string, TeamStat>();
        static readonly HashSet<string> Failed = new HashSet<string>();

        /// <summary>Adds a stat, or replaces the one with the same code.</summary>
        public static void Register(TeamStat stat)
        {
            if (string.IsNullOrEmpty(stat?.Code) || string.IsNullOrEmpty(stat.Name) || stat.Read == null)
                throw new ArgumentException("A team stat needs a Code, a Name and a Read function.", nameof(stat));
            Stats[stat.Code] = stat;
            Failed.Remove(stat.Code);
        }

        /// <summary>Takes a stat out again. False when there was none with this code.</summary>
        public static bool Unregister(string code) => Stats.Remove(code);

        /// <summary>Every registered stat in display order.</summary>
        internal static List<TeamStat> All => Stats.Values.OrderBy(s => s.Order).ThenBy(s => s.Code, StringComparer.Ordinal).ToList();

        internal static bool HasFailed(string code) => Failed.Contains(code);

        internal static void Reset()
        {
            Stats.Clear();
            Failed.Clear();
        }

        /// <summary>Reads a stat for a player. One that throws is logged once and stays off until it is registered again.</summary>
        internal static (float current, float max)? Read(TeamStat stat, IServerPlayer player, ILogger logger)
        {
            if (HasFailed(stat.Code)) return null;
            try
            {
                var reading = stat.Read(player);
                return reading is var (current, max) && float.IsFinite(current) && float.IsFinite(max) && max > 0 ? reading : null;
            }
            catch (Exception e)
            {
                Failed.Add(stat.Code);
                logger?.Error("[shinobiarts] The team stat {0} failed and is switched off: {1}", stat.Code, e);
                return null;
            }
        }

        /// <summary>The word for a share of the maximum.</summary>
        internal static string WordFor(TeamStat stat, float share)
        {
            var words = stat.Words?.Count > 0 ? stat.Words : DefaultWords;
            var steps = words.OrderByDescending(w => w.share).ToList();
            int step = steps.FindIndex(w => share >= w.share);
            return (step >= 0 ? steps[step] : steps[^1]).word;
        }
    }
}
