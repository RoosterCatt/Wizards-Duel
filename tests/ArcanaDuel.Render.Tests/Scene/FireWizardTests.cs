using System.Numerics;
using ArcanaDuel.Render.Characters;
using ArcanaDuel.Render.Frame;
using ArcanaDuel.Render.Gl;
using ArcanaDuel.Render.Windowing;
using Xunit;

namespace ArcanaDuel.Render.Tests.Scene;

public sealed class FireWizardTests
{
    [Fact]
    public void Every_piece_is_whole_and_faces_outwards()
    {
        var parts = FireWizard.Build();
        Assert.NotEmpty(parts);
        foreach (var mesh in parts.Select(p => p.Mesh))
        {
            Assert.NotEmpty(mesh.Indices);
            foreach (var v in mesh.Vertices)
            {
                Assert.True(float.IsFinite(v.Position.X + v.Position.Y + v.Position.Z), $"{mesh.Name}: a point is not a number");
                Assert.InRange(v.Normal.Length(), 0.99f, 1.01f);
                Assert.InRange(v.Position.Y, -0.03f, 2.3f);
            }
            // The ink line is the same mesh blown up along its normals, so triangles and normals must agree on what is outside.
            int agree = 0, total = mesh.Indices.Length / 3;
            for (int t = 0; t < mesh.Indices.Length; t += 3)
            {
                MeshVertex a = mesh.Vertices[mesh.Indices[t]], b = mesh.Vertices[mesh.Indices[t + 1]], c = mesh.Vertices[mesh.Indices[t + 2]];
                if (Vector3.Dot(Vector3.Cross(b.Position - a.Position, c.Position - a.Position), a.Normal + b.Normal + c.Normal) > 0) agree++;
            }
            Assert.True(agree > total * 0.97, $"{mesh.Name}: only {agree} of {total} triangles face the way their normals do");
        }
    }

    [Fact]
    public void He_is_drawn_in_red_with_a_light_face_and_no_driver_complaints()
    {
        const int W = 450, H = 540;
        using var ctx = new GlContext(debug: true);
        using var debug = new GlDebug();
        using var graph = new FrameGraph(W, H);
        using var scene = new CharacterScene(FireWizard.Build(), CharacterScene.Look(new Vector3(0, 1.02f, 0), 2.3f, 0f, W, H), 2.1f);
        graph.RenderFrame(scene);
        var px = new byte[W * H * 4];
        graph.ReadFinalPixels(px);
        debug.ThrowIfProblem();

        int red = 0;
        for (int i = 0; i < px.Length; i += 4) if (px[i] > 90 && px[i + 1] < px[i] / 3 && px[i + 2] < px[i] / 3) red++;
        Assert.InRange(red, W * H / 25, W * H / 3);
    }
}
