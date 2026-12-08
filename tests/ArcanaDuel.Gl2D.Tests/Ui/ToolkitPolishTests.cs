using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Render.Draw2D;
using Xunit.Abstractions;
using GradientStop = ArcanaDuel.Gl2D.Ui.GradientStop;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// Phase C toolkit polish: the DockPanel height, the radial gradient origin, gradient pens, the rounded clip, stable cache keys for lines and ellipses, and the cache bound.
/// Each fix has a test that fails when the fix is taken out (the report says how that was run).
/// </summary>
public class ToolkitPolishTests
{
    private const int W = 120, H = 120;
    private readonly ITestOutputHelper output;
    public ToolkitPolishTests(ITestOutputHelper output) => this.output = output;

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

    private static Border Block(double w, double h) => new() { Width = w, Height = h, Background = SolidColorBrush.Hex("#336699") };

    // ---------------------------------------------------------------- a. DockPanel

    // Only left/right children: the old measure added their widths and ignored their heights, so the panel was 0 high.
    [Fact]
    public void DockPanel_with_only_left_and_right_children_is_as_high_as_the_tallest()
    {
        var dock = new DockPanel { LastChildFill = false };
        var a = Block(30, 20); DockPanel.SetDock(a, Dock.Left);
        var b = Block(40, 50); DockPanel.SetDock(b, Dock.Right);
        dock.Children.Add(a);
        dock.Children.Add(b);
        dock.Measure(new Size(500, 500));
        output.WriteLine($"desired {dock.DesiredSize}");
        Assert.Equal(70, dock.DesiredSize.Width);
        Assert.Equal(50, dock.DesiredSize.Height);
    }

    // WPF's rule: a left child asks for what is docked above it plus its own height; a top child for what is docked beside it plus its own width.
    [Fact]
    public void DockPanel_measure_follows_the_wpf_rule_with_mixed_docks()
    {
        var dock = new DockPanel { LastChildFill = false };
        var top = Block(30, 10); DockPanel.SetDock(top, Dock.Top);       // 30 x 10
        var left = Block(20, 40); DockPanel.SetDock(left, Dock.Left);    // under the top one: needs 10 + 40 high
        var bottom = Block(100, 5); DockPanel.SetDock(bottom, Dock.Bottom); // beside the left one: needs 20 + 100 wide
        dock.Children.Add(top);
        dock.Children.Add(left);
        dock.Children.Add(bottom);
        dock.Measure(new Size(500, 500));
        output.WriteLine($"desired {dock.DesiredSize}");
        Assert.Equal(120, dock.DesiredSize.Width);    // max(30, 20 + 100)
        Assert.Equal(50, dock.DesiredSize.Height);    // max(10 + 40 (left, under the top one), 15 (all the heights docked above and below))
    }

    // CONTROL (unchanged behaviour): top/bottom only still stacks heights and takes the widest.
    [Fact]
    public void DockPanel_with_only_top_and_bottom_children_still_stacks_heights()
    {
        var dock = new DockPanel { LastChildFill = false };
        var a = Block(30, 20); DockPanel.SetDock(a, Dock.Top);
        var b = Block(70, 15); DockPanel.SetDock(b, Dock.Bottom);
        dock.Children.Add(a);
        dock.Children.Add(b);
        dock.Measure(new Size(500, 500));
        Assert.Equal(70, dock.DesiredSize.Width);
        Assert.Equal(35, dock.DesiredSize.Height);
    }

    // ---------------------------------------------------------------- b. GradientOrigin

    private static RadialGradientBrush WhiteToBlack(Point? origin = null)
    {
        var b = new RadialGradientBrush();
        b.GradientStops.Add(new GradientStop(Color.Parse("#ffffff"), 0));
        b.GradientStops.Add(new GradientStop(Color.Parse("#000000"), 1));
        if (origin is { } o) b.GradientOrigin = o;
        return b;
    }

