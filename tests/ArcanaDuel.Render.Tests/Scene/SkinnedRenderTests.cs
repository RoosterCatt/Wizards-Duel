using System;
using System.IO;
using System.Numerics;
using ArcanaDuel.Render.Anim;
using ArcanaDuel.Render.Frame;
using ArcanaDuel.Render.Gl;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Scene;
using ArcanaDuel.Render.Windowing;
using Xunit;
using Xunit.Abstractions;

namespace ArcanaDuel.Render.Tests.Scene;

// Alias INSIDE the namespace so it outranks the enclosing ArcanaDuel.Render.Pose (sculpt kit).
using Pose = ArcanaDuel.Render.Anim.Pose;

/// <summary>
/// Renders the skinned test rig through the real <see cref="FrameGraph"/> for each animation
/// feature (wave clip, two-bone IK reach, spring lag, look-at) and writes numbered PNGs. Each
/// frame must look rendered (not blank) and the GL debug layer must stay silent.
/// </summary>
public sealed class SkinnedRenderTests
{
    private const int W = 900, H = 1100;
    private readonly ITestOutputHelper _out;
    public SkinnedRenderTests(ITestOutputHelper output) => _out = output;

    private static string OutDir()
    {
        string dir = @"D:\My projects\Coding\ClaudeCode\Storage\Temp\claude\s\791621181329\scratchpad\trackc-w4a\renders";
        Directory.CreateDirectory(dir);
        return dir;
    }

