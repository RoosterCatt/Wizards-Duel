using System;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Frame;

/// <summary>
/// A single-sample colour-only render target (one texture + FBO, no depth), used by the
/// post chain (bright-pass, blur mips, composite, FXAA). Linear-filtered and edge-clamped
/// so bilinear upsampling in the composite is cheap.
/// </summary>
public sealed unsafe class PostTarget : IDisposable
{
    public int Width { get; }
    public int Height { get; }
    public uint Texture => _tex;

    private uint _fbo;
    private uint _tex;
    private bool _disposed;

    public PostTarget(int width, int height, uint internalFormat)
    {
        if (width <= 0 || height <= 0) throw new ArgumentException("Size must be positive.");
        Width = width;
        Height = height;

        uint fbo, tex;
        Gl.Gl.glGenFramebuffers(1, &fbo);
        Gl.Gl.glGenTextures(1, &tex);
        _fbo = fbo; _tex = tex;

        Gl.Gl.glBindTexture(Gl.Gl.TEXTURE_2D, _tex);
        // RGBA + FLOAT upload is valid for both RGBA16F and RGBA8 internal formats with null data.
        Gl.Gl.glTexImage2D(Gl.Gl.TEXTURE_2D, 0, (int)internalFormat, width, height, 0, Gl.Gl.RGBA, Gl.Gl.FLOAT, null);
        Gl.Gl.glTexParameteri(Gl.Gl.TEXTURE_2D, Gl.Gl.TEXTURE_MIN_FILTER, (int)Gl.Gl.LINEAR);
        Gl.Gl.glTexParameteri(Gl.Gl.TEXTURE_2D, Gl.Gl.TEXTURE_MAG_FILTER, (int)Gl.Gl.LINEAR);
        Gl.Gl.glTexParameteri(Gl.Gl.TEXTURE_2D, Gl.Gl.TEXTURE_WRAP_S, (int)Gl.Gl.CLAMP_TO_EDGE);
        Gl.Gl.glTexParameteri(Gl.Gl.TEXTURE_2D, Gl.Gl.TEXTURE_WRAP_T, (int)Gl.Gl.CLAMP_TO_EDGE);

        Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, _fbo);
        Gl.Gl.glFramebufferTexture2D(Gl.Gl.FRAMEBUFFER, Gl.Gl.COLOR_ATTACHMENT0, Gl.Gl.TEXTURE_2D, _tex, 0);
        uint status = Gl.Gl.glCheckFramebufferStatus(Gl.Gl.FRAMEBUFFER);
        Gl.Gl.glBindTexture(Gl.Gl.TEXTURE_2D, 0);
        Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, 0);
        if (status != Gl.Gl.FRAMEBUFFER_COMPLETE)
            throw new InvalidOperationException($"Post target incomplete: 0x{status:X}.");
    }

    /// <summary>Bind for rendering and set the viewport to this target's size.</summary>
    public void Bind()
    {
        Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, _fbo);
        Gl.Gl.glViewport(0, 0, Width, Height);
    }

    /// <summary>Bind this target's texture to a texture unit for sampling.</summary>
    public void BindTexture(uint unit)
    {
        Gl.Gl.glActiveTexture(Gl.Gl.TEXTURE0 + unit);
        Gl.Gl.glBindTexture(Gl.Gl.TEXTURE_2D, _tex);
    }

    /// <summary>
    /// Read this target's colour as bottom-up RGBA8 into <paramref name="dest"/>
    /// (glReadPixels order). The buffer must be Width*Height*4 bytes. Allocates nothing.
    /// </summary>
    public void ReadPixelsBottomUp(byte[] dest)
    {
        int needed = Width * Height * 4;
        if (dest.Length < needed)
            throw new ArgumentException($"Destination needs {needed} bytes, got {dest.Length}.");
        Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, _fbo);
        Gl.Gl.glPixelStorei(Gl.Gl.PACK_ALIGNMENT, 1);
        fixed (byte* p = dest)
            Gl.Gl.glReadPixels(0, 0, Width, Height, Gl.Gl.RGBA, Gl.Gl.UNSIGNED_BYTE, p);
        Gl.Gl.glBindFramebuffer(Gl.Gl.FRAMEBUFFER, 0);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        uint fbo = _fbo, tex = _tex;
        if (tex != 0) Gl.Gl.glDeleteTextures(1, &tex);
        if (fbo != 0) Gl.Gl.glDeleteFramebuffers(1, &fbo);
        _fbo = _tex = 0;
    }
}
