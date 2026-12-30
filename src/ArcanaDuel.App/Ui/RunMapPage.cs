using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>One node of the map as drawn: the node, its element, and whether a click on it goes anywhere.</summary>
internal sealed record MapNodeView(MapNode Node, FrameworkElement Element, bool Clickable);

/// <summary>
/// The map of a floor, Slay-the-Spire style: the first row at the bottom, the boss at the top. Only the nodes <see cref="Runs.NextNodes"/> names can be
/// entered; nodes already done and nodes off the path are drawn dimmer and do nothing. The page shows the run and asks; the window runs the event.
/// The Backpack button opens <see cref="BackpackPopup"/> over the map.
/// </summary>
internal sealed class RunMapPage : Grid, IHearsSettings
{
    // Every size here is [ours] (0.8.4.2 C6 W-map, user: "events larger ... map scrolls up to the boss"): about twice the first map's, the rows far enough apart that two rows never touch.
    // In the new look they are those of the approved drawing, on a page 1920 wide.
    private static double RowHeight => NewLook.On ? 158 : 130;
    private static double NodeSize => NewLook.On ? 122 : 100;
    private static double BossSize => NewLook.On ? 168 : 132;
    private const double PadY = 24;
    private double ColumnWidth => !NewLook.On ? 150 : _sideExtra is null ? 280 : 228;
    private double PadX => !NewLook.On ? 70 : ((_sideExtra is null ? RunRoad.Alone : RunRoad.Beside) - (Columns - 1) * ColumnWidth) / 2;
    private const int Columns = 5;
    /// <summary>[P1] How wide the markers under a room may spread: two to a line (the room's column is 150 wide, the gap between two rows has room for one line of them under the room).</summary>
    private const double VoteWidth = 210;
    private static double VoteScale => NewLook.On ? 1.35 : 1;
    /// <summary>The least a place is drawn across, at a window wide enough for the whole map (a narrower window shrinks the map to its width, never the height).</summary>
    internal const double MinNodeSize = 96;
    /// <summary>How far under the centre of the place the player stands on, the view reaches when it follows them (the place, its ring and a little road behind).</summary>
    private static double FollowBelow => NodeSize / 2 + 24;

    private Run _run;
    private readonly ContentPack? _pack;
    private readonly Grid _body;
    private Border _side;
    private PlaySpeed _speed;
    private bool _addWon;
    private bool _keepCopy;
    private bool _equipGear;
    private readonly List<MapNodeView> _nodes = new();
    private readonly HashSet<int> _next;
    private BackpackPopup? _popup;
    private readonly Canvas _canvas;
    private readonly MapScroll _scroll;

    /// <summary>The player chose a node they may enter.</summary>
    public event Action<MapNode>? NodeChosen;
    public event Action? Closed;
    /// <summary>The backpack's wishes, passed on as they are.</summary>
    public event Action? DeckEditWanted;
    public event Action? SaveQuitWanted;
    /// <summary>The backpack's End Run was confirmed (U17): the window gives the run up.</summary>
    public event Action? EndRunWanted;
    public event Action<PlaySpeed>? SpeedChosen;
    /// <summary>The backpack's setting "Add won cards to my deck" was changed (P1 note 7): the window saves it.</summary>
    public event Action<bool>? AddWonChosen;
    /// <summary>The backpack's setting "Equip new gear" was changed (U38): the window saves it.</summary>
    public event Action<bool>? EquipGearChosen;
    /// <summary>The backpack's setting "Keep a copy of the run save at every reward pick" was changed (U40): the window saves it.</summary>
    public event Action<bool>? KeepCopyChosen;
    /// <summary>The backpack changed the gear: the run as it is now (the window keeps and saves it).</summary>
    public event Action<Run>? RunChanged;
    /// <summary>The window's save of the run (the backpack's Save).</summary>
    public Func<bool>? Save { get; set; }
    /// <summary>A run with others: what the backpack's Save tab says instead of its buttons (<see cref="RunWords.OnlineSave"/>).</summary>
    public string? Online { get; init; }

