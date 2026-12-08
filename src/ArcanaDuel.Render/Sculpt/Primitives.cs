using System.IO;
using System.Numerics;

namespace ArcanaDuel.Render;

/// <summary>Rigid pose plus uniform scale. Keeps the distance metric exact.</summary>
public readonly struct Pose
{
    public readonly Vector3 Translate;
    public readonly Quaternion Rotate;
    public readonly float Scale;

    public Pose(Vector3 translate, Quaternion rotate, float scale)
    {
        Translate = translate;
        Rotate = rotate;
        Scale = scale;
    }

    public static Pose Identity => new(Vector3.Zero, Quaternion.Identity, 1f);

    public static Pose At(Vector3 translate) => new(translate, Quaternion.Identity, 1f);

    public Vector3 ToLocal(in Vector3 p) =>
        Vector3.Transform(p - Translate, Quaternion.Conjugate(Rotate)) / Scale;

    public Vector3 ToWorld(in Vector3 local) =>
        Vector3.Transform(local * Scale, Rotate) + Translate;

    public void Write(BinaryWriter w)
    {
        w.Write(Translate.X); w.Write(Translate.Y); w.Write(Translate.Z);
        w.Write(Rotate.X); w.Write(Rotate.Y); w.Write(Rotate.Z); w.Write(Rotate.W);
        w.Write(Scale);
    }
}

/// <summary>
/// A leaf shape with a colour, material and bone id. Subclasses implement the
/// local-space distance; this base applies the pose and scale and bakes attributes.
/// </summary>
public abstract class PrimitiveNode : SculptNode
{
    public Pose Pose = Pose.Identity;
    public Vector4 Color = Vector4.One;
    public Material Material = new();
    public int BoneId;

    protected abstract float LocalDistance(in Vector3 lp);

    /// <summary>Local-space bounds before the pose is applied.</summary>
    protected abstract Aabb LocalBounds { get; }

    /// <summary>A shape type tag and parameters, for the cache hash.</summary>
    protected abstract void WriteShape(BinaryWriter w);

    public sealed override float Distance(in Vector3 p)
    {
        Vector3 lp = Pose.ToLocal(p);
        return LocalDistance(lp) * Pose.Scale;
    }

    public sealed override void SampleAttr(in Vector3 p, ref FieldAttr a)
    {
        a.Color = Color;
        a.AddBone(BoneId, 1f);
    }

    public sealed override Aabb Bounds
    {
        get
        {
            Aabb lb = LocalBounds;
            // Transform the 8 corners to world and re-fit.
            Vector3 min = new(float.MaxValue);
            Vector3 max = new(float.MinValue);
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3(
                    (i & 1) == 0 ? lb.Min.X : lb.Max.X,
                    (i & 2) == 0 ? lb.Min.Y : lb.Max.Y,
                    (i & 4) == 0 ? lb.Min.Z : lb.Max.Z);
                Vector3 wc = Pose.ToWorld(c);
                min = Vector3.Min(min, wc);
                max = Vector3.Max(max, wc);
            }

            return new Aabb(min, max);
        }
    }

    public sealed override void WriteDefinition(BinaryWriter w)
    {
        w.Write((byte)'P');
        Pose.Write(w);
        w.Write(Color.X); w.Write(Color.Y); w.Write(Color.Z); w.Write(Color.W);
        w.Write(BoneId);
        WriteShape(w);
    }
}

public sealed class SphereNode : PrimitiveNode
{
    public float Radius = 1f;

    protected override float LocalDistance(in Vector3 lp) => Sdf.Sphere(lp, Radius);
    protected override Aabb LocalBounds => new(new Vector3(-Radius), new Vector3(Radius));
    protected override void WriteShape(BinaryWriter w) { w.Write((byte)1); w.Write(Radius); }
}

public sealed class EllipsoidNode : PrimitiveNode
{
    public Vector3 Radii = Vector3.One;

    protected override float LocalDistance(in Vector3 lp) => Sdf.Ellipsoid(lp, Radii);
    protected override Aabb LocalBounds => new(-Radii, Radii);
    protected override void WriteShape(BinaryWriter w)
    {
        w.Write((byte)2); w.Write(Radii.X); w.Write(Radii.Y); w.Write(Radii.Z);
    }
}

public sealed class CapsuleNode : PrimitiveNode
{
    public Vector3 A = new(0f, 0f, 0f);
    public Vector3 B = new(0f, 1f, 0f);
    public float Radius = 0.25f;

    protected override float LocalDistance(in Vector3 lp) => Sdf.Capsule(lp, A, B, Radius);
    protected override Aabb LocalBounds =>
        new(Vector3.Min(A, B) - new Vector3(Radius), Vector3.Max(A, B) + new Vector3(Radius));
    protected override void WriteShape(BinaryWriter w)
    {
        w.Write((byte)3);
        w.Write(A.X); w.Write(A.Y); w.Write(A.Z);
        w.Write(B.X); w.Write(B.Y); w.Write(B.Z);
        w.Write(Radius);
    }
}

public sealed class RoundConeNode : PrimitiveNode
{
    public float Radius1 = 0.5f; // base at y=0
    public float Radius2 = 0.2f; // top at y=Height
    public float Height = 1f;

    protected override float LocalDistance(in Vector3 lp) => Sdf.RoundCone(lp, Radius1, Radius2, Height);
    protected override Aabb LocalBounds
    {
        get
        {
            float rmax = MathF.Max(Radius1, Radius2);
            return new Aabb(
                new Vector3(-rmax, -Radius1, -rmax),
                new Vector3(rmax, Height + Radius2, rmax));
        }
    }

