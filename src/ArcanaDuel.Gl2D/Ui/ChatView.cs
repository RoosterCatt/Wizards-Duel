using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Sound;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// One chat of a lobby (user, 2026-12-05): the lines that may be read here, a box to write in and Send. The team chat shows the duel that is fought or watched now. Somebody who
/// watches reads it but writes only in the lobby chat. The lobby decides who reads what; this only shows it. Nothing here is part of a duel. The Gl2D twin of the WPF
/// <c>ChatView</c>, with the same surface.
/// <para>Where the toolkit has no twin of what WPF uses: the view is a <see cref="Border"/> round a <see cref="DockPanel"/> (the toolkit's panels are sealed); the box is the toolkit's
/// <see cref="TextBox"/> in a framed <see cref="Border"/> (Enter is its <see cref="TextBox.Submitted"/>, Esc comes up to this view); a box that may not be written in is read-only
/// and takes no focus (the toolkit's box has no <c>IsEnabled</c>); <c>ScrollToEnd</c> is done by turning the scroller's wheel as far as it goes once the lines are laid out (its
/// offset is read-only); there is no italic, so a line of your own name looks like the others'; focus goes back to the page by walking the element's parents (<c>LeaveBox</c>).</para>
/// </summary>
public sealed class ChatView : Border
{
    private const int Kept = 300;
    private readonly ChatChannel _channel;
    private readonly StackPanel _lines = new();
    private readonly ScrollViewer _scroller;
    private readonly TextBox _box;
    private readonly ActionButton _send = new("Send");
    private readonly TextBlock _note = PageParts.Label("", 12, "#b9cbc4");
    private Lobby? _lobby;
    private int _heard;
    private bool _showing = true;
    private bool _stick;
    private bool _canWrite = true;

    /// <summary>The number of lines that came while it was not shown.</summary>
    public int Unread { get; private set; }
    public event Action? UnreadChanged;

