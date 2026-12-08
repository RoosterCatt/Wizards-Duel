using System.Collections.Generic;
using System.Numerics;

namespace ArcanaDuel.Render;

/// <summary>Per-part meshing resolution and field-sampling radii.</summary>
public readonly struct DetailSettings
{
    /// <summary>Grid cell size in model units. Smaller = finer (faces &lt; robes).</summary>
    public readonly float VoxelSize;

    /// <summary>Extra voxels of empty margin around the bounds so the surface closes.</summary>
    public readonly int PaddingVoxels;

    /// <summary>Short-range ambient-occlusion reach, in model units.</summary>
    public readonly float AoRadius;

    /// <summary>How strongly the field darkens occluded vertices.</summary>
    public readonly float AoStrength;

    public DetailSettings(float voxelSize, int paddingVoxels = 2, float aoRadius = 0.25f, float aoStrength = 1.4f)
    {
        VoxelSize = voxelSize;
        PaddingVoxels = paddingVoxels;
        AoRadius = aoRadius;
        AoStrength = aoStrength;
    }

    /// <summary>A coarse default for robes/bodies.</summary>
    public static DetailSettings Coarse => new(0.08f);

    /// <summary>A fine default for faces/hands.</summary>
    public static DetailSettings Fine => new(0.03f);
}

/// <summary>
/// Uniform-grid Surface Nets. Chosen over dual contouring because it needs only
/// field *values* (no per-edge Hermite normals or QEF solve), is numerically
/// robust on smooth-blended fields, and a single Laplacian relax gives the
/// chunky, crisp-seamed look the characters want.
/// </summary>
public static class SurfaceNetsMesher
{
    private static readonly int[] CubeEdges = new int[24];
    private static readonly int[] EdgeTable = new int[256];

    static SurfaceNetsMesher()
    {
        int k = 0;
        for (int i = 0; i < 8; i++)
        {
            for (int j = 1; j <= 4; j <<= 1)
            {
                int p = i ^ j;
                if (i <= p)
                {
                    CubeEdges[k++] = i;
                    CubeEdges[k++] = p;
                }
            }
        }

        for (int i = 0; i < 256; i++)
        {
            int em = 0;
            for (int j = 0; j < 24; j += 2)
            {
                bool a = (i & (1 << CubeEdges[j])) != 0;
                bool b = (i & (1 << CubeEdges[j + 1])) != 0;
                if (a != b)
                {
                    em |= 1 << (j >> 1);
                }
            }

            EdgeTable[i] = em;
        }
    }

