using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The start screen (the Gl2D twin of the WPF <c>StartScreen</c>). The duelling circle is the background: your chosen wizard stands on your place and the opponent's on theirs, and
/// both change as you pick. The school choices are marks with names in the two side columns, yours on the left and theirs on the right, as in the circle. Along the bottom: PvE or
/// PvP, wizards a side, the level, the gentler-opponent switch and the start button. The last choices are remembered. The circle is a <see cref="BackdropRing"/> here.
/// <para>Where the toolkit has no twin of what WPF uses: the popup of a computer wizard's decks is a layer inside the stage (a click outside shuts it), a column that is too tall for
/// a short window shrinks through a <see cref="ScaleBox"/> (a Viewbox that is DownOnly), a deck name too long is cut with dots, the strip grows on a wide window through a
/// <see cref="ScaleBox"/>, and the badge name is upright (there is no italic).</para>
/// </summary>
public sealed class StartScreen : ScreenPage
{
    private const string RandomId = SchoolTile.RandomId;
    private static readonly Seat FirstOfThem = new(1, 0);

    private string? player;
    private string? opponent;
    private DuelFormat format;
    private int side;
    private Difficulty difficulty = Difficulty.Medium;
    private readonly LevelPick level = new();

    private readonly BackdropRing scene = new();
    private readonly List<(string? School, SchoolTile Tile)> playerTiles = new();
    private readonly List<(string? School, SchoolTile Tile)> oppTiles = new();
    private readonly List<(DuelFormat Format, PickButton Pick)> formatPicks = new();
    private readonly List<(int Size, PickButton Pick)> sidePicks = new();
    private readonly List<(Difficulty Difficulty, PickButton Pick)> easyPicks = new();
    private readonly StickerBorder leftPanel = new(), rightPanel = new();

    /// <summary>Enter the duel with these choices.</summary>
    public event Action<DuelChoices>? Started;
    public event Action? CardsWanted;
    public event Action? StatsWanted;
    /// <summary>Back to the modes page (0.8.4.2): the Tournament and Boss fights boards moved there.</summary>
    public event Action? BackWanted;
    public event Action? RulesWanted;
    public event Action? BadgesWanted;
    public event Action? ReplaysWanted;
    /// <summary>The decks of this school.</summary>
    public event Action<string>? DecksWanted;

    // Each computer wizard is set by clicking it: the right column then edits that one. The school of the first of the other side is `opponent`, everything else of every
    // computer is in `picks`.
    private readonly Dictionary<Seat, ComputerPick> picks = new();
    private Seat chosen = FirstOfThem;
    private readonly ContentPack? pack;
    private readonly ShadowedText computerName = Sketch.OnBoard("", 19);
    private TextBlock rightHeading = PageParts.Label("", 16, Palette.Paper, bold: true);
    private readonly DeckButton computerDeck = new("Their deck");
    private readonly PopupLayer deckChoices = new();
    private readonly StackPanel deckList = new();
    private readonly List<(Difficulty Difficulty, PickButton Pick)> computerPlays = new();
    private readonly TextBlock playsCaption = PageParts.Label("", 13, "#f6e2c0");
    private readonly StackPanel plays = new() { Margin = new Thickness(3, 6, 3, 0) };
    private readonly DeckBook? decks;
    private readonly DeckButton deck = new();
    private ScaleBox? rightFit;

