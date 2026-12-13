using System;
using System.IO;
using System.Threading.Tasks;
using SherpaOnnx;

namespace ShinobiArts.Voice
{
    /// <summary>
    /// Offline English speech recognition (a small Zipformer transducer run by sherpa-onnx). Everything runs on this
    /// computer; nothing is sent anywhere. One utterance at a time, on a worker task, so the game never waits on it.
    /// </summary>
    public sealed class SpeechToText : IDisposable
    {
        readonly OfflineRecognizer recognizer;
        readonly object gate = new();
        bool disposed;

        public SpeechToText(string modelDir)
        {
            var cfg = new OfflineRecognizerConfig();
            cfg.FeatConfig.SampleRate = Microphone.Rate;
            cfg.FeatConfig.FeatureDim = 80;
            cfg.ModelConfig.Transducer.Encoder = Path.Combine(modelDir, "encoder.int8.onnx");
            cfg.ModelConfig.Transducer.Decoder = Path.Combine(modelDir, "decoder.int8.onnx");
            cfg.ModelConfig.Transducer.Joiner = Path.Combine(modelDir, "joiner.int8.onnx");
            cfg.ModelConfig.Tokens = Path.Combine(modelDir, "tokens.txt");
            cfg.ModelConfig.NumThreads = 2;
            cfg.ModelConfig.Provider = "cpu";
            cfg.ModelConfig.Debug = 0;
            cfg.DecodingMethod = "modified_beam_search";
            cfg.MaxActivePaths = 4;
            recognizer = new OfflineRecognizer(cfg);
        }

        /// <summary>Text heard in the samples (upper case, may be empty).</summary>
        public Task<string> RecognizeAsync(float[] samples) => Task.Run(() => Recognize(samples));

        public string Recognize(float[] samples)
        {
            lock (gate)
            {
                if (disposed || samples.Length < Microphone.Rate / 10) return "";
                using OfflineStream stream = recognizer.CreateStream();
                stream.AcceptWaveform(Microphone.Rate, samples);
                recognizer.Decode(stream);
                return stream.Result.Text?.Trim() ?? "";
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
                recognizer.Dispose();
            }
        }
    }
}