    // Count pixels that differ clearly from the fog/clear background sampled at a corner.
    private static double NonBackgroundFraction(byte[] px)
    {
        int br = px[0], bg = px[1], bb = px[2];
        int hits = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            int d = Math.Abs(px[i] - br) + Math.Abs(px[i + 1] - bg) + Math.Abs(px[i + 2] - bb);
            if (d > 48) hits++;
        }
        return (double)hits / (px.Length / 4);
    }

    private static byte[] RenderPose(FrameGraph graph, SkinnedTestScene scene, Pose pose, string path, GlDebug debug)
    {
        pose.ComputePalette(scene.Skeleton, scene.Palette);
        graph.RenderFrame(scene);
        byte[] px = new byte[W * H * 4];
        graph.ReadFinalPixels(px);
        debug.ThrowIfProblem();
        PngWriter.WriteFile(path, px, W, H);
        return px;
    }

    [Fact]
    public void Wave_Clip_Six_Frames()
    {
        using var ctx = new GlContext(debug: true);
        using var debug = new GlDebug();
        using var graph = new FrameGraph(W, H);
        using var scene = new SkinnedTestScene(W, H);
        string dir = OutDir();

        // A clip that raises the right arm and waves the forearm.
        var clip = new Clip("wave", loop: false);
        clip.Add(new BoneCurve(StickRig.RUpper, Channel.Rotation)
            .Key(0f, Quaternion.Identity)
            .Key(0.5f, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -1.35f))   // raise (right arm is on -X; -Z lifts it)
            .Key(2.0f, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -1.35f)));
        clip.Add(new BoneCurve(StickRig.RFore, Channel.Rotation)
            .Key(0f, Quaternion.Identity)
            .Key(0.6f, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.7f))
            .Key(1.0f, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.7f))
            .Key(1.4f, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.7f))
            .Key(1.8f, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.7f)));

        var pose = new Pose(scene.Skeleton.Count);
        float[] times = { 0f, 0.4f, 0.8f, 1.2f, 1.6f, 2.0f };
        for (int i = 0; i < times.Length; i++)
        {
            clip.Sample(scene.Skeleton, times[i], pose);
            // Gentle spine sway for life.
            pose.Local[StickRig.Spine].Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, AnimHelpers.Sine(times[i], 0.5f, 0.08f));
            string p = Path.Combine(dir, $"wave_{i}.png");
            byte[] px = RenderPose(graph, scene, pose, p, debug);
            double frac = NonBackgroundFraction(px);
            _out.WriteLine($"wave_{i} t={times[i]:F1}  non-bg {frac:P1}  {p}");
            Assert.True(frac > 0.03, $"wave frame {i} looks blank ({frac:P2}).");
        }
        Assert.False(debug.HasProblem(), "GL debug problem during wave render.");
    }

    [Fact]
    public void Ik_Reach_Frames()
    {
        using var ctx = new GlContext(debug: true);
        using var debug = new GlDebug();
        using var graph = new FrameGraph(W, H);
        using var scene = new SkinnedTestScene(W, H);
        string dir = OutDir();

        var pose = new Pose(scene.Skeleton.Count);
        var world = new Matrix4x4[scene.Skeleton.Count];
        pose.SetToBind(scene.Skeleton);
        pose.ComputeWorld(scene.Skeleton, world);
        Vector3 shoulder = world[StickRig.LUpper].Translation;

        // Target sweeps an arc in front of the left shoulder (all within reach ~0.64).
        Vector3[] targets =
        {
            shoulder + new Vector3(0.10f, 0.45f, 0.25f),
            shoulder + new Vector3(0.30f, 0.30f, 0.35f),
            shoulder + new Vector3(0.45f, 0.00f, 0.35f),
            shoulder + new Vector3(0.35f, -0.35f, 0.30f),
            shoulder + new Vector3(0.05f, -0.50f, 0.25f),
        };
        Vector3 pole = shoulder + new Vector3(0.6f, 0f, 1.5f);

        for (int i = 0; i < targets.Length; i++)
        {
            pose.SetToBind(scene.Skeleton);
            AnimHelpers.PoseTwoBoneIk(scene.Skeleton, pose, world, StickRig.LUpper, StickRig.LFore, StickRig.LHand, targets[i], pole);
            float reach = (world[StickRig.LHand].Translation - targets[i]).Length();
            string p = Path.Combine(dir, $"ik_{i}.png");
            byte[] px = RenderPose(graph, scene, pose, p, debug);
            double frac = NonBackgroundFraction(px);
            _out.WriteLine($"ik_{i} reachErr {reach:E3}  non-bg {frac:P1}  {p}");
            Assert.True(reach < 2e-3f, $"IK frame {i} did not reach target (err {reach}).");
            Assert.True(frac > 0.03, $"ik frame {i} looks blank ({frac:P2}).");
        }
        Assert.False(debug.HasProblem(), "GL debug problem during IK render.");
    }

    [Fact]
    public void Spring_Lag_Frames()
    {
        using var ctx = new GlContext(debug: true);
        using var debug = new GlDebug();
        using var graph = new FrameGraph(W, H);
        using var scene = new SkinnedTestScene(W, H);
        string dir = OutDir();

        var pose = new Pose(scene.Skeleton.Count);
        var spring = new Spring1(value: 0f, stiffness: 90f, damping: 7f); // underdamped: lags then overshoots

        // Bob the whole figure vertically; the antenna lean springs toward the body's velocity,
        // so it lags the bob and overshoots when the body changes direction.
        const float dt = 1f / 240f;
        float t = 0f;
        float prevY = 0f;
        int frame = 0;
        float[] capture = { 0.00f, 0.18f, 0.32f, 0.46f, 0.62f, 0.90f };
        int ci = 0;

        while (ci < capture.Length)
        {
            float bob = 0.14f * MathF.Sin(MathF.Tau * 1.1f * t);
            float vel = (bob - prevY) / dt;
            prevY = bob;
            // Antenna lean target tracks the body's velocity (whip); scaled up so the lag reads.
            spring.Step(Math.Clamp(vel * 1.2f, -1.1f, 1.1f), dt);

            if (t + 1e-5f >= capture[ci])
            {
                pose.SetToBind(scene.Skeleton);
                pose.Local[StickRig.Root].Translation += new Vector3(0f, bob, 0f);
                // Antenna leans (hat bone rotates about X) by the sprung value — lags the bob.
                pose.Local[StickRig.Hat].Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, spring.Value);
                string p = Path.Combine(dir, $"spring_{frame}.png");
                byte[] px = RenderPose(graph, scene, pose, p, debug);
                double fracc = NonBackgroundFraction(px);
                _out.WriteLine($"spring_{frame} t={t:F2} bob={bob:+0.000;-0.000} lean={spring.Value:+0.000;-0.000}  non-bg {fracc:P1}  {p}");
                Assert.True(fracc > 0.03, $"spring frame {frame} looks blank ({fracc:P2}).");
                frame++; ci++;
            }
            t += dt;
        }
        Assert.False(debug.HasProblem(), "GL debug problem during spring render.");
    }

    [Fact]
    public void LookAt_Frames()
    {
        using var ctx = new GlContext(debug: true);
        using var debug = new GlDebug();
        using var graph = new FrameGraph(W, H);
        using var scene = new SkinnedTestScene(W, H);
        string dir = OutDir();

        var pose = new Pose(scene.Skeleton.Count);
        var world = new Matrix4x4[scene.Skeleton.Count];
        pose.SetToBind(scene.Skeleton);
        pose.ComputeWorld(scene.Skeleton, world);
        Vector3 headPos = world[StickRig.Head].Translation;

        // A point sweeps left-to-right in front of the face; the antenna (head +Y axis) tracks it.
        float[] xs = { -1.4f, -0.7f, 0f, 0.7f, 1.4f };
        for (int i = 0; i < xs.Length; i++)
        {
            pose.SetToBind(scene.Skeleton);
            pose.ComputeWorld(scene.Skeleton, world);
            Vector3 target = headPos + new Vector3(xs[i], 0.5f, 1.2f);
            AnimHelpers.AimBoneAtPoint(scene.Skeleton, pose, world, StickRig.Head, Vector3.UnitY, target);

            string p = Path.Combine(dir, $"lookat_{i}.png");
            byte[] px = RenderPose(graph, scene, pose, p, debug);

            // Verify the aim numerically too (dot of head +Y with the direction to target).
            pose.ComputeWorld(scene.Skeleton, world);
            Quaternion hr = AnimHelpers.RotationOf(world[StickRig.Head]);
            Vector3 aimed = Vector3.Normalize(Vector3.Transform(Vector3.UnitY, hr));
            float dot = Vector3.Dot(aimed, Vector3.Normalize(target - headPos));
            double frac = NonBackgroundFraction(px);
            _out.WriteLine($"lookat_{i} aimDot {dot:F5}  non-bg {frac:P1}  {p}");
            Assert.True(dot > 0.999f, $"lookat frame {i} head not aimed (dot {dot}).");
            Assert.True(frac > 0.03, $"lookat frame {i} looks blank ({frac:P2}).");
        }
        Assert.False(debug.HasProblem(), "GL debug problem during look-at render.");
    }
}
