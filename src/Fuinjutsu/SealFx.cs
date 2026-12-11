using System;
using System.Collections.Generic;
using Cairo;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Server -> client: play the Fūinjutsu script burst on a block face.</summary>
    [ProtoContract]
    public class SealBurstPacket
    {
        [ProtoMember(1)] public double X;
        [ProtoMember(2)] public double Y;
        [ProtoMember(3)] public double Z;
        [ProtoMember(4)] public int Face;
        [ProtoMember(5)] public bool Reverse;
        /// <summary>The jutsu's glyph, only for viewers who know it and have the caster's Fūinjutsu level.</summary>
        [ProtoMember(6)] public byte[] Glyph;
        [ProtoMember(7)] public long CasterId;
        [ProtoMember(8)] public float Size;
    }

    /// <summary>
    /// The Fūinjutsu animation (design doc "Fūinjutsu animation"): the caster presses a palm forward, a ring of
    /// black formula script with spokes spreads over the target face in about 0.6 s, settles into the jutsu's glyph
    /// (for those who can read it) and fades. Releasing plays it backwards. Client renderer is registered only
    /// while a burst is playing.
    /// </summary>
    public class SealFxSystem : ModSystem, IRenderer
    {
        public const string ChannelName = "shinobiarts-sealfx";
        const float SpreadS = 0.6f, GlyphS = 0.9f, FadeS = 1.0f;

        class Burst { public SealBurstPacket P; public long StartMs; public LoadedTexture Glyph; }

        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        readonly List<Burst> bursts = new();
        bool registered, failed;
        MeshRef quad;
        int scriptTex;
        readonly Matrixf mat = new Matrixf();
        AnimationMetaData palmMeta;

        public double RenderOrder => 0.6;
        public int RenderRange => 64;

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<SealBurstPacket>();
        }

        public override void StartServerSide(ICoreServerAPI api) { sapi = api; }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Network.GetChannel(ChannelName).SetMessageHandler<SealBurstPacket>(OnBurst);
            palmMeta = new AnimationMetaData
            {
                Code = "shinobiarts-palmpress",
                Animation = "shinobiarts-palmpress",
                AnimationSpeed = 1f,
                EaseInSpeed = 12f,
                EaseOutSpeed = 6f,
                BlendMode = EnumAnimationBlendMode.Average,
                ElementWeight = new Dictionary<string, float> { ["UpperArmR"] = 100f, ["LowerArmR"] = 100f },
                ElementBlendMode = new Dictionary<string, EnumAnimationBlendMode> { ["UpperArmR"] = EnumAnimationBlendMode.Average, ["LowerArmR"] = EnumAnimationBlendMode.Average },
                ClientSide = true
            }.Init();
        }

        // ---------------- server ----------------

        /// <summary>
        /// Plays the burst for everyone within 48 blocks. <paramref name="code"/> is the jutsu whose glyph shows to
        /// viewers who know it and have at least <paramref name="caster"/>'s Fūinjutsu level.
        /// </summary>
        public static void Send(ICoreServerAPI sapi, Entity caster, Vec3d center, BlockFacing face, string code, bool reverse, float size = 1f)
        {
            var sys = sapi.ModLoader.GetModSystem<SealFxSystem>();
            if (sys == null) return;
            int lvl = SkillSystem.GetLevel(caster, SkillSystem.Fuinjutsu);
            byte[] glyph = code != null && FuinSeals.Get(code)?.Painted == true ? FuinSeals.Pack(FuinSeals.Glyph(sapi.World.Seed, code)) : null;
            foreach (IServerPlayer plr in sapi.World.AllOnlinePlayers)
            {
                var e = plr.Entity;
                if (e == null || e.Pos.SquareDistanceTo(center) > 48 * 48) continue;
                bool reads = glyph != null && (TestMode.On(e) || (JutsuLearning.Knows(e, code) && SkillSystem.GetLevel(e, SkillSystem.Fuinjutsu) >= lvl));
                sapi.Network.GetChannel(ChannelName).SendPacket(new SealBurstPacket
                {
                    X = center.X,
                    Y = center.Y,
                    Z = center.Z,
                    Face = face.Index,
                    Reverse = reverse,
                    Glyph = reads ? glyph : null,
                    CasterId = caster.EntityId,
                    Size = size
                }, plr);
            }
        }

        /// <summary>Centre of the face of a block the caster pressed, nudged off the surface.</summary>
        public static Vec3d FaceCenter(BlockPos pos, BlockFacing face)
        {
            var n = face.Normalf;
            return new Vec3d(pos.X + 0.5 + n.X * 0.51, pos.Y + 0.5 + n.Y * 0.51, pos.Z + 0.5 + n.Z * 0.51);
        }

        // ---------------- client ----------------

        void OnBurst(SealBurstPacket p)
        {
            var b = new Burst { P = p, StartMs = capi.World.ElapsedMilliseconds };
            if (p.Glyph != null) b.Glyph = MakeGlyphTexture(p.Glyph);
            bursts.Add(b);
            if (bursts.Count > 16) { Dispose(bursts[0]); bursts.RemoveAt(0); }
            // The palm press, on whoever cast it.
            var caster = capi.World.GetEntityById(p.CasterId) as EntityAgent;
            if (caster?.AnimManager != null && !p.Reverse)
            {
                caster.AnimManager.StartAnimation(palmMeta);
                long id = p.CasterId;
                capi.Event.RegisterCallback(_ => (capi.World.GetEntityById(id) as EntityAgent)?.AnimManager?.StopAnimation("shinobiarts-palmpress"), 900);
            }
            if (!registered && !failed)
            {
                capi.Event.RegisterRenderer(this, EnumRenderStage.Opaque, "shinobiarts-sealfx");
                registered = true;
            }
        }

        LoadedTexture MakeGlyphTexture(byte[] glyph)
        {
            try
            {
                var px = FuinSeals.Unpack(glyph);
                const int cs = 4;
                using var surf = new ImageSurface(Format.Argb32, 32 * cs, 32 * cs);
                using var ctx = new Context(surf);
                ctx.SetSourceRGBA(0.04, 0.03, 0.03, 1);
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 32; x++)
                        if (px[y * 32 + x]) { ctx.Rectangle(x * cs, y * cs, cs, cs); ctx.Fill(); }
                var tex = new LoadedTexture(capi);
                capi.Gui.LoadOrUpdateCairoTexture(surf, true, ref tex);
                return tex;
            }
            catch (Exception ex) { capi.Logger.Warning("[shinobiarts] Seal glyph texture failed: {0}", ex.Message); return null; }
        }

        static void Dispose(Burst b) { b.Glyph?.Dispose(); b.Glyph = null; }

        MeshRef BuildQuad()
        {
            var m = new MeshData(4, 6);
            int c = -1;
            m.AddVertex(-1, 0, -1, 0, 0, c);
            m.AddVertex(1, 0, -1, 1, 0, c);
            m.AddVertex(1, 0, 1, 1, 1, c);
            m.AddVertex(-1, 0, 1, 0, 1, c);
            m.AddIndices(0, 1, 2, 0, 2, 3);
            return capi.Render.UploadMesh(m);
        }

        /// <summary>Rotates the flat (Y-up) quad so it lies on the given face.</summary>
        static void Orient(Matrixf m, int face)
        {
            switch (face)
            {
                case 0: m.RotateX(-GameMath.PIHALF); break;   // north: normal -Z
                case 1: m.RotateZ(-GameMath.PIHALF); break;   // east: normal +X
                case 2: m.RotateX(GameMath.PIHALF); break;    // south: normal +Z
                case 3: m.RotateZ(GameMath.PIHALF); break;    // west: normal -X
                case 4: break;                                // up
                case 5: m.RotateX(GameMath.PI); break;        // down
            }
        }

        public void OnRenderFrame(float dt, EnumRenderStage stage)
        {
            long now = capi.World.ElapsedMilliseconds;
            float total = SpreadS + GlyphS + FadeS;
            for (int i = bursts.Count - 1; i >= 0; i--)
                if ((now - bursts[i].StartMs) / 1000f > total) { Dispose(bursts[i]); bursts.RemoveAt(i); }
            if (bursts.Count == 0 || failed)
            {
                if (registered) { capi.Event.UnregisterRenderer(this, EnumRenderStage.Opaque); registered = false; }
                return;
            }
            var me = capi.World.Player?.Entity;
            if (me == null) return;
            var render = capi.Render;
            var prev = render.CurrentActiveShader;
            try
            {
                quad ??= BuildQuad();
                if (scriptTex == 0) scriptTex = render.GetOrLoadTexture(new AssetLocation("shinobiarts", "textures/effect/sealscript.png"));
                var cam = me.CameraPos;
                prev?.Stop();
                render.GlToggleBlend(true);
                render.GLDepthMask(false);
                render.GlDisableCullFace();
                foreach (var b in bursts)
                {
                    float t = (now - b.StartMs) / 1000f;
                    if (b.P.Reverse) t = total - t;          // play backwards: glyph first, script pulls back in
                    float size = Math.Max(0.3f, b.P.Size);
                    // script ring: spreads 0..SpreadS, holds, fades while the glyph shows
                    float spread = GameMath.Clamp(t / SpreadS, 0, 1);
                    float ringScale = size * 1.6f * (0.15f + 0.85f * (1 - (1 - spread) * (1 - spread)));
                    float ringAlpha = t < SpreadS ? spread : GameMath.Clamp(1 - (t - SpreadS) / GlyphS, 0, 1);
                    if (ringAlpha > 0.01f) Draw(render, b, cam, scriptTex, ringScale, ringAlpha * 0.95f);
                    // glyph: fades in as the script settles, then fades out
                    if (b.Glyph != null)
                    {
                        float ga = t < SpreadS * 0.6f ? 0 : t < SpreadS + GlyphS ? GameMath.Clamp((t - SpreadS * 0.6f) / 0.4f, 0, 1) : GameMath.Clamp(1 - (t - SpreadS - GlyphS) / FadeS, 0, 1);
                        if (ga > 0.01f) Draw(render, b, cam, b.Glyph.TextureId, size * 0.45f, ga);
                    }
                }
            }
            catch (Exception ex)
            {
                failed = true;
                foreach (var b in bursts) Dispose(b);
                bursts.Clear();
                capi.Logger.Error("[shinobiarts] Seal script effect can't be drawn, turning it off: {0}", ex);
            }
            finally
            {
                render.GLDepthMask(true);
                render.GlToggleBlend(false);
                render.GlEnableCullFace();
                prev?.Use();
            }
        }

        void Draw(IRenderAPI render, Burst b, Vec3d cam, int tex, float scale, float alpha)
        {
            var p = b.P;
            var prog = render.PreparedStandardShader((int)p.X, (int)p.Y, (int)p.Z);
            prog.Tex2D = tex;
            prog.RgbaTint = new Vec4f(1f, 1f, 1f, alpha);
            mat.Identity().Translate(p.X - cam.X, p.Y - cam.Y, p.Z - cam.Z);
            Orient(mat, p.Face);
            mat.Scale(scale, 1f, scale);
            prog.ModelMatrix = mat.Values;
            prog.ViewMatrix = render.CameraMatrixOriginf;
            prog.ProjectionMatrix = render.CurrentProjectionMatrix;
            render.RenderMesh(quad);
            prog.Stop();
        }

        public override void Dispose()
        {
            if (registered) capi?.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
            registered = false;
            foreach (var b in bursts) Dispose(b);
            bursts.Clear();
            quad?.Dispose();
            quad = null;
        }
    }
}
