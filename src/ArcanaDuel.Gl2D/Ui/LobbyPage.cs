using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A page that shows a <see cref="Lobby"/>: the one for single duels or the one for tournaments. The Gl2D twin of the WPF <c>LobbyPage</c>, with the same surface: the head (leave, the
/// title, the host's addresses, the news, the chat board), the list of duels to watch, and the chat that opens over the page. It only shows the lobby and passes clicks on.
/// <para>Where the toolkit has no twin of what WPF uses: the page is a <see cref="ScreenPage"/> (Esc and the Menu board go to <see cref="ScreenPage.MenuWanted"/>, a page shown alone
/// runs <see cref="ScreenPage.Leave"/>, which says <see cref="Left"/>); the old look shows the host's address without the Copy board; there is no z-order, so the chat
/// panel is kept the last child of the page; there is no text trimming, so names that are too long are cut with dots by <see cref="Trimmed"/>.</para>
/// </summary>
public abstract class LobbyPage : ScreenPage
{
    private readonly ListPlaces _lists = new();          // where the lists of the paper stand
    private const int NewsLines = 3;
    private readonly StackPanel _news = new() { HorizontalAlignment = HorizontalAlignment.Right };

    public event Action? Left;
    /// <summary>The host's Back on a page of the lobby (0.8.4.2): everybody goes back to the modes page; alone, out to the modes page. A guest's Back is <see cref="Left"/> (leaving the lobby).</summary>
    public event Action? BackWanted;
    /// <summary>The decks of this school.</summary>
    public event Action<string>? DecksWanted;
    /// <summary>Every card, on the card page shown over the lobby (user, 2026-12-06): the lobby and its connection stay, and the player comes back to it.</summary>
    public event Action? CardsWanted;
    /// <summary>Sandbox Options over the lobby (0.8.4.1, item 3): the host edits them, a guest looks. The lobby and its connection stay.</summary>
    public event Action? RulesWanted;

    /// <summary>Esc where nobody listens to the Menu: leaves the lobby.</summary>
    protected override void Leave() => Left?.Invoke();

    /// <summary>The page lies in layers (<see cref="Layers"/>).</summary>
    protected virtual bool OnPaper => NewLook.On;

    /// <summary>The player asks to leave (the Leave board).</summary>
    protected void LeaveNow() => Left?.Invoke();

    /// <summary>The host's Back board (0.8.4.2).</summary>
    protected void Back() => BackWanted?.Invoke();

    /// <summary>The lines of news ("Ben joined."), for a page that shows them somewhere of its own.</summary>
    protected StackPanel NewsPanel => _news;

    protected void WantDecks(string school) => DecksWanted?.Invoke(school);

    protected void WantCards() => CardsWanted?.Invoke();

    protected void WantRules() => RulesWanted?.Invoke();

    /// <summary>The duels of the lobby that can be watched now, each with a board (user, 2026-12-05, item 12). Null when there are none.</summary>
    internal static Element? Watchable(Lobby lobby, LobbyState state, double width = 792)
    {
        if (state.Live is not { Count: > 0 } live || lobby.Me.InDuel) return null;
        var (panel, body) = PageParts.Panel("Duels to watch", width);
        foreach (var duel in live)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            if (duel.Over)      // item 10: a finished tournament duel shows "finished" and has no Watch board
            {
                var done = PageParts.Text("finished", 16, Palette.Line);
                done.Margin = new Thickness(12, 0, 0, 0);
                done.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(done, Dock.Right);
                row.Children.Add(done);
            }
            else
            {
                var watch = PageParts.Button("Watch", () => lobby.Watch(duel.Id));
                watch.Margin = new Thickness(12, 0, 0, 0);
                watch.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(watch, Dock.Right);
                row.Children.Add(watch);
            }
            var title = PageParts.Text(duel.Title, 16, Palette.Paper);
            row.Children.Add(new Trimmed(title, duel.Title, 16 * PageParts.TextScale, false) { VerticalAlignment = VerticalAlignment.Center });
            body.Children.Add(row);
        }
        return panel;
    }

    /// <summary>Shows the lobby as it stands now.</summary>
    public abstract void Refresh();

    /// <summary>Takes what is picked once more, with the decks the player uses now.</summary>
    public abstract void TakeDecks();

    // ---- the lobby chat (user, 2026-12-05): a board in the head opens it over the page ----

    private readonly ChatView _chat = new(ChatChannel.Lobby);
    private readonly StickerBorder _chatPanel = new();
    private ActionButton? _chatButton;

    internal ChatView Chat => _chat;
    internal bool ChatOpen => _chatPanel.Visibility == Visibility.Visible;
    internal ActionButton? ChatButton => _chatButton;
    internal Element ChatPanel => _chatPanel;

    /// <summary>Takes the chat lines that came; the window calls it often.</summary>
    public void SyncChat() => _chat.Sync();

    internal void ShowChat(bool open)
    {
        _chatPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _chat.Showing = open;
        if (OnPaper)
        {
            _chatLayer.Visibility = _chatPanel.Visibility;
            Again();
            return;
        }
        ChatButtonWords();
        OwnerHost?.InvalidateLayout();
    }

    private void ChatButtonWords()
    {
        if (_chatButton is null) return;
        string words = ChatOpen ? "Hide chat" : _chat.Unread > 0 ? $"Chat, {_chat.Unread} new" : "Chat";
        if (_chatButton.Text == words) return;
        _chatButton.Text = words;
        OwnerHost?.InvalidateLayout();
    }

    private void BuildChat(Lobby lobby)
    {
        SceneBackdrop.StylePanel(_chatPanel, HorizontalAlignment.Right);
        _chatPanel.VerticalAlignment = VerticalAlignment.Bottom;
        _chatPanel.Width = 340;
        _chatPanel.Height = 290;
        _chatPanel.Margin = new Thickness(0, 0, 12, 10);
        _chatPanel.Padding = new Thickness(10, 7, 8, 8);
        var dock = new DockPanel();
        var heading = PageParts.Text("Lobby chat", 16, Palette.Paper, 4, bold: true);
        DockPanel.SetDock(heading, Dock.Top);
        dock.Children.Add(heading);
        dock.Children.Add(_chat);
        _chatPanel.Child = dock;
        Grid.SetRow(_chatPanel, 1);
        Body.Children.Add(_chatPanel);
        _chat.Attach(lobby);
        _chat.UnreadChanged += ChatButtonWords;
        ShowChat(false);
    }

    // WPF lifts the panel over the page with a z-index. Here a later child is drawn above an earlier one, so the panel is kept the last of the page: whoever builds the page
    // adds its parts after the head, and the panel moves to the end before the page is laid out.
    protected override Size MeasureOverride(Size availableSize)
    {
        var all = Body.Children;
        // The list of boss fights (a dim sheet over everything) stays above the chat panel; the panel is kept last of the rest.
        int last = all.Count > 0 && all[all.Count - 1] is BossList ? all.Count - 2 : all.Count - 1;
        if (_chatPanel.Parent == Body && last >= 0 && !ReferenceEquals(all[last], _chatPanel))
        {
            Body.Children.Remove(_chatPanel);
            if (_bossList is not null && ReferenceEquals(_bossList.Parent, Body)) Body.Children.Insert(Body.Children.Count - 1, _chatPanel);
            else Body.Children.Add(_chatPanel);
        }
        return base.MeasureOverride(availableSize);
    }

    /// <param name="action">A board after the line ("Save replay"): its words, and what it does; it gives what to say then.</param>
    public void AddNews(string text, (string Words, Func<string> Act)? action = null)
    {
        if (OnPaper)
        {
            _said.Add(new LobbyNews(text, action?.Words, action?.Act, Again));
            if (_said.Count > NewsLines) _said.RemoveAt(0);
            Again();
            return;
        }
        if (action is { } a)
        {
            var line = new DockPanel { HorizontalAlignment = HorizontalAlignment.Right };          // the button keeps its place, and a long line wraps beside it
            var words = PageParts.Text(text, 16, Palette.Paper);
            words.VerticalAlignment = VerticalAlignment.Center;
            words.TextWrapping = TextWrapping.Wrap;
            var button = new ActionButton(a.Words) { Padding = new Thickness(9, 2, 9, 3), Margin = new Thickness(10, 0, 0, 0), FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            button.Click += () =>
            {
                button.Text = a.Act();
                button.IsEnabled = false;
                button.Opacity = 0.5;
                OwnerHost?.InvalidateLayout();
            };
            DockPanel.SetDock(button, Dock.Right);
            line.Children.Add(button);
            line.Children.Add(words);
            _news.Children.Add(line);
        }
        else
        {
            var words = PageParts.Text(text, 16, Palette.Paper);
            words.TextWrapping = TextWrapping.Wrap;
            _news.Children.Add(words);
        }
        while (_news.Children.Count > NewsLines) _news.Children.Remove(_news.Children[0]);
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>The lines of news shown now (for tests): the words of each.</summary>
    internal IReadOnlyList<string> News => OnPaper ? _said.Select(n => n.Text).ToArray() : _news.Children
        .Select(c => c is TextBlock t ? t.Text : c is DockPanel p ? string.Join(" ", p.Children.OfType<TextBlock>().Select(t => t.Text)) : "").ToArray();

    /// <summary>The Save-replay style boards of the news (for tests).</summary>
    internal IEnumerable<ActionButton> NewsActions => _news.Children.OfType<DockPanel>().SelectMany(p => p.Children.OfType<ActionButton>());

    // ---- the new look: the page lies in layers, so that a new state of the lobby never takes the box of the chat away while somebody types ----

    private readonly PaperLayer _behind = new(), _front = new(), _overPage = new(), _chatLayer = new() { Visibility = Visibility.Collapsed };
    private readonly List<LobbyNews> _said = new();
    private Action? _layAgain;
    private LobbyAddress? _address;

    /// <summary>[new look] The boards and the places to click of the page as it lies now, by the names the WPF page has.</summary>
    internal IReadOnlyDictionary<string, ActionButton> Boards { get; private set; } = new Dictionary<string, ActionButton>();
    internal IReadOnlyDictionary<string, Action> Clicks { get; private set; } = new Dictionary<string, Action>();
    internal IReadOnlyDictionary<string, Element> Spots { get; private set; } = new Dictionary<string, Element>();
    /// <summary>[new look] What is said on the page as it lies now, and the page itself.</summary>
    internal IReadOnlyList<string> SaidNow { get; private set; } = Array.Empty<string>();
    private protected Element LaidNow => _front;

    /// <summary>[new look] The layers of the page and what is on every page of a lobby.</summary>
    protected void Layers(Lobby lobby, Func<IReadOnlyList<LocalAddress>>? findAddresses)
    {
        foreach (var layer in new[] { _behind, _front, _overPage, _chatLayer }) Body.Children.Add(layer);
        if (lobby is HostLobby { IsAlone: false } host) FindAddress(host, findAddresses ?? LocalAddresses.All);
        if (lobby is HostLobby { IsAlone: true }) return;
        _chatLayer.Child = PaperView.Of(p => LobbyPages.Chat(p, _chat));
        _chat.Attach(lobby);
        _chat.UnreadChanged += Again;
        ShowChat(false);
    }

    private void FindAddress(HostLobby host, Func<IReadOnlyList<LocalAddress>> find)
    {
        var all = find();
        string port = host.Port == Lobby.DefaultPort ? "" : $":{host.Port}";
        var says = new Dictionary<string, string>();
        _address = new LobbyAddress(all.Where(a => a.IsHamachi).Select(a => a.Address + port).ToArray(), all.Where(a => !a.IsHamachi).Select(a => a.Address + port).Take(2).ToArray(),
            () => { FindAddress(host, find); Again(); },
            Clipboard.Works ? address => { says[address] = Clipboard.Put(address) ? "Copied" : "Try again"; Again(); } : null, address => says.GetValueOrDefault(address, "Copy"));
    }

    private protected LobbyTop TopOf(string title, Lobby lobby)
    {
        var host = lobby as HostLobby;
        return new LobbyTop(title, host is not null, host is not null ? Back : LeaveNow, WantCards, WantRules,
            host is { IsAlone: true } ? null : ChatOpen ? "Hide chat" : _chat.Unread > 0 ? $"Chat, {_chat.Unread} new" : "Chat", () => ShowChat(!ChatOpen),
            host is { IsAlone: false } && lobby.State.Step == LobbyStep.Bosses ? () => ShowBossList(host) : null, _address, _said) { ChatOpen = ChatOpen };
    }

    /// <summary>[new look] Draws the page again; <paramref name="over"/> lies over it.</summary>
    private protected void Lay(Action<Paper> fill, Action<Paper>? behind = null, Action<Paper>? over = null)
    {
        _layAgain = () =>
        {
            _behind.Child = behind is null ? null : PaperView.Of(behind);
            _front.Child = PaperView.Of(fill, out var made, _lists);
            _overPage.Child = null;
            var boards = new Dictionary<string, ActionButton>(made.Buttons);
            (Clicks, Spots, SaidNow) = (made.Clicks, made.Spots, made.Said);
            if (over is not null)
            {
                _overPage.Child = PaperView.Of(over, out var above);
                foreach (var (id, b) in above.Buttons) boards[id] = b;
            }
            Boards = boards;
            (LeaveButton, AllCardsButton, RulesButton, _chatButton) = (boards.GetValueOrDefault("Back") ?? boards["Leave"], boards["LobbyAllCards"], boards["LobbySandboxOptions"], boards.GetValueOrDefault("LobbyChat"));
            OwnerHost?.InvalidateLayout();
        };
        _layAgain();
    }

    private void Again() => _layAgain?.Invoke();

    /// <summary>Takes a part from the page it lay on, to lay it on the next one.</summary>
    internal static T Loose<T>(T part) where T : Element
    {
        if (part.Parent is Border on) on.Child = null;
        else if (part.Parent is Panel panel) panel.Children.Remove(part);
        return part;
    }

    /// <summary>The top of the page: leave and the title, the host's addresses, the news.</summary>
    protected Grid Head(string title, Lobby lobby, Func<IReadOnlyList<LocalAddress>>? findAddresses)
    {
        var host = lobby as HostLobby;
        var head = new Grid { Margin = new Thickness(20, 8, 20, 6), MinHeight = 76 };
        head.RowDefinitions.Add(new RowDefinition(GridLength.Auto));      // the toolkit's one implicit row is a star row, which asks for no height
        foreach (double share in new[] { 1.45, 1.05, 1.0 }) head.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(share)));
        // The host's Back takes everybody back to the modes page (0.8.4.2); a guest goes out as before. A tournament alone has a host too: its Back goes out to the modes page.
        LeaveButton = host is not null ? PageParts.Button("Back", Back) : PageParts.Button("Leave", LeaveNow);
        LeaveButton.VerticalAlignment = VerticalAlignment.Top;
        LeaveButton.Margin = new Thickness(0, 4, 10, 0);
        LeaveButton.FontSize = 16;
        LeaveButton.Padding = new Thickness(12, 6, 12, 7);
        DockPanel.SetDock(LeaveButton, Dock.Left);
        var words = new StackPanel();
        words.Children.Add(PageParts.Heading(title, 26, bottom: 2));
        if (host is { IsAlone: false } && lobby.State.Step == LobbyStep.Bosses) words.Children.Add(ChangeFight(host));
        var first = new DockPanel();
        first.Children.Add(LeaveButton);
        var menu = PageParts.MenuButton();
        menu.VerticalAlignment = VerticalAlignment.Top;
        menu.Margin = new Thickness(0, 4, 14, 0);
        menu.FontSize = 16;
        menu.Padding = new Thickness(12, 6, 12, 7);
        DockPanel.SetDock(menu, Dock.Left);
        first.Children.Add(menu);
        first.Children.Add(words);
        head.Children.Add(first);
        if (host is { IsAlone: false })
        {
            var addresses = new Addresses(host.Port, findAddresses ?? LocalAddresses.All);
            Grid.SetColumn(addresses, 1);
            head.Children.Add(addresses);
            Addressing = addresses;
        }
        var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        AllCardsButton = PageParts.Button("All cards", WantCards);
        AllCardsButton.HorizontalAlignment = HorizontalAlignment.Right;
        AllCardsButton.Margin = new Thickness(0, 4, 8, 4);
        AllCardsButton.FontSize = 16;
        AllCardsButton.Padding = new Thickness(12, 6, 12, 7);
        AllCardsButton.ToolTip = "Look at every card. You come back to the lobby.";
        buttons.Children.Add(AllCardsButton);
        RulesButton = PageParts.Button("Sandbox Options", WantRules);
        RulesButton.HorizontalAlignment = HorizontalAlignment.Right;
        RulesButton.Margin = new Thickness(0, 4, 8, 4);
        RulesButton.FontSize = 16;
        RulesButton.Padding = new Thickness(12, 6, 12, 7);
        RulesButton.ToolTip = host is not null ? "The time to choose, Fast PvP and the wizard stats of this lobby's duels. You come back to the lobby."
            : "Look at the rules the host chose. You come back to the lobby.";
        buttons.Children.Add(RulesButton);
        right.Children.Add(buttons);
        if (host is not { IsAlone: true })
        {
            _chatButton = PageParts.Button("Chat", () => ShowChat(!ChatOpen));
            _chatButton.HorizontalAlignment = HorizontalAlignment.Right;
            _chatButton.Margin = new Thickness(0, 4, 0, 4);
            _chatButton.FontSize = 16;
            _chatButton.Padding = new Thickness(12, 6, 12, 7);
            _chatButton.ToolTip = "Talk with everybody in the lobby.";
            buttons.Children.Add(_chatButton);
            BuildChat(lobby);
        }
        right.Children.Add(_news);
        Grid.SetColumn(right, 2);
        head.Children.Add(right);
        return head;
    }

    /// <summary>The Leave board of the head.</summary>
    internal ActionButton LeaveButton { get; private set; } = null!;

    /// <summary>The All cards board of the head.</summary>
    internal ActionButton AllCardsButton { get; private set; } = null!;

    /// <summary>The Sandbox Options board of the head (the host edits, a guest looks).</summary>
    internal ActionButton RulesButton { get; private set; } = null!;

    /// <summary>The host's addresses of the head, or null (a guest, or a tournament alone).</summary>
    internal Element? Addressing { get; private protected set; }

    /// <summary>The words of the host's addresses, line by line (for tests).</summary>
    internal IReadOnlyList<string> AddressWords => Addressing is Addresses a ? a.Words : Array.Empty<string>();

    // ---- the boss list: the Bosses page of the lobby (0.8.4.2; before, the host's tab opened it) ----

    private BossList? _bossList;

    /// <summary>The list of boss fights while it is open over the page, or null.</summary>
    internal BossList? OpenBossList => _bossList;

    /// <summary>The host's board on the Bosses page that opens the list again, to choose another fight or the other mode.</summary>
    private PickButton ChangeFight(HostLobby host)
    {
        var pick = new PickButton("Change fight", 60, "Pick another boss fight, or Standard or Challenge.") { Padding = new Thickness(8, 3, 8, 4) };
        pick.Tapped += () => ShowBossList(host);
        ChangeFightButton = pick;
        return pick;
    }

    /// <summary>The host's Change fight board on the Bosses page (null elsewhere).</summary>
    internal Element? ChangeFightButton { get => NewLook.On ? Boards.GetValueOrDefault("ChangeBossFight") : _changeFight; private set => _changeFight = value; }
    private Element? _changeFight;

    /// <summary>The list of boss fights over the page. A fight picked there (with Standard or Challenge) makes the lobby that boss fight. Closed while no fight is chosen yet,
    /// it is the host's Back (everybody returns to the modes page). More than four people cannot fight the bosses together: the list then says so and chooses nothing
    /// (<see cref="HostLobby.SetBoss"/> would refuse without a word).</summary>
    internal void ShowBossList(HostLobby host)
    {
        if (_bossList is not null) return;
        var list = new BossList(host.Cards, inLobby: true, host.State.Boss ?? BossMode.Standard);
        Grid.SetRowSpan(list, Math.Max(1, Body.RowDefinitions.Count));
        list.Closed += () =>
        {
            CloseBossList();
            if (host.State.Boss is null) Back();
        };
        list.Chosen += (_, mode) =>
        {
            CloseBossList();
            host.SetBoss(mode);
        };
        _bossList = list;
        Body.Children.Add(list);
        TellBossList(host.State);
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>Says in the open list why no fight can be chosen (too many people), or lets it be chosen.</summary>
    protected void TellBossList(LobbyState state) =>
        _bossList?.Block(state.People.Count > BossFights.Wizards
            ? $"A boss fight has room for {BossFights.Wizards} wizards and {state.People.Count} people are in this lobby. Ask some to leave, or go back and pick another way to play."
            : null);

    private void CloseBossList()
    {
        if (_bossList is null) return;
        Body.Children.Remove(_bossList);
        _bossList = null;
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>The addresses the others join with. Only shown, with no Copy board (the new look has one).</summary>
    protected sealed class Addresses : Border
    {
        private readonly int _port;
        private readonly Func<IReadOnlyList<LocalAddress>> _find;
        private readonly StackPanel _lines = new();

        public Addresses(int port, Func<IReadOnlyList<LocalAddress>> find)
        {
            (_port, _find) = (port, find);
            Child = _lines;
            Show();
        }

        /// <summary>The words shown, line by line.</summary>
        public IReadOnlyList<string> Words => _lines.Children
            .Select(c => c is TextBlock t ? t.Text : c is StackPanel p ? string.Join(" ", p.Children.OfType<TextBlock>().Select(t => t.Text)) : "").ToArray();

        private void Show()
        {
            _lines.Children.Clear();
            var all = _find();
            string port = _port == Lobby.DefaultPort ? "" : $":{_port}";
            var hamachi = all.Where(a => a.IsHamachi).ToArray();
            if (hamachi.Length > 0)
            {
                _lines.Children.Add(PageParts.Text("Others join with this address:", 15));
                foreach (var a in hamachi) _lines.Children.Add(AddressLine(a.Address + port, "Hamachi"));
            }
            else
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                var none = PageParts.Text("Hamachi is not on at this computer.", 16, PageParts.Bad);
                none.VerticalAlignment = VerticalAlignment.Center;
                line.Children.Add(none);
                var again = new ActionButton("Look again") { Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                again.Click += () => { Show(); OwnerHost?.InvalidateLayout(); };
                line.Children.Add(again);
                _lines.Children.Add(line);
            }
            var others = all.Where(a => !a.IsHamachi).Select(a => a.Address + port).Take(2).ToArray();
            if (others.Length > 0) _lines.Children.Add(PageParts.Text($"In your own home network: {string.Join(" or ", others)}", 14));
        }

        private static Element AddressLine(string address, string what)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            var a = PageParts.Text(address, 22, Sketch.Letters, bold: true);
            a.Margin = new Thickness(0, 0, 12, 0);
            line.Children.Add(a);
            var w = PageParts.Text(what, 14);
            w.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(w);
            return line;
        }
    }

    /// <summary>The control strip along the bottom: a line across its top (the toolkit's border draws all four sides or none).</summary>
    internal sealed class Strip : Border
    {
        public Strip()
        {
            Background = GlTheme.FeltDeep;
            BorderThickness = new Thickness(0, 1.5, 0, 0);
        }

        public override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(GlTheme.Brush("#3a6e6f"), null, new Rect(RenderBounds.X, RenderBounds.Y, RenderBounds.Width, 1.5));
        }
    }

    /// <summary>The strip with its words at the size the window gives them: up to 1.3 times at 1920 wide (WPF <c>SceneBackdrop.ScaleWithWindow</c>).</summary>
    internal static Strip BarOf(Element content, Thickness padding)
    {
        var bar = new Strip { Padding = padding };
        bar.Child = new ScaleBox((nat, room) => Math.Min(Math.Clamp((room.Width + padding.Horizontal) / 1280.0, 1.0, 1.3), room.Width / nat.Width)) { Child = content };      // a row that is wider than the window (the host's, with words beside the board) shrinks it
        return bar;
    }

    /// <summary>One line of words that is cut with dots where it would run past its room (WPF <c>TextTrimming.CharacterEllipsis</c>; the toolkit's text has none).</summary>
    internal sealed class Trimmed : Element
    {
        private static UiFonts? fallback;
        private readonly TextBlock _view;
        private readonly string _full;
        private readonly double _size;
        private readonly bool _bold;

        public Trimmed(TextBlock view, string full, double size, bool bold)
        {
            (_view, _full, _size, _bold) = (view, full, size, bold);
            view.Text = full;
            view.TextWrapping = TextWrapping.NoWrap;
            AddChild(view);
        }

        /// <summary>The words as they are shown now.</summary>
        public string Shown { get; private set; } = "";

        protected override Size MeasureOverride(Size available)
        {
            Shown = !double.IsInfinity(available.Width) && Measured(_full) > available.Width ? Cut(available.Width) : _full;
            _view.Text = Shown;
            _view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return _view.DesiredSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _view.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, finalSize.Width, finalSize.Height));
            return finalSize;
        }

        private double Measured(string s)
        {
            var fonts = OwnerHost?.Fonts ?? (fallback ??= UiFonts.Lato());
            return fonts.Atlas(_bold, _size).Measure(s, kern: true).Width;
        }

        /// <summary>The longest start of the words that fits with the dots after it.</summary>
        private string Cut(double room)
        {
            int low = 0, high = _full.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (Measured(_full[..mid].TrimEnd() + "…") <= room) low = mid; else high = mid - 1;
            }
            return _full[..low].TrimEnd() + "…";
        }
    }
}
