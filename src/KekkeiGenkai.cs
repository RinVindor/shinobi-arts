using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace ShinobiArts
{
    /// <summary>
    /// Kekkei Genkai a player holds, stored as a comma list in "shinobiarts:bloodlines".
    /// Doujutsu (Byakugan, Sharingan) have no natures. Nature Kekkei Genkai (Ice, Wood, ...)
    /// list the natures they combine; granting one also gives those natures as
    /// "bloodline natures" (natures tree "bloodline"), which do not use the Ninjutsu 10/25 slots.
    /// The dormant/awakening system from the design doc is not built yet: for now a granted
    /// nature Kekkei Genkai is awake at once (admin: /shinobi bloodline).
    /// </summary>
    public static class KekkeiGenkai
    {
        public const string AttrKey = "shinobiarts:bloodlines";

        public const string Byakugan = "byakugan";
        public const string Sharingan = "sharingan";

        public const string Ice = "ice", Wood = "wood", Lava = "lava", Boil = "boil", Storm = "storm",
            Magnet = "magnet", Explosion = "explosion", Scorch = "scorch", Dust = "dust";

        public static readonly (string Code, string Name)[] All = new (string, string)[]
        {
            (Byakugan, "Byakugan"),
            (Sharingan, "Sharingan"),
            (Ice, "Ice Release (Hyōton)"),
            (Wood, "Wood Release (Mokuton)"),
            (Lava, "Lava Release (Yōton)"),
            (Boil, "Boil Release (Futton)"),
            (Storm, "Storm Release (Ranton)"),
            // Magnet and Explosion releases are not enabled yet.
            (Scorch, "Scorch Release (Shakuton)"),
            (Dust, "Dust Release (Jinton, kekkei tōta)"),
        };

        /// <summary>Component natures of each nature Kekkei Genkai (canon pairings from Narutopedia).</summary>
        public static readonly Dictionary<string, string[]> NatureParts = new Dictionary<string, string[]>
        {
            [Ice] = new[] { NatureSystem.Water, NatureSystem.Wind },
            [Wood] = new[] { NatureSystem.Earth, NatureSystem.Water },
            [Lava] = new[] { NatureSystem.Fire, NatureSystem.Earth },
            [Boil] = new[] { NatureSystem.Fire, NatureSystem.Water },
            [Storm] = new[] { NatureSystem.Lightning, NatureSystem.Water },
            [Magnet] = new[] { NatureSystem.Wind, NatureSystem.Earth },
            [Explosion] = new[] { NatureSystem.Earth, NatureSystem.Lightning },
            [Scorch] = new[] { NatureSystem.Fire, NatureSystem.Wind },
            [Dust] = new[] { NatureSystem.Fire, NatureSystem.Wind, NatureSystem.Earth },
        };

        public static string NameOf(string code)
        {
            return All.FirstOrDefault(b => b.Code == code).Name ?? code;
        }

        public static bool Exists(string code)
        {
            return All.Any(b => b.Code == code);
        }

        public static bool IsNatureBloodline(string code) => code != null && NatureParts.ContainsKey(code);

        public static string[] NaturesOf(string code) => code != null && NatureParts.TryGetValue(code, out var n) ? n : System.Array.Empty<string>();

        public static List<string> GetKnown(Entity e)
        {
            string stored = e?.WatchedAttributes.GetString(AttrKey);
            if (!string.IsNullOrEmpty(stored))
            {
                return stored.Split(',').Where(x => x.Length > 0).ToList();
            }
            return new List<string>();
        }

        /// <summary>
        /// True when the player holds the bloodline (always true for null). A nature
        /// Kekkei Genkai also needs every one of its natures known.
        /// </summary>
        public static bool Has(Entity e, string code)
        {
            if (code == null) return true;
            if (!GetKnown(e).Contains(code)) return false;
            if (!IsNatureBloodline(code)) return true;
            var known = NatureSystem.GetKnown(e);
            return NaturesOf(code).All(known.Contains);
        }

        public static void Set(Entity e, string code, bool on)
        {
            List<string> known = GetKnown(e);
            if (on && !known.Contains(code))
            {
                known.Add(code);
            }
            if (!on)
            {
                known.Remove(code);
            }
            e.WatchedAttributes.SetString(AttrKey, string.Join(",", known));
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            if (IsNatureBloodline(code)) SyncBloodlineNatures(e);
        }

        /// <summary>
        /// Keeps the natures tree's "bloodline" list equal to the natures of the nature
        /// Kekkei Genkai held, adding them to "known" (and removing ones that only the
        /// bloodline gave). The first nature is never removed.
        /// </summary>
        public static void SyncBloodlineNatures(Entity e)
        {
            var tree = e.WatchedAttributes.GetTreeAttribute(NatureSystem.AttrKey) ?? new TreeAttribute();
            var held = GetKnown(e).Where(IsNatureBloodline).SelectMany(NaturesOf).Distinct().ToList();
            var oldGiven = NatureSystem.GetBloodlineNatures(e);
            var known = NatureSystem.GetKnown(e);
            string first = tree.GetString("first");

            // Natures the bloodline gives that the player didn't already know through a slot.
            var given = oldGiven.Where(held.Contains).ToList();
            foreach (string n in held)
            {
                if (!known.Contains(n)) { known.Add(n); given.Add(n); }
            }
            foreach (string n in oldGiven.Where(n => !held.Contains(n)))
            {
                if (n != first) known.Remove(n);
            }
            tree.SetString("known", string.Join(",", known));
            tree.SetString("bloodline", string.Join(",", given.Distinct()));
            e.WatchedAttributes[NatureSystem.AttrKey] = tree;
            e.WatchedAttributes.MarkPathDirty(NatureSystem.AttrKey);
        }
    }
}
