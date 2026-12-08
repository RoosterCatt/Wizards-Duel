using System;
using System.Numerics;

namespace ArcanaDuel.Render.Anim;

/// <summary>
/// One bone's local transform: translation, rotation, uniform-or-nonuniform scale.
/// Row-vector (System.Numerics) convention throughout: to apply S then R then T to a
/// point p use <c>Vector3.Transform(p, ToMatrix())</c>, which equals T(R(S(p))).
/// </summary>
public struct BoneTransform
{
    public Vector3 Translation;
    public Quaternion Rotation;
    public Vector3 Scale;

    public static BoneTransform Identity => new()
    {
        Translation = Vector3.Zero,
        Rotation = Quaternion.Identity,
        Scale = Vector3.One,
    };

    /// <summary>Local matrix S*R*T (row-vector order): Transform(p, M) = T(R(S(p))).</summary>
    public readonly Matrix4x4 ToMatrix() =>
        Matrix4x4.CreateScale(Scale)
        * Matrix4x4.CreateFromQuaternion(Rotation)
        * Matrix4x4.CreateTranslation(Translation);
}

/// <summary>
/// A named-bone skeleton (spec 2.7). Bones are stored parent-before-child so one forward
/// pass computes world transforms. Each bone has a bind-pose local transform; the inverse
/// bind matrices (inverse of each bone's bind-pose WORLD transform) are computed once and
/// used by <see cref="Pose.ComputePalette"/> to build the matrix palette.
/// </summary>
public sealed class Skeleton
{
    public string[] Names { get; }
    public int[] Parents { get; }                 // -1 for a root
    public BoneTransform[] BindLocal { get; }      // bind-pose local TRS per bone
    public Matrix4x4[] InverseBind { get; }        // inverse(bindWorld_i)
    public Matrix4x4[] BindWorld { get; }          // bindWorld_i (kept for helpers/rigging)

    public int Count => Names.Length;

    public Skeleton(string[] names, int[] parents, BoneTransform[] bindLocal)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(parents);
        ArgumentNullException.ThrowIfNull(bindLocal);
        if (names.Length != parents.Length || names.Length != bindLocal.Length)
            throw new ArgumentException("names, parents and bindLocal must have equal length.");

        Names = names;
        Parents = parents;
        BindLocal = bindLocal;
        BindWorld = new Matrix4x4[names.Length];
        InverseBind = new Matrix4x4[names.Length];

        for (int i = 0; i < names.Length; i++)
        {
            int p = parents[i];
            if (p >= i)
                throw new ArgumentException($"Bone {i} ('{names[i]}') has parent {p}: parents must precede children.");
            Matrix4x4 local = bindLocal[i].ToMatrix();
            BindWorld[i] = p < 0 ? local : local * BindWorld[p];
            if (!Matrix4x4.Invert(BindWorld[i], out InverseBind[i]))
                throw new ArgumentException($"Bind world of bone {i} ('{names[i]}') is not invertible.");
        }
    }

    public int IndexOf(string name)
    {
        for (int i = 0; i < Names.Length; i++)
            if (Names[i] == name) return i;
        return -1;
    }
}

/// <summary>
/// A pose: one local TRS per bone (the current animated state). Separate from the skeleton
/// so many poses share one skeleton. World and palette computations write into caller-owned
/// buffers so the render hot path allocates nothing.
/// </summary>
public sealed class Pose
{
    public BoneTransform[] Local { get; }
    public int Count => Local.Length;

    public Pose(int boneCount) => Local = new BoneTransform[boneCount];

    /// <summary>Reset every bone to the skeleton's bind-pose local transform.</summary>
    public void SetToBind(Skeleton s)
    {
        for (int i = 0; i < Local.Length; i++) Local[i] = s.BindLocal[i];
    }

    public void CopyFrom(Pose other) => Array.Copy(other.Local, Local, Local.Length);

    /// <summary>World transform per bone (parent chain). <paramref name="world"/> length ≥ Count.</summary>
    public void ComputeWorld(Skeleton s, Matrix4x4[] world)
    {
        for (int i = 0; i < Local.Length; i++)
        {
            int p = s.Parents[i];
            Matrix4x4 local = Local[i].ToMatrix();
            world[i] = p < 0 ? local : local * world[p];
        }
    }

    /// <summary>
    /// Skinning palette: <c>palette_i = InverseBind_i * world_i</c> (row-vector order).
    /// A mesh vertex at bind position <c>pos</c> (model space) skins to
    /// <c>Transform(pos, palette_i)</c>. At the bind pose the palette is the identity for
    /// every bone (InverseBind_i * inverse(InverseBind_i)). Upload to GL with transpose=GL_FALSE.
    /// </summary>
    public void ComputePalette(Skeleton s, Matrix4x4[] palette)
    {
        // Reuse the palette buffer as scratch for world transforms (parent is written
        // before any child reads it, so this is safe in one forward pass), then overwrite
        // each slot with InverseBind_i * world_i.
        Span<Matrix4x4> world = Local.Length <= 64
            ? stackalloc Matrix4x4[Local.Length]
            : new Matrix4x4[Local.Length];
        for (int i = 0; i < Local.Length; i++)
        {
            int p = s.Parents[i];
            Matrix4x4 local = Local[i].ToMatrix();
            world[i] = p < 0 ? local : local * world[p];
            palette[i] = s.InverseBind[i] * world[i];
        }
    }
}
