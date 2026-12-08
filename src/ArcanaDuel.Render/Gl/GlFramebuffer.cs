using System;

namespace ArcanaDuel.Render.Gl;

/// <summary>
/// An offscreen RGBA8 color target with a 24-bit depth renderbuffer, for headless rendering.
/// Single-sample (M1); MSAA resolve chains arrive in M2.
/// </summary>
public sealed unsafe class GlFramebuffer : IDisposable
{
    private uint _fbo;
    private uint _colorTex;
    private uint _depthRbo;
    private bool _disposed;

    public int Width { get; }
    public int Height { get; }

    public GlFramebuffer(int width, int height)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentException("Framebuffer size must be positive.");
        Width = width;
        Height = height;

        uint fbo, tex, rbo;
        Gl.glGenFramebuffers(1, &fbo);
        Gl.glGenTextures(1, &tex);
        Gl.glGenRenderbuffers(1, &rbo);
        _fbo = fbo; _colorTex = tex; _depthRbo = rbo;

        Gl.glBindFramebuffer(Gl.FRAMEBUFFER, _fbo);

        Gl.glBindTexture(Gl.TEXTURE_2D, _colorTex);
        Gl.glTexImage2D(Gl.TEXTURE_2D, 0, (int)Gl.RGBA8, width, height, 0, Gl.RGBA, Gl.UNSIGNED_BYTE, null);
        Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_MIN_FILTER, (int)Gl.LINEAR);
        Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_MAG_FILTER, (int)Gl.LINEAR);
        Gl.glFramebufferTexture2D(Gl.FRAMEBUFFER, Gl.COLOR_ATTACHMENT0, Gl.TEXTURE_2D, _colorTex, 0);

        Gl.glBindRenderbuffer(Gl.RENDERBUFFER, _depthRbo);
        Gl.glRenderbufferStorage(Gl.RENDERBUFFER, Gl.DEPTH_COMPONENT24, width, height);
        Gl.glFramebufferRenderbuffer(Gl.FRAMEBUFFER, Gl.DEPTH_ATTACHMENT, Gl.RENDERBUFFER, _depthRbo);

        uint status = Gl.glCheckFramebufferStatus(Gl.FRAMEBUFFER);
        if (status != Gl.FRAMEBUFFER_COMPLETE)
        {
            Gl.glBindFramebuffer(Gl.FRAMEBUFFER, 0);
            throw new InvalidOperationException($"Framebuffer incomplete: status 0x{status:X}.");
        }

        Gl.glBindTexture(Gl.TEXTURE_2D, 0);
        Gl.glBindRenderbuffer(Gl.RENDERBUFFER, 0);
        Gl.glBindFramebuffer(Gl.FRAMEBUFFER, 0);
    }

    /// <summary>Bind this framebuffer and set the viewport to its full size.</summary>
    public void Bind()
    {
        Gl.glBindFramebuffer(Gl.FRAMEBUFFER, _fbo);
        Gl.glViewport(0, 0, Width, Height);
    }

    /// <summary>
    /// Read the color attachment into <paramref name="destination"/> as top-down RGBA8
    /// (row 0 is the top of the image). Buffer must be Width*Height*4 bytes.
    /// </summary>
    public void ReadPixelsTopDown(byte[] destination)
    {
        int needed = Width * Height * 4;
        if (destination.Length < needed)
            throw new ArgumentException($"Destination needs {needed} bytes, got {destination.Length}.");

        Gl.glBindFramebuffer(Gl.FRAMEBUFFER, _fbo);
        Gl.glPixelStorei(Gl.PACK_ALIGNMENT, 1);

        // glReadPixels returns bottom-up; read into a temp then flip rows.
        byte[] bottomUp = new byte[needed];
        fixed (byte* p = bottomUp)
            Gl.glReadPixels(0, 0, Width, Height, Gl.RGBA, Gl.UNSIGNED_BYTE, p);

        int rowBytes = Width * 4;
        for (int y = 0; y < Height; y++)
        {
            int src = (Height - 1 - y) * rowBytes;
            Array.Copy(bottomUp, src, destination, y * rowBytes, rowBytes);
        }
        Gl.glBindFramebuffer(Gl.FRAMEBUFFER, 0);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        uint fbo = _fbo, tex = _colorTex, rbo = _depthRbo;
        if (fbo != 0) Gl.glDeleteFramebuffers(1, &fbo);
        if (tex != 0) Gl.glDeleteTextures(1, &tex);
        if (rbo != 0) Gl.glDeleteRenderbuffers(1, &rbo);
        _fbo = _colorTex = _depthRbo = 0;
    }
}
