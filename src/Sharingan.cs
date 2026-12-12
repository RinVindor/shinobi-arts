using System;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Uchiha Sharingan (Kekkei Genkai toggle): while it is on, the holder sometimes slips attacks that come from in
    /// front, takes less from genjutsu, and learns jutsu faster by watching them (see <see cref="SharinganSystem"/>).
    /// </summary>
    public static class Sharingan
    {
        public const string Code = "sharingan";

        public static bool IsOn(Entity e) => e != null && AbilitySystem.IsActive(e, Code);

        static int Tier(Entity e) => ProficiencySystem.GetTier(e, Code);

        /// <summary>Chance to slip an attack from in front, growing with mastery (at most 90 %).</summary>
        public static float EvadeChance(ShinobiConfig cfg, Entity e)
            => Math.Clamp(cfg.SharinganEvadeChance + cfg.SharinganEvadeChancePerTier * Tier(e), 0f, 0.9f);

        /// <summary>Learning speed multiplier for jutsu the holder watches while the Sharingan is on.</summary>
        public static float WitnessSpeed(ShinobiConfig cfg, Entity e)
            => cfg.SharinganWitnessSpeed + cfg.SharinganWitnessSpeedPerTier * Tier(e);

        /// <summary>Multiplier on genjutsu effects the holder takes (1 when the Sharingan is off).</summary>
        public static float GenjutsuTakenMul(ShinobiConfig cfg, Entity victim)
            => IsOn(victim) ? Math.Clamp(cfg.SharinganGenjutsuTakenMul, 0f, 1f) : 1f;

        /// <summary>
        /// Called when <paramref name="victim"/> is about to be hit. Returns true when the Sharingan reads the attack and the
        /// hit is slipped: the attack must come from within the evade cone in front, the evade roll must succeed, and the
        /// victim pays the evade chakra cost.
        /// </summary>
        public static bool TryEvade(ICoreServerAPI sapi, ChakraSystem chakra, ShinobiConfig cfg, EntityPlayer victim, Entity attacker, DamageSource src)
        {
            if (sapi == null || !IsOn(victim) || attacker == null || src == null || src.Type == EnumDamageType.Heal) return false;
            if (src.Source == EnumDamageSource.Fall || src.Source == EnumDamageSource.Drown || src.Source == EnumDamageSource.Suicide) return false;

            // Only attacks from in front: compare the flat direction to the attacker with the victim's flat view direction.
            Vec3d toAttacker = (src.SourceEntity ?? attacker).Pos.XYZ - victim.Pos.XYZ;
            toAttacker.Y = 0.0;
            double toAttackerLength = toAttacker.Length();
            if (toAttackerLength > 0.01)
            {
                Vec3f view = victim.Pos.GetViewVector();
                double viewX = view.X;
                double viewZ = view.Z;
                double viewLength = Math.Sqrt(viewX * viewX + viewZ * viewZ);
                // Outside the cone when the cosine of the angle between the two is below the cone's cosine.
                if (viewLength > 0.01 && (toAttacker.X * viewX + toAttacker.Z * viewZ) / (toAttackerLength * viewLength)
                    < Math.Cos(cfg.SharinganEvadeConeDegrees * ((float)Math.PI / 180f))) return false;
            }
            if (sapi.World.Rand.NextDouble() >= EvadeChance(cfg, victim)) return false;
            bool paid;
            using (ChakraSenseSystem.Scope(Code)) paid = chakra.TrySpendExact(victim, cfg.SharinganEvadeChakraCost, 0f);
            if (!paid) return false;

            Vec3d chest = victim.Pos.XYZ.AddCopy(0.0, 1.2, 0.0);
            sapi.World.SpawnParticles(new SimpleParticleProperties(8f, 12f, ColorUtil.ToRgba(160, 220, 30, 30), chest.AddCopy(-0.4, -0.4, -0.4), chest.AddCopy(0.4, 0.4, 0.4), new Vec3f(-0.6f, 0f, -0.6f), new Vec3f(0.6f, 0.6f, 0.6f), 0.4f, 0f, 0.3f, 0.6f, EnumParticleModel.Quad)
            {
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -150f)
            });
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), victim, null, randomizePitch: true, 10f, 0.5f);
            sapi.ModLoader.GetModSystem<ProficiencySystem>()?.Add(victim, Code, cfg.ProficiencyPerBoltHit);
            return true;
        }
    }

    /// <summary>
    /// Server side of the Sharingan: wraps the learning-by-watching hooks so a holder with the Sharingan on learns faster
    /// and can learn secret (clan) jutsu by watching too.
    /// </summary>
    public class SharinganSystem : ModSystem
    {
        private System.Func<Entity, string, float> prevSpeed;

        private System.Func<Entity, string, bool> prevSecret;

        public override bool ShouldLoad(EnumAppSide forSide)
        {
            return forSide == EnumAppSide.Server;
        }

        public override double ExecuteOrder()
        {
            return 0.09;
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            ShinobiConfig cfg = api.ModLoader.GetModSystem<ChakraSystem>().Config;
            prevSpeed = ClanHooks.WitnessSpeed;
            prevSecret = ClanHooks.CanWitnessSecret;
            // Chain onto whatever was hooked before, so other systems' hooks keep working.
            System.Func<Entity, string, float> baseSpeed = prevSpeed;
            System.Func<Entity, string, bool> baseSecret = prevSecret;
            ClanHooks.WitnessSpeed = (Entity observer, string code) =>
            {
                float speed = baseSpeed?.Invoke(observer, code) ?? 1f;
                return !Sharingan.IsOn(observer) ? speed : Math.Max(speed, Sharingan.WitnessSpeed(cfg, observer));
            };
            ClanHooks.CanWitnessSecret = (Entity observer, string code) =>
                (baseSecret != null && baseSecret(observer, code)) || (cfg.SharinganWitnessSecret && Sharingan.IsOn(observer));
        }

        public override void Dispose()
        {
            if (prevSpeed != null)
            {
                ClanHooks.WitnessSpeed = prevSpeed;
            }
            if (prevSecret != null)
            {
                ClanHooks.CanWitnessSecret = prevSecret;
            }
        }
    }
}
