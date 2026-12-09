using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>One node of the map as drawn: the node, its board (a tap on it is a click on the node), and whether a click on it goes anywhere.</summary>
internal sealed record MapNodeView(MapNode Node, Tappable Element, bool Clickable);

/// <summary>
/// The map of a floor, Slay-the-Spire style: the first row at the bottom, the boss at the top. Only the nodes <see cref="Runs.NextNodes"/> names can be
/// entered; nodes already done and nodes off the path are drawn dimmer and do nothing. The page shows the run and asks; the router runs the event.
/// The Backpack board opens <see cref="BackpackPopup"/> over the map. The Gl2D twin of the WPF <c>RunMapPage</c>.
/// <para>Where the toolkit has no twin of what WPF uses: the map is a canvas in a <see cref="ScaleBox"/> that shrinks it to the room (a Viewbox that is DownOnly), the roads are one element
/// of their own (there is no <c>Line</c>), a done node's tick is a drawn mark (the toolkit's text has no check sign), and the side board shrinks through a <see cref="ScaleBox"/> in a short window.</para>
/// </summary>
internal sealed class RunMapPage : ScreenPage
{
    private const double ColumnWidth = 118, RowHeight = 52, NodeSize = 50, BossSize = 66, Pad = 52;
    private const int Columns = 5;
    private const double SideWidth = 340;

    private readonly RogueRun _run;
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
    /// <summary>The router's save of the run (the backpack's Save).</summary>
    public Func<bool>? Save { get; set; }

