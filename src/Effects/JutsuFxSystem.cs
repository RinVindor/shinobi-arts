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
    /// Shared client renderer for jutsu effects: soft textured sprites, stretched streaks and jagged arcs with glow,
    /// in place of the game's square particles. Element looks live in <see cref="FireFx"/> and <see cref="LightningFx"/>.
    /// The renderer is registered only while something is on screen and removes itself when the last effect ends.
    /// Server code asks for one-off effects (impacts, chain arcs) with <see cref="Send"/>; flying bolts track
    /// themselves through <see cref="TryTrack"/>.
    /// Test: .jutsufx fire | lightning | chain | on | off.
    /// </summary>
    public class JutsuFxSystem : ModSystem, IRenderer
    {
        public const string ChannelName = "shinobiarts-jutsufx";
        public const string CommandName = "jutsufx";
        /// <summary>Players this far from an effect are sent it.</summary>
        public const int SendRange = 80;

        /// <summary>A bolt being drawn: a real bolt entity, or a test bolt simulated on this client.</summary>
        public class Trail
        {
            public long EntityId;
            public Entity Bolt;
            public string Element;
            public Vec3d Last;
            public Vec3d SimPos, SimVel;
            public float SimLeft;
            public float Age;
            /// <summary>Distance moved since the last emitted sprite.</summary>
            public float Carry;
            public int Emitted;
            public FxArc Arc;
            public readonly List<Vec3d> History = new();
        }

        ICoreClientAPI capi;
        bool registered, failed, switchedOff;
        MeshRef quad;
        readonly int[] textures = new int[Enum.GetValues(typeof(FxTexture)).Length];
        readonly List<Trail> trails = new();
        readonly List<FxParticle> particles = new();
        readonly Stack<FxParticle> spare = new();
        readonly List<FxArc> arcs = new();
        readonly float[] model = new float[16];
        readonly Vec4f tint = new Vec4f();
        readonly Vec4f white = new Vec4f(1f, 1f, 1f, 1f);
        readonly Vec4f light = new Vec4f(1f, 1f, 1f, 1f);
        IStandardShaderProgram prog;
        Vec3d cam;
        float rightX, rightY, rightZ, upX, upY, upZ, backX, backY, backZ;
        int boundTexture = -1, boundGlow = -1;

        public readonly Random Rand = new Random();

        public double RenderOrder => 0.62;
        public int RenderRange => 99;

        public override void Start(ICoreAPI api)
        {
            api.Network.RegisterChannel(ChannelName).RegisterMessageType<JutsuFxPacket>();
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Network.GetChannel(ChannelName).SetMessageHandler<JutsuFxPacket>(OnPacket);
            api.ChatCommands.Create(CommandName)
                .WithDescription("Shinobi Arts test: .jutsufx fire / lightning shoots a test bolt from your eyes (only you see it); .jutsufx chain draws a chain arc in front of you; .jutsufx on / off switches the new jutsu effects for this session.")
                .WithArgs(api.ChatCommands.Parsers.OptionalWord("mode"))
                .HandleWith(args => TextCommandResult.Success(RunCommand(args.ArgCount > 0 ? args[0] as string : null)));
        }

        ShinobiConfig Cfg => capi?.ModLoader.GetModSystem<ChakraSystem>()?.Config;

        int MaxParticles => Math.Max(100, Cfg?.JutsuFxMaxParticles ?? 900);

        /// <summary>The new effects are drawn (config on, not switched off by command, renderer has not failed).</summary>
        public bool Enabled => capi != null && !failed && !switchedOff && (Cfg?.JutsuFx ?? true);

        /// <summary>Elements this renderer draws; others still use the game's particles.</summary>
        public static bool Draws(string element) => element == NatureSystem.Fire || element == NatureSystem.Lightning;

        // ---------------- server ----------------

        /// <summary>Plays an effect for every player within <see cref="SendRange"/> blocks.</summary>
        public static void Send(ICoreServerAPI sapi, JutsuFxPacket packet, int dimension)
        {
            var channel = sapi.Network.GetChannel(ChannelName);
            if (channel == null) return;
            var at = new Vec3d(packet.X, packet.Y, packet.Z);
            foreach (IServerPlayer plr in sapi.World.AllOnlinePlayers)
            {
                var e = plr.Entity;
                if (e == null || e.Pos.Dimension != dimension || e.Pos.SquareDistanceTo(at) > SendRange * SendRange) continue;
                channel.SendPacket(packet, plr);
            }
        }

        // ---------------- client: public ----------------

        /// <summary>
        /// Starts drawing a flying bolt (once per bolt). Returns false when the bolt should keep its old particles:
        /// effects switched off, element not handled here, or not on a client.
        /// </summary>
        public static bool TryTrack(ICoreAPI api, Entity bolt, string element)
        {
            if (api is not ICoreClientAPI) return false;
            var sys = api.ModLoader.GetModSystem<JutsuFxSystem>();
            return sys != null && sys.Track(bolt, element);
        }

        bool Track(Entity bolt, string element)
        {
            if (!Enabled || !Draws(element)) return false;
            foreach (var t in trails)
            {
                if (t.EntityId == bolt.EntityId && t.Bolt != null) return true;
            }
            trails.Add(new Trail { EntityId = bolt.EntityId, Bolt = bolt, Element = element });
            Wake();
            return true;
        }

        /// <summary>A free sprite, or null when the cap is reached. The caller fills it in.</summary>
        public FxParticle Spawn(double x, double y, double z, float life)
        {
            if (particles.Count >= MaxParticles) return null;
            var p = spare.Count > 0 ? spare.Pop() : new FxParticle();
            p.Reset();
            p.X = x;
            p.Y = y;
            p.Z = z;
            p.Life = Math.Max(0.02f, life);
            particles.Add(p);
            Wake();
            return p;
        }

        /// <summary>Particle budget left, 0..1 (element effects thin out their trails when it runs low).</summary>
        public float Budget => 1f - particles.Count / (float)MaxParticles;

        /// <summary>A free-standing arc that lives <see cref="FxArc.Life"/> seconds.</summary>
        public FxArc AddArc(Vec3d from, Vec3d to, float life)
        {
            if (arcs.Count >= 48) arcs.RemoveAt(0);
            var arc = new FxArc { Life = life };
            arc.From.Set(from);
            arc.To.Set(to);
            arcs.Add(arc);
            Wake();
            return arc;
        }

        /// <summary>Random float in -1..1.</summary>
        public float Signed() => (float)(Rand.NextDouble() * 2 - 1);

        /// <summary>Random float in min..max.</summary>
        public float Range(float min, float max) => min + (float)Rand.NextDouble() * (max - min);

        void Wake()
        {
            if (registered || failed) return;
            capi.Event.RegisterRenderer(this, EnumRenderStage.Opaque, "shinobiarts-jutsufx");
            registered = true;
        }

        void Sleep()
        {
            if (!registered) return;
            capi.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
            registered = false;
        }

        void OnPacket(JutsuFxPacket p)
        {
            var at = new Vec3d(p.X, p.Y, p.Z);
            if (!Enabled)
            {
                // The server left the particles to this renderer; draw the old look instead.
                switch (p.Kind)
                {
                    case JutsuFxKind.FireImpact: EntityElementBolt.SpawnBurstParticles(capi.World, at, NatureSystem.Fire); break;
                    case JutsuFxKind.LightningImpact: EntityElementBolt.SpawnBurstParticles(capi.World, at, NatureSystem.Lightning); break;
                    case JutsuFxKind.LightningChain: EntityElementBolt.SpawnChainParticles(capi.World, at, new Vec3d(p.ToX, p.ToY, p.ToZ)); break;
                }
                return;
            }
            switch (p.Kind)
            {
                case JutsuFxKind.FireImpact: FireFx.Impact(this, at, p.Hit); break;
                case JutsuFxKind.LightningImpact: LightningFx.Impact(this, at, p.Hit); break;
                case JutsuFxKind.LightningChain: LightningFx.Chain(this, at, new Vec3d(p.ToX, p.ToY, p.ToZ)); break;
            }
        }

        string RunCommand(string mode)
        {
            mode = mode?.ToLowerInvariant();
            switch (mode)
            {
                case "on":
                    switchedOff = false;
                    failed = false;
                    return "New jutsu effects on" + ((Cfg?.JutsuFx ?? true) ? "." : ", but JutsuFx is false in the config file.");
                case "off":
                    switchedOff = true;
                    trails.Clear();
                    arcs.Clear();
                    foreach (var p in particles) spare.Push(p);
                    particles.Clear();
                    return "New jutsu effects off for this session (bolts use the old particles).";
                case "fire":
                case "lightning":
                case "chain":
                    return TestBolt(mode);
                default:
                    return $"Jutsu effects {(Enabled ? "ON" : "off")}{(failed ? " (turned off after a drawing error, see client log)" : "")}: {trails.Count} bolts, {particles.Count}/{MaxParticles} sprites, {arcs.Count} arcs. Try .jutsufx fire, lightning or chain.";
            }
        }

        string TestBolt(string mode)
        {
            var me = capi.World.Player?.Entity;
            if (me == null) return "No player.";
            if (!Enabled) return "Jutsu effects are off (.jutsufx on).";
            Vec3d eye = me.Pos.XYZ.Add(me.LocalEyePos);
            Vec3d dir = me.SidedPos.GetViewVector().ToVec3d().Normalize();
            if (mode == "chain")
            {
                var side = new Vec3d(-dir.Z, 0, dir.X).Normalize();
                Vec3d mid = eye + dir * 4;
                LightningFx.Chain(this, mid - side * 2, mid + side * 2);
                return "Chain arc drawn 4 blocks ahead.";
            }
            string element = mode == "fire" ? NatureSystem.Fire : NatureSystem.Lightning;
            trails.Add(new Trail
            {
                EntityId = -1,
                Element = element,
                SimPos = eye + dir * 0.8,
                SimVel = dir * 16,
                SimLeft = 1.1f
            });
            Wake();
            return $"Test {element} bolt fired (only you see it).";
        }

        // ---------------- client: frame ----------------

        public void OnRenderFrame(float dt, EnumRenderStage stage)
        {
            if (failed || (trails.Count == 0 && particles.Count == 0 && arcs.Count == 0))
            {
                Sleep();
                return;
            }
            var me = capi.World.Player?.Entity;
            if (me == null) return;
            dt = Math.Min(dt, 0.1f);

            var render = capi.Render;
            var previous = render.CurrentActiveShader;
            try
            {
                UpdateTrails(dt);
                UpdateParticles(dt);
                UpdateArcs(dt);

                quad ??= BuildQuad();
                LoadTextures();
                cam = me.CameraPos;
                ReadCamera(render.CameraMatrixOriginf);

                previous?.Stop();
                prog = render.PreparedStandardShader((int)cam.X, (int)cam.Y, (int)cam.Z);
                prog.ViewMatrix = render.CameraMatrixOriginf;
                prog.ProjectionMatrix = render.CurrentProjectionMatrix;
                prog.NormalShaded = 0;
                prog.AlphaTest = 0.002f;
                boundTexture = -1;
                boundGlow = -1;
                var lightRgbs = capi.World.BlockAccessor.GetLightRGBs((int)cam.X, (int)cam.Y, (int)cam.Z);
                light.Set(Math.Max(0.25f, lightRgbs.R), Math.Max(0.25f, lightRgbs.G), Math.Max(0.25f, lightRgbs.B), 1f);

                render.GLDepthMask(false);
                render.GlDisableCullFace();

                // Smoke covers what is behind it and takes the light of the place.
                render.GlToggleBlend(true, EnumBlendMode.Standard);
                prog.RgbaLightIn = light;
                foreach (var p in particles)
                {
                    if (!p.Additive) DrawParticle(p);
                }

                // Fire and lightning add light, at full brightness.
                render.GlToggleBlend(true, EnumBlendMode.Brighten);
                prog.RgbaLightIn = white;
                foreach (var p in particles)
                {
                    if (p.Additive) DrawParticle(p);
                }
                foreach (var t in trails)
                {
                    if (t.Last == null) continue;
                    if (t.Element == NatureSystem.Fire) FireFx.DrawCore(this, t);
                    else LightningFx.DrawCore(this, t);
                }
                foreach (var arc in arcs) DrawArc(arc, ArcFade(arc));

                prog.Stop();
            }
            catch (Exception ex)
            {
                failed = true;
                trails.Clear();
                arcs.Clear();
                particles.Clear();
                capi.Logger.Error("[shinobiarts] Jutsu effects can't be drawn, bolts go back to particles: {0}", ex);
            }
            finally
            {
                render.GLDepthMask(true);
                render.GlToggleBlend(false);
                render.GlEnableCullFace();
                previous?.Use();
            }
        }

        void UpdateTrails(float dt)
        {
            for (int i = trails.Count - 1; i >= 0; i--)
            {
                var t = trails[i];
                t.Age += dt;
                Vec3d pos;
                if (t.Bolt != null)
                {
                    if (capi.World.GetEntityById(t.EntityId) == null)
                    {
                        trails.RemoveAt(i);
                        continue;
                    }
                    pos = t.Bolt.Pos.XYZ;
                }
                else
                {
                    t.SimLeft -= dt;
                    t.SimPos.Add(t.SimVel.X * dt, t.SimVel.Y * dt, t.SimVel.Z * dt);
                    if (t.SimLeft <= 0)
                    {
                        if (t.Element == NatureSystem.Fire) FireFx.Impact(this, t.SimPos, false);
                        else LightningFx.Impact(this, t.SimPos, false);
                        trails.RemoveAt(i);
                        continue;
                    }
                    pos = t.SimPos.Clone();
                }
                t.Last ??= pos.Clone();
                if (t.Element == NatureSystem.Fire) FireFx.Emit(this, t, t.Last, pos, dt);
                else LightningFx.Emit(this, t, t.Last, pos, dt);
                t.Last.Set(pos);
            }
        }

        void UpdateParticles(float dt)
        {
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                var p = particles[i];
                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    particles[i] = particles[^1];
                    particles.RemoveAt(particles.Count - 1);
                    spare.Push(p);
                    continue;
                }
                float keep = Math.Max(0f, 1f - p.Drag * dt);
                p.VelX *= keep;
                p.VelY = p.VelY * keep - p.Gravity * dt;
                p.VelZ *= keep;
                p.X += p.VelX * dt;
                p.Y += p.VelY * dt;
                p.Z += p.VelZ * dt;
                p.Rotation += p.RotationSpeed * dt;
            }
        }

        void UpdateArcs(float dt)
        {
            for (int i = arcs.Count - 1; i >= 0; i--)
            {
                var arc = arcs[i];
                arc.Age += dt;
                if (arc.Age >= arc.Life)
                {
                    arcs.RemoveAt(i);
                    continue;
                }
                StepArc(arc, dt);
            }
        }

        static float ArcFade(FxArc arc) => GameMath.Clamp((arc.Life - arc.Age) / (arc.Life * 0.5f), 0f, 1f);

        // ---------------- arcs ----------------

        /// <summary>Advances an arc's crackle timer and redraws its shape when due.</summary>
        public void StepArc(FxArc arc, float dt)
        {
            arc.SinceRefresh += dt;
            if (arc.SinceRefresh < arc.Refresh && arc.Pieces.Count > 0) return;
            arc.SinceRefresh = 0;
            arc.Flicker = Range(0.55f, 1f);
            arc.Pieces.Clear();
            arc.Widths.Clear();
            double length = arc.From.DistanceTo(arc.To);
            if (length < 0.05) return;
            var main = Jagged(arc.From, arc.To, arc.Depth, arc.Jag);
            AddPieces(arc, main, 1f);
            for (int f = 0; f < arc.Forks && main.Count > 2; f++)
            {
                Vec3d start = main[1 + Rand.Next(main.Count - 2)];
                Vec3d along = (arc.To - arc.From).Normalize();
                var off = new Vec3d(Signed(), Signed(), Signed()).Normalize();
                Vec3d dir = (along + off * 1.2).Normalize();
                Vec3d end = start + dir * (length * Range(0.15f, 0.4f) + 0.15);
                AddPieces(arc, Jagged(start, end, Math.Max(1, arc.Depth - 2), arc.Jag * 1.2f), 0.5f);
            }
        }

        void AddPieces(FxArc arc, List<Vec3d> points, float width)
        {
            for (int i = 0; i + 1 < points.Count; i++)
            {
                arc.Pieces.Add(points[i]);
                arc.Pieces.Add(points[i + 1]);
                arc.Widths.Add(width * (1f - 0.4f * i / points.Count));
            }
        }

        /// <summary>A kinked line from a to b: each piece is split in two and its middle pushed sideways at random.</summary>
        List<Vec3d> Jagged(Vec3d from, Vec3d to, int depth, float jag)
        {
            var points = new List<Vec3d> { from.Clone(), to.Clone() };
            for (int level = 0; level < depth; level++)
            {
                var next = new List<Vec3d>(points.Count * 2);
                for (int i = 0; i + 1 < points.Count; i++)
                {
                    Vec3d a = points[i], b = points[i + 1];
                    Vec3d d = b - a;
                    double len = d.Length();
                    var side = new Vec3d(Signed(), Signed(), Signed());
                    if (len > 1e-6)
                    {
                        double along = (side.X * d.X + side.Y * d.Y + side.Z * d.Z) / (len * len);
                        side.Sub(d.X * along, d.Y * along, d.Z * along);
                    }
                    Vec3d mid = (a + b) * 0.5 + side * (len * jag);
                    next.Add(a);
                    next.Add(mid);
                }
                next.Add(points[^1]);
                points = next;
            }
            return points;
        }

        /// <summary>Draws an arc: a soft wide halo, a thin white core, glow dots on the joints.</summary>
        public void DrawArc(FxArc arc, float alpha)
        {
            float a = alpha * arc.Flicker;
            if (a <= 0.01f) return;
            for (int i = 0; i + 1 < arc.Pieces.Count; i += 2)
            {
                float w = arc.Width * arc.Widths[i / 2];
                Streak(arc.Pieces[i], arc.Pieces[i + 1], w * 5f, FxTexture.Beam, arc.Halo.R, arc.Halo.G, arc.Halo.B, arc.Halo.A * a, 160);
                Streak(arc.Pieces[i], arc.Pieces[i + 1], w * 1.4f, FxTexture.Beam, arc.Core.R, arc.Core.G, arc.Core.B, arc.Core.A * a, 255);
                if (i > 0) Billboard(arc.Pieces[i].X, arc.Pieces[i].Y, arc.Pieces[i].Z, w * 2.2f, 0, FxTexture.Glow, arc.Core.R, arc.Core.G, arc.Core.B, 0.6f * a, 255);
            }
        }

        // ---------------- drawing ----------------

        void DrawParticle(FxParticle p)
        {
            float life = p.Age / p.Life;
            float r, g, b, a;
            if (life < 0.5f)
            {
                float k = life * 2f;
                r = GameMath.Lerp(p.Start.R, p.Middle.R, k);
                g = GameMath.Lerp(p.Start.G, p.Middle.G, k);
                b = GameMath.Lerp(p.Start.B, p.Middle.B, k);
                a = GameMath.Lerp(p.Start.A, p.Middle.A, k);
            }
            else
            {
                float k = (life - 0.5f) * 2f;
                r = GameMath.Lerp(p.Middle.R, p.End.R, k);
                g = GameMath.Lerp(p.Middle.G, p.End.G, k);
                b = GameMath.Lerp(p.Middle.B, p.End.B, k);
                a = GameMath.Lerp(p.Middle.A, p.End.A, k);
            }
            if (p.FadeIn > 0 && life < p.FadeIn) a *= life / p.FadeIn;
            if (a <= 0.005f) return;
            float size = GameMath.Lerp(p.SizeStart, p.SizeEnd, life);
            if (p.Stretch > 0)
            {
                var head = new Vec3d(p.X, p.Y, p.Z);
                var tail = new Vec3d(p.X - p.VelX * p.Stretch, p.Y - p.VelY * p.Stretch, p.Z - p.VelZ * p.Stretch);
                Streak(head, tail, size, FxTexture.Beam, r, g, b, a, p.Glow);
            }
            else
            {
                Billboard(p.X, p.Y, p.Z, size, p.Rotation, p.Texture, r, g, b, a, p.Glow);
            }
        }

        /// <summary>A camera-facing square sprite, <paramref name="size"/> blocks from centre to edge.</summary>
        public void Billboard(double x, double y, double z, float size, float rotation, FxTexture texture, float r, float g, float b, float a, int glow)
        {
            float cos = MathF.Cos(rotation) * size, sin = MathF.Sin(rotation) * size;
            model[0] = rightX * cos + upX * sin;
            model[1] = rightY * cos + upY * sin;
            model[2] = rightZ * cos + upZ * sin;
            model[3] = 0;
            model[4] = -rightX * sin + upX * cos;
            model[5] = -rightY * sin + upY * cos;
            model[6] = -rightZ * sin + upZ * cos;
            model[7] = 0;
            model[8] = backX;
            model[9] = backY;
            model[10] = backZ;
            model[11] = 0;
            model[12] = (float)(x - cam.X);
            model[13] = (float)(y - cam.Y);
            model[14] = (float)(z - cam.Z);
            model[15] = 1;
            Draw(texture, r, g, b, a, glow);
        }

        /// <summary>A flat strip from <paramref name="from"/> to <paramref name="to"/>, turned to face the camera, <paramref name="width"/> blocks wide.</summary>
        public void Streak(Vec3d from, Vec3d to, float width, FxTexture texture, float r, float g, float b, float a, int glow)
        {
            float ax = (float)(from.X - cam.X), ay = (float)(from.Y - cam.Y), az = (float)(from.Z - cam.Z);
            float bx = (float)(to.X - cam.X), by = (float)(to.Y - cam.Y), bz = (float)(to.Z - cam.Z);
            float dx = bx - ax, dy = by - ay, dz = bz - az;
            float mx = (ax + bx) * 0.5f, my = (ay + by) * 0.5f, mz = (az + bz) * 0.5f;
            float viewLen = MathF.Sqrt(mx * mx + my * my + mz * mz);
            if (viewLen < 1e-4f) return;
            float vx = -mx / viewLen, vy = -my / viewLen, vz = -mz / viewLen;
            // Sideways = along x towards the camera.
            float sx = dy * vz - dz * vy, sy = dz * vx - dx * vz, sz = dx * vy - dy * vx;
            float sideLen = MathF.Sqrt(sx * sx + sy * sy + sz * sz);
            if (sideLen < 1e-6f) return;
            float half = width * 0.5f / sideLen;
            model[0] = sx * half;
            model[1] = sy * half;
            model[2] = sz * half;
            model[3] = 0;
            model[4] = dx * 0.5f;
            model[5] = dy * 0.5f;
            model[6] = dz * 0.5f;
            model[7] = 0;
            model[8] = vx;
            model[9] = vy;
            model[10] = vz;
            model[11] = 0;
            model[12] = mx;
            model[13] = my;
            model[14] = mz;
            model[15] = 1;
            Draw(texture, r, g, b, a, glow);
        }

        void Draw(FxTexture texture, float r, float g, float b, float a, int glow)
        {
            int tex = textures[(int)texture];
            if (tex != boundTexture)
            {
                prog.Tex2D = tex;
                boundTexture = tex;
            }
            if (glow != boundGlow)
            {
                prog.ExtraGlow = glow;
                boundGlow = glow;
            }
            tint.Set(r, g, b, Math.Min(1f, a));
            prog.RgbaTint = tint;
            prog.ModelMatrix = model;
            capi.Render.RenderMesh(quad);
        }

        /// <summary>Camera axes from the view matrix (column-major: rows of the rotation part).</summary>
        void ReadCamera(float[] view)
        {
            rightX = view[0];
            rightY = view[4];
            rightZ = view[8];
            upX = view[1];
            upY = view[5];
            upZ = view[9];
            backX = view[2];
            backY = view[6];
            backZ = view[10];
        }

        MeshRef BuildQuad()
        {
            var m = new MeshData(4, 6);
            m.AddVertex(-1, -1, 0, 0, 1, -1);
            m.AddVertex(1, -1, 0, 1, 1, -1);
            m.AddVertex(1, 1, 0, 1, 0, -1);
            m.AddVertex(-1, 1, 0, 0, 0, -1);
            m.AddIndices(0, 1, 2, 0, 2, 3);
            return capi.Render.UploadMesh(m);
        }

        void LoadTextures()
        {
            if (textures[0] != 0) return;
            foreach (FxTexture texture in Enum.GetValues(typeof(FxTexture)))
            {
                string name = texture switch
                {
                    FxTexture.Glow => "fx-glow",
                    FxTexture.Flame => "fx-flame",
                    FxTexture.Flame2 => "fx-flame2",
                    FxTexture.Smoke => "fx-smoke",
                    FxTexture.Beam => "fx-beam",
                    _ => "fx-ring"
                };
                textures[(int)texture] = capi.Render.GetOrLoadTexture(new AssetLocation("shinobiarts", "textures/effect/" + name + ".png"));
            }
        }

        public override void Dispose()
        {
            if (registered) capi?.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
            registered = false;
            trails.Clear();
            arcs.Clear();
            particles.Clear();
            spare.Clear();
            quad?.Dispose();
            quad = null;
        }
    }
}
