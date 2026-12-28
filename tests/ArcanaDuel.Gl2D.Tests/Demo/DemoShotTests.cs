using ArcanaDuel.Gl2D.Ui;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Demo;

/// <summary>
/// The demo page of <c>WizardsDuelGL</c>, rendered off screen through GL exactly as <c>--shot</c> does (<see cref="DemoPage.Shoot"/>), and
/// looked at pixel by pixel. Where a thing landed is asked of the laid-out page (<c>RenderBounds</c>, <see cref="DoodleView.ToPixel"/>), so
/// a small layout shift does not break a test, but the colour there must be right: a blank, a flat or a mis-drawn render fails.
/// Layout at 1280 x 720 (for the comments): the felt shows 28 px round the parchment board; a red banner with the yellow heading is top left,
/// the body text under it, the blade doodle and the PLAY button under that, the scroll list top right, the bottom of the board empty.
/// </summary>
public class DemoShotTests
{
    private const int W = 1280, H = 720;
    private readonly ITestOutputHelper output;
    public DemoShotTests(ITestOutputHelper output) => this.output = output;

    // One render each (a GL context per render is slow); both are read-only after.
    private static readonly Lazy<(byte[] Rgba, DemoPage Page)> Plain = new(() => Shoot(tooltip: false));
    private static readonly Lazy<(byte[] Rgba, DemoPage Page)> Tipped = new(() => Shoot(tooltip: true));

    /// <summary>The page shows the parts of the toolkit in the plain colours of the old look.</summary>
    private static (byte[] Rgba, DemoPage Page) Shoot(bool tooltip)
    {
        using var look = ArcanaDuel.Gl2D.Tests.Ui.Seen.OldLook();
        return DemoPage.Shoot(W, H, tooltip);
    }

    private static (int R, int G, int B, int A) Px(byte[] img, double x, double y)
    {
        int ix = Math.Clamp((int)Math.Round(x), 0, W - 1), iy = Math.Clamp((int)Math.Round(y), 0, H - 1);
        int i = (iy * W + ix) * 4;
        return (img[i], img[i + 1], img[i + 2], img[i + 3]);
    }

    private static bool Near((int R, int G, int B, int A) p, int r, int g, int b, int tol) =>
        Math.Abs(p.R - r) <= tol && Math.Abs(p.G - g) <= tol && Math.Abs(p.B - b) <= tol;

    /// <summary>How many pixels of the rectangle satisfy <paramref name="test"/>.</summary>
    private static int Count(byte[] img, Rect area, Func<(int R, int G, int B, int A), bool> test)
    {
        int n = 0;
        for (int y = (int)Math.Max(0, area.Top); y < Math.Min(H, area.Bottom); y++)
            for (int x = (int)Math.Max(0, area.Left); x < Math.Min(W, area.Right); x++)
                if (test(Px(img, x, y))) n++;
        return n;
    }

    private static bool Ink((int R, int G, int B, int A) p) => p.R < 110 && p.G < 80 && p.B < 60; // the dark brown of ParchmentInk #3a2410 and darker

    [Fact]
    public void The_render_is_opaque_and_not_blank()
    {
        var (img, _) = Plain.Value;
        Assert.Equal(W * H * 4, img.Length);
        var colours = new HashSet<int>();
        for (int i = 0; i < img.Length; i += 4 * 97) colours.Add(img[i] << 16 | img[i + 1] << 8 | img[i + 2]);
        output.WriteLine($"{colours.Count} distinct colours in a sample");
        Assert.True(colours.Count > 40, "a page with gradients, text and a picture has many colours");
        Assert.Equal(255, Px(img, 3, 3).A);
        Assert.Equal(255, Px(img, W / 2, H / 2).A);
    }

