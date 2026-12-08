using System;
using System.Numerics;
using ArcanaDuel.Render.Gl;
using ArcanaDuel.Render.Scene;

namespace ArcanaDuel.Render.Frame;

/// <summary>
/// The E1 frame graph (spec 2.3). Creates every GL object once and reuses it, so the
/// per-frame path allocates nothing. Pass order:
///   shadow map (sun) -> HDR scene (RGBA16F, 4x MSAA, painterly lit) -> resolve ->
///   bloom (bright-pass + two-level down/up blur) -> composite (tone map + colour grade +
///   vignette) -> FXAA (native res) -> UI pass (named no-op hook).
/// GPU frame time is measured with a timer query around the whole frame.
/// </summary>
public sealed unsafe class FrameGraph : IDisposable
{
    public int Width { get; }
    public int Height { get; }

    // Tunables (fixed for determinism; spec look).
    public float BloomThreshold { get; init; } = 1.0f;
    public float BloomKnee { get; init; } = 0.5f;
    public float BloomIntensity { get; init; } = 0.9f;
    public float Exposure { get; init; } = 0.72f;
    public Vector3 GradeGain { get; init; } = new(1.03f, 1.0f, 0.96f); // faint warm grade
    public float Vignette { get; init; } = 0.45f;

    private readonly PainterlyProgram _painterly;
    private readonly ShadowMap _shadow;
    private readonly HdrFramebuffer _hdr;
    private readonly FullscreenTriangle _fs;
    private readonly Sky _sky;

    private readonly BrightPassProgram _brightPass;
    private readonly BlurProgram _blur;
    private readonly CompositeProgram _composite;
    private readonly FxaaProgram _fxaa;

    private readonly PostTarget _bright;   // half res
    private readonly PostTarget _blurTmp0; // half res
    private readonly PostTarget _bloom0;   // half res (blurred)
    private readonly PostTarget _blurTmp1; // quarter res
    private readonly PostTarget _bloom1;   // quarter res (blurred)
    private readonly PostTarget _compositeLdr; // full res RGBA8
    private readonly PostTarget _final;    // full res RGBA8 (read back)

    private readonly GpuTimer _timer;

    // Persistent readback scratch (bottom-up) and flipped output.
    private readonly byte[] _readScratch;

    private bool _disposed;

    public double LastGpuMilliseconds { get; private set; }

    public FrameGraph(int width, int height, int samples = 4)
    {
        if (width <= 0 || height <= 0) throw new ArgumentException("Size must be positive.");
        Width = width;
        Height = height;

        int halfW = Math.Max(1, width / 2), halfH = Math.Max(1, height / 2);
        int quartW = Math.Max(1, halfW / 2), quartH = Math.Max(1, halfH / 2);

        _painterly = new PainterlyProgram();
        _shadow = new ShadowMap(4096);
        _hdr = new HdrFramebuffer(width, height, samples);
        _fs = new FullscreenTriangle();
        _sky = new Sky();

        _brightPass = new BrightPassProgram();
        _blur = new BlurProgram();
        _composite = new CompositeProgram();
        _fxaa = new FxaaProgram();

        _bright = new PostTarget(halfW, halfH, Gl.Gl.RGBA16F);
        _blurTmp0 = new PostTarget(halfW, halfH, Gl.Gl.RGBA16F);
        _bloom0 = new PostTarget(halfW, halfH, Gl.Gl.RGBA16F);
        _blurTmp1 = new PostTarget(quartW, quartH, Gl.Gl.RGBA16F);
        _bloom1 = new PostTarget(quartW, quartH, Gl.Gl.RGBA16F);
        _compositeLdr = new PostTarget(width, height, Gl.Gl.RGBA8);
        _final = new PostTarget(width, height, Gl.Gl.RGBA8);

        _timer = new GpuTimer();
        _readScratch = new byte[width * height * 4];
    }

