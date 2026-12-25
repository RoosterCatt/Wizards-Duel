using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The running log beside the circle: every line kept, newest in view, scrollable back. Each part is coloured by
/// its role, but the role also reads from the words (names, "takes", bold emphasis), never colour alone. The Gl2D twin of the WPF <c>LogPanel</c>:
/// the same colours and the same lines (13 on a 17 line, a spell's name on a dark gold ground with its card in a tooltip).
/// <para><b>The chat is not here yet</b> (Phase D/E): <see cref="AttachChat"/>, <see cref="SyncChat"/>, <see cref="ShowPage"/>, <see cref="Unread"/>, <see cref="UnreadChanged"/>,
/// <see cref="TeamChat"/> and <see cref="LobbyChat"/> are all there so the duel screen compiles against them, but they do nothing: the panel stays the duel log alone
/// (<see cref="Unread"/> 0, no tabs, no chat views, <see cref="UnreadChanged"/> never raised). <see cref="Shown"/> is kept.</para></summary>
public sealed class LogPanel : Border
{
    private readonly LogList list = new();
    private readonly TextBlock header = new() { Text = "Duel log", FontSize = 14, FontWeight = FontWeight.Bold, Foreground = GlTheme.Gold, Margin = new Thickness(0, 0, 0, 6) };

    public LogPanel()
    {
        Background = GlTheme.Brush("#19403f");
        CornerRadius = new CornerRadius(10);
        Padding = new Thickness(10, 8, 6, 8);
        var dock = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(header, Dock.Top);
        if (NewLook.On) header.FontSize = 20;
        dock.Children.Add(header);
        dock.Children.Add(list);
        Child = dock;
    }

    // ---- the chat of an online duel (Phase D/E): present, does nothing yet ----

    /// <summary>The chats of an online duel. Always null until the chat is ported (Phase D/E); will be the chat elements.</summary>
    internal Element? TeamChat => null;
    internal Element? LobbyChat => null;

    /// <summary>Lines of chat not seen yet, for the button that shows the log. 0 until the chat is ported.</summary>
    public int Unread => 0;

#pragma warning disable CS0067 // never raised: there is no chat to read yet
    public event Action? UnreadChanged;
#pragma warning restore CS0067

    /// <summary>An online duel: tabs for the duel log, the team chat and the lobby chat (user, 2026-12-05). Phase D/E: for now only remembers the lobby, the log stays alone.</summary>
    public void AttachChat(Lobby? lobby) => Attached = lobby;

    /// <summary>The lobby the chat was asked for (and is not shown for yet), or null.</summary>
    internal Lobby? Attached { get; private set; }

    /// <summary>Shows the log or a chat. Phase D/E: the log is the only page.</summary>
    internal void ShowPage(string name) { }

    /// <summary>The page that shows: null while there are no tabs (offline, and for now online too).</summary>
    internal string? PageShown => null;

    /// <summary>Takes the chat lines that came; call often. Phase D/E: nothing to take.</summary>
    public void SyncChat() { }

    /// <summary>The panel was hidden or shown: a chat on screen has nothing unread.</summary>
    public void Shown(bool shown) => IsShown = shown;

    internal bool IsShown { get; private set; } = true;

    // ---- the duel log ----

    /// <summary>The level the cards in the log are shown for.</summary>
    public int Level { get; set; } = WizardLevels.Default;

    public void Append(IReadOnlyList<LogLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        foreach (var line in lines) list.Add(Render(line, Level));
        list.ScrollToEnd();
        OwnerHost?.InvalidateLayout();
    }

