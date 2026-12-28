using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>[0.8.4.4, walk of a whole run] Pages that had too little room: the pack with a surprise kind, a fight of four against four, a watched duel, the star on a new card and the "Spells" button of
/// a deck line. The tests look at where the parts of the page stand: nothing on top of anything else, nothing outside the board or the window. Also the health on the page of a lost run.</summary>
public sealed class PageRoomScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); } finally { Sketch.Answer = null; }
    });

    private static Rect Box(FrameworkElement root, FrameworkElement e) => e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize));

    private static bool Meet(Rect a, Rect b) => a.Left < b.Right - 0.5 && b.Left < a.Right - 0.5 && a.Top < b.Bottom - 0.5 && b.Top < a.Bottom - 0.5;

    private static bool Holds(Rect outer, Rect inner) => inner.Left >= outer.Left - 0.5 && inner.Top >= outer.Top - 0.5 && inner.Right <= outer.Right + 0.5 && inner.Bottom <= outer.Bottom + 0.5;

    /// <summary>What stands on a page as one thing: a button, a card, the tile of a wizard, or words outside of those.</summary>
    private static List<(string Name, Rect Box)> Parts(FrameworkElement page)
    {
        var found = new List<(string, Rect)>();
        void Walk(DependencyObject d)
        {
            if (d is UIElement { IsVisible: false, Visibility: not Visibility.Visible }) return;
            string id = d is FrameworkElement f ? AutomationProperties.GetAutomationId(f) : "";
            string? name = d switch
            {
                ButtonBase b => $"button {AutomationProperties.GetAutomationId(b)}",
                CardControl c => $"card {c.Title}",
                TextBlock { Text.Length: > 0 } t => $"words '{t.Text}'",
                _ => id.StartsWith("Foe_", StringComparison.Ordinal) || id.StartsWith("Mate_", StringComparison.Ordinal) ? id : null,
            };
            if (name is not null) { found.Add((name, Box(page, (FrameworkElement)d))); return; }
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) Walk(System.Windows.Media.VisualTreeHelper.GetChild(d, i));
        }
        Walk(page);
        return found;
    }

    private static void EverythingHasItsRoom(FrameworkElement page, double w, double h, string what)
    {
        if (ArcanaDuel.Art.NewLook.On) { Sta.EverythingHasItsRoom(page, w, h, what); return; }
        var parts = Parts(page);
        var board = Sta.Descendants(page).OfType<StickerBorder>().Single(b => b.Width == RunParts.StageWidth && b.Height == RunParts.StageHeight);
        var inside = Box(page, board);
        foreach (var (name, box) in parts)
        {
            Assert.True(Holds(new Rect(0, 0, w, h), box), $"{what}, {w}x{h}: {name} {box} is not inside the window");
            Assert.True(box.Bottom < inside.Top || Holds(inside, box), $"{what}, {w}x{h}: {name} {box} runs over the edge of the board {inside}");
        }
        for (int i = 0; i < parts.Count; i++)
            for (int j = i + 1; j < parts.Count; j++)
                Assert.False(Meet(parts[i].Box, parts[j].Box), $"{what}, {w}x{h}: {parts[i].Name} {parts[i].Box} and {parts[j].Name} {parts[j].Box} are on top of each other");
    }

    // ---- findings 2 and 3: a pack with a surprise kind ----

    [Theory]
    [InlineData(1280, 720, 4)]
    [InlineData(1920, 1080, 4)]
    [InlineData(1280, 720, 5)]
    [InlineData(1920, 1080, 5)]
    public void A_pack_with_a_surprise_kind_has_room_for_every_kind_the_cards_and_the_note(double w, double h, int cards) => Quiet(() =>
    {
        var (run, offer) = cards == 4 ? ShotStates.SurprisePack(Pack) : ShotStates.StoryPack(Pack);
        Assert.Equal(cards, offer.PackCount);
        Assert.Contains(offer.PackChoices!, o => !o.IsUniversal && !o.IsSchool);             // the third row is there
        var page = new RewardPickPage(offer, run.Level, run, Pack);
        int notes = 0;
        foreach (string kind in offer.PackChoices!.Select(o => o.Kind).ToArray())
        {
            Sta.Layout(page, w, h);
            Sta.Descendants(page).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == $"RewardPack_{kind}").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(kind, page.ChosenKind);
            foreach (var to in Enum.GetValues<CardDestination>())
            {
                page.ChooseDestination(to);
                Sta.Layout(page, w, h);
                EverythingHasItsRoom(page, w, h, $"the {kind} pack to {to}");
                if (page.WhyNote.Length > 0) notes++;
            }
        }
        Assert.True(notes > 0, "no kind had a card that stays in the collection: the long note was never on the page");
    });

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    public void One_card_of_three_and_the_start_pack_have_room_for_the_places_and_the_note(double w, double h) => Quiet(() =>
    {
        var (run, _) = ShotStates.SurprisePack(Pack);
        var cards = run.Deck!.Cards.Select(c => Pack.Spell(c.SpellId)).ToArray();
        foreach (var offer in new[] { new RewardOffer(false, cards.Take(3).ToArray(), null), new RewardOffer(true, cards.Take(5).ToArray(), null) })
            foreach (var to in Enum.GetValues<CardDestination>())
            {
                var page = new RewardPickPage(offer, run.Level, run, Pack, to);
                Sta.Layout(page, w, h);
                EverythingHasItsRoom(page, w, h, $"{offer.Cards.Count} cards to {to}");
                if (to == CardDestination.MainDeck) Assert.NotEqual("", page.WhyNote);
            }
    });

    // ---- finding 5: four against four ----

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    public void The_page_before_a_fight_of_four_against_four_shows_everybody_whole(double w, double h) => Quiet(() =>
    {
        foreach (var (run, node) in ShotStates.FourAgainstFour(Pack).Take(12))
        {
            var page = new RunEventPage(run, node, Pack);
            Sta.Layout(page, w, h);
            Assert.Equal(8, Sta.Ids(page, "Foe_").Length + Sta.Ids(page, "Mate_").Length);
            EverythingHasItsRoom(page, w, h, $"node {node.Id}");
            foreach (var tile in Sta.Descendants(page).OfType<FrameworkElement>().Where(t => AutomationProperties.GetAutomationId(t) is var id && (id.StartsWith("Foe_") || id.StartsWith("Mate_"))))
                foreach (var words in Sta.Descendants(tile).OfType<TextBlock>().Where(t => t.Text.Length > 0))
                    Assert.True(Holds(Box(page, tile), Box(page, words)) && words.DesiredSize.Width <= tile.Width, $"'{words.Text}' runs out of its tile");
        }
    });

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    public void The_party_page_before_a_fight_scrolls_what_has_no_room_and_its_button_stands_on_nothing(double w, double h) => Quiet(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "RoosterCat", new DuelChoices(), out _)!;
        int seen = 0;
        foreach (var (name, view, cards) in RogueShots.Rooms(RogueShots.CoopView(), Pack).Where(r => r.View.Ahead is not null))
        {
            seen++;
            var page = RogueScreens.CoopFight(view, 0, lobby, cards);
            Sta.Layout(page, w, h);
            var fight = Box(page, Sta.Descendants(page).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == "EventFight"));
            if (ArcanaDuel.Art.NewLook.On && !Sta.Descendants(page).OfType<ScrollViewer>().Any())            // everybody has room on this page
            {
                Sta.EverythingHasItsRoom(page, w, h, name);
                continue;
            }
            var list = ArcanaDuel.Art.NewLook.On ? Sta.Descendants(page).OfType<ScrollViewer>().First() : page.Scroll;
            var seats = Box(page, list);
            Assert.True(Holds(new Rect(0, 0, w, h), fight) && Holds(new Rect(0, 0, w, h), seats), $"{name}: the button {fight} or the list {seats} is outside the window");
            Assert.False(Meet(fight, seats), $"{name}: the button {fight} stands on the list {seats}");
            foreach (var part in Parts((FrameworkElement)list.Content)) Assert.True(part.Box.Right <= list.ViewportWidth + 0.5, $"{name}: {part.Name} is wider than the list");
        }
        Assert.True(seen >= 5);
    });

    // ---- finding 4: watching ----

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    public void A_watched_duel_keeps_its_ring_and_a_whole_Stop_watching_however_long_the_sentence_is(double w, double h) => Quiet(() =>
    {
        double Ring(string title)
        {
            using var session = ShotStates.FledFight(Pack).Play(Pack);
            var screen = new DuelScreen();
            Sta.Layout(screen, w, h);
            screen.Watch(session, PlaySpeed.Instant, title, () => { });
            Assert.Equal(new[] { "StopWatching" }, ((Panel)System.Windows.Media.VisualTreeHelper.GetParent(Sta.Descendants(screen).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == "StopWatching"))).Children.OfType<UIElement>().Where(e => e.Visibility == Visibility.Visible).Select(AutomationProperties.GetAutomationId));
            Assert.True(Sta.Pump(() => screen.InfoText.StartsWith("Waiting for", StringComparison.Ordinal), TimeSpan.FromSeconds(10)), "nobody was waited for");
            Sta.Layout(screen, w, h);
            var ring = Sta.Descendants(screen).OfType<CircleView>().Single();
            Assert.True(ring.ActualHeight > h * 0.6, $"the ring is {ring.ActualHeight:0} high in {h}");
            var stop = Box(screen, Sta.Descendants(screen).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == "StopWatching"));
            var words = Sta.Descendants(screen).OfType<TextBlock>().Single(t => t.Text.StartsWith("You are watching", StringComparison.Ordinal));
            var said = Box(screen, words);
            var window = new Rect(0, 0, w, h);
            Assert.True(Holds(window, stop) && stop.Width >= 100, $"Stop watching {stop} is not whole in {w}x{h}");
            var clip = LayoutInformation.GetLayoutClip((FrameworkElement)System.Windows.Media.VisualTreeHelper.GetParent(Sta.Descendants(screen).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == "StopWatching")));
            Assert.True(clip is null, "the row of buttons is cut");
            Assert.True(Holds(window, said), $"the words {said} are not in {w}x{h}");
            Assert.False(Meet(said, stop), $"the words {said} run into the button {stop}");
            Assert.Equal(TextTrimming.CharacterEllipsis, words.TextTrimming);
            Assert.DoesNotContain(Sta.Descendants(screen).OfType<PipSchoolPicker>(), p => p.Visibility == Visibility.Visible);        // a choice of the person who plays
            Assert.True(stop.Bottom > h - 40, $"there is empty room under the button {stop}");
            screen.Stop();
            return ring.ActualHeight;
        }
        double crowded = Ring("Hosty the Unbreakable and Guesty the Magnificent against " + string.Join(", ", Enumerable.Repeat("Three Small Accountants in a Coat", 6)));
        Assert.Equal(Ring("Hosty against Guesty"), crowded, 1);
    });

    // ---- finding 6: a lost run ----

    [Fact]
    public void The_page_of_a_lost_run_shows_no_health_left_and_that_of_a_cleared_floor_what_there_is() => Quiet(() =>
    {
        string[] Words(FrameworkElement page) { Sta.Layout(page, 1280, 720); return Sta.Words(page).ToArray(); }
        var run = Runs.New(7, "fire", 1);
        int max = RunGear.MaxHealth(run);
        string Health(int now, int most) => ArcanaDuel.Art.NewLook.On ? $"{now:N0} of {most:N0}" : $"Health {now} of {most}";       // the new page has it beside the red bar
        Assert.Contains(Health(0, max), Words(new RunOverPage(run, cleared: false, floorsCleared: 0)));
        Assert.Contains(Health(run.Health, max), Words(new RunOverPage(run, cleared: true, floorsCleared: 1)));

        var view = RogueShots.CoopView() with { Phase = RoguePhase.Over };
        string end = ArcanaDuel.Art.NewLook.On ? " health" : "", mine = Health(view.Me.Health, RunGear.MaxHealth(view.Me)) + end, gone = Health(0, RunGear.MaxHealth(view.Me)) + end;
        var fell = Words(RogueScreens.CoopOver(view with { Fell = true }, 0, () => { }));
        Assert.Contains(gone, fell);
        Assert.DoesNotContain(mine, fell);
        Assert.All(view.Party, m => Assert.DoesNotContain(fell, t => t.StartsWith(ArcanaDuel.Art.NewLook.On ? $"{m.MaxHealth:N0} of" : $"Health {m.MaxHealth} of", StringComparison.Ordinal)));
        Assert.DoesNotContain(fell, t => t.Contains("back after the next win", StringComparison.Ordinal));
        Assert.Contains(mine, Words(RogueScreens.CoopOver(view with { Cleared = true }, 0, () => { })));
    });

    // ---- finding 8: the deck editor ----

    /// <summary>A deck editor of a run with every card of the pool new, wide enough to show many of them.</summary>
    private static DeckEditor AllNew()
    {
        var pool = Pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly).ToDictionary(s => s.Id, _ => 1);
        return new DeckEditor(Pack, ShotStates.CreatureDeck(Pack), 180, pool, _ => { }, newCards: pool.Keys.ToArray());
    }

    [Fact]
    public void The_star_of_a_new_card_covers_no_letter_of_its_name() => Quiet(() =>
    {
        var editor = AllNew();
        Sta.Layout(editor, 1920, 1080);
        int seen = 0;
        foreach (var (spell, tile) in editor.Browser.Live)
        {
            Assert.True(editor.Browser.IsStarred(spell));
            var star = Box(editor, Sta.Descendants(tile).OfType<System.Windows.Shapes.Path>().Single(p => AutomationProperties.GetAutomationId(p) == "NewCardStar"));
            var names = new List<Rect>();
            if (ArcanaDuel.Art.NewLook.On)                 // the lines of the name as the new card draws them
            {
                star = new(star.X + star.Width * .18, star.Y, star.Width * .82, star.Height);      // as low as a name only its leg reaches, and that begins there
                var card = Box(editor, Sta.Descendants(tile).OfType<CardControl>().Single());
                double k = card.Width / CardControl.CardWidth;
                var board = new LookBoard(null!, null);
                foreach (var (text, y, size) in ArcanaDuel.Art.Look.CardLook.NameLines(board, spell.Name))
                    names.Add(new Rect(card.X + (CardControl.CardWidth - board.Wide(text, size)) / 2 * k, card.Y + y * k, board.Wide(text, size) * k, size * k));
            }
            else names.Add(Box(editor, Sta.Descendants(tile).OfType<OutlineText>().Single(t => t.Text == spell.Name)));
            Assert.NotEmpty(names);
            Assert.All(names, name => Assert.False(Meet(star, name), $"the star {star} is on the name {name} of {spell.Name}"));
            seen++;
        }
        Assert.True(seen >= (ArcanaDuel.Art.NewLook.On ? 10 : 12), $"only {seen} cards were looked at");
    });

    [Fact]
    public void The_Spells_button_of_a_deck_line_leaves_room_after_the_name() => Quiet(() =>
    {
        var editor = AllNew();
        Sta.Layout(editor, 1280, 720);
        int seen = 0;
        foreach (var button in Sta.Descendants(editor).OfType<FrameworkElement>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith("Spells", StringComparison.Ordinal)))
        {
            if (ArcanaDuel.Art.NewLook.On)
            {
                // The name is cut before the board: what is drawn of it ends there, on the same line.
                var place = Sta.Descendants(editor).OfType<PaperSpot>().Single(s => AutomationProperties.GetAutomationId(s) == "Listed" + AutomationProperties.GetAutomationId(button)["Spells".Length..].TrimStart('_'));
                var (row, board) = (Box(editor, place), Box(editor, button));
                Assert.True(board.Left > row.Left + 60 && Holds(row, board), $"the board {board} is not at the end of its line {row}");
                string full = Pack.Spell(AutomationProperties.GetAutomationId(place)["Listed".Length..]).Name, shown = Sta.Said(place).Split('\n').Single(t => t.StartsWith(full[..3], StringComparison.Ordinal));
                double k = row.Width / place.Width, wide = Math.Min(place.Width - 88 - 216, new LookBoard(null!, null).TextWide(shown, 22, true));        // longer names are drawn smaller
                Assert.True(row.Left + 84 * k + wide * k <= board.Left + 1, $"'{shown}' runs into the board of {full}");
                seen++;
                continue;
            }
            var line = (DockPanel)System.Windows.Media.VisualTreeHelper.GetParent(button);
            var name = line.Children.OfType<TextBlock>().Last();
            Assert.True(Box(editor, name).Right + 4 <= Box(editor, button).Left, $"'{name.Text}' ends at {Box(editor, name).Right:0.#}, the button begins at {Box(editor, button).Left:0.#}");
            seen++;
        }
        Assert.True(seen >= 8);
    });
}
