using System;
using System.Reflection;
using HarmonyLib;
using Vintagestory.API.Client;

namespace ShinobiArts
{
    /// <summary>
    /// Client: changes the game's chunk shader while the game loads it (see <see cref="LeafShaderText"/>). No shader file
    /// is replaced, so other mods that change this shader keep their changes.
    /// </summary>
    static class LeafShaderPatch
    {
        const string HarmonyId = "shinobiarts.leafview";
        /// <summary>The shader all solid blocks are drawn with, leaves included.</summary>
        public const EnumShaderProgram Program = EnumShaderProgram.Chunkopaque;

        static Harmony harmony;
        static ICoreClientAPI capi;
        static string vertexCode;

        /// <summary>Returns false, changing nothing, when this game version loads its shaders in another way.</summary>
        public static bool Apply(ICoreClientAPI api)
        {
            // Checked in 1.22.7 and 1.23.0-pre4: ShaderRegistry.LoadShader(ShaderProgram program, EnumShaderType shaderType)
            // (private static) reads one shader file with its includes into program.VertexShader or FragmentShader. The
            // vertex shader is read first. There is no public way to change the text of a game shader.
            Type registry = AccessTools.TypeByName("Vintagestory.Client.NoObf.ShaderRegistry");
            MethodInfo load = registry == null ? null : AccessTools.Method(registry, "LoadShader");
            ParameterInfo[] parameters = load?.GetParameters();
            if (parameters == null || parameters.Length != 2 || !typeof(IShaderProgram).IsAssignableFrom(parameters[0].ParameterType)
                || parameters[1].ParameterType != typeof(EnumShaderType)) return false;

            capi = api;
            harmony = new Harmony(HarmonyId);
            harmony.Patch(load, postfix: new HarmonyMethod(typeof(LeafShaderPatch), nameof(AfterLoad)));
            return true;
        }

        public static void Remove()
        {
            harmony?.UnpatchAll(HarmonyId);
            harmony = null;
            capi = null;
            vertexCode = null;
        }

        static void AfterLoad(IShaderProgram __0, EnumShaderType __1)
        {
            if (__0?.PassId != (int)Program) return;
            if (__1 == EnumShaderType.VertexShader)
            {
                vertexCode = LeafShaderText.PatchVertex(__0.VertexShader?.Code);
                return;
            }
            if (__1 != EnumShaderType.FragmentShader || vertexCode == null) return;

            // Both or neither: one half alone would not link, and the game would draw no blocks.
            string fragmentCode = LeafShaderText.PatchFragment(__0.FragmentShader?.Code);
            if (fragmentCode == null)
            {
                capi?.Logger.Warning("[shinobiarts] The chunk shader looks different than expected; leaves will not turn see-through.");
                return;
            }
            __0.VertexShader.Code = vertexCode;
            __0.FragmentShader.Code = fragmentCode;
        }
    }
}
