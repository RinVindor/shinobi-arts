using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>Who may know or pass on a jutsu: Basic is known by everyone, Open can be learned and taught, Secret and Forbidden limit teaching and writing it down.</summary>
    public enum JutsuCategory
    {
        Basic,
        Open,
        Secret,
        Forbidden
    }

    /// <summary>
    /// The category of every jutsu, read from the server's config file (defaults filled in and saved back)
    /// and synced to clients.
    /// </summary>
    public static class JutsuCategories
    {
        /// <summary>Mod config file that holds the category of each jutsu.</summary>
        public const string File = "shinobiarts-jutsu-categories.json";

        /// <summary>Jutsu code to category; jutsu not in it use <see cref="Default"/>.</summary>
        private static Dictionary<string, JutsuCategory> map = new Dictionary<string, JutsuCategory>();

        /// <summary>When off, every jutsu counts as Basic (no discovery or teaching needed).</summary>
        public static bool DiscoveryOn = true;

        /// <summary>Jutsu that were Basic under the old defaults besides bolts and rank E.</summary>
        private static readonly HashSet<string> basicByDefault = new HashSet<string> { AbilitySystem.ChakraRunning, AbilitySystem.WaterWalking, AbilitySystem.TreeClimbing, SwimmingJutsu.Code, TaijutsuTechniques.KeikaiUchi, ChakraLeaping.Code, StarterGenjutsu.Shitsukentou, StarterGenjutsu.MistServant, FuinSeals.LockRelease, FuinSeals.ElementalSeal, ChakraSenseSystem.SenseCode };

        /// <summary>Jutsu a saved file may still list as Open that are now Basic.</summary>
        private static readonly HashSet<string> becameBasic = new HashSet<string> { FuinSeals.ElementalSeal };

        /// <summary>Jutsu that default to Secret.</summary>
        private static readonly HashSet<string> secretByDefault = new HashSet<string> { HiddenMistJutsu.Code, TerrainJutsu.EarthWall, TerrainJutsu.WaterWave, Genjutsu.HellViewing, TaijutsuTechniques.Shundou };

        /// <summary>Before 0.83.0: the default category (kept to work out which jutsu a player already knew).</summary>
        public static JutsuCategory OldDefault(JutsuInfo j)
        {
            if (j.Code.StartsWith("bolt-") || j.Rank == "E" || basicByDefault.Contains(j.Code) || (ElementalBeatdown.Get(j.Code) is BeatdownVariant bd && bd.Bloodline == null))
            {
                return JutsuCategory.Basic;
            }
            return secretByDefault.Contains(j.Code) ? JutsuCategory.Secret : JutsuCategory.Open;
        }

        /// <summary>
        /// The default category: ND20 rank-1 jutsu and the own-nature Elemental Beatdown bolts are Basic (known by everyone). Level-up
        /// pool jutsu are Open. Everything else is Open, or Secret where it was Secret before (Secret and Forbidden only
        /// limit who may teach or write it down).
        /// </summary>
        public static JutsuCategory Default(JutsuInfo j)
        {
            if (j.Code.StartsWith("bolt-"))
            {
                return JutsuCategory.Basic;
            }
            JutsuPath path = JutsuRanks.PathOf(j.Code);
            if (path == JutsuPath.Rank1 || path == JutsuPath.OwnNature)
            {
                return JutsuCategory.Basic;
            }
            if (path != JutsuPath.Pool && secretByDefault.Contains(j.Code))
            {
                return JutsuCategory.Secret;
            }
            return JutsuCategory.Open;
        }

        /// <summary>Jutsu that were Basic on this server before 0.83.0 (filled by LoadServer). Players keep these as known.</summary>
        public static readonly HashSet<string> PreviousBasic = new HashSet<string>();

        /// <summary>Bumped when the defaults change in a way that must rewrite the saved file once.</summary>
        const string VersionKey = "_version";
        const string CurrentVersion = "83";
        /// <summary>The PreviousBasic list, kept in the file so players who join after the first 0.83.0 start still keep them.</summary>
        const string PrevBasicKey = "_prebasic082";

        /// <summary>
        /// Category of a jutsu. Bloodline, clan and summoning-contract jutsu are always Basic: they are gated by
        /// those instead.
        /// </summary>
        public static JutsuCategory Get(string code)
        {
            if (!DiscoveryOn || code == null)
            {
                return JutsuCategory.Basic;
            }
            NinjaAbility ability = AbilitySystem.Get(code);
            if (ability != null && (ability.Bloodline != null || ability.Clan != null || ability.Contract != null))
            {
                return JutsuCategory.Basic;
            }
            if (map.TryGetValue(code, out var category))
            {
                return category;
            }
            JutsuInfo info = JutsuCatalog.Get(code);
            if (info != null)
            {
                return Default(info);
            }
            return JutsuCategory.Basic;
        }

        public static bool IsBasic(string code) => Get(code) == JutsuCategory.Basic;
        public static bool IsSecret(string code) => Get(code) >= JutsuCategory.Secret;

        public static string Label(JutsuCategory c) => c switch
        {
            JutsuCategory.Secret => "Secret (Hijutsu)",
            JutsuCategory.Forbidden => "Forbidden (Kinjutsu)",
            _ => c.ToString()
        };

        /// <summary>
        /// Server: read the category file, fill in defaults for jutsu it does not list, upgrade older files once,
        /// and write it back sorted.
        /// </summary>
        public static void LoadServer(ICoreAPI api)
        {
            Dictionary<string, string> stored = null;
            try
            {
                stored = api.LoadModConfig<Dictionary<string, string>>(File);
            }
            catch (Exception ex)
            {
                api.Logger.Warning("[shinobiarts] Could not read {0}, using defaults: {1}", File, ex.Message);
            }
            if (stored == null)
            {
                stored = new Dictionary<string, string>();
            }
            bool upgrade = !(stored.TryGetValue(VersionKey, out var ver) && ver == CurrentVersion);
            Dictionary<string, JutsuCategory> categories = new Dictionary<string, JutsuCategory>();
            SortedDictionary<string, string> toSave = new SortedDictionary<string, string>();
            PreviousBasic.Clear();
            foreach (JutsuInfo jutsu in JutsuCatalog.All)
            {
                if (jutsu.Code == null || categories.ContainsKey(jutsu.Code))
                {
                    continue;
                }
                // Bloodline and clan jutsu are not listed in the file (see Get).
                NinjaAbility ability = AbilitySystem.Get(jutsu.Code);
                if (ability == null || (ability.Bloodline == null && ability.Clan == null))
                {
                    JutsuCategory category = Default(jutsu);
                    bool saved = stored.TryGetValue(jutsu.Code, out var savedText) && Enum.TryParse<JutsuCategory>(savedText, ignoreCase: true, out var parsed);
                    JutsuCategory savedCat = saved ? (JutsuCategory)Enum.Parse(typeof(JutsuCategory), savedText, ignoreCase: true) : OldDefault(jutsu);
                    if (saved && savedCat == JutsuCategory.Open && becameBasic.Contains(jutsu.Code))
                    {
                        savedCat = JutsuCategory.Basic;
                    }
                    if (upgrade && savedCat == JutsuCategory.Basic)
                    {
                        PreviousBasic.Add(jutsu.Code);
                    }
                    if (saved)
                    {
                        // Files from before 0.83.0 are upgraded once: Basic/Open follow the ND20-rank rules; a server's
                        // Secret/Forbidden stay, except that level-up pool jutsu must be Open to be offered.
                        if (!upgrade || savedCat >= JutsuCategory.Secret)
                        {
                            category = savedCat;
                        }
                        if (upgrade && JutsuRanks.IsPool(jutsu.Code) && savedCat >= JutsuCategory.Secret && !secretByDefault.Contains(jutsu.Code))
                        {
                            category = savedCat;
                        }
                        else if (upgrade && JutsuRanks.IsPool(jutsu.Code))
                        {
                            category = JutsuCategory.Open;
                        }
                    }
                    else if (savedText != null)
                    {
                        api.Logger.Warning("[shinobiarts] {0}: unknown category '{1}' for {2}, using {3}", File, savedText, jutsu.Code, category);
                    }
                    categories[jutsu.Code] = category;
                    toSave[jutsu.Code] = category.ToString();
                }
            }
            toSave[VersionKey] = CurrentVersion;
            if (!upgrade && stored.TryGetValue(PrevBasicKey, out var prev) && prev != null)
            {
                foreach (string c in prev.Split(',', StringSplitOptions.RemoveEmptyEntries)) PreviousBasic.Add(c.Trim());
            }
            toSave[PrevBasicKey] = string.Join(",", PreviousBasic.OrderBy(c => c));
            map = categories;
            try
            {
                api.StoreModConfig(toSave, File);
            }
            catch
            {
                // Saving the file back is a convenience; the categories are already in effect.
            }
        }

        /// <summary>The map as sent to clients.</summary>
        public static Dictionary<string, int> ForSync() => map.ToDictionary(kv => kv.Key, kv => (int)kv.Value);

        /// <summary>Client: take the server's map.</summary>
        public static void ApplySync(Dictionary<string, int> m, bool discoveryOn)
        {
            map = m?.ToDictionary(kv => kv.Key, kv => (JutsuCategory)kv.Value) ?? new();
            DiscoveryOn = discoveryOn;
        }
    }
}
