using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The lobby: who sits where in the circle, the school each person picked, and the rules. Your own side is on the left, as in the duel. The host sets the rules and starts; everybody
/// else says they are ready. It only shows the <see cref="Lobby"/> and passes clicks on. The Gl2D twin of the WPF <c>LobbyScreen</c>, with the same surface.
/// <para>Where the toolkit has no twin of what WPF uses: the circle is the quiet <see cref="BackdropRing"/> (the WPF page hides the plates of its circle anyway); the two side columns
/// sit in the gutters of the <see cref="StartStage"/> and shrink through a <see cref="ScaleBox"/>; the strip grows on a wide window through <see cref="LobbyPage.BarOf"/>; a size that
/// is too small for the people in the lobby is dimmed and takes no clicks (the pick boards have no <c>IsEnabled</c>); Enter is the default board; the automation ids are gone.</para>
/// </summary>
public sealed class LobbyScreen : LobbyPage
{
    private readonly Lobby _lobby;
    private readonly HostLobby? _host;
    private readonly DeckBook? _decks;
    private readonly DeckButton _deck = new() { Width = 210, VerticalAlignment = VerticalAlignment.Center };
    private readonly Func<IReadOnlyList<LocalAddress>>? _findAddresses;

    private readonly BackdropRing _scene = new() { IsHitTestVisible = false };
    private readonly StickerBorder _left = new();
    private readonly StickerBorder _right = new();
    private readonly StackPanel _leftBody = new();
    private readonly StackPanel _rightBody = new();
    private readonly List<(string? School, SchoolTile Tile)> _schools = new();
    private readonly List<(DuelFormat Format, PickButton Pick)> _formats = new();
    private readonly List<(int Size, PickButton Pick)> _sizes = new();
    private readonly List<(Difficulty Difficulty, PickButton Pick)> _levels = new();
    private readonly List<PlaceButton> _places = new();
    private readonly List<(Seat Place, ActionButton Button)> _setButtons = new();
    private readonly List<string> _bossSideIds = new();
    private readonly LevelPick _level = new();

    // The host sets a computer wizard of a free place (0.8.4.1, item 11): the "Set" board of the row opens this over the circle. Its list of decks opens in _computerLayer.
    private readonly PopupLayer _computerLayer = new();
    private readonly ComputerPanel _computer;
    private readonly StickerBorder _computerBox = new();
    private readonly ScaleBox _computerFit = ScaleBox.DownOnly();
    private Seat? _editing;

    // The ordinary-rules groups, hidden while a boss fight is on (its rules are fixed: PvE, 4 wizards, level 150, standard computers).
    private StackPanel? _formatGroup, _sizeGroup, _levelGroup, _computerGroup;
    private readonly TextBlock _rules = PageParts.Text("", 17, Palette.Paper);
    private readonly TextBlock _gear = PageParts.Text("", 15, Palette.Paper, 6);       // task 6.4: gear is off, or which pieces are left out; hidden when there is nothing to say
    private readonly TextBlock _hint = PageParts.Text("", 16);
    private readonly ActionButton _go;
    private readonly Action _goClick;

