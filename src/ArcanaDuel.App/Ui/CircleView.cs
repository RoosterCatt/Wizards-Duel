using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>The duelling circle: one large ring drawn in perspective, with every wizard standing on its own sigil disc laid
/// into the ring in the reference order (your side owns the bottom and left, theirs the top and right). Each wizard's
/// name/stat plate sits in the gutter on its side of the wide screen. The acting wizard's disc lights gold and a pointer
/// turns to it; targets glow; the chosen attack's preview stands in the middle. Clicking a wizard (disc, figure or plate)
/// picks it as a target; damage and heal numbers float up.</summary>
internal sealed class CircleView : Canvas
{
    private readonly RingLayer _ring = new();

    /// <summary>Where the ring stands (new look only): its floor has the colour of the place.</summary>
    internal void StandIn(Place place)
    {
        _ring.Felt = place.Felt;
        _ring.InvalidateVisual();
    }

    private readonly Canvas _floats = new();
    private readonly CastFxLayer _fx = new();
    private readonly System.Windows.Shapes.Path _pointer = new();
    private Rect _ringBox;
    private readonly List<Seat> _castPoses = new();

    private readonly Border _preview = new();
    private readonly StackPanel _previewBody = new();

    private readonly Dictionary<Seat, SigilDisc> _discs = new();
    private readonly Dictionary<Seat, WizardFigure> _figures = new();
    private readonly Dictionary<Seat, WizardBadge> _plates = new();
    private readonly Dictionary<Seat, WizardSigns> _signs = new();
    private readonly Dictionary<Seat, Rect> _discRects = new();
    private readonly Dictionary<Seat, Pose> _poses = new();
    // Pet places (item 8a, user's picture 2026-12-07): a wizard and the minion on its pet place share one slot, one plate in front and the other behind it
    // like a stacked card, a band of it showing under the front one. Keyed by the WIZARD's seat: the swap button of each pair, and the pairs whose minion is
    // in front now. Only what this screen shows.
    private readonly Dictionary<Seat, SwapArrow> _swaps = new();
    private readonly HashSet<Seat> _swapped = new();

    private IReadOnlyList<WizardChrome> _chromes = Array.Empty<WizardChrome>();
    private int _sideSize = 1;
    private int _sizeA = 1, _sizeB = 1;          // the places each side takes (they differ in 4 against 8)
    private bool Wide => CircleLayout.IsWide(_sideSize);

    private double _wideInset;
    /// <summary>Room kept free on the left and the right by a wide circle, for columns a page puts over it (start and end screens).</summary>
    public double WideInset
    {
        get => _wideInset;
        set { if (Math.Abs(value - _wideInset) < 0.5) return; _wideInset = Math.Max(0, value); Reposition(); }
    }
    private int _level = WizardLevels.Default;
    private IReadOnlyCollection<Seat> _targetable = Array.Empty<Seat>();
    private IReadOnlyCollection<Seat> _picked = Array.Empty<Seat>();
    private Seat? _acting;
    private (string Title, IReadOnlyList<string> Lines)? _previewContent;

    public event Action<Seat>? SeatClicked;
    /// <summary>A plate was clicked. Where nobody asks for it, that is a click on the place (<see cref="SeatClicked"/>).</summary>
    public event Action<Seat>? PlateClicked;
    /// <summary>Whose plate opens a page with all their numbers when it is clicked; null = nobody's.</summary>
    public Func<Seat, bool>? HasStats { get; set; }
    /// <summary>The Spells button of a minion's plate.</summary>
    public event Action<MinionKind>? MinionSpellsWanted;

    /// <summary>Signs come and go without any motion.</summary>
    public bool AtOnce { get; set; }

    /// <summary>What goes round a wizard moves on.</summary>
    public void Tick(double ms)
    {
        foreach (var signs in _signs.Values) signs.Tick(ms);
    }

    internal WizardSigns SignsOf(Seat seat) => _signs[seat];

    public CircleView()
    {
        ClipToBounds = true;
        Children.Add(_ring);

        // A slim flat needle lying in the ring's plane; its geometry is built per layout in PlacePointer. Added to the tree
        // beneath the discs and figures (in RebuildChildren) so it can never cover a wizard.
        _pointer.Fill = Theme.Gold;
        _pointer.Stroke = Theme.Ink;
        _pointer.StrokeThickness = 0.8;
        _pointer.StrokeLineJoin = PenLineJoin.Round;
        _pointer.Visibility = Visibility.Collapsed;
        _pointer.IsHitTestVisible = false;
        Children.Add(_pointer);

        _preview.Background = Theme.Blend(Palette.Ink, Palette.Paper, 0.80);
        _preview.BorderBrush = Theme.Gold;
        _preview.BorderThickness = new Thickness(1.6);
        _preview.CornerRadius = new CornerRadius(8);
        _preview.Padding = new Thickness(12, 8, 12, 9);
        _preview.Child = _previewBody;
        _preview.Visibility = Visibility.Collapsed;
        _preview.IsHitTestVisible = false;
        Children.Add(_preview);

        _floats.IsHitTestVisible = false;
        _fx.IsHitTestVisible = false;
        Children.Add(_fx);
        SizeChanged += (_, _) => Reposition();
    }

    public void Show(DuelView view, int sideSize, IReadOnlyCollection<Seat> targetable, Seat? acting, IReadOnlyCollection<Seat>? picked = null, IReadOnlyList<PlanView>? extraPlans = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        _sideSize = Math.Clamp(Math.Max(sideSize, CircleLayout.SideSize(view)), 1, CircleLayout.MaxSide);
        (_sizeA, _sizeB) = (CircleLayout.TeamSize(view, 0), CircleLayout.TeamSize(view, 1));
        _ring.SetPlaces(_sideSize, _sizeA, _sizeB);
        _targetable = targetable;
        _picked = picked?.ToArray() ?? Array.Empty<Seat>();
        _acting = acting;
        _ring.SetGlobal(view.Global is { } g ? Doodles.For(g.PictureKey, Palette.SchoolColour(g.SchoolId)) : null);
        // item 12a(a): a remote teammate's arrived-but-not-yet-planned pick is overlaid on top of the formal plans; a seat already in Plans wins.
        var plans = extraPlans is not { Count: > 0 } ? view.Plans
            : view.Plans.Concat(extraPlans.Where(e => view.Plans.All(p => p.Seat != e.Seat))).ToArray();
        _chromes = view.Wizards.Select(w => DisplayModels.Chrome(w, _sideSize, plans, view.Player.Seat.Team) with { HasStats = HasStats?.Invoke(w.Seat) ?? false }).ToArray();
        _level = view.Player.Level;
        RebuildChildren();
        Reposition();
    }

    /// <summary>Overrides a wizard's pose (for a cast). Pass null to clear back to stand/down.</summary>
    public void SetPose(Seat seat, Pose? pose)
    {
        if (pose is { } p) _poses[seat] = p; else _poses.Remove(seat);
        if (_figures.TryGetValue(seat, out var fig) && _chromes.FirstOrDefault(c => c.Seat == seat) is { } ch)
            fig.Set(ch.SchoolId, ch.ColourHex, FacingOf(seat), PoseOf(ch), ch.Picture, ch.IsFigure);
    }

    public void SetPreview(string title, IReadOnlyList<string> lines)
    {
        _previewContent = (title, lines);
        Reposition();
    }

    public void ClearPreview()
    {
        _previewContent = null;
        _preview.Visibility = Visibility.Collapsed;
    }

    /// <summary>The mouse on a figure shows the Spells button of a minion on its plate.</summary>
    private void Hover(Seat seat, bool on)
    {
        if (_plates.TryGetValue(seat, out var plate)) plate.FigureHovered = on;
    }

    internal WizardBadge? PlateOf(Seat seat) => _plates.GetValueOrDefault(seat);

    /// <summary>Test seam: the swap button of a wizard's pair (null when no minion stands on its pet place).</summary>
    internal SwapArrow? SwapOf(Seat wizard) => _swaps.GetValueOrDefault(wizard);

    /// <summary>Whether the minion of this wizard's pair is in front now.</summary>
    internal bool IsSwapped(Seat wizard) => _swapped.Contains(wizard);

    private static Seat PetOf(Seat wizard) => new(wizard.Team, -1 - wizard.Position);

    /// <summary>One place in a row or column of plates: a wizard alone, or a wizard and pet pair (the plate in front, the one behind, its button).</summary>
    private sealed record Slot(Seat Wizard, WizardBadge Front, WizardBadge? Back, SwapArrow? Swap);

    private List<Slot> SlotsOf(IEnumerable<WizardChrome> side)
    {
        var seats = side.Select(c => c.Seat).ToHashSet();
        var slots = new List<Slot>();
        foreach (var seat in seats.OrderBy(CircleLayout.OrderOf))
        {
            if (seat.Position < 0 && seats.Contains(new Seat(seat.Team, -1 - seat.Position))) continue;   // it goes with its wizard
            if (seat.Position >= 0 && _swaps.TryGetValue(seat, out var swap))
            {
                var (wiz, pet) = (_plates[seat], _plates[PetOf(seat)]);
                slots.Add(_swapped.Contains(seat) ? new Slot(seat, pet, wiz, swap) : new Slot(seat, wiz, pet, swap));
            }
            else slots.Add(new Slot(seat, _plates[seat], null, null));
        }
        return slots;
    }

    /// <summary>Test seam: the chrome (its <see cref="WizardChrome.Chosen"/> is the planned spell shown on the plate) for a seat, or null.</summary>
    internal WizardChrome? ChromeOf(Seat seat) => _chromes.FirstOrDefault(c => c.Seat == seat);