    // A circle r 40 at (60,60), origin at (0.25,0.25) of its box: offset 0 (white) lies at pixel (40,40). The point (60,60) is 0.414 of the way from there to the rim: grey ~149.
    [Fact]
    public void Radial_gradient_origin_moves_the_highlight()
    {
        var img = Render(dc => dc.DrawEllipse(WhiteToBlack(new Point(0.25, 0.25)), null, new Point(60, 60), 40, 40));
        var atOrigin = Px(img, 40, 40);
        var middle = Px(img, 60, 60);
        var far = Px(img, 88, 88);
        output.WriteLine($"origin {atOrigin}  middle {middle}  far {far}");
        Assert.True(atOrigin.R >= 235, $"white at the origin: {atOrigin}");
        Assert.InRange(middle.R, 135, 165);                   // 255 * (1 - 0.414) = 149
        Assert.True(far.R < 45, $"dark near the rim away from the origin: {far}");
        Assert.Equal(255, middle.A);
    }

    // CONTROL: with no origin (or the centre as the origin) the highlight is in the middle, and the two are the same picture.
    [Fact]
    public void Radial_gradient_without_an_origin_is_centred_and_equals_origin_at_the_centre()
    {
        var plain = Render(dc => dc.DrawEllipse(WhiteToBlack(), null, new Point(60, 60), 40, 40));
        var same = Render(dc => dc.DrawEllipse(WhiteToBlack(new Point(0.5, 0.5)), null, new Point(60, 60), 40, 40));
        Assert.True(Px(plain, 60, 60).R >= 245);
        Assert.True(Px(plain, 40, 40).R < 170);               // 28 px from the centre of a 40 px radius: ~ 0.7 of the way out
        Assert.Equal(plain, same);
    }

    // The origin works on a rounded rectangle and on a true ellipse (the mask path) too.
    [Fact]
    public void Radial_gradient_origin_works_on_rectangles_and_ellipses()
    {
        var rect = Render(dc => dc.DrawRoundedRectangle(WhiteToBlack(new Point(0.2, 0.2)), null, new Rect(10, 10, 100, 100), 6, 6));
        Assert.True(Px(rect, 30, 30).R >= 235, $"rect highlight at its origin: {Px(rect, 30, 30)}");
        Assert.True(Px(rect, 90, 90).R < 120, $"rect dark away from it: {Px(rect, 90, 90)}");
        var oval = Render(dc => dc.DrawEllipse(WhiteToBlack(new Point(0.25, 0.5)), null, new Point(60, 60), 50, 30));
        Assert.True(Px(oval, 35, 60).R >= 235, $"oval highlight at its origin: {Px(oval, 35, 60)}");
        Assert.True(Px(oval, 100, 60).R < 60, $"oval dark at the far rim: {Px(oval, 100, 60)}");
    }

    // ---------------------------------------------------------------- c. gradient pen

    private static LinearGradientBrush RedToBlue(bool horizontal = true)
    {
        var b = new LinearGradientBrush(new Point(0, 0), horizontal ? new Point(1, 0) : new Point(0, 1));
        b.GradientStops.Add(new GradientStop(Color.Parse("#ff0000"), 0));
        b.GradientStops.Add(new GradientStop(Color.Parse("#0000ff"), 1));
        return b;
    }

    // Before: the pen was one flat colour (the last stop of two), so the left end was as blue as the right.
    [Fact]
    public void A_gradient_pen_strokes_a_line_in_the_gradient()
    {
        var img = Render(dc => dc.DrawLine(new Pen(RedToBlue(), 12), new Point(10, 30), new Point(110, 30)), h: 60);
        var left = Px(img, 14, 30);
        var mid = Px(img, 60, 30);
        var right = Px(img, 106, 30);
        output.WriteLine($"left {left}  mid {mid}  right {right}");
        Assert.True(left.R > 200 && left.B < 50, $"left should be red: {left}");
        Assert.True(right.B > 200 && right.R < 50, $"right should be blue: {right}");
        Assert.True(mid.R > 90 && mid.B > 90, $"middle should be both: {mid}");
        Assert.Equal(255, mid.A);
        Assert.Equal(0, Px(img, 60, 45).A);      // the stroke only, not the box
    }

