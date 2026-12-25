using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The start screen. The duelling circle is the background: your chosen wizard stands on your place and the opponent's on
/// theirs, and both change as you pick. The school choices are marks with names (our own small emblem for each school) in
/// the two side columns, yours on the left and theirs on the right, as in the circle. Along the bottom: PvE or PvP, wizards
/// a side, the gentler-opponent switch and the start button. The last choices are remembered. The circle scene is the same
/// <see cref="CircleView"/> the duel uses, shown read-only with its name plates hidden.
/// </summary>
internal sealed class StartScreen : Grid
{
    private const string RandomId = "random";

    private string? _player;
    private string? _opponent;
    private DuelFormat _format;
    private int _side;
    private Difficulty _difficulty = Difficulty.Medium;
    private readonly LevelPick _level = new();

    private readonly CircleView _scene = new();
    private readonly List<(string? School, SchoolTile Tile)> _playerTiles = new();
    private readonly List<(string? School, SchoolTile Tile)> _oppTiles = new();
    private readonly List<(DuelFormat Format, PickButton Pick)> _formatPicks = new();
    private readonly List<(int Size, PickButton Pick)> _sidePicks = new();
    private readonly List<(Difficulty Difficulty, PickButton Pick)> _easyPicks = new();
    private readonly Border _leftPanel = new StickerBorder();
    private readonly Border _rightPanel = new StickerBorder();

    public event Action<DuelChoices>? Started;
    public event Action? CardsWanted;
    public event Action? StatsWanted;
    /// <summary>Back to the modes page (0.8.4.2): the Tournament and Boss fights buttons moved there.</summary>
    public event Action? BackWanted;
    public event Action? RulesWanted;
    public event Action? BadgesWanted;
    public event Action? ReplaysWanted;
    // Each computer wizard is set by clicking it (user, 2026-12-05): the right column then edits that one. The school of the
    // first of the other side is _opponent, everything else of every computer is in _picks.
    private readonly Dictionary<Seat, ComputerPick> _picks = new();
    private Seat _chosen = new(1, 0);
    private readonly ContentPack? _pack;
    private readonly TextBlock _computerName = Theme.Label("", 19, Theme.Heading, Sketch.Letters, bold: true);
    private TextBlock _rightHeading = new();
    private readonly DeckButton _computerDeck = new("Their deck", "ComputerDeck");
    private readonly Popup _deckChoices = new() { Placement = PlacementMode.Left, StaysOpen = false, AllowsTransparency = true, HorizontalOffset = -6 };
    private readonly StackPanel _deckList = new();
    private readonly List<(Difficulty Difficulty, PickButton Pick)> _computerPlays = new();
    private readonly TextBlock _playsCaption = Theme.Label("", 13, Theme.Body, "#f6e2c0");
    private readonly StackPanel _plays = new() { Margin = new Thickness(3, 6, 3, 0) };
    /// <summary>The decks of this school.</summary>
    public event Action<string>? DecksWanted;

    private readonly DeckBook? _decks;
    private readonly DeckButton _deck = new();

