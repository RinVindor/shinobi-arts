using System;
using System.Collections.Generic;
using ProtoBuf;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Client to server: this player takes off for the limb at this block.</summary>
    [ProtoContract]
    public class BranchLeapPacket
    {
        [ProtoMember(1)] public int X;
        [ProtoMember(2)] public int Y;
        [ProtoMember(3)] public int Z;
        [ProtoMember(4)] public int Dimension;
    }

    /// <summary>Server to the other clients: this player is in a branch leap for so many seconds.</summary>
    [ProtoContract]
    public class BranchLeapShownPacket
    {
        [ProtoMember(1)] public long EntityId;
        [ProtoMember(2)] public float Seconds;
    }

    /// <summary>
    /// The server side of branch leaping. The client moves its own player; the server checks that the leap was possible,
    /// takes the chakra, gives the experience and lets the landing at the end of a paid leap be soft.
    /// </summary>
    public class BranchLeapServer : ModSystem
    {
        public const string ChannelName = "shinobiarts-branchleap";
        public const float LeafSoundRange = 16;
        public const float LeafSoundVolume = 0.6f;
        public static readonly AssetLocation LeafSound = new AssetLocation("game", "sounds/block/plant");

        /// <summary>The server sees the player a moment late, so its distance check is looser by this much.</summary>
        const float ReachSlack = 4;
        const int MinIntervalMs = 250;
        /// <summary>How long after takeoff a landing may still count as the end of the leap.</summary>
        const int LandingWindowMs = 2500;
        const int FightTickMs = 500;

        class Leaper
        {
            public long LastLeapMs = long.MinValue / 2;
            public long FreeLandingUntilMs;
            public long LastFightMs = long.MinValue / 2;
        }

        static BranchLeapServer instance;

        readonly Dictionary<long, Leaper> leapers = new Dictionary<long, Leaper>();
        ICoreServerAPI sapi;
        ShinobiConfig cfg;
        ChakraSystem chakra;
        IServerNetworkChannel channel;

        public override double ExecuteOrder() => 0.1;

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<BranchLeapPacket>().RegisterMessageType<BranchLeapShownPacket>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            instance = this;
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
            cfg = chakra.Config;
            channel = api.Network.GetChannel(ChannelName).SetMessageHandler<BranchLeapPacket>(OnLeap);
            api.Event.RegisterGameTickListener(OnFightTick, FightTickMs);
            api.Event.PlayerDisconnect += OnDisconnect;
        }

        void OnDisconnect(IServerPlayer player)
        {
            if (player.Entity != null) leapers.Remove(player.Entity.EntityId);
        }

        Leaper LeaperOf(Entity e)
        {
            if (!leapers.TryGetValue(e.EntityId, out Leaper leaper)) leapers[e.EntityId] = leaper = new Leaper();
            return leaper;
        }

        /// <summary>
        /// Server: this player hit or was hit. Unlike the chakra regen pause, spending chakra does not count, or every
        /// leap would make the next one cost more.
        /// </summary>
        public static void MarkFight(Entity e)
        {
            if (instance == null || e is not EntityPlayer) return;
            instance.LeaperOf(e).LastFightMs = instance.sapi.World.ElapsedMilliseconds;
            BranchLeapRules.SetFighting(e, true);
        }

        void OnFightTick(float dt)
        {
            long now = sapi.World.ElapsedMilliseconds;
            foreach (IPlayer player in sapi.World.AllOnlinePlayers)
            {
                if (player.Entity == null || !BranchLeapRules.IsFighting(player.Entity)) continue;
                if (now - LeaperOf(player.Entity).LastFightMs > cfg.BranchLeapFightSeconds * 1000) BranchLeapRules.SetFighting(player.Entity, false);
            }
        }

        void OnLeap(IServerPlayer player, BranchLeapPacket packet)
        {
            EntityPlayer e = player.Entity;
            if (e == null || packet == null || !BranchLeapRules.CanUse(cfg, e) || e.MountedOn != null) return;
            Leaper leaper = LeaperOf(e);
            long now = sapi.World.ElapsedMilliseconds;
            if (now - leaper.LastLeapMs < MinIntervalMs) return;

            var block = new BlockPos(packet.X, packet.Y, packet.Z, packet.Dimension);
            if (packet.Dimension != e.Pos.Dimension || !IsInReach(e, block)) return;
            Block limb = sapi.World.BlockAccessor.GetBlock(block);
            if (!PlantCutting.IsNaturalLog(limb) && !PlantCutting.IsNaturalLeaves(limb)) return;
            bool fighting = BranchLeapRules.IsFighting(e);
            if (!BranchLeapRules.CanAfford(cfg, e, fighting)) return;

            leaper.LastLeapMs = now;
            leaper.FreeLandingUntilMs = now + LandingWindowMs;
            ChakraSenseSystem.BeginContext(ChakraLeaping.Code, null);
            try { chakra.Spend(e, BranchLeapRules.Cost(cfg, e, fighting), cfg.BranchLeapChakraGrowth); }
            finally { ChakraSenseSystem.EndContext(); }
            sapi.ModLoader.GetModSystem<SkillSystem>()?.AddSkillUse(e, SkillSystem.ChakraControl, cfg.BranchLeapXp);
            sapi.ModLoader.GetModSystem<ProficiencySystem>()?.Add(e, ChakraLeaping.Code, cfg.BranchLeapProficiency);

            var arc = new LeapArc(e.Pos.XYZ, block.ToVec3d().Add(0.5, 1, 0.5));
            channel.BroadcastPacket(new BranchLeapShownPacket { EntityId = e.EntityId, Seconds = (float)arc.Seconds }, player);
            sapi.World.PlaySoundAt(LeafSound, e, player, true, LeafSoundRange, LeafSoundVolume);
        }

        bool IsInReach(EntityPlayer e, BlockPos block)
        {
            BranchLeapRules.Reach reach = BranchLeapRules.ReachOf(cfg, e);
            double dx = block.X + 0.5 - e.Pos.X, dy = block.Y + 1 - e.Pos.Y, dz = block.Z + 0.5 - e.Pos.Z;
            double sideways = reach.Sideways + ReachSlack;
            return dx * dx + dz * dz <= sideways * sideways && dy <= reach.Up + ReachSlack && dy >= -reach.Down - ReachSlack;
        }

        /// <summary>
        /// True when a fall this deep is the end of a paid branch leap. The arc rises a little before it falls, and
        /// letting go in mid-air is covered to the same depth; anything deeper is a normal fall.
        /// </summary>
        public static bool IsLandingFree(Entity e, double drop)
        {
            if (instance == null || !instance.leapers.TryGetValue(e.EntityId, out Leaper leaper)) return false;
            return instance.sapi.World.ElapsedMilliseconds < leaper.FreeLandingUntilMs && drop <= instance.cfg.BranchLeapDown + LeapArc.MaxClearance + 1;
        }

        public override void Dispose()
        {
            if (sapi == null) return;
            sapi.Event.PlayerDisconnect -= OnDisconnect;
            instance = null;
        }
    }
}
