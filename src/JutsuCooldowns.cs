using System;
using System.Collections.Generic;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Server to client: a jutsu's cooldown has just started.</summary>
    [ProtoContract]
    public class JutsuCooldownPacket
    {
        /// <summary>Ability code (the same code as the jutsu bar slot).</summary>
        [ProtoMember(1)] public string Code;

        /// <summary>Length of the cooldown in milliseconds.</summary>
        [ProtoMember(2)] public int DurationMs;
    }

    /// <summary>
    /// Tells each player's client when one of their jutsu goes on cooldown, so the jutsu bar
    /// can draw a sweep over the icon until it is ready again.
    ///
    /// Every jutsu system keeps its own cooldown timer on the server and calls
    /// <see cref="Start"/> right after starting it. The client only shows the sweep; whether a
    /// cast is allowed is still decided by the server. Test mode ignores cooldowns, so no
    /// sweep is sent for it.
    /// </summary>
    public class JutsuCooldowns : ModSystem
    {
        public const string ChannelName = "shinobiarts-cooldowns";

        static IServerNetworkChannel serverChannel;
        static ICoreClientAPI capi;

        /// <summary>Client: ability code to (start, end) in client elapsed milliseconds.</summary>
        static readonly Dictionary<string, (long startMs, long endMs)> running = new();

        public override void Start(ICoreAPI api)
        {
            // The client never sees the server's cooldown timers; this channel carries each
            // new cooldown to its caster so the jutsu bar can show it.
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<JutsuCooldownPacket>();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            serverChannel = api.Network.GetChannel(ChannelName);
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Network.GetChannel(ChannelName).SetMessageHandler<JutsuCooldownPacket>(OnCooldownStarted);
            api.Event.LeaveWorld += running.Clear;
        }

        public override void Dispose()
        {
            serverChannel = null;
            capi = null;
            running.Clear();
        }

        /// <summary>
        /// Server: tell <paramref name="player"/>'s client that <paramref name="code"/> is on
        /// cooldown for <paramref name="seconds"/>. Does nothing in test mode or for no cooldown.
        /// </summary>
        public static void Start(IServerPlayer player, string code, float seconds)
        {
            if (serverChannel == null || player?.Entity == null || code == null || seconds <= 0f) return;
            if (TestMode.On(player.Entity)) return;
            serverChannel.SendPacket(new JutsuCooldownPacket { Code = code, DurationMs = (int)(seconds * 1000f) }, player);
        }

        void OnCooldownStarted(JutsuCooldownPacket packet)
        {
            if (packet?.Code == null || packet.DurationMs <= 0) return;
            long nowMs = capi.ElapsedMilliseconds;
            running[packet.Code] = (nowMs, nowMs + packet.DurationMs);
        }

        /// <summary>
        /// Client: share of the cooldown still to run for <paramref name="code"/>, from 1 (just
        /// started) down to 0 (ready).
        /// </summary>
        public static double RemainingFraction(string code)
        {
            if (capi == null || code == null || !running.TryGetValue(code, out var span)) return 0;
            long nowMs = capi.ElapsedMilliseconds;
            if (nowMs >= span.endMs)
            {
                running.Remove(code);
                return 0;
            }
            return Math.Clamp((span.endMs - nowMs) / (double)(span.endMs - span.startMs), 0, 1);
        }

        /// <summary>Client: true while any jutsu is still on cooldown.</summary>
        public static bool AnyRunning
        {
            get
            {
                if (capi == null || running.Count == 0) return false;
                long nowMs = capi.ElapsedMilliseconds;
                foreach (var span in running.Values)
                {
                    if (span.endMs > nowMs) return true;
                }
                return false;
            }
        }
    }
}
