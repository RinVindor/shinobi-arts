using System.Collections.Generic;
using ProtoBuf;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Client to server: this player took hold of a wall, or left it.</summary>
    [ProtoContract]
    public class WallRunPacket
    {
        [ProtoMember(1)] public bool OnWall;
    }

    /// <summary>Server to the other clients: this player is on a wall, or no longer.</summary>
    [ProtoContract]
    public class WallRunShownPacket
    {
        [ProtoMember(1)] public long EntityId;
        [ProtoMember(2)] public bool OnWall;
    }

    /// <summary>
    /// The server side of Tree Climbing. The server only sees a player move down through the air beside a wall, and would
    /// count that as falling. While a player runs on a wall their fall starts where they are.
    /// </summary>
    public class WallRunServer : ModSystem
    {
        public const string ChannelName = "shinobiarts-wallrun";

        const int TickMs = 50;

        /// <summary>The server sees the player a moment late, so it looks for the wall a little further out.</summary>
        const double WallReach = 1;

        readonly HashSet<string> onWall = new HashSet<string>();
        ICoreServerAPI sapi;
        IServerNetworkChannel channel;

        public override double ExecuteOrder() => 0.1;

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<WallRunPacket>().RegisterMessageType<WallRunShownPacket>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            channel = api.Network.GetChannel(ChannelName).SetMessageHandler<WallRunPacket>(OnPacket);
            api.Event.RegisterGameTickListener(OnTick, TickMs);
            api.Event.PlayerDisconnect += OnDisconnect;
        }

        void OnPacket(IServerPlayer player, WallRunPacket packet)
        {
            if (player.Entity == null || packet == null) return;
            // Leaving: the fall, if there is one, starts here.
            if (!packet.OnWall && onWall.Contains(player.PlayerUID)) StartFallHere(player.Entity);
            bool changed = packet.OnWall ? onWall.Add(player.PlayerUID) : onWall.Remove(player.PlayerUID);
            if (changed) channel.BroadcastPacket(new WallRunShownPacket { EntityId = player.Entity.EntityId, OnWall = packet.OnWall }, player);
        }

        void OnTick(float dt)
        {
            if (onWall.Count == 0) return;
            foreach (IPlayer player in sapi.World.AllOnlinePlayers)
            {
                if (player.Entity != null && onWall.Contains(player.PlayerUID)) StartFallHere(player.Entity);
            }
        }

        void StartFallHere(EntityPlayer e)
        {
            if (!e.Alive || !AbilitySystem.IsActive(e, AbilitySystem.TreeClimbing) || !IsBesideWall(e)) return;
            e.PositionBeforeFalling.Set(e.Pos.X, e.Pos.Y, e.Pos.Z);
        }

        bool IsBesideWall(EntityPlayer e)
        {
            foreach (BlockFacing side in BlockFacing.HORIZONTALS)
            {
                if (WallProbe.Find(sapi.World.BlockAccessor, e.Pos.X, e.Pos.Y, e.Pos.Z, e.Pos.Dimension, e.CollisionBox, side, WallReach) != null) return true;
            }
            return false;
        }

        void OnDisconnect(IServerPlayer player)
        {
            if (!onWall.Remove(player.PlayerUID) || player.Entity == null) return;
            channel.BroadcastPacket(new WallRunShownPacket { EntityId = player.Entity.EntityId, OnWall = false }, player);
        }

        public override void Dispose()
        {
            if (sapi != null) sapi.Event.PlayerDisconnect -= OnDisconnect;
        }
    }
}
