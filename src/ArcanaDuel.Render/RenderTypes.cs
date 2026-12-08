using System.Numerics;

namespace ArcanaDuel.Render;

// Shared CPU-side contract for Track C (the 3D engine).
// Authored by the track supervisor as the fixed interface between the mesher
// (sculpting kit) and the GL layer, so parallel workers code against one shape.
// Do NOT change field order or types without the supervisor's agreement: the GL
// vertex layout and the mesher both depend on this exact layout.

/// <summary>
/// One mesh vertex. Interleaved, blittable, fixed field order == GL attribute order.
/// For a static (unskinned) mesh set BoneIndices = (0,0,0,0) and BoneWeights = (1,0,0,0).
/// </summary>
public struct MeshVertex
{
    public Vector3 Position;     // model space
    public Vector3 Normal;       // unit, from the distance field (or face normal)
    public Vector4 Color;        // linear RGBA vertex colour from the sculpt
    public float Occlusion;      // baked AO, 0 = fully occluded .. 1 = fully lit
    public Vector2 Uv;           // brush-texture coords (mesher may default to triplanar-friendly 0)
    public uint BoneIndices;     // 4 bone ids packed one per byte (b0 = lowest byte)
    public Vector4 BoneWeights;  // skin weights for the 4 indices, sum to 1
}

/// <summary>
/// A CPU mesh produced by the mesher and uploaded to the GL layer. Indexed triangles.
/// </summary>
public sealed class Mesh
{
    public required MeshVertex[] Vertices { get; init; }
    public required uint[] Indices { get; init; }
    public string Name { get; init; } = "";

    /// <summary>Axis-aligned bounds in model space (min, max). Set by the mesher.</summary>
    public Vector3 BoundsMin { get; init; }
    public Vector3 BoundsMax { get; init; }
}

/// <summary>
/// Painterly surface parameters for a draw. Vertex colour is the base; this tints and
/// shades it. Defaults give a plain matte white surface with no rim, no outline.
/// </summary>
public sealed record Material
{
    public Vector4 BaseColorTint { get; init; } = Vector4.One; // multiplies vertex colour
    public float Roughness { get; init; } = 0.7f;
    public float Metallic { get; init; } = 0.0f;
    public Vector3 Emission { get; init; } = Vector3.Zero;
    public float RimStrength { get; init; } = 0.0f;
    public Vector3 RimColor { get; init; } = Vector3.One;
    public bool Outline { get; init; } = false;             // inverted-hull ink outline
    public Vector4 OutlineColor { get; init; } = new(0, 0, 0, 1);
    public float OutlineWidth { get; init; } = 0.01f;       // model-space hull expansion
    /// <summary>Procedural brush-stroke texture id from the GL layer, or -1 for none.</summary>
    public int BrushTextureId { get; init; } = -1;
}

/// <summary>Skinning model for the whole engine: linear-blend (matrix palette).
/// Chosen over dual-quaternion because the chunky characters never twist hard enough
/// to show LBS candy-wrapping, and matrix palettes are simpler and cheaper to verify.
/// Up to 64 bones, 4 weights per vertex.</summary>
public static class SkinningModel
{
    public const int MaxBones = 64;
    public const int WeightsPerVertex = 4;
}
