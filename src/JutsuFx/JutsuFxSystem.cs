using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>
    /// Shared renderer for jutsu effects. It draws camera-facing sprites and stretched streaks from one small sprite
    /// sheet (textures/effect/jutsufx.png), full bright and with bloom, plus a few small models (a thrown shuriken),
    /// so fire and lightning look like light instead of flat coloured squares. Water is drawn lit like the world:
    /// see-through water with white foam, splashes, pools on the ground and a water shark model (<see cref="WaterFx"/>).
    ///
    /// Blending is the game's normal alpha blending. The game's Brighten mode ignores alpha (hard-edged discs) and its
    /// additive Glow mode would also add into the SSAO position buffers in this render stage, so neither is used.
    ///
    /// It draws in the AfterOIT stage, after clouds, water and other see-through geometry, still depth-tested against
    /// the solid world. Drawn in the Opaque stage it wrote no depth, so clouds far behind an effect painted over it.
    ///
    /// Client: the renderer is registered only while an effect is live and unregisters itself when the last one ends.
    /// If drawing ever fails it turns itself off for the session and every effect goes back to the particles used
    /// before (the bolts check <see cref="Active"/>, and packets fall back to particles).
    ///
    /// Server: bolt impacts, chain lightning and Beatdown cones send a <see cref="JutsuFxPacket"/> to players within
    /// 64 blocks instead of spawning particles, so the particles (when needed) are made on the client.
    ///
    /// Test: .jutsufx (client command, see <see cref="RegisterCommand"/>).
    /// </summary>
    public class JutsuFxSystem : ModSystem, IRenderer
    {
        public const string ChannelName = "shinobiarts-jutsufx";
        public const string CommandName = "jutsufx";
        const string SheetPath = "textures/effect/jutsufx.png";
        const int MaxEffects = 96;
        const int SendRange = 64;
        /// <summary>Camera shake reaches this far from an impact (blocks).</summary>
        const float ShakeRadius = 7f;

        ICoreClientAPI capi;
        readonly List<FxEffect> effects = new();
        readonly FxBatch batch = new();
        bool registered, failed, forceParticles;
        MeshRef[] cells;
        LoadedTexture sheet;
        readonly Dictionary<FxModel, MultiTextureMeshRef> models = new();
        readonly HashSet<FxModel> missingModels = new();
        readonly Dictionary<int, MultiTextureMeshRef> blockModels = new();
        readonly Matrixf modelMat = new();
        readonly float[] model = new float[16];
        readonly Vec4f tint = new();
        static readonly Vec4f FullLight = new(1f, 1f, 1f, 1f);
        static readonly Vec3f FullAmbient = new(1f, 1f, 1f);
        Vec4f worldLight = new(1f, 1f, 1f, 1f);
        Vec3f worldAmbient = new(1f, 1f, 1f);

        public double RenderOrder => 0.62;
        public int RenderRange => 99;

        /// <summary>True for the natures (and bolt looks) this renderer draws; the others still use particles.</summary>
        public static bool HasLook(string element) => element == NatureSystem.Fire || element == NatureSystem.Lightning
            || element == NatureSystem.Water || element == WaterFx.SharkLook || element == NatureSystem.Wind || element == NatureSystem.Earth;

        /// <summary>Client: the renderer is working and not switched off with .jutsufx particles.</summary>
        public bool Active => capi != null && !failed && !forceParticles;

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<JutsuFxPacket>();
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Network.GetChannel(ChannelName).SetMessageHandler<JutsuFxPacket>(OnPacket);
            RegisterCommand(api);
            api.Event.RegisterGameTickListener(WatchStoneSkins, 500);
        }

        /// <summary>Entities wearing Earth Shield's stone skin right now (each has a <see cref="EarthFx.StoneSkin"/>).</summary>
        readonly HashSet<long> stoneSkins = new();

        /// <summary>Client: gives every nearby player whose Earth Shield holds its layer of stone (cheap: players only, twice a second).</summary>
        void WatchStoneSkins(float dt)
        {
            if (!Active) return;
            var me = capi.World.Player?.Entity;
            if (me == null) return;
            foreach (var plr in capi.World.AllOnlinePlayers)
            {
                var e = plr?.Entity;
                if (e == null) continue;
                bool shielded = ElementalJutsuSystem.HasShield(e) && e.Pos.SquareDistanceTo(me.Pos.XYZ) < SendRange * SendRange;
                if (!shielded) { stoneSkins.Remove(e.EntityId); continue; }
                if (stoneSkins.Add(e.EntityId)) Add(new EarthFx.StoneSkin(capi, e, () => stoneSkins.Remove(e.EntityId)));
            }
        }

        // ---------------- server ----------------

        /// <summary>Sends the effect to every player within 64 blocks of its start.</summary>
        public static void Send(ICoreServerAPI sapi, JutsuFxPacket packet)
        {
            var channel = sapi.Network.GetChannel(ChannelName);
            var at = new Vec3d(packet.FromX, packet.FromY, packet.FromZ);
            foreach (IServerPlayer plr in sapi.World.AllOnlinePlayers)
            {
                var e = plr.Entity;
                if (e == null || e.Pos.SquareDistanceTo(at) > SendRange * SendRange) continue;
                channel.SendPacket(packet, plr);
            }
        }

        public static void SendImpact(ICoreServerAPI sapi, string element, Vec3d at, bool hitSomething) => Send(sapi, new JutsuFxPacket
        {
            Kind = JutsuFxKind.Impact,
            Element = element,
            FromX = at.X,
            FromY = at.Y,
            FromZ = at.Z,
            HitSomething = hitSomething
        });

        public static void SendChain(ICoreServerAPI sapi, string element, Vec3d from, Vec3d to) => Send(sapi, new JutsuFxPacket
        {
            Kind = JutsuFxKind.Chain,
            Element = element,
            FromX = from.X,
            FromY = from.Y,
            FromZ = from.Z,
            ToX = to.X,
            ToY = to.Y,
            ToZ = to.Z
        });

        public static void SendRay(ICoreServerAPI sapi, string element, Vec3d from, Vec3d to, bool hitSomething) => Send(sapi, new JutsuFxPacket
        {
            Kind = JutsuFxKind.Ray,
            Element = element,
            FromX = from.X,
            FromY = from.Y,
            FromZ = from.Z,
            ToX = to.X,
            ToY = to.Y,
            ToZ = to.Z,
            HitSomething = hitSomething
        });

        public static void SendCone(ICoreServerAPI sapi, string element, string variantCode, Vec3d start, Vec3d farCentre, float halfAngleDeg) => Send(sapi, new JutsuFxPacket
        {
            Kind = JutsuFxKind.Cone,
            Element = element,
            Code = variantCode,
            FromX = start.X,
            FromY = start.Y,
            FromZ = start.Z,
            ToX = farCentre.X,
            ToY = farCentre.Y,
            ToZ = farCentre.Z,
            Size = halfAngleDeg
        });

        /// <summary>Server: a Fūton tornado standing at <paramref name="start"/> that drifts to <paramref name="end"/> over <paramref name="seconds"/>.</summary>
        public static void SendTornado(ICoreServerAPI sapi, Vec3d start, Vec3d end, float radius, float height, float seconds) => Send(sapi, new JutsuFxPacket
        {
            Kind = JutsuFxKind.Tornado,
            Element = NatureSystem.Wind,
            FromX = start.X,
            FromY = start.Y,
            FromZ = start.Z,
            ToX = end.X,
            ToY = end.Y,
            ToZ = end.Z,
            Size = radius,
            Height = height,
            Duration = seconds
        });

        // ---------------- client ----------------

        /// <summary>
        /// Client: starts drawing a fire, lightning or water bolt. Returns false when the renderer is off, and the bolt then
        /// draws itself with particles as before.
        /// </summary>
        public bool TrackBolt(EntityElementBolt bolt)
        {
            if (!Active || !HasLook(bolt.Element)) return false;
            long id = bolt.EntityId;
            Vec3d Head() => bolt.Alive && capi.World.GetEntityById(id) != null ? bolt.Pos.XYZ : null;
            Add(TrailFor(capi.World, bolt.Element, bolt.Look, Head, bolt.Pos.Motion));
            return true;
        }

        /// <summary>The in-flight look for a bolt: by jutsu where it has its own, else the element's plain bolt.</summary>
        /// <param name="flightDir">Direction the bolt is flying when it is first seen (its motion), so models face the right way at once.</param>
        static FxEffect TrailFor(IWorldAccessor world, string element, BoltLook look, Func<Vec3d> head, Vec3d flightDir)
        {
            if (element == NatureSystem.Earth) return new EarthFx.BoltTrail(world, head);
            if (element == WaterFx.SharkLook) return new WaterFx.SharkTrail(head, flightDir);
            if (element == NatureSystem.Wind) return look == BoltLook.Blade ? new WindFx.BladeTrail(head, flightDir) : new WindFx.GaleTrail(head, flightDir);
            if (element == NatureSystem.Water) return look == BoltLook.Needle ? new WaterFx.NeedleTrail(head) : new WaterFx.BoltTrail(head);
            if (element == NatureSystem.Lightning)
            {
                return look switch
                {
                    BoltLook.Shuriken => new LightningFx.ShurikenTrail(head),
                    BoltLook.Ray => new LightningFx.RayTrail(head),
                    _ => new LightningFx.BoltTrail(head)
                };
            }
            return look switch
            {
                BoltLook.Shuriken => new FireFx.ShurikenTrail(head),
                BoltLook.Ray => new FireFx.RayTrail(head),
                BoltLook.Small => new FireFx.BoltTrail(head, FireFx.SmallScale),
                _ => new FireFx.BoltTrail(head)
            };
        }

        void Add(FxEffect fx)
        {
            if (effects.Count >= MaxEffects) effects.RemoveAt(0);
            fx.StartMs = capi.World.ElapsedMilliseconds;
            effects.Add(fx);
            if (!registered)
            {
                capi.Event.RegisterRenderer(this, EnumRenderStage.AfterOIT, "shinobiarts-jutsufx-renderer");
                registered = true;
            }
        }

        void OnPacket(JutsuFxPacket p)
        {
            var from = new Vec3d(p.FromX, p.FromY, p.FromZ);
            var to = new Vec3d(p.ToX, p.ToY, p.ToZ);
            if (!Active)
            {
                PlayParticles(p, from, to);
                return;
            }
            bool lightning = p.Element == NatureSystem.Lightning;
            if (p.Element == NatureSystem.Wind)
            {
                if (p.Kind == JutsuFxKind.Impact)
                {
                    Add(new WindFx.Impact(capi.World, from));
                    Shake(from, 0.05f);
                }
                else if (p.Kind == JutsuFxKind.Cone)
                {
                    Add(new WindFx.Cone(capi.World, from, to, p.Size, p.Code));
                }
                else if (p.Kind == JutsuFxKind.Tornado)
                {
                    Add(new WindFx.Tornado(capi.World, from, to, p.Size, p.Height, p.Duration));
                    Shake(from, 0.08f);
                }
                return;
            }
            if (p.Element == NatureSystem.Earth)
            {
                if (p.Kind == JutsuFxKind.Impact)
                {
                    if (p.Code == EarthFx.EruptionCode)
                    {
                        Add(new EarthFx.Eruption(capi.World, from, p.Size, p.Columns, p.BlockId, p.Duration));
                        Shake(from, 0.22f);
                    }
                    else
                    {
                        Add(new EarthFx.Impact(capi.World, from));
                        Shake(from, 0.1f);
                    }
                }
                else if (p.Kind == JutsuFxKind.Cone)
                {
                    // Doronami: a wave of mud (the water stream in earth colours) carrying lumps of earth.
                    Add(new WaterFx.Cone(capi.World, from, to, p.Size, EarthFx.MudPalette));
                    Add(new EarthFx.MudChunks(capi.World, from, to, p.Size));
                }
                return;
            }
            if (p.Element == NatureSystem.Water || p.Element == WaterFx.SharkLook)
            {
                bool shark = p.Element == WaterFx.SharkLook;
                if (p.Kind == JutsuFxKind.Impact)
                {
                    Add(new WaterFx.Impact(capi.World, from, shark ? WaterFx.SharkImpactScale : 1f));
                    Shake(from, shark ? 0.14f : 0.06f);
                }
                else if (p.Kind == JutsuFxKind.Cone)
                {
                    Add(new WaterFx.Cone(capi.World, from, to, p.Size));
                }
                return;
            }
            switch (p.Kind)
            {
                case JutsuFxKind.Impact:
                    if (lightning)
                    {
                        Add(new LightningFx.Impact(from));
                        LightningFx.ImpactSparks(capi.World, from);
                    }
                    else
                    {
                        Add(new FireFx.Impact(capi.World, from));
                        FireFx.ImpactEmbers(capi.World, from);
                    }
                    Shake(from, lightning ? 0.1f : 0.16f);
                    break;
                case JutsuFxKind.Chain:
                    Add(new LightningFx.Arc(from, to));
                    break;
                case JutsuFxKind.Cone:
                    Add(lightning ? new LightningFx.Cone(from, to, p.Size) : new FireFx.Cone(capi.World, from, to, p.Size));
                    break;
                case JutsuFxKind.Ray:
                    if (lightning)
                    {
                        Add(new LightningFx.Beam(from, to));
                        if (p.HitSomething) LightningFx.ImpactSparks(capi.World, to);
                    }
                    else
                    {
                        Add(new FireFx.Beam(from, to));
                        if (p.HitSomething) FireFx.ImpactEmbers(capi.World, to);
                    }
                    if (p.HitSomething)
                    {
                        Add(lightning ? new LightningFx.Impact(to) : new FireFx.Impact(capi.World, to, 0.7f));
                        Shake(to, lightning ? 0.08f : 0.12f);
                    }
                    break;
            }
        }

        /// <summary>The particles these effects used before the renderer, for when it is off.</summary>
        void PlayParticles(JutsuFxPacket p, Vec3d from, Vec3d to)
        {
            switch (p.Kind)
            {
                case JutsuFxKind.Impact:
                    if (p.Code == EarthFx.EruptionCode) EarthFx.FallbackEruption(capi.World, from, p.Size);
                    else EntityElementBolt.BurstParticles(capi.World, p.Element, from);
                    break;
                case JutsuFxKind.Chain:
                    EntityElementBolt.ChainParticles(capi.World, from, to);
                    break;
                case JutsuFxKind.Ray:
                    EntityElementBolt.ChainParticles(capi.World, from, to);
                    EntityElementBolt.BurstParticles(capi.World, p.Element, to);
                    break;
                case JutsuFxKind.Cone:
                    var variant = ElementalBeatdown.Get(p.Code);
                    if (variant != null) ElementalBeatdownSystem.ConeParticles(capi.World, variant, from, to, p.Size);
                    else if (p.Element == NatureSystem.Wind) WindFx.FallbackFan(capi.World, from, to, p.Size);
                    break;
                case JutsuFxKind.Tornado:
                    WindFx.FallbackFan(capi.World, from, from.AddCopy(0, Math.Max(3, p.Height), 0), 25f);
                    break;
            }
        }

        void Shake(Vec3d at, float strength)
        {
            var me = capi.World.Player?.Entity;
            if (me == null) return;
            double dist = me.Pos.XYZ.Add(me.LocalEyePos).DistanceTo(at);
            if (dist < ShakeRadius) capi.World.AddCameraShake(strength * (float)(1 - dist / ShakeRadius));
        }

        public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
        {
            var me = capi.World.Player?.Entity;
            if (effects.Count == 0 || failed || me == null)
            {
                if (effects.Count == 0 || failed) Unregister();
                return;
            }

            var render = capi.Render;
            IShaderProgram prev = render.CurrentActiveShader;
            try
            {
                long now = capi.World.ElapsedMilliseconds;
                batch.Begin(me.CameraPos);
                for (int i = effects.Count - 1; i >= 0; i--)
                {
                    if (!effects[i].Render(batch, now - effects[i].StartMs)) effects.RemoveAt(i);
                }
                if (batch.Count == 0) return;

                EnsureResources();
                prev?.Stop();
                render.GlDisableCullFace();
                render.GlToggleBlend(true, EnumBlendMode.Standard);

                Vec3d cam = me.CameraPos;
                var prog = render.PreparedStandardShader((int)cam.X, (int)cam.Y, (int)cam.Z);
                prog.ViewMatrix = render.CameraMatrixOriginf;
                prog.ProjectionMatrix = render.CurrentProjectionMatrix;

                // The world's light where the camera is, for things that should sit in the scene (rocks, water, smoke).
                worldLight = capi.World.BlockAccessor.GetLightRGBs((int)cam.X, (int)cam.Y, (int)cam.Z);
                worldAmbient = capi.Ambient.BlendedAmbientColor;

                // Models: solid, a little glow from their element tint.
                if (batch.Models.Count > 0)
                {
                    DrawModels(render, prog);
                    prog.RgbaLightIn = worldLight;
                    prog.RgbaAmbientIn = worldAmbient;
                }

                // Smoke and water: lit like the world around the camera, little or no glow.
                render.GLDepthMask(false);
                prog.Tex2D = sheet.TextureId;
                prog.ExtraGlow = 0;
                DrawAll(render, prog, batch.Lit);

                // Fire and lightning: full bright, with bloom.
                prog.RgbaLightIn = FullLight;
                prog.RgbaAmbientIn = FullAmbient;
                DrawAll(render, prog, batch.Glow);
                prog.Stop();
            }
            catch (Exception ex)
            {
                failed = true;
                effects.Clear();
                capi.Logger.Error("[shinobiarts] Jutsu effects can't be drawn, using particles instead: {0}", ex);
            }
            finally
            {
                render.GLDepthMask(true);
                render.GlToggleBlend(false, EnumBlendMode.Standard);
                render.GlEnableCullFace();
                prev?.Use();
            }
        }

        void DrawAll(IRenderAPI render, IStandardShaderProgram prog, List<FxDraw> draws)
        {
            float[] view = render.CameraMatrixOriginf;
            int glow = -1;
            foreach (var d in draws)
            {
                if (!BuildMatrix(d, view)) continue;
                if (d.Glow != glow) prog.ExtraGlow = glow = d.Glow;
                prog.ModelMatrix = model;
                tint.Set(d.R, d.G, d.B, d.A);
                prog.RgbaTint = tint;
                render.RenderMesh(cells[(int)d.Sprite]);
            }
        }

        void DrawModels(IRenderAPI render, IStandardShaderProgram prog)
        {
            foreach (var m in batch.Models)
            {
                // Rocks and earth are lit like the world; item models (shuriken, shark) stay full bright.
                prog.RgbaLightIn = m.BlockId > 0 ? worldLight : FullLight;
                prog.RgbaAmbientIn = m.BlockId > 0 ? worldAmbient : FullAmbient;
                var mesh = m.BlockId > 0 ? GetBlockModel(m.BlockId) : GetModel(m.Model);
                if (mesh == null) continue;
                // Blocks are 0..1 cubes: turn them about their centre.
                float pivotY = m.BlockId > 0 ? 0.5f : 1f / 16f;
                prog.ExtraGlow = m.Glow;
                tint.Set(m.R, m.G, m.B, m.A);
                prog.RgbaTint = tint;
                if (m.Matrix != null)
                {
                    prog.ModelMatrix = m.Matrix;
                    render.RenderMultiTextureMesh(mesh, "tex");
                    continue;
                }
                // Item models are 0..1 with the shuriken lying flat around (0.5, 1/16, 0.5).
                prog.ModelMatrix = modelMat.Identity()
                    .Translate(m.X, m.Y, m.Z)
                    .RotateY(m.Yaw)
                    .RotateX(m.Tilt)
                    .RotateY(m.Spin)
                    .Scale(m.Scale, m.Tall > 0 ? m.Scale * m.Tall : m.Scale, m.Scale)
                    .Translate(-0.5f, -pivotY, -0.5f).Values;
                render.RenderMultiTextureMesh(mesh, "tex");
            }
        }

        /// <summary>A block's mesh, tessellated once and kept while the renderer lives (only the few blocks effects use).</summary>
        MultiTextureMeshRef GetBlockModel(int blockId)
        {
            if (blockModels.TryGetValue(blockId, out var mesh)) return mesh;
            var block = capi.World.GetBlock(blockId);
            mesh = null;
            if (block != null && block.Id != 0)
            {
                try
                {
                    capi.Tesselator.TesselateBlock(block, out MeshData data);
                    if (data != null && data.VerticesCount > 0) mesh = capi.Render.UploadMultiTextureMesh(data);
                }
                catch (Exception ex)
                {
                    capi.Logger.Warning("[shinobiarts] Jutsu effect could not draw block {0}: {1}", block.Code, ex.Message);
                }
            }
            blockModels[blockId] = mesh;
            return mesh;
        }

        MultiTextureMeshRef GetModel(FxModel which)
        {
            if (models.TryGetValue(which, out var mesh)) return mesh;
            if (missingModels.Contains(which)) return null;
            Item item = which switch
            {
                FxModel.Shuriken => capi.World.GetItem(new AssetLocation("shinobiarts", "shuriken-iron")),
                FxModel.Shark => capi.World.GetItem(new AssetLocation("shinobiarts", "fx-shark")),
                _ => null
            };
            if (item == null)
            {
                missingModels.Add(which);
                capi.Logger.Warning("[shinobiarts] Jutsu effect model {0} has no item to draw; using sprites only.", which);
                return null;
            }
            capi.Tesselator.TesselateItem(item, out MeshData data);
            mesh = capi.Render.UploadMultiTextureMesh(data);
            models[which] = mesh;
            return mesh;
        }

        /// <summary>Fills <see cref="model"/> (column-major) so the unit quad (-1..1) lands where the draw asks.</summary>
        bool BuildMatrix(in FxDraw d, float[] view)
        {
            float rx, ry, rz, ux, uy, uz;
            float px = d.Ax, py = d.Ay, pz = d.Az;
            switch (d.Shape)
            {
                case FxShape.Upright:
                    {
                        // Right = up x (towards camera); camera is at the origin.
                        rx = -pz;
                        ry = 0;
                        rz = px;
                        float len = MathF.Sqrt(rx * rx + rz * rz);
                        if (len < 1e-4f)
                        {
                            rx = view[0];
                            ry = view[4];
                            rz = view[8];
                        }
                        else
                        {
                            rx /= len;
                            rz /= len;
                        }
                        ux = 0;
                        uy = 1;
                        uz = 0;
                        rx *= d.Size;
                        ry *= d.Size;
                        rz *= d.Size;
                        ux *= d.Size;
                        uy *= d.Size;
                        uz *= d.Size;
                        break;
                    }
                case FxShape.Streak:
                    {
                        float dx = (d.Bx - d.Ax) * 0.5f, dy = (d.By - d.Ay) * 0.5f, dz = (d.Bz - d.Az) * 0.5f;
                        px = d.Ax + dx;
                        py = d.Ay + dy;
                        pz = d.Az + dz;
                        // Side = along x (towards camera), so the flat quad faces the viewer as much as it can.
                        float tx = -px, ty = -py, tz = -pz;
                        float sx = dy * tz - dz * ty, sy = dz * tx - dx * tz, sz = dx * ty - dy * tx;
                        float len = MathF.Sqrt(sx * sx + sy * sy + sz * sz);
                        if (len < 1e-6f) return false;
                        float k = d.Size / len;
                        rx = sx * k;
                        ry = sy * k;
                        rz = sz * k;
                        ux = dx;
                        uy = dy;
                        uz = dz;
                        break;
                    }
                case FxShape.Plane:
                    {
                        // Up = forward with its part along the normal removed; right = up x normal.
                        float fx = d.Bx - d.Ax, fy = d.By - d.Ay, fz = d.Bz - d.Az;
                        float along = fx * d.Nx + fy * d.Ny + fz * d.Nz;
                        fx -= along * d.Nx;
                        fy -= along * d.Ny;
                        fz -= along * d.Nz;
                        float flen = MathF.Sqrt(fx * fx + fy * fy + fz * fz);
                        if (flen < 1e-5f) return false;
                        fx /= flen;
                        fy /= flen;
                        fz /= flen;
                        rx = (fy * d.Nz - fz * d.Ny) * d.Size;
                        ry = (fz * d.Nx - fx * d.Nz) * d.Size;
                        rz = (fx * d.Ny - fy * d.Nx) * d.Size;
                        ux = fx * d.Size;
                        uy = fy * d.Size;
                        uz = fz * d.Size;
                        break;
                    }
                case FxShape.Flat:
                    {
                        float cos = MathF.Cos(d.Roll) * d.Size, sin = MathF.Sin(d.Roll) * d.Size;
                        rx = cos;
                        ry = 0;
                        rz = sin;
                        ux = -sin;
                        uy = 0;
                        uz = cos;
                        break;
                    }
                default:
                    {
                        float cos = MathF.Cos(d.Roll), sin = MathF.Sin(d.Roll);
                        float vrx = view[0], vry = view[4], vrz = view[8];
                        float vux = view[1], vuy = view[5], vuz = view[9];
                        rx = (vrx * cos + vux * sin) * d.Size;
                        ry = (vry * cos + vuy * sin) * d.Size;
                        rz = (vrz * cos + vuz * sin) * d.Size;
                        ux = (vux * cos - vrx * sin) * d.Size;
                        uy = (vuy * cos - vry * sin) * d.Size;
                        uz = (vuz * cos - vrz * sin) * d.Size;
                        break;
                    }
            }
            // Third axis: unit normal (unused by the flat quad, kept so the matrix stays invertible).
            float nx = ry * uz - rz * uy, ny = rz * ux - rx * uz, nz = rx * uy - ry * ux;
            float nlen = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
            if (nlen > 1e-8f)
            {
                nx /= nlen;
                ny /= nlen;
                nz /= nlen;
            }
            model[0] = rx; model[1] = ry; model[2] = rz; model[3] = 0;
            model[4] = ux; model[5] = uy; model[6] = uz; model[7] = 0;
            model[8] = nx; model[9] = ny; model[10] = nz; model[11] = 0;
            model[12] = px; model[13] = py; model[14] = pz; model[15] = 1;
            return true;
        }

        void EnsureResources()
        {
            if (sheet == null)
            {
                var asset = capi.Assets.Get(new AssetLocation("shinobiarts", SheetPath));
                var bitmap = asset.ToBitmap(capi);
                sheet = new LoadedTexture(capi);
                // Linear filtering: the sprites are soft gradients, not pixel art.
                capi.Render.LoadTexture(bitmap, ref sheet, true, 1, false);
                bitmap.Dispose();
            }
            if (cells == null)
            {
                cells = new MeshRef[JutsuFxSprites.CellCount];
                float step = 1f / JutsuFxSprites.GridSize;
                for (int i = 0; i < cells.Length; i++)
                {
                    float u0 = (i % JutsuFxSprites.GridSize) * step, v0 = (i / JutsuFxSprites.GridSize) * step;
                    // Half a texel in from each edge so linear filtering never reads the neighbouring cell.
                    float inset = step / 128f;
                    float u1 = u0 + step - inset, v1 = v0 + step - inset;
                    u0 += inset;
                    v0 += inset;
                    var mesh = new MeshData(4, 6);
                    mesh.AddVertex(-1, -1, 0, u0, v1, -1);
                    mesh.AddVertex(1, -1, 0, u1, v1, -1);
                    mesh.AddVertex(1, 1, 0, u1, v0, -1);
                    mesh.AddVertex(-1, 1, 0, u0, v0, -1);
                    mesh.AddIndices(0, 1, 2, 0, 2, 3);
                    cells[i] = capi.Render.UploadMesh(mesh);
                }
            }
        }

        void Unregister()
        {
            if (!registered) return;
            capi.Event.UnregisterRenderer(this, EnumRenderStage.AfterOIT);
            registered = false;
        }

        // ---------------- test command ----------------

        /// <summary>
        /// .jutsufx [fire|lightning|jutsu &lt;code&gt;|chain|cone fire|cone lightning|impact fire|impact lightning|particles|status]:
        /// plays each effect in front of you without a target or chakra, and switches between the renderer and the
        /// old particles to compare them.
        /// </summary>
        void RegisterCommand(ICoreClientAPI api)
        {
            api.ChatCommands.Create(CommandName)
                .WithDescription("Shinobi Arts test: .jutsufx fire | lightning | water | shark | wind | earth (a bolt flies 12 blocks ahead) | jutsu <kaenshuriken|hisen|housenka|raishuriken|raikousen|mizudama|hakisuitoge|kazegama|reppushou> | chain | cone fire|lightning|water|wind|earth | kamaitachi | ichijin | tornado | douheki | impact fire|lightning|water|shark|wind|earth | particles (switch the effects off/on to compare) | status.")
                .WithArgs(api.ChatCommands.Parsers.OptionalWord("effect"), api.ChatCommands.Parsers.OptionalWord("element"))
                .HandleWith(args =>
                {
                    string what = (args.ArgCount > 0 ? args[0] as string : null)?.ToLowerInvariant() ?? "status";
                    string element = (args.ArgCount > 1 ? args[1] as string : null)?.ToLowerInvariant() switch
                    {
                        NatureSystem.Lightning => NatureSystem.Lightning,
                        NatureSystem.Water => NatureSystem.Water,
                        WaterFx.SharkLook => WaterFx.SharkLook,
                        NatureSystem.Wind => NatureSystem.Wind,
                        NatureSystem.Earth => NatureSystem.Earth,
                        _ => NatureSystem.Fire
                    };
                    var me = capi.World.Player?.Entity;
                    if (me == null) return TextCommandResult.Error("No player.");
                    Vec3d eye = me.Pos.XYZ.Add(me.LocalEyePos);
                    Vec3d dir = me.Pos.GetViewVector().ToVec3d().Normalize();
                    switch (what)
                    {
                        case "particles":
                            forceParticles = !forceParticles;
                            return TextCommandResult.Success(forceParticles ? "Jutsu effects: old particles (run again to switch back)." : "Jutsu effects: glowing renderer.");
                        case "status":
                            return TextCommandResult.Success($"Jutsu effects renderer: {(failed ? "turned off after an error (see client log)" : forceParticles ? "switched off with .jutsufx particles" : "on")}; {effects.Count} live effect(s).");
                        case NatureSystem.Fire:
                        case NatureSystem.Lightning:
                        case NatureSystem.Water:
                        case WaterFx.SharkLook:
                        case NatureSystem.Wind:
                        case NatureSystem.Earth:
                            return TestBolt(what, BoltLook.Plain, eye, dir);
                        case EarthFx.EruptionCode:
                            {
                                var eFlat = new Vec3d(dir.X, 0, dir.Z);
                                if (eFlat.Length() < 0.05) eFlat.Set(1, 0, 0);
                                eFlat.Normalize();
                                var eAt = eye + eFlat * 7;
                                double eG = WaterFx.GroundBelow(capi.World, eAt, 6);
                                if (double.IsNaN(eG)) eG = me.Pos.Y;
                                OnPacket(new JutsuFxPacket { Kind = JutsuFxKind.Impact, Element = NatureSystem.Earth, Code = EarthFx.EruptionCode, FromX = eAt.X, FromY = eG, FromZ = eAt.Z, Size = 2.5f, HitSomething = true });
                                return TextCommandResult.Success("Earth Split (Dōheki).");
                            }
                        case "tornado":
                            {
                                var tFlat = new Vec3d(dir.X, 0, dir.Z);
                                if (tFlat.Length() < 0.05) tFlat.Set(1, 0, 0);
                                tFlat.Normalize();
                                var tAt = eye + tFlat * 8;
                                double tG = WaterFx.GroundBelow(capi.World, tAt, 6);
                                if (double.IsNaN(tG)) tG = me.Pos.Y;
                                var tEnd = tAt + tFlat * 5;
                                OnPacket(new JutsuFxPacket { Kind = JutsuFxKind.Tornado, Element = NatureSystem.Wind, FromX = tAt.X, FromY = tG, FromZ = tAt.Z, ToX = tEnd.X, ToY = tG, ToZ = tEnd.Z, Size = 3f, Height = 9f, Duration = 5f });
                                return TextCommandResult.Success("Tornado (Dai Tatsumaki).");
                            }
                        case WindFx.GustCode:
                        case WindFx.SickleCode:
                            OnPacket(new JutsuFxPacket { Kind = JutsuFxKind.Cone, Element = NatureSystem.Wind, Code = what, FromX = eye.X + dir.X * 0.6, FromY = eye.Y + dir.Y * 0.6 - 0.3, FromZ = eye.Z + dir.Z * 0.6, ToX = eye.X + dir.X * 10, ToY = eye.Y + dir.Y * 10 - 0.3, ToZ = eye.Z + dir.Z * 10, Size = what == WindFx.GustCode ? 18f : 35f });
                            return TextCommandResult.Success("Wind cone (" + what + ").");
                        case "jutsu":
                            string code = args.ArgCount > 1 ? (args[1] as string)?.ToLowerInvariant() : null;
                            var def = code == null ? null : ElementalJutsu.Get(code);
                            if (def != null && def.Nature == NatureSystem.Earth) return TextCommandResult.Error("For earth try: .jutsufx earth | douheki | cone earth | impact earth.");
                            if (def == null || !HasLook(def.Nature)) return TextCommandResult.Error("Give a fire, lightning, water or wind jutsu code: kaenshuriken, hisen, housenka, raishuriken, raikousen, mizudama, hakisuitoge, kazegama, reppushou.");
                            if (def.Kind == ElementalKind.Ray)
                            {
                                Vec3d rayEnd = eye + dir * 12;
                                OnPacket(new JutsuFxPacket { Kind = JutsuFxKind.Ray, Element = def.Nature, FromX = eye.X + dir.X * 0.7, FromY = eye.Y - 0.2, FromZ = eye.Z + dir.Z * 0.7, ToX = rayEnd.X, ToY = rayEnd.Y, ToZ = rayEnd.Z, HitSomething = true });
                                return TextCommandResult.Success("Test " + def.Code + " ray.");
                            }
                            return TestBolt(def.Nature, def.Look, eye, dir);
                        case "chain":
                            OnPacket(new JutsuFxPacket { Kind = JutsuFxKind.Chain, Element = NatureSystem.Lightning, FromX = eye.X + dir.X * 3 - dir.Z * 2, FromY = eye.Y, FromZ = eye.Z + dir.Z * 3 + dir.X * 2, ToX = eye.X + dir.X * 5 + dir.Z * 2, ToY = eye.Y - 0.3, ToZ = eye.Z + dir.Z * 5 - dir.X * 2 });
                            return TextCommandResult.Success("Chain lightning arc.");
                        case "cone":
                            var variant = ElementalBeatdown.ForNature(element);
                            OnPacket(new JutsuFxPacket { Kind = JutsuFxKind.Cone, Element = element, Code = variant?.Code, FromX = eye.X + dir.X * 0.6, FromY = eye.Y + dir.Y * 0.6, FromZ = eye.Z + dir.Z * 0.6, ToX = eye.X + dir.X * 8, ToY = eye.Y + dir.Y * 8, ToZ = eye.Z + dir.Z * 8, Size = 26.6f });
                            return TextCommandResult.Success("Beatdown cone (" + element + ").");
                        case "impact":
                            Vec3d at = eye + dir * 4;
                            OnPacket(new JutsuFxPacket { Kind = JutsuFxKind.Impact, Element = element, FromX = at.X, FromY = at.Y, FromZ = at.Z, HitSomething = true });
                            return TextCommandResult.Success("Impact (" + element + ").");
                        default:
                            return TextCommandResult.Error("Unknown effect. Try: fire, lightning, water, shark, wind, earth, chain, cone fire|lightning|water|wind|earth, kamaitachi, ichijin, tornado, douheki, impact fire|lightning|water|shark|wind|earth, particles, status.");
                    }
                });
        }

        TextCommandResult TestBolt(string element, BoltLook look, Vec3d eye, Vec3d dir)
        {
            const float FlightMs = 1200f;
            const double Distance = 12;
            Vec3d start = eye + dir * 1.0;
            Vec3d end = eye + dir * Distance;
            var impact = new JutsuFxPacket { Kind = JutsuFxKind.Impact, Element = element, FromX = end.X, FromY = end.Y, FromZ = end.Z, HitSomething = true };
            if (!Active)
            {
                OnPacket(impact);
                return TextCommandResult.Success("The glowing renderer is off, so only the old impact particles play.");
            }
            long startMs = capi.World.ElapsedMilliseconds;
            Vec3d pos = new();
            Vec3d Head()
            {
                float t = (capi.World.ElapsedMilliseconds - startMs) / FlightMs;
                if (t >= 1f) return null;
                return pos.Set(start.X + (end.X - start.X) * t, start.Y + (end.Y - start.Y) * t, start.Z + (end.Z - start.Z) * t);
            }
            Add(TrailFor(capi.World, element, look, Head, dir));
            capi.Event.RegisterCallback(_ => OnPacket(impact), (int)FlightMs);
            return TextCommandResult.Success("Test " + element + " bolt (" + look + " look).");
        }

        public override void Dispose()
        {
            if (registered) capi?.Event.UnregisterRenderer(this, EnumRenderStage.AfterOIT);
            registered = false;
            effects.Clear();
            foreach (var mesh in models.Values) mesh?.Dispose();
            models.Clear();
            EarthFx.ResetCache();
            foreach (var mesh in blockModels.Values) mesh?.Dispose();
            blockModels.Clear();
            if (cells != null)
            {
                foreach (var cell in cells) cell?.Dispose();
                cells = null;
            }
            sheet?.Dispose();
            sheet = null;
        }
    }
}