    internal WizardFigure FigureOf(Seat seat) => _figures[seat];

    private Facing FacingOf(Seat seat) => seat.Team == 0 ? Facing.Away : Facing.Toward;

    private Pose PoseOf(WizardChrome ch) =>
        ch.IsDefeated ? Pose.Down : _poses.TryGetValue(ch.Seat, out var p) ? p : Pose.Stand;

    private void RebuildChildren()
    {
        var seats = _chromes.Select(c => c.Seat).ToHashSet();
        foreach (var seat in _discs.Keys.Where(s => !seats.Contains(s)).ToList())
        {
            Children.Remove(_discs[seat]); Children.Remove(_figures[seat]); Children.Remove(_plates[seat]);
            Children.Remove(_signs[seat].Back); Children.Remove(_signs[seat].Front);
            _discs.Remove(seat); _figures.Remove(seat); _plates.Remove(seat); _signs.Remove(seat);
        }

        // Discs first (so figures stand in front of every disc), then figures, then plates.
        foreach (var chrome in _chromes)
            if (!_discs.ContainsKey(chrome.Seat))
            {
                var disc = new SigilDisc();
                disc.MouseLeftButtonDown += (_, e) => { SeatClicked?.Invoke(chrome.Seat); e.Handled = true; };
                disc.MouseEnter += (_, _) => Hover(chrome.Seat, true);
                disc.MouseLeave += (_, _) => Hover(chrome.Seat, false);
                disc.IsHitTestVisible = true;
                _discs[chrome.Seat] = disc;
            }
        foreach (var chrome in _chromes)
            if (!_figures.ContainsKey(chrome.Seat))
            {
                var fig = new WizardFigure();
                fig.IsHitTestVisible = true;        // the mouse on a minion shows its Spells button; a click is a click on its place
                fig.MouseLeftButtonDown += (_, e) => { SeatClicked?.Invoke(chrome.Seat); e.Handled = true; };
                fig.MouseEnter += (_, _) => Hover(chrome.Seat, true);
                fig.MouseLeave += (_, _) => Hover(chrome.Seat, false);
                _figures[chrome.Seat] = fig;
                _signs[chrome.Seat] = new WizardSigns();
            }
        foreach (var chrome in _chromes)
            if (!_plates.ContainsKey(chrome.Seat))
            {
                var plate = new WizardBadge();
                plate.Clicked += s => (PlateClicked ?? SeatClicked)?.Invoke(s);
                plate.MinionSpellsWanted += k => MinionSpellsWanted?.Invoke(k);
                _plates[chrome.Seat] = plate;
            }

        // Pairs: a minion on a pet place with its wizard there too.
        var pairs = _chromes.Where(c => c.Seat.Position < 0).Select(c => new Seat(c.Seat.Team, -1 - c.Seat.Position)).Where(seats.Contains).ToHashSet();
        foreach (var gone in _swaps.Keys.Where(w => !pairs.Contains(w)).ToList()) { Children.Remove(_swaps[gone]); _swaps.Remove(gone); }
        _swapped.IntersectWith(pairs);                         // a new minion later starts with its wizard's plate big again
        foreach (var wizard in pairs.Where(w => !_swaps.ContainsKey(w)))
        {
            var swap = new SwapArrow();
            swap.Swapped += () =>
            {
                if (!_swapped.Remove(wizard)) _swapped.Add(wizard);
                RebuildChildren();
                Reposition();
            };
            _swaps[wizard] = swap;
        }

        // From the back to the front. The pointer needle lies on the ring floor, under every disc and figure.
        var order = new List<UIElement> { _ring, _pointer };

        foreach (var chrome in _chromes.OrderBy(c => SpotOf(c.Seat).Depth))
        {
            var disc = _discs[chrome.Seat];
            disc.Set(chrome.ColourHex, chrome.Seat.Team, chrome.Mark, chrome.Pips,
                acting: _acting == chrome.Seat, targetable: _targetable.Contains(chrome.Seat), defeated: chrome.IsDefeated, picked: _picked.Contains(chrome.Seat));
            order.Add(disc);
        }
        foreach (var chrome in _chromes.OrderBy(c => SpotOf(c.Seat).Depth))
        {
            var fig = _figures[chrome.Seat];
            fig.Set(chrome.SchoolId, chrome.ColourHex, FacingOf(chrome.Seat), PoseOf(chrome), chrome.Picture, chrome.IsFigure);
            fig.Wearing = chrome.Wearing;
            fig.Opacity = chrome.Minion is { Arriving: true } ? 0.6 : 1;      // not really there before the next round
            var signs = _signs[chrome.Seat];
            signs.Set(chrome.Look, AtOnce, small: chrome is { Minion: not null, Shape: null });
            order.Add(signs.Back);
            order.Add(fig);
            order.Add(signs.Front);
        }
        // The plates behind first, so the plate in front of a pair lies over its partner's.
        foreach (var chrome in _chromes.OrderBy(c => RoleOf(c.Seat) == PlateRole.Back ? 0 : 1))
        {
            var plate = _plates[chrome.Seat];
            plate.Level = _level;
            plate.SetRole(RoleOf(chrome.Seat));
            plate.Update(chrome, acting: _acting == chrome.Seat, targetable: _targetable.Contains(chrome.Seat), picked: _picked.Contains(chrome.Seat));
            order.Add(plate);
        }
        order.AddRange(_swaps.Values);
        order.Add(_preview);
        order.Add(_floats);
        order.Add(_fx);
        Stack(order);
    }

    /// <summary>Puts the children in this order. Whoever is in place stays: taken off and put back, all of it would be laid out and drawn again, at every step of a duel.</summary>
    private void Stack(List<UIElement> order)
    {
        for (int i = 0; i < order.Count; i++)
        {
            if (i < Children.Count && ReferenceEquals(Children[i], order[i])) continue;
            Children.Remove(order[i]);
            Children.Insert(Math.Min(i, Children.Count), order[i]);
        }
        if (Children.Count > order.Count) Children.RemoveRange(order.Count, Children.Count - order.Count);
    }

    /// <summary>Where a seat's plate stands: alone, or in front of or behind its partner's.</summary>
    private PlateRole RoleOf(Seat seat)
    {
        var wizard = seat.Position < 0 ? new Seat(seat.Team, -1 - seat.Position) : seat;
        if (!_swaps.ContainsKey(wizard)) return PlateRole.Alone;
        return (seat.Position < 0) == _swapped.Contains(wizard) ? PlateRole.Front : PlateRole.Back;
    }

    private SeatSpot SpotOf(Seat seat) => CircleLayout.Of(seat, _sideSize, seat.Team == 0 ? _sizeA : _sizeB);

    /// <summary>The smallest a figure may be drawn this layout: 96, less only when the scene would not fit between the rows of plates.</summary>
    private double _figMin = 96;

    /// <summary>Test seams: the smallest a figure may be drawn in the last layout, and where the ring stands.</summary>
    internal double FigureFloor => _figMin;
    internal Rect RingBox => _ringBox;
    internal IReadOnlyList<WizardChrome> Chromes => _chromes;

    private void Reposition()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        // Side gutters hold the name/stat plates. Wide enough that each plate clears ~200 px at 1280 (the log is hidden by
        // default below 1500 px, which frees this room); the ring takes what is left. A wide circle (more than four a side) has its
        // plates in a row above (the other side) and below (yours), and the ring takes the whole width.
        bool wide = Wide;
        double gutter = wide ? 0 : Math.Clamp(w * 0.2, 190, 316);
        double inset = wide ? Math.Min(_wideInset, w * 0.3) : 0, inner = w - 2 * inset;
        double ringLeft = wide ? inset + inner * 0.06 : gutter, ringW = wide ? inner * 0.88 : Math.Max(120, w - 2 * gutter);

        double discFrac = wide ? 0.072 : _sideSize switch { 1 => 0.19, 2 => 0.165, 3 => 0.142, 4 => 0.122, _ => 0.15 };
        double figFrac = wide ? 0.34 : _sideSize switch { 1 => 0.62, 2 => 0.54, 3 => 0.46, 4 => 0.40, _ => 0.5 };

        // Fit the ring AND the figures: a far wizard's hat must clear the top bar and the near wizards keep their feet on
        // screen. Reserve the figure extents above/below the ring, shrinking the ring if the whole scene cannot fit.
        double topMargin = 6, botMargin = 6;
        if (wide)
        {
            Array.Clear(_columns);
            topMargin += PlaceRow(_chromes.Where(c => c.Seat.Team == 1), w, h, top: true) + 4;
            botMargin += PlaceRow(_chromes.Where(c => c.Seat.Team == 0), w, h, top: false) + 4;
        }
        double ringH = Math.Min(ringW * 0.56, h - topMargin - botMargin);
        _figMin = 96;
        for (int iter = 0; iter < 40; iter++)
        {
            var (mnTop, mxBot) = FigureExtents(ringH, ringW, discFrac, figFrac);
            double span = mxBot - mnTop, avail = h - topMargin - botMargin;
            if (span <= avail) break;
            // Nothing may spill under the plates (user, 2026-12-07): a smaller ring first, then a flatter one down to 84 (the people matter more than
            // the floor), then smaller figures, then a flatter ring still.
            if (ringH > 120) ringH = Math.Max(120, ringH * Math.Max(0.6, avail / span));
            else if (ringH > 84) ringH = Math.Max(84, ringH * 0.93);
            else if (_figMin > 56) _figMin = Math.Max(56, _figMin * 0.95);
            else if (ringH > 60) ringH = Math.Max(60, ringH * 0.9);
            else break;
        }
        var (minTop, maxBot) = FigureExtents(ringH, ringW, discFrac, figFrac);
        double lowBound = topMargin - minTop, highBound = h - botMargin - maxBot;
        double ringTop = highBound >= lowBound ? Math.Clamp((h - ringH) / 2, lowBound, highBound) : lowBound;

