using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Ui;

/// <summary>The lobby: who sits where in the circle, the school each person picked, and the rules. Your own side is on the left, as in the
/// duel. The host sets the rules and starts; everybody else says they are ready. It only shows the <see cref="Lobby"/> and passes clicks on.</summary>
internal sealed class LobbyScreen : LobbyPage
{
    private readonly Lobby _lobby;
    private readonly HostLobby? _host;
    private readonly DeckBook? _decks;
    private readonly StartScreen.DeckButton _deck = new() { Width = 210, VerticalAlignment = VerticalAlignment.Center };
    private readonly Func<IReadOnlyList<LocalAddress>>? _findAddresses;

    private readonly CircleView _scene = new() { IsHitTestVisible = false };
    private readonly Border _left = new StickerBorder();
    private readonly Border _right = new StickerBorder();
    private readonly List<(string? School, StartScreen.SchoolTile Tile)> _schools = new();
    private readonly List<(DuelFormat Format, StartScreen.PickButton Pick)> _formats = new();
    private readonly List<(int Size, StartScreen.PickButton Pick)> _sizes = new();
    private readonly List<(Difficulty Difficulty, StartScreen.PickButton Pick)> _levels = new();
    private readonly StartScreen.LevelPick _level = new();

    // The host sets a computer wizard of a free place (0.8.4.1, item 11): the "Set" button of the row opens this over the circle.
    private readonly ComputerPanel _computer = new(plays: true);
    private readonly Border _computerBox = new StickerBorder();
    private Seat? _editing;

    // The ordinary-rules groups, hidden while a boss fight is on (its rules are fixed: PvE, 4 wizards, level 150, standard computers).
    private StackPanel? _formatGroup, _sizeGroup, _levelGroup, _computerGroup;
    private readonly List<string> _bossSideIds = new();
    private readonly TextBlock _rules = PageParts.Text("", 17, Palette.Paper);
    private readonly TextBlock _gear = PageParts.Text("", 15, Palette.Paper, 6);       // task 6.4: gear is off, or which pieces are left out; hidden when there is nothing to say
    private readonly TextBlock _hint = PageParts.Text("", 16);
    private readonly ActionButton _go;

