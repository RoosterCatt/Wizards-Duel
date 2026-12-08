using System;
using System.Numerics;

namespace ArcanaDuel.Render.Gl;

/// <summary>
/// A single fitted depth-only shadow map for the sun (spec 2.3: one fitted map, soft PCF).
/// Border-clamped with a depth of 1.0 so anything outside the map is treated as lit.
/// </summary>
public sealed unsafe class ShadowMap : IDisposable
{
    public int Size { get; }
    private uint _fbo;
    private uint _depthTex;
    private bool _disposed;

    public ShadowMap(int size = 4096)
    {
        Size = size;

        uint fbo, tex;
        Gl.glGenFramebuffers(1, &fbo);
        Gl.glGenTextures(1, &tex);
        _fbo = fbo; _depthTex = tex;

        Gl.glBindTexture(Gl.TEXTURE_2D, _depthTex);
        Gl.glTexImage2D(Gl.TEXTURE_2D, 0, (int)Gl.DEPTH_COMPONENT32F, size, size, 0,
            Gl.DEPTH_COMPONENT, Gl.FLOAT, null);
        Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_MIN_FILTER, (int)Gl.NEAREST);
        Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_MAG_FILTER, (int)Gl.NEAREST);
        Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_WRAP_S, (int)Gl.CLAMP_TO_BORDER);
        Gl.glTexParameteri(Gl.TEXTURE_2D, Gl.TEXTURE_WRAP_T, (int)Gl.CLAMP_TO_BORDER);
        float* border = stackalloc float[4] { 1f, 1f, 1f, 1f };
        Gl.glTexParameterfv(Gl.TEXTURE_2D, Gl.TEXTURE_BORDER_COLOR, border);

        Gl.glBindFramebuffer(Gl.FRAMEBUFFER, _fbo);
        Gl.glFramebufferTexture2D(Gl.FRAMEBUFFER, Gl.DEPTH_ATTACHMENT, Gl.TEXTURE_2D, _depthTex, 0);
        Gl.glDrawBuffer(Gl.NONE);
        Gl.glReadBuffer(Gl.NONE);

        uint status = Gl.glCheckFramebufferStatus(Gl.FRAMEBUFFER);
        Gl.glBindFramebuffer(Gl.FRAMEBUFFER, 0);
        Gl.glBindTexture(Gl.TEXTURE_2D, 0);
        if (status != Gl.FRAMEBUFFER_COMPLETE)
            throw new InvalidOperationException($"Shadow framebuffer incomplete: 0x{status:X}.");
    }

    public float TexelSize => 1f / Size;

    /// <summary>World-to-light-clip matrix: an orthographic box fitted to the scene sphere.</summary>
    public static Matrix4x4 LightViewProjection(Vector3 sceneCenter, float sceneRadius, Vector3 sunDirection)
    {
        Vector3 dir = Vector3.Normalize(sunDirection);        // points toward the sun
        Vector3 eye = sceneCenter + dir * (sceneRadius * 2.5f);
        Vector3 up = MathF.Abs(dir.Y) > 0.95f ? Vector3.UnitZ : Vector3.UnitY;
        Matrix4x4 view = Matrix4x4.CreateLookAt(eye, sceneCenter, up);
        float r = sceneRadius * 1.2f;
        Matrix4x4 proj = Matrix4x4.CreateOrthographic(2 * r, 2 * r, 0.05f, sceneRadius * 5f);
        return view * proj;
    }

    /// <summary>Bind for rendering the depth pass (viewport set to the map size).</summary>
    public void Begin()
    {
        Gl.glBindFramebuffer(Gl.FRAMEBUFFER, _fbo);
        Gl.glViewport(0, 0, Size, Size);
        Gl.glClear(Gl.DEPTH_BUFFER_BIT);
    }

    public void End() => Gl.glBindFramebuffer(Gl.FRAMEBUFFER, 0);

    /// <summary>Bind the depth texture to a texture unit for sampling in the lit pass.</summary>
    public void BindForReading(uint unit)
    {
        Gl.glActiveTexture(Gl.TEXTURE0 + unit);
        Gl.glBindTexture(Gl.TEXTURE_2D, _depthTex);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        uint fbo = _fbo, tex = _depthTex;
        if (fbo != 0) Gl.glDeleteFramebuffers(1, &fbo);
        if (tex != 0) Gl.glDeleteTextures(1, &tex);
        _fbo = _depthTex = 0;
    }
}
