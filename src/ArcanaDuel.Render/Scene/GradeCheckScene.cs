using System;
using System.Numerics;
using ArcanaDuel.Render.Frame;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Scene;

/// <summary>
/// The Step-1 grade-check measurement scene: flat cards facing the key light at known screen
/// positions (grey/white/black references and four school colours) plus one mid-grey sphere.
/// Deterministic; rendered through the real FrameGraph by GradeCheckTests, which reads the
/// pixels back and measures every patch. Not used by the game.
/// </summary>
public sealed unsafe class GradeCheckScene : IFrameScene, IDisposable
{
    public readonly record struct Patch(string Name, Vector3 Albedo, Vector3 Center);

    private readonly GlMesh[] _cards;
    private readonly GlMesh _ground;
    private readonly GlMesh _sphere;
    private readonly Matrix4x4 _sphereModel;
    private readonly Matrix4x4 _sphereMvp, _sphereLightMvp, _groundMvp;
    private readonly Matrix4x4[] _cardMvp;
    private readonly Camera _camera;
    private readonly PainterlySettings _settings;
    private readonly Matrix4x4 _lightVp;
    private readonly Vector3[] _noPos = Array.Empty<Vector3>();

    public Patch[] Patches { get; }
    public Vector3 SphereCenter { get; }
    public float SphereRadius { get; }
    /// <summary>Sphere surface normals whose lit / shadow-side pixels are sampled.</summary>
    public Vector3 LitNormal { get; }
    public Vector3 ShadowNormal { get; }

    public Camera Camera => _camera;
    public PainterlySettings Settings => _settings;
    public Matrix4x4 LightViewProj => _lightVp;
    public ReadOnlySpan<Vector3> PointLightPositions => _noPos;
    public ReadOnlySpan<Vector3> PointLightColors => _noPos;

