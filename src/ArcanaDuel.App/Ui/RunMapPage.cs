using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>One node of the map as drawn: the node, its element, and whether a click on it goes anywhere.</summary>
internal sealed record MapNodeView(MapNode Node, FrameworkElement Element, bool Clickable);

/// <summary>
/// The map of a floor, Slay-the-Spire style: the first row at the bottom, the boss at the top. Only the nodes <see cref="Runs.NextNodes"/> names can be
/// entered; nodes already done and nodes off the path are drawn dimmer and do nothing. The page shows the run and asks; the window runs the event.
/// The Backpack button opens <see cref="BackpackPopup"/> over the map.
/// </summary>
internal sealed class RunMapPage : Grid
{
    private const double ColumnWidth = 118, RowHeight = 52, NodeSize = 50, BossSize = 66, Pad = 52;
    private const int Columns = 5;

    private readonly Run _run;
    private readonly PlaySpeed _speed;
    private readonly List<MapNodeView> _nodes = new();
    private readonly HashSet<int> _next;
    private BackpackPopup? _popup;

    /// <summary>The player chose a node they may enter.</summary>
    public event Action<MapNode>? NodeChosen;
    public event Action? Closed;
    /// <summary>The backpack's wishes, passed on as they are.</summary>
    public event Action? DeckEditWanted;
    public event Action? SaveQuitWanted;
    public event Action<PlaySpeed>? SpeedChosen;
    /// <summary>The window's save of the run (the backpack's Save).</summary>
    public Func<bool>? Save { get; set; }

    public RunMapPage(Run run, PlaySpeed speed)
    {
        (_run, _speed) = (run, speed);
        _next = Runs.NextNodes(run).Select(n => n.Id).ToHashSet();

        var body = new Grid { Margin = new Thickness(8, 0, 8, 8) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        var map = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = DrawMap(), Margin = new Thickness(8, 4, 8, 4) };
        body.Children.Add(map);
        var side = Side();
        SetColumn(side, 1);
        body.Children.Add(side);

        RunParts.Rows(this, RunParts.Head($"Floor {run.Arc}", null), body);
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }

    private Canvas DrawMap()
    {
        int rows = MapMaker.BossRow;
        var canvas = new Canvas { Width = Columns * ColumnWidth + 2 * Pad - ColumnWidth + 40, Height = (rows - 1) * RowHeight + BossSize + 2 * 18 };
        Point Centre(MapNode n) => new(Pad + n.Column * ColumnWidth + 20, 18 + BossSize / 2 + (rows - n.Row) * RowHeight);
        var byId = _run.Map.Nodes.ToDictionary(n => n.Id);
        var done = _run.Done.ToHashSet();

        // The roads first, so the nodes sit on top: the way taken in gold, the roads open now in cream, the rest faint.
        foreach (var from in _run.Map.Nodes)
            foreach (int id in from.Next)
            {
                var to = byId[id];
                bool taken = done.Contains(from.Id) && done.Contains(to.Id);
                bool open = !taken && ((_run.At is null && from.Row == 0) || _run.At == from.Id) && _next.Contains(to.Id);
                var (a, b) = (Centre(from), Centre(to));
                canvas.Children.Add(new Line
                {
                    X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, StrokeThickness = taken ? 5 : open ? 5 : 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                    Stroke = Theme.Brush(taken ? Sketch.Rim : open ? Sketch.Edge : "#4b7f80"), Opacity = taken || open ? 1 : 0.8,
                });
            }

        foreach (var node in _run.Map.Nodes)
        {
            bool clickable = _next.Contains(node.Id), isDone = done.Contains(node.Id), here = _run.At == node.Id;
            double size = node.Kind == EventKind.Boss ? BossSize : NodeSize;
            var c = Centre(node);
            var element = Node(node, size, clickable, isDone, here);
            Canvas.SetLeft(element, c.X - size / 2);
            Canvas.SetTop(element, c.Y - size / 2);
            canvas.Children.Add(element);
            _nodes.Add(new MapNodeView(node, element, clickable));
        }
        return canvas;
    }