    // CONTROL: a solid pen of the same line is one colour at both ends (so the difference above is the gradient).
    [Fact]
    public void A_solid_pen_is_flat_control()
    {
        var img = Render(dc => dc.DrawLine(new Pen(SolidColorBrush.Hex("#ff0000"), 12), new Point(10, 30), new Point(110, 30)), h: 60);
        Assert.Equal(Px(img, 14, 30), Px(img, 106, 30));
    }

    // The gradient follows the rounded rectangle's stroke too (top edge vs bottom edge) and a geometry's.
    [Fact]
    public void A_gradient_pen_strokes_rectangles_and_geometries()
    {
        var rect = Render(dc => dc.DrawRectangle(null, new Pen(RedToBlue(horizontal: false), 8), new Rect(20, 20, 80, 80)));
        Assert.True(Px(rect, 60, 20).R > 200 && Px(rect, 60, 20).B < 60, $"top edge red: {Px(rect, 60, 20)}");
        Assert.True(Px(rect, 60, 100).B > 200 && Px(rect, 60, 100).R < 60, $"bottom edge blue: {Px(rect, 60, 100)}");
        var geo = Render(dc => dc.DrawGeometry(null, new Pen(RedToBlue(), 8), Geometry.Parse("M10 60 L110 60 L110 90")));
        Assert.True(Px(geo, 14, 60).R > 200, $"geometry start red: {Px(geo, 14, 60)}");
        Assert.True(Px(geo, 106, 60).B > 150, $"geometry end blue: {Px(geo, 106, 60)}");
    }

    // ---------------------------------------------------------------- d. rounded clip

    // The clip is the rect (10,10)-(90,90) with corners of radius 30: the corner pixel (14,14) is outside the curve, (20,20) is inside it (28 from the corner circle's centre).
    [Fact]
    public void A_rounded_clip_cuts_the_corners_of_a_fill()
    {
        var img = Render(dc =>
        {
            dc.PushClip(new Rect(10, 10, 80, 80), 30);
            dc.DrawRectangle(SolidColorBrush.Hex("#ff0000"), null, new Rect(0, 0, 100, 100));
            dc.Pop();
        });
        output.WriteLine($"corner {Px(img, 14, 14)} inside {Px(img, 20, 20)} centre {Px(img, 50, 50)} top edge {Px(img, 50, 11)} left edge {Px(img, 11, 50)} outside {Px(img, 5, 50)}");
        Assert.True(Px(img, 14, 14).A < 10, $"outside the curve: {Px(img, 14, 14)}");
        Assert.True(Px(img, 20, 20).A > 230, $"inside the curve: {Px(img, 20, 20)}");
        Assert.Equal(255, Px(img, 50, 50).A);
        Assert.True(Px(img, 50, 11).A > 230);
        Assert.True(Px(img, 11, 50).A > 230);
        Assert.Equal(0, Px(img, 5, 50).A);
        Assert.Equal(0, Px(img, 95, 50).A);
        Assert.Equal(0, Px(img, 50, 95).A);
    }

    // CONTROL: the same with a radius of 0 is the plain scissor: the corner is filled.
    [Fact]
    public void Without_a_radius_the_clip_is_the_plain_rect_control()
    {
        var img = Render(dc =>
        {
            dc.PushClip(new Rect(10, 10, 80, 80), 0);
            dc.DrawRectangle(SolidColorBrush.Hex("#ff0000"), null, new Rect(0, 0, 100, 100));
            dc.Pop();
        });
        Assert.Equal(255, Px(img, 14, 14).A);
    }

