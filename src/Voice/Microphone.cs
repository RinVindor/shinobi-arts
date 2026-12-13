using System;
using System.Collections.Generic;
using OpenTK.Audio.OpenAL;

namespace ShinobiArts.Voice
{
    /// <summary>
    /// Microphone capture through OpenAL (the OpenAL Soft library the game already ships), 16 kHz mono.
    /// It has no thread of its own: <see cref="Poll"/> is called from a game tick and drains what OpenAL buffered.
    /// Audio is only ever held in memory.
    /// </summary>
    public sealed class Microphone : IDisposable
    {
        public const int Rate = 16000;

        /// <summary>Audio kept from just before the talk key went down, so the first sound is not cut off.</summary>
        const int PreRollSamples = Rate * 3 / 10;

        /// <summary>Longest utterance kept (seal runs can be long).</summary>
        public const int MaxSamples = Rate * 8;

        readonly ALCaptureDevice device;
        readonly short[] buffer = new short[Rate];
        readonly float[] preRoll = new float[PreRollSamples];
        int preRollPos;
        bool preRollFull;
        List<float> recording;

        public string Name { get; }

        /// <summary>Loudness of the last poll (RMS, 0..1).</summary>
        public float Level { get; private set; }

        /// <summary>True while samples are being kept for an utterance.</summary>
        public bool Recording => recording != null;

        public static List<string> ListDevices()
        {
            try
            {
                return ALC.GetString(AlcGetStringList.CaptureDeviceSpecifier) ?? new List<string>();
            }
            catch (DllNotFoundException)
            {
                return new List<string>();
            }
        }

        public static string DefaultDevice()
        {
            try
            {
                return ALC.GetString(ALDevice.Null, AlcGetString.CaptureDefaultDeviceSpecifier);
            }
            catch (DllNotFoundException)
            {
                return null;
            }
        }

        Microphone(ALCaptureDevice device, string name)
        {
            this.device = device;
            Name = name;
        }

        /// <summary>Opens a microphone (null for the default). Null when it cannot be opened.</summary>
        public static Microphone Open(string name)
        {
            if (string.IsNullOrEmpty(name)) name = null;
            ALCaptureDevice dev = ALC.CaptureOpenDevice(name, Rate, ALFormat.Mono16, Rate);
            if (dev.Handle == IntPtr.Zero) return null;
            ALC.CaptureStart(dev);
            return new Microphone(dev, name ?? DefaultDevice());
        }

        /// <summary>Reads what the microphone captured since the last call. Call every tick (OpenAL holds one second).</summary>
        public void Poll()
        {
            int n = ALC.GetInteger(device, AlcGetInteger.CaptureSamples);
            if (n <= 0)
            {
                return;
            }
            n = Math.Min(n, buffer.Length);
            ALC.CaptureSamples(device, buffer, n);
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                float f = buffer[i] / 32768f;
                sum += f * f;
                if (recording != null)
                {
                    if (recording.Count < MaxSamples) recording.Add(f);
                }
                else
                {
                    preRoll[preRollPos] = f;
                    preRollPos = (preRollPos + 1) % preRoll.Length;
                    if (preRollPos == 0) preRollFull = true;
                }
            }
            Level = (float)Math.Sqrt(sum / n);
        }

        /// <summary>Starts keeping samples, beginning with the short pre-roll.</summary>
        public void StartRecording()
        {
            recording = new List<float>(Rate * 3);
            if (preRollFull)
            {
                for (int i = 0; i < preRoll.Length; i++) recording.Add(preRoll[(preRollPos + i) % preRoll.Length]);
            }
            else
            {
                for (int i = 0; i < preRollPos; i++) recording.Add(preRoll[i]);
            }
            preRollPos = 0;
            preRollFull = false;
        }

        /// <summary>Stops keeping samples and hands them over (the microphone keeps no copy).</summary>
        public float[] StopRecording()
        {
            float[] samples = recording?.ToArray() ?? Array.Empty<float>();
            recording = null;
            return samples;
        }

        /// <summary>Hands over what was kept so far and keeps recording into a fresh buffer (for reading phrases while still talking).</summary>
        public float[] CutRecording()
        {
            if (recording == null) return Array.Empty<float>();
            float[] samples = recording.ToArray();
            recording = new List<float>(Rate * 3);
            return samples;
        }

        public void Dispose()
        {
            recording = null;
            ALC.CaptureStop(device);
            ALC.CaptureCloseDevice(device);
        }

        public static float Rms(float[] samples)
        {
            double s = 0;
            foreach (float x in samples) s += x * x;
            return (float)Math.Sqrt(s / Math.Max(1, samples.Length));
        }
    }
}
