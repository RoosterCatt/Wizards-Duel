using System;
using System.IO;
using ArcanaDuel.Render.Gl;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Scene;
using ArcanaDuel.Render.Windowing;
using Xunit;
using Xunit.Abstractions;

// GL contexts are thread-affine and the debug sink is process-global; run these serially.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ArcanaDuel.Render.Tests.Gl;

public sealed class TriangleTests
{
    private readonly ITestOutputHelper _out;

    public TriangleTests(ITestOutputHelper output) => _out = output;

    private static string OutDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "arcanaduel-trackc-w1");
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Context_Is_Gl45_Core()
    {
        using var ctx = new GlContext(debug: true);
        _out.WriteLine($"GL_VERSION  = {ctx.VersionString}");
        _out.WriteLine($"GL_RENDERER = {ctx.RendererString}");
        Assert.False(string.IsNullOrEmpty(ctx.VersionString));
        // Version string begins "4.5" or higher major.minor.
        string[] parts = ctx.VersionString.Split('.', ' ');
        int major = int.Parse(parts[0]);
        int minor = int.Parse(parts[1]);
        Assert.True(major > 4 || (major == 4 && minor >= 5), $"GL version too low: {ctx.VersionString}");
    }

    [Fact]
    public void Triangle_Renders_NonBlank_And_Debug_Silent()
    {
        const int w = 256, h = 256;
        using var ctx = new GlContext(debug: true);
        using var debug = new GlDebug();

        byte[] px = TriangleScene.RenderPixels(ctx, w, h, debug);

        // Centre pixel should be the interpolated triangle colour, not the clear colour.
        int ci = (h / 2 * w + w / 2) * 4;
        byte cr = px[ci], cg = px[ci + 1], cb = px[ci + 2];
        byte clearR = (byte)Math.Round(TriangleScene.ClearColor.X * 255);
        byte clearG = (byte)Math.Round(TriangleScene.ClearColor.Y * 255);
        byte clearB = (byte)Math.Round(TriangleScene.ClearColor.Z * 255);
        _out.WriteLine($"centre RGBA = ({cr},{cg},{cb}) clear = ({clearR},{clearG},{clearB})");

        int diff = Math.Abs(cr - clearR) + Math.Abs(cg - clearG) + Math.Abs(cb - clearB);
        Assert.True(diff > 30, $"Centre pixel too close to clear colour (diff={diff}); triangle may not have drawn.");

        // A corner pixel (very top-left) must still be the clear colour (outside the triangle).
        byte tr = px[0], tg = px[1], tb = px[2];
        _out.WriteLine($"top-left RGBA = ({tr},{tg},{tb})");
        Assert.True(Math.Abs(tr - clearR) + Math.Abs(tg - clearG) + Math.Abs(tb - clearB) <= 4,
            "Top-left corner should be the clear colour.");

        Assert.False(debug.HasProblem(), "GL debug recorded an error or high-severity message.");
    }

    [Fact]
    public void Png_RoundTrips()
    {
        const int w = 256, h = 256;
        using var ctx = new GlContext(debug: true);
        string path = Path.Combine(OutDir(), "triangle_roundtrip.png");

        byte[] rendered = TriangleScene.RenderToPng(ctx, w, h, path, null);
        Assert.True(File.Exists(path));

        byte[] fileBytes = File.ReadAllBytes(path);
        PngImage img = PngReader.Decode(fileBytes);

        Assert.Equal(w, img.Width);
        Assert.Equal(h, img.Height);

        // Every decoded pixel must equal what we rendered.
        Assert.Equal(rendered.Length, img.Pixels.Length);
        for (int i = 0; i < rendered.Length; i++)
            Assert.Equal(rendered[i], img.Pixels[i]);

        _out.WriteLine($"PNG round-trip OK: {path} ({fileBytes.Length} bytes)");
    }

    [Fact]
    public void Render_Is_Deterministic()
    {
        const int w = 256, h = 256;
        string a = Path.Combine(OutDir(), "triangle_a.png");
        string b = Path.Combine(OutDir(), "triangle_b.png");

        using (var ctx1 = new GlContext(debug: true))
            TriangleScene.RenderToPng(ctx1, w, h, a, null);
        using (var ctx2 = new GlContext(debug: true))
            TriangleScene.RenderToPng(ctx2, w, h, b, null);

        byte[] ba = File.ReadAllBytes(a);
        byte[] bb = File.ReadAllBytes(b);
        _out.WriteLine($"PNG A = {ba.Length} bytes, PNG B = {bb.Length} bytes");
        Assert.Equal(ba.Length, bb.Length);
        Assert.True(ba.AsSpan().SequenceEqual(bb), "Two renders of the same triangle are not byte-identical.");
    }

    [Fact]
    public void Allocation_Harness_Skeleton_Reports_Bytes()
    {
        const int w = 256, h = 256, frames = 100;
        using var ctx = new GlContext(debug: true);

        // Warm up (JIT, first GL allocations) outside the measurement.
        _ = TriangleScene.RenderPixels(ctx, w, h, null);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < frames; i++)
            _ = TriangleScene.RenderPixels(ctx, w, h, null);
        long after = GC.GetAllocatedBytesForCurrentThread();

        long total = after - before;
        _out.WriteLine($"Allocated over {frames} frames: {total} bytes ({total / frames} bytes/frame)");
        // M1: report only. The strict zero-garbage assertion arrives in M2.
        Assert.True(total >= 0);
    }
}