        SetLeft(_ring, ringLeft); SetTop(_ring, ringTop);
        _ring.Width = ringW; _ring.Height = ringH;
        _ringBox = new Rect(ringLeft, ringTop, ringW, ringH);
        SetLeft(_floats, 0); SetTop(_floats, 0); _floats.Width = w; _floats.Height = h;
        SetLeft(_fx, 0); SetTop(_fx, 0); _fx.Width = w; _fx.Height = h;

        foreach (var chrome in _chromes)
        {
            var spot = SpotOf(chrome.Seat);
            double scale = CircleLayout.Scale(spot.Depth);
            double cx = ringLeft + spot.X * ringW;
            double cy = ringTop + spot.Y * ringH;

            double discW = ringW * discFrac * scale;
            double discH = discW * 0.5;
            var disc = _discs[chrome.Seat];
            disc.Width = discW; disc.Height = discH;
            SetLeft(disc, cx - discW / 2); SetTop(disc, cy - discH / 2);
            _discRects[chrome.Seat] = new Rect(cx - discW / 2, cy - discH / 2, discW, discH);

            double figH = Math.Clamp(ringH * figFrac * scale, _figMin, 340);
            double figW = figH * 0.625;
            var fig = _figures[chrome.Seat];
            fig.Width = figW; fig.Height = figH;
            SetLeft(fig, cx - figW / 2);
            SetTop(fig, cy + discH * 0.16 - figH);
            foreach (var layer in new[] { _signs[chrome.Seat].Back, _signs[chrome.Seat].Front })
            {
                layer.Width = figW; layer.Height = figH;
                SetLeft(layer, cx - figW / 2);
                SetTop(layer, cy + discH * 0.16 - figH);
            }
        }

        if (!wide)
        {
            PlaceColumn(_chromes.Where(c => c.Seat.Team == 0), gutter, left: 8, h);
            PlaceColumn(_chromes.Where(c => c.Seat.Team == 1), gutter, left: w - gutter + 8, h);
        }