    /// <param name="last">The choices remembered from the last time.</param>
    /// <param name="player">Who is signed in.</param>
    /// <param name="decks">Their decks.</param>
    /// <param name="pack">The cards, for the decks a computer wizard may get.</param>
    public StartScreen(DuelChoices last, Player? player = null, DeckBook? decks = null, ContentPack? pack = null)
    {
        ArgumentNullException.ThrowIfNull(last);
        this.pack = pack;
        this.decks = decks;
        this.player = Palette.IsMainSchool(last.PlayerSchool) ? last.PlayerSchool : null;
        opponent = Palette.IsMainSchool(last.OpponentSchool) ? last.OpponentSchool : null;
        format = last.Format;
        side = Math.Clamp(last.SideSize, 1, DuelChoices.MaxSide);
        difficulty = last.Difficulty;
        foreach (var p in last.Computers ?? Array.Empty<ComputerPick>()) picks[p.Seat] = p with { School = p.Seat == FirstOfThem ? null : p.School };
        level.Level = WizardLevels.Fit(last.Level);
        level.Changed += _ => Refresh();
        if (NewLook.On) Background = new PlaceBrush(Places.Square, 118);
        if (NewLook.On)
        {
            _who = player;
            (_sound, _music) = (new SoundButton(), new SoundButton(music: true));
            Body.Children.Add(_paper = new PaperHost());
        }
        else Build(player);
        Refresh();
    }

    // [new look] The page as it was drawn: laid out in PlayPages, for both versions.
    private PaperHost? _paper;
    private object _sound = null!, _music = null!;
    private Player? _who;
    private bool _decksOpen;

    private void Lay()
    {
        var pick = PickOf(chosen);
        string? theirs = SchoolOf(chosen);
        var list = new List<(string Id, string Text, bool Chosen, Action Click)>();
        if (_decksOpen)
        {
            list.Add(("ComputerDeckRandom", "A random one", pick.Deck is null, () => SetComputer(pick with { Deck = null })));
            if (theirs is not null) foreach (var d in DecksFor(theirs)) list.Add(($"ComputerDeck{d.Id}", d.Name, pick.Deck?.Id == d.Id, () => SetComputer(pick with { Deck = d })));
        }
        var view = new DuelSetup(_who?.Name, _who is null ? null : Badges.Worn(_who)?.Name, _who is null ? null : PageParts.Short(_who.Stats.All), format, side, level.Level, difficulty, chosen, Number(chosen, side), pick.Difficulty, chosen.Team == 1,
            decks is null ? null : player is null || decks.Chosen(player) is null ? "A random deck" : deck.Shown, deck.ToolTip as string, decks?.Problem(player, format, level.Level),
            pack is null ? null : pick.Deck?.Name ?? "A random deck", computerDeck.ToolTip as string, _decksOpen ? list : null, SchoolOf);
        var acts = new DuelSetupActs(() => BackWanted?.Invoke(), () => CardsWanted?.Invoke(), () => RulesWanted?.Invoke(), () => StatsWanted?.Invoke(), () => BadgesWanted?.Invoke(), () => ReplaysWanted?.Invoke(),
            () => DecksWanted?.Invoke(player ?? Palette.SchoolOrder[0]), () => Decks(true), () => Decks(false), () => Started?.Invoke(Choices()),
            s => { player = s; Refresh(); }, SetSchool, f => { format = f; Refresh(); }, n => { side = n; Refresh(); }, n => { level.Level = n; Refresh(); }, d => { difficulty = d; Refresh(); },
            d => SetComputer(pick with { Difficulty = pick.Difficulty == d ? null : d }), Choose);
        _paper!.Show(p => PlayPages.Setup(p, view, acts, _sound, _music, (team, mark) => (PlaceSign.Name(team, mark), PlaceSign.Colour(team, mark))));
    }

    private void Decks(bool open)
    {
        _decksOpen = open;
        Lay();
    }

    /// <summary>[new look] The boards of the page, and the places that can be clicked, by the ids of the WPF page.</summary>
    internal IReadOnlyDictionary<string, ActionButton> Boards => _paper!.Buttons;
    internal IReadOnlyDictionary<string, Action> Clicks => _paper!.Clicks;

