using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using ArcanaDuel.Render.Frame;
using ArcanaDuel.Render.Gl;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Scene;
using ArcanaDuel.Render.Windowing;
using Xunit;
using Xunit.Abstractions;

namespace ArcanaDuel.Render.Tests.Frame;

/// <summary>
/// The Step-1 grade gate: a small deterministic scene of flat cards facing the key light at
/// known screen positions (grey/white/black references and four school colours) plus one mid
/// sphere, rendered through the real FrameGraph at 1440p and MEASURED from the output pixels.
/// Also writes the three Step-1 shots. Output folder: env ARCANADUEL_SHOTS_DIR, else %TEMP%.
/// </summary>
public sealed class GradeCheckTests
{
    private readonly ITestOutputHelper _out;
    public GradeCheckTests(ITestOutputHelper output) => _out = output;

    private static string ShotDir()
    {
        string? env = Environment.GetEnvironmentVariable("ARCANADUEL_SHOTS_DIR");
        string dir = string.IsNullOrWhiteSpace(env) ? Path.Combine(Path.GetTempPath(), "arcanaduel-trackc-w3b") : env;
        Directory.CreateDirectory(dir);
        return dir;
    }

    // ---------------------------------------------------------------- measurement helpers

    private static (float x, float y) ToScreen(in Camera cam, Vector3 world, int w, int h)
    {
        Vector4 clip = Vector4.Transform(new Vector4(world, 1f), cam.ViewProjection);
        float nx = clip.X / clip.W, ny = clip.Y / clip.W;
        return ((nx * 0.5f + 0.5f) * w, (1f - (ny * 0.5f + 0.5f)) * h);
    }

