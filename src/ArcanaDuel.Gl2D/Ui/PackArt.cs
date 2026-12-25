using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Which part of a pack is drawn: all of it, the torn-off top, or what is left under the tear (the pack rip, <see cref="PackRip"/>).</summary>
internal enum PackCut { None, Top, Rest }

/// <summary>
/// A pack of cards of a draft, drawn as a foil pack with crimped ends (user, 2026-12-05: "visuals for each pack"). Our own drawing: the colour and emblem of its kind,
/// its name across the bottom. The mouse on it shows five cards it can hold (<see cref="WithPreview"/>). The Gl2D twin of the WPF <c>PackArt</c>, the pack art file's other
/// classes as <see cref="PackFoil"/> and <see cref="PackRip"/>.
/// <para>Where the toolkit has no twin of what WPF uses: there is no text alignment, so the words on the pack are an element that wraps and centres its own lines
/// (<see cref="PackName"/>); the foil is the one element of this file that draws; the hard shadow of the words is the same words once more, a pixel off; the preview's
/// <c>Placement=Bottom</c> is a <see cref="HoverTip"/> that is told the pack reaches up for ever, which makes it stand under the pack.</para>
/// </summary>
public sealed class PackArt : Element
{
    public const double PackWidth = 92, PackHeight = 132;

    /// <summary>The share of the pack's height that tears off at the top when the packs are opened.</summary>
    internal const double TearShare = 0.2;

    private readonly PackFoil _foil;
    private readonly Border? _mark;
    private readonly PackName _name;
    private PackCut _cut;

    public PackArt(PackKind kind, double scale = 1)
    {
        Kind = kind;
        Scale = scale;
        Width = PackWidth * scale;
        Height = PackHeight * scale;
        _foil = new PackFoil(kind);
        AddChild(_foil);
        if (kind.Theme == PackTheme.School)
        {
            _mark = CardBrowser.SchoolMark(kind.School!, 40 * scale);
            _mark.HorizontalAlignment = HorizontalAlignment.Center;
            _mark.VerticalAlignment = VerticalAlignment.Top;
            _mark.Margin = new Thickness(0, 34 * scale, 0, 0);
            _mark.IsHitTestVisible = false;
            AddChild(_mark);
        }
        _name = new PackName(Short(kind), 13 * scale, 6 * scale, 22 * scale);
        if (NewLook.On) _name.Visibility = Visibility.Collapsed;       // the new pack has its name in our own letters
        AddChild(_name);
        Name = kind.Name;
    }

    public PackKind Kind { get; }

    /// <summary>How much bigger than <see cref="PackWidth"/> by <see cref="PackHeight"/> it is.</summary>
    public double Scale { get; }

    /// <summary>What it is called (the words a reader of the screen is told).</summary>
    public string Name { get; }

    /// <summary>The words on the pack.</summary>
    internal string Words => _name.Text;

    /// <summary>The school's mark on a school pack, else null.</summary>
    internal Border? Mark => _mark;

