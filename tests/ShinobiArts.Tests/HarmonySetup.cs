using System.Runtime.CompilerServices;
using MonoMod.Core.Platforms;

namespace ShinobiArts.Tests
{
    /// <summary>
    /// Sets up Harmony before the first test runs. On Linux that setup closes one file handle twice,
    /// which now and then closed a file that a test running at the same time had just opened.
    /// </summary>
    static class HarmonySetup
    {
        [ModuleInitializer]
        internal static void Run() => _ = PlatformTriple.Current;
    }
}
