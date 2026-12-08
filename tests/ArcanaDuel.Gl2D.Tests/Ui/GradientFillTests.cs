using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;
using Xunit.Abstractions;
using GradientStop = ArcanaDuel.Gl2D.Ui.GradientStop;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// Gradient fills of geometries and ellipses, drawn for real through GL off screen. Before this, a gradient on a geometry or an ellipse fell back to its
/// MIDDLE stop as a flat colour: every test here that asserts two regions differ would fail then, and each has a solid-fill control that must stay flat.
/// </summary>
public class GradientFillTests
{
    private const int W = 120, H = 120;
    private readonly ITestOutputHelper output;
    public GradientFillTests(ITestOutputHelper output) => this.output = output;

    private static readonly UiFonts Fonts = UiFonts.Lato();

    private static byte[] Render(Action<DrawingContext> draw, DrawResources? res = null, int w = W, int h = H)
    {
        res ??= new DrawResources();
        return Draw2DSurface.RenderRgba(w, h, c => draw(new DrawingContext(c, Fonts, res)));
    }

    private static (int R, int G, int B, int A) Px(byte[] img, int x, int y, int w = W)
    {
        int i = (y * w + x) * 4;
        return (img[i], img[i + 1], img[i + 2], img[i + 3]);
    }

    private static GradientBrush Rgb(bool horizontal)
    {
        var b = new LinearGradientBrush(new Point(0, 0), horizontal ? new Point(1, 0) : new Point(0, 1));
        b.GradientStops.Add(new GradientStop(Color.Parse("#ff0000"), 0));
        b.GradientStops.Add(new GradientStop(Color.Parse("#00ff00"), 0.5));
        b.GradientStops.Add(new GradientStop(Color.Parse("#0000ff"), 1));
        return b;
    }

    private static Geometry Square(double side) => Geometry.Parse($"M0 0 H{side} V{side} H0 Z");

    // A 40 x 40 geometry at (10,10), red -> green -> blue left to right. Left edge red, middle green, right edge blue.
    // The old middle-stop fallback would make all three the same green.
    [Fact]
    public void Linear_gradient_on_a_geometry_runs_from_the_first_stop_to_the_last()
    {
        var img = Render(dc =>
        {
            dc.PushTransform(Matrix2D.Translate(10, 10));
            dc.DrawGeometry(Rgb(horizontal: true), null, Square(40));
            dc.Pop();
        });
        var left = Px(img, 12, 30);
        var mid = Px(img, 30, 30);
        var right = Px(img, 47, 30);
        output.WriteLine($"left {left}  mid {mid}  right {right}");

        Assert.True(left.R > 200 && left.G < 60 && left.B < 40, $"left should be red: {left}");
        Assert.True(mid.G > 220 && mid.R < 40 && mid.B < 40, $"middle should be green: {mid}");
        Assert.True(right.B > 200 && right.R < 40 && right.G < 60, $"right should be blue: {right}");
        Assert.Equal(255, left.A);
        Assert.Equal(0, Px(img, 5, 30).A);   // outside the shape: nothing drawn
        Assert.Equal(0, Px(img, 55, 30).A);
    }

    // CONTROL: a solid fill of the same shape is the same colour at both ends (so the colour change above is the gradient, not the shape).
    [Fact]
    public void Solid_fill_of_the_same_geometry_is_flat_control()
    {
        var img = Render(dc =>
        {
            dc.PushTransform(Matrix2D.Translate(10, 10));
            dc.DrawGeometry(SolidColorBrush.Hex("#ff0000"), null, Square(40));
            dc.Pop();
        });
        var left = Px(img, 12, 30);
        var right = Px(img, 47, 30);
        Assert.Equal(left, right);
        Assert.True(left.R > 250 && left.G < 5 && left.B < 5, $"{left}");
    }

