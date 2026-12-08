using System;
using System.Numerics;

namespace ArcanaDuel.Render.Scene;

/// <summary>
/// A perspective look-at camera. Matrices are built with System.Numerics (row-vector
/// convention: clip = v * View * Proj), so the combined matrix MVP_n equals the GL
/// column-vector matrix transposed. Upload to GL with transpose = GL_FALSE (its row-major
/// memory read column-major is the correct M_gl) and use <c>M * vec4(pos,1)</c> in the shader.
/// </summary>
public readonly struct Camera
{
    public Vector3 Eye { get; }
    public Vector3 Target { get; }
    public Vector3 Up { get; }
    public float FovYRadians { get; }
    public float Aspect { get; }
    public float Near { get; }
    public float Far { get; }

    public Camera(Vector3 eye, Vector3 target, float fovYRadians, float aspect, float near = 0.05f, float far = 100f)
        : this(eye, target, Vector3.UnitY, fovYRadians, aspect, near, far) { }

    public Camera(Vector3 eye, Vector3 target, Vector3 up, float fovYRadians, float aspect, float near, float far)
    {
        Eye = eye;
        Target = target;
        Up = up;
        FovYRadians = fovYRadians;
        Aspect = aspect;
        Near = near;
        Far = far;
    }

    public Matrix4x4 View => Matrix4x4.CreateLookAt(Eye, Target, Up);

    public Matrix4x4 Projection => Matrix4x4.CreatePerspectiveFieldOfView(FovYRadians, Aspect, Near, Far);

    public Matrix4x4 ViewProjection => View * Projection;

    /// <summary>Full model-view-projection for a given model matrix (row-vector order).</summary>
    public Matrix4x4 Mvp(Matrix4x4 model) => model * ViewProjection;
}
