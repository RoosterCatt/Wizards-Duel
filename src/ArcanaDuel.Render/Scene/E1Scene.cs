using System;
using System.Numerics;
using ArcanaDuel.Render.Frame;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Scene;

/// <summary>
/// The E1 test scene (spec section 6, E1 row): a worn pale-stone ground, several spheres
/// of varied colour and material, a sun shadow, height fog, and one emissive orb that
/// drives visible bloom. Three point lights stand in for spell light. The particle and
/// text stages are NAMED-EMPTY stubs (worker 3 fills them, not E1).
///
/// Built once and reused: all meshes, matrices and light data are created in the
/// constructor, so <see cref="IFrameScene"/> calls allocate nothing per frame.
/// </summary>
public sealed unsafe class E1Scene : IFrameScene, IDisposable
{
    private readonly GlMesh _ground;
    private readonly Matrix4x4 _groundModel = Matrix4x4.Identity;

    private readonly GlMesh[] _spheres;
    private readonly Matrix4x4[] _sphereModels;
    private readonly Vector3[] _sphereEmission;
    private readonly float[] _sphereRim;

    private readonly Camera _camera;
    private readonly PainterlySettings _settings;
    private readonly Matrix4x4 _lightVp;

    private readonly Vector3[] _pointPos;
    private readonly Vector3[] _pointColor;

    // Precomputed MVPs so DrawOpaque/DrawDepth allocate nothing.
    private readonly Matrix4x4[] _sphereMvp;
    private readonly Matrix4x4 _groundMvp;
    private readonly Matrix4x4[] _sphereLightMvp;

    private bool _disposed;

    public Camera Camera => _camera;
    public PainterlySettings Settings => _settings;
    public Matrix4x4 LightViewProj => _lightVp;
    public ReadOnlySpan<Vector3> PointLightPositions => _pointPos;
    public ReadOnlySpan<Vector3> PointLightColors => _pointColor;

    /// <param name="lowSkyCamera">
    /// false = the default low 3/4 view used by the existing tests. true = a LOW camera
    /// pitched UP so the sky gradient, clouds and horizon fill the frame above the spheres.
    /// </param>
    public E1Scene(int width, int height, bool lowSkyCamera = false)
    {
        // --- Spheres: (x, z, radius, colour, emission, rim). One emissive orb for bloom. ---
        var defs = new (float x, float z, float r, Vector4 color, Vector3 emission, float rim)[]
        {
            (-2.2f, 0.3f, 0.70f, new Vector4(0.72f, 0.11f, 0.08f, 1f), Vector3.Zero,                 0.4f), // deep red
            (-1.0f, -0.6f, 0.55f, new Vector4(0.34f, 0.52f, 0.82f, 1f), Vector3.Zero,                0.5f), // icy blue
            (0.3f,  0.4f, 0.90f, new Vector4(0.22f, 0.48f, 0.25f, 1f), Vector3.Zero,                 0.4f), // mossy green (big)
            (1.6f, -0.3f, 0.60f, new Vector4(0.42f, 0.18f, 0.62f, 1f), Vector3.Zero,                 0.5f), // violet
            (2.7f,  0.6f, 0.52f, new Vector4(1.00f, 0.55f, 0.18f, 1f), new Vector3(4.2f, 1.9f, 0.5f),0.3f), // EMISSIVE orb
        };

        var detail = new DetailSettings(0.045f);
        _spheres = new GlMesh[defs.Length];
        _sphereModels = new Matrix4x4[defs.Length];
        _sphereEmission = new Vector3[defs.Length];
        _sphereRim = new float[defs.Length];
        _sphereMvp = new Matrix4x4[defs.Length];
        _sphereLightMvp = new Matrix4x4[defs.Length];

        Vector3 wmin = new(float.MaxValue), wmax = new(float.MinValue);
        for (int i = 0; i < defs.Length; i++)
        {
            var d = defs[i];
            var node = new SphereNode { Radius = d.r, Color = d.color, BoneId = 0 };
            Mesh mesh = SurfaceNetsMesher.Mesh(node, detail, $"e1_sphere{i}");
            _spheres[i] = new GlMesh(mesh);
            // Rest the sphere on the ground (y=0): centre at (x, r, z).
            _sphereModels[i] = Matrix4x4.CreateTranslation(d.x, d.r, d.z);
            _sphereEmission[i] = d.emission;
            _sphereRim[i] = d.rim;
            wmin = Vector3.Min(wmin, new Vector3(d.x - d.r, 0f, d.z - d.r));
            wmax = Vector3.Max(wmax, new Vector3(d.x + d.r, 2f * d.r, d.z + d.r));
        }

        Vector3 center = (wmin + wmax) * 0.5f;
        float radius = MathF.Max(1.5f, (wmax - wmin).Length() * 0.5f);

        // --- Laid-stone ground (running-bond flags + grout), large so the far edge is deep in the distance fog. ---
        _ground = new GlMesh(StoneGround.Build(new Vector3(center.X, 0f, center.Z), 60f));

        // --- Look: rich late-golden key + cool sky fill + warm horizon fog (GoldenKey default). ---
        var s = PainterlySettings.GoldenKey;
        s.Outline = true;
        _settings = s;

        // --- Sun shadow fit to the cluster plus its ground catch area. ---
        _lightVp = ShadowMap.LightViewProjection(center, radius * 1.5f, s.SunDirection);

        // --- Camera: low 3/4 view so the ground recedes into fog and shadows read. ---
        float fov = 42f * MathF.PI / 180f;
        float dist = radius / MathF.Sin(fov * 0.5f) * 1.5f;
        Vector3 dir = Vector3.Normalize(new Vector3(0.18f, 0.38f, 1.0f));
        Vector3 target = new(center.X, 0.55f, center.Z);
        _camera = new Camera(target + dir * dist, target, fov, (float)width / height, 0.05f, dist * 6f);
        if (lowSkyCamera)
        {
            // Eye ~0.5 m off the ground, looking toward the cluster but pitched 16 degrees up.
            Vector3 eye = new(center.X + 0.18f * dist * 0.7f, 0.5f, center.Z + dist * 0.7f);
            float pitch = 16f * MathF.PI / 180f;
            Vector3 fwd = new(0f, MathF.Sin(pitch), -MathF.Cos(pitch));
            _camera = new Camera(eye, eye + fwd * 10f, fov, (float)width / height, 0.05f, dist * 6f);
        }

        // --- Point lights (spells light the scene): warm on the orb, cool and violet elsewhere. ---
        _pointPos = new[]
        {
            new Vector3(2.7f, 1.3f, 0.6f),    // by the emissive orb
            new Vector3(-1.0f, 1.5f, -0.6f),  // cool
            new Vector3(1.6f, 1.3f, -0.3f),   // violet
        };
        _pointColor = new[]
        {
            new Vector3(2.6f, 1.3f, 0.45f),
            new Vector3(0.30f, 0.65f, 1.5f),
            new Vector3(0.95f, 0.30f, 1.35f),
        };

        // Precompute MVPs (camera and lights are fixed).
        Matrix4x4 vp = _camera.ViewProjection;
        _groundMvp = _groundModel * vp;
        for (int i = 0; i < _spheres.Length; i++)
        {
            _sphereMvp[i] = _sphereModels[i] * vp;
            _sphereLightMvp[i] = _sphereModels[i] * _lightVp;
        }
    }

