using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Non-lethal "strain" (ND20 non-lethal damage). Genjutsu damage such as
    /// Shinheki fills a hidden strain meter instead of hurting health. When strain reaches the victim's
    /// current health they are knocked out (GenjutsuEffect.KnockedOut) for a few seconds; damage does not
    /// wake them. Strain drains back over time. Server only, nothing saved.
    /// </summary>
    public class StrainSystem : ModSystem
    {
        class Meter
        {
            public float Value;
            public long LastMs;
        }

        ICoreServerAPI sapi;
        ChakraSystem chakra;
        static StrainSystem instance;
        readonly Dictionary<long, Meter> meters = new();

        ShinobiConfig Config => chakra.Config;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Server;

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            instance = this;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            api.Event.RegisterGameTickListener(_ => Prune(), 5000);
            api.Event.PlayerDeath += (p, ds) => { if (p?.Entity != null) meters.Remove(p.Entity.EntityId); };
        }

        /// <summary>Current strain of an entity (after draining).</summary>
        public static float Get(Entity e)
        {
            var s = instance;
            if (s == null || e == null || !s.meters.TryGetValue(e.EntityId, out var m)) return 0f;
            s.Drain(m);
            return m.Value;
        }

        void Drain(Meter m)
        {
            long now = sapi.World.ElapsedMilliseconds;
            m.Value = Math.Max(0f, m.Value - Config.StrainDecayPerSecond * (now - m.LastMs) / 1000f);
            m.LastMs = now;
        }

        /// <summary>
        /// Adds strain. Returns true if the victim was knocked out by it.
        /// </summary>
        public static bool Add(Entity victim, float amount, Entity caster)
        {
            var s = instance;
            if (s == null || victim == null || !victim.Alive || amount <= 0f) return false;
            var health = victim.GetBehavior<EntityBehaviorHealth>();
            if (health == null) return false;

            if (!s.meters.TryGetValue(victim.EntityId, out var m))
            {
                m = new Meter { LastMs = s.sapi.World.ElapsedMilliseconds };
                s.meters[victim.EntityId] = m;
            }
            s.Drain(m);
            m.Value += amount;
            if (m.Value < health.Health) return false;

            // Knocked out: like ND20, strain at or above current health means unconsciousness.
            bool isPlayer = victim is EntityPlayer;
            float seconds = isPlayer ? s.Config.StrainKnockoutSecondsPlayer : s.Config.StrainKnockoutSecondsCreature;
            var gs = s.sapi.ModLoader.GetModSystem<GenjutsuSystem>();
            bool done = gs != null && gs.ApplyEffect(victim, GenjutsuEffect.KnockedOut, seconds, caster);
            // Half the meter drains away with the blackout, so they don't drop again the moment they wake.
            m.Value = health.Health * 0.5f;
            if (done && caster is EntityPlayer cp && cp.Player is IServerPlayer sp)
            {
                sp.SendMessage(GlobalConstants.GeneralChatGroup, (isPlayer ? (victim as EntityPlayer)?.Player?.PlayerName : victim.GetName()) + " is knocked out by the strain.", EnumChatType.Notification);
            }
            return done;
        }

        void Prune()
        {
            if (meters.Count == 0) return;
            var drop = new List<long>();
            foreach (var kv in meters)
            {
                Drain(kv.Value);
                if (kv.Value.Value <= 0f) drop.Add(kv.Key);
            }
            foreach (long id in drop) meters.Remove(id);
        }
    }
}
