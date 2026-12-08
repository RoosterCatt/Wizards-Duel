using System;
using System.Numerics;
using ArcanaDuel.Render.Scene;

namespace ArcanaDuel.Render.Frame;

/// <summary>
/// The scene content a <see cref="FrameGraph"/> renders. The frame graph owns the passes
/// (shadow, HDR, resolve, bloom, tone map) and the shared painterly program; the scene
/// supplies the camera, lighting, shadow fit and the actual draw calls. Implementations
/// must not allocate per call (meshes and matrices are built once) so the hot path stays
/// garbage-free.
/// </summary>
public interface IFrameScene
{
    Camera Camera { get; }
    PainterlySettings Settings { get; }

    /// <summary>World-to-light-clip matrix for the sun shadow map (fitted to the scene).</summary>
    Matrix4x4 LightViewProj { get; }

    ReadOnlySpan<Vector3> PointLightPositions { get; }
    ReadOnlySpan<Vector3> PointLightColors { get; }

    /// <summary>
    /// Shadow depth pass: for each caster, set its matrices via
    /// <c>program.SetMatrices(lightViewProj * model, model, 2)</c> and draw it.
    /// </summary>
    void DrawDepth(PainterlyProgram program);

    /// <summary>
    /// Main lit pass: for each object, set per-object material and matrices, then draw
    /// (outline pass then lit pass, as the look wants). Frame-wide uniforms are already set.
    /// </summary>
    void DrawOpaque(PainterlyProgram program);
}
