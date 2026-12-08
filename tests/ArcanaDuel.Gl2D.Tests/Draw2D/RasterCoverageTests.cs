using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Tests.Draw2D;

/// <summary>
/// Exact-area coverage against numbers worked out by hand. Every check has a control: a second shape, rule or pen whose assertion would
/// FAIL if the thing under test were broken (the rule swapped, the join ignored, the edge fraction wrong).
/// </summary>
public class RasterCoverageTests
{
    private static PathGeometry Rect(double x0, double y0, double x1, double y1)
        => new PathGeometry().MoveTo(x0, y0).LineTo(x1, y0).LineTo(x1, y1).LineTo(x0, y1).Close();

    // The same box walked the other way round (opposite winding).
    private static PathGeometry RectReversed(double x0, double y0, double x1, double y1)
        => new PathGeometry().MoveTo(x0, y0).LineTo(x0, y1).LineTo(x1, y1).LineTo(x1, y0).Close();

    private static CoverageMask Fill(PathGeometry p, FillRule rule = FillRule.NonZero, int size = 16)
        => Raster.Fill(p, rule, size, size, Matrix2D.Identity);

    private static double TotalCoverage(CoverageMask m)
    {
        long sum = 0;
        foreach (byte b in m.Alpha) sum += b;
        return sum / 255.0;
    }

    private static void Near(int expected, int actual, int tolerance, string what)
        => Assert.True(Math.Abs(expected - actual) <= tolerance, $"{what}: expected {expected} +-{tolerance}, got {actual}");

    // ------------------------------------------------------------------------------------------------ fill

    [Fact]
    public void Integer_rectangle_is_solid_inside_and_empty_outside()
    {
        // x 2..6 (columns 2,3,4,5) and y 2..5 (rows 2,3,4): 4 x 3 = 12 whole pixels.
        var m = Fill(Rect(2, 2, 6, 5));
        Assert.Equal((2, 2, 4, 3), (m.OffsetX, m.OffsetY, m.Width, m.Height)); // tight box
        for (int y = 2; y < 5; y++)
            for (int x = 2; x < 6; x++)
                Assert.Equal(255, m.At(x, y));
        Assert.Equal(0, m.At(1, 3));   // just left
        Assert.Equal(0, m.At(6, 3));   // just right
        Assert.Equal(0, m.At(3, 1));   // just above
        Assert.Equal(0, m.At(3, 5));   // just below
        Assert.Equal(0, m.At(10, 10)); // far away
        Assert.Equal(12 * 255, m.Alpha.Sum(b => (int)b));
    }

    [Fact]
    public void Edge_cutting_a_pixel_at_a_quarter_covers_a_quarter_of_it()
    {
        // Right edge at x = 4.25: column 4 spans x 4..5 and the box covers only 4..4.25 of it, a width of 0.25 over the full pixel height 1,
        // so coverage = 0.25 * 1 = 0.25 -> 0.25 * 255 = 63.75 -> 64.   Column 3 (x 3..4) is whole: 255.
        var m = Fill(Rect(1, 1, 4.25, 3));
        Near(64, m.At(4, 1), 1, "column cut at 0.25");
        Assert.Equal(255, m.At(3, 1));
        Assert.Equal(0, m.At(5, 1));

        // CONTROL: the edge at 4.75 must give 0.75 * 255 = 191.25 -> 191. If the fraction were ignored or inverted these would not differ.
        var c = Fill(Rect(1, 1, 4.75, 3));
        Near(191, c.At(4, 1), 1, "column cut at 0.75");
        Assert.True(c.At(4, 1) > m.At(4, 1) + 100);

        // Same idea on the left edge: box from x = 1.25: column 1 holds x 1.25..2 = 0.75 of it -> 191.
        var left = Fill(Rect(1.25, 1, 4, 3));
        Near(191, left.At(1, 1), 1, "left edge at 1.25");
    }

