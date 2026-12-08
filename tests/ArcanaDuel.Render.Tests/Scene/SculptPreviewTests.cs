using System;
using System.IO;
using ArcanaDuel.Render;
using ArcanaDuel.Render.Gl;
using ArcanaDuel.Render.Scene;
using ArcanaDuel.Render.Windowing;
using Xunit;
using Xunit.Abstractions;

namespace ArcanaDuel.Render.Tests.Scene;

public sealed class SculptPreviewTests
{
    private readonly ITestOutputHelper _out;
    public SculptPreviewTests(ITestOutputHelper output) => _out = output;

    private static string OutDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "arcanaduel-trackc-w1");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static bool LooksRendered(byte[] px, (byte r, byte g, byte b) clear)
    {
        // At least 2% of pixels differ meaningfully from the clear colour.
        int hits = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            int d = Math.Abs(px[i] - clear.r) + Math.Abs(px[i + 1] - clear.g) + Math.Abs(px[i + 2] - clear.b);
            if (d > 24) hits++;
        }
        return hits > px.Length / 4 * 0.02;
    }

    [Fact]
    public void Block1_Previews_Render()
    {
        const int w = 1280, h = 720;
        var clear = ((byte)Math.Round(SculptPreviewScene.ClearColor.X * 255),
                     (byte)Math.Round(SculptPreviewScene.ClearColor.Y * 255),
                     (byte)Math.Round(SculptPreviewScene.ClearColor.Z * 255));
        string dir = OutDir();

        using var ctx = new GlContext(debug: true);
        using var debug = new GlDebug();

        (SculptNode node, DetailSettings detail, string file)[] singles =
        {
            (SculptPreviewScene.Sphere(), DetailSettings.Fine, "sculpt_sphere.png"),
            (SculptPreviewScene.TwoColorUnion(), DetailSettings.Fine, "sculpt_union.png"),
            (SculptPreviewScene.TestFigure(), DetailSettings.Coarse, "sculpt_figure.png"),
        };

        foreach (var (node, detail, file) in singles)
        {
            string path = Path.Combine(dir, file);
            byte[] px = SculptPreviewScene.RenderSculptToPng(ctx, node, detail, w, h, path, 0f, debug);
            _out.WriteLine($"{file}: {path}");
            Assert.True(LooksRendered(px, clear), $"{file} looks blank.");
        }

        // Turntable: 4 angles of the figure.
        for (int i = 0; i < 4; i++)
        {
            float yaw = i * 90f;
            string path = Path.Combine(dir, $"sculpt_figure_turn{i}.png");
            byte[] px = SculptPreviewScene.RenderSculptToPng(
                ctx, SculptPreviewScene.TestFigure(), DetailSettings.Coarse, w, h, path, yaw, debug);
            _out.WriteLine($"turn{i} ({yaw} deg): {path}");
            Assert.True(LooksRendered(px, clear), $"turn{i} looks blank.");
        }

        Assert.False(debug.HasProblem(), "GL debug reported a problem during preview render.");
    }

    [Fact]
    public void Block2_ShadowedFigure_Renders()
    {
        const int w = 1280, h = 720;
        var clear = ((byte)Math.Round(SculptPreviewScene.ClearColor.X * 255),
                     (byte)Math.Round(SculptPreviewScene.ClearColor.Y * 255),
                     (byte)Math.Round(SculptPreviewScene.ClearColor.Z * 255));
        string path = Path.Combine(OutDir(), "sculpt_figure_shadow.png");

        using var ctx = new GlContext(debug: true);
        using var debug = new GlDebug();

        byte[] px = SculptPreviewScene.RenderShadowedToPng(
            ctx, SculptPreviewScene.TestFigure(), DetailSettings.Coarse, w, h, path, debug);

        _out.WriteLine($"shadowed figure: {path}");
        Assert.True(LooksRendered(px, clear), "shadowed figure looks blank.");
        Assert.False(debug.HasProblem(), "GL debug reported a problem during shadowed render.");
    }
}