    /// <summary>Render one frame of the scene through the whole pass chain. Allocates nothing.</summary>
    public void RenderFrame(IFrameScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _timer.Begin();

        Camera camera = scene.Camera;
        PainterlySettings settings = scene.Settings;
        Matrix4x4 lightVp = scene.LightViewProj;

        // ---- 1. Sun shadow depth pass. ----
        _shadow.Begin();
        Gl.Gl.glEnable(Gl.Gl.DEPTH_TEST);
        Gl.Gl.glDepthFunc(Gl.Gl.LEQUAL);
        Gl.Gl.glEnable(Gl.Gl.CULL_FACE);
        Gl.Gl.glCullFace(Gl.Gl.BACK);
        Gl.Gl.glFrontFace(Gl.Gl.CCW);
        _painterly.Use();
        _painterly.SetHdrOutput(true);
        scene.DrawDepth(_painterly);
        _shadow.End();

        // ---- 2. HDR scene pass (RGBA16F, 4x MSAA): painted sky, then painterly lit + point lights. ----
        _hdr.Bind();
        Gl.Gl.glClearColor(settings.FogColor.X, settings.FogColor.Y, settings.FogColor.Z, 1f);
        Gl.Gl.glClear(Gl.Gl.COLOR_BUFFER_BIT | Gl.Gl.DEPTH_BUFFER_BIT);

        // Painted sky behind everything: no depth test (so it writes no depth), no cull.
        Gl.Gl.glDisable(Gl.Gl.DEPTH_TEST);
        Gl.Gl.glDisable(Gl.Gl.CULL_FACE);
        Matrix4x4.Invert(camera.ViewProjection, out Matrix4x4 invVp);
        _sky.Draw(_fs, invVp, camera, settings);

        // Opaque geometry writes over the sky where it is in front.
        Gl.Gl.glEnable(Gl.Gl.DEPTH_TEST);

        _painterly.Use();
        _painterly.SetHdrOutput(true);
        _painterly.SetFrame(camera, settings);
        _shadow.BindForReading(0);
        _painterly.SetShadowAndFog(lightVp, _shadow.TexelSize, enabled: true, unit: 0, settings);
        _painterly.SetPointLights(scene.PointLightPositions, scene.PointLightColors);
        scene.DrawOpaque(_painterly);

        // ---- 3. Resolve MSAA -> single-sample RGBA16F. ----
        _hdr.Resolve();

        // Post passes are fullscreen; no depth, no culling.
        Gl.Gl.glDisable(Gl.Gl.DEPTH_TEST);
        Gl.Gl.glDisable(Gl.Gl.CULL_FACE);

        // ---- 4. Bloom: bright-pass -> level-0 blur (half) -> level-1 blur (quarter). ----
        _bright.Bind();
        _hdr.BindResolvedTexture(0);
        _brightPass.Use(0, BloomThreshold, BloomKnee);
        _fs.Draw();

        // Level 0 (half res): separable blur bright -> bloom0.
        Blur(_bright, _blurTmp0, _bloom0);
        // Level 1 (quarter res): blur bloom0 down into bloom1 (bilinear downsample folded in).
        Blur(_bloom0, _blurTmp1, _bloom1);

        // ---- 5. Composite: scene + bloom, tone map, grade, vignette -> LDR. ----
        _compositeLdr.Bind();
        _hdr.BindResolvedTexture(0);
        _bloom0.BindTexture(1);
        _bloom1.BindTexture(2);
        _composite.Use(0, 1, 2, BloomIntensity, Exposure, GradeGain, Vignette);
        _fs.Draw();

        // ---- 6. FXAA on the LDR composite, at native resolution. ----
        _final.Bind();
        _compositeLdr.BindTexture(0);
        _fxaa.Use(0, 1f / Width, 1f / Height);
        _fs.Draw();

        // ---- 7. UI pass: named no-op hook. Worker 3 fills this (sharp, native-res, after tone map). ----
        UiPass();

        _timer.End();
        LastGpuMilliseconds = _timer.ResolveMilliseconds();
    }

    /// <summary>
    /// UI pass stage. NAMED NO-OP: intentionally empty. Worker 3 draws the screen-space UI
    /// here (textured quads / nine-patch / text-from-atlas), sharp at native resolution,
    /// into <see cref="_final"/> after tone mapping.
    /// </summary>
    private static void UiPass()
    {
        // Deliberately empty — the UI batch is not part of E1.
    }

    /// <summary>Separable Gaussian: horizontal src -> tmp, vertical tmp -> dst.</summary>
    private void Blur(PostTarget src, PostTarget tmp, PostTarget dst)
    {
        tmp.Bind();
        src.BindTexture(0);
        _blur.Use(0, 1f / tmp.Width, 0f);
        _fs.Draw();

        dst.Bind();
        tmp.BindTexture(0);
        _blur.Use(0, 0f, 1f / dst.Height);
        _fs.Draw();
    }

    /// <summary>Read the final 8-bit frame as top-down RGBA8 into <paramref name="dest"/>.</summary>
    public void ReadFinalPixels(byte[] dest)
    {
        int needed = Width * Height * 4;
        if (dest.Length < needed)
            throw new ArgumentException($"Destination needs {needed} bytes, got {dest.Length}.");
        _final.ReadPixelsBottomUp(_readScratch);
        int rowBytes = Width * 4;
        for (int y = 0; y < Height; y++)
        {
            int src = (Height - 1 - y) * rowBytes;
            Array.Copy(_readScratch, src, dest, y * rowBytes, rowBytes);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Dispose();
        _final.Dispose();
        _compositeLdr.Dispose();
        _bloom1.Dispose();
        _blurTmp1.Dispose();
        _bloom0.Dispose();
        _blurTmp0.Dispose();
        _bright.Dispose();
        _fxaa.Dispose();
        _composite.Dispose();
        _blur.Dispose();
        _brightPass.Dispose();
        _sky.Dispose();
        _fs.Dispose();
        _hdr.Dispose();
        _shadow.Dispose();
        _painterly.Dispose();
    }
}
