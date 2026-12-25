using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

public class CardPageTests
{
    private static readonly (int W, int H)[] Sizes = { (1280, 720), (2560, 1040) };

    private static IReadOnlyList<Spell> Pack => SampleContent.StarterPack.Spells;

    /// <summary>C7 ruling (recorded): the "All cards" list does NOT show the item cards (the 78 item-only spells, granted by gear alone): they are no cards to own or to put in a deck.
    /// The page is still opened with the whole pack, so that the list's own filter is what leaves them out. (The large card of any spell, an item card too, is still drawn.)</summary>
    private static IReadOnlyList<Spell> Listed => Pack.Where(s => !s.ItemOnly).ToArray();

    /// <summary>What the list shows: one card for all versions of it.</summary>
    private static IReadOnlyList<Spell> Stacks => Listed.Where(s => s.Version is null).ToArray();

    private static int Families(Func<Spell, bool> fits) => Listed.Where(fits).Select(s => s.Family).Distinct().Count();

    /// <summary>Made-up cards: the pack's own again and again under new names.</summary>
    private static Spell[] Many(int count) => Enumerable.Range(0, count).Select(i =>
    {
        var s = Listed[i % Listed.Count];
        return new Spell($"{s.Id}.{i}", $"{s.Name} {i}", s.SchoolId, s.PipCost, s.Accuracy, s.Mode, s.Effects) { CasterEffects = s.CasterEffects };
    }).ToArray();

    private static CardPage Open(IReadOnlyList<Spell> spells, double w, double h)
    {
        var page = new CardPage(spells, 50);
        Sta.Layout(page, w, h);
        return page;
    }

    /// <summary>A key as the window would send it: down the tree first, then up. Needs a presentation source, not a window.</summary>
    private static void Press(CardPage page, Key key, UIElement? on = null)
    {
        using var source = new HwndSource(new HwndSourceParameters("keys") { WindowStyle = 0, Width = 10, Height = 10 });
        (on ?? page.Browser).RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        page.UpdateLayout();
    }