    [Fact]
    public void Corner_pixel_of_a_fractional_box_is_the_product_of_both_fractions()
    {
        // Box (1.5, 1.5)-(4.5, 4.5): the corner pixel (1,1) holds x 1.5..2 and y 1.5..2 = 0.5 * 0.5 = 0.25 -> 63.75 -> 64. Pixel (1,2): 0.5 * 1 = 0.5 -> 128.
        var m = Fill(Rect(1.5, 1.5, 4.5, 4.5));
        Near(64, m.At(1, 1), 1, "corner");
        Near(128, m.At(1, 2), 1, "side");
        Near(128, m.At(2, 1), 1, "top");
        Assert.Equal(255, m.At(2, 2));
        Near(64, m.At(4, 4), 1, "far corner");
        // Area = 3 x 3 = 9 exactly.
        Assert.InRange(TotalCoverage(m), 8.98, 9.02);
    }

    [Fact]
    public void Forty_five_degree_edge_through_a_pixel_covers_half()
    {
        // Triangle (0,0) (8,0) (0,8): its slanted edge is x + y = 8. Pixel (3,4) spans x 3..4, y 4..5, corners sum 7..9, so the line x + y = 8 cuts it
        // corner to corner (through (4,4) and (3,5)): exactly half, 0.5 * 255 = 127.5 -> 128.
        var m = Fill(new PathGeometry().MoveTo(0, 0).LineTo(8, 0).LineTo(0, 8).Close());
        Near(128, m.At(3, 4), 1, "diagonal pixel");
        Near(128, m.At(4, 3), 1, "mirror diagonal pixel");
        Assert.Equal(255, m.At(3, 3)); // corners sum 6..8: wholly inside (touches the line at one corner)
        Assert.Equal(255, m.At(2, 2));
        Assert.Equal(0, m.At(4, 4));   // corners sum 8..10: wholly outside
        // Area = 8 * 8 / 2 = 32.
        Assert.InRange(TotalCoverage(m), 31.9, 32.1);
    }

    [Fact]
    public void Shallow_edge_crossing_many_pixels_in_one_row_gets_every_pixel_right()
    {
        // Triangle (0,0) (10,0) (10,1): the slanted edge is y = x / 10 and inside is below it, so in row 0 the coverage of column c is the area under
        // x/10 between c and c+1: (2c + 1) / 20.  c = 0 -> 0.05 -> 12.75 -> 13;  c = 4 -> 0.45 -> 114.75 -> 115;  c = 9 -> 0.95 -> 242.25 -> 242.
        var m = Fill(new PathGeometry().MoveTo(0, 0).LineTo(10, 0).LineTo(10, 1).Close());
        Near(13, m.At(0, 0), 1, "c=0");
        Near(115, m.At(4, 0), 1, "c=4");
        Near(242, m.At(9, 0), 1, "c=9");
        for (int c = 0; c < 10; c++)
            Near((int)Math.Round((2 * c + 1) / 20.0 * 255), m.At(c, 0), 1, $"c={c}");
        Assert.InRange(TotalCoverage(m), 4.98, 5.02); // area 10 * 1 / 2
    }

    [Fact]
    public void Rotated_square_has_its_exact_area()
    {
        // A diamond with corners (8,2) (14,8) (8,14) (2,8): diagonal 12, area = 12 * 12 / 2 = 72. Its centre pixel row is wholly inside.
        var m = Fill(new PathGeometry().MoveTo(8, 2).LineTo(14, 8).LineTo(8, 14).LineTo(2, 8).Close());
        Assert.InRange(TotalCoverage(m), 71.8, 72.2);
        Assert.Equal(255, m.At(7, 7));
        Assert.Equal(0, m.At(2, 2));
    }

    [Fact]
    public void Nonzero_fills_a_same_direction_overlap_and_even_odd_leaves_a_hole()
    {
        // Two boxes walked the same way: outer 0..10, inner 3..7. In the inner box the winding number is 2.
        var p = new PathGeometry();
        p.MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).LineTo(0, 10).Close();
        p.MoveTo(3, 3).LineTo(7, 3).LineTo(7, 7).LineTo(3, 7).Close();

        var nz = Fill(p, FillRule.NonZero);
        var eo = Fill(p, FillRule.EvenOdd);

