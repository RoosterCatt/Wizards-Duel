using System.Diagnostics;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Lane F of phase D: the card browser (a filter row, a list of every card that only makes the cards in view and uses them again while scrolling), the All
/// cards page that holds it, and the list of signs. Every test runs on the whole starter pack.</summary>
public class CardBrowserTests
{
    private const int W = 1280, H = 720;
    private readonly ITestOutputHelper output;
    public CardBrowserTests(ITestOutputHelper output) => this.output = output;

    private static IReadOnlyList<Spell> Spells => SampleContent.StarterPack.Spells;

    private static UiHost Host(Element root, int w = W, int h = H)
    {
        var host = new UiHost { Root = root };
        host.Layout(w, h);
        return host;
    }

    /// <summary>A card of the list whose middle is inside the list as it is seen.</summary>
    private static (Spell Spell, Element Control) InView(CardBrowser b, bool last = false)
    {
        double top = HoverTip.OnScreen(b.ScrollBar).Y, bottom = HoverTip.OnScreen(b.ScrollBar).Bottom;
        var seen = b.Live.Where(l => OnScreen(b, l.Control).Y > top + 5 && OnScreen(b, l.Control).Y < bottom - 5).ToList();
        return last ? seen.Last() : seen.First();
    }

    private static CardBrowser Browser(out UiHost host, int w = W, int h = H, bool filters = true)
    {
        var browser = new CardBrowser(Spells, 50, filters);
        host = Host(browser, w, h);
        Draw(host, w, h);          // the boards take their look (and with it their hit area) when first drawn
        return browser;
    }

    private static T? Find<T>(Element e, Func<T, bool>? where = null) where T : Element
    {
        if (e is T t && (where is null || where(t))) return t;
        foreach (var c in e.VisualChildren)
            if (Find(c, where) is { } hit) return hit;
        return null;
    }

    private static int Count<T>(Element e) where T : Element
    {
        int n = e is T ? 1 : 0;
        foreach (var c in e.VisualChildren) n += Count<T>(c);
        return n;
    }

