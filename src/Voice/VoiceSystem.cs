using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

namespace ShinobiArts.Voice
{
    /// <summary>
    /// Voice casting for Shinobi Arts (client only). Hold the talk key, say a jutsu name or seals, let go.
    /// The words are recognised on this computer and matched by sound against the jutsu the player can use
    /// now; everything then goes through Shinobi Arts' casting hooks exactly as the jutsu bar keys do, so the
    /// server checks each cast as usual. Audio stays in memory and is dropped once the words are read.
    /// </summary>
    public class VoiceSystem : ModSystem
    {
        public const string TalkHotkey = "shinobiarts-voice-talk";
        const int TickMs = 30;
        const int TailMs = 200;
        const float KaiMinScore = 0.6f;

        /// <summary>Time between seals formed from one spoken run, about a quick key press apart.</summary>
        const int SealStepMs = 180;

        readonly Queue<int> pendingSeals = new();

        /// <summary>A pause this long after speech, with the key still held, ends one phrase.</summary>
        const int PauseMs = 350;
        const float MinSpeechLevel = 0.02f;

        Task decodeChain = Task.CompletedTask;
        int pendingDecodes;
        long segmentStartMs;
        long lastSpeechMs;
        bool segmentHasSpeech;
        int segmentsInTalk;
        bool talkIsTest;
        long nextSealMs;

        ICoreClientAPI capi;
        VoiceHud hud;
        Microphone mic;
        SpeechToText speech;
        Task loading;
        string loadError;
        bool talking;
        long releasedAtMs;
        long talkStartMs;
        bool busy;
        float weaveBudget;
        GuiDialogCalibration calibration;

        public VoiceConfig Config { get; private set; }

        /// <summary>When set (by calibration), utterances go here instead of casting.</summary>
        internal Action<string> UtteranceSink { get; set; }

        /// <summary>When set, the next utterance is only reported, not cast (.voice test).</summary>
        bool dryRun;

        public bool Ready => speech != null;

        public string LoadError => loadError;

        public Microphone Mic => mic;

        public bool Talking => talking;

        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            LoadConfig();
            hud = new VoiceHud(api);
            api.Input.RegisterHotKey(TalkHotkey, Lang.Get("shinobiarts:voice-hotkey-talk"), GlKeys.V, HotkeyType.CharacterControls);
            api.Input.SetHotKeyHandler(TalkHotkey, _ => OnTalkKey());
            api.Event.RegisterGameTickListener(OnTick, TickMs);
            // The speech engine is only unpacked and loaded for players who use voice casting.
            api.Event.LevelFinalize += () =>
            {
                if (Config.Enabled && Config.Calibrated) StartLoading();
            };
            api.Event.LeaveWorld += Shutdown;
            CastingApi.WeaveStarted += OnWeaveStarted;
            VoiceCommands.Register(api, this);
        }

        void LoadConfig()
        {
            try
            {
                Config = capi.LoadModConfig<VoiceConfig>(VoiceConfig.FileName) ?? capi.LoadModConfig<VoiceConfig>(VoiceConfig.AddOnFileName);
            }
            catch (Exception ex)
            {
                capi.Logger.Warning("[shinobiarts voice] Could not read {0}, using defaults: {1}", VoiceConfig.FileName, ex.Message);
            }
            Config ??= new VoiceConfig();
            Config.Aliases ??= new Dictionary<string, List<string>>();
        }

        public void SaveConfig()
        {
            try
            {
                capi.StoreModConfig(Config, VoiceConfig.FileName);
            }
            catch (Exception ex)
            {
                capi.Logger.Warning("[shinobiarts voice] Could not save {0}: {1}", VoiceConfig.FileName, ex.Message);
            }
        }

        public void StartLoading()
        {
            if (loading != null || !SpeechRuntime.Supported) return;
            string source = Mod.SourcePath;
            string cache = Path.Combine(GamePaths.Cache, "shinobiarts-voice", Mod.Info.Version);
            loading = Task.Run(() =>
            {
                try
                {
                    string model = SpeechRuntime.Prepare(source, cache);
                    var stt = new SpeechToText(model);
                    capi.Event.EnqueueMainThreadTask(() => speech = stt, "shinobiarts-voice-ready");
                }
                catch (Exception ex)
                {
                    capi.Event.EnqueueMainThreadTask(() =>
                    {
                        loadError = ex.Message;
                        capi.Logger.Error("[shinobiarts voice] Speech recognition could not start: {0}", ex);
                    }, "shinobiarts-voice-failed");
                }
            });
        }