    private readonly PartyBackpack? _party;            // [F2/V9] a co-op party run's backpack (gear travels through the lobby, the deck is read-only); null = a solo or competitive run's, as it always was
    private readonly Func<UIElement>? _sideExtra;      // [E9] a multiplayer run's own board under the wizard's numbers (the scoreboard and boon, or the party); null = a solo run's side, as it always was

    /// <param name="party">[F2/V9] The backpack of a co-op party run: its gear choices are sent, its deck is read-only; null = a solo or competitive run's.</param>
    /// <param name="sideExtra">[E9] Makes the extra board a multiplayer run shows in the side (a fresh one each time the side is drawn, <see cref="ReloadSide"/>); null = none, as in a solo run.</param>
    public RunMapPage(Run run, PlaySpeed speed, ContentPack? pack = null, bool addWonToDeck = true, bool keepRunSaveCopies = false, bool equipNewGear = true, Func<UIElement>? sideExtra = null, PartyBackpack? party = null)
    {
        (_run, _speed, _pack, _addWon, _keepCopy, _equipGear, _sideExtra, _party) = (run, speed, pack, addWonToDeck, keepRunSaveCopies, equipNewGear, sideExtra, party);
        _next = Runs.NextNodes(run).Select(n => n.Id).ToHashSet();

        var body = _body = new Grid { Margin = new Thickness(8, 0, 8, 8) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        // The map is taller than the room: it scrolls, and only the width is fitted (a Viewbox that is DownOnly given no height shrinks the map to the width and nothing else).
        _canvas = DrawMap();
        var fit = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = _canvas, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        _scroll = new MapScroll(CanvasWidth) { Content = fit, VerticalScrollBarVisibility = ScrollBarVisibility.Visible, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Margin = new Thickness(8, 4, 8, 4) };
        if (NewLook.On) (_scroll.Margin, _scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]) = (new Thickness(0), CardBrowser.BarStyle());
        else body.Children.Add(_scroll);
        // Where the view goes on opening: the place the player stands on (the start: under row 1), a little road behind it at the bottom, the road ahead above.
        int hereRow = _run.At is { } at ? _run.Map.Nodes.FirstOrDefault(n => n.Id == at)?.Row ?? 0 : 0;
        _scroll.Follow(CentreOf(hereRow, 0).Y + FollowBelow);
        var side = _side = Side();
        if (NewLook.On)
        {
            LookPage.Lay(this, PageGrounds.Road);
            Lay();
            PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
            return;
        }
        SetColumn(side, 1);
        body.Children.Add(side);

        RunParts.Rows(this, RunParts.Head($"Floor {run.Arc}", null), body, PageGrounds.Road);
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }

    private readonly Func<(RogueView View, int Me)>? _others;
    /// <summary>[new look] A run with others: what they do, and who of them this player is.</summary>
    public Func<(RogueView View, int Me)>? Others { get => _others; init { _others = value; if (NewLook.On) Lay(); } }

    /// <summary>[new look] The map and what stands beside it (<see cref="RunRoad"/>), built again when the run or the others change; the map itself stays.</summary>
    private void Lay()
    {
        var who = new Traveller(_run, _pack ?? SampleContent.StarterPack, DrinkPotion);
        var road = new Road(who, (p, x, y, w, h) => p.Put(_scroll, x, y, w, h), OpenBackpack) { View = _others?.Invoke().View, Me = _others?.Invoke().Me ?? 0, Pictures = _pictures, TogglePictures = ShowPictures };
        var laid = PaperView.Of(p => RunRoad.Page(p, road));
        int at = _laid is null ? Children.Count : Children.IndexOf(_laid);          // over the ground, under what is open on the page
        if (_laid is not null) Children.Remove(_laid);
        Children.Insert(at, _laid = laid);
        if (IsLoaded && _popup is null && !IsKeyboardFocusWithin) Focus();          // the button that had the keys is gone
    }

    private UIElement? _laid;

    /// <summary>How wide and how tall the map is drawn, before it is fitted to the window's width.</summary>
    private double CanvasWidth => (Columns - 1) * ColumnWidth + 2 * PadX;
    private static double CanvasHeight => (MapMaker.BossRow - 1) * RowHeight + BossSize + 2 * PadY;

