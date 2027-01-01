using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Client-side player animations: the hand-seal poses while weaving, the arms-back ninja run while sprinting
    /// forward, the game's backstep and sidestep leg cycles, and leap poses while airborne.
    /// </summary>
    public class NinjaAnimations : ModSystem, IRenderer
    {
        public const string SealReady = "shinobiarts-sealready";

        public const string SealA = "shinobiarts-seala";

        public const string SealB = "shinobiarts-sealb";

        public const string NinjaRun = "shinobiarts-ninjarun";

        /// <summary>Leg cycles for moving back or sideways without forward (patches/player-animations.json).</summary>
        public const string BackStep = "shinobiarts-backstep";

        public const string SideStepLeft = "shinobiarts-sidestepl";

        public const string SideStepRight = "shinobiarts-sidestepr";

        private static readonly string[] DirectionalAnims = { BackStep, SideStepLeft, SideStepRight };

        /// <summary>Leap directions; each has a rising and a falling pose, "shinobiarts-leap-[dir]-rise|fall".</summary>
        private static readonly string[] LeapDirections = { "fwd", "back", "left", "right" };

        private static readonly string[] LegElements = { "UpperFootR", "LowerFootR", "UpperFootL", "LowerFootL" };

        /// <summary>
        /// The leap and step poses also set the hips and chest, so the game's falling pose (a forward lean of its own)
        /// and the sprint lean do not stack on them and tip the body over.
        /// </summary>
        private static readonly string[] TorsoElements = { "LowerTorso", "UpperTorso" };

        /// <summary>Seconds a player must be off the ground before the leap pose starts (small steps and ledges stay as they are).</summary>
        private const float LeapPoseAirDelay = 0.15f;

        /// <summary>The leap pose only starts this far above the ground, so stepping off a slab or a stair does not use it.</summary>
        private const double LeapPoseMinHeight = 0.35;

        /// <summary>Feet within this distance of a block top count as standing on it.</summary>
        private const double GroundProbe = 0.12;

        private const int TickMs = 50;

        private static readonly string[] ArmElements = new string[4] { "UpperArmR", "LowerArmR", "UpperArmL", "LowerArmL" };

        /// <summary>
        /// Arm weight of the vanilla sprint and sprint-fp animations (entities/humanoid/player.json, 1.22.7 and
        /// 1.23.0-pre3). A first-person animation that weighs the arms more than this is a hand action, not running.
        /// </summary>
        private const float SprintArmWeight = 2f;

        private ICoreClientAPI capi;

        private ShinobiConfig config;

        private AnimationMetaData metaReady;

        private AnimationMetaData metaA;

        private AnimationMetaData metaB;

        private AnimationMetaData metaRun;

        private AnimationMetaData metaRunFp;

        private readonly Dictionary<string, AnimationMetaData> metaLeaps = new Dictionary<string, AnimationMetaData>();

        private readonly Dictionary<string, AnimationMetaData> metaDirectional = new Dictionary<string, AnimationMetaData>();

        /// <summary>Per player entity id: seconds airborne, seconds grounded and whether the leap pose is on.</summary>
        private readonly Dictionary<long, LegState> legStates = new Dictionary<long, LegState>();

        private class LegState
        {
            public float AirSeconds;

            public float GroundSeconds;

            public bool Leaping;

            /// <summary>The leap pose playing now, or null.</summary>
            public string LeapCode;
        }

        private bool sealing;

        private bool nextIsA = true;

        private int sealGeneration;

        EntityPlayer Self => capi.World.Player?.Entity;

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            config = api.ModLoader.GetModSystem<ChakraSystem>().Config;
            metaReady = SealMeta(SealReady, 10f);
            metaA = SealMeta(SealA, 16f);
            metaB = SealMeta(SealB, 16f);
            metaRun = RunMeta(lean: true);
            metaRunFp = RunMeta(lean: false);
            foreach (string dir in LeapDirections)
            {
                foreach (string phase in new[] { "rise", "fall" })
                {
                    string code = LeapCode(dir, phase);
                    metaLeaps[code] = LegsMeta(code, 1f, false, 10f, 20f);
                }
            }
            foreach (string code in DirectionalAnims)
            {
                // Same speed basis as the vanilla walk (1.3 x walk speed over a 24-frame cycle).
                metaDirectional[code] = LegsMeta(code, 1.3f, true, 8f, 8f);
            }
            api.Event.RegisterGameTickListener(OnRunTick, TickMs);
            api.Event.RegisterRenderer(this, EnumRenderStage.Before, "shinobiarts-fprun");
        }

        /// <summary>Before the player's animator runs (order 0.4), so a hand action never blends with the run arms.</summary>
        public double RenderOrder => 0.35;

        public int RenderRange => 0;

        public override void Dispose()
        {
            capi?.Event.UnregisterRenderer(this, EnumRenderStage.Before);
        }

        static AnimationMetaData SealMeta(string code, float easeIn)
        {
            var m = new AnimationMetaData
            {
                Code = code,
                Animation = code,
                AnimationSpeed = 1f,
                EaseInSpeed = easeIn,
                EaseOutSpeed = 12f,
                BlendMode = EnumAnimationBlendMode.Average,
                ElementWeight = new Dictionary<string, float>(),
                ElementBlendMode = new Dictionary<string, EnumAnimationBlendMode>(),
                ClientSide = true
            };
            // Heavy arm weight so the seal pose wins over walking, idling and held-item poses.
            foreach (var el in ArmElements)
            {
                m.ElementWeight[el] = 100f;
                m.ElementBlendMode[el] = EnumAnimationBlendMode.Average;
            }
            return m.Init();
        }

        /// <summary>
        /// Builds the ninja run animation. With <paramref name="lean"/> the torso and neck lean forward too
        /// (third person); without it only the arms are posed (first-person arms).
        /// </summary>
        private static AnimationMetaData RunMeta(bool lean)
        {
            AnimationMetaData meta = new AnimationMetaData
            {
                Code = NinjaRun,
                Animation = NinjaRun,
                AnimationSpeed = 1f,
                EaseInSpeed = 6f,
                EaseOutSpeed = 6f,
                BlendMode = EnumAnimationBlendMode.Average,
                ElementWeight = new Dictionary<string, float>(),
                ElementBlendMode = new Dictionary<string, EnumAnimationBlendMode>(),
                ClientSide = true
            };
            // The arms override the sprint pose; the lean elements are added on top of it.
            string[] elements = ArmElements;
            foreach (string element in elements)
            {
                meta.ElementWeight[element] = 100f;
                meta.ElementBlendMode[element] = EnumAnimationBlendMode.Average;
            }
            elements = lean ? new[] { "LowerTorso", "UpperTorso", "Neck" } : Array.Empty<string>();
            foreach (string element in elements)
            {
                meta.ElementWeight[element] = 1f;
                meta.ElementBlendMode[element] = EnumAnimationBlendMode.Add;
            }
            return meta.Init();
        }

        /// <summary>
        /// An animation that takes over the legs and torso from walking, sprinting and falling (weight 100) and leaves
        /// the arms and head alone, so held-item, seal and run arm poses still win.
        /// </summary>
        private static AnimationMetaData LegsMeta(string code, float speed, bool mulWithWalkSpeed, float easeIn, float easeOut)
        {
            AnimationMetaData meta = new AnimationMetaData
            {
                Code = code,
                Animation = code,
                AnimationSpeed = speed,
                MulWithWalkSpeed = mulWithWalkSpeed,
                EaseInSpeed = easeIn,
                EaseOutSpeed = easeOut,
                Weight = 0.5f,
                BlendMode = EnumAnimationBlendMode.Average,
                ElementWeight = new Dictionary<string, float>(),
                ElementBlendMode = new Dictionary<string, EnumAnimationBlendMode>(),
                ClientSide = true
            };
            foreach (string element in LegElements)
            {
                meta.ElementWeight[element] = 100f;
                meta.ElementBlendMode[element] = EnumAnimationBlendMode.Average;
            }
            foreach (string element in TorsoElements)
            {
                meta.ElementWeight[element] = 100f;
                meta.ElementBlendMode[element] = EnumAnimationBlendMode.Average;
            }
            return meta.Init();
        }

        // ---------------- Hand seals ----------------

        /// <summary>Weaving started: bring the hands up in front of the chest.</summary>
        public void SealsBegin()
        {
            if (!config.HandSealAnimation) return;
            var e = Self;
            if (e?.AnimManager == null) return;
            sealGeneration++;
            sealing = true;
            nextIsA = true;
            e.AnimManager.StopAnimation(SealA);
            e.AnimManager.StopAnimation(SealB);
            e.AnimManager.StartAnimation(metaReady);
        }

        /// <summary>One seal formed: move the hands once (they alternate between two poses).</summary>
        public void SealStroke()
        {
            if (!config.HandSealAnimation || !sealing) return;
            var am = Self?.AnimManager;
            if (am == null) return;
            am.StopAnimation(SealReady);
            if (nextIsA)
            {
                am.StopAnimation(SealB);
                am.StartAnimation(metaA);
            }
            else
            {
                am.StopAnimation(SealA);
                am.StartAnimation(metaB);
            }
            nextIsA = !nextIsA;
        }

        /// <summary>Weaving over. With a delay, the last movement is seen before the hands drop.</summary>
        public void SealsEnd(int delayMs = 0)
        {
            if (!sealing) return;
            int gen = ++sealGeneration;
            if (delayMs <= 0) { StopSealAnims(); return; }
            capi.Event.RegisterCallback(_ => { if (gen == sealGeneration) StopSealAnims(); }, delayMs);
        }

        void StopSealAnims()
        {
            sealing = false;
            var am = Self?.AnimManager;
            if (am == null) return;
            am.StopAnimation(SealReady);
            am.StopAnimation(SealA);
            am.StopAnimation(SealB);
        }

        /// <summary>Seals formed automatically (Adept and up): the whole sequence, very fast.</summary>
        public void PlayFastSeals(int count)
        {
            if (!config.HandSealAnimation || count <= 0) return;
            SealsBegin();
            if (!sealing) return;
            int gen = sealGeneration;
            int stepMs = System.Math.Max(30, (int)(config.AutoSealSecondsPerSeal * 1000));
            for (int i = 0; i < count; i++)
            {
                capi.Event.RegisterCallback(_ => { if (gen == sealGeneration) SealStroke(); }, 40 + i * stepMs);
            }
            capi.Event.RegisterCallback(_ => { if (gen == sealGeneration) { sealGeneration++; StopSealAnims(); } },
                40 + count * stepMs + 120);
        }

        /// <summary>
        /// Every 50 ms, for each online player's third-person animator: starts or stops the ninja run (and the local
        /// player's first-person run arms when that option is on and the hands are free), the leap pose and the
        /// sidestep/backstep leg cycles.
        /// </summary>
        private void OnRunTick(float dt)
        {
            IClientPlayer localPlayer = capi.World.Player;
            if (localPlayer == null)
            {
                return;
            }
            bool firstPerson = localPlayer.CameraMode == EnumCameraMode.FirstPerson;
            IPlayer[] onlinePlayers = capi.World.AllOnlinePlayers;
            if (legStates.Count > onlinePlayers.Length * 2 + 8) legStates.Clear();
            foreach (IPlayer player in onlinePlayers)
            {
                EntityPlayer playerEntity = player?.Entity;
                PlayerAnimationManager tpAnim = playerEntity?.TpAnimManager;
                if (tpAnim == null)
                {
                    continue;
                }
                bool isSelf = player == localPlayer;
                EntityControls controls = MoveControls(playerEntity, isSelf);
                UpdateLegs(playerEntity, tpAnim, controls, isSelf, dt);
                PlayerAnimationManager fpAnim = isSelf ? playerEntity.SelfFpAnimManager : null;
                bool wantsRun = config.NinjaRunAnimation && WantsNinjaRun(playerEntity, tpAnim, controls, isSelf);
                bool fpHandsBusy = fpAnim != null && FpHandsBusy(playerEntity, fpAnim);
                bool wantsFpArms = (wantsRun & isSelf & firstPerson) && config.NinjaRunFirstPersonArms && !fpHandsBusy;
                bool tpRunning = tpAnim.IsAnimationActive(NinjaRun);
                if (wantsRun && !tpRunning)
                {
                    tpAnim.StartAnimation(metaRun);
                }
                else if (!wantsRun & tpRunning)
                {
                    tpAnim.StopSelfAnimation(NinjaRun);
                }
                if (fpAnim != null)
                {
                    bool fpRunning = fpAnim.ActiveAnimationsByAnimCode.ContainsKey(NinjaRun);
                    if (wantsFpArms && !fpRunning)
                    {
                        fpAnim.StartAnimationBase(metaRunFp);
                    }
                    else if (fpHandsBusy)
                    {
                        DropFpRun(fpAnim);
                    }
                    else if (!wantsFpArms & fpRunning)
                    {
                        fpAnim.StopSelfAnimation(NinjaRun);
                    }
                }
            }
        }

        /// <summary>
        /// Every frame in first person: drops the run arms at once when a hand action starts. The run pose weighs the
        /// arms 100, so blended with a punch (weight 20) or a tool swing it left the arms half way between the two,
        /// with the shoulders and sleeves showing on both sides of the screen.
        /// </summary>
        public void OnRenderFrame(float dt, EnumRenderStage stage)
        {
            EntityPlayer self = Self;
            PlayerAnimationManager fpAnim = self?.SelfFpAnimManager;
            if (fpAnim != null && FpHandsBusy(self, fpAnim)) DropFpRun(fpAnim);
        }

        /// <summary>
        /// Ends the first-person run arms with no easing out. Also covers a run that was already stopped and is still
        /// easing out, such as a click just after a sprint ends.
        /// </summary>
        private static void DropFpRun(PlayerAnimationManager fpAnim)
        {
            if (fpAnim.ActiveAnimationsByAnimCode.ContainsKey(NinjaRun)) fpAnim.StopSelfAnimation(NinjaRun);
            RunningAnimation state = fpAnim.Animator?.GetAnimationState(NinjaRun);
            if (state != null) state.EasingFactor = 0f;
        }

        /// <summary>
        /// True when the first-person hands are doing something other than running: a mouse button is held, an item
        /// is being used, or another animation poses the arms (breaking, hitting, tools, held items, emotes).
        /// </summary>
        private static bool FpHandsBusy(EntityPlayer self, PlayerAnimationManager fpAnim)
        {
            EntityControls controls = self.Controls;
            if (controls.LeftMouseDown || controls.RightMouseDown || controls.HandUse != EnumHandInteract.None) return true;
            foreach (KeyValuePair<string, AnimationMetaData> active in fpAnim.ActiveAnimationsByAnimCode)
            {
                if (active.Key == NinjaRun) continue;
                AnimationMetaData meta = active.Value;
                if (meta == null) continue;
                if (meta.BlendMode != EnumAnimationBlendMode.Average) return true;
                if (meta.ElementWeight == null) continue;
                foreach (string element in ArmElements)
                {
                    if (meta.ElementWeight.TryGetValue(element, out float weight) && weight > SprintArmWeight) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The movement keys a player holds. The local player's own controls; for other players, the copy the server
        /// sends with each position update (their <see cref="EntityAgent.Controls"/> only carry two flags here).
        /// </summary>
        private static EntityControls MoveControls(EntityPlayer e, bool isSelf)
        {
            return isSelf ? e.Controls : e.ServerControls ?? e.Controls;
        }

        /// <summary>True when the player holds forward and not back: straight ahead or diagonally forward.</summary>
        private static bool MovingForward(EntityControls controls)
        {
            return controls.Forward && !controls.Backward;
        }

        /// <summary>True while the player is on foot: alive, not swimming, climbing, flying or riding.</summary>
        private static bool OnFoot(EntityPlayer e, EntityControls controls)
        {
            return e.Alive && !e.Swimming && !e.FeetInLiquid && !controls.IsClimbing && !controls.IsFlying
                && !e.Controls.IsClimbing && e.MountedOn == null;
        }

        private static string LeapCode(string dir, string phase) => "shinobiarts-leap-" + dir + "-" + phase;

        /// <summary>
        /// Height of the feet above the nearest block top below, up to 2 blocks (more is reported as 2).
        /// Used for every player, because other players' <see cref="Entity.OnGround"/> is only guessed by the client.
        /// </summary>
        private double HeightAboveGround(EntityPlayer e)
        {
            IBlockAccessor blocks = capi.World.BlockAccessor;
            double x = e.Pos.X;
            double y = e.Pos.Y;
            double z = e.Pos.Z;
            BlockPos pos = new BlockPos((int)Math.Floor(x), (int)Math.Floor(y + 0.5), (int)Math.Floor(z), e.Pos.Dimension);
            for (int down = 0; down < 3; down++)
            {
                Block block = blocks.GetBlock(pos);
                Cuboidf[] boxes = block?.GetCollisionBoxes(blocks, pos);
                if (boxes != null && boxes.Length > 0)
                {
                    double top = double.MinValue;
                    foreach (Cuboidf box in boxes)
                    {
                        double boxTop = pos.Y + box.Y2;
                        if (boxTop <= y + GroundProbe && boxTop > top) top = boxTop;
                    }
                    if (top > double.MinValue) return Math.Max(0, y - top);
                }
                pos.Y--;
            }
            return 2;
        }

        /// <summary>
        /// The leg animations. In the air while moving, the legs hold a leap pose for the direction of travel (rising,
        /// then reaching for the ground as the player falls) instead of cycling the walk or sprint; the inputs and jump
        /// distance are untouched. It ends the moment the feet touch a block. On the ground, moving back or sideways
        /// without forward plays the backstep or sidestep cycle.
        /// </summary>
        private void UpdateLegs(EntityPlayer e, PlayerAnimationManager tp, EntityControls controls, bool isSelf, float dt)
        {
            if (!legStates.TryGetValue(e.EntityId, out LegState state))
            {
                state = new LegState();
                legStates[e.EntityId] = state;
            }
            bool onFoot = OnFoot(e, controls);
            double height = onFoot ? HeightAboveGround(e) : 0;
            bool grounded = !onFoot || WallRunSystem.IsOnWall(e) || (isSelf ? e.OnGround : height <= GroundProbe) || height <= GroundProbe * 0.5;
            if (grounded)
            {
                state.AirSeconds = 0f;
                state.GroundSeconds += dt;
            }
            else
            {
                state.AirSeconds += dt;
                state.GroundSeconds = 0f;
            }
            bool moving = controls.TriesToMove || BranchLeapSystem.IsLeaping(e);
            if (!state.Leaping)
            {
                state.Leaping = config.LeapPoseAnimation && onFoot && moving && !grounded
                    && state.AirSeconds >= LeapPoseAirDelay && height >= LeapPoseMinHeight;
            }
            else if (!config.LeapPoseAnimation || grounded)
            {
                state.Leaping = false;
            }
            string leap = null;
            if (state.Leaping)
            {
                string dir = "fwd";
                if (controls.Backward && !controls.Forward) dir = "back";
                else if (!controls.Forward && controls.Left && !controls.Right) dir = "left";
                else if (!controls.Forward && controls.Right && !controls.Left) dir = "right";
                leap = LeapCode(dir, e.Pos.Motion.Y > 0.02 ? "rise" : "fall");
            }
            if (leap != state.LeapCode)
            {
                if (state.LeapCode != null) tp.StopSelfAnimation(state.LeapCode);
                if (leap != null) tp.StartAnimation(metaLeaps[leap]);
                state.LeapCode = leap;
            }
            else if (leap != null && !tp.IsAnimationActive(leap))
            {
                tp.StartAnimation(metaLeaps[leap]);
            }

            string directional = null;
            if (config.DirectionalWalkAnimation && onFoot && moving && !state.Leaping && !controls.Forward
                && !controls.Sneak && !(isSelf && sealing))
            {
                if (controls.Backward) directional = BackStep;
                else if (controls.Left && !controls.Right) directional = SideStepLeft;
                else if (controls.Right && !controls.Left) directional = SideStepRight;
            }
            foreach (string code in DirectionalAnims)
            {
                SetActive(tp, metaDirectional[code], code == directional);
            }
        }

        private static void SetActive(PlayerAnimationManager tp, AnimationMetaData meta, bool on)
        {
            bool active = tp.IsAnimationActive(meta.Code);
            if (on && !active) tp.StartAnimation(meta);
            else if (!on && active) tp.StopSelfAnimation(meta.Code);
        }

        /// <summary>
        /// True while the player sprints forward on land and alive; the local player does not run while weaving seals.
        /// Sprinting back or sideways keeps the game's own sprint (or the backstep/sidestep cycle).
        /// </summary>
        private bool WantsNinjaRun(EntityPlayer e, PlayerAnimationManager tp, EntityControls controls, bool isSelf)
        {
            if (!e.Alive || e.Swimming || e.FeetInLiquid || e.Controls.IsClimbing)
            {
                return false;
            }
            if (!MovingForward(controls))
            {
                return false;
            }
            // The game swaps its sprint for a falling pose on the way down from a jump; a run already going carries on.
            bool leaping = legStates.TryGetValue(e.EntityId, out LegState state) && state.Leaping;
            if (!tp.IsAnimationActive("sprint") && !(leaping && controls.Sprint && tp.IsAnimationActive(NinjaRun)))
            {
                return false;
            }
            if (isSelf && sealing)
            {
                return false;
            }
            return true;
        }
    }
}
