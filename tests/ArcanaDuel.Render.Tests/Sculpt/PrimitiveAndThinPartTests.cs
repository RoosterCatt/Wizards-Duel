using System.Numerics;

namespace ArcanaDuel.Render.Tests;

public class PrimitiveAndThinPartTests
{
    [Fact]
    public void Sphere_Distance_Is_Signed_Correctly()
    {
        var s = new SphereNode { Radius = 2f };
        Assert.Equal(-2f, s.Distance(Vector3.Zero), 3);
        Assert.Equal(0f, s.Distance(new Vector3(2f, 0f, 0f)), 3);
        Assert.Equal(1f, s.Distance(new Vector3(3f, 0f, 0f)), 3);
    }

    [Fact]
    public void Posed_Sphere_Translates_And_Scales_Distance()
    {
        var s = new SphereNode { Radius = 1f, Pose = new Pose(new Vector3(5f, 0f, 0f), Quaternion.Identity, 2f) };
        // Scaled radius is 2 about centre (5,0,0).
        Assert.Equal(-2f, s.Distance(new Vector3(5f, 0f, 0f)), 3);
        Assert.Equal(0f, s.Distance(new Vector3(7f, 0f, 0f)), 3);
    }

    [Fact]
    public void Subtract_Carves_A_Hole()
    {
        var body = new SphereNode { Radius = 1f };
        var hole = new SphereNode { Radius = 0.5f, Pose = Pose.At(new Vector3(1f, 0f, 0f)) };
        var cut = new CombineNode(CombineOp.Subtract, body, hole);
        // A point just inside the big sphere but inside the hole is now OUTSIDE.
        Assert.True(cut.Distance(new Vector3(0.9f, 0f, 0f)) > 0f);
        // A point on the far side is still inside.
        Assert.True(cut.Distance(new Vector3(-0.5f, 0f, 0f)) < 0f);
    }

    [Fact]
    public void PlaneCut_Removes_One_Side()
    {
        var s = new SphereNode { Radius = 1f };
        var cut = new PlaneCutNode(s, Vector3.UnitX, 0f); // keep x <= 0
        Assert.True(cut.Distance(new Vector3(-0.5f, 0f, 0f)) < 0f);
        Assert.True(cut.Distance(new Vector3(0.5f, 0f, 0f)) > 0f);
    }

    [Fact]
    public void Mirror_Reflects_The_Child()
    {
        var right = new SphereNode { Radius = 0.3f, Pose = Pose.At(new Vector3(1f, 0f, 0f)) };
        var mir = new MirrorNode(right, Vector3.UnitX);
        Assert.True(mir.Distance(new Vector3(1f, 0f, 0f)) < 0f);  // original
        Assert.True(mir.Distance(new Vector3(-1f, 0f, 0f)) < 0f); // reflected
    }

    [Fact]
    public void Revolve_And_Extrude_Mesh_Cleanly()
    {
        var rev = new RevolveNode();
        Mesh rm = SurfaceNetsMesher.Mesh(rev, new DetailSettings(0.05f), "rev");
        Assert.True(rm.Vertices.Length > 0);
        Assert.Equal(0, MeshAsserts.NonManifoldEdges(rm));

        var ext = new ExtrudeNode();
        Mesh em = SurfaceNetsMesher.Mesh(ext, new DetailSettings(0.05f), "ext");
        Assert.True(em.Vertices.Length > 0);
        Assert.Equal(0, MeshAsserts.NonManifoldEdges(em));
    }

    [Fact]
    public void CurveTube_Meshes_Cleanly()
    {
        var tube = new CurveTubeNode
        {
            Points = [new(0f, 0f, 0f), new(0.3f, 0.5f, 0f), new(0f, 1f, 0.2f)],
            Radii = [0.2f, 0.12f, 0.05f],
        };
        Mesh m = SurfaceNetsMesher.Mesh(tube, new DetailSettings(0.04f), "tube");
        Assert.True(m.Vertices.Length > 0);
        Assert.Equal(0, MeshAsserts.NonManifoldEdges(m));
    }

    [Theory]
    [MemberData(nameof(ThinParts))]
    public void ThinPart_Has_Unit_Normals_And_Unit_Weights(Mesh m)
    {
        Assert.True(m.Vertices.Length > 0);
        Assert.Equal(0, m.Indices.Length % 3);
        foreach (MeshVertex v in m.Vertices)
        {
            Assert.True(MathF.Abs(v.Normal.Length() - 1f) < 1e-3f, $"normal not unit: {v.Normal}");
            float sum = v.BoneWeights.X + v.BoneWeights.Y + v.BoneWeights.Z + v.BoneWeights.W;
            Assert.True(MathF.Abs(sum - 1f) < 1e-4f, $"weights sum = {sum}");
        }
    }

    public static IEnumerable<object[]> ThinParts()
    {
        yield return [ThinPartsFactory.Ribbon()];
        yield return [ThinPartsFactory.Sheet()];
        yield return [ThinPartsFactory.Lathe()];
    }

    private static class ThinPartsFactory
    {
        public static Mesh Ribbon() => global::ArcanaDuel.Render.ThinParts.Ribbon(
            [new(0f, 0f, 0f), new(0f, 0.5f, 0.1f), new(0f, 1f, 0f)], 0.1f, Vector3.UnitZ, SampleSculpts.Robe, 2);

        public static Mesh Sheet() => global::ArcanaDuel.Render.ThinParts.Sheet(1f, 1.5f, 6, 8, SampleSculpts.Robe, 3);

        public static Mesh Lathe() => global::ArcanaDuel.Render.ThinParts.Lathe(
            [new(0.1f, 0f), new(0.4f, 0.3f), new(0.3f, 0.8f), new(0f, 1f)], 24, SampleSculpts.Skin, 1);
    }
}
