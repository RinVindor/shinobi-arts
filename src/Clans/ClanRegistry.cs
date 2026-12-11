using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>One heritage clan from config/shinobiarts-clans.json.</summary>
    public class ClanDef
    {
        public string Code;
        public string Name;
        public string Village;
        /// <summary>"admin": only /shinobi clan can give it (every clan for now).</summary>
        public string GrantedBy = "admin";
        /// <summary>Kekkei Genkai given to a player who joins the clan (Hyūga: byakugan, Yuki: ice).</summary>
        public string[] Bloodlines = Array.Empty<string>();
        /// <summary>Eye bloodlines that make the holder a member: born with the Byakugan = Hyūga.</summary>
        public string[] Doujutsu = Array.Empty<string>();
        public string Description;
    }

    public class ClanRegistryFile
    {
        [JsonProperty("clans")]
        public List<ClanDef> Clans = new List<ClanDef>();
    }

    /// <summary>
    /// Heritage clan registry, replacing the hard-coded ClanHooks.Known list.
    /// The data lives in the mod asset shinobiarts:config/shinobiarts-clans.json so client and server
    /// read the same list. Built-in defaults are used until assets load, and when the file is missing
    /// or broken. A clan code that jutsu rely on but the file drops is added back from the defaults.
    /// </summary>
    public static class ClanRegistry
    {
        public const string AssetPath = "config/shinobiarts-clans.json";

        static ClanDef D(string code, string name, string village, string[] bloodlines = null, string[] eyes = null, string desc = null) => new ClanDef
        {
            Code = code,
            Name = name,
            Village = village,
            Bloodlines = bloodlines ?? Array.Empty<string>(),
            Doujutsu = eyes ?? Array.Empty<string>(),
            Description = desc
        };

        public static readonly ClanDef[] Defaults =
        {
            D("akimichi", "Akimichi", "Konohagakure"),
            D("aburame", "Aburame", "Konohagakure"),
            D("hyuuga", "Hyūga", "Konohagakure", new[] { KekkeiGenkai.Byakugan }, new[] { KekkeiGenkai.Byakugan }),
            D("inuzuka", "Inuzuka", "Konohagakure"),
            D("nara", "Nara", "Konohagakure"),
            D("uchiha", "Uchiha", "Konohagakure", new[] { KekkeiGenkai.Sharingan }, new[] { KekkeiGenkai.Sharingan }),
            D("yamanaka", "Yamanaka", "Konohagakure"),
            D("yuki", "Yuki", "Kirigakure", new[] { KekkeiGenkai.Ice }),
            D("hoshigaki", "Hoshigaki", "Kirigakure"),
        };

        static ClanDef[] all = Defaults;
        static Dictionary<string, ClanDef> byCode;

        public static ClanDef[] All => all;

        public static ClanDef Get(string code)
        {
            if (code == null) return null;
            byCode ??= all.ToDictionary(c => c.Code);
            return byCode.TryGetValue(code, out var c) ? c : null;
        }

        public static bool Exists(string code) => Get(code) != null;

        /// <summary>The clan an eye bloodline belongs to (byakugan -> hyuuga), or null.</summary>
        public static string ClanOfDoujutsu(string bloodline)
        {
            if (bloodline == null) return null;
            return all.FirstOrDefault(c => c.Doujutsu != null && c.Doujutsu.Contains(bloodline))?.Code;
        }

        public static void Load(ICoreAPI api)
        {
            try
            {
                var asset = api.Assets.TryGet(new AssetLocation("shinobiarts", AssetPath));
                if (asset == null)
                {
                    api.Logger.Warning("[shinobiarts] {0} missing, using the built-in clan list.", AssetPath);
                    Set(Defaults);
                    return;
                }
                var file = JsonConvert.DeserializeObject<ClanRegistryFile>(asset.ToText());
                var list = (file?.Clans ?? new List<ClanDef>())
                    .Where(c => !string.IsNullOrWhiteSpace(c?.Code))
                    .GroupBy(c => c.Code.Trim().ToLowerInvariant()).Select(g => g.First()).ToList();
                foreach (var c in list)
                {
                    c.Code = c.Code.Trim().ToLowerInvariant();
                    c.Name = string.IsNullOrWhiteSpace(c.Name) ? c.Code : c.Name;
                    c.Bloodlines = (c.Bloodlines ?? Array.Empty<string>()).Where(KekkeiGenkai.Exists).ToArray();
                    c.Doujutsu = (c.Doujutsu ?? Array.Empty<string>()).Where(KekkeiGenkai.Exists).ToArray();
                }
                // Jutsu reference these codes: never lose one.
                foreach (var d in Defaults)
                    if (!list.Any(c => c.Code == d.Code)) list.Add(d);
                Set(list.ToArray());
            }
            catch (Exception ex)
            {
                api.Logger.Warning("[shinobiarts] Could not read {0}, using the built-in clan list: {1}", AssetPath, ex.Message);
                Set(Defaults);
            }
        }

        static void Set(ClanDef[] list)
        {
            all = list;
            byCode = null;
        }
    }

    /// <summary>Loads the clan registry on both sides once assets are ready.</summary>
    public class ClanRegistrySystem : ModSystem
    {
        public override double ExecuteOrder() => 0.02;

        public override void AssetsLoaded(ICoreAPI api)
        {
            ClanRegistry.Load(api);
            api.Logger.Notification("[shinobiarts] Clan registry: {0} clans ({1}).", ClanRegistry.All.Length, string.Join(", ", ClanRegistry.All.Select(c => c.Code)));
        }
    }
}
