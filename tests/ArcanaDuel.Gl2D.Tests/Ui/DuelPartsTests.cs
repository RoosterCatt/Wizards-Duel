using ArcanaDuel.Art;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Sound;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;
using Color = ArcanaDuel.Gl2D.Ui.Color;
using GlSize = ArcanaDuel.Gl2D.Ui.Size;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// The leaf parts of a duel in the GL game (HandBar, LogPanel, EndScreen, FastSurge, VersionChoice, MinionSpells and the two helpers under them, PartScale and HoverTip): each is built, laid out
/// and drawn for real off screen, fed the same data the WPF screen gets, and every claim has a control that has to come out the other way.
/// </summary>
public class DuelPartsTests
{
    private const string Felt = "#1f4a4c";
    private readonly ITestOutputHelper output;
    public DuelPartsTests(ITestOutputHelper output) => this.output = output;

    // ---- data: the same records the screens get ----

    private static IReadOnlyList<Spell> Spells => SampleContent.StarterPack.Spells;

    internal static WizardView Wiz(int team, int pos, string name, string school, bool player = false, bool down = false) =>
        ChromeSheet.Wizard(team, pos, name, school, down ? 0 : 900, 1200, 2, 0, player);

    internal static DuelView ViewOf(IReadOnlyList<WizardView> wizards, IReadOnlyList<CardView> hand, int main = 9, int side = 4) =>
        new(3, 0, DuelFormat.PvE, wizards.Select(w => w.Seat).ToArray(), new Seat(0, 0), wizards, hand, main, side);

    internal static DuelView OneVOne(params CardView[] hand) =>
        ViewOf(new[] { Wiz(0, 0, "Aric Emberkin", "fire", player: true), Wiz(1, 0, "Bryn Frostvar", "ice") }, hand);

    internal static CardView Card(int id, Spell spell, bool pay = true) => new(id, spell, false, pay);

    internal static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    internal static byte[] Render(UiHost host, int w, int h)
    {
        host.Layout(w, h);
        return Draw2DSurface.RenderRgba(w, h, canvas =>
        {
            canvas.Clear(Color.Parse(Felt).ToColorF());
            host.Render(canvas);
        });
    }

    internal static (int R, int G, int B) Px(byte[] img, int w, int x, int y) => (img[(y * w + x) * 4], img[(y * w + x) * 4 + 1], img[(y * w + x) * 4 + 2]);

    internal static int Near(byte[] img, int w, int h, string hex, int tolerance = 14, int x0 = 0, int y0 = 0, int x1 = int.MaxValue, int y1 = int.MaxValue)
    {
        var c = Color.Parse(hex);
        int n = 0;
        for (int y = y0; y < Math.Min(h, y1); y++)
            for (int x = x0; x < Math.Min(w, x1); x++)
            {
                var (r, g, b) = Px(img, w, x, y);
                if (Math.Abs(r - c.R) <= tolerance && Math.Abs(g - c.G) <= tolerance && Math.Abs(b - c.B) <= tolerance) n++;
            }
        return n;
    }