    // A vertical gradient the way the gold letters use it: pale gold at the top, deep gold at the bottom, and the hole of an even-odd ring stays empty.
    [Fact]
    public void Vertical_gradient_on_an_even_odd_ring_keeps_its_hole_and_changes_down_the_shape()
    {
        var ring = GlTheme.ParseGeometry("F0 M0 0 H60 V60 H0 Z M20 20 H40 V40 H20 Z");
        var gold = new LinearGradientBrush(new Point(0, 0), new Point(0, 1));
        gold.GradientStops.Add(new GradientStop(Color.Parse("#fff3b0"), 0));
        gold.GradientStops.Add(new GradientStop(Color.Parse("#a06a00"), 1));
        var img = Render(dc =>
        {
            dc.PushTransform(Matrix2D.Translate(30, 30));
            dc.DrawGeometry(gold, null, ring);
            dc.Pop();
        });
        var top = Px(img, 60, 33);       // top bar of the ring
        var bottom = Px(img, 60, 87);    // bottom bar
        var hole = Px(img, 60, 60);
        output.WriteLine($"top {top}  bottom {bottom}  hole {hole}");

        Assert.True(top.R > 235 && top.G > 215 && top.B > 140, $"top should be pale gold: {top}");
        Assert.True(bottom.R is > 150 and < 200 && bottom.G < 130 && bottom.B < 30, $"bottom should be deep gold: {bottom}");
        Assert.True(top.G - bottom.G > 90);
        Assert.Equal(0, hole.A);
    }

    // The brush's Opacity still counts on a gradient.
    [Fact]
    public void Gradient_brush_opacity_is_honoured()
    {
        var half = Rgb(horizontal: true);
        half.Opacity = 0.5;
        var img = Render(dc =>
        {
            dc.PushTransform(Matrix2D.Translate(10, 10));
            dc.DrawGeometry(half, null, Square(40));
            dc.Pop();
        });
        Assert.InRange(Px(img, 30, 30).A, 120, 135);
        // CONTROL: the same brush at full opacity is opaque there.
        var full = Render(dc =>
        {
            dc.PushTransform(Matrix2D.Translate(10, 10));
            dc.DrawGeometry(Rgb(horizontal: true), null, Square(40));
            dc.Pop();
        });
        Assert.Equal(255, Px(full, 30, 30).A);
    }

    // PipOrb's pearls and glows: a radial-gradient circle is brighter at the centre than near the edge, and nothing is drawn outside.
    [Fact]
    public void Radial_gradient_circle_is_brighter_at_the_centre_than_at_the_edge()
    {
        var orb = new RadialGradientBrush();
        orb.GradientStops.Add(new GradientStop(Color.Parse("#ffffff"), 0));
        orb.GradientStops.Add(new GradientStop(Color.Parse("#202020"), 1));
        var img = Render(dc => dc.DrawEllipse(orb, null, new Point(60, 60), 40, 40));
        var centre = Px(img, 60, 60);
        var edge = Px(img, 60 + 36, 60);     // t = 0.9
        var outside = Px(img, 60 + 44, 60);
        output.WriteLine($"circle centre {centre}  edge {edge}  outside {outside}");

        Assert.True(centre.R > 240 && centre.G > 240, $"{centre}");
        Assert.True(edge.R < 80, $"{edge}");
        Assert.True(centre.R - edge.R > 150);
        Assert.Equal(255, edge.A);
        Assert.Equal(0, outside.A);
    }

    // CONTROL: a solid circle is as bright at the edge as at the centre.
    [Fact]
    public void Solid_circle_is_flat_control()
    {
        var img = Render(dc => dc.DrawEllipse(SolidColorBrush.Hex("#ffffff"), null, new Point(60, 60), 40, 40));
        Assert.Equal(Px(img, 60, 60), Px(img, 96, 60));
    }

