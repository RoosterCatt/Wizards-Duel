using System.IO;
using System.Numerics;

namespace ArcanaDuel.Render;

public enum CombineOp
{
    Union,
    Subtract,
    Intersect,
}

/// <summary>
/// Combines two subtrees by smooth (BlendRadius &gt; 0) or hard (BlendRadius = 0)
/// union / subtract / intersect. Colour and bone weights blend in the smooth band
/// and stay crisp at a hard seam.
/// </summary>
public sealed class CombineNode : SculptNode
{
    public SculptNode A { get; }
    public SculptNode B { get; }
    public CombineOp Op { get; }
    public float BlendRadius { get; }

    public CombineNode(CombineOp op, SculptNode a, SculptNode b, float blendRadius = 0f)
    {
        Op = op;
        A = a;
        B = b;
        BlendRadius = MathF.Max(0f, blendRadius);
    }

    private (float d, float hA) Eval(float da, float db) => Op switch
    {
        CombineOp.Union => Sdf.SmoothUnion(da, db, BlendRadius),
        CombineOp.Subtract => Sdf.SmoothSubtract(da, db, BlendRadius),
        _ => Sdf.SmoothIntersect(da, db, BlendRadius),
    };

    public override float Distance(in Vector3 p) => Eval(A.Distance(p), B.Distance(p)).d;

    public override void SampleAttr(in Vector3 p, ref FieldAttr a)
    {
        float da = A.Distance(p);
        float db = B.Distance(p);
        float hA = Eval(da, db).hA;

        var ca = new FieldAttr();
        A.SampleAttr(p, ref ca);

        if (Op == CombineOp.Subtract)
        {
            // Carving keeps the carved body's look.
            a.Color = ca.Color;
            a.MergeBones(ca);
            return;
        }

        var cb = new FieldAttr();
        B.SampleAttr(p, ref cb);

        a.Color = Vector4.Lerp(cb.Color, ca.Color, hA);
        ca.ScaleBones(hA);
        cb.ScaleBones(1f - hA);
        a.MergeBones(ca);
        a.MergeBones(cb);
    }

    public override Aabb Bounds => Op switch
    {
        CombineOp.Union => Aabb.Union(A.Bounds, B.Bounds),
        CombineOp.Subtract => A.Bounds,
        _ => Intersection(A.Bounds, B.Bounds),
    };

    private static Aabb Intersection(Aabb a, Aabb b)
    {
        Vector3 min = Vector3.Max(a.Min, b.Min);
        Vector3 max = Vector3.Min(a.Max, b.Max);
        // Guard against an empty intersection producing an inverted box.
        return new Aabb(Vector3.Min(min, max), Vector3.Max(min, max));
    }

    public override void WriteDefinition(BinaryWriter w)
    {
        w.Write((byte)'C');
        w.Write((byte)Op);
        w.Write(BlendRadius);
        A.WriteDefinition(w);
        B.WriteDefinition(w);
    }
}

/// <summary>Slice a subtree with a half-space (keeps the side where dot(p,n) &lt;= Offset).</summary>
public sealed class PlaneCutNode : SculptNode
{
    public SculptNode Child { get; }
    public Vector3 Normal { get; }
    public float Offset { get; }
    public float BlendRadius { get; }

    public PlaneCutNode(SculptNode child, Vector3 normal, float offset, float blendRadius = 0f)
    {
        Child = child;
        Normal = Vector3.Normalize(normal);
        Offset = offset;
        BlendRadius = MathF.Max(0f, blendRadius);
    }

    private float Half(in Vector3 p) => Vector3.Dot(p, Normal) - Offset;

    public override float Distance(in Vector3 p) =>
        Sdf.SmoothIntersect(Child.Distance(p), Half(p), BlendRadius).d;

    public override void SampleAttr(in Vector3 p, ref FieldAttr a) => Child.SampleAttr(p, ref a);

    public override Aabb Bounds => Child.Bounds;

    public override void WriteDefinition(BinaryWriter w)
    {
        w.Write((byte)'K');
        w.Write(Normal.X); w.Write(Normal.Y); w.Write(Normal.Z);
        w.Write(Offset);
        w.Write(BlendRadius);
        Child.WriteDefinition(w);
    }
}

/// <summary>
/// Mirror a subtree across a plane through the origin (default X=0) and union it
/// with the original. Optionally shifts the mirrored side's bone ids (L/R rigs).
/// </summary>
public sealed class MirrorNode : SculptNode
{
    public SculptNode Child { get; }
    public Vector3 PlaneNormal { get; }
    public float BlendRadius { get; }
    public int MirroredBoneOffset { get; }

    public MirrorNode(SculptNode child, Vector3? planeNormal = null, float blendRadius = 0f, int mirroredBoneOffset = 0)
    {
        Child = child;
        PlaneNormal = Vector3.Normalize(planeNormal ?? Vector3.UnitX);
        BlendRadius = MathF.Max(0f, blendRadius);
        MirroredBoneOffset = mirroredBoneOffset;
    }

    private Vector3 Reflect(in Vector3 p) => p - 2f * Vector3.Dot(p, PlaneNormal) * PlaneNormal;

    public override float Distance(in Vector3 p)
    {
        Vector3 r = Reflect(p);
        return Sdf.SmoothUnion(Child.Distance(p), Child.Distance(r), BlendRadius).d;
    }

    public override void SampleAttr(in Vector3 p, ref FieldAttr a)
    {
        Vector3 r = Reflect(p);
        float da = Child.Distance(p);
        float db = Child.Distance(r);
        float hA = Sdf.SmoothUnion(da, db, BlendRadius).h;

        var ca = new FieldAttr();
        Child.SampleAttr(p, ref ca);

        var cb = new FieldAttr();
        Child.SampleAttr(r, ref cb);
        cb.OffsetBones(MirroredBoneOffset);

        a.Color = Vector4.Lerp(cb.Color, ca.Color, hA);
        ca.ScaleBones(hA);
        cb.ScaleBones(1f - hA);
        a.MergeBones(ca);
        a.MergeBones(cb);
    }

    public override Aabb Bounds
    {
        get
        {
            Aabb cb = Child.Bounds;
            // Reflect the child's box corners and union.
            Vector3 min = cb.Min;
            Vector3 max = cb.Max;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3(
                    (i & 1) == 0 ? cb.Min.X : cb.Max.X,
                    (i & 2) == 0 ? cb.Min.Y : cb.Max.Y,
                    (i & 4) == 0 ? cb.Min.Z : cb.Max.Z);
                Vector3 rc = Reflect(c);
                min = Vector3.Min(min, rc);
                max = Vector3.Max(max, rc);
            }

            return new Aabb(min, max);
        }
    }

    public override void WriteDefinition(BinaryWriter w)
    {
        w.Write((byte)'M');
        w.Write(PlaneNormal.X); w.Write(PlaneNormal.Y); w.Write(PlaneNormal.Z);
        w.Write(BlendRadius);
        w.Write(MirroredBoneOffset);
        Child.WriteDefinition(w);
    }
}