    protected override void WriteShape(BinaryWriter w)
    {
        w.Write((byte)4); w.Write(Radius1); w.Write(Radius2); w.Write(Height);
    }
}

public sealed class RoundBoxNode : PrimitiveNode
{
    public Vector3 HalfExtents = new(0.5f);
    public float Radius = 0.1f;

    protected override float LocalDistance(in Vector3 lp) => Sdf.RoundBox(lp, HalfExtents, Radius);
    protected override Aabb LocalBounds =>
        new(-(HalfExtents + new Vector3(Radius)), HalfExtents + new Vector3(Radius));
    protected override void WriteShape(BinaryWriter w)
    {
        w.Write((byte)5);
        w.Write(HalfExtents.X); w.Write(HalfExtents.Y); w.Write(HalfExtents.Z);
        w.Write(Radius);
    }
}

public sealed class TorusNode : PrimitiveNode
{
    public float Major = 0.6f;
    public float Minor = 0.2f;

    protected override float LocalDistance(in Vector3 lp) => Sdf.Torus(lp, Major, Minor);
    protected override Aabb LocalBounds =>
        new(new Vector3(-(Major + Minor), -Minor, -(Major + Minor)),
            new Vector3(Major + Minor, Minor, Major + Minor));
    protected override void WriteShape(BinaryWriter w)
    {
        w.Write((byte)6); w.Write(Major); w.Write(Minor);
    }
}

public sealed class ConeNode : PrimitiveNode
{
    public float Radius1 = 0.5f; // base at y=0
    public float Radius2 = 0f;   // top at y=Height
    public float Height = 1f;

    protected override float LocalDistance(in Vector3 lp) => Sdf.CappedCone(lp, Height, Radius1, Radius2);
    protected override Aabb LocalBounds
    {
        get
        {
            float rmax = MathF.Max(Radius1, Radius2);
            return new Aabb(new Vector3(-rmax, 0f, -rmax), new Vector3(rmax, Height, rmax));
        }
    }

    protected override void WriteShape(BinaryWriter w)
    {
        w.Write((byte)7); w.Write(Radius1); w.Write(Radius2); w.Write(Height);
    }
}

/// <summary>A (radius, height) profile revolved around the Y axis.</summary>
public sealed class RevolveNode : PrimitiveNode
{
    public Vector2[] Profile = [new(0f, 0f), new(0.5f, 0f), new(0.5f, 1f), new(0f, 1f)];

    protected override float LocalDistance(in Vector3 lp) => Sdf.Revolve(Profile, lp);
    protected override Aabb LocalBounds
    {
        get
        {
            float rmax = 0f, ymin = float.MaxValue, ymax = float.MinValue;
            foreach (var v in Profile)
            {
                rmax = MathF.Max(rmax, MathF.Abs(v.X));
                ymin = MathF.Min(ymin, v.Y);
                ymax = MathF.Max(ymax, v.Y);
            }

            return new Aabb(new Vector3(-rmax, ymin, -rmax), new Vector3(rmax, ymax, rmax));
        }
    }

    protected override void WriteShape(BinaryWriter w)
    {
        w.Write((byte)8);
        w.Write(Profile.Length);
        foreach (var v in Profile) { w.Write(v.X); w.Write(v.Y); }
    }
}

/// <summary>A 2D polygon outline extruded along Z by +/- HalfDepth.</summary>
public sealed class ExtrudeNode : PrimitiveNode
{
    public Vector2[] Outline = [new(-0.5f, -0.5f), new(0.5f, -0.5f), new(0.5f, 0.5f), new(-0.5f, 0.5f)];
    public float HalfDepth = 0.25f;

    protected override float LocalDistance(in Vector3 lp) => Sdf.Extrude(Outline, lp, HalfDepth);
    protected override Aabb LocalBounds
    {
        get
        {
            float xmin = float.MaxValue, xmax = float.MinValue, ymin = float.MaxValue, ymax = float.MinValue;
            foreach (var v in Outline)
            {
                xmin = MathF.Min(xmin, v.X); xmax = MathF.Max(xmax, v.X);
                ymin = MathF.Min(ymin, v.Y); ymax = MathF.Max(ymax, v.Y);
            }

            return new Aabb(new Vector3(xmin, ymin, -HalfDepth), new Vector3(xmax, ymax, HalfDepth));
        }
    }

    protected override void WriteShape(BinaryWriter w)
    {
        w.Write((byte)9);
        w.Write(HalfDepth);
        w.Write(Outline.Length);
        foreach (var v in Outline) { w.Write(v.X); w.Write(v.Y); }
    }
}

/// <summary>A tube following a polyline with a radius per point (linear taper).</summary>
public sealed class CurveTubeNode : PrimitiveNode
{
    public Vector3[] Points = [new(0f, 0f, 0f), new(0f, 1f, 0f)];
    public float[] Radii = [0.2f, 0.1f];

    protected override float LocalDistance(in Vector3 lp) => Sdf.Tube(Points, Radii, lp);
    protected override Aabb LocalBounds
    {
        get
        {
            Vector3 min = new(float.MaxValue);
            Vector3 max = new(float.MinValue);
            for (int i = 0; i < Points.Length; i++)
            {
                float r = Radii[i];
                min = Vector3.Min(min, Points[i] - new Vector3(r));
                max = Vector3.Max(max, Points[i] + new Vector3(r));
            }

            return new Aabb(min, max);
        }
    }

    protected override void WriteShape(BinaryWriter w)
    {
        w.Write((byte)10);
        w.Write(Points.Length);
        for (int i = 0; i < Points.Length; i++)
        {
            w.Write(Points[i].X); w.Write(Points[i].Y); w.Write(Points[i].Z);
            w.Write(Radii[i]);
        }
    }
}
