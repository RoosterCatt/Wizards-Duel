using System;
using System.Collections.Generic;
using System.Numerics;

namespace ArcanaDuel.Render.Anim;

/// <summary>
/// A small posable test rig (spec 2.7 proof): a stick-figure skeleton (root/spine/head/hat,
/// two arms with upper+fore+hand, two legs with thigh+shin+foot) and a capsule mesh skinned
/// to it by distance falloff. Not a shipping character — it exists to prove skinning,
/// clips, blending, IK, look-at and springs render correctly through the real pipeline.
/// </summary>
public static class StickRig
{
    // Bone indices (parents must precede children).
    public const int Root = 0, Spine = 1, Head = 2, Hat = 3;
    public const int LUpper = 4, LFore = 5, LHand = 6;
    public const int RUpper = 7, RFore = 8, RHand = 9;
    public const int LThigh = 10, LShin = 11, LFoot = 12;
    public const int RThigh = 13, RShin = 14, RFoot = 15;
    public const int BoneCount = 16;

    // Bind-pose WORLD joint positions (all bind rotations identity, so a bone's local
    // translation is simply its world offset from its parent).
    private static readonly Vector3[] WorldPos =
    {
        new(0f, 1.00f, 0f),    // Root (pelvis)
        new(0f, 1.45f, 0f),    // Spine (chest)
        new(0f, 1.78f, 0f),    // Head
        new(0f, 2.18f, 0f),    // Hat / antenna tip
        new(0.26f, 1.52f, 0f), new(0.60f, 1.52f, 0f), new(0.90f, 1.52f, 0f), // L arm
        new(-0.26f, 1.52f, 0f), new(-0.60f, 1.52f, 0f), new(-0.90f, 1.52f, 0f), // R arm
        new(0.15f, 0.92f, 0f), new(0.15f, 0.50f, 0f), new(0.15f, 0.08f, 0f), // L leg
        new(-0.15f, 0.92f, 0f), new(-0.15f, 0.50f, 0f), new(-0.15f, 0.08f, 0f), // R leg
    };

    private static readonly int[] Parents =
    {
        -1, Root, Spine, Head,
        Spine, LUpper, LFore,
        Spine, RUpper, RFore,
        Root, LThigh, LShin,
        Root, RThigh, RShin,
    };

    private static readonly string[] Names =
    {
        "root", "spine", "head", "hat",
        "l_upper", "l_fore", "l_hand",
        "r_upper", "r_fore", "r_hand",
        "l_thigh", "l_shin", "l_foot",
        "r_thigh", "r_shin", "r_foot",
    };

    public static Skeleton BuildSkeleton()
    {
        var bind = new BoneTransform[BoneCount];
        for (int i = 0; i < BoneCount; i++)
        {
            int p = Parents[i];
            Vector3 localT = p < 0 ? WorldPos[i] : WorldPos[i] - WorldPos[p];
            bind[i] = new BoneTransform { Translation = localT, Rotation = Quaternion.Identity, Scale = Vector3.One };
        }
        return new Skeleton(Names, Parents, bind);
    }

    /// <summary>
    /// Skinned capsule mesh for the rig. Each capsule spans a (boneA -> boneB) segment; every
    /// vertex is weighted to the bones whose segments are nearest, blended along each segment
    /// so the skin bends smoothly across joints instead of tearing.
    /// </summary>
    public static Mesh BuildMesh(Skeleton s)
    {
        // Capsule segments: (boneA, boneB, radius, colour). Driven by boneA at the A end and
        // boneB at the B end. A == B makes a sphere (the head ball).
        var skin = new Vector4(0.86f, 0.70f, 0.52f, 1f);     // warm skin
        var robe = new Vector4(0.30f, 0.42f, 0.74f, 1f);     // blue robe
        var limb = new Vector4(0.44f, 0.52f, 0.80f, 1f);     // lighter blue sleeves/legs
        var hand = new Vector4(0.86f, 0.70f, 0.52f, 1f);
        var antenna = new Vector4(0.95f, 0.78f, 0.25f, 1f);  // bright gold tip

        var segs = new (int a, int b, float r, Vector4 col)[]
        {
            (Root, Spine, 0.26f, robe),       // torso
            (Spine, Head, 0.14f, skin),       // neck
            (Head, Head, 0.26f, skin),        // head ball (sphere)
            (Head, Hat, 0.05f, antenna),      // antenna
            (LUpper, LFore, 0.11f, limb), (LFore, LHand, 0.09f, limb), (LHand, LHand, 0.11f, hand),
            (RUpper, RFore, 0.11f, limb), (RFore, RHand, 0.09f, limb), (RHand, RHand, 0.11f, hand),
            (LThigh, LShin, 0.13f, limb), (LShin, LFoot, 0.11f, limb), (LFoot, LFoot, 0.12f, limb),
            (RThigh, RShin, 0.13f, limb), (RShin, RFoot, 0.11f, limb), (RFoot, RFoot, 0.12f, limb),
        };

        var verts = new List<MeshVertex>();
        var indices = new List<uint>();
        // Remember each vertex's position so we can weight after all geometry is built.
        foreach (var seg in segs)
            AddCapsule(WorldPos[seg.a], WorldPos[seg.b], seg.r, seg.col, verts, indices);

        // Weight every vertex to the bones of the nearest segments (distance falloff).
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        for (int i = 0; i < verts.Count; i++)
        {
            MeshVertex v = verts[i];
            WeightVertex(v.Position, segs, out uint boneIdx, out Vector4 boneW);
            v.BoneIndices = boneIdx;
            v.BoneWeights = boneW;
            verts[i] = v;
            min = Vector3.Min(min, v.Position);
            max = Vector3.Max(max, v.Position);
        }

        return new Mesh
        {
            Vertices = verts.ToArray(),
            Indices = indices.ToArray(),
            Name = "stick_rig",
            BoundsMin = min,
            BoundsMax = max,
        };
    }