        /// <summary>Opens the configured microphone if it is not open yet. False when it cannot be opened.</summary>
        public bool EnsureMic()
        {
            if (mic != null) return true;
            try
            {
                mic = Microphone.Open(Config.Device);
            }
            catch (Exception ex)
            {
                capi.Logger.Warning("[shinobiarts voice] Could not open microphone: {0}", ex.Message);
                mic = null;
            }
            return mic != null;
        }

        /// <summary>Closes the microphone (and any recording in progress).</summary>
        public void CloseMic()
        {
            talking = false;
            mic?.Dispose();
            mic = null;
        }

        /// <summary>Switches to another microphone; calibration is then needed again.</summary>
        public void SetDevice(string device)
        {
            CloseMic();
            if ((Config.Device ?? "") != (device ?? "")) Config.Calibrated = false;
            Config.Device = device;
            SaveConfig();
        }

        /// <summary>Voice casting works only once set up for the current microphone.</summary>
        public bool NeedsCalibration => !Config.Calibrated;

        bool OnTalkKey()
        {
            if (talking || calibration?.IsOpened() == true) return true;
            // Voice casting is opt-in: the first press opens the set-up (calibration), which turns it on when finished.
            if (UtteranceSink == null && NeedsCalibration)
            {
                OpenCalibration();
                return true;
            }
            if (UtteranceSink == null && !Config.Enabled && !dryRun)
            {
                hud.Say(Lang.Get("shinobiarts:voice-hud-off"), 3f);
                return true;
            }
            if (!CanListen(out string why))
            {
                hud.Say(why, 4f);
                return true;
            }
            BeginTalk();
            return true;
        }

        /// <summary>Why voice can't listen right now, for the HUD.</summary>
        public bool CanListen(out string why)
        {
            why = null;
            if (!SpeechRuntime.Supported) why = Lang.Get("shinobiarts:voice-hud-unsupported");
            else if (loadError != null) why = Lang.Get("shinobiarts:voice-hud-failed", loadError);
            else if (speech == null)
            {
                StartLoading();
                why = Lang.Get("shinobiarts:voice-hud-loading");
            }
            else if (!EnsureMic()) why = Lang.Get("shinobiarts:voice-hud-nomic");
            return why == null;
        }

        /// <summary>Starts keeping microphone audio for one utterance (until the talk key is let go).</summary>
        public void BeginTalk()
        {
            if (talking || mic == null) return;
            mic.StartRecording();
            talking = true;
            releasedAtMs = 0;
            talkStartMs = capi.World.ElapsedMilliseconds;
            segmentStartMs = talkStartMs;
            segmentHasSpeech = false;
            segmentsInTalk = 0;
            talkIsTest = dryRun;
            if (UtteranceSink == null) hud.Say(Lang.Get(dryRun ? "shinobiarts:voice-hud-listening-test" : "shinobiarts:voice-hud-listening"), 0);
        }

        /// <summary>The talk key went up (calibration dialog passes its own key events here).</summary>
        public void EndTalk()
        {
            if (talking && releasedAtMs == 0) releasedAtMs = capi.World.ElapsedMilliseconds;
        }

        bool TalkKeyHeld()
        {
            HotKey hk = capi.Input.GetHotKeyByCode(TalkHotkey);
            int code = hk?.CurrentMapping?.KeyCode ?? (int)GlKeys.V;
            bool[] keys = capi.Input.KeyboardKeyStateRaw;
            return code >= 0 && code < keys.Length && keys[code];
        }

