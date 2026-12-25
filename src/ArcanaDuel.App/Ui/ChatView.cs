using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Sound;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Ui;

/// <summary>One chat of a lobby (user, 2026-12-05): the lines that may be read here, a box to write in and Send. The team chat shows the
/// duel that is fought or watched now. Somebody who watches reads it but writes only in the lobby chat. The lobby decides who reads what;
/// this only shows it. Nothing here is part of a duel.</summary>
internal sealed class ChatView : DockPanel
{
    private const int Kept = 300;
    private readonly ChatChannel _channel;
    private readonly StackPanel _lines = new();
    private readonly ScrollViewer _scroller;
    private readonly TextBox _box = new();
    private readonly ActionButton _send = new("Send");
    private readonly TextBlock _note = Theme.Label("", 12, Theme.Body, "#b9cbc4");
    private Lobby? _lobby;
    private int _heard;
    private bool _showing = true;

    /// <summary>The number of lines that came while it was not shown.</summary>
    public int Unread { get; private set; }
    public event Action? UnreadChanged;

    public ChatView(ChatChannel channel)
    {
        _channel = channel;
        LastChildFill = true;
        _box.MaxLength = Lobby.ChatLength;
        _box.FontFamily = Theme.Body;
        _box.FontSize = 13;
        _box.Padding = new Thickness(4, 3, 4, 3);
        _box.Background = Theme.Brush("#0f2e2e");
        _box.Foreground = Theme.Brush(Palette.Paper);
        _box.CaretBrush = Theme.Brush(Palette.Paper);
        _box.BorderBrush = Theme.Brush("#4d8a86");
        _box.VerticalContentAlignment = VerticalAlignment.Center;
        if (NewLook.On) (_box.Background, _box.Foreground, _box.CaretBrush, _box.BorderBrush) = (Theme.Brush(PageLook.Pale), Theme.Brush(PaperLook.Ink), Theme.Brush(PaperLook.Ink), Theme.Brush(PaperLook.Ink));
        _box.KeyDown += OnBoxKey;
        AutomationProperties.SetAutomationId(_box, $"Chat{channel}Box");
        _send.Padding = new Thickness(9, 3, 9, 4);
        _send.Margin = new Thickness(5, 0, 0, 0);
        _send.FontSize = 14;
        _send.Click += (_, _) => Send();
        AutomationProperties.SetAutomationId(_send, $"Chat{channel}Send");

        var write = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
        DockPanel.SetDock(_send, Dock.Right);
        write.Children.Add(_send);
        if (NewLook.On)      // a strip of paper to write on, as every other box to type in
        {
            (_box.Background, _box.BorderThickness) = (Brushes.Transparent, new Thickness(0));
            write.Children.Add(new Border { Background = Sketch.Sheet, CornerRadius = new CornerRadius(6), Padding = new Thickness(4, 2, 4, 3), Child = _box });
        }
        else write.Children.Add(_box);
        var bottom = new StackPanel();
        _note.TextWrapping = TextWrapping.Wrap;
        _note.Margin = new Thickness(0, 4, 0, 0);
        bottom.Children.Add(write);
        bottom.Children.Add(_note);
        SetDock(bottom, Dock.Bottom);
        Children.Add(bottom);

        _scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _lines };
        Children.Add(_scroller);
    }

    internal ChatChannel Channel => _channel;

    /// <summary>The lines shown, as plain words ("Ben: hello").</summary>
    internal IReadOnlyList<string> Shown => _lines.Children.OfType<TextBlock>().Select(t => string.Concat(t.Inlines.OfType<Run>().Select(r => r.Text))).ToArray();

    internal bool CanWrite => _box.IsEnabled;

    internal TextBox Box => _box;

    /// <summary>Shows this lobby's chat from the start of what it keeps; null shows nothing.</summary>
    public void Attach(Lobby? lobby)
    {
        _lobby = lobby;
        _heard = 0;
        _lines.Children.Clear();
        Sync();
        SetUnread(0);
    }

    /// <summary>Whether it is in view: lines that come while it is not are counted as unread.</summary>
    public bool Showing
    {
        get => _showing;
        set
        {
            _showing = value;
            if (value) { SetUnread(0); _scroller.ScrollToEnd(); }
        }
    }

    /// <summary>Takes the lines that came since the last time. Cheap when nothing came: call it often.</summary>
    public void Sync()
    {
        if (_lobby is not { } lobby) return;
        int heard = lobby.ChatHeard;
        if (heard != _heard)
        {
            var all = lobby.Chat;
            int fresh = Math.Min(heard - _heard, all.Count);
            _heard = heard;
            int? duel = lobby.ChatDuel;
            bool watching = !lobby.CanTeamChat;
            int added = 0;
            foreach (var line in all.Skip(all.Count - fresh))
                if (line.Channel == _channel && (_channel == ChatChannel.Lobby || line.Duel == duel))
                {
                    _lines.Children.Add(Render(line, lobby.Me.Name, watching));
                    added++;
                }
            while (_lines.Children.Count > Kept) _lines.Children.RemoveAt(0);
            if (added > 0)
            {
                _scroller.ScrollToEnd();
                if (!_showing) SetUnread(Unread + added);
            }
        }
        bool can = _channel == ChatChannel.Lobby || lobby.CanTeamChat;
        if (_box.IsEnabled != can || _note.Text.Length == 0)
        {
            _box.IsEnabled = _send.IsEnabled = can;
            _note.Text = can ? (_channel == ChatChannel.Team ? "Only your side reads this, and people who watch." : "Everybody in the lobby reads this.")
                : "People who watch write in the lobby chat.";
        }
    }

    private void SetUnread(int n)
    {
        if (n == Unread) return;
        Unread = n;
        UnreadChanged?.Invoke();
    }

    private void OnBoxKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { Send(); e.Handled = true; }
        else if (e.Key == Key.Escape) { LeaveBox(); e.Handled = true; }
    }

    /// <summary>Typing ends: the keys go back to the page (the duel's keys work again).</summary>
    internal void LeaveBox()
    {
        for (DependencyObject? d = VisualTreeHelper.GetParent(this); d is not null; d = VisualTreeHelper.GetParent(d))
            if (d is UIElement { Focusable: true } page) { page.Focus(); return; }
        Keyboard.ClearFocus();
    }

    /// <summary>Says what is in the box.</summary>
    internal void Send()
    {
        if (_lobby is null || !_box.IsEnabled) return;
        if (Lobby.CleanChat(_box.Text) is { } text) { _lobby.Say(_channel, text); Sounds.Play(Sfx.ChatSent); }
        _box.Clear();
    }

    /// <summary>Puts words in the box (for tests and pasting).</summary>
    internal void Type(string text) => _box.Text = text;

    private static TextBlock Render(ChatLine line, string me, bool watching)
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontFamily = Theme.Body, FontSize = 13, Margin = new Thickness(0, 0, 0, 3), LineHeight = 17 };
        TextOptions.SetTextFormattingMode(tb, TextFormattingMode.Ideal);
        string colour = line.Channel == ChatChannel.Lobby ? "#ffd86b"
            : watching ? (line.Team == 0 ? "#8fe0c2" : "#f0a98f")
            : "#8fe0c2";
        if (line.Channel == ChatChannel.Team && watching)
            tb.Inlines.Add(new Dash($"Side {line.Team + 1}, ") { Foreground = Theme.Brush("#b9cbc4") });
        tb.Inlines.Add(new Dash(line.From) { Foreground = Theme.Brush(colour), FontWeight = FontWeights.Bold, FontStyle = line.From == me ? FontStyles.Italic : FontStyles.Normal });
        tb.Inlines.Add(new Dash(": " + line.Text) { Foreground = Theme.Brush("#e6eee9") });
        return tb;
    }
}
