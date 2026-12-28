using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.Art;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A house with a real body, made from its two pictures: seen from the front it looks as drawn, but one can walk round it. "house": four walls and a round roof over them, turned like on a potter's wheel;
/// "round": blown up like a balloon, thick where the picture is wide and thin where it is thin (the spout of a teapot).
/// </summary>
/// <param name="Points">Triangles: x, y, z in points of the picture from its foot (y up, z to the front), the normal's x and y, the place on the picture (across, down), the normal's z.
/// Across has 2 added where the body is round (it gets an ink line where it turns away), 4 where it is only ink, and 6 for a body that is blown up: past the front its picture would be drawn out long, so there it has only its colours.</param>
/// <param name="Fronts">So many of the corners show the front picture, the others the back.</param>
/// <param name="Deep">From its front to its back, in points.</param>
internal sealed record PaperBody(float[] Points, int Fronts, float Deep)
{
    public const int Each = 8;
    private const double Flat = 0, Curved = 2, Ink = 4, Blown = 6;
    /// <summary>The white border of the sticker and half of its ink, in units of the drawing: the body begins behind it.</summary>
    private const double Border = 13;
    /// <summary>How deep a house is for one unit of its width.</summary>
    private const double Ratio = .85;

    public static PaperBody? Of(WalkThing of, string kind, double brim) => kind switch { "house" => House(of, brim > 0 ? brim : .34), "round" => Round(of), _ => null };

    /// <summary>The sides of a house of cardboard, painted: its back picture goes on round the corners. z here is -0.5 to 0.5.</summary>
    /// <param name="cut">Its bare sides (<see cref="PaperPlace.Sides"/>).</param>
    /// <param name="deep">How deep it is, in points of the picture.</param>
    /// <param name="open">A stall: between its counter and its awning there is only air.</param>
    public static PaperBody Painted(WalkThing of, float[] cut, double deep, bool open = false)
    {
        var p = of.Colour;
        var inner = Inner(p);
        var (counter, awning) = open ? Air(of, inner) : (0, 0);
        double start = 15 * of.Points;
        double In(double x, double y)
        {
            int px = (int)(x + of.FootX), py = (int)(of.FootY - y);
            return px < 0 || py < 0 || px >= p.Width || py >= p.Height ? 0 : inner[py * p.Width + px];
        }
        var make = new Maker(of);
        for (int i = 0; i + 6 * Each <= cut.Length; i += 6 * Each)
        {
            double x0 = cut[i], y0 = cut[i + 1], x1 = cut[i + Each], y1 = cut[i + Each + 1], nx = cut[i + 3], ny = cut[i + 4];
            // Straight in from the side; from above only a little, so a roof keeps its colour.
            bool aside = Math.Abs(nx) >= Math.Abs(ny) * .8;
            if (aside && (y0 + y1) / 2 > counter && (y0 + y1) / 2 < awning) continue;
            double ix = aside ? -Math.Sign(nx) : 0, iy = aside ? 0 : -Math.Sign(ny), mx = (x0 + x1) / 2, my = (y0 + y1) / 2, far = 0, most = aside ? deep * .9 : 18 * of.Points;
            while (far < most && In(mx + ix * (start + far + 3), my + iy * (start + far + 3)) > (aside ? 9 * of.Points : 3)) far += 3;
            Corner C(double x, double y, double z) => new(x, y, z, nx, ny, 0, Flat);
            void Put(double x, double y, double z) { double d = start + far * (z + .5); make.Add(false, C(x, y, z), x + ix * d, y + iy * d); }
            Put(x0, y0, -.5); Put(x1, y1, -.5); Put(x0, y0, .5); Put(x1, y1, -.5); Put(x1, y1, .5); Put(x0, y0, .5);
        }
        return make.Made(deep);
    }

    /// <summary>From where to where one looks through a stall, over its foot: 0 and 0 when one can not.</summary>
    private static (double Counter, double Awning) Air(WalkThing of, float[] inner)
    {
        var p = of.Colour;
        bool Solid(int y) => Enumerable.Range(0, 9).Count(i => inner[y * p.Width + (int)(p.Width * (.3 + i * .05))] > 0) >= 7;
        int y = (int)of.FootY - 4;
        while (y > 0 && Solid(y)) y--;
        int counter = y;
        while (y > 0 && !Solid(y)) y--;
        return y <= 0 || counter - y < of.FootY * .06 ? (0, 0) : (of.FootY - counter, of.FootY - y);
    }

    private readonly record struct Corner(double X, double Y, double Z, double Nx, double Ny, double Nz, double Look);

