using System;
using System.Numerics;
using ArcanaDuel.Render.Gl;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Render.Scene;

/// <summary>
/// Headless previews of the sculpting kit through the painterly lit path: builds a sculpt,
/// meshes it with <see cref="SurfaceNetsMesher"/>, rests it on a dark ground, and renders a
/// 3/4 view (golden key light) with an inverted-hull outline. Used to judge whether the
/// mesher is good enough for E2.
/// </summary>
public static class SculptPreviewScene
{
    private static readonly Vector4 Red = new(0.85f, 0.12f, 0.10f, 1f);
    private static readonly Vector4 Blue = new(0.10f, 0.20f, 0.85f, 1f);
    private static readonly Vector4 Skin = new(0.92f, 0.76f, 0.62f, 1f);
    private static readonly Vector4 Robe = new(0.30f, 0.55f, 0.35f, 1f);
    private static readonly Vector4 Brown = new(0.45f, 0.32f, 0.20f, 1f);

    public static readonly Vector4 ClearColor = new(0.06f, 0.07f, 0.09f, 1f);

    // ---- sculpts (built from the public kit; a mirror of the test SampleSculpts) ----

    public static SculptNode Sphere() =>
        new SphereNode { Radius = 0.9f, Color = new Vector4(0.80f, 0.45f, 0.25f, 1f), BoneId = 0 };

    public static SculptNode TwoColorUnion() =>
        new CombineNode(CombineOp.Union,
            new SphereNode { Radius = 0.6f, Pose = Pose.At(new Vector3(-0.35f, 0f, 0f)), Color = Red, BoneId = 1 },
            new SphereNode { Radius = 0.6f, Pose = Pose.At(new Vector3(0.35f, 0f, 0f)), Color = Blue, BoneId = 2 },
            0.25f);

    public static SculptNode TestFigure()
    {
        const float blend = 0.09f;
        var torso = new EllipsoidNode { Radii = new Vector3(0.36f, 0.5f, 0.26f), Pose = Pose.At(new Vector3(0f, 1.05f, 0f)), Color = Robe, BoneId = 0 };
        var head = new SphereNode { Radius = 0.34f, Pose = Pose.At(new Vector3(0f, 1.8f, 0f)), Color = Skin, BoneId = 1 };
        var armR = new CapsuleNode { A = new Vector3(0.3f, 1.35f, 0f), B = new Vector3(0.62f, 0.75f, 0.05f), Radius = 0.12f, Color = Robe, BoneId = 3 };
        var legR = new CapsuleNode { A = new Vector3(0.17f, 0.7f, 0f), B = new Vector3(0.2f, 0.05f, 0f), Radius = 0.14f, Color = Brown, BoneId = 5 };
        var arms = new MirrorNode(armR, Vector3.UnitX, blend, mirroredBoneOffset: 10);
        var legs = new MirrorNode(legR, Vector3.UnitX, blend, mirroredBoneOffset: 10);
        var body = new CombineNode(CombineOp.Union, torso, head, blend);
        body = new CombineNode(CombineOp.Union, body, arms, blend);
        body = new CombineNode(CombineOp.Union, body, legs, blend);
        return body;
    }

    /// <summary>Render one sculpt at a yaw angle and write a PNG. Returns the pixels.</summary>
    public static byte[] RenderSculptToPng(
        GlContext context, SculptNode node, DetailSettings detail,
        int width, int height, string path, float yawDegrees = 0f, GlDebug? debug = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        Mesh mesh = SurfaceNetsMesher.Mesh(node, detail, "preview");
        byte[] pixels = RenderMeshesToPixels(width, height, yawDegrees, debug, (mesh, true));
        Png.PngWriter.WriteFile(path, pixels, width, height);
        return pixels;
    }