    /// <summary>Mean sRGB bytes over a (2r+1)^2 pixel rectangle centred on (cx, cy).</summary>
    private static Vector3 Sample(byte[] px, int w, int h, float cx, float cy, int r = 12)
    {
        int x0 = Math.Clamp((int)MathF.Round(cx) - r, 0, w - 1), x1 = Math.Clamp((int)MathF.Round(cx) + r, 0, w - 1);
        int y0 = Math.Clamp((int)MathF.Round(cy) - r, 0, h - 1), y1 = Math.Clamp((int)MathF.Round(cy) + r, 0, h - 1);
        double sr = 0, sg = 0, sb = 0; int n = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int i = (y * w + x) * 4;
                sr += px[i]; sg += px[i + 1]; sb += px[i + 2]; n++;
            }
        return new Vector3((float)(sr / n), (float)(sg / n), (float)(sb / n));
    }

    private static float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;
    private static float ToLinear(float byteVal) => MathF.Pow(byteVal / 255f, 2.2f);

    private static (float hue, float sat) HueSat(Vector3 rgb255)
    {
        float r = rgb255.X / 255f, g = rgb255.Y / 255f, b = rgb255.Z / 255f;
        float mx = MathF.Max(r, MathF.Max(g, b)), mn = MathF.Min(r, MathF.Min(g, b)), d = mx - mn;
        float hue = 0f;
        if (d > 1e-5f)
        {
            if (mx == r) hue = 60f * (((g - b) / d) % 6f);
            else if (mx == g) hue = 60f * ((b - r) / d + 2f);
            else hue = 60f * ((r - g) / d + 4f);
            if (hue < 0) hue += 360f;
        }
        return (hue, mx <= 1e-5f ? 0f : d / mx);
    }

    private static float HueDelta(float a, float b)
    {
        float d = MathF.Abs(a - b) % 360f;
        return d > 180f ? 360f - d : d;
    }

    /// <summary>
    /// Acne / stair-step detector for the E1 green sphere (centre (0.3, 0.9, 0.4), radius 0.9) in
    /// its lower-right interior quadrant, where the terminator runs. Smooth shading changes by
    /// at most ~2 luma per pixel there; a ragged self-shadow edge steps by 5-10. Counts pixels
    /// whose right or lower neighbour differs by more than 4 sRGB luma units. Measured on the
    /// old shader: 263 pixels (max step 10); clean: 0 (max step 2).
    /// </summary>
    private static int TerminatorStairSteps(byte[] px, int w, int h, in Camera cam)
    {
        var centre = new Vector3(0.3f, 0.9f, 0.4f);
        const float radius = 0.9f;
        var (cx, cy) = ToScreen(cam, centre, w, h);
        Vector3 fwd = Vector3.Normalize(cam.Target - cam.Eye);
        Vector3 right = Vector3.Normalize(Vector3.Cross(fwd, Vector3.UnitY));
        var (rx, ry) = ToScreen(cam, centre + right * radius, w, h);
        float rPx = MathF.Sqrt((rx - cx) * (rx - cx) + (ry - cy) * (ry - cy));
        float Y(int x, int y) { int i = (y * w + x) * 4; return 0.2126f * px[i] + 0.7152f * px[i + 1] + 0.0722f * px[i + 2]; }
        int count = 0;
        for (int y = (int)cy; y < (int)(cy + rPx); y++)
            for (int x = (int)cx; x < (int)(cx + rPx); x++)
            {
                float dx = x - cx, dy = y - cy;
                if (dx * dx + dy * dy > 0.85f * 0.85f * rPx * rPx) continue;   // stay inside the outline
                if (MathF.Abs(Y(x, y) - Y(x + 1, y)) > 4f || MathF.Abs(Y(x, y) - Y(x, y + 1)) > 4f) count++;
            }
        return count;
    }

    // ---------------------------------------------------------------- tests

    [Fact]
    public void GradeCheck_1440p_MeasuredPatchTable()
    {
        const int w = 2560, h = 1440;
        using var ctx = new GlContext(debug: true);
        using var debug = new GlDebug();
        using var graph = new FrameGraph(w, h);
        using var scene = new GradeCheckScene(w, h);
        graph.RenderFrame(scene);
        byte[] px = new byte[w * h * 4];
        graph.ReadFinalPixels(px);
        debug.ThrowIfProblem();
        string path = Path.Combine(ShotDir(), "step1_gradecheck_1440p.png");
        PngWriter.WriteFile(path, px, w, h);
        _out.WriteLine($"gradecheck: {path}");

        var measured = new Dictionary<string, Vector3>();
        _out.WriteLine("patch                              | sRGB R,G,B     | value %  | hue deg | sat | ref hue (albedo sRGB)");
        foreach (var p in scene.Patches)
        {
            var (sx, sy) = ToScreen(scene.Camera, p.Center, w, h);
            Vector3 m = Sample(px, w, h, sx, sy);
            measured[p.Name] = m;
            var (hue, sat) = HueSat(m);
            var refRgb = new Vector3(MathF.Pow(p.Albedo.X, 1f / 2.2f), MathF.Pow(p.Albedo.Y, 1f / 2.2f), MathF.Pow(p.Albedo.Z, 1f / 2.2f)) * 255f;
            var (rh, rs) = HueSat(refRgb);
            _out.WriteLine($"{p.Name,-34} | {m.X,5:F1},{m.Y,5:F1},{m.Z,5:F1} | {Luma(m) / 255f * 100f,6:F2}% | {hue,6:F1} | {sat,4:F2} | {rh,6:F1} (sat {rs:F2}) @px({sx:F0},{sy:F0})");
        }

        // Mid sphere: lit side vs shadow side.
        Vector3 litP = scene.SphereCenter + scene.LitNormal * scene.SphereRadius * 0.92f;
        Vector3 shP = scene.SphereCenter + scene.ShadowNormal * scene.SphereRadius * 0.92f;
        var (lx, ly) = ToScreen(scene.Camera, litP, w, h);
        var (hx, hy) = ToScreen(scene.Camera, shP, w, h);
        Vector3 lit = Sample(px, w, h, lx, ly, 6), sh = Sample(px, w, h, hx, hy, 4);
        float ratioSrgb = Luma(sh) / Luma(lit);
        float ratioLin = ToLinear(Luma(sh)) / ToLinear(Luma(lit));
        _out.WriteLine($"mid sphere lit    : {lit.X:F1},{lit.Y:F1},{lit.Z:F1}  value {Luma(lit) / 255f * 100f:F2}%  @px({lx:F0},{ly:F0})");
        _out.WriteLine($"mid sphere shadow : {sh.X:F1},{sh.Y:F1},{sh.Z:F1}  value {Luma(sh) / 255f * 100f:F2}%  @px({hx:F0},{hy:F0})");
        _out.WriteLine($"mid sphere shadow/lit ratio: {ratioSrgb * 100f:F1}% (sRGB value)   {ratioLin * 100f:F1}% (linear light)");

        // Fault 4: sphere cast-shadow penumbra width on the flat ground, 10%-90% along the line
        // through the shadow ellipse's far tip (perpendicular to the edge there).
        Vector3 L = Vector3.Normalize(scene.Settings.SunDirection);
        Vector3 shCentre = scene.SphereCenter - L * (scene.SphereCenter.Y / L.Y);
        shCentre.Y = 0f;
        Vector3 away = Vector3.Normalize(new Vector3(-L.X, 0f, -L.Z));
        Vector3 tip = shCentre + away * (scene.SphereRadius / L.Y);
        const int steps = 80; const float span = 0.4f;
        var prof = new float[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float u = -span + 2f * span * i / steps;          // u < 0 inside the shadow, u > 0 outside
            var (px0, py0) = ToScreen(scene.Camera, tip + away * u, w, h);
            prof[i] = Luma(Sample(px, w, h, px0, py0, 1));
        }
        float shadowLvl = prof[0], litLvl = prof[steps];
        float t10 = float.NaN, t90 = float.NaN;
        for (int i = 0; i < steps; i++)
        {
            float f0 = (prof[i] - shadowLvl) / (litLvl - shadowLvl), f1 = (prof[i + 1] - shadowLvl) / (litLvl - shadowLvl);
            float u0 = -span + 2f * span * i / steps, du = 2f * span / steps;
            if (float.IsNaN(t10) && f0 < 0.1f && f1 >= 0.1f) t10 = u0 + du * (0.1f - f0) / (f1 - f0);
            if (float.IsNaN(t90) && f0 < 0.9f && f1 >= 0.9f) t90 = u0 + du * (0.9f - f0) / (f1 - f0);
        }
        float penumbra = t90 - t10;
        _out.WriteLine($"cast-shadow penumbra (10%-90%) on the ground: {penumbra * 100f:F1} cm  (profile shadow {shadowLvl:F1} -> lit {litLvl:F1} sRGB luma)");

        // Fog: the same Fire-red albedo near the camera and ~15 m away must stay equally saturated.
        float satNear = HueSat(measured["Fire red NEAR (3.5 m from camera)"]).sat;
        float satFar = HueSat(measured["Fire red FAR (15 m from camera)"]).sat;
        _out.WriteLine($"fog: Fire red saturation near {satNear:F3} vs 15 m {satFar:F3}  (15 m keeps {satFar / satNear * 100f:F1}% of near)");

        // ---- gates (the art-direction targets) ----
        float black = Luma(measured["Black card (0.02)"]) / 255f * 100f;
        Assert.InRange(black, 3.5f, 6.5f);                                   // fault 1: deep blacks
        Assert.InRange(ratioSrgb * 100f, 28f, 38f);                          // shadow side ~30-35% of lit
        float grey = Luma(measured["18% grey card (0.18)"]) / 255f * 100f;
        Assert.InRange(grey, 35f, 50f);
        Assert.True(measured["White card (0.90)"].X < 254f, "White card clips.");

        // Fault 2: lit school colours keep their hue and are saturated.
        void Hue(string name, float hueLo, float hueHi, float minSat)
        {
            var (hue, sat) = HueSat(measured[name]);
            Assert.True(hue >= hueLo && hue <= hueHi, $"{name}: hue {hue:F1} outside [{hueLo},{hueHi}]");
            Assert.True(sat >= minSat, $"{name}: sat {sat:F2} below {minSat}");
        }
        Hue("Fire red (0.72,0.11,0.08)", 0f, 14f, 0.80f);
        Hue("Ice blue (0.34,0.52,0.82)", 195f, 225f, 0.18f);                 // pale blue per spec section 5
        Hue("Storm violet (0.42,0.18,0.62)", 270f, 300f, 0.45f);
        Hue("Life green (0.22,0.48,0.25)", 105f, 135f, 0.38f);

        Assert.True(satFar >= 0.9f * satNear, $"Fog bites at 15 m: sat {satFar:F3} vs near {satNear:F3}.");
        Assert.InRange(penumbra * 100f, 4f, 25f);                            // fault 4: soft, not a line, not mush
        Assert.False(debug.HasProblem(), "GL debug reported a problem during the grade check.");
    }

    [Fact]
    public void Step1_Shots_E1_Default_And_LowSkyCamera()
    {
        const int w = 2560, h = 1440;
        using var ctx = new GlContext(debug: true);
        using var debug = new GlDebug();
        using var graph = new FrameGraph(w, h);
        byte[] px = new byte[w * h * 4];
        int lowCamSteps = -1;
        foreach (var (low, file) in new[] { (false, "step1_scene_1440p.png"), (true, "step1_lowcam_sky_1440p.png") })
        {
            using var scene = new E1Scene(w, h, low);
            graph.RenderFrame(scene);
            graph.ReadFinalPixels(px);
            debug.ThrowIfProblem();
            string path = Path.Combine(ShotDir(), file);
            PngWriter.WriteFile(path, px, w, h);
            _out.WriteLine(path);
            if (low) lowCamSteps = TerminatorStairSteps(px, w, h, scene.Camera);
        }
        _out.WriteLine($"terminator stair-steps on the E1 green sphere (low camera, lower-right interior): {lowCamSteps} pixels with a >4 luma step to a neighbour");
        Assert.Equal(0, lowCamSteps);
        Assert.False(debug.HasProblem(), "GL debug reported a problem during the Step-1 shots.");
    }
}
