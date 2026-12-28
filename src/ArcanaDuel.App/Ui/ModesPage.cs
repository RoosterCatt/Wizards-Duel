using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>One person on the players side of the modes page: a lobby person, or you alone.</summary>
internal sealed record ModesPerson(string Name, string? School, string? Badge, bool IsHost, bool IsMe);

/// <summary>
/// The mode selection page (0.8.4.2, spec 5.3), the same one alone and in a lobby: the modes top left, the players top right (host first, then in the
/// order they joined), the lobby chat bottom left (only with others) and the picked mode bottom right with its name, its preview drawing, what it is and
/// the Go button. Any person can pick a mode to look at it; only the host's Go moves everybody (<see cref="HostLobby.GoTo"/>). It shows the
/// <see cref="Lobby"/> and passes clicks on.
/// </summary>
internal sealed class ModesPage : LobbyPage
{
    private readonly Lobby? _lobby;
    private readonly HostLobby? _host;
    private readonly ModesPerson? _self;                // alone: the only plate
    private readonly ContentPack? _pack;
    private readonly bool _runSaved;                    // alone: the player has a saved roguelike run, so its Go says "Continue run"
    private string _selected;

    private readonly List<(GameMode Mode, StartScreen.PickButton Pick)> _picks = new();
    private readonly TextBlock _playersHeading = PageParts.Text("Players", 20, Palette.Paper, 6, bold: true);
    private readonly UniformGrid _plates = new();
    private readonly TextBlock _cornerTitle = PageParts.Text("", 28, Palette.Paper, 6, bold: true);
    private readonly CardPicture _picture = new() { Width = 240, Height = 180 };
    private readonly StackPanel _about = new();
    private readonly TextBlock _note = PageParts.Text("", 16, PageParts.Bad, 4);
    private readonly ActionButton _go = null!;
    private readonly ActionButton _restart = null!;             // beside "Continue run": throw the saved run away and start a new one
    private BossList? _list;

    /// <summary>A mode was picked (to look at it).</summary>
    public event Action<string>? ModeSelected;
    /// <summary>Go: alone it starts the mode; for the host of a lobby the window takes everybody to its page.</summary>
    public event Action<GameMode>? GoWanted;
    /// <summary>Back: alone to the title, the host closes the lobby (spec 5.3), a guest leaves it. The window decides.</summary>
    public event Action? BackPressed;
    /// <summary>Alone, a boss fight was chosen in the list.</summary>
    public event Action? BossesChosen;
    /// <summary>Alone, with a saved roguelike run: "Restart run". The window asks and starts a new one.</summary>
    public event Action? RestartWanted;

