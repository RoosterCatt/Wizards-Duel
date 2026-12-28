using ArcanaDuel.App.Logic;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// The Gl2D combat chrome (the boards, the name plate, the health ball, the place signs, the turn clock and the cut letters under them), drawn for real off
/// screen on the felt (<see cref="ChromeSheet.Render"/> clears to #1f4a4c). Every part builds, measures and paints; every pixel claim has a control that must fail the other way.
/// </summary>
public class ChromeTests
{
    private const int FeltR = 0x1f, FeltG = 0x4a, FeltB = 0x4c;
    private readonly ITestOutputHelper output;
    public ChromeTests(ITestOutputHelper output) => this.output = output;

    // ---- helpers ----

    private static byte[] Draw(Element e, int w, int h, double x = 0, double y = 0)
    {
        var root = new Canvas { Width = w, Height = h };
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        root.Children.Add(e);
        return ChromeSheet.Render(root, w, h);
    }

    private static (int R, int G, int B) Px(byte[] img, int w, int x, int y)
    {
        int i = (y * w + x) * 4;
        return (img[i], img[i + 1], img[i + 2]);
    }

    private static bool IsFelt(byte[] img, int w, int x, int y)
    {
        var (r, g, b) = Px(img, w, x, y);
        return Math.Abs(r - FeltR) + Math.Abs(g - FeltG) + Math.Abs(b - FeltB) < 10;
    }