    // The people without a place in the circle (E6a), under it: a name each, in a block that grows as they come (16 at most beside a full circle of 16).
    private readonly StickerBorder _sitting = new() { Margin = new Thickness(14, 2, 14, 6), Padding = new Thickness(10, 4, 10, 4), CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly WrapPanel _sittingNames = new();
    private readonly TextBlock _sittingHead = PageParts.Label("", 15, Palette.Paper, bold: true);

    /// <summary>The duels that can be watched, over the circle.</summary>
    private readonly Border _watch = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0) };

    public LobbyScreen(Lobby lobby, Func<IReadOnlyList<LocalAddress>>? findAddresses = null, DeckBook? decks = null)
    {
        _decks = decks;
        _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));
        _host = lobby as HostLobby;
        _findAddresses = findAddresses;
        _goClick = _host is not null ? Start : () => _lobby.SetReady(!_lobby.Me.Ready);
        _computer = new ComputerPanel(plays: true, _computerLayer);
        _go = PageParts.Button("", () => _goClick(), primary: true);
        if (_host is not null) _go.Text = "Start the duel";
        if (NewLook.On) Background = new PlaceBrush(ArcanaDuel.Art.Places.Of("storm"), 118);
        if (NewLook.On)
        {
            _fit = PaperLayer.Fit(_computer);
            _computerLayer.Anchor = () => PaperLayer.OnScreen(_computer, _computer.DeckBounds);
            _computer.Changed += pick => _host!.SetComputer(pick.Seat, pick);
            Layers(_lobby, _findAddresses);
            Body.Children.Add(_computerLayer);
        }
        else Build();
        Refresh();
    }

    /// <summary>Takes a school with the deck the player uses for it.</summary>
    internal void PickSchool(string? school) => _lobby.PickSchool(school, school is null ? null : _decks?.Chosen(school));

    public override void TakeDecks() => PickSchool(_lobby.Me.School);

    private void Start()
    {
        if (_host!.StartDuel() is not { } why) return;
        PageParts.Say(_hint, why);
        if (NewLook.On) LayDuel(why);
    }

    /// <summary>Enter is the default board of the page: Start the duel for the host, ready for a guest.</summary>
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _go.IsEnabled) { _goClick(); e.Handled = true; }
        else base.OnKeyDown(e);
    }

    // ---- layout ----

    private void Build()
    {
        foreach (var height in new[] { GridLength.Auto, GridLength.Star(), GridLength.Auto, GridLength.Auto })
            Body.RowDefinitions.Add(new RowDefinition(height));

        Body.Children.Add(Head(_host is not null ? "Your lobby" : $"{_lobby.State.People.First(p => p.IsHost).Name}'s lobby", _lobby, _findAddresses));

        // The circle with a column for each side.
        SceneBackdrop.StylePanel(_left, HorizontalAlignment.Left);
        SceneBackdrop.StylePanel(_right, HorizontalAlignment.Right);
        foreach (var (panel, body) in new[] { (_left, _leftBody), (_right, _rightBody) })
        {
            var fit = ScaleBox.DownOnly();       // 8 a side: the column shrinks to fit. The box inside keeps the width the gutter gave it.
            fit.Child = body;
            panel.Child = fit;
        }
        var stage = new Grid();
        stage.Children.Add(new StartStage(_scene, _left, _right, new PopupLayer(), () => default));
        stage.Children.Add(_watch);
        if (_host is not null) BuildComputerEditor(stage);
        Grid.SetRow(stage, 1);
        Body.Children.Add(stage);

        // Whoever is past the places of the circle sits out (E6a: up to 32 people in a lobby): their names in a strip under it, shown only when there are some.
        _sitting.Visibility = Visibility.Collapsed;
        _sittingHead.VerticalAlignment = VerticalAlignment.Center;
        _sittingHead.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(_sittingHead, Dock.Left);
        var sittingRow = new DockPanel();                       // the names take what the head leaves and go on below when they do not fit
        sittingRow.Children.Add(_sittingHead);
        sittingRow.Children.Add(_sittingNames);
        _sitting.Child = sittingRow;
        Grid.SetRow(_sitting, 2);
        Body.Children.Add(_sitting);

        // The strip: your school, then the rules and the board.
        var schools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        var yours = PageParts.Text("Your school", 16, Palette.Paper, bold: true);
        yours.VerticalAlignment = VerticalAlignment.Center;
        yours.Margin = new Thickness(0, 0, 10, 0);
        schools.Children.Add(yours);
        foreach (string? school in new string?[] { null }.Concat(Palette.SchoolOrder))
        {
            var tile = new SchoolTile(school) { MinWidth = 78 };
            tile.Tapped += () => PickSchool(school);
            _schools.Add((school, tile));
            schools.Children.Add(tile);
        }
        if (_decks is not null)
        {
            _deck.Margin = new Thickness(12, 0, 0, 0);
            _deck.Click += () => WantDecks(_lobby.Me.School ?? Palette.SchoolOrder[0]);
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
        row.Children.Add(_go);
        _hint.Width = 210;
        _hint.Margin = new Thickness(14, 0, 0, 0);
        _hint.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(_hint);

        var strip = new StackPanel();
        strip.Children.Add(schools);
        (_gear.HorizontalAlignment, _gear.MaxWidth, _gear.TextWrapping) = (HorizontalAlignment.Center, 1000, TextWrapping.Wrap);
        strip.Children.Add(_gear);
        strip.Children.Add(row);
        var bar = BarOf(strip, new Thickness(16, 8, 16, 12));
        Grid.SetRow(bar, 3);
        Body.Children.Add(bar);
    }

    /// <summary>The editor of one computer wizard, over the circle, for the host. Done closes it.</summary>
    private void BuildComputerEditor(Panel stage)
    {
        SceneBackdrop.StylePanel(_computerBox, HorizontalAlignment.Center);
        _computerBox.Padding = new Thickness(10, 9, 10, 10);
        var inside = new StackPanel();
        inside.Children.Add(_computer);
        DoneButton = PageParts.Button("Done", () => EditComputer(null));
        DoneButton.HorizontalAlignment = HorizontalAlignment.Center;
        DoneButton.Margin = new Thickness(0, 10, 0, 0);
        inside.Children.Add(DoneButton);
        _computerFit.Child = inside;                          // a short window shrinks it
        _computerBox.Child = _computerFit;
        _computerBox.Visibility = Visibility.Collapsed;
        stage.Children.Add(_computerBox);
        _computerLayer.Anchor = () => _computerFit.ToScreen(_computer.DeckBounds);
        stage.Children.Add(_computerLayer);               // the last child: the list of decks is drawn over the editor
        _computer.Changed += pick => _host!.SetComputer(pick.Seat, pick);
    }

    /// <summary>The Done board of the computer editor (host only).</summary>
    internal ActionButton? DoneButton { get => NewLook.On ? Boards.GetValueOrDefault("ComputerDone") : _done; private set => _done = value; }
    private ActionButton? _done;

    /// <summary>Opens the editor for the computer wizard of this place, or closes it (null). Host only.</summary>
    internal void EditComputer(Seat? place)
    {
        if (_host is null) return;
        _editing = place;
        if (NewLook.On) { LayDuel(); return; }
        ShowComputerEditor(_lobby.State);
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>The place the editor is open for now, or null.</summary>
    internal Seat? EditingComputer => _editing;

    internal ComputerPanel ComputerEditor => _computer;

    private void ShowComputerEditor(LobbyState state)
    {
        if (_host is null) return;
        if (_editing is { } seat && !(state.IsPlace(seat) && state.At(seat) is null)) _editing = null;      // somebody sat there, or the place is gone
        _computerBox.Visibility = _editing is null ? Visibility.Collapsed : Visibility.Visible;
        if (_editing is not { } at) { _computerLayer.IsOpen = false; return; }
        _computer.PlaysShown = state.Boss is null;                // the helpers of a boss fight always play well: only the school and the deck are the host's to set
        var (format, level) = state.Boss is null ? (state.Format, state.Level) : (DuelFormat.PvE, BossFights.Level);
        var pack = _lobby.Cards;
        IReadOnlyList<Deck> DecksFor(string school) => DeckRules.Ready(pack, school, format, level)
            .Concat((_decks?.HomeMade ?? Array.Empty<Deck>()).Where(d => d.School == school && DeckRules.IsFine(pack, d) && DeckRules.CanBePlayed(pack, d, format, level)))
            .ToArray();
        _computer.Show($"Computer, place {at.Position + 1}", "Computer's school", state.ComputerAt(at) ?? new ComputerPick(at), DecksFor);
    }

    private void AddRules(StackPanel holder)
    {
        StackPanel Group<T>(string caption, List<(T Value, PickButton Pick)> list, double width, Action<T> set, params (T Value, string Text, string Tip)[] items)
        {
            var picks = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (value, text, tip) in items)
            {
                var pick = new PickButton(text, width, tip);
                pick.Tapped += () => set(value);
                list.Add((value, pick));
                picks.Children.Add(pick);
            }
            var group = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 22, 0) };
            group.Children.Add(PageParts.Text(caption, 14, bottom: 4));
            group.Children.Add(picks);
            holder.Children.Add(group);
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
        holder.Children.Add(_levelGroup);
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

    /// <summary>The rules in words ("PvE, 1 a side, level 50, easy computer wizards" or "Boss fight (Challenge), 4 wizards vs 8 bosses, level 150").</summary>
    internal string RulesText => _rules.Text;
    internal string GearText => _gear.Visibility == Visibility.Visible ? _gear.Text : "";

    /// <summary>The character ids of the bosses shown on the other side now (mode-correct, e.g. <c>boss.death.challenge</c>); empty when it is an ordinary lobby.</summary>
    internal IReadOnlyList<string> BossSideIds => _bossSideIds;

    /// <summary>Whether the ordinary-rules groups (Match, Wizards a side, Level, Computer wizards) are shown; they hide while a boss fight is on.</summary>
    internal bool OrdinaryRulesShown => NewLook.On ? SizePicks.Count > 0 : _sizeGroup is { Visibility: Visibility.Visible };

    /// <summary>The Start (host) or Ready (guest) board.</summary>
    internal ActionButton Go => Boards.GetValueOrDefault(_host is null ? "Ready" : "StartDuel") ?? _go;
    internal IReadOnlyList<(string? School, Element Tile)> SchoolTiles => NewLook.On
        ? PagePieces.Schools.Where(s => Spots.ContainsKey("Your" + PagePieces.NameOf(s))).Select(s => (s, Spots["Your" + PagePieces.NameOf(s)])).ToArray() : _schools.Select(t => (t.School, (Element)t.Tile)).ToArray();
    private IReadOnlyList<(T Value, Element Pick)> PicksOf<T>(IEnumerable<(T Value, string Name)> all, List<(T Value, PickButton Pick)> old) => NewLook.On
        ? all.Where(c => Boards.ContainsKey("Lobby" + c.Name)).Select(c => (c.Value, (Element)Boards["Lobby" + c.Name])).ToArray() : old.Select(t => (t.Value, (Element)t.Pick)).ToArray();
    internal IReadOnlyList<(DuelFormat Format, Element Pick)> FormatPicks => PicksOf(new[] { (DuelFormat.PvE, "PvE"), (DuelFormat.PvPAlternating, "PvP") }, _formats);
    internal IReadOnlyList<(int Size, Element Pick)> SizePicks => PicksOf(Enumerable.Range(1, DuelChoices.MaxSide).Select(n => (n, $"{n}")), _sizes);
    internal IReadOnlyList<(Difficulty Difficulty, Element Pick)> PlayPicks => PicksOf(Enum.GetValues<Difficulty>().Select(d => (d, d.ToString())), _levels);
    internal LevelPick LevelPicker => _level;
    internal Element DeckBoard => NewLook.On ? Boards["Decks"] : _deck;
    /// <summary>The words above the player's deck.</summary>
    internal string DeckCaption => NewLook.On ? SaidNow.FirstOrDefault(w => w.StartsWith("Your deck", StringComparison.Ordinal)) ?? "" : _deck.Caption;
    internal BackdropRing Scene => _scene;

    /// <summary>The "Set" board of each free place's computer row (host only: empty for a guest).</summary>
    internal IReadOnlyList<(Seat Place, ActionButton Button)> SetButtons => NewLook.On
        ? Boards.Where(b => b.Key.StartsWith("SetComputer", StringComparison.Ordinal)).Select(b => (SeatOf(b.Key), b.Value)).ToArray() : _setButtons;
    private static Seat SeatOf(string id) => new(id[^2] - '0', id[^1] - '0');

    /// <summary>Every place of both columns, as shown now.</summary>
    internal IReadOnlyList<(Seat Place, string? Who, Element Part)> Places => NewLook.On
        ? Spots.Where(s => s.Key.StartsWith("Place", StringComparison.Ordinal)).Select(s => (SeatOf(s.Key), _lobby.State.At(SeatOf(s.Key)) is { } p && PaperView.WordsOn(s.Value).Contains(p.Name) ? p.Name : null, s.Value)).ToArray()
        : _places.Select(p => (p.Place, p.Who, (Element)p)).ToArray();

    /// <summary>The two columns' headings and the place rows' words, line by line (for tests).</summary>
    internal IReadOnlyList<string> ColumnWords => NewLook.On ? SaidNow : new[] { _leftBody, _rightBody }.SelectMany(b => b.Children).SelectMany(Words).ToArray();

    private static IEnumerable<string> Words(Element e)
    {
        if (e is TextBlock t) yield return t.Text;
        if (e is Trimmed tr) yield return tr.Shown;
        foreach (var c in e.VisualChildren)
            foreach (var w in Words(c)) yield return w;
    }

    /// <summary>The duels that can be watched, as shown over the circle (for tests).</summary>
    internal Element? WatchList => NewLook.On ? Boards.FirstOrDefault(b => b.Key.StartsWith("Watch", StringComparison.Ordinal)).Value : _watch.Child;

    /// <summary>Shows the lobby as it stands now.</summary>
    private readonly PartScale? _fit;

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
        _go.Text = page.Go;
        _go.SetReason(why);
        ShowScene(state, me, s => me.Place.Team == 1 ? new Seat(1 - s.Team, s.Position) : s);
        ShowComputerEditor(state);
        var ring = LobbyPages.Ring(page);
        Lay(p => LobbyPages.Duel(p, page with { Top = TopOf(page.Top.Title, _lobby) }), p => p.Put(Loose(_scene), ring.X, ring.Y, ring.W, ring.H),
            _editing is null ? null : p => LobbyPages.Computer(p, Loose(_fit!), () => EditComputer(null)));
    }

    public override void Refresh()
    {
        if (NewLook.On) { LayDuel(); return; }
        var state = _lobby.State;
        var me = _lobby.Me;
        var boss = state.Boss;
        bool choosingBoss = state.Step == LobbyStep.Bosses && boss is null;       // the Bosses page before a fight is picked
        bool turned = me.Place.Team == 1;
        Seat Turn(Seat s) => turned ? new Seat(1 - s.Team, s.Position) : s;     // works both ways: place to seat and back

        _places.Clear();
        _setButtons.Clear();
        _bossSideIds.Clear();
        FillSide(_leftBody, "Your side", 0);
        // In a boss fight the other side is the eight bosses (never joinable), not a column of free places.
        FillSide(_rightBody, boss is null ? "Other side" : "The bosses", 1);
        _watch.Child = Watchable(_lobby, state, 520);
        void FillSide(StackPanel body, string heading, int team)
        {
            body.Children.Clear();
            var h = PageParts.Label(heading, 16, Palette.Paper, bold: true);
            h.HorizontalAlignment = HorizontalAlignment.Center;
            h.Margin = new Thickness(0, 0, 0, 4);
            body.Children.Add(h);
            if (boss is { } mode && team == 1)
                foreach (string school in BossFights.Schools)
                    body.Children.Add(BossRow(school, mode));
            else
                for (int i = 0; i < state.SideSize; i++)
                {
                    var place = Turn(new Seat(team, i));
                    body.Children.Add(PlaceRow(place, state.At(place), me));
                }
        }

        foreach (var (school, tile) in _schools) tile.On = string.Equals(school, me.School, StringComparison.OrdinalIgnoreCase);
        _deck.Show(_lobby.MyDeck, _lobby.Me.School is null ? "A random one" : "A ready-made one", _decks?.Problem(me.School, state.Format, state.Level, _lobby.Cards));   // [E7c-q2] the levels the lobby really plays with (built-in online), not the live solo ones
        _level.Level = boss is null ? state.Level : BossFights.Level;       // a boss fight is fixed at level 150, whatever the ordinary level was
        foreach (var (format, pick) in _formats) pick.On = format == state.Format;
        foreach (var (difficulty, pick) in _levels) pick.On = difficulty == state.Difficulty;
        foreach (var (size, pick) in _sizes)
        {
            pick.On = size == state.SideSize;
            bool fits = 2 * size >= state.People.Count;
            pick.IsHitTestVisible = fits;
            pick.Focusable = fits;
            pick.Opacity = fits ? 1 : 0.45;
        }
        PageParts.Say(_rules, boss is { } rulesMode
            ? $"Boss fight ({rulesMode}), {BossFights.Wizards} wizards vs {BossFights.Schools.Count} bosses, level {BossFights.Level}" + (state.Rules.CheatsOffWords is { } off ? $". {off}" : "")
            : choosingBoss ? "Boss fights: the host is choosing one."
            : $"{(state.Format == DuelFormat.PvE ? "PvE" : "PvP")}, {state.SideSize} a side, level {state.Level}, {state.Difficulty.ToString().ToLowerInvariant()} computer wizards");
        string? gear = _lobby.GearWords;
        PageParts.Say(_gear, gear ?? "");
        _gear.Visibility = gear is null ? Visibility.Collapsed : Visibility.Visible;

        if (_host is not null)
        {
            // The ordinary-rules groups hide while a boss fight is on or is being chosen (the Bosses page with no fight yet: the list opens over it).
            var ordinary = boss is null && !choosingBoss ? Visibility.Visible : Visibility.Collapsed;
            foreach (var group in new[] { _formatGroup, _sizeGroup, _levelGroup, _computerGroup })
                if (group is not null) group.Visibility = ordinary;

            string? why = choosingBoss ? "Choose a boss fight first." : state.WhyNotStart();
            _go.SetReason(why);
            PageParts.Say(_hint, choosingBoss && state.People.Count > BossFights.Wizards ? $"Boss fights have room for {BossFights.Wizards} wizards; {state.People.Count} people are here." : why ?? "Everybody is ready.");
            if (choosingBoss) { ShowBossList(_host); TellBossList(state); }
        }
        else
        {
            string host = state.People.First(p => p.IsHost).Name;
            _go.Text = me.Ready ? "I am not ready" : "I am ready";
            _go.SetReason(me.InDuel ? "Your last duel is still going on." : null);
            PageParts.Say(_hint, me.Ready ? $"Waiting for {host} to start." : "Say when you are ready.");
        }

        ShowScene(state, me, Turn);
        ShowSittingOut(state, me);
        ShowComputerEditor(state);
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>The names of the people who have no place in the circle now (E6a), in the order they joined, as shown. For tests.</summary>
    internal IReadOnlyList<string> SittingOut => _lobby.State.People.Where(p => p.Place == LobbyState.NoSeat).Select(p => p.Name).ToArray();

    /// <summary>The strip of people with no place in the circle: "Sitting out (n)" and one name each, mine in gold. Hidden when everybody has a place.</summary>
    private void ShowSittingOut(LobbyState state, LobbyPerson me)
    {
        var away = state.People.Where(p => p.Place == LobbyState.NoSeat).ToArray();
        _sitting.Visibility = away.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        _sittingNames.Children.Clear();
        if (away.Length == 0) return;
        _sittingHead.Text = $"Sitting out ({away.Length})";
        foreach (var person in away)
        {
            var name = PageParts.Label(person.Name, 14, person.Id == me.Id ? Sketch.Letters : Palette.Paper, bold: true);
            var pill = new Border
            {
                Child = new Trimmed(name, person.Name, 14, true) { ToolTip = person.Name }, Width = 150, Margin = new Thickness(0, 2, 6, 2), Padding = new Thickness(6, 2, 6, 2),
                CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.2), BorderBrush = GlTheme.Brush(person.Id == me.Id ? Sketch.Rim : "#3a6e6f"), Background = GlTheme.Brush("#2f6162"),
            };
            _sittingNames.Children.Add(pill);
        }
    }

    private Element PlaceRow(Seat place, LobbyPerson? person, LobbyPerson me)
    {
        var set = person is null ? _lobby.State.ComputerAt(place) : null;       // what the host set for this computer wizard
        var medal = SceneBackdrop.Medallion(person is null ? set?.School : person.School, 34);
        medal.Margin = new Thickness(0, 0, 9, 0);
        medal.VerticalAlignment = VerticalAlignment.Center;
        if (person is null) medal.Opacity = set?.School is null ? 0.55 : 0.9;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        string shown = person is not null ? person.Name : set?.School is { } picked ? $"{Palette.SchoolName(picked)} computer" : "Computer";
        var name = PageParts.Label(shown, set?.School is null ? 15 : 14, person?.Id == me.Id ? Sketch.Letters : Palette.Paper, bold: true);
        words.Children.Add(new Trimmed(name, shown, set?.School is null ? 15 : 14, true));
        words.Children.Add(PageParts.Label(person switch
        {
            null => "Click to sit here",
            { InDuel: true } => "Still in the duel",
            { IsHost: true } => "Host",
            { Ready: true } => "Ready",
            _ => "Not ready yet",
        }, 13, person is { Ready: true, InDuel: false } ? "#a6e3a0" : PageParts.Quiet));

        DockPanel.SetDock(medal, Dock.Left);
        var line = new DockPanel();
        line.Children.Add(medal);
        if (person is null && _host is not null)
        {
            // The host sets a computer wizard here; clicking the row still sits down.
            var edit = PageParts.Button("Set", () => EditComputer(place));
            edit.FontSize = 13;
            edit.Padding = new Thickness(8, 2, 8, 3);
            edit.Margin = new Thickness(6, 0, 2, 0);
            edit.VerticalAlignment = VerticalAlignment.Center;
            edit.ToolTip = "Set this computer wizard: its school, its deck and how it plays.";
            DockPanel.SetDock(edit, Dock.Right);
            line.Children.Add(edit);
            _setButtons.Add((place, edit));
        }
        line.Children.Add(words);
        var row = new PlaceButton
        {
            Place = place, Who = person?.Name, Child = line, Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(0, 2, 0, 2), CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1.4), BorderBrush = GlTheme.Brush(person?.Id == me.Id ? Sketch.Rim : "#3a6e6f"),
            Background = GlTheme.Brush(person is null ? "#00ffffff" : "#2f6162"),
            IsHitTestVisible = person is null, Focusable = person is null,
        };
        row.Tapped += () => _lobby.PickPlace(place);
        _places.Add(row);
        return row;
    }

    /// <summary>A place of a column: a click on a free one sits you there.</summary>
    internal sealed class PlaceButton : Tappable
    {
        public Seat Place { get; init; }
        /// <summary>The name of the person who sits there; null for a free place.</summary>
        public string? Who { get; init; }
    }

    /// <summary>One of the eight bosses on the other side of a boss lobby: a medallion of its school and its name, not joinable. The look is the same
    /// for both modes (as on the <see cref="BossPage"/>); the mode shows in the character id recorded in <see cref="BossSideIds"/>.</summary>
    private Element BossRow(string school, BossMode mode)
    {
        string id = BossFights.IdOf(school, mode);
        _bossSideIds.Add(id);
        string name = _lobby.Cards.Characters.FirstOrDefault(c => c.Id == id)?.Build.Name ?? Palette.SchoolName(school);
        var medal = SceneBackdrop.Medallion(school, 34);
        medal.Margin = new Thickness(0, 0, 9, 0);
        medal.VerticalAlignment = VerticalAlignment.Center;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new Trimmed(PageParts.Label(name, 15, Palette.Paper, bold: true), name, 15, true));
        words.Children.Add(PageParts.Label($"{Palette.SchoolName(school)} boss", 13, PageParts.Quiet));
        DockPanel.SetDock(medal, Dock.Left);
        var line = new DockPanel();
        line.Children.Add(medal);
        line.Children.Add(words);
        return new Border
        {
            Child = line, Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(0, 2, 0, 2), CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1.4), BorderBrush = GlTheme.Brush("#3a6e6f"), Background = GlTheme.Brush("#2f6162"), IsHitTestVisible = false,
        };
    }

    private void ShowScene(LobbyState state, LobbyPerson me, Func<Seat, Seat> turn)
    {
        var wizards = new List<(Seat Seat, string School)>();
        for (int team = 0; team <= 1; team++)
            for (int i = 0; i < state.SideSize; i++)
            {
                var seat = new Seat(team, i);
                wizards.Add((seat, state.At(turn(seat))?.School ?? state.ComputerAt(turn(seat))?.School ?? SchoolTile.RandomId));
            }
        _scene.Show(state.SideSize, wizards, new[] { turn(me.Place) });
    }
}
