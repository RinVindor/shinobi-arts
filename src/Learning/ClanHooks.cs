using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Heritage clan hooks: where a player's clan is stored, which clan a jutsu belongs to,
    /// and the events other systems listen to when a jutsu is learned or witnessed.
    /// </summary>
    public static class ClanHooks
    {
        /// <summary>Watched attribute that stores the player's heritage clan code.</summary>
        public const string AttrKey = "shinobiarts:clan";

        /// <summary>Heritage clans, from the clan registry (config/shinobiarts-clans.json).</summary>
        public static (string Code, string Name)[] Known => ClanRegistry.All.Select(c => (c.Code, c.Name)).ToArray();

        public const string Akimichi = "akimichi";

        /// <summary>Returns the entity's heritage clan code, or null. Replaceable so another mod can supply clans.</summary>
        public static Func<Entity, string> GetClan = e =>
        {
            string clan = e?.WatchedAttributes.GetString(AttrKey);
            return (!string.IsNullOrEmpty(clan)) ? clan : null;
        };

        /// <summary>How many sightings one watched jutsu counts as for this observer (default 1).</summary>
        public static Func<Entity, string, float> WitnessSpeed = (observer, code) => 1f;

        /// <summary>Whether an observer may learn a clan-secret jutsu by watching it (default never).</summary>
        public static Func<Entity, string, bool> CanWitnessSecret = (observer, code) => false;

        /// <summary>Raised on the server when a player learns a jutsu: player, jutsu code, source.</summary>
        public static event Action<IServerPlayer, string, string> OnJutsuLearned;

        /// <summary>Raised on the server when a player watches a jutsu being cast: observer, caster, jutsu code.</summary>
        public static event Action<IServerPlayer, Entity, string> OnJutsuWitnessed;

        /// <summary>Display name of a clan code ("none" for null, the code itself when it is not registered).</summary>
        public static string NameOf(string code)
        {
            string name;
            if (code != null)
            {
                name = ClanRegistry.Get(code)?.Name;
                if (name == null)
                {
                    return code;
                }
            }
            else
            {
                name = "none";
            }
            return name;
        }

        /// <summary>Clan a jutsu belongs to: its own clan, else the clan of its doujutsu; null for open jutsu.</summary>
        public static string ClanOfJutsu(string code)
        {
            NinjaAbility ability = AbilitySystem.Get(code);
            if (ability == null)
            {
                return null;
            }
            if (ability.Clan != null)
            {
                return ability.Clan;
            }
            return ClanRegistry.ClanOfDoujutsu(ability.Bloodline);
        }

        /// <summary>Position of the clan in the registry, for sorting; unknown clans sort last.</summary>
        public static int SortKey(string clan)
        {
            int index = Array.FindIndex(ClanRegistry.All, k => k.Code == clan);
            if (index < 0)
            {
                return 1000;
            }
            return index;
        }

        /// <summary>Whether the entity belongs to the clan; always true for no clan or in test mode.</summary>
        public static bool InClan(Entity e, string clan)
        {
            if (clan != null && !TestMode.On(e))
            {
                if (GetClan(e) == clan)
                {
                    return true;
                }
                // A doujutsu means the clan: anyone born with the Byakugan is Hyūga,
                // even when no heritage clan was set (an admin gave only the bloodline).
                ClanDef def = ClanRegistry.Get(clan);
                return def?.Doujutsu != null && def.Doujutsu.Any(b => KekkeiGenkai.GetKnown(e).Contains(b));
            }
            return true;
        }

        /// <summary>Server: set or clear the stored heritage clan (used by the default <see cref="GetClan"/>).</summary>
        public static void SetClan(Entity e, string clan)
        {
            if (e == null) return;
            if (string.IsNullOrEmpty(clan)) e.WatchedAttributes.RemoveAttribute(AttrKey);
            else e.WatchedAttributes.SetString(AttrKey, clan);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        internal static void FireLearned(IServerPlayer sp, string code, string source)
        {
            try { OnJutsuLearned?.Invoke(sp, code, source); } catch { }
        }

        internal static void FireWitnessed(IServerPlayer observer, Entity caster, string code)
        {
            try { OnJutsuWitnessed?.Invoke(observer, caster, code); } catch { }
        }
    }

    /// <summary>Satiety (hunger) spent as a jutsu cost.</summary>
    public static class SatietyCost
    {
        /// <summary>Current satiety of the entity (0 when it has no hunger behaviour).</summary>
        public static float Current(Entity e)
            => e?.GetBehavior<Vintagestory.GameContent.EntityBehaviorHunger>()?.Saturation ?? 0f;

        /// <summary>Whether the player has this much satiety to spend (always true in test mode or with 0 cost).</summary>
        public static bool Has(Entity e, float amount)
        {
            if (amount <= 0 || TestMode.On(e)) return true;
            var h = e?.GetBehavior<Vintagestory.GameContent.EntityBehaviorHunger>();
            return h == null || h.Saturation >= amount; // creatures without hunger: free
        }

        /// <summary>Server: take satiety; false (and nothing taken) when there isn't enough.</summary>
        public static bool TrySpend(Entity e, float amount)
        {
            if (amount <= 0 || TestMode.On(e)) return true;
            var h = e?.GetBehavior<Vintagestory.GameContent.EntityBehaviorHunger>();
            if (h == null) return true;
            if (h.Saturation < amount) return false;
            h.ConsumeSaturation(amount);
            return true;
        }
    }
}