    private void Build(Player? who)
    {
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        // Title.
        var head = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 4) };
        head.Children.Add(new TitleWords("WizardsDuel", 30) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });     // the gold letters of the title
        // Two centred lines (the toolkit has no text alignment, and one long line of Lato runs under the boards beside it).
        foreach (string line in new[] { "Pick your school and theirs, then step into the ring.", "Click a computer wizard to set it." })
        {
            var sub = PageParts.Label(line, 15, "#cfe0d8");
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            head.Children.Add(sub);
        }
        Grid.SetRow(head, 0);
        Body.Children.Add(head);

        // Beside the title: who is playing on the left, the other pages on the right.
        if (who is not null)
        {
            var panel = new StackPanel();
            panel.Children.Add(PageParts.Text(who.Name, 21, Sketch.Letters, bold: true));
            if (Badges.Worn(who) is { } badge) panel.Children.Add(PageParts.Text(badge.Name, 14, "#ffe7a6"));
            panel.Children.Add(PageParts.Text(PageParts.Short(who.Stats.All), 14, bottom: 5));
            panel.Children.Add(Links(HorizontalAlignment.Left,
                StatsButton = PageParts.Button("Stats", () => StatsWanted?.Invoke()),
                BadgesButton = PageParts.Button("Badges", () => BadgesWanted?.Invoke()),
                ReplaysButton = PageParts.Button("Replays", () => ReplaysWanted?.Invoke())));
            panel.Margin = new Thickness(20, 10, 0, 0);
            panel.HorizontalAlignment = HorizontalAlignment.Left;
            panel.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetRow(panel, 0);
            Body.Children.Add(panel);
        }
        var pages = Links(HorizontalAlignment.Right,
            BackButton = PageParts.Button("Back", () => BackWanted?.Invoke()),
            CardsButton = PageParts.Button("All cards", () => CardsWanted?.Invoke()),
            RulesButton = PageParts.Button("Sandbox Options", () => RulesWanted?.Invoke()),
            PageParts.MenuButton());
        var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 16, 12, 0) };
        right.Children.Add(pages);
        var sounds = Links(HorizontalAlignment.Right, new SoundButton(), new SoundButton(music: true));      // beside the title there is no room for five at 1280
        sounds.Margin = new Thickness(0, 8, 0, 0);
        right.Children.Add(sounds);
        Grid.SetRow(right, 0);
        Body.Children.Add(right);

        // The stage: the circle fills it; the two school columns sit in the side gutters the circle leaves free.
        FillPanel(leftPanel, "Your school", playerTiles, s => { player = s; Refresh(); }, HorizontalAlignment.Left);
        FillPanel(rightPanel, "Opponent's school", oppTiles, SetSchool, HorizontalAlignment.Right);
        scene.SeatClicked += Choose;
        Stage = new StartStage(scene, leftPanel, rightPanel, deckChoices, () => rightFit?.ToScreen(computerDeck.RenderBounds) ?? default);
        Grid.SetRow(Stage, 1);
        Body.Children.Add(Stage);

        // The control strip.
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(Group("Match", PickRow(
            (DuelFormat.PvE, "PvE", "Each side takes its turns together."),
            (DuelFormat.PvPAlternating, "PvP", "Turns alternate between the sides."))));
        row.Children.Add(Gap());

        var sides = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (int n in new[] { 1, 2, 3, 4, DuelChoices.MaxSide })
        {
            int size = n;
            var pick = new PickButton(n.ToString(), minWidth: 44, tip: $"{n} wizard{(n == 1 ? "" : "s")} a side");
            pick.Tapped += () => { side = size; Refresh(); };
            sidePicks.Add((n, pick));
            sides.Children.Add(pick);
        }
        row.Children.Add(Group("Wizards a side", sides));
        row.Children.Add(Gap());
        row.Children.Add(Group("Level", level));
        row.Children.Add(Gap());

        var levels = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (choice, text, tip) in new[]
                 {
                     (Difficulty.Easy, "Easy", "The other side plays simply: it casts the strongest card it can pay for."),
                     (Difficulty.Medium, "Medium", "The other side thinks ahead: it saves up, uses blades and traps, and shields."),
                     (Difficulty.Hard, "Hard", "The other side thinks ahead and reads how you play."),
                 })
        {
            var pick = new PickButton(text, minWidth: 72, tip: tip);
            pick.Tapped += () => { difficulty = choice; Refresh(); };
            easyPicks.Add((choice, pick));
            levels.Children.Add(pick);
        }
        row.Children.Add(Group("Opponent", levels));
        row.Children.Add(Gap());

        var start = new ActionButton("Enter the duel", primary: true) { FontSize = 18, Padding = new Thickness(26, 9, 26, 10), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Bottom };
        start.Click += () => Started?.Invoke(Choices());
        EnterButton = start;
        row.Children.Add(start);

        var bar = new Strip { Background = GlTheme.FeltDeep, BorderThickness = new Thickness(0, 1.5, 0, 0), Padding = new Thickness(16, 9, 16, 12) };
        bar.Child = new ScaleBox((_, room) => Math.Clamp((room.Width + 32) / 1280.0, 1.0, 1.3)) { Child = row };     // the strip grows up to 1.3 times at 1920 wide
        Grid.SetRow(bar, 2);
        Body.Children.Add(bar);
    }

    /// <summary>The stage that holds the circle and the two columns.</summary>
    internal StartStage Stage { get; private set; } = null!;

    // The boards of the page, for the router's pages and for tests.
    public ActionButton? StatsButton { get => Board("Stats", _stats); private set => _stats = value; }
    public ActionButton? BadgesButton { get => Board("Badges", _badges); private set => _badges = value; }
    public ActionButton? ReplaysButton { get => Board("Replays", _replays); private set => _replays = value; }
    public ActionButton BackButton { get => Board("Back", _back)!; private set => _back = value; }
    public ActionButton CardsButton { get => Board("AllCards", _cards)!; private set => _cards = value; }
    public ActionButton RulesButton { get => Board("SandboxOptions", _rules)!; private set => _rules = value; }
    /// <summary>Enter the duel.</summary>
    public ActionButton EnterButton { get => Board("EnterDuel", _enter)!; private set => _enter = value; }
    private ActionButton? _stats, _badges, _replays, _back, _cards, _rules, _enter;
    private ActionButton? Board(string id, ActionButton? old) => _paper is null ? old : _paper.Buttons.GetValueOrDefault(id);


    internal IReadOnlyList<(string? School, Element Tile)> PlayerTiles => TilesOf("Your", playerTiles);
    internal IReadOnlyList<(string? School, Element Tile)> OpponentTiles => TilesOf("Their", oppTiles);
    private IReadOnlyList<(string? School, Element Tile)> TilesOf(string row, List<(string? School, SchoolTile Tile)> old) => _paper is { } p
        ? new string?[] { null }.Concat(Palette.SchoolOrder).Select(s => (s, p.Spots[row + Palette.SchoolName(s ?? RandomId)])).ToArray() : old.Select(t => (t.School, (Element)t.Tile)).ToArray();
    /// <summary>The boards of a row; none when the page has none now.</summary>
    private IReadOnlyList<(T Value, Element Pick)> PicksOf<T>(string row, IEnumerable<(T Value, string Name)> all, List<(T Value, PickButton Pick)> old) => _paper is { } p
        ? all.Where(c => p.Buttons.ContainsKey(row + c.Name)).Select(c => (c.Value, (Element)p.Buttons[row + c.Name])).ToArray() : old.Select(t => (t.Value, (Element)t.Pick)).ToArray();
    private static readonly (Difficulty, string)[] Hardness = Enum.GetValues<Difficulty>().Select(d => (d, d.ToString())).ToArray();
    internal IReadOnlyList<(DuelFormat Format, Element Pick)> FormatPicks => PicksOf("Match", new[] { (DuelFormat.PvE, "PvE"), (DuelFormat.PvPAlternating, "PvP") }, formatPicks);
    internal IReadOnlyList<(int Size, Element Pick)> SidePicks => PicksOf("Side", Enumerable.Range(1, DuelChoices.MaxSide).Select(n => (n, $"{n}")), sidePicks);
    internal IReadOnlyList<(Difficulty Difficulty, Element Pick)> OpponentPicks => PicksOf("Opponent", Hardness, easyPicks);
    internal IReadOnlyList<(Difficulty Difficulty, Element Pick)> ComputerPicks => PicksOf("Computer", Hardness, computerPlays);
    /// <summary>[old look] As a part; what it holds is right in both.</summary>
    public LevelPick LevelPicker => level;
    internal Element YourDeck => Board("Decks", null) ?? (Element)deck;
    internal Element TheirDeck => Board("ComputerDeck", null) ?? (Element)computerDeck;
    public BackdropRing Scene => scene;
    public string ComputerName => computerName.Text;
    public string RightHeading => rightHeading.Text;
    public bool DeckListOpen => _decksOpen || deckChoices.IsOpen;

    /// <summary>The choices as they stand now (what Start hands on and what is remembered).</summary>
    public DuelChoices Choices() => new()
    {
        PlayerSchool = player, OpponentSchool = opponent, Format = format, SideSize = side, Difficulty = difficulty, Level = level.Level,
        Computers = picks.Values.Where(p => p.School is not null || p.Deck is not null || p.Difficulty is not null)
            .OrderBy(p => p.Seat.Team).ThenBy(p => p.Seat.Position).ToArray() is { Length: > 0 } kept ? kept : null,
    };

    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { Started?.Invoke(Choices()); e.Handled = true; }       // the default board of the page
        else base.OnKeyDown(e);
    }

    /// <summary>The computer wizard the right column edits now.</summary>
    internal Seat ChosenComputer => chosen;

    /// <summary>A click on a wizard in the circle: a computer wizard is chosen, your own does nothing.</summary>
    internal void Choose(Seat seat)
    {
        if (seat == new Seat(0, 0) || seat.Position >= side) return;
        chosen = seat;
        _decksOpen = false;
        deckChoices.IsOpen = false;
        Refresh();
    }

    /// <summary>The number of a computer wizard on this screen: the other side first, then your helpers.</summary>
    internal static int Number(Seat seat, int side) => seat.Team == 1 ? seat.Position + 1 : side + seat.Position;

    private ComputerPick PickOf(Seat seat) => picks.GetValueOrDefault(seat) ?? new ComputerPick(seat);

    private string? SchoolOf(Seat seat) => seat == new Seat(0, 0) ? player : seat == FirstOfThem ? opponent : PickOf(seat).School;

    private void SetSchool(string? school)
    {
        var pick = PickOf(chosen);
        if (!Same(SchoolOf(chosen), school)) pick = pick with { Deck = null };          // a deck belongs to its school
        if (chosen == FirstOfThem) opponent = school;
        else pick = pick with { School = school };
        picks[chosen] = pick;
        Refresh();
    }

    private void SetComputer(ComputerPick pick)
    {
        picks[pick.Seat] = pick;
        _decksOpen = false;
        deckChoices.IsOpen = false;
        Refresh();
    }

    /// <summary>The ready-made decks that suit the duel, then the player's own of the school.</summary>
    private IReadOnlyList<Deck> DecksFor(string school) => pack is null ? Array.Empty<Deck>()
        : DeckRules.Ready(pack, school, format, level.Level)
            .Concat((decks?.HomeMade ?? Array.Empty<Deck>()).Where(d => d.School == school && DeckRules.IsFine(pack, d) && DeckRules.CanBePlayed(pack, d, format, level.Level)))
            .ToArray();

    /// <summary>The choices of the deck list of the chosen computer: Random, then its decks (the list opens beside the button). The one it plays now is bright, the others dark.</summary>
    internal IReadOnlyList<ActionButton> ComputerDeckChoices()
    {
        deckList.Children.Clear();
        var pick = PickOf(chosen);
        var made = new List<ActionButton>();
        void Add(string text, Deck? choice)
        {
            var b = new ActionButton(text) { FontSize = 15, Padding = new Thickness(10, 4, 10, 5), Margin = new Thickness(0, 0, 0, 4), Picked = pick.Deck?.Id == choice?.Id };
            b.Click += () => SetComputer(pick with { Deck = choice });
            deckList.Children.Add(b);
            made.Add(b);
        }
        Add("A random one", null);
        if (SchoolOf(chosen) is { } school)
            foreach (var d in DecksFor(school)) Add(d.Name, d);
        return made;
    }

    /// <summary>Under the computer's deck: Easy, Medium or Hard for this one alone (the other side only). Tapping the lit one again leaves it to the Opponent switch of the bar.</summary>
    private void FillComputerParts(StackPanel sp)
    {
        computerDeck.Margin = new Thickness(3, 8, 3, 2);
        computerDeck.Click += () =>
        {
            ComputerDeckChoices();
            deckChoices.Open(deckList);
        };
        sp.Children.Add(computerDeck);

        playsCaption.HorizontalAlignment = HorizontalAlignment.Center;
        playsCaption.Margin = new Thickness(0, 0, 0, 5);
        plays.Children.Add(playsCaption);
        var cells = new List<Element>();
        foreach (var (choice, text, tip) in new[]
                 {
                     (Difficulty.Easy, "Easy", "This wizard plays simply. Click again to leave it to the Opponent switch below."),
                     (Difficulty.Medium, "Medium", "This wizard thinks ahead. Click again to leave it to the Opponent switch below."),
                     (Difficulty.Hard, "Hard", "This wizard thinks ahead and reads how you play. Click again to leave it to the Opponent switch below."),
                 })
        {
            var pick = new PickButton(text, minWidth: 40, tip: tip) { Padding = new Thickness(2, 7, 2, 8), Margin = new Thickness(0, 0, 4, 0) };      // the column is narrow: with the usual room the words were cut off
            pick.Tapped += () =>
            {
                var p = PickOf(chosen);
                SetComputer(p with { Difficulty = p.Difficulty == choice ? null : choice });
            };
            computerPlays.Add((choice, pick));
            cells.Add(pick);
        }
        plays.Children.Add(Columns(3, cells));
        sp.Children.Add(plays);
    }

    private static StackPanel Links(HorizontalAlignment align, params ActionButton[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Top };
        foreach (var b in buttons)
        {
            b.Padding = new Thickness(10, 5, 10, 6);
            b.Margin = new Thickness(0, 0, 4, 0);
            b.FontSize = 16;
            row.Children.Add(b);
        }
        return row;
    }

    private static Element Gap() => new Border { Width = 34 };

    private static Element Group(string caption, Element control)
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        var l = PageParts.Label(caption, 14, "#cfe0d8");
        l.Margin = new Thickness(2, 0, 0, 4);
        sp.Children.Add(l);
        sp.Children.Add(control);
        return sp;
    }

    /// <summary>A grid of equal columns, the cells in reading order (WPF <c>UniformGrid</c>).</summary>
    internal static Grid Columns(int columns, IReadOnlyList<Element> cells)
    {
        var grid = new Grid();
        for (int c = 0; c < columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        for (int r = 0; r < (cells.Count + columns - 1) / columns; r++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < cells.Count; i++)
        {
            Grid.SetRow(cells[i], i / columns);
            Grid.SetColumn(cells[i], i % columns);
            grid.Children.Add(cells[i]);
        }
        return grid;
    }

    private Element PickRow(params (DuelFormat Format, string Text, string Tip)[] items)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (f, text, tip) in items)
        {
            var pick = new PickButton(text, minWidth: 64, tip: tip);
            pick.Tapped += () => { format = f; Refresh(); };
            formatPicks.Add((f, pick));
            sp.Children.Add(pick);
        }
        return sp;
    }

    private void FillPanel(StickerBorder panel, string heading, List<(string? School, SchoolTile Tile)> tiles, Action<string?> pick, HorizontalAlignment align)
    {
        SceneBackdrop.StylePanel(panel, align);
        bool theirs = ReferenceEquals(tiles, oppTiles);

        var sp = new StackPanel();
        if (theirs)
        {
            computerName.HorizontalAlignment = HorizontalAlignment.Center;
            computerName.ToolTip = "Click a wizard in the circle to set another one.";
            sp.Children.Add(computerName);
        }
        var h = PageParts.Label(heading, 16, Palette.Paper, bold: true);
        h.HorizontalAlignment = HorizontalAlignment.Center;
        h.Margin = new Thickness(0, 0, 0, 5);
        sp.Children.Add(h);
        if (theirs) rightHeading = h;

        var cells = new List<Element>();
        foreach (string? school in new string?[] { null }.Concat(Palette.SchoolOrder))
        {
            string? captured = school;
            var tile = new SchoolTile(school);
            tile.Tapped += () => pick(captured);
            tiles.Add((school, tile));
            cells.Add(tile);
        }
        sp.Children.Add(Columns(2, cells));
        if (!theirs && decks is not null)
        {
            deck.Click += () => DecksWanted?.Invoke(player ?? Palette.SchoolOrder[0]);
            deck.Margin = new Thickness(3, 8, 3, 2);
            sp.Children.Add(deck);
        }
        if (theirs) FillComputerParts(sp);
        var fit = ScaleBox.DownOnly();       // a short window shrinks the column
        fit.Child = sp;
        if (theirs) rightFit = fit;
        panel.Child = fit;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Marks every control with the current choices and puts the matching wizards on their places.</summary>
    private void Refresh()
    {
        foreach (var (school, tile) in playerTiles) tile.On = Same(school, player);
        if (chosen.Position >= side) chosen = FirstOfThem;
        var pick = PickOf(chosen);
        PageParts.SayShadowed(computerName, $"Computer {Number(chosen, side)}");
        PageParts.Say(rightHeading, chosen.Team == 1 ? "Opponent's school" : "Teammate's school");
        foreach (var (school, tile) in oppTiles) tile.On = Same(school, SchoolOf(chosen));
        computerDeck.Show(pick.Deck, "A random one", tip: SchoolOf(chosen) is null ? "A random school plays a random deck. Pick a school to pick its deck."
            : "Click to pick the deck this wizard plays.");
        computerDeck.Visibility = pack is null ? Visibility.Collapsed : Visibility.Visible;
        plays.Visibility = chosen.Team == 1 ? Visibility.Visible : Visibility.Collapsed;
        PageParts.Say(playsCaption, pick.Difficulty is null ? "Plays as the bar says" : "Plays, this one only");
        foreach (var (choice, p) in computerPlays) p.On = pick.Difficulty == choice;
        foreach (var (f, p) in formatPicks) p.On = f == format;
        foreach (var (size, p) in sidePicks) p.On = size == side;
        deck.Show(player is null ? null : decks?.Chosen(player), "A random one", decks?.Problem(player, format, level.Level));
        foreach (var (choice, p) in easyPicks) p.On = choice == difficulty;

        if (_paper is not null)
        {
            Lay();
            return;
        }
        scene.Show(side, SceneSeats(), new[] { chosen });
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>The wizards for the current picks: your pick on your first place, theirs on theirs; every other place (and a "Random" pick) is a plain grey wizard, because a
    /// computer wizard of a random school is drawn at the start.</summary>
    private IEnumerable<(Seat, string)> SceneSeats()
    {
        for (int team = 0; team <= 1; team++)
            for (int pos = 0; pos < side; pos++)
                yield return (new Seat(team, pos), SchoolOf(new Seat(team, pos)) ?? RandomId);
    }

    /// <summary>The control strip: a line across its top, as the WPF border that has only a top edge (the toolkit's border draws all four or none).</summary>
    private sealed class Strip : Border
    {
        public override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(GlTheme.Brush("#3a6e6f"), null, new Rect(RenderBounds.X, RenderBounds.Y, RenderBounds.Width, 1.5));
        }
    }
}
