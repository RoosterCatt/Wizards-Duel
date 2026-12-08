using ArcanaDuel.Render.Draw2D;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Text;

/// <summary>
/// <see cref="GlyphAtlas.Draw"/> through a real (hidden, off-screen) GL context: the texture upload, the later re-upload when glyphs are added,
/// and the pen/baseline placement. Black text on white.
/// </summary>
public class GlyphAtlasDrawTests
{
    private const int W = 120, H = 64;
    private readonly ITestOutputHelper output;
    public GlyphAtlasDrawTests(ITestOutputHelper output) => this.output = output;

    private static readonly ColorF White = ColorF.White, Black = ColorF.Black;

    private static bool Dark(byte[] img, int x, int y) => img[(y * W + x) * 4] < 160;

    private static byte[] Render(Action<Canvas2D> text) => Draw2DSurface.RenderRgba(W, H, c =>
    {
        c.FillRect(new RectF(0, 0, W, H), White);
        text(c);
    });

    // rows (top-down) that hold dark pixels inside columns x0..x1
    private static (int First, int Last) InkRows(byte[] img, int x0, int x1)
    {
        int first = -1, last = -1;
        for (int y = 0; y < H; y++)
            for (int x = x0; x < x1; x++)
                if (Dark(img, x, y)) { if (first < 0) first = y; last = y; break; }
        return (first, last);
    }

    [Fact]
    public void Draw_puts_the_baseline_at_y_and_the_descender_below_it()
    {
        var atlas = new GlyphAtlas(TrueType.Read(Fonts.Regular()), 32f);
        const int baseline = 44;
        byte[] img = Render(c => atlas.Draw(c, "Ag", 8f, baseline, Black, kern: true));

        float aw = atlas.Measure("A", false).Width;
        var a = InkRows(img, 8, 8 + (int)aw);            // the A column range
        var g = InkRows(img, 8 + (int)aw + 2, 8 + (int)atlas.Measure("Ag", false).Width + 2);
        output.WriteLine($"A ink rows {a}, g ink rows {g}, baseline {baseline}");
        // cap height is 23 px: rows 21..43 for a baseline at 44 (the bottom of the feet is the pixel row above the baseline line)
        Assert.InRange(a.First, 19, 23);
        Assert.InRange(a.Last, 42, 44);
        // the tail of the g hangs about 7 px below the baseline
        Assert.InRange(g.Last, 48, 53);
        Assert.True(g.Last > a.Last + 3);
    }

    [Fact]
    public void Glyphs_added_after_the_first_draw_reach_the_texture_and_the_second_canvas_gets_its_own()
    {
        var atlas = new GlyphAtlas(TrueType.Read(Fonts.Regular()), 32f);
        // First draw creates the texture with "A" only; the second needs "g" (an UpdateTexture) on the same canvas, in the same batch.
        byte[] img = Render(c =>
        {
            atlas.Draw(c, "A", 8f, 44f, Black, kern: false);
            atlas.Draw(c, "g", 40f, 44f, Black, kern: false);
        });
        Assert.True(InkRows(img, 40, 60).Last > 47, "the g added later is drawn");

        // The same atlas on a brand new canvas (a new GL context) must make a new texture, not reuse the dead handle.
        byte[] again = Render(c => atlas.Draw(c, "Ag", 8f, 44f, Black, kern: false));
        Assert.True(InkRows(again, 8, 30).First >= 0);
        Assert.True(InkRows(again, 31, 60).Last > 47);
    }

    [Fact]
    public void Text_is_drawn_in_the_requested_colour_and_a_space_draws_nothing()
    {
        var atlas = new GlyphAtlas(TrueType.Read(Fonts.Bold()), 32f);
        byte[] img = Render(c => atlas.Draw(c, " ", 8f, 44f, Black, kern: false));
        for (int i = 0; i < img.Length; i += 4) Assert.Equal(255, img[i]);

        byte[] red = Render(c => atlas.Draw(c, "I", 8f, 44f, new ColorF(1f, 0f, 0f, 1f), kern: false));
        // the stem of a bold I is solid red: R stays high, G and B drop to 0 somewhere
        bool solid = false;
        for (int y = 0; y < H && !solid; y++)
            for (int x = 0; x < W; x++)
            {
                int i = (y * W + x) * 4;
                if (red[i] > 240 && red[i + 1] < 15 && red[i + 2] < 15) { solid = true; break; }
            }
        Assert.True(solid, "a fully covered pixel has exactly the text colour");
    }
}
