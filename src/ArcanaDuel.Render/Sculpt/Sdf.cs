using System.Numerics;

namespace ArcanaDuel.Render;

/// <summary>
/// Pure signed-distance primitive maths (after IQ's catalogue), all in a shape's
/// own local space. Used by <see cref="PrimitiveNode"/> subclasses.
/// </summary>
internal static class Sdf
{
    public static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

    public static float Sphere(Vector3 p, float r) => p.Length() - r;

    public static float Ellipsoid(Vector3 p, Vector3 r)
    {
        float k0 = new Vector3(p.X / r.X, p.Y / r.Y, p.Z / r.Z).Length();
        float k1 = new Vector3(p.X / (r.X * r.X), p.Y / (r.Y * r.Y), p.Z / (r.Z * r.Z)).Length();
        if (k1 < 1e-8f)
        {
            return k0 - 1f; // degenerate; conservative
        }

        return k0 * (k0 - 1f) / k1;
    }

    public static float Segment(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 pa = p - a;
        Vector3 ba = b - a;
        float h = Clamp01(Vector3.Dot(pa, ba) / Vector3.Dot(ba, ba));
        return (pa - ba * h).Length();
    }

    public static float Capsule(Vector3 p, Vector3 a, Vector3 b, float r) => Segment(p, a, b) - r;

    public static float RoundBox(Vector3 p, Vector3 b, float r)
    {
        Vector3 q = Vector3.Abs(p) - b;
        float outside = Vector3.Max(q, Vector3.Zero).Length();
        float inside = MathF.Min(MathF.Max(q.X, MathF.Max(q.Y, q.Z)), 0f);
        return outside + inside - r;
    }

    public static float Torus(Vector3 p, float major, float minor)
    {
        float xz = new Vector2(p.X, p.Z).Length() - major;
        return new Vector2(xz, p.Y).Length() - minor;
    }

    // Round cone along +Y: base radius r1 at y=0, top radius r2 at y=h, rounded caps.
    public static float RoundCone(Vector3 p, float r1, float r2, float h)
    {
        float q = new Vector2(p.X, p.Z).Length();
        float b = (r1 - r2) / h;
        float a = MathF.Sqrt(MathF.Max(1f - b * b, 0f));
        float k = q * (-b) + p.Y * a;
        if (k < 0f)
        {
            return MathF.Sqrt(q * q + p.Y * p.Y) - r1;
        }

        if (k > a * h)
        {
            return MathF.Sqrt(q * q + (p.Y - h) * (p.Y - h)) - r2;
        }

        return q * a + p.Y * b - r1;
    }

    // Capped cone along +Y: base radius r1 at y=0, top radius r2 at y=h (sharp edges).
    public static float CappedCone(Vector3 p, float h, float r1, float r2)
    {
        Vector2 q = new(new Vector2(p.X, p.Z).Length(), p.Y);
        Vector2 k1 = new(r2, h);
        Vector2 k2 = new(r2 - r1, 2f * h);
        float cax = q.X - MathF.Min(q.X, q.Y < h * 0.5f ? r1 : r2);
        float cay = MathF.Abs(q.Y - h * 0.5f) - h * 0.5f;
        Vector2 ca = new(cax, cay);
        float t = Clamp01(Vector2.Dot(k1 - q, k2) / Vector2.Dot(k2, k2));
        Vector2 cb = q - k1 + k2 * t;
        float s = (cb.X < 0f && ca.Y < 0f) ? -1f : 1f;
        return s * MathF.Sqrt(MathF.Min(Vector2.Dot(ca, ca), Vector2.Dot(cb, cb)));
    }

    // Signed distance to a 2D polygon; negative inside. (IQ sdPolygon.)
    public static float Polygon(ReadOnlySpan<Vector2> v, Vector2 p)
    {
        int n = v.Length;
        float d = Vector2.Dot(p - v[0], p - v[0]);
        float s = 1f;
        for (int i = 0, j = n - 1; i < n; j = i, i++)
        {
            Vector2 e = v[j] - v[i];
            Vector2 w = p - v[i];
            float t = Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
            Vector2 bb = w - e * t;
            d = MathF.Min(d, Vector2.Dot(bb, bb));

            bool c1 = p.Y >= v[i].Y;
            bool c2 = p.Y < v[j].Y;
            bool c3 = e.X * w.Y > e.Y * w.X;
            if ((c1 && c2 && c3) || (!c1 && !c2 && !c3))
            {
                s = -s;
            }
        }

        return s * MathF.Sqrt(d);
    }

    // Revolve a (radius,height) profile polygon around +Y.
    public static float Revolve(ReadOnlySpan<Vector2> profile, Vector3 p)
    {
        Vector2 q = new(new Vector2(p.X, p.Z).Length(), p.Y);
        return Polygon(profile, q);
    }

    // Extrude a 2D polygon along Z by +/- halfDepth.
    public static float Extrude(ReadOnlySpan<Vector2> poly, Vector3 p, float halfDepth)
    {
        float d = Polygon(poly, new Vector2(p.X, p.Y));
        Vector2 w = new(d, MathF.Abs(p.Z) - halfDepth);
        float outside = Vector2.Max(w, Vector2.Zero).Length();
        float inside = MathF.Min(MathF.Max(w.X, w.Y), 0f);
        return outside + inside;
    }

    // Tube through a polyline with per-point radius (linear taper along each segment).
    public static float Tube(ReadOnlySpan<Vector3> pts, ReadOnlySpan<float> radii, Vector3 p)
    {
        float best = float.MaxValue;
        for (int i = 0; i + 1 < pts.Length; i++)
        {
            Vector3 a = pts[i];
            Vector3 b = pts[i + 1];
            Vector3 pa = p - a;
            Vector3 ba = b - a;
            float h = Clamp01(Vector3.Dot(pa, ba) / Vector3.Dot(ba, ba));
            float dist = (pa - ba * h).Length();
            float r = radii[i] + (radii[i + 1] - radii[i]) * h;
            best = MathF.Min(best, dist - r);
        }

        return best;
    }

    // --- smooth / hard combinators, returning (distance, blend) where blend is A's share ---

    public static (float d, float h) SmoothUnion(float a, float b, float k)
    {
        if (k <= 0f)
        {
            return a <= b ? (a, 1f) : (b, 0f);
        }

        float h = Clamp01(0.5f + 0.5f * (b - a) / k);
        float d = b + (a - b) * h - k * h * (1f - h);
        return (d, h);
    }

    public static (float d, float h) SmoothSubtract(float a, float b, float k)
    {
        // a minus b: carve b out of a.
        if (k <= 0f)
        {
            float hd = MathF.Max(a, -b);
            return (hd, 1f);
        }

        float h = Clamp01(0.5f - 0.5f * (b + a) / k);
        float d = a + (-b - a) * h + k * h * (1f - h);
        return (d, 1f - h); // A dominates the resulting surface
    }

    public static (float d, float h) SmoothIntersect(float a, float b, float k)
    {
        if (k <= 0f)
        {
            return a >= b ? (a, 1f) : (b, 0f);
        }

        float h = Clamp01(0.5f - 0.5f * (b - a) / k);
        float d = b + (a - b) * h + k * h * (1f - h);
        return (d, h);
    }
}