    /// <summary>The centre of a place on the map as drawn: the boss row at the top, row 1 at the bottom (row 0 is the road's start, one row under row 1).</summary>
    private Point CentreOf(int row, int column) => new(PadX + column * ColumnWidth, PadY + BossSize / 2 + (MapMaker.BossRow - row) * RowHeight);

    /// <summary>Drawn by hand: no place stands quite in line.</summary>
    private Point CentreOf(MapNode n)
    {
        var c = CentreOf(n.Row, n.Column);
        return NewLook.On && n.Kind != EventKind.Boss ? new Point(c.X + Math.Sin(n.Id * 12.9 + n.Row) * 24, c.Y + Math.Sin(n.Id * 7.3 + n.Column) * 9) : c;
    }

    private Canvas DrawMap()
    {
        var canvas = new Canvas { Width = CanvasWidth, Height = CanvasHeight };
        Point Centre(MapNode n) => CentreOf(n);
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
                if (NewLook.On)
                {
                    var (colour, wide, dash) = PageLook.Road(taken, open);
                    canvas.Children.Add(new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, StrokeThickness = wide, Stroke = Theme.Brush(colour), StrokeDashArray = new DoubleCollection { dash / wide, dash * .8 / wide } });
                    continue;
                }
                canvas.Children.Add(new Line
                {
                    X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, StrokeThickness = taken || open ? 8 : 5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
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
        if (NewLook.On && _run.Map.Nodes.FirstOrDefault(n => n.Id == _run.At) is { } stands)      // the wizard beside the place they are at
        {
            var me = new WizardFigure { Width = 94, Height = 150 };
            me.Set(_run.School, Palette.SchoolColour(_run.School), Facing.Away, Pose.Stand);
            Canvas.SetLeft(me, Centre(stands).X - NodeSize / 2 - 76);
            Canvas.SetTop(me, Centre(stands).Y + NodeSize / 2 - 146);
            canvas.Children.Add(me);
        }
        return canvas;
    }

    private FrameworkElement Node(MapNode node, double size, bool clickable, bool done, bool here)
    {
        var inner = new Grid();
        inner.Children.Add(RunParts.Picture(node.Kind, _run.School, size * (NewLook.On ? 0.64 : 0.56), dim: NewLook.On ? done : !clickable).With(p => { p.HorizontalAlignment = HorizontalAlignment.Center; p.VerticalAlignment = VerticalAlignment.Top; p.Margin = new Thickness(0, size * 0.03, 0, 0); }));
        // The level sits inside the circle, under the drawing, so no two nodes of a column touch.
        inner.Children.Add(new TextBlock
        {
            Text = $"Lv {node.Level}", FontFamily = Theme.Body, FontSize = size * 0.22, FontWeight = FontWeights.Bold, Foreground = Theme.Brush(NewLook.On ? Palette.Paper : clickable ? Sketch.Letters : Sketch.LettersDim),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, size * 0.06), IsHitTestVisible = false,
        });
        if (done)
            inner.Children.Add(new TextBlock
            {
                Text = "✓", FontSize = size * 0.4, FontWeight = FontWeights.Bold, Foreground = Theme.Brush(Palette.Gold), HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -size * 0.06, 2, 0), IsHitTestVisible = false,
            });
        var holder = new StickerBorder
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Child = inner, BorderThickness = new Thickness(clickable ? 5 : 3),
            Background = clickable ? Theme.Brush("#3c7a7b") : Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.7),
            BorderBrush = Theme.Brush(here ? Sketch.Edge : clickable ? Sketch.RimOver : "#3a6e6f"), Opacity = done ? 0.7 : clickable || here ? 1 : 0.85,
            Cursor = clickable ? Cursors.Hand : Cursors.Arrow,
        };
        if (NewLook.On)
        {
            (holder.Exact, holder.Background, holder.BorderBrush, holder.Opacity, holder.CornerRadius) = (true, Theme.Brush(PageLook.Spot(clickable, done)), null, 1, new CornerRadius(size * .24));
            if (clickable) inner.Children.Add(new TextBlock { Text = "!", FontFamily = Theme.Heading, FontSize = size * .46, FontWeight = FontWeights.Bold, Foreground = Theme.Brush("#d8432a"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -size * .1, size * .04, 0), IsHitTestVisible = false });
        }
        holder.ToolTip = $"{RunParts.KindName(node.Kind)}, level {node.Level}{(done ? " (done)" : clickable ? "" : "")}";
        AutomationProperties.SetAutomationId(holder, $"MapNode_{node.Id}");
        AutomationProperties.SetName(holder, $"{RunParts.KindName(node.Kind)} level {node.Level}{(clickable ? ", open" : "")}");
        holder.MouseLeftButtonDown += (_, e) => { Enter(node.Id); e.Handled = true; };
        return holder;
    }

    private bool _pictures;          // [task 7.9] a run with others: the list of the room pictures is open, in the place of the board of the others

    internal void ShowPictures()
    {
        _pictures = !_pictures;
        ReloadSide();
    }

    private Border Side()
    {
        var stack = new StackPanel();
        var me = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        me.Children.Add(SceneBackdrop.Medallion(_run.School, 40).With(m => m.Margin = new Thickness(0, 0, 10, 0)));
        me.Children.Add(PageParts.Text($"{Palette.SchoolName(_run.School)} wizard", 22, Palette.Paper, bold: true).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        stack.Children.Add(me);
        stack.Children.Add(RunParts.Words($"Level {_run.Level}", 20, Sketch.Letters, 2));
        var lines = new StackPanel();
        lines.Children.Add(RunParts.Words($"Health {_run.Health} of {RunParts.MaxHealth(_run)}", 18, Palette.Paper, 2));
        if (!_run.ManaOff) lines.Children.Add(RunParts.Words(RunParts.Mana(_run, _pack), 18, Palette.Paper, 2));
        lines.Children.Add(RunParts.Words($"{_run.Gold} gold", 18, Palette.Paper, 2));
        stack.Children.Add(RunParts.Beside(lines, RunParts.Potion(_run, _pack, DrinkPotion)));
        stack.Children.Add(RunParts.Words($"{Runs.CardsOwned(_run)} cards in your collection", 16, PageParts.Quiet, 14));

        var pack = PageParts.Button("Backpack", "Backpack", OpenBackpack, primary: true);
        pack.HorizontalAlignment = HorizontalAlignment.Left;
        pack.Margin = new Thickness(0, 0, 0, 14);
        stack.Children.Add(pack);
        if (_sideExtra is not null)          // [task 7.9] the others' board has the place of the list of the room pictures: this opens it
        {
            var open = PageParts.Button(_pictures ? "Back to the others" : "What the pictures mean", "MapPictures", ShowPictures);
            (open.FontSize, open.Padding, open.HorizontalAlignment, open.Margin) = (15, new Thickness(12, 2, 12, 3), HorizontalAlignment.Left, new Thickness(0, -6, 0, 10));
            stack.Children.Add(open);
        }

        if (!_pictures && _sideExtra?.Invoke() is { } extra) stack.Children.Add(extra);
        stack.Children.Add(PageParts.Text("The way", 18, Sketch.Letters, bottom: 4, bold: true));
        stack.Children.Add(RunParts.Words(_run.At is null ? "Pick one of the open places on the bottom row." : Runs.NextNodes(_run).Count == 0
            ? "The floor is done." : "Pick one of the places your road leads to now.", 15, PageParts.Quiet, 10));
        foreach (var kind in _sideExtra is null || _pictures ? new[] { EventKind.Duel, EventKind.PvPDuel, EventKind.Mystery, EventKind.Bazaar, EventKind.Campfire, EventKind.Treasure, EventKind.Dungeon, EventKind.Boss } : Array.Empty<EventKind>())
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) };
            line.Children.Add(RunParts.Picture(kind, _run.School, 34).With(p => p.Margin = new Thickness(0, 0, 8, 0)));
            line.Children.Add(PageParts.Text(RunParts.KindName(kind), 15, Palette.Paper).With(t => t.VerticalAlignment = VerticalAlignment.Center));
            stack.Children.Add(line);
        }
        // [E9] a run with others adds its own board under the numbers: it may be taller than the window, so the side then scrolls (a solo run's side is as it was, no scroller)
        return RunParts.Board(_sideExtra is null ? stack : new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, new Thickness(8, 4, 8, 4));
    }

    /// <summary>The nodes as drawn, for a test.</summary>
    internal IReadOnlyList<MapNodeView> Nodes => _nodes;

    /// <summary>How far the map is scrolled down from its top, in screen pixels (for a test; the bar and the wheel move it).</summary>
    internal double ScrollOffset => _scroll.VerticalOffset;
    /// <summary>The furthest the map scrolls (the bottom of the map in view).</summary>
    internal double ScrollMost => _scroll.ScrollableHeight;
    /// <summary>The window onto the map, in the map box's own coordinates (the same as <see cref="NodeRect"/> uses).</summary>
    internal Rect ViewRect => new(0, 0, _scroll.ViewportWidth, _scroll.ViewportHeight);
    /// <summary>Where a place is, in the same coordinates as <see cref="ViewRect"/>: in view when it lies inside that.</summary>
    internal Rect NodeRect(int nodeId)
    {
        var element = _nodes.First(n => n.Node.Id == nodeId).Element;
        return element.TransformToAncestor(_scroll).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
    }
    /// <summary>True when the whole of the place is in the window onto the map.</summary>
    internal bool InView(int nodeId) { var (v, r) = (ViewRect, NodeRect(nodeId)); return r.Top >= v.Top - 0.5 && r.Bottom <= v.Bottom + 0.5 && r.Left >= v.Left - 0.5 && r.Right <= v.Right + 0.5; }
    /// <summary>Scrolls as the bar or the wheel would, to this offset (held between 0 and <see cref="ScrollMost"/>).</summary>
    internal void ScrollTo(double offset)
    {
        _scroll.ScrollToVerticalOffset(offset);
        _scroll.UpdateLayout();
    }

    /// <summary>The window onto the map: a ScrollViewer (the wheel and the bar are WPF's own) that, the first time it has a size, scrolls to follow the player.</summary>
    private sealed class MapScroll(double mapWidth) : ScrollViewer
    {
        private double? _followBottom;

        /// <summary>The map's y (as drawn, before it is fitted to the width) that is to be the bottom edge of the view once there is a view.</summary>
        public void Follow(double bottom) => _followBottom = bottom;

        protected override Size ArrangeOverride(Size arrangeSize)
        {
            var size = base.ArrangeOverride(arrangeSize);
            if (_followBottom is { } bottom && arrangeSize.Height > 0 && arrangeSize.Width > SystemParameters.VerticalScrollBarWidth)
            {
                // The viewport's own numbers are not out until the layout is over, so work from the size given: the bar takes its width off the map's, and the map is fitted to what is left.
                _followBottom = null;
                double scale = Math.Min(1, (arrangeSize.Width - SystemParameters.VerticalScrollBarWidth) / mapWidth);
                ScrollToVerticalOffset(Math.Max(0, bottom * scale - arrangeSize.Height));
            }
            return size;
        }
    }

    /// <summary>A click on a node: goes on only if the node is one of the open ones.</summary>
    internal void Enter(int nodeId)
    {
        if (_popup is not null || !_next.Contains(nodeId)) return;
        NodeChosen?.Invoke(_run.Map.Nodes.First(n => n.Id == nodeId));
    }

    /// <summary>[user 2026-12-22] A click on the bottles. In a run with others it travels, and the newer run comes back (<see cref="ShowRun"/>).</summary>
    internal void DrinkPotion()
    {
        if (_party?.Drink is { } travels) { travels(); return; }
        ShowRun(RunPotion.Drink(_run, _pack ?? SampleContent.StarterPack));
        RunChanged?.Invoke(_run);
    }

    public void Heard(Settings now)
    {
        (_speed, _addWon, _keepCopy, _equipGear) = (now.Speed, now.AddWonCardsToDeck, now.KeepRunSaveCopyAtEveryRewardPick, now.EquipNewGear);
        _popup?.Heard(now);
    }

    internal bool BackpackOpen => _popup is not null;
    internal BackpackPopup? Popup => _popup;

    /// <summary>Opens the backpack over the map, on the tab asked.</summary>
    internal void OpenBackpack() => OpenBackpack(BackpackPopup.Tab.Gear);

    internal void OpenBackpack(BackpackPopup.Tab tab)
    {
        if (_popup is not null) return;
        var popup = new BackpackPopup(_run, _speed, tab, _pack, _addWon, _keepCopy, _equipGear, _party) { Save = () => Save?.Invoke() ?? false, Online = Online };
        popup.Closed += CloseBackpack;
        popup.RunChanged += r =>
        {
            // The gear changed the wizard (its health at most): the side board says so; the map itself does not change.
            _run = r;
            ReloadSide();
            RunChanged?.Invoke(r);
        };
        popup.DeckEditWanted += () => DeckEditWanted?.Invoke();
        popup.QuitWanted += () => SaveQuitWanted?.Invoke();
        popup.EndRunWanted += () => EndRunWanted?.Invoke();
        popup.SpeedChosen += s => { _speed = s; SpeedChosen?.Invoke(s); };
        popup.AddWonChosen += on => { _addWon = on; AddWonChosen?.Invoke(on); };
        popup.KeepCopyChosen += on => { _keepCopy = on; KeepCopyChosen?.Invoke(on); };
        popup.EquipGearChosen += on => { _equipGear = on; EquipGearChosen?.Invoke(on); };
        SetRowSpan(popup, Math.Max(1, RowDefinitions.Count));
        _popup = popup;
        Children.Add(popup);
        popup.Loaded += (_, _) => popup.Focus();
    }

    /// <summary>Draws the side board again (the wizard's numbers and, in a multiplayer run, its extra board): the run changed, or the extra board's words did.</summary>
    internal void ReloadSide()
    {
        if (NewLook.On) { Lay(); return; }
        _body.Children.Remove(_side);
        _side = Side();
        SetColumn(_side, 1);
        _body.Children.Add(_side);
    }

    private Canvas? _votes;

    /// <summary>[P1] A co-op party's vote for the next room: a small head and the name of each voter under the room they voted for (two to a line when several chose the same room), mine outlined.
    /// Redrawn whenever the lobby tells a view (a vote came in or was changed); a view without votes clears them. Display only: the host resolves the road.</summary>
    internal void ShowVotes(RogueView view, int myId)
    {
        if (_votes is not null) _canvas.Children.Remove(_votes);
        _votes = new Canvas { Width = CanvasWidth, Height = CanvasHeight, IsHitTestVisible = false };
        foreach (var (nodeId, voters) in RogueScreens.VotersByRoom(view))
        {
            if (_run.Map.Nodes.FirstOrDefault(n => n.Id == nodeId) is not { } node) continue;
            var c = CentreOf(node);
            double half = (node.Kind == EventKind.Boss ? BossSize : NodeSize) / 2;
            // Under the room, in the gap between its row and the row below, a little over its rim so it plainly belongs to it: two markers to a line, centred on the room.
            var stack = new StackPanel { Width = VoteWidth };
            for (int i = 0; i < voters.Count; i += 2)
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                foreach (var who in voters.Skip(i).Take(2)) line.Children.Add(RogueScreens.VoteMarker(who, who.Id == myId));
                stack.Children.Add(line);
            }
            Canvas.SetLeft(stack, c.X - VoteWidth * VoteScale / 2);
            Canvas.SetTop(stack, c.Y + half - 9);
            if (NewLook.On) stack.LayoutTransform = new ScaleTransform(VoteScale, VoteScale);
            _votes.Children.Add(stack);
        }
        _canvas.Children.Add(_votes);
    }

    /// <summary>[F2/V9] A party run's lobby told a newer run (a piece put on or off came back, the gold moved): the side board and the backpack, when it is open, show it.</summary>
    internal void ShowRun(Run run)
    {
        _run = run;
        ReloadSide();
        _popup?.Refresh(run);
    }

    private void CloseBackpack()
    {
        if (_popup is null) return;
        Children.Remove(_popup);
        _popup = null;
        Focus();
    }
}