        void OnTick(float dt)
        {
            SubmitPendingSeals();
            if (mic == null) return;
            bool wanted = Config.Enabled && Config.Calibrated || calibration?.IsOpened() == true || dryRun;
            if (!wanted && !talking)
            {
                CloseMic();
                return;
            }
            try
            {
                mic.Poll();
            }
            catch (Exception ex)
            {
                capi.Logger.Warning("[shinobiarts voice] Microphone stopped: {0}", ex.Message);
                CloseMic();
                hud.Say(Lang.Get("shinobiarts:voice-hud-nomic"), 4f);
                return;
            }
            if (!talking) return;
            long now = capi.World.ElapsedMilliseconds;
            if (releasedAtMs == 0 && !TalkKeyHeld()) releasedAtMs = now;
            bool full = mic.Recording && now - segmentStartMs >= Microphone.MaxSamples * 1000L / Microphone.Rate;
            if (releasedAtMs > 0 && now - releasedAtMs >= TailMs || full)
            {
                FinishTalk();
                return;
            }

            // While the key is held, a short pause after speech ends one phrase: it is read and acted on at once,
            // so seals can be said one after another without letting go (calibration keeps whole takes).
            if (releasedAtMs != 0 || UtteranceSink != null) return;
            if (mic.Level >= SpeechThreshold)
            {
                segmentHasSpeech = true;
                lastSpeechMs = now;
            }
            else if (segmentHasSpeech && now - lastSpeechMs >= PauseMs)
            {
                Recognize(mic.CutRecording(), (now - segmentStartMs) / 1000f, final: false);
                segmentStartMs = now;
                segmentHasSpeech = false;
            }
        }

        /// <summary>Loudness that counts as speech: well above the room noise measured in calibration.</summary>
        float SpeechThreshold => Math.Max(Config.NoiseLevel * 3f, Config.SpeechLevel > 0 ? Math.Min(MinSpeechLevel, Config.SpeechLevel * 0.3f) : MinSpeechLevel);

        void FinishTalk()
        {
            talking = false;
            float[] samples = mic.StopRecording();
            float seconds = (capi.World.ElapsedMilliseconds - segmentStartMs) / 1000f;
            // The last phrase of a hold; skip it when it is only the silence after an already-read phrase.
            if (segmentHasSpeech || UtteranceSink != null || segmentsInTalk == 0) Recognize(samples, seconds, final: true);
            else if (talkIsTest) dryRun = false;
        }

        /// <summary>Reads one phrase on a worker task; phrases are handled in the order they were said.</summary>
        void Recognize(float[] samples, float talkSeconds, bool final)
        {
            SpeechToText stt = speech;
            if (stt == null) return;
            segmentsInTalk++;
            busy = true;
            pendingDecodes++;
            bool test = talkIsTest;
            var watch = Stopwatch.StartNew();
            decodeChain = decodeChain.ContinueWith(_ =>
            {
                string heardText;
                try
                {
                    heardText = stt.Recognize(samples);
                }
                catch (Exception ex)
                {
                    capi.Logger.Warning("[shinobiarts voice] Recognition failed: {0}", ex.Message);
                    heardText = "";
                }
                float seconds = talkSeconds + (float)watch.Elapsed.TotalSeconds;
                capi.Event.EnqueueMainThreadTask(() =>
                {
                    busy = --pendingDecodes > 0;
                    if (final && test) dryRun = false;
                    Handle(heardText, seconds, test, final);
                }, "shinobiarts-voice-heard");
            }, TaskScheduler.Default);
        }

        public bool Busy => busy;

        void OnWeaveStarted(JutsuInfo jutsu)
        {
            int seals = jutsu?.Seals?.Length ?? 0;
            weaveBudget = Config.WeaveSecondsBase + Config.WeaveSecondsPerSeal * seals;
        }

        public PhraseBook BuildPhrases() => PhraseBook.Build(CastingApi.KnownJutsu(capi), Config);

        void Handle(string text, float seconds, bool test, bool final)
        {
            if (UtteranceSink != null)
            {
                UtteranceSink(text);
                return;
            }
            if (string.IsNullOrWhiteSpace(text))
            {
                if (final && segmentsInTalk <= 1) hud.Say(Lang.Get("shinobiarts:voice-hud-nothing"), 3f);
                return;
            }

            PhraseBook book = BuildPhrases();
            if (CastingApi.IsWeaving(capi))
            {
                HandleSeals(text, seconds, book, test);
                return;
            }

            if (CastingApi.IsCaughtInGenjutsu(capi) && book.Kai.Pick(text, KaiMinScore, 0).Matched)
            {
                if (test)
                {
                    hud.Say(Lang.Get("shinobiarts:voice-hud-test-heard", text, "Kai"), 5f);
                    return;
                }
                bool tried = CastingApi.TryBreakGenjutsu(capi);
                hud.Say(Lang.Get(tried ? "shinobiarts:voice-hud-kai" : "shinobiarts:voice-hud-cant", "Kai"), 3f);
                return;
            }

            MatchResult hit = book.Jutsu.Pick(text, Config.JutsuMinScore, Config.JutsuMargin);
            if (!hit.Matched)
            {
                hud.Say(Lang.Get("shinobiarts:voice-hud-unsure", text.ToLowerInvariant()), 4f);
                return;
            }
            CastableJutsu j = book.Known[hit.Code];
            string name = j.Romaji ?? j.English;
            if (test)
            {
                hud.Say(Lang.Get("shinobiarts:voice-hud-test-heard", text.ToLowerInvariant(), name), 5f);
                return;
            }
            bool started = CastingApi.TryStart(capi, j.Code);
            hud.Say(Lang.Get(started ? "shinobiarts:voice-hud-cast" : "shinobiarts:voice-hud-cant", name), 3f);
        }