    [Fact]
    public void Board_interior_is_parchment_and_the_felt_shows_round_it()
    {
        var (img, page) = Plain.Value;
        var b = page.Board.RenderBounds;
        output.WriteLine($"board {b}");

        // Control first: the corner (3,3) and the strip above the board lie in the 28 px gap, so they are the felt #1f4a4c (31,74,76), NOT parchment.
        // A layout that filled the whole window with the board would fail here.
        var corner = Px(img, 3, 3);
        output.WriteLine($"corner = {corner}");
        Assert.True(Near(corner, 31, 74, 76, 3), $"corner should be felt, was {corner}");
        Assert.False(Near(corner, 234, 216, 166, 40));
        Assert.True(Near(Px(img, W / 2, 10), 31, 74, 76, 3));
        Assert.True(b.Left >= 20 && b.Left <= 40 && b.Top >= 20 && b.Top <= 40, "the board starts about 28 px in");

        // The sheet is a radial gradient (#f1e2b6 centre, #ead8a6 at 0.6 of the way to its radii 0.75 x 0.9 of the board, #d9c08a at the edge).
        // The point at 0.4 of the vertical radius below the centre and 0.447 of the horizontal radius to the left is 0.6 of the way: #ead8a6 =
        // (234,216,166). It is the empty bottom left of the board (the doodle ends higher), so only the sheet is there.
        double cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2, rx = 0.75 * b.Width, ry = 0.9 * b.Height;
        double sx = cx - Math.Sqrt(0.36 - 0.16) * rx, sy = cy + 0.4 * ry;
        var sheet = Px(img, sx, sy);
        output.WriteLine($"sheet @{sx:F0},{sy:F0} = {sheet}");
        Assert.True(Near(sheet, 234, 216, 166, 7), $"board interior should be parchment, was {sheet}");

        // The brown line #5a3a16 (90,58,22) round the board: 4 px thick inside the left edge, so 2 px in is the middle of the line.
        var line = Px(img, b.Left + 2, cy);
        output.WriteLine($"board line = {line}");
        Assert.True(Near(line, 90, 58, 22, 14), $"board line should be brown, was {line}");
    }

    [Fact]
    public void Red_and_gold_button_shows_red_wood_a_gold_rim_and_cut_letters()
    {
        var (img, page) = Plain.Value;
        var b = page.PlayButton.RenderBounds;
        double cy = b.Y + b.Height / 2;
        output.WriteLine($"button {b}");

        // The wood is the gradient #7d1a2c (125,26,44) -> #a3253b -> #7a1829. 12 px in from the left edge, mid-height, is left of the letters
        // (the 190 px button holds ~80 px of words in the middle) and near the dark end: red, a little lighter than #7d1a2c.
        var wood = Px(img, b.Left + 12, cy);
        output.WriteLine($"wood = {wood}");
        Assert.InRange(wood.R, 105, 165);
        Assert.InRange(wood.G, 15, 55);
        Assert.InRange(wood.B, 30, 75);
        Assert.True(wood.R > 2.5 * wood.G, "red-dominant");

        // The gold rim #d9b558 (217,181,88), 3 px thick inside the edge: 1 px in is in the middle of the rim.
        var rim = Px(img, b.Left + 1, cy);
        output.WriteLine($"rim = {rim}");
        Assert.True(Near(rim, 217, 181, 88, 22), $"rim should be gold, was {rim}");

        // The words are LetteredText "PLAY" in #fbeed2 (251,238,210): its box must hold plenty of light letter pixels, with the dark edge #2a0a0a beside them.
        var words = page.PlayWords.RenderBounds;
        int light = Count(img, words, p => Near(p, 251, 238, 210, 12));
        int edge = Count(img, words, p => p.R < 100 && p.G < 26 && p.B < 40); // darker than any wood (G >= 26)
        output.WriteLine($"letters: {light} light, {edge} dark-edge pixels in {words}");
        Assert.True(light > 120, $"cut letters should show, only {light} light pixels");
        Assert.True(edge > 40, $"the dark edge of the letters should show, only {edge}");

        // Control: the same count over the empty bottom of the board is zero.
        Assert.Equal(0, Count(img, new Rect(words.X, page.Board.RenderBounds.Bottom - 90, words.Width, words.Height), p => Near(p, 251, 238, 210, 12)));
    }

