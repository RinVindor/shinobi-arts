using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Server: runs the utility jutsu in <see cref="WorldJutsu"/>. Gout of Fire is a toggle whose chakra drain,
    /// experience and mastery are charged by <see cref="AbilitySystem"/>; this system plays the flame on the block
    /// the caster looks at four times a second and ends it after its ten rounds. Land Cultivation is a single cast.
    /// </summary>
    public class WorldJutsuSystem : ModSystem
    {
        const int FlameTickMs = 250;
        const int FlameFxEveryMs = 500;
        const int FlameHitEveryMs = 1000;
        const float FlameHalfAngle = 9f;

        ICoreServerAPI sapi;
        ShinobiConfig Config => sapi.ModLoader.GetModSystem<ChakraSystem>().Config;

        long flameTickId;
        /// <summary>Per caster: when the flame was switched on, and when its effects and hits last played.</summary>
        readonly Dictionary<long, (long startMs, long lastFxMs, long lastHitMs, long lastLightMs)> flames = new();
        readonly Dictionary<string, long> lastCastMs = new();

        public override double ExecuteOrder() => 0.3;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            flameTickId = api.Event.RegisterGameTickListener(FlameTick, FlameTickMs);
            api.Event.SaveGameLoaded += () => WorldCommands.Register(api);
        }

        public override void Dispose()
        {
            if (sapi != null && flameTickId != 0) sapi.Event.UnregisterGameTickListener(flameTickId);
            flameTickId = 0;
            flames.Clear();
        }

        // ================= Katon: Tsuufuuka no Jutsu =================

        void FlameTick(float dt)
        {
            long now = sapi.World.ElapsedMilliseconds;
            var seen = new HashSet<long>();
            foreach (IServerPlayer player in sapi.World.AllOnlinePlayers)
            {
                var e = player.Entity;
                if (e == null || !e.Alive || !AbilitySystem.IsActive(e, WorldJutsu.Tsuufuuka)) continue;
                seen.Add(e.EntityId);
                if (!flames.TryGetValue(e.EntityId, out var state)) state = (now, 0, 0, 0);
                if (now - state.startMs > WorldJutsu.FlameSeconds(Config, e) * 1000f)
                {
                    sapi.ModLoader.GetModSystem<AbilitySystem>().Deactivate(e, WorldJutsu.Tsuufuuka);
                    player.SendIngameError("shinobiarts-ended", "Gout of Fire burned out.");
                    flames.Remove(e.EntityId);
                    continue;
                }
                state = Flame(player, state, now, dt);
                flames[e.EntityId] = state;
            }
            if (flames.Count > seen.Count)
            {
                var gone = new List<long>();
                foreach (var id in flames.Keys) if (!seen.Contains(id)) gone.Add(id);
                foreach (var id in gone) flames.Remove(id);
            }
        }

        (long, long, long, long) Flame(IServerPlayer player, (long startMs, long lastFxMs, long lastHitMs, long lastLightMs) state, long now, float dt)
        {
            var cfg = Config;
            var e = player.Entity;
            var dir = e.Pos.GetViewVector().ToVec3d().Normalize();
            var mouth = e.Pos.XYZ.Add(e.LocalEyePos).Add(0, -0.15, 0).Add(dir.X * 0.3, 0, dir.Z * 0.3);
            float reach = WorldJutsu.FlameReach(cfg, e);

            BlockPos target = LookedBlock(sapi, e, reach + 0.5f)?.Position;

            float flameLength = target != null ? (float)Math.Max(0.8, target.ToVec3d().Add(0.5, 0.5, 0.5).DistanceTo(mouth)) : reach;
            if (now - state.lastFxMs >= FlameFxEveryMs)
            {
                JutsuFxSystem.SendCone(sapi, NatureSystem.Fire, WorldJutsu.Tsuufuuka, mouth, mouth + dir * flameLength, FlameHalfAngle);
                state.lastFxMs = now;
            }

            if (target != null)
            {
                if (cfg.TsuufuukaHeatsMetal)
                    MetalHeat.HeatAt(sapi.World, target, WorldJutsu.HeatPerSecond(cfg, e) * dt, WorldJutsu.MaxHeat(cfg, e));
                if (now - state.lastLightMs >= FlameHitEveryMs)
                {
                    var spot = target.ToVec3d().Add(0.5, 0.5, 0.5);
                    if (FireIgnite.AnyOn(cfg)) FireIgnite.Around(sapi.World, cfg, spot, 0.9f, e, 1);
                    if (cfg.FireJutsuMeltsSnow) SnowMelt.Around(sapi.World, spot, 1.2f, player, 4);
                    state.lastLightMs = now;
                }
            }

            // A creature right in front of the mouth is scorched (ND20: 1 fire damage a round).
            if (cfg.TsuufuukaDamage > 0 && now - state.lastHitMs >= FlameHitEveryMs)
            {
                state.lastHitMs = now;
                double cosHalf = Math.Cos(FlameHalfAngle * 2 * GameMath.DEG2RAD);
                foreach (var v in sapi.World.GetEntitiesAround(mouth, reach + 1, reach + 1, x => x != e && x.Alive && x.IsInteractable && x is EntityAgent))
                {
                    var to = v.Pos.XYZ.Add(0, (v.CollisionBox?.Y2 ?? 1) / 2, 0) - mouth;
                    double d = to.Length();
                    if (d > reach + 0.5 || d < 0.01 || to.Dot(dir) / d < cosHalf || !JutsuAim.Reaches(sapi.World, mouth, v)) continue;
                    v.ReceiveDamage(new DamageSource
                    {
                        Source = EnumDamageSource.Player,
                        SourceEntity = e,
                        CauseEntity = e,
                        SourcePos = mouth,
                        Type = EnumDamageType.Fire
                    }, cfg.TsuufuukaDamage * JutsuMods.DamageMul(e, WorldJutsu.Tsuufuuka));
                }
            }
            return state;
        }

        /// <summary>The block the player looks at within <paramref name="range"/> blocks, traced on the server.</summary>
        public static BlockSelection LookedBlock(ICoreServerAPI sapi, EntityPlayer e, float range)
        {
            Vec3d dir = e.Pos.GetViewVector().ToVec3d().Normalize();
            Vec3d eye = e.Pos.XYZ.Add(e.LocalEyePos);
            BlockSelection bs = null; EntitySelection es = null;
            sapi.World.RayTraceForSelection(eye, eye.AddCopy(dir.X * range, dir.Y * range, dir.Z * range), ref bs, ref es, null, x => false);
            return bs;
        }

        // ================= Doton: Kaikon no Jutsu =================

        public void CastKaikon(IServerPlayer player)
        {
            var e = player.Entity;
            var cfg = Config;
            long now = sapi.World.ElapsedMilliseconds;
            bool test = TestMode.On(e);
            string key = player.PlayerUID + ":" + WorldJutsu.Kaikon;
            if (!test && lastCastMs.TryGetValue(key, out long last) && now - last < WorldJutsu.TillCooldown(cfg, e) * 1000f)
            {
                player.SendIngameError("shinobiarts-cooldown", "Land Cultivation is not ready yet.");
                return;
            }
            var sel = LookedBlock(sapi, e, WorldJutsu.TillReach(cfg, e) + 0.5f);
            if (sel?.Position == null)
            {
                player.SendIngameError("shinobiarts-target", "Look at the ground you want to till.");
                return;
            }
            if (!sapi.ModLoader.GetModSystem<ChakraSystem>().TrySpendExact(e, WorldJutsu.TillCost(cfg, e), cfg.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }
            lastCastMs[key] = now;
            float cooldown = WorldJutsu.TillCooldown(cfg, e);
            JutsuCooldowns.Start(player, WorldJutsu.Kaikon, cooldown);

            var result = SoilTilling.Around(sapi.World, player, sel.Position, WorldJutsu.TillRadius(cfg, e), WorldJutsu.NutrientRestore(cfg, e));
            var centre = sel.Position.ToVec3d().Add(0.5, 1.05, 0.5);
            int radius = WorldJutsu.TillRadius(cfg, e);
            sapi.World.SpawnParticles(new SimpleParticleProperties(20 + radius * 10, 30 + radius * 12, ColorUtil.ToRgba(220, 70, 95, 120),
                centre.AddCopy(-radius - 0.5, -0.1, -radius - 0.5), centre.AddCopy(radius + 0.5, 0.2, radius + 0.5),
                new Vec3f(-0.3f, 0.6f, -0.3f), new Vec3f(0.3f, 1.6f, 0.3f), 1.0f, 1f, 0.25f, 0.6f, EnumParticleModel.Cube));

            var prof = sapi.ModLoader.GetModSystem<ProficiencySystem>();
            prof.Add(e, WorldJutsu.Kaikon, cfg.ProficiencyPerBoltCast);
            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(e, SkillSystem.Ninjutsu, cfg.BoltCastXp);
            if (result.Tilled == 0 && result.Restored == 0)
                player.SendIngameError("shinobiarts-nothing", result.Denied > 0 ? "That land is claimed by someone else." : "There is no soil there to till.");
        }
    }
}
