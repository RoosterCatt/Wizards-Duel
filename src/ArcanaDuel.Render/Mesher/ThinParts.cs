using System.Collections.Generic;
using System.Numerics;

namespace ArcanaDuel.Render;

/// <summary>
/// Plain (non-SDF) meshes for thin parts: cloth sheets, hair/feather ribbons and
/// revolved lathes. Each produces a <see cref="Mesh"/> with geometric normals, a
/// flat colour and a single bone weight.
/// </summary>
public static class ThinParts
{
    private static (uint, Vector4) Weight(int bone) =>
        ((uint)(bone & 0xFF), new Vector4(1f, 0f, 0f, 0f));

    /// <summary>A flat strip of constant half-width following <paramref name="path"/>.</summary>
    public static Mesh Ribbon(IReadOnlyList<Vector3> path, float halfWidth, Vector3 up, Vector4 color, int bone = 0, string name = "ribbon")
    {
        int n = path.Count;
        if (n < 2)
        {
            throw new ArgumentException("Ribbon needs at least two path points.", nameof(path));
        }

        Vector3 u = Vector3.Normalize(up);
        var verts = new MeshVertex[n * 2];
        (uint bi, Vector4 bw) = Weight(bone);

        for (int i = 0; i < n; i++)
        {
            Vector3 tangent = i < n - 1 ? path[i + 1] - path[i] : path[i] - path[i - 1];
            tangent = Vector3.Normalize(tangent);
            Vector3 side = Vector3.Cross(tangent, u);
            if (side.LengthSquared() < 1e-10f)
            {
                side = Vector3.Cross(tangent, Vector3.UnitX);
            }

            side = Vector3.Normalize(side);
            Vector3 normal = Vector3.Normalize(Vector3.Cross(side, tangent));

            verts[i * 2 + 0] = Make(path[i] - side * halfWidth, normal, color, bi, bw);
            verts[i * 2 + 1] = Make(path[i] + side * halfWidth, normal, color, bi, bw);
        }

        var idx = new List<uint>();
        for (int i = 0; i < n - 1; i++)
        {
            uint a = (uint)(i * 2);
            uint b = (uint)(i * 2 + 1);
            uint c = (uint)(i * 2 + 3);
            uint d = (uint)(i * 2 + 2);
            idx.Add(a); idx.Add(b); idx.Add(c);
            idx.Add(a); idx.Add(c); idx.Add(d);
        }

        return Finish(verts, idx, name);
    }

    /// <summary>A flat quad grid in the XY plane (cloth), <paramref name="nx"/> x <paramref name="ny"/> cells.</summary>
    public static Mesh Sheet(float width, float height, int nx, int ny, Vector4 color, int bone = 0, string name = "sheet")
    {
        nx = Math.Max(1, nx);
        ny = Math.Max(1, ny);
        var verts = new MeshVertex[(nx + 1) * (ny + 1)];
        (uint bi, Vector4 bw) = Weight(bone);
        Vector3 normal = Vector3.UnitZ;

        for (int j = 0; j <= ny; j++)
        {
            for (int i = 0; i <= nx; i++)
            {
                float fx = (float)i / nx;
                float fy = (float)j / ny;
                Vector3 pos = new((fx - 0.5f) * width, (fy - 0.5f) * height, 0f);
                verts[j * (nx + 1) + i] = Make(pos, normal, color, bi, bw);
            }
        }

        var idx = new List<uint>();
        for (int j = 0; j < ny; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                uint a = (uint)(j * (nx + 1) + i);
                uint b = (uint)(j * (nx + 1) + i + 1);
                uint c = (uint)((j + 1) * (nx + 1) + i + 1);
                uint d = (uint)((j + 1) * (nx + 1) + i);
                idx.Add(a); idx.Add(b); idx.Add(c);
                idx.Add(a); idx.Add(c); idx.Add(d);
            }
        }

        return Finish(verts, idx, name);
    }

    /// <summary>A (radius, height) profile revolved around +Y into a surface of revolution.</summary>
    public static Mesh Lathe(IReadOnlyList<Vector2> profile, int segments, Vector4 color, int bone = 0, string name = "lathe")
    {
        int pn = profile.Count;
        if (pn < 2)
        {
            throw new ArgumentException("Lathe needs at least two profile points.", nameof(profile));
        }

        segments = Math.Max(3, segments);
        var verts = new MeshVertex[(segments + 1) * pn];
        (uint bi, Vector4 bw) = Weight(bone);

        for (int s = 0; s <= segments; s++)
        {
            float a = s / (float)segments * MathF.Tau;
            float ca = MathF.Cos(a);
            float sa = MathF.Sin(a);
            for (int j = 0; j < pn; j++)
            {
                float rad = profile[j].X;
                float hgt = profile[j].Y;
                Vector3 pos = new(rad * ca, hgt, rad * sa);

                // Normal: profile tangent rotated by the radial direction.
                Vector2 pt = j < pn - 1 ? profile[j + 1] - profile[j] : profile[j] - profile[j - 1];
                // profile tangent (dr,dh); outward normal in profile plane is (dh,-dr).
                Vector2 pn2 = Vector2.Normalize(new Vector2(pt.Y, -pt.X));
                Vector3 normal = Vector3.Normalize(new Vector3(pn2.X * ca, pn2.Y, pn2.X * sa));

                verts[s * pn + j] = Make(pos, normal, color, bi, bw);
            }
        }

        var idx = new List<uint>();
        for (int s = 0; s < segments; s++)
        {
            for (int j = 0; j < pn - 1; j++)
            {
                uint a = (uint)(s * pn + j);
                uint b = (uint)((s + 1) * pn + j);
                uint c = (uint)((s + 1) * pn + j + 1);
                uint d = (uint)(s * pn + j + 1);
                idx.Add(a); idx.Add(b); idx.Add(c);
                idx.Add(a); idx.Add(c); idx.Add(d);
            }
        }

        return Finish(verts, idx, name);
    }

    private static MeshVertex Make(Vector3 pos, Vector3 normal, Vector4 color, uint bi, Vector4 bw) => new()
    {
        Position = pos,
        Normal = normal,
        Color = color,
        Occlusion = 1f,
        Uv = Vector2.Zero,
        BoneIndices = bi,
        BoneWeights = bw,
    };

    private static Mesh Finish(MeshVertex[] verts, List<uint> idx, string name)
    {
        Vector3 bmin = new(float.MaxValue);
        Vector3 bmax = new(float.MinValue);
        foreach (var v in verts)
        {
            bmin = Vector3.Min(bmin, v.Position);
            bmax = Vector3.Max(bmax, v.Position);
        }

        return new Mesh
        {
            Vertices = verts,
            Indices = idx.ToArray(),
            Name = name,
            BoundsMin = bmin,
            BoundsMax = bmax,
        };
    }
}
