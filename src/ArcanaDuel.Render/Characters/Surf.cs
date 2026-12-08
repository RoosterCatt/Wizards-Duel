using System.Numerics;

namespace ArcanaDuel.Render.Characters;

/// <summary>One drawn piece of a character. Painted-on pieces (eyes, spots) have no ink line of their own.</summary>
public sealed record CharacterPart(Mesh Mesh, bool Outline = true, Vector3 Emission = default, bool CastsShadow = true);

/// <summary>
/// Smooth meshes from formulas: a surface is a function of u (round) and v (along). Nothing is sculpted from voxels, so a
/// face stays clean when the camera is close. Colours are written as "#rrggbb" and turned into linear light here.
/// </summary>
public static class Surf
{
    public static Vector4 Hex(string hex, float occlusion = 1f)
    {
        float C(int i) => MathF.Pow(Convert.ToInt32(hex.Substring(i, 2), 16) / 255f, 2.2f);
        return new Vector4(C(1), C(3), C(5), occlusion);      // W carries how open the spot is to the sky
    }

    public static Vector4 Mix(Vector4 a, Vector4 b, float t) => Vector4.Lerp(a, b, Math.Clamp(t, 0f, 1f));

    public static float Smooth(float from, float to, float x)
    {
        float t = Math.Clamp((x - from) / (to - from), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Builds the surface. The outside is found from <paramref name="centre"/> (for open shells) or, for a closed
    /// surface, from its volume.</summary>
    public static Mesh Make(string name, int nu, int nv, Func<float, float, Vector3> f, Func<float, float, Vector4> colour,
        int bone, Vector3? centre = null)
    {
        var verts = new MeshVertex[(nu + 1) * (nv + 1)];
        for (int i = 0; i <= nu; i++)
            for (int j = 0; j <= nv; j++)
            {
                float u = (float)i / nu, v = (float)j / nv;
                Vector4 c = colour(u, v);
                verts[i * (nv + 1) + j] = new MeshVertex
                {
                    Position = f(u, v), Normal = NormalAt(f, u, v), Color = new Vector4(c.X, c.Y, c.Z, 1f), Occlusion = c.W,
                    BoneIndices = (uint)bone, BoneWeights = new Vector4(1, 0, 0, 0),
                };
            }

        var idx = new List<uint>(nu * nv * 6);
        for (int i = 0; i < nu; i++)
            for (int j = 0; j < nv; j++)
            {
                uint a = (uint)(i * (nv + 1) + j), b = a + (uint)(nv + 1), c = b + 1, d = a + 1;
                Tri(a, b, c); Tri(a, c, d);
            }
        void Tri(uint a, uint b, uint c)
        {
            Vector3 p = verts[a].Position, q = verts[b].Position, r = verts[c].Position;
            if (Vector3.Cross(q - p, r - p).LengthSquared() < 1e-16f) return;     // the point of a tip
            idx.Add(a); idx.Add(b); idx.Add(c);
        }

        double outward = 0;
        for (int t = 0; t < idx.Count; t += 3)
        {
            Vector3 p = verts[idx[t]].Position, q = verts[idx[t + 1]].Position, r = verts[idx[t + 2]].Position;
            outward += centre is { } mid ? Vector3.Dot(Vector3.Cross(q - p, r - p), p - mid) : Vector3.Dot(p, Vector3.Cross(q, r));
        }
        if (outward < 0)
        {
            for (int t = 0; t < idx.Count; t += 3) (idx[t + 1], idx[t + 2]) = (idx[t + 2], idx[t + 1]);
            for (int k = 0; k < verts.Length; k++) verts[k].Normal = -verts[k].Normal;
        }

        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        foreach (var vert in verts) { lo = Vector3.Min(lo, vert.Position); hi = Vector3.Max(hi, vert.Position); }
        return new Mesh { Vertices = verts, Indices = idx.ToArray(), Name = name, BoundsMin = lo, BoundsMax = hi };
    }

    private static Vector3 NormalAt(Func<float, float, Vector3> f, float u, float v)
    {
        const float e = 1e-3f;
        Vector3 sum = Vector3.Zero;
        // At a tip every u is the same point, so the normal is the mean of a small ring just inside it.
        bool tip = (f(u + 0.25f, v) - f(u, v)).LengthSquared() < 1e-10f;
        float vv = tip ? Math.Clamp(v, 0.004f, 0.996f) : v;
        int n = tip ? 8 : 1;
        for (int k = 0; k < n; k++)
        {
            float uu = u + (float)k / n;
            float v0 = Math.Max(0, vv - e), v1 = Math.Min(1, vv + e);
            Vector3 c = Vector3.Cross(f(uu + e, vv) - f(uu - e, vv), f(uu, v1) - f(uu, v0));
            if (c.LengthSquared() > 1e-20f) sum += Vector3.Normalize(c);
        }
        return sum.LengthSquared() > 1e-12f ? Vector3.Normalize(sum) : Vector3.UnitY;
    }

    /// <summary>A smooth line through points (Catmull-Rom), t from 0 to 1.</summary>
    public static Vector3 Along(Vector3[] p, float t)
    {
        float x = Math.Clamp(t, 0f, 1f) * (p.Length - 1);
        int i = Math.Min((int)x, p.Length - 2);
        Vector3 a = p[Math.Max(i - 1, 0)], b = p[i], c = p[i + 1], d = p[Math.Min(i + 2, p.Length - 1)];
        float f = x - i;
        return 0.5f * (2 * b + (c - a) * f + (2 * a - 5 * b + 4 * c - d) * (f * f) + (3 * b - a - 3 * c + d) * (f * f * f));
    }

    public static float Along(float[] p, float t) => Along(Array.ConvertAll(p, x => new Vector3(x, 0, 0)), t).X;

    /// <summary>A tube or bag along a line: radii per point, rounded shut at both ends. <paramref name="deep"/> is the
    /// thickness seen from the side as a share of the width, <paramref name="bump"/> makes folds.</summary>
    public static Func<float, float, Vector3> Loft(Vector3[] path, float[] radii, Vector3 side, float deep = 1f,
        Func<float, float, float>? bump = null, float capFrom = 0.5f, float capTo = 0.5f)
    {
        const float cap = 0.1f;
        return (u, v) =>
        {
            float t, shrink = 1, push = 0;
            if (v < cap) { float a = v / cap * MathF.PI / 2; t = 0; shrink = MathF.Sin(a); push = -MathF.Cos(a) * capFrom; }
            else if (v > 1 - cap) { float a = (1 - v) / cap * MathF.PI / 2; t = 1; shrink = MathF.Sin(a); push = MathF.Cos(a) * capTo; }
            else t = (v - cap) / (1 - 2 * cap);
            float r = MathF.Max(0.0005f, Along(radii, t));
            Vector3 c = Along(path, t);
            Vector3 dir = Vector3.Normalize(Along(path, MathF.Min(1, t + 0.01f)) - Along(path, MathF.Max(0, t - 0.01f)));
            Vector3 x = Vector3.Normalize(side - dir * Vector3.Dot(side, dir));
            Vector3 z = Vector3.Cross(x, dir);
            float ang = u * MathF.Tau;
            float k = r * shrink * (bump is null ? 1 : 1 + bump(u, t));
            return c + dir * (push * r) + x * (MathF.Cos(ang) * k) + z * (MathF.Sin(ang) * k * deep);
        };
    }

    public static Mesh Tube(string name, Vector3[] path, float[] radii, Vector4 colour, int bone, Vector3? side = null, float deep = 1f,
        int nu = 20, int nv = 40, Func<float, float, float>? bump = null, float capFrom = 0.5f, float capTo = 0.5f) =>
        Make(name, nu, nv, Loft(path, radii, side ?? Vector3.UnitX, deep, bump, capFrom, capTo), (_, _) => colour, bone);

    public static Func<float, float, Vector3> Egg(Vector3 c, Vector3 r, Quaternion? turn = null) => (u, v) =>
    {
        float a = u * MathF.Tau, b = v * MathF.PI;
        var p = new Vector3(MathF.Sin(b) * MathF.Cos(a) * r.X, -MathF.Cos(b) * r.Y, MathF.Sin(b) * MathF.Sin(a) * r.Z);
        return c + (turn is { } q ? Vector3.Transform(p, q) : p);
    };

    /// <summary>A flat shape laid on another surface: <paramref name="on"/> turns a point of the drawing into a point on the
    /// surface raised by a height. <paramref name="edge"/> is the outline of the shape round its middle (angle 0..1).</summary>
    public static Mesh Painted(string name, Func<Vector2, float, Vector3> on, Vector2 middle, Func<float, Vector2> edge, float height,
        Vector4 colour, int bone, Vector3 inside, int nu = 40, int nv = 8) =>
        Make(name, nu, nv, (u, v) => on(middle + edge(u) * v, height), (_, _) => colour, bone, inside);

    public static Func<float, Vector2> Oval(float rx, float ry, float turn = 0) => u =>
    {
        float a = u * MathF.Tau;
        var p = new Vector2(MathF.Cos(a) * rx, MathF.Sin(a) * ry);
        return turn == 0 ? p : Vector2.Transform(p, Matrix3x2.CreateRotation(turn));
    };

    /// <summary>Moves a finished mesh (a tilted hat, a mirrored glove). Mirroring keeps the outside out.</summary>
    public static Mesh Moved(Mesh m, Matrix4x4 by)
    {
        bool mirror = by.GetDeterminant() < 0;
        var verts = (MeshVertex[])m.Vertices.Clone();
        Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
        for (int i = 0; i < verts.Length; i++)
        {
            verts[i].Position = Vector3.Transform(verts[i].Position, by);
            verts[i].Normal = Vector3.Normalize(Vector3.TransformNormal(verts[i].Normal, by));
            lo = Vector3.Min(lo, verts[i].Position); hi = Vector3.Max(hi, verts[i].Position);
        }
        var idx = (uint[])m.Indices.Clone();
        if (mirror) for (int t = 0; t < idx.Length; t += 3) (idx[t + 1], idx[t + 2]) = (idx[t + 2], idx[t + 1]);
        return new Mesh { Vertices = verts, Indices = idx, Name = m.Name, BoundsMin = lo, BoundsMax = hi };
    }
}