    public static Mesh Mesh(SculptNode node, DetailSettings detail, string name = "")
    {
        Aabb b = node.Bounds.Expand(detail.VoxelSize * detail.PaddingVoxels);
        Vector3 span = b.Max - b.Min;

        // Sample counts per axis (>= 2). Cells = samples - 1.
        int nx = Math.Max(2, (int)MathF.Ceiling(span.X / detail.VoxelSize) + 1);
        int ny = Math.Max(2, (int)MathF.Ceiling(span.Y / detail.VoxelSize) + 1);
        int nz = Math.Max(2, (int)MathF.Ceiling(span.Z / detail.VoxelSize) + 1);

        Vector3 step = new(span.X / (nx - 1), span.Y / (ny - 1), span.Z / (nz - 1));

        float[] grid = new float[nx * ny * nz];
        for (int z = 0; z < nz; z++)
        {
            for (int y = 0; y < ny; y++)
            {
                for (int x = 0; x < nx; x++)
                {
                    Vector3 p = b.Min + new Vector3(x * step.X, y * step.Y, z * step.Z);
                    grid[x + nx * (y + ny * z)] = node.Distance(p);
                }
            }
        }

        int[] buffer = new int[nx * ny * nz];
        Array.Fill(buffer, -1);
        int ru = 1, rvy = nx, rvz = nx * ny;
        int[] r = [ru, rvy, rvz];

        var positions = new List<Vector3>();
        var indices = new List<uint>();

        Span<float> g = stackalloc float[8];
        Span<float> vacc = stackalloc float[3];

        for (int z = 0; z < nz - 1; z++)
        {
            for (int y = 0; y < ny - 1; y++)
            {
                for (int x = 0; x < nx - 1; x++)
                {
                    int mask = 0;
                    for (int v = 0; v < 8; v++)
                    {
                        int cx = x + (v & 1);
                        int cy = y + ((v >> 1) & 1);
                        int cz = z + ((v >> 2) & 1);
                        float val = grid[cx + nx * (cy + ny * cz)];
                        g[v] = val;
                        if (val < 0f)
                        {
                            mask |= 1 << v;
                        }
                    }

                    if (mask == 0 || mask == 0xFF)
                    {
                        continue;
                    }

                    int edgeMask = EdgeTable[mask];
                    vacc[0] = 0f;
                    vacc[1] = 0f;
                    vacc[2] = 0f;
                    int eCount = 0;

                    for (int e = 0; e < 12; e++)
                    {
                        if ((edgeMask & (1 << e)) == 0)
                        {
                            continue;
                        }

                        int e0 = CubeEdges[e << 1];
                        int e1 = CubeEdges[(e << 1) + 1];
                        float g0 = g[e0];
                        float g1 = g[e1];
                        float delta = g0 - g1;
                        if (MathF.Abs(delta) < 1e-10f)
                        {
                            continue;
                        }

                        float t = g0 / delta;
                        for (int axis = 0, bit = 1; axis < 3; axis++, bit <<= 1)
                        {
                            int a0 = e0 & bit;
                            int a1 = e1 & bit;
                            if (a0 != a1)
                            {
                                vacc[axis] += a0 != 0 ? 1f - t : t;
                            }
                            else
                            {
                                vacc[axis] += a0 != 0 ? 1f : 0f;
                            }
                        }

                        eCount++;
                    }

                    if (eCount == 0)
                    {
                        continue;
                    }

                    float s = 1f / eCount;
                    Vector3 gridPos = new(x + vacc[0] * s, y + vacc[1] * s, z + vacc[2] * s);
                    Vector3 world = b.Min + new Vector3(gridPos.X * step.X, gridPos.Y * step.Y, gridPos.Z * step.Z);

                    int m = x + nx * (y + ny * z);
                    buffer[m] = positions.Count;
                    positions.Add(world);

                    // Emit a quad for each of the three axis edges from corner 0 that crosses.
                    for (int axis = 0; axis < 3; axis++)
                    {
                        if ((edgeMask & (1 << axis)) == 0)
                        {
                            continue;
                        }

                        int iu = (axis + 1) % 3;
                        int iv = (axis + 2) % 3;
                        int cu = iu == 0 ? x : (iu == 1 ? y : z);
                        int cv = iv == 0 ? x : (iv == 1 ? y : z);
                        if (cu == 0 || cv == 0)
                        {
                            continue;
                        }

                        int du = r[iu];
                        int dv = r[iv];
                        int v0 = buffer[m];
                        int v1 = buffer[m - du];
                        int v2 = buffer[m - du - dv];
                        int v3 = buffer[m - dv];
                        if (v0 < 0 || v1 < 0 || v2 < 0 || v3 < 0)
                        {
                            continue;
                        }

                        if ((mask & 1) != 0)
                        {
                            AddQuad(indices, v0, v1, v2, v3);
                        }
                        else
                        {
                            AddQuad(indices, v0, v3, v2, v1);
                        }
                    }
                }
            }
        }

        // Build vertices with normals, colour, occlusion and bone weights.
        var verts = new MeshVertex[positions.Count];
        Vector3 bmin = new(float.MaxValue);
        Vector3 bmax = new(float.MinValue);
        float eps = MathF.Min(MathF.Min(step.X, step.Y), step.Z) * 0.5f;

        for (int i = 0; i < positions.Count; i++)
        {
            Vector3 p = positions[i];
            Vector3 n = Gradient(node, p, eps);

            var attr = new FieldAttr();
            node.SampleAttr(p, ref attr);
            (uint boneIdx, Vector4 boneW) = attr.PackTop4();

            float occ = Occlusion(node, p, n, detail);

            verts[i] = new MeshVertex
            {
                Position = p,
                Normal = n,
                Color = attr.Color,
                Occlusion = occ,
                Uv = Vector2.Zero,
                BoneIndices = boneIdx,
                BoneWeights = boneW,
            };

            bmin = Vector3.Min(bmin, p);
            bmax = Vector3.Max(bmax, p);
        }

        if (positions.Count == 0)
        {
            bmin = Vector3.Zero;
            bmax = Vector3.Zero;
        }

        return new Mesh
        {
            Vertices = verts,
            Indices = indices.ToArray(),
            Name = name,
            BoundsMin = bmin,
            BoundsMax = bmax,
        };
    }

    private static void AddQuad(List<uint> indices, int a, int b, int c, int d)
    {
        indices.Add((uint)a);
        indices.Add((uint)b);
        indices.Add((uint)c);
        indices.Add((uint)a);
        indices.Add((uint)c);
        indices.Add((uint)d);
    }

    private static Vector3 Gradient(SculptNode node, Vector3 p, float eps)
    {
        float dx = node.Distance(p + new Vector3(eps, 0, 0)) - node.Distance(p - new Vector3(eps, 0, 0));
        float dy = node.Distance(p + new Vector3(0, eps, 0)) - node.Distance(p - new Vector3(0, eps, 0));
        float dz = node.Distance(p + new Vector3(0, 0, eps)) - node.Distance(p - new Vector3(0, 0, eps));
        Vector3 g = new(dx, dy, dz);
        float len = g.Length();
        return len > 1e-12f ? g / len : Vector3.UnitY;
    }

    private static float Occlusion(SculptNode node, Vector3 p, Vector3 n, DetailSettings d)
    {
        const int steps = 5;
        float delta = d.AoRadius / steps;
        float occ = 0f;
        float sca = 1f;
        for (int i = 1; i <= steps; i++)
        {
            float h = i * delta;
            float dist = node.Distance(p + n * h);
            occ += MathF.Max(0f, h - dist) * sca;
            sca *= 0.85f;
        }

        return Sdf.Clamp01(1f - d.AoStrength * occ / d.AoRadius);
    }
}
