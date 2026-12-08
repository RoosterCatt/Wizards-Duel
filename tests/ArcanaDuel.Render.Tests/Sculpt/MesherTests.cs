using System.Numerics;

namespace ArcanaDuel.Render.Tests;

public class MesherTests
{
    private static readonly DetailSettings Detail = new(0.05f);

    [Fact]
    public void Sphere_Is_Watertight()
    {
        Mesh m = SurfaceNetsMesher.Mesh(SampleSculpts.Sphere(1f), Detail, "sphere");
        Assert.True(m.Vertices.Length > 100);
        Assert.Equal(0, MeshAsserts.NonManifoldEdges(m));
    }

    [Fact]
    public void Sphere_Normals_Point_Radially_Outward()
    {
        Mesh m = SurfaceNetsMesher.Mesh(SampleSculpts.Sphere(1f), Detail, "sphere");
        double sum = 0;
        foreach (MeshVertex v in m.Vertices)
        {
            Vector3 radial = Vector3.Normalize(v.Position);
            sum += Vector3.Dot(radial, v.Normal);
        }

        double avg = sum / m.Vertices.Length;
        Assert.True(avg > 0.9, $"avg radial dot = {avg:F4}");
    }

    [Fact]
    public void Sphere_Bounds_Match_Primitive()
    {
        Mesh m = SurfaceNetsMesher.Mesh(SampleSculpts.Sphere(1f), Detail, "sphere");
        float tol = Detail.VoxelSize * 1.5f;
        Assert.True((m.BoundsMin - new Vector3(-1f)).Length() < tol, $"min {m.BoundsMin}");
        Assert.True((m.BoundsMax - new Vector3(1f)).Length() < tol, $"max {m.BoundsMax}");
    }

    [Fact]
    public void Smooth_Union_Blends_Colour_At_Join()
    {
        Mesh m = SurfaceNetsMesher.Mesh(SampleSculpts.TwoColorUnion(0.35f), Detail, "smooth");
        int mixed = 0;
        foreach (MeshVertex v in m.Vertices)
        {
            // A blended vertex carries BOTH red and blue in a middle range.
            if (v.Color.X is > 0.15f and < 0.85f && v.Color.Z is > 0.15f and < 0.85f)
            {
                mixed++;
            }
        }

        Assert.True(mixed > 0, "smooth union produced no colour-blended vertices");
    }

    [Fact]
    public void Hard_Union_Keeps_Colour_Crisp()
    {
        Mesh m = SurfaceNetsMesher.Mesh(SampleSculpts.TwoColorUnion(0f), Detail, "hard");
        foreach (MeshVertex v in m.Vertices)
        {
            bool red = v.Color.X > 0.8f && v.Color.Z < 0.2f;
            bool blue = v.Color.Z > 0.8f && v.Color.X < 0.2f;
            Assert.True(red || blue, $"hard seam vertex is blended: {v.Color}");
        }
    }

    [Fact]
    public void Bone_Weights_Sum_To_One()
    {
        Mesh m = SurfaceNetsMesher.Mesh(SampleSculpts.TwoColorUnion(0.35f), Detail, "weights");
        foreach (MeshVertex v in m.Vertices)
        {
            Vector4 w = v.BoneWeights;
            float sum = w.X + w.Y + w.Z + w.W;
            Assert.True(MathF.Abs(sum - 1f) < 1e-4f, $"weights sum = {sum}");
        }
    }

    [Fact]
    public void Smooth_Join_Blends_Two_Bones()
    {
        Mesh m = SurfaceNetsMesher.Mesh(SampleSculpts.TwoColorUnion(0.35f), Detail, "bones");
        int blended = 0;
        foreach (MeshVertex v in m.Vertices)
        {
            Vector4 w = v.BoneWeights;
            int nonzero = 0;
            if (w.X > 0.01f) nonzero++;
            if (w.Y > 0.01f) nonzero++;
            if (w.Z > 0.01f) nonzero++;
            if (w.W > 0.01f) nonzero++;
            if (nonzero >= 2) blended++;
        }

        Assert.True(blended > 0, "no vertex blends two bones across the smooth join");
    }

    [Fact]
    public void AO_Darkens_The_Concave_Crease()
    {
        Mesh sphere = SurfaceNetsMesher.Mesh(SampleSculpts.Sphere(0.6f), Detail, "sphere");
        Mesh union = SurfaceNetsMesher.Mesh(SampleSculpts.TwoColorUnion(0.25f), Detail, "union");

        float sphereMin = 1f;
        foreach (MeshVertex v in sphere.Vertices)
        {
            sphereMin = MathF.Min(sphereMin, v.Occlusion);
        }

        float unionMin = 1f;
        foreach (MeshVertex v in union.Vertices)
        {
            unionMin = MathF.Min(unionMin, v.Occlusion);
        }

        Assert.True(sphereMin > 0.9f, $"convex sphere should stay lit, min AO = {sphereMin:F3}");
        Assert.True(unionMin < sphereMin, $"crease AO {unionMin:F3} not darker than sphere {sphereMin:F3}");
    }

    [Fact]
    public void Detail_Setting_Controls_Resolution()
    {
        Mesh coarse = SurfaceNetsMesher.Mesh(SampleSculpts.Sphere(1f), DetailSettings.Coarse, "coarse");
        Mesh fine = SurfaceNetsMesher.Mesh(SampleSculpts.Sphere(1f), DetailSettings.Fine, "fine");
        Assert.True(fine.Vertices.Length > coarse.Vertices.Length * 2,
            $"fine {fine.Vertices.Length} vs coarse {coarse.Vertices.Length}");
    }

    [Fact]
    public void TestFigure_Is_Watertight_And_Weighted()
    {
        Mesh m = SurfaceNetsMesher.Mesh(SampleSculpts.TestFigure(), new DetailSettings(0.05f), "figure");
        Assert.Equal(0, MeshAsserts.NonManifoldEdges(m));
        foreach (MeshVertex v in m.Vertices)
        {
            float sum = v.BoneWeights.X + v.BoneWeights.Y + v.BoneWeights.Z + v.BoneWeights.W;
            Assert.True(MathF.Abs(sum - 1f) < 1e-4f);
        }
    }
}
