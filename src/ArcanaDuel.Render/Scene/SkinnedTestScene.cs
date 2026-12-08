using System;
using System.Numerics;
using ArcanaDuel.Render.Anim;
using ArcanaDuel.Render.Frame;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Scene;

/// <summary>
/// Renders the <see cref="StickRig"/> skinned character through the real <see cref="FrameGraph"/>
/// so its lighting, shadow and ink outline match static characters (spec 2.4/2.5). The ground is
/// drawn with the frame graph's static painterly program; the character is drawn with this scene's
/// own <see cref="SkinnedPainterlyProgram"/>, re-setting the same frame uniforms.
///
/// The animation (pose) is owned by the caller: set <see cref="Palette"/> for the current pose
/// (via <c>pose.ComputePalette(Skeleton, scene.Palette)</c>) before each <c>FrameGraph.RenderFrame</c>.
/// </summary>
public sealed unsafe class SkinnedTestScene : IFrameScene, IDisposable
{
    // The frame graph's sun shadow map is 4096; its texel size is 1/4096.
    private const float ShadowTexel = 1f / 4096f;

    private readonly SkinnedPainterlyProgram _skinned;
    private readonly GlMesh _character;
    private readonly GlMesh _ground;

    private readonly Camera _camera;
    private readonly PainterlySettings _settings;
    private readonly Matrix4x4 _lightVp;
    private readonly Matrix4x4 _model = Matrix4x4.Identity;
    private readonly Matrix4x4 _groundModel = Matrix4x4.Identity;
    private readonly Matrix4x4 _mvp;
    private readonly Matrix4x4 _groundMvp;
    private readonly Matrix4x4 _lightMvp;

    private readonly Vector3[] _pointPos;
    private readonly Vector3[] _pointColor;

    private bool _disposed;

    public Skeleton Skeleton { get; }

    /// <summary>The bone matrix palette the character is drawn with. Fill it per frame.</summary>
    public Matrix4x4[] Palette { get; } = NewIdentityPalette();

    public Camera Camera => _camera;
    public PainterlySettings Settings => _settings;
    public Matrix4x4 LightViewProj => _lightVp;
    public ReadOnlySpan<Vector3> PointLightPositions => _pointPos;
    public ReadOnlySpan<Vector3> PointLightColors => _pointColor;

    public SkinnedTestScene(int width, int height)
    {
        Skeleton = StickRig.BuildSkeleton();
        _skinned = new SkinnedPainterlyProgram();
        _character = new GlMesh(StickRig.BuildMesh(Skeleton));
        _ground = new GlMesh(BuildStoneGround(12f));

        var s = PainterlySettings.GoldenKey;
        s.Outline = true;
        s.OutlineWidth = 0.014f;
        s.FogColor = new Vector3(0.40f, 0.33f, 0.27f);
        s.FogDensity = 0.018f;      // light haze so the ground recedes but the figure stays clear
        s.FogHeight = 0.6f;
        s.FogFalloff = 0.7f;
        _settings = s;

        // Fit the sun shadow to the figure plus a little ground.
        Vector3 center = new(0f, 1.0f, 0f);
        _lightVp = ShadowMap.LightViewProjection(center, 1.8f, s.SunDirection);

        // Camera: front 3/4 view, a touch above the figure's middle.
        float fov = 40f * MathF.PI / 180f;
        Vector3 target = new(0f, 1.05f, 0f);
        Vector3 dir = Vector3.Normalize(new Vector3(0.55f, 0.18f, 1.0f));
        float dist = 4.6f;
        _camera = new Camera(target + dir * dist, target, fov, (float)width / height, 0.05f, 40f);

        // Soft fill lights so the skinned surface reads in the round (modest, not spell-bright).
        _pointPos = new[] { new Vector3(1.6f, 2.2f, 1.4f), new Vector3(-1.8f, 1.6f, 0.4f) };
        _pointColor = new[] { new Vector3(0.9f, 0.75f, 0.5f), new Vector3(0.35f, 0.45f, 0.7f) };

        Matrix4x4 vp = _camera.ViewProjection;
        _mvp = _model * vp;
        _groundMvp = _groundModel * vp;
        _lightMvp = _model * _lightVp;
    }

    public void DrawDepth(PainterlyProgram program)
    {
        // The character casts; the ground only receives. Draw the skinned silhouette into the
        // shadow map with the skinned program so the cast shadow follows the pose.
        _skinned.Use();
        _skinned.SetHdrOutput(true);
        _skinned.UploadPalette(Palette, Skeleton.Count);
        _skinned.SetMatrices(_lightMvp, _model, 2);
        _character.Draw();
    }

    public void DrawOpaque(PainterlyProgram program)
    {
        // --- Ground: static painterly program (frame uniforms already set by the frame graph). ---
        Gl.Gl.glDisable(Gl.Gl.CULL_FACE);
        Gl.Gl.glDepthFunc(Gl.Gl.LEQUAL);
        program.SetMaterial(Vector4.One, Vector3.Zero, 0f);
        program.SetMatrices(_groundMvp, _groundModel, 0);
        _ground.Draw();

        // --- Character: skinned program, same look (re-set frame uniforms + palette). ---
        _skinned.Use();
        _skinned.SetHdrOutput(true);
        _skinned.SetFrame(_camera, _settings);
        _skinned.SetShadowAndFog(_lightVp, ShadowTexel, enabled: true, unit: 0, _settings);
        _skinned.SetPointLights(_pointPos, _pointColor);
        _skinned.UploadPalette(Palette, Skeleton.Count);

        // Outline pass (inverted hull: expanded back faces only).
        Gl.Gl.glEnable(Gl.Gl.CULL_FACE);
        Gl.Gl.glCullFace(Gl.Gl.FRONT);
        Gl.Gl.glFrontFace(Gl.Gl.CCW);
        _skinned.SetMaterial(Vector4.One, Vector3.Zero, 0f);
        _skinned.SetMatrices(_mvp, _model, 1);
        _character.Draw();

        // Lit pass.
        Gl.Gl.glCullFace(Gl.Gl.BACK);
        _skinned.SetMaterial(Vector4.One, Vector3.Zero, 0.4f);
        _skinned.SetMatrices(_mvp, _model, 0);
        _character.Draw();
    }

    private static Matrix4x4[] NewIdentityPalette()
    {
        var p = new Matrix4x4[64];
        for (int i = 0; i < p.Length; i++) p[i] = Matrix4x4.Identity;
        return p;
    }

    private static Mesh BuildStoneGround(float extent)
    {
        var col = new Vector4(0.46f, 0.43f, 0.38f, 1f);
        MeshVertex V(float x, float z) => new()
        {
            Position = new Vector3(x, 0f, z),
            Normal = Vector3.UnitY,
            Color = col,
            Occlusion = 1f,
            Uv = Vector2.Zero,
            BoneIndices = 0,
            BoneWeights = new Vector4(1, 0, 0, 0),
        };
        var verts = new[] { V(-extent, -extent), V(extent, -extent), V(extent, extent), V(-extent, extent) };
        var idx = new uint[] { 0, 1, 2, 0, 2, 3 };
        return new Mesh
        {
            Vertices = verts,
            Indices = idx,
            Name = "skin_ground",
            BoundsMin = new Vector3(-extent, 0f, -extent),
            BoundsMax = new Vector3(extent, 0f, extent),
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _character.Dispose();
        _ground.Dispose();
        _skinned.Dispose();
    }
}