    // The people without a place in the circle (E6a), under it: a name each, in a block that grows as they come (16 at most beside a full circle of 16).
    private readonly Border _sitting = new StickerBorder { Margin = new Thickness(14, 2, 14, 6), Padding = new Thickness(10, 4, 10, 4), CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly WrapPanel _sittingNames = new();
    private readonly TextBlock _sittingHead = Theme.Label("", 15, Theme.Heading, Palette.Paper, bold: true);

    public LobbyScreen(Lobby lobby, Func<IReadOnlyList<LocalAddress>>? findAddresses = null, DeckBook? decks = null)
    {
        _decks = decks;
        _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));
        _host = lobby as HostLobby;
        _findAddresses = findAddresses;
        _go = _host is not null
            ? PageParts.Button("Start the duel", "StartDuel", Start, primary: true)
            : PageParts.Button("", "Ready", () => _lobby.SetReady(!_lobby.Me.Ready), primary: true);
        Background = Sketch.Felt;
        LookPage.StandIn(this, Places.Of("storm"), 118);
        _scene.StandIn(Places.Of("storm"));
        if (NewLook.On)
        {
            _fit = new Viewbox { Child = _computer };
            _computer.Changed += pick => _host!.SetComputer(pick.Seat, pick);
            Layers(_lobby, _findAddresses);
        }
        else Build();
        Refresh();
        PageParts.LeaveOnEscape(this, Leave);
    }

    /// <summary>Takes a school with the deck the player uses for it.</summary>
    internal void PickSchool(string? school) => _lobby.PickSchool(school, school is null ? null : _decks?.Chosen(school));

    public override void TakeDecks() => PickSchool(_lobby.Me.School);

    private void Start()
    {
        if (_host!.StartDuel() is not { } why) return;
        _hint.Text = why;
        if (NewLook.On) LayDuel(why);
    }

    // ---- layout ----

    /// <summary>The duels that can be watched, over the circle.</summary>
    private readonly ContentControl _watch = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0) };

    private void Build()
    {
        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto })
            RowDefinitions.Add(new RowDefinition { Height = height });

        Children.Add(Head(_host is not null ? "Your lobby" : $"{_lobby.State.People.First(p => p.IsHost).Name}'s lobby", _lobby, _findAddresses));

        // The circle with a column for each side.
        var stage = new Grid { ClipToBounds = true };
        stage.Children.Add(_scene);
        SceneBackdrop.StylePanel(_left, HorizontalAlignment.Left);
        SceneBackdrop.StylePanel(_right, HorizontalAlignment.Right);
        stage.Children.Add(_left);
        stage.Children.Add(_right);
        stage.Children.Add(_watch);
        if (_host is not null) BuildComputerEditor(stage);
        SceneBackdrop.FitGutters(stage, _scene, _left, _right);
        SetRow(stage, 1);
        Children.Add(stage);

        // Whoever is past the places of the circle sits out (E6a: up to 32 people in a lobby): their names in a strip under it, shown only when there are some.
        _sitting.Visibility = Visibility.Collapsed;
        _sittingHead.VerticalAlignment = VerticalAlignment.Center;
        _sittingHead.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(_sittingHead, Dock.Left);
        _sitting.Child = new DockPanel { Children = { _sittingHead, _sittingNames } };       // the names take what the head leaves and go on below when they do not fit
        SetRow(_sitting, 2);
        Children.Add(_sitting);

        // The strip: your school, then the rules and the button.
        var schools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        var yours = PageParts.Text("Your school", 16, Palette.Paper, bold: true);
        yours.VerticalAlignment = VerticalAlignment.Center;
        yours.Margin = new Thickness(0, 0, 10, 0);
        schools.Children.Add(yours);
        foreach (string? school in new string?[] { null }.Concat(Palette.SchoolOrder))
        {
            var tile = new StartScreen.SchoolTile(school) { MinWidth = 78 };
            tile.Tapped += () => PickSchool(school);
            AutomationProperties.SetAutomationId(tile, $"Your{Palette.SchoolName(school ?? "random")}");
            _schools.Add((school, tile));
            schools.Children.Add(tile);
        }
        if (_decks is not null)
        {
            _deck.Margin = new Thickness(12, 0, 0, 0);
            _deck.Click += (_, _) => WantDecks(_lobby.Me.School ?? Palette.SchoolOrder[0]);
            schools.Children.Add(_deck);
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (_host is not null) AddRules(row);
        else
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 28, 0) };
            words.Children.Add(_rules);
            words.Children.Add(PageParts.Text("The host chooses the rules.", 14));
            row.Children.Add(words);
        }
        _go.FontSize = 18;
        _go.Padding = new Thickness(26, 9, 26, 10);
        _go.VerticalAlignment = VerticalAlignment.Bottom;
        _go.IsDefault = true;
        row.Children.Add(_go);
        _hint.Width = 210;
        _hint.Margin = new Thickness(14, 0, 0, 0);
        _hint.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(_hint);

        var strip = new StackPanel();
        strip.Children.Add(schools);
        (_gear.HorizontalAlignment, _gear.MaxWidth, _gear.TextWrapping) = (HorizontalAlignment.Center, 1000, TextWrapping.Wrap);
        strip.Children.Add(_gear);
        strip.Children.Add(new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = row });       // the host's row with words beside the button is a little wider than a window of 1280
        var bar = new Border
        {
            Background = Theme.FeltDeep, BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(0, 1.5, 0, 0),
            Padding = new Thickness(16, 8, 16, 12), Child = strip,
        };
        SceneBackdrop.ScaleWithWindow(bar, strip);
        SetRow(bar, 3);
        Children.Add(bar);
    }

    /// <summary>The editor of one computer wizard, over the circle, for the host. Done closes it.</summary>
    private void BuildComputerEditor(Panel stage)
    {
        SceneBackdrop.StylePanel(_computerBox, HorizontalAlignment.Center);
        _computerBox.Padding = new Thickness(10, 9, 10, 10);
        var inside = new StackPanel();
        inside.Children.Add(_computer);
        var done = PageParts.Button("Done", "ComputerDone", () => EditComputer(null));
        done.HorizontalAlignment = HorizontalAlignment.Center;
        done.Margin = new Thickness(0, 10, 0, 0);
        inside.Children.Add(done);
        _computerBox.Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = inside };     // a short window shrinks it
        _computerBox.Visibility = Visibility.Collapsed;
        Panel.SetZIndex(_computerBox, 5);
        stage.Children.Add(_computerBox);
        _computer.Changed += pick => _host!.SetComputer(pick.Seat, pick);
    }

    /// <summary>Opens the editor for the computer wizard of this place, or closes it (null). Host only.</summary>
    internal void EditComputer(Seat? place)
    {
        if (_host is null) return;
        _editing = place;
        if (NewLook.On) { LayDuel(); return; }
        ShowComputerEditor(_lobby.State);
    }

    /// <summary>The place the editor is open for now, or null.</summary>
    internal Seat? EditingComputer => _editing;

    internal ComputerPanel ComputerEditor => _computer;

    private void ShowComputerEditor(LobbyState state)
    {
        if (_editing is { } seat && !(state.IsPlace(seat) && state.At(seat) is null)) _editing = null;      // somebody sat there, or the place is gone
        _computerBox.Visibility = _editing is null ? Visibility.Collapsed : Visibility.Visible;
        if (_editing is not { } at) return;
        _computer.PlaysShown = state.Boss is null;                // the helpers of a boss fight always play well: only the school and the deck are the host's to set
        var (format, level) = state.Boss is null ? (state.Format, state.Level) : (DuelFormat.PvE, BossFights.Level);
        var pack = _lobby.Cards;
        IReadOnlyList<Deck> DecksFor(string school) => DeckRules.Ready(pack, school, format, level)
            .Concat((_decks?.HomeMade ?? Array.Empty<Deck>()).Where(d => d.School == school && DeckRules.IsFine(pack, d) && DeckRules.CanBePlayed(pack, d, format, level)))
            .ToArray();
        _computer.Show($"Computer, place {at.Position + 1}", "Computer's school", state.ComputerAt(at) ?? new ComputerPick(at), DecksFor);
    }

    private void AddRules(Panel row)
    {
        StackPanel Group<T>(string caption, List<(T Value, StartScreen.PickButton Pick)> list, double width, Action<T> set, params (T Value, string Text, string Tip)[] items)
        {
            var picks = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (value, text, tip) in items)
            {
                var pick = new StartScreen.PickButton(text, width, tip);
                pick.Tapped += () => set(value);
                AutomationProperties.SetAutomationId(pick, $"Lobby{text}");
                list.Add((value, pick));
                picks.Children.Add(pick);
            }
            var group = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 22, 0) };
            group.Children.Add(PageParts.Text(caption, 14, bottom: 4));
            group.Children.Add(picks);
            row.Children.Add(group);
            return group;
        }

        _formatGroup = Group("Match", _formats, 60, f => SetRules(s => (f, s.SideSize, s.Difficulty)),
            (DuelFormat.PvE, "PvE", "Each side takes its turns together."), (DuelFormat.PvPAlternating, "PvP", "Turns alternate between the sides."));
        _sizeGroup = Group("Wizards a side", _sizes, 42, n => SetRules(s => (s.Format, n, s.Difficulty)),
            new[] { 1, 2, 3, 4, DuelChoices.MaxSide }.Select(n => (n, n.ToString(), $"{n} a side")).ToArray());
        _levelGroup = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 22, 0) };
        _levelGroup.Children.Add(PageParts.Text("Level", 14, bottom: 4));
        _levelGroup.Children.Add(_level);
        _level.Changed += n => _host!.SetRules(_lobby.State.Format, _lobby.State.SideSize, _lobby.State.Difficulty, n);
        row.Children.Add(_levelGroup);
        _computerGroup = Group("Computer wizards", _levels, 68, e => SetRules(s => (s.Format, s.SideSize, e)),
            (Difficulty.Easy, "Easy", "They play simply. Computer wizards fill the places nobody took."),
            (Difficulty.Medium, "Medium", "They think ahead. Computer wizards fill the places nobody took."),
            (Difficulty.Hard, "Hard", "They think ahead and read how you play. Computer wizards fill the places nobody took."));
    }

    private void SetRules(Func<LobbyState, (DuelFormat, int, Difficulty)> change)
    {
        var (format, size, difficulty) = change(_lobby.State);
        _host!.SetRules(format, size, difficulty);
    }

    // ---- what changes ----

    internal string HintText => _hint.Text;

    /// <summary>The deck board (its caption says "too few cards" when the chosen deck is no good for these rules). For tests; the Gl2D twin has the same name.</summary>
    internal StartScreen.DeckButton DeckBoard => _deck;

    /// <summary>The rules in words, "PvE, 2 a side, level 20, easy computer wizards" or "Boss fight (Challenge), 4 wizards vs 8 bosses, level 150".</summary>
    internal string RulesText => _rules.Text;
    internal string GearText => _gear.Visibility == Visibility.Visible ? _gear.Text : "";

    /// <summary>The character ids of the bosses shown on the other side now (mode-correct, e.g. <c>boss.death.challenge</c>); empty when it is an ordinary lobby.</summary>
    internal IReadOnlyList<string> BossSideIds => _bossSideIds;

    /// <summary>Whether the ordinary-rules groups (Match, Wizards a side, Level, Computer wizards) are shown; they hide while a boss fight is on.</summary>
    internal bool OrdinaryRulesShown => _sizeGroup is { Visibility: Visibility.Visible };

    private readonly Viewbox? _fit;

    /// <summary>[new look] The page as it was drawn: laid out in <see cref="LobbyPages"/>, for both versions.</summary>
    /// <param name="said">What the last click came to, instead of the hint.</param>
    private void LayDuel(string? said = null)
    {
        var (state, me, boss) = (_lobby.State, _lobby.Me, _lobby.State.Boss);
        bool choosing = state.Step == LobbyStep.Bosses && boss is null;
        string hostName = state.People.First(p => p.IsHost).Name;
        _bossSideIds.Clear();
        if (boss is { } mode) _bossSideIds.AddRange(BossFights.Schools.Select(s => BossFights.IdOf(s, mode)));
        _rules.Text = boss is { } fight
            ? $"Boss fight ({fight}), {BossFights.Wizards} wizards vs {BossFights.Schools.Count} bosses, level {BossFights.Level}" + (state.Rules.CheatsOffWords is { } off ? $". {off}" : "")
            : choosing ? "Boss fights: the host is choosing one."
            : $"{(state.Format == DuelFormat.PvE ? "PvE" : "PvP")}, {state.SideSize} a side, level {state.Level}, {state.Difficulty.ToString().ToLowerInvariant()} computer wizards";
        string? why = _host is null ? me.InDuel ? "Your last duel is still going on." : null : choosing ? "Choose a boss fight first." : state.WhyNotStart();
        _hint.Text = said ?? (_host is null ? me.Ready ? $"Waiting for {hostName} to start." : "Say when you are ready."
            : choosing && state.People.Count > BossFights.Wizards ? $"Boss fights have room for {BossFights.Wizards} wizards; {state.People.Count} people are here." : why ?? "Everybody is ready.");
        var deck = _decks is null ? null : DeckFace.Of(_lobby.MyDeck, me.School is null ? "A random one" : "A ready-made one", _decks.Problem(me.School, state.Format, state.Level, _lobby.Cards), DeckPage.Size, () => WantDecks(_lobby.Me.School ?? Palette.SchoolOrder[0]));
        var page = new LobbyPages.DuelLobby(_lobby, TopOf(_host is not null ? "Your lobby" : $"{hostName}'s lobby", _lobby), choosing, deck, _rules.Text, _lobby.GearWords,
            _host is not null ? "Start the duel" : me.Ready ? "I am not ready" : "I am ready", _host is not null ? Start : () => _lobby.SetReady(!_lobby.Me.Ready), why, _hint.Text, PickSchool, seat => EditComputer(seat));
        if (choosing && _host is not null) { ShowBossList(_host); TellBossList(state); }
        ShowScene(state, me, s => me.Place.Team == 1 ? new Seat(1 - s.Team, s.Position) : s);
        ShowComputerEditor(state);
        var ring = LobbyPages.Ring(page);
        Lay(p => LobbyPages.Duel(p, page with { Top = TopOf(page.Top.Title, _lobby) }), p => p.Put(Loose(_scene), ring.X, ring.Y, ring.W, ring.H),
            _editing is null ? null : p => LobbyPages.Computer(p, Loose(_fit!), () => EditComputer(null)), _host is not null ? "StartDuel" : "Ready");
    }

    /// <summary>Shows the lobby as it stands now.</summary>
    public override void Refresh()
    {
        if (NewLook.On) { LayDuel(); return; }
        var state = _lobby.State;
        var me = _lobby.Me;
        var boss = state.Boss;
        bool choosingBoss = state.Step == LobbyStep.Bosses && boss is null;       // the Bosses page before a fight is picked
        bool turned = me.Place.Team == 1;
        Seat Turn(Seat s) => turned ? new Seat(1 - s.Team, s.Position) : s;     // works both ways: place to seat and back

        _bossSideIds.Clear();
        FillSide(_left, "Your side", 0);
        // In a boss fight the other side is the eight bosses (never joinable), not a column of free places.
        FillSide(_right, boss is null ? "Other side" : "The bosses", 1);
        _watch.Content = Watchable(_lobby, state, 520);
        void FillSide(Border panel, string heading, int team)
        {
            var sp = new StackPanel();
            var h = Theme.Label(heading, 16, Theme.Heading, Palette.Paper, bold: true);
            h.HorizontalAlignment = HorizontalAlignment.Center;
            h.Margin = new Thickness(0, 0, 0, 4);
            sp.Children.Add(h);
            if (boss is { } mode && team == 1)
                foreach (string school in BossFights.Schools)
                    sp.Children.Add(BossRow(school, mode));
            else
                for (int i = 0; i < state.SideSize; i++)
                {
                    var place = Turn(new Seat(team, i));
                    sp.Children.Add(PlaceRow(place, state.At(place), me));
                }
            // 8 a side: the column shrinks to fit. The box inside keeps the width the gutter gave it.
            if (panel.Child is Viewbox { Child: ContentControl box }) box.Content = sp;
            else panel.Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, VerticalAlignment = VerticalAlignment.Top, Child = new ContentControl { Content = sp, Focusable = false } };
        }

        foreach (var (school, tile) in _schools) tile.On = string.Equals(school, me.School, StringComparison.OrdinalIgnoreCase);
        _deck.Show(_lobby.MyDeck, _lobby.Me.School is null ? "A random one" : "A ready-made one", _decks?.Problem(me.School, state.Format, state.Level, _lobby.Cards));   // [E7c-q2] the levels the lobby really plays with (built-in online), not the live solo ones
        _level.Level = boss is null ? state.Level : BossFights.Level;       // a boss fight is fixed at level 150, whatever the ordinary level was
        foreach (var (format, pick) in _formats) pick.On = format == state.Format;
        foreach (var (difficulty, pick) in _levels) pick.On = difficulty == state.Difficulty;
        foreach (var (size, pick) in _sizes)
        {
            pick.On = size == state.SideSize;
            pick.IsEnabled = 2 * size >= state.People.Count;
            pick.Opacity = pick.IsEnabled ? 1 : 0.45;
        }
        _rules.Text = boss is { } rulesMode
            ? $"Boss fight ({rulesMode}), {BossFights.Wizards} wizards vs {BossFights.Schools.Count} bosses, level {BossFights.Level}" + (state.Rules.CheatsOffWords is { } off ? $". {off}" : "")
            : choosingBoss ? "Boss fights: the host is choosing one."
            : $"{(state.Format == DuelFormat.PvE ? "PvE" : "PvP")}, {state.SideSize} a side, level {state.Level}, {state.Difficulty.ToString().ToLowerInvariant()} computer wizards";
        (_gear.Text, _gear.Visibility) = _lobby.GearWords is { } gear ? (gear, Visibility.Visible) : ("", Visibility.Collapsed);

        if (_host is not null)
        {
            // The ordinary-rules groups hide while a boss fight is on or is being chosen (the Bosses page with no fight yet: the list opens over it).
            var ordinary = boss is null && !choosingBoss ? Visibility.Visible : Visibility.Collapsed;
            foreach (var group in new[] { _formatGroup, _sizeGroup, _levelGroup, _computerGroup })
                if (group is not null) group.Visibility = ordinary;

            string? why = choosingBoss ? "Choose a boss fight first." : state.WhyNotStart();
            _go.SetReason(why);
            _hint.Text = choosingBoss && state.People.Count > BossFights.Wizards ? $"Boss fights have room for {BossFights.Wizards} wizards; {state.People.Count} people are here." : why ?? "Everybody is ready.";
            if (choosingBoss) { ShowBossList(_host); TellBossList(state); }
        }
        else
        {
            string host = state.People.First(p => p.IsHost).Name;
            _go.Content = me.Ready ? "I am not ready" : "I am ready";
            _go.SetReason(me.InDuel ? "Your last duel is still going on." : null);
            _hint.Text = me.Ready ? $"Waiting for {host} to start." : "Say when you are ready.";
        }

        ShowScene(state, me, Turn);
        ShowSittingOut(state, me);
        ShowComputerEditor(state);
    }

    /// <summary>The names of the people who have no place in the circle now (E6a), in the order they joined. For tests.</summary>
    internal IReadOnlyList<string> SittingOut => _lobby.State.People.Where(p => p.Place == LobbyState.NoSeat).Select(p => p.Name).ToArray();

    /// <summary>The strip of people with no place in the circle: "Sitting out (n)" and one name each, mine in gold. Hidden when everybody has a place.</summary>
    private void ShowSittingOut(LobbyState state, LobbyPerson me)
    {
        var away = state.People.Where(p => p.Place == LobbyState.NoSeat).ToArray();
        _sitting.Visibility = away.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (away.Length == 0) return;
        _sittingHead.Text = $"Sitting out ({away.Length})";
        _sittingNames.Children.Clear();
        foreach (var person in away)
        {
            var name = Theme.Label(person.Name, 14, Theme.Heading, person.Id == me.Id ? Sketch.Letters : Palette.Paper, bold: true);
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.ToolTip = person.Name;
            var pill = new Border { Child = name, Width = 150, Margin = new Thickness(0, 2, 6, 2), Padding = new Thickness(6, 2, 6, 2), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.2), BorderBrush = Theme.Brush(person.Id == me.Id ? Sketch.Rim : "#3a6e6f"), Background = Theme.Brush("#2f6162") };
            AutomationProperties.SetName(pill, person.Name);
            _sittingNames.Children.Add(pill);
        }
    }

    private UIElement PlaceRow(Seat place, LobbyPerson? person, LobbyPerson me)
    {
        var set = person is null ? _lobby.State.ComputerAt(place) : null;       // what the host set for this computer wizard
        var medal = SceneBackdrop.Medallion(person is null ? set?.School : person.School, 34);
        medal.Margin = new Thickness(0, 0, 9, 0);
        medal.VerticalAlignment = VerticalAlignment.Center;
        if (person is null) medal.Opacity = set?.School is null ? 0.55 : 0.9;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = Theme.Label(person is not null ? person.Name : set?.School is { } picked ? $"{Palette.SchoolName(picked)} computer" : "Computer", set?.School is null ? 15 : 14, Theme.Heading, person?.Id == me.Id ? Sketch.Letters : Palette.Paper, bold: true);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.ToolTip = name.Text;
        words.Children.Add(name);
        words.Children.Add(Theme.Label(person switch
        {
            null => "Click to sit here",
            { InDuel: true } => "Still in the duel",
            { IsHost: true } => "Host",
            { Ready: true } => "Ready",
            _ => "Not ready yet",
        }, 13, Theme.Body, person is { Ready: true, InDuel: false } ? "#a6e3a0" : PageParts.Quiet));

        DockPanel.SetDock(medal, Dock.Left);
        var line = new DockPanel();
        line.Children.Add(medal);
        if (person is null && _host is not null)
        {
            // The host sets a computer wizard here; clicking the row still sits down.
            var edit = PageParts.Button("Set", $"SetComputer{place.Team}{place.Position}", () => EditComputer(place));
            edit.FontSize = 13;
            edit.Padding = new Thickness(8, 2, 8, 3);
            edit.Margin = new Thickness(6, 0, 2, 0);
            edit.VerticalAlignment = VerticalAlignment.Center;
            edit.ToolTip = "Set this computer wizard: its school, its deck and how it plays.";
            DockPanel.SetDock(edit, Dock.Right);
            line.Children.Add(edit);
        }
        line.Children.Add(words);
        var row = new PlaceButton
        {
            Place = place, Child = line, Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(0, 2, 0, 2), CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1.4), BorderBrush = person?.Id == me.Id ? Theme.Brush(Sketch.Rim) : Theme.Brush("#3a6e6f"),
            Background = person is null ? Theme.Brush("#00ffffff") : Theme.Brush("#2f6162"),
            IsHitTestVisible = person is null, Focusable = person is null,
        };
        AutomationProperties.SetName(row, person is null ? "Free place" : person.Name);
        row.Tapped += () => _lobby.PickPlace(place);
        return row;
    }

    internal sealed class PlaceButton : StartScreen.Tappable
    {
        public Seat Place { get; init; }
    }

    /// <summary>One of the eight bosses on the other side of a boss lobby: a medallion of its school and its name, not joinable. The look is the same
    /// for both modes (as on the <see cref="BossPage"/>); the mode shows in the character id recorded in <see cref="BossSideIds"/>.</summary>
    private UIElement BossRow(string school, BossMode mode)
    {
        string id = BossFights.IdOf(school, mode);
        _bossSideIds.Add(id);
        string name = _lobby.Cards.Characters.FirstOrDefault(c => c.Id == id)?.Build.Name ?? Palette.SchoolName(school);
        var medal = SceneBackdrop.Medallion(school, 34);
        medal.Margin = new Thickness(0, 0, 9, 0);
        medal.VerticalAlignment = VerticalAlignment.Center;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var who = Theme.Label(name, 15, Theme.Heading, Palette.Paper, bold: true);
        who.TextWrapping = TextWrapping.NoWrap;
        who.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(who);
        words.Children.Add(Theme.Label($"{Palette.SchoolName(school)} boss", 13, Theme.Body, PageParts.Quiet));
        DockPanel.SetDock(medal, Dock.Left);
        var line = new DockPanel();
        line.Children.Add(medal);
        line.Children.Add(words);
        var box = new Border
        {
            Child = line, Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(0, 2, 0, 2), CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1.4), BorderBrush = Theme.Brush("#3a6e6f"), Background = Theme.Brush("#2f6162"), IsHitTestVisible = false,
        };
        AutomationProperties.SetName(box, name);
        return box;
    }

    private void ShowScene(LobbyState state, LobbyPerson me, Func<Seat, Seat> turn)
    {
        var wizards = new List<WizardView>();
        for (int team = 0; team <= 1; team++)
            for (int i = 0; i < state.SideSize; i++)
            {
                var seat = new Seat(team, i);
                var person = state.At(turn(seat));
                wizards.Add(new WizardView(seat, person?.Name ?? "Computer", person?.School ?? state.ComputerAt(turn(seat))?.School ?? "random", state.Level, 1000, 1000, 0, 0,
                    Array.Empty<CombatantEffect>(), false, person?.Id == me.Id));
            }
        _scene.Show(new DuelView(1, 0, state.Format, wizards.Select(w => w.Seat).ToArray(), null, wizards, Array.Empty<CardView>(), 0, 0),
            state.SideSize, Array.Empty<Seat>(), turn(me.Place));
        SceneBackdrop.HidePlates(_scene);
    }
}