    public void Clear()
    {
        list.Clear();
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>How many lines are kept.</summary>
    internal int LineCount => list.Count;

    /// <summary>The lines, oldest first.</summary>
    internal IReadOnlyList<LogLineView> Lines => list.Lines;

    /// <summary>How far the log is scrolled down, and the most it can be.</summary>
    internal (double Offset, double Most) Scrolled => (list.Offset, list.Most);

    /// <summary>The list inside (for a test that wheels it).</summary>
    internal Element Scroller => list;

    /// <summary>One log line as an element: 13 on a 17 line, wrapped to the width it is given.</summary>
    internal static LogLineView Render(LogLine line, int level = WizardLevels.Default) => new(line, level);

    /// <summary>The whole card of <paramref name="spell"/> as a tooltip that shows while the mouse rests on a spell's name (200 ms in WPF; the host's half second here), left of the name; it is only made when needed.</summary>
    internal static HoverTip CardTip(Core.Spell spell, int level, Func<Rect?> anchor) => new(200, () =>
    {
        var card = new CardControl();
        card.Update(DisplayModels.Face(new CardView(0, spell, false, true), level), selected: false);
        return card;
    }, HoverTip.Side.Left, anchor);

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

    /// <summary>One line of the log. The words wrap by whole words (a word that goes over two parts, like "Fire Cat" and ".", stays together) and each part has its colour and weight;
    /// a spell's name has a dark gold ground, and its tooltip shows the card.</summary>
    internal sealed class LogLineView : Element
    {
        private const double Size = 13, LineHeight = 17;
        private static SolidColorBrush SpellGround => GlTheme.Brush(NewLook.On ? PageLook.SpellGround : "#3d3417");
        private static UiFonts? shared;

        private readonly record struct Part(string Text, bool Bold, SolidColorBrush Brush, Core.Spell? Spell);
        private readonly record struct Piece(int Part, string Text, double X, int Line, double Width);

        private readonly List<Part> parts = new();
        private readonly List<Piece> pieces = new();
        private readonly Dictionary<int, HoverTip> tips = new();
        private readonly int level;
        private double laidFor = double.NaN, widest;
        private int lineCount = 1;
        private Rect? hovered;

        public LogLineView(LogLine line, int level)
        {
            ArgumentNullException.ThrowIfNull(line);
            this.level = level;
            foreach (var part in line.Parts)
                parts.Add(new Part(part.Text.Replace('\n', ' '), part.Role is LogRole.Emphasis or LogRole.PlayerName or LogRole.EnemyName or LogRole.Spell,
                    GlTheme.Brush(NewLook.On && part.Role == LogRole.Spell && part.Card is not null ? PageLook.SpellInk : Colour(part.Role)), part.Role == LogRole.Spell ? part.Card : null));
            Margin = new Thickness(0, 0, 0, 3);
        }

        private IFontProvider Fonts => OwnerHost?.Fonts ?? (shared ??= UiFonts.Lato());

        /// <summary>How many lines it takes at the width it was last laid out for.</summary>
        public int Rows => lineCount;

        /// <summary>The pieces of words, (text, part index) in order.</summary>
        internal IReadOnlyList<(string Text, int Part)> Words => pieces.Select(p => (p.Text, p.Part)).ToArray();

        /// <summary>The tooltip as it stands now (a card while the mouse is on a spell's name, else none).</summary>
        internal HoverTip? Tip => ToolTip as HoverTip;

        /// <summary>The place of every piece of a spell's name, in screen coordinates, for a test or an anchor.</summary>
        internal IReadOnlyList<Rect> SpellPlaces => pieces.Where(p => parts[p.Part].Spell is not null).Select(Place).ToArray();

        private Rect Place(Piece p) => new(RenderBounds.X + p.X, RenderBounds.Y + p.Line * LineHeight, p.Width, LineHeight);

        protected override Size MeasureOverride(Size available)
        {
            double room = available.Width;
            if (!room.Equals(laidFor)) Lay(room);
            return new Size(widest, lineCount * LineHeight);
        }

        /// <summary>Cuts the line into words (glued across parts when nothing separates them) and sets them in lines no wider than <paramref name="room"/>.</summary>
        private void Lay(double room)
        {
            laidFor = room;
            pieces.Clear();
            var fonts = Fonts;
            var groups = new List<List<(int Part, string Text, double Width, double Trimmed)>>();
            bool open = false;      // the last word has no space after it yet: the next part goes on in it
            for (int pi = 0; pi < parts.Count; pi++)
            {
                var part = parts[pi];
                var atlas = fonts.Atlas(part.Bold, Size);
                string t = part.Text;
                bool first = true;
                for (int i = 0; i < t.Length;)
                {
                    int s = i;
                    while (i < t.Length && t[i] != ' ') i++;
                    while (i < t.Length && t[i] == ' ') i++;
                    string seg = t[s..i];
                    double w = atlas.Measure(seg, kern: true).Width;
                    double trimmed = seg.EndsWith(' ') ? atlas.Measure(seg.TrimEnd(' '), kern: true).Width : w;
                    if (first && open && groups.Count > 0) groups[^1].Add((pi, seg, w, trimmed));
                    else groups.Add(new List<(int, string, double, double)> { (pi, seg, w, trimmed) });
                    first = false;
                    open = !seg.EndsWith(' ');
                }
            }

            bool wrap = !double.IsInfinity(room);
            double x = 0;
            int line = 0;
            widest = 0;
            foreach (var g in groups)
            {
                double full = g.Sum(p => p.Width);
                double shown = full - g[^1].Width + g[^1].Trimmed;       // the space after the last word does not count against the line
                if (wrap && x > 0 && x + shown > room) { line++; x = 0; }
                foreach (var p in g)
                {
                    pieces.Add(new Piece(p.Part, p.Text, x, line, p.Width));
                    x += p.Width;
                }
                widest = Math.Max(widest, x - (full - shown));
            }
            lineCount = line + 1;
        }

        public override void OnRender(DrawingContext dc)
        {
            var b = RenderBounds;
            var view = Parent is LogList l ? l.Viewport : (Rect?)null;
            if (view is { } v && (b.Bottom < v.Top || b.Top > v.Bottom)) return;       // out of sight: not drawn
            foreach (var p in pieces)
            {
                var part = parts[p.Part];
                double top = b.Y + p.Line * LineHeight;
                double lh = Fonts.Atlas(part.Bold, Size).LineHeight, ty = top + (LineHeight - lh) / 2;
                if (part.Spell is not null) dc.DrawRectangle(SpellGround, null, new Rect(b.X + p.X, ty, p.Width, lh));
                dc.DrawText(p.Text, part.Bold, Size, part.Spell is null ? TextBlock.On(Parent, part.Brush) : part.Brush, new Point(b.X + p.X, ty));
            }
        }

        // The tooltip follows the mouse: the card of a spell's name while it is on that name.
        public override void OnMouseMove(MouseEventArgs e)
        {
            var at = pieces.Where(p => parts[p.Part].Spell is not null && Place(p).Contains(e.Position)).Cast<Piece?>().FirstOrDefault();
            hovered = at is { } q ? Place(q) : null;
            if (at is not { } hit) { ToolTip = null; return; }
            if (!tips.TryGetValue(hit.Part, out var tip)) tips[hit.Part] = tip = CardTip(parts[hit.Part].Spell!, level, () => hovered);
            ToolTip = tip;
        }

        public override void OnMouseLeave(MouseEventArgs e)
        {
            hovered = null;
            ToolTip = null;
        }
    }

    /// <summary>The lines one under the other, in a viewport with a bar on the right (the toolkit's <see cref="ScrollViewer"/> has no way to jump to the end, which every new line of the log does).</summary>
    private sealed class LogList : Element
    {
        private const double BarWidth = 12, WheelStep = 48;
        private static SolidColorBrush Track => GlTheme.Brush(NewLook.On ? PageLook.Groove : "#5a3a16");
        private static SolidColorBrush Thumb => GlTheme.Brush(NewLook.On ? PageLook.Grip : "#9c8248");
        private readonly List<LogLineView> lines = new();
        private double viewportW, viewportH, contentH;
        private bool toEnd = true, dragging;
        private double dragFrom, dragOffset;
        private Rect thumb;

        public int Count => lines.Count;
        public IReadOnlyList<LogLineView> Lines => lines;
        public double Offset { get; private set; }
        public double Most => Math.Max(0, contentH - viewportH);
        public Rect Viewport => new(RenderBounds.X, RenderBounds.Y, RenderBounds.Width, viewportH);

        public override Rect? ClipToBounds => new Rect(RenderBounds.X, RenderBounds.Y, RenderBounds.Width, viewportH);

        public void Add(LogLineView line)
        {
            lines.Add(line);
            AddChild(line);
        }

        public void Clear()
        {
            lines.Clear();
            ClearChildren();
            Offset = 0;
            toEnd = true;
        }

        /// <summary>The newest line in view at the next layout.</summary>
        public void ScrollToEnd() => toEnd = true;

        protected override Size MeasureOverride(Size available)
        {
            double inner = double.IsInfinity(available.Width) ? double.PositiveInfinity : Math.Max(0, available.Width - BarWidth);
            double h = 0, w = 0;
            foreach (var line in lines)
            {
                line.Measure(new Size(inner, double.PositiveInfinity));
                h += line.DesiredSize.Height;
                w = Math.Max(w, line.DesiredSize.Width);
            }
            return new Size(double.IsInfinity(available.Width) ? w + BarWidth : available.Width, double.IsInfinity(available.Height) ? h : available.Height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            viewportW = Math.Max(0, finalSize.Width - BarWidth);
            viewportH = finalSize.Height;
            contentH = lines.Sum(l => l.DesiredSize.Height);
            Offset = toEnd ? Most : Math.Clamp(Offset, 0, Most);
            toEnd = false;
            double y = RenderBounds.Y - Offset;
            foreach (var line in lines)
            {
                line.Arrange(new Rect(RenderBounds.X, y, viewportW, line.DesiredSize.Height));
                y += line.DesiredSize.Height;
            }
            return finalSize;
        }

        public override void OnRender(DrawingContext dc)
        {
            if (contentH <= viewportH) { thumb = default; return; }
            double trackX = RenderBounds.X + viewportW;
            dc.DrawRectangle(Track, null, new Rect(trackX, RenderBounds.Y, BarWidth, viewportH));
            double thumbH = Math.Max(24, viewportH * viewportH / contentH);
            thumb = new Rect(trackX + 2, RenderBounds.Y + Offset / Most * (viewportH - thumbH), BarWidth - 4, thumbH);
            dc.DrawRoundedRectangle(Thumb, null, thumb, 4, 4);
        }

        private void Scroll(double to)
        {
            double v = Math.Clamp(to, 0, Most);
            if (v == Offset) return;
            Offset = v;
            OwnerHost?.InvalidateLayout();
        }

        public override void OnMouseWheel(MouseWheelEventArgs e)
        {
            Scroll(Offset - e.Delta * WheelStep);
            e.Handled = true;
        }

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button != MouseButton.Left || thumb.IsEmpty || !thumb.Contains(e.Position)) return;
            (dragging, dragFrom, dragOffset) = (true, e.Position.Y, Offset);
            e.Handled = true;
        }

        public override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging) return;
            double travel = viewportH - thumb.Height;
            if (travel > 0 && Most > 0) Scroll(dragOffset + (e.Position.Y - dragFrom) / travel * Most);
            e.Handled = true;
        }

        public override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (!dragging || e.Button != MouseButton.Left) return;
            dragging = false;
            e.Handled = true;
        }

        // The bar and the free space between the lines are the list's own, so the wheel and the thumb work anywhere over it.
        protected override bool HitSelf(Point p) => RenderBounds.Contains(p);
    }
}