    // A real ellipse (not a circle) goes the general way, through the coverage mask: the radii scale the ramp separately,
    // so the same fraction of each radius is the same shade. If RadiusY were not applied, (60, 60+27) would still be bright.
    [Fact]
    public void Radial_gradient_ellipse_scales_the_ramp_by_each_radius()
    {
        var orb = new RadialGradientBrush();
        orb.GradientStops.Add(new GradientStop(Color.Parse("#ffffff"), 0));
        orb.GradientStops.Add(new GradientStop(Color.Parse("#202020"), 1));
        var img = Render(dc => dc.DrawEllipse(orb, null, new Point(60, 60), 50, 30));
        var centre = Px(img, 60, 60);
        var alongX = Px(img, 60 + 45, 60);   // 0.9 of RadiusX
        var alongY = Px(img, 60, 60 + 27);   // 0.9 of RadiusY
        var outside = Px(img, 60, 60 + 34);
        output.WriteLine($"ellipse centre {centre}  x {alongX}  y {alongY}  outside {outside}");

        Assert.True(centre.R > 240, $"{centre}");
        Assert.True(alongX.R < 80, $"{alongX}");
        Assert.True(alongY.R < 80, $"{alongY}");
        Assert.True(System.Math.Abs(alongX.R - alongY.R) < 20);
        Assert.Equal(0, outside.A);
    }

    // The general (mask) path and the circle fast path agree: an ellipse a hair off round and a true circle give the same centre and edge shades.
    [Fact]
    public void Mask_path_matches_the_circle_fast_path()
    {
        RadialGradientBrush Orb()
        {
            var o = new RadialGradientBrush();
            o.GradientStops.Add(new GradientStop(Color.Parse("#ffffff"), 0));
            o.GradientStops.Add(new GradientStop(Color.Parse("#202020"), 1));
            return o;
        }
        var circle = Render(dc => dc.DrawEllipse(Orb(), null, new Point(60, 60), 40, 40));
        var nearly = Render(dc => dc.DrawEllipse(Orb(), null, new Point(60, 60), 40, 40.5));
        foreach (var (x, y) in new[] { (60, 60), (80, 60), (60, 80), (90, 60), (60, 30) })
        {
            var a = Px(circle, x, y);
            var b = Px(nearly, x, y);
            Assert.True(System.Math.Abs(a.R - b.R) <= 8 && System.Math.Abs(a.A - b.A) <= 8, $"({x},{y}): circle {a} vs mask path {b}");
        }
    }

    // A frame drawn twice with brushes built afresh (as a screen does each frame) finds its masks again: nothing new is cut, and the picture is the same.
    [Fact]
    public void Second_frame_with_fresh_brushes_reuses_the_cache_and_draws_the_same()
    {
        var res = new DrawResources();
        var geometry = Square(40);
        byte[] Frame() => Render(dc =>
        {
            dc.PushTransform(Matrix2D.Translate(10, 10));
            dc.DrawGeometry(Rgb(horizontal: true), null, geometry);
            dc.Pop();
            var orb = new RadialGradientBrush();
            orb.GradientStops.Add(new GradientStop(Color.Parse("#ffffff"), 0));
            orb.GradientStops.Add(new GradientStop(Color.Parse("#202020"), 1));
            dc.DrawEllipse(orb, null, new Point(80, 80), 30, 20);
        }, res);

        var first = Frame();
        int masks = res.Masks.Count;
        var second = Frame();
        Assert.Equal(2, masks);                    // one for the geometry, one for the ellipse
        Assert.Equal(masks, res.Masks.Count);      // nothing new was cut
        Assert.Equal(first, second);
    }