    /// <summary>The part that is drawn: all of it, only the top that tears off, or only what is under the tear.</summary>
    internal PackCut Cut
    {
        get => _cut;
        set
        {
            _cut = value;
            _foil.Cut = value;
            bool top = value == PackCut.Top;
            if (_mark is not null) _mark.Visibility = top ? Visibility.Collapsed : Visibility.Visible;
            _name.Visibility = top || NewLook.On ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>What is under the tear shows only below it (the WPF <c>Clip</c> of the part that is left).</summary>
    public override Rect? ClipToBounds => _cut == PackCut.Rest
        ? new Rect(RenderBounds.X, RenderBounds.Y + Height * TearShare, RenderBounds.Width, RenderBounds.Height - Height * TearShare)
        : null;

    /// <summary>The words on the pack: the school, or the kind without "pack".</summary>
    internal static string Short(PackKind kind) => kind.Theme switch
    {
        PackTheme.School => $"{Palette.SchoolName(kind.School)} {kind.Level}",
        _ => kind.Name.Replace(" pack", "", StringComparison.Ordinal),
    };

    protected override Size MeasureOverride(Size available)
    {
        foreach (var child in VisualChildren) child.Measure(new Size(Width, Height));
        return new Size(Width, Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in VisualChildren) child.Arrange(RenderBounds);
        return finalSize;
    }

    /// <summary>Shows a few cards the pack can hold while the mouse rests on it; made only when first shown.</summary>
    public PackArt WithPreview(ContentPack pack, int level)
    {
        // The WPF tip stands under the pack. HoverTip stands above or beside, so it is told the pack reaches up for ever: nothing fits above that, and it stands under it.
        ToolTip = new HoverTip(250, () => Preview(pack, Kind, level), HoverTip.Side.Top, () =>
        {
            var a = HoverTip.OnScreen(this);
            const double Up = 100000;
            return new Rect(a.X, -Up, a.Width, Up + a.Bottom);
        });
        return this;
    }

    /// <summary>Five cards that can be in a pack of this kind, on a board with its name.</summary>
    internal static Element Preview(ContentPack pack, PackKind kind, int level)
    {
        var all = new StackPanel();
        all.Children.Add(PageParts.Label(kind.Name, 18, Palette.Paper, bold: true));
        var intro = PageParts.Label("It can hold cards like these:", 14, "#cfe0d8");
        intro.Margin = new Thickness(0, 2, 0, 6);
        all.Children.Add(intro);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var spell in Draft.Preview(pack, kind, level))
            row.Children.Add(new ScaledCard(spell, level, 0.6) { Margin = new Thickness(3) });
        all.Children.Add(row);
        return new Border
        {
            Child = all, Background = GlTheme.Felt, BorderBrush = GlTheme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(12),
        };
    }

    /// <summary>The emblem of its kind for <see cref="PackLook"/>.</summary>
    internal static string Emblem(PackKind kind) => kind.Theme == PackTheme.AllCards ? "all" : kind.Theme.ToString().ToLowerInvariant();

    internal static string Colour(PackKind kind) => kind.Theme switch
    {
        PackTheme.School => Palette.SchoolColour(kind.School!),
        PackTheme.Shadow => "#4a3a78",
        PackTheme.Fusion => "#c4672b",
        PackTheme.Minion => "#4f8f3c",
        PackTheme.Enchant => "#2e7fae",
        PackTheme.AllCards => "#b98a22",
        PackTheme.Support => "#8a3b52",
        PackTheme.Universal => "#c9b037",
        _ => "#6f8483",
    };
}

/// <summary>The words across the bottom of a pack: white, bold, wrapped to the pack's width and each line in the middle, with a hard black shadow a pixel off.</summary>
internal sealed class PackName : Element
{
    private readonly double _size, _side, _bottom;

    public PackName(string text, double size, double side, double bottom)
    {
        (Text, _size, _side, _bottom) = (text, size, side, bottom);
        IsHitTestVisible = false;
    }

    public string Text { get; }

    /// <summary>The lines the words come to in a box of this width.</summary>
    internal static List<string> Wrap(IFontProvider fonts, string text, double size, double width)
    {
        var atlas = fonts.Atlas(true, size);
        var lines = new List<string>();
        string line = "";
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string next = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && atlas.Measure(next, kern: true).Width > width) { lines.Add(line); line = word; }
            else line = next;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    public override void OnRender(DrawingContext dc)
    {
        var b = RenderBounds;
        var atlas = dc.Fonts.Atlas(true, _size);
        var lines = Wrap(dc.Fonts, Text, _size, b.Width - 2 * _side);
        double y = b.Bottom - _bottom - lines.Count * atlas.LineHeight;
        var shadow = new SolidColorBrush(Color.FromArgb(230, 0, 0, 0));
        foreach (string line in lines)
        {
            double x = b.X + (b.Width - atlas.Measure(line, kern: true).Width) / 2;
            dc.DrawText(line, true, _size, shadow, new Point(x + 1, y + 1));
            dc.DrawText(line, true, _size, GlTheme.Brush("#ffffff"), new Point(x, y));
            y += atlas.LineHeight;
        }
    }
}

/// <summary>
/// The foil of a pack: a body in the colour of its kind, crimped ends, a shine and, for a pack of a theme, its emblem. The torn-off top of the pack rip
/// (<see cref="PackCut.Top"/>) is drawn as a shape of its own that stops at the tear, so it can spin freely: the toolkit's clip under a turn is the box round it, which would
/// show the rest of the pack.
/// </summary>
internal sealed class PackFoil : Element
{
    private static readonly Pen Ink = new(GlTheme.Brush("#2a1b10"), 1.6);