    private FrameworkElement Node(MapNode node, double size, bool clickable, bool done, bool here)
    {
        var inner = new Grid();
        inner.Children.Add(RunParts.Picture(node.Kind, _run.School, size * 0.62, dim: !clickable).With(p => { p.HorizontalAlignment = HorizontalAlignment.Center; p.VerticalAlignment = VerticalAlignment.Top; p.Margin = new Thickness(0, size * 0.03, 0, 0); }));
        // The level sits inside the circle, under the drawing, so no two nodes of a column touch.
        inner.Children.Add(new TextBlock
        {
            Text = $"Lv {node.Level}", FontFamily = Theme.Body, FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = Theme.Brush(clickable ? Sketch.Letters : Sketch.LettersDim),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, size * 0.06), IsHitTestVisible = false,
        });
        if (done)
            inner.Children.Add(new TextBlock
            {
                Text = "✓", FontSize = size * 0.5, FontWeight = FontWeights.Bold, Foreground = Theme.Brush(Palette.Gold), HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -size * 0.06, 2, 0), IsHitTestVisible = false,
            });
        var holder = new StickerBorder
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Child = inner, BorderThickness = new Thickness(clickable ? 3.4 : 2),
            Background = clickable ? Theme.Brush("#3c7a7b") : Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.7),
            BorderBrush = Theme.Brush(here ? Sketch.Edge : clickable ? Sketch.RimOver : "#3a6e6f"), Opacity = done ? 0.7 : clickable || here ? 1 : 0.85,
            Cursor = clickable ? Cursors.Hand : Cursors.Arrow,
        };
        holder.ToolTip = $"{RunParts.KindName(node.Kind)}, level {node.Level}{(done ? " (done)" : clickable ? "" : "")}";
        AutomationProperties.SetAutomationId(holder, $"MapNode_{node.Id}");
        AutomationProperties.SetName(holder, $"{RunParts.KindName(node.Kind)} level {node.Level}{(clickable ? ", open" : "")}");
        holder.MouseLeftButtonDown += (_, e) => { Enter(node.Id); e.Handled = true; };
        return holder;
    }

    private Border Side()
    {
        var stack = new StackPanel();
        var me = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        me.Children.Add(SceneBackdrop.Medallion(_run.School, 40).With(m => m.Margin = new Thickness(0, 0, 10, 0)));
        me.Children.Add(PageParts.Text($"{Palette.SchoolName(_run.School)} wizard", 22, Palette.Paper, bold: true).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        stack.Children.Add(me);
        stack.Children.Add(RunParts.Words($"Level {_run.Level}", 20, Sketch.Letters, 2));
        stack.Children.Add(RunParts.Words($"Health {_run.Health} of {RunParts.MaxHealth(_run)}", 18, Palette.Paper, 2));
        stack.Children.Add(RunParts.Words($"{_run.Gold} gold", 18, Palette.Paper, 2));
        stack.Children.Add(RunParts.Words($"{_run.Collection.Values.Sum()} cards in your collection", 16, PageParts.Quiet, 14));

        var pack = PageParts.Button("Backpack", "Backpack", OpenBackpack, primary: true);
        pack.HorizontalAlignment = HorizontalAlignment.Left;
        pack.Margin = new Thickness(0, 0, 0, 14);
        stack.Children.Add(pack);

        stack.Children.Add(PageParts.Text("The way", 18, Sketch.Letters, bottom: 4, bold: true));
        stack.Children.Add(RunParts.Words(_run.At is null ? "Pick one of the open places on the bottom row." : Runs.NextNodes(_run).Count == 0
            ? "The floor is done." : "Pick one of the places your road leads to now.", 15, PageParts.Quiet, 10));
        foreach (var kind in new[] { EventKind.Duel, EventKind.PvPDuel, EventKind.Mystery, EventKind.Bazaar, EventKind.Campfire, EventKind.Treasure, EventKind.Dungeon, EventKind.Boss })
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
            line.Children.Add(RunParts.Picture(kind, _run.School, 34).With(p => p.Margin = new Thickness(0, 0, 8, 0)));
            line.Children.Add(PageParts.Text(RunParts.KindName(kind), 15, Palette.Paper).With(t => t.VerticalAlignment = VerticalAlignment.Center));
            stack.Children.Add(line);
        }
        return RunParts.Board(stack, new Thickness(8, 4, 8, 4));
    }

    /// <summary>The nodes as drawn, for a test.</summary>
    internal IReadOnlyList<MapNodeView> Nodes => _nodes;

    /// <summary>A click on a node: goes on only if the node is one of the open ones.</summary>
    internal void Enter(int nodeId)
    {
        if (_popup is not null || !_next.Contains(nodeId)) return;
        NodeChosen?.Invoke(_run.Map.Nodes.First(n => n.Id == nodeId));
    }

    internal bool BackpackOpen => _popup is not null;
    internal BackpackPopup? Popup => _popup;

    /// <summary>Opens the backpack over the map, on the tab asked.</summary>
    internal void OpenBackpack() => OpenBackpack(BackpackPopup.Tab.Gear);

    internal void OpenBackpack(BackpackPopup.Tab tab)
    {
        if (_popup is not null) return;
        var popup = new BackpackPopup(_run, _speed, tab) { Save = () => Save?.Invoke() ?? false };
        popup.Closed += CloseBackpack;
        popup.DeckEditWanted += () => DeckEditWanted?.Invoke();
        popup.QuitWanted += () => SaveQuitWanted?.Invoke();
        popup.SpeedChosen += s => SpeedChosen?.Invoke(s);
        SetRowSpan(popup, RowDefinitions.Count);
        _popup = popup;
        Children.Add(popup);
        popup.Loaded += (_, _) => popup.Focus();
    }

    private void CloseBackpack()
    {
        if (_popup is null) return;
        Children.Remove(_popup);
        _popup = null;
        Focus();
    }
}
