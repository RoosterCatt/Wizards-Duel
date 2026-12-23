using ArcanaDuel.Art.Look;
using System.Linq;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The duelling ring as a doodle, in the same brown pen and cream sticker edge as the wizards: a band of uneven paving stones, a gold hoop, and a floor of
/// blackboard with a chalk star and the signs of the eight places round it. In perspective (its box is wide and short). Purely decorative; takes no clicks.
/// The wobble is fixed, so it never shimmers. The Gl2D twin of the WPF <c>RingLayer</c>.
/// <para>The toolkit cuts every new shape out again each time it is drawn, so the whole ring is built once for a size and a set of places and the shapes are
/// kept (the WPF one builds them at every paint, which is cheap there). Where WPF clips the star's hatching to the star, the hatching here is cut to the star
/// first (the toolkit clips to rectangles only).</para>
/// </summary>
public sealed class RingLayer : Element
{
    private CardDrawing? global;
    private (int Side, int A, int B) places = (4, 4, 4);
    private (double W, double H, (int, int, int) Places)? builtFor;
    private readonly List<Action<DrawingContext>> scene = new();
    private Action<DrawingContext>? face;

    public RingLayer() => IsHitTestVisible = false;

    /// <summary>Where the places are: their signs are drawn on the floor in front of them.</summary>
    public void SetPlaces(int sideSize, int sizeA, int sizeB)
    {
        var next = CircleLayout.IsWide(sideSize) ? (sideSize, sizeA, sizeB) : (4, 4, 4);
        places = next;
    }

    /// <summary>The picture of the global spell in force (a card picture in its 120 x 90 frame): it lies on the star in the middle. Null = the star's own face.</summary>
    public void SetGlobal(CardDrawing? picture) => global = picture;

