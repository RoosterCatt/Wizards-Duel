using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>One person on the players side of the modes page: a lobby person, or you alone.</summary>
public sealed record ModesPerson(string Name, string? School, string? Badge, bool IsHost, bool IsMe);

/// <summary>
/// The mode selection page (0.8.4.2, spec 5.3), the same one alone and in a lobby: the modes top left, the players top right (host first, then in the order they
/// joined), the lobby chat bottom left (only with others) and the picked mode bottom right with its name, its preview drawing, what it is and the Go board. Any person can pick
/// a mode to look at it; only the host's Go moves everybody (<see cref="HostLobby.GoTo"/>). It shows the <see cref="Lobby"/> and passes clicks on. The Gl2D twin of the WPF
/// <c>ModesPage</c>, with the same surface.
/// <para>Where the toolkit has no twin of what WPF uses: the two shrinking parts (the plates, the lines about a mode) go through a <see cref="ScaleBox"/> that shrinks both ways
/// (a Viewbox that is DownOnly), the cells of the plates are a <see cref="StartScreen.Columns"/> grid with a fixed plate height (no <c>UniformGrid</c>), a name or a badge that is too
/// long is cut with dots by <see cref="LobbyPage.Trimmed"/>, there is no italic (the badge is upright), the preview drawing is a small element of its own (no <c>CardPicture</c>), and
/// there are no automation ids (the tests ask for <see cref="ModeButtons"/>, <see cref="GoButton"/>, <see cref="PlayerNames"/>).</para>
/// </summary>
public sealed class ModesPage : LobbyPage
{
    private readonly Lobby? _lobby;
    private readonly HostLobby? _host;
    private readonly ModesPerson? _self;                // alone: the only plate
    private readonly ContentPack? _pack;
    private readonly bool _runSaved;                    // alone: the player has a saved roguelike run, so its Go says "Continue run"
    private string _selected;

    private readonly List<(GameMode Mode, PickButton Pick)> _picks = new();
    private readonly TextBlock _playersHeading = PageParts.Text("Players", 20, Palette.Paper, 6, bold: true);
    private readonly Element _platesFit = null!;
    private Element _plates = new StackPanel();
    private readonly List<string> _names = new();
    private readonly TextBlock _cornerTitle = PageParts.Text("", 28, Palette.Paper, 6, bold: true);
    private readonly ModePicture _picture = new() { Width = 240, Height = 180 };
    private readonly StackPanel _about = new() { Width = 330 };
    private readonly TextBlock _note = PageParts.Text("", 16, PageParts.Bad, 4);
    private readonly ActionButton _go = null!;
    private readonly ActionButton _restart = null!;             // beside "Continue run": throw the saved run away and start a new one
    private BossList? _list;

