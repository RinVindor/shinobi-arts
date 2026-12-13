using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;

namespace ShinobiArts
{
    /// <summary>A jutsu the local player can use, as other mods see it.</summary>
    public sealed class CastableJutsu
    {
        /// <summary>Ability code, passed back to <see cref="CastingApi.TryStart"/>.</summary>
        public string Code { get; init; }

        /// <summary>Romanized Japanese name (e.g. "Katon: Gōkakyū no Jutsu"), or null when the jutsu has none.</summary>
        public string Romaji { get; init; }

        /// <summary>English name (e.g. "Great Fireball Technique").</summary>
        public string English { get; init; }

        /// <summary>True when starting it begins a hand-seal weave (below the auto-seal tier).</summary>
        public bool NeedsSeals { get; init; }

        /// <summary>True for a jutsu that stays on until switched off (Byakugan, Chakra Running...).</summary>
        public bool IsToggle { get; init; }
    }

    /// <summary>
    /// Client-side casting hooks for other mods (voice casting, controller layouts and the like).
    /// Everything here goes through the same checks as the jutsu bar keys, and the server still
    /// validates every cast, so a caller can do nothing a player could not do with the keys.
    /// </summary>
    public static class CastingApi
    {
        /// <summary>API version; goes up when the API changes in a way callers must notice.</summary>
        public const int Version = 1;

        /// <summary>A hand-seal weave began (client). Gives the jutsu being woven.</summary>
        public static event Action<JutsuInfo> WeaveStarted;

        /// <summary>A hand-seal weave ended (client). True when the jutsu went off, false when it fizzled or was cancelled.</summary>
        public static event Action<bool> WeaveEnded;

        internal static void RaiseWeaveStarted(JutsuInfo jutsu) => WeaveStarted?.Invoke(jutsu);

        internal static void RaiseWeaveEnded(bool success) => WeaveEnded?.Invoke(success);

        internal static void ResetEvents()
        {
            WeaveStarted = null;
            WeaveEnded = null;
        }

        static AbilitySystem Abilities(ICoreClientAPI capi) => capi?.ModLoader.GetModSystem<AbilitySystem>();

        /// <summary>Every jutsu the local player can use now (learned, level and requirements met).</summary>
        public static IReadOnlyList<CastableJutsu> KnownJutsu(ICoreClientAPI capi)
        {
            var entity = capi?.World.Player?.Entity;
            if (entity == null) return Array.Empty<CastableJutsu>();
            return AbilitySystem.Abilities
                .Where(a => a.Code != null && AbilitySystem.IsUnlocked(entity, a))
                .GroupBy(a => a.Code).Select(g => g.First())
                .Select(a =>
                {
                    JutsuInfo info = JutsuCatalog.Get(AbilitySystem.JutsuCodeFor(a, entity));
                    return new CastableJutsu
                    {
                        Code = a.Code,
                        Romaji = info?.Romaji,
                        English = info?.English ?? a.Name,
                        NeedsSeals = info?.NeedsSeals ?? false,
                        IsToggle = a.Kind == AbilityKind.Continuous,
                    };
                })
                .ToList();
        }

        /// <summary>
        /// Uses an ability exactly as its jutsu bar key would: starts the hand seals, forms them at once
        /// from the auto-seal tier, or switches a toggle. False when it was not started (unknown code, or a weave is already running).
        /// </summary>
        public static bool TryStart(ICoreClientAPI capi, string abilityCode)
        {
            NinjaAbility ability = AbilitySystem.Get(abilityCode);
            AbilitySystem system = Abilities(capi);
            return ability != null && system?.Weaving != null && system.ClientTryStart(ability);
        }

        /// <summary>True while a hand-seal weave is running.</summary>
        public static bool IsWeaving(ICoreClientAPI capi) => Abilities(capi)?.Weaving?.Active == true;

        /// <summary>The seal the running weave needs next, as an index into <see cref="HandSeals.Names"/>; -1 when not weaving.</summary>
        public static int ExpectedSeal(ICoreClientAPI capi) => Abilities(capi)?.Weaving?.ExpectedSeal ?? -1;

        /// <summary>The seals the running weave still needs, in order, as indexes into <see cref="HandSeals.Names"/>; empty when not weaving.</summary>
        public static IReadOnlyList<int> RemainingSeals(ICoreClientAPI capi)
        {
            SealWeaving weaving = Abilities(capi)?.Weaving;
            if (weaving?.Active != true || weaving.Jutsu == null) return Array.Empty<int>();
            return weaving.Jutsu.Seals.Skip(weaving.Step).Select(HandSeals.IndexOf).ToList();
        }

        /// <summary>Forms one seal in the running weave (index into <see cref="HandSeals.Names"/>). A wrong seal fizzles the jutsu, as with the keys.</summary>
        public static SealInput SubmitSeal(ICoreClientAPI capi, int sealIndex) => Abilities(capi)?.Weaving?.Submit(sealIndex) ?? SealInput.NotWeaving;

        /// <summary>Gives the running weave extra seconds (for input that is slower than keys, such as speech).</summary>
        public static void AddWeaveTime(ICoreClientAPI capi, float seconds) => Abilities(capi)?.Weaving?.AddTime(seconds);

        /// <summary>True while the local player is caught in a genjutsu.</summary>
        public static bool IsCaughtInGenjutsu(ICoreClientAPI capi) => capi?.World.Player?.Entity is { } e && Genjutsu.IsCaught(e);

        /// <summary>Kai: tries to break the genjutsu holding the local player (costs chakra, may fail). False when not caught.</summary>
        public static bool TryBreakGenjutsu(ICoreClientAPI capi) => Abilities(capi)?.ClientBreakGenjutsu() == true;
    }
}
