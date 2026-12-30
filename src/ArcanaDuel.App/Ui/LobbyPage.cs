using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Ui;

/// <summary>A page that shows a <see cref="Lobby"/>: the one for single duels or the one for tournaments.</summary>
internal abstract class LobbyPage : Grid
{
    private readonly ListPlaces _lists = new();          // where the lists of the paper stand
    private const int NewsLines = 3;
    private readonly StackPanel _news = new() { HorizontalAlignment = HorizontalAlignment.Right };

    public event Action? Left;
    /// <summary>The host's Back on a page of the lobby (0.8.4.2): everybody goes back to the modes page; alone, out to the modes page. A guest's
    /// Back is <see cref="Left"/> (leaving the lobby).</summary>
    public event Action? BackWanted;
    /// <summary>The decks of this school.</summary>
    public event Action<string>? DecksWanted;
    /// <summary>Every card, on the card page shown over the lobby (user, 2026-12-06): the lobby and its connection stay, and the player comes back to it.</summary>
    public event Action? CardsWanted;
    /// <summary>Sandbox Options over the lobby (0.8.4.1, item 3): the host edits them, a guest looks. The lobby and its connection stay.</summary>
    public event Action? RulesWanted;

    protected void Leave() => Left?.Invoke();
    protected void Back() => BackWanted?.Invoke();
    /// <summary>The lines of news ("Ben joined."), for a page that shows them somewhere of its own.</summary>
    protected StackPanel NewsPanel => _news;
    protected void WantDecks(string school) => DecksWanted?.Invoke(school);
    protected void WantCards() => CardsWanted?.Invoke();
    protected void WantRules() => RulesWanted?.Invoke();