    private readonly PackKind _kind;
    private readonly Color _colour;
    private (double W, double H) _made;
    private Shapes? _shapes;

    public PackFoil(PackKind kind)
    {
        _kind = kind;
        _colour = Color.Parse(PackArt.Colour(kind));
        IsHitTestVisible = false;
    }

    public PackCut Cut { get; set; }

    private Color Shade(double f) => Color.FromRgb((byte)Math.Clamp(_colour.R * f, 0, 255), (byte)Math.Clamp(_colour.G * f, 0, 255), (byte)Math.Clamp(_colour.B * f, 0, 255));

    /// <summary>What is cut once for a size: the bands, the shine, the torn top.</summary>
    private sealed class Shapes
    {
        public Geometry TopBand = null!, BottomBand = null!, Shine = null!, Moon = null!, Shield = null!;
        public Geometry TearBody = null!, TearEdge = null!, TearShine = null!, TearDisc = null!, TearDiscEdge = null!;
        public Brush Body = null!, TearBodyBrush = null!;
    }

    private Shapes Make(double w, double h)
    {
        double crimp = h * 0.1, tear = h * PackArt.TearShare;
        var s = new Shapes { TopBand = Band(w, 1, crimp, top: true), BottomBand = Band(w, h - crimp - 1, crimp, top: false) };

        // The body's gradient runs from its top left to its bottom right.
        var stops = new[] { new GradientStop(Shade(1.25), 0), new GradientStop(Shade(0.7), 1) };
        var body = new LinearGradientBrush(new Point(0, 0), new Point(1, 1));
        body.GradientStops.AddRange(stops);
        s.Body = body;

        double bt = crimp - 2, bb = h - crimp + 2;       // the body's top and bottom
        const double r = 4;
        s.Shine = Poly(Shine(w, h, crimp));
        s.TearShine = Poly(ClipAbove(Shine(w, h, crimp), tear));

        // The torn-off top: the body down to the tear, its edge without the line along the tear, the shine and the pale disc as far as they reach.
        s.TearBody = Wrap(new PathGeometry().MoveTo(1, tear).LineTo(1, bt + r).ArcTo(r, r, 0, false, true, 1 + r, bt).LineTo(w - 1 - r, bt)
            .ArcTo(r, r, 0, false, true, w - 1, bt + r).LineTo(w - 1, tear).Close());
        s.TearEdge = Wrap(new PathGeometry().MoveTo(1, tear).LineTo(1, bt + r).ArcTo(r, r, 0, false, true, 1 + r, bt).LineTo(w - 1 - r, bt)
            .ArcTo(r, r, 0, false, true, w - 1, bt + r).LineTo(w - 1, tear));
        // The same gradient, over the smaller box of the top. The whole body's runs from its top left to its bottom right as the canvas lays a rectangle's gradient (along
        // the line between the two corners, in pixels); a shape's gradient is laid in the unit square of its box. So the axis is worked out in the box's terms: the unit-box
        // brush whose colour at any point is the colour the whole body has there.
        var box = s.TearBody.Path.Bounds(Matrix2D.Identity);
        double axisX = w - 2, axisY = bb - bt, len2 = axisX * axisX + axisY * axisY;
        double gu = box.W * axisX / len2, gv = box.H * axisY / len2;                       // how fast the colour changes along the box's own two sides
        double t0 = ((box.X - 1) * axisX + (box.Y - bt) * axisY) / len2;                    // the colour at the box's own top left
        double g2 = gu * gu + gv * gv;
        var start = new Point(-t0 * gu / g2, -t0 * gv / g2);
        var tearBrush = new LinearGradientBrush(start, new Point(start.X + gu / g2, start.Y + gv / g2));
        tearBrush.GradientStops.AddRange(stops);
        s.TearBodyBrush = tearBrush;

        var (cx, cy, rr) = Disc(w, h, crimp);
        double dy = tear - cy;
        if (Math.Abs(dy) < rr)
        {
            double half = Math.Sqrt(rr * rr - dy * dy);
            bool major = cy < tear;     // the centre is above the tear: more than half of the disc is above it
            s.TearDisc = Wrap(new PathGeometry().MoveTo(cx - half, tear).ArcTo(rr, rr, 0, major, true, cx + half, tear).Close());
            s.TearDiscEdge = Wrap(new PathGeometry().MoveTo(cx - half, tear).ArcTo(rr, rr, 0, major, true, cx + half, tear));
        }
        s.Moon = Moon(cx, cy, rr);
        s.Shield = Shield(cx, cy, rr);
        return s;
    }