    // Lines, geometries (fill, stroke, gradient) and ellipses are cut by the curve too.
    [Fact]
    public void A_rounded_clip_cuts_lines_geometries_gradients_and_ellipses()
    {
        var img = Render(dc =>
        {
            dc.PushClip(new Rect(10, 10, 80, 80), 30);
            dc.DrawLine(new Pen(SolidColorBrush.Hex("#00ff00"), 6), new Point(0, 12), new Point(100, 12));
            dc.DrawGeometry(RedToBlue(), null, Geometry.Parse("M0 40 H100 V60 H0 Z"));
            dc.DrawGeometry(null, new Pen(SolidColorBrush.Hex("#ffffff"), 4), Geometry.Parse("M12 0 V100"));
            dc.DrawEllipse(SolidColorBrush.Hex("#0000ff"), null, new Point(50, 82), 90, 14);
            dc.Pop();
        });
        // the line at y 12 runs through the clip's top edge: cut at the curve (x 14) and whole in the middle (x 50)
        Assert.True(Px(img, 14, 12).A < 10, $"line cut at the corner: {Px(img, 14, 12)}");
        Assert.True(Px(img, 50, 12).A > 230, $"line whole in the middle: {Px(img, 50, 12)}");
        // the gradient band (y 40..60) crosses the straight part of the clip: whole inside, gone outside the rect
        Assert.True(Px(img, 15, 50).A > 230 && Px(img, 85, 50).A > 230);
        Assert.True(Px(img, 5, 50).A < 10 && Px(img, 95, 50).A < 10);
        // the stroke at x 12 is outside the curve at the top (y 14) and inside the straight part (y 50)
        Assert.True(Px(img, 12, 14).A < 10);
        Assert.True(Px(img, 12, 50).A > 230);
        // a wide ellipse reaching round the bottom-left corner: cut at (14, 86), whole at the middle
        Assert.True(Px(img, 14, 86).A < 10, $"ellipse cut at the corner: {Px(img, 14, 86)}");
        Assert.True(Px(img, 50, 85).A > 230);
    }

    // The clip is in the coordinates it was pushed in: under a scale of 2 the same numbers land on twice the pixels.
    [Fact]
    public void A_rounded_clip_follows_the_transform()
    {
        var img = Render(dc =>
        {
            dc.PushTransform(Matrix2D.Scale(2, 2));
            dc.PushClip(new Rect(5, 5, 40, 40), 15);              // = (10,10)-(90,90) radius 30 on the screen
            dc.DrawRectangle(SolidColorBrush.Hex("#ff0000"), null, new Rect(0, 0, 50, 50));
            dc.Pop();
            dc.Pop();
        });
        Assert.True(Px(img, 14, 14).A < 10, $"corner: {Px(img, 14, 14)}");
        Assert.True(Px(img, 20, 20).A > 230);
        Assert.Equal(255, Px(img, 50, 50).A);
    }

    // The fast path stays: a rectangle wholly inside the clip is still the canvas's own shape (no mask is cut for it); one that reaches a corner is cut as a mask.
    [Fact]
    public void A_shape_inside_the_clip_keeps_the_rect_fast_path()
    {
        var res = new DrawResources();
        Render(dc =>
        {
            dc.PushClip(new Rect(10, 10, 100, 100), 20);
            dc.DrawRectangle(SolidColorBrush.Hex("#ff0000"), null, new Rect(40, 40, 30, 30));
            dc.DrawEllipse(SolidColorBrush.Hex("#00ff00"), null, new Point(60, 60), 10, 10);
            dc.Pop();
        }, res);
        Assert.Equal(0, res.Masks.Count);
        Render(dc =>
        {
            dc.PushClip(new Rect(10, 10, 100, 100), 20);
            dc.DrawRectangle(SolidColorBrush.Hex("#ff0000"), null, new Rect(0, 0, 120, 120));
            dc.Pop();
        }, res);
        Assert.True(res.Masks.Count >= 1);
    }