    private const int LongSteps = 18;
    private const int LatSteps = 6;

    private static void AddCapsule(Vector3 a, Vector3 b, float radius, Vector4 color,
        List<MeshVertex> verts, List<uint> indices)
    {
        Vector3 axis = b - a;
        float len = axis.Length();
        float half = len * 0.5f;
        Vector3 ax = len > 1e-6f ? axis / len : Vector3.UnitY;
        Vector3 center = (a + b) * 0.5f;

        // Orthonormal frame around the axis.
        Vector3 helper = MathF.Abs(ax.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 u = Vector3.Normalize(Vector3.Cross(helper, ax));
        Vector3 w = Vector3.Cross(ax, u);

        uint baseIndex = (uint)verts.Count;

        // Rings from bottom pole to top pole; the two equator rings (offset -/+half) form the cylinder.
        int ringCount = 2 * (LatSteps + 1);
        for (int ring = 0; ring < ringCount; ring++)
        {
            bool bottom = ring <= LatSteps;
            int k = bottom ? ring : ring - (LatSteps + 1);
            float phi = bottom
                ? -MathF.PI / 2f + (k / (float)LatSteps) * (MathF.PI / 2f)   // -90°..0°
                : (k / (float)LatSteps) * (MathF.PI / 2f);                    // 0°..90°
            Vector3 offset = bottom ? -ax * half : ax * half;

            float cosP = MathF.Cos(phi), sinP = MathF.Sin(phi);
            for (int j = 0; j <= LongSteps; j++)
            {
                float theta = (j / (float)LongSteps) * MathF.Tau;
                Vector3 dir = cosP * MathF.Cos(theta) * u + sinP * ax + cosP * MathF.Sin(theta) * w;
                verts.Add(new MeshVertex
                {
                    Position = center + offset + radius * dir,
                    Normal = Vector3.Normalize(dir),
                    Color = color,
                    Occlusion = 1f,
                    Uv = Vector2.Zero,
                    BoneIndices = 0,
                    BoneWeights = new Vector4(1, 0, 0, 0),
                });
            }
        }

        int stride = LongSteps + 1;
        for (int ring = 0; ring < ringCount - 1; ring++)
        {
            for (int j = 0; j < LongSteps; j++)
            {
                uint r0 = baseIndex + (uint)(ring * stride + j);
                uint r1 = baseIndex + (uint)((ring + 1) * stride + j);
                // Outward-facing CCW winding (front faces toward the camera, so the lit pass
                // with cull BACK keeps them and the inverted-hull outline sits behind).
                indices.Add(r0); indices.Add(r0 + 1); indices.Add(r1);
                indices.Add(r0 + 1); indices.Add(r1 + 1); indices.Add(r1);
            }
        }
    }

    /// <summary>Distance-falloff skin weights for one vertex against all segments.</summary>
    private static void WeightVertex(Vector3 p, (int a, int b, float r, Vector4 col)[] segs,
        out uint boneIndices, out Vector4 boneWeights)
    {
        Span<float> accum = stackalloc float[BoneCount];
        accum.Clear();
        const float soft = 0.02f; // falloff width ~ limb radius squared; blends across joints

        foreach (var seg in segs)
        {
            Vector3 a = WorldPos[seg.a], b = WorldPos[seg.b];
            Vector3 ab = b - a;
            float abLen2 = ab.LengthSquared();
            float t = abLen2 > 1e-8f ? Math.Clamp(Vector3.Dot(p - a, ab) / abLen2, 0f, 1f) : 0f;
            Vector3 closest = a + t * ab;
            float dist2 = (p - closest).LengthSquared();
            float fall = 1f / (dist2 + soft);
            accum[seg.a] += fall * (1f - t);
            accum[seg.b] += fall * t;
        }

        // Top 4 bones.
        Span<int> top = stackalloc int[4] { -1, -1, -1, -1 };
        Span<float> topW = stackalloc float[4];
        for (int bone = 0; bone < BoneCount; bone++)
        {
            float wv = accum[bone];
            if (wv <= 0f) continue;
            for (int k = 0; k < 4; k++)
            {
                if (wv > topW[k])
                {
                    for (int m = 3; m > k; m--) { topW[m] = topW[m - 1]; top[m] = top[m - 1]; }
                    topW[k] = wv; top[k] = bone;
                    break;
                }
            }
        }

        float sum = topW[0] + topW[1] + topW[2] + topW[3];
        if (sum <= 0f) { top[0] = 0; topW[0] = 1f; sum = 1f; }

        uint idx = 0;
        var weights = Vector4.Zero;
        for (int k = 0; k < 4; k++)
        {
            int bone = top[k] < 0 ? 0 : top[k];
            idx |= (uint)(bone & 0xFF) << (k * 8);
            float wnorm = topW[k] / sum;
            switch (k) { case 0: weights.X = wnorm; break; case 1: weights.Y = wnorm; break; case 2: weights.Z = wnorm; break; default: weights.W = wnorm; break; }
        }
        boneIndices = idx;
        boneWeights = weights;
    }
}
