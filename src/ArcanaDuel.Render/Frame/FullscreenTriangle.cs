using System;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Frame;

/// <summary>
/// A single oversized triangle that covers the whole viewport, generated from
/// gl_VertexID (no vertex buffer). Core profile still needs a bound VAO, so this
/// owns one empty VAO and draws three vertices.
/// </summary>
public sealed unsafe class FullscreenTriangle : IDisposable
{
    private uint _vao;
    private bool _disposed;

    /// <summary>Vertex shader that emits the fullscreen triangle and a [0,1] uv.</summary>
    public const string VertexSource = @"#version 450 core
out vec2 vUv;
void main()
{
    vec2 p = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2); // (0,0) (2,0) (0,2)
    vUv = p;
    gl_Position = vec4(p * 2.0 - 1.0, 0.0, 1.0);
}
";

    public FullscreenTriangle()
    {
        uint vao;
        Gl.Gl.glGenVertexArrays(1, &vao);
        _vao = vao;
    }

    /// <summary>Draw the triangle. The caller has already bound the program and uniforms.</summary>
    public void Draw()
    {
        Gl.Gl.glBindVertexArray(_vao);
        Gl.Gl.glDrawArrays(Gl.Gl.TRIANGLES, 0, 3);
        Gl.Gl.glBindVertexArray(0);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        uint vao = _vao;
        if (vao != 0) Gl.Gl.glDeleteVertexArrays(1, &vao);
        _vao = 0;
    }
}