    /// <summary>The duels of the lobby that can be watched now, each with a button (user, 2026-12-05, item 12). Null when there are none.</summary>
    internal static FrameworkElement? Watchable(Lobby lobby, LobbyState state, double width = 792)
    {
        if (state.Live is not { Count: > 0 } live || lobby.Me.InDuel) return null;
        var (panel, body) = PageParts.Panel("Duels to watch", width);
        foreach (var duel in live)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            if (duel.Over)   // item 10: a finished tournament duel shows "finished" and has no Watch button
            {
                var done = PageParts.Text("finished", 16, Palette.Line).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(12, 0, 0, 0); });
                AutomationProperties.SetAutomationId(done, $"Finished{duel.Id}");
                DockPanel.SetDock(done, Dock.Right);
                row.Children.Add(done);
            }
            else
            {
                var watch = PageParts.Button("Watch", $"Watch{duel.Id}", () => lobby.Watch(duel.Id));
                watch.Margin = new Thickness(12, 0, 0, 0);
                DockPanel.SetDock(watch, Dock.Right);
                row.Children.Add(watch);
            }
            row.Children.Add(PageParts.Text(duel.Title, 16, Palette.Paper).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis; }));
            body.Children.Add(row);
        }
        return panel;
    }

    /// <summary>Shows the lobby as it stands now.</summary>
    public abstract void Refresh();

    /// <summary>Takes what is picked once more, with the decks the player uses now.</summary>
    public abstract void TakeDecks();

    // ---- the lobby chat (user, 2026-12-05): a button in the head opens it over the page ----

    private readonly ChatView _chat = new(ChatChannel.Lobby);
    private readonly Border _chatPanel = new StickerBorder();
    private ActionButton? _chatButton;

    internal ChatView Chat => _chat;
    internal bool ChatOpen => _chatPanel.Visibility == Visibility.Visible;

    /// <summary>Takes the chat lines that came; the window calls it often.</summary>
    public void SyncChat() => _chat.Sync();

    internal void ShowChat(bool open)
    {
        _chatPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        _chat.Showing = open;
        if (NewLook.On)
        {
            _chatLayer.Visibility = _chatPanel.Visibility;
            Again();
            return;
        }
        ChatButtonWords();
    }

    private void ChatButtonWords()
    {
        if (_chatButton is not null)
            _chatButton.Content = ChatOpen ? "Hide chat" : _chat.Unread > 0 ? $"Chat, {_chat.Unread} new" : "Chat";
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
        SetRow(_chatPanel, 1);
        Panel.SetZIndex(_chatPanel, 10);
        Children.Add(_chatPanel);
        _chat.Attach(lobby);
        _chat.UnreadChanged += ChatButtonWords;
        ShowChat(false);
    }

    /// <param name="action">A button after the line ("Save replay"): its words, and what it does; it gives what to say then.</param>
    public void AddNews(string text, (string Words, Func<string> Act)? action = null)
    {
        if (NewLook.On)
        {
            _said.Add(new LobbyNews(text, action?.Words, action?.Act, Again));
            if (_said.Count > NewsLines) _said.RemoveAt(0);
            Again();
            return;
        }
        if (action is { } a)
        {
            var line = new DockPanel { HorizontalAlignment = HorizontalAlignment.Right };          // the button keeps its place, and a long line wraps beside it
            var button = new ActionButton(a.Words) { Padding = new Thickness(9, 2, 9, 3), Margin = new Thickness(10, 0, 0, 0), FontSize = 14 };
            button.Click += (_, _) => { button.Content = a.Act(); button.IsEnabled = false; };
            AutomationProperties.SetAutomationId(button, "NewsAction");
            DockPanel.SetDock(button, Dock.Right);
            button.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(button);
            line.Children.Add(PageParts.Text(text, 16, Palette.Paper).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.Wrap; }));
            _news.Children.Add(line);
        }
        else _news.Children.Add(PageParts.Text(text, 16, Palette.Paper).With(t => t.TextWrapping = TextWrapping.Wrap));
        while (_news.Children.Count > NewsLines) _news.Children.RemoveAt(0);
    }

    // ---- the new look: the page lies in layers, so that a new state of the lobby never takes the box of the chat away while somebody types ----

    private readonly ContentControl _behind = new() { Focusable = false }, _front = new() { Focusable = false }, _overPage = new() { Focusable = false }, _chatLayer = new() { Focusable = false, Visibility = Visibility.Collapsed };
    private readonly List<LobbyNews> _said = new();
    private Action? _layAgain;
    private LobbyAddress? _address;

    /// <summary>[new look] The layers of the page and what is on every page of a lobby.</summary>
    protected void Layers(Lobby lobby, Func<IReadOnlyList<LocalAddress>>? findAddresses)
    {
        foreach (var layer in new[] { _behind, _front, _overPage, _chatLayer }) Children.Add(layer);
        if (lobby is HostLobby { IsAlone: false } host) FindAddress(host, findAddresses ?? LocalAddresses.All);
        if (lobby is HostLobby { IsAlone: true }) return;
        _chatLayer.Content = PaperView.Of(p => LobbyPages.Chat(p, _chat));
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
            address =>
            {
                try { Clipboard.SetText(address); says[address] = "Copied"; }
                catch (ExternalException) { says[address] = "Try again"; }       // another program holds the clipboard
                Again();
            }, address => says.GetValueOrDefault(address, "Copy"));
    }

    protected LobbyTop TopOf(string title, Lobby lobby)
    {
        var host = lobby as HostLobby;
        return new LobbyTop(title, host is not null, host is not null ? Back : Leave, WantCards, WantRules,
            host is { IsAlone: true } ? null : ChatOpen ? "Hide chat" : _chat.Unread > 0 ? $"Chat, {_chat.Unread} new" : "Chat", () => ShowChat(!ChatOpen),
            host is { IsAlone: false } && lobby.State.Step == LobbyStep.Bosses ? () => ShowBossList(host) : null, _address, _said) { ChatOpen = ChatOpen };
    }

    /// <summary>[new look] Draws the page again; <paramref name="over"/> lies over it.</summary>
    /// <param name="enter">The button that Enter presses.</param>
    protected void Lay(Action<Paper> fill, Action<Paper>? behind = null, Action<Paper>? over = null, string? enter = null)
    {
        _layAgain = () =>
        {
            bool keys = _front.IsKeyboardFocusWithin;
            _behind.Content = behind is null ? null : PaperView.Of(behind);
            _front.Content = PaperView.Of(fill, _lists);
            _overPage.Content = over is null ? null : PaperView.Of(over);
            if (keys) Focus();          // the button that was pressed is gone: Esc still has to be heard
            if (enter is not null && ((Viewbox)_front.Content).Child is Canvas on && on.Children.OfType<ActionButton>().FirstOrDefault(b => AutomationProperties.GetAutomationId(b) == enter) is { } go) go.IsDefault = true;
        };
        _layAgain();
    }

    private void Again() => _layAgain?.Invoke();

    /// <summary>Takes a part from the page it lay on, to lay it on the next one.</summary>
    internal static T Loose<T>(T part) where T : FrameworkElement
    {
        (part.Parent as Panel)?.Children.Remove(part);
        return part;
    }

    /// <summary>The top of the page: leave and the title, the host's addresses, the news.</summary>
    protected Grid Head(string title, Lobby lobby, Func<IReadOnlyList<LocalAddress>>? findAddresses)
    {
        var host = lobby as HostLobby;
        var head = new Grid { Margin = new Thickness(20, 8, 20, 6), MinHeight = 76 };
        foreach (double share in new[] { 1.45, 1.05, 1.0 }) head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });      // the first holds Leave, Menu and the three tabs
        // The host's Back takes everybody back to the modes page (0.8.4.2); a guest, or the host of a tournament alone, goes out as before.
        var leave = host is not null ? PageParts.Button("Back", "Back", Back) : PageParts.Button("Leave", "Leave", Leave);
        leave.VerticalAlignment = VerticalAlignment.Top;
        leave.Margin = new Thickness(0, 4, 10, 0);
        leave.FontSize = 16;
        leave.Padding = new Thickness(12, 6, 12, 7);
        DockPanel.SetDock(leave, Dock.Left);
        var words = new StackPanel();
        words.Children.Add(PageParts.Text(title, 26, Palette.Paper, 2, bold: true));
        if (host is { IsAlone: false } && lobby.State.Step == LobbyStep.Bosses) words.Children.Add(ChangeFight(host));
        var first = new DockPanel();
        first.Children.Add(leave);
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
            SetColumn(addresses, 1);
            head.Children.Add(addresses);
        }
        var right = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cards = PageParts.Button("All cards", "LobbyAllCards", WantCards);
        cards.HorizontalAlignment = HorizontalAlignment.Right;
        cards.Margin = new Thickness(0, 4, 8, 4);
        cards.FontSize = 16;
        cards.Padding = new Thickness(12, 6, 12, 7);
        cards.ToolTip = "Look at every card. You come back to the lobby.";
        buttons.Children.Add(cards);
        var rules = PageParts.Button("Sandbox Options", "LobbySandboxOptions", WantRules);
        rules.HorizontalAlignment = HorizontalAlignment.Right;
        rules.Margin = new Thickness(0, 4, 8, 4);
        rules.FontSize = 16;
        rules.Padding = new Thickness(12, 6, 12, 7);
        rules.ToolTip = host is not null ? "The time to choose, Fast PvP and the wizard stats of this lobby's duels. You come back to the lobby."
            : "Look at the rules the host chose. You come back to the lobby.";
        buttons.Children.Add(rules);
        right.Children.Add(buttons);
        if (host is not { IsAlone: true })
        {
            _chatButton = PageParts.Button("Chat", "LobbyChat", () => ShowChat(!ChatOpen));
            _chatButton.HorizontalAlignment = HorizontalAlignment.Right;
            _chatButton.Margin = new Thickness(0, 4, 0, 4);
            _chatButton.FontSize = 16;
            _chatButton.Padding = new Thickness(12, 6, 12, 7);
            _chatButton.ToolTip = "Talk with everybody in the lobby.";
            buttons.Children.Add(_chatButton);
            BuildChat(lobby);
        }
        right.Children.Add(_news);
        SetColumn(right, 2);
        head.Children.Add(right);
        return head;
    }

    // ---- the boss list: the Bosses page of the lobby (0.8.4.2; before, the host's tab opened it) ----

    private BossList? _bossList;

    /// <summary>The list of boss fights while it is open over the page, or null.</summary>
    internal BossList? OpenBossList => _bossList;

    /// <summary>The host's button on the Bosses page that opens the list again, to choose another fight or the other mode.</summary>
    private StartScreen.PickButton ChangeFight(HostLobby host)
    {
        var pick = new StartScreen.PickButton("Change fight", 60, "Pick another boss fight, or Standard or Challenge.") { Padding = new Thickness(8, 3, 8, 4) };
        pick.Tapped += () => ShowBossList(host);
        AutomationProperties.SetAutomationId(pick, "ChangeBossFight");
        return pick;
    }

    /// <summary>The list of boss fights over the page. A fight picked there (with Standard or Challenge) makes the lobby that boss fight. Closed
    /// while no fight is chosen yet, it is the host's Back (everybody returns to the modes page). More than four people cannot fight the bosses
    /// together: the list then says so and chooses nothing (<see cref="HostLobby.SetBoss"/> would refuse without a word).</summary>
    internal void ShowBossList(HostLobby host)
    {
        if (_bossList is not null) return;
        var list = new BossList(host.Cards, inLobby: true, host.State.Boss ?? BossMode.Standard);
        SetRowSpan(list, Math.Max(1, RowDefinitions.Count));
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
        Children.Add(list);
        TellBossList(host.State);
    }

    /// <summary>Says in the open list why no fight can be chosen (too many people), or lets it be chosen.</summary>
    protected void TellBossList(LobbyState state) =>
        _bossList?.Block(state.People.Count > BossFights.Wizards
            ? $"A boss fight has room for {BossFights.Wizards} wizards and {state.People.Count} people are in this lobby. Ask some to leave, or go back and pick another way to play."
            : null);

    private void CloseBossList()
    {
        if (_bossList is null) return;
        Children.Remove(_bossList);
        _bossList = null;
    }

    /// <summary>The addresses the others join with.</summary>
    protected sealed class Addresses : StackPanel
    {
        private readonly int _port;
        private readonly Func<IReadOnlyList<LocalAddress>> _find;

        public Addresses(int port, Func<IReadOnlyList<LocalAddress>> find)
        {
            (_port, _find) = (port, find);
            Show();
        }

        private void Show()
        {
            Children.Clear();
            var all = _find();
            string port = _port == Lobby.DefaultPort ? "" : $":{_port}";
            var hamachi = all.Where(a => a.IsHamachi).ToArray();
            if (hamachi.Length > 0)
            {
                Children.Add(PageParts.Text("Others join with this address:", 15));
                foreach (var a in hamachi) Children.Add(AddressLine(a.Address + port, "Hamachi"));
            }
            else
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                line.Children.Add(PageParts.Text("Hamachi is not on at this computer.", 16, PageParts.Bad));
                var again = new ActionButton("Look again") { Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(10, 0, 0, 0) };
                again.Click += (_, _) => Show();
                line.Children.Add(again);
                Children.Add(line);
            }
            var others = all.Where(a => !a.IsHamachi).Select(a => a.Address + port).Take(2).ToArray();
            if (others.Length > 0) Children.Add(PageParts.Text($"In your own home network: {string.Join(" or ", others)}", 14));
        }

        private static UIElement AddressLine(string address, string what)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(PageParts.Text(address, 22, Sketch.Letters, bold: true));
            var copy = new ActionButton("Copy") { Padding = new Thickness(10, 2, 10, 3), Margin = new Thickness(12, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            copy.Click += (_, _) =>
            {
                try { Clipboard.SetText(address); copy.Content = "Copied"; }
                catch (ExternalException) { copy.Content = "Try again"; }       // another program holds the clipboard
            };
            line.Children.Add(copy);
            var w = PageParts.Text(what, 14);
            w.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(w);
            return line;
        }
    }
}