    private static void Move(UiHost host, Point p) => host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));

    private static void Click(UiHost host, Point p, MouseButton button = MouseButton.Left)
    {
        Move(host, p);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: button));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: button));
    }

    private static void Wheel(UiHost host, Point p, int notches) => host.Dispatch(new WindowEvent(WindowEventKind.MouseWheel, (int)p.X, (int)p.Y, Wheel: notches));
    private static void Press(UiHost host, Key key) => host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: key));
    private static void Type(UiHost host, string s) { foreach (char c in s) host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: c)); }
    private static Point Centre(Element e) => Seen.Middle(e);

    /// <summary>Where a card of the list is on the screen, the scroll taken off.</summary>
    private static Point OnScreen(CardBrowser b, Element control) => Centre(control);

    private static (int R, int G, int B) Px(byte[] img, int x, int y, int w = W) => (img[(y * w + x) * 4], img[(y * w + x) * 4 + 1], img[(y * w + x) * 4 + 2]);

    private static byte[] Draw(UiHost host, int w = W, int h = H) => Draw2DSurface.RenderRgba(w, h, c =>
    {
        c.Clear(Color.Parse(Palette.Felt).ToColorF());
        host.Layout(w, h);
        host.Render(c);
    });

    private static int Differing(byte[] a, byte[] b)
    {
        int n = 0;
        for (int i = 0; i < a.Length; i += 4)
            if (a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2]) n++;
        return n;
    }

    private static PickButton PickNamed(Element root, string text) => Find<PickButton>(root, p => p.Text == text)
        ?? throw new InvalidOperationException($"no choice named {text}");

    // ---------------------------------------------------------------- building

    [Fact]
    public void It_builds_and_lays_out_with_every_card_of_the_pack()
    {
        var browser = Browser(out var host);
        output.WriteLine($"{Spells.Count} spells in the pack, {browser.Total} cards, {browser.Shown.Count} shown, {browser.ControlCount} controls, scroll up to {browser.MaxOffset}");
        Assert.True(Spells.Count > 1000, "this is the whole pack");
        Assert.Equal(browser.Total, browser.Shown.Count);        // no filter: every card (a card with versions counts once)
        Assert.True(browser.Total > 500);
        Assert.True(browser.MaxOffset > 10_000, "a tall list");
        Assert.Equal(0, browser.Offset);
        Assert.True(browser.ScrollBar.Visibility == Visibility.Visible);

        // The whole filter row is there: the schools, the kinds, the pips and PvP only, with the box to search in.
        foreach (string text in new[] { "All schools", "Fire", "All kinds", "Blade and trap", "Any pips", "7+", "PvP only" })
            Assert.NotNull(Find<PickButton>(browser, p => p.Text == text));
        Assert.True(browser.SearchBox.RenderBounds.Width > 100);
        // The first card of the list stands under the first heading, at the top.
        var first = browser.Live.OrderBy(l => l.Control.RenderBounds.Y).ThenBy(l => l.Control.RenderBounds.X).First();
        Assert.Equal(browser.Shown[0], first.Spell);
        Assert.Contains("Fire", Find<TextBlock>(browser, t => t.Text == "Fire")?.Text ?? "");
        Assert.NotNull(host.Root);
    }

    [Fact]
    public void Without_filters_it_is_only_the_cards_and_every_version_by_itself()
    {
        var plain = Browser(out _, filters: false);
        var stacked = Browser(out _);
        Assert.Null(Find<PickButton>(plain));
        Assert.True(plain.Total > stacked.Total, "versions are cards of their own without the filter");
        Assert.Equal(Spells.Count(s => !s.ItemOnly), plain.Total);       // C7: the 78 item-only cards (granted by gear alone) are no cards of the browser
    }

    // ---------------------------------------------------------------- virtualization

    /// <summary>The most card controls that may exist at one size, all cards loaded. A 1280 x 720 window shows 6 columns and about 3 rows: this is far more than that
    /// and far less than the cards (a list that makes a control for each of the 1000 and more cards is not virtual).</summary>
    private const int Bound = 48;

    [Fact]
    public void Only_a_bounded_number_of_card_controls_exist_whatever_the_number_of_cards()
    {
        var browser = Browser(out _);
        int inTree = Count<CardControl>(browser);
        output.WriteLine($"{browser.Shown.Count} cards, {browser.ControlCount} controls, {inTree} CardControls in the tree");
        // The counter counts something (so a bound of 0 or a broken walk does not pass).
        Assert.True(inTree >= 12, $"cards are made ({inTree})");
        Assert.Equal(browser.ControlCount, inTree);
        Assert.True(inTree <= Bound, $"{inTree} card controls for {browser.Shown.Count} cards");
        Assert.True(inTree * 10 < browser.Shown.Count);
    }

    [Fact]
    public void Scrolling_through_the_whole_list_uses_the_same_controls_again_and_never_makes_more()
    {
        var browser = Browser(out var host);
        var start = browser.Live.Select(l => l.Control).ToHashSet();
        int most = browser.ControlCount, steps = 0;
        var seen = new HashSet<Spell>(ReferenceEqualityComparer.Instance);
        while (browser.Offset < browser.MaxOffset)
        {
            double before = browser.Offset;
            browser.ScrollBy(500);
            Assert.True(browser.Offset > before);
            most = Math.Max(most, browser.ControlCount);
            foreach (var live in browser.Live) seen.Add(live.Spell);
            steps++;
        }
        Draw(host);
        output.WriteLine($"{steps} steps from the top to the end: {seen.Count} cards seen through {most} controls (at most), {Count<CardControl>(browser)} in the tree");
        Assert.True(most <= Bound, $"{most} controls");
        Assert.Equal(browser.ControlCount, Count<CardControl>(browser));
        Assert.True(seen.Count > browser.Shown.Count * 0.9, "the whole list went by");
        // The controls of the first screen are the very ones that show the last (they were used again, not made again).
        Assert.True(browser.Live.Select(l => l.Control).Intersect(start).Any());
        // At the end the last card is shown, and what is shown is cards from the end.
        Assert.Contains(browser.Shown[^1], browser.Live.Select(l => l.Spell));
        // Back at the top it is the first card again.
        browser.ScrollBy(-browser.MaxOffset);
        Assert.Equal(0, browser.Offset);
        Assert.Contains(browser.Shown[0], browser.Live.Select(l => l.Spell));
        Assert.True(browser.ControlCount <= Bound);
    }

    [Fact]
    public void The_controls_in_view_are_the_cards_of_the_rows_in_view_and_no_others()
    {
        var browser = Browser(out _);
        double view = browser.ScrollBar.RenderBounds.Height, top = browser.ScrollBar.RenderBounds.Y;
        double row = CardControl.CardHeight + (ArcanaDuel.Art.NewLook.On ? 34 : 18);         // with the room under a card for its badge
        foreach (double offset in new[] { 0, 700, 5000, browser.MaxOffset })
        {
            browser.ScrollBy(offset - browser.Offset);
            Assert.Equal(offset, browser.Offset);
            foreach (var (spell, control) in browser.Live)
            {
                double y = control.RenderBounds.Y - top;
                Assert.True(y + row > browser.Offset && y < browser.Offset + view, $"{spell.Name} at {y} while looking at {browser.Offset}..{browser.Offset + view}");
            }
            Assert.True(browser.Live.Count() >= 6, "a full row is there");
        }
    }

    /// <summary>A row of cards made at once stopped the picture for up to five frames (measured 2026-12-24), so the next rows are made out of view, two cards in a frame.</summary>
    [Fact]
    public void The_next_row_is_ready_before_it_comes_into_view()
    {
        var browser = Browser(out var host);
        for (int turn = 0; turn < 40; turn++)
        {
            var before = browser.Live.Select(l => l.Spell.Id).ToList();
            for (int frames = 0; browser.Pending > 0; frames++)
            {
                int had = browser.Fills;
                host.Tick(.016);
                Assert.InRange(browser.Fills - had, 0, 2);
                Assert.True(frames < 60);
            }
            Assert.Equal(before, browser.Live.Select(l => l.Spell.Id));       // nothing changes in view
            int filled = browser.Fills;
            browser.ScrollBy(turn < 25 ? 96 : -96);
            Assert.Equal(filled, browser.Fills);
        }
        Assert.NotEmpty(browser.Ready);
        Assert.Empty(browser.Ready.Intersect(browser.Live.Select(l => l.Spell)));
        Draw(host);
        int all = Count<CardControl>(browser);
        Assert.True(browser.ControlCount == all && all <= Bound, $"{all} controls");
    }

    [Fact]
    public void A_taller_window_needs_more_controls_but_still_far_fewer_than_cards()
    {
        var browser = Browser(out _, 1920, 1080);
        output.WriteLine($"1920x1080: {browser.ControlCount} controls for {browser.Shown.Count} cards");
        Assert.True(browser.ControlCount <= 80);
        Assert.True(browser.ControlCount * 10 < browser.Shown.Count);
    }

    // ---------------------------------------------------------------- the filter

    [Fact]
    public void A_school_choice_narrows_the_list_and_the_first_choice_shows_everything_again()
    {
        var browser = Browser(out var host);
        int all = browser.Shown.Count;
        int changed = 0;
        browser.FilterChanged += () => changed++;
        Click(host, Centre(PickNamed(browser, "Fire")));
        Assert.True(browser.IsFocused, "a click on a choice gives the keys to the cards");
        Assert.Equal(1, changed);
        Assert.Equal(new[] { "fire" }, browser.PickedSchools);
        Assert.InRange(browser.Shown.Count, 20, all / 3);
        Assert.All(browser.Shown, s => Assert.True(s.SchoolId == "fire" || (!s.GoesInDecks && s.Fusion!.School == "fire")));
        Assert.All(browser.Live, l => Assert.Contains(l.Spell, browser.Shown));
        Assert.Equal(0, browser.Offset);

        Click(host, Centre(PickNamed(browser, "Ice")));
        Assert.Equal(2, browser.PickedSchools.Count);
        Click(host, Centre(PickNamed(browser, "All schools")));
        Assert.Empty(browser.PickedSchools);
        Assert.Equal(all, browser.Shown.Count);
        Assert.Equal(3, changed);
    }

    [Fact]
    public void Kinds_pips_and_pvp_only_each_narrow_the_list_and_together_narrow_it_more()
    {
        var browser = Browser(out var host);
        int all = browser.Shown.Count;
        Click(host, Centre(PickNamed(browser, "Heal")));
        int heal = browser.Shown.Count;
        Assert.InRange(heal, 5, all / 2);
        Assert.All(browser.Shown, s => Assert.Equal(CardGroup.Heal, CardFilter.GroupOf(s)));
        Click(host, Centre(PickNamed(browser, "3")));
        int heal3 = browser.Shown.Count;
        Assert.InRange(heal3, 1, heal - 1);
        Assert.All(browser.Shown, s => Assert.Equal(3, Math.Min(s.PipValue, CardFilter.ManyPips)));
        Click(host, Centre(PickNamed(browser, "All kinds")));
        Click(host, Centre(PickNamed(browser, "All schools")));
        Assert.True(browser.Shown.Count > heal3);
        Click(host, Centre(PickNamed(browser, "Any pips")));
        Click(host, Centre(PickNamed(browser, "PvP only")));
        Assert.InRange(browser.Shown.Count, 1, all - 1);
        Assert.All(browser.Shown, s => Assert.True(DeckRules.IsAllowed(s, DuelFormat.PvPAlternating, 50)));
        Click(host, Centre(PickNamed(browser, "PvP only")));
        Assert.Equal(all, browser.Shown.Count);
    }

    [Fact]
    public void Typing_in_the_search_box_narrows_the_list_and_the_cross_empties_it()
    {
        var browser = Browser(out var host);
        int all = browser.Shown.Count;
        Click(host, Centre(browser.SearchBox));
        Assert.True(browser.SearchBox.IsFocused);
        Type(host, "fire");
        Assert.Equal("fire", browser.SearchBox.Text);
        Assert.InRange(browser.Shown.Count, 5, all - 1);
        var cross = Find<Element>(browser, e => e.GetType().Name == "ClearMark")!;
        Draw(host);
        Assert.Equal(Visibility.Visible, cross.Visibility);

        Type(host, " zzzzqq");
        Assert.Empty(browser.Shown);
        Assert.True(browser.NothingShown);
        Assert.Empty(browser.Live);

        // "Show all cards" empties every choice and the search.
        var show = Find<ActionButton>(browser, b => b.Text == "Show all cards")!;
        Draw(host);
        Click(host, Centre(show));
        Assert.Equal("", browser.SearchBox.Text);
        Assert.Equal(all, browser.Shown.Count);
        Assert.False(browser.NothingShown);
        Assert.Equal(Visibility.Hidden, cross.Visibility);
        Assert.NotEmpty(browser.Live);
    }

    [Fact]
    public void ShowSchools_works_without_a_layout_and_the_list_is_built_when_there_is_room()
    {
        var browser = new CardBrowser(Spells, 50);
        browser.ShowSchools("storm", "nonsense");
        Assert.Equal(new[] { "storm" }, browser.PickedSchools);
        Assert.All(browser.Shown, s => Assert.True(s.SchoolId == "storm" || !s.GoesInDecks));
        Assert.Equal(0, browser.ControlCount);          // no room yet, so no controls
        var host = Host(browser);
        Assert.True(browser.ControlCount > 0);
        Assert.All(browser.Live, l => Assert.Contains(l.Spell, browser.Shown));
        Assert.NotNull(host.Root);
    }

    [Fact]
    public void The_school_headings_say_how_many_cards_the_filter_leaves_and_CountWords_changes_the_words()
    {
        var browser = new CardBrowser(Spells, 50) { CountWords = n => $"{n} here" };
        browser.ShowSchools("life");
        Host(browser);
        int life = browser.Shown.Count(s => s.SchoolId == "life");
        Assert.Contains(Seen.Words(browser), t => t == $"{life} here");
        Assert.Contains(Seen.Words(browser), t => t == "Life");
        Assert.Equal("1 card", CardBrowser.CountText(1));
        Assert.Equal("12 cards", CardBrowser.CountText(12));
    }

    // ---------------------------------------------------------------- the mouse and the keys

    [Fact]
    public void A_click_on_a_card_says_which_one_also_after_a_scroll_and_a_right_click_has_its_own_event()
    {
        var browser = Browser(out var host);
        Spell? left = null, right = null;
        browser.CardClicked += s => left = s;
        browser.CardRightClicked += s => right = s;
        foreach (double offset in new[] { 0.0, 1234.0 })
        {
            browser.ScrollBy(offset - browser.Offset);
            Draw(host);
            var live = browser.Live.Where(l => OnScreen(browser, l.Control).Y > HoverTip.OnScreen(browser.ScrollBar).Y + 20
                && OnScreen(browser, l.Control).Y < HoverTip.OnScreen(browser.ScrollBar).Bottom - 20).ToList();
            Assert.NotEmpty(live);
            var (spell, control) = live[live.Count / 2];
            (left, right) = (null, null);
            Click(host, OnScreen(browser, control));
            Assert.Same(spell, left);
            Click(host, OnScreen(browser, control), MouseButton.Right);
            Assert.Same(spell, right);
        }
    }

    [Fact]
    public void The_mouse_over_a_card_rings_it_and_its_tip_says_what_it_does()
    {
        var browser = Browser(out var host);
        browser.ScrollBy(700);
        var (spell, control) = InView(browser);
        var at = OnScreen(browser, control);
        Assert.False(string.IsNullOrWhiteSpace(control.ToolTip as string));
        Assert.Contains(CardText.For(spell).Kind, (string)control.ToolTip!, StringComparison.Ordinal);
        int x = (int)HoverTip.OnScreen(control).X - 2, y = (int)at.Y;      // the ring stands 3 to 1 pixels outside the card's edge
        var before = Draw(host);
        Move(host, at);
        var over = Draw(host);
        var (br, bg, bb) = Px(before, x, y);
        var (r, g, b) = Px(over, x, y);
        output.WriteLine($"beside the card: {br},{bg},{bb} -> {r},{g},{b}");
        Assert.True(r > 200 && g > 200 && b > 190, "the ring is the paper colour");
        Assert.False(br > 200 && bg > 200 && bb > 190);
        Move(host, new Point(5, 5));
        var (r2, g2, b2) = Px(Draw(host), x, y);
        Assert.False(r2 > 200 && g2 > 200 && b2 > 190, "the ring goes when the mouse leaves");
    }

    [Fact]
    public void After_a_wheel_turn_the_card_that_is_now_under_the_mouse_is_the_hovered_one()
    {
        var browser = Browser(out var host);
        var (_, first) = InView(browser);
        var at = OnScreen(browser, first);
        Move(host, at);
        Assert.True(first.IsMouseOver);
        Wheel(host, at, -2);                       // the mouse does not move, the cards do
        Assert.Equal(192, browser.Offset);
        Assert.False(first.IsMouseOver, "the card that left is not hovered any more");
        var under = browser.Live.Single(l => l.Control.IsMouseOver);
        var b = under.Control.RenderBounds;
        Assert.True(b.Left <= at.X && at.X < b.Right && b.Top - browser.Offset <= at.Y && at.Y < b.Bottom - browser.Offset, "and it is the one under the mouse");
    }

    [Fact]
    public void The_wheel_the_arrow_keys_and_the_scroll_bar_scroll()
    {
        var browser = Browser(out var host);
        Draw(host);
        var inList = new Point(500, 400);
        Wheel(host, inList, -1);
        Assert.Equal(96, browser.Offset);
        Wheel(host, inList, -3);
        Assert.Equal(96 * 4, browser.Offset);
        Wheel(host, inList, 2);
        Assert.Equal(96 * 2, browser.Offset);
        Wheel(host, inList, 50);
        Assert.Equal(0, browser.Offset);
        Wheel(host, Centre(PickNamed(browser, "Fire")), -2);          // over the filter row the wheel still moves the list
        Assert.Equal(192, browser.Offset);
        browser.ScrollBy(-192);

        // Over the search box, the keys of the box go to the box and the arrows go to the list.
        Click(host, Centre(browser.SearchBox));
        Press(host, Key.Down);
        Assert.Equal(96, browser.Offset);
        Press(host, Key.Up);
        Assert.Equal(0, browser.Offset);
        // A click on the list's own place gives it the keys.
        Click(host, new Point(500, 400));
        Assert.True(browser.IsFocused);
        Press(host, Key.Down);
        Press(host, Key.Down);
        Assert.Equal(192, browser.Offset);
        browser.ScrollToEdge(end: true);
        Assert.Equal(browser.MaxOffset, browser.Offset);
        browser.PageBy(-1);
        Assert.True(browser.Offset < browser.MaxOffset - 400);
        browser.ScrollToEdge(end: false);
        Assert.Equal(0, browser.Offset);
    }

    [Fact]
    public void The_scroll_bar_thumb_is_dragged_with_the_implicit_capture_and_a_click_beside_it_pages()
    {
        var browser = Browser(out var host);
        Draw(host);
        var bar = browser.ScrollBar.RenderBounds;
        var x = bar.X + bar.Width / 2;
        // The thumb is at the top: press on it, drag far down, move outside the bar on the way (the capture keeps the moves), release.
        double thumbTop = bar.Y + 10;
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)x, (int)thumbTop));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)x, (int)thumbTop, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)(x - 300), (int)(thumbTop + 100)));
        double part = browser.Offset;
        Assert.True(part > 0, $"{part}");
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)(x - 300), (int)(bar.Bottom + 200)));
        Assert.Equal(browser.MaxOffset, browser.Offset);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)(x - 300), (int)(bar.Bottom + 200), Button: MouseButton.Left));
        // After the release the moves are not caught any more.
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)x, (int)thumbTop));
        Assert.Equal(browser.MaxOffset, browser.Offset);

        // Now the thumb is at the bottom: a click above it pages up.
        double before = browser.Offset;
        Click(host, new Point(x, bar.Y + 20));
        Assert.True(browser.Offset < before);
        Assert.InRange(before - browser.Offset, 400, 700);
    }

    [Fact]
    public void A_resize_keeps_the_card_that_was_at_the_top_there()
    {
        var browser = Browser(out var host);
        browser.ScrollBy(3000);
        Draw(host);
        double top = browser.ScrollBar.RenderBounds.Y;
        Spell Topmost() => browser.Live.OrderBy(l => Math.Abs(l.Control.RenderBounds.Y - top - browser.Offset)).ThenBy(l => l.Control.RenderBounds.X).First().Spell;
        var before = Topmost();
        host.Layout(1700, 800);
        Assert.NotEmpty(browser.Live);
        var after = Topmost();
        output.WriteLine($"{before.Name} -> {after.Name}");
        Assert.Equal(before.SchoolId, after.SchoolId);
        Assert.True(Math.Abs(Array.IndexOf(browser.Shown.ToArray(), before) - Array.IndexOf(browser.Shown.ToArray(), after)) < 12);
        Assert.True(browser.ControlCount <= Bound + 20);
    }

    [Fact]
    public void A_badge_is_put_on_a_card_and_refreshed()
    {
        var browser = Browser(out var host);
        browser.BadgeOf = s => s.PipValue == 0 ? "free" : null;
        browser.RefreshBadges();
        Draw(host);
        var badged = Count<TextBlock>(browser);
        Assert.True(badged > 0);
        Assert.Contains(Seen.Words(browser), t => t == "free");
        browser.BadgeOf = null;
        browser.RefreshBadges();
        Draw(host);
        Assert.Null(Find<TextBlock>(browser, t => t.Text == "free" && t.RenderBounds.Width > 0 && IsShown(t)));
    }

    private static bool IsShown(Element e)
    {
        for (var p = e; p is not null; p = p.Parent)
            if (p.Visibility != Visibility.Visible) return false;
        return true;
    }

    // ---------------------------------------------------------------- the helpers other pages use

    [Fact]
    public void SchoolMark_is_a_round_patch_of_the_school_colour_with_its_mark_or_a_ring()
    {
        var known = CardBrowser.SchoolMark("fire", 40);
        Assert.Equal(40, known.Width);
        Assert.Equal(40, known.Height);
        Assert.IsType<SchoolMarkGlyph>(known.Child);
        Assert.False(known.IsHitTestVisible);
        Assert.Equal(6, known.Margin.Right);
        var odd = CardBrowser.SchoolMark("no-such-school", 40);
        Assert.NotNull(odd.Child);
        Assert.IsNotType<SchoolMarkGlyph>(odd.Child);

        // Drawn: the patch has its own colour in the middle (the glyph is small, so look beside it) and nothing outside the circle.
        var root = new Canvas { Background = GlTheme.Brush(Palette.Felt) };
        foreach (var (mark, x) in new[] { (known, 20.0), (odd, 100.0) })
        {
            Canvas.SetLeft(mark, x);
            Canvas.SetTop(mark, 20);
            root.Children.Add(mark);
        }
        var img = Draw2DSurface.RenderRgba(160, 80, c => { var h = new UiHost { Root = root }; h.Layout(160, 80); h.Render(c); });
        var corner = Px(img, 20 + 1, 20 + 1, 160);              // outside the circle: still the felt
        Assert.InRange(Math.Abs(corner.Item1 - 0x1f) + Math.Abs(corner.Item2 - 0x4a) + Math.Abs(corner.Item3 - 0x4c), 0, ArcanaDuel.Art.NewLook.On ? 8 : 0);       // the soft edge of the ink reaches a little there
        int fire = 0, ring = 0;
        for (int y = 22; y < 58; y++)
            for (int x = 22; x < 58; x++) { var (r, g, b) = Px(img, x, y, 160); if (r > 150 && g < 140 && b < 120) fire++; }
        for (int y = 22; y < 58; y++)
            for (int x = 102; x < 138; x++) { var (r, g, b) = Px(img, x, y, 160); if (Math.Abs(r - 0x1f) + Math.Abs(g - 0x4a) + Math.Abs(b - 0x4c) > 30) ring++; }
        output.WriteLine($"fire patch pixels {fire}, ring patch pixels {ring}");
        Assert.True(fire > 300, $"{fire}");
        Assert.True(ring > 300, $"{ring}");
    }

    [Fact]
    public void ShowCardOnHover_makes_the_whole_card_only_when_it_is_wanted_and_stands_it_beside_the_element()
    {
        var spell = Spells.First(s => s.SchoolId == "fire" && s.Effects.Count > 0);
        var target = new Probe(80, 30, (_, _) => { });
        CardBrowser.ShowCardOnHover(target, spell, 50);
        var tip = Assert.IsType<HoverTip>(target.ToolTip);
        Assert.Null(tip.Content);            // not made yet
        var root = new Canvas();
        Canvas.SetLeft(target, 600);
        Canvas.SetTop(target, 100);
        root.Children.Add(target);
        var host = Host(root);
        host.Root = root;
        // Make it as the host does at the first draw: measured (the wait counts from the first frame).
        tip.Measure(new Size(W, H));
        Assert.True(tip.IsReady);
        var card = Assert.IsType<CardControl>(tip.Content);
        Assert.Equal(spell.Name, card.Title);
        tip.Arrange(new Rect(0, 0, 0, 0));
        Assert.True(card.RenderBounds.Right <= target.RenderBounds.Left + 0.5, "to the left of the element");
        Assert.Equal(target.RenderBounds.Top, card.RenderBounds.Top);
    }

    [Fact]
    public void SchoolPick_is_a_choice_with_the_mark_before_the_name()
    {
        var pick = CardBrowser.SchoolPick("death");
        Assert.Equal("Death", pick.Text);
        Assert.IsType<StackPanel>(pick.Child);
        Assert.Equal(2, ((StackPanel)pick.Child!).Children.Count);
        Assert.IsType<Border>(((StackPanel)pick.Child).Children[0]);
        var host = Host(pick);
        Assert.True(pick.RenderBounds.Width > 40);
        Assert.NotNull(host.Root);
    }

    // ---------------------------------------------------------------- looks

    [Fact]
    public void It_draws_the_cards_the_headings_and_the_filter_row_and_a_scroll_draws_something_else()
    {
        var browser = Browser(out var host);
        var top = Draw(host);
        browser.ScrollBy(2000);
        var later = Draw(host);
        int differ = Differing(top, later);
        output.WriteLine($"{differ} pixels differ after 2000 px of scroll");
        Assert.True(differ > 100_000);
        // The cards are not the felt: most of the list's area is painted.
        var bar = browser.ScrollBar.RenderBounds;
        int painted = 0, total = 0;
        for (int y = (int)bar.Y; y < (int)bar.Bottom; y += 4)
            for (int x = 40; x < 1200; x += 4) { total++; if (Px(later, x, y) != (0x1f, 0x4a, 0x4c)) painted++; }
        Assert.True(painted > total / 2, $"{painted} of {total}");
    }

    [Fact]
    public void A_card_that_is_scrolled_halfway_out_is_clipped_to_the_list()
    {
        var browser = Browser(out var host);
        browser.ScrollBy(150);        // a card row is 282 high: the first row is cut at the top
        var img = Draw(host);
        var bar = browser.ScrollBar.RenderBounds;
        // The strip just above the list is the filter row's: the cards must not have painted a card colour over the row above the list's top.
        int above = 0;
        for (int y = (int)bar.Y - 6; y < (int)bar.Y - 1; y++)
            for (int x = 30; x < 1200; x++) if (Px(img, x, y) != (0x1f, 0x4a, 0x4c) && Px(img, x, y) != (0x16, 0x3a, 0x3c)) above++;
        output.WriteLine($"{above} stray pixels above the list");
        Assert.True(above < 400, $"{above}");
    }

    // ---------------------------------------------------------------- the page

    [Fact]
    public void The_page_builds_and_counts_the_cards_and_shows_what_is_picked()
    {
        var page = new CardPage(Spells, 50, SampleContent.StarterPack);
        var host = Host(page);
        Draw(host);
        int others = Spells.Count(s => s.Version is not null);
        output.WriteLine(page.Count);
        Assert.Equal($"{page.Browser.Total} cards, and {others} other versions of them", page.Count);
        Assert.Equal(page.Browser.Total, page.Browser.Shown.Count);
        Assert.Contains(Seen.Words(page), t => t == "All cards");
        Click(host, Centre(PickNamed(page, "Fire")));
        Assert.Equal($"{page.Browser.Shown.Count} of {page.Browser.Total} cards", page.Count);
        Assert.True(page.Browser.IsFocused || host.FocusedElement is not null);
    }

    [Fact]
    public void The_page_raises_Closed_and_CreateDeckWanted_and_takes_the_menu_and_Esc()
    {
        var page = new CardPage(Spells, 50);
        var host = Host(page);
        Draw(host);
        var heard = new List<string>();
        page.Closed += () => heard.Add("closed");
        page.CreateDeckWanted += school => heard.Add($"deck:{school ?? "none"}");
        Click(host, Centre(page.BackButton));
        Click(host, Centre(page.CreateDeckButton));
        Click(host, Centre(PickNamed(page, "Storm")));
        Click(host, Centre(page.CreateDeckButton));
        Click(host, Centre(PickNamed(page, "Ice")));          // two schools: no one school to make a deck for
        Click(host, Centre(page.CreateDeckButton));
        Assert.Equal(new[] { "closed", "deck:none", "deck:storm", "deck:none" }, heard);

        // Esc with nobody to take it to the menu is Closed; with a listener it is the menu.
        heard.Clear();
        Press(host, Key.Escape);
        Assert.Equal(new[] { "closed" }, heard);
        page.MenuWanted += () => heard.Add("menu");
        Press(host, Key.Escape);
        Assert.Equal(new[] { "closed", "menu" }, heard);
    }

    [Fact]
    public void A_click_on_a_card_shows_it_large_with_its_words_and_Esc_or_a_click_takes_it_away()
    {
        var page = new CardPage(Spells, 50, SampleContent.StarterPack);
        var host = Host(page);
        var closed = 0;
        page.Closed += () => closed++;
        Draw(host);
        var (spell, control) = InView(page.Browser);
        Click(host, OnScreen(page.Browser, control));
        Assert.True(page.LargeShown);
        Draw(host);
        Assert.NotNull(Find<TextBlock>(page, t => t.Text == CardText.For(spell).Title && t.FontSize == 32));
        Assert.Contains(Seen.Words(page), t => t == "Click or press Esc to go back to the cards.");
        Assert.True(Count<CardControl>(page) > page.Browser.ControlCount, "the large card is a card of its own");

        // The list does not move behind it, and Esc takes the card away without leaving the page.
        Press(host, Key.Down);
        Assert.Equal(0, page.Browser.Offset);
        Press(host, Key.Escape);
        Assert.False(page.LargeShown);
        Assert.Equal(0, closed);
        Draw(host);
        Press(host, Key.Down);
        Assert.Equal(96, page.Browser.Offset);               // the cards have the keys again

        // A click away from the card takes it away too.
        var next = InView(page.Browser, last: true);
        Click(host, OnScreen(page.Browser, next.Control));
        Assert.True(page.LargeShown);
        Draw(host);
        Click(host, new Point(30, 650));
        Assert.False(page.LargeShown);
        Assert.Equal(0, closed);
    }

    [Fact]
    public void A_card_with_versions_shows_a_choice_of_them_in_the_large_view()
    {
        var page = new CardPage(Spells, 50);
        var host = Host(page);
        var (spell, _) = page.Browser.Shown.Select(s => (s, page.Browser.VersionsOf(s))).First(x => x.Item2.Count > 1);
        page.ShowLarge(spell);
        Draw(host);
        var picks = new List<PickButton>();
        void Walk(Element e) { if (e is PickButton p && p.Text.StartsWith("Version ", StringComparison.Ordinal)) picks.Add(p); foreach (var c in e.VisualChildren) Walk(c); }
        Walk(page);
        Assert.Equal(page.Browser.VersionsOf(spell).Count, picks.Count);
        Assert.Single(picks, p => p.On);
        var other = picks.First(p => !p.On);
        Click(host, Centre(other));
        Draw(host);
        Assert.True(page.LargeShown);
        Assert.True(picks.Count > 0);
    }

    [Fact]
    public void The_signs_button_shows_the_sign_list_and_a_card_with_minions_shows_their_cards_on_a_right_click()
    {
        var page = new CardPage(Spells, 50, SampleContent.StarterPack);
        var host = Host(page);
        Draw(host);
        Click(host, Centre(page.SignsButton));
        Assert.True(page.LargeShown);
        Draw(host);
        if (Seen.New) Assert.Contains("What the signs on the cards mean", Seen.Words(page));
        Element signList = Seen.New ? Seen.Parts(page).OfType<PaperView.Back>().Last(b => !b.IsList).Parent! : Find<SignList>(page)!;
        Assert.NotNull(signList);
        var seen = HoverTip.OnScreen(signList);
        output.WriteLine($"the signs at 1280x720 stand at {seen}");
        Assert.True(seen.Left >= 0 && seen.Right <= W + 0.5 && seen.Top >= 0 && seen.Bottom <= H + 0.5, $"{seen}");
        Press(host, Key.Escape);
        Assert.False(page.LargeShown);

        var minions = Spells.First(s => s.Summons.Any());
        page.ShowMinions(minions);
        Assert.True(page.LargeShown);
        page.HideLarge();
        var plain = Spells.First(s => !s.Summons.Any());
        page.ShowMinions(plain);
        Assert.False(page.LargeShown);              // nothing for a card without minions
    }

    // ---------------------------------------------------------------- the sign list

    [Fact]
    public void The_sign_list_builds_with_every_sign_every_school_and_the_examples()
    {
        var list = new SignList();
        var host = Host(list, 1920, 1080);
        int signs = Count<SignText>(list);
        output.WriteLine($"{signs} sign lines");
        Assert.True(signs >= 11 + CardSigns.Legend.Count + 7);
        Assert.Contains(Seen.Words(list), t => t == "What the signs on the cards mean");
        Assert.Contains(Seen.Words(list), t => t == CardSigns.Legend[0].Meaning);
        Assert.Contains(Seen.Words(list), t => t == "540 Fire damage");
        Assert.True(list.RenderBounds.Width > 400 && list.RenderBounds.Width < 1920, $"{list.RenderBounds}");
        Assert.True(list.RenderBounds.Height < 1080);
        var img = Draw(host);
        var (r, g, b) = Px(img, (int)Centre(list).X, (int)list.RenderBounds.Y + 6);
        Assert.True(r > 200 && g > 190 && b > 150, "parchment");
        Assert.NotNull(host.Root);
    }

    [Fact]
    public void No_text_of_the_three_pages_names_another_game()
    {
        var words = new List<string>();
        void Walk(Element e)
        {
            if (e is TextBlock t) words.Add(t.Text);
            if (e is PaperView.Back paper) words.AddRange(paper.Words);
            if (e is ActionButton b) words.Add(b.Text);
            if (e is PickButton p) words.Add(p.Text);
            if (e.ToolTip is string tip) words.Add(tip);
            foreach (var c in e.VisualChildren) Walk(c);
        }
        var page = new CardPage(Spells, 50, SampleContent.StarterPack);
        var host = Host(page);
        Walk(page);
        page.ShowSigns();
        Draw(host);
        Walk(page);
        Assert.True(words.Count > 50);
        Assert.DoesNotContain(words, w => w.Contains("wizard" + "101", StringComparison.OrdinalIgnoreCase));
    }

    // ---------------------------------------------------------------- how fast

    /// <summary>The frame time of the browser with every card, drawn off screen while it scrolls: not a promise (machines differ) but a loud alarm for a list that has
    /// stopped being virtual or a scroll that lays the whole page out again. Set <c>LANEF_OUT</c> to a folder to also write the proof picture.</summary>
    [Fact]
    public void Scrolling_every_card_stays_a_cheap_frame()
    {
        const int frames = 120;
        var browser = Browser(out var host);
        var page = new CardPage(Spells, 50, SampleContent.StarterPack);
        double stepsMax = browser.MaxOffset;
        double msColdWheel = 0, msColdFast = 0, msColdFill = 0, msWarm = 0, msStill = 0;
        string? outDir = Environment.GetEnvironmentVariable("LANEF_OUT");

        Draw2DSurface.RenderRgba(W, H, canvas =>
        {
            void Frame() { canvas.Clear(Color.Parse(Palette.Felt).ToColorF()); host.Render(canvas); }
            Frame();                                        // the first screen: fonts and the frame's own pieces are warm
            // Cold, wheel speed: a notch (96 px) a frame straight down from the top, so every card drawn is one that was never drawn before.
            var watch = Stopwatch.StartNew();
            for (int f = 0; f < frames; f++) { browser.ScrollBy(96); Frame(); }
            canvas.Flush();
            msColdWheel = watch.Elapsed.TotalMilliseconds / frames;
            // Cold, fast: far down the list, 150 px a frame (a new row every other frame); the fill and place of the new cards is timed apart.
            browser.ScrollBy(20000 - browser.Offset);
            Frame();
            watch.Restart();
            long fill = 0;
            for (int f = 0; f < frames; f++)
            {
                long t = Stopwatch.GetTimestamp();
                browser.ScrollBy(150);
                fill += Stopwatch.GetTimestamp() - t;
                Frame();
            }
            canvas.Flush();
            msColdFast = watch.Elapsed.TotalMilliseconds / frames;
            msColdFill = fill * 1000.0 / Stopwatch.Frequency / frames;
            // Warm: the same stretch again, back and forth (cards drawn before: their pieces are cached).
            watch.Restart();
            for (int f = 0; f < frames; f++) { browser.ScrollBy((f % 40 < 20 ? -1 : 1) * 150); Frame(); }
            canvas.Flush();
            msWarm = watch.Elapsed.TotalMilliseconds / frames;
            // Standing still: only the drawing of the cards in view.
            watch.Restart();
            for (int f = 0; f < frames; f++) Frame();
            canvas.Flush();
            msStill = watch.Elapsed.TotalMilliseconds / frames;
        });
        output.WriteLine($"MEASURED {browser.Shown.Count} cards, {browser.ControlCount} controls, {frames} frames each at {W}x{H} (scroll range {stepsMax}): " +
            $"cold wheel (96 px a frame, never-drawn cards) {msColdWheel:F2} ms/frame; cold fast (150 px a frame) {msColdFast:F2} ms/frame, of which filling and placing new cards {msColdFill:F2}; " +
            $"warm (cards drawn before, 150 px a frame) {msWarm:F2} ms/frame; standing still {msStill:F2} ms/frame");
        Assert.True(Math.Max(msColdWheel, msColdFast) < 250, $"{msColdWheel} / {msColdFast} ms a frame");
        Assert.True(browser.ControlCount <= Bound);

        if (outDir is not null)
        {
            Directory.CreateDirectory(outDir);
            var small = Host(new CardPage(Spells, 50), W, H);
            PngWriter.WriteFile(Path.Combine(outDir, "laneF-cardpage-1280.png"), Draw(small), W, H);
            var pageHost = Host(page, 1920, 1080);
            PngWriter.WriteFile(Path.Combine(outDir, "laneF-cardpage-top.png"), Draw(pageHost, 1920, 1080), 1920, 1080);
            page.Browser.ScrollBy(3300);
            PngWriter.WriteFile(Path.Combine(outDir, "laneF-cardpage-scrolled.png"), Draw(pageHost, 1920, 1080), 1920, 1080);
            PngWriter.WriteFile(Path.Combine(outDir, "laneF-cardbrowser.png"), Draw(host), W, H);
            page.Browser.ShowSchools("fire");
            var spell = page.Browser.Shown[3];
            page.ShowLarge(spell);
            PngWriter.WriteFile(Path.Combine(outDir, "laneF-cardpage-large.png"), Draw(pageHost, 1920, 1080), 1920, 1080);
            page.HideLarge();
            page.ShowSigns();
            PngWriter.WriteFile(Path.Combine(outDir, "laneF-signlist.png"), Draw(pageHost, 1920, 1080), 1920, 1080);
        }
    }
}
