using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>One row of the jutsu list shown to players: code, display name, skill and what proficiency improves.</summary>
    public class JutsuDef
    {
        public string Code;

        public string Name;

        public string Skill;

        public string ImprovesText;
    }

    /// <summary>
    /// Per-jutsu proficiency: points stored on the player, tiers from Beginner to Master,
    /// and the power and chakra-cost multipliers each tier gives.
    /// </summary>
    public class ProficiencySystem : ModSystem
    {
        /// <summary>Runs the undo action once when disposed; returned by <see cref="PreviewTier"/>.</summary>
        private sealed class PreviewScope : IDisposable
        {
            private Action undo;
            public PreviewScope(Action undo) => this.undo = undo;
            public void Dispose() { undo?.Invoke(); undo = null; }
        }

        public static readonly string[] TierNames = new string[6] { "Beginner", "Novice", "Apprentice", "Adept", "Expert", "Master" };

        /// <summary>Proficiency code the charged leap trains and scales with (Chakra Leaping).</summary>
        public const string Leap = "chakraleaping";

        /// <summary>Proficiency code of the old Enhanced Leap, merged into Chakra Leaping on join.</summary>
        public const string OldLeap = "leap";

        private static ShinobiConfig cfg;

        private ICoreServerAPI sapi;

        private static readonly ConcurrentDictionary<string, string> profKeys = new ConcurrentDictionary<string, string>();

        [ThreadStatic]
        private static string previewCode;

        [ThreadStatic]
        private static int previewTier;

        public static int MaxTier => TierNames.Length - 1;
        /// <summary>Proficiency code of the bolt jutsu for a nature.</summary>
        public static string Bolt(string nature) => "bolt-" + nature;

        /// <summary>All jutsu a player could know (names and ranks come from the JutsuCatalog).</summary>
        public static IEnumerable<JutsuDef> AllJutsu()
        {
            foreach (var j in JutsuCatalog.All)
            {
                yield return new JutsuDef { Code = j.Code, Name = $"{j.DisplayName} [{j.Rank}]", Skill = j.Skill, ImprovesText = Improves(j.Code) };
            }
        }

        /// <summary>Text describing what higher proficiency improves for a jutsu.</summary>
        private static string Improves(string code)
        {
            // Each jutsu family describes its own codes; the first family that knows the code answers.
            if (code == ChakraSenseSystem.SenseCode)
            {
                return "lower chakra drain (range grows with Chakra Control level)";
            }
            string beatdown = ElementalBeatdown.Improves(code) ?? ClanNinjutsu.Get(code)?.Improves;
            if (beatdown != null)
            {
                return beatdown;
            }
            string elementalImproves = ElementalJutsu.Get(code)?.Improves;
            if (elementalImproves != null)
            {
                JutsuInfo info = JutsuCatalog.Get(code);
                return elementalImproves + ((info != null && info.NeedsSeals && !elementalImproves.Contains("seals")) ? "; seals become automatic at Adept" : "");
            }
            string taijutsuImproves = TaijutsuTechniques.Get(code)?.Improves;
            if (taijutsuImproves != null)
            {
                return taijutsuImproves;
            }
            string earthImproves = EarthJutsu.Improves(code) ?? EarthBurrow.Improves(code);
            if (earthImproves != null)
            {
                return earthImproves;
            }
            string visionImproves = VisionJutsu.Improves(code);
            if (visionImproves != null)
            {
                return visionImproves;
            }
            string airSupplyImproves = AirSupplyJutsu.Improves(code);
            if (airSupplyImproves != null)
            {
                return airSupplyImproves;
            }
            string doutaImproves = DoutaJutsu.Improves(code);
            if (doutaImproves != null)
            {
                return doutaImproves;
            }
            string mistImproves = HiddenMistJutsu.Improves(code);
            if (mistImproves != null)
            {
                return mistImproves;
            }
            string shadowImproves = ShadowPossession.Improves(code);
            if (shadowImproves != null)
            {
                return shadowImproves;
            }
            string fuinImproves = FuinSeals.Get(code)?.Improves;
            if (fuinImproves != null)
            {
                return fuinImproves;
            }
            string summoningImproves = Summoning.Improves(code);
            if (summoningImproves != null)
            {
                return summoningImproves;
            }
            string worldImproves = WorldJutsu.Improves(code);
            if (worldImproves != null)
            {
                return worldImproves;
            }
            string windImproves = WindJutsu.Improves(code);
            if (windImproves != null)
            {
                return windImproves;
            }
            string terrainImproves = TerrainJutsu.Improves(code);
            if (terrainImproves != null)
            {
                return terrainImproves;
            }
            string swimmingImproves = SwimmingJutsu.Improves(code);
            if (swimmingImproves != null)
            {
                return swimmingImproves;
            }
            string medicalImproves = MedicalJutsu.Improves(code);
            if (medicalImproves != null)
            {
                return medicalImproves;
            }
            string leapingImproves = ChakraLeaping.Improves(code);
            if (leapingImproves != null)
            {
                return leapingImproves;
            }
            string genjutsuImproves = Genjutsu.Improves(code);
            if (genjutsuImproves != null)
            {
                return genjutsuImproves;
            }
            string clanImproves = ClanJutsu.Improves(code);
            // Basic abilities and the bolt jutsu are not part of any family.
            if (clanImproves == null)
            {
                return code switch
                {
                    AbilitySystem.WaterWalking => "lower chakra drain",
                    AbilitySystem.TreeClimbing => "faster wall running, stronger kicks off walls, lower chakra drain",
                    AbilitySystem.ChakraRunning => "faster sprinting, lower chakra drain",
                    AbilitySystem.Kawarimi => "stays ready longer, carries you further, cheaper; seals become automatic at Adept",
                    AbilitySystem.Bunshin => "more clones that last longer, cheaper; seals become automatic at Adept",
                    AbilitySystem.Henge => "cheaper to hold; seals become automatic at Adept",
                    _ => "more damage, faster flight, shorter cooldown, cheaper; seals become automatic at Adept",
                };
            }
            return clanImproves;
        }

        /// <summary>Jutsu the entity can see: matching natures, bloodline and clan, and visible to its learning state (all of them in test mode).</summary>
        public static IEnumerable<JutsuDef> KnownJutsu(Entity e)
        {
            List<string> known = NatureSystem.GetKnown(e);
            return AllJutsu().Where((JutsuDef j) =>
            {
                if (!TestMode.On(e))
                {
                    if (!j.Code.StartsWith("bolt-") || known.Contains(j.Code.Substring(5)))
                    {
                        ElementalJutsuDef elemental = ElementalJutsu.Get(j.Code);
                        BeatdownVariant beatdown = ElementalBeatdown.Get(j.Code);
                        if ((elemental == null || known.Contains(elemental.Nature)) && (beatdown == null || beatdown.Bloodline != null || known.Contains(beatdown.Nature)) && (!EarthJutsu.Is(j.Code) || known.Contains("earth")))
                        {
                            string natureReq = AbilitySystem.Get(j.Code)?.Nature;
                            if (natureReq != null && !known.Contains(natureReq))
                            {
                                return false;
                            }
                            string bloodline = AbilitySystem.Get(j.Code)?.Bloodline;
                            if ((bloodline == null || KekkeiGenkai.Has(e, bloodline)) && ClanHooks.InClan(e, AbilitySystem.Get(j.Code)?.Clan))
                            {
                                return JutsuLearning.Visible(e, j.Code);
                            }
                        }
                    }
                    return false;
                }
                return true;
            });
        }

        public override double ExecuteOrder() => 0.065;

        public override void Start(ICoreAPI api)
        {
            cfg = api.ModLoader.GetModSystem<ChakraSystem>().Config;
        }

        public override void StartServerSide(ICoreServerAPI api) => sapi = api;

        // ---------------- Reading (both sides) ----------------

        public static float GetPoints(Entity e, string code)
            => e?.WatchedAttributes.GetTreeAttribute(SkillSystem.AttrKey)?.GetFloat(ProfKey(code)) ?? 0f;
        static string ProfKey(string code) => code == null ? "prof-" : profKeys.GetOrAdd(code, c => "prof-" + c);

        /// <summary>Points to reach Master: easier jutsu master faster (by rank, see config).</summary>
        public static float MasterPoints(string code)
        {
            string rank = JutsuCatalog.Get(code)?.Rank;
            if (rank != null && cfg.ProficiencyMasterPointsByRank != null
                && cfg.ProficiencyMasterPointsByRank.TryGetValue(rank, out float pts) && pts > 0) return pts;
            return Math.Max(1f, cfg.ProficiencyMasterPoints);
        }

        /// <summary>Tiers sit at 0, 20, 40, 60, 80 and 100% of the points needed for Master.</summary>
        public static float Threshold(string code, int tier) => MasterPoints(code) * tier / (TierNames.Length - 1f);

        /// <summary>Tier (0 to <see cref="MaxTier"/>) reached with the given points.</summary>
        public static int TierForPoints(string code, float points)
        {
            float master = MasterPoints(code); // same numbers as Threshold(code, i), looked up once
            int tier = 0;
            for (int i = 1; i < TierNames.Length; i++)
            {
                if (points >= master * i / (TierNames.Length - 1f)) tier = i;
            }
            return tier;
        }

        /// <summary>0..1 progress toward Master.</summary>
        public static float MasteryFraction(Entity e, string code) => Math.Min(1f, GetPoints(e, code) / MasterPoints(code));

        /// <summary>Current tier of a jutsu, or the previewed tier while a <see cref="PreviewTier"/> scope is open.</summary>
        public static int GetTier(Entity e, string code)
            => previewCode != null && code == previewCode ? previewTier : TierForPoints(code, GetPoints(e, code));

        /// <summary>Makes stats for `code` read as if it were at `tier` until disposed (menu tooltips).</summary>
        public static IDisposable PreviewTier(string code, int tier)
        {
            string oldCode = previewCode; int oldTier = previewTier;
            previewCode = code; previewTier = Math.Clamp(tier, 0, MaxTier);
            return new PreviewScope(() => { previewCode = oldCode; previewTier = oldTier; });
        }

        /// <summary>Strength multiplier for damage, height, speed etc. (75% at Beginner to 125% at Master).</summary>
        public static float Power(Entity e, string code)
            => cfg.ProficiencyPowerAtBeginner + (cfg.ProficiencyPowerAtMaster - cfg.ProficiencyPowerAtBeginner)
               * (GetTier(e, code) + PerkSystem.BonusTiers(e, code)) / MaxTier
               * JutsuMods.PowerMul(e, code);

        /// <summary>True for movement techniques, which use the movement cost curve instead of the jutsu cost curve.</summary>
        public static bool IsMovement(string code)
        {
            switch (code)
            {
                default:
                    if (!TaijutsuTechniques.UsesMovementCost(code) && !EarthJutsu.Is(code) && !(code == EarthBurrow.Burrow) && !VisionJutsu.Is(code) && !(code == AirSupplyJutsu.Code) && !(code == SwimmingJutsu.Code))
                    {
                        return code == Leap;
                    }
                    break;
                case AbilitySystem.WaterWalking:
                case AbilitySystem.TreeClimbing:
                case AbilitySystem.ChakraRunning:
                    break;
            }
            return true;
        }

        /// <summary>Chakra cost / drain multiplier.</summary>
        public static float CostMul(Entity e, string code)
        {
            float t = GetTier(e, code) / (float)MaxTier;
            float byTier = IsMovement(code)
                ? cfg.MovementCostAtBeginner + (cfg.MovementCostAtMaster - cfg.MovementCostAtBeginner) * t
                : cfg.BoltCostAtBeginner + (cfg.BoltCostAtMaster - cfg.BoltCostAtBeginner) * t;
            // Technique Focus, Nature Affinity and Clan Heritage.
            return byTier * JutsuMods.CostMul(e, code);
        }

        /// <summary>Points needed for the next tier, or -1 at Master.</summary>
        public static float NextThreshold(string code, int tier) => tier >= MaxTier ? -1f : Threshold(code, tier + 1);

        // ---------------- Earning (server) ----------------

        /// <summary>Adds proficiency points (scaled by config) and tells the player when a new tier is reached.</summary>
        public void Add(Entity e, string code, float amount) => Add(e, code, amount, raw: false);

        /// <summary>raw = exactly this many points (Drill, admin): no gain multiplier and no Adept perk.</summary>
        public void Add(Entity e, string code, float amount, bool raw)
        {
            if (e == null || amount <= 0 || sapi == null) return;

            var tree = e.WatchedAttributes.GetTreeAttribute(SkillSystem.AttrKey);
            if (tree == null)
            {
                tree = new TreeAttribute();
                e.WatchedAttributes[SkillSystem.AttrKey] = tree;
            }

            string key = ProfKey(code);
            float before = tree.GetFloat(key);
            float after = before + (raw ? amount : amount * cfg.ProficiencyGainMultiplier * JutsuMods.MasteryMul(e, code));
            tree.SetFloat(key, after);
            e.WatchedAttributes.MarkPathDirty(SkillSystem.AttrKey);

            int oldTier = TierForPoints(code, before), newTier = TierForPoints(code, after);
            if (newTier > oldTier && e is EntityPlayer ep && ep.Player is IServerPlayer sp)
            {
                string name = AllJutsu().FirstOrDefault(j => j.Code == code)?.Name ?? code;
                sp.SendMessage(GlobalConstants.CurrentChatGroup,
                    $"Your {name} has reached {TierNames[newTier]} proficiency!", EnumChatType.Notification);
            }
        }
    }
}