    private static Geometry Wrap(PathGeometry p) => new(p);

    private static (double X, double Y, double R) Disc(double w, double h, double crimp) => (w / 2, crimp + 20 + h * 0.13, Math.Min(w, h) * 0.22);

    private static List<(double X, double Y)> Shine(double w, double h, double crimp) => new()
    {
        (w * 0.15, crimp), (w * 0.42, crimp), (w * 0.05, h * 0.62), (1, h * 0.62), (1, h * 0.36),
    };

    private static Geometry Poly(List<(double X, double Y)> points)
    {
        var p = new PathGeometry();
        for (int i = 0; i < points.Count; i++)
        {
            if (i == 0) p.MoveTo(points[i].X, points[i].Y);
            else p.LineTo(points[i].X, points[i].Y);
        }
        return new Geometry(p.Close());
    }

    /// <summary>A polygon cut at a line: what lies above <paramref name="y"/> (smaller y) is kept.</summary>
    internal static List<(double X, double Y)> ClipAbove(List<(double X, double Y)> points, double y)
    {
        var kept = new List<(double X, double Y)>();
        for (int i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            bool inA = a.Y <= y, inB = b.Y <= y;
            if (inA) kept.Add(a);
            if (inA != inB)
            {
                double t = (y - a.Y) / (b.Y - a.Y);
                kept.Add((a.X + (b.X - a.X) * t, y));
            }
        }
        return kept;
    }

    /// <summary>A band with teeth at an end of the pack.</summary>
    private static Geometry Band(double w, double y0, double crimp, bool top)
    {
        const int teeth = 9;
        double step = (w - 2) / teeth, edge = top ? y0 : y0 + crimp, inner = top ? y0 + crimp : y0;
        var p = new PathGeometry().MoveTo(1, inner);
        for (int i = 0; i < teeth; i++)
        {
            p.LineTo(1 + step * (i + 0.5), edge);
            p.LineTo(1 + step * (i + 1), edge + (top ? 3 : -3));
        }
        return new Geometry(p.LineTo(w - 1, inner).Close());
    }

    /// <summary>The moon of a shadow pack: the disc of 0.65 with a bite of 0.55 taken out of it, as two arcs (the toolkit's geometry has no combine).</summary>
    private static Geometry Moon(double cx, double cy, double r)
    {
        double ra = r * 0.65, rb = r * 0.55;
        double bx = cx + r * 0.35, by = cy - r * 0.2;                  // the bite's centre
        double d = Math.Sqrt((bx - cx) * (bx - cx) + (by - cy) * (by - cy));
        double a = (ra * ra - rb * rb + d * d) / (2 * d), hh = Math.Sqrt(Math.Max(0, ra * ra - a * a));
        double ux = (bx - cx) / d, uy = (by - cy) / d;                 // from the disc to the bite
        double px = cx + a * ux, py = cy + a * uy;
        var p1 = (X: px - uy * hh, Y: py + ux * hh);
        var p2 = (X: px + uy * hh, Y: py - ux * hh);
        var path = new PathGeometry();
        // Along the disc, from one meeting point to the other the long way (away from the bite).
        Arc(path, true, cx, cy, ra, p1, p2, Math.Atan2(-uy, -ux));
        // Back along the bite's rim, inside the disc: the way that passes the point of the bite nearest the disc's centre.
        Arc(path, false, bx, by, rb, p2, p1, Math.Atan2(-uy, -ux));
        return new Geometry(path.Close());
    }

