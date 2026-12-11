using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Mugen Ibuki no Jutsu (Air Supply Technique), B-rank Chakra Control, hand seals
    /// (ND20 Redux: components C, H). Chakra reshapes the air in your lungs: while on you
    /// never run out of breath, underwater or buried. A toggle that drains chakra while on.
    /// </summary>
    public static class AirSupplyJutsu
    {
        public const string Code = "mugenibuki";

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = Code,
                English = "Air Supply Technique",
                Romaji = "Mugen Ibuki no Jutsu",
                Rank = "B",
                Skill = SkillSystem.ChakraControl,
                NeedsSeals = true,
                Element = NatureSystem.Water
            };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = Code,
                Name = "Air Supply",
                Skill = SkillSystem.ChakraControl,
                UnlockLevel = 10,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0
            };
        }

        public static string Improves(string code)
            => code == Code ? "lower chakra drain; seals become automatic at Adept" : null;

        public static float DrainPerSecond(ShinobiConfig cfg, Entity e)
            => cfg.AirSupplyChakraPerSecond * ProficiencySystem.CostMul(e, Code) * PerkSystem.BranchCostMul(e, SkillSystem.ChakraControl);
    }

    /// <summary>Server: keeps the breath bar full for players with Air Supply on.</summary>
    public class AirSupplySystem : ModSystem
    {
        ICoreServerAPI sapi;
        static readonly Dictionary<long, long> lastNeededMs = new();
        static ICoreServerAPI api0;

        /// <summary>Server: whether Air Supply had to top up this player's breath in the last moment.</summary>
        public static bool NeedsAir(Entity e)
            => e != null && api0 != null && lastNeededMs.TryGetValue(e.EntityId, out long t) && api0.World.ElapsedMilliseconds - t < 1500;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api0 = api;
            lastNeededMs.Clear();
            api.Event.PlayerDisconnect += p => { if (p?.Entity != null) lastNeededMs.Remove(p.Entity.EntityId); };
            // Breath runs out over ~40 s by default, so topping up every half second is plenty.
            api.Event.RegisterGameTickListener(Tick, 500);
        }

        void Tick(float dt)
        {
            foreach (IPlayer p in sapi.World.AllOnlinePlayers)
            {
                var e = p.Entity;
                if (e == null || !e.Alive || !AbilitySystem.IsActive(e, AirSupplyJutsu.Code)) continue;
                var breathe = e.GetBehavior<EntityBehaviorBreathe>();
                if (breathe != null && breathe.Oxygen < breathe.MaxOxygen)
                {
                    breathe.Oxygen = breathe.MaxOxygen;
                    lastNeededMs[e.EntityId] = sapi.World.ElapsedMilliseconds;
                }
            }
        }
    }
}