    public ChatView(ChatChannel channel)
    {
        _channel = channel;
        _box = new TextBox
        {
            MaxLength = Lobby.ChatLength, FontSize = 13, Padding = new Thickness(4, 3, 4, 3),
            Foreground = GlTheme.Brush(Palette.Paper), CaretBrush = GlTheme.Brush(Palette.Paper),
        };
        _box.Submitted += Send;
        var frame = new Border
        {
            Background = GlTheme.Brush("#0f2e2e"), BorderBrush = GlTheme.Brush("#4d8a86"), BorderThickness = new Thickness(1), Child = _box,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (NewLook.On)      // a strip of paper to write on, as every other box to type in
        {
            (frame.Background, frame.BorderThickness, frame.CornerRadius, frame.Padding) = (Sketch.Sheet, new Thickness(0), new CornerRadius(6), new Thickness(4, 2, 4, 3));
            _box.Foreground = _box.CaretBrush = GlTheme.Brush(PaperLook.Ink);
        }
        _send.Padding = new Thickness(9, 3, 9, 4);
        _send.Margin = new Thickness(5, 0, 0, 0);
        _send.FontSize = 14;
        _send.VerticalAlignment = VerticalAlignment.Center;
        _send.Click += Send;

        var write = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
        DockPanel.SetDock(_send, Dock.Right);
        write.Children.Add(_send);
        write.Children.Add(frame);
        var bottom = new StackPanel();
        _note.Margin = new Thickness(0, 4, 0, 0);
        bottom.Children.Add(write);
        bottom.Children.Add(_note);
        var dock = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.Add(bottom);

        _scroller = new ScrollViewer { Content = _lines };
        dock.Children.Add(_scroller);
        Child = dock;
    }

    internal ChatChannel Channel => _channel;

    /// <summary>The lines shown, as plain words ("Ben: hello").</summary>
    internal IReadOnlyList<string> Shown => _lines.Children.OfType<TextBlock>().Select(t => string.Concat(t.Inlines.Select(r => r.Text))).ToArray();

    internal bool CanWrite => _canWrite;

    internal TextBox Box => _box;

    /// <summary>The Send board.</summary>
    internal ActionButton SendButton => _send;

    /// <summary>The words under the box ("Everybody in the lobby reads this.").</summary>
    internal string Note => _note.Text;

    /// <summary>How far the lines are scrolled down (for tests: at the end after a line came).</summary>
    internal double ScrollOffset => _scroller.VerticalOffset;

    /// <summary>Shows this lobby's chat from the start of what it keeps; null shows nothing.</summary>
    public void Attach(Lobby? lobby)
    {
        _lobby = lobby;
        _heard = 0;
        _lines.Children.Clear();
        Sync();
        SetUnread(0);
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>Whether it is in view: lines that come while it is not are counted as unread.</summary>
    public bool Showing
    {
        get => _showing;
        set
        {
            _showing = value;
            if (value) { SetUnread(0); ScrollToEnd(); }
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
            while (_lines.Children.Count > Kept) _lines.Children.Remove(_lines.Children[0]);
            if (added > 0)
            {
                ScrollToEnd();
                if (!_showing) SetUnread(Unread + added);
            }
        }
        bool can = _channel == ChatChannel.Lobby || lobby.CanTeamChat;
        if (_canWrite != can || _note.Text.Length == 0)
        {
            _canWrite = can;
            _box.IsReadOnly = !can;           // the toolkit's box has no IsEnabled: a box nobody may write in takes no keys and no focus
            _box.Focusable = can;
            if (!can && _box.IsFocused) OwnerHost?.SetFocus(null);
            _send.SetReason(can ? null : "People who watch write in the lobby chat.");
            _note.Text = can ? (_channel == ChatChannel.Team ? "Only your side reads this, and people who watch." : "Everybody in the lobby reads this.")
                : "People who watch write in the lobby chat.";
        }
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>The lines are scrolled to the newest once they are laid out (the scroller's offset can only be moved by its wheel, which needs the new height).</summary>
    private void ScrollToEnd()
    {
        _stick = true;
        OwnerHost?.InvalidateLayout();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        if (_stick)
        {
            _stick = false;
            _scroller.OnMouseWheel(new MouseWheelEventArgs(default, -100000));
        }
        return size;
    }

    private void SetUnread(int n)
    {
        if (n == Unread) return;
        Unread = n;
        UnreadChanged?.Invoke();
    }

    /// <summary>Esc in the box: typing ends and the keys go back to the page. (Enter is the box's own: it says the line.)</summary>
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _box.IsFocused) { LeaveBox(); e.Handled = true; }
    }

    /// <summary>Typing ends: the keys go back to the page (the duel's keys work again).</summary>
    internal void LeaveBox()
    {
        for (var up = Parent; up is not null; up = up.Parent)
            if (up.Focusable && up.OwnerHost is not null) { up.Focus(); return; }
        OwnerHost?.SetFocus(null);
    }

    /// <summary>Says what is in the box.</summary>
    internal void Send()
    {
        if (_lobby is null || !_canWrite) return;
        if (Lobby.CleanChat(_box.Text) is { } text) { _lobby.Say(_channel, text); GlSounds.Play(Sfx.ChatSent); }
        _box.Text = "";
    }

    /// <summary>Puts words in the box (for tests and pasting).</summary>
    internal void Type(string text) => _box.Text = text;

    private static TextBlock Render(ChatLine line, string me, bool watching)
    {
        var tb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 0, 0, 3) };
        string colour = line.Channel == ChatChannel.Lobby ? "#ffd86b"
            : watching ? (line.Team == 0 ? "#8fe0c2" : "#f0a98f")
            : "#8fe0c2";
        if (line.Channel == ChatChannel.Team && watching)
            tb.Inlines.Add(new Run($"Side {line.Team + 1}, ", GlTheme.Brush("#b9cbc4")));
        // WPF sets the own name in italic; the toolkit has none, so the own name is plain.
        _ = me;
        tb.Inlines.Add(new Run(line.From) { FontWeight = FontWeight.Bold, Foreground = GlTheme.Brush(colour) });
        tb.Inlines.Add(new Run(": " + line.Text, GlTheme.Brush("#e6eee9")));
        return tb;
    }
}