    public override void OnRender(DrawingContext dc)
    {
        double w = RenderBounds.Width, h = RenderBounds.Height;
        if (w <= 0 || h <= 0) return;
        if (NewLook.On)
        {
            DuelLook.Ring(new LookBoard(dc, RenderBounds), w, h, (Ground.PlaceOf(Parent) ?? Places.Square).Felt, CircleLayout.IsWide(places.Side), CircleLayout.All(places.Side, places.A, places.B).Select(p =>
                DuelLook.On(p.Spot, PlaceSign.Name(p.Seat.Team, p.Spot.Mark), PlaceSign.Colour(p.Seat.Team, p.Spot.Mark))), global is null);
        }
        else if (builtFor is not { } built || built.W != w || built.H != h || built.Places != places)
        {
            Build(w, h);
            builtFor = (w, h, places);
        }
        dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));
        if (!NewLook.On) foreach (var step in scene) step(dc);
        if (global is not null)
        {
            // The picture's own frame is what the WPF drawing's bounds come to (a picture that pokes out of it was made smaller to fit).
            double rx = CircleLayout.RadiusX * w, ry = CircleLayout.RadiusY * h;
            double k = Math.Min(rx * 0.62 / CardArt.FrameWidth, ry * 0.66 / CardArt.FrameHeight);
            dc.PushTransform(new Matrix2D((float)k, 0, 0, (float)k, (float)(0.5 * w - CardArt.FrameWidth / 2 * k), (float)(0.5 * h - CardArt.FrameHeight / 2 * k)));
            global.Draw(dc);
            dc.Pop();
        }
        else face?.Invoke(dc);
        dc.Pop();
    }

    private static SolidColorBrush Faded(string hex, double opacity) => new(Color.Parse(hex)) { Opacity = opacity };

    private static Pen Chalk(Brush b, double width) => new(b, width, LineCap.Round, LineJoin.Round);

    private void Build(double w, double h)
    {
        scene.Clear();
        var c = new Point(0.5 * w, 0.5 * h);
        double rx = CircleLayout.RadiusX * w;
        double ry = CircleLayout.RadiusY * h;
        double pen = Math.Clamp(ry / 110, 1.8, 4.2);
        var ink = CardShapes.RoundPen(DoodleRender.Ink, pen);
        var thin = CardShapes.RoundPen(DoodleRender.Ink, pen * 0.7);
        var cream = GlTheme.Brush(DoodleRender.Halo);

        void Shape(Brush? fill, Pen? line, Geometry g) => scene.Add(dc => dc.DrawGeometry(fill, line, g));

        // A slab of a side, so the ring stands up from the ground, with the sticker edge round all of it.
        double side = ry * 0.07;
        var under = new Point(c.X, c.Y + side);
        var edge = CardShapes.RoundPen(DoodleRender.Halo, pen * 3.4);
        Shape(Faded("#0b1c1d", 0.45), null, RingPieces.Wobbly(new Point(c.X, c.Y + side * 2.1), rx * 1.02, ry * 1.03, 0.4));
        Shape(cream, edge, RingPieces.Wobbly(under, rx, ry, 0.4, 0.004));
        Shape(cream, edge, RingPieces.Wobbly(c, rx, ry, 0.4, 0.004));
        Shape(GlTheme.Brush("#7b7466"), ink, RingPieces.Wobbly(under, rx, ry, 0.4, 0.004));

        // The paving: two rows of stones, each a slightly different grey, the joints drawn by hand.
        Shape(GlTheme.Brush("#b9b2a0"), ink, RingPieces.Wobbly(c, rx, ry, 0.4, 0.004));
        const double outer = 0.985, mid = 0.885, inner = 0.79;
        Stones(c, rx, ry, mid, outer, 38, 0.0, thin);
        Stones(c, rx, ry, inner, mid, 32, 0.35, thin);

        // The gold hoop.
        Shape(GlTheme.Brush("#e9b93f"), ink, RingPieces.Wobbly(c, rx * inner, ry * inner, 2.1, 0.004));
        Shape(null, CardShapes.RoundPen("#ffe28a", pen * 1.1), RingPieces.Wobbly(new Point(c.X, c.Y - ry * 0.004), rx * 0.762, ry * 0.762, 2.1, 0.004));

        // The floor: a blackboard.
        Shape(GlTheme.Brush("#24524f"), ink, RingPieces.Wobbly(c, rx * 0.73, ry * 0.73, 3.2, 0.004));
        var chalk = Chalk(Faded("#f3f5ee", 0.62), pen * 1.1);
        var faint = Chalk(Faded("#f3f5ee", 0.26), pen * 0.9);
        Shape(null, faint, RingPieces.Wobbly(c, rx * 0.66, ry * 0.66, 5.0, 0.006));
        Shape(null, chalk, RingPieces.Wobbly(c, rx * 0.42, ry * 0.42, 1.1, 0.012));
        Shape(null, faint, RingPieces.Wobbly(c, rx * 0.43, ry * 0.425, 4.4, 0.012));      // went round twice

        // In front of each place its sign, in coloured chalk. Between the two sides, where nobody stands, rubbed-out sums.
        Point Floor(double deg) => new(c.X + rx * 0.54 * Math.Cos(deg * Math.PI / 180), c.Y + ry * 0.54 * Math.Sin(deg * Math.PI / 180));
        var floor = GlTheme.Brush("#24524f");
        foreach (var (seat, spot) in CircleLayout.All(places.Side, places.A, places.B))
        {
            double deg = Math.Atan2(spot.Y - CircleLayout.CentreY, (spot.X - CircleLayout.CentreX) * CircleLayout.RadiusY / CircleLayout.RadiusX) * 180 / Math.PI;
            var chalkColour = GlTheme.Blend(PlaceSign.Colour(seat.Team, spot.Mark), "#ffffff", 0.72);
            string name = PlaceSign.Name(seat.Team, spot.Mark);
            var at = Floor(deg);
            double r = rx * 0.062, flat = Math.Clamp(ry / rx * 1.25, 0.4, 1);
            scene.Add(dc => PlaceSign.Draw(dc, name, at, r, chalkColour, floor, flat));
        }
        if (!CircleLayout.IsWide(places.Side))
            for (int i = 0; i < 4; i++) Scribble(Floor(new[] { 60.0, 240, 70, 250 }[i]), Math.Min(rx, ry * 2) * 0.03, i, faint);

        // The star in the middle, coloured in with the side of the chalk.
        var star = Star(c, rx * 0.36, ry * 0.36);
        Shape(GlTheme.Brush("#f2c14b"), ink, star);
        Shape(GlTheme.Brush("#ffdf85"), null, Hatching(c, rx, ry, pen * 1.5, star));
        Shape(null, ink, star);

        // And a face on it, because there was room (shown when no global spell lies on the star).
        double fx = rx * 0.055, fy = ry * 0.07;
        var eyes = GlTheme.Brush(DoodleRender.Ink);
        var smile = new PathGeometry();
        smile.MoveTo(c.X - fx * 1.3, c.Y + fy * 0.55).QuadTo(c.X, c.Y + fy * 2.0, c.X + fx * 1.3, c.Y + fy * 0.5);
        var smileGeo = new Geometry(smile);
        face = dc =>
        {
            dc.DrawEllipse(eyes, null, new Point(c.X - fx, c.Y - fy * 0.5), rx * 0.011, ry * 0.034);
            dc.DrawEllipse(eyes, null, new Point(c.X + fx, c.Y - fy * 0.5), rx * 0.011, ry * 0.034);
            dc.DrawGeometry(null, ink, smileGeo);
        };
    }

    /// <summary>One row of paving stones between two radii.</summary>
    private void Stones(Point c, double rx, double ry, double from, double to, int count, double turn, Pen joint)
    {
        string[] greys = { "#c6bfae", "#aea692", "#bab29d", "#cfc9ba", "#a59d8b" };
        Point At(double a, double r) => new(c.X + rx * r * Math.Cos(a), c.Y + ry * r * Math.Sin(a));
        double Jog(int i) => 0.035 * Math.Sin(i * 12.9898 + turn * 7);
        for (int i = 0; i < count; i++)
        {
            double a0 = (i + turn) * 2 * Math.PI / count + Jog(i), a1 = (i + 1 + turn) * 2 * Math.PI / count + Jog((i + 1) % count);
            var g = new PathGeometry();
            var p = At(a0, from);
            g.MoveTo(p.X, p.Y);
            p = At(a0 + 0.008, to); g.LineTo(p.X, p.Y);
            for (int k = 1; k <= 4; k++) { p = At(a0 + (a1 - a0) * k / 4, to); g.LineTo(p.X, p.Y); }
            p = At(a1, from); g.LineTo(p.X, p.Y);
            for (int k = 3; k >= 1; k--) { p = At(a0 + (a1 - a0) * k / 4, from); g.LineTo(p.X, p.Y); }
            g.Close();
            var geo = new Geometry(g);
            var brush = GlTheme.Brush(greys[(i * 7 + (int)(turn * 10)) % greys.Length]);
            scene.Add(dc => dc.DrawGeometry(brush, joint, geo));
        }
    }

    private void Scribble(Point p, double r, int kind, Pen pen)
    {
        var g = new PathGeometry();
        void L(double x0, double y0, double x1, double y1) =>
            g.MoveTo(p.X + x0 * r, p.Y + y0 * r * 0.6).LineTo(p.X + x1 * r, p.Y + y1 * r * 0.6);
        Geometry geo;
        switch (kind % 5)
        {
            case 0: L(-1, 0, 1, 0); L(0, -1, 0, 1); geo = new Geometry(g); break;                                             // plus
            case 1: geo = RingPieces.Wobbly(p, r * 0.9, r * 0.55, kind, 0.04); break;
            case 2: L(-1, 0.8, 0, -1); L(0, -1, 1, 0.8); L(1, 0.8, -1, 0.8); geo = new Geometry(g); break;                    // hat
            case 3: L(-1, -0.4, 1, -0.4); L(-1, 0.4, 1, 0.4); geo = new Geometry(g); break;                                   // equals
            default: L(-1, 0.5, -0.4, -0.5); L(-0.4, -0.5, 0.2, 0.5); L(0.2, 0.5, 0.9, -0.5); geo = new Geometry(g); break;   // squiggle
        }
        scene.Add(dc => dc.DrawGeometry(null, pen, geo));
    }

    private static Geometry Star(Point c, double rx, double ry)
    {
        var g = new PathGeometry();
        for (int i = 0; i < 10; i++)
        {
            double a = i * Math.PI / 5 - Math.PI / 2 + 0.03 * Math.Sin(i * 5.1);
            double r = (i % 2 == 0 ? 1.0 : 0.5) * (1 + 0.04 * Math.Sin(i * 9.7));
            double x = c.X + rx * r * Math.Cos(a), y = c.Y + ry * r * Math.Sin(a);
            if (i == 0) g.MoveTo(x, y); else g.LineTo(x, y);
        }
        g.Close();
        return new Geometry(g);
    }

    /// <summary>
    /// The slanted strokes the star is coloured in with, cut to the star. WPF strokes lines of the width <paramref name="width"/> from (x - 0.10, +0.4) to
    /// (x + 0.10, -0.4) (in units of the radii) with a pen and clips them to the star; here each stroke is a band, cut by the star's own shape.
    /// </summary>
    private static Geometry Hatching(Point c, double rx, double ry, double width, Geometry star)
    {
        var pieces = RingPieces.Corners(star);
        var all = new PathGeometry();
        for (double x = -0.5; x < 0.5; x += 0.045)
        {
            double x0 = c.X + rx * (x - 0.10), y0 = c.Y + ry * 0.4, x1 = c.X + rx * (x + 0.10), y1 = c.Y - ry * 0.4;
            double dx = x1 - x0, dy = y1 - y0, len = Math.Sqrt(dx * dx + dy * dy);
            double nx = -dy / len * width / 2, ny = dx / len * width / 2;
            var band = new List<PointD> { new(x0 + nx, y0 + ny), new(x1 + nx, y1 + ny), new(x1 - nx, y1 - ny), new(x0 - nx, y0 - ny) };
            foreach (var piece in pieces)
            {
                var cut = RingPieces.ClipConvex(piece, band);
                if (cut.Count < 3) continue;
                for (int i = 0; i < cut.Count; i++)
                {
                    if (i == 0) all.MoveTo(cut[i].X, cut[i].Y); else all.LineTo(cut[i].X, cut[i].Y);
                }
                all.Close();
            }
        }
        return new Geometry(all);
    }

}
