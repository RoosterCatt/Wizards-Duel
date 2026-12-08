using System;
using System.Numerics;
using ArcanaDuel.Render;
using ArcanaDuel.Render.Anim;
using Xunit;
using Xunit.Abstractions;

namespace ArcanaDuel.Render.Tests.Anim;

// Alias INSIDE the namespace so it outranks the enclosing ArcanaDuel.Render.Pose (sculpt kit).
using Pose = ArcanaDuel.Render.Anim.Pose;

/// <summary>
/// Numeric proofs for the skeleton/animation system (no GL). These are independent
/// re-derivations: palette round-trip from the bind pose, blend endpoints, event crossing,
/// two-bone IK reach, look-at aiming and spring behaviour.
/// </summary>
public sealed class AnimMathTests
{
    private readonly ITestOutputHelper _out;
    public AnimMathTests(ITestOutputHelper output) => _out = output;

    private static bool Approx(Matrix4x4 a, Matrix4x4 b, float eps)
    {
        return
            MathF.Abs(a.M11 - b.M11) < eps && MathF.Abs(a.M12 - b.M12) < eps && MathF.Abs(a.M13 - b.M13) < eps && MathF.Abs(a.M14 - b.M14) < eps &&
            MathF.Abs(a.M21 - b.M21) < eps && MathF.Abs(a.M22 - b.M22) < eps && MathF.Abs(a.M23 - b.M23) < eps && MathF.Abs(a.M24 - b.M24) < eps &&
            MathF.Abs(a.M31 - b.M31) < eps && MathF.Abs(a.M32 - b.M32) < eps && MathF.Abs(a.M33 - b.M33) < eps && MathF.Abs(a.M34 - b.M34) < eps &&
            MathF.Abs(a.M41 - b.M41) < eps && MathF.Abs(a.M42 - b.M42) < eps && MathF.Abs(a.M43 - b.M43) < eps && MathF.Abs(a.M44 - b.M44) < eps;
    }

    [Fact]
    public void BindPose_Palette_Is_Identity_RoundTrip()
    {
        Skeleton s = StickRig.BuildSkeleton();
        var pose = new Pose(s.Count);
        pose.SetToBind(s);
        var palette = new Matrix4x4[s.Count];
        pose.ComputePalette(s, palette);

        for (int i = 0; i < s.Count; i++)
            Assert.True(Approx(palette[i], Matrix4x4.Identity, 1e-4f),
                $"Bind-pose palette for bone {i} ('{s.Names[i]}') is not identity.");
        _out.WriteLine($"Bind palette identity for all {s.Count} bones (max err checked at 1e-4).");
    }

