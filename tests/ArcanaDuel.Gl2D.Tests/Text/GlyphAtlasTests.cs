using ArcanaDuel.Render.Draw2D;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Text;

/// <summary>
/// The glyph atlas on the CPU (no GL context): bitmap, boxes and metrics at 32 px, Lato Regular (2000 units per em, so 1 unit = 0.016 px).
/// Several checks are axis controls: a flipped y, a baseline taken from the wrong side or a wrong scale would fail them.
/// </summary>
public class GlyphAtlasTests
{
    private const float Px = 32f;
    private readonly ITestOutputHelper output;
    public GlyphAtlasTests(ITestOutputHelper output) => this.output = output;

    private static TrueType Face() => TrueType.Read(Fonts.Regular());

    // The pixel rectangle of a box inside the atlas bitmap.
    private static (int X, int Y, int W, int H) Rect(GlyphAtlas atlas, GlyphBox b)
        => ((int)MathF.Round(b.UV.X * atlas.BitmapWidth), (int)MathF.Round(b.UV.Y * atlas.BitmapHeight), b.PixelW, b.PixelH);

    private static int At(GlyphAtlas atlas, int x, int y) => atlas.Bitmap[y * atlas.BitmapWidth + x];

    private static int RowCoverage(GlyphAtlas atlas, (int X, int Y, int W, int H) r, int row)
    {
        int n = 0;
        for (int x = 0; x < r.W; x++) if (At(atlas, r.X + x, r.Y + row) > 0) n++;
        return n;
    }

    [Fact]
    public void Bitmap_has_coverage_inside_the_A_box_and_none_in_the_empty_corners()
    {
        var atlas = new GlyphAtlas(Face(), Px);
        atlas.AddString("Ag");
        var a = atlas.Glyph('A');
        var r = Rect(atlas, a);
        output.WriteLine($"bitmap {atlas.BitmapWidth}x{atlas.BitmapHeight}; A box at {r}, left={a.Left} top={a.Top} advance={a.Advance}");

        Assert.Equal(atlas.BitmapWidth * atlas.BitmapHeight, atlas.Bitmap.Length);
        int sum = 0, max = 0;
        for (int y = 0; y < r.H; y++)
            for (int x = 0; x < r.W; x++) { int v = At(atlas, r.X + x, r.Y + y); sum += v; max = Math.Max(max, v); }
        Assert.True(sum > 2000, $"A box coverage sum {sum}");
        Assert.True(max >= 250, "the strokes of an A are several pixels wide, some pixel is fully covered");

        // Known-empty places. The atlas corner is never used (glyphs start 1 px in, rows are packed from the top-left).
        Assert.Equal(0, At(atlas, atlas.BitmapWidth - 1, atlas.BitmapHeight - 1));
        Assert.Equal(0, At(atlas, 0, 0)); // the 1 px padding border
        // A's apex is a narrow point at the middle top: the top-left and top-right corner pixels of its box are empty.
        Assert.Equal(0, At(atlas, r.X, r.Y));
        Assert.Equal(0, At(atlas, r.X + r.W - 1, r.Y));
        // Control: the bottom corners are the feet of the A, which are inked.
        Assert.True(At(atlas, r.X, r.Y + r.H - 1) > 0 || At(atlas, r.X + 1, r.Y + r.H - 1) > 0, "left foot");
    }

    [Fact]
    public void A_is_narrow_at_the_top_and_wide_at_the_bottom_so_the_bitmap_is_not_upside_down()
    {
        var atlas = new GlyphAtlas(Face(), Px);
        atlas.AddCodepoint('A');
        var r = Rect(atlas, atlas.Glyph('A'));
        // the legs of an A spread downward: the first inked row has fewer pixels than the row at 80% down
        int top = RowCoverage(atlas, r, 0), low = RowCoverage(atlas, r, r.H * 4 / 5);
        output.WriteLine($"inked pixels: top row {top}, row at 80% {low}, box {r.W}x{r.H}");
        Assert.True(top >= 1);
        Assert.True(low > top + 3, "an inverted bitmap would put the wide part first");
    }

    [Fact]
    public void Glyph_boxes_sit_on_the_baseline_and_the_descender_hangs_below_it()
    {
        var atlas = new GlyphAtlas(Face(), Px);
        atlas.AddString("Ag");
        var a = atlas.Glyph('A');
        var g = atlas.Glyph('g');
        output.WriteLine($"A: {a.PixelW}x{a.PixelH} left={a.Left} top={a.Top}   g: {g.PixelW}x{g.PixelH} left={g.Left} top={g.Top}");

        // cap height of Lato is about 0.72 em = 23 px at 32 px; with the antialiased edge rows the box is 23-25. Range [20, 32] from the brief.
        Assert.InRange(a.PixelH, 20, 32);
        Assert.InRange(a.Top, -30f, -20f);           // the top of the A is ABOVE the baseline (negative: Top is measured downward from the baseline)
        Assert.InRange(a.Top + a.PixelH, -1f, 1f);    // ... and the feet are ON the baseline
        // 'g' has a tail about 0.2 em = 6.8 px below the baseline, and its body rises to about the x-height (0.5 em = 16 px)
        Assert.InRange(g.Top + g.PixelH, 4f, 12f);    // bottom of the g is BELOW the baseline
        Assert.InRange(g.Top, -20f, -12f);            // top of the g is above it, lower than the capital
        Assert.True(g.Top > a.Top);
        Assert.True(g.PixelH > 20);
    }

