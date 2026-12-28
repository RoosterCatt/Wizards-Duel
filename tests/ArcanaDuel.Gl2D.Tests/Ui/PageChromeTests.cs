using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>An element that draws what it is told (a test's own painting).</summary>
internal sealed class Probe : Element
{
    private readonly Action<DrawingContext, Rect> paint;
    public Probe(double w, double h, Action<DrawingContext, Rect> paint) { Width = w; Height = h; this.paint = paint; }
    public override void OnRender(DrawingContext dc) => paint(dc, RenderBounds);
}

/// <summary>The page chrome of Phase C: the sticker border, the parchment Ask dialog, the felt and sheet, the TextBox, and the multi-line / element tooltips.</summary>
public class PageChromeTests
{
    private readonly ITestOutputHelper output;
    public PageChromeTests(ITestOutputHelper output) => this.output = output;

    private static readonly UiFonts Fonts = UiFonts.Lato();

    private static byte[] Render(UiHost host, int w, int h) => Draw2DSurface.RenderRgba(w, h, c => host.Render(c));

    private static (int R, int G, int B, int A) Px(byte[] img, int x, int y, int w)
    {
        int i = (y * w + x) * 4;
        return (img[i], img[i + 1], img[i + 2], img[i + 3]);
    }

    private static void Move(UiHost host, double x, double y) => host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)x, (int)y));

    private static void Click(UiHost host, Point p)
    {
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: MouseButton.Left));
    }

    private static void Type(UiHost host, string s)
    {
        foreach (char c in s) host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: c));
    }

    private static void Press(UiHost host, Key key) => host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: key));

    private static T? Find<T>(Element e, Func<T, bool>? where = null) where T : Element
    {
        if (e is T t && (where is null || where(t))) return t;
        foreach (var c in e.VisualChildren)
            if (Find(c, where) is { } hit) return hit;
        return null;
    }

    private static Point Centre(Element e) => Seen.Middle(e);

    // ---------------------------------------------------------------- StickerBorder

    [Fact]
    public void StickerBorder_draws_the_pen_line_the_cream_edge_and_the_hard_shadow_outside_its_bounds()
    {
        using var look = Seen.OldLook();          // the paint of the old look; the new one lays paper there
        const int W = 200, H = 120;
        byte[] Draw(bool sticker)
        {
            var root = new Canvas { Background = SolidColorBrush.Hex("#204040") };
            var box = new StickerBorder
            {
                Width = 100, Height = 60, CornerRadius = new CornerRadius(8), Background = Sketch.Sheet, BorderBrush = GlTheme.Brush(Sketch.ParchmentLine),
                BorderThickness = new Thickness(3), Sticker = sticker,
            };
            Canvas.SetLeft(box, 30); Canvas.SetTop(box, 30);
            root.Children.Add(box);
            var host = new UiHost(Fonts) { Root = root };
            return Render(host, W, H);
        }
        var img = Draw(true);
        var cream = Px(img, 26, 60, W);       // the edge
        var ink = Px(img, 29, 60, W);         // the pen line
        var shadow = Px(img, 135, 60, W);     // beyond the edge, down-right
        var bg = Px(img, 10, 60, W);
        output.WriteLine($"cream {cream} ink {ink} shadow {shadow} bg {bg}");
        Assert.Equal((32, 64, 64), (bg.R, bg.G, bg.B));
        Assert.True(cream.R > 200 && cream.G > 180, $"cream edge: {cream}");
        Assert.True(ink.R < 70 && ink.G < 50, $"pen line: {ink}");
        Assert.True(shadow.R < 28 && shadow.G < 56, $"hard shadow: {shadow}");
        Assert.True(Px(img, 80, 60, W).R > 200, "parchment inside");
        // CONTROL: a plain border (Sticker = false) draws nothing outside its bounds.
        var plain = Draw(false);
        Assert.Equal(bg, Px(plain, 26, 60, W));
        Assert.Equal(bg, Px(plain, 135, 60, W));
    }

    [Fact]
    public void StickerBorder_inner_line_is_drawn_inside_the_rim()
    {
        using var look = Seen.OldLook();          // the paint of the old look; the new one lays paper there
        const int W = 120, H = 100;
        byte[] Draw(bool inner)
        {
            var root = new Canvas { Background = SolidColorBrush.Hex("#204040") };
            var box = new StickerBorder
            {
                Width = 80, Height = 50, CornerRadius = new CornerRadius(8), Background = SolidColorBrush.Hex("#d9b558"), BorderBrush = SolidColorBrush.Hex("#7d1a2c"),
                BorderThickness = new Thickness(4), InnerLine = inner,
            };
            Canvas.SetLeft(box, 20); Canvas.SetTop(box, 20);
            root.Children.Add(box);
            return Render(new UiHost(Fonts) { Root = root }, W, H);
        }
        var with = Draw(true);
        var without = Draw(false);
        Assert.NotEqual(Px(with, 60, 25, W), Px(without, 60, 25, W));   // the thin dark line just inside the 4 px rim (y 24.6 .. 25.8)
        Assert.Equal(Px(with, 60, 45, W), Px(without, 60, 45, W));      // the middle is untouched
    }

    // ---------------------------------------------------------------- Sketch brushes

    [Fact]
    public void Sheet_is_lighter_in_the_middle_and_darker_at_the_edges()
    {
        const int W = 200, H = 200;
        var img = Draw2DSurface.RenderRgba(W, H, c => new DrawingContext(c, Fonts, new DrawResources()).DrawRectangle(Sketch.Sheet, null, new Rect(0, 0, W, H)));
        var mid = Px(img, 100, 100, W);
        var edge = Px(img, 2, 100, W);
        var corner = Px(img, 2, 2, W);
        output.WriteLine($"mid {mid} edge {edge} corner {corner}");
        Assert.True(mid.R > edge.R && edge.R >= corner.R, "lighter middle");
        Assert.InRange(mid.R, 236, 245);    // #f1e2b6 at the centre
    }

    [Fact]
    public void Felt_is_the_felt_colour_with_faint_doodles_that_repeat_every_420()
    {
        using var look = Seen.OldLook();          // the paint of the old look; the new one lays paper there
        const int W = 520, H = 520;
        var img = Draw2DSurface.RenderRgba(W, H, c => new DrawingContext(c, Fonts, new DrawResources()).DrawRectangle(Sketch.Felt, null, new Rect(0, 0, W, H)));
        var felt = GlTheme.Felt.Color;
        var plain = Px(img, 250, 150, W);
        Assert.Equal((felt.R, felt.G, felt.B), (plain.R, plain.G, plain.B));
        int doodled = 0;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var p = Px(img, x, y, W);
                if (p.R != felt.R || p.G != felt.G || p.B != felt.B) doodled++;
            }
        output.WriteLine($"{doodled} of {W * H} pixels are doodle");
        Assert.InRange(doodled, 1500, 60000);
        // the star of the tile at (60,40) comes again one tile on, at (480,40)
        int same = 0, total = 0;
        for (int y = 30; y < 90; y++)
            for (int x = 30; x < 100; x++)
            {
                total++;
                if (Px(img, x, y, W) == Px(img, x + 420, y, W)) same++;
            }
        Assert.True(same == total, $"the tile repeats exactly: {same}/{total}");
    }

    [Fact]
    public void Felt_in_a_rounded_rectangle_is_cut_by_the_corners()
    {
        const int W = 160, H = 160;
        var img = Draw2DSurface.RenderRgba(W, H, c => new DrawingContext(c, Fonts, new DrawResources()).DrawRoundedRectangle(Sketch.Felt, null, new Rect(10, 10, 140, 140), 40, 40));
        Assert.Equal(0, Px(img, 13, 13, W).A);
        Assert.Equal(255, Px(img, 80, 80, W).A);
    }

    [Fact]
    public void Board_gives_the_wood_rim_and_letters_for_each_state()
    {
        var (wood, rim, letters) = Sketch.Board(bright: true, over: false);
        Assert.Same(Sketch.Wood, wood);
        Assert.Equal(Color.Parse(Sketch.Rim), rim.Color);
        Assert.Equal(Color.Parse(Sketch.Letters), letters.Color);
        var (dim, dimRim, _) = Sketch.Board(bright: false, over: false);
        Assert.Same(Sketch.WoodDim, dim);
        Assert.Equal(Color.Parse(Sketch.RimDim), dimRim.Color);
        Assert.Same(Sketch.WoodOver, Sketch.Board(true, true).Wood);
    }

    [Fact]
    public void Title_and_OnBoard_lay_a_hard_shadow_under_the_letters()
    {
        const int W = 200, H = 80;
        var root = new Canvas { Background = SolidColorBrush.Hex("#204040") };
        var title = Sketch.Title("Hi", 44);
        Canvas.SetLeft(title, 20); Canvas.SetTop(title, 10);
        root.Children.Add(title);
        var host = new UiHost(Fonts) { Root = root };
        var img = Render(host, W, H);
        int face = 0, shadow = 0;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var p = Px(img, x, y, W);
                if (p.R > 240 && p.G > 200 && p.B < 120) face++;          // #ffd84a
                if (p.R is > 36 and < 48 && p.G is > 6 and < 16 && p.B is > 6 and < 16) shadow++;    // #2a0a0a
            }
        output.WriteLine($"face pixels {face}, shadow pixels {shadow}");
        Assert.True(face > 100, $"heading letters: {face}");
        Assert.True(shadow > 30, $"shadow showing: {shadow}");
        // the text takes the room of the letters alone, not of the shadow
        var plain = new TextBlock { Text = "Hi", FontSize = 44, FontWeight = FontWeight.Bold };
        plain.Measure(new Size(1000, 1000));
        title.Measure(new Size(1000, 1000));
        Assert.Equal(plain.DesiredSize, title.DesiredSize);
    }

    // ---------------------------------------------------------------- TextBox

    private static (UiHost Host, TextBox Box, Canvas Root) TextHost()
    {
        var root = new Canvas();
        var box = new TextBox { Width = 200, Height = 40, FontSize = 20 };
        Canvas.SetLeft(box, 20); Canvas.SetTop(box, 20);
        root.Children.Add(box);
        var host = new UiHost(Fonts) { Root = root };
        host.Layout(300, 100);
        return (host, box, root);
    }

    [Fact]
    public void A_click_focuses_the_box_and_typing_inserts_at_the_caret()
    {
        var (host, box, _) = TextHost();
        Assert.False(box.IsFocused);
        Click(host, Centre(box));
        Assert.Same(box, host.FocusedElement);
        Type(host, "Hello");
        Assert.Equal("Hello", box.Text);
        Assert.Equal(5, box.CaretIndex);
        Press(host, Key.Left); Press(host, Key.Left);
        Assert.Equal(3, box.CaretIndex);
        Type(host, "X");
        Assert.Equal("HelXlo", box.Text);
        Assert.Equal(4, box.CaretIndex);
        Press(host, Key.Backspace);
        Assert.Equal("Hello", box.Text);
        Assert.Equal(3, box.CaretIndex);
        Press(host, Key.Right); Press(host, Key.Right); Press(host, Key.Right);   // past the end stays at the end
        Assert.Equal(5, box.CaretIndex);
        for (int i = 0; i < 8; i++) Press(host, Key.Backspace);
        Assert.Equal("", box.Text);
        Assert.Equal(0, box.CaretIndex);
    }

    // CONTROL: a box that does not have focus takes no keys.
    [Fact]
    public void An_unfocused_box_takes_no_typing()
    {
        var (host, box, _) = TextHost();
        Type(host, "Hello");
        Press(host, Key.Backspace);
        Assert.Equal("", box.Text);
    }

    [Fact]
    public void Letters_outside_ascii_are_typed_and_a_pair_is_one_letter()
    {
        var (host, box, _) = TextHost();
        Click(host, Centre(box));
        Type(host, "Zoë 漢");                       // e-diaeresis and a CJK letter: one UTF-16 unit each
        Assert.Equal("Zoë 漢", box.Text);
        Type(host, "🧙");                          // U+1F9D9 arrives as two events
        Assert.Equal("Zoë 漢🧙", box.Text);
        Assert.Equal(7, box.CaretIndex);
        Press(host, Key.Left);                               // one step over the whole letter
        Assert.Equal(5, box.CaretIndex);
        Press(host, Key.Right);
        Press(host, Key.Backspace);                          // and one Backspace removes both halves
        Assert.Equal("Zoë 漢", box.Text);
        // a half that never gets its other half is dropped, never put in
        host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: '\uD83E'));
        Type(host, "!");
        Assert.Equal("Zoë 漢!", box.Text);
    }

    [Fact]
    public void MaxLength_stops_the_typing_and_Enter_submits()
    {
        var (host, box, _) = TextHost();
        box.MaxLength = 4;
        int changes = 0, submits = 0;
        box.TextChanged += () => changes++;
        box.Submitted += () => submits++;
        Click(host, Centre(box));
        Type(host, "abcdefg");
        Assert.Equal("abcd", box.Text);
        Assert.Equal(4, changes);
        Press(host, Key.Enter);
        Assert.Equal(1, submits);
        box.Text = "xy";
        Assert.Equal(5, changes);
        Assert.Equal(2, box.CaretIndex);          // kept inside the new text
    }

    [Fact]
    public void A_click_puts_the_caret_between_the_letters_nearest_to_it()
    {
        var (host, box, _) = TextHost();
        box.Text = "abcdef";
        Click(host, new Point(box.RenderBounds.X + 8 + Width("abc") + 1, box.RenderBounds.Y + 20));    // just right of the boundary after "abc"
        Assert.Equal(3, box.CaretIndex);
        Click(host, new Point(box.RenderBounds.X + 2, box.RenderBounds.Y + 20));
        Assert.Equal(0, box.CaretIndex);
        Click(host, new Point(box.RenderBounds.X + 190, box.RenderBounds.Y + 20));
        Assert.Equal(6, box.CaretIndex);
    }

    private static double Width(string s) => Fonts.Atlas(false, 20).Measure(s, kern: true).Width;

    [Fact]
    public void The_caret_blinks_while_focused_and_a_key_brings_it_back()
    {
        var (host, box, _) = TextHost();
        Assert.False(box.CaretVisible);
        Click(host, Centre(box));
        Assert.True(box.CaretVisible);
        host.Tick(0.6);
        Assert.False(box.CaretVisible);
        host.Tick(0.54);
        Assert.True(box.CaretVisible);
        host.Tick(0.54);
        Assert.False(box.CaretVisible);
        Type(host, "a");
        Assert.True(box.CaretVisible);
        host.SetFocus(null);
        Assert.False(box.CaretVisible);
    }

    [Fact]
    public void The_caret_and_the_typed_text_are_drawn()
    {
        var (host, box, _) = TextHost();
        const int W = 300, H = 100;
        var empty = Render(host, W, H);
        Click(host, Centre(box));
        Type(host, "Rowan");
        var caretOn = Render(host, W, H);
        host.Tick(0.6);
        var caretOff = Render(host, W, H);
        int Ink(byte[] i) { int n = 0; for (int p = 3; p < i.Length; p += 4) if (i[p] > 0) n++; return n; }
        output.WriteLine($"opaque pixels: empty {Ink(empty)}, caret on {Ink(caretOn)}, caret off {Ink(caretOff)}");
        Assert.Equal(0, Ink(empty));
        Assert.True(Ink(caretOff) > 100, "the text");
        Assert.True(Ink(caretOn) > Ink(caretOff), "the caret adds pixels");
        // the extra pixels are one thin tall column
        int minX = int.MaxValue, maxX = -1, minY = int.MaxValue, maxY = -1;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                if (Px(caretOn, x, y, W).A != Px(caretOff, x, y, W).A) { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
        output.WriteLine($"caret box x {minX}..{maxX}, y {minY}..{maxY}");
        Assert.InRange(maxX - minX, 0, 3);
        Assert.True(maxY - minY >= 12);
        double expectedX = box.RenderBounds.X + 8 + Width("Rowan");
        Assert.InRange(minX, expectedX - 1.5, expectedX + 1.5);
    }

    [Fact]
    public void A_hint_shows_while_the_box_is_empty_and_goes_with_the_first_letter()
    {
        var (host, box, _) = TextHost();
        box.Hint = "Your name";
        const int W = 300, H = 100;
        int Ink(byte[] i) { int n = 0; for (int p = 3; p < i.Length; p += 4) if (i[p] > 0) n++; return n; }
        var hinted = Render(host, W, H);
        Assert.True(Ink(hinted) > 60, $"the hint: {Ink(hinted)}");
        box.Text = "A";
        var typed = Render(host, W, H);
        Assert.True(Ink(typed) < Ink(hinted), "one letter is smaller than the hint");
        box.Hint = null;
        box.Text = "";
        Assert.Equal(0, Ink(Render(host, W, H)));
    }

    [Fact]
    public void Long_text_scrolls_to_keep_the_caret_in_the_box()
    {
        var (host, box, _) = TextHost();
        const int W = 300, H = 100;
        Click(host, Centre(box));
        Type(host, "The quick brown fox jumps over the lazy dog");     // far wider than 184 px
        var img = Render(host, W, H);
        // nothing is drawn outside the box's right edge (x 220) and the caret column (the last drawn thing) is inside it
        for (int y = 0; y < H; y++)
            for (int x = 222; x < W; x++)
                Assert.Equal(0, Px(img, x, y, W).A);
        bool anyNearRight = false;
        for (int y = 20; y < 60; y++)
            for (int x = 200; x < 220; x++)
                anyNearRight |= Px(img, x, y, W).A > 0;
        Assert.True(anyNearRight, "the end of the text (and the caret) is in view");
    }

    [Fact]
    public void Field_is_a_strip_of_parchment_with_a_box_in_it()
    {
        var (strip, input) = Sketch.Field("Name", 300, 20);
        var host = new UiHost(Fonts) { Root = new Canvas { Children = { strip } } };
        host.Layout(400, 100);
        Assert.Equal(300, strip.RenderBounds.Width);
        Assert.Equal(44, strip.RenderBounds.Height);
        Assert.Equal(20, input.MaxLength);
        Assert.Equal("Name", input.Hint);
        Assert.True(input.RenderBounds.Width > 250);
    }

    // ---------------------------------------------------------------- Sketch.Ask

    private static (UiHost Host, Grid Page, Button Behind, TextBox Field) AskHost(out int[] behindClicks)
    {
        var page = new Grid();
        var content = new Canvas();
        var behind = new Button("Behind") { Width = 120, Height = 40 };
        Canvas.SetLeft(behind, 20); Canvas.SetTop(behind, 20);
        int[] clicks = { 0 };
        behind.Click += () => clicks[0]++;
        var field = new TextBox { Width = 160, Height = 36 };
        Canvas.SetLeft(field, 20); Canvas.SetTop(field, 100);
        content.Children.Add(behind);
        content.Children.Add(field);
        page.Children.Add(content);
        var host = new UiHost(Fonts) { Root = page };
        host.Layout(640, 400);
        behindClicks = clicks;
        return (host, page, behind, field);
    }

    [Fact]
    public void Ask_with_the_test_hook_answers_at_once_and_shows_nothing()
    {
        var (_, page, _, _) = AskHost(out _);
        string? asked = null;
        Sketch.Answer = t => { asked = t; return t.Contains("sure"); };
        try
        {
            var got = new List<bool>();
            Sketch.Ask(page, "Leave?", "Are you sure?", "Yes", "No", got.Add);
            Sketch.Ask(page, "Leave?", "Maybe not", "Yes", "No", got.Add);
            Assert.Equal(new[] { true, false }, got);
            Assert.Equal("Maybe not", asked);
            Assert.Equal(1, page.Children.Count);
        }
        finally { Sketch.Answer = null; }
        Assert.Null(Sketch.Answer);
    }

    [Fact]
    public void Ask_shows_a_modal_scroll_and_Yes_answers_true_and_removes_it()
    {
        var (host, page, behind, field) = AskHost(out var behindClicks);
        Click(host, Centre(field));
        Assert.Same(field, host.FocusedElement);
        bool? answer = null;
        Sketch.Ask(page, "Leave the duel?", "You will lose it.", "Leave", "Stay", a => answer = a);
        host.Layout(640, 400);
        Assert.Equal(2, page.Children.Count);
        Assert.Null(answer);
        Assert.NotSame(field, host.FocusedElement);                     // the scroll has the keys

        // modal: a click where the page's own button is goes to the scroll, not to the button
        Click(host, Centre(behind));
        Assert.Equal(0, behindClicks[0]);
        Assert.Null(answer);
        Assert.Equal(2, page.Children.Count);

        var yes = Find<ActionButton>(page, b => b.Text == "Leave")!;
        var no = Find<ActionButton>(page, b => b.Text == "Stay")!;
        Assert.NotNull(yes);
        Assert.NotNull(no);
        Assert.True(yes.RenderBounds.Width >= 120 && no.RenderBounds.Width >= 120);
        Click(host, Centre(yes));
        Assert.True(answer);
        Assert.Equal(1, page.Children.Count);                           // gone
        Assert.Same(field, host.FocusedElement);                        // and the page has its focus back
        host.Layout(640, 400);
        Click(host, Centre(behind));
        Assert.Equal(1, behindClicks[0]);                               // the page is alive again
    }

    [Fact]
    public void Ask_No_answers_false_and_the_keys_work()
    {
        var (host, page, _, _) = AskHost(out _);
        var answers = new List<bool>();
        Sketch.Ask(page, "T", "words", "Yes", "No", answers.Add);
        host.Layout(640, 400);
        Click(host, Centre(Find<ActionButton>(page, b => b.Text == "No")!));
        Sketch.Ask(page, "T", "words", "Yes", "No", answers.Add);
        Press(host, Key.Escape);                                        // Esc says no
        Sketch.Ask(page, "T", "words", "Yes", "No", answers.Add);
        Press(host, Key.Enter);                                         // Enter says yes
        Sketch.Ask(page, "T", "words", "OK", null, answers.Add);
        Press(host, Key.Escape);                                        // with one button Esc is that button
        Sketch.Ask(page, "T", "words", "OK", null, answers.Add);
        host.Layout(640, 400);
        Assert.Null(Find<ActionButton>(page, b => b.Text == "No"));      // one board only
        Click(host, Centre(Find<ActionButton>(page, b => b.Text == "OK")!));
        output.WriteLine(string.Join(",", answers));
        Assert.Equal(new[] { false, false, true, true, true }, answers);
        Assert.Equal(1, page.Children.Count);
    }

    [Fact]
    public void Ask_scroll_is_parchment_in_the_middle_of_a_dimmed_page()
    {
        var (host, page, _, _) = AskHost(out _);
        Sketch.Ask(page, "Leave the duel?", "You will lose it.", "Leave", "Stay");
        const int W = 640, H = 400;
        var img = Render(host, W, H);
        var scroll = Find<StickerBorder>(page)!;
        var c = Centre(scroll);
        output.WriteLine($"scroll {scroll.RenderBounds}");
        Assert.InRange(c.X - W / 2.0, -2.5, -1.5);       // the margin (10, 10, 14, 16) is what is centred: the border sits 2 left and 3 up of the middle
        Assert.InRange(c.Y - H / 2.0, -3.5, -2.5);
        var parchment = Px(img, (int)scroll.RenderBounds.X + 12, (int)scroll.RenderBounds.Y + 12, W);
        Assert.True(parchment.R > 200 && parchment.G > 180, $"parchment: {parchment}");
        var dim = Px(img, 600, 380, W);
        Assert.True(dim.A > 0, "the page is dimmed");
    }

    // ---------------------------------------------------------------- tooltips

    private static (int Left, int Top, int Width, int Height)? Bounds(byte[] img, int w, int h)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (Px(img, x, y, w).A > 0) { minX = Math.Min(minX, x); minY = Math.Min(minY, y); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y); }
        return maxX < 0 ? null : (minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    private static (UiHost Host, Border Root) TipHost(object tip, int w, int h)
    {
        var root = new Border { Background = new SolidColorBrush(Color.Transparent), ToolTip = tip };
        var host = new UiHost(Fonts) { Root = root };
        host.Layout(w, h);
        return (host, root);
    }

    private static (int Left, int Top, int Width, int Height)? ShowTip(object tip, int w, int h, double mx, double my, double rest = 0.6)
    {
        var (host, _) = TipHost(tip, w, h);
        Move(host, mx, my);
        host.Tick(rest);
        return Bounds(Render(host, w, h), w, h);
    }

    [Fact]
    public void A_multi_line_tooltip_is_one_line_taller_for_each_line()
    {
        const int W = 500, H = 300;
        var one = ShowTip("alpha", W, H, 20, 20)!.Value;
        var three = ShowTip("alpha\nbeta\ngamma", W, H, 20, 20)!.Value;
        double line = Fonts.Atlas(false, 15).LineHeight;
        output.WriteLine($"1 line {one}, 3 lines {three}, line height {line:F2}");
        Assert.InRange(three.Height - one.Height, 2 * line - 2, 2 * line + (Seen.New ? 5 : 2));          // the edge of a sheet of the new look is torn a little
        Assert.InRange(Math.Abs(three.Left - one.Left), 0, 1);                      // same place, by the mouse
        int edge = Seen.New ? 9 : 0;                                                // of paper round its place, in the new look
        Assert.InRange(one.Left, 31 - edge, 33);                                    // mouse + 12
        Assert.InRange(one.Top, 37 - edge, 39);                                            // mouse + 18
    }

    [Fact]
    public void A_long_tooltip_wraps_at_420()
    {
        const int W = 700, H = 400;
        string text = string.Join(" ", Enumerable.Repeat("the quick brown fox jumps over the lazy dog", 8));
        var tip = ShowTip(text, W, H, 20, 20)!.Value;
        output.WriteLine($"wrapped tip {tip}");
        Assert.InRange(tip.Width, 300, Seen.New ? 460 : 447);        // a box of 420 of words and 26 of border and padding at the most
        Assert.True(tip.Height > 3 * Fonts.Atlas(false, 15).LineHeight);
    }

    [Fact]
    public void An_element_tooltip_is_shown_as_itself_after_the_mouse_has_rested()
    {
        const int W = 400, H = 300;
        var picture = new Border { Width = 60, Height = 40, Background = SolidColorBrush.Hex("#ff0000") };
        Assert.Null(ShowTip(picture, W, H, 20, 20, rest: 0.3));                      // CONTROL: not yet shown
        var shown = ShowTip(picture, W, H, 20, 20)!.Value;
        output.WriteLine($"element tip {shown}");
        int edge = Seen.New ? 9 : 0;          // a sheet of the new look has an edge of paper round its place
        Assert.InRange(shown.Width, 59, 61 + edge);
        Assert.InRange(shown.Height, 39, 41 + edge);
        Assert.InRange(shown.Left, 31 - edge, 33);
        Assert.InRange(shown.Top, 37 - edge, 39);
    }

    [Fact]
    public void A_tooltip_is_kept_on_the_screen()
    {
        const int W = 300, H = 200;
        var tip = ShowTip("a tooltip of some words\nover two lines", W, H, 295, 195)!.Value;
        output.WriteLine($"near the corner {tip}");
        Assert.True(tip.Left + tip.Width <= W && tip.Top + tip.Height <= H);
        Assert.True(tip.Left >= 0 && tip.Top >= 0);
        Assert.True(tip.Width > 100);
    }
}
