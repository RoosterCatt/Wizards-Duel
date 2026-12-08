using System;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Frame;

/// <summary>
/// The HDR scene target (spec 2.3): an RGBA16F colour + 24-bit depth renderbuffer at
/// 4x MSAA, plus a single-sample RGBA16F resolve texture the post chain samples.
/// Render into <see cref="Bind"/>, then call <see cref="Resolve"/> to blit the
/// multisample colour down to the resolve texture.
/// </summary>
public sealed unsafe class HdrFramebuffer : IDisposable
{
    public int Width { get; }
    public int Height { get; }
    public int Samples { get; }

    private uint _msFbo;
    private uint _msColorRbo;
    private uint _msDepthRbo;

    private uint _resolveFbo;
    private uint _resolveTex;
    private bool _disposed;

    /// <summary>GL texture id of the single-sample resolved colour (RGBA16F).</summary>
    public uint ResolveTexture => _resolveTex;

    public HdrFramebuffer(int width, int height, int samples = 4)
    {
        if (width <= 0 || height <= 0) throw new ArgumentException("Size must be positive.");
        if (samples < 1) throw new ArgumentException("Samples must be >= 1.");
        Width = width;
        Height = height;
        Samples = samples;

        // --- Multisample scene FBO: RGBA16F colour + depth24, both renderbuffers. ---
        uint fbo, crbo, drbo;
        Gl.Gl.glGenFramebuffers(1, &fbo);
        Gl.Gl.glGenRenderbuffers(1, &crbo);
        Gl.Gl.glGenRenderbuffers(1, &drbo);
        _msFbo = fbo; _msColorRbo = crbo; _msDepthRbo = drbo;

        Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, _msFbo);

        Gl.Gl.glBindRenderbuffer(Gl.Gl.RENDERBUFFER, _msColorRbo);
        Gl.Gl.glRenderbufferStorageMultisample(Gl.Gl.RENDERBUFFER, samples, Gl.Gl.RGBA16F, width, height);
        Gl.Gl.glFramebufferRenderbuffer(Gl.Gl.FRAMEBUFFER, Gl.Gl.COLOR_ATTACHMENT0, Gl.Gl.RENDERBUFFER, _msColorRbo);

        Gl.Gl.glBindRenderbuffer(Gl.Gl.RENDERBUFFER, _msDepthRbo);
        Gl.Gl.glRenderbufferStorageMultisample(Gl.Gl.RENDERBUFFER, samples, Gl.Gl.DEPTH_COMPONENT24, width, height);
        Gl.Gl.glFramebufferRenderbuffer(Gl.Gl.FRAMEBUFFER, Gl.Gl.DEPTH_ATTACHMENT, Gl.Gl.RENDERBUFFER, _msDepthRbo);

        uint status = Gl.Gl.glCheckFramebufferStatus(Gl.Gl.FRAMEBUFFER);
        if (status != Gl.Gl.FRAMEBUFFER_COMPLETE)
        {
            Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, 0);
            throw new InvalidOperationException($"HDR MSAA framebuffer incomplete: 0x{status:X}.");
        }

        // --- Single-sample resolve FBO: RGBA16F texture (sampled by the post chain). ---
        uint rfbo, rtex;
        Gl.Gl.glGenFramebuffers(1, &rfbo);
        Gl.Gl.glGenTextures(1, &rtex);
        _resolveFbo = rfbo; _resolveTex = rtex;

        Gl.Gl.glBindTexture(Gl.Gl.TEXTURE_2D, _resolveTex);
        Gl.Gl.glTexImage2D(Gl.Gl.TEXTURE_2D, 0, (int)Gl.Gl.RGBA16F, width, height, 0, Gl.Gl.RGBA, Gl.Gl.FLOAT, null);
        Gl.Gl.glTexParameteri(Gl.Gl.TEXTURE_2D, Gl.Gl.TEXTURE_MIN_FILTER, (int)Gl.Gl.LINEAR);
        Gl.Gl.glTexParameteri(Gl.Gl.TEXTURE_2D, Gl.Gl.TEXTURE_MAG_FILTER, (int)Gl.Gl.LINEAR);
        Gl.Gl.glTexParameteri(Gl.Gl.TEXTURE_2D, Gl.Gl.TEXTURE_WRAP_S, (int)Gl.Gl.CLAMP_TO_EDGE);
        Gl.Gl.glTexParameteri(Gl.Gl.TEXTURE_2D, Gl.Gl.TEXTURE_WRAP_T, (int)Gl.Gl.CLAMP_TO_EDGE);

        Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, _resolveFbo);
        Gl.Gl.glFramebufferTexture2D(Gl.Gl.FRAMEBUFFER, Gl.Gl.COLOR_ATTACHMENT0, Gl.Gl.TEXTURE_2D, _resolveTex, 0);
        status = Gl.Gl.glCheckFramebufferStatus(Gl.Gl.FRAMEBUFFER);
        if (status != Gl.Gl.FRAMEBUFFER_COMPLETE)
        {
            Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, 0);
            throw new InvalidOperationException($"HDR resolve framebuffer incomplete: 0x{status:X}.");
        }

        Gl.Gl.glBindTexture(Gl.Gl.TEXTURE_2D, 0);
        Gl.Gl.glBindRenderbuffer(Gl.Gl.RENDERBUFFER, 0);
        Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, 0);
    }

    /// <summary>Bind the multisample scene FBO and set the viewport to its full size.</summary>
    public void Bind()
    {
        Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, _msFbo);
        Gl.Gl.glViewport(0, 0, Width, Height);
    }

    /// <summary>Resolve the multisample colour into the single-sample resolve texture.</summary>
    public void Resolve()
    {
        Gl.Gl.glBindFramebuffer(Gl.Gl.READ_FRAMEBUFFER, _msFbo);
        Gl.Gl.glBindFramebuffer(Gl.Gl.DRAW_FRAMEBUFFER, _resolveFbo);
        Gl.Gl.glBlitFramebuffer(0, 0, Width, Height, 0, 0, Width, Height, Gl.Gl.COLOR_BUFFER_BIT, Gl.Gl.NEAREST);
        Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, 0);
    }

    /// <summary>Bind the resolved colour texture to a texture unit for sampling.</summary>
    public void BindResolvedTexture(uint unit)
    {
        Gl.Gl.glActiveTexture(Gl.Gl.TEXTURE0 + unit);
        Gl.Gl.glBindTexture(Gl.Gl.TEXTURE_2D, _resolveTex);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        uint fbo = _msFbo, crbo = _msColorRbo, drbo = _msDepthRbo, rfbo = _resolveFbo, rtex = _resolveTex;
        if (crbo != 0) Gl.Gl.glDeleteRenderbuffers(1, &crbo);
        if (drbo != 0) Gl.Gl.glDeleteRenderbuffers(1, &drbo);
        if (fbo != 0) Gl.Gl.glDeleteFramebuffers(1, &fbo);
        if (rtex != 0) Gl.Gl.glDeleteTextures(1, &rtex);
        if (rfbo != 0) Gl.Gl.glDeleteFramebuffers(1, &rfbo);
        _msFbo = _msColorRbo = _msDepthRbo = _resolveFbo = _resolveTex = 0;
    }
}