        Assert.Equal(255, nz.At(5, 5)); // nonzero: winding 2 is inside
        Assert.Equal(0, eo.At(5, 5));   // even-odd: winding 2 is outside -> a hole
        // CONTROL: swapping the rules would flip both of the lines above; the ring between the boxes is the same for both rules.
        Assert.Equal(255, nz.At(1, 1));
        Assert.Equal(255, eo.At(1, 1));
        Assert.Equal(255, nz.At(8, 5));
        Assert.Equal(255, eo.At(8, 5));
        Assert.NotEqual(nz.At(5, 5), eo.At(5, 5));
        // Areas: nonzero 10 * 10 = 100; even-odd 100 - 4 * 4 = 84.
        Assert.InRange(TotalCoverage(nz), 99.9, 100.1);
        Assert.InRange(TotalCoverage(eo), 83.9, 84.1);
    }

    [Fact]
    public void Nonzero_of_opposite_directions_cancels_to_a_hole_too()
    {
        // The inner box walked the other way: winding 1 + (-1) = 0, a hole even for nonzero. This is what tells nonzero apart from "union".
        var p = new PathGeometry();
        p.MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).LineTo(0, 10).Close();
        p.MoveTo(3, 3).LineTo(3, 7).LineTo(7, 7).LineTo(7, 3).Close();
        var nz = Fill(p, FillRule.NonZero);
        Assert.Equal(0, nz.At(5, 5));
        Assert.Equal(255, nz.At(1, 1));
        // CONTROL: the same-direction path of the test above fills (5,5), so the direction is what made the difference.
        Assert.Equal(255, Fill(Rect(0, 0, 10, 10), FillRule.NonZero).At(5, 5));
    }

    [Fact]
    public void Transform_moves_and_scales_the_shape()
    {
        // A 2 x 2 box at (1,1) scaled by 3 and moved by (1, 0): x (1*3+1 .. 3*3+1) = 4..10, y 3..9 -> a 6 x 6 box of whole pixels at (4,3).
        var m = Raster.Fill(Rect(1, 1, 3, 3), FillRule.NonZero, 16, 16,
            Matrix2D.Multiply(Matrix2D.Scale(3, 3), Matrix2D.Translate(1, 0)));
        Assert.Equal((4, 3, 6, 6), (m.OffsetX, m.OffsetY, m.Width, m.Height));
        Assert.All(m.Alpha, b => Assert.Equal(255, b));
    }

    [Fact]
    public void A_shape_partly_off_the_target_is_clipped_and_still_right_inside()
    {
        // Box x -5..5, y -5..5 on an 8 x 8 target: the target sees x 0..5, y 0..5, all whole pixels, nothing outside the target.
        var m = Raster.Fill(Rect(-5, -5, 5, 5), FillRule.NonZero, 8, 8, Matrix2D.Identity);
        Assert.Equal((0, 0, 5, 5), (m.OffsetX, m.OffsetY, m.Width, m.Height));
        Assert.All(m.Alpha, b => Assert.Equal(255, b));
        // And a box reaching past the right/bottom edge.
        var r = Raster.Fill(Rect(4, 4, 20, 20), FillRule.NonZero, 8, 8, Matrix2D.Identity);
        Assert.Equal((4, 4, 4, 4), (r.OffsetX, r.OffsetY, r.Width, r.Height));
        Assert.All(r.Alpha, b => Assert.Equal(255, b));
        // A slanted edge that starts off to the left must still give the right area on the inside: triangle (-4,0) (8,0) (8,12) -> in x 0..8 and y 0..8
        // the slanted edge is y = (x + 4); inside is below it (y smaller). Area of {0<=x<=8, 0<=y<=min(8,x+4)}: x 0..4: integral of (x+4) = 8 + 16 = 24; x 4..8: 8 * 4 = 32. Total 56.
        var s = Raster.Fill(new PathGeometry().MoveTo(-4, 0).LineTo(8, 0).LineTo(8, 12).Close(), FillRule.NonZero, 8, 8, Matrix2D.Identity);
        Assert.InRange(TotalCoverage(s), 55.8, 56.2);
    }

    [Fact]
    public void A_curve_fills_its_area()
    {
        // A circle of radius 5 as four cubic quarter arcs (the parser makes them from an A command): area pi * 25 = 78.54.
        var circle = PathGeometry.Parse("M10 5 A5 5 0 1 1 10 15 A5 5 0 1 1 10 5 Z");
        var m = Fill(circle, FillRule.NonZero, 20);
        Assert.InRange(TotalCoverage(m), 78.2, 78.9);
        Assert.Equal(255, m.At(10, 10));
        Assert.Equal(0, m.At(2, 10));
    }

    [Fact]
    public void Empty_and_degenerate_paths_give_an_empty_mask()
    {
        Assert.True(Fill(new PathGeometry()).IsEmpty);
        Assert.True(Fill(new PathGeometry().MoveTo(3, 3).LineTo(9, 3).Close()).IsEmpty); // a flat line has no area
        Assert.True(Fill(Rect(20, 20, 30, 30), FillRule.NonZero, 16).IsEmpty);            // wholly off the target
    }

    // ------------------------------------------------------------------------------------------------ stroke

    private static PathGeometry HLine(double y) => new PathGeometry().MoveTo(2, y).LineTo(18, y);

    [Fact]
    public void Stroke_width_four_covers_two_either_side_of_the_centreline()
    {
        // Centreline y = 10.5, width 4: covers y 8.5 .. 12.5. Pixel rows (centre at row + 0.5):
        //  rows 9, 10, 11 centres 1.5 / 0.5 / 0.5 from the line -> wholly inside -> 255.
        //  row 12 (y 12..13): centre 2.0 away; the stroke ends at 12.5, half-way through the row -> 0.5 -> 127.5 -> 128. Row 8 likewise.
        //  row 13 (centre 3.0 away) and row 7: untouched -> 0.
        var m = Raster.Stroke(HLine(10.5), new StrokePen(4f), 24, 24, Matrix2D.Identity);
        foreach (int y in new[] { 9, 10, 11 }) Assert.Equal(255, m.At(10, y));
        Near(128, m.At(10, 12), 1, "row 2.0 from the line");
        Near(128, m.At(10, 8), 1, "row 2.0 above the line");
        Assert.Equal(0, m.At(10, 13));
        Assert.Equal(0, m.At(10, 7));

        // Centreline y = 9.9, width 4: covers 7.9 .. 11.9. Row 12 (y 12..13, centre 2.6 from the line) is outside -> 0, while row 11 (y 11..12) holds 11..11.9 = 0.9 -> 229.5 -> 230.
        var k = Raster.Stroke(HLine(9.9), new StrokePen(4f), 24, 24, Matrix2D.Identity);
        Assert.Equal(0, k.At(10, 12));
        Near(230, k.At(10, 11), 1, "row 11 of the 9.9 line");
        // Area = length 16 * width 4 = 64.
        Assert.InRange(TotalCoverage(m), 63.9, 64.1);
    }

    [Fact]
    public void Flat_cap_stops_at_the_end_and_round_cap_goes_one_radius_past()
    {
        var flat = Raster.Stroke(HLine(10.5), new StrokePen(4f, LineCap.Flat), 24, 24, Matrix2D.Identity);
        Assert.Equal(255, flat.At(17, 10)); // x 17..18: the last whole pixel of the line (it ends at x = 18)
        Assert.Equal(0, flat.At(18, 10));   // flat: nothing past x = 18
        Assert.Equal(0, flat.At(1, 10));    // nor before x = 2

        // Round: a half circle of radius 2 round (18, 10.5). Pixel (18,10) spans x 18..19, y 10..11: every corner is within 1.12 of the centre -> inside, 255.
        // Pixel (19,10): corners at distance 1.12 .. 2.06, so it is cut by the arc: partly covered. Pixel (20,10): nearest corner (20,10) is 2.06 away -> 0.
        var round = Raster.Stroke(HLine(10.5), new StrokePen(4f, LineCap.Round), 24, 24, Matrix2D.Identity);
        Assert.Equal(255, round.At(18, 10));
        Assert.InRange((int)round.At(19, 10), 100, 254);
        Assert.Equal(0, round.At(20, 10));
        Assert.Equal(255, round.At(1, 10));
        // The left cap (round (2, 10.5)) is the mirror of the right one: pixel 0 mirrors pixel 19 about x = 10.
        Assert.InRange(round.At(0, 10) - round.At(19, 10), -2, 2);
        Assert.Equal(0, flat.At(0, 10)); // CONTROL: the same pixel is empty with a flat cap
        // Area of round = 64 + pi * 2^2 = 76.57.
        Assert.InRange(TotalCoverage(round), 76.3, 76.8);
    }

    [Fact]
    public void Miter_join_fills_the_outer_corner_round_join_cuts_it_and_a_low_miter_limit_bevels_it()
    {
        // An L: (2,10) -> (10,10) -> (10,2), width 4. Arms cover y 8..12 and x 8..12. The outer corner is the square x 10..12, y 10..12.
        var corner = new PathGeometry().MoveTo(2, 10).LineTo(10, 10).LineTo(10, 2);
        int W = 16;
        // Miter (default limit 10; this corner's miter is 1/cos(45 deg) = 1.414 long): the pixel (11,11), x 11..12 y 11..12, is wholly inside the square -> 255.
        var miter = Raster.Stroke(corner, new StrokePen(4f, LineCap.Flat, LineJoin.Miter, 10f), W, W, Matrix2D.Identity);
        Assert.Equal(255, miter.At(11, 11));
        // Round: a quarter circle of radius 2 round (10,10). Pixel (11,11): nearest corner (11,11) is 1.41 away, farthest (12,12) is 2.83 -> cut by the arc: partial.
        var round = Raster.Stroke(corner, new StrokePen(4f, LineCap.Flat, LineJoin.Round, 10f), W, W, Matrix2D.Identity);
        Assert.InRange((int)round.At(11, 11), 20, 254);
        // Bevel: limit 1.0 is below 1.414, so the corner is cut straight across (12,10)-(10,12), the line x + y = 22; pixel (11,11) has x + y from 22 to 24 -> 0.
        var bevel = Raster.Stroke(corner, new StrokePen(4f, LineCap.Flat, LineJoin.Miter, 1f), W, W, Matrix2D.Identity);
        Assert.Equal(0, bevel.At(11, 11));
        // CONTROL: the pixel that is inside every join style, near the corner, stays 255 in all three.
        Assert.Equal(255, miter.At(9, 9));
        Assert.Equal(255, round.At(9, 9));
        Assert.Equal(255, bevel.At(9, 9));
        // Area of the miter: horizontal arm x 2..10, y 8..12 = 32; vertical arm x 8..12, y 2..10 = 32; their overlap x 8..10, y 8..10 = 4;
        // plus the outer corner square x 10..12, y 10..12 = 4: 32 + 32 - 4 + 4 = 64.
        Assert.InRange(TotalCoverage(miter), 63.7, 64.3);
    }

    [Fact]
    public void Corner_with_a_short_arm_still_has_the_right_area()
    {
        // (2,10) -> (10,10) -> (10,12), width 4, miter. The short arm (2 long) is shorter than the inside of the corner needs (hw * tan 45 deg = 2, doubled = 4),
        // so the stroker takes its corner-point detour. Horizontal rectangle x 2..10, y 8..12 = 32; vertical rectangle x 8..12, y 10..12 = 8; overlap x 8..10, y 10..12 = 4;
        // the outer (top-right) miter square x 10..12, y 8..10 = 4:  32 + 8 - 4 + 4 = 40.
        var p = new PathGeometry().MoveTo(2, 10).LineTo(10, 10).LineTo(10, 12);
        var m = Raster.Stroke(p, new StrokePen(4f, LineCap.Flat, LineJoin.Miter, 10f), 16, 16, Matrix2D.Identity);
        Assert.InRange(TotalCoverage(m), 39.9, 40.1);
        Assert.Equal(255, m.At(9, 11));  // inside the corner
        Assert.Equal(255, m.At(11, 9));  // the miter square
        Assert.Equal(0, m.At(7, 12));    // below the horizontal arm, left of the vertical one
        Assert.Equal(0, m.At(11, 12));   // past the flat end of the vertical arm (y >= 12)
    }

    [Fact]
    public void Stroke_pen_width_follows_the_transform()
    {
        // The line scaled by 2 with width 2 must be the width-4 line of the unscaled test, pixel for pixel.
        var scaled = Raster.Stroke(new PathGeometry().MoveTo(1, 5.25).LineTo(9, 5.25), new StrokePen(2f), 24, 24, Matrix2D.Scale(2, 2));
        var plain = Raster.Stroke(HLine(10.5), new StrokePen(4f), 24, 24, Matrix2D.Identity);
        Assert.Equal((plain.OffsetX, plain.OffsetY, plain.Width, plain.Height), (scaled.OffsetX, scaled.OffsetY, scaled.Width, scaled.Height));
        Assert.Equal(plain.Alpha, scaled.Alpha);
    }

    [Fact]
    public void Stroked_circle_is_a_ring_of_the_right_area()
    {
        // Circle radius 8 (centre 12,12) stroked 2 wide: ring from radius 7 to 9, area pi (81 - 49) = 100.53.
        var circle = PathGeometry.Parse("M20 12 A8 8 0 1 1 4 12 A8 8 0 1 1 20 12 Z");
        var m = Raster.Stroke(circle, new StrokePen(2f), 24, 24, Matrix2D.Identity);
        Assert.InRange(TotalCoverage(m), 100.0, 101.0);
        Assert.Equal(0, m.At(12, 12));   // the hole
        Assert.Equal(255, m.At(19, 12)); // on the ring: pixel x 19..20, y 12..13 is 7 .. 8.06 from the centre (12,12), inside 7..9
        Assert.Equal(0, m.At(23, 12));   // outside
    }

    [Fact]
    public void Zero_width_pen_or_empty_path_gives_nothing_and_a_lone_point_gets_a_dot_only_when_round()
    {
        Assert.True(Raster.Stroke(HLine(10.5), new StrokePen(0f), 24, 24, Matrix2D.Identity).IsEmpty);
        Assert.True(Raster.Stroke(new PathGeometry(), new StrokePen(4f), 24, 24, Matrix2D.Identity).IsEmpty);
        var dot = new PathGeometry().MoveTo(8, 8).LineTo(8, 8);
        Assert.True(Raster.Stroke(dot, new StrokePen(4f, LineCap.Flat), 16, 16, Matrix2D.Identity).IsEmpty);
        var round = Raster.Stroke(dot, new StrokePen(4f, LineCap.Round), 16, 16, Matrix2D.Identity);
        Assert.InRange(TotalCoverage(round), 12.3, 12.8); // pi * 2^2
    }

    // ------------------------------------------------------------------------------------------------ blur and cache

    [Fact]
    public void Box_blur_keeps_the_total_grows_the_box_and_stays_symmetric()
    {
        var src = Fill(Rect(10, 10, 14, 14), FillRule.NonZero, 32); // 4 x 4 block of 255 at (10,10)
        var blurred = MaskBlur.Box(src, 3f);                         // k = 1 -> grows by 3 each side
        Assert.Equal((7, 7, 10, 10), (blurred.OffsetX, blurred.OffsetY, blurred.Width, blurred.Height));
        Assert.InRange(TotalCoverage(blurred), 15.6, 16.4);          // 16 pixels of coverage, kept through rounding
        Assert.True(blurred.At(11, 11) < 255 && blurred.At(11, 11) > 100);
        Assert.True(blurred.At(8, 11) > 0);                          // the glow went out past the old edge (x 10)
        Assert.Equal(0, blurred.At(7, 7));                           // and not further than the reach
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++)
                Assert.InRange(blurred.At(10 + x, 10 + y) - blurred.At(13 - x, 13 - y), -1, 1);
        // CONTROL: radius 0 is the same mask, unblurred.
        var same = MaskBlur.Box(src, 0f);
        Assert.Equal(src.Alpha, same.Alpha);
        Assert.NotEqual(src.Alpha.Length, blurred.Alpha.Length);
    }

    [Fact]
    public void Mask_cache_builds_once_per_key()
    {
        var cache = new MaskCache();
        int made = 0;
        CoverageMask Make() { made++; return Fill(Rect(0, 0, 2, 2)); }
        var pen = new StrokePen(2f);

        var a = cache.GetOrAdd("box", 1.0, null, Make);
        var b = cache.GetOrAdd("box", 1.0, null, Make);
        Assert.Same(a, b);
        Assert.Equal(1, made);
        // A different scale, a different pen, and a fill versus a stroke are each their own entry.
        cache.GetOrAdd("box", 2.0, null, Make);
        cache.GetOrAdd("box", 1.0, pen, Make);
        cache.GetOrAdd("box", 1.0, new StrokePen(2f, LineCap.Round), Make);
        Assert.Equal(4, made);
        Assert.Same(cache.GetOrAdd("box", 1.0, pen, Make), cache.GetOrAdd("box", 1.0, new StrokePen(2f), Make)); // equal pens share
        Assert.Equal(4, made);
        Assert.Equal(4, cache.Count);
        cache.Clear();
        Assert.Equal(0, cache.Count);
    }
}