    private static int Count(byte[] img, int w, int x0, int y0, int x1, int y1, Func<int, int, int, bool> test)
    {
        int n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                var (r, g, b) = Px(img, w, x, y);
                if (test(r, g, b)) n++;
            }
        return n;
    }

    private static int NotFelt(byte[] img, int w, int x0, int y0, int x1, int y1)
    {
        int n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                if (!IsFelt(img, w, x, y)) n++;
        return n;
    }

    private static double Brightness(byte[] img, int w, int x0, int y0, int x1, int y1)
    {
        double sum = 0;
        int n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                var (r, g, b) = Px(img, w, x, y);
                sum += 0.3 * r + 0.59 * g + 0.11 * b;
                n++;
            }
        return sum / n;
    }

    private static int Differ(byte[] a, byte[] b)
    {
        int n = 0;
        for (int i = 0; i < a.Length; i += 4)
            if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 12) n++;
        return n;
    }

    private static CombatButton Board(string text, ActionButton.ButtonPreview look = ActionButton.ButtonPreview.None, string? reason = null)
    {
        var b = new CombatButton(text) { Width = CombatButton.BoardWidth, Height = CombatButton.BoardHeight, Preview = look };
        b.SetReason(reason);
        return b;
    }

    private const int BW = 176, BH = 54;       // a board and a little felt round it (pressed, it moves down)

    // ---- the cut letters ----

    [Fact]
    public void Lettering_measures_scales_and_is_empty_for_nothing()
    {
        var a = Lettering.Of("PASS", 20);
        var b = Lettering.Of("PASS", 40);
        Assert.True(a.Width > 20 && a.Height == 20);
        Assert.Equal(a.Width * 2, b.Width, 6);
        Assert.True(Lettering.Of("", 20).IsEmpty);
        Assert.True(Lettering.Of("PASS PASS", 20).Width > a.Width * 2);
        Assert.Same(a, Lettering.Of("PASS", 20));             // the same words at the same size are built once
        Assert.False(Lettering.Of("Zoë 日本", 20).IsEmpty);     // a name in another alphabet is drawn too, not dropped
    }

    [Fact]
    public void A_gold_gradient_on_the_letters_is_lighter_at_the_top_than_at_the_bottom()
    {
        // "I" is a bar from the top to the bottom of the line, so its top third and bottom third are the same shape: only the fill differs.
        var gold = ChromeKit_Gold();
        var line = Lettering.Of("I", 90, 1.3);
        var e = new Painter(dc => line.Draw(dc, 20, 10, gold));
        var img = Draw(e, 80, 120);
        double Blue(int y0, int y1)
        {
            double sum = 0;
            int n = 0;
            for (int y = y0; y < y1; y++)
                for (int x = 0; x < 80; x++)
                    if (!IsFelt(img, 80, x, y)) { sum += Px(img, 80, x, y).B; n++; }
            return n == 0 ? -1 : sum / n;
        }
        double top = Blue(14, 38), bottom = Blue(74, 98);
        output.WriteLine($"blue top {top:F0}, bottom {bottom:F0}");
        Assert.True(top > 100, "the top of the letter is the light yellow");
        Assert.True(bottom >= 0 && bottom < top - 60, "the bottom of the letter is the deep gold (control: a solid fill has no such step)");
        var solid = Draw(new Painter(dc => line.Draw(dc, 20, 10, GlTheme.Brush("#ffee00"))), 80, 120);
        double SolidBlue(int y0, int y1)
        {
            double sum = 0;
            int n = 0;
            for (int y = y0; y < y1; y++)
                for (int x = 0; x < 80; x++)
                    if (!IsFelt(solid, 80, x, y)) { sum += Px(solid, 80, x, y).B; n++; }
            return sum / n;
        }
        Assert.True(Math.Abs(SolidBlue(14, 38) - SolidBlue(74, 98)) < 8);
    }

    private static LinearGradientBrush ChromeKit_Gold()
    {
        var g = new LinearGradientBrush(new Point(0.5, 0), new Point(0.5, 1));
        g.GradientStops.Add(new GradientStop(Color.Parse("#fffbb0"), 0));
        g.GradientStops.Add(new GradientStop(Color.Parse("#ffee00"), 0.45));
        g.GradientStops.Add(new GradientStop(Color.Parse("#e0b400"), 1));
        return g;
    }

    /// <summary>An element that draws what it is given (a test draws a letter line or a shape through it).</summary>
    private sealed class Painter : Element
    {
        private readonly Action<DrawingContext> paint;
        public Painter(Action<DrawingContext> paint) { this.paint = paint; Width = 1; Height = 1; IsHitTestVisible = false; }
        public override void OnRender(DrawingContext dc) => paint(dc);
    }

    // ---- CombatButton / ActionButton ----

    [Fact]
    public void A_combat_button_builds_measures_and_paints_in_every_state()
    {
        var plain = new CombatButton("Pass");
        plain.Measure(new Size(1000, 1000));
        Assert.Equal(CombatButton.BoardWidth + 8, plain.DesiredSize.Width, 3);        // the board and the margin of 8 at the right
        Assert.Equal(CombatButton.BoardHeight, plain.DesiredSize.Height, 3);
        var wide = new CombatButton("A much longer word on a board");
        wide.Measure(new Size(1000, 1000));
        Assert.True(wide.DesiredSize.Width > plain.DesiredSize.Width);                // wider only for a longer word

        foreach (var look in new[] { ActionButton.ButtonPreview.None, ActionButton.ButtonPreview.Hover, ActionButton.ButtonPreview.Pressed })
            foreach (string? reason in new string?[] { null, "Not now." })
            {
                var img = Draw(Board("Flee", look, reason), BW, BH);
                Assert.True(NotFelt(img, BW, 0, 0, BW, BH) > BW * (BH - 6), $"{look}/{reason}: the board paints");
            }
    }

    [Fact]
    public void A_disabled_board_has_darker_wood_and_grey_letters_than_an_enabled_one()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var on = Draw(Board("Pass"), BW, BH);
        var off = Draw(Board("Pass", reason: "You have already chosen."), BW, BH);
        // The wood to the left of the letters (the letters of PASS are about 70 wide in the middle).
        double woodOn = Brightness(on, BW, 12, 14, 38, 36), woodOff = Brightness(off, BW, 12, 14, 38, 36);
        output.WriteLine($"wood enabled {woodOn:F0}, disabled {woodOff:F0}");
        Assert.True(woodOn > woodOff * 1.8, "the dark wood of a board that cannot be used");
        Assert.Equal(woodOn, Brightness(Draw(Board("Pass"), BW, BH), BW, 12, 14, 38, 36), 6);        // control: the same board twice is the same

        static bool Yellow(int r, int g, int b) => r > 225 && g > 195 && b < 90;
        int lettersOn = Count(on, BW, 40, 8, 140, 46, Yellow), lettersOff = Count(off, BW, 40, 8, 140, 46, Yellow);
        output.WriteLine($"yellow letter pixels enabled {lettersOn}, disabled {lettersOff}");
        Assert.True(lettersOn > 150, "fat yellow capitals");
        Assert.Equal(0, lettersOff);
        static bool Grey(int r, int g, int b) => Math.Abs(r - 0xa9) < 22 && Math.Abs(g - 0xaf) < 22 && Math.Abs(b - 0xa4) < 22;
        Assert.True(Count(off, BW, 40, 8, 140, 46, Grey) > 100, "and the disabled letters are grey");
        Assert.Equal(0, Count(on, BW, 40, 8, 140, 46, Grey));
    }

    [Fact]
    public void A_board_under_the_mouse_is_brighter_and_a_pressed_one_sits_lower()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var rest = Draw(Board("Draw"), BW, BH);
        var hover = Draw(Board("Draw", ActionButton.ButtonPreview.Hover), BW, BH);
        var down = Draw(Board("Draw", ActionButton.ButtonPreview.Pressed), BW, BH);
        double a = Brightness(rest, BW, 12, 14, 38, 36), b = Brightness(hover, BW, 12, 14, 38, 36);
        output.WriteLine($"wood rest {a:F0}, hover {b:F0}");
        Assert.True(b > a * 1.1);

        // The top line of the board is the dark outline; pressed, the board moves down two pixels and the top line is felt.
        Assert.True(Px(rest, BW, 88, 0).G < 40, "at rest the first row is the dark line");
        Assert.True(IsFelt(down, BW, 88, 0), "pressed, the first row is felt again");
        Assert.True(Px(down, BW, 88, 2).G < 40, "and the dark line is two rows lower");
        Assert.True(Px(hover, BW, 88, 0).G < 40);
    }

    [Fact]
    public void A_board_clicks_with_the_mouse_unless_it_is_off()
    {
        foreach (bool on in new[] { true, false })
        {
            var b = Board("Pass", reason: on ? null : "No.");
            var root = new Canvas { Width = 300, Height = 100 };
            Canvas.SetLeft(b, 10);
            Canvas.SetTop(b, 10);
            root.Children.Add(b);
            var host = new UiHost { Root = root };
            host.Layout(300, 100);
            int clicks = 0;
            b.Click += () => clicks++;
            host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 60, 30));
            Assert.True(b.IsMouseOver);
            host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, 60, 30, Button: MouseButton.Left));
            host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, 60, 30, Button: MouseButton.Left));
            Assert.Equal(on ? 1 : 0, clicks);
            Assert.Equal(on ? null : "No.", b.ToolTip);
        }
    }

    [Fact]
    public void A_menu_board_paints_and_a_dim_choice_is_darker_than_the_picked_one()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        ActionButton Make(bool picked, ActionButton.ButtonPreview look = ActionButton.ButtonPreview.None) =>
            new("Fast") { Picked = picked, Preview = look };
        var probe = Make(true);
        probe.Measure(new Size(1000, 1000));
        int w = (int)probe.DesiredSize.Width + 8, h = (int)probe.DesiredSize.Height + 8;
        Assert.True(w > 60 && h > 30);
        var bright = Draw(Make(true), w, h, 4, 4);
        var dim = Draw(Make(false), w, h, 4, 4);
        var over = Draw(Make(false, ActionButton.ButtonPreview.Hover), w, h, 4, 4);
        Assert.True(NotFelt(bright, w, 0, 0, w, h) > w * h / 2);
        // The wood is red: left of the letters, inside the rim.
        double a = Brightness(bright, w, 12, h / 2 - 3, 20, h / 2 + 3), d = Brightness(dim, w, 12, h / 2 - 3, 20, h / 2 + 3), o = Brightness(over, w, 12, h / 2 - 3, 20, h / 2 + 3);
        output.WriteLine($"menu wood picked {a:F0}, dim {d:F0}, dim under the mouse {o:F0}");
        Assert.True(a > d * 1.5);
        Assert.True(o > d * 1.2);
        // The picked one of a row says so in the yellow of the headings.
        static bool Heading(int r, int g, int b) => r > 235 && Math.Abs(g - 0xd8) < 25 && b < 110;
        Assert.True(Count(bright, w, 0, 0, w, h, Heading) > 40);
        Assert.Equal(0, Count(dim, w, 0, 0, w, h, Heading));
    }

    // ---- NamePlate ----

    private static WizardView Wiz(int team, int pos, string name, string school, int hp, int max, int plain, int power, params string[] schoolPips) =>
        ChromeSheet.Wizard(team, pos, name, school, hp, max, plain, power, false, schoolPips);

    private const int PW = 300, PH = 80;

    [Fact]
    public void A_name_plate_builds_measures_and_paints_for_both_sides()
    {
        foreach (int team in new[] { 0, 1 })
            foreach (bool low in new[] { false, true })
            {
                var plate = ChromeSheet.Plate(Wiz(team, 1, "Aric Emberkin", "fire", low ? 200 : 1493, 1493, 2, 1, "fire"));
                plate.Measure(new Size(PW, 200));
                Assert.Equal(74, plate.DesiredSize.Height, 3);
                Assert.Equal("Aric Emberkin", plate.NameText);
                Assert.Equal(low ? "200/1,493" : "1,493/1,493", plate.HealthText);
                Assert.Equal(4, plate.Pips.Count);
                var img = Draw(plate, PW, PH);
                Assert.True(NotFelt(img, PW, 0, 0, PW, PH) > 6000, $"team {team}, low {low}: the plate paints");
            }
    }

    [Fact]
    public void A_plate_shows_the_name_in_dark_ink_on_the_parchment()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var named = Draw(ChromeSheet.Plate(Wiz(0, 0, "Aric", "fire", 1493, 1493, 0, 0)), PW, PH);
        var blank = Draw(ChromeSheet.Plate(Wiz(0, 0, "Aric", "fire", 1493, 1493, 0, 0), name: ""), PW, PH);
        // Ours stand with the name above the middle of the paper; look at the strip where the name is.
        static bool Ink(int r, int g, int b) => r < 70 && g < 60 && b < 50;
        int a = Count(named, PW, 66, 8, 200, 34, Ink), c = Count(blank, PW, 66, 8, 200, 34, Ink);
        output.WriteLine($"ink pixels with the name {a}, without {c}");
        Assert.True(a > 60, "the name is there in black");
        Assert.True(c < 5, "and not without it");
        // The health is red under it.
        static bool Red(int r, int g, int b) => r > 170 && g < 70 && b < 60;
        Assert.True(Count(named, PW, 66, 30, 200, 52, Red) > 60);
        Assert.Equal(0, Count(Draw(ChromeSheet.Plate(Wiz(0, 0, "Aric", "fire", 1493, 1493, 0, 0)), PW, PH), PW, 66, 8, 200, 30, Red));       // control: no red in the name's strip
    }

    [Fact]
    public void A_plate_lights_up_when_it_is_the_turn_and_when_it_can_be_picked_and_shows_its_pips()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var w = Wiz(1, 0, "Bryn", "ice", 2019, 2019, 0, 0);
        var plain = Draw(ChromeSheet.Plate(w), PW, PH);
        var again = Draw(ChromeSheet.Plate(w), PW, PH);
        Assert.Equal(0, Differ(plain, again));        // control: drawn twice it is the same
        int turn = Differ(plain, Draw(ChromeSheet.Plate(w, acting: true), PW, PH));
        int target = Differ(plain, Draw(ChromeSheet.Plate(w, targetable: true), PW, PH));
        int pick = Differ(plain, Draw(ChromeSheet.Plate(w, picked: true), PW, PH));
        output.WriteLine($"pixels changed: turn {turn}, targetable {target}, picked {pick}");
        Assert.True(turn > 1500 && target > 1500 && pick > 1500);

        var pipped = Draw(ChromeSheet.Plate(Wiz(1, 0, "Bryn", "ice", 2019, 2019, 3, 1, "ice")), PW, PH);
        Assert.True(Differ(plain, pipped) > 300, "pips are drawn");
        // Theirs have the pips on the upper edge of the paper; yours on the lower.
        var theirs = Draw(ChromeSheet.Plate(Wiz(1, 0, "Bryn", "ice", 2019, 2019, 3, 0)), PW, PH);
        var ours = Draw(ChromeSheet.Plate(Wiz(0, 0, "Bryn", "ice", 2019, 2019, 3, 0)), PW, PH);
        static bool Pearl(int r, int g, int b) => r > 235 && g > 230 && b > 200;
        int theirsTop = Count(theirs, PW, 66, 0, 200, 14, Pearl), theirsBottom = Count(theirs, PW, 66, 62, 200, 80, Pearl);
        int oursTop = Count(ours, PW, 66, 0, 200, 14, Pearl), oursBottom = Count(ours, PW, 66, 62, 200, 80, Pearl);
        output.WriteLine($"pearl pixels: theirs top {theirsTop} bottom {theirsBottom}; ours top {oursTop} bottom {oursBottom}");
        Assert.True(theirsTop > 60 && theirsBottom < 5);
        Assert.True(oursBottom > 60 && oursTop < 5);
    }

    [Fact]
    public void A_minion_plate_shows_its_note_in_a_small_brown_board()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var w = Wiz(1, 2, "Gale", "balance", 1853, 1853, 0, 0);
        var noted = Draw(ChromeSheet.Plate(w, note: "2 spells left"), PW, PH);
        var bare = Draw(ChromeSheet.Plate(w), PW, PH);
        static bool Brown(int r, int g, int b) => Math.Abs(r - 0x4a) < 14 && Math.Abs(g - 0x2d) < 14 && Math.Abs(b - 0x16) < 14;
        int withNote = Count(noted, PW, 180, 30, 296, 62, Brown), without = Count(bare, PW, 180, 30, 296, 62, Brown);
        output.WriteLine($"brown pixels with the note {withNote}, without {without}");
        Assert.True(withNote > without + 250, "the note board adds a patch of brown (the torn edge of the paper has a little brown of its own)");
    }

    // ---- PlaceSign ----

    [Fact]
    public void The_eight_places_of_both_sides_have_a_sign_and_a_colour_and_each_one_paints()
    {
        Assert.Equal("sun", PlaceSign.Name(0, 1));
        Assert.Equal("moon", PlaceSign.Name(0, 4));
        Assert.Equal("dagger", PlaceSign.Name(1, 1));
        Assert.Equal("spiral", PlaceSign.Name(1, 4));
        Assert.Equal("heart", PlaceSign.Name(0, 99));      // past the eighth stays at the eighth
        Assert.Equal("sun", PlaceSign.Name(0, -3));        // and before the first at the first
        Assert.Equal(16, PlaceSign.All.Distinct().Count());

        var images = new Dictionary<string, byte[]>();
        foreach (string name in PlaceSign.All)
        {
            var img = Draw(new Painter(dc => PlaceSign.Draw(dc, name, new Point(40, 40), 30, GlTheme.Brush("#ffedb8"), GlTheme.Brush("#6a3c10"))), 80, 80);
            int painted = NotFelt(img, 80, 0, 0, 80, 80);
            output.WriteLine($"{name}: {painted} pixels");
            Assert.True(painted > 250, $"{name} paints");
            Assert.True(painted < 80 * 80 * 0.6, $"{name} stays in its box");
            images[name] = img;
        }
        // Each is its own picture (control: a sign drawn twice is identical).
        var names = images.Keys.ToList();
        for (int i = 0; i < names.Count; i++)
            for (int j = i + 1; j < names.Count; j++)
                Assert.True(Differ(images[names[i]], images[names[j]]) > 100, $"{names[i]} and {names[j]} differ");
        var twice = Draw(new Painter(dc => PlaceSign.Draw(dc, "key", new Point(40, 40), 30, GlTheme.Brush("#ffedb8"), GlTheme.Brush("#6a3c10"))), 80, 80);
        Assert.Equal(0, Differ(twice, images["key"]));
    }

    [Fact]
    public void A_sign_is_drawn_in_its_fill_and_its_lines_in_the_other_colour_and_flatter_on_the_floor()
    {
        static bool Cream(int r, int g, int b) => r > 235 && g > 220 && b > 150;
        static bool Brown(int r, int g, int b) => Math.Abs(r - 0x6a) < 25 && Math.Abs(g - 0x3c) < 25 && Math.Abs(b - 0x10) < 25;
        var key = Draw(new Painter(dc => PlaceSign.Draw(dc, "ruby", new Point(40, 40), 30, GlTheme.Brush("#ffedb8"), GlTheme.Brush("#6a3c10"))), 80, 80);
        Assert.True(Count(key, 80, 0, 0, 80, 80, Cream) > 600, "the gem is in the fill colour");
        Assert.True(Count(key, 80, 0, 0, 80, 80, Brown) > 60, "with its facets in the other");
        var flat = Draw(new Painter(dc => PlaceSign.Draw(dc, "ruby", new Point(40, 40), 30, GlTheme.Brush("#ffedb8"), GlTheme.Brush("#6a3c10"), 0.5)), 80, 80);
        int Rows(byte[] img) { int n = 0; for (int y = 0; y < 80; y++) if (NotFelt(img, 80, 0, y, 80, y + 1) > 0) n++; return n; }
        output.WriteLine($"rows: upright {Rows(key)}, flat {Rows(flat)}");
        Assert.True(Rows(flat) < Rows(key) * 0.65);
    }

    // ---- HealthBall ----

    private const int BallW = 400, BallH = 408;       // the ball at twice its size, so a hair-thin crack is more than a pixel

    private static byte[] BallAt(int hp, int max = 1493, int plain = 0, int power = 0)
    {
        var ball = ChromeSheet.Ball(ChromeSheet.Wizard(0, 0, "Aric", "fire", hp, max, plain, power, true));
        ball.Width = BallW;
        ball.Height = BallH;
        return Draw(ball, BallW, BallH);
    }

    [Fact]
    public void A_health_ball_builds_and_paints_at_every_level_and_keeps_its_pips()
    {
        foreach (int hp in new[] { 1493, 1000, 700, 400, 300, 5, 0 })
        {
            var img = BallAt(hp, plain: 2, power: 1);
            Assert.True(NotFelt(img, BallW, 0, 0, BallW, BallH) > 40000, $"{hp}: the ball paints");
        }
        var ball = new HealthBall();
        ball.Measure(new Size(1000, 1000));
        Assert.Equal(HealthBall.FrameWidth, ball.DesiredSize.Width);
        Assert.Equal(HealthBall.FrameHeight, ball.DesiredSize.Height);
        ball.Show(ChromeSheet.Wizard(0, 0, "Aric", "fire", 1493, 1493, 2, 1, true, "fire"), atOnce: true);
        Assert.Equal(4, ball.Pips.Count);
        Assert.Contains("1493 of 1493", (string)ball.ToolTip!);
        Assert.Equal(new Point(100, 106 - 88), HealthBall.PipPlace(3, false), new PointComparer());       // the middle one of seven is straight over the top
    }

    private sealed class PointComparer : IEqualityComparer<Point>
    {
        public bool Equals(Point a, Point b) => Math.Abs(a.X - b.X) < 1e-9 && Math.Abs(a.Y - b.Y) < 1e-9;
        public int GetHashCode(Point p) => p.GetHashCode();
    }

    [Fact]
    public void The_ball_is_red_as_far_as_the_health_goes_and_shows_its_number_in_yellow()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        static bool Red(int r, int g, int b) => r > 150 && g < 110 && b < 100 && r - g > 80;
        var full = BallAt(1493);
        var half = BallAt(750);
        var gone = BallAt(0);
        // The part of the glass low on the left: red when full, still red at half (the level is at the middle), dark when empty.
        int Low(byte[] img) => Count(img, BallW, 124, 280, 144, 300, Red);
        int High(byte[] img) => Count(img, BallW, 100, 160, 180, 180, Red);
        output.WriteLine($"red low: full {Low(full)}, half {Low(half)}, empty {Low(gone)}; red high: full {High(full)}, half {High(half)}");
        Assert.True(Low(full) > 300 && Low(half) > 300, "the liquid is at the bottom");
        Assert.True(Low(gone) < 20, "control: an empty ball has none");
        Assert.True(High(full) > 150, "a full ball is red to the top");
        Assert.True(High(half) < 20, "control: a half full one is not");
        static bool Number(int r, int g, int b) => r > 235 && g > 205 && b < 110;
        Assert.True(Count(full, BallW, 100, 190, 300, 240, Number) > 150, "the number is yellow on the glass");
    }

    [Fact]
    public void Below_a_quarter_of_the_health_the_glass_shows_cracks_and_a_fuller_ball_does_not()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        // The second crack (42,128 to 78,133 and up to 60,112 in the frame) runs where nothing else of the ball is white.
        static bool White(int r, int g, int b) => r > 200 && g > 200 && b > 200;
        int Crack(byte[] img) => Count(img, BallW, 80, 224, 140, 272, White);
        int cracked = Crack(BallAt(300)), justAbove = Crack(BallAt(450)), full = Crack(BallAt(1493)), empty = Crack(BallAt(0));
        output.WriteLine($"white pixels where the crack is: 20% {cracked}, 30% {justAbove}, 100% {full}, empty {empty}");
        Assert.True(cracked >= 4, "a cracked ball shows the crack");
        Assert.Equal(0, justAbove);
        Assert.Equal(0, full);
        Assert.True(empty >= 4, "an empty one is cracked too");
        // And the crack is dark beside its light line: more dark pixels than at 30 percent.
        static bool Dark(int r, int g, int b) => r < 60 && g < 20 && b < 30;
        Assert.True(Count(BallAt(300), BallW, 80, 224, 140, 272, Dark) > Count(BallAt(450), BallW, 80, 224, 140, 272, Dark));
    }

    [Fact]
    public void The_ball_cracks_with_a_sound_signal_only_when_a_blow_takes_it_below_the_quarter()
    {
        var ball = new HealthBall();
        int cracks = 0;
        ball.Cracked += () => cracks++;
        ball.Show(ChromeSheet.Wizard(0, 0, "Aric", "fire", 1493, 1493, 0, 0, true), atOnce: true);
        ball.Show(ChromeSheet.Wizard(0, 0, "Aric", "fire", 800, 1493, 0, 0, true), atOnce: false);
        Assert.Equal(0, cracks);                    // hurt but not cracked
        ball.Show(ChromeSheet.Wizard(0, 0, "Aric", "fire", 300, 1493, 0, 0, true), atOnce: false);
        Assert.Equal(1, cracks);
        ball.Show(ChromeSheet.Wizard(0, 0, "Aric", "fire", 200, 1493, 0, 0, true), atOnce: false);
        Assert.Equal(1, cracks);                    // already cracked
        var quiet = new HealthBall();
        int heard = 0;
        quiet.Cracked += () => heard++;
        quiet.Show(ChromeSheet.Wizard(0, 0, "Aric", "fire", 1493, 1493, 0, 0, true), atOnce: true);
        quiet.Show(ChromeSheet.Wizard(0, 0, "Aric", "fire", 100, 1493, 0, 0, true), atOnce: true);
        Assert.Equal(0, heard);                     // shown at once: no noise
    }

    // ---- TurnClock ----

    [Fact]
    public void The_turn_clock_says_what_it_is_told_and_hides_when_it_has_nothing()
    {
        var clock = new TurnClock();
        clock.Show("Your turn", 23, 30);
        Assert.Equal("Your turn", clock.Words);
        Assert.Equal(23, clock.SecondsLeft);
        Assert.Equal(Visibility.Visible, clock.Visibility);
        clock.Measure(new Size(1000, 1000));
        Assert.Equal(70, clock.DesiredSize.Height, 3);
        clock.Show("", 0, 0);
        Assert.Equal(Visibility.Collapsed, clock.Visibility);
        clock.Show("", 5, 30);
        Assert.Equal(Visibility.Visible, clock.Visibility);      // a dial alone shows

        var stacked = new TurnClock { Stacked = true };
        stacked.Show("Your turn", 23, 30);
        stacked.Measure(new Size(1000, 1000));
        Assert.True(stacked.DesiredSize.Width > 60 && stacked.DesiredSize.Height > 100);
        var bigger = new TurnClock { Stacked = true, Scale = 2 };
        bigger.Show("Your turn", 23, 30);
        bigger.Measure(new Size(1000, 1000));
        Assert.Equal(stacked.DesiredSize.Width * 2, bigger.DesiredSize.Width, 3);
    }

    private static TurnClock Clock(string words, int left, int total, bool stacked = false)
    {
        var c = new TurnClock { Stacked = stacked };
        c.Show(words, left, total);
        if (!stacked) { c.Width = 700; c.Height = 70; }
        return c;
    }

    [Fact]
    public void The_clock_has_gold_words_a_dial_that_runs_out_and_goes_red_in_the_last_ten_seconds()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        static bool Gold(int r, int g, int b) => r > 220 && g > 170 && b < 130;
        static bool Hurry(int r, int g, int b) => Math.Abs(r - 0xff) < 12 && Math.Abs(g - 0x6a) < 25 && Math.Abs(b - 0x4a) < 25;
        static bool Heading(int r, int g, int b) => Math.Abs(r - 0xff) < 12 && Math.Abs(g - 0xd8) < 20 && Math.Abs(b - 0x4a) < 35;

        var calm = Draw(Clock("Your turn", 23, 30), 700, 70);
        var rush = Draw(Clock("Your turn", 7, 30), 700, 70);
        Assert.True(NotFelt(calm, 700, 0, 0, 700, 70) > 4000, "the clock paints");
        // The dial is at the left of the content; the words are right of it. Content ends 46 left of the middle.
        Assert.True(Count(calm, 700, 0, 0, 700, 70, Gold) > 300, "gold words");
        int calmRing = Count(calm, 700, 0, 0, 700, 70, Heading), rushRing = Count(rush, 700, 0, 0, 700, 70, Heading);
        int calmRed = Count(calm, 700, 0, 0, 700, 70, Hurry), rushRed = Count(rush, 700, 0, 0, 700, 70, Hurry);
        output.WriteLine($"yellow ring pixels: 23s {calmRing}, 7s {rushRing}; red ring pixels: 23s {calmRed}, 7s {rushRed}");
        Assert.True(rushRed > 80 && calmRed < 20, "red at 7 seconds and not at 23");
        Assert.True(calmRing > rushRing, "calm is the yellow ring, hurry is the red one");

        // The ring is the part of the time that is left (control: the same clock with less left has less of it).
        var many = Count(Draw(Clock("", 60, 100, stacked: true), 100, 100), 100, 0, 0, 100, 100, Heading);
        var few = Count(Draw(Clock("", 20, 100, stacked: true), 100, 100), 100, 0, 0, 100, 100, Heading);
        output.WriteLine($"ring pixels with 60 of 100 left {many}, with 20 of 100 {few}");
        Assert.True(many > few * 1.8 && few > 20);
    }

    [Fact]
    public void A_stacked_clock_puts_the_dial_over_the_words_and_a_clock_with_words_only_has_no_dial()
    {
        var both = Clock("Your turn", 23, 30, stacked: true);
        both.Measure(new Size(1000, 1000));
        int w = (int)both.DesiredSize.Width + 4, h = (int)both.DesiredSize.Height + 4;
        var img = Draw(both, w, h);
        static bool Gold(int r, int g, int b) => r > 220 && g > 170 && b < 130;
        int upper = NotFelt(img, w, 0, 0, w, 68), lower = Count(img, w, 0, 70, w, h, Gold);
        Assert.True(upper > 3000, "the dial is on top");
        Assert.True(lower > 200, "the gold words are under it");
        var words = Clock("Their turn", 0, 0, stacked: true);
        words.Measure(new Size(1000, 1000));
        Assert.True(words.DesiredSize.Height < both.DesiredSize.Height - 50);
    }

    // ---- the sheet ----

    [Fact]
    public void The_sheet_builds_renders_and_is_written_as_a_picture()
    {
        string folder = Environment.GetEnvironmentVariable("CHROME_SHEET_DIR") is { Length: > 0 } given ? given : Path.Combine(Path.GetTempPath(), "chrome-sheet-test-" + Environment.ProcessId);
        try
        {
            Assert.Equal(0, ChromeSheet.Run(folder));
            string path = Path.Combine(folder, "chrome-sheet.png");
            Assert.True(File.Exists(path));
            var png = File.ReadAllBytes(path);
            Assert.True(png.Length > 50_000, $"a full picture, not a blank one ({png.Length} bytes)");
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 }, png[..4]);
            var img = ChromeSheet.Render(ChromeSheet.Build(), ChromeSheet.SheetWidth, ChromeSheet.SheetHeight);
            int w = ChromeSheet.SheetWidth;
            Assert.True(NotFelt(img, w, 20, 62, 20 + 176, 112) > 8000, "a board is on the sheet");
            Assert.True(NotFelt(img, w, 20, 422, 220, 626) > 20000, "a ball is on the sheet");
            Assert.True(NotFelt(img, w, 20, 656, 90, 726) > 1500, "a sign is on the sheet");
        }
        finally
        {
            if (Environment.GetEnvironmentVariable("CHROME_SHEET_DIR") is not { Length: > 0 } && Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