    public RunMapPage(RogueRun run, PlaySpeed speed)
    {
        (_run, _speed) = (run, speed);
        _next = Runs.NextNodes(run).Select(n => n.Id).ToHashSet();

        var body = new Grid { Margin = new Thickness(8, 0, 8, 8) };
        body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        body.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(SideWidth)));
        var map = new ScaleBox(RunParts.Fit) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 4, 8, 4), Child = DrawMap() };
        body.Children.Add(map);
        var side = ScaleBox.DownOnly();
        side.Child = Side();
        Grid.SetColumn(side, 1);
        body.Children.Add(side);
        MapFit = map;

        RunParts.Rows(Body, RunParts.Head($"Floor {run.Arc}", null), body);
    }

    protected override void Leave() => Closed?.Invoke();

    /// <summary>The box that shrinks the map to its room (for a test: how much, and where the map is).</summary>
    internal ScaleBox MapFit { get; }
    /// <summary>The Backpack board.</summary>
    internal ActionButton BackpackButton { get; private set; } = null!;

    private Canvas DrawMap()
    {
        int rows = MapMaker.BossRow;
        var canvas = new Canvas { Width = Columns * ColumnWidth + 2 * Pad - ColumnWidth + 40, Height = (rows - 1) * RowHeight + BossSize + 2 * 18 };
        Point Centre(MapNode n) => new(Pad + n.Column * ColumnWidth + 20, 18 + BossSize / 2 + (rows - n.Row) * RowHeight);
        var byId = _run.Map.Nodes.ToDictionary(n => n.Id);
        var done = _run.Done.ToHashSet();

        // The roads first, so the nodes sit on top: the way taken in gold, the roads open now in cream, the rest faint.
        var roads = new Roads { Width = canvas.Width, Height = canvas.Height };
        var faint = GlTheme.Blend("#4b7f80", Palette.Felt, 0.8);       // WPF draws it at 0.8 opacity over the felt
        foreach (var from in _run.Map.Nodes)
            foreach (int id in from.Next)
            {
                var to = byId[id];
                bool taken = done.Contains(from.Id) && done.Contains(to.Id);
                bool open = !taken && ((_run.At is null && from.Row == 0) || _run.At == from.Id) && _next.Contains(to.Id);
                var pen = new Pen(taken ? GlTheme.Brush(Sketch.Rim) : open ? GlTheme.Brush(Sketch.Edge) : faint, taken || open ? 5 : 3, LineCap.Round, LineJoin.Round);
                roads.Add(Centre(from), Centre(to), pen);
            }
        canvas.Children.Add(roads);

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

    private Tappable Node(MapNode node, double size, bool clickable, bool done, bool here)
    {
        var inner = new Grid();
        var picture = RunParts.Picture(node.Kind, _run.School, size * 0.62, dim: !clickable);
        (picture.HorizontalAlignment, picture.VerticalAlignment, picture.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Top, new Thickness(0, size * 0.03, 0, 0));
        inner.Children.Add(picture);
        // The level sits inside the circle, under the drawing, so no two nodes of a column touch.
        var level = PageParts.Label($"Lv {node.Level}", 13.5, clickable ? Sketch.Letters : Sketch.LettersDim, bold: true);
        (level.HorizontalAlignment, level.VerticalAlignment, level.Margin, level.IsHitTestVisible) = (HorizontalAlignment.Center, VerticalAlignment.Bottom, new Thickness(0, 0, 0, size * 0.06), false);
        inner.Children.Add(level);
        if (done) inner.Children.Add(new DoneMark(size * 0.42));
        // Its colours are set here, not when it is drawn, so a click can find it before the first frame.
        return new Place
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Child = inner, BorderThickness = new Thickness(clickable ? 3.4 : 2),
            Background = clickable ? GlTheme.Brush("#3c7a7b") : GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.7),
            BorderBrush = GlTheme.Brush(here ? Sketch.Edge : clickable ? Sketch.RimOver : "#3a6e6f"), Opacity = done ? 0.7 : clickable || here ? 1 : 0.85,
            ToolTip = $"{RunParts.KindName(node.Kind)}, level {node.Level}{(done ? " (done)" : "")}",
            Enter = () => Enter(node.Id),
        };
    }

    private StickerBorder Side()
    {
        var stack = new StackPanel();
        var me = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var medal = SceneBackdrop.Medallion(_run.School, 40);
        (medal.Margin, medal.VerticalAlignment) = (new Thickness(0, 0, 10, 0), VerticalAlignment.Center);
        me.Children.Add(medal);
        var name = PageParts.Text($"{Palette.SchoolName(_run.School)} wizard", 22, Palette.Paper, bold: true);
        name.VerticalAlignment = VerticalAlignment.Center;
        me.Children.Add(name);
        stack.Children.Add(me);
        stack.Children.Add(RunParts.Words($"Level {_run.Level}", 20, Sketch.Letters, 2));
        stack.Children.Add(RunParts.Words($"Health {_run.Health} of {RunParts.MaxHealth(_run)}", 18, Palette.Paper, 2));
        stack.Children.Add(RunParts.Words($"{_run.Gold} gold", 18, Palette.Paper, 2));
        stack.Children.Add(RunParts.Words($"{_run.Collection.Values.Sum()} cards in your collection", 16, PageParts.Quiet, 14));

        BackpackButton = PageParts.Button("Backpack", OpenBackpack, primary: true);
        BackpackButton.HorizontalAlignment = HorizontalAlignment.Left;
        BackpackButton.Margin = new Thickness(0, 0, 0, 14);
        stack.Children.Add(BackpackButton);

        stack.Children.Add(PageParts.Text("The way", 18, Sketch.Letters, bottom: 4, bold: true));
        stack.Children.Add(RunParts.Words(_run.At is null ? "Pick one of the open places on the bottom row." : Runs.NextNodes(_run).Count == 0
            ? "The floor is done." : "Pick one of the places your road leads to now.", 15, PageParts.Quiet, 10));
        foreach (var kind in new[] { EventKind.Duel, EventKind.PvPDuel, EventKind.Mystery, EventKind.Bazaar, EventKind.Campfire, EventKind.Treasure, EventKind.Dungeon, EventKind.Boss })
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
            var picture = RunParts.Picture(kind, _run.School, 34);
            picture.Margin = new Thickness(0, 0, 8, 0);
            line.Children.Add(picture);
            var words = PageParts.Text(RunParts.KindName(kind), 15, Palette.Paper);
            words.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(words);
            stack.Children.Add(line);
        }
        var board = RunParts.Board(stack, new Thickness(8, 4, 8, 4));
        board.Width = SideWidth - 16;          // the words wrap at the board's own width, whatever room the shrinking box measures it in
        return board;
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
        _popup = popup;
        popup.ShowOver(Body);
    }

    private void CloseBackpack()
    {
        if (_popup is not { } popup) return;
        _popup = null;
        popup.Dismiss(Body);
    }

    /// <summary>A node's board: a click is a tap, and the tap says which node (the router decides whether it goes anywhere).</summary>
    private sealed class Place : Tappable
    {
        public Action? Enter { get; init; }

        public Place() => Tapped += () => Enter?.Invoke();
    }

    /// <summary>The gold tick of a node that is done, at the top right corner of its circle.</summary>
    private sealed class DoneMark : Element
    {
        private static readonly Geometry Mark = Geometry.Parse("M1 6 L5 10 L13 1");
        private static readonly Pen Ink = new(GlTheme.Brush(Palette.Gold), 4, LineCap.Round, LineJoin.Round);

        public DoneMark(double size)
        {
            Width = size;
            Height = size * 0.8;
            HorizontalAlignment = HorizontalAlignment.Right;
            VerticalAlignment = VerticalAlignment.Top;
            Margin = new Thickness(0, -size * 0.1, 2, 0);
            IsHitTestVisible = false;
        }

        public override void OnRender(DrawingContext dc)
        {
            var b = RenderBounds;
            dc.PushTransform(new Matrix2D((float)(b.Width / 14), 0, 0, (float)(b.Height / 11), (float)b.X, (float)b.Y));
            dc.DrawGeometry(null, Ink, Mark);
            dc.Pop();
        }
    }

    /// <summary>The roads between the places, drawn under them.</summary>
    private sealed class Roads : Element
    {
        private readonly List<(Point From, Point To, Pen Pen)> _lines = new();

        public Roads() => IsHitTestVisible = false;

        public void Add(Point from, Point to, Pen pen) => _lines.Add((from, to, pen));

        public override void OnRender(DrawingContext dc)
        {
            var b = RenderBounds;
            foreach (var (from, to, pen) in _lines) dc.DrawLine(pen, new Point(b.X + from.X, b.Y + from.Y), new Point(b.X + to.X, b.Y + to.Y));
        }
    }
}