    [Fact]
    public void Heading_is_big_yellow_bold_lato_on_a_red_banner_and_body_text_is_small_dark_lato()
    {
        var (img, page) = Plain.Value;
        var head = page.HeadingText.RenderBounds;
        var body = page.Body.RenderBounds;
        output.WriteLine($"heading {head}  body {body}");

        // Two sizes: the 34 px heading line is taller than the 18 px body lines.
        Assert.True(head.Height > 36, $"34 px heading line is about 41 px, was {head.Height}");
        double bodyLine = body.Height / 2; // two lines at this width
        Assert.True(head.Height > bodyLine * 1.5, $"heading line {head.Height} vs body line {bodyLine}");

        // The heading is #ffd84a (255,216,74): lots of yellow in its box, spread over a tall band of rows (a 34 px capital is ~24 px high).
        int yellow = Count(img, head, p => Near(p, 255, 216, 74, 18));
        var rows = new HashSet<int>();
        for (int y = (int)head.Top; y < head.Bottom; y++)
            for (int x = (int)head.Left; x < head.Right; x++)
                if (Near(Px(img, x, y), 255, 216, 74, 18)) { rows.Add(y); break; }
        output.WriteLine($"heading: {yellow} yellow pixels over {rows.Count} rows");
        Assert.True(yellow > 250, $"yellow letters should show, only {yellow}");
        Assert.True(rows.Count >= 20, $"34 px letters are tall, yellow shows on only {rows.Count} rows");

        // The banner behind it is the deep red wood, at the left end of the banner: well left of the centred words.
        var banner = Px(img, head.Left - 100, head.Y + head.Height / 2);
        output.WriteLine($"banner = {banner}");
        Assert.True(banner.R > 2.2 * banner.G && banner.R > 90 && banner.R < 190, $"banner should be red wood, was {banner}");

        // The body is ParchmentInk #3a2410 on parchment: dark pixels in its box (text is thin, so a count, not one pixel)...
        int ink = Count(img, body, Ink);
        output.WriteLine($"body: {ink} ink pixels");
        Assert.True(ink > 250, $"body text should show, only {ink} dark pixels");
        // ...and the control: an area of the same size on the empty bottom of the board holds none.
        Assert.Equal(0, Count(img, new Rect(body.X, page.Board.RenderBounds.Bottom - 120, body.Width, body.Height), Ink));
    }

    [Fact]
    public void Doodle_is_drawn_blade_fill_pen_line_and_the_wood_handle()
    {
        var (img, page) = Plain.Value;
        var v = page.Doodle;
        output.WriteLine($"doodle view {v.RenderBounds}");

        // blade1: "F c M-6 14 L-6 -32 L0 -44 L6 -32 L6 14 Z" (the blade in the fire colour #c8452b = 200,69,43) and "f l ..." (the light left half,
        // x -4..0). Units (3,-10) is inside the right half of the blade, away from the pen line at x=6 (3 px per unit => 9 px away).
        var blade = Px(img, v.ToPixel(3, -10).X, v.ToPixel(3, -10).Y);
        output.WriteLine($"blade fill = {blade}");
        Assert.True(Near(blade, 200, 69, 43, 14), $"blade should be fire red, was {blade}");

        // The light half: Mix(fire, white, 0.66) = (215,115,93)-ish at units (-2,-10): lighter than the fill, still red-pink.
        var light = Px(img, v.ToPixel(-2, -10).X, v.ToPixel(-2, -10).Y);
        output.WriteLine($"blade light = {light}");
        Assert.True(light.R > 200 && light.G > 95 && light.G < 150 && light.B > 75 && light.B < 130, $"light half was {light}");

        // The pen line #4a2c17 (74,44,23) runs along x=-6, 2.2 units wide (~7 px): its middle is the pen brown.
        var pen = Px(img, v.ToPixel(-6, -10).X, v.ToPixel(-6, -10).Y);
        output.WriteLine($"pen = {pen}");
        Assert.True(Near(pen, 74, 44, 23, 18), $"pen line should be brown, was {pen}");

        // The hilt (use hilt, "W 5 b M0 18 L0 32"): a straight UP-DOWN line of wood #9a6633 (154,102,51) under the gold guard. A line with a flat
        // box is the case the toolkit's own stroke skips, so this pixel proves the reader draws it.
        var handle = Px(img, v.ToPixel(0, 26).X, v.ToPixel(0, 26).Y);
        output.WriteLine($"handle = {handle}");
        Assert.True(Near(handle, 154, 102, 51, 16), $"handle should be wood brown, was {handle}");

        // The guard "F y ..." is gold #ffd24a (255,210,74) and the pommel dot "o 0 36 4 y" too.
        var guard = Px(img, v.ToPixel(0, 15).X, v.ToPixel(0, 15).Y);
        var pommel = Px(img, v.ToPixel(0, 36).X, v.ToPixel(0, 36).Y);
        output.WriteLine($"guard = {guard}, pommel = {pommel}");
        Assert.True(Near(guard, 255, 210, 74, 16), $"guard should be gold, was {guard}");
        Assert.True(Near(pommel, 255, 210, 74, 16), $"pommel should be gold, was {pommel}");

        // Control: a spot of the view far from the blade (its top-right corner) is the plain board, not any doodle colour.
        var empty = Px(img, v.RenderBounds.Right - 4, v.RenderBounds.Top + 4);
        output.WriteLine($"empty = {empty}");
        Assert.False(Near(empty, 200, 69, 43, 60) || Near(empty, 74, 44, 23, 40), $"empty corner of the doodle view was {empty}");
        Assert.True(Count(img, v.RenderBounds, p => Near(p, 200, 69, 43, 14)) > 400, "plenty of fire-red blade pixels");
    }

