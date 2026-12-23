using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Media;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.App.Ui;

/// <summary>The duelling ring as a doodle, in the same brown pen and cream sticker edge as the wizards: a band of uneven paving
/// stones, a gold hoop, and a floor of blackboard with a chalk star and the signs of the eight places round it.
/// In perspective (its box is wide and short). Purely decorative; takes no clicks. The wobble is fixed, so it never shimmers.</summary>
internal sealed class RingLayer : FrameworkElement
{
    private Drawing? _global;
    private (int Side, int A, int B) _places = (4, 4, 4);

    /// <summary>Where the places are: their signs are drawn on the floor in front of them.</summary>
    public void SetPlaces(int sideSize, int sizeA, int sizeB)
    {
        var next = CircleLayout.IsWide(sideSize) ? (sideSize, sizeA, sizeB) : (4, 4, 4);
        if (next == _places) return;
        _places = next;
        InvalidateVisual();
    }

    public RingLayer() => IsHitTestVisible = false;

    /// <summary>The colour of the floor in the new look: every place has its own.</summary>
    public string Felt { get; set; } = Places.Square.Felt;

    /// <summary>The picture of the global spell in force: it lies on the star in the middle. Null = the star's own face.</summary>
    public void SetGlobal(Drawing? picture)
    {
        if (ReferenceEquals(picture, _global)) return;
        _global = picture;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var c = new Point(0.5 * w, 0.5 * h);
        double rx = CircleLayout.RadiusX * w;
        double ry = CircleLayout.RadiusY * h;
        if (NewLook.On)
        {
            DuelLook.Ring(new LookBoard(dc, this), w, h, Felt, CircleLayout.IsWide(_places.Side), CircleLayout.All(_places.Side, _places.A, _places.B).Select(p =>
                DuelLook.On(p.Spot, PlaceSign.Name(p.Seat.Team, p.Spot.Mark), PlaceSign.Colour(p.Seat.Team, p.Spot.Mark))), _global is null);
            if (_global is { Bounds.IsEmpty: false }) Global(dc, _global, c, rx, ry);
            return;
        }
        double pen = Math.Clamp(ry / 110, 1.8, 4.2);
        var ink = DoodlePart.RoundPen(DoodlePart.Ink, pen);
        var thin = DoodlePart.RoundPen(DoodlePart.Ink, pen * 0.7);

        // A slab of a side, so the ring stands up from the ground, with the sticker edge round all of it.
        double side = ry * 0.07;
        var under = new Point(c.X, c.Y + side);
        var edge = DoodlePart.RoundPen(DoodlePart.Halo, pen * 3.4);
        dc.DrawGeometry(Faded("#0b1c1d", 0.45), null, DoodlePart.Wobbly(new Point(c.X, c.Y + side * 2.1), rx * 1.02, ry * 1.03, 0.4));
        dc.DrawGeometry(Theme.Brush(DoodlePart.Halo), edge, DoodlePart.Wobbly(under, rx, ry, 0.4, 0.004));
        dc.DrawGeometry(Theme.Brush(DoodlePart.Halo), edge, DoodlePart.Wobbly(c, rx, ry, 0.4, 0.004));
        dc.DrawGeometry(Theme.Brush("#7b7466"), ink, DoodlePart.Wobbly(under, rx, ry, 0.4, 0.004));

        // The paving: two rows of stones, each a slightly different grey, the joints drawn by hand.
        dc.DrawGeometry(Theme.Brush("#b9b2a0"), ink, DoodlePart.Wobbly(c, rx, ry, 0.4, 0.004));
        const double outer = 0.985, mid = 0.885, inner = 0.79;
        Stones(dc, c, rx, ry, mid, outer, 38, 0.0, thin);
        Stones(dc, c, rx, ry, inner, mid, 32, 0.35, thin);

        // The gold hoop.
        dc.DrawGeometry(Theme.Brush("#e9b93f"), ink, DoodlePart.Wobbly(c, rx * inner, ry * inner, 2.1, 0.004));
        dc.DrawGeometry(null, DoodlePart.RoundPen("#ffe28a", pen * 1.1), DoodlePart.Wobbly(new Point(c.X, c.Y - ry * 0.004), rx * 0.762, ry * 0.762, 2.1, 0.004));

        // The floor: a blackboard.
        dc.DrawGeometry(Theme.Brush("#24524f"), ink, DoodlePart.Wobbly(c, rx * 0.73, ry * 0.73, 3.2, 0.004));
        var chalk = new Pen(Faded("#f3f5ee", 0.62), pen * 1.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var faint = new Pen(Faded("#f3f5ee", 0.26), pen * 0.9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.DrawGeometry(null, faint, DoodlePart.Wobbly(c, rx * 0.66, ry * 0.66, 5.0, 0.006));
        dc.DrawGeometry(null, chalk, DoodlePart.Wobbly(c, rx * 0.42, ry * 0.42, 1.1, 0.012));
        dc.DrawGeometry(null, faint, DoodlePart.Wobbly(c, rx * 0.43, ry * 0.425, 4.4, 0.012));      // went round twice

        // In front of each place its sign, as in Wizard101, in coloured chalk. Between the two sides, where nobody stands, rubbed-out sums.
        Point Floor(double deg) => new(c.X + rx * 0.54 * Math.Cos(deg * Math.PI / 180), c.Y + ry * 0.54 * Math.Sin(deg * Math.PI / 180));
        foreach (var (seat, spot) in CircleLayout.All(_places.Side, _places.A, _places.B))
        {
            double deg = Math.Atan2(spot.Y - CircleLayout.CentreY, (spot.X - CircleLayout.CentreX) * CircleLayout.RadiusY / CircleLayout.RadiusX) * 180 / Math.PI;
            var colour = Theme.Brush(PlaceSign.Colour(seat.Team, spot.Mark));
            PlaceSign.Draw(dc, PlaceSign.Name(seat.Team, spot.Mark), Floor(deg), rx * 0.062, Theme.Blend(colour.Color.ToString(), "#ffffff", 0.72), Theme.Brush("#24524f"), Math.Clamp(ry / rx * 1.25, 0.4, 1));
        }
        if (!CircleLayout.IsWide(_places.Side))
            for (int i = 0; i < 4; i++) Scribble(dc, Floor(new[] { 60.0, 240, 70, 250 }[i]), Math.Min(rx, ry * 2) * 0.03, i, faint);

        // The star in the middle, coloured in with the side of the chalk.
        var star = Star(c, rx * 0.36, ry * 0.36);
        dc.DrawGeometry(Theme.Brush("#f2c14b"), ink, star);
        dc.PushClip(star);
        var hatch = DoodlePart.RoundPen("#ffdf85", pen * 1.5);
        for (double x = -0.5; x < 0.5; x += 0.045)
            dc.DrawLine(hatch, new Point(c.X + rx * (x - 0.10), c.Y + ry * 0.4), new Point(c.X + rx * (x + 0.10), c.Y - ry * 0.4));
        dc.Pop();
        dc.DrawGeometry(null, ink, star);

        if (_global is { Bounds.IsEmpty: false })
        {
            Global(dc, _global, c, rx, ry);
            return;
        }

        // And a face on it, because there was room.
        double fx = rx * 0.055, fy = ry * 0.07;
        dc.DrawEllipse(Theme.Brush(DoodlePart.Ink), null, new Point(c.X - fx, c.Y - fy * 0.5), rx * 0.011, ry * 0.034);
        dc.DrawEllipse(Theme.Brush(DoodlePart.Ink), null, new Point(c.X + fx, c.Y - fy * 0.5), rx * 0.011, ry * 0.034);
        var smile = new StreamGeometry();
        using (var s = smile.Open())
        {
            s.BeginFigure(new Point(c.X - fx * 1.3, c.Y + fy * 0.55), false, false);
            s.QuadraticBezierTo(new Point(c.X, c.Y + fy * 2.0), new Point(c.X + fx * 1.3, c.Y + fy * 0.5), true, true);
        }
        smile.Freeze();
        dc.DrawGeometry(null, ink, smile);
    }

    private static void Global(DrawingContext dc, Drawing picture, Point c, double rx, double ry)
    {
        var box = picture.Bounds;
        double k = Math.Min(rx * 0.62 / box.Width, ry * 0.66 / box.Height);
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, c.X - (box.X + box.Width / 2) * k, c.Y - (box.Y + box.Height / 2) * k));
        dc.DrawDrawing(picture);
        dc.Pop();
    }