    /// <summary>Points on the circle of (<paramref name="cx"/>, <paramref name="cy"/>, <paramref name="r"/>) from one point to another, the way that passes the direction <paramref name="via"/>.</summary>
    private static void Arc(PathGeometry path, bool first, double cx, double cy, double r, (double X, double Y) from, (double X, double Y) to, double via)
    {
        double a0 = Math.Atan2(from.Y - cy, from.X - cx), a1 = Math.Atan2(to.Y - cy, to.X - cx);
        double Turn(double a, double b) => ((b - a) % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI);     // a to b going up
        double sweep = Turn(a0, a1);
        if (Turn(a0, via) > sweep) sweep -= 2 * Math.PI;              // the way up does not pass it: go down instead
        const int steps = 36;
        for (int i = 0; i <= steps; i++)
        {
            double a = a0 + sweep * i / steps;
            double x = cx + r * Math.Cos(a), y = cy + r * Math.Sin(a);
            if (first && i == 0) path.MoveTo(x, y);
            else path.LineTo(x, y);
        }
    }

    /// <summary>The shield of a support pack.</summary>
    private static Geometry Shield(double cx, double cy, double r) => new(new PathGeometry()
        .MoveTo(cx - r * 0.48, cy - r * 0.5).LineTo(cx + r * 0.48, cy - r * 0.5).LineTo(cx + r * 0.44, cy + r * 0.05)
        .QuadTo(cx + r * 0.3, cy + r * 0.45, cx, cy + r * 0.66).QuadTo(cx - r * 0.3, cy + r * 0.45, cx - r * 0.44, cy + r * 0.05).Close());

    public override void OnRender(DrawingContext dc)
    {
        double w = RenderBounds.Width, h = RenderBounds.Height;
        if (w <= 0 || h <= 0) return;
        if (NewLook.On)
        {
            PackLook.Draw(new LookBoard(dc, RenderBounds), w / PackLook.W, PackArt.Colour(_kind), PackArt.Emblem(_kind), PackArt.Short(_kind), Cut == PackCut.Top);
            return;
        }
        if (_shapes is null || _made != (w, h)) { _shapes = Make(w, h); _made = (w, h); }
        var s = _shapes;
        double crimp = h * 0.1;
        dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));

        // The body.
        bool top = Cut == PackCut.Top;
        if (top)
        {
            dc.DrawGeometry(s.TearBodyBrush, null, s.TearBody);
            dc.DrawGeometry(null, Ink, s.TearEdge);
        }
        else dc.DrawRoundedRectangle(s.Body, Ink, new Rect(1, crimp - 2, w - 2, h - 2 * crimp + 4), 4, 4);

        // Crimped ends: a band with teeth.
        var bandBrush = new SolidColorBrush(Shade(0.85));
        var rib = new Pen(new SolidColorBrush(Shade(0.6)), 1);
        foreach (bool onTop in new[] { true, false })
        {
            if (top && !onTop) continue;
            double y0 = onTop ? 1 : h - crimp - 1;
            dc.DrawGeometry(bandBrush, Ink, onTop ? s.TopBand : s.BottomBand);
            for (double x = 6; x < w - 4; x += 5)
                dc.DrawLine(rib, new Point(x, y0 + crimp * 0.3), new Point(x, y0 + crimp * 0.8));
        }

