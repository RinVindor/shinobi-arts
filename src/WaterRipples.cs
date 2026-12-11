using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Water Walking footsteps: while someone walks or runs on water with
    /// Water Walking, every step leaves a ripple ring that spreads out and fades, kicks
    /// up a few droplets and makes a soft splash. Landing from a jump makes a big ring
    /// and splash. A faint ripple shows every couple of seconds while standing still.
    /// Better Water Walking mastery = lighter steps = smaller ripples.
    ///
    /// Client-side look only: every client draws the ripples of the players it can see
    /// (the "waterwalking" active flag is synced), so nothing goes over the network.
    ///
    /// Cost: a 250 ms check looks for anyone water walking nearby. Only while it finds
    /// someone does a 50 ms step tracker run, and the ring renderer is registered only
    /// while rings are on screen (it unregisters itself when the last one fades).
    /// Test: .waterwalk ripple spawns a ring in front of you.
    /// </summary>
    public class WaterRipples : ModSystem, IRenderer
    {
        ICoreClientAPI capi;
        long scanListener, stepListener;
        bool rendererRegistered, renderFailed;

        class Walker
        {
            public double LastX, LastZ;
            public double StrideLeft;
            public bool WasOnWater;
            public bool WasOnGround = true;
            public long LeftGroundMs;
            public long LastIdleMs;
            public bool LeftFoot;
            public long LastSeenMs;
        }

        class Ripple
        {
            public double X, Y, Z;
            public long StartMs;
            public float LifeMs;
            public float MaxRadius;
            public float Alpha;
        }

        readonly Dictionary<long, Walker> walkers = new Dictionary<long, Walker>();
        readonly List<Ripple> ripples = new List<Ripple>();
        const int MaxRipples = 48;

        MeshRef quad;
        int texId;
        readonly Matrixf modelMat = new Matrixf();

        public double RenderOrder => 0.52;
        public int RenderRange => 99;

        static WaterRipples instance;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            instance = this;
            scanListener = api.Event.RegisterGameTickListener(Scan, 250);
        }

        ShinobiConfig Cfg => capi.ModLoader.GetModSystem<ChakraSystem>()?.Config;

        // ---- 250 ms: anyone water walking nearby? ----

        void Scan(float dt)
        {
            var cfg = Cfg;
            var me = capi.World?.Player?.Entity;
            if (cfg == null || me == null) return;
            bool any = false;
            if (cfg.WaterRippleRings || cfg.WaterRippleSplashes || cfg.WaterRippleSound)
            {
                double range2 = cfg.WaterRippleRange * cfg.WaterRippleRange;
                foreach (var p in capi.World.AllOnlinePlayers)
                {
                    var e = p?.Entity;
                    if (e == null || !e.Alive) continue;
                    if (!AbilitySystem.IsActive(e, AbilitySystem.WaterWalking)) continue;
                    if (e.Pos.Dimension != me.Pos.Dimension || e.Pos.SquareDistanceTo(me.Pos.XYZ) > range2) continue;
                    any = true;
                    break;
                }
            }

            if (any && stepListener == 0)
            {
                stepListener = capi.Event.RegisterGameTickListener(Step, 50);
            }
            else if (!any && stepListener != 0)
            {
                capi.Event.UnregisterGameTickListener(stepListener);
                stepListener = 0;
                walkers.Clear();
            }
        }

        // ---- 50 ms: track steps of water walkers ----

        void Step(float dt)
        {
            var cfg = Cfg;
            var me = capi.World?.Player?.Entity;
            if (cfg == null || me == null) return;
            long now = capi.World.ElapsedMilliseconds;
            double range2 = cfg.WaterRippleRange * cfg.WaterRippleRange;
            var ba = capi.World.BlockAccessor;

            foreach (var p in capi.World.AllOnlinePlayers)
            {
                var e = p?.Entity;
                if (e == null || !e.Alive) continue;
                if (!AbilitySystem.IsActive(e, AbilitySystem.WaterWalking)) continue;
                if (e.Pos.Dimension != me.Pos.Dimension || e.Pos.SquareDistanceTo(me.Pos.XYZ) > range2) continue;

                if (!walkers.TryGetValue(e.EntityId, out var w))
                {
                    w = new Walker { LastX = e.Pos.X, LastZ = e.Pos.Z, StrideLeft = 0.5, LastIdleMs = now };
                    walkers[e.EntityId] = w;
                }
                w.LastSeenMs = now;
                Track(e, w, cfg, ba, now, dt);
            }

            // Forget players that left range.
            if (walkers.Count > 0)
            {
                List<long> gone = null;
                foreach (var kv in walkers) if (now - kv.Value.LastSeenMs > 1000) (gone ??= new List<long>()).Add(kv.Key);
                if (gone != null) foreach (var id in gone) walkers.Remove(id);
            }
        }

        void Track(EntityPlayer e, Walker w, ShinobiConfig cfg, IBlockAccessor ba, long now, float dt)
        {
            var pos = e.Pos;
            double dx = pos.X - w.LastX, dz = pos.Z - w.LastZ;
            double moved = Math.Sqrt(dx * dx + dz * dz);
            w.LastX = pos.X; w.LastZ = pos.Z;
            if (moved > 3) moved = 0; // teleported

            bool onWater = OnWater(e, ba, out double surfaceY);
            bool onGround = e.OnGround;

            if (!onGround && w.WasOnGround) w.LeftGroundMs = now;

            if (onWater)
            {
                float light = Lightness(e, cfg);
                double speed = moved / Math.Max(0.001, dt); // blocks per second

                // Landing after a jump or fall.
                if (!w.WasOnWater || !w.WasOnGround)
                {
                    float air = (now - w.LeftGroundMs) / 1000f;
                    if (!w.WasOnGround && air > 0.25f)
                    {
                        float big = (float)GameMath.Clamp(0.8 + air * 0.8, 1, 2.2) * light;
                        Splash(cfg, pos.X, surfaceY, pos.Z, 2.0f * big, 1.6f * big, 12 + (int)(air * 10), air > 0.9f ? 1.6f : 1.3f, landing: true);
                        w.StrideLeft = 0.6;
                    }
                }

                if (moved > 0.0001)
                {
                    // Steps spread out as you go faster: about 1 block walking, about 1.7 sprinting.
                    double stride = GameMath.Clamp(0.85 + speed * 0.14, 0.85, 2.1);
                    w.StrideLeft -= moved;
                    if (w.StrideLeft <= 0)
                    {
                        w.StrideLeft += stride;
                        if (w.StrideLeft < 0) w.StrideLeft = stride;

                        // Put the foot a little to the side of the direction of travel.
                        double nx = -dz / moved, nz = dx / moved;
                        double side = w.LeftFoot ? 0.14 : -0.14;
                        w.LeftFoot = !w.LeftFoot;
                        bool fast = speed > 5.0;
                        float size = (float)GameMath.Clamp(0.7 + speed * 0.09, 0.7, 1.4) * light;
                        Splash(cfg, pos.X + nx * side + dx / moved * 0.15, surfaceY, pos.Z + nz * side + dz / moved * 0.15,
                            size, size * 0.9f, fast ? 6 : 2, fast ? 1.0f : 0.8f);
                    }
                    w.LastIdleMs = now;
                }
                else if (cfg.WaterRippleIdle && now - w.LastIdleMs > 2200)
                {
                    w.LastIdleMs = now;
                    AddRipple(cfg, pos.X, surfaceY, pos.Z, 0.55f * light, 0.35f, 1600);
                }
            }

            w.WasOnWater = onWater;
            w.WasOnGround = onGround;
        }

        /// <summary>1 at Beginner, down to 1 - WaterRippleMasteryReduction at Master.</summary>
        static float Lightness(Entity e, ShinobiConfig cfg)
        {
            float frac = 0;
            try { frac = ProficiencySystem.MasteryFraction(e, AbilitySystem.WaterWalking); } catch { }
            return 1f - GameMath.Clamp(cfg.WaterRippleMasteryReduction, 0, 0.9f) * GameMath.Clamp(frac, 0, 1);
        }

        /// <summary>
        /// True if the player stands on top of a water surface (not in it). surfaceY is
        /// the height the water is drawn at there.
        /// </summary>
        static bool OnWater(EntityPlayer e, IBlockAccessor ba, out double surfaceY)
        {
            surfaceY = 0;
            if (!e.OnGround || e.Swimming || e.FeetInLiquid) return false;
            var pos = e.Pos;
            var bp = new BlockPos((int)Math.Floor(pos.X), (int)Math.Floor(pos.Y - 0.05), (int)Math.Floor(pos.Z), pos.Dimension);
            if (pos.Y - (bp.Y + 1) > 0.2) return false;
            if (!WaterWalkingPatch.IsWalkableSurface(ba, bp)) return false;
            surfaceY = DrawnSurface(ba, bp);
            return true;
        }

        /// <summary>Height the water block's top is drawn at (a level-7 block is about 7/8 full).</summary>
        static double DrawnSurface(IBlockAccessor ba, BlockPos bp)
        {
            var fluid = ba.GetBlock(bp, BlockLayersAccess.Fluid);
            int level = fluid?.LiquidLevel ?? 7;
            if (level <= 0) level = 7;
            return bp.Y + Math.Min(1.0, level / 8.0);
        }

        /// <summary>One footstep: a ring, droplets and a sound, as config allows.</summary>
        void Splash(ShinobiConfig cfg, double x, double surfaceY, double z, float radius, float alpha, int drops, float soundMul, bool landing = false)
        {
            AddRipple(cfg, x, surfaceY, z, radius, alpha, (int)(900 + radius * 350));

            if (cfg.WaterRippleSplashes && drops > 0)
            {
                double y = surfaceY + cfg.WaterRippleHeightOffset;
                float r = 0.15f + radius * 0.08f;
                capi.World.SpawnParticles(new SimpleParticleProperties(drops, drops + 3, ColorUtil.ToRgba(170, 215, 235, 250),
                    new Vec3d(x - r, y, z - r), new Vec3d(x + r, y + 0.05, z + r),
                    new Vec3f(-0.9f * radius, 1.0f + radius * 0.6f, -0.9f * radius), new Vec3f(0.9f * radius, 1.8f + radius * 1.4f, 0.9f * radius),
                    0.6f, 1.0f, 0.05f, 0.12f, EnumParticleModel.Quad)
                {
                    OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -150f),
                    WithTerrainCollision = true,
                });
            }

            if (cfg.WaterRippleSound)
            {
                float vol = GameMath.Clamp(cfg.WaterRippleSoundVolume * soundMul, 0, 1);
                if (vol > 0.001f)
                {
                    // Sound files must be named exactly: walk/water1..2 for steps, environment/smallsplash
                    // and mediumsplash for landings (a bare "walk/water" plays nothing).
                    string snd = landing
                        ? (soundMul >= 1.5f ? "sounds/environment/mediumsplash" : "sounds/environment/smallsplash")
                        : "sounds/walk/water" + (1 + capi.World.Rand.Next(2));
                    PlayAt(snd, x, surfaceY, z, vol);
                }
            }
        }

        /// <summary>What happened to the last sound we tried to play (for .waterwalk ripple).</summary>
        string lastSoundResult = "no sound played yet";

        /// <summary>
        /// Plays a positional sound straight through the client audio system (LoadSound),
        /// not world.PlaySoundAt, which stayed silent for these calls in 0.75.x.
        /// </summary>
        void PlayAt(string path, double x, double y, double z, float vol)
        {
            var loc = new AssetLocation("game", path).WithPathAppendixOnce(".ogg");
            try
            {
                ILoadedSound snd = capi.World.LoadSound(new SoundParams
                {
                    Location = loc,
                    Position = new Vec3f((float)x, (float)y, (float)z),
                    ShouldLoop = false,
                    DisposeOnFinish = true,
                    Volume = vol,
                    Range = 24f,
                    Pitch = 0.9f + (float)capi.World.Rand.NextDouble() * 0.2f,
                    SoundType = EnumSoundType.Sound,
                    RelativePosition = false,
                });
                if (snd == null)
                {
                    lastSoundResult = $"{loc} NOT FOUND";
                    return;
                }
                snd.Start();
                lastSoundResult = $"{loc} played at volume {vol:0.##}";
            }
            catch (Exception ex)
            {
                lastSoundResult = $"{loc} failed: {ex.Message}";
                capi.Logger.Warning("[shinobiarts] Water ripple sound {0} failed: {1}", loc, ex.Message);
            }
        }

        void AddRipple(ShinobiConfig cfg, double x, double surfaceY, double z, float radius, float alpha, int lifeMs)
        {
            if (!cfg.WaterRippleRings) return;
            if (renderFailed)
            {
                ParticleRing(cfg, x, surfaceY, z, radius, alpha);
                return;
            }
            if (ripples.Count >= MaxRipples) ripples.RemoveAt(0);
            ripples.Add(new Ripple
            {
                X = x,
                Y = surfaceY + cfg.WaterRippleHeightOffset,
                Z = z,
                StartMs = capi.World.ElapsedMilliseconds,
                LifeMs = Math.Max(200, lifeMs),
                MaxRadius = Math.Max(0.2f, radius),
                Alpha = GameMath.Clamp(alpha, 0, 1),
            });
            if (!rendererRegistered)
            {
                capi.Event.RegisterRenderer(this, EnumRenderStage.Opaque, "shinobiarts-waterripples");
                rendererRegistered = true;
            }
        }

        /// <summary>Backup look when the flat ring can't be drawn: a ring of foam specks moving outward.</summary>
        void ParticleRing(ShinobiConfig cfg, double x, double surfaceY, double z, float radius, float alpha)
        {
            double y = surfaceY + cfg.WaterRippleHeightOffset + 0.02;
            int n = 14;
            float sp = radius * 1.1f;
            for (int i = 0; i < n; i++)
            {
                double a = i * Math.PI * 2 / n;
                float vx = (float)Math.Cos(a) * sp, vz = (float)Math.Sin(a) * sp;
                capi.World.SpawnParticles(new SimpleParticleProperties(1, 1, ColorUtil.ToRgba((int)(200 * alpha), 230, 240, 250),
                    new Vec3d(x + Math.Cos(a) * 0.15, y, z + Math.Sin(a) * 0.15), new Vec3d(x + Math.Cos(a) * 0.15, y, z + Math.Sin(a) * 0.15),
                    new Vec3f(vx, 0, vz), new Vec3f(vx, 0, vz), 0.9f, 0f, 0.08f, 0.08f, EnumParticleModel.Quad)
                {
                    OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -200f),
                });
            }
        }

        // ---- Rendering (registered only while rings exist) ----

        void Unregister()
        {
            if (!rendererRegistered) return;
            capi.Event.UnregisterRenderer(this, EnumRenderStage.Opaque);
            rendererRegistered = false;
        }

        MeshRef BuildQuad()
        {
            // Flat square from -1..1 on X/Z, ring texture on it, scaled to the ring radius when drawn.
            var m = new MeshData(4, 6);
            int c = -1;
            m.AddVertex(-1, 0, -1, 0, 0, c);
            m.AddVertex(1, 0, -1, 1, 0, c);
            m.AddVertex(1, 0, 1, 1, 1, c);
            m.AddVertex(-1, 0, 1, 0, 1, c);
            m.AddIndices(0, 1, 2, 0, 2, 3);
            return capi.Render.UploadMesh(m);
        }

        public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
        {
            long now = capi.World.ElapsedMilliseconds;
            ripples.RemoveAll(r => now - r.StartMs >= r.LifeMs);
            if (ripples.Count == 0 || renderFailed)
            {
                Unregister();
                return;
            }

            var me = capi.World.Player?.Entity;
            if (me == null) return;

            var render = capi.Render;
            IShaderProgram prev = render.CurrentActiveShader;
            try
            {
                quad ??= BuildQuad();
                if (texId == 0) texId = render.GetOrLoadTexture(new AssetLocation("shinobiarts", "textures/effect/ripple.png"));

                Vec3d cam = me.CameraPos;
                prev?.Stop();
                render.GlToggleBlend(true);
                render.GLDepthMask(false);
                render.GlDisableCullFace();

                foreach (var r in ripples)
                {
                    float t = (now - r.StartMs) / r.LifeMs;          // 0..1
                    float grow = 1f - (1f - t) * (1f - t);            // fast start, slows down
                    float radius = r.MaxRadius * (0.18f + 0.82f * grow);
                    float alpha = r.Alpha * (1f - t) * (1f - t * 0.3f);
                    if (alpha <= 0.01f) continue;

                    var prog = render.PreparedStandardShader((int)r.X, (int)r.Y, (int)r.Z);
                    prog.Tex2D = texId;
                    prog.RgbaTint = new Vec4f(1f, 1f, 1f, alpha);
                    prog.ModelMatrix = modelMat.Identity()
                        .Translate(r.X - cam.X, r.Y - cam.Y, r.Z - cam.Z)
                        .Scale(radius, 1f, radius).Values;
                    prog.ViewMatrix = render.CameraMatrixOriginf;
                    prog.ProjectionMatrix = render.CurrentProjectionMatrix;
                    render.RenderMesh(quad);
                    prog.Stop();
                }
            }
            catch (Exception ex)
            {
                renderFailed = true;
                ripples.Clear();
                capi.Logger.Error("[shinobiarts] Water ripple rings can't be drawn, using foam particles instead: {0}", ex);
            }
            finally
            {
                render.GLDepthMask(true);
                render.GlToggleBlend(false);
                render.GlEnableCullFace();
                prev?.Use();
            }
        }

        /// <summary>For the .waterwalk ripple test command: a ring 2 blocks in front of the player.</summary>
        public static string TestRipple()
        {
            var self = instance;
            var e = self?.capi?.World?.Player?.Entity;
            var cfg = self?.Cfg;
            if (e == null || cfg == null) return "No player.";
            Vec3f view = e.Pos.GetViewVector();
            double len = Math.Sqrt(view.X * view.X + view.Z * view.Z);
            if (len < 0.01) { view = new Vec3f(1, 0, 0); len = 1; }
            double x = e.Pos.X + view.X / len * 2, z = e.Pos.Z + view.Z / len * 2;
            var ba = self.capi.World.BlockAccessor;
            var bp = new BlockPos((int)Math.Floor(x), (int)Math.Floor(e.Pos.Y + 0.5), (int)Math.Floor(z), e.Pos.Dimension);
            for (int i = 0; i < 6 && !WaterWalkingPatch.IsWalkableSurface(ba, bp); i++) bp.Y--;
            if (!WaterWalkingPatch.IsWalkableSurface(ba, bp)) return "No water surface 2 blocks in front of you.";
            double sy = DrawnSurface(ba, bp);
            self.Splash(cfg, x, sy, z, 1.4f, 1f, 6, 1f);
            return $"Sound: {self.lastSoundResult}. Ripple at y={sy + cfg.WaterRippleHeightOffset:0.###} (water level {ba.GetBlock(bp, BlockLayersAccess.Fluid)?.LiquidLevel}, height offset {cfg.WaterRippleHeightOffset:0.###}). Rings {(cfg.WaterRippleRings ? (self.renderFailed ? "on (particle backup)" : "on") : "off")}.";
        }

        public override void Dispose()
        {
            if (capi != null)
            {
                if (scanListener != 0) capi.Event.UnregisterGameTickListener(scanListener);
                if (stepListener != 0) capi.Event.UnregisterGameTickListener(stepListener);
                Unregister();
            }
            quad?.Dispose();
            quad = null;
            ripples.Clear();
            walkers.Clear();
            if (instance == this) instance = null;
        }
    }
}