    /// <param name="lobby">The lobby this page shows; null = alone (then <paramref name="self"/> is the only plate).</param>
    /// <param name="pack">The cards, for the list of boss fights alone.</param>
    /// <param name="selected">The mode picked first (the one last looked at); the Duel by default.</param>
    /// <param name="runSaved">Alone: a saved roguelike run is waiting, so the Roguelike's Go says "Continue run".</param>
    public ModesPage(Lobby? lobby, ModesPerson? self, ContentPack? pack, string? selected = null, Func<IReadOnlyList<LocalAddress>>? findAddresses = null, bool runSaved = false)
    {
        _runSaved = runSaved && lobby is null;
        if (lobby is null && self is null) throw new ArgumentException("Alone, the page needs the player.", nameof(self));
        (_lobby, _host, _self, _pack) = (lobby, lobby as HostLobby, self, pack);
        _selected = GameModes.Find(selected)?.Id ?? GameModes.Duel;
        if (NewLook.On)
        {
            Background = Sketch.Felt;
            ModeList();                 // not shown: what is picked and what each mode says, as the page keeps it in both looks
            _paper = new PaperHost();
            _news = _paper.Keep(NewsPanel);
            if (_lobby is not null)
            {
                Chat.Attach(_lobby);
                Chat.Showing = true;
                _chat = _paper.Keep(Chat);
            }
            if (_host is { IsAlone: false })
            {
                var addresses = new Addresses(_host.Port, findAddresses ?? LocalAddresses.All);
                _addresses = _paper.Keep(addresses);
            }
            Children.Add(_paper);
            PageParts.LeaveOnEscape(this, () => BackPressed?.Invoke());
            Refresh();
            return;
        }
        Background = Sketch.Felt;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = Header(findAddresses);
        Children.Add(head);

        var body = new Grid { Margin = new Thickness(8, 0, 8, 8) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var modes = Box(Heading("Modes"), NewLook.On ? new Viewbox { Stretch = Stretch.Uniform, MaxWidth = 2 * 276 * 1.6, VerticalAlignment = VerticalAlignment.Center, Child = Posters() } : ModeList());
        if (NewLook.On && !InLobby) SetRowSpan(modes, 2);        // alone there is no chat under it
        Place(body, modes, 0, 0);
        Place(body, Box(_playersHeading, new Viewbox
        {
            Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Child = _plates,
        }), 1, 0);
        if (_lobby is not null)
        {
            Chat.Attach(_lobby);
            Chat.Showing = true;
            Place(body, Box(Heading("Lobby chat"), Chat), 0, 1);
        }
        _go = PageParts.Button("Go", "ModesGo", Go, primary: true);
        _go.FontSize = 22;
        _go.Padding = new Thickness(34, 8, 34, 10);
        _go.HorizontalAlignment = HorizontalAlignment.Right;
        _restart = PageParts.Button(RunBankText.Restart, "ModesRestartRun", () => RestartWanted?.Invoke());
        _restart.FontSize = 22;
        _restart.Padding = new Thickness(26, 8, 26, 10);
        _restart.Margin = new Thickness(0, 0, 14, 0);
        Place(body, Box(null, Corner()), 1, 1);
        SetRow(body, 1);
        Children.Add(body);

        PageParts.LeaveOnEscape(this, () => BackPressed?.Invoke());
        Refresh();
    }

    // [new look] The page as it was drawn: laid out in PlayPages, for both versions.
    private readonly PaperHost? _paper;
    private readonly object? _news, _chat, _addresses;

    private void Lay()
    {
        var mode = GameModes.Find(_selected)!;
        var people = _lobby is null ? new[] { _self! } : _lobby.State.People.Select(p => new ModesPerson(p.Name, p.School, p.Badge, p.IsHost, p.Id == _lobby.MyId)).ToArray();
        string? grey = WhyNot(mode);
        string title = _lobby is null ? "Play" : _host is not null ? "Your lobby" : $"{people.First(p => p.IsHost).Name}'s lobby";
        _cornerTitle.Text = mode.TitleIn(InLobby);
        foreach (var (m, pick) in _picks) (pick.On, pick.Opacity, pick.Text) = (m.Id == _selected, Available(m) ? 1 : 0.5, m.TitleIn(InLobby));
        _shown = people.Select(p => p.Name).ToArray();
        var view = new ModesView(title, _selected, people.Select(p => new ModesPlate(p.Name, p.School, p.Badge, p.IsHost, p.IsMe)).ToArray(), InLobby, Available, _note.Text,
            grey ?? (_lobby is not null && _host is null ? $"Only {people.First(p => p.IsHost).Name} picks what to play." : null), mode.Id == GameModes.Roguelike && _runSaved);
        _paper!.Show(p => PlayPages.Modes(p, view, _addresses, _news, _chat, () => BackPressed?.Invoke(), Select, Go, () => RestartWanted?.Invoke()));
    }

    private IReadOnlyList<string> _shown = Array.Empty<string>();

    private string? WhyNot(GameMode mode) => Available(mode) ? null : InLobby ? mode.WhyNotInLobby : $"{mode.Title} is not ready to play yet.";

    /// <summary>Alone or in a lobby.</summary>
    private bool InLobby => _lobby is not null;

    private static void Place(Grid grid, UIElement part, int column, int row)
    {
        SetColumn(part, column);
        SetRow(part, row);
        grid.Children.Add(part);
    }

    private static TextBlock Heading(string text) => PageParts.Text(text, 20, Palette.Paper, 6, bold: true);

    /// <summary>A framed board with a heading and its content filling the rest.</summary>
    private static Border Box(TextBlock? heading, UIElement content)
    {
        var dock = new DockPanel();
        if (heading is not null)
        {
            DockPanel.SetDock(heading, Dock.Top);
            dock.Children.Add(heading);
        }
        dock.Children.Add(content);
        return new StickerBorder
        {
            Child = dock, Padding = new Thickness(16, 10, 16, 12), Margin = new Thickness(8), CornerRadius = new CornerRadius(12),
            Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = Theme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        };
    }

    private Grid Header(Func<IReadOnlyList<LocalAddress>>? findAddresses)
    {
        var head = new Grid { Margin = new Thickness(20, 8, 20, 6), MinHeight = 60 };
        foreach (double share in new[] { 1.45, 1.05, 1.0 }) head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        var first = new StackPanel { Orientation = Orientation.Horizontal };
        var back = PageParts.Button("Back", "Back", () => BackPressed?.Invoke());
        back.VerticalAlignment = VerticalAlignment.Center;
        back.Margin = new Thickness(0, 0, 14, 0);
        first.Children.Add(back);
        first.Children.Add(PageParts.MenuButton().With(m => m.VerticalAlignment = VerticalAlignment.Center));
        string title = _lobby is null ? "Play" : _host is not null ? "Your lobby" : $"{_lobby.State.People.First(p => p.IsHost).Name}'s lobby";
        first.Children.Add(PageParts.Text(title, 28, Palette.Paper, bold: true).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        head.Children.Add(first);
        if (_host is { IsAlone: false })
        {
            var addresses = new Addresses(_host.Port, findAddresses ?? LocalAddresses.All);
            SetColumn(addresses, 1);
            head.Children.Add(addresses);
        }
        NewsPanel.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(NewsPanel, 2);
        head.Children.Add(NewsPanel);
        return head;
    }

    // ---- the modes ----

    private UIElement ModeList()
    {
        var list = new StackPanel();
        foreach (var mode in GameModes.All)
        {
            var pick = new StartScreen.PickButton(mode.TitleIn(InLobby), 330, mode.About.Split('\n')[0])
            {
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(18, 8, 18, 9),
            };
            AutomationProperties.SetAutomationId(pick, $"Mode_{mode.Id}");
            var chosen = mode;
            pick.Tapped += () => Select(chosen.Id);
            _picks.Add((mode, pick));
            list.Children.Add(pick);
        }
        return list;
    }

    /// <summary>New look: the modes as posters on the wall, two by two.</summary>
    private UniformGrid Posters()
    {
        var made = ((StackPanel)ModeList()).Children.OfType<StartScreen.PickButton>().ToArray();
        var wall = new UniformGrid { Columns = 2 };
        for (int i = 0; i < made.Length; i++)
        {
            ((Panel)VisualTreeHelper.GetParent(made[i])).Children.Remove(made[i]);
            var picture = new CardPicture { Width = 208, Height = 156 };
            picture.Set(Doodles.For(_picks[i].Mode.Preview, Palette.SchoolColour(_self?.School ?? Palette.SchoolOrder[0])));
            made[i].AsPoster(picture, PageLook.Poster(i), 256);
            made[i].Margin = new Thickness(10);
            wall.Children.Add(made[i]);
        }
        return wall;
    }

    /// <summary>The mode that is picked now (its id).</summary>
    internal string SelectedMode => _selected;

    /// <summary>Picks a mode to look at: the corner shows it. Anybody may; only the host's Go moves the lobby.</summary>
    internal void Select(string id)
    {
        if (GameModes.Find(id) is null || id == _selected) return;
        _selected = id;
        ModeSelected?.Invoke(id);
        Refresh();
    }

    /// <summary>The mode can be started here: alone it must be startable alone, in a lobby it must be playable with others.</summary>
    private bool Available(GameMode mode) => InLobby ? mode.InLobby : mode.Solo;

    /// <summary>The list as buttons, for a test: the mode, its button, and whether it is shown as playable.</summary>
    internal IReadOnlyList<(GameMode Mode, FrameworkElement Pick)> ModeButtons => _picks.Select(m => (m.Mode, _paper?.Find($"Mode_{m.Mode.Id}") ?? (FrameworkElement)m.Pick)).ToArray();

    internal bool IsAvailable(string id) => Available(GameModes.Find(id)!);

    internal ActionButton GoButton => _paper is null ? _go : (ActionButton)_paper.Find("ModesGo")!;
    internal ActionButton? RestartButton => _paper is null ? _restart : (ActionButton?)_paper.Find("ModesRestartRun");

    /// <summary>The words in the corner (the mode's name), its preview drawing id and the lines about it.</summary>
    internal string CornerTitle => _cornerTitle.Text;
    internal string PreviewId => GameModes.Find(_selected)!.Preview;
    internal IReadOnlyList<string> AboutLines => _paper is not null ? GameModes.Find(_selected)!.About.Split('\n') : _about.Children.OfType<TextBlock>().Select(t => t.Text).ToArray();
    /// <summary>Why the picked mode cannot be started, in the corner; empty when it can.</summary>
    internal string Note => _note.Text;

    /// <summary>The names on the players side, in the order shown.</summary>
    internal IReadOnlyList<string> PlayerNames => _paper is not null ? _shown : _plates.Children.OfType<FrameworkElement>().Select(AutomationProperties.GetName).ToArray();

    /// <summary>The chat of the page, or null alone.</summary>
    internal ChatView? LobbyChat => _lobby is null ? null : Chat;

    private UIElement Corner()
    {
        var dock = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_restart);
        buttons.Children.Add(_go);
        DockPanel.SetDock(buttons, Dock.Bottom);
        dock.Children.Add(buttons);
        _note.TextWrapping = TextWrapping.Wrap;
        DockPanel.SetDock(_note, Dock.Bottom);
        dock.Children.Add(_note);
        DockPanel.SetDock(_cornerTitle, Dock.Top);
        dock.Children.Add(_cornerTitle);
        var sheet = new StickerBorder
        {
            Child = NewLook.On ? new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = _picture } : _picture, Background = Sketch.Sheet, BorderBrush = Theme.Brush(Sketch.ParchmentLine), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6), Margin = new Thickness(0, 2, 16, 8), VerticalAlignment = VerticalAlignment.Top,
        };
        DockPanel.SetDock(sheet, Dock.Left);
        dock.Children.Add(sheet);
        _about.VerticalAlignment = VerticalAlignment.Top;
        dock.Children.Add(new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = new ContentControl { Content = _about, Width = 330, Focusable = false } });
        return dock;
    }

    // ---- what changes ----

    /// <summary>Shows the lobby as it stands now.</summary>
    public override void Refresh()
    {
        if (_paper is not null)
        {
            _note.Text = WhyNot(GameModes.Find(_selected)!) ?? "";
            Lay();
            return;
        }
        var mode = GameModes.Find(_selected)!;
        foreach (var (m, pick) in _picks)
        {
            pick.On = m.Id == _selected;
            pick.Opacity = Available(m) ? 1 : 0.5;
            pick.Text = m.TitleIn(InLobby);
        }

        _cornerTitle.Text = mode.TitleIn(InLobby);
        var people = _lobby is null ? new[] { _self! } : _lobby.State.People.Select(p => new ModesPerson(p.Name, p.School, p.Badge, p.IsHost, p.Id == _lobby.MyId)).ToArray();
        var me = people.FirstOrDefault(p => p.IsMe);
        _picture.Set(Doodles.For(mode.Preview, Palette.SchoolColour(me?.School ?? Palette.SchoolOrder[0])));
        _about.Children.Clear();
        foreach (string line in mode.About.Split('\n'))
            _about.Children.Add(PageParts.Text(line, 17, Palette.Paper, 6).With(t => t.TextWrapping = TextWrapping.Wrap));

        // A mode that cannot be started here says so in the corner; a guest's Go says whose it is in its tip.
        string? grey = Available(mode) ? null : InLobby ? mode.WhyNotInLobby : $"{mode.Title} is not ready to play yet.";
        bool waiting = mode.Id == GameModes.Roguelike && _runSaved;
        _go.Content = waiting ? "Continue run" : "Go";
        _restart.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        _go.SetReason(grey ?? (_lobby is not null && _host is null ? $"Only {people.First(p => p.IsHost).Name} picks what to play." : null));
        _note.Text = grey ?? "";

        _playersHeading.Text = _lobby is null ? "Players" : $"Players ({people.Length} of {Lobby.MaxPeople})";
        _plates.Children.Clear();
        // Six rows at most: a full room of 16 stands in three columns, so the plates stay large enough to read in the corner. A room of up to 32 stands in four (eight rows).
        _plates.Columns = people.Length > 24 ? 4 : people.Length > 12 ? 3 : people.Length > 6 ? 2 : 1;
        double width = _plates.Columns == 4 ? 212 : _plates.Columns == 3 ? 224 : _plates.Columns == 2 ? 268 : 300;
        for (int i = 0; i < people.Length; i++) _plates.Children.Add(Plate(people[i], i + 1, width, compact: _plates.Columns == 4));
    }

    /// <summary>One person: their school's mark, their name, the badge they wear under it, and "Host" at the end for the host.</summary>
    private static UIElement Plate(ModesPerson person, int number, double width, bool compact = false)
    {
        // A room of up to 32 stands in four columns, so the plate is a little smaller: a full 16-letter name still fits.
        var medal = SceneBackdrop.Medallion(person.School, compact ? 28 : 32);
        medal.Margin = new Thickness(0, 0, compact ? 6 : 9, 0);
        medal.VerticalAlignment = VerticalAlignment.Center;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = PageParts.Text(person.Name, compact ? 15 : 17, person.IsMe ? Sketch.Letters : Palette.Paper, bold: true);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.ToolTip = person.Name;
        var nameRow = new DockPanel();                  // "Host" sits at the end of the name line only, so the badge under it keeps the whole width
        if (person.IsHost)
        {
            var host = PageParts.Text("Host", compact ? 12 : 14);
            host.VerticalAlignment = VerticalAlignment.Center;
            host.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(host, Dock.Right);
            nameRow.Children.Add(host);
        }
        nameRow.Children.Add(name);
        words.Children.Add(nameRow);
        if (person.Badge is { } badge)
            words.Children.Add(PageParts.Text(badge, 13, "#ffe7a6").With(t => { t.FontStyle = FontStyles.Italic; t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = $"{person.Name} wears the badge {badge}."; }));
        var line = new DockPanel();
        var count = PageParts.Text($"{number}.", compact ? 13 : 15);
        count.Width = compact ? 24 : 28;
        count.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(count, Dock.Left);
        line.Children.Add(count);
        DockPanel.SetDock(medal, Dock.Left);
        line.Children.Add(medal);
        line.Children.Add(words);
        var row = new Border
        {
            Child = line, Width = width, Padding = new Thickness(compact ? 4 : 5, 3, 4, 3), Margin = new Thickness(0, 1, 6, 1), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.4),
            BorderBrush = person.IsMe ? Theme.Brush(Sketch.Rim) : Theme.Brush("#3a6e6f"), Background = Theme.Brush("#2f6162"),
        };
        AutomationProperties.SetName(row, person.Name);
        AutomationProperties.SetAutomationId(row, $"Player{number}");
        return row;
    }

    public override void TakeDecks() { }                  // nothing is picked on this page

    // ---- Go ----

    private void Go()
    {
        var mode = GameModes.Find(_selected)!;
        if (!Available(mode) || (_lobby is not null && _host is null)) return;
        if (_lobby is null && mode.Id == GameModes.Bosses) { ShowBossList(); return; }
        GoWanted?.Invoke(mode);
    }

    /// <summary>The list of boss fights over this page, alone (the Boss fights of the old start screen): choosing one goes on to the boss page.</summary>
    internal void ShowBossList()
    {
        if (_list is not null) return;
        var list = new BossList(_pack, inLobby: false);
        SetRowSpan(list, Math.Max(1, RowDefinitions.Count));
        list.Closed += CloseBossList;
        list.Chosen += (_, _) =>
        {
            CloseBossList();
            BossesChosen?.Invoke();
        };
        _list = list;
        Children.Add(list);
    }

    /// <summary>Whether the alone list of boss fights is open over the page.</summary>
    internal bool BossListOpen => _list is not null;

    private void CloseBossList()
    {
        if (_list is null) return;
        Children.Remove(_list);
        _list = null;
    }

    /// <summary>Tells the corner that a Go did not move the lobby, and why.</summary>
    internal void Refused(string why) 
    {
        _note.Text = why;
        if (_paper is not null) Lay();
    }
}
