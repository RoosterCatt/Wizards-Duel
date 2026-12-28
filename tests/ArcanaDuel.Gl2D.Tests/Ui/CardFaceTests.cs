using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// The card face of the GL game (CardControl, the materials, SignText, PipOrb, the sheet): sizes and layout, the real cards of the starter pack built and
/// drawn off screen through GL, and pixel checks that fail when a part of the face breaks - each one has a control that has to come out the other way.
/// </summary>
public class CardFaceTests
{
    private readonly ITestOutputHelper output;
    public CardFaceTests(ITestOutputHelper output) => this.output = output;

    private static IReadOnlyList<Spell> Spells => SampleContent.StarterPack.Spells;

    private static Spell Fire() => Spells.First(s => s.SchoolId == "fire" && s.Effects.Count > 0 && s.PipCost >= 3);

    private static CardFace Face(Spell spell, bool treasure = false, bool canPay = true) =>
        DisplayModels.Face(new CardView(1, spell, treasure, canPay), WizardLevels.Default);

    private static CardControl Card(CardFace face, bool selected = false)
    {
        var card = new CardControl();
        card.Update(face, selected);
        return card;
    }

    /// <summary>Lay an element out at the top left of a w x h picture and draw it through GL; straight RGBA, top row first.</summary>
    private static byte[] Draw(Element root, int w, int h)
    {
        var host = new UiHost { Root = root };
        host.Layout(w, h);
        return Draw2DSurface.RenderRgba(w, h, canvas =>
        {
            canvas.Clear(Color.Parse("#143a3a").ToColorF());
            host.Render(canvas);
        });
    }

    private const int W = 200, H = 290;

    private static byte[] DrawCard(CardFace face, bool selected = false) => Draw(Card(face, selected), W, H);