        PlacePointer(ringLeft, ringTop, ringW, ringH);
        PlacePreview(ringLeft, ringTop, ringW, ringH);
    }

    /// <summary>The topmost and bottommost figure edges (relative to the ring top), across every seat, for a candidate
    /// ring height — the span the scene must leave room for so no head is clipped and no feet fall off the bottom.</summary>
    private (double MinTop, double MaxBot) FigureExtents(double ringH, double ringW, double discFrac, double figFrac)
    {
        if (_chromes.Count == 0) return (0, ringH);
        double minTop = double.MaxValue, maxBot = double.MinValue;
        foreach (var chrome in _chromes)
        {
            var spot = SpotOf(chrome.Seat);
            double scale = CircleLayout.Scale(spot.Depth);
            double discH = ringW * discFrac * scale * 0.5;
            double figH = Math.Clamp(ringH * figFrac * scale, _figMin, 340);
            double cy = spot.Y * ringH;
            minTop = Math.Min(minTop, cy + discH * 0.16 - figH * (1 + SignLayer.AboveHead));
            maxBot = Math.Max(maxBot, cy + discH * 0.5);   // reserve the disc's front rim so the near disc is not clipped
        }
        return (minTop, maxBot);
    }

    /// <summary>The plates of one side in a row across the top or the bottom, in the order of their places (left to right, as they stand).
    /// Gives the height of the row.</summary>
    private double PlaceRow(IEnumerable<WizardChrome> side, double w, double h, bool top)
    {
        var slots = SlotsOf(side);
        if (slots.Count == 0) return 0;
        const double gap = 6;
        int count = Math.Max(slots.Count, 4);
        double plateW = Math.Min(230, (w - 16 - gap * (count - 1)) / count);
        double rowH = 0;
        foreach (var slot in slots)
            rowH = Math.Max(rowH, MeasureSlot(slot, Math.Min(1, plateW / 190), 1, plateW, null).Height);
        rowH = Math.Min(rowH, h * 0.45);
        double total = slots.Count * plateW + gap * (slots.Count - 1);
        double x = (w - total) / 2;
        foreach (var slot in slots)
        {
            PutSlot(slot, x, top ? 2 : h - rowH - 2, plateW, 1);
            x += plateW + gap;
        }
        return rowH;
    }

    /// <summary>What the plates of each side were laid out for.</summary>
    private readonly object?[]?[] _columns = new object?[]?[2];

    private void PlaceColumn(IEnumerable<WizardChrome> side, double gutter, double left, double h)
    {
        double plateW = gutter - 12;
        var items = SlotsOf(side).Select(s => (slot: s, targetY: _discRects.TryGetValue(s.Wizard, out var r) ? r.Y + r.Height / 2 : h / 2))
            .OrderBy(t => t.targetY).ToList();
        if (items.Count == 0) return;

        // Nobody's plate got taller or shorter and nothing moved: the sizes found the last time stand.
        int team = items[0].slot.Wizard.Team;
        var key = items.SelectMany(i => new object?[] { i.slot.Wizard, i.targetY, i.slot.Front, i.slot.Front.Tall, i.slot.Back?.Tall }).Append((plateW, left, h)).ToArray();
        if (_columns[team] is { } last && last.SequenceEqual(key)) return;
        _columns[team] = key;

        // Full plates when they fit, else smaller ones with fewer lines of effects under them. The text of the effects is never scaled down
        // (the last resort below only takes effect in a window smaller than 1280x720).
        double gap = 6, avail = h - 8, total = 0;
        foreach (var (size, lines) in new (double, int?)[] { (1.35, null), (1.18, null), (1, null), (0.9, 2), (0.8, 2), (0.8, 1), (0.7, 1) })
        {
            gap = size < 1 ? 4 : 6;
            total = gap * (items.Count - 1);
            foreach (var (slot, _) in items)
                total += MeasureSlot(slot, Math.Min(size, plateW / 190), lines, plateW, null).Height;
            if (total <= avail) break;
        }
        double scale = total > avail && total > 0 ? Math.Max(0.48, avail / total) : 1.0;
        double sgap = gap * scale;

        // Measure at the final scale and total the block, then place the whole column as one unit — anchored near the
        // first wizard's disc but shifted up so the last plate is never clipped.
        var heights = new List<double>(items.Count);
        double blockH = sgap * (items.Count - 1);
        foreach (var (slot, _) in items)
        {
            double ph = MeasureSlot(slot, null, null, plateW, scale < 1.0 ? scale : null).Height;
            heights.Add(ph);
            blockH += ph;
        }
        double startY = Math.Clamp(items[0].targetY - heights[0] / 2, 4, Math.Max(4, h - 4 - blockH));
        double y = startY;
        for (int i = 0; i < items.Count; i++)
        {
            PutSlot(items[i].slot, left, y, plateW, scale);
            y += heights[i] + sgap;
        }
    }

    /// <summary>Sizes a slot's plates and gives the room it takes: the plate in front with the band under it, where the plate behind shows (it takes no
    /// room of its own). A null <paramref name="size"/> keeps the sizes set before and only (re)measures, with <paramref name="scale"/> as a last-resort shrink.</summary>
    private Size MeasureSlot(Slot slot, double? size, int? lines, double plateW, double? scale)
    {
        var transform = scale is { } sc ? new ScaleTransform(sc, sc) : null;
        slot.Front.LayoutTransform = transform;
        if (size is { } z) slot.Front.SetSize(z, lines, plateW);
        slot.Front.Measure(new Size(plateW, double.PositiveInfinity));
        if (slot.Back is { } back)
        {
            double bz = slot.Front.PlateSize, backW = BackWidth(plateW, bz);
            back.LayoutTransform = transform;
            if (size is not null) back.SetSize(bz, 0, backW);
            back.Measure(new Size(backW, double.PositiveInfinity));
        }
        return new Size(plateW, slot.Front.DesiredSize.Height);
    }

    /// <summary>The plate behind starts <see cref="NamePlate.BackIn"/> right of the front plate's left edge and reaches <see cref="NamePlate.BackOut"/> past its right edge.</summary>
    private static double BackWidth(double plateW, double size) => plateW + (NamePlate.BackOut - NamePlate.BackIn) * size;

    /// <summary>The swap button: a disc this large (in the plate's units) pinned on the lower left corner of the front plate, over the left end of the band.</summary>
    internal const double SwapSize = 30, SwapLeft = 1, SwapTop = 72;

    /// <summary>Puts a slot at its place: the plate in front at (x, y), the plate behind it moved right and down so only its band shows under the front
    /// plate, the swap button on the corner of the two.</summary>
    private void PutSlot(Slot slot, double x, double y, double plateW, double scale)
    {
        SetLeft(slot.Front, x); SetTop(slot.Front, y);
        if (slot.Back is not { } back || slot.Swap is not { } swap) return;
        double k = slot.Front.PlateSize * scale;
        SetLeft(back, x + NamePlate.BackIn * k); SetTop(back, y + NamePlate.Hidden * k);
        swap.Width = swap.Height = SwapSize * k;
        SetLeft(swap, x + SwapLeft * k); SetTop(swap, y + SwapTop * k);
    }

    private (Point From, Point To, double Wide) _pointed;

    private void PlacePointer(double rl, double rt, double rw, double rh)
    {
        if (_acting is not { } a || !_discRects.TryGetValue(a, out var r))
        {
            _pointer.Visibility = Visibility.Collapsed;
            return;
        }
        var centre = new Point(rl + rw / 2, rt + rh / 2);
        var disc = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        var dir = disc - centre;
        double dist = dir.Length;
        if (dist < 2) { _pointer.Visibility = Visibility.Collapsed; return; }
        dir.Normalize();

        // A flat gold needle lying on the ring floor: it starts just outside the centre emblem and reaches toward (not over)
        // the acting disc, stopping short of its rim. Squashed thin, built straight in ring coordinates so no figure is covered.
        var start = centre + dir * (dist * 0.26);
        var end = centre + dir * (dist - r.Height * 0.55);
        var perp = new Vector(-dir.Y, dir.X);
        double hw = Math.Clamp(Math.Min(rw, rh) * 0.012, 3.0, 7.0);   // half-width of the needle base
        double tail = hw * 1.6;

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(start - dir * tail, true, true);   // blunt tail behind the emblem rim
            g.LineTo(start + perp * hw, true, true);
            g.LineTo(end, true, true);                        // the point, aimed at the disc
            g.LineTo(start - perp * hw, true, true);
        }
        geo.Freeze();
        if (_pointer.Visibility != Visibility.Visible || _pointed != (start, end, hw)) _pointer.Data = geo;
        _pointed = (start, end, hw);
        _pointer.RenderTransform = null;
        SetLeft(_pointer, 0);
        SetTop(_pointer, 0);
        _pointer.Visibility = Visibility.Visible;
    }

    private void PlacePreview(double rl, double rt, double rw, double rh)
    {
        if (_previewContent is not { } pc)
        {
            _preview.Visibility = Visibility.Collapsed;
            return;
        }
        _previewBody.Children.Clear();
        var title = Theme.Label(pc.Title, 14, Theme.Heading, Palette.Gold, bold: true);
        title.Margin = new Thickness(0, 0, 0, 3);
        _previewBody.Children.Add(title);
        foreach (var line in pc.Lines)
            _previewBody.Children.Add(Theme.Label(line, 13, Theme.Body, Palette.Paper, bold: false));

        _preview.Visibility = Visibility.Visible;
        _preview.MaxWidth = Math.Min(360, rw * 0.5);
        _preview.Measure(new Size(_preview.MaxWidth, double.PositiveInfinity));
        var sz = _preview.DesiredSize;
        var at = FreeSpot(new Point(rl + rw / 2, rt + rh / 2), sz);
        SetLeft(_preview, at.X);
        SetTop(_preview, at.Y);
    }

    /// <summary>The place nearest to the middle of the circle where a panel of this size covers no wizard.</summary>
    private Point FreeSpot(Point centre, Size size)
    {
        var bodies = _figures.Values.Select(f =>
        {
            double side = f.Width * 0.2;   // the figure's box is wider than the wizard and staff in it
            return new Rect(GetLeft(f) + side, GetTop(f), f.Width - 2 * side, f.Height);
        }).ToList();
        for (double r = 0; r <= 320; r += 8)
            for (int deg = 0; deg < 360; deg += 15)   // to the right first, then round
            {
                double a = deg * Math.PI / 180;
                var spot = new Rect(centre.X + r * Math.Cos(a) - size.Width / 2, centre.Y + r * Math.Sin(a) - size.Height / 2, size.Width, size.Height);
                if (!bodies.Any(b => b.IntersectsWith(spot))) return spot.TopLeft;
            }
        return new Point(centre.X - size.Width / 2, centre.Y - size.Height / 2);
    }

    /// <summary>A number or a word rising and fading over a place (damage in its school colour, heal in green).</summary>
    /// <param name="linger">Rises slower and stays about two seconds: the number of a cast that is over.</param>
    /// <param name="lasts">Above 0: words to be read (a boss's), which stay that many milliseconds, wrap, stay inside the circle and go under the ones still there.</param>
    public void Float(Seat seat, string text, string colourHex, double size = 30, bool linger = false, double lasts = 0)
    {
        if (!_discRects.TryGetValue(seat, out var r)) return;
        double cx = r.X + r.Width / 2, cy = r.Y - r.Height * 0.2;

        FrameworkElement holder;
        double most = Math.Clamp(ActualWidth - 30, 100, 420);
        if (NewLook.On) holder = new SaidWords(text, colourHex, size, lasts, most);
        else
        {
            var tb = Theme.Label(text, size, Theme.Heading, colourHex, bold: true);
            holder = new Border
            {
                Background = Theme.Paper,
                BorderBrush = Theme.Brush(colourHex), BorderThickness = new Thickness(1.4),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 1, 9, 3), Child = tb,
            };
            if (lasts > 0) (tb.TextWrapping, tb.TextAlignment, tb.MaxWidth) = (TextWrapping.Wrap, TextAlignment.Center, most);
        }
        holder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double left = cx - holder.DesiredSize.Width / 2;
        if (lasts > 0)
        {
            var taken = FloatsNow.Select(b => b.Tag).OfType<Message>().Select(m => (m.Box.X, m.Box.Y, m.Box.Width, m.Box.Height)).ToArray();
            (left, cy) = MessagePlace.Of(left, cy, holder.DesiredSize.Width, holder.DesiredSize.Height, ActualWidth, ActualHeight, taken);
            holder.Tag = new Message(new Rect(left, cy, holder.DesiredSize.Width, holder.DesiredSize.Height), lasts);
        }
        _floats.Children.Add(holder);
        SetLeft(holder, left);
        SetTop(holder, cy);

        double rise = linger ? 2100 : 1100;
        var up = new DoubleAnimation(cy, cy - (lasts > 0 ? 0 : linger ? 70 : 52), TimeSpan.FromMilliseconds(rise));      // words to be read stand still
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(linger ? 900 : 1100)) { BeginTime = TimeSpan.FromMilliseconds(lasts > 0 ? lasts - 900 : linger ? 1300 : 300) };
        fade.Completed += (_, _) => _floats.Children.Remove(holder);
        holder.BeginAnimation(TopProperty, up);
        holder.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>The numbers and words over the places now.</summary>
    internal IEnumerable<FrameworkElement> FloatsNow => _floats.Children.OfType<FrameworkElement>();

    /// <summary>A number or words over a place in the new look.</summary>
    private sealed class SaidWords(string text, string colour, double size, double lasts, double most) : FrameworkElement
    {
        private Said? _said;

        protected override Size MeasureOverride(Size available)
        {
            var said = _said ??= SpellLook.Say(new LookBoard(null!, null), text, size, lasts, most);
            return new Size(said.Wide, said.High);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_said is { } said) SpellLook.Say(new LookBoard(dc, this), said, colour);
        }
    }

    /// <summary>Words to be read over a place: where they came to stand and how long they stay; on the <c>Tag</c> of their box.</summary>
    internal sealed record Message(Rect Box, double Lasts);

    // ---- cast animation ----

    /// <summary>The point over a seat's disc where a spell leaves or lands — up at the figure's chest/head, clear of the
    /// ring's centre emblem, so bolts, settling shapes and numbers read against the felt rather than the stonework.</summary>
    private Point CastPointOf(Seat seat) =>
        _discRects.TryGetValue(seat, out var r)
            ? new Point(r.X + r.Width / 2, GetTop(_figures[seat]) + _figures[seat].Height * 0.26)      // as high on a small one far away as on a large one near by
            : new Point(_ringBox.X + _ringBox.Width / 2, _ringBox.Y + _ringBox.Height / 2);

    /// <summary>Starts the cast animation for a step: the caster poses to cast, and a plan is built so the flying card, the
    /// school-colour effect shape, the target reaction and the big number can all be drawn as a function of progress. Must
    /// be called after the scene has been laid out (the disc rects are known).</summary>
    public void BeginCast(DuelStep.Cast step)
    {
        ArgumentNullException.ThrowIfNull(step);
        ClearCast();

        var spell = step.Spell;
        string colour = Palette.SchoolColour(spell.SchoolId);

        var targets = new List<CastTarget>();
        int damagingHits = 0;
        bool anyHeal = false, crit = false, blocked = false;
        foreach (var hit in step.Hits)
        {
            if (hit.Damage > 0) damagingHits++;
            if (hit.Healing > 0) anyHeal = true;
            if (hit.Crit) crit = true;
            if (hit.Blocked) blocked = true;
            string number = hit.Damage > 0 ? string.Join(" ", (hit.Strikes.Count > 1 ? hit.Strikes : new[] { hit.Damage }).Select(n => $"−{n}")) : hit.Healing > 0 ? $"+{hit.Healing}" : "";
            targets.Add(new CastTarget(CastPointOf(hit.Target), number, hit.Healing > 0 && hit.Damage == 0, hit.Defeated));
        }

        bool fizzled = step.Outcome is CastOutcome.Fizzled or CastOutcome.Countered;
        bool later = step.Outcome == CastOutcome.Delayed;      // nothing happens yet: its picture stays with the one who paid for it
        bool stun = step.Outcome == CastOutcome.Resolved && spell.AllEffects.Any(e => e is StunEffect);
        bool forMinion = spell.AllEffects.Any(e => e is SummonEffect or SacrificeEffect or RestartMinionEffect or BorrowEffect) && damagingHits == 0;
        CastShape shape;
        if (fizzled) shape = CastShape.Fizzle;
        else if (later || forMinion) shape = CastShape.Settle;
        else if (step.CasterHealing > 0 && damagingHits > 0) shape = CastShape.Drain;
        else if (spell.IsDamaging) shape = spell.Mode == TargetMode.AllEnemies || spell.Also.Count > 0 || damagingHits > 1 ? CastShape.Spread : CastShape.Bolt;
        else if (anyHeal || step.CasterHealing > 0) shape = CastShape.Heal;
        else shape = ShapeForEffect(spell);

        // A real card face, built from the cast spell exactly as the hand builds it, flown up and shown large as a brush.
        var card = new CardControl();
        card.Update(DisplayModels.Face(new CardView(0, spell, step.IsTreasure, true), step.After.Player.Level), selected: false);
        card.Measure(new Size(CardControl.CardWidth, CardControl.CardHeight));
        card.Arrange(new Rect(0, 0, CardControl.CardWidth, CardControl.CardHeight));
        card.UpdateLayout();

        var plan = new CastPlan
        {
            Caster = CastPointOf(step.Caster),
            Centre = new Point(_ringBox.X + _ringBox.Width / 2, _ringBox.Y + _ringBox.Height * 0.44),
            Colour = colour,
            Shape = shape,
            SettleIcon = later ? IconKind.Waiting : SettleIconFor(spell),
            Doodle = Doodles.For(spell.PictureKey, colour, dim: fizzled, wild: DisplayModels.IsWild(spell)),
            Stun = stun,
            Crit = crit,
            Blocked = blocked,
            Targets = targets.Count > 0 ? targets : new[] { new CastTarget(CastPointOf(step.Caster), "", false, false) },
            CasterHealing = step.CasterHealing,
            CardBrush = new VisualBrush(card) { Stretch = Stretch.Fill },
            NumberBounds = _ringBox,
            ViewScale = Math.Max(0.5, ActualHeight / 720.0),
        };

        _fx.Plan = plan;
        _fx.Progress = 0;
        _fx.InvalidateVisual();

        _castPoses.Add(step.Caster);
        SetPose(step.Caster, Pose.Cast);
    }

    /// <summary>Advances the cast drawing to a point in [0,1]. Also flips struck targets to a recoil once the spell lands.</summary>
    public void SetCastProgress(double t)
    {
        if (_fx.Plan is not { } plan) return;
        t = Math.Clamp(t, 0.0, 1.0);
        _fx.Progress = t;
        _fx.InvalidateVisual();

        if (t >= CastFxLayer.Contact && plan.Shape != CastShape.Fizzle)
            foreach (var hit in HitSeats(plan))
                if (!_castPoses.Contains(hit) && _chromes.FirstOrDefault(c => c.Seat == hit) is { IsDefeated: false })
                {
                    _castPoses.Add(hit);
                    SetPose(hit, Pose.Hit);
                }
    }

    /// <summary>The seats that should recoil (damaged enemy targets), resolved from the plan's target points.</summary>
    private IReadOnlyList<Seat> HitSeats(CastPlan plan)
    {
        var seats = new List<Seat>();
        foreach (var chrome in _chromes)
        {
            var p = CastPointOf(chrome.Seat);
            if (plan.Targets.Any(tg => tg.Number.StartsWith('−') && Math.Abs(tg.At.X - p.X) < 1 && Math.Abs(tg.At.Y - p.Y) < 1))
                seats.Add(chrome.Seat);
        }
        return seats;
    }

    /// <summary>Ends the cast drawing and returns every posed figure to its resting pose.</summary>
    public void ClearCast()
    {
        _fx.Plan = null;
        _fx.InvalidateVisual();
        foreach (var seat in _castPoses.ToList()) SetPose(seat, null);
        _castPoses.Clear();
    }

    private static IconKind SettleIconFor(Spell spell)
    {
        foreach (var e in spell.AllEffects.Where(e => e is not PipsEffect { Count: 0 }))
        {
            var k = e switch
            {
                BladeEffect => (IconKind?)IconKind.Blade,
                ShieldEffect => IconKind.Shield,
                TrapEffect => IconKind.Trap,
                WeaknessEffect => IconKind.Weakness,
                HotEffect => IconKind.HealOverTime,
                HealEffect => IconKind.Heal,
                AuraEffect or AuraStepEffect => IconKind.Aura,
                GlobalEffect => IconKind.Global,
                CharmEffect => IconKind.Charm,
                StunBlockEffect => IconKind.StunBlock,
                DispelEffect or PushEffect or CleanseEffect or ShortenEffect => IconKind.Dispel,
                StealEffect { What: Hanging.Pip } or PipsEffect => IconKind.Pips,
                StealEffect => IconKind.Dispel,
                PrismEffect => IconKind.Prism,
                AbsorbEffect => IconKind.Absorb,
                CounterEffect => IconKind.Counter,
                DetonateEffect => IconKind.DamageOverTime,
                StunEffect => IconKind.Stun,
                ReshuffleEffect => IconKind.Reshuffle,
                DotEffect => IconKind.DamageOverTime,
                HealWardEffect => IconKind.Charm,
                SummonEffect or SacrificeEffect or RestartMinionEffect or BorrowEffect => IconKind.Minion,
                SwapAllEffect => IconKind.Reshuffle,
                SpikeEffect => IconKind.Spike,
                PactEffect => IconKind.Shadow,
                ThreatEffect { Rounds: > 0 } => IconKind.Taunt,
                ThreatEffect => IconKind.Pacify,
                BeguileEffect or ConfuseEffect => IconKind.Beguile,
                GuardianEffect => IconKind.Guardian,
                ShapeEffect => IconKind.Polymorph,
                LengthenEffect l => l.Heal ? IconKind.HealOverTime : IconKind.DamageOverTime,
                _ => null,
            };
            if (k is { } kind) return kind;
        }
        return IconKind.Blade;
    }

    /// <summary>The distinct travelling/settling shape for a non-attack, non-heal spell, from its first laid effect: a blade
    /// planting, a shield doming, a trap snapping, a weakness drooping, an over-time cycle, or a plain settling sigil.</summary>
    private static CastShape ShapeForEffect(Spell spell)
    {
        foreach (var e in spell.AllEffects.Where(e => e is not PipsEffect { Count: 0 }))
            switch (e)
            {
                case BladeEffect: return CastShape.Blade;
                case ShieldEffect or AbsorbEffect: return CastShape.Shield;
                case TrapEffect or SpikeEffect or PrismEffect { IsCharm: false }: return CastShape.Trap;
                case WeaknessEffect or CharmEffect { Percent: < 0 } or CounterEffect: return CastShape.Weakness;
                case CharmEffect or PrismEffect: return CastShape.Blade;
                case HotEffect or DotEffect: return CastShape.OverTime;
            }
        return CastShape.Settle;
    }

    public void ClearFloats() => _floats.Children.Clear();
}