    // Writes the picture the report shows when WD_GRADIENT_PNG names a file: real gold-gradient Lato capitals (outlines, not the middle stop)
    // and radial-gradient pearls, side by side with the flat middle-stop colour the old fallback gave.
    [Fact]
    public void Writes_the_proof_picture_when_asked()
    {
        string? path = Environment.GetEnvironmentVariable("WD_GRADIENT_PNG");
        if (string.IsNullOrEmpty(path)) return;

        const int pw = 560, ph = 300;
        var face = TrueType.Read(Gl2D.Fonts.Bold());

        Geometry Word(string text, double px, out double width)
        {
            double k = px / face.UnitsPerEm, x = 0;
            var g = new PathGeometry();
            foreach (char ch in text)
            {
                int gi = face.GlyphIndex(ch);
                foreach (var sp in face.Outline(gi).SubPaths)
                {
                    g.MoveTo(x + sp.Start.X * k, -sp.Start.Y * k);
                    foreach (var seg in sp.Segments)
                    {
                        double ex = x + seg.End.X * k, ey = -seg.End.Y * k;
                        if (seg.Kind == SegmentKind.Line) g.LineTo(ex, ey);
                        else if (seg.Kind == SegmentKind.Quad) g.QuadTo(x + seg.C1.X * k, -seg.C1.Y * k, ex, ey);
                        else g.CubicTo(x + seg.C1.X * k, -seg.C1.Y * k, x + seg.C2.X * k, -seg.C2.Y * k, ex, ey);
                    }
                    if (sp.Closed) g.Close();
                }
                x += face.AdvanceWidth(gi) * k;
            }
            width = x;
            return new Geometry(g);
        }

        var gold = new LinearGradientBrush(new Point(0, 0), new Point(0, 1));
        gold.GradientStops.Add(new GradientStop(Color.Parse("#fff6c8"), 0));
        gold.GradientStops.Add(new GradientStop(Color.Parse("#f2cf63"), 0.5));
        gold.GradientStops.Add(new GradientStop(Color.Parse("#8a5a00"), 1));
        var middle = SolidColorBrush.Hex("#f2cf63");   // what the old fallback drew: the middle stop, flat

        Brush Pearl(string hi, string mid, string lo)
        {
            var b = new RadialGradientBrush { Center = new Point(0.38, 0.32), RadiusX = 0.75, RadiusY = 0.75 };
            b.GradientStops.Add(new GradientStop(Color.Parse(hi), 0));
            b.GradientStops.Add(new GradientStop(Color.Parse(mid), 0.45));
            b.GradientStops.Add(new GradientStop(Color.Parse(lo), 1));
            return b;
        }

        var img = Draw2DSurface.RenderRgba(pw, ph, c =>
        {
            var dc = new DrawingContext(c, Fonts, new DrawResources());
            dc.DrawRectangle(GlTheme.FeltDeep, null, new Rect(0, 0, pw, ph));
            var word = Word("WIZARD", 84, out double wd);
            dc.PushTransform(Matrix2D.Translate(20, 100));
            dc.DrawGeometry(gold, new Pen(SolidColorBrush.Hex("#2a1a00"), 2.5, LineCap.Round, LineJoin.Round), word);
            dc.Pop();
            dc.PushTransform(Matrix2D.Translate(20, 210));
            dc.DrawGeometry(middle, null, Word("WIZARD", 84, out _));   // the old look, for comparison
            dc.Pop();
            double x = wd + 50;
            dc.DrawEllipse(Pearl("#ffffff", "#8fd0ff", "#1a4a8a"), null, new Point(x + 40, 50), 34, 34);
            dc.DrawEllipse(Pearl("#ffffff", "#ffb0b0", "#8a1a1a"), null, new Point(x + 40, 130), 34, 34);
            dc.DrawEllipse(Pearl("#ffffff", "#b8f0b0", "#1a6a2a"), null, new Point(x + 40, 210), 34, 34);
            dc.DrawEllipse(Pearl("#ffffff", "#ffe08a", "#8a5a00"), null, new Point(x + 40, 270), 34, 20);   // a true ellipse: the mask path
            dc.DrawEllipse(middle, null, new Point(x + 100, 130), 34, 34);                                    // flat middle stop, for comparison
        });
        PngWriter.WriteFile(path, img, pw, ph);
        output.WriteLine("wrote " + path);
    }
}
