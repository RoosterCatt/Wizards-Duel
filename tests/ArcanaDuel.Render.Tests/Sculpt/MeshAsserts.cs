using System.Collections.Generic;
using System.Numerics;

namespace ArcanaDuel.Render.Tests;

internal static class MeshAsserts
{
    /// <summary>Count how many triangles reference each undirected edge.</summary>
    public static Dictionary<(uint, uint), int> EdgeCounts(Mesh mesh)
    {
        var edges = new Dictionary<(uint, uint), int>();
        uint[] idx = mesh.Indices;
        for (int i = 0; i + 2 < idx.Length; i += 3)
        {
            Add(edges, idx[i], idx[i + 1]);
            Add(edges, idx[i + 1], idx[i + 2]);
            Add(edges, idx[i + 2], idx[i]);
        }

        return edges;
    }

    private static void Add(Dictionary<(uint, uint), int> edges, uint a, uint b)
    {
        var key = a < b ? (a, b) : (b, a);
        edges[key] = edges.TryGetValue(key, out int c) ? c + 1 : 1;
    }

    /// <summary>Number of edges not shared by exactly two triangles.</summary>
    public static int NonManifoldEdges(Mesh mesh)
    {
        int bad = 0;
        foreach (int c in EdgeCounts(mesh).Values)
        {
            if (c != 2)
            {
                bad++;
            }
        }

        return bad;
    }
}