    /// <param name="player">Who is signed in.</param>
    /// <param name="decks">Their decks.</param>
    /// <param name="pack">The cards, for the decks a computer wizard may get.</param>
    public StartScreen(DuelChoices last, Player? player = null, DeckBook? decks = null, ContentPack? pack = null)
    {
        _pack = pack;
        PageParts.LeaveOnEscape(this, () => { });      // Esc: to the main screen (user, 2026-12-05)
        _decks = decks;
        _player = Palette.IsMainSchool(last.PlayerSchool) ? last.PlayerSchool : null;
        _opponent = Palette.IsMainSchool(last.OpponentSchool) ? last.OpponentSchool : null;
        _format = last.Format;
        _side = Math.Clamp(last.SideSize, 1, DuelChoices.MaxSide);
        _difficulty = last.Difficulty;
        foreach (var p in last.Computers ?? Array.Empty<ComputerPick>()) _picks[p.Seat] = p with { School = p.Seat == FirstOfThem ? null : p.School };
        _level.Level = WizardLevels.Fit(last.Level);
        _level.Changed += _ => Refresh();
        Background = Sketch.Felt;
        LookPage.StandIn(this, Places.Square, 118);
        if (NewLook.On)
        {
            _who = player;
            _paper = new PaperHost();
            (_sound, _music) = (_paper.Keep(new SoundButton()), _paper.Keep(new SoundButton(music: true)));
            Children.Add(_paper);
            Focusable = true;
            KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Started?.Invoke(Choices()); } };       // the default button of the page
            AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, _) => Focus()), handledEventsToo: true);  // a click leaves the keys with the page, so Enter still enters the duel
            Loaded += (_, _) => Focus();
            Refresh();
            return;
        }
        Build(player);
        Refresh();
    }

    // [new look] The page as it was drawn: laid out in PlayPages, for both versions.
    private PaperHost? _paper;
    private object _sound = null!, _music = null!;
    private Player? _who;
    private bool _decksOpen;

    private void Lay()
    {
        var pick = PickOf(_chosen);
        string? theirs = SchoolOf(_chosen);
        var list = new List<(string Id, string Text, bool Chosen, Action Click)>();
        if (_decksOpen)
        {
            list.Add(("ComputerDeckRandom", "A random one", pick.Deck is null, () => SetComputer(pick with { Deck = null })));
            if (theirs is not null) foreach (var d in DecksFor(theirs)) list.Add(($"ComputerDeck{d.Id}", d.Name, pick.Deck?.Id == d.Id, () => SetComputer(pick with { Deck = d })));
        }
        var view = new DuelSetup(_who?.Name, _who is null ? null : Badges.Worn(_who)?.Name, _who is null ? null : PageParts.Short(_who.Stats.All), _format, _side, _level.Level, _difficulty, _chosen, Number(_chosen, _side), pick.Difficulty, _chosen.Team == 1,
            _decks is null ? null : _player is null || _decks.Chosen(_player) is null ? "A random deck" : _deck.Shown, _deck.ToolTip as string, _decks?.Problem(_player, _format, _level.Level),
            _pack is null ? null : pick.Deck?.Name ?? "A random deck", _computerDeck.ToolTip as string, _decksOpen ? list : null, SchoolOf);
        var acts = new DuelSetupActs(() => BackWanted?.Invoke(), () => CardsWanted?.Invoke(), () => RulesWanted?.Invoke(), () => StatsWanted?.Invoke(), () => BadgesWanted?.Invoke(), () => ReplaysWanted?.Invoke(),
            () => DecksWanted?.Invoke(_player ?? Palette.SchoolOrder[0]), () => Decks(true), () => Decks(false), () => Started?.Invoke(Choices()),
            s => { _player = s; Refresh(); }, SetSchool, f => { _format = f; Refresh(); }, n => { _side = n; Refresh(); }, n => { _level.Level = n; Refresh(); }, d => { _difficulty = d; Refresh(); },
            d => SetComputer(pick with { Difficulty = pick.Difficulty == d ? null : d }), Choose);
        _paper!.Show(p => PlayPages.Setup(p, view, acts, _sound, _music, (team, mark) => (PlaceSign.Name(team, mark), PlaceSign.Colour(team, mark))));
    }

    private void Decks(bool open)
    {
        _decksOpen = open;
        Lay();
    }

    private void Build(Player? player)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Title.
        var head = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 4) };
        var title = new TitleWords("WizardsDuel", 30) { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) };   // the gold letters of the title
        var sub = Theme.Label("Pick your school and theirs, then step into the ring. Click a computer wizard to set it.", 15, Theme.Body, "#cfe0d8");
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        sub.TextAlignment = TextAlignment.Center;
        head.Children.Add(title);
        head.Children.Add(sub);
        SetRow(head, 0);
        Children.Add(head);

        // Beside the title: who is playing on the left, the other pages on the right.
        if (player is not null)
        {
            var who = new StackPanel();
            who.Children.Add(PageParts.Text(player.Name, 21, Sketch.Letters, bold: true));
            if (Badges.Worn(player) is { } badge)
                who.Children.Add(PageParts.Text(badge.Name, 14, "#ffe7a6").With(t => t.FontStyle = FontStyles.Italic));
            who.Children.Add(PageParts.Text(PageParts.Short(player.Stats.All), 14, bottom: 5));
            who.Children.Add(Links(HorizontalAlignment.Left,
                PageParts.Button("Stats", "Stats", () => StatsWanted?.Invoke()),
                PageParts.Button("Badges", "Badges", () => BadgesWanted?.Invoke()),
                PageParts.Button("Replays", "Replays", () => ReplaysWanted?.Invoke())));
            who.Margin = new Thickness(20, 10, 0, 0);
            who.HorizontalAlignment = HorizontalAlignment.Left;
            Children.Add(who);
        }
        var pages = Links(HorizontalAlignment.Right,
            PageParts.Button("Back", "Back", () => BackWanted?.Invoke()),
            PageParts.Button("All cards", "AllCards", () => CardsWanted?.Invoke()),
            PageParts.Button("Sandbox Options", "SandboxOptions", () => RulesWanted?.Invoke()),
            PageParts.MenuButton());
        var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 16, 12, 0) };
        right.Children.Add(pages);
        right.Children.Add(Links(HorizontalAlignment.Right, new SoundButton(), new SoundButton(music: true)).With(l => l.Margin = new Thickness(0, 8, 0, 0)));      // beside the title there is no room for five at 1280
        Children.Add(right);

        // The stage: the circle fills it; the two school columns sit in the side gutters the circle leaves free.
        var stage = new Grid { ClipToBounds = true };
        stage.Children.Add(_scene);
        FillPanel(_leftPanel, "Your school", _playerTiles, s => { _player = s; Refresh(); }, HorizontalAlignment.Left);
        FillPanel(_rightPanel, "Opponent's school", _oppTiles, SetSchool, HorizontalAlignment.Right);
        _scene.SeatClicked += Choose;
        stage.Children.Add(_leftPanel);
        stage.Children.Add(_rightPanel);
        SceneBackdrop.FitGutters(stage, _scene, _leftPanel, _rightPanel);
        SetRow(stage, 1);
        Children.Add(stage);

        // The control strip.
        var bar = new Border
        {
            Background = Theme.FeltDeep, BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(0, 1.5, 0, 0),
            Padding = new Thickness(16, 9, 16, 12),
        };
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
            pick.Tapped += () => { _side = size; Refresh(); };
            AutomationProperties.SetAutomationId(pick, $"Side{n}");
            AutomationProperties.SetName(pick, $"{n} wizards a side");
            _sidePicks.Add((n, pick));
            sides.Children.Add(pick);
        }
        row.Children.Add(Group("Wizards a side", sides));
        row.Children.Add(Gap());
        row.Children.Add(Group("Level", _level));
        row.Children.Add(Gap());

        var levels = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (difficulty, text, tip) in new[]
                 {
                     (Difficulty.Easy, "Easy", "The other side plays simply: it casts the strongest card it can pay for."),
                     (Difficulty.Medium, "Medium", "The other side thinks ahead: it saves up, uses blades and traps, and shields."),
                     (Difficulty.Hard, "Hard", "The other side thinks ahead and reads how you play."),
                 })
        {
            var pick = new PickButton(text, minWidth: 72, tip: tip);
            pick.Tapped += () => { _difficulty = difficulty; Refresh(); };
            AutomationProperties.SetAutomationId(pick, $"Opponent{text}");
            _easyPicks.Add((difficulty, pick));
            levels.Children.Add(pick);
        }
        row.Children.Add(Group("Opponent", levels));
        row.Children.Add(Gap());

        var start = new ActionButton("Enter the duel", primary: true) { FontSize = 18, IsDefault = true };
        start.Padding = new Thickness(26, 9, 26, 10);
        start.Margin = new Thickness(0);
        start.VerticalAlignment = VerticalAlignment.Bottom;
        start.Click += (_, _) => Started?.Invoke(Choices());
        AutomationProperties.SetAutomationId(start, "EnterDuel");
        row.Children.Add(start);

        bar.Child = row;
        SceneBackdrop.ScaleWithWindow(bar, row);
        SetRow(bar, 2);
        Children.Add(bar);
    }

    /// <summary>The choices as they stand now (what Start hands on and what is remembered).</summary>
    internal DuelChoices Choices() => new()
    {
        PlayerSchool = _player, OpponentSchool = _opponent, Format = _format, SideSize = _side, Difficulty = _difficulty, Level = _level.Level,
        Computers = _picks.Values.Where(p => p.School is not null || p.Deck is not null || p.Difficulty is not null)
            .OrderBy(p => p.Seat.Team).ThenBy(p => p.Seat.Position).ToArray() is { Length: > 0 } kept ? kept : null,
    };

    private static readonly Seat FirstOfThem = new(1, 0);

    /// <summary>The computer wizard the right column edits now.</summary>
    internal Seat ChosenComputer => _chosen;

    /// <summary>A click on a wizard in the circle: a computer wizard is chosen, your own does nothing.</summary>
    internal void Choose(Seat seat)
    {
        if (seat == new Seat(0, 0) || seat.Position >= _side) return;
        _chosen = seat;
        _decksOpen = false;
        _deckChoices.IsOpen = false;
        Refresh();
    }

    /// <summary>The number of a computer wizard on this screen: the other side first, then your helpers.</summary>
    internal static int Number(Seat seat, int side) => seat.Team == 1 ? seat.Position + 1 : side + seat.Position;

    private ComputerPick PickOf(Seat seat) => _picks.GetValueOrDefault(seat) ?? new ComputerPick(seat);

    private string? SchoolOf(Seat seat) => seat == new Seat(0, 0) ? _player : seat == FirstOfThem ? _opponent : PickOf(seat).School;

    private void SetSchool(string? school)
    {
        var pick = PickOf(_chosen);
        if (!Same(SchoolOf(_chosen), school)) pick = pick with { Deck = null };          // a deck belongs to its school
        if (_chosen == FirstOfThem) _opponent = school;
        else pick = pick with { School = school };
        _picks[_chosen] = pick;
        Refresh();
    }

    private void SetComputer(ComputerPick pick)
    {
        _picks[pick.Seat] = pick;
        _decksOpen = false;
        _deckChoices.IsOpen = false;
        Refresh();
    }

    /// <summary>The ready-made decks that suit the duel, then the player's own of the school.</summary>
    private IReadOnlyList<Deck> DecksFor(string school) => _pack is null ? Array.Empty<Deck>()
        : DeckRules.Ready(_pack, school, _format, _level.Level)
            .Concat((_decks?.HomeMade ?? Array.Empty<Deck>()).Where(d => d.School == school && DeckRules.IsFine(_pack, d) && DeckRules.CanBePlayed(_pack, d, _format, _level.Level)))
            .ToArray();

    /// <summary>The choices of the deck list of the chosen computer: Random, then its decks (the list opens beside the button).</summary>
    internal IReadOnlyList<ActionButton> ComputerDeckChoices()
    {
        _deckList.Children.Clear();
        var pick = PickOf(_chosen);
        void Add(string text, Deck? deck)
        {
            var b = new ActionButton(text) { FontSize = 15, Padding = new Thickness(10, 4, 10, 5), Margin = new Thickness(0, 0, 0, 4), HorizontalContentAlignment = HorizontalAlignment.Left };
            if (pick.Deck?.Id == deck?.Id) (b.BorderBrush, b.BorderThickness) = (Theme.Gold, new Thickness(3));
            b.Click += (_, _) => SetComputer(pick with { Deck = deck });
            AutomationProperties.SetAutomationId(b, deck is null ? "ComputerDeckRandom" : $"ComputerDeck{deck.Id}");
            _deckList.Children.Add(b);
        }
        Add("A random one", null);
        if (SchoolOf(_chosen) is { } school)
            foreach (var deck in DecksFor(school)) Add(deck.Name, deck);
        return _deckList.Children.OfType<ActionButton>().ToArray();
    }

    /// <summary>Under the computer's deck: Easy, Medium or Hard for this one alone (the other side only). Tapping the lit one again
    /// leaves it to the Opponent switch of the bar.</summary>
    private void FillComputerParts(StackPanel sp)
    {
        _computerDeck.Margin = new Thickness(3, 8, 3, 2);
        _computerDeck.Click += (_, _) =>
        {
            ComputerDeckChoices();
            _deckChoices.IsOpen = true;
        };
        _deckChoices.PlacementTarget = _computerDeck;
        _deckChoices.Child = new Border
        {
            Background = Theme.Brush("#1d4547"), BorderBrush = Theme.Gold, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 7, 8, 4), MaxHeight = 420,
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _deckList },
        };
        sp.Children.Add(_computerDeck);
        sp.Children.Add(_deckChoices);

        _playsCaption.HorizontalAlignment = HorizontalAlignment.Center;
        _playsCaption.Margin = new Thickness(0, 0, 0, 5);
        _plays.Children.Add(_playsCaption);
        var row = new UniformGrid { Columns = 3 };
        foreach (var (difficulty, text, tip) in new[]
                 {
                     (Difficulty.Easy, "Easy", "This wizard plays simply. Click again to leave it to the Opponent switch below."),
                     (Difficulty.Medium, "Medium", "This wizard thinks ahead. Click again to leave it to the Opponent switch below."),
                     (Difficulty.Hard, "Hard", "This wizard thinks ahead and reads how you play. Click again to leave it to the Opponent switch below."),
                 })
        {
            var pick = new PickButton(text, minWidth: 40, tip: tip) { Padding = new Thickness(2, 7, 2, 8), Margin = new Thickness(0, 0, 4, 0) };      // the column is narrow: with the usual room the words were cut off
            pick.Tapped += () =>
            {
                var p = PickOf(_chosen);
                SetComputer(p with { Difficulty = p.Difficulty == difficulty ? null : difficulty });
            };
            AutomationProperties.SetAutomationId(pick, $"Computer{text}");
            _computerPlays.Add((difficulty, pick));
            row.Children.Add(pick);
        }
        _plays.Children.Add(row);
        sp.Children.Add(_plays);
    }

    private static StackPanel Links(HorizontalAlignment side, params ActionButton[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Top };
        foreach (var b in buttons)
        {
            b.Padding = new Thickness(10, 5, 10, 6);
            b.Margin = new Thickness(0, 0, 4, 0);
            b.FontSize = 16;
            row.Children.Add(b);
        }
        return row;
    }

    private static UIElement Gap() => new Border { Width = 34 };

    private static UIElement Group(string caption, UIElement control)
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        var l = Theme.Label(caption, 14, Theme.Body, "#cfe0d8");
        l.Margin = new Thickness(2, 0, 0, 4);
        sp.Children.Add(l);
        sp.Children.Add(control);
        return sp;
    }

    private UIElement PickRow(params (DuelFormat Format, string Text, string Tip)[] items)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (format, text, tip) in items)
        {
            var pick = new PickButton(text, minWidth: 64, tip: tip);
            pick.Tapped += () => { _format = format; Refresh(); };
            AutomationProperties.SetAutomationId(pick, $"Match{text}");
            _formatPicks.Add((format, pick));
            sp.Children.Add(pick);
        }
        return sp;
    }

    private void FillPanel(Border panel, string heading, List<(string? School, SchoolTile Tile)> tiles,
        Action<string?> pick, HorizontalAlignment side)
    {
        SceneBackdrop.StylePanel(panel, side);

        var sp = new StackPanel();
        if (ReferenceEquals(tiles, _oppTiles))
        {
            Sketch.OnBoard(_computerName);
            _computerName.HorizontalAlignment = HorizontalAlignment.Center;
            _computerName.ToolTip = "Click a wizard in the circle to set another one.";
            AutomationProperties.SetAutomationId(_computerName, "ComputerName");
            sp.Children.Add(_computerName);
        }
        var h = Theme.Label(heading, 16, Theme.Heading, Palette.Paper, bold: true);
        h.HorizontalAlignment = HorizontalAlignment.Center;
        h.Margin = new Thickness(0, 0, 0, 5);
        sp.Children.Add(h);
        if (ReferenceEquals(tiles, _oppTiles)) _rightHeading = h;

        var grid = new UniformGrid { Columns = 2 };
        foreach (string? school in new string?[] { null }.Concat(Palette.SchoolOrder))
        {
            string? captured = school;
            var tile = new SchoolTile(school);
            tile.Tapped += () => pick(captured);
            AutomationProperties.SetAutomationId(tile, $"{(ReferenceEquals(tiles, _playerTiles) ? "Your" : "Their")}{Palette.SchoolName(school ?? RandomId)}");
            tiles.Add((school, tile));
            grid.Children.Add(tile);
        }
        sp.Children.Add(grid);
        if (ReferenceEquals(tiles, _playerTiles) && _decks is not null)
        {
            _deck.Click += (_, _) => DecksWanted?.Invoke(_player ?? Palette.SchoolOrder[0]);
            _deck.Margin = new Thickness(3, 8, 3, 2);
            sp.Children.Add(_deck);
        }
        if (ReferenceEquals(tiles, _oppTiles)) FillComputerParts(sp);
        panel.Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = sp };     // a short window shrinks the column
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Marks every control with the current choices and puts the matching wizards on their places.</summary>
    private void Refresh()
    {
        foreach (var (school, tile) in _playerTiles) tile.On = Same(school, _player);
        if (_chosen.Position >= _side) _chosen = FirstOfThem;
        var chosen = PickOf(_chosen);
        _computerName.Text = $"Computer {Number(_chosen, _side)}";
        _rightHeading.Text = _chosen.Team == 1 ? "Opponent's school" : "Teammate's school";
        foreach (var (school, tile) in _oppTiles) tile.On = Same(school, SchoolOf(_chosen));
        _computerDeck.Show(chosen.Deck, "A random one", tip: SchoolOf(_chosen) is null ? "A random school plays a random deck. Pick a school to pick its deck."
            : "Click to pick the deck this wizard plays.");
        _computerDeck.Visibility = _pack is null ? Visibility.Collapsed : Visibility.Visible;
        _plays.Visibility = _chosen.Team == 1 ? Visibility.Visible : Visibility.Collapsed;
        _playsCaption.Text = chosen.Difficulty is null ? "Plays as the bar says" : "Plays, this one only";
        foreach (var (difficulty, pick) in _computerPlays) pick.On = chosen.Difficulty == difficulty;
        foreach (var (format, pick) in _formatPicks) pick.On = format == _format;
        foreach (var (size, pick) in _sidePicks) pick.On = size == _side;
        _deck.Show(_player is null ? null : _decks?.Chosen(_player), "A random one", _decks?.Problem(_player, _format, _level.Level));
        foreach (var (difficulty, pick) in _easyPicks) pick.On = difficulty == _difficulty;

        if (_paper is not null)
        {
            Lay();
            return;
        }
        _scene.Show(SceneView(), _side, Array.Empty<Seat>(), null, new[] { _chosen });
        SceneBackdrop.HidePlates(_scene);
        foreach (var part in _scene.Children.OfType<FrameworkElement>().Where(e => e is SigilDisc or WizardFigure)) part.Cursor = Cursors.Hand;
    }

    /// <summary>The scene for the current picks: your pick on your first place, theirs on theirs; every other place (and a
    /// "Random" pick) is a plain grey wizard, because a computer wizard of a random school is drawn at the start.</summary>
    private DuelView SceneView()
    {
        var wizards = new List<WizardView>();
        for (int team = 0; team <= 1; team++)
            for (int pos = 0; pos < _side; pos++)
            {
                string school = SchoolOf(new Seat(team, pos)) ?? RandomId;
                wizards.Add(new WizardView(new Seat(team, pos), $"{Palette.SchoolName(school)} wizard", school, _level.Level,
                    1000, 1000, 0, 0, Array.Empty<CombatantEffect>(), false, team == 0 && pos == 0));
            }
        return new DuelView(1, 0, _format, wizards.Select(w => w.Seat).ToArray(), null, wizards,
            Array.Empty<CardView>(), 0, 0);
    }

    // ---- small controls ----

    /// <summary>A border that can be clicked or chosen with the keyboard (Enter or Space).</summary>
    internal abstract class Tappable : StickerBorder
    {
        public event Action? Tapped;

        protected Tappable()
        {
            Cursor = Cursors.Hand;
            Focusable = true;
            MouseLeftButtonDown += (_, e) => { Tapped?.Invoke(); e.Handled = true; };
            KeyDown += (_, e) =>
            {
                if (e.Key is Key.Enter or Key.Space) { Tapped?.Invoke(); e.Handled = true; }
            };
        }
    }

    /// <summary>The deck that is played now; a click goes to the decks.</summary>
    internal sealed class DeckButton : Button
    {
        private readonly TextBlock _name = Theme.Label("", 15, Theme.Heading, Sketch.Letters, bold: true);
        private readonly TextBlock _caption = Theme.Label("Your deck", 13, Theme.Body, "#f6e2c0");
        private readonly string _label;

        internal string Caption => _caption.Text;

        public DeckButton(string label = "Your deck", string id = "Decks")
        {
            _label = label;
            if (NewLook.On) (_name.FontSize, _name.Margin) = (19, new Thickness(4, 5, 4, 5));
            Sketch.OnBoard(_name);
            _name.TextWrapping = TextWrapping.NoWrap;
            _name.TextTrimming = TextTrimming.CharacterEllipsis;
            _name.HorizontalAlignment = HorizontalAlignment.Center;
            _caption.HorizontalAlignment = HorizontalAlignment.Center;
            Content = new StackPanel { Children = { _caption, _name } };
            Cursor = Cursors.Hand;
            var border = new FrameworkElementFactory(typeof(StickerBorder));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            border.SetValue(Border.BackgroundProperty, Sketch.Wood);
            border.SetValue(Border.BorderBrushProperty, Theme.Brush(Sketch.Rim));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(2.4));
            border.SetValue(MarginProperty, new Thickness(3, 3, 4, 5));
            border.SetValue(StickerBorder.InnerLineProperty, true);
            border.SetValue(Border.PaddingProperty, new Thickness(8, 3, 8, 6));
            border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            Template = new ControlTemplate(typeof(DeckButton)) { VisualTree = border };
            Ground.SetPaper(this, false);       // its words lie on the board, whatever is round it
            AutomationProperties.SetAutomationId(this, id);
        }

        internal string Shown => _name.Text;

        /// <param name="deck">null = the school is random.</param>
        /// <param name="none">What to say then.</param>
        /// <param name="problem">Why the deck is no good for the duel that is picked, or null.</param>
        /// <param name="tip">The tip, when it is not the player's own deck.</param>
        public void Show(Deck? deck, string none, string? problem = null, string? tip = null)
        {
            _name.Text = deck?.Name ?? none;
            _caption.Text = problem is null ? _label : $"{_label}, too few cards";
            if (NewLook.On) _caption.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;      // the name alone, in cut letters
            _caption.Foreground = Theme.Brush(problem is null ? "#f6e2c0" : PageParts.Bad);
            ToolTip = tip ?? (deck is null ? "Click to look at your decks."
                : $"{deck.Name}: {DeckPage.Size(deck)}. {(problem is null ? "" : problem + " ")}Click to pick another deck or to make your own.");
            AutomationProperties.SetName(this, $"{_label}: {_name.Text}");
        }
    }

    /// <summary>A plain choice button in a row (PvE or PvP, a wizard count). Gold when chosen.</summary>
    internal sealed class PickButton : Tappable
    {
        private readonly LetteredText _text;
        private bool _on;

        public PickButton(string text, double minWidth, string? tip)
        {
            CornerRadius = new CornerRadius(5);
            Margin = new Thickness(0, 0, 10, 0);
            MinWidth = minWidth;
            Padding = new Thickness(14, 7, 14, 8);
            _text = new LetteredText { Text = text, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Child = _text;
            ToolTip = tip;
            AutomationProperties.SetName(this, text);
            MouseEnter += (_, _) => Restyle();
            MouseLeave += (_, _) => Restyle();
            Restyle();
        }

        public bool On
        {
            get => _on;
            set { _on = value; Restyle(); }
        }

        private string? _poster;

        /// <summary>New look: the button as a poster, a picture over its words on paper of its own colour.</summary>
        internal void AsPoster(FrameworkElement picture, string paper, double width)
        {
            _poster = paper;
            (Width, Padding, _text.FontSize, _text.Margin) = (width, new Thickness(12, 14, 12, 16), 28, new Thickness(0, 8, 0, 0));
            Child = null;
            var stack = new StackPanel();
            stack.Children.Add(picture);
            stack.Children.Add(_text);
            Child = stack;
            Restyle();
        }

        /// <summary>What it says.</summary>
        internal string Text
        {
            get => _text.Text;
            set { _text.Text = value; AutomationProperties.SetName(this, value); }
        }

        private void Restyle()
        {
            if (_poster is { } paper)
            {
                (Exact, InnerLine, BorderThickness) = (true, false, new Thickness(3));
                Background = Theme.Brush(paper);
                BorderBrush = _on ? Theme.Brush(PageLook.PosterChosen) : null;
                RenderTransform = _on || IsMouseOver ? new TranslateTransform(0, -5) : null;
                return;
            }
            // A menu button of Wizard101: bright red when it is the one chosen, darker when not (see Sketch).
            var (wood, rim, letters) = Sketch.Board(_on, IsMouseOver);
            (Background, BorderBrush, _text.Foreground) = (wood, rim, _on ? Theme.Brush(Sketch.Heading) : letters);     // the chosen one in yellow, as "ON"
            BorderThickness = new Thickness(_on ? 3 : 2.4);
            InnerLine = true;
        }
    }

    /// <summary>The level of every wizard in the duel, with a button for lower and one for higher. The mouse wheel works too.</summary>
    internal sealed class LevelPick : StackPanel
    {
        private readonly TextBlock _number = Theme.Label("", 18, Theme.Heading, Sketch.Letters, bold: true);
        private readonly PickButton _lower = new("\u2212", 38, "A lower level");
        private readonly PickButton _higher = new("+", 38, "A higher level");
        private int _level = WizardLevels.Default;

        /// <summary>The player picked this level.</summary>
        public event Action<int>? Changed;

        public LevelPick()
        {
            Orientation = Orientation.Horizontal;
            Background = System.Windows.Media.Brushes.Transparent;
            _number.Width = 44;
            _number.TextAlignment = TextAlignment.Center;
            _number.VerticalAlignment = VerticalAlignment.Center;
            _number.Margin = new Thickness(0, 0, 6, 0);
            ToolTip = "Every wizard in the duel has this level. It decides health and power pips, and in PvP which cards may be used.";
            _lower.Tapped += () => Pick(_level - WizardLevels.Step);
            _higher.Tapped += () => Pick(_level + WizardLevels.Step);
            // Round, as the red arrow buttons of the options in Wizard101.
            foreach (var round in new[] { _lower, _higher }) { round.CornerRadius = new CornerRadius(19); round.Height = 38; round.Padding = new Thickness(0, 4, 0, 5); }
            AutomationProperties.SetAutomationId(_lower, "LevelLower");
            AutomationProperties.SetAutomationId(_higher, "LevelHigher");
            // The wheel must never change the value, only scroll the page (user, 0.8.4.1, item 13): no MouseWheel handler, so it bubbles to the ScrollViewer.
            Children.Add(_lower);
            Children.Add(_number);
            Children.Add(_higher);
            Level = _level;
        }

        public int Level
        {
            get => _level;
            set
            {
                _level = WizardLevels.Fit(value);
                _number.Text = _level.ToString(System.Globalization.CultureInfo.InvariantCulture);
                _lower.Opacity = _level > WizardLevels.Lowest ? 1 : 0.45;
                _higher.Opacity = _level < WizardLevels.Highest ? 1 : 0.45;
            }
        }

        private void Pick(int level)
        {
            if (WizardLevels.Fit(level) == _level) return;
            Level = level;
            Changed?.Invoke(_level);
        }
    }

    /// <summary>One school as a mark with its name: our own emblem on a round medallion in the school's colour, the name
    /// under it. A gold frame and a tick when chosen. <c>null</c> is Random (a die).</summary>
    internal sealed class SchoolTile : Tappable
    {
        private readonly string _colour;
        private readonly Border _medallion = new() { Width = 42, Height = 42, CornerRadius = new CornerRadius(21), BorderThickness = new Thickness(2) };
        private readonly System.Windows.Shapes.Path _tick = new();
        private bool _on;

        public SchoolTile(string? school)
        {
            string id = school ?? RandomId;
            _colour = Palette.SchoolColour(school);
            string name = school is null ? "Random" : Palette.SchoolName(school);

            CornerRadius = new CornerRadius(9);
            Margin = new Thickness(3);
            Padding = new Thickness(4, 6, 4, 6);
            ToolTip = school is null ? "A school and one of its decks, ready-made or your own, picked at random when the duel starts." : $"{name} school";
            AutomationProperties.SetName(this, name);

            var glyph = new SchoolMarkGlyph(id, Theme.Blend(_colour, Palette.Paper, 0.38).Color) { Margin = new Thickness(7) };
            _medallion.Child = glyph;
            _medallion.HorizontalAlignment = HorizontalAlignment.Center;

            var label = Theme.Label(name, 14, Theme.Heading, Palette.Paper, bold: true);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.TextAlignment = TextAlignment.Center;
            label.Margin = new Thickness(0, 4, 0, 0);

            var stack = new StackPanel();
            stack.Children.Add(_medallion);
            stack.Children.Add(label);

            _tick.Data = Geometry.Parse("M1 6 L5 10 L13 1");
            _tick.Stroke = Theme.Brush(Sketch.Rim);
            _tick.StrokeThickness = 2.6;
            _tick.StrokeStartLineCap = PenLineCap.Round;
            _tick.StrokeEndLineCap = PenLineCap.Round;
            _tick.StrokeLineJoin = PenLineJoin.Round;
            _tick.Width = 15; _tick.Height = 12;
            _tick.HorizontalAlignment = HorizontalAlignment.Right;
            _tick.VerticalAlignment = VerticalAlignment.Top;
            _tick.Margin = new Thickness(0, -3, -1, 0);
            _tick.IsHitTestVisible = false;

            var grid = new Grid();
            grid.Children.Add(stack);
            grid.Children.Add(_tick);
            Child = grid;
            Restyle();
        }

        public bool On
        {
            get => _on;
            set { _on = value; Restyle(); }
        }

        private void Restyle()
        {
            Background = Theme.Blend(_colour, Palette.FeltDeep, _on ? 0.55 : 0.22);
            BorderBrush = _on ? Theme.Brush(Sketch.Rim) : Theme.Blend(_colour, Palette.FeltDeep, 0.7);
            BorderThickness = new Thickness(_on ? 3 : 1.4);
            if (NewLook.On)
            {
                Exact = true;
                Background = Theme.Brush(PageLook.Tile(_colour, _on));
                BorderBrush = _on ? Theme.Brush(PaperLook.Gold) : null;
            }
            _medallion.Background = Theme.Blend(_colour, "#0e2426", _on ? 0.62 : 0.36);
            _medallion.BorderBrush = Theme.Brush(_colour);
            _tick.Visibility = _on ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}

/// <summary>Helpers for showing the duel's <see cref="CircleView"/> as a quiet backdrop on the start and end screens.</summary>
internal static class SceneBackdrop
{
    /// <summary>Hides the name plates the circle draws beside each wizard: the screens that use the circle as a backdrop
    /// put their own text there. Call after every <c>Show</c> (a new seat gets a new plate).</summary>
    public static void HidePlates(CircleView circle)
    {
        foreach (var plate in circle.Children.OfType<WizardBadge>())
            plate.Visibility = Visibility.Collapsed;
    }

    /// <summary>The look of a column that sits in a side gutter of the circle scene.</summary>
    public static void StylePanel(Border panel, HorizontalAlignment side)
    {
        panel.HorizontalAlignment = side;
        panel.VerticalAlignment = VerticalAlignment.Center;
        panel.Margin = new Thickness(10);
        panel.Padding = new Thickness(7, 7, 7, 8);
        panel.CornerRadius = new CornerRadius(10);
        panel.Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9);
        panel.BorderBrush = Theme.Brush(Sketch.RimDull);
        panel.BorderThickness = new Thickness(2);
    }

    /// <summary>Keeps the columns within the side gutters the circle leaves free (19% of its width, 168 to 240).
    /// A wide circle (more than four a side) keeps the gutters free too.</summary>
    public static void FitGutters(FrameworkElement stage, CircleView scene, params Border[] panels)
    {
        stage.SizeChanged += (_, e) =>
        {
            double gutter = Math.Clamp(e.NewSize.Width * 0.19, 168, 240);
            scene.WideInset = gutter;
            foreach (var p in panels)
            {
                p.Width = Math.Max(150, gutter - 16);
                if (p.Child is Viewbox { Child: FrameworkElement inner }) inner.Width = p.Width - p.Padding.Left - p.Padding.Right - p.BorderThickness.Left - p.BorderThickness.Right;
            }
        };
    }

    /// <summary>Makes the control strip a little larger on a large window (up to 1.3 times at 1920 wide).</summary>
    public static void ScaleWithWindow(FrameworkElement host, FrameworkElement content)
    {
        host.SizeChanged += (_, e) =>
        {
            double k = Math.Clamp(e.NewSize.Width / 1280.0, 1.0, 1.3);
            content.LayoutTransform = k > 1.001 ? new ScaleTransform(k, k) : null;
        };
    }

    /// <summary>A small round medallion with a school's emblem on it (the school's colour; grey for Random).</summary>
    public static Border Medallion(string? schoolId, double size)
    {
        string colour = Palette.SchoolColour(schoolId);
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), BorderThickness = new Thickness(2),
            Background = Theme.Blend(colour, "#0e2426", 0.5), BorderBrush = Theme.Brush(colour),
            Child = new SchoolMarkGlyph(schoolId ?? "random", Theme.Blend(colour, Palette.Paper, 0.38).Color)
            { Margin = new Thickness(size * 0.17) },
        };
    }
}

