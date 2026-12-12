using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Medical ninjutsu. First technique: Shōsen Jutsu (Mystical Palm Technique), A-rank
    /// Ninjutsu, no hand seals (none listed on Narutopedia). A channel: while on, chakra
    /// flows from your palms into the creature or player you face (within reach), or into
    /// yourself when you face no one. Healing yourself is half as effective as healing
    /// someone else, so it costs twice the chakra per point of health.
    /// Chakra is only spent while something is actually being healed.
    /// </summary>
    public static class MedicalJutsu
    {
        public const string MysticalPalm = "shousen";

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = MysticalPalm,
                English = "Mystical Palm Technique",
                Romaji = "Shōsen Jutsu",
                Rank = "A",
                Skill = SkillSystem.Ninjutsu
            };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = MysticalPalm,
                Name = "Mystical Palm",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 8,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0
            };
        }

        public static bool Is(string code) => code == MysticalPalm;

        public static string Improves(string code)
            => code == MysticalPalm ? "faster healing, less chakra per point healed, longer reach" : null;

        /// <summary>Health per second given to someone else (yourself: times SelfHealShare).</summary>
        public static float HealPerSecond(ShinobiConfig cfg, Entity e)
            => cfg.MysticalPalmHealPerSecond * ProficiencySystem.Power(e, MysticalPalm) * JutsuMods.DamageMul(e, MysticalPalm);

        /// <summary>Chakra spent per point of health restored (the same rate either way; self-healing is just slower).</summary>
        public static float ChakraPerHealth(ShinobiConfig cfg, Entity e)
            => cfg.MysticalPalmChakraPerHealth * ProficiencySystem.CostMul(e, MysticalPalm) * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu)
               / JutsuMods.HealPerChakraMul(e, MysticalPalm);

        /// <summary>Chakra per second while healing someone else at full rate (shown on tooltips; also the switch-on check).</summary>
        public static float DrainPerSecond(ShinobiConfig cfg, Entity e) => HealPerSecond(cfg, e) * ChakraPerHealth(cfg, e);

        /// <summary>How far away the person you heal may be (blocks, eye to body centre).</summary>
        public static float Reach(ShinobiConfig cfg, Entity e)
            => (cfg.MysticalPalmReach + 0.25f * ProficiencySystem.GetTier(e, MysticalPalm)) * JutsuMods.ReachMul(e, MysticalPalm);
    }

    /// <summary>
    /// Server: runs Mystical Palm every half second for players who have it on.
    /// No client or per-frame work.
    /// </summary>
    public class MedicalSystem : ModSystem
    {
        ICoreServerAPI sapi;
        ChakraSystem chakra;
        SkillSystem skills;
        ProficiencySystem prof;
        AbilitySystem abilities;
        ShinobiConfig Config => chakra.Config;

        /// <summary>Who each healer was healing last tick, so a change is announced once.</summary>
        readonly Dictionary<long, long> lastTarget = new();

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;
        public override double ExecuteOrder() => 0.08;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            prof = api.ModLoader.GetModSystem<ProficiencySystem>();
            abilities = api.ModLoader.GetModSystem<AbilitySystem>();
            api.Event.RegisterGameTickListener(Tick, 500);
            api.Event.PlayerLeave += p => { if (p?.Entity != null) lastTarget.Remove(p.Entity.EntityId); };
        }

        void Tick(float dt)
        {
            foreach (IPlayer p in sapi.World.AllOnlinePlayers)
            {
                var e = p.Entity;
                if (e == null) continue;
                if (!AbilitySystem.IsActive(e, MedicalJutsu.MysticalPalm))
                {
                    lastTarget.Remove(e.EntityId);
                    continue;
                }
                if (!e.Alive) { abilities.Deactivate(e, MedicalJutsu.MysticalPalm); continue; }

                var target = FindPatient(e) ?? e;
                var health = target.GetBehavior<EntityBehaviorHealth>();
                if (health == null) continue;

                // Announce a new patient (players only) to both sides.
                if (!lastTarget.TryGetValue(e.EntityId, out long last) || last != target.EntityId)
                {
                    lastTarget[e.EntityId] = target.EntityId;
                    if (target != e && target is EntityPlayer tp)
                    {
                        (p as IServerPlayer)?.SendMessage(GlobalConstants.GeneralChatGroup,
                            $"Mystical Palm: healing {tp.Player?.PlayerName ?? "them"}.", EnumChatType.Notification);
                        (tp.Player as IServerPlayer)?.SendMessage(GlobalConstants.GeneralChatGroup,
                            $"{p.PlayerName} is healing you with Mystical Palm.", EnumChatType.Notification);
                    }
                }

                float missing = health.MaxHealth - health.Health;
                if (missing <= 0.01f) continue; // nothing to heal: nothing spent

                bool self = target == e;
                float rate = MedicalJutsu.HealPerSecond(Config, e) * (self ? Config.MysticalPalmSelfHealShare : 1f);
                float amount = Math.Min(missing, rate * dt);
                // Self-healing is slower but costs per second the same as healing others,
                // so each point of your own health costs more chakra.
                float cost = amount * MedicalJutsu.ChakraPerHealth(Config, e) / (self ? Config.MysticalPalmSelfHealShare : 1f);

                bool paid;
                using (ChakraSenseSystem.Scope(MedicalJutsu.MysticalPalm)) paid = chakra.TrySpendExact(e, cost, Config.ContinuousChakraGrowthPerSecond * dt);
                if (!paid)
                {
                    abilities.Deactivate(e, MedicalJutsu.MysticalPalm);
                    (p as IServerPlayer)?.SendIngameError("shinobiarts-nochakra", "Out of chakra. Mystical Palm ended.");
                    continue;
                }

                target.ReceiveDamage(new DamageSource
                {
                    Source = EnumDamageSource.Internal,
                    Type = EnumDamageType.Heal,
                    SourceEntity = e,
                    CauseEntity = e,
                }, amount);

                skills.AddSkillUse(e, SkillSystem.Ninjutsu, amount * (self ? Config.MysticalPalmXpPerHealth * 0.5f : Config.MysticalPalmXpPerHealth));
                prof.Add(e, MedicalJutsu.MysticalPalm, Config.ProficiencyPerActiveSecond * dt * (self ? 1f : 2f));
            }
        }

        /// <summary>The living creature or player nearest the centre of your view, within reach; null if none.</summary>
        Entity FindPatient(EntityPlayer e)
        {
            float reach = MedicalJutsu.Reach(Config, e);
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            Vec3d view = e.Pos.GetViewVector().ToVec3d().Normalize();

            Entity best = null;
            double bestCos = Config.MysticalPalmAimCos;
            var near = sapi.World.GetEntitiesAround(eye, reach + 1.5f, reach + 1.5f,
                x => x != e && x.Alive && x is EntityAgent && x.Code?.Domain != "shinobiarts" && x.HasBehavior<EntityBehaviorHealth>());
            foreach (var x in near)
            {
                Vec3d to = x.Pos.XYZ.Add(0, x.SelectionBox.Y2 / 2, 0).Sub(eye);
                double dist = to.Length();
                if (dist > reach + x.SelectionBox.XSize / 2 || dist < 0.01) continue;
                double cos = (to.X * view.X + to.Y * view.Y + to.Z * view.Z) / dist;
                if (cos > bestCos) { bestCos = cos; best = x; }
            }
            return best;
        }
    }
}