        // A shine across the foil.
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)), null, top ? s.TearShine : s.Shine);

        // The emblem of a theme, in a pale disc; a school pack shows its school mark over this instead.
        var (cx, cy, r) = Disc(w, h, crimp);
        bool school = _kind.Theme == PackTheme.School;
        if (top)
        {
            if (!school && s.TearDisc is not null)
            {
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(210, 0xf4, 0xe8, 0xc8)), null, s.TearDisc);
                dc.DrawGeometry(null, Ink, s.TearDiscEdge);
            }
            dc.Pop();
            return;      // no emblem reaches up into the top
        }
        if (!school) dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(210, 0xf4, 0xe8, 0xc8)), Ink, new Point(cx, cy), r, r);
        Emblem(dc, s, new Point(cx, cy), r);
        dc.Pop();
    }

    private void Emblem(DrawingContext dc, Shapes s, Point centre, double r)
    {
        var mark = new SolidColorBrush(Shade(0.75));
        var line = new Pen(mark, 2.2, LineCap.Round);
        var white = GlTheme.Brush("#ffffff");
        switch (_kind.Theme)
        {
            case PackTheme.Shadow:          // a crescent
                dc.DrawGeometry(mark, null, s.Moon);
                break;
            case PackTheme.Fusion:          // two rings that meet
                dc.DrawEllipse(null, line, new Point(centre.X - r * 0.25, centre.Y), r * 0.42, r * 0.42);
                dc.DrawEllipse(null, line, new Point(centre.X + r * 0.25, centre.Y), r * 0.42, r * 0.42);
                break;
            case PackTheme.Minion:          // a little helper: a head with two eyes
                dc.DrawEllipse(mark, null, new Point(centre.X, centre.Y + r * 0.1), r * 0.5, r * 0.45);
                dc.DrawEllipse(white, null, new Point(centre.X - r * 0.18, centre.Y), r * 0.12, r * 0.12);
                dc.DrawEllipse(white, null, new Point(centre.X + r * 0.18, centre.Y), r * 0.12, r * 0.12);
                dc.DrawLine(line, new Point(centre.X - r * 0.3, centre.Y - r * 0.3), new Point(centre.X - r * 0.45, centre.Y - r * 0.65));
                dc.DrawLine(line, new Point(centre.X + r * 0.3, centre.Y - r * 0.3), new Point(centre.X + r * 0.45, centre.Y - r * 0.65));
                break;
            case PackTheme.Enchant:         // a sparkle
                for (int i = 0; i < 4; i++)
                {
                    double a = i * Math.PI / 4;
                    double len = i % 2 == 0 ? r * 0.7 : r * 0.4;
                    dc.DrawLine(line, new Point(centre.X - Math.Cos(a) * len, centre.Y - Math.Sin(a) * len), new Point(centre.X + Math.Cos(a) * len, centre.Y + Math.Sin(a) * len));
                }
                break;
            case PackTheme.Support:         // a shield with a sword up the middle
                dc.DrawGeometry(null, line, s.Shield);
                dc.DrawLine(line, new Point(centre.X, centre.Y - r * 0.78), new Point(centre.X, centre.Y + r * 0.42));
                dc.DrawLine(line, new Point(centre.X - r * 0.2, centre.Y - r * 0.3), new Point(centre.X + r * 0.2, centre.Y - r * 0.3));
                break;
            case PackTheme.Universal:       // a five-pointed star
            {
                var star = new PathGeometry();
                for (int i = 0; i < 10; i++)
                {
                    double rad = i % 2 == 0 ? r * 0.72 : r * 0.3;
                    double a = -Math.PI / 2 + i * Math.PI / 5;
                    double x = centre.X + Math.Cos(a) * rad, y = centre.Y + Math.Sin(a) * rad;
                    if (i == 0) star.MoveTo(x, y);
                    else star.LineTo(x, y);
                }
                dc.DrawGeometry(mark, null, new Geometry(star.Close()));
                break;
            }
            case PackTheme.AllCards:        // three cards in a fan
            case PackTheme.Basic:           // one plain card
                int cards = _kind.Theme == PackTheme.Basic ? 1 : 3;
                var edge = new Pen(mark, 1.6);
                for (int i = 0; i < cards; i++)
                {
                    double angle = cards == 1 ? 0 : (i - 1) * 18;
                    double px = centre.X, py = centre.Y + r * 0.5;
                    dc.PushTransform(Matrix2D.Multiply(Matrix2D.Multiply(Matrix2D.Translate((float)-px, (float)-py), Matrix2D.RotateDegrees((float)angle)), Matrix2D.Translate((float)px, (float)py)));
                    dc.DrawRoundedRectangle(white, edge, new Rect(centre.X - r * 0.32, centre.Y - r * 0.5, r * 0.64, r * 0.95), 2, 2);
                    dc.Pop();
                }
                break;
        }
    }
}

/// <summary>A card drawn smaller than it is made, with the room of the smaller size (the WPF <c>LayoutTransform</c> of a <c>ScaleTransform</c>; the toolkit's
/// <see cref="Element.RenderTransform"/> keeps the room of the whole card). The card takes no mouse of its own, so a tip on this takes the mouse over the whole of it.</summary>
internal sealed class ScaledCard : Element
{
    private readonly CardControl _card = new() { IsHitTestVisible = false };
    private readonly double _k;

    public ScaledCard(Spell spell, int level, double k)
    {
        (Spell, _k) = (spell, k);
        _card.Update(DisplayModels.Face(new CardView(0, spell, false, true), level), selected: false);
        AddChild(_card);
    }

    public Spell Spell { get; }

    public CardControl Card => _card;