    [Fact]
    public void Blend_At_0_And_1_Equals_Inputs()
    {
        Skeleton s = StickRig.BuildSkeleton();
        var a = new Pose(s.Count); a.SetToBind(s);
        var b = new Pose(s.Count); b.SetToBind(s);
        // Make b meaningfully different: bend an arm and turn the head.
        b.Local[StickRig.LUpper].Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1.1f);
        b.Local[StickRig.Head].Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.8f);

        var dest = new Pose(s.Count);
        var pa = new Matrix4x4[s.Count];
        var pb = new Matrix4x4[s.Count];
        var pd = new Matrix4x4[s.Count];
        a.ComputePalette(s, pa);
        b.ComputePalette(s, pb);

        PoseBlend.Blend(a, b, 0f, dest);
        dest.ComputePalette(s, pd);
        for (int i = 0; i < s.Count; i++)
            Assert.True(Approx(pd[i], pa[i], 1e-4f), $"Blend w=0 differs from A at bone {i}.");

        PoseBlend.Blend(a, b, 1f, dest);
        dest.ComputePalette(s, pd);
        for (int i = 0; i < s.Count; i++)
            Assert.True(Approx(pd[i], pb[i], 1e-4f), $"Blend w=1 differs from B at bone {i}.");
        _out.WriteLine("Blend endpoints equal inputs (palette compare, robust to quaternion sign).");
    }

    [Fact]
    public void Layer_Mask_Applies_Overlay_To_Masked_Bones_Only()
    {
        Skeleton s = StickRig.BuildSkeleton();
        var baseP = new Pose(s.Count); baseP.SetToBind(s);
        var overlay = new Pose(s.Count); overlay.SetToBind(s);
        var rot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1.0f);
        overlay.Local[StickRig.LUpper].Rotation = rot;
        overlay.Local[StickRig.LThigh].Rotation = rot;

        var mask = new float[s.Count];
        mask[StickRig.LUpper] = 1f; // upper body only

        var dest = new Pose(s.Count);
        PoseBlend.Layer(baseP, overlay, mask, 1f, dest);

        Assert.True(Approx(dest.Local[StickRig.LUpper].Rotation.ToMat(), rot.ToMat(), 1e-4f), "Masked bone did not take the overlay.");
        Assert.True(Approx(dest.Local[StickRig.LThigh].Rotation.ToMat(), Quaternion.Identity.ToMat(), 1e-4f), "Unmasked bone was changed.");
        _out.WriteLine("Layer mask: overlay on masked bone, base on unmasked bone.");
    }

    [Fact]
    public void Event_Fires_Exactly_Once_When_Clock_Crosses_It()
    {
        int count = 0;
        var ev = new AnimEvents(duration: 2f, loop: false).At(0.5f, () => count++);

        ev.Advance(0.4f, 0.6f);   // crosses 0.5
        Assert.Equal(1, count);
        ev.Advance(0.6f, 0.9f);   // already past
        Assert.Equal(1, count);
        ev.Advance(0.0f, 0.49f);  // before it
        Assert.Equal(1, count);

        // Looping wrap fires the head of the next cycle exactly once.
        int c2 = 0;
        var loopEv = new AnimEvents(duration: 2f, loop: true).At(0.1f, () => c2++);
        loopEv.Advance(1.8f, 0.2f); // wrapped: (1.8,2] none, (0,0.2] -> 0.1 fires
        Assert.Equal(1, c2);
        _out.WriteLine("Event crossing fires once; re-advance past does not re-fire; loop wrap fires once.");
    }

    [Fact]
    public void TwoBoneIk_EndEffector_Reaches_Target_Within_Epsilon()
    {
        Vector3 root = new(0f, 1.5f, 0f);
        float l1 = 0.34f, l2 = 0.30f;
        Vector3 target = root + new Vector3(0.30f, -0.30f, 0.25f); // dist ~0.49 < reach 0.64
        Vector3 pole = root + new Vector3(0f, 0f, 2f);

        AnimHelpers.SolveTwoBoneIk(root, l1, l2, target, pole, out Vector3 mid, out Vector3 end);

        float reachErr = (end - target).Length();
        float upperErr = MathF.Abs((mid - root).Length() - l1);
        float foreErr = MathF.Abs((end - mid).Length() - l2);
        _out.WriteLine($"IK reach err {reachErr:E3}, upper len err {upperErr:E3}, fore len err {foreErr:E3}");
        Assert.True(reachErr < 1e-3f, $"IK did not reach target (err {reachErr}).");
        Assert.True(upperErr < 1e-3f, "Upper segment length not preserved.");
        Assert.True(foreErr < 1e-3f, "Fore segment length not preserved.");

        // Unreachable target: the limb straightens, end lands on the reach sphere (not the target).
        Vector3 far = root + new Vector3(2f, 0f, 0f);
        AnimHelpers.SolveTwoBoneIk(root, l1, l2, far, pole, out _, out Vector3 endFar);
        float straight = MathF.Abs((endFar - root).Length() - (l1 + l2));
        _out.WriteLine($"IK clamped straighten err {straight:E3}");
        Assert.True(straight < 2e-3f, "Clamped IK did not straighten to full reach.");
    }

    [Fact]
    public void PoseTwoBoneIk_Rig_Hand_Reaches_Target()
    {
        Skeleton s = StickRig.BuildSkeleton();
        var pose = new Pose(s.Count); pose.SetToBind(s);
        var world = new Matrix4x4[s.Count];
        pose.ComputeWorld(s, world);
        Vector3 shoulder = world[StickRig.LUpper].Translation;
        Vector3 target = shoulder + new Vector3(0.28f, -0.28f, 0.22f);
        Vector3 pole = shoulder + new Vector3(0f, 0f, 2f);

        AnimHelpers.PoseTwoBoneIk(s, pose, world, StickRig.LUpper, StickRig.LFore, StickRig.LHand, target, pole);

        Vector3 hand = world[StickRig.LHand].Translation;
        float err = (hand - target).Length();
        _out.WriteLine($"Rig hand reach err {err:E3} (hand {hand}, target {target})");
        Assert.True(err < 2e-3f, $"Posed hand did not reach target (err {err}).");
    }

    [Fact]
    public void FromTo_And_LookAt_Aim_Correctly()
    {
        var rng = new Random(7);
        for (int k = 0; k < 20; k++)
        {
            Vector3 from = RandomDir(rng), to = RandomDir(rng);
            Quaternion q = AnimHelpers.FromTo(from, to);
            Vector3 got = Vector3.Transform(from, q);
            Assert.True((got - to).Length() < 1e-4f, $"FromTo failed: {from}->{to} got {got}");
        }

        // Look-at: aim the head's +Y (antenna) axis at a world point; the head's world +Y
        // should then point from the head toward the target.
        Skeleton s = StickRig.BuildSkeleton();
        var pose = new Pose(s.Count); pose.SetToBind(s);
        var world = new Matrix4x4[s.Count];
        pose.ComputeWorld(s, world);
        Vector3 headPos = world[StickRig.Head].Translation;
        Vector3 target = headPos + new Vector3(1.2f, 0.4f, 0.8f);

        AnimHelpers.AimBoneAtPoint(s, pose, world, StickRig.Head, Vector3.UnitY, target);
        pose.ComputeWorld(s, world);
        Quaternion headRot = AnimHelpers.RotationOf(world[StickRig.Head]);
        Vector3 aimed = Vector3.Normalize(Vector3.Transform(Vector3.UnitY, headRot));
        Vector3 want = Vector3.Normalize(target - headPos);
        float dot = Vector3.Dot(aimed, want);
        _out.WriteLine($"Look-at aim dot {dot:F6} (1 = perfect)");
        Assert.True(dot > 0.9999f, $"Head did not aim at target (dot {dot}).");
    }

    [Fact]
    public void Spring_Overshoots_Then_Settles()
    {
        var spring = new Spring1(value: 0f, stiffness: 180f, damping: 6f); // underdamped
        const float dt = 1f / 120f, target = 1f;
        bool overshot = false;
        float maxVal = 0f;
        for (int i = 0; i < 600; i++)
        {
            float v = spring.Step(target, dt);
            maxVal = MathF.Max(maxVal, v);
            if (v > target + 1e-3f) overshot = true;
        }
        float settleErr = MathF.Abs(spring.Value - target);
        _out.WriteLine($"Spring overshoot peak {maxVal:F4}, settle err {settleErr:E3}, overshot={overshot}");
        Assert.True(overshot, "Underdamped spring did not overshoot the target.");
        Assert.True(settleErr < 1e-3f, $"Spring did not settle (err {settleErr}).");
    }

    [Fact]
    public void Clip_Samples_Keys_With_Easing_And_Clamps()
    {
        Skeleton s = StickRig.BuildSkeleton();
        var clip = new Clip("wave", loop: false);
        Quaternion q0 = Quaternion.Identity;
        Quaternion q1 = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1.4f);
        clip.Add(new BoneCurve(StickRig.LUpper, Channel.Rotation)
            .Key(0f, q0, Easing.EaseInOut)
            .Key(1f, q1, Easing.EaseInOut));

        var pose = new Pose(s.Count);

        clip.Sample(s, 0f, pose);
        Assert.True(Approx(pose.Local[StickRig.LUpper].Rotation.ToMat(), q0.ToMat(), 1e-4f), "t=0 not at first key.");

        clip.Sample(s, 1f, pose);
        Assert.True(Approx(pose.Local[StickRig.LUpper].Rotation.ToMat(), q1.ToMat(), 1e-4f), "t=1 not at last key.");

        clip.Sample(s, 5f, pose); // past end clamps to last key
        Assert.True(Approx(pose.Local[StickRig.LUpper].Rotation.ToMat(), q1.ToMat(), 1e-4f), "past end did not clamp.");

        // Midpoint lies between the two rotations (angle strictly between 0 and full).
        clip.Sample(s, 0.5f, pose);
        float angMid = AngleBetween(pose.Local[StickRig.LUpper].Rotation, q0);
        float angFull = AngleBetween(q1, q0);
        _out.WriteLine($"Clip mid angle {angMid:F3} of full {angFull:F3}");
        Assert.True(angMid > 0.05f && angMid < angFull - 0.05f, "Midpoint sample not between keys.");
    }

    [Fact]
    public void Rig_Weights_Sum_To_One_And_Indices_In_Range()
    {
        Skeleton s = StickRig.BuildSkeleton();
        Mesh m = StickRig.BuildMesh(s);
        foreach (var v in m.Vertices)
        {
            float sum = v.BoneWeights.X + v.BoneWeights.Y + v.BoneWeights.Z + v.BoneWeights.W;
            Assert.True(MathF.Abs(sum - 1f) < 1e-3f, $"Weights do not sum to 1 (got {sum}).");
            for (int k = 0; k < 4; k++)
            {
                int idx = (int)((v.BoneIndices >> (k * 8)) & 0xFF);
                Assert.True(idx >= 0 && idx < s.Count, $"Bone index {idx} out of range.");
            }
        }
        _out.WriteLine($"All {m.Vertices.Length} rig vertices: weights sum to 1, indices in [0,{s.Count}).");
    }

    private static Vector3 RandomDir(Random r)
    {
        Vector3 v;
        do { v = new Vector3((float)r.NextDouble() * 2 - 1, (float)r.NextDouble() * 2 - 1, (float)r.NextDouble() * 2 - 1); }
        while (v.LengthSquared() < 1e-3f);
        return Vector3.Normalize(v);
    }

    private static float AngleBetween(Quaternion a, Quaternion b)
    {
        float d = MathF.Abs(Quaternion.Dot(Quaternion.Normalize(a), Quaternion.Normalize(b)));
        d = MathF.Min(1f, d);
        return 2f * MathF.Acos(d);
    }
}

internal static class QuatMatExt
{
    public static Matrix4x4 ToMat(this Quaternion q) => Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(q));
}
