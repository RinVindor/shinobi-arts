using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Client to server: the toggled jutsu that are doing something right now.</summary>
    [ProtoContract]
    public class ToggleInUsePacket
    {
        [ProtoMember(1)]
        public string[] Codes;
    }

    /// <summary>
    /// Tracks whether a continuous toggle (water walking, tree climbing, night eyes...) is actually in use, so it only
    /// costs chakra and earns XP while it does something. The client decides and reports it to the server every 250 ms.
    /// </summary>
    public class ToggleUseSystem : ModSystem
    {
        private static readonly Dictionary<long, HashSet<string>> reported = new Dictionary<long, HashSet<string>>();

        private ICoreClientAPI capi;

        private ChakraSystem chakra;

        private HashSet<string> lastSent = new HashSet<string>();

        private long lastSentMs;

        public static long LastDigMs;

        public static bool OreShowing;

        public override double ExecuteOrder() => 0.08;

        public override void Start(ICoreAPI api) => chakra = api.ModLoader.GetModSystem<ChakraSystem>();

        // ---------------- Server ----------------

        public override void StartServerSide(ICoreServerAPI api)
        {
            reported.Clear();
            api.Network.GetChannel(ChakraSystem.ChannelName).SetMessageHandler<ToggleInUsePacket>((p, pk) =>
            {
                if (p?.Entity == null) return;
                reported[p.Entity.EntityId] = new HashSet<string>(pk.Codes ?? Array.Empty<string>());
            });
            api.Event.PlayerDisconnect += p => { if (p?.Entity != null) reported.Remove(p.Entity.EntityId); };
        }

        /// <summary>Server: the client says this toggle is doing something right now.</summary>
        public static bool Reported(Entity e, string code)
            => e != null && reported.TryGetValue(e.EntityId, out var set) && set.Contains(code);

        // ---------------- Client ----------------

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Event.RegisterGameTickListener(ClientTick, 250);
        }

        void ClientTick(float dt)
        {
            var e = capi.World?.Player?.Entity;
            if (e == null) return;

            var now = new HashSet<string>();
            if (e.Alive)
            {
                foreach (var a in AbilitySystem.Abilities)
                    if (a.Kind == AbilityKind.Continuous && AbilitySystem.IsActive(e, a.Code) && ClientInUse(e, a.Code))
                        now.Add(a.Code);
            }

            long ms = capi.World.ElapsedMilliseconds;
            if (now.SetEquals(lastSent) && ms - lastSentMs < 3000) return;
            lastSent = now;
            lastSentMs = ms;
            capi.Network.GetChannel(ChakraSystem.ChannelName).SendPacket(new ToggleInUsePacket { Codes = now.ToArray() });
        }

        private bool ClientInUse(EntityPlayer e, string code)
        {
            switch (code)
            {
                case AbilitySystem.WaterWalking:
                    return OnWaterSurface(e);
                case AbilitySystem.TreeClimbing:
                    return WallRunSystem.IsOnWall(e);
                case AbilitySystem.ChakraRunning:
                    return ChakraRunningPatch.Sprinting(e);
                case TaijutsuTechniques.Shouja:
                    return Moving(e);
                case ClanJutsu.Shikyaku:
                    return Moving(e);
                case EarthJutsu.OreSense:
                    return OreShowing;
                case EarthJutsu.StoneMining:
                    return Environment.TickCount64 - LastDigMs < 500;
                case EarthBurrow.Burrow:
                    return EarthBurrow.IsBurrowing(e);
                case VisionJutsu.CatEyes:
                case VisionJutsu.OwlEyes:
                    return InDarkness(e);
                default:
                    return false;
            }
        }

        static bool Moving(EntityPlayer e) => e.Controls.TriesToMove && e.MountedOn == null;

        private bool OnWaterSurface(EntityPlayer e)
        {
            if (!e.OnGround || e.Swimming || e.Controls.Sneak || WallRunSystem.IsOnWall(e))
            {
                return false;
            }
            IBlockAccessor blockAccessor = capi.World.BlockAccessor;
            BlockPos pos = new BlockPos((int)Math.Floor(e.Pos.X), (int)Math.Floor(e.Pos.Y - 0.05), (int)Math.Floor(e.Pos.Z), e.Pos.Dimension);
            // Partial blocks under the water (terrain slabs etc.) count, like WaterWalkingPatch.
            return WaterWalkingPatch.IsWalkableSurface(blockAccessor, pos);
        }

        bool InDarkness(EntityPlayer e)
        {
            var pos = new BlockPos((int)Math.Floor(e.Pos.X), (int)Math.Floor(e.Pos.Y + e.LocalEyePos.Y), (int)Math.Floor(e.Pos.Z), e.Pos.Dimension);
            int light = capi.World.BlockAccessor.GetLightLevel(pos, EnumLightLevelType.MaxTimeOfDayLight);
            return light < (chakra?.Config?.NightEyesInUseBelowLight ?? 12);
        }
    }
}
