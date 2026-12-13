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
    /// <summary>Seals a player has formed so far, relayed to nearby players.</summary>
    [ProtoContract]
    public class SealShowPacket
    {
        /// <summary>Seal indices (HandSeals.Names order) formed so far.</summary>
        [ProtoMember(1)] public int[] Seals;
        /// <summary>Total seals in the sequence.</summary>
        [ProtoMember(2)] public int Total;
        /// <summary>0 weaving, 1 completed, 2 fizzled or cancelled.</summary>
        [ProtoMember(3)] public int State;
        /// <summary>Set by the server: who is forming the seals.</summary>
        [ProtoMember(4)] public long EntityId;
        /// <summary>Client to server only: the jutsu being woven (never relayed).</summary>
        [ProtoMember(5)] public string JutsuCode;
    }

    /// <summary>
    /// Shows the hand seals a player forms as icons above their head, for other
    /// players nearby (Vintage Story has no finger animation). The caster's client
    /// reports each correct seal; the server relays it to players in range.
    /// A seal-disguising jutsu can later swap the seals here before relaying.
    /// </summary>
    public class SealDisplay : ModSystem
    {
        public const string ChannelName = "shinobiarts-sealdisplay";
        public const int Weaving = 0, Done = 1, Fizzled = 2;

        ICoreClientAPI capi;
        ICoreServerAPI sapi;
        IClientNetworkChannel clientChannel;
        IServerNetworkChannel serverChannel;
        ShinobiConfig config;
        SealIconRenderer renderer;

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<SealShowPacket>();
        }

        // ---------------- Server ----------------

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            config = api.ModLoader.GetModSystem<ChakraSystem>().Config;
            serverChannel = api.Network.GetChannel(ChannelName).SetMessageHandler<SealShowPacket>(OnClientSeals);
        }

        void OnClientSeals(IServerPlayer from, SealShowPacket p)
        {
            var e = from.Entity;
            if (e == null || p.Seals == null || p.Seals.Length > 16 || p.Total < 0 || p.Total > 16) return;
            if (p.Seals.Any(s => s < 0 || s >= HandSeals.Names.Length)) return;

            p.EntityId = e.EntityId;
            string jutsuCode = p.JutsuCode;
            p.JutsuCode = null;
            // Dōta no Jutsu: most viewers see fake or blurred seals instead.
            var shown = sapi.ModLoader.GetModSystem<DoutaSystem>()?.Disguise(from, jutsuCode, p) ?? p;
            Relay(e, from, p, shown);
        }

        /// <summary>Sends the seals to every other player within the display range; Douta see-through viewers get the real ones.</summary>
        void Relay(Entity e, IServerPlayer from, SealShowPacket real, SealShowPacket shown)
        {
            double range = config?.SealDisplayRange ?? 24;
            double rangeSq = range * range;
            foreach (var pl in sapi.World.AllOnlinePlayers)
            {
                if (pl is not IServerPlayer sp || sp == from || sp.ConnectionState != EnumClientState.Playing) continue;
                if (sp.Entity == null || sp.Entity.Pos.Dimension != e.Pos.Dimension) continue;
                if (sp.Entity.Pos.SquareDistanceTo(e.Pos) > rangeSq) continue;
                serverChannel.SendPacket(shown != real && DoutaSystem.SeesThrough(sp) ? real : shown, sp);
            }
        }

        /// <summary>Server: shows a non-player caster's seals (NPC shinobi) to nearby players, as a player's own are shown.</summary>
        public void ShowFor(Entity caster, IEnumerable<string> seals, int total, int state)
        {
            if (sapi == null || caster == null) return;
            var p = new SealShowPacket
            {
                Seals = seals.Select(HandSeals.IndexOf).Where(i => i >= 0).ToArray(),
                Total = total,
                State = state,
                EntityId = caster.EntityId
            };
            Relay(caster, null, p, p);
        }

        // ---------------- Client ----------------

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            config = api.ModLoader.GetModSystem<ChakraSystem>().Config;
            clientChannel = api.Network.GetChannel(ChannelName).SetMessageHandler<SealShowPacket>(OnServerSeals);
            api.Event.LeaveWorld += () => { renderer?.Stop(); renderer = null; };
        }

        /// <summary>Client: tell nearby players which seals we've formed so far.</summary>
        public void Report(string jutsuCode, IEnumerable<string> seals, int total, int state)
        {
            if (clientChannel == null || !clientChannel.Connected) return;
            var idx = seals.Select(HandSeals.IndexOf).Where(i => i >= 0).ToArray();
            if (idx.Length == 0 && state != Weaving) return;
            clientChannel.SendPacket(new SealShowPacket { Seals = idx, Total = total, State = state, JutsuCode = jutsuCode });
        }

        void OnServerSeals(SealShowPacket p)
        {
            if (config != null && !config.ShowSealIcons) return;
            renderer ??= new SealIconRenderer(capi);
            renderer.Show(p);
        }

        public override void Dispose()
        {
            renderer?.Stop();
            renderer = null;
        }
    }

    /// <summary>
    /// Draws seal icons above other players' heads, the way name tags are drawn.
    /// Registered only while at least one player is showing seals.
    /// </summary>
    public class SealIconRenderer : IRenderer
    {
        /// <summary>Seal index the server uses for a blurred, unreadable seal.</summary>
        public const int BlurIndex = 12;
        const float IconW = 64, IconH = 80;
        const long LingerMs = 1600;   // after the last seal / completion
        const long StaleMs = 5000;    // weaving but no update (lost packet)

        class Shown
        {
            public int[] Seals;
            public int Total;
            public int State;
            public long UpdatedMs;
        }

        readonly ICoreClientAPI capi;
        readonly Dictionary<long, Shown> shown = new();
        readonly int[] textures = new int[13];
        bool registered;

        public SealIconRenderer(ICoreClientAPI capi) { this.capi = capi; }

        public double RenderOrder => 0.41;
        public int RenderRange => 999;

        public void Show(SealShowPacket p)
        {
            shown[p.EntityId] = new Shown { Seals = p.Seals ?? Array.Empty<int>(), Total = p.Total, State = p.State, UpdatedMs = capi.World.ElapsedMilliseconds };
            if (!registered)
            {
                capi.Event.RegisterRenderer(this, EnumRenderStage.Ortho, "shinobiarts-sealicons");
                registered = true;
            }
        }

        public void Stop()
        {
            shown.Clear();
            if (registered) capi.Event.UnregisterRenderer(this, EnumRenderStage.Ortho);
            registered = false;
        }

        int Texture(int seal)
        {
            if (seal < 0 || seal > BlurIndex) seal = BlurIndex;
            if (textures[seal] == 0)
            {
                string name = seal == BlurIndex ? "blur" : HandSeals.Names[seal].ToLowerInvariant();
                textures[seal] = capi.Render.GetOrLoadTexture(new AssetLocation("shinobiarts", "textures/seals/" + name + ".png"));
            }
            return textures[seal];
        }

        public void OnRenderFrame(float dt, EnumRenderStage stage)
        {
            long now = capi.World.ElapsedMilliseconds;
            var self = capi.World.Player?.Entity;
            if (self == null) return;
            var rapi = capi.Render;

            List<long> expired = null;
            foreach (var (id, s) in shown)
            {
                long age = now - s.UpdatedMs;
                if (age > (s.State == SealDisplay.Weaving ? StaleMs : LingerMs)) { (expired ??= new()).Add(id); continue; }

                var e = capi.World.GetEntityById(id);
                if (e == null || !e.Alive || s.Seals.Length == 0) continue;

                var above = new Vec3d(e.Pos.X, e.Pos.InternalY + e.SelectionBox.Y2 + 0.2, e.Pos.Z);
                Vec3d pos = MatrixToolsd.Project(above, rapi.PerspectiveProjectionMat, rapi.PerspectiveViewMat, rapi.FrameWidth, rapi.FrameHeight);
                if (pos.Z < 0) continue; // behind us

                float scale = Math.Min(1f, 4f / Math.Max(1, (float)pos.Z));
                if (scale > 0.75f) scale = 0.75f + (scale - 0.75f) / 2;
                float ui = 1f;
                float w = IconW * 0.75f * scale * ui, h = IconH * 0.75f * scale * ui, gap = 4 * scale * ui;

                // Fade out once finished.
                float alpha = s.State == SealDisplay.Weaving ? 1f : GameMath.Clamp(1f - (age - LingerMs * 0.5f) / (LingerMs * 0.5f), 0f, 1f);
                int n = s.Seals.Length;
                float rowW = n * w + (n - 1) * gap;
                float x0 = (float)pos.X - rowW / 2;
                // Above the name tag (about 30 px tall at this scale).
                float y = rapi.FrameHeight - (float)pos.Y - h - 34 * scale * ui;

                for (int i = 0; i < n; i++)
                {
                    bool newest = i == n - 1 && s.State == SealDisplay.Weaving;
                    Vec4f tint = s.State == SealDisplay.Fizzled
                        ? new Vec4f(1f, 0.45f, 0.45f, alpha)
                        : new Vec4f(1f, 1f, 1f, alpha * (newest || s.State == SealDisplay.Done ? 1f : 0.7f));
                    float grow = newest ? 1.15f : 1f;
                    rapi.Render2DTexture(Texture(s.Seals[i]), x0 + i * (w + gap) - w * (grow - 1) / 2, y - h * (grow - 1), w * grow, h * grow, 20, tint);
                }
            }

            if (expired != null)
            {
                foreach (var id in expired) shown.Remove(id);
                if (shown.Count == 0) Stop();
            }
        }

        public void Dispose() => Stop();
    }
}