    protected override Size MeasureOverride(Size available)
    {
        _card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(CardControl.CardWidth * _k, CardControl.CardHeight * _k);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _card.RenderTransform = Matrix2D.Scale((float)_k, (float)_k);
        _card.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, CardControl.CardWidth, CardControl.CardHeight));
        return finalSize;
    }
}

/// <summary>The packs of a draft on a stack, all torn open at once (user, 2026-12-05): the crimped tops fly off, the packs drop away and the cards fan up. Lies over
/// the page that holds the cards; a click ends it, and it ends by itself. The Gl2D twin of the WPF <c>PackRip</c>.
/// <para>Where the toolkit has no twin of what WPF uses: there are no storyboards on each part, so one tween of the time (<see cref="Seconds"/> and a little more) runs and
/// <see cref="Seek"/> sets every part from the time, by the same curves and the same delays; nothing is chosen by chance. The stage of 600 by 420 shrinks to a small window
/// (the Viewbox of <c>StretchDirection.DownOnly</c>) by a scale on each part. It starts when it is first drawn on a screen.</para></summary>
internal sealed class PackRip : Element
{
    public const double Seconds = 1.9;
    private const double StageWidth = 600, StageHeight = 420, Scale = 1.6;

    private sealed record Part(Element Element, double X, double Y, double Width, double Height);

    private readonly List<(Part Part, double Angle, double At)> _backs = new();
    private readonly List<(Part Under, Part Top, int Index)> _packs = new();
    private readonly TextBlock _words;
    private readonly Brush _shade = new SolidColorBrush(Color.FromArgb(0xd8, 0x08, 0x14, 0x12));
    private double _k = 1, _sx, _sy, _time;
    private bool _ended, _started;

    /// <summary>It has ended and taken itself off the page.</summary>
    public event Action? Done;

    public PackRip(IReadOnlyList<PackKind> kinds)
    {
        _words = PageParts.Label($"Opening {PageParts.Count(kinds.Count, "pack")}...", 26, Palette.Paper, bold: true);
        AddChild(_words);

        double pw = PackArt.PackWidth * Scale, ph = PackArt.PackHeight * Scale;
        double x0 = 300 - pw / 2, y0 = 150 - ph / 2 + kinds.Count * 2.5;
        // Card backs that fan up out of the stack.
        for (int i = 0; i < Math.Min(9, kinds.Count * Draft.CardsInPack); i++)
        {
            var back = new Border
            {
                Width = 64, Height = 92, CornerRadius = new CornerRadius(6), Background = GlTheme.Brush("#2c3f7a"), BorderBrush = GlTheme.Brush("#e9d39a"),
                BorderThickness = new Thickness(2.5), Opacity = 0,
            };
            AddChild(back);
            _backs.Add((new Part(back, 300 - 32, 150, 64, 92), (i - 4) * 13, 0.75 + i * 0.04));
        }
        // The stack, the bottom pack first. Every pack is two parts: its top, torn off, and the rest.
        for (int i = kinds.Count - 1; i >= 0; i--)
        {
            double x = x0 + (i % 2 == 0 ? -1 : 1) * Math.Min(i, 6) * 1.5, y = y0 - i * 5;
            var rest = new PackArt(kinds[i], Scale) { Cut = PackCut.Rest };
            var top = new PackArt(kinds[i], Scale) { Cut = PackCut.Top };
            AddChild(rest);
            AddChild(top);
            _packs.Add((new Part(rest, x, y, pw, ph), new Part(top, x, y, pw, ph), i));
        }
        Seek(0);
    }

    /// <summary>How far on it is, in seconds.</summary>
    internal double Time => _time;

    internal bool Ended => _ended;

    /// <summary>The cards that fan up and the packs, for tests.</summary>
    internal int BackCount => _backs.Count;

    internal IReadOnlyList<PackArt> Tops => _packs.Select(p => (PackArt)p.Top.Element).ToArray();
    internal IReadOnlyList<PackArt> Rests => _packs.Select(p => (PackArt)p.Under.Element).ToArray();

    // ---- the time ----

    private static double Part01(double t, double begin, double duration) => Math.Clamp((t - begin) / duration, 0, 1);
    private static double QuadOut(double p) => 1 - (1 - p) * (1 - p);
    private static double QuadIn(double p) => p * p;
    private static double CubicOut(double p) => 1 - (1 - p) * (1 - p) * (1 - p);