    private sealed class Maker(WalkThing of)
    {
        private readonly List<float> _front = new(), _back = new();
        public void Add(bool front, Corner c, double? x = null, double? y = null)
        {
            var p = front ? _front : _back;
            // Where a round body turns away it shows what is a little further in: not the ink and the white border of the sticker, drawn out long.
            if (c.Look is Curved or Blown && x is null)
            {
                double l = Math.Max(1e-9, Math.Sqrt(c.Nx * c.Nx + c.Ny * c.Ny + c.Nz * c.Nz)), pull = (1 - Math.Abs(c.Nz) / l) * 16 * of.Points / Math.Max(1e-9, Math.Sqrt(c.Nx * c.Nx + c.Ny * c.Ny));
                (x, y) = (c.X - c.Nx * pull, c.Y - c.Ny * pull);
            }
            double n = Math.Max(1e-9, Math.Sqrt(c.Nx * c.Nx + c.Ny * c.Ny + c.Nz * c.Nz));
            double across = ((x ?? c.X) + of.FootX) / of.Colour.Width, down = (of.FootY - (y ?? c.Y)) / of.Colour.Height;
            p.Add((float)c.X); p.Add((float)c.Y); p.Add((float)c.Z);
            p.Add((float)(c.Nx / n)); p.Add((float)(c.Ny / n));
            p.Add((float)(Math.Clamp(across, 0, 1) + c.Look)); p.Add((float)Math.Clamp(down, 0, 1));
            p.Add((float)(c.Nz / n));
        }
        public void Four(bool front, Corner a, Corner b, Corner c, Corner d) { Add(front, a); Add(front, b); Add(front, c); Add(front, a); Add(front, c); Add(front, d); }
        public PaperBody Made(double deep) => new([.. _front, .. _back], _front.Count / Each, (float)deep);
    }

