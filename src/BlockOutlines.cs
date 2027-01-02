using System;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Coloured outlines around blocks, for <see cref="OreXrayRenderer"/>. Fill the lists and call <see cref="Build"/>, on
    /// any thread; only drawing needs the main thread.
    /// </summary>
    public class BlockOutlines
    {
        /// <summary>Edges of an outline, slightly inside its block.</summary>
        const float Near = 0.03f, Far = 0.97f;
        static readonly int[] BoxEdges = { 0, 1, 2, 3, 4, 5, 6, 7, 0, 2, 1, 3, 4, 6, 5, 7, 0, 4, 1, 5, 2, 6, 3, 7 };

        public readonly List<BlockPos> Positions = new List<BlockPos>();
        public readonly List<int> Colors = new List<int>();

        /// <summary>The same blocks as before, so nothing has to be drawn again.</summary>
        public bool SameAs(BlockOutlines earlier)
        {
            if (earlier == null || earlier.Positions.Count != Positions.Count) return false;
            var before = new HashSet<BlockPos>(earlier.Positions);
            return Positions.TrueForAll(before.Contains);
        }

        /// <summary>One mesh per colour, once built.</summary>
        public readonly Dictionary<int, MeshData> Meshes = new Dictionary<int, MeshData>();

        /// <summary>Builds the meshes: a box around every block, one mesh per colour, relative to the first block.</summary>
        public void Build()
        {
            for (int i = 0; i < Positions.Count; i++)
            {
                if (!Meshes.TryGetValue(Colors[i], out MeshData mesh))
                {
                    Meshes[Colors[i]] = mesh = new MeshData(64, 96, false, false, true, true);
                    mesh.SetMode(EnumDrawMode.Lines);
                }
                AddBox(mesh, Positions[i].X - Positions[0].X, Positions[i].Y - Positions[0].Y, Positions[i].Z - Positions[0].Z);
            }
            foreach (MeshData mesh in Meshes.Values)
            {
                mesh.Flags = new int[mesh.VerticesCount];
                Array.Fill(mesh.Flags, 1 << 8);
            }
        }

        /// <summary>The 12 edges of a box inside block (x, y, z), white (tinted by the shader colour).</summary>
        static void AddBox(MeshData mesh, float x, float y, float z)
        {
            int start = mesh.VerticesCount;
            for (int corner = 0; corner < 8; corner++)
            {
                mesh.AddVertexSkipTex(x + ((corner & 1) == 0 ? Near : Far), y + ((corner & 2) == 0 ? Near : Far), z + ((corner & 4) == 0 ? Near : Far), -1);
            }
            foreach (int corner in BoxEdges) mesh.AddIndex(start + corner);
        }
    }
}