    /// <summary>The WPF <c>BackEase</c>, ease out: runs past 1 and settles.</summary>
    private static double BackOut(double p, double amplitude)
    {
        double s = 1 - p;
        return 1 - (s * s * s - amplitude * s * Math.Sin(Math.PI * s));
    }

    /// <summary>Sets every part as it is <paramref name="t"/> seconds in.</summary>
    internal void Seek(double t)
    {
        _time = t;
        const double rip = 0.55;
        foreach (var (part, angle, at) in _backs)
        {
            double turn = BackOut(Part01(t, at, 0.6), 0.4) * angle, lift = -120 * CubicOut(Part01(t, at, 0.6));
            part.Element.Opacity = Part01(t, at, 0.2);
            part.Element.RenderTransform = Place(part, turn, 0, lift, 0.5, 1);
        }
        foreach (var (rest, top, i) in _packs)
        {
            double fly = QuadOut(Part01(t, 0, rip));
            top.Element.RenderTransform = Place(top, (40 + i * 5) * Part01(t, 0, rip), (160 + i * 9) * fly, (-140 - i * 6) * fly, 0.9, 0.1);
            top.Element.Opacity = 1 - Part01(t, 0.25, rip);
            rest.Element.RenderTransform = Place(rest, 0, 0, 220 * QuadIn(Part01(t, 0.6, 0.7)), 0, 0);
            rest.Element.Opacity = 1 - Part01(t, 0.85, 0.5);
        }
        Opacity = 1 - Part01(t, Seconds - 0.3, 0.3);
    }

    /// <summary>What the WPF group of a turn about the part's own point and a move does, then the scale of the stage on the screen.</summary>
    private Matrix2D Place(Part part, double angle, double dx, double dy, double originX, double originY)
    {
        float ox = (float)(part.Width * originX), oy = (float)(part.Height * originY);
        var m = Matrix2D.Multiply(Matrix2D.Translate(-ox, -oy), Matrix2D.RotateDegrees((float)angle));
        m = Matrix2D.Multiply(m, Matrix2D.Translate(ox + (float)dx, oy + (float)dy));
        return Matrix2D.Multiply(m, Matrix2D.Scale((float)_k, (float)_k));
    }

    /// <summary>Ends now and takes itself off the page.</summary>
    public void End()
    {
        if (_ended) return;
        _ended = true;
        if (Parent is Panel panel) panel.Children.Remove(this);
        Done?.Invoke();
        Done = null;
    }

    // ---- layout and drawing ----

    protected override Size MeasureOverride(Size available)
    {
        foreach (var child in VisualChildren) child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Size.Empty;      // it lies over the whole of the page it is on
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // The stage of 600 by 420 is centred and only ever made smaller to fit.
        _k = Math.Min(1, Math.Min(finalSize.Width / StageWidth, finalSize.Height / StageHeight));
        _sx = RenderBounds.X + (finalSize.Width - StageWidth * _k) / 2;
        _sy = RenderBounds.Y + (finalSize.Height - StageHeight * _k) / 2;
        foreach (var (part, _, _) in _backs) Arrange(part);
        foreach (var (rest, top, _) in _packs) { Arrange(rest); Arrange(top); }
        var d = _words.DesiredSize;
        _words.Arrange(new Rect(RenderBounds.X + (finalSize.Width - d.Width) / 2, RenderBounds.Bottom - 40 - d.Height, d.Width, d.Height));
        Seek(_time);
        return finalSize;
    }

    private void Arrange(Part part) => part.Element.Arrange(new Rect(_sx + part.X * _k, _sy + part.Y * _k, part.Width, part.Height));

    public override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(_shade, null, RenderBounds);
        Start();
    }

    /// <summary>It starts when it is first drawn on a screen (the host runs the tween).</summary>
    private void Start()
    {
        if (_started || _ended || OwnerHost is not { } host) return;
        _started = true;
        var run = new DoubleAnimation(0, Seconds + 0.25, TimeSpan.FromSeconds(Seconds + 0.25), t => { if (!_ended) Seek(t); });
        run.Completed += End;
        host.Run(run);
    }

    protected override bool HitSelf(Point p) => RenderBounds.Contains(p);

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        End();
        e.Handled = true;
    }
}