/// <summary>One landing point of a cast: where it lands, the number to show (with its sign), whether that is a heal, and
/// whether the target fell.</summary>
internal readonly record struct CastTarget(Point At, string Number, bool IsHeal, bool Defeated);

/// <summary>Everything the <see cref="CastFxLayer"/> needs to draw one cast as a function of progress.</summary>
internal sealed class CastPlan
{
    public Point Caster;
    public Point Centre;
    public string Colour = "#c8452b";
    public CastShape Shape;
    public IconKind SettleIcon;
    /// <summary>The card's own picture. It is what runs, flies or pops up in the ring. Null = the plain sign of the kind.</summary>
    public Drawing? Doodle;
    public bool Stun, Crit, Blocked;
    public IReadOnlyList<CastTarget> Targets = Array.Empty<CastTarget>();
    public int CasterHealing;
    /// <summary>The flying card face, drawn as a brush so it is the very same card the player holds.</summary>
    public Brush? CardBrush;
    /// <summary>The ring rectangle: hit/heal numbers are clamped inside it so none lands over a plate or under the top bar.</summary>
    public Rect NumberBounds;
    public double ViewScale = 1.0;
}

/// <summary>
/// Draws one cast — the real card flying up to the centre, the school-colour effect shape travelling or settling, and the
/// big damage/heal number — purely from <see cref="Plan"/> and <see cref="Progress"/> (0..1). Nothing here reads a clock,
/// so the same frames drive the live step pump and the contact sheet. Every spell kind takes a clearly different shape;
/// fizzle, critical, block and stun each look different too (colour is never the only signal). At 1920x1080 the effect
/// shape is at least ~78 px with a trail and the number at least ~48 px, clamped inside the ring so neither is cut off.
/// </summary>
internal sealed class CastFxLayer : FrameworkElement
{
    public CastPlan? Plan { get; set; }
    public double Progress { get; set; }

    // Progress windows across the cast (0..1). Of a 2.2 s cast the card is readable for ~0.6 s, its picture runs for ~0.6 s and the number stays ~0.9 s.
    private const double CardInEnd = 0.07, CardHoldEnd = 0.33, CardOutEnd = 0.41;
    private const double LaunchStart = 0.34;
    public const double Contact = StepTiming.Contact;
    private const double NumPopEnd = 0.72;

    private const string Cream = "#f6e6b0";

    /// <summary>The main travelling/settling shape size in device pixels: at least 70 px at 1920x1080.</summary>
    private static double Unit(double vs) => Math.Max(78, 72 * vs);

    protected override void OnRender(DrawingContext dc)
    {
        if (Plan is not { } p) return;
        double h = ActualHeight;
        if (h <= 0) return;
        double vs = Math.Max(0.6, h / 720.0);
        double t = Math.Clamp(Progress, 0, 1);

        DrawShape(dc, p, t, vs);
        DrawCard(dc, p, t, h);
        DrawNumbers(dc, p, t, vs);
    }

