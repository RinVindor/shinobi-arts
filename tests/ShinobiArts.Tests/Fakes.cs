using System;
using System.Collections.Generic;
using System.Reflection;
using Newtonsoft.Json;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ShinobiArts.Tests
{
    /// <summary>Stands in for a game interface: answers the members it was given, and returns the default for the rest.</summary>
    public class Fake : DispatchProxy
    {
        System.Func<MethodInfo, object[], object> answer;

        public static T Of<T>(System.Func<MethodInfo, object[], object> answer) where T : class
        {
            T proxy = Create<T, Fake>();
            ((Fake)(object)proxy).answer = answer;
            return proxy;
        }

        protected override object Invoke(MethodInfo method, object[] args)
        {
            object result = answer(method, args);
            if (result != null || method.ReturnType == typeof(void) || !method.ReturnType.IsValueType) return result;
            return Activator.CreateInstance(method.ReturnType);
        }
    }

    /// <summary>The game's ModConfig folder, in memory. Reads and writes JSON the way the game does.</summary>
    public class FakeConfigFolder
    {
        public readonly Dictionary<string, string> Files = new Dictionary<string, string>();
        public readonly ICoreAPI Api;

        public FakeConfigFolder()
        {
            var logger = Fake.Of<ILogger>((method, args) => null);
            Api = Fake.Of<ICoreAPI>((method, args) =>
            {
                switch (method.Name)
                {
                    case "get_Logger":
                        return logger;
                    case "LoadModConfig" when method.IsGenericMethod:
                        return Files.TryGetValue((string)args[0], out string json) ? JsonConvert.DeserializeObject(json, method.GetGenericArguments()[0]) : null;
                    case "StoreModConfig" when method.IsGenericMethod:
                        Files[(string)args[1]] = JsonConvert.SerializeObject(args[0], Formatting.Indented);
                        return null;
                    default:
                        return null;
                }
            });
        }
    }

    /// <summary>A world of air with full solid blocks where the test puts them.</summary>
    public class FakeWorld
    {
        readonly HashSet<(int x, int y, int z, int dimension)> solid = new HashSet<(int x, int y, int z, int dimension)>();
        public readonly IWorldAccessor World;

        public FakeWorld()
        {
            var air = new Block { CollisionBoxes = null };
            var stone = new Block { CollisionBoxes = new[] { new Cuboidf(0, 0, 0, 1, 1, 1) } };
            var blocks = Fake.Of<IBlockAccessor>((method, args) =>
                method.Name == "GetBlock" && args[0] is BlockPos pos
                    ? solid.Contains((pos.X, pos.Y, pos.Z, pos.dimension)) ? stone : air
                    : null);
            World = Fake.Of<IWorldAccessor>((method, args) => method.Name == "get_BlockAccessor" ? blocks : null);
        }

        public void Fill(int x0, int y0, int z0, int x1, int y1, int z1, int dimension = 0)
        {
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                    for (int z = z0; z <= z1; z++) solid.Add((x, y, z, dimension));
        }
    }
}