    [Fact]
    public void Scroll_list_shows_its_rows_clipped_to_the_viewport()
    {
        var (img, page) = Plain.Value;
        var list = page.List.RenderBounds;
        output.WriteLine($"list {list}  offset {page.List.VerticalOffset}");

        // The frame behind the rows is #d9c08a (217,192,138): the far right of the first row's line (rows are ~370 px wide, the list ~460) is empty frame.
        var frame = Px(img, list.Left + list.Width - 40, list.Top + 12);
        output.WriteLine($"frame = {frame}");
        Assert.True(Near(frame, 217, 192, 138, 8), $"list frame should be the darker parchment, was {frame}");

        // The rows are ParchmentInk text: plenty of dark pixels in the viewport.
        int ink = Count(img, list, Ink);
        output.WriteLine($"list ink = {ink}");
        Assert.True(ink > 1500, $"15 rows of text should show, only {ink} dark pixels");

        // The 13th row is cut by the viewport (the 15 rows are taller than the 380 px viewport): in the 2 px strip just under the viewport (a pixel clear of the fractional clip edge)
        // nothing dark may show. (The frame's own border is further out, 4 px of padding below the viewport.)
        Assert.Equal(0, Count(img, new Rect(list.Left, Math.Ceiling(list.Bottom) + 1, list.Width, 2), Ink));
    }

    [Fact]
    public void Scroll_list_shows_a_scrollbar()
    {
        var (img, page) = Plain.Value;
        var list = page.List.RenderBounds;
        // The track #5a3a16 (90,58,22), BarWidth 12 on the right of the list; the thumb (#9c8248) is at the top, so the bottom of the track is bare track.
        var track = Px(img, list.Right - 2, list.Bottom - 8);
        output.WriteLine($"track = {track}");
        Assert.True(Near(track, 90, 58, 22, 14), $"scrollbar track should be brown, was {track}");
        var thumb = Px(img, list.Right - 6, list.Top + 60);
        Assert.True(Near(thumb, 156, 130, 72, 16), $"scrollbar thumb should be #9c8248, was {thumb}");
    }

    [Fact]
    public void Tooltip_shows_after_the_mouse_rests_on_the_blade_and_not_before()
    {
        var (tipped, page) = Tipped.Value;
        var (plain, _) = Plain.Value;
        var mouse = page.Doodle.ToPixel(0, -40);

        // The tooltip box is parchment #ead8a6 (solid) drawn 12 px right and 18 px below the mouse, with 11 px of padding on the left: the pixel
        // 4 px into the box and 12 px down is padding, parchment. Without a rested mouse (the plain render) the same pixel is the blade/pen, not parchment.
        double px = mouse.X + 12 + 4, py = mouse.Y + 18 + 12;
        var inTip = Px(tipped, px, py);
        var inPlain = Px(plain, px, py);
        output.WriteLine($"mouse {mouse}; tooltip pixel = {inTip}; same pixel without tooltip = {inPlain}");
        Assert.True(Near(inTip, 234, 216, 166, 5), $"tooltip box should be parchment, was {inTip}");
        Assert.False(Near(inPlain, 234, 216, 166, 25), "without the tooltip this pixel is not parchment (control)");

        // Its words are brown ink: some dark pixels in the box.
        int ink = Count(tipped, new Rect(mouse.X + 12, mouse.Y + 18, 150, 30), Ink);
        output.WriteLine($"tooltip ink = {ink}");
        Assert.True(ink > 80, $"tooltip words should show, only {ink} dark pixels");
    }

    // Round 4: --shot now draws the duel states (DuelShots), not the demo page; its test is AppRouterDuelTests.Shot_writes_every_duel_state_and_the_end_screen_at_the_three_sizes.

    [Fact]
    public void Doodle_reader_reads_blade1_with_its_hilt_and_rejects_an_unknown_doodle()
    {
        Assert.True(DoodleRender.Has("blade1"));
        var parts = DoodleRender.Parts("blade1", "#c8452b");
        // blade1: F, f, then `use hilt`: W (two parts: edge + wood), o, F  => 2 + 2 + 1 + 1 = 6 parts.
        Assert.Equal(6, parts.Count);
        Assert.Equal("#c8452b", parts[0].Fill);
        Assert.Throws<FormatException>(() => DoodleRender.Parts("no-such-doodle", "#c8452b"));
    }
}