    /// <summary>
    /// Render a set of meshes (each flagged rest-on-ground) over a dark ground plane and
    /// return top-down RGBA8 pixels. Meshes are yaw-rotated about their own vertical centre.
    /// </summary>
    public static unsafe byte[] RenderMeshesToPixels(
        int width, int height, float yawDegrees, GlDebug? debug, params (Mesh mesh, bool onGround)[] meshes)
    {
        using var program = new PainterlyProgram();
        using var fbo = new GlFramebuffer(width, height);

        // Frame the camera from the combined, yaw-applied bounds.
        float yaw = yawDegrees * MathF.PI / 180f;
        Matrix4x4 rot = Matrix4x4.CreateRotationY(yaw);

        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        var models = new Matrix4x4[meshes.Length];
        var glMeshes = new GlMesh[meshes.Length];
        try
        {
            for (int i = 0; i < meshes.Length; i++)
            {
                Mesh m = meshes[i].mesh;
                Vector3 c = (m.BoundsMin + m.BoundsMax) * 0.5f;
                float restY = meshes[i].onGround ? m.BoundsMin.Y : c.Y;
                // Centre x/z over origin, drop to ground, then yaw about the vertical axis.
                Matrix4x4 place = Matrix4x4.CreateTranslation(-c.X, -restY, -c.Z);
                Matrix4x4 model = place * rot;
                models[i] = model;
                glMeshes[i] = new GlMesh(m);

                // Accumulate transformed bounds (8 corners).
                for (int k = 0; k < 8; k++)
                {
                    var corner = new Vector3(
                        (k & 1) == 0 ? m.BoundsMin.X : m.BoundsMax.X,
                        (k & 2) == 0 ? m.BoundsMin.Y : m.BoundsMax.Y,
                        (k & 4) == 0 ? m.BoundsMin.Z : m.BoundsMax.Z);
                    Vector3 w = Vector3.Transform(corner, model);
                    min = Vector3.Min(min, w);
                    max = Vector3.Max(max, w);
                }
            }

            Vector3 center = (min + max) * 0.5f;
            float radius = MathF.Max(0.1f, (max - min).Length() * 0.5f);

            float fov = 42f * MathF.PI / 180f;
            float dist = radius / MathF.Sin(fov * 0.5f) * 1.25f;
            Vector3 dir = Vector3.Normalize(new Vector3(0.65f, 0.45f, 1.0f)); // 3/4 view
            Vector3 eye = center + dir * dist;
            var camera = new Camera(eye, center, fov, (float)width / height, 0.05f, dist * 4f);

            using var ground = new GlMesh(BuildGround(min, max));
            Matrix4x4 groundModel = Matrix4x4.Identity;

            fbo.Bind();
            Gl.Gl.glEnable(Gl.Gl.DEPTH_TEST);
            Gl.Gl.glClearColor(ClearColor.X, ClearColor.Y, ClearColor.Z, ClearColor.W);
            Gl.Gl.glClear(Gl.Gl.COLOR_BUFFER_BIT | Gl.Gl.DEPTH_BUFFER_BIT);

            var settings = PainterlySettings.GoldenKey;
            program.Use();
            program.SetFrame(camera, settings);

            // Ground: lit only, no outline.
            DrawGroundLit(program, ground, camera.Mvp(groundModel), groundModel);

            // Objects: inverted-hull outline pass, then lit pass.
            for (int i = 0; i < meshes.Length; i++)
            {
                Matrix4x4 mvp = camera.Mvp(models[i]);
                DrawOutline(program, glMeshes[i], mvp, models[i], settings);
                DrawLit(program, glMeshes[i], mvp, models[i]);
            }

            byte[] pixels = new byte[width * height * 4];
            fbo.ReadPixelsTopDown(pixels);
            debug?.ThrowIfProblem();
            return pixels;
        }
        finally
        {
            for (int i = 0; i < glMeshes.Length; i++) glMeshes[i]?.Dispose();
        }
    }

    /// <summary>
    /// Block 2: render a sculpt on a ground plane with a real sun shadow (fitted 4096 PCF map)
    /// and height fog. Returns top-down RGBA8 pixels.
    /// </summary>
    public static unsafe byte[] RenderShadowedToPng(
        GlContext context, SculptNode node, DetailSettings detail,
        int width, int height, string path, GlDebug? debug = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        Mesh figureMesh = SurfaceNetsMesher.Mesh(node, detail, "preview");

        using var program = new PainterlyProgram();
        using var fbo = new GlFramebuffer(width, height);
        using var shadow = new ShadowMap(4096);

        // Rest the figure on the ground (min.Y -> 0), centred over x/z.
        Vector3 c = (figureMesh.BoundsMin + figureMesh.BoundsMax) * 0.5f;
        Matrix4x4 model = Matrix4x4.CreateTranslation(-c.X, -figureMesh.BoundsMin.Y, -c.Z);

        // World-space bounds of the placed figure.
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        for (int k = 0; k < 8; k++)
        {
            var corner = new Vector3(
                (k & 1) == 0 ? figureMesh.BoundsMin.X : figureMesh.BoundsMax.X,
                (k & 2) == 0 ? figureMesh.BoundsMin.Y : figureMesh.BoundsMax.Y,
                (k & 4) == 0 ? figureMesh.BoundsMin.Z : figureMesh.BoundsMax.Z);
            Vector3 w = Vector3.Transform(corner, model);
            min = Vector3.Min(min, w); max = Vector3.Max(max, w);
        }
        Vector3 center = (min + max) * 0.5f;
        float radius = MathF.Max(0.2f, (max - min).Length() * 0.5f);

        var settings = PainterlySettings.GoldenKey;
        settings.FogDensity = 0.012f;
        settings.FogHeight = 0.6f;
        settings.FogColor = new Vector3(0.24f, 0.25f, 0.30f);

        // Fit the shadow to the figure plus ground catch area.
        Matrix4x4 lightVp = ShadowMap.LightViewProjection(center, radius * 1.6f, settings.SunDirection);

        using var glFigure = new GlMesh(figureMesh);
        using var glGround = new GlMesh(BuildGround(min, max));
        Matrix4x4 groundModel = Matrix4x4.Identity;

        // --- Shadow depth pass: figure only (the caster). ---
        shadow.Begin();
        Gl.Gl.glEnable(Gl.Gl.DEPTH_TEST);
        Gl.Gl.glDepthFunc(Gl.Gl.LEQUAL);
        Gl.Gl.glEnable(Gl.Gl.CULL_FACE);
        Gl.Gl.glCullFace(Gl.Gl.BACK);
        Gl.Gl.glFrontFace(Gl.Gl.CCW);
        program.Use();
        program.SetMatrices(lightVp * model, model, 2);
        glFigure.Draw();
        shadow.End();

        // --- Main lit pass. Pull back and raise the eye so the ground and cast shadow show. ---
        float fov = 42f * MathF.PI / 180f;
        float dist = radius / MathF.Sin(fov * 0.5f) * 1.7f;
        Vector3 dir = Vector3.Normalize(new Vector3(0.6f, 0.52f, 1.0f));
        Vector3 target = new(center.X, center.Y * 0.5f, center.Z); // aim low to include ground
        var camera = new Camera(target + dir * dist, target, fov, (float)width / height, 0.05f, dist * 4f);

        fbo.Bind();
        Gl.Gl.glEnable(Gl.Gl.DEPTH_TEST);
        Gl.Gl.glClearColor(ClearColor.X, ClearColor.Y, ClearColor.Z, ClearColor.W);
        Gl.Gl.glClear(Gl.Gl.COLOR_BUFFER_BIT | Gl.Gl.DEPTH_BUFFER_BIT);

        program.Use();
        program.SetFrame(camera, settings);
        shadow.BindForReading(0);
        program.SetShadowAndFog(lightVp, shadow.TexelSize, enabled: true, unit: 0, settings);

        DrawGroundLit(program, glGround, camera.Mvp(groundModel), groundModel);
        Matrix4x4 mvp = camera.Mvp(model);
        DrawOutline(program, glFigure, mvp, model, settings);
        DrawLit(program, glFigure, mvp, model);

        byte[] pixels = new byte[width * height * 4];
        fbo.ReadPixelsTopDown(pixels);
        debug?.ThrowIfProblem();
        Png.PngWriter.WriteFile(path, pixels, width, height);
        return pixels;
    }