    // A still shape under a still clip is cut once, not every frame.
    [Fact]
    public void A_clipped_shape_is_cut_once_across_frames()
    {
        var res = new DrawResources();
        var geo = Geometry.Parse("M0 0 H100 V100 H0 Z");
        void Frame(DrawingContext dc)
        {
            dc.PushClip(new Rect(10, 10, 80, 80), 30);
            dc.DrawGeometry(SolidColorBrush.Hex("#ff0000"), null, geo);
            dc.Pop();
        }
        Render(Frame, res);
        int after1 = res.Masks.Count;
        Render(Frame, res);
        Render(Frame, res);
        output.WriteLine($"masks after 1 frame {after1}, after 3 frames {res.Masks.Count}");
        Assert.Equal(after1, res.Masks.Count);
    }

    // ---------------------------------------------------------------- e. stable keys for lines and ellipses

    // Before: each DrawLine/DrawEllipse(pen) built a fresh PathGeometry, so the cache got a new key every frame.
    [Fact]
    public void Lines_and_ellipse_outlines_of_one_size_share_one_mask_across_frames_and_places()
    {
        var res = new DrawResources();
        var pen = new Pen(SolidColorBrush.Hex("#ffffff"), 3);
        Draw2DSurface.RenderRgba(W, H, c =>
        {
            for (int frame = 0; frame < 200; frame++)
            {
                var dc = new DrawingContext(c, Fonts, res);
                double x = frame % 30, y = 5 + frame % 11;
                dc.DrawLine(pen, new Point(x, y), new Point(x + 40, y + 20));            // the same run, a different place each frame
                dc.DrawEllipse(null, pen, new Point(60 + frame % 7, 70 + frame % 5), 15, 10);
            }
        });
        output.WriteLine($"masks after 200 frames of one line and one ellipse: {res.Masks.Count}   templates {res.TemplateCount}");
        Assert.Equal(2, res.Masks.Count);
        Assert.Equal(2, res.TemplateCount);
        // CONTROL: a different run or size is a new entry.
        Draw2DSurface.RenderRgba(W, H, c =>
        {
            var dc = new DrawingContext(c, Fonts, res);
            dc.DrawLine(pen, new Point(0, 0), new Point(41, 20));
            dc.DrawEllipse(null, pen, new Point(60, 70), 16, 10);
        });
        Assert.Equal(4, res.Masks.Count);
    }

    // The shared mask still draws the line where it was asked, not where it was first drawn.
    [Fact]
    public void A_shared_line_mask_is_drawn_at_each_place()
    {
        var res = new DrawResources();
        var pen = new Pen(SolidColorBrush.Hex("#ff0000"), 6);
        var img = Render(dc =>
        {
            dc.DrawLine(pen, new Point(10, 20), new Point(50, 20));
            dc.DrawLine(pen, new Point(10, 80), new Point(50, 80));
            dc.DrawLine(pen, new Point(110, 100), new Point(70, 100));       // the other way round: its own run, drawn where asked
        }, res);
        Assert.True(Px(img, 30, 20).A > 230 && Px(img, 30, 80).A > 230 && Px(img, 90, 100).A > 230);
        Assert.Equal(0, Px(img, 30, 50).A);
        Assert.Equal(2, res.Masks.Count);       // (40,0) once for the first two, (-40,0) once for the third
    }

    // ---------------------------------------------------------------- f. cache bound

