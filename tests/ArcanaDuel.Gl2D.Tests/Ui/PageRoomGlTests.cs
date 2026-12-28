using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>[0.8.4.4, walk of a whole run] The Linux twin of the WPF <c>PageRoomScreenTests</c>: the pages that had too little room. Nothing on top of anything else, nothing outside the board or the window;
/// also the health on the page of a lost run and the two lines of a creature's name.</summary>
[Collection("GlSounds")]
public sealed class PageRoomGlTests
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Quiet(Action body)
    {
        Sketch.Answer = _ => true;
        try { body(); } finally { Sketch.Answer = null; }
    }

    private static UiHost Mount(Element page, int w, int h)
    {
        var host = new UiHost(Fonts) { Root = page };
        Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });
        return host;
    }

    private static List<T> All<T>(Element e) where T : Element
    {
        var found = new List<T>();
        void Walk(Element x) { if (x is T t) found.Add(t); foreach (var c in x.VisualChildren) Walk(c); }
        Walk(e);
        return found;
    }

    private static Rect Box(Element e) => HoverTip.OnScreen(e);

    private static bool Meet(Rect a, Rect b) => a.Left < b.Right - 0.5 && b.Left < a.Right - 0.5 && a.Top < b.Bottom - 0.5 && b.Top < a.Bottom - 0.5;

    private static bool Holds(Rect outer, Rect inner) => inner.Left >= outer.Left - 0.5 && inner.Top >= outer.Top - 0.5 && inner.Right <= outer.Right + 0.5 && inner.Bottom <= outer.Bottom + 0.5;

    /// <summary>What stands on a page as one thing: a button, a card, the tile of a wizard, or words outside of those.</summary>
    private static List<(string Name, Rect Box)> Parts(Element page, IReadOnlyDictionary<string, Element>? tiles = null)
    {
        var found = new List<(string, Rect)>();
        void Walk(Element e)
        {
            if (e.Visibility != Visibility.Visible) return;
            string? name = e switch
            {
                ActionButton b => $"button {b.Text}",
                CardControl c => $"card {c.Title}",
                TextBlock { Text.Length: > 0 } t => $"words '{t.Text}'",
                _ => tiles?.FirstOrDefault(t => ReferenceEquals(t.Value, e)).Key,
            };
            if (name is not null) { found.Add((name, Box(e))); return; }
            foreach (var c in e.VisualChildren) Walk(c);
        }
        Walk(page);
        return found;
    }

    private static void EverythingHasItsRoom(Element page, double w, double h, string what, IReadOnlyDictionary<string, Element>? tiles = null)
    {
        if (Seen.New) { Seen.EverythingHasItsRoom(page, w, h, what); return; }
        var board = All<StickerBorder>(page).Single(b => b.Width == RunParts.StageWidth && b.Height == RunParts.StageHeight);
        var parts = Parts(board, tiles);
        var inside = Box(board);
        foreach (var (name, box) in parts)
        {
            Assert.True(Holds(new Rect(0, 0, w, h), box), $"{what}, {w}x{h}: {name} {box} is not inside the window");
            Assert.True(Holds(inside, box), $"{what}, {w}x{h}: {name} {box} runs over the edge of the board {inside}");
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
    public void A_pack_with_a_surprise_kind_has_room_for_every_kind_the_cards_and_the_note(int w, int h, int cards) => Quiet(() =>
    {
        var (run, offer) = cards == 4 ? ShotStates.SurprisePack(Pack) : ShotStates.StoryPack(Pack);
        Assert.Equal(cards, offer.PackCount);
        Assert.Contains(offer.PackChoices!, o => !o.IsUniversal && !o.IsSchool);             // the third row is there
        var page = new RewardPickPage(offer, run.Level, run, Pack);
        int notes = 0;
        foreach (string kind in offer.PackChoices!.Select(o => o.Kind).ToArray())
        {
            Mount(page, w, h);
            page.PackKindButtons[kind].Tap();
            Assert.Equal(kind, page.ChosenKind);
            foreach (var to in Enum.GetValues<CardDestination>())
            {
                page.ChooseDestination(to);
                Mount(page, w, h);
                EverythingHasItsRoom(page, w, h, $"the {kind} pack to {to}");
                if (page.WhyNote.Length > 0) notes++;
            }
        }
        Assert.True(notes > 0, "no kind had a card that stays in the collection: the long note was never on the page");
    });

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    public void One_card_of_three_and_the_start_pack_have_room_for_the_places_and_the_note(int w, int h) => Quiet(() =>
    {
        var (run, _) = ShotStates.SurprisePack(Pack);
        var cards = run.Deck!.Cards.Select(c => Pack.Spell(c.SpellId)).ToArray();
        foreach (var offer in new[] { new RewardOffer(false, cards.Take(3).ToArray(), null), new RewardOffer(true, cards.Take(5).ToArray(), null) })
            foreach (var to in Enum.GetValues<CardDestination>())
            {
                var page = new RewardPickPage(offer, run.Level, run, Pack, to);
                Mount(page, w, h);
                EverythingHasItsRoom(page, w, h, $"{offer.Cards.Count} cards to {to}");
                if (to == CardDestination.MainDeck) Assert.NotEqual("", page.WhyNote);
            }
    });

    // ---- finding 5: four against four ----

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    public void The_page_before_a_fight_of_four_against_four_shows_everybody_whole(int w, int h) => Quiet(() =>
    {
        foreach (var (run, node) in ShotStates.FourAgainstFour(Pack).Take(12))
        {
            var page = new RunEventPage(run, node, Pack);
            Mount(page, w, h);
            Assert.Equal(8, page.SeatTiles.Count);
            EverythingHasItsRoom(page, w, h, $"node {node.Id}", page.SeatTiles);
            foreach (var (id, tile) in page.SeatTiles)
                foreach (var words in All<TextBlock>(tile)) Assert.True(Holds(Box(tile), Box(words)), $"'{words.Text}' runs out of {id}");
        }
    });

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    public void The_party_page_before_a_fight_scrolls_what_has_no_room_and_its_button_stands_on_nothing(int w, int h) => Quiet(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "RoosterCat", new DuelChoices(), out _)!;
        int seen = 0;
        foreach (var (name, view, cards) in RogueShots.Rooms(RogueShots.CoopView(), Pack).Where(r => r.View.Ahead is not null))
        {
            seen++;
            var page = RogueScreens.CoopFight(view, 0, lobby, cards);
            Mount(page, w, h);
            if (Seen.New && page.List is null)            // everybody has room on this page
            {
                Assert.True(page.Buttons.ContainsKey("EventFight"));
                Seen.EverythingHasItsRoom(page, w, h, name);
                continue;
            }
            var fight = Box(page.Buttons["EventFight"]);
            var seats = Box(page.Scroll);
            Assert.True(Holds(new Rect(0, 0, w, h), fight) && Holds(new Rect(0, 0, w, h), seats), $"{name}: the button {fight} or the list {seats} is outside the window");
            Assert.False(Meet(fight, seats), $"{name}: the button {fight} stands on the list {seats}");
            foreach (var part in Parts(page.Scroll.Content!)) Assert.True(part.Box.Right <= seats.Right + 0.5, $"{name}: {part.Name} is wider than the list");
        }
        Assert.True(seen >= 5);
    });

    // ---- finding 9: a name of two lines ----

    /// <summary>The middle of what is drawn in the light colour of the words, in each half of the box.</summary>
    [Fact]
    public void A_creatures_name_of_two_lines_has_both_lines_in_the_middle_of_its_tile() => Quiet(() =>
    {
        var tile = RunParts.FoeTile(new FightSeatInfo("fire", 50, "The Unbearable Ant", null, null, false), 168, "Regular");
        const int w = 200, h = 330;
        var host = new UiHost(Fonts) { Root = tile };
        byte[] px = Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });
        var name = Box(All<TextBlock>(tile).Single(t => t.Text == "The Unbearable Ant"));
        double Middle(double top, double bottom)
        {
            int left = w, right = -1;
            for (int y = (int)top; y < (int)bottom; y++)
                for (int x = (int)Box(tile).Left + 8; x < (int)Box(tile).Right - 8; x++)
                    if (px[(y * w + x) * 4] > 190 && px[(y * w + x) * 4 + 1] > 190 && px[(y * w + x) * 4 + 2] > 150) { left = Math.Min(left, x); right = Math.Max(right, x); }
            Assert.True(right > left, "no words were drawn");
            return (left + right) / 2.0;
        }
        double middle = Box(tile).Left + Box(tile).Width / 2, half = (name.Top + name.Bottom) / 2;
        Assert.InRange(Middle(name.Top, half) - middle, -3, 3);
        Assert.InRange(Middle(half, name.Bottom) - middle, -3, 3);
    });

    // ---- finding 4: watching ----

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    public void A_watched_duel_keeps_its_ring_and_a_whole_Stop_watching_however_long_the_sentence_is(int w, int h) => Quiet(() =>
    {
        double Ring(string title)
        {
            using var session = ShotStates.FledFight(Pack).Play(Pack);
            var screen = new DuelScreen();
            var host = new UiHost(Fonts) { Root = screen };
            host.Layout(w, h);
            screen.Watch(session, PlaySpeed.Instant, title, () => { });
            Assert.DoesNotContain(All<ActionButton>(screen), b => b.Text is "Cast" or "Cancel" && b.Visibility == Visibility.Visible);
            var wall = System.Diagnostics.Stopwatch.StartNew();
            while (!screen.InfoText.StartsWith("Waiting for", StringComparison.Ordinal) && wall.Elapsed.TotalSeconds < 10) { host.Tick(0.016); Thread.Sleep(1); }
            Assert.StartsWith("Waiting for", screen.InfoText);
            host.Layout(w, h);
            var ring = All<CircleView>(screen).Single();
            Assert.True(ring.RenderBounds.Height > h * 0.6, $"the ring is {ring.RenderBounds.Height:0} high in {h}");
            var stop = Box(All<ActionButton>(screen).Single(b => b.Text == "Stop watching"));
            var said = Box(All<TextBlock>(screen).Single(t => t.Text.StartsWith("You are watching", StringComparison.Ordinal)));
            var window = new Rect(0, 0, w, h);
            Assert.True(Holds(window, stop) && stop.Width >= 100, $"Stop watching {stop} is not whole in {w}x{h}");
            Assert.True(Holds(window, said), $"the words {said} are not in {w}x{h}");
            Assert.False(Meet(said, stop), $"the words {said} run into the button {stop}");
            Assert.DoesNotContain(All<DuelPipSchoolPicker>(screen), p => p.Visibility == Visibility.Visible);        // a choice of the person who plays
            Assert.True(stop.Bottom > h - 40, $"there is empty room under the button {stop}");
            screen.Stop();
            return ring.RenderBounds.Height;
        }
        double crowded = Ring("Hosty the Unbreakable and Guesty the Magnificent against " + string.Join(", ", Enumerable.Repeat("Three Small Accountants in a Coat", 6)));
        Assert.Equal(Ring("Hosty against Guesty"), crowded, 1);
    });

    // ---- finding 6: a lost run ----

    [Fact]
    public void The_page_of_a_lost_run_shows_no_health_left_and_that_of_a_cleared_floor_what_there_is() => Quiet(() =>
    {
        string[] Words(Element page) { Mount(page, 1280, 720); return Seen.Words(page).SelectMany(t => t.Split('\n')).ToArray(); }
        RogueRun run = Runs.New(7, "fire", 1);
        int max = RunGear.MaxHealth(run);
        string Health(int now, int most) => Seen.New ? $"{now:N0} of {most:N0}" : $"Health {now} of {most}";       // the new page has it beside the red bar
        Assert.Contains(Health(0, max), Words(new RunOverPage(run, cleared: false, floorsCleared: 0)));
        Assert.Contains(Health(run.Health, max), Words(new RunOverPage(run, cleared: true, floorsCleared: 1)));

        var view = RogueShots.CoopView() with { Phase = RoguePhase.Over };
        string end = Seen.New ? " health" : "", mine = Health(view.Me.Health, RunGear.MaxHealth(view.Me)) + end, gone = Health(0, RunGear.MaxHealth(view.Me)) + end;
        var fell = Words(RogueScreens.CoopOver(view with { Fell = true }, 0, () => { }));
        Assert.Contains(gone, fell);
        Assert.DoesNotContain(mine, fell);
        Assert.All(view.Party, m => Assert.DoesNotContain(fell, t => t.StartsWith(Seen.New ? $"{m.MaxHealth:N0} of" : $"Health {m.MaxHealth} of", StringComparison.Ordinal)));
        Assert.DoesNotContain(fell, t => t.Contains("back after the next win", StringComparison.Ordinal));
        Assert.Contains(mine, Words(RogueScreens.CoopOver(view with { Cleared = true }, 0, () => { })));
    });

    // ---- finding 8: the deck editor ----

    /// <summary>A deck editor of a run with every card of the pool new.</summary>
    private static DeckEditor AllNew()
    {
        var pool = Pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly).ToDictionary(s => s.Id, _ => 1);
        return new DeckEditor(Pack, ShotStates.CreatureDeck(Pack), 180, pool, _ => { }, newCards: pool.Keys.ToArray());
    }

    [Fact]
    public void The_star_of_a_new_card_covers_no_letter_of_its_name() => Quiet(() =>
    {
        var editor = AllNew();
        Mount(editor, 1920, 1080);
        int seen = 0;
        foreach (var (spell, tile) in editor.Browser.Live)
        {
            Assert.True(editor.Browser.IsStarred(spell));
            var star = Box(All<Element>(tile).Single(e => e.GetType().Name == "StarGlyph"));
            var names = new List<Rect>();
            if (Seen.New)                 // the lines of the name as the new card draws them
            {
                star = new(star.X + star.Width * .18, star.Y, star.Width * .82, star.Height);      // as low as a name only its leg reaches, and that begins there
                var card = Box(All<CardControl>(tile).Single());
                double k = card.Width / CardControl.CardWidth;
                var board = new LookBoard(null!);
                foreach (var (text, y, size) in ArcanaDuel.Art.Look.CardLook.NameLines(board, spell.Name))
                    names.Add(new Rect(card.X + (CardControl.CardWidth - board.Wide(text, size)) / 2 * k, card.Y + y * k, board.Wide(text, size) * k, size * k));
            }
            else names.Add(Box(All<OutlineText>(tile).Single(t => t.Text == spell.Name)));
            Assert.All(names, name => Assert.False(Meet(star, name), $"the star {star} is on the name {name} of {spell.Name}"));
            seen++;
        }
        Assert.True(seen >= 12);
    });

    [Fact]
    public void The_Spells_button_of_a_deck_line_leaves_room_after_the_name() => Quiet(() =>
    {
        var editor = AllNew();
        Mount(editor, 1280, 720);
        int seen = 0;
        foreach (var (spell, _) in editor.Listed)
            if (editor.SpellsButtonOf(spell.Id) is { } button)
            {
                if (Seen.New)
                {
                    // The name is cut before the board: what is drawn of it ends there, on the same line.
                    var line = Seen.The(editor, "Listed" + spell.Id);
                    Assert.True(Box(button).Left > Box(line).Left + 60 && Holds(Box(line), Box(button)), $"{spell.Name}: the board {Box(button)} is not at the end of its line {Box(line)}");
                    string shown = Seen.Words(line).Single(t => t.StartsWith(spell.Name[..3], StringComparison.Ordinal));
                    double k = Box(line).Width / line.Width, from = Box(line).Left + 84 * k;
                    double wide = Math.Min(line.Width - 88 - 216, Fonts.Atlas(true, 22).Measure(shown, kern: true).Width);        // longer names are drawn smaller
                    Assert.True(from + wide * k <= Box(button).Left + 1, $"'{shown}' runs into the board of {spell.Name}");
                    seen++;
                    continue;
                }
                var name = ((DockPanel)button.Parent!).Children.OfType<DeckPage.Trimmed>().Single();
                Assert.True(Box(name).Right + 4 <= Box(button).Left, $"'{name.Shown}' ends at {Box(name).Right:0.#}, the button begins at {Box(button).Left:0.#}");
                seen++;
            }
        Assert.True(seen >= 8);
    });
}
