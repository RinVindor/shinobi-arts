using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using SherpaOnnx;

namespace ShinobiArts.Voice
{
    /// <summary>
    /// Unpacks the speech runtime (native/win-x64) and speech model (asr/) from the mod zip into the game's cache
    /// folder, and points the speech library at the unpacked runtime. The game loads every .dll in a mod's root as
    /// mod code, so these native files travel in sub-folders and are unpacked here instead.
    /// </summary>
    public static class SpeechRuntime
    {
        const string NativeFolder = "native/win-x64/";
        const string ModelFolder = "asr/";
        const string OnnxRuntime = "onnxruntime.dll";
        const string SherpaNative = "sherpa-onnx-c-api";

        static bool resolverSet;
        static string nativeDir;

        public static bool Supported => RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && RuntimeInformation.ProcessArchitecture == Architecture.X64;

        /// <summary>Unpacks (when missing or changed) and returns the model folder. Throws with a readable message on failure.</summary>
        public static string Prepare(string modSource, string cacheRoot)
        {
            if (!Supported) throw new PlatformNotSupportedException("Voice casting currently needs 64-bit Windows.");
            string root = Path.Combine(cacheRoot, "native");
            string model = Path.Combine(cacheRoot, "asr");
            if (Directory.Exists(modSource))
            {
                Copy(Path.Combine(modSource, "native", "win-x64"), root);
                Copy(Path.Combine(modSource, "asr"), model);
            }
            else
            {
                using ZipArchive zip = ZipFile.OpenRead(modSource);
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('\\', '/');
                    string target = name.StartsWith(NativeFolder, StringComparison.OrdinalIgnoreCase) ? Path.Combine(root, name[NativeFolder.Length..])
                        : name.StartsWith(ModelFolder, StringComparison.OrdinalIgnoreCase) ? Path.Combine(model, name[ModelFolder.Length..])
                        : null;
                    if (target == null || entry.Name.Length == 0) continue;
                    var existing = new FileInfo(target);
                    if (existing.Exists && existing.Length == entry.Length) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    entry.ExtractToFile(target, overwrite: true);
                }
            }
            nativeDir = root;
            HookNativeLibrary();
            return model;
        }

        static void Copy(string from, string to)
        {
            if (!Directory.Exists(from)) return;
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from))
            {
                string target = Path.Combine(to, Path.GetFileName(file));
                if (!File.Exists(target) || new FileInfo(target).Length != new FileInfo(file).Length) File.Copy(file, target, overwrite: true);
            }
        }

        static void HookNativeLibrary()
        {
            if (resolverSet) return;
            // Load the ONNX runtime first by full path, so the speech library finds it already in the process.
            NativeLibrary.Load(Path.Combine(nativeDir, OnnxRuntime));
            try
            {
                NativeLibrary.SetDllImportResolver(typeof(OfflineRecognizer).Assembly, Resolve);
            }
            catch (InvalidOperationException)
            {
                // Already set by an earlier world session in this game process; it points at the same cache folder.
            }
            resolverSet = true;
        }

        static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
        {
            if (nativeDir == null || !libraryName.StartsWith(SherpaNative, StringComparison.OrdinalIgnoreCase)) return IntPtr.Zero;
            return NativeLibrary.Load(Path.Combine(nativeDir, SherpaNative + ".dll"));
        }
    }
}