    // ---- the effect shape (one clearly different silhouette per kind) ----

    private void DrawShape(DrawingContext dc, CastPlan p, double t, double vs)
    {
        if (NewLook.On)
        {
            var on = new LookBoard(dc, this);
            if (p.Crit && t < LaunchStart) SpellLook.AskCritical(on, vs);
            SpellLook.Draw(on, new SpellStage(p.Shape, p.Colour, p.Stun, (p.Caster.X, p.Caster.Y), p.Centre.X, p.Targets.Select(g => (g.At.X, g.At.Y, g.Number.StartsWith('−'))).ToArray()), t, vs, (x, y, wide, opacity, left, turn) =>
            {
                if (p.Doodle is { } doodle) DrawDoodle(dc, doodle, new Point(x, y), wide, opacity, left, turn);
                else DrawGlyph(dc, p.SettleIcon, new Point(x, y), wide * .47, Theme.Brush(p.Colour), opacity, Theme.Brush(Cream), turn);
            });
            return;
        }
        Point subject = p.Targets.Count > 0 ? p.Targets[0].At : p.Caster;
        switch (p.Shape)
        {
            case CastShape.Bolt:
            case CastShape.Spread:
                foreach (var tg in p.Targets)
                    if (tg.Number.StartsWith('−')) Bolt(dc, p.Caster, tg.At, t, vs, p.Colour, p.Doodle, p.Targets.Count > 2 ? 0.75 : 1);
                if (p.Shape == CastShape.Spread) SpreadBurst(dc, p.Caster, t, vs, p.Colour);
                break;
            case CastShape.Drain:
                foreach (var tg in p.Targets)
                    if (tg.Number.StartsWith('−')) { Bolt(dc, p.Caster, tg.At, t, vs, p.Colour, p.Doodle, 1); DrainReturn(dc, tg.At, p.Caster, t, vs); }
                break;
            case CastShape.Heal:
                foreach (var tg in p.Targets) Heal(dc, tg.At, t, vs, p.Doodle);
                break;
            case CastShape.Blade: Blade(dc, subject, t, vs, p.Colour, p.Doodle); break;
            case CastShape.Shield: Shield(dc, subject, t, vs, p.Colour, p.Doodle); break;
            case CastShape.Trap: Trap(dc, subject, t, vs, p.Colour, p.Doodle); break;
            case CastShape.Weakness: Weakness(dc, subject, t, vs, p.Colour, p.Doodle); break;
            case CastShape.OverTime: OverTime(dc, subject, t, vs, p.Colour, p.SettleIcon, p.Doodle); break;
            case CastShape.Settle: Settle(dc, subject, t, vs, p.Colour, p.SettleIcon, p.Doodle); break;
            case CastShape.Fizzle: Fizzle(dc, p.Caster, t, vs, p.Doodle); break;
        }

        if (p.Stun && t >= Contact)
            foreach (var tg in p.Targets) StunStars(dc, tg.At, t, vs);
    }

    /// <summary>A single attack: the card's own doodle goes for the target in three hops, with a short trail, then a strike flash.</summary>
    private static void Bolt(DrawingContext dc, Point from, Point to, double t, double vs, string colour, Drawing? doodle, double share)
    {
        if (t < LaunchStart - 0.04) return;
        double f = Smooth(Clamp01((t - LaunchStart) / (Contact - LaunchStart)));
        double lift = 56 * vs;
        var at = Arc(from, to, f, lift);
        double head = Unit(vs);
        // A short trail of fading motes behind the head.
        for (int i = 1; i <= 5; i++)
        {
            double tf = f - i * 0.07;
            if (tf <= 0) continue;
            var tp = Arc(from, to, tf, lift);
            dc.DrawEllipse(Fill(DoodlePart.Halo, 0.5 / i), null, tp, head * 0.2, head * 0.2);
        }
        if (f < 1 && doodle is not null)
        {
            double hop = Math.Abs(Math.Sin(f * 3 * Math.PI)) * 14 * vs;
            double tilt = Math.Cos(f * 3 * Math.PI) * 9;
            DrawDoodle(dc, doodle, new Point(at.X, at.Y - hop), head * 1.9 * share, 1, to.X < from.X, tilt);
        }
        else if (f < 1)
        {
            DrawGlyph(dc, IconKind.Damage, at, head, Theme.Brush(colour), 0.97, Theme.Brush(Cream));
            dc.DrawEllipse(Fill("#fff3df", 0.9), null, at, head * 0.13, head * 0.13);   // white-hot core
        }
        if (t >= Contact)
        {
            double b = Smooth(Clamp01((t - Contact) / (NumPopEnd - Contact)));
            dc.DrawEllipse(Fill(colour, 0.5 * (1 - b)), null, to, (16 + 36 * b) * vs, (16 + 36 * b) * vs);
            dc.DrawEllipse(null, new Pen(Fill(Cream, 0.8 * (1 - b)), 3 * vs), to, (14 + 46 * b) * vs, (14 + 46 * b) * vs);
        }
    }