    public void DrawDepth(PainterlyProgram program)
    {
        // Casters: the spheres only (the ground receives, it does not cast).
        for (int i = 0; i < _spheres.Length; i++)
        {
            program.SetMatrices(_sphereLightMvp[i], _sphereModels[i], 2);
            _spheres[i].Draw();
        }
    }

    public void DrawOpaque(PainterlyProgram program)
    {
        // Ground: lit, no back-face cull (flat plane), no outline.
        Gl.Gl.glDisable(Gl.Gl.CULL_FACE);
        Gl.Gl.glDepthFunc(Gl.Gl.LEQUAL);
        program.SetMaterial(Vector4.One, Vector3.Zero, 0f);
        program.SetMatrices(_groundMvp, _groundModel, 0);
        _ground.Draw();

        for (int i = 0; i < _spheres.Length; i++)
        {
            // Outline pass (inverted hull: keep expanded back faces).
            Gl.Gl.glEnable(Gl.Gl.CULL_FACE);
            Gl.Gl.glCullFace(Gl.Gl.FRONT);
            Gl.Gl.glFrontFace(Gl.Gl.CCW);
            Gl.Gl.glDepthFunc(Gl.Gl.LEQUAL);
            program.SetMatrices(_sphereMvp[i], _sphereModels[i], 1);
            _spheres[i].Draw();

            // Lit pass.
            Gl.Gl.glCullFace(Gl.Gl.BACK);
            program.SetMaterial(Vector4.One, _sphereEmission[i], _sphereRim[i]);
            program.SetMatrices(_sphereMvp[i], _sphereModels[i], 0);
            _spheres[i].Draw();
        }

        // Named-empty stages: worker 3 owns these, not E1.
        ParticleStage();
        TextStage();
    }

    /// <summary>NAMED NO-OP: GPU particle billboards/ribbons (spec 2.8) land here. Not E1.</summary>
    private static void ParticleStage() { }

    /// <summary>NAMED NO-OP: screen-space text from the glyph atlas (spec 2.12) lands here. Not E1.</summary>
    private static void TextStage() { }

    private static Mesh BuildStoneGround(Vector3 center, float extent)
    {
        float y = 0f;
        var col = new Vector4(0.46f, 0.43f, 0.38f, 1f); // worn pale stone
        MeshVertex V(float x, float z) => new()
        {
            Position = new Vector3(center.X + x, y, center.Z + z),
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
            Name = "e1_ground",
            BoundsMin = new Vector3(center.X - extent, y, center.Z - extent),
            BoundsMax = new Vector3(center.X + extent, y, center.Z + extent),
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _ground.Dispose();
        foreach (var m in _spheres) m?.Dispose();
    }
}
