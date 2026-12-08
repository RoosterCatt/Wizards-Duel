using System;
using System.Collections.Generic;
using System.Numerics;

namespace ArcanaDuel.Render.Scene;

/// <summary>
/// A procedural laid-stone ground (spec arena: worn pale stone, visible joints). Instead of a
/// flat noise plane it builds real geometry: a dark mortar bed, then one raised slab quad per
/// stone in a running-bond pattern, each slab a slightly different value so the paving reads as
/// many laid flags with grout lines between — not a uniform surface. The small raise (a few mm)
/// gives crisp joints without z-fighting. Colour and value variation are baked into the vertex
/// colour, so the shared painterly shader lights, shadows and fogs it with no special path.
/// Deterministic (hashed by slab index), so repeated builds are byte-identical.
/// </summary>
public static class StoneGround
{
    /// <summary>
    /// Build the laid-stone ground centred at <paramref name="center"/>, a square of side
    /// 2*<paramref name="halfSize"/>. Defaults suit a duel plaza (≈1 m flags).
    /// </summary>
    public static Mesh Build(
        Vector3 center, float halfSize,
        float slabW = 1.05f, float slabH = 0.62f, float mortar = 0.06f, float raise = 0.004f)
    {
        float y = center.Y;
        float x0 = center.X - halfSize, x1 = center.X + halfSize;
        float z0 = center.Z - halfSize, z1 = center.Z + halfSize;
        float m = mortar * 0.5f;

        var verts = new List<MeshVertex>(4096);
        var idx = new List<uint>(8192);

        // Dark mortar bed under everything (occlusion low so the grout reads recessed).
        var mortarCol = new Vector4(0.12f, 0.10f, 0.09f, 1f);
        AddQuad(verts, idx, x0, z0, x1, z1, y, mortarCol, 0.55f);

        // Running-bond flags, row by row along z.
        var baseStone = new Vector3(0.52f, 0.44f, 0.34f); // warm sandstone (saturated, not beige)
        int row = 0;
        for (float za = z0; za < z1 - 1e-3f; za += slabH, row++)
        {
            float zb = MathF.Min(za + slabH, z1);
            float rowOffset = (row & 1) == 0 ? 0f : -slabW * 0.5f;
            int col = 0;
            for (float xa = x0 + rowOffset; xa < x1 - 1e-3f; xa += slabW, col++)
            {
                float xb = MathF.Min(xa + slabW, x1);
                float sxa = MathF.Max(xa, x0) + m, sxb = xb - m;
                float sza = za + m, szb = zb - m;
                if (sxb - sxa < 0.05f || szb - sza < 0.05f) continue;

                float hv = Hash(row * 73856093 ^ col * 19349663);
                float value = 0.80f + 0.34f * hv;                 // per-slab value variation
                float warm = (Hash(col * 83492791 ^ row * unchecked((int)2971215073u)) - 0.5f) * 0.10f;
                Vector3 c = baseStone * value + new Vector3(warm, 0f, -warm);
                var col4 = new Vector4(MathF.Max(c.X, 0f), MathF.Max(c.Y, 0f), MathF.Max(c.Z, 0f), 1f);
                AddQuad(verts, idx, sxa, sza, sxb, szb, y + raise, col4, 1.0f);
            }
        }

        return new Mesh
        {
            Vertices = verts.ToArray(),
            Indices = idx.ToArray(),
            Name = "laid_stone_ground",
            BoundsMin = new Vector3(x0, y, z0),
            BoundsMax = new Vector3(x1, y + raise, z1),
        };
    }

    private static void AddQuad(
        List<MeshVertex> verts, List<uint> idx,
        float xa, float za, float xb, float zb, float y, Vector4 color, float occlusion)
    {
        uint b = (uint)verts.Count;
        verts.Add(MakeV(xa, y, za, color, occlusion));
        verts.Add(MakeV(xb, y, za, color, occlusion));
        verts.Add(MakeV(xb, y, zb, color, occlusion));
        verts.Add(MakeV(xa, y, zb, color, occlusion));
        idx.Add(b); idx.Add(b + 1); idx.Add(b + 2);
        idx.Add(b); idx.Add(b + 2); idx.Add(b + 3);
    }

    private static MeshVertex MakeV(float x, float y, float z, Vector4 color, float occlusion) => new()
    {
        Position = new Vector3(x, y, z),
        Normal = Vector3.UnitY,
        Color = color,
        Occlusion = occlusion,
        Uv = Vector2.Zero,
        BoneIndices = 0,
        BoneWeights = new Vector4(1, 0, 0, 0),
    };

    /// <summary>Deterministic [0,1) hash of an integer key (integer bit-mix).</summary>
    private static float Hash(int key)
    {
        uint x = (uint)key;
        x ^= x >> 16; x *= 0x7feb352du;
        x ^= x >> 15; x *= 0x846ca68bu;
        x ^= x >> 16;
        return (x & 0xFFFFFF) / 16777216f;
    }
}
