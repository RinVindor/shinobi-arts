using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>Client to server: a chakra-costing ability was used (the charged leap), with its charge 0..1.</summary>
    [ProtoContract]
    public class SpendChakraPacket
    {
        [ProtoMember(1)]
        public string Ability;

        [ProtoMember(2)]
        public float Strength;
    }

    /// <summary>
    /// Client to server: an ability or jutsu was triggered, with the player's view direction and whether its seals
    /// were woven or it fizzled.
    /// </summary>
    [ProtoContract]
    public class ToggleAbilityPacket
    {
        [ProtoMember(1)]
        public string Ability;

        [ProtoMember(2)]
        public double DirX;

        [ProtoMember(3)]
        public double DirY;

        [ProtoMember(4)]
        public double DirZ;

        [ProtoMember(5)]
        public bool Woven;

        [ProtoMember(6)]
        public bool Fizzle;
    }

    /// <summary>
    /// Meditation state: client to server when the player starts or stops meditating, server to client when a hit
    /// interrupts it.
    /// </summary>
    [ProtoContract]
    public class MeditatePacket
    {
        [ProtoMember(1)]
        public bool Meditating;
    }

    /// <summary>
    /// Chakra pool per player (current and max, in watched attributes): spending, regen, growth through use,
    /// meditation, and the combat pause on regen. Also loads the mod config and registers the shared network channel.
    /// </summary>
    public class ChakraSystem : ModSystem
    {
        public const string ChannelName = "shinobiarts";

        public const string AttrKey = "shinobiarts:chakra";

        public const string ConfigFile = "shinobiarts.json";

        private ICoreServerAPI sapi;

        private ICoreClientAPI capi;

        private IClientNetworkChannel clientChannel;

        private ChakraHud hud;

        private SkillSystem skills;

        private readonly Dictionary<long, long> lastCombatMs = new Dictionary<long, long>();

        private readonly ConditionalWeakTable<EntityPlayer, object> damageHooked = new ConditionalWeakTable<EntityPlayer, object>();

        private long sitStartMs = -1L;

        private Vec3d sitStartPos;

        private bool clientMeditating;

        private static readonly object HookedMark = new object();

        public ShinobiConfig Config { get; private set; }

        public override double ExecuteOrder() => 0.05;

        public override void Start(ICoreAPI api)
        {
            Config = ShinobiConfig.Load(api, ConfigFile);
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<SpendChakraPacket>().RegisterMessageType<ToggleAbilityPacket>()
                .RegisterMessageType<MeditatePacket>()
                .RegisterMessageType<BuyPerkPacket>()
                .RegisterMessageType<ChooseNaturePacket>()
                .RegisterMessageType<HengePacket>()
                .RegisterMessageType<AdminHotbarResetPacket>()
                .RegisterMessageType<ToggleInUsePacket>()
                .RegisterMessageType<MindMessagePacket>()
                .RegisterMessageType<DrillPacket>();
        }

        /// <summary>Chakra for a charged leap with this server's config.</summary>
        public float LeapCost(Entity e, float strength) => LeapCostFor(Config, e, strength);

        /// <summary>Chakra for a charged leap (Chakra Leaping); also used by the jutsu tooltip.</summary>
        public static float LeapCostFor(ShinobiConfig cfg, Entity e, float strength)
        {
            float perkCut = cfg.EfficientLeapCostCutPerRank * PerkSystem.GetRank(e, PerkSystem.EfficientLeap);
            return strength * cfg.LeapFullChakraCost * Math.Max(0f, 1f - perkCut) * ProficiencySystem.CostMul(e, ProficiencySystem.Leap) * PerkSystem.BranchCostMul(e, SkillSystem.ChakraControl) /* Control Efficiency covers leaps (Chakra Control jutsu) */ * ChakraLeaping.LeapCostMul(cfg, e);
        }

        /// <summary>Highest max chakra this player can grow to: the config cap plus perks, declined jutsu and class bonus.</summary>
        public float MaxCap(Entity e)
        {
            return Config.ChakraMaxCap + Config.DeepReservesMaxPerRank * PerkSystem.GetRank(e, PerkSystem.DeepReserves) + PerkSystem.BoundlessReservesMax * PerkSystem.GetRank(e, PerkSystem.BoundlessReserves) + PerkSystem.ImprovedChakraPoolMax * PerkSystem.GetRank(e, PerkSystem.ImprovedChakraPool) + JutsuLearning.DeclinedChakra(e) + ShinobiClass.ChakraMaxBonus(e);
        }

        /// <summary>Seconds a player must sit still before meditation starts (shortened by Quiet Mind, at least 1).</summary>
        public float MeditationStillSeconds(Entity e)
            => Math.Max(1f, Config.MeditationStillSeconds - Config.QuietMindSecondsPerRank * PerkSystem.GetRank(e, PerkSystem.QuietMind));

        /// <summary>Chakra regen per second: base, Focused Breath and Chakra Control level, then the multipliers.</summary>
        public float RegenRate(Entity e, bool meditating)
        {
            float rate = Config.ChakraRegenPerSecond + Config.FocusedBreathRegenPerRank * PerkSystem.GetRank(e, PerkSystem.FocusedBreath) + Config.ChakraRegenPerChakraControlLevel * SkillSystem.GetLevel(e, SkillSystem.ChakraControl);
            if (meditating)
            {
                rate *= PerkSystem.GetRank(e, PerkSystem.StillWaters) > 0 ? Config.StillWatersRegenMultiplier : Config.MeditationRegenMultiplier;
            }
            // Shinobi class trait Chakra Vessel (stat shinobiChakraRegen).
            rate *= ShinobiClass.RegenMul(e);
            // Hyūga Keiketsu Kyūjo (Needle Point Relief): faster chakra while resting.
            rate *= TaijutsuSystem.KeiketsuRegenMul(e, meditating);
            return Math.Max(0f, rate);
        }

        /// <summary>Server: raises max chakra (used by Deep Reserves).</summary>
        public void AddMax(Entity e, float amount)
        {
            var tree = GetOrCreateTree(e);
            tree.SetFloat("max", Math.Min(MaxCap(e), tree.GetFloat("max", Config.ChakraStartingMax) + amount));
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        // ---------------- Shared helpers ----------------

        /// <summary>Current chakra (0 when the entity has no chakra tree).</summary>
        public static float GetCurrent(Entity e) => e?.WatchedAttributes.GetTreeAttribute(AttrKey)?.GetFloat("current") ?? 0f;

        /// <summary>Max chakra after penalties (0 when the entity has no chakra tree).</summary>
        public static float GetMax(Entity e)
        {
            var t = e?.WatchedAttributes.GetTreeAttribute(AttrKey);
            return t == null ? 0f : EffectiveMax(t);
        }

        /// <summary>Max chakra after seal penalties (Suihadō) stored as "penalty" (0..0.9) in the chakra tree.</summary>
        public static float EffectiveMax(ITreeAttribute t)
        {
            return t.GetFloat("max") * (1f - Math.Clamp(t.GetFloat("penalty"), 0f, 0.9f));
        }

        /// <summary>Sets the max chakra penalty and trims current chakra to the new cap.</summary>
        public static void SetMaxPenalty(Entity e, float penalty)
        {
            var t = e?.WatchedAttributes.GetTreeAttribute(AttrKey);
            if (t == null) return;
            t.SetFloat("penalty", Math.Clamp(penalty, 0f, 0.9f));
            float cap = EffectiveMax(t);
            if (t.GetFloat("current") > cap) t.SetFloat("current", cap);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        /// <summary>True while the server has the player marked as meditating.</summary>
        public static bool IsMeditating(Entity e)
        {
            return e?.WatchedAttributes.GetTreeAttribute(AttrKey)?.GetBool("meditating") == true;
        }

        static ITreeAttribute GetOrCreateTree(Entity e)
        {
            var tree = e.WatchedAttributes.GetTreeAttribute(AttrKey);
            if (tree == null)
            {
                tree = new TreeAttribute();
                e.WatchedAttributes[AttrKey] = tree;
            }
            return tree;
        }

        // ---------------- Server ----------------

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            skills = api.ModLoader.GetModSystem<SkillSystem>();
            api.Event.PlayerJoin += OnPlayerJoin;
            api.Event.PlayerRespawn += p => { if (p.Entity != null) { ApplyFallDamageReduction(p.Entity); HookDamage(p.Entity); } };
            api.Event.PlayerNowPlaying += p => HookDamage(p.Entity);
            api.Event.RegisterGameTickListener(OnServerTick, 500);
            api.Network.GetChannel(ChannelName)
                .SetMessageHandler<SpendChakraPacket>(OnSpendPacket)
                .SetMessageHandler<MeditatePacket>(OnMeditatePacket);
        }

        void OnPlayerJoin(IServerPlayer player)
        {
            var e = player.Entity;
            if (e == null) return;

            var tree = GetOrCreateTree(e);
            if (!tree.HasAttribute("max"))
            {
                // First time this player is seen: start with a small pool, full.
                tree.SetFloat("max", Config.ChakraStartingMax);
                tree.SetFloat("current", Config.ChakraStartingMax);
            }
            tree.SetBool("meditating", false);
            EndMeditation(e, tree);   // left the game while seated
            e.WatchedAttributes.MarkPathDirty(AttrKey);

            ApplyFallDamageReduction(e);
        }

        /// <summary>Removes this mod's fallDamageFactor modifier from a player that still has one.</summary>
        private void ApplyFallDamageReduction(EntityPlayer e)
        {
            EntityFloatStats fallDamage = e.Stats.Find("fallDamageFactor");
            if (fallDamage != null && fallDamage.ValuesByKey.ContainsKey(ChannelName))
            {
                e.Stats.Remove("fallDamageFactor", ChannelName);
            }
        }

        /// <summary>Server: true while regen is paused after spending chakra or fighting.</summary>
        public bool InCombat(Entity e)
        {
            if (e == null || !lastCombatMs.TryGetValue(e.EntityId, out long t)) return false;
            return sapi.World.ElapsedMilliseconds - t < Config.ChakraRegenCombatDelaySeconds * 1000;
        }

        /// <summary>Server (admin): lifts the regen pause right away.</summary>
        public void ClearCombat(Entity e)
        {
            if (e != null) lastCombatMs.Remove(e.EntityId);
        }

        /// <summary>Server (admin): ends meditation and tells the client to restart its stillness timer.</summary>
        public void StopMeditating(EntityPlayer e)
        {
            if (e == null) return;
            var tree = GetOrCreateTree(e);
            tree.SetBool("meditating", false);
            EndMeditation(e, tree);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            if (e.Player is IServerPlayer sp)
                sapi.Network.GetChannel(ChannelName).SendPacket(new MeditatePacket { Meditating = false }, sp);
        }

        /// <summary>Server: pauses chakra regen for the combat delay, starting now.</summary>
        public void MarkCombat(Entity e)
        {
            if (e == null || sapi == null) return;
            lastCombatMs[e.EntityId] = sapi.World.ElapsedMilliseconds;
        }

        void HookDamage(EntityPlayer e)
        {
            if (e == null || damageHooked.TryGetValue(e, out _)) return;
            var health = e.GetBehavior<EntityBehaviorHealth>();
            if (health == null) return;
            health.onDamaged += (dmg, src) => OnPlayerDamaged(e, dmg, src);
            damageHooked.Add(e, HookedMark);
        }

        /// <summary>
        /// Server: a player takes damage. Mesh armour reduces it; a hit from another entity pauses regen for both
        /// sides and interrupts meditation.
        /// </summary>
        private float OnPlayerDamaged(EntityPlayer e, float dmg, DamageSource src)
        {
            if (dmg <= 0f || src == null || src.Type == EnumDamageType.Heal)
            {
                return dmg;
            }
            dmg = NinjaGearSystem.MeshArmorReduce(e, dmg, src);
            Entity attacker = src.CauseEntity ?? src.SourceEntity;
            if (attacker == null)
            {
                return dmg;
            }
            MarkCombat(e);
            BranchLeapServer.MarkFight(e);
            if (attacker is EntityPlayer attackerPlayer && attackerPlayer.EntityId != e.EntityId)
            {
                BranchLeapServer.MarkFight(attackerPlayer);
                MarkCombat(attackerPlayer);
            }
            ITreeAttribute tree = e.WatchedAttributes.GetTreeAttribute(AttrKey);
            if (tree != null && tree.GetBool("meditating"))
            {
                tree.SetBool("meditating", value: false);
                EndMeditation(e, tree);
                e.WatchedAttributes.MarkPathDirty(AttrKey);
            }
            // The client restarts its stillness timer, otherwise it would ask to meditate again at once.
            if (e.Player is IServerPlayer sp)
            {
                sapi.Network.GetChannel(ChannelName).SendPacket(new MeditatePacket
                {
                    Meditating = false
                }, sp);
            }
            return dmg;
        }

        /// <summary>Server, every 0.5 s: meditation XP, and chakra regen for players not in combat.</summary>
        private void OnServerTick(float dt)
        {
            IPlayer[] players = sapi.World.AllOnlinePlayers;
            for (int i = 0; i < players.Length; i++)
            {
                EntityPlayer e = players[i].Entity;
                if (e == null || !e.Alive)
                {
                    continue;
                }
                ITreeAttribute tree = e.WatchedAttributes.GetTreeAttribute(AttrKey);
                if (tree == null)
                {
                    continue;
                }
                if (ShinobiClass.IsLocked(e))
                {
                    continue;
                }
                bool meditating = tree.GetBool("meditating");
                if (meditating)
                {
                    skills?.AddXp(e, SkillSystem.ChakraControl, Config.MeditationXpPerSecond * dt);
                }
                float max = EffectiveMax(tree);
                float current = tree.GetFloat("current");
                if (meditating && TestMode.On(e))
                {
                    // Test mode keeps chakra full, so meditation counts the regen it would have given.
                    tree.SetFloat(MeditationGainKey, tree.GetFloat(MeditationGainKey) + RegenRate(e, true) * dt);
                    e.WatchedAttributes.MarkPathDirty(AttrKey);
                }
                if (current >= max)
                {
                    continue;
                }
                // Test mode refills at once.
                if (TestMode.On(e))
                {
                    tree.SetFloat("current", max);
                    e.WatchedAttributes.MarkPathDirty(AttrKey);
                }
                else if (!InCombat(e))
                {
                    float regen = RegenRate(e, meditating);
                    if (!(regen <= 0f))
                    {
                        float before = current;
                        current = Math.Min(max, current + regen * dt);
                        tree.SetFloat("current", current);
                        if (meditating) tree.SetFloat(MeditationGainKey, tree.GetFloat(MeditationGainKey) + (current - before));
                        e.WatchedAttributes.MarkPathDirty(AttrKey);
                    }
                }
            }
        }

        void OnMeditatePacket(IServerPlayer player, MeditatePacket packet)
        {
            var e = player.Entity;
            if (e == null || packet == null) return;
            var tree = GetOrCreateTree(e);
            bool now = packet.Meditating && e.Alive;
            tree.SetBool("meditating", now);
            if (!now) EndMeditation(e, tree);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        /// <summary>Server: the client reports a charged leap; charges its chakra and gives the XP.</summary>
        private void OnSpendPacket(IServerPlayer player, SpendChakraPacket packet)
        {
            EntityPlayer e = player.Entity;
            if (e == null || !e.Alive || packet == null)
            {
                return;
            }
            float strength = Math.Clamp(packet.Strength, 0f, 1f);
            if (packet.Ability == ProficiencySystem.OldLeap)
            {
                float cost = LeapCost(e, strength);
                // The chakra trace this leaves is tagged as Chakra Leaping.
                ChakraSenseSystem.BeginContext("chakraleaping", null);
                float spentLeap;
                try { spentLeap = cost <= 0f ? 0f : Spend(e, cost, Config.LeapChakraGrowth); }
                finally { ChakraSenseSystem.EndContext(); }
                if (spentLeap > 0f)
                {
                    // The charged leap is part of Chakra Leaping, so it trains Chakra Control.
                    skills?.AddSkillUse(e, SkillSystem.ChakraControl, Config.LeapTaijutsuXp);
                    sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(e, ProficiencySystem.Leap, Config.ProficiencyPerLeap);
                }
            }
        }

        /// <summary>
        /// Server: spends up to `amount` chakra (as much as there is), pauses regen, and grows max chakra by `growth`
        /// up to the cap. Returns the chakra actually spent.
        /// </summary>
        public float Spend(Entity e, float amount, float growth)
        {
            if (TestMode.On(e))
            {
                // Test mode still leaves a chakra trace, so sensing can be tested alone, and the cost still
                // counts toward jutsu in development.
                OnSpent(e, amount);
                return Math.Max(0f, amount);
            }
            if (ShinobiClass.IsLocked(e))
            {
                return 0f;
            }
            ITreeAttribute tree = GetOrCreateTree(e);
            float current = tree.GetFloat("current");
            float max = tree.GetFloat("max", Config.ChakraStartingMax);
            float spent = Math.Min(current, amount);
            if (spent <= 0f)
            {
                return 0f;
            }
            tree.SetFloat("current", current - spent);
            OnSpent(e, spent);
            MarkCombat(e);
            tree.SetFloat("max", Math.Max(max, Math.Min(MaxCap(e), max + growth)));
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            return spent;
        }

        /// <summary>
        /// Server: chakra was spent (or, in test mode, would have been). Every spend leaves a chakra trace, and chakra
        /// spent on a jutsu develops the jutsu in progress in the same skill line.
        /// </summary>
        static void OnSpent(Entity e, float amount)
        {
            ChakraSenseSystem.OnSpend(e, amount);
            JutsuLearning.OnJutsuChakra(e, ChakraSenseSystem.CurrentJutsu, amount);
        }

        /// <summary>
        /// Server: meditation ended (stood up, moved, got hit, admin stop, or left the game while seated). The
        /// chakra regained while seated develops every jutsu in progress at once.
        /// </summary>
        void EndMeditation(Entity e, ITreeAttribute tree)
        {
            float gained = tree?.GetFloat(MeditationGainKey) ?? 0f;
            if (tree == null || !tree.HasAttribute(MeditationGainKey)) return;
            tree.RemoveAttribute(MeditationGainKey);
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            if (gained > 0f) JutsuLearning.OnMeditated(e, gained);
        }

        /// <summary>Chakra tree key: chakra regained during the current meditation (shown in the Ninja Arts window).</summary>
        public const string MeditationGainKey = "medgain";

        /// <summary>Chakra regained so far in the current meditation (both sides).</summary>
        public static float MeditationGain(Entity e) => e?.WatchedAttributes.GetTreeAttribute(AttrKey)?.GetFloat(MeditationGainKey) ?? 0f;

        /// <summary>Server: adds chakra, up to the max after penalties.</summary>
        public void Restore(Entity e, float amount)
        {
            if (!(amount <= 0f))
            {
                ITreeAttribute tree = GetOrCreateTree(e);
                float cap = tree.HasAttribute("max") ? EffectiveMax(tree) : Config.ChakraStartingMax;
                tree.SetFloat("current", Math.Min(cap, tree.GetFloat("current") + amount));
                e.WatchedAttributes.MarkPathDirty(AttrKey);
            }
        }

        /// <summary>Server: spends exactly `amount` if the player has that much; false (and nothing spent) otherwise.</summary>
        public bool TrySpendExact(Entity e, float amount, float growth)
        {
            if (TestMode.On(e))
            {
                OnSpent(e, amount);   // test casts still leave traces and develop jutsu
                return true;
            }
            if (ShinobiClass.IsLocked(e) || GetCurrent(e) < amount)
            {
                return false;
            }
            Spend(e, amount, growth);
            return true;
        }

        // ---------------- Client ----------------

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            clientChannel = api.Network.GetChannel(ChannelName);
            hud = new ChakraHud(api, Config);
            api.Gui.RegisterDialog(hud);
            api.Event.LevelFinalize += () => hud.TryOpen();
            api.Event.RegisterGameTickListener(OnClientMeditationTick, 250);
            clientChannel.SetMessageHandler<MeditatePacket>(OnClientMeditationInterrupted);
        }

        /// <summary>
        /// Client: sitting with the vanilla sit key (G) and not moving for a while
        /// starts meditation. Moving, standing up or dying ends it.
        /// </summary>
        void OnClientMeditationTick(float dt)
        {
            var e = capi.World.Player?.Entity;
            if (e == null) return;

            bool sitting = e.Alive && e.Controls.FloorSitting;
            long now = capi.World.ElapsedMilliseconds;

            if (!sitting)
            {
                sitStartMs = -1;
                SetClientMeditating(false);
                return;
            }

            Vec3d pos = e.Pos.XYZ;
            if (sitStartMs < 0 || sitStartPos == null || pos.SquareDistanceTo(sitStartPos) > 0.01)
            {
                // Just sat down, or got moved: restart the stillness timer.
                sitStartMs = now;
                sitStartPos = pos;
                SetClientMeditating(false);
                return;
            }

            if (now - sitStartMs >= MeditationStillSeconds(e) * 1000)
            {
                SetClientMeditating(true);
            }
        }

        /// <summary>Client: the server says we were hit, so meditation stops and the stillness timer restarts.</summary>
        void OnClientMeditationInterrupted(MeditatePacket packet)
        {
            if (packet == null || packet.Meditating) return;
            clientMeditating = false;
            sitStartMs = capi.World.ElapsedMilliseconds;
            sitStartPos = capi.World.Player?.Entity?.Pos.XYZ;
        }

        private void SetClientMeditating(bool on)
        {
            if (clientMeditating != on)
            {
                clientMeditating = on;
                clientChannel?.SendPacket(new MeditatePacket
                {
                    Meditating = on
                });
                // No "Meditating" popup: the chakra HUD shows the faster regen.
            }
        }

        /// <summary>
        /// Client: report an ability use to the server, and show the cost on the
        /// bar right away instead of waiting for the server's update.
        /// </summary>
        public void ClientSpend(string ability, float strength, float predictedCost)
        {
            clientChannel?.SendPacket(new SpendChakraPacket { Ability = ability, Strength = strength });
            ClientPredictSpend(predictedCost);
        }

        /// <summary>Client: shows a cost on the bar right away, before the server's update arrives.</summary>
        public void ClientPredictSpend(float predictedCost)
        {
            var e = capi?.World.Player?.Entity;
            var tree = e?.WatchedAttributes.GetTreeAttribute(AttrKey);
            if (tree != null && !TestMode.On(e))
            {
                tree.SetFloat("current", Math.Max(0f, tree.GetFloat("current") - predictedCost));
            }
        }

        /// <summary>Client: asks the server to trigger an ability, sending the current view direction.</summary>
        public void ClientSendToggle(string ability, bool woven = false, bool fizzle = false)
        {
            var dir = capi?.World.Player?.Entity?.Pos.GetViewVector();
            clientChannel?.SendPacket(new ToggleAbilityPacket
            {
                Ability = ability,
                Woven = woven,
                Fizzle = fizzle,
                DirX = dir?.X ?? 0,
                DirY = dir?.Y ?? 0,
                DirZ = dir?.Z ?? 0
            });
        }

        public override void Dispose()
        {
            hud?.Dispose();
        }
    }
}