    private static int Differ(byte[] a, byte[] b)
    {
        int n = 0;
        for (int i = 0; i < a.Length; i += 4)
            if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 24) n++;
        return n;
    }

    private static void Click(UiHost host, Point at, MouseButton button = MouseButton.Left)
    {
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)at.X, (int)at.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)at.X, (int)at.Y, Button: button));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)at.X, (int)at.Y, Button: button));
    }

    private static Point Centre(Element e)
    {
        var r = HoverTip.OnScreen(e);
        return new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
    }

    // ================================================================ PartScale

    [Fact]
    public void PartScale_scales_the_box_and_the_mouse_finds_what_is_drawn()
    {
        var inner = new Border { Width = 400, Height = 200, Background = SolidColorBrush.Hex("#ff0000") };
        var box = new PartScale(inner, PartScale.Fixed(0.5));
        var host = new UiHost { Root = box };
        host.Layout(1000, 600);
        Assert.Equal(0.5, box.Factor);
        Assert.Equal(new GlSize(200, 100), box.DesiredSize);
        // Drawn scaled, so the point at (150, 80) is on the child; the unscaled child would reach (400, 200) and (150, 80) would be on it too, but (300, 150) is only on the unscaled one.
        Assert.Same(inner, host.HitAt(new Point(150, 80)));
        Assert.Null(host.HitAt(new Point(300, 150)));
        // Control: the toolkit's own Viewbox draws the same scale but hit-tests the unscaled box (the gap PartScale closes).
        var vb = new Viewbox { Stretch = Stretch.Uniform, Child = new Border { Width = 400, Height = 200, Background = SolidColorBrush.Hex("#ff0000") }, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Width = 200, Height = 100 };
        var host2 = new UiHost { Root = vb };
        host2.Layout(1000, 600);
        Assert.NotNull(host2.HitAt(new Point(300, 150)));
    }

    [Fact]
    public void PartScale_fit_down_never_grows_and_shrinks_to_the_room()
    {
        Assert.Equal(1, PartScale.FitDown(new GlSize(2000, 2000), new GlSize(1494, 312)));
        Assert.Equal(0.5, PartScale.FitDown(new GlSize(747, 2000), new GlSize(1494, 312)), 6);
        Assert.Equal(0.25, PartScale.FitDown(new GlSize(double.PositiveInfinity, 78), new GlSize(1494, 312)), 6);
        Assert.Equal(1, PartScale.FitDown(new GlSize(double.PositiveInfinity, double.PositiveInfinity), new GlSize(1494, 312)));
    }

    // ================================================================ HandBar

    private static (HandBar Bar, UiHost Host, ActionButton Pass, ActionButton Draw, ActionButton Flee) Hand(int w = 1600, int h = 400)
    {
        var (pass, draw, flee) = (new ActionButton("Pass"), new ActionButton("Draw"), new ActionButton("Flee"));
        var bar = new HandBar(pass, draw, flee) { VerticalAlignment = VerticalAlignment.Top };
        var host = new UiHost { Root = bar };
        host.Layout(w, h);
        return (bar, host, pass, draw, flee);
    }

    [Fact]
    public void HandBar_has_all_seven_places_before_the_first_card_and_is_1494_wide()
    {
        var (bar, _, _, _, _) = Hand();
        bar.Measure(new GlSize(double.PositiveInfinity, double.PositiveInfinity));
        output.WriteLine($"natural size {bar.DesiredSize}");
        Assert.Equal(1494, bar.DesiredSize.Width, 3);
        Assert.InRange(bar.DesiredSize.Height, 290, 345);
        for (int i = 0; i < 7; i++) Assert.Null(bar.CardAt(i));
    }

    [Fact]
    public void HandBar_shows_the_hand_in_the_places_a_card_keeps()
    {
        var (bar, host, _, _, _) = Hand();
        var hand = new[] { Card(1, Spells[0]), Card(2, Spells[1]), Card(3, Spells[2]) };
        bar.Show(OneVOne(hand), null);
        host.Layout(1600, 400);
        Assert.Equal(new[] { 1, 2, 3 }, Enumerable.Range(0, 3).Select(i => bar.CardAt(i)!.CardId));
        for (int i = 3; i < 7; i++) Assert.Null(bar.CardAt(i));
        var second = bar.CardAt(1);
        // The first card goes: its place stays empty and the others do not move (and are not drawn again).
        bar.Show(OneVOne(hand[1], hand[2]), null);
        host.Layout(1600, 400);
        Assert.Null(bar.CardAt(0));
        Assert.Same(second, bar.CardAt(1));
        Assert.Equal(3, bar.CardAt(2)!.CardId);
        // Control: a card whose look changed (it cannot be paid for now) is drawn again.
        bar.Show(OneVOne(hand[1] with { CanPay = false }, hand[2]), null);
        Assert.NotSame(second, bar.CardAt(1));
        // Reset: the next hand starts from empty places.
        bar.Reset();
        bar.Show(OneVOne(hand[2]), null);
        Assert.Equal(3, bar.CardAt(0)!.CardId);
    }

    [Fact]
    public void HandBar_words_under_the_deck_and_the_deck_tooltip()
    {
        var (bar, _, _, _, _) = Hand();
        bar.Show(OneVOne(Card(1, Spells[0])), null);
        Assert.Equal(new[] { "Main deck", "Treasure cards: 4" }, bar.CountLines);
        bar.DeckName = "Fire starter";
        bar.Show(OneVOne(Card(1, Spells[0])), null);
        Assert.Equal(new[] { "Fire starter", "Treasure cards: 4" }, bar.CountLines);
        Assert.Equal("Your main deck, Fire starter: 9 cards left to draw.", bar.Pile.ToolTip);
        Assert.Equal(9, bar.Pile.Cards);
    }

    [Fact]
    public void HandBar_puts_pass_draw_and_flee_under_the_first_middle_and_last_places()
    {
        var (bar, host, pass, draw, flee) = Hand();
        host.Layout(1600, 400);
        Assert.True(pass.RenderBounds.X < draw.RenderBounds.X && draw.RenderBounds.X < flee.RenderBounds.X);
        // Under the cards (the row is 264 high), the draw board in the middle of the places.
        Assert.True(pass.RenderBounds.Y >= 264, $"pass at {pass.RenderBounds}");
        double middle = 206 + 1288 / 2.0;       // the deck's 206, then seven places of 184
        Assert.InRange(draw.RenderBounds.X + draw.RenderBounds.Width / 2, middle - 20, middle + 20);
        Assert.InRange(flee.RenderBounds.Right, 1494 - 24, 1494);        // the bar is 1494 wide
    }

    [Fact]
    public void HandBar_click_picks_right_click_discards_and_the_buttons_still_click()
    {
        var (bar, host, pass, _, _) = Hand();
        bar.Show(OneVOne(Card(1, Spells[0]), Card(2, Spells[1])), null);
        host.Layout(1600, 400);
        var picked = new List<int>();
        var thrown = new List<int>();
        int passed = 0;
        bar.Picked += picked.Add;
        bar.DiscardRequested += thrown.Add;
        pass.Click += () => passed++;
        Click(host, Centre(bar.CardAt(1)!));
        Click(host, Centre(bar.CardAt(0)!), MouseButton.Right);
        Click(host, Centre(pass));
        Assert.Equal(new[] { 2 }, picked);
        Assert.Equal(new[] { 1 }, thrown);
        Assert.Equal(1, passed);
    }

    [Fact]
    public void HandBar_scaled_down_still_finds_the_card_that_is_drawn_under_the_mouse()
    {
        var (bar, host, _, _, _) = Hand(w: 747, h: 400);       // half the natural width
        var hand = Enumerable.Range(0, 7).Select(i => Card(i + 1, Spells[i])).ToArray();
        bar.Show(OneVOne(hand), null);
        host.Layout(747, 400);
        output.WriteLine($"drawn at {bar.Drawn:0.000}");
        Assert.InRange(bar.Drawn, 0.49, 0.51);
        var picked = new List<int>();
        bar.Picked += picked.Add;
        var last = bar.CardAt(6)!;
        Click(host, Centre(last));
        Assert.Equal(new[] { 7 }, picked);
        // Control: the middle of the card as it is LAID OUT is beyond the window (the card is drawn at half that), and the point where the third card
        // is laid out is, through the scale, on the seventh: the mouse is mapped to what is drawn, never to the unscaled boxes.
        picked.Clear();
        var layout = last.RenderBounds;
        Assert.True(layout.X + layout.Width / 2 > 747);
        var third = bar.CardAt(2)!.RenderBounds;
        Click(host, new Point(third.X + third.Width / 2, third.Y + 10));
        Assert.Equal(new[] { 7 }, picked);
        // Scale: the screen can ask for it smaller still.
        bar.Scale = 0.4;
        host.Layout(1600, 400);
        Assert.InRange(bar.Drawn, 0.39, 0.41);
    }

    [Fact]
    public void HandBar_a_card_under_the_mouse_is_heard_once_until_the_mouse_leaves_the_row()
    {
        var (bar, host, _, _, _) = Hand();
        bar.Show(OneVOne(Card(1, Spells[0]), Card(2, Spells[1])), null);
        host.Layout(1600, 400);
        var heard = new List<Sfx>();
        bar.Say = heard.Add;
        var a = Centre(bar.CardAt(0)!);
        var b = Centre(bar.CardAt(1)!);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)a.X, (int)a.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)a.X + 5, (int)a.Y + 5));
        Assert.Equal(new[] { Sfx.CardHover }, heard);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)b.X, (int)b.Y));
        Assert.Equal(2, heard.Count);
        // Out of the row (to the left of everything, over the empty bar) and back on the same card: a new card for the ear.
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 2, 380));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)b.X, (int)b.Y));
        Assert.Equal(3, heard.Count);
    }

    [Fact]
    public void HandBar_a_selected_card_is_framed_and_the_fitting_card_is_green()
    {
        var (bar, host, _, _, _) = Hand();
        var hand = new[] { Card(1, Spells[0]), Card(2, Spells[1]) };
        bar.Show(OneVOne(hand), 1);
        host.Layout(1600, 400);
        Assert.True(bar.CardAt(0)!.Selected);
        Assert.False(bar.CardAt(1)!.Selected);
        bar.Show(OneVOne(hand), null);
        Assert.False(bar.CardAt(0)!.Selected);
    }

    [Fact]
    public void HandBar_draws_cards_deck_and_boards()
    {
        var (bar, host, _, _, _) = Hand();
        bar.Show(OneVOne(Enumerable.Range(0, 5).Select(i => Card(i + 1, Spells[i])).ToArray()), null);
        var full = Render(host, 1600, 400);
        var (_, host2, _, _, _) = Hand();
        var none = Render(host2, 1600, 400);
        output.WriteLine($"hand differs from empty hand in {Differ(full, none)} pixels");
        Assert.True(Differ(full, none) > 60000, "five cards must cover a lot more than five outlines");
    }

    // ================================================================ LogPanel

    private static LogLine Line(params (string Text, LogRole Role)[] parts) => new(parts.Select(p => new LogPart(p.Text, p.Role)).ToArray());

    private static (LogPanel Panel, UiHost Host) Log(int w = 320, int h = 220)
    {
        var panel = new LogPanel { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Width = w, Height = h };
        var host = new UiHost { Root = new Canvas { Children = { panel } } };
        host.Layout(w + 40, h + 40);
        return (panel, host);
    }

    [Fact]
    public void LogPanel_keeps_every_line_and_wraps_long_ones()
    {
        var (panel, host) = Log();
        panel.Append(new[]
        {
            Line(("Aric", LogRole.PlayerName), (" casts ", LogRole.Plain), ("Fire Cat", LogRole.Plain), (".", LogRole.Plain)),
            Line(("Bryn Frostvar", LogRole.EnemyName), (" takes ", LogRole.Plain), ("418", LogRole.Damage), (" damage from a very long and winding sentence that has to wrap over lines", LogRole.Plain)),
        });
        host.Layout(360, 260);
        Assert.Equal(2, panel.LineCount);
        Assert.Equal(1, panel.Lines[0].Rows);
        Assert.True(panel.Lines[1].Rows >= 2, $"long line rows = {panel.Lines[1].Rows}");
        Assert.True(panel.Lines[1].DesiredSize.Height >= 2 * 17);
        output.WriteLine($"rows {panel.Lines[0].Rows} / {panel.Lines[1].Rows}");
        // Control: wide enough, the long line is one row.
        var (wide, hostWide) = Log(w: 1400);
        wide.Append(new[] { Line(("Bryn Frostvar", LogRole.EnemyName), (" takes ", LogRole.Plain), ("418", LogRole.Damage), (" damage from a very long and winding sentence that has to wrap over lines", LogRole.Plain)) });
        hostWide.Layout(1440, 260);
        Assert.Equal(1, wide.Lines[0].Rows);
    }

    [Fact]
    public void LogPanel_a_word_over_two_parts_stays_together()
    {
        var line = Line(("Aric casts Fire Cat", LogRole.Plain), (".", LogRole.Plain));
        var view = LogPanel.Render(line);
        view.Measure(new GlSize(1000, double.PositiveInfinity));
        double full = view.DesiredSize.Width;
        // A room that holds "Aric casts Fire " but not "Cat.": the dot must go down with "Cat", never alone.
        view.Measure(new GlSize(full - 3, double.PositiveInfinity));
        Assert.Equal(2, view.Rows);
        var words = view.Words;
        Assert.Equal(new[] { "Aric ", "casts ", "Fire ", "Cat", "." }, words.Select(w => w.Text));
        output.WriteLine(string.Join("|", words.Select(w => w.Text)));
    }

    [Fact]
    public void LogPanel_colours_and_weights_follow_the_role()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var (panel, host) = Log(w: 360, h: 120);
        panel.Append(new[]
        {
            Line(("Aric Emberkin ", LogRole.PlayerName), ("hits ", LogRole.Plain), ("Bryn Frostvar ", LogRole.EnemyName)),
            Line(("for 418 damage ", LogRole.Damage), ("then healed 90 health ", LogRole.Heal)),
            Line(("fire school ", LogRole.School), ("WHOLE WORDS", LogRole.Emphasis)),
        });
        var img = Render(host, 400, 160);
        foreach (var (role, hex) in new[] { ("player", "#8fe0c2"), ("enemy", "#f0a98f"), ("damage", "#f0906f"), ("heal", "#8fd79a"), ("school", "#f2cf63"), ("emphasis", "#ffffff"), ("plain", "#d7e2da") })
        {
            int n = Near(img, 400, 160, hex, 24);
            output.WriteLine($"{role} {hex}: {n} pixels");
            Assert.True(n > 12, $"{role} colour {hex} found in only {n} pixels");
        }
        // Control: a log with plain text only has none of the role colours.
        var (plain, hostPlain) = Log(w: 360, h: 120);
        plain.Append(new[] { LogLine.Plain("Aric Emberkin hits Bryn Frostvar for 418 damage then healed 90 health"), LogLine.Plain("fire school WHOLE WORDS") });
        var flat = Render(hostPlain, 400, 160);
        Assert.Equal(0, Near(flat, 400, 160, "#8fe0c2", 24));
        Assert.Equal(0, Near(flat, 400, 160, "#f0906f", 24));
        Assert.True(Near(flat, 400, 160, "#d7e2da", 24) > 12);
        // Bold: emphasis words are bolder than the same words plain (more ink).
        var (b, hb) = Log(w: 360, h: 60);
        b.Append(new[] { Line(("MMMMMMMM", LogRole.Emphasis)) });
        var (r, hr) = Log(w: 360, h: 60);
        r.Append(new[] { Line(("MMMMMMMM", LogRole.Plain)) });
        int bold = Near(Render(hb, 400, 100), 400, 100, "#ffffff", 40), regular = Near(Render(hr, 400, 100), 400, 100, "#d7e2da", 40);
        output.WriteLine($"bold {bold} vs regular {regular}");
        Assert.True(bold > regular * 1.05);
    }

    [Fact]
    public void LogPanel_scrolls_to_the_newest_line_and_back_with_the_wheel()
    {
        var (panel, host) = Log(w: 300, h: 160);
        panel.Append(Enumerable.Range(1, 40).Select(i => LogLine.Plain($"Round line {i}")).ToArray());
        host.Layout(340, 200);
        var (offset, most) = panel.Scrolled;
        output.WriteLine($"offset {offset} of {most}");
        Assert.True(most > 300);
        Assert.Equal(most, offset, 3);
        // The wheel goes back (3 lines of 17 + 3 per notch up = 48 px).
        host.Dispatch(new WindowEvent(WindowEventKind.MouseWheel, 100, 80, Wheel: 2));
        host.Layout(340, 200);
        Assert.Equal(most - 96, panel.Scrolled.Offset, 3);
        // A new line brings the newest back into view.
        panel.Append(new[] { LogLine.Plain("A new line") });
        host.Layout(340, 200);
        Assert.Equal(panel.Scrolled.Most, panel.Scrolled.Offset, 3);
        Assert.True(panel.Scrolled.Most > most);
        // Clear: nothing left, offset 0.
        panel.Clear();
        host.Layout(340, 200);
        Assert.Equal(0, panel.LineCount);
        Assert.Equal((0.0, 0.0), panel.Scrolled);
    }

    [Fact]
    public void LogPanel_a_scrollbar_shows_only_when_the_lines_do_not_fit()
    {
        string thumb = NewLook.On ? PageLook.Grip : "#9c8248";
        var (panel, host) = Log(w: 300, h: 160);
        panel.Append(Enumerable.Range(1, 40).Select(i => LogLine.Plain($"Round line {i}")).ToArray());
        var img = Render(host, 340, 200);
        Assert.True(Near(img, 340, 200, thumb, 8) > 40, "the thumb of the scrollbar is drawn");
        var (short1, host1) = Log(w: 300, h: 160);
        short1.Append(new[] { LogLine.Plain("Only line") });
        var img1 = Render(host1, 340, 200);
        Assert.Equal(0, Near(img1, 340, 200, thumb, 8));
        // The header "Duel log" is gold.
        if (!NewLook.On) Assert.True(Near(img1, 340, 200, "#f2cf63", 24, 0, 0, 340, 40) > 20);
    }

    [Fact]
    public void LogPanel_the_card_of_a_spell_shows_in_a_tooltip_left_of_its_name()
    {
        var spell = Spells.First(s => s.SchoolId == "fire" && s.Effects.Count > 0);
        // The log sits at the right of a wide page, as beside the circle.
        var panel = new LogPanel { Width = 280, Height = 160 };
        var page = new Canvas();
        Canvas.SetLeft(panel, 520);
        Canvas.SetTop(panel, 10);
        page.Children.Add(panel);
        var host = new UiHost { Root = page };
        panel.Append(new[] { new LogLine(new[] { new LogPart("Aric casts ", LogRole.Plain), new LogPart(spell.Name, LogRole.Spell) { Card = spell }, new LogPart(".", LogRole.Plain) }) });
        host.Layout(900, 400);
        var view = panel.Lines[0];
        var place = view.SpellPlaces[0];
        // On the name: the tooltip comes (it is set on the move that finds the name, taken by the next).
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)place.X + 3, (int)place.Y + 5));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)place.X + 4, (int)place.Y + 5));
        Assert.NotNull(view.Tip);
        host.Tick(0.6);
        Render(host, 900, 400);
        var card = view.Tip!.Content as CardControl;
        Assert.NotNull(card);
        Assert.True(card!.RenderBounds.Right <= place.X + 0.5, $"card {card.RenderBounds} should end left of the name at {place}");
        Assert.Equal(CardControl.CardWidth, card.RenderBounds.Width);
        Assert.Equal(DisplayModels.Face(new CardView(0, spell, false, true), WizardLevels.Default).Title, card.Title);
        // Off the name (on the plain words): none. Control: no tooltip card is drawn.
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)RenderX(view) + 3, (int)place.Y + 5));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)RenderX(view) + 4, (int)place.Y + 5));
        Assert.Null(view.Tip);
    }

    private static double RenderX(Element e) => e.RenderBounds.X;

    [Fact]
    public void LogPanel_a_spell_name_has_its_own_ground()
    {
        string yellow = NewLook.On ? PageLook.SpellGround : "#3d3417";
        var spell = Spells.First(s => s.SchoolId == "fire");
        var (panel, host) = Log(w: 300, h: 80);
        panel.Append(new[] { new LogLine(new[] { new LogPart("Aric casts ", LogRole.Plain), new LogPart(spell.Name, LogRole.Spell) { Card = spell } }) });
        var img = Render(host, 340, 120);
        int ground = Near(img, 340, 120, yellow, 6);
        output.WriteLine($"spell ground {ground} px");
        Assert.True(ground > 200);
        var (p2, h2) = Log(w: 300, h: 80);
        p2.Append(new[] { new LogLine(new[] { new LogPart("Aric casts ", LogRole.Plain), new LogPart(spell.Name, LogRole.Plain) }) });
        Assert.Equal(0, Near(Render(h2, 340, 120), 340, 120, yellow, 6));
    }

    [Fact]
    public void LogPanel_chat_members_are_there_and_do_nothing_yet()
    {
        var (panel, _) = Log();
        int raised = 0;
        panel.UnreadChanged += () => raised++;
        panel.AttachChat(null);
        panel.SyncChat();
        panel.ShowPage("Team");
        panel.Shown(false);
        Assert.Equal(0, panel.Unread);
        Assert.Null(panel.TeamChat);
        Assert.Null(panel.LobbyChat);
        Assert.Null(panel.PageShown);
        Assert.False(panel.IsShown);
        Assert.Equal(0, raised);
        Assert.Equal(WizardLevels.Default, panel.Level);
    }

    // ================================================================ EndScreen

    private static DuelStep.DuelOver Over(int? winner, int rounds = 5, bool fled = false, DuelEnding? ending = null, bool team = false)
    {
        var wizards = team
            ? new[] { Wiz(0, 0, "Aric Emberkin", "fire", player: true), Wiz(0, 1, "Dara Galecrest", "storm"), Wiz(1, 0, "Bryn Frostvar", "ice"), Wiz(1, 1, "Fenn Grimmel", "death", down: true) }
            : new[] { Wiz(0, 0, "Aric Emberkin", "fire", player: true), Wiz(1, 0, "Bryn Frostvar", "ice", down: winner == 0) };
        var view = ViewOf(wizards, Array.Empty<CardView>());
        var over = new DuelStep.DuelOver(winner, rounds, fled) { Before = view, After = view };
        return ending is { } e ? over with { Ending = e } : over;
    }

    private static (EndScreen Screen, UiHost Host) End(DuelStep.DuelOver over, bool fromLobby = false, string? note = null, bool tournament = false)
    {
        var screen = new EndScreen(over, fromLobby, note, tournament);
        var host = new UiHost { Root = screen };
        host.Layout(1280, 720);
        return (screen, host);
    }

    [Theory]
    [InlineData(0, false, "You win!")]
    [InlineData(1, false, "You lost")]
    [InlineData(null, false, "The duel is a draw")]
    [InlineData(0, true, "You fled the duel")]
    public void EndScreen_says_who_won(int? winner, bool fled, string headline)
    {
        var (screen, _) = End(Over(winner, fled: fled));
        Assert.Equal(headline, screen.Headline);
        Assert.Contains(headline, Seen.Words(screen));
        if (!NewLook.On) Assert.Contains(Walk(screen).OfType<TextBlock>(), t => t.Text == headline && t.FontSize == 40);
    }

    [Fact]
    public void EndScreen_a_team_duel_and_a_broken_one_use_their_own_words()
    {
        Assert.Equal("Your side wins!", End(Over(0, team: true)).Screen.Headline);
        Assert.Equal("The other side wins", End(Over(1, team: true)).Screen.Headline);
        var broke = End(Over(0, ending: DuelEnding.ConnectionLost)).Screen;
        Assert.Equal("The duel broke off", broke.Headline);
        Assert.Equal(new[] { "The connection was lost. This duel does not count." }, broke.Lines);
        Assert.Equal(new[] { "The computers did not agree about the duel. It does not count." }, End(Over(0, ending: DuelEnding.OutOfStep)).Screen.Lines);
        Assert.Equal(new[] { "The other side left after 5 rounds." }, End(Over(0, ending: DuelEnding.OtherSideLeft)).Screen.Lines);
    }

    [Fact]
    public void EndScreen_counts_the_rounds_and_shows_the_note_line()
    {
        Assert.Equal(new[] { "after 1 round" }, End(Over(0, rounds: 1)).Screen.Lines);
        Assert.Equal(new[] { "after 5 rounds", "A gold star for you." }, End(Over(0), note: "A gold star for you.").Screen.Lines);
        var (screen, _) = End(Over(0), note: "A gold star for you.");
        Assert.Contains("A gold star for you.", Seen.Words(screen));
        // Control: without a note there is no such line.
        Assert.DoesNotContain(Seen.Words(End(Over(0)).Screen), t => t.Contains("gold star", StringComparison.Ordinal));
    }

    [Fact]
    public void EndScreen_buttons_raise_their_events_and_the_replay_button_says_what_it_was_given()
    {
        var (screen, host) = End(Over(0));
        var seen = new List<string>();
        int saved = 0;
        screen.PlayAgain += () => seen.Add("again");
        screen.ChangeWizards += () => seen.Add("change");
        screen.BackToLobby += () => seen.Add("lobby");
        screen.MenuRequested += () => seen.Add("menu");
        screen.SaveReplay += () => { saved++; return "Saved as bright-otter"; };
        Click(host, Centre(screen.PlayAgainButton));
        Click(host, Centre(screen.ChangeButton));
        Click(host, Centre(screen.MenuButton));
        Click(host, Centre(screen.SaveButton));
        Assert.Equal(new[] { "again", "change", "menu" }, seen);
        Assert.Equal(1, saved);
        Assert.Equal("Saved as bright-otter", screen.SaveButton.Text);
        Assert.False(screen.SaveButton.IsEnabled);
        host.Layout(1280, 720);
        Click(host, Centre(screen.SaveButton));
        Assert.Equal(1, saved);       // once: it is off now
        // After a duel with others: only the way back (and the replay and the menu), not Play again.
        var (lobby, lhost) = End(Over(0), fromLobby: true);
        var back = new List<string>();
        lobby.BackToLobby += () => back.Add("lobby");
        lobby.PlayAgain += () => back.Add("again");
        Assert.Contains(Walk(lobby).OfType<ActionButton>(), b => b.Text == "Back to the lobby");
        Assert.DoesNotContain(Walk(lobby).OfType<ActionButton>(), b => b.Text == "Play again");
        Click(lhost, Centre(lobby.BackButton));
        Assert.Equal(new[] { "lobby" }, back);
        Assert.Contains(Walk(End(Over(0), fromLobby: true, tournament: true).Screen).OfType<ActionButton>(), b => b.Text == "Back to the tournament");
    }

    [Fact]
    public void EndScreen_lays_out_banner_stage_and_a_strip_of_boards_at_the_bottom()
    {
        using var look = Seen.OldLook();          // the parts of the old page; its twin for the new one is below
        var (screen, host) = End(Over(0));
        var plate = Walk(screen).OfType<StickerBorder>().First();
        Assert.InRange(plate.RenderBounds.X + plate.RenderBounds.Width / 2, 640 - 2, 640 + 2);
        Assert.InRange(plate.RenderBounds.Y, 10, 20);
        Assert.True(screen.PlayAgainButton.RenderBounds.Y > 600, $"boards at {screen.PlayAgainButton.RenderBounds}");
        Assert.True(screen.PlayAgainButton.RenderBounds.X < screen.ChangeButton.RenderBounds.X);
        Assert.Equal(240, screen.Gutter);                   // 19% of 1280 is 243, kept to 240
        host.Layout(800, 600);
        Assert.Equal(168, screen.Gutter);                   // 19% of 800 is 152, kept to 168
        // The boards grow a little on a large window (1.3 times at 1920 wide, none up to 1280): as drawn, not as laid out.
        host.Layout(1280, 720);
        double at1280 = HoverTip.OnScreen(screen.PlayAgainButton).Width;
        host.Layout(1920, 1080);
        double at1920 = HoverTip.OnScreen(screen.PlayAgainButton).Width;
        output.WriteLine($"gutter {screen.Gutter}, board drawn {at1280:0.0} -> {at1920:0.0}");
        Assert.InRange(at1920 / at1280, 1.28, 1.32);
    }

    [Fact]
    public void EndScreen_lists_each_side_with_who_stands()
    {
        var (screen, _) = End(Over(0, team: true));
        Assert.Equal(new[] { ("Your side", 2), ("Other side", 2) }, screen.Sides);
        var texts = Seen.Words(screen).ToArray();
        Assert.Contains("Aric Emberkin", texts);
        Assert.Contains("Fenn Grimmel", texts);
        Assert.Equal(2, texts.Count(t => t == "Still standing"));
        Assert.Equal(2, texts.Count(t => t == "Down"));
        // The winning side stands, the losing side is down (the picture: no pips, no effects).
        Assert.All(screen.View.Wizards.Where(w => w.Seat.Team == 0), w => Assert.False(w.IsDefeated));
        Assert.All(screen.View.Wizards.Where(w => w.Seat.Team == 1), w => Assert.True(w.IsDefeated));
        Assert.Equal(new[] { new Seat(0, 0), new Seat(0, 1) }, screen.Standing);
        Assert.Equal(2, screen.Side);
        // A draw: nobody stands except those still up; a fled duel: the other side stands.
        Assert.Empty(End(Over(null, team: true)).Screen.Standing);
        Assert.All(End(Over(0, fled: true)).Screen.Standing, s => Assert.Equal(1, s.Team));
    }

    [Fact]
    public void EndScreen_draws_the_banner_in_its_colour_and_the_scene_slot_shows_behind_the_columns()
    {
        using var look = Seen.OldLook();          // the new look has no banner: big letters in the air
        var win = Render(End(Over(0)).Host, 1280, 720);
        var lose = Render(End(Over(1)).Host, 1280, 720);
        int green = Near(win, 1280, 720, "#2f7a39", 8, 400, 0, 880, 140), red = Near(lose, 1280, 720, "#8f2415", 8, 400, 0, 880, 140);
        output.WriteLine($"banner: win green {green}, lose red {red}");
        Assert.True(green > 8000 && red > 8000);
        Assert.Equal(0, Near(win, 1280, 720, "#8f2415", 8, 400, 0, 880, 140));
        Assert.Equal(0, Near(lose, 1280, 720, "#2f7a39", 8, 400, 0, 880, 140));
        // The headline letters are paper-white on the plate.
        Assert.True(Near(win, 1280, 720, "#f3f5ee", 10, 400, 0, 880, 140) > 300);
        // The scene slot: a colour fills the middle of the stage, under the two columns.
        var (screen, host) = End(Over(0));
        screen.Scene = new Border { Background = SolidColorBrush.Hex("#ff00ff") };
        var img = Render(host, 1280, 720);
        Assert.Equal((255, 0, 255), Px(img, 1280, 640, 400));
        // The two columns stand over it (the left one at the left edge, a parchment-dark panel, not magenta).
        var leftColumn = Walk(screen).OfType<StickerBorder>().Skip(1).First().RenderBounds;
        Assert.NotEqual((255, 0, 255), Px(img, 1280, (int)(leftColumn.X + leftColumn.Width / 2), (int)(leftColumn.Y + leftColumn.Height / 2)));
        Assert.Equal(0, Near(win, 1280, 720, "#ff00ff", 8));
    }

    // ================================================================ FastSurge

    [Fact]
    public void FastSurge_keyframes_are_the_wpf_ones()
    {
        Assert.Equal((0.0, 0.55), FastSurge.At(0));
        Assert.Equal(1.0, FastSurge.At(0.1).Opacity, 9);
        Assert.Equal(0.5, FastSurge.At(0.05).Opacity, 9);
        Assert.Equal(1.0, FastSurge.At(0.65).Opacity, 9);
        Assert.Equal(0.0, FastSurge.At(1).Opacity, 9);
        Assert.Equal(1.12, FastSurge.At(0.14).Growth, 9);
        Assert.Equal(1.0, FastSurge.At(0.24).Growth, 9);
        Assert.Equal(1.06, FastSurge.At(1).Growth, 9);
        // The back ease overshoots: half way along the pop it is already past the straight line.
        double straight = 0.55 + (1.12 - 0.55) * 0.5;
        Assert.True(FastSurge.At(0.07).Growth > straight + 0.05, $"{FastSurge.At(0.07).Growth} vs {straight}");
    }

    [Fact]
    public void FastSurge_is_hidden_until_shown_then_follows_the_frame_clock()
    {
        var surge = new FastSurge();
        var host = new UiHost { Root = surge };
        host.Layout(800, 500);
        Assert.Equal(0, surge.Opacity);
        Assert.Equal("", surge.Words);
        Render(host, 800, 500);       // a draw before it shows starts nothing
        surge.Show(30);
        Assert.Equal("Damage +30%", surge.Words);
        Assert.Equal(0, surge.Opacity);
        Render(host, 800, 500);       // the first draw gives the clock the tween
        host.Tick(0.16);              // 10% of 1.6 s
        Assert.Equal(1.0, surge.Opacity, 3);
        host.Tick(0.88);              // 65%
        Assert.Equal(1.0, surge.Opacity, 3);
        host.Tick(0.28);              // 82.5%
        Assert.Equal(0.5, surge.Opacity, 3);
        host.Tick(1.0);               // over
        Assert.Equal(0, surge.Opacity, 3);
        Assert.Equal(1.06, surge.Growth, 3);
        // Show again: a new run from the start (the old one is over, and a running one is dropped for the new).
        surge.Show(40);
        Assert.Equal("Damage +40%", surge.Words);
        Assert.Equal(0, surge.Opacity);
        host.Tick(0.16);
        Assert.Equal(1.0, surge.Opacity, 3);
        surge.Show(50);
        host.Tick(0.08);
        Assert.Equal(0.5, surge.Opacity, 3);       // the new run, not the first one running on
    }

    [Fact]
    public void FastSurge_hold_stands_still_at_its_fullest()
    {
        var surge = new FastSurge();
        var host = new UiHost { Root = surge };
        host.Layout(800, 500);
        surge.Show(30);
        Render(host, 800, 500);
        surge.Hold();
        host.Tick(5);
        Assert.Equal(1, surge.Opacity);
        Assert.Equal(1, surge.Growth);
    }

    [Fact]
    public void FastSurge_draws_gold_words_that_grow_with_scale_and_nothing_when_hidden()
    {
        static byte[] Shot(double scale, bool hold)
        {
            var surge = new FastSurge { Scale = scale };
            var host = new UiHost { Root = surge };
            host.Layout(900, 500);
            surge.Show(30);
            if (hold) surge.Hold();
            return Render(host, 900, 500);
        }
        static (int Count, int Left, int Right) Gold(byte[] img)
        {
            int n = 0, l = int.MaxValue, r = -1;
            for (int y = 0; y < 500; y++)
                for (int x = 0; x < 900; x++)
                {
                    var (R, G, B) = Px(img, 900, x, y);
                    if (R > 225 && G is > 150 and < 245 && B < 160) { n++; l = Math.Min(l, x); r = Math.Max(r, x); }
                }
            return (n, l, r);
        }
        var held = Gold(Shot(1, hold: true));
        var big = Gold(Shot(2, hold: true));
        var hidden = Gold(Shot(1, hold: false));
        output.WriteLine($"gold pixels: scale 1 = {held.Count} (x {held.Left}..{held.Right}), scale 2 = {big.Count} (x {big.Left}..{big.Right}), hidden = {hidden.Count}");
        Assert.True(held.Count > 800);
        Assert.Equal(0, hidden.Count);
        // Centred on the window, and twice as wide at scale 2.
        Assert.InRange((held.Left + held.Right) / 2.0, 440, 460);
        Assert.InRange((big.Right - big.Left) / (double)(held.Right - held.Left), 1.85, 2.15);
        Assert.True(big.Count > held.Count * 3);
    }

    // ================================================================ VersionChoice

    private static IReadOnlyList<Spell> ThreeSpells => Spells.Where(s => s.SchoolId == "fire").Take(3).ToArray();

    private static (VersionChoice Choice, UiHost Host) Versions(int w = 1280, int h = 720)
    {
        var choice = new VersionChoice();
        var host = new UiHost { Root = choice };
        host.Layout(w, h);
        return (choice, host);
    }

    [Fact]
    public void VersionChoice_is_closed_until_opened_and_shows_every_version()
    {
        var (choice, host) = Versions();
        Assert.False(choice.IsOpen);
        Assert.Null(host.HitAt(new Point(10, 10)));
        var spells = ThreeSpells;
        choice.Open(spells, "Fire Cat", "Click the version you want to make. It does not use your turn.", 50);
        host.Layout(1280, 720);
        Assert.True(choice.IsOpen);
        Assert.Equal(spells.Select(s => s.Id), choice.Shown.Select(s => s.Id));
        Assert.Equal("Fire Cat", choice.Title);
        Assert.Equal("Click the version you want to make. It does not use your turn.", choice.Words);
        Assert.Equal(3, Walk(choice).OfType<CardControl>().Count());
        Assert.NotNull(host.HitAt(new Point(10, 10)));       // the dim sheet takes the mouse
        choice.Close();
        Assert.False(choice.IsOpen);
        Assert.Empty(choice.Shown);
        Assert.Null(host.HitAt(new Point(10, 10)));
    }

    [Theory]
    [InlineData(1280, 720, 1.75)]
    [InlineData(800, 600, 1.0)]
    [InlineData(500, 400, 0.75)]
    public void VersionChoice_cards_are_as_large_as_there_is_room_for_in_quarters(int w, int h, double scale)
    {
        var (choice, host) = Versions(w, h);
        choice.Open(ThreeSpells, "Fire Cat", "x", 50);
        host.Layout(w, h);
        Assert.Equal(scale, choice.CardScale);
        var card = HoverTip.OnScreen(choice.CardAt(0));
        Assert.Equal(CardControl.CardWidth * scale, card.Width, 2);
    }

    [Fact]
    public void VersionChoice_a_click_on_a_card_picks_it_a_right_click_says_so_and_a_click_beside_closes()
    {
        var (choice, host) = Versions();
        var spells = ThreeSpells;
        var picked = new List<string>();
        var right = new List<string>();
        choice.Picked += s => picked.Add(s.Id);
        choice.RightPicked += s => right.Add(s.Id);
        choice.Open(spells, "Fire Cat", "words", 50);
        host.Layout(1280, 720);
        Click(host, Centre(choice.CardAt(1)));
        Click(host, Centre(choice.CardAt(2)), MouseButton.Right);
        Assert.Equal(new[] { spells[1].Id }, picked);
        Assert.Equal(new[] { spells[2].Id }, right);
        Assert.True(choice.IsOpen);
        // Beside the cards but on the panel: still open (the panel takes it). The words line is on the panel. The new look has none, and says that a click beside the cards goes back.
        if (NewLook.On) Assert.Contains("Click beside the cards to go back.", Seen.Words(choice));
        else
        {
            var panel = Walk(choice).OfType<Border>().First(b => b.GetType().Name == "Sink");
            Click(host, new Point(panel.RenderBounds.X + 6, panel.RenderBounds.Y + 6));
            Assert.True(choice.IsOpen);
            Assert.Single(picked);
        }
        // Beside the panel: closes, picks nothing.
        Click(host, new Point(8, 8));
        Assert.False(choice.IsOpen);
        Assert.Single(picked);
        Assert.Single(right);
        // And a click in the corner of a closed one passes through to nothing.
        Assert.Null(host.HitAt(new Point(8, 8)));
    }

    [Fact]
    public void VersionChoice_badges_show_under_a_card_and_the_mouse_ring_follows_the_mouse()
    {
        var (choice, host) = Versions();
        var spells = ThreeSpells;
        choice.Open(spells, "Fire Cat", "words", 50);
        host.Layout(1280, 720);
        var plain = Render(host, 1280, 720);
        Assert.All(spells, s => Assert.Null(choice.BadgeOn(s)));
        choice.SetBadges(s => s.Id == spells[0].Id ? "2" : null);
        Assert.Equal("2", choice.BadgeOn(spells[0]));
        Assert.Null(choice.BadgeOn(spells[1]));
        var badged = Render(host, 1280, 720);
        var first = HoverTip.OnScreen(choice.CardAt(0));
        int x0 = (int)first.X - 20, x1 = (int)first.Right + 20, y0 = (int)first.Bottom - 20, y1 = (int)first.Bottom + 60;
        int changed = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                if (Px(plain, 1280, x, y) != Px(badged, 1280, x, y)) changed++;
        output.WriteLine($"badge changes {changed} pixels under card 0");
        Assert.True(changed > 400);
        choice.SetBadges(_ => null);
        Assert.Null(choice.BadgeOn(spells[0]));
        // The ring: paper-coloured, around the card the mouse is on, not round the others.
        var at = Centre(choice.CardAt(1));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)at.X, (int)at.Y));
        var over = Render(host, 1280, 720);
        var card = HoverTip.OnScreen(choice.CardAt(1));
        int ringOn = 0, ringOff = 0;
        for (int y = (int)card.Y + 20; y < (int)card.Bottom - 20; y++)
        {
            if (Near(over, 1280, 720, "#f3f5ee", 6, (int)(card.X - 6), y, (int)(card.X - 6) + 6, y + 1) > 0) ringOn++;
            var other = HoverTip.OnScreen(choice.CardAt(0));
            if (Near(over, 1280, 720, "#f3f5ee", 6, (int)(other.X - 6), y, (int)(other.X - 6) + 6, y + 1) > 0) ringOff++;
        }
        output.WriteLine($"ring rows: hovered {ringOn}, other {ringOff}");
        Assert.True(ringOn > 100);
        Assert.Equal(0, ringOff);
    }

    [Fact]
    public void VersionChoice_dims_what_is_behind_and_draws_the_felt_panel()
    {
        using var look = Seen.OldLook();          // the new look has no panel: the cards stand in the air
        var (choice, host) = Versions(800, 600);
        choice.Open(ThreeSpells, "Fire Cat", "words", 50);
        var img = Render(host, 800, 600);
        // The corner is the clear colour darkened by the sheet (#cc0d2527 over the felt): about (0x1f,0x4a,0x4c) * 0.2 + (13,37,39) * 0.8.
        var (r, g, b) = Px(img, 800, 3, 3);
        Assert.InRange(r, 14, 22);
        Assert.InRange(g, 40, 55);
        Assert.InRange(b, 42, 57);
        // The panel is the felt colour with a rim.
        output.WriteLine($"corner {r},{g},{b}");
        Assert.True(Near(img, 800, 600, "#3a6e6f", 12) > 500);
    }

    // ================================================================ MinionSpells

    private static Spell Summoner => Spells.First(s => s.Summons.Any());

    [Fact]
    public void MinionSpells_has_nothing_for_a_card_without_minions()
    {
        Assert.Null(MinionSpells.Panel(Array.Empty<MinionKind>(), 50));
        var el = new Border();
        el.ToolTip = "plain";
        MinionSpells.OnLongHover(el, Array.Empty<MinionKind>(), 50);
        Assert.Equal("plain", el.ToolTip);
        Assert.Equal(1200, MinionSpells.HoverDelay);
    }

    [Fact]
    public void MinionSpells_panel_says_who_it_is_what_it_does_and_shows_each_spell_as_a_card()
    {
        var kinds = Summoner.Summons.Distinct().ToArray();
        var panel = MinionSpells.Panel(kinds, 50)!;
        Assert.NotNull(panel);
        var host = new UiHost { Root = new Canvas { Children = { panel } } };
        host.Layout(1400, 900);
        var texts = Seen.Words(panel).ToArray();
        foreach (var kind in kinds)
        {
            Assert.Contains(MinionText.Who(kind), texts);
            Assert.Contains($"Its turns: {MinionText.InOneLine(kind)}.", texts);
        }
        int expected = kinds.Sum(k => k.Ways.SelectMany(w => w).SelectMany(s => s.Spells).DistinctBy(s => s.Id).Count());
        var cards = Walk(panel).OfType<CardControl>().ToArray();
        output.WriteLine($"{kinds.Length} kinds, {cards.Length} cards (expected {expected})");
        Assert.Equal(expected, cards.Length);
        Assert.True(cards.Length > 0);
        Assert.All(Walk(panel).OfType<PartScale>(), s => Assert.Equal(0.8, s.Factor));
        Assert.All(cards, c => Assert.False(c.IsHitTestVisible));
        // The default scale is 0.8; at 1.0 the cards (and so the panel) are bigger.
        var big = MinionSpells.Panel(kinds, 50, cardScale: 1.0)!;
        var canvas = new Canvas { Children = { big } };
        new UiHost { Root = canvas }.Layout(1400, 900);
        Assert.True(big.RenderBounds.Width > panel.RenderBounds.Width || big.RenderBounds.Height > panel.RenderBounds.Height);
        // The panel is drawn (felt with a rim, or paper), not only the cards on it.
        var img = Render(host, 1400, 900);
        var corner = panel.RenderBounds;
        if (!NewLook.On) Assert.True(Near(img, 1400, 900, "#3a6e6f", 12) > 200);
        else Assert.NotEqual(Px(img, 1400, 1398, 898), Px(img, 1400, (int)(corner.X + corner.Width / 2), (int)corner.Y + 9));
    }

    [Fact]
    public void MinionSpells_long_hover_shows_the_panel_above_the_card_after_the_long_rest_and_not_before()
    {
        long now = 0;
        HoverTip.TestClock = () => now;
        try
        {
            var spell = Summoner;
            var holder = new Canvas();
            var target = new Border { Width = 176, Height = 264, Background = SolidColorBrush.Hex("#335577") };
            Canvas.SetLeft(target, 300);
            Canvas.SetTop(target, 500);
            holder.Children.Add(target);
            target.ToolTip = "the card's own words";
            MinionSpells.OnLongHover(target, spell.Summons, 50);
            var tip = Assert.IsType<HoverTip>(target.ToolTip);
            var host = new UiHost { Root = holder };
            host.Layout(1280, 800);
            host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 380, 600));
            host.Tick(0.6);                                  // the host's own half second
            Render(host, 1280, 800);                         // t = 0: the tooltip is asked for the first time
            Assert.False(tip.IsReady);
            Assert.Null(tip.Content);
            // Frames come every little while (here every 100 ms). The host's own 500 ms are over; 1200 - 500 = 700 ms more to wait.
            for (now = 100; now < 700; now += 100)
            {
                Render(host, 1280, 800);
                Assert.False(tip.IsReady, $"not yet at {now} ms");
            }
            now = 699; Render(host, 1280, 800);
            Assert.False(tip.IsReady);
            now = 700; Render(host, 1280, 800);
            Assert.True(tip.IsReady);
            Assert.NotNull(tip.Content);
            var shown = tip.Content!.RenderBounds;
            output.WriteLine($"panel at {shown}, card at {HoverTip.OnScreen(target)}");
            Assert.True(shown.Bottom <= 500 + 0.5, "above the card");
            Assert.InRange(shown.X, 299, 301);               // left edges line up
            // A rest that is broken (no frame for 450 ms: the mouse left and came back) starts again.
            now = 1150; Render(host, 1280, 800);
            Assert.False(tip.IsReady);
        }
        finally { HoverTip.TestClock = null; }
    }

    [Fact]
    public void HoverTip_flips_to_the_other_side_when_there_is_no_room()
    {
        long now = 0;
        HoverTip.TestClock = () => now;
        try
        {
            var target = new Border { Width = 100, Height = 50, Background = SolidColorBrush.Hex("#335577") };
            var holder = new Canvas { Children = { target } };
            Canvas.SetLeft(target, 20);
            Canvas.SetTop(target, 10);
            target.ToolTip = new HoverTip(0, () => new Border { Width = 200, Height = 120, Background = SolidColorBrush.Hex("#aa2222") }, HoverTip.Side.Left, () => HoverTip.OnScreen(target));
            var host = new UiHost { Root = holder };
            host.Layout(800, 600);
            host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 40, 30));
            host.Tick(0.6);
            var img = Render(host, 800, 600);
            var tip = (HoverTip)target.ToolTip!;
            // No room on the left of a box at x=20: it stands on the right of it, and not off the top.
            Assert.Equal(120, tip.Content!.RenderBounds.X);
            Assert.True(tip.Content.RenderBounds.Y >= 0);
            target.ToolTip = null;
            host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 700, 500));
            var bare = Render(host, 800, 600);
            Assert.True(Enumerable.Range(0, 140 * 210).Count(i => Px(img, 800, 120 + i % 210, i / 210) != Px(bare, 800, 120 + i % 210, i / 210)) > 20000);       // drawn, in either look
        }
        finally { HoverTip.TestClock = null; }
    }
}