        void HandleSeals(string text, float seconds, PhraseBook book, bool test)
        {
            // Speaking takes longer than pressing keys: give back the time spent talking and recognising, up to a cap per weave.
            float bonus = Math.Min(seconds, weaveBudget);
            if (bonus > 0 && !test)
            {
                CastingApi.AddWeaveTime(capi, bonus);
                weaveBudget -= bonus;
            }

            // Seals still queued from the last utterance count as already formed.
            List<int> expected = CastingApi.RemainingSeals(capi).Skip(pendingSeals.Count).ToList();

            SealParser.Result r = SealParser.Parse(text, expected, book.Seals, Config);
            if (test)
            {
                hud.Say(Lang.Get("shinobiarts:voice-hud-test-seals", text.ToLowerInvariant(), r.Matched), 5f);
                return;
            }
            // Form the heard seals one after another, a key press apart, so each seal icon lights up in turn
            // (all at once, the strip would jump straight to the end and close).
            var formed = new List<string>();
            for (int i = 0; i < r.Matched; i++)
            {
                pendingSeals.Enqueue(expected[i]);
                formed.Add(HandSeals.Names[expected[i]]);
            }
            if (r.Matched > 0)
            {
                CastingApi.AddWeaveTime(capi, SealStepMs / 1000f * r.Matched);
                SubmitPendingSeals();
            }
            if (r.Matched == 0 && r.Other >= 0 && pendingSeals.Count == 0)
            {
                CastingApi.SubmitSeal(capi, r.Other);
                hud.Say(Lang.Get("shinobiarts:voice-hud-wrongseal", HandSeals.Names[r.Other]), 3f);
                return;
            }
            hud.Say(formed.Count > 0 ? string.Join(" ", formed) : Lang.Get("shinobiarts:voice-hud-unsure", text.ToLowerInvariant()), 3f);
        }

        /// <summary>Forms the next queued seal once a key press's worth of time has passed since the last one.</summary>
        void SubmitPendingSeals()
        {
            if (pendingSeals.Count == 0) return;
            if (!CastingApi.IsWeaving(capi))
            {
                pendingSeals.Clear();
                return;
            }
            long now = capi.World.ElapsedMilliseconds;
            if (now < nextSealMs) return;
            nextSealMs = now + SealStepMs;
            SealInput res = CastingApi.SubmitSeal(capi, pendingSeals.Dequeue());
            if (res != SealInput.Accepted) pendingSeals.Clear();
        }

        public void OpenCalibration()
        {
            StartLoading();
            calibration ??= new GuiDialogCalibration(capi, this);
            if (!calibration.IsOpened()) calibration.TryOpen();
        }

        /// <summary>Marks the next utterance as a test: show what was understood, cast nothing.</summary>
        public void StartTest()
        {
            if (!CanListen(out string why))
            {
                hud.Say(why, 4f);
                return;
            }
            dryRun = true;
            hud.Say(Lang.Get("shinobiarts:voice-hud-test-ready"), 6f);
        }

        public void Say(string line, float seconds = 3f) => hud?.Say(line, seconds);

        void Shutdown()
        {
            CastingApi.WeaveStarted -= OnWeaveStarted;
            UtteranceSink = null;
            CloseMic();
        }

        public override void Dispose()
        {
            Shutdown();
            speech?.Dispose();
            speech = null;
            base.Dispose();
        }
    }
}