    /// <summary>One row of paving stones between two radii.</summary>
    private static void Stones(DrawingContext dc, Point c, double rx, double ry, double from, double to, int count, double turn, Pen joint)
    {
        string[] greys = { "#c6bfae", "#aea692", "#bab29d", "#cfc9ba", "#a59d8b" };
        Point At(double a, double r) => new(c.X + rx * r * Math.Cos(a), c.Y + ry * r * Math.Sin(a));
        double Jog(int i) => 0.035 * Math.Sin(i * 12.9898 + turn * 7);
        for (int i = 0; i < count; i++)
        {
            double a0 = (i + turn) * 2 * Math.PI / count + Jog(i), a1 = (i + 1 + turn) * 2 * Math.PI / count + Jog((i + 1) % count);
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(At(a0, from), true, true);
                s.LineTo(At(a0 + 0.008, to), true, true);
                for (int k = 1; k <= 4; k++) s.LineTo(At(a0 + (a1 - a0) * k / 4, to), true, true);
                s.LineTo(At(a1, from), true, true);
                for (int k = 3; k >= 1; k--) s.LineTo(At(a0 + (a1 - a0) * k / 4, from), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(Theme.Brush(greys[(i * 7 + (int)(turn * 10)) % greys.Length]), joint, g);
        }
    }

    private static void Scribble(DrawingContext dc, Point p, double r, int kind, Pen pen)
    {
        void L(double x0, double y0, double x1, double y1) =>
            dc.DrawLine(pen, new Point(p.X + x0 * r, p.Y + y0 * r * 0.6), new Point(p.X + x1 * r, p.Y + y1 * r * 0.6));
        switch (kind % 5)
        {
            case 0: L(-1, 0, 1, 0); L(0, -1, 0, 1); break;                                             // plus
            case 1: dc.DrawGeometry(null, pen, DoodlePart.Wobbly(p, r * 0.9, r * 0.55, kind, 0.04)); break;
            case 2: L(-1, 0.8, 0, -1); L(0, -1, 1, 0.8); L(1, 0.8, -1, 0.8); break;                    // hat
            case 3: L(-1, -0.4, 1, -0.4); L(-1, 0.4, 1, 0.4); break;                                   // equals
            default: L(-1, 0.5, -0.4, -0.5); L(-0.4, -0.5, 0.2, 0.5); L(0.2, 0.5, 0.9, -0.5); break;   // squiggle
        }
    }

    private static Geometry Star(Point c, double rx, double ry)
    {
        var g = new StreamGeometry();
        using (var s = g.Open())
            for (int i = 0; i < 10; i++)
            {
                double a = i * Math.PI / 5 - Math.PI / 2 + 0.03 * Math.Sin(i * 5.1);
                double r = (i % 2 == 0 ? 1.0 : 0.5) * (1 + 0.04 * Math.Sin(i * 9.7));
                var p = new Point(c.X + rx * r * Math.Cos(a), c.Y + ry * r * Math.Sin(a));
                if (i == 0) s.BeginFigure(p, true, true); else s.LineTo(p, true, true);
            }
        g.Freeze();
        return g;
    }

    private static SolidColorBrush Faded(string hex, double opacity)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = opacity };
        b.Freeze();
        return b;
    }
}
