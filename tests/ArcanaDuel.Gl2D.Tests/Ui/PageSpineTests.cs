using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The page spine of Phase C (Lane P1): the title screen, the sign-in page and the start screen, the coming-soon board and the router that walks them.</summary>
[Collection("GlSounds")]
public class PageSpineTests : IDisposable
{
    private const int W = 1280, H = 720;
    private readonly ITestOutputHelper output;
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wd-spine-" + Guid.NewGuid().ToString("N"));

    public PageSpineTests(ITestOutputHelper output) => this.output = output;

    public void Dispose()
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (IOException) { }
    }

    private static readonly UiFonts Fonts = UiFonts.Lato();

    // ---------------------------------------------------------------- helpers

    private static byte[] Draw(UiHost host, int w = W, int h = H) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static UiHost Host(Element root) => new(Fonts) { Root = root };

    private static (int R, int G, int B) Px(byte[] img, int x, int y, int w = W) => (img[(y * w + x) * 4], img[(y * w + x) * 4 + 1], img[(y * w + x) * 4 + 2]);

    private static void Click(UiHost host, Point p)
    {
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: MouseButton.Left));
    }

    private static Point Centre(Element e) => Seen.Middle(e);

    /// <summary>Where an element is drawn: its laid-out box carried through every scale box above it (a column shrunk by a short window).</summary>
    private static Rect OnScreen(Element e)
    {
        var r = e.RenderBounds;
        for (var p = e.Parent; p is not null; p = p.Parent)
            if (p is ScaleBox sb) r = sb.ToScreen(r);
        return r;
    }

    /// <summary>The middle of where an element is drawn.</summary>
    private static Point At(Element e) => Seen.New ? Centre(e) : Centre(OnScreen(e));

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

    /// <summary>How many pixels of a box differ from the felt (something is drawn there).</summary>
    private static int Marks(byte[] img, Rect box, int w = W)
    {
        int n = 0;
        for (int y = (int)box.Top; y < (int)box.Bottom; y++)
            for (int x = (int)box.Left; x < (int)box.Right; x++)
            {
                var (r, g, b) = Px(img, x, y, w);
                if (Math.Abs(r - 0x1f) + Math.Abs(g - 0x4a) + Math.Abs(b - 0x4c) > 40) n++;
            }
        return n;
    }

    // ---------------------------------------------------------------- the title screen

    [Fact]
    public void Title_builds_and_draws_gold_letters_over_the_ring_and_the_seven_medallions()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var title = new TitleScreen("1.2.3");
        var img = Draw(Host(title));
        // The big gold words stand in the middle top (pixels that are yellow: red and green high, blue low).
        int gold = 0;
        for (int y = 160; y < 280; y++)
            for (int x = 330; x < 950; x++)
            {
                var (r, g, b) = Px(img, x, y);
                if (r > 200 && g > 180 && b < 90) gold++;
            }
        output.WriteLine($"gold pixels in the title words: {gold}");
        Assert.True(gold > 6000, $"gold {gold}");
        Assert.Equal(4, title.Others.Count);
        Assert.Equal(new[] { "Play with others", "Schools", "Change player", "Quit" }, title.Others.Select(b => b.Text));
    }

    [Fact]
    public void Title_boards_and_keys_raise_their_events()
    {
        var title = new TitleScreen("1");
        var host = Host(title);
        Draw(host);
        var heard = new List<string>();
        title.PlayWanted += () => heard.Add("play");
        title.OthersWanted += () => heard.Add("others");
        title.SchoolsWanted += () => heard.Add("schools");
        title.PlayerWanted += () => heard.Add("player");
        title.QuitWanted += () => heard.Add("quit");
        Press(host, Key.Enter);
        Press(host, Key.Space);
        Sketch.Answer = _ => true;                                  // Esc asks first
        try { Press(host, Key.Escape); }
        finally { Sketch.Answer = null; }
        Click(host, Centre(title.Play));
        foreach (var b in title.Others) Click(host, Centre(b));
        Assert.Equal(new[] { "play", "play", "quit", "play", "others", "schools", "player", "quit" }, heard);
    }

    [Fact]
    public void Esc_on_the_title_asks_before_it_closes_the_game()
    {
        // The user, 2026-12-27: hit Esc on the main screen by accident and the game was gone.
        var title = new TitleScreen("1");
        var host = Host(title);
        Draw(host);
        int quits = 0;
        title.QuitWanted += () => quits++;
        Press(host, Key.Escape);
        Draw(host);
        Assert.Equal(0, quits);
        Assert.NotNull(Find<ActionButton>(title, b => b.Text == "Keep playing"));
        Press(host, Key.Escape);                                    // a second Esc keeps playing
        Draw(host);
        Assert.Equal(0, quits);
        Assert.Null(Find<ActionButton>(title, b => b.Text == "Keep playing"));
        Press(host, Key.Escape);
        Draw(host);
        Press(host, Key.Enter);
        Assert.Equal(1, quits);
    }

    [Fact]
    public void Title_says_nothing_about_another_game()
    {
        var title = new TitleScreen("0.8.3");
        var words = new List<string>();
        void Walk(Element e)
        {
            if (e is TextBlock t) words.Add(t.Text);
            if (e is PaperView.Back paper) words.AddRange(paper.Words);
            if (e is ActionButton b) words.Add(b.Text);
            foreach (var c in e.VisualChildren) Walk(c);
        }
        Walk(title);
        Assert.Contains("Version 0.8.3", words);
        Assert.DoesNotContain(words, w => w.Contains("Wizard101", StringComparison.OrdinalIgnoreCase) || w.Contains("real game", StringComparison.OrdinalIgnoreCase));
    }

    // ---------------------------------------------------------------- sign in

    [Fact]
    public void SignIn_takes_the_keys_types_a_name_and_Enter_signs_in()
    {
        var store = new PlayerStore(Path.Combine(folder, "players"));
        var page = new SignInPage(store, null);
        var host = Host(page);
        Draw(host);
        Assert.Same(page.NameBox, host.FocusedElement);          // the page hands the keys to the box when it first draws
        Player? signed = null;
        page.SignedIn += p => signed = p;
        Type(host, "Radagast");
        Assert.Equal("Radagast", page.NameBox.Text);
        Press(host, Key.Enter);
        Assert.NotNull(signed);
        Assert.Equal("Radagast", signed!.Name);
        Assert.NotNull(store.Find("radagast"));                  // and a new player was made
    }

    [Fact]
    public void SignIn_a_bad_name_shows_why_and_typing_clears_it()
    {
        var store = new PlayerStore(Path.Combine(folder, "players"));
        var page = new SignInPage(store, null);
        var host = Host(page);
        var before = Draw(host);
        bool signed = false;
        page.SignedIn += _ => signed = true;
        Type(host, "x");                                         // one letter is too short
        Click(host, Centre(page.SignInButton));
        Assert.False(signed);
        Assert.False(string.IsNullOrEmpty(page.Problem));
        output.WriteLine($"problem: {page.Problem}");
        var shown = Draw(host);
        if (Seen.New)
        {
            Assert.Contains(page.Problem, Seen.Words(page));
            Assert.Equal(Paper.Bad, Seen.Ink(page, page.Problem));
            var line = new Rect(560 * 2 / 3.0, 536 * 2 / 3.0, 800 * 2 / 3.0, 32 * 2 / 3.0);         // where the page says it, at two thirds of its size
            int changed = 0;
            for (int y = (int)line.Top; y < line.Bottom; y++) for (int x = (int)line.Left; x < line.Right; x++) if (Px(shown, x, y) != Px(before, x, y)) changed++;
            Assert.True(changed > 150, $"problem words drawn: {changed}");
            Type(host, "y");
            Assert.Equal("", page.Problem);
            Assert.DoesNotContain(Seen.Words(page), w => w.Contains("letters", StringComparison.Ordinal));
            return;
        }
        var words = Find<TextBlock>(page, t => ReferenceEquals(t.Foreground, GlTheme.Brush(PageParts.Bad)))!;
        var box = new Rect(words.RenderBounds.X - 40, words.RenderBounds.Y, words.RenderBounds.Width + 80, words.RenderBounds.Height);
        int marks = Marks(shown, box) - Marks(before, box);
        output.WriteLine($"problem words at {box}: {marks} marked pixels more than before");
        Assert.True(words.RenderBounds.Height > 10, "the words have room");
        Assert.True(marks > 150, $"problem words drawn: {marks}");
        Type(host, "y");
        Assert.Equal("", page.Problem);
    }

    [Fact]
    public void SignIn_lists_who_played_before_and_a_click_signs_in_as_them()
    {
        var store = new PlayerStore(Path.Combine(folder, "players"));
        store.SignIn("Merlin", out _);
        var morgana = store.SignIn("Morgana", out _);
        var page = new SignInPage(store, morgana);
        var host = Host(page);
        Draw(host);
        Assert.Equal(2, page.Rows.Count);
        Assert.NotNull(page.BackButton);
        Player? signed = null;
        page.SignedIn += p => signed = p;
        var merlin = page.Rows.Single(r => r.Name == "Merlin").Row;
        Click(host, Centre(merlin));
        Assert.Equal("Merlin", signed?.Name);
    }

    [Fact]
    public void SignIn_Esc_goes_to_the_menu_when_a_router_listens_and_back_when_somebody_is_signed_in()
    {
        var store = new PlayerStore(Path.Combine(folder, "players"));
        var morgana = store.SignIn("Morgana", out _)!;

        var alone = new SignInPage(store, null);
        var aloneHost = Host(alone);
        Draw(aloneHost);
        bool closed = false;
        alone.Closed += () => closed = true;
        Press(aloneHost, Key.Escape);
        Assert.False(closed);                                    // nobody signed in: there is no back

        var page = new SignInPage(store, morgana);
        var host = Host(page);
        Draw(host);
        page.Closed += () => closed = true;
        Press(host, Key.Escape);
        Assert.True(closed);                                     // shown alone, Esc is Back

        closed = false;
        bool menu = false;
        page.MenuWanted += () => menu = true;
        Press(host, Key.Escape);
        Assert.True(menu);                                       // with a router, Esc is the menu, as the WPF command is
        Assert.False(closed);
    }

    // ---------------------------------------------------------------- the coming-soon board

    [Fact]
    public void ComingSoon_names_its_page_draws_parchment_and_goes_back()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var page = new ComingSoon("All cards");
        var host = Host(page);
        var img = Draw(host);
        Assert.Equal("All cards", page.Title);
        var c = Centre(page.Board);
        var (r, g, b) = Px(img, (int)c.X - 150, (int)c.Y - 30);       // inside the sheet, off the words
        Assert.True(r > 200 && g > 180 && b > 120 && b < 200, $"parchment {r},{g},{b}");
        bool back = false;
        page.Closed += () => back = true;
        Click(host, Centre(page.BackButton));
        Assert.True(back);
    }

    // ---------------------------------------------------------------- the start screen

    private static DuelChoices Chosen() => new() { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 4, Format = ArcanaDuel.Core.DuelFormat.PvPAlternating, Level = 70, Difficulty = Difficulty.Easy };

    [Fact]
    public void Start_shows_the_remembered_choices_and_hands_them_back_unchanged()
    {
        var start = new StartScreen(Chosen());
        var host = Host(start);
        Draw(host);
        var c = start.Choices();
        Assert.Equal("fire", c.PlayerSchool);
        Assert.Equal("ice", c.OpponentSchool);
        Assert.Equal(4, c.SideSize);
        Assert.Equal(70, c.Level);
        Assert.Equal(ArcanaDuel.Core.DuelFormat.PvPAlternating, c.Format);
        Assert.Equal(Difficulty.Easy, c.Difficulty);
        Assert.Null(c.Computers);
        if (Seen.New) Assert.Contains("70", Seen.Words(Seen.The(start, "LevelNumber")));
        else Assert.Equal("70", start.LevelPicker.Shown);
        // The marks of the controls say the same.
        Assert.Equal("fire", start.PlayerTiles.Single(t => t.Tile.On()).School);
        Assert.Equal("ice", start.OpponentTiles.Single(t => t.Tile.On()).School);
        Assert.Equal(4, start.SidePicks.Single(p => p.Pick.On()).Size);
        Assert.Equal(ArcanaDuel.Core.DuelFormat.PvPAlternating, start.FormatPicks.Single(p => p.Pick.On()).Format);
        Assert.Equal(Difficulty.Easy, start.OpponentPicks.Single(p => p.Pick.On()).Difficulty);
    }

    [Fact]
    public void Start_clicks_change_the_choices_the_circle_and_what_Start_hands_on()
    {
        var start = new StartScreen(new DuelChoices());
        var host = Host(start);
        Draw(host);
        void Pick(Func<Element> part) { Draw(host); Click(host, At(part())); }              // the page may be another one after each click
        Element Higher() => Seen.Or(start, "LevelHigher", () => start.LevelPicker.Higher);
        Pick(() => start.PlayerTiles.Single(t => t.School == "storm").Tile);
        Pick(() => start.OpponentTiles.Single(t => t.School == "death").Tile);
        Pick(() => start.SidePicks.Single(p => p.Size == 3).Pick);
        Pick(() => start.FormatPicks.Single(p => p.Format == ArcanaDuel.Core.DuelFormat.PvPAlternating).Pick);
        Pick(() => start.OpponentPicks.Single(p => p.Difficulty == Difficulty.Medium).Pick);
        Pick(Higher);
        Pick(Higher);
        Draw(host);                                              // the circle follows the picks
        var c = start.Choices();
        Assert.Equal(("storm", "death", 3, ArcanaDuel.Core.DuelFormat.PvPAlternating, Difficulty.Medium, 70), (c.PlayerSchool, c.OpponentSchool, c.SideSize, c.Format, c.Difficulty, c.Level));
        if (Seen.New)
        {
            Assert.Equal(new[] { "Seat01", "Seat02", "Seat10", "Seat11", "Seat12" }, Seen.Ids(start, "Seat").OrderBy(s => s));        // five computers to click
            var drawn = Seen.Drawn(start).Where(d => !d.How.Dim).Select(d => d.Name).Where(n => n.Contains("wizard", StringComparison.OrdinalIgnoreCase)).ToArray();
            Assert.True(drawn.Count(n => n.Contains("storm")) == 1 && drawn.Count(n => n.Contains("death")) == 1, string.Join(", ", drawn));       // the two that are picked stand there
        }
        else
        {
        Assert.Equal(6, start.Scene.Seats.Count);
        Assert.Equal("storm", start.Scene.Seats.Single(s => s.Seat == new Seat(0, 0)).School);
        Assert.Equal("death", start.Scene.Seats.Single(s => s.Seat == new Seat(1, 0)).School);
        Assert.Equal("random", start.Scene.Seats.Single(s => s.Seat == new Seat(1, 2)).School);       // a random pick is a plain grey wizard
        }

        DuelChoices? started = null;
        start.Started += x => started = x;
        Click(host, At(start.EnterButton));
        Assert.Equal("storm", started?.PlayerSchool);
        started = null;
        Press(host, Key.Enter);                                  // Enter is the default board
        Assert.Equal(3, started?.SideSize);
        // Lower goes down a step and stops at the lowest.
        for (int i = 0; i < 30; i++) Pick(() => Seen.Or(start, "LevelLower", () => start.LevelPicker.Lower));
        Assert.Equal(WizardLevels.Lowest, start.Choices().Level);
    }

    [Fact]
    public void Start_every_board_of_the_page_raises_its_event()
    {
        var store = new PlayerStore(Path.Combine(folder, "players"));
        var player = store.SignIn("Morgana", out _)!;
        var start = new StartScreen(new DuelChoices(), player, null, null);
        var host = Host(start);
        Draw(host);
        var heard = new List<string>();
        start.CardsWanted += () => heard.Add("cards");
        start.StatsWanted += () => heard.Add("stats");
        start.BackWanted += () => heard.Add("back");
        start.RulesWanted += () => heard.Add("rules");
        start.BadgesWanted += () => heard.Add("badges");
        start.ReplaysWanted += () => heard.Add("replays");
        foreach (var b in new[] { start.BackButton, start.CardsButton, start.StatsButton!, start.RulesButton, start.BadgesButton!, start.ReplaysButton! })
            Click(host, Centre(b));
        Assert.Equal(new[] { "back", "cards", "stats", "rules", "badges", "replays" }, heard);
        // 0.8.4.2: the Tournament and Boss fights boards went to the modes page (Back is the way there).
        Assert.Null(Find<ActionButton>(start, b => b.Text is "Tournament" or "Boss fights"));
        Assert.NotNull(Find<ActionButton>(start, b => b.Text == "Back"));                // CONTROL: the search finds a board that is there
        // Without a player the page has no who-is-playing block.
        Assert.Null(new StartScreen(new DuelChoices()).StatsButton);
    }

    [Fact]
    public void Start_a_click_on_a_computer_wizard_sets_that_one_and_the_deck_list_opens_and_shuts()
    {
        var pack = SampleContent.StarterPack;
        var store = new PlayerStore(Path.Combine(folder, "players"));
        var player = store.SignIn("Morgana", out _)!;
        var book = new DeckBook(pack, Path.Combine(folder, "players"), "Morgana");
        var start = new StartScreen(new DuelChoices { SideSize = 2, PlayerSchool = "fire", OpponentSchool = "ice" }, player, book, pack);
        var host = Host(start);
        Draw(host);
        Assert.Equal(new Seat(1, 0), start.ChosenComputer);
        Assert.Equal("Computer 1", start.ComputerName);

        Point Wizard(Seat seat) => Seen.New ? Centre(Seen.The(start, $"Seat{seat.Team}{seat.Position}")) : Centre(start.Scene.DiscOf(seat));
        Click(host, Wizard(new Seat(1, 1)));
        Draw(host);
        Assert.Equal(new Seat(1, 1), start.ChosenComputer);
        Assert.Equal("Computer 2", start.ComputerName);
        Assert.Equal("Opponent's school", start.RightHeading);
        Click(host, At(start.OpponentTiles.Single(t => t.School == "storm").Tile));
        var pick = start.Choices().Computers!.Single();
        Assert.Equal((new Seat(1, 1), "storm"), (pick.Seat, pick.School));
        Assert.Equal("ice", start.Choices().OpponentSchool);       // the first of them keeps its own school

        // A teammate (your own side, place 2) is set the same way and the heading says so.
        Draw(host);
        Click(host, Wizard(new Seat(0, 1)));
        Draw(host);
        Assert.Equal("Computer 3", start.ComputerName);          // the other side first, then your helpers
        Assert.Equal("Teammate's school", start.RightHeading);

        Click(host, Wizard(new Seat(1, 1)));
        Draw(host);
        Click(host, At(start.TheirDeck));
        Draw(host);
        Assert.True(start.DeckListOpen);
        if (Seen.New)
        {
            var first = HoverTip.OnScreen(Seen.The(start, "ComputerDeckRandom"));
            Assert.True(first.Right < HoverTip.OnScreen(start.TheirDeck).X, "the list opens to the left of the button");
        }
        else
        {
        var popup = Find<Border>(start, b => b.Background is SolidColorBrush s && s.Color == Color.Parse("#1d4547"))!;
        Assert.True(popup.RenderBounds.Right < start.TheirDeck.RenderBounds.X + 6, "the list opens to the left of the button");
        }
        Click(host, new Point(640, 330));                        // outside, on the circle: it shuts
        Assert.False(start.DeckListOpen);

        Draw(host);
        Click(host, At(start.TheirDeck));
        Draw(host);
        var choices = Seen.New ? Seen.Ids(start, "ComputerDeck").Where(i => i != "ComputerDeck").Select(i => (ActionButton)Seen.The(start, i)).ToArray() : start.ComputerDeckChoices();
        Assert.True(choices.Count >= 2, $"{choices.Count} choices");
        Draw(host);
        Assert.True(choices[1].RenderBounds.Width > 40, $"a deck button is {choices[1].RenderBounds.Width} wide");
        Assert.True(choices[0].On());                          // "A random one" is the one in force
        Click(host, At(choices[1]));
        Assert.False(start.DeckListOpen);
        var deckPick = start.Choices().Computers!.Single(p => p.Seat == new Seat(1, 1));
        Assert.NotNull(deckPick.Deck);
        Assert.Equal("storm", deckPick.Deck!.School);
    }

    [Fact]
    public void Start_a_short_window_shrinks_the_columns_and_a_click_still_lands_on_the_tile_it_is_over()
    {
        var start = new StartScreen(new DuelChoices { SideSize = 4 });
        const int w = 960, h = 540;
        var host = Host(start);
        Draw(host, w, h);
        var tile = start.OpponentTiles.Single(t => t.School == "myth").Tile;
        var fit = tile.Parent!; while (fit is not (ScaleBox or PartScale)) fit = fit.Parent!;
        var scale = fit is PartScale page ? page.Factor : ((ScaleBox)fit).Scale;
        output.WriteLine($"column scale at {w}x{h}: {scale:0.000}");
        Assert.InRange(scale, 0.4, 0.99);
        var on = HoverTip.OnScreen(tile);
        Assert.True(on.Width < tile.RenderBounds.Width, "the tile is drawn smaller than it was laid out");
        var laid = Centre(tile.RenderBounds);
        Click(host, new Point(on.X + on.Width / 2, on.Y + on.Height / 2));
        Assert.Equal("myth", start.Choices().OpponentSchool);
        // Where the unscaled layout puts it is another place now: a click there is not on this tile.
        Assert.NotSame(tile, host.HitAt(laid) is { } hit ? Up(hit, tile) : null);
    }

    private static Element? Up(Element e, Element to)
    {
        for (var p = e; p is not null; p = p.Parent) if (ReferenceEquals(p, to)) return p;
        return null;
    }

    [Fact]
    public void Start_draws_at_1280_and_960_and_in_the_wide_ring_without_leaving_the_felt_empty()
    {
        foreach (var (w, h, side) in new[] { (1280, 720, 1), (1280, 720, 8), (960, 600, 4), (1920, 1080, 4) })
        {
            var start = new StartScreen(new DuelChoices { SideSize = side });
            var img = Draw(Host(start), w, h);
            // The bar at the bottom (deep felt), the ring in the middle and the columns at the sides all have something in them.
            Assert.True(Marks(img, new Rect(w * 0.3, h * 0.25, w * 0.4, h * 0.45), w) > 3000, $"{w}x{h} side {side}: ring");
            Assert.True(Marks(img, new Rect(0, h * 0.22, w * 0.18, h * 0.5), w) > 2000, $"{w}x{h} side {side}: left column");
            Assert.True(Marks(img, new Rect(w * 0.82, h * 0.22, w * 0.18, h * 0.5), w) > 2000, $"{w}x{h} side {side}: right column");
            Assert.True(Marks(img, new Rect(w * 0.2, h * 0.9, w * 0.6, h * 0.08), w) > 1500, $"{w}x{h} side {side}: strip");
        }
    }

    [Fact]
    public void Start_the_death_mark_is_a_crescent_not_a_full_disc()
    {
        var img = Draw2DSurface.RenderRgba(100, 100, c =>
        {
            c.Clear(Color.Parse("#000000").ToColorF());
            var host = new UiHost(Fonts) { Root = new SchoolMarkGlyph("death", Color.Parse("#ffffff")) { Width = 100, Height = 100 } };
            host.Layout(100, 100);
            host.Render(c);
        });
        int lit(int x, int y) => img[(y * 100 + x) * 4];
        Assert.True(lit(12, 55) > 200, "the left of the crescent is filled");
        Assert.True(lit(64, 44) < 40, "the bite of the small circle is empty");
        Assert.True(lit(48, 90) > 200, "the bottom of the crescent is filled");
    }

    // ---------------------------------------------------------------- the scale box (the stand-in for a Viewbox that is DownOnly)

    [Fact]
    public void ScaleBox_maps_the_mouse_back_through_its_scale()
    {
        var hit = new Probe(100, 40, (_, _) => { });
        var box = new ScaleBox((_, _) => 0.5) { Child = new StackPanel { Children = { hit } }, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var host = Host(new Canvas { Children = { box } });
        Draw(host, 400, 300);
        Assert.Equal(0.5, box.Scale);
        var drawn = box.ToScreen(hit.RenderBounds);
        Assert.Equal(hit.RenderBounds.Width / 2, drawn.Width, 3);
        Assert.Same(hit, host.HitAt(new Point(drawn.X + 5, drawn.Y + 5)));
        Assert.Null(host.HitAt(new Point(hit.RenderBounds.Right - 5, hit.RenderBounds.Y + 5)));     // where the unscaled one stood: nothing now
    }

    // ---------------------------------------------------------------- the ring backdrop

    [Fact]
    public void Ring_backdrop_puts_a_disc_and_a_wizard_on_every_place_inside_its_box_and_a_click_names_the_place()
    {
        var ring = new BackdropRing { Width = 1000, Height = 560 };
        ring.Show(4, Enumerable.Range(0, 8).Select(i => (new Seat(i / 4, i % 4), Palette.SchoolOrder[i % 7])));
        var host = Host(new Canvas { Children = { ring } });
        Draw(host, 1000, 560);
        for (int i = 0; i < 8; i++)
        {
            var seat = new Seat(i / 4, i % 4);
            var d = ring.DiscOf(seat);
            Assert.True(d.Width > 40 && d.Left >= 0 && d.Right <= 1000 && d.Top >= 0 && d.Bottom <= 560, $"disc {seat}: {d}");
            Assert.True(ring.FigureOf(seat).Height >= 96, $"figure {seat}");
        }
        Seat? clicked = null;
        ring.SeatClicked += s => clicked = s;
        var near = new Seat(0, 0);
        var f = ring.FigureOf(near);
        Click(host, new Point(f.X + f.Width / 2, f.Y + f.Height * 0.4));
        Assert.Equal(near, clicked);
        clicked = null;
        var disc = ring.DiscOf(new Seat(1, 2));
        Click(host, Centre(new Rect(disc.X, disc.Y, disc.Width, disc.Height)));
        Assert.Equal(new Seat(1, 2), clicked);
    }

    private static Point Centre(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    // ---------------------------------------------------------------- paths and the crash log

    [Fact]
    public void Paths_the_folder_is_WizardsDuel_in_the_local_application_data_and_the_log_goes_beside_it()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.Equal(Path.Combine(local, "WizardsDuel"), GlAppPaths.Folder);
        Assert.Equal(Path.Combine(GlAppPaths.Folder, "error.log"), GlAppPaths.ErrorLog);

        GlAppPaths.LogError(folder, "first", new InvalidOperationException("one"));
        GlAppPaths.LogError(folder, "second", new InvalidOperationException("two"));
        string log = File.ReadAllText(Path.Combine(folder, "error.log"));
        Assert.Contains("first", log);
        Assert.Contains("InvalidOperationException: two", log);
        Assert.True(log.IndexOf("first", StringComparison.Ordinal) < log.IndexOf("second", StringComparison.Ordinal), "appended in order");

        // Never throws: a folder that is a file cannot be written to.
        string file = Path.Combine(folder, "a-file");
        File.WriteAllText(file, "x");
        GlAppPaths.LogError(file, "nowhere", new Exception("lost"));
    }

    // ---------------------------------------------------------------- the router

    private static void Frame(AppRouter router, int w = W, int h = H) => Draw2DSurface.RenderRgba(w, h, c => router.Render(c));

    private static void ClickButton(AppRouter router, string text)
    {
        if (Seen.New) Frame(router);               // a page that has just changed is drawn before anybody can click on it
        var b = Find<ActionButton>(router.Root, x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}");
        Click(router.Host, Centre(b));
        Frame(router);
    }

    [Fact]
    public void Router_walks_title_sign_in_start_and_remembers_who_signed_in()
    {
        var router = new AppRouter(folder);
        Frame(router);
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);
        ClickButton(router, "Play");
        Assert.Equal(AppRouter.Route.SignIn, router.CurrentRoute);          // nobody yet: sign in first
        foreach (char c in "Elminster") router.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: c));
        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Enter));
        Frame(router);
        Assert.Equal(AppRouter.Route.Modes, router.CurrentRoute);           // 0.8.4.2: signing in from Play goes on to the modes page
        Assert.Equal("Elminster", router.Player?.Name);
        Assert.Equal("Elminster", Settings.Load(folder).LastPlayer);        // written at once, as WPF does
        Assert.NotNull(router.Decks);

        // A second run of the game: the title, then Play goes straight to the modes page.
        var again = new AppRouter(folder);
        Frame(again);
        Assert.Equal("Elminster", again.Player?.Name);
        ClickButton(again, "Play");
        Assert.Equal(AppRouter.Route.Modes, again.CurrentRoute);
    }

    // Phase D: every start-screen page is now the real page (no ComingSoon). The full per-route coverage lives in
    // AppRouterRoutingTests; here we keep only the "Change player -> sign in -> Back" tail that this spine test owned (Change player is on the title since 0.8.4.1).
    [Fact]
    public void Router_change_player_goes_to_sign_in_and_back_to_the_title()
    {
        var store = new PlayerStore(Path.Combine(folder, "players"));
        var settings = new Settings { LastPlayer = store.SignIn("Morgana", out _)!.Name };
        settings.Save(folder);
        var router = new AppRouter(folder);
        Frame(router);
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);
        // Change player goes to sign in, and Back there (somebody is signed in) comes back to the title.
        ClickButton(router, "Change player");
        Assert.Equal(AppRouter.Route.SignIn, router.CurrentRoute);
        ClickButton(router, "Back");
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);
    }

    [Fact]
    public void Router_the_title_pages_and_Esc_and_Menu_go_where_WPF_goes()
    {
        var router = new AppRouter(folder);
        Frame(router);
        ClickButton(router, "Schools");
        Assert.Equal(AppRouter.Route.Schools, router.CurrentRoute);
        ClickButton(router, "Back");
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);
        ClickButton(router, "Schools");
        Assert.Equal(AppRouter.Route.Schools, router.CurrentRoute);
        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));         // Esc is the menu: the title
        Frame(router);
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);

        ClickButton(router, "Play with others");                  // nobody signed in: sign in, then the page
        Assert.Equal(AppRouter.Route.SignIn, router.CurrentRoute);
        ClickButton(router, "Sign in");                           // an empty name is a problem, not a way on
        Assert.Equal(AppRouter.Route.SignIn, router.CurrentRoute);
        foreach (char c in "Zed") router.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: c));
        ClickButton(router, "Sign in");
        Assert.Equal(AppRouter.Route.Others, router.CurrentRoute);
        ClickButton(router, "Menu");
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);

        Assert.False(router.QuitRequested);
        bool heard = false;
        router.Quit += () => heard = true;
        Sketch.Answer = _ => true;                                  // Esc on the title asks, then quits
        try { router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape)); }
        finally { Sketch.Answer = null; }
        Assert.True(router.QuitRequested);
        Assert.True(heard);
    }

    [Fact]
    public void Router_Enter_the_duel_remembers_the_choices_and_starts_the_duel()
    {
        var store = new PlayerStore(Path.Combine(folder, "players"));
        new Settings { LastPlayer = store.SignIn("Morgana", out _)!.Name }.Save(folder);
        var router = new AppRouter(folder, title: false);
        Frame(router);
        var start = (StartScreen)router.Current;
        Click(router.Host, At(start.PlayerTiles.Single(t => t.School == "myth").Tile));
        Frame(router);
        Click(router.Host, At(start.SidePicks.Single(p => p.Size == 2).Pick));
        Frame(router);
        ClickButton(router, "Enter the duel");
        Assert.Equal(AppRouter.Route.Duel, router.CurrentRoute);
        Assert.Equal("myth", router.LastChoices.PlayerSchool);
        var saved = Settings.Load(folder).LastChoices;
        Assert.Equal(("myth", 2), (saved.PlayerSchool, saved.SideSize));

        Sketch.Answer = _ => true;                                  // the menu asks first: Flee
        try { router.GoToMenu(); }
        finally { Sketch.Answer = null; }
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);
        Frame(router);
        ClickButton(router, "Play");
        ClickButton(router, "Go");                                  // the modes page, then the Duel's setup (0.8.4.2)
        var back = (StartScreen)router.Current;
        Assert.Equal("myth", back.Choices().PlayerSchool);        // the screen comes back as it was left
    }

    [Fact]
    public void Router_saves_the_window_size_the_choices_and_the_volume_and_a_new_router_reads_them()
    {
        var store = new PlayerStore(Path.Combine(folder, "players"));
        new Settings { LastPlayer = store.SignIn("Morgana", out _)!.Name }.Save(folder);
        var router = new AppRouter(folder, title: false);
        Frame(router, 1100, 650);
        Assert.Equal((1100, 650), (router.WindowWidth, router.WindowHeight));
        var start = (StartScreen)router.Current;
        Click(router.Host, At(start.OpponentTiles.Single(t => t.School == "life").Tile));
        ClickButton(router, "Stats");                            // leaving the page keeps what was picked
        Assert.Equal("life", router.LastChoices.OpponentSchool);
        ClickButton(router, "Back");
        GlSounds.Set(.25, music: false, keep: true);        // the sound slider
        Frame(router, 1100, 650);                          // the window is the size it was last drawn at
        router.SaveAndClose();
        var read = Settings.Load(folder);
        Assert.Equal((1100, 650), (read.WindowWidth, read.WindowHeight));
        Assert.Equal("life", read.LastChoices.OpponentSchool);
        Assert.Equal(0.25, read.Volume);
        Assert.Equal("Morgana", read.LastPlayer);

        var again = new AppRouter(folder, title: false);
        Assert.Equal(("life", 1100), (again.LastChoices.OpponentSchool, again.WindowWidth));
        Assert.Equal(0.25, GlSounds.Volume);
        GlSounds.Volume = 0.8;
        GlSounds.VolumeChosen = null;
        GlSounds.MusicVolumeChosen = null;
    }

    [Fact]
    public void Router_Fail_logs_beside_the_settings_shows_a_message_and_comes_back_to_start()
    {
        var store = new PlayerStore(Path.Combine(folder, "players"));
        new Settings { LastPlayer = store.SignIn("Morgana", out _)!.Name }.Save(folder);
        var router = new AppRouter(folder, title: false);
        Frame(router);
        router.Fail("Could not start the duel.", new InvalidOperationException("boom"));
        Frame(router);
        string log = File.ReadAllText(Path.Combine(folder, "error.log"));
        Assert.Contains("Could not start the duel.", log);
        Assert.Contains("boom", log);
        ClickButton(router, "OK");
        Assert.Equal(AppRouter.Route.Start, router.CurrentRoute);
    }

    // ---------------------------------------------------------------- the proof picture

    [Fact]
    public void Writes_the_lane_p1_proof_picture_when_asked()
    {
        string? path = Environment.GetEnvironmentVariable("WD_LANEP1_PNG");
        if (string.IsNullOrEmpty(path)) return;

        var panels = new List<byte[]>();

        var title = new TitleScreen("0.8.3");
        panels.Add(Draw(Host(title)));

        var store = new PlayerStore(Path.Combine(folder, "players"));
        store.SignIn("Merlin", out _);
        var current = store.SignIn("Morgana", out _);
        store.SignIn("Gandalf", out _);
        var sign = new SignInPage(store, current);
        var signHost = Host(sign);
        Draw(signHost);                       // the page takes the keys at its first drawing
        Type(signHost, "Radagast");
        panels.Add(Draw(signHost));

        var choices = new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 4, Format = ArcanaDuel.Core.DuelFormat.PvPAlternating, Level = 70 };
        var pack = SampleContent.StarterPack;
        var book = new DeckBook(pack, Path.Combine(folder, "players"), "Morgana");
        var start = new StartScreen(choices, current, book, pack);
        panels.Add(Draw(Host(start)));

        // One picture, the three pages one under the other.
        var all = new byte[W * H * 3 * 4];
        for (int i = 0; i < 3; i++) Array.Copy(panels[i], 0, all, i * W * H * 4, W * H * 4);
        PngWriter.WriteFile(path, all, W, H * 3);
        output.WriteLine($"wrote {path}");
    }
}