    // Many frames of changing content: a rolling window of sizes, each new, as an animated duel draws. Counts are the measured numbers the report quotes.
    [Fact]
    public void The_caches_stay_bounded_over_many_frames_of_changing_content()
    {
        const int Frames = 40, PerFrame = 25;
        var bounded = new DrawResources(maxMasks: 64, maxMaskBytes: 64L << 20, maxGradients: 24, maxGradientBytes: 64L << 20);
        var unbounded = new DrawResources(int.MaxValue, long.MaxValue, int.MaxValue, long.MaxValue);

        int peakMasks = 0, peakGradients = 0, peakTextures = 0;
        foreach (var (res, name) in new[] { (unbounded, "unbounded"), (bounded, "bounded") })
        {
            // one canvas for the whole run, so the textures live from frame to frame as in a real window
            Draw2DSurface.RenderRgba(W, H, c =>
            {
                for (int f = 0; f < Frames; f++)
                {
                    var dc = new DrawingContext(c, Fonts, res);
                    for (int i = 0; i < PerFrame; i++)
                    {
                        double size = 6 + f * 0.37 + i * 0.91;                // never the same size twice
                        var geo = new Geometry(PathGeometry.Parse($"M0 0 H{size:F3} V{size:F3} H0 Z"));
                        dc.DrawGeometry(RedToBlue(), new Pen(SolidColorBrush.Hex("#202020"), 2), geo);
                        dc.DrawLine(new Pen(SolidColorBrush.Hex("#ffffff"), 2), new Point(0, 0), new Point(size, 3 + i));
                    }
                }
            });
            output.WriteLine($"{name}: masks {res.MaskCount}  gradients {res.GradientCount}  textures alive {res.TextureCount} (made {res.TexturesCreated}, deleted {res.TexturesDeleted})  templates {res.TemplateCount}  mask bytes {res.Masks.Bytes}");
            if (ReferenceEquals(res, bounded)) (peakMasks, peakGradients, peakTextures) = (res.MaskCount, res.GradientCount, res.TextureCount);
        }
        Assert.True(unbounded.MaskCount >= Frames * PerFrame * 2, $"the unbounded run keeps everything: {unbounded.MaskCount}");
        Assert.True(unbounded.TextureCount >= Frames * PerFrame, $"and every texture: {unbounded.TextureCount}");
        Assert.True(peakMasks <= 64, $"masks bounded: {peakMasks}");
        Assert.True(peakGradients <= 24, $"gradients bounded: {peakGradients}");
        Assert.True(peakTextures <= 64 + 24, $"textures bounded: {peakTextures}");
    }

    // Used lately stays; what is not used goes, and its GL texture goes with it (the canvas no longer knows the handle).
    [Fact]
    public void The_least_recently_used_goes_first_and_takes_its_texture_with_it()
    {
        var res = new DrawResources(maxMasks: 8, maxMaskBytes: 64L << 20, maxGradients: 8, maxGradientBytes: 64L << 20);
        var hot = new Geometry(PathGeometry.Parse("M0 0 H30 V30 H0 Z"));
        var hotId = new FillId(hot.Path, FillRule.NonZero);
        var coldId = new FillId("cold", FillRule.NonZero);
        Draw2DSurface.RenderRgba(W, H, c =>
        {
            var dc = new DrawingContext(c, Fonts, res);
            dc.DrawGeometry(SolidColorBrush.Hex("#ff0000"), null, hot);
            var cold = res.Masks.GetOrAdd(coldId, 1.0, null, () => new CoverageMask(new byte[4], 2, 2, 0, 0));
            res.TextureFor(c, cold);                                   // a mask that has a texture, then is never used again
            for (int i = 0; i < 40; i++)
            {
                dc.DrawGeometry(SolidColorBrush.Hex("#0000ff"), null, new Geometry(PathGeometry.Parse($"M0 0 H{40 + i} V{40 + i} H0 Z")));
                dc.DrawGeometry(SolidColorBrush.Hex("#ff0000"), null, hot);          // a flood of new shapes while the hot one is drawn again and again
            }
            Assert.True(res.Masks.TryGet(hotId, 1.0, null, out _), "the hot mask survived the flood");
            Assert.False(res.Masks.TryGet(coldId, 1.0, null, out _), "the cold mask was pushed out");
            // its texture was deleted from the canvas (GL hands the freed names out again, so the count of deletions is the evidence, not the handle)
            Assert.True(res.TexturesDeleted >= 30, $"deleted {res.TexturesDeleted}");
            Assert.Equal(res.TexturesCreated - res.TexturesDeleted, res.TextureCount);
            Assert.True(res.MaskCount <= 8, $"bounded: {res.MaskCount}");
            Assert.True(res.TextureCount <= 8 + 8);
            output.WriteLine($"after the flood: masks {res.MaskCount}, textures alive {res.TextureCount}, made {res.TexturesCreated}, deleted {res.TexturesDeleted}");
        });
    }
}