    public GradeCheckScene(int width, int height)
    {
        var s = PainterlySettings.GoldenKey;
        s.Outline = false;
        _settings = s;
        Vector3 L = Vector3.Normalize(s.SunDirection);

        // Card plane faces the key light exactly (N = L, N.L = 1).
        Vector3 T = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, L));   // horizontal in-plane axis
        Vector3 U = Vector3.Normalize(Vector3.Cross(L, T));               // in-plane up
        if (U.Y < 0) U = -U;

        var defs = new (string name, Vector3 albedo, int col, int row)[]
        {
            ("Fire red (0.72,0.11,0.08)",   new Vector3(0.72f, 0.11f, 0.08f), 0, 0),
            ("Ice blue (0.34,0.52,0.82)",   new Vector3(0.34f, 0.52f, 0.82f), 1, 0),
            ("Storm violet (0.42,0.18,0.62)", new Vector3(0.42f, 0.18f, 0.62f), 2, 0),
            ("Life green (0.22,0.48,0.25)", new Vector3(0.22f, 0.48f, 0.25f), 3, 0),
            ("18% grey card (0.18)",        new Vector3(0.18f), 0, 1),
            ("White card (0.90)",           new Vector3(0.90f), 1, 1),
            ("Black card (0.02)",           new Vector3(0.02f), 2, 1),
        };

        Vector3 gridCenter = new(0f, 1.5f, 0f);
        const float pitch = 1.25f, half = 0.5f;
        var cards = new System.Collections.Generic.List<GlMesh>();
        var patches = new System.Collections.Generic.List<Patch>();
        for (int i = 0; i < defs.Length; i++)
        {
            var d = defs[i];
            Vector3 c = gridCenter + T * ((d.col - 1.5f) * pitch) + U * ((d.row - 0.5f) * pitch);
            patches.Add(new Patch(d.name, d.albedo, c));
            cards.Add(new GlMesh(Quad(c, T * half, U * half, L, new Vector4(d.albedo, 1f), "card")));
        }

        _ground = new GlMesh(Quad(new Vector3(0f, 0f, 0f), new Vector3(40f, 0f, 0f), new Vector3(0f, 0f, 40f),
            Vector3.UnitY, new Vector4(0.18f, 0.18f, 0.18f, 1f), "gc_ground"));

        // Mid sphere: linear 0.18 grey, standing on the ground beside the card grid.
        SphereRadius = 0.85f;
        SphereCenter = new Vector3(0f, SphereRadius, 0f) + T * 3.9f;
        var node = new SphereNode { Radius = SphereRadius, Color = new Vector4(0.18f, 0.18f, 0.18f, 1f), BoneId = 0 };
        _sphere = new GlMesh(SurfaceNetsMesher.Mesh(node, new DetailSettings(0.03f), "gc_sphere"));
        _sphereModel = Matrix4x4.CreateTranslation(SphereCenter);

        // Camera sits ~65 degrees round the sun azimuth so the card speculars stay out of
        // the patch centres, and so the sphere's shadow-side normal is still visible.
        var Lh = Vector3.Normalize(new Vector3(L.X, 0f, L.Z));
        float az = 65f * MathF.PI / 180f;
        var vh = new Vector3(Lh.X * MathF.Cos(az) - Lh.Z * MathF.Sin(az), 0f, Lh.X * MathF.Sin(az) + Lh.Z * MathF.Cos(az));
        float elev = 28f * MathF.PI / 180f;
        Vector3 vdir = Vector3.Normalize(new Vector3(vh.X * MathF.Cos(elev), MathF.Sin(elev), vh.Z * MathF.Cos(elev)));
        Vector3 target = new Vector3(0f, 1.3f, 0f) + T * 1.9f;
        _camera = new Camera(target + vdir * 10.5f, target, 36f * MathF.PI / 180f, (float)width / height, 0.05f, 120f);

        // Fog check: the same Fire-red albedo on a card ~3.5 m and a card ~15 m from the camera
        // (cards face the key, so lighting is identical; only distance differs).
        Vector3 eye = _camera.Eye;
        Vector3 fh = Vector3.Normalize(new Vector3(target.X - eye.X, 0f, target.Z - eye.Z));
        Vector3 rh = Vector3.Cross(fh, Vector3.UnitY);
        foreach (var (label, dist, lat, y, halfSize) in new[]
        {
            ("Fire red NEAR (3.5 m from camera)", 3.5f, -1.3f, 4.2f, 0.30f),
            ("Fire red FAR (15 m from camera)", 15f, 5.5f, 1.0f, 1.00f),
        })
        {
            float dy = eye.Y - y;
            float dh = MathF.Sqrt(MathF.Max(dist * dist - dy * dy - lat * lat, 0f));
            Vector3 c = new Vector3(eye.X, y, eye.Z) + fh * dh + rh * lat;
            var albedo = new Vector3(0.72f, 0.11f, 0.08f);
            patches.Add(new Patch(label, albedo, c));
            cards.Add(new GlMesh(Quad(c, T * halfSize, U * halfSize, L, new Vector4(albedo, 1f), "fogcard")));
        }
        _cards = cards.ToArray();
        Patches = patches.ToArray();

        // Sphere normals measured: N = L (lit) and N 100 degrees round from L toward the camera (shadow).
        Vector3 vProj = Vector3.Normalize(vdir - L * Vector3.Dot(vdir, L));
        LitNormal = L;
        float th = 100f * MathF.PI / 180f;
        ShadowNormal = Vector3.Normalize(L * MathF.Cos(th) + vProj * MathF.Sin(th));

        _lightVp = ShadowMap.LightViewProjection(new Vector3(0f, 1.2f, 0f) + T * 1.0f, 6.5f, s.SunDirection);

        Matrix4x4 vp = _camera.ViewProjection;
        _groundMvp = vp;
        _sphereMvp = _sphereModel * vp;
        _sphereLightMvp = _sphereModel * _lightVp;
        _cardMvp = new Matrix4x4[_cards.Length];
        for (int i = 0; i < _cards.Length; i++) _cardMvp[i] = vp;
    }

    private static Mesh Quad(Vector3 c, Vector3 ax, Vector3 ay, Vector3 n, Vector4 color, string name)
    {
        MeshVertex V(Vector3 p) => new()
        {
            Position = p, Normal = n, Color = color, Occlusion = 1f, Uv = Vector2.Zero,
            BoneIndices = 0, BoneWeights = new Vector4(1, 0, 0, 0),
        };
        return new Mesh
        {
            Vertices = new[] { V(c - ax - ay), V(c + ax - ay), V(c + ax + ay), V(c - ax + ay) },
            Indices = new uint[] { 0, 1, 2, 0, 2, 3 },
            Name = name,
            BoundsMin = c - new Vector3(1f), BoundsMax = c + new Vector3(1f),
        };
    }

    public void DrawDepth(PainterlyProgram program)
    {
        program.SetMatrices(_sphereLightMvp, _sphereModel, 2);
        _sphere.Draw();
    }

    public void DrawOpaque(PainterlyProgram program)
    {
        Gl.Gl.glDisable(Gl.Gl.CULL_FACE);
        Gl.Gl.glDepthFunc(Gl.Gl.LEQUAL);
        program.SetMaterial(Vector4.One, Vector3.Zero, 0f);
        program.SetMatrices(_groundMvp, Matrix4x4.Identity, 0);
        _ground.Draw();
        for (int i = 0; i < _cards.Length; i++)
        {
            program.SetMatrices(_cardMvp[i], Matrix4x4.Identity, 0);
            _cards[i].Draw();
        }
        Gl.Gl.glEnable(Gl.Gl.CULL_FACE);
        Gl.Gl.glCullFace(Gl.Gl.BACK);
        program.SetMaterial(Vector4.One, Vector3.Zero, 0.4f);
        program.SetMatrices(_sphereMvp, _sphereModel, 0);
        _sphere.Draw();
    }

    public void Dispose()
    {
        foreach (var c in _cards) c.Dispose();
        _ground.Dispose();
        _sphere.Dispose();
    }
}
