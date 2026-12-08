using System.IO;
using System.Numerics;

namespace ArcanaDuel.Render;

/// <summary>Axis-aligned box used to size the mesher grid.</summary>
public readonly struct Aabb
{
    public readonly Vector3 Min;
    public readonly Vector3 Max;

    public Aabb(Vector3 min, Vector3 max)
    {
        Min = min;
        Max = max;
    }

    public static Aabb Union(Aabb a, Aabb b) =>
        new(Vector3.Min(a.Min, b.Min), Vector3.Max(a.Max, b.Max));

    public Aabb Expand(float m) => new(Min - new Vector3(m), Max + new Vector3(m));
}

/// <summary>
/// Blended surface attributes sampled at a point: a colour plus up to
/// <see cref="Capacity"/> bone influences. Allocation-free; reduced to the
/// top-4 (summing to 1) when a vertex is emitted.
/// </summary>
public struct FieldAttr
{
    public const int Capacity = 8;

    public Vector4 Color;

    // Parallel small buffers of (bone id, weight). Kept compact, merged on add.
    private BoneBuf _ids;
    private WeightBuf _weights;
    private int _count;

    [System.Runtime.CompilerServices.InlineArray(Capacity)]
    private struct BoneBuf { private int _e0; }

    [System.Runtime.CompilerServices.InlineArray(Capacity)]
    private struct WeightBuf { private float _e0; }

    public void AddBone(int bone, float weight)
    {
        if (weight <= 0f)
        {
            return;
        }

        for (int i = 0; i < _count; i++)
        {
            if (_ids[i] == bone)
            {
                _weights[i] += weight;
                return;
            }
        }

        if (_count < Capacity)
        {
            _ids[_count] = bone;
            _weights[_count] = weight;
            _count++;
            return;
        }

        // Full: fold into the smallest existing influence so weight is conserved.
        int min = 0;
        for (int i = 1; i < _count; i++)
        {
            if (_weights[i] < _weights[min])
            {
                min = i;
            }
        }

        _weights[min] += weight;
    }

    /// <summary>Scale every bone weight by <paramref name="s"/> (used in blends).</summary>
    public void ScaleBones(float s)
    {
        for (int i = 0; i < _count; i++)
        {
            _weights[i] *= s;
        }
    }

    /// <summary>Shift every bone id by <paramref name="offset"/> (mirror remap).</summary>
    public void OffsetBones(int offset)
    {
        if (offset == 0)
        {
            return;
        }

        for (int i = 0; i < _count; i++)
        {
            _ids[i] += offset;
        }
    }

    /// <summary>Merge another attribute set's bone weights into this one.</summary>
    public void MergeBones(in FieldAttr other)
    {
        for (int i = 0; i < other._count; i++)
        {
            AddBone(other._ids[i], other._weights[i]);
        }
    }

    /// <summary>
    /// Reduce to the top-4 influences normalised to sum 1, packed into the
    /// contract's layout. If empty, returns the static default (bone 0, weight 1).
    /// </summary>
    public readonly (uint indices, Vector4 weights) PackTop4()
    {
        if (_count == 0)
        {
            return (0u, new Vector4(1f, 0f, 0f, 0f));
        }

        Span<int> idx = stackalloc int[4];
        Span<float> wt = stackalloc float[4];
        idx.Clear();
        wt.Clear();
        int kept = 0;

        for (int i = 0; i < _count; i++)
        {
            int b = _ids[i];
            float w = _weights[i];
            if (kept < 4)
            {
                idx[kept] = b;
                wt[kept] = w;
                kept++;
            }
            else
            {
                // Replace the smallest if this one is larger.
                int min = 0;
                for (int k = 1; k < 4; k++)
                {
                    if (wt[k] < wt[min])
                    {
                        min = k;
                    }
                }

                if (w > wt[min])
                {
                    idx[min] = b;
                    wt[min] = w;
                }
            }
        }

        float sum = wt[0] + wt[1] + wt[2] + wt[3];
        if (sum <= 0f)
        {
            return (0u, new Vector4(1f, 0f, 0f, 0f));
        }

        float inv = 1f / sum;
        var weights = new Vector4(wt[0] * inv, wt[1] * inv, wt[2] * inv, wt[3] * inv);
        uint packed = (uint)(idx[0] & 0xFF)
                    | ((uint)(idx[1] & 0xFF) << 8)
                    | ((uint)(idx[2] & 0xFF) << 16)
                    | ((uint)(idx[3] & 0xFF) << 24);
        return (packed, weights);
    }
}

/// <summary>
/// A node in the sculpt tree. Every node answers a scalar signed distance for
/// the mesher grid, a richer attribute sample at surface vertices, a conservative
/// bounding box, and a canonical byte description used for the cache hash.
/// </summary>
public abstract class SculptNode
{
    /// <summary>Signed distance at <paramref name="p"/> (negative = inside).</summary>
    public abstract float Distance(in Vector3 p);

    /// <summary>Accumulate colour + bone weights for a surface point near <paramref name="p"/>.</summary>
    public abstract void SampleAttr(in Vector3 p, ref FieldAttr a);

    /// <summary>Conservative model-space bounds enclosing the zero isosurface.</summary>
    public abstract Aabb Bounds { get; }

    /// <summary>Write a stable, canonical description for cache keying.</summary>
    public abstract void WriteDefinition(BinaryWriter w);
}
