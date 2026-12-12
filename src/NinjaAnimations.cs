using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace ShinobiArts
{
    /// <summary>
    /// Client-side player animations: the hand-seal poses while weaving and the arms-back ninja run while sprinting.
    /// </summary>
    public class NinjaAnimations : ModSystem, IRenderer
    {
        public const string SealReady = "shinobiarts-sealready";

        public const string SealA = "shinobiarts-seala";

        public const string SealB = "shinobiarts-sealb";

        public const string NinjaRun = "shinobiarts-ninjarun";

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
            api.Event.RegisterGameTickListener(OnRunTick, 100);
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
        /// Every 100 ms, starts or stops the ninja run on each online player's third-person animator,
        /// and on the local player's first-person arms when that option is on and the hands are free.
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
            foreach (IPlayer player in onlinePlayers)
            {
                EntityPlayer playerEntity = player?.Entity;
                PlayerAnimationManager tpAnim = playerEntity?.TpAnimManager;
                if (tpAnim == null)
                {
                    continue;
                }
                bool isSelf = player == localPlayer;
                PlayerAnimationManager fpAnim = isSelf ? playerEntity.SelfFpAnimManager : null;
                bool wantsRun = config.NinjaRunAnimation && WantsNinjaRun(playerEntity, tpAnim, isSelf);
                bool wantsFpArms = (wantsRun & isSelf & firstPerson) && config.NinjaRunFirstPersonArms
                    && !FpHandsBusy(playerEntity, fpAnim);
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
            if (fpAnim == null || !fpAnim.ActiveAnimationsByAnimCode.ContainsKey(NinjaRun)) return;
            if (!FpHandsBusy(self, fpAnim)) return;
            fpAnim.StopSelfAnimation(NinjaRun);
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
        /// True while the player sprints on land and alive; the local player does not run while weaving seals.
        /// </summary>
        private bool WantsNinjaRun(EntityPlayer e, PlayerAnimationManager tp, bool isSelf)
        {
            if (!e.Alive || e.Swimming || e.FeetInLiquid || e.Controls.IsClimbing)
            {
                return false;
            }
            if (!tp.IsAnimationActive("sprint"))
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