    private static (double R, double G, double B) Mean(byte[] img, int w, int x0, int y0, int x1, int y1)
    {
        double r = 0, g = 0, b = 0;
        int n = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                int i = (y * w + x) * 4;
                r += img[i]; g += img[i + 1]; b += img[i + 2];
                n++;
            }
        return (r / n, g / n, b / n);
    }

    private static double Luma((double R, double G, double B) c) => 0.30 * c.R + 0.59 * c.G + 0.11 * c.B;

    private static bool Near((double R, double G, double B) c, string hex, double tolerance)
    {
        var want = Color.Parse(hex);
        return Math.Abs(c.R - want.R) <= tolerance && Math.Abs(c.G - want.G) <= tolerance && Math.Abs(c.B - want.B) <= tolerance;
    }

    // ---- layout ----

    [Fact]
    public void A_card_measures_and_arranges_to_176_by_264()
    {
        var card = Card(Face(Fire()));
        card.Measure(new Size(1000, 1000));
        Assert.Equal(176, card.DesiredSize.Width);
        Assert.Equal(264, card.DesiredSize.Height);
        Assert.Equal(CardControl.CardWidth, card.DesiredSize.Width);
        card.Arrange(new Rect(10, 20, 500, 500));
        Assert.Equal(new Rect(10, 20, 176, 264), card.RenderBounds);
    }

    [Fact]
    public void The_empty_slot_is_a_card_sized_outline()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var slot = CardControl.EmptySlot();
        slot.Measure(new Size(1000, 1000));
        Assert.Equal(new Size(176, 264), slot.DesiredSize);
        Assert.Equal(4, slot.BorderThickness.Left);
        Assert.Equal(9, slot.CornerRadius.Max);
        Assert.Equal(Color.Parse("#3b7173"), ((SolidColorBrush)slot.BorderBrush!).Color);
    }

    [Fact]
    public void The_pieces_of_a_card_land_where_the_wpf_card_puts_them()
    {
        var card = Card(Face(Fire()));
        var host = new UiHost { Root = card };
        host.Layout(W, H);
        var b = card.RenderBounds;
        // The cost triangle stands over the picture's top left corner, the accuracy disc over its bottom left, the kind sign at its bottom right.
        Assert.True(card.Cost.RenderBounds.Left < b.Left + 12 && card.Cost.RenderBounds.Top < b.Top + 40);
        Assert.True(card.Accuracy.RenderBounds.Left < card.Cost.RenderBounds.Left + 12);
        Assert.True(card.Accuracy.RenderBounds.Top > card.Cost.RenderBounds.Bottom);
        Assert.True(card.KindSign.RenderBounds.Right > card.School.RenderBounds.Right - 8);
        Assert.True(card.KindSign.RenderBounds.Top > card.School.RenderBounds.Bottom);
        Assert.Equal(46, card.Cost.RenderBounds.Width);
        Assert.Equal(35, card.School.RenderBounds.Width);
        // The words come under the picture and inside the card.
        Assert.True(card.Lines.All(l => l.RenderBounds.Top > card.Picture.RenderBounds.Bottom - 8 && l.RenderBounds.Bottom <= b.Bottom - 4));
    }

    [Fact]
    public void The_words_of_a_busy_card_grow_the_words_and_shrink_the_picture()
    {
        // A fusion with four lines of text: the letters step down and the picture gets small, but nothing leaves the card.
        var busy = Spells.Where(s => !s.ItemOnly).TakeLast(12).First(s => s.Name == "Gorilla Lost the Crown");
        var card = Card(Face(busy));
        var plain = Card(Face(Fire()));
        var host = new UiHost { Root = card };
        host.Layout(W, H);
        var other = new UiHost { Root = plain };
        other.Layout(W, H);
        Assert.True(card.Lines.Count() >= 3);
        Assert.True(card.Lines.First().FontSize < plain.Lines.First().FontSize, "busy words use smaller letters");
        Assert.True(card.Picture.RenderBounds.Height < plain.Picture.RenderBounds.Height, "and a smaller picture");
        Assert.True(card.Picture.RenderBounds.Height > 0);
        Assert.True(card.NeededHeight() <= CardControl.CardHeight);
    }

    [Fact]
    public void Title_sizes_step_down_for_long_names()
    {
        double shortName = CardControl.TitleFontSize("Fire Cat");
        double longName = CardControl.TitleFontSize("Nesting Dolls Are Watching");
        Assert.Equal(16.5, shortName);
        Assert.InRange(longName, 12, 13.5);
        Assert.True(longName < shortName);
    }

    [Fact]
    public void A_card_says_what_it_is_in_its_properties()
    {
        var treasure = Card(Face(Spells.First(s => s.SchoolId == "life"), treasure: true));
        Assert.True(treasure.IsTreasureFrame);
        Assert.Equal("Treasure", treasure.Banner);
        if (!Seen.New) Assert.IsType<LinearGradientBrush>(treasure.BorderBrush);          // the new look paints its edges

        var picked = Card(Face(Fire()), selected: true);
        Assert.True(picked.Selected);
        if (!Seen.New) Assert.Equal(Color.Parse("#fff07a"), ((SolidColorBrush)picked.BorderBrush!).Color);

        var poor = Card(Face(Fire(), canPay: false));
        Assert.Equal(CardControl.CannotPay, "#ff5a45");
        Assert.Equal(Color.Parse(CardControl.CannotPay), poor.Cost.NumberColour);
        Assert.Equal(Color.Parse(CardStuff.Number), Card(Face(Fire())).Cost.NumberColour);
        Assert.Equal("75%", Card(Face(Fire())).Accuracy.Number);
    }

    [Fact]
    public void A_click_picks_and_a_right_click_discards()
    {
        var card = Card(Face(Fire()));
        var host = new UiHost { Root = card };
        host.Layout(W, H);
        int picked = -1, discarded = -1;
        card.Picked += id => picked = id;
        card.DiscardRequested += id => discarded = id;
        host.Dispatch(new ArcanaDuel.Render.Windowing.WindowEvent(ArcanaDuel.Render.Windowing.WindowEventKind.MouseDown, 80, 100, Button: ArcanaDuel.Render.Windowing.MouseButton.Left));
        host.Dispatch(new ArcanaDuel.Render.Windowing.WindowEvent(ArcanaDuel.Render.Windowing.WindowEventKind.MouseDown, 80, 100, Button: ArcanaDuel.Render.Windowing.MouseButton.Right));
        Assert.Equal(1, picked);
        Assert.Equal(1, discarded);
    }

    /// <summary>The twin of the WPF test: a card that can not be cast for want of mana says so on itself (playtest of 0.8.4.4).</summary>
    [Fact]
    public void A_card_that_lacks_only_mana_says_so_on_the_card()
    {
        static bool Says(Element e) => e.Visibility == Visibility.Visible && (e is TextBlock { Text: var t } && t == WhyNot.NotEnoughMana || e.VisualChildren.Any(Says));
        var spell = Fire();
        var short_ = DisplayModels.Face(new CardView(1, spell, false, false) { TooLittleMana = true }, WizardLevels.Default);
        var card = Card(short_);
        Assert.True(Says(card));
        var img = DrawCard(short_);
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder)
            ArcanaDuel.Render.Png.PngWriter.WriteFile(System.IO.Path.Combine(folder, "gl-card-no-mana.png"), img, W, H);
        // CONTROLS: pips missing, a card that can be cast and a card that is only for fusing say nothing of mana; a card loses the words again.
        Assert.False(Says(Card(Face(spell, canPay: false))));
        Assert.False(Says(Card(Face(spell))));
        Assert.False(Says(Card(DisplayModels.Face(new CardView(1, spell, false, false) { TooLittleMana = true, OnlyForFusing = true }, WizardLevels.Default))));
        card.Update(Face(spell), false);
        Assert.False(Says(card));
    }

    // ---- words with signs ----

    [Fact]
    public void Sign_text_breaks_only_at_spaces_and_keeps_a_sign_with_its_number()
    {
        Assert.Equal(new[] { "(3", "{round}", ")" }, SignText.Parts("(3{round})"));
        var line = new SignText { Text = "{enemies}: 990 {life}{damage} or {heal}", FontSize = 16 };
        Assert.Equal(1, line.LineCount(1000));
        double wide = line.WidestLine(1000);
        Assert.True(line.LineCount(wide * 0.6) >= 2);
        Assert.True(line.HeightIn(wide * 0.6) > line.HeightIn(1000));
        // The smallest piece never splits: a number and the sign after it stay on one line.
        Assert.True(line.WidestLine(wide * 0.6) <= wide);
    }

    [Fact]
    public void Letters_are_cut_as_outlines_and_wrap_in_two_lines()
    {
        var one = CardLetters.Lay("Cinder Strike", 16, 0, 1);
        Assert.Equal(1, one.LineCount);
        Assert.True(one.Width > 60 && one.Width < 160);
        Assert.False(one.Letters.Path.IsEmpty);
        var two = CardLetters.Lay("Nesting Dolls Are Watching", 13, 158, 2);
        Assert.Equal(2, two.LineCount);
        Assert.True(two.Width <= 158.01);
        var cut = CardLetters.Lay("Nesting Dolls Are Watching Over All Of You", 13, 158, 2);
        Assert.Equal(2, cut.LineCount);
        Assert.True(CardLetters.Lay("A", 20, 0, 1).Width < CardLetters.Lay("W", 20, 0, 1).Width);
    }

    // ---- materials ----

    [Fact]
    public void The_painted_frame_is_made_once_and_is_the_colour_with_streaks()
    {
        var a = CardStuff.Painted("#c8402a");
        Assert.Same(a, CardStuff.Painted("#c8402a"));
        Assert.Equal((336, 512), (a.PixelWidth, a.PixelHeight));
        var mean = (R: 0.0, G: 0.0, B: 0.0);
        int n = 0;
        for (int y = 0; y < a.PixelHeight; y += 4)
            for (int x = 0; x < a.PixelWidth; x += 4)
            {
                var p = a.PixelAt(x, y);
                mean = (mean.R + p.R, mean.G + p.G, mean.B + p.B);
                n++;
            }
        mean = (mean.R / n, mean.G / n, mean.B / n);
        Assert.True(Near(mean, "#c8402a", 14), $"mean {mean}");
        // Streaks: it is not one flat colour.
        var seen = new HashSet<Color>();
        for (int x = 0; x < a.PixelWidth; x++) seen.Add(a.PixelAt(x, 200));
        Assert.True(seen.Count > 5);
    }

    [Fact]
    public void A_card_of_two_colours_has_each_colour_on_its_side_of_the_line()
    {
        var two = CardStuff.PaintedTwo("#c8402a", "#2a64c8");
        var topLeft = two.PixelAt(40, 60);          // above the line
        var bottomRight = two.PixelAt(300, 480);     // below it
        Assert.True(topLeft.R > topLeft.B + 40, $"top left {topLeft}");
        Assert.True(bottomRight.B > bottomRight.R + 40, $"bottom right {bottomRight}");
    }

    // ---- pixels ----

    [Fact]
    public void The_frame_shows_the_colour_of_the_school_and_the_parchment_is_lighter()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var face = Face(Fire());
        byte[] img = DrawCard(face);
        var frame = Mean(img, W, 5, 90, 8, 112);
        var parchment = Mean(img, W, 12, 232, 24, 244);
        output.WriteLine($"fire {face.ColourHex}: frame {frame}, parchment {parchment}");
        Assert.True(Near(frame, face.ColourHex, 38), "the frame beside the picture is the school colour");
        Assert.True(Luma(parchment) > Luma(frame) + 45, "the parchment is lighter than the frame");
        Assert.True(Near(parchment, "#e0cfa4", 38), "and is parchment coloured");

        // Controls: another school gives another frame; a card that was never given a face has no frame there; the check is not satisfied by any card.
        var ice = Face(Spells.First(s => s.SchoolId == "ice"));
        var iceFrame = Mean(DrawCard(ice), W, 5, 90, 8, 112);
        Assert.True(Near(iceFrame, ice.ColourHex, 38));
        Assert.False(Near(iceFrame, face.ColourHex, 38), "ice is not fire red");
        Assert.True(iceFrame.B > iceFrame.R + 30 && frame.R > frame.B + 30);
        var blank = Mean(Draw(new CardControl(), W, H), W, 5, 90, 8, 112);
        Assert.False(Near(blank, face.ColourHex, 38), "a card with no face has no fire frame");
        Assert.True(Near(blank, "#143a3a", 8) || Luma(blank) < 80, $"blank {blank}");
    }

    [Fact]
    public void A_card_that_cannot_be_paid_for_has_less_colour()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var pay = Mean(DrawCard(Face(Fire())), W, 5, 90, 8, 112);
        var poor = Mean(DrawCard(Face(Fire(), canPay: false)), W, 5, 90, 8, 112);
        static double Spread((double R, double G, double B) c) => Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));
        output.WriteLine($"pay {pay} spread {Spread(pay):F0}; poor {poor} spread {Spread(poor):F0}");
        Assert.True(Spread(poor) < Spread(pay) * 0.6);
    }

    [Fact]
    public void A_treasure_card_has_a_gold_border_that_runs_from_dark_to_light()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var treasure = DrawCard(Face(Spells.First(s => s.SchoolId == "life"), treasure: true));
        var plain = DrawCard(Face(Spells.First(s => s.SchoolId == "life")));
        // Eight spots on the border (it is 4 px wide). Not under the bar of the level box (x 52 to 124): it stands out over the bottom edge.
        var spots = new[] { (60, 1), (88, 1), (120, 1), (1, 90), (1, 110), (24, 262), (140, 262), (40, 262) };
        double Range(byte[] img)
        {
            var l = spots.Select(p => Luma(Mean(img, W, p.Item1, p.Item2, p.Item1 + 2, p.Item2 + 2))).ToList();
            return l.Max() - l.Min();
        }
        double gold = Range(treasure), flat = Range(plain);
        output.WriteLine($"border luma range: treasure {gold:F0}, plain {flat:F0}");
        Assert.True(gold > 60, "the gold runs from dark to bright");
        Assert.True(flat < 12, "an ordinary card's border is one colour");
        // Gold: red above green above blue at the bright end.
        var bright = spots.Select(p => Mean(treasure, W, p.Item1, p.Item2, p.Item1 + 2, p.Item2 + 2)).OrderByDescending(Luma).First();
        Assert.True(bright.R > bright.B + 40 && bright.G > bright.B + 20, $"bright {bright}");
    }

    [Fact]
    public void The_picture_and_the_signs_are_drawn_over_the_swirl()
    {
        byte[] img = DrawCard(Face(Fire()));
        // The picture area, the cost triangle and the accuracy disc are not plain swirl parchment.
        double Spread(int x0, int y0, int x1, int y1)
        {
            var l = new List<double>();
            for (int y = y0; y < y1; y += 2)
                for (int x = x0; x < x1; x += 2) l.Add(Luma(Mean(img, W, x, y, x + 1, y + 1)));
            return l.Max() - l.Min();
        }
        Assert.True(Spread(60, 60, 140, 130) > 100, "the doodle has dark lines on light paper");
        Assert.True(Spread(8, 36, 40, 66) > 50, "the cost triangle has stone, dark edge and yellow number");
    }

    [Fact]
    public void A_pip_orb_is_brighter_at_its_highlight_than_at_its_edge()
    {
        const int size = 80;
        Point at = new(40, 40);
        const double r = 20;
        byte[] Pip(PipMark pip) => Draw2DSurface.RenderRgba(size, size, canvas =>
        {
            canvas.Clear(Color.Parse("#143a3a").ToColorF());
            PipOrb.Draw(new DrawingContext(canvas, UiFonts.Lato(), new DrawResources()), at, r, pip);
        });
        var white = Pip(new PipMark(false));
        var spot = Mean(white, size, 32, 30, 35, 33);          // up and to the left of the middle
        var edge = Mean(white, size, 48, 48, 51, 51);          // down and to the right, inside the rim line
        var line = Mean(white, size, 53, 53, 54, 54);          // on the dark line round the pearl (radius 0.92 r, 2.6 px wide)
        output.WriteLine($"white pearl: highlight {Luma(spot):F0}, edge {Luma(edge):F0}");
        Assert.True(Luma(spot) > Luma(edge) + 8, "light spot over a shaded rim");
        Assert.True(Luma(spot) > 245, "the highlight is nearly white");
        Assert.True(Luma(line) < 150, $"the dark line round the pearl, {Luma(line):F0}");

        // Controls: the power pip is yellow, a school pip has its school's colour, and none of them is the felt behind it.
        var power = Pip(new PipMark(true));
        var yellow = Mean(power, size, 38, 38, 42, 42);
        Assert.True(yellow.R > yellow.B + 80 && yellow.G > yellow.B + 60, $"power pip {yellow}");
        var fire = Pip(new PipMark(false, "fire"));
        var red = Mean(fire, size, 49, 50, 52, 53);
        Assert.True(red.R > red.B + 40, $"fire pip {red}");
        var felt = Mean(white, size, 1, 1, 4, 4);
        Assert.True(Near(felt, "#143a3a", 3));
        Assert.False(Near(spot, "#143a3a", 60));
    }

    // ---- the sheet ----

    [Fact]
    public void A_sheet_of_a_few_cards_builds_lays_out_and_draws()
    {
        var (rgba, w, h) = CardSheet.Render(newest: 6);
        Assert.Equal(CardSheet.SheetWidth, w);
        Assert.Equal(1552, w);
        Assert.Equal(w * h * 4, rgba.Length);
        Assert.True(h > 800);
        // The felt behind the cards, and not only felt: the picture has cards in it.
        Assert.True(Near(Mean(rgba, w, 2, 2, 6, 6), "#143a3a", 3));
        var colours = new HashSet<(byte, byte, byte)>();
        for (int y = 120; y < 380; y += 5)
            for (int x = 24; x < 24 + 176; x += 5) colours.Add((rgba[(y * w + x) * 4], rgba[(y * w + x) * 4 + 1], rgba[(y * w + x) * 4 + 2]));
        Assert.True(colours.Count > 30, $"{colours.Count} colours in the first card");
    }

    [Fact]
    public void Run_writes_the_png()
    {
        string folder = Path.Combine(Path.GetTempPath(), "gl-card-sheet-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(0, CardSheet.Run(folder, 3));
            string file = Path.Combine(folder, "card-sheet.png");
            Assert.True(File.Exists(file));
            var png = ArcanaDuel.Render.Png.PngReader.Decode(File.ReadAllBytes(file));
            Assert.Equal(1552, png.Width);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
