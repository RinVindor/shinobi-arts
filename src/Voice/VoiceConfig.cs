using System.Collections.Generic;

namespace ShinobiArts.Voice
{
    /// <summary>Which languages seals may be spoken in.</summary>
    public enum SealLanguage
    {
        English,
        Japanese,
        Both,
    }

    /// <summary>
    /// Player settings, stored on this computer as shinobiarts-voice.json in the game's ModConfig folder.
    /// Holds no audio: calibration keeps only the text the recognizer wrote down for words it found hard.
    /// </summary>
    public class VoiceConfig
    {
        public const string FileName = "shinobiarts-voice.json";

        /// <summary>Settings file of the separate voice add-on (0.1.x) that voice casting came from; read once if present so calibration carries over.</summary>
        public const string AddOnFileName = "shinobivoice.json";

        /// <summary>Voice casting on or off (.voice on / .voice off). Off until the player finishes calibration.</summary>
        public bool Enabled;

        /// <summary>Set when calibration finished for <see cref="Device"/>. Voice casting needs it.</summary>
        public bool Calibrated;

        /// <summary>Microphone name as the system lists it; null or empty for the system default.</summary>
        public string Device;

        public SealLanguage SealLanguage = SealLanguage.Both;

        /// <summary>Background level measured during calibration (0..1 RMS).</summary>
        public float NoiseLevel;

        /// <summary>Speaking level measured during calibration (0..1 RMS).</summary>
        public float SpeechLevel;

        /// <summary>How sure a jutsu name match must be (0..1), and by how much it must beat the next best.</summary>
        public float JutsuMinScore = 0.6f;
        public float JutsuMargin = 0.05f;

        /// <summary>How sure a match must be for the seal the weave expects next.</summary>
        public float ExpectedSealMinScore = 0.4f;

        /// <summary>A seal other than the expected one is only taken when this sure (and this far ahead), since it fizzles the jutsu.</summary>
        public float OtherSealMinScore = 0.75f;
        public float OtherSealMargin = 0.15f;

        /// <summary>Seconds of voice time a weave may gain per seal (covers talking and recognition time; capped per weave).</summary>
        public float WeaveSecondsPerSeal = 0.6f;
        public float WeaveSecondsBase = 1.0f;

        /// <summary>
        /// Extra ways to say a word, learned in calibration or added with .voice alias. Keys: a jutsu's ability code,
        /// "seal:N" (N = seal index, Rat = 0), or "kai".
        /// </summary>
        public Dictionary<string, List<string>> Aliases = new();
    }
}