    /// <summary>Attack on all: a ring of bursting rays out of the caster, under the several bolts, so the spread reads.</summary>
    private static void SpreadBurst(DrawingContext dc, Point from, double t, double vs, string colour)
    {
        double f = Smooth(Clamp01((t - LaunchStart) / (Contact - LaunchStart)));
        if (f <= 0) return;
        double r = Unit(vs) * (0.4 + 0.9 * f);
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4;
            var p0 = new Point(from.X + Math.Cos(a) * r * 0.4, from.Y + Math.Sin(a) * r * 0.4 * 0.6);
            var p1 = new Point(from.X + Math.Cos(a) * r, from.Y + Math.Sin(a) * r * 0.6);
            dc.DrawLine(new Pen(Fill(colour, 0.5 * (1 - f)), 3.5 * vs), p0, p1);
        }
    }

    private static void DrainReturn(DrawingContext dc, Point from, Point to, double t, double vs)
    {
        const double start = 0.64, end = 0.94;
        if (t < start) return;
        double f = Smooth(Clamp01((t - start) / (end - start)));
        var at = Arc(from, to, f, -40 * vs);   // a lower, returning arc back to the caster
        dc.DrawEllipse(Fill(Palette.Drain, 0.9 * (1 - f * 0.3)), null, at, 9 * vs, 9 * vs);
        dc.DrawEllipse(Fill("#d98cb0", 0.85 * (1 - f * 0.3)), null, at, 4.4 * vs, 4.4 * vs);
    }

    /// <summary>Heal: a broad expanding ground ring with a life sigil and a rising fountain of petals over the subject.</summary>
    private void Heal(DrawingContext dc, Point at, double t, double vs, Drawing? doodle)
    {
        string life = Palette.SchoolColour("life");
        double f = EaseOutBack(Clamp01((t - 0.30) / 0.34));
        if (f <= 0) return;
        double unit = Unit(vs);
        double gr = Clamp01((t - 0.30) / 0.5);
        var ground = new Point(at.X, at.Y + 12 * vs);
        dc.DrawEllipse(null, new Pen(Fill(life, 0.55 * (1 - gr)), 3.5 * vs), ground, unit * 0.95 * gr, unit * 0.42 * gr);
        Sign(dc, doodle, IconKind.Heal, new Point(at.X, at.Y - 6 * vs), unit * f, life, Math.Min(1, f), 0);
        for (int i = 0; i < 7; i++)
        {
            double phase = (t + i * 0.15) % 1.0;
            if (phase < 0.06) continue;
            double x = at.X + Math.Sin((i * 1.7) + t * 6) * 20 * vs;
            double y = at.Y + 22 * vs - phase * 86 * vs;
            dc.DrawEllipse(Fill(i % 2 == 0 ? life : "#bfe8c2", 0.9 * (1 - phase)), null, new Point(x, y), (4 - phase * 2) * vs, (4 - phase * 2) * vs);
        }
    }

    /// <summary>Blade: a bright blade that sweeps in from an angle and plants, with a slash streak behind it.</summary>
    private void Blade(DrawingContext dc, Point at, double t, double vs, string colour, Drawing? doodle)
    {
        double f = EaseOutBack(Clamp01((t - 0.30) / 0.34));
        if (f <= 0) return;
        double unit = Unit(vs);
        double swing = 1 - Clamp01((t - 0.30) / 0.28);
        double angle = -58 * swing;                       // sweeps from steep to level
        var c = new Point(at.X, at.Y - 6 * vs);
        // Slash streak behind the blade.
        double sr = unit * (0.6 + 0.3 * f);
        if (doodle is null) dc.DrawLine(new Pen(Fill(Cream, 0.5 * f), 4 * vs), new Point(c.X - sr, c.Y + sr * 0.35), new Point(c.X + sr, c.Y - sr * 0.35));
        Sign(dc, doodle, IconKind.Blade, c, unit * f, colour, 1, angle);
    }

    /// <summary>Shield: a wide translucent dome arcing up in front of the subject, with the shield sigil on it.</summary>
    private void Shield(DrawingContext dc, Point at, double t, double vs, string colour, Drawing? doodle)
    {
        double f = EaseOutBack(Clamp01((t - 0.30) / 0.34));
        if (f <= 0) return;
        double unit = Unit(vs);
        var c = new Point(at.X, at.Y - 2 * vs);
        double dw = unit * 1.15 * Math.Min(1, f), dh = unit * 0.98 * Math.Min(1, f);
        var dome = new PathGeometry();
        var fig = new PathFigure { StartPoint = new Point(c.X - dw, c.Y) };
        fig.Segments.Add(new ArcSegment(new Point(c.X + dw, c.Y), new Size(dw, dh), 0, false, SweepDirection.Clockwise, true));
        fig.IsClosed = true;
        dome.Figures.Add(fig);
        dome.Freeze();
        dc.DrawGeometry(Fill(colour, 0.22), new Pen(Theme.Brush(colour), 2.6 * vs), dome);
        Sign(dc, doodle, IconKind.Shield, new Point(c.X, c.Y - dh * 0.40), unit * 0.85 * f, colour, 1, 0);
    }

    /// <summary>Trap: a ring of inward-pointing teeth that snaps shut over the target, with the trap sigil inside.</summary>
    private void Trap(DrawingContext dc, Point at, double t, double vs, string colour, Drawing? doodle)
    {
        double f = Clamp01((t - 0.30) / 0.34);
        if (f <= 0) return;
        double unit = Unit(vs);
        var c = new Point(at.X, at.Y - 4 * vs);
        double ring = unit * (1.25 - 0.55 * EaseOutBack(f));   // contracts as it snaps
        for (int i = 0; i < 9; i++)
        {
            double a = i * 2 * Math.PI / 9;
            var outer = new Point(c.X + Math.Cos(a) * ring, c.Y + Math.Sin(a) * ring * 0.6);
            var inner = new Point(c.X + Math.Cos(a) * ring * 0.62, c.Y + Math.Sin(a) * ring * 0.62 * 0.6);
            var side = new Point(c.X + Math.Cos(a + 0.22) * ring, c.Y + Math.Sin(a + 0.22) * ring * 0.6);
            var tooth = new StreamGeometry();
            using (var g = tooth.Open()) { g.BeginFigure(outer, true, true); g.LineTo(inner, true, true); g.LineTo(side, true, true); }
            tooth.Freeze();
            dc.DrawGeometry(Fill(colour, 0.85), null, tooth);
        }
        Sign(dc, doodle, IconKind.Trap, c, unit * 0.85 * f, colour, Math.Min(1, f), 0);
    }

    /// <summary>Weakness: a drooping double chevron that falls down onto the target, with the weakness sigil.</summary>
    private void Weakness(DrawingContext dc, Point at, double t, double vs, string colour, Drawing? doodle)
    {
        double f = Clamp01((t - 0.28) / 0.4);
        if (f <= 0) return;
        double unit = Unit(vs);
        double drop = (1 - EaseOutBack(f)) * 46 * vs;
        var c = new Point(at.X, at.Y - 6 * vs + drop);
        for (int k = 0; k < 2; k++)
        {
            double y = c.Y + k * unit * 0.3;
            double wch = unit * 0.5;
            var chev = new StreamGeometry();
            using (var g = chev.Open())
            {
                g.BeginFigure(new Point(c.X - wch, y - wch * 0.5), false, false);
                g.LineTo(new Point(c.X, y + wch * 0.4), true, false);
                g.LineTo(new Point(c.X + wch, y - wch * 0.5), true, false);
            }
            chev.Freeze();
            dc.DrawGeometry(null, new Pen(Fill(colour, 0.85 * (1 - k * 0.3)), 5 * vs) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, chev);
        }
        Sign(dc, doodle, IconKind.Weakness, new Point(c.X, c.Y - unit * 0.1), unit * 0.85 * f, colour, Math.Min(1, f), 0);
    }

    /// <summary>Over-time: a cycle — a ring with two motes orbiting it — under the heal- or damage-over-time sigil.</summary>
    private void OverTime(DrawingContext dc, Point at, double t, double vs, string colour, IconKind icon, Drawing? doodle)
    {
        double f = EaseOutBack(Clamp01((t - 0.32) / 0.34));
        if (f <= 0) return;
        double unit = Unit(vs);
        var c = new Point(at.X, at.Y - 4 * vs);
        double r = unit * 0.55 * Math.Min(1, f);
        dc.DrawEllipse(null, new Pen(Fill(colour, 0.8), 3.2 * vs), c, r, r * 0.6);
        for (int i = 0; i < 2; i++)
        {
            double a = t * 4.5 + i * Math.PI;
            var mote = new Point(c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r * 0.6);
            dc.DrawEllipse(Fill(colour, 0.95), null, mote, 5.5 * vs, 5.5 * vs);
            dc.DrawEllipse(Fill(Cream, 0.9), null, mote, 2.4 * vs, 2.4 * vs);
        }
        Sign(dc, doodle, icon, c, unit * 0.85 * f, colour, Math.Min(1, f), 0);
    }

    /// <summary>A plain settling sigil on a dark badge (aura, dispel, reshuffle and the like).</summary>
    private void Settle(DrawingContext dc, Point at, double t, double vs, string colour, IconKind icon, Drawing? doodle)
    {
        double f = EaseOutBack(Clamp01((t - 0.34) / 0.34));
        if (f <= 0) return;
        double unit = Unit(vs);
        double bob = 1 + 0.04 * Math.Sin(t * 10);
        var c = new Point(at.X, at.Y - 4 * vs);
        double rad = unit * 0.5 * Math.Min(1, f);
        if (doodle is null) dc.DrawEllipse(Theme.Blend(Palette.Ink, Palette.Paper, 0.74), new Pen(Theme.Brush(colour), 2.4 * vs), c, rad, rad);
        dc.DrawEllipse(Fill(colour, 0.18), null, c, rad * 1.5, rad * 1.5);
        Sign(dc, doodle, icon, c, unit * 0.9 * f * bob, colour, Math.Min(1, f), 0);
    }

    private static void Fizzle(DrawingContext dc, Point at, double t, double vs, Drawing? doodle)
    {
        const string grey = "#aab2af";
        if (t < 0.40) return;
        double f = Clamp01((t - 0.40) / 0.5);
        double size = Unit(vs) * (1 - 0.55 * f);                // swells then collapses
        double jitter = Math.Sin(t * 40) * 5 * f * vs;
        var c = new Point(at.X + jitter, at.Y - 6 * vs);
        if (doodle is not null) DrawDoodle(dc, doodle, c, Math.Max(2, size * 1.5), 1 - f, false, 50 * f);
        else DrawGlyph(dc, IconKind.Damage, c, Math.Max(2, size), Theme.Brush(grey), 0.8 * (1 - f), Theme.Brush("#6f7a77"));
        for (int i = 0; i < 4; i++)
            dc.DrawEllipse(Fill(grey, 0.5 * (1 - f)), null, new Point(c.X + (i - 1.5) * 13 * vs, c.Y + f * 30 * vs), 4 * vs, 4 * vs);
    }

    private static void StunStars(DrawingContext dc, Point at, double t, double vs)
    {
        double b = Clamp01((t - Contact) / (1 - Contact));
        var centre = new Point(at.X, at.Y - 44 * vs);
        for (int i = 0; i < 4; i++)
        {
            double ang = t * 5 + i * Math.PI / 2;
            var sp = new Point(centre.X + Math.Cos(ang) * 24 * vs, centre.Y + Math.Sin(ang) * 9 * vs);
            DrawGlyph(dc, IconKind.Stun, sp, 15 * vs, Theme.Gold, 0.9 * b, Theme.Brush("#8a6a12"));
        }
    }

    // ---- the flying card: the real card face, drawn as a brush ----

    private void DrawCard(DrawingContext dc, CastPlan p, double t, double h)
    {
        if (t > CardOutEnd || p.CardBrush is null) return;
        double cardH = Math.Min(CardControl.CardHeight * 1.3, h * 0.92);
        double cardW = cardH * (CardControl.CardWidth / CardControl.CardHeight);
        double scale, op; Point pos;
        if (t <= CardInEnd) { double f = Smooth(t / CardInEnd); pos = Lerp(p.Caster, p.Centre, f); scale = 0.4 + 0.6 * f; op = 0.3 + 0.7 * f; }
        else if (t <= CardHoldEnd) { pos = p.Centre; scale = 1; op = 1; }
        else { double f = Smooth((t - CardHoldEnd) / (CardOutEnd - CardHoldEnd)); pos = p.Centre; scale = 1 - 0.25 * f; op = 1 - f; }

        double w = cardW * scale, hh = cardH * scale;
        var rect = new Rect(pos.X - w / 2, pos.Y - hh / 2, w, hh);

        dc.PushOpacity(op);
        // A soft drop shadow so the card lifts off the ring, then the real card face.
        dc.DrawRoundedRectangle(Fill("#0b1c1d", 0.35), null, new Rect(rect.X + 5 * scale, rect.Y + 7 * scale, rect.Width, rect.Height), 14 * scale, 14 * scale);
        dc.DrawRectangle(p.CardBrush, null, rect);
        dc.Pop();
    }

    // ---- the numbers (at least ~48 px, clamped inside the ring) ----

    private void DrawNumbers(DrawingContext dc, CastPlan p, double t, double vs)
    {
        if (p.Shape == CastShape.Fizzle)
        {
            if (t >= 0.5 && NewLook.On)
            {
                var at = Clamp(p, p.Caster, 120 * vs, 60 * vs);
                SpellLook.Rising(new LookBoard(dc, this), at.X, at.Y, "Fizzle", t, vs);
            }
            else if (t >= 0.5) RisingWord(dc, Clamp(p, p.Caster, 120 * vs, 60 * vs), "Fizzle", "#c7cecb", t, vs);
            return;
        }
        if (t < Contact) return;
        double pop = EaseOutBack(Clamp01((t - Contact) / (NumPopEnd - Contact)));

        // Far targets first; a number that would land on one already there goes below it.
        double words = p.Stun && (p.Crit || p.Blocked) ? 48 : p.Stun || p.Crit || p.Blocked ? 28 : 0;
        double apartY = Math.Max(48, 42 * vs) * 1.3 + (12 + words) * vs;
        var taken = new List<(Point At, double Width)>();
        foreach (var tg in p.Targets.OrderBy(x => x.At.Y))
        {
            if (tg.Number.Length == 0) continue;
            string colour = tg.IsHeal ? Palette.SchoolColour("life") : p.Blocked ? Palette.Muted : p.Colour;
            var at = Clamp(p, new Point(tg.At.X, tg.At.Y - 16 * vs), 90 * vs, 40 * vs);
            double wide = Text(tg.Number, Math.Max(48, 42 * vs), colour, bold: true).Width + 28 * vs;
            foreach (var (other, otherWide) in taken.OrderBy(x => x.At.Y))
                if (Math.Abs(other.X - at.X) < (wide + otherWide) / 2 && Math.Abs(other.Y - at.Y) < apartY) at.Y = other.Y + apartY;
            taken.Add((at, wide));
            if (NewLook.On)
            {
                var on = new LookBoard(dc, this);
                SpellLook.Number(on, at.X, at.Y, tg.Number, tg.IsHeal, p.Blocked, p.Crit && !tg.IsHeal, pop, vs);
                int place = 0;
                if (p.Crit && !tg.IsHeal) SpellLook.Word(on, at.X, at.Y, "Critical!", place++, pop, vs);
                else if (p.Blocked) SpellLook.Word(on, at.X, at.Y, "Blocked", place++, pop, vs);
                if (p.Stun) SpellLook.Word(on, at.X, at.Y, "Stunned!", place, pop, vs);
                continue;
            }
            NumberChip(dc, at, tg.Number, colour, pop, vs);
            if (p.Crit && !tg.IsHeal) Word(dc, new Point(at.X, at.Y - 50 * vs), "Critical!", Palette.Gold, pop, vs);
            else if (p.Blocked) Word(dc, new Point(at.X, at.Y - 50 * vs), "Blocked", Palette.Paper, pop, vs);
            if (p.Stun) Word(dc, new Point(at.X, at.Y - (p.Crit || p.Blocked ? 70 : 50) * vs), "Stunned!", Palette.Gold, pop, vs);
        }

        if (p.CasterHealing > 0 && NewLook.On)
        {
            var at = Clamp(p, new Point(p.Caster.X, p.Caster.Y - 16 * vs), 90 * vs, 40 * vs);
            SpellLook.Number(new LookBoard(dc, this), at.X, at.Y, $"+{p.CasterHealing}", true, false, false, pop, vs);
        }
        else if (p.CasterHealing > 0)
            NumberChip(dc, Clamp(p, new Point(p.Caster.X, p.Caster.Y - 16 * vs), 90 * vs, 40 * vs), $"+{p.CasterHealing}", Palette.SchoolColour("life"), pop, vs);
    }

    /// <summary>Keeps a point inside the ring rectangle (inset by the item's half extents), so a number or word never lands
    /// over a side plate or is cut off by the top bar. Falls back to the raw point when the ring box is unset.</summary>
    private static Point Clamp(CastPlan p, Point pt, double halfW, double halfH)
    {
        var b = p.NumberBounds;
        if (b.Width <= 1 || b.Height <= 1) return pt;
        double x = Math.Clamp(pt.X, b.Left + halfW, b.Right - halfW);
        double y = Math.Clamp(pt.Y, b.Top + halfH, b.Bottom - halfH);
        return new Point(x, y);
    }

    private void NumberChip(DrawingContext dc, Point centre, string text, string colour, double pop, double vs)
    {
        var ft = Text(text, Math.Max(48, 42 * vs), colour, bold: true);
        double w = ft.Width + 22 * vs, hh = ft.Height + 8 * vs;
        double s = 0.3 + 0.7 * pop;
        dc.PushOpacity(Math.Min(1, pop * 1.4));
        dc.PushTransform(new ScaleTransform(s, s, centre.X, centre.Y));
        var rect = new Rect(centre.X - w / 2, centre.Y - hh / 2, w, hh);
        dc.DrawRoundedRectangle(Theme.Paper, new Pen(Theme.Brush(colour), 2 * vs), rect, 9, 9);
        dc.DrawText(ft, new Point(centre.X - ft.Width / 2, centre.Y - ft.Height / 2));
        dc.Pop(); dc.Pop();
    }

    private void Word(DrawingContext dc, Point centre, string text, string colour, double pop, double vs)
    {
        var ft = Text(text, 18 * vs, colour, bold: true);
        double w = ft.Width + 12 * vs, hh = ft.Height + 4 * vs;
        dc.PushOpacity(Math.Min(1, pop * 1.4));
        var rect = new Rect(centre.X - w / 2, centre.Y - hh / 2, w, hh);
        dc.DrawRoundedRectangle(Theme.Brush(Palette.Ink), new Pen(Theme.Brush(colour), 1.3 * vs), rect, 6, 6);
        dc.DrawText(ft, new Point(centre.X - ft.Width / 2, centre.Y - ft.Height / 2));
        dc.Pop();
    }

    private void RisingWord(DrawingContext dc, Point at, string text, string colour, double t, double vs)
    {
        double f = Clamp01((t - 0.5) / 0.5);
        var centre = new Point(at.X, at.Y - 10 * vs - f * 34 * vs);
        var ft = Text(text, 22 * vs, colour, bold: true);
        double w = ft.Width + 14 * vs, hh = ft.Height + 5 * vs;
        dc.PushOpacity(Math.Min(1, (0.3 + f) * (1 - f * 0.3)));
        var rect = new Rect(centre.X - w / 2, centre.Y - hh / 2, w, hh);
        dc.DrawRoundedRectangle(Theme.Brush(Palette.Ink), new Pen(Theme.Brush(colour), 1.3 * vs), rect, 6, 6);
        dc.DrawText(ft, new Point(centre.X - ft.Width / 2, centre.Y - ft.Height / 2));
        dc.Pop();
    }

    // ---- helpers ----

    private static FormattedText Text(string s, double size, string hex, bool bold)
    {
        var tf = new Typeface(Theme.Heading, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, Math.Max(1, size), Theme.Brush(hex), 1.0);
    }

    /// <summary>What a spell puts down: the card's own doodle beside the wizard, on the side of the ring's middle so it never hides
    /// a face, or the plain sign of its kind on the wizard when there is no doodle.</summary>
    private void Sign(DrawingContext dc, Drawing? doodle, IconKind kind, Point c, double size, string colour, double opacity, double turn)
    {
        if (doodle is not null)
        {
            double beside = Unit(Math.Max(0.6, ActualHeight / 720.0)) * 1.12;
            DrawDoodle(dc, doodle, new Point(c.X + (c.X <= (Plan?.Centre.X ?? c.X) ? beside : -beside), c.Y), size * 1.7, opacity, false, turn);
        }
        else DrawGlyph(dc, kind, c, size * 0.8, Theme.Brush(colour), opacity, Theme.Brush(Cream), turn);
    }

    /// <summary>A card's doodle with its middle at <paramref name="c"/>; mirrored when it has to run to the left.</summary>
    private static void DrawDoodle(DrawingContext dc, Drawing doodle, Point c, double width, double opacity, bool left, double turn)
    {
        if (opacity <= 0 || width <= 0) return;
        double s = width / Doodles.FrameWidth;
        var m = Matrix.Identity;
        m.Translate(-Doodles.FrameWidth / 2, -Doodles.FrameHeight / 2);
        m.Scale(left ? -s : s, s);
        m.Rotate(turn);
        m.Translate(c.X, c.Y);
        dc.PushOpacity(Math.Min(1, opacity));
        dc.PushTransform(new MatrixTransform(m));
        dc.DrawDrawing(doodle);
        dc.Pop();
        dc.Pop();
    }

    private static void DrawGlyph(DrawingContext dc, IconKind kind, Point c, double size, Brush fill, double opacity, Brush? stroke = null, double rotateDeg = 0)
    {
        if (opacity <= 0 || size <= 0) return;
        var geo = Theme.Glyph(kind);
        dc.PushOpacity(Math.Min(1, opacity));
        var tg = new TransformGroup();
        tg.Children.Add(new ScaleTransform(size / 100.0, size / 100.0));
        tg.Children.Add(new TranslateTransform(c.X - size / 2, c.Y - size / 2));
        if (rotateDeg != 0) tg.Children.Add(new RotateTransform(rotateDeg, c.X, c.Y));
        dc.PushTransform(tg);
        dc.DrawGeometry(fill, stroke is null ? null : new Pen(stroke, 3), geo);
        dc.Pop(); dc.Pop();
    }

    private static SolidColorBrush Fill(string hex, double opacity)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = Math.Clamp(opacity, 0, 1) };
        b.Freeze();
        return b;
    }

    private static Point Lerp(Point a, Point b, double f) => new(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
    private static Point Arc(Point a, Point b, double f, double lift) =>
        new(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f - lift * Math.Sin(Math.PI * f));
    private static double Clamp01(double x) => Math.Clamp(x, 0, 1);
    private static double Smooth(double x) { x = Clamp01(x); return x * x * (3 - 2 * x); }
    private static double EaseOutBack(double x)
    {
        x = Clamp01(x);
        const double c1 = 1.70158, c3 = c1 + 1;
        return 1 + c3 * Math.Pow(x - 1, 3) + c1 * Math.Pow(x - 1, 2);
    }
}