    /// <summary>How far each point of a picture is from the edge of its sticker, in points; 0 outside.</summary>
    private static float[] Inner(Picture p)
    {
        int w = p.Width, h = p.Height;
        var d = new float[w * h];
        for (int i = 0; i < d.Length; i++) d[i] = p.Pixels[i * 4 + 3] >= 215 ? 1e6f : 0;
        const float one = 1, slant = 1.4142f;
        float From(int x, int y) => x < 0 || y < 0 || x >= w || y >= h ? 0 : d[y * w + x];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (d[y * w + x] > 0) d[y * w + x] = Math.Min(d[y * w + x], Math.Min(Math.Min(From(x - 1, y) + one, From(x, y - 1) + one), Math.Min(From(x - 1, y - 1) + slant, From(x + 1, y - 1) + slant)));
        for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--)
                if (d[y * w + x] > 0) d[y * w + x] = Math.Min(d[y * w + x], Math.Min(Math.Min(From(x + 1, y) + one, From(x, y + 1) + one), Math.Min(From(x + 1, y + 1) + slant, From(x - 1, y + 1) + slant)));
        return d;
    }

    /// <summary>The solid pieces of a row, from left to right.</summary>
    private static List<(double From, double To)> Spans(float[] inner, Picture p, int y, double border)
    {
        var all = new List<(double, double)>();
        if (y < 0 || y >= p.Height) return all;
        int from = -1;
        for (int x = 0; x <= p.Width; x++)
        {
            bool solid = x < p.Width && inner[y * p.Width + x] > border;
            if (solid && from < 0) from = x;
            if (!solid && from >= 0) { if (x - from > 2) all.Add((from, x)); from = -1; }
        }
        return all;
    }

    private sealed class Ring
    {
        public double Middle, Half, Y, Slope, Lean;
        public Ring? Below;
        public readonly List<Ring> Above = new();
    }

    private static PaperBody? House(WalkThing of, double brim)
    {
        var p = of.Colour;
        var inner = Inner(p);
        double border = Border * of.Points;
        int brimRow = (int)(of.FootY * (1 - brim)), low = p.Height - 1;
        while (low > of.FootY - 4 && Spans(inner, p, low, 1).Count == 0) low--;

        // The walls: as wide as most rows under the roof.
        var rows = Enumerable.Range(0, 30).Select(i => Spans(inner, p, (int)(of.FootY - border - i * (of.FootY * brim * .7 - border) / 30), border)).Where(s => s.Count > 0).Select(s => s.MaxBy(o => o.To - o.From)).ToArray();
        if (rows.Length < 8) return null;
        double Middle(IEnumerable<double> of2) { var s = of2.OrderBy(v => v).ToArray(); return s[s.Length / 2]; }
        double left = Middle(rows.Select(r => r.From)) - of.FootX, right = Middle(rows.Select(r => r.To)) - of.FootX, deep = (right - left) * Ratio, z = deep / 2;
        // The roof begins where its brim is widest; so far up go the walls, painted with what is under the brim.
        int brimmed = Enumerable.Range((int)(brimRow - of.FootY * .16), (int)(of.FootY * .2)).MaxBy(y => Spans(inner, p, y, border).Select(o => o.To - o.From).DefaultIfEmpty(0).Max());
        double foot = of.FootY - low, top = of.FootY - brimmed, under = Math.Min(top, of.FootY - brimRow - 12 * of.Points), line = 5 * of.Points, lift = .5 * of.Points;
        var make = new Maker(of);
        void Wall(bool front, double x0, double z0, double x1, double z1, double nx, double nz, double u0, double u1, double look)
        {
            // The lowest rows are the white border: the wall goes on with what is over them.
            Corner C(double x, double y, double zz) => new(x, y, zz, nx, 0, nz, look);
            double lowest = foot + border;
            make.Add(front, C(x0, foot, z0), u0, lowest); make.Add(front, C(x1, foot, z1), u1, lowest); make.Add(front, C(x1, top, z1), u1, under);
            make.Add(front, C(x0, foot, z0), u0, lowest); make.Add(front, C(x1, top, z1), u1, under); make.Add(front, C(x0, top, z0), u0, under);
        }
        Wall(true, left, z, right, z, 0, 1, left, right, Flat);
        Wall(false, left, -z, right, -z, 0, -1, left, right, Flat);
        Wall(false, left, -z, left, z, -1, 0, left, right, Flat);
        Wall(false, right, -z, right, z, 1, 0, right, left, Flat);
        foreach (double side in new[] { -1.0, 1 })
            foreach (double end in new[] { -1.0, 1 })
            {
                double x = side < 0 ? left : right;
                Wall(true, x, end * (z + lift), x - side * line, end * (z + lift), 0, end, x, x, Ink);
                Wall(true, x + side * lift, end * z, x + side * lift, end * (z - line), side, 0, x, x, Ink);
            }

        // The roof: every row of the picture is a ring, joined to the ones over it.
        double step = Math.Max(2, of.FootY / 74);
        var below = new List<Ring>();
        var all = new List<Ring>();
        for (double y = brimmed; y >= 0; y -= step)
        {
            var spans = Spans(inner, p, (int)y, border);
            if (all.Count == 0) spans = spans.Where(s => s.To - s.From > (right - left) * .9).ToList();        // it begins with the brim
            var here = new List<Ring>();
            foreach (var (a, b) in spans)
            {
                var ring = new Ring { Middle = (a + b) / 2 - of.FootX, Half = (b - a) / 2, Y = of.FootY - y };
                ring.Below = below.Where(o => Math.Min(o.Middle + o.Half, b - of.FootX) - Math.Max(o.Middle - o.Half, a - of.FootX) > 0).MaxBy(o => Math.Min(o.Middle + o.Half, b - of.FootX) - Math.Max(o.Middle - o.Half, a - of.FootX));
                ring.Below?.Above.Add(ring);
                here.Add(ring);
            }
            all.AddRange(here);
            below = here;
        }
        if (all.Count < 6) return null;
        foreach (var r in all)
        {
            var up = r.Above.MaxBy(o => o.Half);
            double n = (up is null ? 0 : up.Y - r.Y) + (r.Below is null ? 0 : r.Y - r.Below.Y);
            if (n <= 0) continue;
            r.Slope = ((up?.Half ?? r.Half) - (r.Below?.Half ?? r.Half)) / n;
            r.Lean = ((up?.Middle ?? r.Middle) - (r.Below?.Middle ?? r.Middle)) / n;
        }
        const int parts = 14;            // for half of the way round
        Corner At(Ring r, int i)
        {
            double a = i * Math.PI / parts, c = Math.Cos(a), s = Math.Sin(a);
            return new Corner(r.Middle + r.Half * c, r.Y, r.Half * s * Ratio, c, -(r.Lean * c + r.Slope), s / Ratio, Curved);
        }
        foreach (var r in all)
        {
            for (int i = -parts; i < parts; i++)
            {
                bool front = i >= 0;
                foreach (var up in r.Above) make.Four(front, At(r, i), At(r, i + 1), At(up, i + 1), At(up, i));
                if (r.Above.Count == 0)
                {
                    var tip = new Corner(r.Middle, r.Y + step * .5, 0, 0, 1, 0, Curved);
                    make.Add(front, At(r, i)); make.Add(front, At(r, i + 1)); make.Add(front, tip);
                }
                if (r.Below is null)
                {
                    // From below one sees the shade under the brim.
                    Corner Down(Corner c) => c with { Nx = 0, Ny = -1, Nz = 0, Look = Flat };
                    make.Add(front, Down(At(r, i))); make.Add(front, Down(At(r, i + 1))); make.Add(front, new Corner(r.Middle, r.Y, 0, 0, -1, 0, Flat));
                }
            }
        }
        return make.Made(deep);
    }

    private static PaperBody? Round(WalkThing of)
    {
        var p = of.Colour;
        var inner = Inner(p);
        double border = Border * of.Points, step = Math.Max(3, Math.Max(p.Width, p.Height) / 110.0);
        int w = (int)(p.Width / step) + 2, h = (int)(p.Height / step) + 2;
        double D(int x, int y)
        {
            int px = (int)((x - .5) * step), py = (int)((y - .5) * step);
            return px < 0 || py < 0 || px >= p.Width || py >= p.Height ? 0 : inner[py * p.Width + px];
        }
        var solid = new bool[w * h];
        int low = 0;
        for (int y = 1; y < h - 1; y++) for (int x = 1; x < w - 1; x++) if (D(x, y) > border) { solid[y * w + x] = true; low = y; }
        if (low == 0) return null;
        // Blown up: a circle becomes a ball, a thin strip a thin tube. It stands on its lowest rows, so there it does not close.
        var u = new double[w * h];
        bool Stands(int y) => y >= low - 2;
        for (int round = 0; round < 420; round++)
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int i = y * w + x;
                    if (!solid[i]) continue;
                    double under = !solid[i + w] && Stands(y) ? u[i] : u[i + w];
                    u[i] += 1.85 * ((u[i - 1] + u[i + 1] + u[i - w] + under + 4) / 4 - u[i]);
                    if (u[i] < 0) u[i] = 0;
                }
        const double thick = .86;
        double X(double x) => (x - .5) * step - of.FootX;
        double Y(double y) => of.FootY - (y - .5) * step;
        double High(int x, int y) => Math.Sqrt(Math.Max(0, u[y * w + x])) * step * thick;
        // The way out of the body follows from u, which is smooth also where the body is steep.
        Corner At(int x, int y, bool front)
        {
            int i = y * w + x;
            double k = thick * thick * step / 2, z = High(x, y), under = !solid[i + w] && Stands(y) ? u[i] : u[i + w];
            return new Corner(X(x), Y(y), front ? z : -z, -(u[i + 1] - u[i - 1]) / 2 * k, (under - u[i - w]) / 2 * k, front ? z : -z, Blown);
        }
        var make = new Maker(of);
        int[] ax = { 0, 1, 1, 0 }, ay = { 0, 0, 1, 1 };
        double most = 0;
        for (int y = 0; y + 1 < h; y++)
            for (int x = 0; x + 1 < w; x++)
            {
                int inside = Enumerable.Range(0, 4).Count(i => solid[(y + ay[i]) * w + x + ax[i]]);
                if (inside == 0) continue;
                foreach (bool front in new[] { true, false })
                {
                    var round = new List<Corner>(6);
                    for (int i = 0; i < 4; i++)
                    {
                        int j = (i + 1) % 4, xi = x + ax[i], yi = y + ay[i], xj = x + ax[j], yj = y + ay[j];
                        bool a = solid[yi * w + xi], b = solid[yj * w + xj];
                        if (a) { round.Add(At(xi, yi, front)); most = Math.Max(most, High(xi, yi)); }
                        if (a == b) continue;
                        var (gx, gy) = a ? (xi, yi) : (xj, yj);         // the solid one of the two
                        double di = D(xi, yi), dj = D(xj, yj), share = Math.Clamp((border - di) / (dj - di + (dj == di ? 1 : 0)), 0, 1);
                        var near = At(gx, gy, front);
                        bool stands = yi != yj && Stands(gy) && gy + 1 == (a ? yj : yi);
                        round.Add(near with { X = X(xi + (xj - xi) * share), Y = Y(yi + (yj - yi) * share), Z = stands ? near.Z : 0, Nz = stands ? near.Nz : 0 });
                    }
                    for (int i = 1; i + 1 < round.Count; i++) { make.Add(front, round[0]); make.Add(front, round[i]); make.Add(front, round[i + 1]); }
                }
            }
        return make.Made(most * 2);
    }
}