    /// <summary>A mode was picked (to look at it).</summary>
    public event Action<string>? ModeSelected;
    /// <summary>Go: alone it starts the mode; for the host of a lobby the router takes everybody to its page.</summary>
    public event Action<GameMode>? GoWanted;
    /// <summary>Back: alone to the title, the host closes the lobby (spec 5.3), a guest leaves it. The router decides.</summary>
    public event Action? BackPressed;
    /// <summary>Alone, a boss fight was chosen in the list.</summary>
    public event Action? BossesChosen;
    /// <summary>Alone, with a saved roguelike run: "Restart run". The router asks and starts a new one.</summary>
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
            _paper = new PaperHost();
            _news = NewsPanel;
            if (_lobby is not null)
            {
                Chat.Attach(_lobby);
                Chat.Showing = true;
                _chat = Chat;
            }
            if (_host is { IsAlone: false })
            {
                var addresses = new Addresses(_host.Port, findAddresses ?? LocalAddresses.All);
                _addresses = Addressing = addresses;
            }
            Body.Children.Add(_paper);
            Refresh();
            return;
        }
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        Body.Children.Add(Header(findAddresses));

        var body = new Grid { Margin = new Thickness(8, 0, 8, 8) };
        body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));

        var modes = Box(Heading("Modes"), NewLook.On ? new ScaleBox((natural, room) => FitUp(natural, room)) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = Posters() } : ModeList());
        if (NewLook.On && !InLobby) Grid.SetRowSpan(modes, 2);        // alone there is no chat under it
        Place(body, modes, 0, 0);
        var fit = new ScaleBox(Fit) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        _platesFit = fit;
        Place(body, Box(_playersHeading, fit), 1, 0);
        if (_lobby is not null)
        {
            Chat.Attach(_lobby);
            Chat.Showing = true;
            Place(body, Box(Heading("Lobby chat"), Chat), 0, 1);
        }
        _go = PageParts.Button("Go", Go, primary: true);
        _go.FontSize = 22;
        _go.Padding = new Thickness(34, 8, 34, 10);
        _go.HorizontalAlignment = HorizontalAlignment.Right;
        _restart = PageParts.Button(RunBankText.Restart, () => RestartWanted?.Invoke());
        _restart.FontSize = 22;
        _restart.Padding = new Thickness(26, 8, 26, 10);
        _restart.Margin = new Thickness(0, 0, 14, 0);
        Place(body, Box(null, Corner()), 1, 1);
        Grid.SetRow(body, 1);
        Body.Children.Add(body);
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
        PageParts.Say(_cornerTitle, mode.TitleIn(InLobby));
        _shown = people.Select(p => p.Name).ToArray();
        var view = new ModesView(title, _selected, people.Select(p => new ModesPlate(p.Name, p.School, p.Badge, p.IsHost, p.IsMe)).ToArray(), InLobby, Available, _note.Text,
            grey ?? (_lobby is not null && _host is null ? $"Only {people.First(p => p.IsHost).Name} picks what to play." : null), mode.Id == GameModes.Roguelike && _runSaved);
        _paper!.Show(p => PlayPages.Modes(p, view, _addresses, _news, _chat, () => BackPressed?.Invoke(), Select, Go, () => RestartWanted?.Invoke()));
    }

    private IReadOnlyList<string> _shown = Array.Empty<string>();

    private string? WhyNot(GameMode mode) => Available(mode) ? null : InLobby ? mode.WhyNotInLobby : $"{mode.Title} is not ready to play yet.";

    /// <summary>Alone or in a lobby.</summary>
    private bool InLobby => _lobby is not null;

    /// <summary>The scale of a part that may only shrink: to the room it is given, both ways (a Viewbox that is DownOnly).</summary>
    private static double Fit(Size natural, Size room)
    {
        double k = 1;
        if (!double.IsInfinity(room.Width) && natural.Width > room.Width) k = room.Width / natural.Width;
        if (!double.IsInfinity(room.Height) && natural.Height > room.Height) k = Math.Min(k, room.Height / natural.Height);
        return Math.Max(0.1, k);
    }

    /// <summary>The same for the posters, which also grow with a large window.</summary>
    private static double FitUp(Size natural, Size room) =>
        double.IsInfinity(room.Width) || double.IsInfinity(room.Height) ? 1 : Math.Clamp(Math.Min(room.Width / natural.Width, room.Height / natural.Height), 0.1, 1.6);

    private static void Place(Grid grid, Element part, int column, int row)
    {
        Grid.SetColumn(part, column);
        Grid.SetRow(part, row);
        grid.Children.Add(part);
    }

    private static TextBlock Heading(string text) => PageParts.Text(text, 20, Palette.Paper, 6, bold: true);

    /// <summary>A framed board with a heading and its content filling the rest.</summary>
    private static Border Box(TextBlock? heading, Element content)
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
            Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        };
    }

    private Grid Header(Func<IReadOnlyList<LocalAddress>>? findAddresses)
    {
        var head = new Grid { Margin = new Thickness(20, 8, 20, 6), MinHeight = 60 };
        head.RowDefinitions.Add(new RowDefinition(GridLength.Auto));      // the toolkit's one implicit row is a star row, which asks for no height
        foreach (double share in new[] { 1.45, 1.05, 1.0 }) head.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(share)));
        var first = new StackPanel { Orientation = Orientation.Horizontal };
        BackButton = PageParts.Button("Back", () => BackPressed?.Invoke());
        BackButton.VerticalAlignment = VerticalAlignment.Center;
        BackButton.Margin = new Thickness(0, 0, 14, 0);
        first.Children.Add(BackButton);
        var menu = PageParts.MenuButton();
        menu.VerticalAlignment = VerticalAlignment.Center;
        first.Children.Add(menu);
        string title = _lobby is null ? "Play" : _host is not null ? "Your lobby" : $"{_lobby.State.People.First(p => p.IsHost).Name}'s lobby";
        var heading = PageParts.Heading(title, 28);
        heading.VerticalAlignment = VerticalAlignment.Center;
        first.Children.Add(heading);
        head.Children.Add(first);
        if (_host is { IsAlone: false })
        {
            var addresses = new Addresses(_host.Port, findAddresses ?? LocalAddresses.All);
            Grid.SetColumn(addresses, 1);
            head.Children.Add(addresses);
            Addressing = addresses;
        }
        NewsPanel.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(NewsPanel, 2);
        head.Children.Add(NewsPanel);
        return head;
    }

    /// <summary>The Back board of the head.</summary>
    internal ActionButton BackButton { get => _paper?.Buttons["Back"] ?? _back; private set => _back = value; }
    private ActionButton _back = null!;

    // ---- the modes ----

    private Element ModeList()
    {
        var list = new StackPanel();
        foreach (var mode in GameModes.All)
        {
            var pick = new PickButton(mode.TitleIn(InLobby), 330, mode.About.Split('\n')[0])
            {
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(18, 8, 18, 9),
            };
            var chosen = mode;
            pick.Tapped += () => Select(chosen.Id);
            _picks.Add((mode, pick));
            list.Children.Add(pick);
        }
        return list;
    }

    /// <summary>New look: the modes as posters on the wall, two by two.</summary>
    private Grid Posters()
    {
        var list = (StackPanel)ModeList();
        var made = list.Children.OfType<PickButton>().ToArray();
        list.Children.Clear();
        for (int i = 0; i < made.Length; i++)
        {
            var picture = new CardPicture { Width = 208, Height = 156 };
            picture.Set(CardArt.For(_picks[i].Mode.Preview, Palette.SchoolColour(_self?.School ?? Palette.SchoolOrder[0])));
            made[i].AsPoster(picture, PageLook.Poster(i), 256);
            made[i].Margin = new Thickness(10);
        }
        return AutoColumns(2, made);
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

    /// <summary>The list as boards, for a test: the mode, its board, and whether it is shown as playable (<see cref="IsAvailable"/>).</summary>
    internal IReadOnlyList<(GameMode Mode, Element Pick)> ModeButtons =>
        _paper is null ? _picks.Select(p => (p.Mode, (Element)p.Pick)).ToArray() : GameModes.All.Select(m => (m, _paper.Spots[$"Mode_{m.Id}"])).ToArray();

    internal bool IsAvailable(string id) => Available(GameModes.Find(id)!);

    internal ActionButton GoButton => _paper?.Buttons["ModesGo"] ?? _go;
    internal ActionButton? RestartButton => _paper?.Buttons.GetValueOrDefault("ModesRestartRun") ?? _restart;

    /// <summary>[new look] The boards of the page, and the places that can be clicked, by the ids of the WPF page.</summary>
    internal new IReadOnlyDictionary<string, ActionButton> Boards => _paper!.Buttons;
    internal new IReadOnlyDictionary<string, Action> Clicks => _paper!.Clicks;

    /// <summary>The words in the corner (the mode's name), its preview drawing id and the lines about it.</summary>
    internal string CornerTitle => _cornerTitle.Text;
    internal string PreviewId => GameModes.Find(_selected)!.Preview;
    /// <summary>The id of the drawing the corner really shows (the picture's own, set by Refresh); old look only, as the two below.</summary>
    internal string PictureId => _picture.Id;

    /// <summary>The element that draws the picture (for a test: it must lie inside its sheet).</summary>
    internal Element PictureBox => _picture;
    /// <summary>How much the plates are shrunk to fit their box (1 = not at all).</summary>
    internal double PlatesScale => ((ScaleBox)_platesFit).Scale;
    internal IReadOnlyList<string> AboutLines => _paper is not null ? GameModes.Find(_selected)!.About.Split('\n') : _about.Children.OfType<TextBlock>().Select(t => t.Text).ToArray();
    /// <summary>Why the picked mode cannot be started, in the corner; empty when it can.</summary>
    internal string Note => _note.Text;

    /// <summary>The names on the players side, in the order shown.</summary>
    internal IReadOnlyList<string> PlayerNames => _paper is not null ? _shown : _names;

    /// <summary>The plates of the players side, in the order shown.</summary>
    internal IReadOnlyList<Element> Plates => _paper is not null ? _shown.Select((_, i) => _paper.Spots[$"Player{i + 1}"]).ToArray() : _plates is Grid g ? g.Children.ToList() : Array.Empty<Element>();

    /// <summary>The chat of the page, or null alone.</summary>
    internal ChatView? LobbyChat => _lobby is null ? null : Chat;

    private Element Corner()
    {
        var dock = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_restart);
        buttons.Children.Add(_go);
        DockPanel.SetDock(buttons, Dock.Bottom);
        dock.Children.Add(buttons);
        DockPanel.SetDock(_note, Dock.Bottom);
        dock.Children.Add(_note);
        DockPanel.SetDock(_cornerTitle, Dock.Top);
        dock.Children.Add(_cornerTitle);
        var sheet = new StickerBorder
        {
            Child = new ScaleBox(Fit) { Child = _picture }, Background = Sketch.Sheet, BorderBrush = GlTheme.Brush(Sketch.ParchmentLine), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6), Margin = new Thickness(0, 2, 16, 8), VerticalAlignment = VerticalAlignment.Top,
        };
        DockPanel.SetDock(sheet, Dock.Left);
        dock.Children.Add(sheet);
        _about.VerticalAlignment = VerticalAlignment.Top;
        dock.Children.Add(new ScaleBox(Fit) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = _about });
        return dock;
    }

    // ---- what changes ----

    /// <summary>Shows the lobby as it stands now.</summary>
    public override void Refresh()
    {
        if (_paper is not null)
        {
            PageParts.Say(_note, WhyNot(GameModes.Find(_selected)!) ?? "");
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

        PageParts.Say(_cornerTitle, mode.TitleIn(InLobby));
        var people = _lobby is null ? new[] { _self! } : _lobby.State.People.Select(p => new ModesPerson(p.Name, p.School, p.Badge, p.IsHost, p.Id == _lobby.MyId)).ToArray();
        var me = people.FirstOrDefault(p => p.IsMe);
        _picture.Set(CardArt.For(mode.Preview, Palette.SchoolColour(me?.School ?? Palette.SchoolOrder[0])), mode.Preview);
        _about.Children.Clear();
        foreach (string line in mode.About.Split('\n'))
            _about.Children.Add(PageParts.Text(line, 17, Palette.Paper, 6));

        // A mode that cannot be started here says so in the corner; a guest's Go says whose it is in its tip.
        string? grey = Available(mode) ? null : InLobby ? mode.WhyNotInLobby : $"{mode.Title} is not ready to play yet.";
        bool waiting = mode.Id == GameModes.Roguelike && _runSaved;
        _go.Text = waiting ? "Continue run" : "Go";
        _restart.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        _go.SetReason(grey ?? (_lobby is not null && _host is null ? $"Only {people.First(p => p.IsHost).Name} picks what to play." : null));
        PageParts.Say(_note, grey ?? "");

        PageParts.Say(_playersHeading, _lobby is null ? "Players" : $"Players ({people.Length} of {Lobby.MaxPeople})");
        // Six rows at most: a full room of 16 stands in three columns, so the plates stay large enough to read in the corner. A room of up to 32 stands in four (eight rows).
        int columns = people.Length > 24 ? 4 : people.Length > 12 ? 3 : people.Length > 6 ? 2 : 1;
        double width = columns == 4 ? 212 : columns == 3 ? 224 : columns == 2 ? 268 : 300;
        _names.Clear();
        var cells = new List<Element>();
        for (int i = 0; i < people.Length; i++)
        {
            _names.Add(people[i].Name);
            cells.Add(Plate(people[i], i + 1, width, compact: columns == 4));
        }
        _plates = AutoColumns(columns, cells);
        ((ScaleBox)_platesFit).Child = _plates;
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>The plates in columns of the width of their widest plate, in reading order. (<see cref="StartScreen.Columns"/> has star columns, which ask for no width when the part
    /// is measured for a <see cref="ScaleBox"/>: all columns would lie on one another.)</summary>
    private static Grid AutoColumns(int columns, IReadOnlyList<Element> cells)
    {
        var grid = new Grid();
        for (int c = 0; c < columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        for (int r = 0; r < (cells.Count + columns - 1) / columns; r++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (int i = 0; i < cells.Count; i++)
        {
            Grid.SetRow(cells[i], i / columns);
            Grid.SetColumn(cells[i], i % columns);
            grid.Children.Add(cells[i]);
        }
        return grid;
    }

    /// <summary>One person: their school's mark, their name, the badge they wear under it, and "Host" at the end for the host.</summary>
    private static Element Plate(ModesPerson person, int number, double width, bool compact = false)
    {
        // A room of up to 32 stands in four columns, so the plate is a little smaller: a full 16-letter name still fits.
        var medal = SceneBackdrop.Medallion(person.School, compact ? 28 : 32);
        medal.Margin = new Thickness(0, 0, compact ? 6 : 9, 0);
        medal.VerticalAlignment = VerticalAlignment.Center;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        double nameSize = compact ? 15 : 17;
        var name = PageParts.Text(person.Name, nameSize, person.IsMe ? Sketch.Letters : Palette.Paper, bold: true);
        var nameRow = new DockPanel();                  // "Host" sits at the end of the name line only, so the badge under it keeps the whole width
        if (person.IsHost)
        {
            var host = PageParts.Text("Host", compact ? 12 : 14);
            host.VerticalAlignment = VerticalAlignment.Center;
            host.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(host, Dock.Right);
            nameRow.Children.Add(host);
        }
        nameRow.Children.Add(new Trimmed(name, person.Name, nameSize * PageParts.TextScale, true) { ToolTip = person.Name });
        words.Children.Add(nameRow);
        if (person.Badge is { } badge)
            words.Children.Add(new Trimmed(PageParts.Text(badge, 13, "#ffe7a6"), badge, 13 * PageParts.TextScale, false) { ToolTip = $"{person.Name} wears the badge {badge}." });
        var line = new DockPanel();
        var count = PageParts.Text($"{number}.", compact ? 13 : 15);
        count.Width = compact ? 24 : 28;
        count.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(count, Dock.Left);
        line.Children.Add(count);
        DockPanel.SetDock(medal, Dock.Left);
        line.Children.Add(medal);
        line.Children.Add(words);
        return new Border
        {
            Child = line, Width = width, MinHeight = 48, Padding = new Thickness(compact ? 4 : 5, 3, 4, 3), Margin = new Thickness(0, 1, 6, 1), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.4),
            BorderBrush = GlTheme.Brush(person.IsMe ? Sketch.Rim : "#3a6e6f"), Background = GlTheme.Brush("#2f6162"),
        };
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

    /// <summary>The list of boss fights over this page, alone (the Boss fights board of the old start screen): choosing one goes on to the boss page.</summary>
    internal void ShowBossList()
    {
        if (_list is not null) return;
        var list = new BossList(_pack, inLobby: false);
        Grid.SetRowSpan(list, Math.Max(1, Body.RowDefinitions.Count));
        list.Closed += CloseBossList;
        list.Chosen += (_, _) =>
        {
            CloseBossList();
            BossesChosen?.Invoke();
        };
        _list = list;
        Body.Children.Add(list);
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>The alone list of boss fights while it is open over the page, or null.</summary>
    internal BossList? AloneBossList => _list;

    /// <summary>Whether the alone list of boss fights is open over the page.</summary>
    internal bool BossListOpen => _list is not null;

    private void CloseBossList()
    {
        if (_list is null) return;
        Body.Children.Remove(_list);
        _list = null;
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>Tells the corner that a Go did not move the lobby, and why.</summary>
    internal void Refused(string why)
    {
        PageParts.Say(_note, why);
        if (_paper is not null) Lay();
    }

    /// <summary>The preview drawing of a mode: its picture (the 120 x 90 frame of the doodle file) fitted in the room the element has, as the WPF <c>CardPicture</c> does.</summary>
    private sealed class ModePicture : Element
    {
        private CardDrawing? _drawing;

        /// <summary>The id of the drawing shown (for tests).</summary>
        public string Id { get; private set; } = "";

        public ModePicture() => IsHitTestVisible = false;

        public void Set(CardDrawing drawing, string id)
        {
            _drawing = drawing;
            Id = id;
        }

        protected override Size MeasureOverride(Size availableSize) => Size.Empty;

        public override void OnRender(DrawingContext dc)
        {
            var b = RenderBounds;
            if (_drawing is null || b.Width <= 0 || b.Height <= 0) return;
            double s = Math.Min(b.Width / CardArt.FrameWidth, b.Height / CardArt.FrameHeight);
            dc.PushTransform(new Matrix2D((float)s, 0, 0, (float)s, (float)(b.X + (b.Width - s * CardArt.FrameWidth) / 2), (float)(b.Y + (b.Height - s * CardArt.FrameHeight) / 2)));
            _drawing.Draw(dc);
            dc.Pop();
        }
    }
}
