using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Ui;

/// <summary>The running log beside the circle: every line kept, newest in view, scrollable back. Each part is coloured by
/// its role, but the role also reads from the words (names, "takes", bold emphasis), never colour alone.</summary>
internal sealed class LogPanel : Border
{
    private readonly StackPanel _lines = new();
    private readonly ScrollViewer _scroller;
    private readonly DockPanel _dock = new() { LastChildFill = true };
    private readonly TextBlock _header = Theme.Label("Duel log", 14, Theme.Heading, Palette.Gold, bold: true);
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
    private readonly List<(StartScreen.PickButton Tab, string Name, UIElement Body, ChatView? Chat)> _pages = new();
    private UIElement _body;
    private bool _shown = true;

    /// <summary>The chats of an online duel; null offline.</summary>
    internal ChatView? TeamChat { get; private set; }
    internal ChatView? LobbyChat { get; private set; }

    /// <summary>Lines of chat not seen yet, for the button that shows the log.</summary>
    public int Unread => (TeamChat?.Unread ?? 0) + (LobbyChat?.Unread ?? 0);
    public event Action? UnreadChanged;

    public LogPanel()
    {
        Background = Theme.Brush("#19403f");
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(10, 8, 6, 8);
        _scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _lines,
        };
        _header.Margin = new Thickness(0, 0, 0, 6);
        if (NewLook.On) _header.FontSize = 20;
        DockPanel.SetDock(_header, Dock.Top);
        DockPanel.SetDock(_tabs, Dock.Top);
        _body = _scroller;
        _dock.Children.Add(_header);
        _dock.Children.Add(_scroller);
        Child = _dock;
    }

    /// <summary>An online duel: tabs for the duel log, the team chat and the lobby chat (user, 2026-12-05). Null: the log alone.</summary>
    public void AttachChat(Lobby? lobby)
    {
        _dock.Children.Clear();
        _pages.Clear();
        _tabs.Children.Clear();
        TeamChat = LobbyChat = null;
        if (lobby is null)
        {
            _dock.Children.Add(_header);
            _dock.Children.Add(_body = _scroller);
            return;
        }
        TeamChat = new ChatView(ChatChannel.Team);
        LobbyChat = new ChatView(ChatChannel.Lobby);
        AddPage("Log", _scroller, null);
        AddPage("Team", TeamChat, TeamChat);
        AddPage("Lobby", LobbyChat, LobbyChat);
        TeamChat.Attach(lobby);
        LobbyChat.Attach(lobby);
        _dock.Children.Add(_tabs);
        _dock.Children.Add(_body = _scroller);
        ShowPage("Log");
    }

    private void AddPage(string name, UIElement body, ChatView? chat)
    {
        var tab = new StartScreen.PickButton(name, 0, null) { Padding = new Thickness(8, 3, 8, 4), Margin = new Thickness(0, 0, 4, 0) };
        tab.Tapped += () => ShowPage(name);
        AutomationProperties.SetAutomationId(tab, $"Tab{name}");
        if (chat is not null) chat.UnreadChanged += () => { tab.Text = chat.Unread > 0 ? $"{name} {chat.Unread}" : name; UnreadChanged?.Invoke(); };
        _tabs.Children.Add(tab);
        _pages.Add((tab, name, body, chat));
    }

    /// <summary>Shows the log or a chat.</summary>
    internal void ShowPage(string name)
    {
        foreach (var (tab, n, body, chat) in _pages)
        {
            tab.On = n == name;
            if (chat is not null) chat.Showing = n == name && _shown;
            if (n != name) continue;
            _dock.Children.Remove(_body);
            _dock.Children.Add(_body = body);
        }
    }

    internal string? PageShown => _pages.FirstOrDefault(p => p.Tab.On).Name;

    /// <summary>Takes the chat lines that came; call often.</summary>
    public void SyncChat()
    {
        TeamChat?.Sync();
        LobbyChat?.Sync();
    }

    /// <summary>The panel was hidden or shown: a chat on screen has nothing unread.</summary>
    public void Shown(bool shown)
    {
        _shown = shown;
        foreach (var (tab, _, _, chat) in _pages)
            if (chat is not null) chat.Showing = shown && tab.On;
    }

    /// <summary>The level the cards in the log are shown for.</summary>
    public int Level { get; set; } = WizardLevels.Default;

    public void Append(IReadOnlyList<LogLine> lines)
    {
        foreach (var line in lines) _lines.Children.Add(Render(line, Level));
        _scroller.ScrollToEnd();
    }

    public void Clear() => _lines.Children.Clear();

    internal static TextBlock Render(LogLine line, int level = WizardLevels.Default)
    {
        var tb = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, FontFamily = Theme.Body, FontSize = 13,
            Margin = new Thickness(0, 0, 0, 3), LineHeight = 17,
        };
        // Lining figures: "418" and "110" stand level with the capitals, not old-style (app2d-spec section 3).
        Typography.SetNumeralStyle(tb, FontNumeralStyle.Lining);
        TextOptions.SetTextFormattingMode(tb, TextFormattingMode.Ideal);
        foreach (var part in line.Parts)
        {
            var run = new Dash(part.Text) { Foreground = Theme.Brush(Colour(part.Role)) };
            if (part.Role is LogRole.Emphasis or LogRole.PlayerName or LogRole.EnemyName or LogRole.Spell)
                run.FontWeight = FontWeights.Bold;
            if (part.Role == LogRole.Spell && part.Card is { } spell)
            {
                // The spell name stands out, and its card shows when the mouse rests on it (user, 2026-12-05, item 6).
                run.Background = Theme.Brush(NewLook.On ? PageLook.SpellGround : "#3d3417");
                if (NewLook.On) run.Foreground = Theme.Brush(PageLook.SpellInk);
                run.Cursor = System.Windows.Input.Cursors.Help;
                CardTip(run, spell, level);
            }
            tb.Inlines.Add(run);
        }
        return tb;
    }

    /// <summary>Shows the whole card of <paramref name="spell"/> while the mouse rests on <paramref name="on"/>; it is only made when needed.</summary>
    internal static void CardTip(FrameworkContentElement on, Core.Spell spell, int level)
    {
        var tip = new ToolTip { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), HasDropShadow = false };
        on.ToolTip = tip;
        ToolTipService.SetInitialShowDelay(on, 200);
        ToolTipService.SetShowDuration(on, int.MaxValue);
        ToolTipService.SetPlacement(on, System.Windows.Controls.Primitives.PlacementMode.Left);
        on.ToolTipOpening += (_, _) =>
        {
            if (tip.Content is not null) return;
            var card = new CardControl();
            card.Update(DisplayModels.Face(new CardView(0, spell, false, true), level), selected: false);
            tip.Content = card;
        };
    }

    private static string Colour(LogRole role) => role switch
    {
        LogRole.Spell => "#ffd86b",
        LogRole.PlayerName => "#8fe0c2",
        LogRole.EnemyName => "#f0a98f",
        LogRole.Damage => "#f0906f",
        LogRole.Heal => "#8fd79a",
        LogRole.School => "#f2cf63",
        LogRole.Emphasis => "#ffffff",
        _ => "#d7e2da",
    };
}
