using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ArcanaDuel.Render.Gl;

/// <summary>
/// A <see cref="Mesh"/> uploaded to GL as a VAO + VBO + EBO. The interleaved vertex
/// layout matches <see cref="MeshVertex"/> field order exactly (locations 0..6).
/// </summary>
public sealed unsafe class GlMesh : IDisposable
{
    private uint _vao;
    private uint _vbo;
    private uint _ebo;
    private readonly int _indexCount;
    private bool _disposed;

    public GlMesh(Mesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        _indexCount = mesh.Indices.Length;

        uint vao, vbo, ebo;
        Gl.glGenVertexArrays(1, &vao);
        Gl.glGenBuffers(1, &vbo);
        Gl.glGenBuffers(1, &ebo);
        _vao = vao; _vbo = vbo; _ebo = ebo;

        Gl.glBindVertexArray(_vao);

        int stride = sizeof(MeshVertex);
        Gl.glBindBuffer(Gl.ARRAY_BUFFER, _vbo);
        fixed (MeshVertex* v = mesh.Vertices)
            Gl.glBufferData(Gl.ARRAY_BUFFER, (nint)(mesh.Vertices.Length * stride), v, Gl.STATIC_DRAW);

        Gl.glBindBuffer(Gl.ELEMENT_ARRAY_BUFFER, _ebo);
        fixed (uint* i = mesh.Indices)
            Gl.glBufferData(Gl.ELEMENT_ARRAY_BUFFER, (nint)(mesh.Indices.Length * sizeof(uint)), i, Gl.STATIC_DRAW);

        void* Off(string field) => (void*)Marshal.OffsetOf<MeshVertex>(field);

        // 0 Position vec3, 1 Normal vec3, 2 Color vec4, 3 Occlusion float, 4 Uv vec2
        Attrib(0, 3, Off(nameof(MeshVertex.Position)), stride);
        Attrib(1, 3, Off(nameof(MeshVertex.Normal)), stride);
        Attrib(2, 4, Off(nameof(MeshVertex.Color)), stride);
        Attrib(3, 1, Off(nameof(MeshVertex.Occlusion)), stride);
        Attrib(4, 2, Off(nameof(MeshVertex.Uv)), stride);
        // 5 BoneIndices: one packed uint (integer attribute)
        Gl.glEnableVertexAttribArray(5);
        Gl.glVertexAttribIPointer(5, 1, Gl.UNSIGNED_INT, stride, Off(nameof(MeshVertex.BoneIndices)));
        // 6 BoneWeights vec4
        Attrib(6, 4, Off(nameof(MeshVertex.BoneWeights)), stride);

        Gl.glBindVertexArray(0);
        Gl.glBindBuffer(Gl.ARRAY_BUFFER, 0);
        Gl.glBindBuffer(Gl.ELEMENT_ARRAY_BUFFER, 0);
    }

    private static void Attrib(uint index, int size, void* offset, int stride)
    {
        Gl.glEnableVertexAttribArray(index);
        Gl.glVertexAttribPointer(index, size, Gl.FLOAT, 0, stride, offset); // normalized = GL_FALSE
    }

    /// <summary>Bind and draw all indexed triangles. The caller sets the program and uniforms.</summary>
    public void Draw()
    {
        Gl.glBindVertexArray(_vao);
        Gl.glDrawElements(Gl.TRIANGLES, _indexCount, Gl.UNSIGNED_INT, null);
        Gl.glBindVertexArray(0);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        uint vao = _vao, vbo = _vbo, ebo = _ebo;
        if (vbo != 0) Gl.glDeleteBuffers(1, &vbo);
        if (ebo != 0) Gl.glDeleteBuffers(1, &ebo);
        if (vao != 0) Gl.glDeleteVertexArrays(1, &vao);
        _vao = _vbo = _ebo = 0;
    }
}
