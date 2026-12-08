using System.Numerics;

namespace ArcanaDuel.Render.Tests;

/// <summary>Demo sculpts used by tests and the OBJ dumps.</summary>
internal static class SampleSculpts
{
    public static readonly Vector4 Red = new(0.85f, 0.12f, 0.10f, 1f);
    public static readonly Vector4 Blue = new(0.10f, 0.20f, 0.85f, 1f);
    public static readonly Vector4 Skin = new(0.92f, 0.76f, 0.62f, 1f);
    public static readonly Vector4 Robe = new(0.30f, 0.55f, 0.35f, 1f);
    public static readonly Vector4 Brown = new(0.45f, 0.32f, 0.20f, 1f);

    public static SphereNode Sphere(float r = 1f, Vector4? color = null, int bone = 0) =>
        new() { Radius = r, Color = color ?? Vector4.One, BoneId = bone };

    /// <summary>Two offset, differently-coloured spheres joined by a union.</summary>
    public static CombineNode TwoColorUnion(float blendRadius)
    {
        var a = new SphereNode { Radius = 0.6f, Pose = Pose.At(new Vector3(-0.35f, 0f, 0f)), Color = Red, BoneId = 1 };
        var b = new SphereNode { Radius = 0.6f, Pose = Pose.At(new Vector3(0.35f, 0f, 0f)), Color = Blue, BoneId = 2 };
        return new CombineNode(CombineOp.Union, a, b, blendRadius);
    }

    /// <summary>A stubby posed body: torso, head, mirrored arms and legs.</summary>
    public static SculptNode TestFigure()
    {
        const float blend = 0.09f;

        var torso = new EllipsoidNode { Radii = new Vector3(0.36f, 0.5f, 0.26f), Pose = Pose.At(new Vector3(0f, 1.05f, 0f)), Color = Robe, BoneId = 0 };
        var head = new SphereNode { Radius = 0.34f, Pose = Pose.At(new Vector3(0f, 1.8f, 0f)), Color = Skin, BoneId = 1 };

        // Right arm/leg only; MirrorNode makes the left side and remaps its bones.
        var armR = new CapsuleNode { A = new Vector3(0.3f, 1.35f, 0f), B = new Vector3(0.62f, 0.75f, 0.05f), Radius = 0.12f, Color = Robe, BoneId = 3 };
        var legR = new CapsuleNode { A = new Vector3(0.17f, 0.7f, 0f), B = new Vector3(0.2f, 0.05f, 0f), Radius = 0.14f, Color = Brown, BoneId = 5 };

        var arms = new MirrorNode(armR, Vector3.UnitX, blend, mirroredBoneOffset: 10);
        var legs = new MirrorNode(legR, Vector3.UnitX, blend, mirroredBoneOffset: 10);

        var body = new CombineNode(CombineOp.Union, torso, head, blend);
        body = new CombineNode(CombineOp.Union, body, arms, blend);
        body = new CombineNode(CombineOp.Union, body, legs, blend);
        return body;
    }
}