    private static void Click(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });

    private static void Wheel(CardPage page, int delta)
    {
        page.Browser.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = UIElement.MouseWheelEvent });
        page.UpdateLayout();
    }

    private static StartScreen.PickButton Pick(CardPage page, string text) =>
        Sta.Descendants(page).OfType<StartScreen.PickButton>()
            .Single(p => p.Text == text);

    private static bool Says(CardPage page, string text) => Sta.Descendants(page).OfType<TextBlock>().Any(t => t.Text == text && Seen(t));

    private static bool Seen(DependencyObject? d)
    {
        for (; d is not null; d = VisualTreeHelper.GetParent(d))
            if (d is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    /// <summary>The cards that are completely inside the list area, found from where the real controls are on the page.</summary>
    private static IEnumerable<Spell> WhollyInView(CardPage page)
    {
        var view = Sta.Descendants(page.Browser).OfType<Canvas>().First(c => c.ClipToBounds);
        return page.Browser.Live.Where(l =>
        {
            var at = l.Control.TranslatePoint(new Point(), view);
            return at.Y >= 0 && at.X >= 0 && at.Y + l.Control.ActualHeight <= view.ActualHeight && at.X + l.Control.ActualWidth <= view.ActualWidth;
        }).Select(l => l.Spell);
    }

    [Fact]
    public void Every_card_can_be_reached_with_the_wheel_and_shows_its_own_name()
    {
        Sta.Run(() =>
        {
            foreach (var (w, h) in Sizes)
            {
                var page = Open(Pack, w, h);
                var seen = new HashSet<string>();
                while (true)
                {
                    foreach (var spell in WhollyInView(page)) seen.Add(spell.Id);
                    foreach (var (spell, control) in page.Browser.Live)
                        Assert.Equal(spell.Name, Sta.Descendants(control).OfType<CardControl>().Single().Title);
                    if (page.Browser.Offset >= page.Browser.MaxOffset) break;
                    Wheel(page, -120);
                }
                Assert.Equal(Stacks.Select(s => s.Id).Order(), seen.Order());
            }
        });
    }

    [Fact]
    public void With_800_cards_only_the_rows_in_view_and_three_beside_it_are_controls()
    {
        Sta.Run(() =>
        {
            var cards = Many(800);
            foreach (var (w, h, most) in new[] { (1280, 720, 24 + 3 * 6), (2560, 1040, 65 + 3 * 13) })
            {
                var page = Open(cards, w, h);
                var seen = new HashSet<string>();
                int steps = 0;
                do
                {
                    foreach (var (spell, _) in page.Browser.Live) seen.Add(spell.Id);
                    Press(page, Key.PageDown);
                    Assert.True(++steps < 300);
                }
                while (page.Browser.Offset < page.Browser.MaxOffset);
                foreach (var (spell, _) in page.Browser.Live) seen.Add(spell.Id);

                Assert.Equal(800, seen.Count);
                Assert.True(page.Browser.ControlCount <= most, $"{page.Browser.ControlCount} controls at {w}x{h}");
                Assert.Equal(page.Browser.ControlCount, Sta.Descendants(page).OfType<CardControl>().Count());
            }
        });
    }

    /// <summary>A row of 13 cards made at once stopped the picture for five frames and more (measured 2026-12-24), so the next rows are made out of view, two cards in a frame.</summary>
    [Fact]
    public void The_next_row_is_ready_before_it_comes_into_view()
    {
        Sta.Run(() =>
        {
            var page = Open(Pack, 1280, 720);
            var browser = page.Browser;
            for (int turn = 0; turn < 40; turn++)
            {
                var before = browser.Live.Select(l => l.Spell.Id).ToList();
                for (int frames = 0; browser.Pending > 0; frames++)
                {
                    int had = browser.Fills;
                    browser.PrepareSome();
                    Assert.InRange(browser.Fills - had, 1, 2);
                    Assert.True(frames < 60);
                }
                Assert.Equal(before, browser.Live.Select(l => l.Spell.Id));       // nothing changes in view
                int filled = browser.Fills;
                Wheel(page, turn < 25 ? -120 : 120);
                Assert.Equal(filled, browser.Fills);
                foreach (var (spell, control) in browser.Live) Assert.Equal(spell.Name, Sta.Descendants(control).OfType<CardControl>().Single().Title);
            }
            Assert.NotEmpty(browser.Ready);
            Assert.Empty(browser.Ready.Intersect(browser.Live.Select(l => l.Spell)));
        });
    }

    [Fact]
    public void Keys_scroll_and_Esc_closes()
    {
        Sta.Run(() =>
        {
            var page = Open(Pack, 1280, 720);
            int closed = 0;
            page.Closed += () => closed++;

            Press(page, Key.Down);
            double line = page.Browser.Offset;
            Assert.True(line > 0);
            Press(page, Key.Up);
            Assert.Equal(0, page.Browser.Offset);
            Press(page, Key.PageDown);
            Assert.True(page.Browser.Offset > line);
            Press(page, Key.PageUp);
            Assert.Equal(0, page.Browser.Offset);
            Press(page, Key.End);
            Assert.Equal(page.Browser.MaxOffset, page.Browser.Offset);
            Assert.Contains(page.Browser.Shown[^1], WhollyInView(page));
            Press(page, Key.Home);
            Assert.Equal(0, page.Browser.Offset);

            Assert.Equal(0, closed);
            Press(page, Key.Escape);
            Assert.Equal(1, closed);
        });
    }

    [Fact]
    public void Filters_and_search_show_the_right_cards_and_count_and_start_at_the_top()
    {
        Sta.Run(() =>
        {
            var page = Open(Pack, 1280, 720);
            // A fusion belongs to its own school and to the one whose wizards make it.
            int fire = Families(s => s.SchoolId == "fire" || (!s.GoesInDecks && s.Fusion!.School == "fire")), star = Families(s => s.SchoolId == "star");
            Assert.True(Says(page, $"{Stacks.Count} cards, and {Listed.Count - Stacks.Count} other versions of them"));
            Press(page, Key.End);

            Click(Pick(page, "Fire"));
            page.UpdateLayout();
            Assert.Equal(0, page.Browser.Offset);
            Assert.True(Says(page, $"{fire} of {Stacks.Count} cards"));
            Assert.All(page.Browser.Live, l => Assert.Equal("fire", l.Spell.SchoolId));
            Assert.True(Pick(page, "Fire").On);
            Assert.False(Pick(page, "All schools").On);

            Click(Pick(page, "Star"));
            Assert.Equal(fire + star, page.Browser.Shown.Count);
            Click(Pick(page, "Fire"));
            Assert.Equal(star, page.Browser.Shown.Count);
            Click(Pick(page, "All schools"));
            Assert.Equal(Stacks.Count, page.Browser.Shown.Count);

            Click(Pick(page, "PvP only"));
            Assert.Equal(Families(s => DeckRules.IsAllowed(s, DuelFormat.PvPAlternating, 50)), page.Browser.Shown.Count);
            Click(Pick(page, "0"));
            Click(Pick(page, "Shield"));
            Assert.Equal(Families(s => DeckRules.IsAllowed(s, DuelFormat.PvPAlternating, 50) && s.PipCost == 0 && CardFilter.GroupOf(s) == CardGroup.Shield), page.Browser.Shown.Count);

            var search = Sta.Descendants(page).OfType<TextBox>().Single();
            search.Text = "no card says this";
            page.UpdateLayout();
            Assert.Empty(page.Browser.Live);
            Assert.True(Says(page, "No card fits all of that."));
            var show = Sta.Descendants(page).OfType<ActionButton>().Single(b => (string)b.Content == "Show all cards");
            show.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            page.UpdateLayout();
            Assert.Equal("", search.Text);
            Assert.Equal(Stacks.Count, page.Browser.Shown.Count);
            Assert.False(Says(page, "No card fits all of that."));
            Assert.NotEmpty(page.Browser.Live);
        });
    }

    [Fact]
    public void Each_school_starts_with_its_heading_above_its_first_card()
    {
        Sta.Run(() =>
        {
            var page = Open(Pack, 2560, 1040);
            foreach (string school in Pack.Select(s => s.SchoolId).Distinct())
            {
                Click(Pick(page, "All schools"));
                Click(Pick(page, char.ToUpperInvariant(school[0]) + school[1..]));
                page.UpdateLayout();
                int own = page.Browser.Shown.Count(s => s.SchoolId == school);
                var name = Sta.Descendants(page).OfType<TextBlock>().Single(t => Seen(t) && t.FontSize == 22 && t.Text == char.ToUpperInvariant(school[0]) + school[1..]);
                var count = Sta.Descendants((DependencyObject)name.Parent).OfType<TextBlock>().Single(t => t.Text == CardBrowser.CountText(own));
                double bottom = count.TranslatePoint(new Point(0, count.ActualHeight), page).Y;
                Assert.All(page.Browser.Live.Where(l => l.Spell.SchoolId == school), l => Assert.True(l.Control.TranslatePoint(new Point(), page).Y >= bottom));
            }
        });
    }

    [Fact]
    public void A_click_shows_the_card_large_with_its_words_and_Esc_goes_back_to_the_list_first()
    {
        Sta.Run(() =>
        {
            var page = Open(Pack, 1280, 720);
            int closed = 0;
            page.Closed += () => closed++;
            foreach (var spell in new[] { page.Browser.Live.First().Spell, page.Browser.Live.Last().Spell })
            {
                Click(page.Browser.Live.Single(l => l.Spell == spell).Control);
                page.UpdateLayout();
                var info = CardText.For(spell);
                foreach (var line in info.Lines) Assert.True(Says(page, line.Text));
                Assert.True(Says(page, info.Accuracy));
                double before = page.Browser.Offset;
                Press(page, Key.PageDown);
                Assert.Equal(before, page.Browser.Offset);
                Press(page, Key.Escape);
                Assert.False(Says(page, "Click or press Esc to go back to the cards."));
            }
            Assert.Equal(0, closed);
        });
    }

    /// <summary>The large card and its words must fit the smallest window, for every card.</summary>
    [Fact]
    public void Every_large_card_fits_at_1280x720()
    {
        Sta.Run(() =>
        {
            var page = Open(Pack, 1280, 720);
            foreach (var spell in Pack)
            {
                page.ShowLarge(spell);
                page.UpdateLayout();
                var card = Sta.Descendants(page).OfType<CardControl>().Single(c => c.LayoutTransform is ScaleTransform);
                FrameworkElement row = (FrameworkElement)((FrameworkElement)card.Parent).Parent;
                Assert.True(row.ActualHeight <= 700 && row.ActualWidth <= 1240, $"{spell.Name}: {row.ActualWidth}x{row.ActualHeight}");
                Press(page, Key.Escape);
            }
        });
    }

    [Fact]
    public void The_owner_can_put_a_badge_on_a_card_and_it_follows_the_card()
    {
        Sta.Run(() =>
        {
            var page = Open(Pack, 1280, 720);
            var marked = page.Browser.Shown[0];
            string text = "2 of 3";
            page.Browser.BadgeOf = s => s == marked ? text : null;
            page.Browser.RefreshBadges();
            page.UpdateLayout();
            Assert.True(Says(page, "2 of 3"));
            Press(page, Key.End);
            Assert.False(Says(page, "2 of 3"));
            text = "3 of 3";
            Press(page, Key.Home);
            page.Browser.RefreshBadges();
            Assert.True(Says(page, "3 of 3"));
        });
    }

    [Fact]
    public void A_resize_keeps_the_top_card_in_view()
    {
        Sta.Run(() =>
        {
            var page = Open(Many(800), 2560, 1040);
            for (int i = 0; i < 6; i++) Press(page, Key.PageDown);
            var top = page.Browser.Live.Select(l => l.Spell).OrderBy(s => page.Browser.Shown.ToList().IndexOf(s)).First();
            Sta.Layout(page, 1280, 720);
            Assert.Contains(top, page.Browser.Live.Select(l => l.Spell));
            Assert.True(page.Browser.Offset > 0);
        });
    }
}
