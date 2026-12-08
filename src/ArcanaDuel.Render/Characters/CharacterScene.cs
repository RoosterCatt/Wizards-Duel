using System.Numerics;
using ArcanaDuel.Render.Frame;
using ArcanaDuel.Render.Gl;
using ArcanaDuel.Render.Scene;

namespace ArcanaDuel.Render.Characters;

/// <summary>One character on the stone ground in the game's own light, to look at him from any side.</summary>
public sealed unsafe class CharacterScene : IFrameScene, IDisposable
{
    private readonly GlMesh _ground = new(StoneGround.Build(Vector3.Zero, 30f));
    private readonly (GlMesh Mesh, CharacterPart Part)[] _parts;
    private readonly Matrix4x4 _viewProj;

    public Camera Camera { get; }
    public PainterlySettings Settings { get; }
    public Matrix4x4 LightViewProj { get; }
    public ReadOnlySpan<Vector3> PointLightPositions => Array.Empty<Vector3>();
    public ReadOnlySpan<Vector3> PointLightColors => Array.Empty<Vector3>();

    public CharacterScene(IReadOnlyList<CharacterPart> parts, Camera camera, float height, float lineWidth = 0.0065f)
    {
        Camera = camera;
        var s = PainterlySettings.GoldenKey;
        s.Outline = true;
        s.OutlineColor = new Vector4(0.045f, 0.016f, 0.010f, 1f);      // the brown pen of the 2D version, dark enough for this light
        s.OutlineWidth = lineWidth;
        s.BrushStrength = 0.06f;
        Settings = s;
        _viewProj = camera.ViewProjection;
        LightViewProj = ShadowMap.LightViewProjection(new Vector3(0, height / 2, 0), height * 0.75f, s.SunDirection);
        _parts = parts.Select(p => (new GlMesh(p.Mesh), p)).ToArray();
    }

    /// <summary>A camera that shows <paramref name="span"/> metres of height round a point, from an angle round the character.</summary>
    public static Camera Look(Vector3 at, float span, float degrees, int width, int height, float rise = 0.12f)
    {
        const float fov = 32f * MathF.PI / 180f;
        float a = degrees * MathF.PI / 180f, dist = span / 2 / MathF.Tan(fov / 2);
        Vector3 dir = Vector3.Normalize(new Vector3(MathF.Sin(a), rise, MathF.Cos(a)));
        return new Camera(at + dir * dist, at, fov, (float)width / height, 0.05f, dist + 60f);
    }

    public void DrawDepth(PainterlyProgram program)
    {
        foreach (var (mesh, part) in _parts)
        {
            if (!part.CastsShadow) continue;
            program.SetMatrices(LightViewProj, Matrix4x4.Identity, 2);
            mesh.Draw();
        }
    }

    public void DrawOpaque(PainterlyProgram program)
    {
        Gl.Gl.glDisable(Gl.Gl.CULL_FACE);
        Gl.Gl.glDepthFunc(Gl.Gl.LEQUAL);
        program.SetMaterial(Vector4.One, Vector3.Zero, 0f);
        program.SetMatrices(_viewProj, Matrix4x4.Identity, 0);
        _ground.Draw();

        Gl.Gl.glEnable(Gl.Gl.CULL_FACE);
        Gl.Gl.glFrontFace(Gl.Gl.CCW);
        Gl.Gl.glCullFace(Gl.Gl.FRONT);
        program.SetMatrices(_viewProj, Matrix4x4.Identity, 1);
        foreach (var (mesh, part) in _parts)
            if (part.Outline) mesh.Draw();

        Gl.Gl.glCullFace(Gl.Gl.BACK);
        program.SetMatrices(_viewProj, Matrix4x4.Identity, 0);
        foreach (var (mesh, part) in _parts)
        {
            program.SetMaterial(Vector4.One, part.Emission, 0.10f);
            mesh.Draw();
        }
    }

    public void Dispose()
    {
        _ground.Dispose();
        foreach (var (mesh, _) in _parts) mesh.Dispose();
    }
}
