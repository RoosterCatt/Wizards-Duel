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
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>One node of the map as drawn: the node, its board (a tap on it is a click on the node), and whether a click on it goes anywhere.</summary>
internal sealed record MapNodeView(MapNode Node, Tappable Element, bool Clickable);

/// <summary>
/// The map of a floor, Slay-the-Spire style: the first row at the bottom, the boss at the top. Only the nodes <see cref="Runs.NextNodes"/> names can be
/// entered; nodes already done and nodes off the path are drawn dimmer and do nothing. The page shows the run and asks; the router runs the event.
/// The Backpack board opens <see cref="BackpackPopup"/> over the map. The Gl2D twin of the WPF <c>RunMapPage</c>.
/// <para>Where the toolkit has no twin of what WPF uses: the map is a canvas in a <see cref="MapView"/> (the toolkit's <see cref="ScrollViewer"/> has no way to be put at an offset, which
/// following the player needs): taller than the room, it scrolls by the wheel and a bar, is shrunk to the width when the window is narrower than it (WPF's DownOnly Viewbox), and opens
/// where the player is. The roads are one element of their own (there is no <c>Line</c>), a done node's tick is a drawn mark (the toolkit's text has no check sign), and the side board shrinks
/// through a <see cref="ScaleBox"/> in a short window.</para>
/// </summary>
internal sealed class RunMapPage : ScreenPage
{
    // Every size here is [ours] (0.8.4.2 C6 W-map, user: "events larger ... map scrolls up to the boss"), the same as the WPF page: about twice the first map's, the rows far enough apart that two rows never touch.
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
    private const double SideWidth = 340;

    private RogueRun _run;
    private readonly ContentPack? _pack;
    private readonly ScaleBox _side;
    private PlaySpeed _speed;
    private bool _addWon;
    private bool _keepCopy;
    private bool _equipGear;
    private readonly List<MapNodeView> _nodes = new();
    private readonly HashSet<int> _next;
    private BackpackPopup? _popup;

    /// <summary>The player chose a node they may enter.</summary>
    public event Action<MapNode>? NodeChosen;
    public event Action? Closed;
    /// <summary>The backpack's wishes, passed on as they are.</summary>
    public event Action? DeckEditWanted;
    public event Action? SaveQuitWanted;
    /// <summary>The backpack's End Run was confirmed (U17): the router gives the run up.</summary>
    public event Action? EndRunWanted;
    public event Action<PlaySpeed>? SpeedChosen;
    /// <summary>The backpack's setting "Add won cards to my deck" was changed (P1 note 7): the router saves it.</summary>
    public event Action<bool>? AddWonChosen;
    /// <summary>The backpack's setting "Equip new gear" was changed (U38): the router saves it.</summary>
    public event Action<bool>? EquipGearChosen;
    /// <summary>The backpack's setting "Keep a copy of the run save at every reward pick" was changed (U40): the router saves it.</summary>
    public event Action<bool>? KeepCopyChosen;
    /// <summary>The backpack changed the gear: the run as it is now (the router keeps and saves it).</summary>
    public event Action<RogueRun>? RunChanged;
    /// <summary>The router's save of the run (the backpack's Save).</summary>
    public Func<bool>? Save { get; set; }
    /// <summary>A run with others: what the backpack's Save tab says instead of its buttons (<see cref="RunWords.OnlineSave"/>).</summary>
    public string? Online { get; init; }

    private readonly BackpackPopup.Party? _party;      // [F2/V9] a co-op party run: the backpack opens on the wizard of the view, and a gear change travels; null = a solo or competitive run
    private readonly Func<Element>? _sideExtra;        // [E9] a multiplayer run's own board under the wizard's numbers (the scoreboard and boon, or the party); null = a solo run's side, as it always was