/// <summary>Our own small emblem for each school, drawn in a 0 to 100 box and scaled to fit: a flame, a snow crystal, a
/// bolt, a winged orb, a leaf, a crescent, a pair of scales, and a die for Random. Nothing here comes from any other game.</summary>
internal sealed class SchoolMarkGlyph : FrameworkElement
{
    private readonly string _id;
    private readonly SolidColorBrush _ink;

    public SchoolMarkGlyph(string schoolId, Color ink)
    {
        _id = schoolId.ToLowerInvariant();
        var brush = new SolidColorBrush(ink);
        brush.Freeze();
        _ink = brush;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!NewLook.On) { Draw(dc, _id, _ink, new Rect(RenderSize)); return; }
        // The medal fills the round patch the mark lies on; the patch itself is not drawn then (Box).
        double r = Math.Min(ActualWidth, ActualHeight) / 2;
        if (Patch(this) is { } patch) r = patch.Width / 2;
        DuelLook.Mark(new LookBoard(dc, this), _id, ActualWidth / 2, ActualHeight / 2, r * .94);
    }

    /// <summary>The round patch round a mark, or null.</summary>
    private static Border? Patch(DependencyObject mark) => VisualTreeHelper.GetParent(mark) is Border b && Math.Abs(b.Width - b.Height) < 1 && b.CornerRadius.TopLeft >= b.Width * .4 ? b : null;

    /// <summary>Draws the mark of a school in the middle of <paramref name="place"/>.</summary>
    internal static void Draw(DrawingContext dc, string id, SolidColorBrush ink, Rect place)
    {
        double side = Math.Min(place.Width, place.Height);
        if (side <= 0) return;
        double k = side / 100.0;
        var inkPen = new Pen(ink, 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        inkPen.Freeze();
        dc.PushTransform(new TranslateTransform(place.X + (place.Width - side) / 2, place.Y + (place.Height - side) / 2));
        dc.PushTransform(new ScaleTransform(k, k));

        Brush Dim()
        {
            var b = new SolidColorBrush(ink.Color) { Opacity = 0.42 };
            b.Freeze();
            return b;
        }

        switch (id)
        {
            case "fire":
                dc.DrawGeometry(ink, null, Geo("M50 3 C58 22 82 34 82 60 C82 80 67 95 50 95 C33 95 18 80 18 60 C18 46 27 38 33 28 C36 38 42 43 46 43 C49 30 44 15 50 3 Z"));
                dc.DrawGeometry(Dim(), null, Geo("M50 54 C58 64 63 70 63 78 C63 86 57 90 50 90 C43 90 37 86 37 78 C37 70 42 64 50 54 Z"));
                break;
            case "ice":
                for (int i = 0; i < 3; i++)
                {
                    double a = i * Math.PI / 3;
                    dc.DrawLine(inkPen, Pt(50, 50, 44, a), Pt(50, 50, 44, a + Math.PI));
                }
                // A small branch pair on each of the six arms.
                for (int i = 0; i < 6; i++)
                {
                    double a = i * Math.PI / 3;
                    var at = Pt(50, 50, 27, a);
                    var thin = new Pen(ink, 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawLine(thin, at, Pt(at.X, at.Y, 13, a + 0.8));
                    dc.DrawLine(thin, at, Pt(at.X, at.Y, 13, a - 0.8));
                }
                break;
            case "star":
                dc.DrawGeometry(ink, null, Geo("M50 4 L61 37 L96 38 L68 59 L78 93 L50 73 L22 93 L32 59 L4 38 L39 37 Z"));
                break;
            case "sun":
                dc.DrawEllipse(ink, null, new Point(50, 50), 23, 23);
                for (int i = 0; i < 8; i++)
                    dc.DrawLine(inkPen, Pt(50, 50, 33, i * Math.PI / 4), Pt(50, 50, 45, i * Math.PI / 4));
                break;
            case "moon":
                dc.DrawGeometry(ink, null, Geo("M66 6 C30 8 12 36 18 62 C24 90 58 100 84 80 C58 80 44 64 44 44 C44 28 52 14 66 6 Z"));
                break;
            case "shadow":
                dc.DrawGeometry(ink, null, Geo("M50 6 C76 6 84 28 82 50 L90 94 L74 82 L62 95 L50 82 L38 95 L26 82 L10 94 L18 50 C16 28 24 6 50 6 Z"));
                dc.DrawEllipse(Dim(), null, new Point(38, 42), 6, 8);
                dc.DrawEllipse(Dim(), null, new Point(62, 42), 6, 8);
                break;
            case "storm":
                dc.DrawGeometry(ink, null, Geo("M63 3 L22 55 L45 55 L35 97 L79 40 L55 40 Z"));
                break;
            case "myth":
                dc.DrawGeometry(ink, null, Geo("M36 48 C24 38 12 40 3 30 C6 52 18 64 37 62 Z"));
                dc.DrawGeometry(ink, null, Geo("M64 48 C76 38 88 40 97 30 C94 52 82 64 63 62 Z"));
                dc.DrawGeometry(ink, null, Geo("M37 62 C28 72 20 74 12 74 C24 84 34 80 41 70 Z"));
                dc.DrawGeometry(ink, null, Geo("M63 62 C72 72 80 74 88 74 C76 84 66 80 59 70 Z"));
                dc.DrawEllipse(ink, null, new Point(50, 52), 16, 16);
                dc.DrawEllipse(Dim(), null, new Point(45, 47), 5, 5);
                break;
            case "life":
                dc.DrawGeometry(ink, null, Geo("M50 3 C90 28 90 72 50 97 C10 72 10 28 50 3 Z"));
                var vein = new Pen(Dim(), 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(vein, new Point(50, 28), new Point(50, 86));
                dc.DrawLine(vein, new Point(50, 52), new Point(34, 38));
                dc.DrawLine(vein, new Point(50, 52), new Point(66, 38));
                dc.DrawLine(vein, new Point(50, 70), new Point(37, 58));
                dc.DrawLine(vein, new Point(50, 70), new Point(63, 58));
                break;
            case "death":
                dc.DrawGeometry(ink, null, new CombinedGeometry(GeometryCombineMode.Exclude,
                    new EllipseGeometry(new Point(48, 52), 42, 42), new EllipseGeometry(new Point(64, 44), 34, 34)));
                dc.DrawEllipse(ink, null, new Point(76, 24), 5, 5);
                dc.DrawEllipse(ink, null, new Point(86, 48), 3.5, 3.5);
                break;
            case "balance":
                dc.DrawEllipse(ink, null, new Point(50, 14), 8, 8);
                dc.DrawRectangle(ink, null, new Rect(46.5, 18, 7, 72));
                dc.DrawRectangle(ink, null, new Rect(28, 88, 44, 8));
                dc.DrawLine(inkPen, new Point(12, 30), new Point(88, 30));
                dc.DrawGeometry(ink, null, Geo("M12 30 L1 60 L23 60 Z"));
                dc.DrawGeometry(ink, null, Geo("M88 30 L77 60 L99 60 Z"));
                dc.DrawGeometry(ink, null, Geo("M1 60 L23 60 Q12 72 1 60 Z"));
                dc.DrawGeometry(ink, null, Geo("M77 60 L99 60 Q88 72 77 60 Z"));
                break;
            default:   // random: a die
                dc.DrawRoundedRectangle(null, inkPen, new Rect(14, 14, 72, 72), 14, 14);
                foreach (var (x, y) in new[] { (32.0, 32.0), (68.0, 32.0), (50.0, 50.0), (32.0, 68.0), (68.0, 68.0) })
                    dc.DrawEllipse(ink, null, new Point(x, y), 6.5, 6.5);
                break;
        }

        dc.Pop();
        dc.Pop();
    }

    private static Point Pt(double x, double y, double r, double a) => new(x + r * Math.Cos(a), y + r * Math.Sin(a));

    private static Geometry Geo(string path)
    {
        var g = Geometry.Parse(path);
        g.Freeze();
        return g;
    }
}