    [Fact]
    public void Line_metrics_follow_the_font_scaled_to_the_pixel_size()
    {
        var face = Face();
        var atlas = new GlyphAtlas(face, Px);
        float expected = (face.Ascent - face.Descent + face.LineGap) * Px / face.UnitsPerEm;
        output.WriteLine($"ascent={atlas.Ascent} descent={atlas.Descent} lineGap={atlas.LineGap} lineHeight={atlas.LineHeight} expected={expected}");
        Assert.InRange(atlas.LineHeight, expected - 1f, expected + 1f);
        Assert.InRange(atlas.LineHeight, 37f, 40f);     // 2400 units * 0.016 = 38.4
        Assert.InRange(atlas.Ascent, 31f, 32f);         // 1974 * 0.016 = 31.6
        Assert.InRange(atlas.Descent, -7.5f, -6.5f);    // -426 * 0.016 = -6.8 (negative, as in the font)
        Assert.Equal(0f, atlas.LineGap);
    }

    [Fact]
    public void Measure_is_the_sum_of_advances_and_kerning_pulls_LT_together()
    {
        var face = Face();
        var atlas = new GlyphAtlas(face, Px);
        var (w, h) = atlas.Measure("Ag", kern: false);
        output.WriteLine($"Measure(\"Ag\") = {w} x {h}");
        // Two Latin letters of a sans font are about 0.5 - 0.7 em each: 1.0 - 1.4 em = 32 - 45 px.
        Assert.InRange(w, 30f, 48f);
        Assert.Equal(atlas.LineHeight, h);
        float exact = (face.AdvanceWidth(face.GlyphIndex('A')) + face.AdvanceWidth(face.GlyphIndex('g'))) * Px / face.UnitsPerEm;
        Assert.Equal(exact, w, 3);

        Assert.Equal(0f, atlas.Measure("", true).Width);
        Assert.Equal(2 * w, atlas.Measure("AgAg", false).Width, 2); // control: linear in the text (no kerning between g,A or A,g in this font; kern off anyway)

        // "LT" is kerned by -188 font units = 188 * 32 / 2000 = 3.0 px
        float plain = atlas.Measure("LT", false).Width, kerned = atlas.Measure("LT", true).Width;
        output.WriteLine($"LT plain={plain} kerned={kerned}");
        Assert.Equal(-3.008f, kerned - plain, 2);
        Assert.Equal(atlas.Measure("AB", false).Width, atlas.Measure("AB", true).Width, 3); // control: a pair without a kern is unchanged

        // a control character has no width
        Assert.Equal(w, atlas.Measure("A\ng", false).Width, 3);
    }

    [Fact]
    public void Space_has_an_advance_and_no_picture()
    {
        var atlas = new GlyphAtlas(Face(), Px);
        var sp = atlas.Glyph(' ');
        Assert.Equal(0, sp.PixelW);
        Assert.Equal(0, sp.PixelH);
        Assert.True(sp.Advance > 3f);
    }

    [Fact]
    public void Growing_the_bitmap_keeps_every_glyph_where_it_was_and_changes_only_the_uv()
    {
        var atlas = new GlyphAtlas(Face(), 48f);
        atlas.AddCodepoint('A');
        var before = atlas.Glyph('A');
        var rb = Rect(atlas, before);
        var pixelsBefore = new byte[rb.W * rb.H];
        for (int y = 0; y < rb.H; y++)
            for (int x = 0; x < rb.W; x++) pixelsBefore[y * rb.W + x] = (byte)At(atlas, rb.X + x, rb.Y + y);
        int w0 = atlas.BitmapWidth, h0 = atlas.BitmapHeight;

        for (int cp = 33; cp < 0x250; cp++) atlas.AddCodepoint(cp); // many glyphs at 48 px: far more than 256 x 256 px
        var after = atlas.Glyph('A');
        var ra = Rect(atlas, after);
        output.WriteLine($"bitmap {w0}x{h0} -> {atlas.BitmapWidth}x{atlas.BitmapHeight}; A at {rb} -> {ra}");
        Assert.True(atlas.BitmapWidth * atlas.BitmapHeight > w0 * h0);
        Assert.Equal((rb.X, rb.Y, rb.W, rb.H), (ra.X, ra.Y, ra.W, ra.H));
        Assert.Equal(before.Left, after.Left);
        Assert.Equal(before.Top, after.Top);
        for (int y = 0; y < rb.H; y++)
            for (int x = 0; x < rb.W; x++) Assert.Equal(pixelsBefore[y * rb.W + x], (byte)At(atlas, ra.X + x, ra.Y + y));
        Assert.Equal(atlas.BitmapWidth * atlas.BitmapHeight, atlas.Bitmap.Length);
    }

    [Fact]
    public void Glyphs_do_not_overlap_in_the_bitmap()
    {
        var atlas = new GlyphAtlas(Face(), 24f);
        var rects = new List<(int X, int Y, int W, int H)>();
        for (int cp = 'A'; cp <= 'z'; cp++) rects.Add(Rect(atlas, atlas.Glyph(cp)));
        for (int i = 0; i < rects.Count; i++)
        {
            var a = rects[i];
            Assert.True(a.X >= 1 && a.Y >= 1 && a.X + a.W < atlas.BitmapWidth && a.Y + a.H < atlas.BitmapHeight, $"glyph {i} inside the bitmap with a border");
            for (int j = i + 1; j < rects.Count; j++)
            {
                var b = rects[j];
                bool apart = a.X + a.W < b.X || b.X + b.W < a.X || a.Y + a.H < b.Y || b.Y + b.H < a.Y; // at least 1 px between
                Assert.True(apart, $"glyphs {i} and {j} touch or overlap: {a} {b}");
            }
        }
    }
}