    /// <param name="sideExtra">[E9] Makes the extra board a multiplayer run shows in the side (a fresh one each time the side is drawn, <see cref="ReloadSide"/>); null = none, as in a solo run.</param>
    /// <param name="party">[F2/V9] The party backpack: what a gear change calls so it travels to the others (a co-op run); null = a solo or competitive run.</param>
    public RunMapPage(RogueRun run, PlaySpeed speed, ContentPack? pack = null, bool addWonToDeck = true, bool keepRunSaveCopies = false, bool equipNewGear = true, Func<Element>? sideExtra = null, BackpackPopup.Party? party = null)
    {
        (_run, _speed, _pack, _addWon, _keepCopy, _equipGear, _sideExtra, _party) = (run, speed, pack, addWonToDeck, keepRunSaveCopies, equipNewGear, sideExtra, party);
        _next = Runs.NextNodes(run).Select(n => n.Id).ToHashSet();

        var body = new Grid { Margin = new Thickness(8, 0, 8, 8) };
        body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        body.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(SideWidth)));
        // Where the view goes on opening: the place the player stands on (the start: under row 1), a little road behind it at the bottom, the road ahead above.
        int hereRow = _run.At is { } at ? _run.Map.Nodes.FirstOrDefault(n => n.Id == at)?.Row ?? 0 : 0;
        _view = new MapView(_mapCanvas = DrawMap(), CanvasWidth, CanvasHeight, CentreOf(hereRow, 0).Y + FollowBelow) { Margin = new Thickness(8, 4, 8, 4) };
        if (!NewLook.On) body.Children.Add(_view);
        var side = _side = ScaleBox.DownOnly();
        side.Child = Side();
        Grid.SetColumn(side, 1);
        body.Children.Add(side);

        Background = LookPage.Of(PageGrounds.Road);
        if (NewLook.On)
        {
            _view.Margin = new Thickness(0);
            Lay();
            return;
        }
        RunParts.Rows(Body, RunParts.Head($"Floor {run.Arc}", null), body);
    }

    protected override void Leave() => Closed?.Invoke();

    private readonly MapView _view;
    /// <summary>The Backpack board.</summary>
    internal ActionButton BackpackButton { get; private set; } = null!;

    private readonly Func<(RogueView View, int Me)>? _others;
    /// <summary>[new look] A run with others: what they do, and who of them this player is.</summary>
    public Func<(RogueView View, int Me)>? Others { get => _others; init { _others = value; if (NewLook.On) Lay(); } }

    /// <summary>[new look] The map and what stands beside it (<see cref="RunRoad"/>), built again when the run or the others change; the map itself stays.</summary>
    private void Lay()
    {
        var who = new Traveller(_run, _pack ?? SampleContent.StarterPack, DrinkPotion);
        var road = new Road(who, (p, x, y, w, h) => p.Put(_view, x, y, w, h), OpenBackpack) { View = _others?.Invoke().View, Me = _others?.Invoke().Me ?? 0, Pictures = _pictures, TogglePictures = ShowPictures };
        var laid = PaperView.Of(p => RunRoad.Page(p, road), out var made);
        (Laid, BackpackButton, PicturesButton) = (made, made.Buttons["Backpack"], made.Buttons.GetValueOrDefault("MapPictures"));
        if (_laid is not null) Body.Children.Remove(_laid);
        Body.Children.Insert(0, _laid = laid);
        OwnerHost?.InvalidateLayout();
    }

    private Element? _laid;
    /// <summary>The parts of the page in the new look, by the ids of the Windows version.</summary>
    internal PaperView? Laid { get; private set; }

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
        var roads = new Roads { Width = canvas.Width, Height = canvas.Height };
        var faint = GlTheme.Blend("#4b7f80", Palette.Felt, 0.8);       // WPF draws it at 0.8 opacity over the felt
        foreach (var from in _run.Map.Nodes)
            foreach (int id in from.Next)
            {
                var to = byId[id];
                bool taken = done.Contains(from.Id) && done.Contains(to.Id);
                bool open = !taken && ((_run.At is null && from.Row == 0) || _run.At == from.Id) && _next.Contains(to.Id);
                if (NewLook.On)
                {
                    var (colour, wide, dash) = PageLook.Road(taken, open);
                    roads.Add(Centre(from), Centre(to), new Pen(GlTheme.Brush(colour), wide, LineCap.Flat, LineJoin.Round), dash);
                    continue;
                }
                var pen = new Pen(taken ? GlTheme.Brush(Sketch.Rim) : open ? GlTheme.Brush(Sketch.Edge) : faint, taken || open ? 8 : 5, LineCap.Round, LineJoin.Round);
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

    private Tappable Node(MapNode node, double size, bool clickable, bool done, bool here)
    {
        var inner = new Grid();
        var picture = RunParts.Picture(node.Kind, _run.School, size * (NewLook.On ? 0.64 : 0.56), dim: NewLook.On ? done : !clickable);
        (picture.HorizontalAlignment, picture.VerticalAlignment, picture.Margin) = (HorizontalAlignment.Center, VerticalAlignment.Top, new Thickness(0, size * 0.03, 0, 0));
        inner.Children.Add(picture);
        // The level sits inside the circle, under the drawing, so no two nodes of a column touch.
        var level = PageParts.Label($"Lv {node.Level}", size * 0.22, clickable || NewLook.On ? Sketch.Letters : Sketch.LettersDim, bold: true);
        (level.HorizontalAlignment, level.VerticalAlignment, level.Margin, level.IsHitTestVisible) = (HorizontalAlignment.Center, VerticalAlignment.Bottom, new Thickness(0, 0, 0, size * 0.06), false);
        if (NewLook.On) (level.MayBeCut, level.Foreground) = (false, GlTheme.Paper);
        inner.Children.Add(level);
        if (done) inner.Children.Add(new DoneMark(size * 0.34));
        // Its colours are set here, not when it is drawn, so a click can find it before the first frame.
        var place = new Place
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Child = inner, BorderThickness = new Thickness(clickable ? 5 : 3),
            Background = clickable ? GlTheme.Brush("#3c7a7b") : GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.7),
            BorderBrush = GlTheme.Brush(here ? Sketch.Edge : clickable ? Sketch.RimOver : "#3a6e6f"), Opacity = done ? 0.7 : clickable || here ? 1 : 0.85,
            ToolTip = $"{RunParts.KindName(node.Kind)}, level {node.Level}{(done ? " (done)" : "")}",
            Enter = () => Enter(node.Id),
        };
        if (!NewLook.On) return place;
        (place.Exact, place.Background, place.BorderBrush, place.Opacity, place.CornerRadius) = (true, GlTheme.Brush(PageLook.Spot(clickable, done)), null, 1, new CornerRadius(size * .24));
        if (clickable)
        {
            var mark = PageParts.Label("!", size * .46, "#d8432a", bold: true);
            (mark.HorizontalAlignment, mark.VerticalAlignment, mark.Margin, mark.IsHitTestVisible) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, -size * .1, size * .04, 0), false);
            inner.Children.Add(mark);
        }
        return place;
    }

    private bool _pictures;          // [task 7.9] a run with others: the list of the room pictures is open, in the place of the board of the others
    internal ActionButton? PicturesButton { get; private set; }

    internal void ShowPictures()
    {
        _pictures = !_pictures;
        ReloadSide();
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
        var lines = new StackPanel();
        lines.Children.Add(RunParts.Words($"Health {_run.Health} of {RunParts.MaxHealth(_run)}", 18, Palette.Paper, 2));
        if (!_run.ManaOff) lines.Children.Add(RunParts.Words(RunParts.Mana(_run, _pack), 18, Palette.Paper, 2));
        lines.Children.Add(RunParts.Words($"{_run.Gold} gold", 18, Palette.Paper, 2));
        stack.Children.Add(RunParts.Beside(lines, PotionButton = RunParts.Potion(_run, _pack, DrinkPotion)));
        stack.Children.Add(RunParts.Words($"{Runs.CardsOwned(_run)} cards in your collection", 16, PageParts.Quiet, 14));

        BackpackButton = PageParts.Button("Backpack", OpenBackpack, primary: true);
        BackpackButton.HorizontalAlignment = HorizontalAlignment.Left;
        BackpackButton.Margin = new Thickness(0, 0, 0, 14);
        stack.Children.Add(BackpackButton);
        if (_sideExtra is not null)          // [task 7.9] the others' board has the place of the list of the room pictures: this opens it
        {
            var open = PicturesButton = PageParts.Button(_pictures ? "Back to the others" : "What the pictures mean", ShowPictures);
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

    /// <summary>How far the map is scrolled down from its top, in screen pixels (for a test; the bar and the wheel move it).</summary>
    internal double ScrollOffset => _view.Offset;
    /// <summary>The furthest the map scrolls (the bottom of the map in view).</summary>
    internal double ScrollMost => _view.Most;
    /// <summary>The thumb of the bar on the screen, as last drawn (empty before the first frame, or when the map fits).</summary>
    internal Rect BarThumb => _view.ThumbRect.IsEmpty ? _view.ThumbRect : Seen(_view.ThumbRect);
    /// <summary>The window onto the map, on the screen (the same coordinates as <see cref="NodeRect"/>).</summary>
    internal Rect ViewRect => Seen(_view.Viewport);

    /// <summary>A place in the view as it is on the screen: the page around it may be made smaller.</summary>
    private Rect Seen(Rect r)
    {
        var (all, own) = (HoverTip.OnScreen(_view), _view.RenderBounds);
        double k = own.Width > 0 ? all.Width / own.Width : 1;
        return new Rect(all.X + (r.X - own.X) * k, all.Y + (r.Y - own.Y) * k, r.Width * k, r.Height * k);
    }
    /// <summary>Where a place is on the screen: in view when it lies inside <see cref="ViewRect"/>.</summary>
    internal Rect NodeRect(int nodeId) => HoverTip.OnScreen(_nodes.First(n => n.Node.Id == nodeId).Element);
    /// <summary>True when the whole of the place is in the window onto the map.</summary>
    internal bool InView(int nodeId) { var (v, r) = (ViewRect, NodeRect(nodeId)); return r.Top >= v.Top - 0.5 && r.Bottom <= v.Bottom + 0.5 && r.Left >= v.Left - 0.5 && r.Right <= v.Right + 0.5; }
    /// <summary>Scrolls as the bar or the wheel would, to this offset (held between 0 and <see cref="ScrollMost"/>) at the next layout.</summary>
    internal void ScrollTo(double offset) => _view.ScrollTo(offset);

    /// <summary>A click on a node: goes on only if the node is one of the open ones.</summary>
    internal void Enter(int nodeId)
    {
        if (_popup is not null || !_next.Contains(nodeId)) return;
        NodeChosen?.Invoke(_run.Map.Nodes.First(n => n.Id == nodeId));
    }

    private Canvas? _votes;
    private Canvas? _mapCanvas;

    /// <summary>[P1] A co-op party's vote for the next room: a small head and the name of each voter under the room they voted for (two to a line when several chose the same room), mine outlined.
    /// Redrawn whenever the lobby tells a view (a vote came in or was changed); a view without votes clears them. Display only: the host resolves the road.</summary>
    internal void ShowVotes(RogueView view, int myId)
    {
        if (_mapCanvas is null) return;
        if (_votes is not null) _mapCanvas.Children.Remove(_votes);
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
                foreach (var who in voters.Skip(i).Take(2)) line.Children.Add(RogueScreens.VoteMarkerFor(who, who.Id == myId));
                stack.Children.Add(line);
            }
            Element marks = NewLook.On ? new PartScale(stack, PartScale.Fixed(VoteScale)) : stack;
            Canvas.SetLeft(marks, c.X - VoteWidth * VoteScale / 2);
            Canvas.SetTop(marks, c.Y + half - 9);
            _votes.Children.Add(marks);
        }
        _mapCanvas.Children.Add(_votes);
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>[P1] The markers as drawn, for a test.</summary>
    internal IReadOnlyList<VoteMarker> Votes => _votes is null ? Array.Empty<VoteMarker>() : MarkersIn(_votes).ToArray();

    private static IEnumerable<VoteMarker> MarkersIn(Element e) => e is VoteMarker m ? new[] { m } : e.VisualChildren.SelectMany(MarkersIn);

    /// <summary>[F2/V9] A party run's wizard as Play has it now (the view is built from the session, which a taken piece or a travelled equip changes): the next backpack opens on it. Not while the backpack is
    /// open: it holds its own copy and says the changes itself.</summary>
    internal void SyncRun(RogueRun run)
    {
        if (_popup is null) _run = run;
    }

    /// <summary>Draws the side board again (the wizard's numbers and, in a multiplayer run, its extra board): the run changed, or the extra board's words did.</summary>
    internal void ReloadSide()
    {
        if (NewLook.On) { Lay(); return; }
        _side.Child = Side();
        OwnerHost?.InvalidateLayout();
    }

    internal ActionButton? PotionButton { get; private set; }

    /// <summary>[user 2026-12-22] A click on the bottles. In a run with others it travels, and the newer run comes back (<see cref="SyncRun"/>).</summary>
    internal void DrinkPotion()
    {
        if (_party?.Drink is { } travels) { travels(); return; }
        SyncRun(RunPotion.Drink(_run, _pack ?? SampleContent.StarterPack));
        ReloadSide();
        RunChanged?.Invoke(_run);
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
        _popup = popup;
        popup.ShowOver(Body);
    }

    internal override void Heard(Settings now)
    {
        (_speed, _addWon, _keepCopy, _equipGear) = (now.Speed, now.AddWonCardsToDeck, now.KeepRunSaveCopyAtEveryRewardPick, now.EquipNewGear);
        _popup?.Heard(now);
    }

    private void CloseBackpack()
    {
        if (_popup is not { } popup) return;
        _popup = null;
        popup.Dismiss(Body);
    }

    /// <summary>
    /// The window onto the map: the canvas (<c>natural</c> size) fitted to the width when the room is narrower (never made bigger), scrolled down by <see cref="Offset"/> screen pixels, with a wheel
    /// and a bar on the right (drag the thumb, or click the track). The first time it has a size it scrolls so that <c>followBottom</c> (a y of the canvas as drawn) is the bottom edge of the view.
    /// Hits are only taken inside the window (the content scrolled out of it must not catch a click meant for the head of the page) and are mapped back through the scale.
    /// </summary>
    private sealed class MapView : Element
    {
        private const double BarWidth = 14, WheelStep = 80;            // [ours]: a notch of the wheel is a little over half a row
        private static SolidColorBrush Track => GlTheme.Brush(NewLook.On ? PageLook.Groove : "#5a3a16");
        private static SolidColorBrush Thumb => GlTheme.Brush(NewLook.On ? PageLook.Grip : "#9c8248");
        private readonly Canvas canvas;
        private readonly Size natural;
        private double? followBottom;
        private double k = 1, viewW, viewH;
        private bool dragging;
        private double dragFrom, dragOffset;
        private Rect thumb;

        public MapView(Canvas canvas, double width, double height, double followBottom)
        {
            this.canvas = canvas;
            natural = new Size(width, height);
            this.followBottom = followBottom;
            AddChild(canvas);
        }

        public double Offset { get; private set; }
        public Rect ThumbRect => thumb;
        public double Most => Math.Max(0, natural.Height * k - viewH);
        /// <summary>The window onto the map, without the bar.</summary>
        public Rect Viewport => new(RenderBounds.X, RenderBounds.Y, viewW, viewH);

        public override Rect? ClipToBounds => new Rect(RenderBounds.X, RenderBounds.Y, RenderBounds.Width, viewH);

        public void ScrollTo(double offset)
        {
            Offset = Math.Clamp(offset, 0, Most);
            OwnerHost?.InvalidateLayout();
        }

        protected override Size MeasureOverride(Size available)
        {
            canvas.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return new Size(double.IsInfinity(available.Width) ? natural.Width + BarWidth : available.Width, double.IsInfinity(available.Height) ? natural.Height : available.Height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            (viewW, viewH) = (Math.Max(0, finalSize.Width - BarWidth), finalSize.Height);
            k = viewW > 0 ? Math.Clamp(viewW / natural.Width, 0.1, 1) : 1;      // a Viewbox that is DownOnly, for the width only
            if (followBottom is { } bottom && viewH > 0)
            {
                followBottom = null;
                Offset = bottom * k - viewH;
            }
            Offset = Math.Clamp(Offset, 0, Most);
            canvas.RenderTransform = Math.Abs(k - 1) < 1e-9 ? null : Matrix2D.Scale((float)k, (float)k);
            double x = RenderBounds.X + Math.Max(0, (viewW - natural.Width * k) / 2);
            canvas.Arrange(new Rect(x, RenderBounds.Y - Offset, natural.Width, natural.Height));
            return finalSize;
        }

        public override void OnRender(DrawingContext dc)
        {
            double content = natural.Height * k;
            if (content <= viewH) { thumb = default; return; }
            double trackX = RenderBounds.X + viewW;
            dc.DrawRectangle(Track, null, new Rect(trackX, RenderBounds.Y, BarWidth, viewH));
            double thumbH = Math.Max(24, viewH * viewH / content);
            thumb = new Rect(trackX + 2, RenderBounds.Y + (Most > 0 ? Offset / Most * (viewH - thumbH) : 0), BarWidth - 4, thumbH);
            dc.DrawRoundedRectangle(Thumb, null, thumb, 4, 4);
        }

        public override Element? HitTest(Point p)
        {
            if (Visibility != Visibility.Visible || !IsHitTestVisible || !new Rect(RenderBounds.X, RenderBounds.Y, RenderBounds.Width, viewH).Contains(p)) return null;
            if (p.X < RenderBounds.X + viewW)
            {
                double ox = canvas.RenderBounds.X, oy = canvas.RenderBounds.Y;
                if (canvas.HitTest(new Point(ox + (p.X - ox) / k, oy + (p.Y - oy) / k)) is { } hit && !ReferenceEquals(hit, canvas)) return hit;
            }
            return this;                                                  // the bar and the free ground between the places are the view's own: the wheel and the bar work anywhere over it
        }

        public override void OnMouseWheel(MouseWheelEventArgs e)
        {
            ScrollTo(Offset - e.Delta * WheelStep);
            e.Handled = true;
        }

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button != MouseButton.Left || PartScale.Local(this, e.Position).X < RenderBounds.X + viewW || Most <= 0) return;
            if (thumb.IsEmpty || !thumb.Contains(PartScale.Local(this, e.Position)))              // a click on the track puts the thumb's middle there
            {
                double travel = Math.Max(1, viewH - Math.Max(24, viewH * viewH / (natural.Height * k)));
                ScrollTo((PartScale.Local(this, e.Position).Y - RenderBounds.Y - thumb.Height / 2) / travel * Most);
            }
            (dragging, dragFrom, dragOffset) = (true, PartScale.Local(this, e.Position).Y, Offset);
            e.Handled = true;
        }

        public override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging) return;
            double travel = viewH - Math.Max(24, viewH * viewH / (natural.Height * k));
            if (travel > 0 && Most > 0) ScrollTo(dragOffset + (PartScale.Local(this, e.Position).Y - dragFrom) / travel * Most);
            e.Handled = true;
        }

        public override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (!dragging || e.Button != MouseButton.Left) return;
            dragging = false;
            e.Handled = true;
        }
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
        private readonly List<(Point From, Point To, Pen Pen, double Dash)> _lines = new();

        public Roads() => IsHitTestVisible = false;

        public void Add(Point from, Point to, Pen pen, double dash = 0) => _lines.Add((from, to, pen, dash));

        public override void OnRender(DrawingContext dc)
        {
            var b = RenderBounds;
            foreach (var (from, to, pen, dash) in _lines)
            {
                Point At(double t) => new(b.X + from.X + (to.X - from.X) * t, b.Y + from.Y + (to.Y - from.Y) * t);
                double all = Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));
                if (dash <= 0) dc.DrawLine(pen, At(0), At(1));
                else for (double at = 0; at < all; at += dash * 1.8) dc.DrawLine(pen, At(at / all), At(Math.Min(1, (at + dash) / all)));
            }
        }
    }
}