    private static unsafe void DrawLit(PainterlyProgram program, GlMesh mesh, Matrix4x4 mvp, Matrix4x4 model)
    {
        Gl.Gl.glEnable(Gl.Gl.CULL_FACE);
        Gl.Gl.glCullFace(Gl.Gl.BACK);
        Gl.Gl.glFrontFace(Gl.Gl.CCW);
        Gl.Gl.glDepthFunc(Gl.Gl.LEQUAL);
        program.SetMatrices(mvp, model, 0);
        mesh.Draw();
    }

    /// <summary>Lit draw for a flat plane (ground): no back-face culling so it shows from either side.</summary>
    private static unsafe void DrawGroundLit(PainterlyProgram program, GlMesh mesh, Matrix4x4 mvp, Matrix4x4 model)
    {
        Gl.Gl.glDisable(Gl.Gl.CULL_FACE);
        Gl.Gl.glDepthFunc(Gl.Gl.LEQUAL);
        program.SetMatrices(mvp, model, 0);
        mesh.Draw();
    }

    private static unsafe void DrawOutline(PainterlyProgram program, GlMesh mesh, Matrix4x4 mvp, Matrix4x4 model, in PainterlySettings s)
    {
        _ = s;
        Gl.Gl.glEnable(Gl.Gl.CULL_FACE);
        Gl.Gl.glCullFace(Gl.Gl.FRONT); // keep the expanded hull's back faces
        Gl.Gl.glFrontFace(Gl.Gl.CCW);
        Gl.Gl.glDepthFunc(Gl.Gl.LEQUAL);
        program.SetMatrices(mvp, model, 1);
        mesh.Draw();
    }

    /// <summary>A large dark ground quad at y = min.Y, sized to the scene.</summary>
    private static Mesh BuildGround(Vector3 min, Vector3 max)
    {
        float y = min.Y;
        Vector3 c = (min + max) * 0.5f;
        float ext = MathF.Max((max - min).Length(), 2f) * 3f;
        var col = new Vector4(0.20f, 0.19f, 0.17f, 1f); // worn mid stone, so shadows read

        MeshVertex V(float x, float z) => new()
        {
            Position = new Vector3(c.X + x, y, c.Z + z),
            Normal = Vector3.UnitY,
            Color = col,
            Occlusion = 1f,
            Uv = Vector2.Zero,
            BoneIndices = 0,
            BoneWeights = new Vector4(1, 0, 0, 0),
        };

        var verts = new[] { V(-ext, -ext), V(ext, -ext), V(ext, ext), V(-ext, ext) };
        var idx = new uint[] { 0, 1, 2, 0, 2, 3 };
        return new Mesh
        {
            Vertices = verts,
            Indices = idx,
            Name = "ground",
            BoundsMin = new Vector3(c.X - ext, y, c.Z - ext),
            BoundsMax = new Vector3(c.X + ext, y, c.Z + ext),
        };
    }
}
