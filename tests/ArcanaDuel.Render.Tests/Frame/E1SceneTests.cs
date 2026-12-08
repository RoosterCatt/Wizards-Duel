using System;
using System.IO;
using ArcanaDuel.Render.Frame;
using ArcanaDuel.Render.Gl;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Scene;
using ArcanaDuel.Render.Windowing;
using Xunit;
using Xunit.Abstractions;

namespace ArcanaDuel.Render.Tests.Frame;

public sealed class E1SceneTests
{
    private readonly ITestOutputHelper _out;
    public E1SceneTests(ITestOutputHelper output) => _out = output;

    private static string OutDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "arcanaduel-trackc-w3b");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static bool LooksRendered(byte[] px)
    {
        // The pale-stone clear/fog is grey; count pixels that differ clearly from mid-grey,
        // i.e. the spheres, shadow and bright orb.
        int hits = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            int d = Math.Abs(px[i] - 140) + Math.Abs(px[i + 1] - 130) + Math.Abs(px[i + 2] - 120);
            if (d > 60) hits++;
        }
        return hits > (px.Length / 4) * 0.02;
    }

    private static byte[] RenderToPng(GlContext ctx, int w, int h, string path, GlDebug? debug, out double gpuMs)
    {
        _ = ctx;
        using var graph = new FrameGraph(w, h);
        using var scene = new E1Scene(w, h);
        graph.RenderFrame(scene);
        byte[] px = new byte[w * h * 4];
        graph.ReadFinalPixels(px);
        gpuMs = graph.LastGpuMilliseconds;
        debug?.ThrowIfProblem();
        PngWriter.WriteFile(path, px, w, h);
        return px;
    }

    [Fact]
    public void E1Scene_Renders_1440p_And_720p_DebugSilent()
    {
        using var ctx = new GlContext(debug: true);
        using var debug = new GlDebug();
        string dir = OutDir();

        string p1440 = Path.Combine(dir, "e1_scene_1440p.png");
        byte[] px1440 = RenderToPng(ctx, 2560, 1440, p1440, debug, out double ms1440);
        _out.WriteLine($"1440p: {p1440}  GPU {ms1440:F3} ms");
        Assert.True(LooksRendered(px1440), "1440p E1 scene looks blank.");

        string p720 = Path.Combine(dir, "e1_scene_720p.png");
        byte[] px720 = RenderToPng(ctx, 1280, 720, p720, debug, out double ms720);
        _out.WriteLine($"720p:  {p720}  GPU {ms720:F3} ms");
        Assert.True(LooksRendered(px720), "720p E1 scene looks blank.");

        Assert.True(ms1440 > 0, $"GPU timer returned non-positive ms ({ms1440}).");
        Assert.False(debug.HasProblem(), "GL debug reported a problem during E1 render.");
    }

    [Fact]
    public void E1Scene_1440p_Is_ByteIdentical_Twice()
    {
        const int w = 2560, h = 1440;
        string dir = OutDir();
        string a = Path.Combine(dir, "e1_scene_1440p_a.png");
        string b = Path.Combine(dir, "e1_scene_1440p_b.png");

        using (var ctx = new GlContext(debug: true))
            RenderToPng(ctx, w, h, a, null, out _);
        using (var ctx = new GlContext(debug: true))
            RenderToPng(ctx, w, h, b, null, out _);

        byte[] ba = File.ReadAllBytes(a);
        byte[] bb = File.ReadAllBytes(b);
        _out.WriteLine($"A = {ba.Length} bytes, B = {bb.Length} bytes");
        Assert.Equal(ba.Length, bb.Length);
        Assert.True(ba.AsSpan().SequenceEqual(bb), "Two E1 renders are not byte-identical.");
    }

    [Fact]
    public void E1Scene_300Frames_ZeroAllocation_Strict()
    {
        const int w = 1280, h = 720;
        const int warm = 100, measured = 200;

        using var ctx = new GlContext(debug: true);
        using var graph = new FrameGraph(w, h);
        using var scene = new E1Scene(w, h);
        byte[] dest = new byte[w * h * 4];

        // Warm up: JIT, driver first-use allocations, shader/program warmup.
        for (int i = 0; i < warm; i++)
        {
            graph.RenderFrame(scene);
            graph.ReadFinalPixels(dest);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < measured; i++)
        {
            graph.RenderFrame(scene);
            graph.ReadFinalPixels(dest);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        long total = after - before;
        double perFrame = (double)total / measured;
        _out.WriteLine($"Steady-state allocation over {measured} frames: {total} bytes ({perFrame:F2} bytes/frame)");
        _out.WriteLine($"Last GPU frame time: {graph.LastGpuMilliseconds:F3} ms");

        // Strict: no per-frame garbage. Allow only a tiny constant for measurement noise.
        Assert.True(total < 4096, $"Per-frame garbage detected: {total} bytes over {measured} frames ({perFrame:F2}/frame).");
    }
}
