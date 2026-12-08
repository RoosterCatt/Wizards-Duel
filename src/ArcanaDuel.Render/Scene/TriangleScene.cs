using System;
using System.Numerics;
using ArcanaDuel.Render.Gl;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Render.Scene;

/// <summary>
/// The M1 skeleton of the headless Scene -> PNG path: a hidden 4.5 core context renders a
/// single triangle (a <see cref="Mesh"/> with per-vertex colour) into an offscreen RGBA8
/// framebuffer and reads it back. Fixed geometry and clear colour, so shots are repeatable.
/// </summary>
public static class TriangleScene
{
    /// <summary>Clear colour (linear RGBA) the triangle is drawn over. Fixed for determinism.</summary>
    public static readonly Vector4 ClearColor = new(0.10f, 0.12f, 0.15f, 1.0f);

    private const string VertexShader = @"#version 450 core
layout(location = 0) in vec3 aPos;
layout(location = 1) in vec3 aNormal;
layout(location = 2) in vec4 aColor;
layout(location = 3) in float aOcclusion;
layout(location = 4) in vec2 aUv;
layout(location = 5) in uint aBoneIndices;
layout(location = 6) in vec4 aBoneWeights;
uniform mat4 uMvp;
out vec4 vColor;
void main()
{
    vColor = aColor;
    gl_Position = uMvp * vec4(aPos, 1.0);
}
";

    private const string FragmentShader = @"#version 450 core
in vec4 vColor;
out vec4 FragColor;
void main()
{
    FragColor = vColor;
}
";

    /// <summary>Build the fixed triangle: red top, green bottom-left, blue bottom-right.</summary>
    public static Mesh BuildTriangle()
    {
        static MeshVertex V(Vector3 pos, Vector4 color) => new()
        {
            Position = pos,
            Normal = new Vector3(0, 0, 1),
            Color = color,
            Occlusion = 1f,
            Uv = Vector2.Zero,
            BoneIndices = 0,
            BoneWeights = new Vector4(1, 0, 0, 0),
        };

        var verts = new[]
        {
            V(new Vector3(0.0f, 0.8f, 0.0f), new Vector4(1, 0, 0, 1)),   // top    - red
            V(new Vector3(-0.8f, -0.8f, 0.0f), new Vector4(0, 1, 0, 1)), // bottom-left  - green
            V(new Vector3(0.8f, -0.8f, 0.0f), new Vector4(0, 0, 1, 1)),  // bottom-right - blue
        };
        var indices = new uint[] { 0, 1, 2 };

        return new Mesh
        {
            Vertices = verts,
            Indices = indices,
            Name = "m1-triangle",
            BoundsMin = new Vector3(-0.8f, -0.8f, 0f),
            BoundsMax = new Vector3(0.8f, 0.8f, 0f),
        };
    }

    /// <summary>
    /// Render the triangle at the given size and return top-down RGBA8 pixels.
    /// If <paramref name="debug"/> is given, it must be an active <see cref="GlDebug"/> scope
    /// so a test can assert the frame was GL-clean.
    /// </summary>
    public static unsafe byte[] RenderPixels(GlContext context, int width, int height, GlDebug? debug = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        using var program = new GlProgram(VertexShader, FragmentShader);
        using var mesh = new GlMesh(BuildTriangle());
        using var fbo = new GlFramebuffer(width, height);

        fbo.Bind();
        Gl.Gl.glEnable(Gl.Gl.DEPTH_TEST);
        Gl.Gl.glClearColor(ClearColor.X, ClearColor.Y, ClearColor.Z, ClearColor.W);
        Gl.Gl.glClear(Gl.Gl.COLOR_BUFFER_BIT | Gl.Gl.DEPTH_BUFFER_BIT);

        program.Use();
        Matrix4x4 mvp = Matrix4x4.Identity;
        int loc = program.UniformLocation("uMvp");
        Gl.Gl.glUniformMatrix4fv(loc, 1, 0, (float*)&mvp); // row-major identity; transpose irrelevant

        mesh.Draw();

        byte[] pixels = new byte[width * height * 4];
        fbo.ReadPixelsTopDown(pixels);

        debug?.ThrowIfProblem();
        return pixels;
    }

    /// <summary>Render the triangle and write it to a PNG file. Returns the pixels rendered.</summary>
    public static byte[] RenderToPng(GlContext context, int width, int height, string path, GlDebug? debug = null)
    {
        byte[] pixels = RenderPixels(context, width, height, debug);
        Png.PngWriter.WriteFile(path, pixels, width, height);
        return pixels;
    }
}
