using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The duelling circle, live: one large ring drawn in perspective, with every wizard standing on its own sigil disc laid into the ring in the reference order (your side owns
/// the bottom and left, theirs the top and right). Each wizard's name/stat plate sits in the gutter on its side of the wide screen (or, for a wide circle of more than four
/// a side, in a row above and below). The acting wizard's disc lights gold and a pointer turns to it; targets glow; the chosen attack's preview stands in the middle. Clicking a
/// wizard (disc, figure or plate) picks it as a target; damage and heal numbers float up; and a cast is drawn over it (the card that flew up, the spell on its way, the number).
/// <para>The Gl2D twin of the WPF <c>CircleView</c>, with the same public surface and the same arithmetic of layout. It <b>listens</b>: everything it shows comes from the
/// <see cref="DuelView"/> given to <see cref="Show"/> and the calls of the screen (<see cref="BeginCast"/>, <see cref="SetCastProgress"/>, <see cref="Float"/> ...); it decides nothing.
/// It is built from the parts of Phase B (<see cref="RingLayer"/>, <see cref="SigilDisc"/>, <see cref="WizardFigure"/>, <see cref="WizardSigns"/>, <see cref="WizardBadge"/> with a <see cref="NamePlate"/>).</para>
/// <para>Differences from WPF, all in how things are painted and timed: the floating numbers and the signs move on <see cref="Tick"/> (there are no WPF animations), a click or the mouse on a figure
/// is found by the circle itself (a figure is hit where its body is, not in its whole box), and the flying card is the real card element scaled (WPF paints it as a brush at the size it is shown at).</para>
/// </summary>
public sealed class CircleView : Element
{
    private readonly RingLayer ring = new();
    private readonly PointerNeedle needle = new();
    private readonly Border preview = new();
    private readonly StackPanel previewBody = new() { Orientation = Orientation.Vertical };
    private readonly FloatLayer floatLayer;
    private readonly CastFxLayer shapesLayer, numbersLayer;
    private readonly CastCardLayer cardLayer = new();

    private readonly Dictionary<Seat, SigilDisc> discs = new();
    private readonly Dictionary<Seat, WizardFigure> figures = new();
    private readonly Dictionary<Seat, WizardBadge> plates = new();
    private readonly Dictionary<Seat, PartScale> boxes = new();
    private readonly Dictionary<Seat, WizardSigns> signs = new();
    private readonly Dictionary<Seat, Rect> discRects = new();       // in the circle's own coordinates (0, 0 = its top left corner)
    private readonly Dictionary<Seat, Rect> figureRects = new();
    private readonly Dictionary<Seat, (double X, double Y, double Width)> plateSpots = new();
    private readonly Dictionary<Seat, Pose> poses = new();
    // Pet places (item 8a, user's picture 2026-12-07): a wizard and the minion on its pet place share one slot, one plate in front and the other behind it like a
    // stacked card, a band of it showing under the front one. Keyed by the WIZARD's seat: the swap button of each pair, where it stands, and the pairs whose minion
    // is in front now. Only what this screen shows.
    private readonly Dictionary<Seat, SwapArrow> swaps = new();
    private readonly Dictionary<Seat, Rect> swapSpots = new();
    private readonly HashSet<Seat> swapped = new();
    private readonly List<Seat> castPoses = new();
    private readonly List<FloatItem> floating = new();

    private IReadOnlyList<WizardChrome> chromes = Array.Empty<WizardChrome>();
    private int sideSize = 1, sizeA = 1, sizeB = 1;          // the places each side takes (they differ in 4 against 8)
    private double viewW, viewH;
    private Rect ringBox;
    private double wideInset;
    private int level = WizardLevels.Default;
    private IReadOnlyCollection<Seat> targetable = Array.Empty<Seat>();
    private IReadOnlyCollection<Seat> picked = Array.Empty<Seat>();
    private Seat? acting;
    private (string Title, IReadOnlyList<string> Lines)? previewContent;
    private Seat? hovered;
    private CastPlan? cast;
    private double castT;

    /// <summary>The number or word that rises over a place; <see cref="Age"/> is the milliseconds since it came.</summary>
    internal sealed record FloatItem(double X, double Y, string Text, string Colour, double Size, bool Linger)
    {
        public double Age { get; set; }
        /// <summary>Above 0: words to be read (a boss's), which stay that many milliseconds, stand still, wrap and go under or over the ones still there.</summary>
        public double Lasts { get; init; }
        /// <summary>Where such words stand and their lines: worked out when they are first drawn.</summary>
        public Rect? Box { get; set; }
        public IReadOnlyList<string> Lines { get; set; } = Array.Empty<string>();
        /// <summary>How the new look shows them: worked out when they are first drawn.</summary>
        public Said? Said { get; set; }
    }

    public CircleView()
    {
        floatLayer = new FloatLayer(this);
        shapesLayer = new CastFxLayer(this, CastFxLayer.Part.Shapes);
        numbersLayer = new CastFxLayer(this, CastFxLayer.Part.Numbers);
        preview.Background = GlTheme.Blend(Palette.Ink, Palette.Paper, 0.80);
        preview.BorderBrush = GlTheme.Gold;
        preview.BorderThickness = new Thickness(1.6);
        preview.CornerRadius = new CornerRadius(8);
        preview.Padding = new Thickness(12, 8, 12, 9);
        preview.Child = previewBody;
        preview.Visibility = Visibility.Collapsed;
        preview.IsHitTestVisible = false;
        BuildTree();
    }

    // ---------------------------------------------------------------- the public surface (as the WPF CircleView)

    public event Action<Seat>? SeatClicked;

    /// <summary>A plate was clicked. Where nobody asks for it, that is a click on the place (<see cref="SeatClicked"/>).</summary>
    public event Action<Seat>? PlateClicked;

    /// <summary>Whose plate opens a page with all their numbers when it is clicked; null = nobody's.</summary>
    public Func<Seat, bool>? HasStats { get; set; }

    /// <summary>The Spells button of a minion's plate.</summary>
    public event Action<MinionKind>? MinionSpellsWanted;

    /// <summary>Room kept free on the left and the right by a wide circle, for columns a page puts over it (start and end screens).</summary>
    public double WideInset
    {
        get => wideInset;
        set { if (Math.Abs(value - wideInset) < 0.5) return; wideInset = Math.Max(0, value); Reposition(); }
    }

    /// <summary>Signs come and go without any motion.</summary>
    public bool AtOnce { get; set; }

    /// <summary>What goes round a wizard moves on, and the numbers that rise over the places rise.</summary>
    public void Tick(double ms)
    {
        foreach (var s in signs.Values) s.Tick(ms);
        for (int i = floating.Count - 1; i >= 0; i--)
        {
            var f = floating[i];
            f.Age += ms;
            if (f.Age >= (f.Lasts > 0 ? f.Lasts : f.Linger ? 2200 : 1400)) floating.RemoveAt(i);
        }
    }

    public WizardSigns SignsOf(Seat seat) => signs[seat];

    public WizardBadge? PlateOf(Seat seat) => plates.GetValueOrDefault(seat);

    /// <summary>Test seam: the swap button of a wizard's pair (null when no minion stands on its pet place).</summary>
    public SwapArrow? SwapOf(Seat wizard) => swaps.GetValueOrDefault(wizard);

    /// <summary>Whether the minion of this wizard's pair is in front now.</summary>
    public bool IsSwapped(Seat wizard) => swapped.Contains(wizard);

    /// <summary>Where a plate stands now (the circle's coordinates), or null.</summary>
    internal (double X, double Y, double Width)? PlateSpot(Seat seat) => plateSpots.TryGetValue(seat, out var s) ? s : null;

    /// <summary>Where a pair's swap button stands now (the circle's coordinates), or null.</summary>
    internal Rect? SwapSpot(Seat wizard) => swapSpots.TryGetValue(wizard, out var r) ? r : null;

    private static Seat PetOf(Seat wizard) => new(wizard.Team, -1 - wizard.Position);

    /// <summary>One place in a row or column of plates: a wizard alone, or a wizard and pet pair (the plate in front, the one behind).</summary>
    private sealed record Slot(Seat Wizard, Seat Front, Seat? Back);

    private List<Slot> SlotsOf(IEnumerable<WizardChrome> side)
    {
        var seats = side.Select(c => c.Seat).ToHashSet();
        var slots = new List<Slot>();
        foreach (var seat in seats.OrderBy(CircleLayout.OrderOf))
        {
            if (seat.Position < 0 && seats.Contains(new Seat(seat.Team, -1 - seat.Position))) continue;   // it goes with its wizard
            if (seat.Position >= 0 && swaps.ContainsKey(seat))
                slots.Add(swapped.Contains(seat) ? new Slot(seat, PetOf(seat), seat) : new Slot(seat, seat, PetOf(seat)));
            else slots.Add(new Slot(seat, seat, null));
        }
        return slots;
    }

    /// <summary>Where a seat's plate stands: alone, or in front of or behind its partner's.</summary>
    private PlateRole RoleOf(Seat seat)
    {
        var wizard = seat.Position < 0 ? new Seat(seat.Team, -1 - seat.Position) : seat;
        if (!swaps.ContainsKey(wizard)) return PlateRole.Alone;
        return (seat.Position < 0) == swapped.Contains(wizard) ? PlateRole.Front : PlateRole.Back;
    }

    /// <summary>The plates in the order they are drawn: the plates behind first, so the plate in front of a pair lies over its partner's (and the mouse finds it first).</summary>
    private IEnumerable<Seat> PlateOrder => chromes.Select(c => c.Seat).Where(boxes.ContainsKey).OrderBy(s => RoleOf(s) == PlateRole.Back ? 0 : 1);

    /// <summary>Test seams: the smallest a figure may be drawn in the last layout, and who is shown.</summary>
    internal double FigureFloor => figMin;
    internal IReadOnlyList<WizardChrome> Chromes => chromes;

    /// <summary>Test seam: the chrome (its <see cref="WizardChrome.Chosen"/> is the planned spell shown on the plate) for a seat, or null.</summary>
    internal WizardChrome? ChromeOf(Seat seat) => chromes.FirstOrDefault(c => c.Seat == seat);

    public WizardFigure FigureOf(Seat seat) => figures[seat];

    /// <param name="view">What the duel looks like now.</param>
    /// <param name="sideSize">How many places a side has (a bigger side than that of any wizard shown still makes room).</param>
    /// <param name="targetable">The places that may be picked now (they glow).</param>
    /// <param name="acting">Whose turn it is (the disc is lit and the pointer turns to it).</param>
    /// <param name="picked">The places already picked for a card on several (the gold ring).</param>
    /// <param name="extraPlans">Item 12a(a): a remote teammate's pick that has arrived but is not yet planned, shown on their plate on top of <see cref="DuelView.Plans"/> (a seat already in Plans wins).</param>
    public void Show(DuelView view, int sideSize, IReadOnlyCollection<Seat> targetable, Seat? acting, IReadOnlyCollection<Seat>? picked = null, IReadOnlyList<PlanView>? extraPlans = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        this.sideSize = Math.Clamp(Math.Max(sideSize, CircleLayout.SideSize(view)), 1, CircleLayout.MaxSide);
        (sizeA, sizeB) = (CircleLayout.TeamSize(view, 0), CircleLayout.TeamSize(view, 1));
        ring.SetPlaces(this.sideSize, sizeA, sizeB);
        this.targetable = targetable;
        this.picked = picked?.ToArray() ?? Array.Empty<Seat>();
        this.acting = acting;
        ring.SetGlobal(view.Global is { } g ? CardArt.For(g.PictureKey, Palette.SchoolColour(g.SchoolId)) : null);
        var plans = extraPlans is not { Count: > 0 } ? view.Plans
            : view.Plans.Concat(extraPlans.Where(e => view.Plans.All(p => p.Seat != e.Seat))).ToArray();
        chromes = view.Wizards.Select(w => DisplayModels.Chrome(w, this.sideSize, plans, view.Player.Seat.Team) with { HasStats = HasStats?.Invoke(w.Seat) ?? false }).ToArray();
        level = view.Player.Level;
        RebuildChildren();
        Reposition();
    }

    /// <summary>Overrides a wizard's pose (for a cast). Pass null to clear back to stand/down.</summary>
    public void SetPose(Seat seat, Pose? pose)
    {
        if (pose is { } p) poses[seat] = p; else poses.Remove(seat);
        if (figures.TryGetValue(seat, out var fig) && chromes.FirstOrDefault(c => c.Seat == seat) is { } ch)
            fig.Set(ch.SchoolId, ch.ColourHex, FacingOf(seat), PoseOf(ch), ch.Picture, ch.IsFigure);
    }

    public void SetPreview(string title, IReadOnlyList<string> lines)
    {
        previewContent = (title, lines);
        previewBody.Children.Clear();
        previewBody.Children.Add(new TextBlock
        {
            Text = title, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = GlTheme.Brush(Palette.Gold), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3),
        });
        foreach (var line in lines)
            previewBody.Children.Add(new TextBlock { Text = line, FontSize = 13, Foreground = GlTheme.Brush(Palette.Paper), TextWrapping = TextWrapping.Wrap });
        preview.Visibility = Visibility.Visible;
        Reposition();
    }

    public void ClearPreview()
    {
        previewContent = null;
        preview.Visibility = Visibility.Collapsed;
    }

    /// <summary>A number or a word rising and fading over a place (damage in its school colour, heal in green). It stands where the place is now: nothing is shown before the circle has been laid out.</summary>
    /// <param name="linger">Rises slower and stays about two seconds: the number of a cast that is over.</param>
    /// <param name="lasts">Above 0: see <see cref="FloatItem.Lasts"/>.</param>
    public void Float(Seat seat, string text, string colourHex, double size = 30, bool linger = false, double lasts = 0)
    {
        if (!discRects.TryGetValue(seat, out var r)) return;
        floating.Add(new FloatItem(r.X + r.Width / 2, r.Y - r.Height * 0.2, text, colourHex, size, linger) { Lasts = lasts });
    }

    public void ClearFloats() => floating.Clear();

    /// <summary>
    /// Starts the cast animation for a step: the caster poses to cast, and a plan is made so the flying card, the school-colour effect shape, the target reaction and the big number
    /// can all be drawn as a function of progress. Must be called after the circle has been shown (the places are known).
    /// </summary>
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
            targets.Add(new CastTarget(hit.Target, number, hit.Healing > 0 && hit.Damage == 0, hit.Defeated));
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

        // A real card face, built from the cast spell exactly as the hand builds it, flown up and shown large.
        var card = new CardControl { IsHitTestVisible = false };
        card.Update(DisplayModels.Face(new CardView(0, spell, step.IsTreasure, true), step.After.Player.Level), selected: false);
        card.Measure(new Size(CardControl.CardWidth, CardControl.CardHeight));
        card.Arrange(new Rect(0, 0, CardControl.CardWidth, CardControl.CardHeight));

        cast = new CastPlan
        {
            Caster = step.Caster,
            Colour = colour,
            Shape = shape,
            SettleIcon = later ? IconKind.Waiting : SettleIconFor(spell),
            Doodle = CardArt.For(spell.PictureKey, colour, dim: fizzled, wild: DisplayModels.IsWild(spell)),
            Stun = stun,
            Crit = crit,
            Blocked = blocked,
            Targets = targets.Count > 0 ? targets : new[] { new CastTarget(step.Caster, "", false, false) },
            CasterHealing = step.CasterHealing,
            Card = card,
        };
        castT = 0;
        cardLayer.Set(card);
        ArrangeCast();
        PlaceCard();

        castPoses.Add(step.Caster);
        SetPose(step.Caster, Pose.Cast);
    }

    /// <summary>Advances the cast drawing to a point in [0,1]. Also flips struck targets to a recoil once the spell lands.</summary>
    public void SetCastProgress(double t)
    {
        if (cast is not { } plan) return;
        t = Math.Clamp(t, 0.0, 1.0);
        castT = t;
        PlaceCard();

        if (t >= CastPaint.Contact && plan.Shape != CastShape.Fizzle)
            foreach (var hit in HitSeats(plan))
                if (!castPoses.Contains(hit) && chromes.FirstOrDefault(c => c.Seat == hit) is { IsDefeated: false })
                {
                    castPoses.Add(hit);
                    SetPose(hit, Pose.Hit);
                }
    }

    /// <summary>Ends the cast drawing and returns every posed figure to its resting pose.</summary>
    public void ClearCast()
    {
        cast = null;
        castT = 0;
        cardLayer.Set(null);
        foreach (var seat in castPoses.ToList()) SetPose(seat, null);
        castPoses.Clear();
    }

    // ---------------------------------------------------------------- for the layers (and the tests)

    internal CastPlan? CastPlan => cast;

    internal double CastProgress => castT;

    internal IReadOnlyList<FloatItem> FloatingNow => floating;

    internal CastCardLayer CardLayer => cardLayer;

    /// <summary>The disc element of a place.</summary>
    internal SigilDisc DiscOf(Seat seat) => discs[seat];

    /// <summary>The shape the cast in hand throws (null when there is none).</summary>
    internal CastShape? CastShapeNow => cast?.Shape;

    /// <summary>Whether the gold needle that points at the acting wizard's disc is drawn.</summary>
    internal bool PointerShown => needle.Visibility == Visibility.Visible;

    /// <summary>The preview of the chosen attack, where it stands (the circle's coordinates), or null when it is not shown.</summary>
    internal Rect? PreviewRect => preview.Visibility == Visibility.Visible ? previewSpot : null;

    /// <summary>The box of a place's disc, in the circle's coordinates.</summary>
    internal Rect DiscRect(Seat seat) => discRects.TryGetValue(seat, out var r) ? r : default;

    /// <summary>The box of a place's figure, in the circle's coordinates.</summary>
    internal Rect FigureRect(Seat seat) => figureRects.TryGetValue(seat, out var r) ? r : default;

    /// <summary>The ring's box, in the circle's coordinates.</summary>
    internal Rect RingBox => ringBox;

    /// <summary>Whose place is under a point (absolute): its figure first (as it stands in front of every disc), else its disc; the nearest one in front first.</summary>
    internal Seat? SeatAt(Point p)
    {
        var local = new Point(p.X - RenderBounds.X, p.Y - RenderBounds.Y);
        var front = chromes.OrderByDescending(c => SpotOf(c.Seat).Depth).ToList();
        foreach (var c in front)
            if (figureRects.TryGetValue(c.Seat, out var f))
            {
                double side = f.Width * 0.2;     // the figure's box is wider than the wizard and staff in it
                if (new Rect(f.X + side, f.Y, f.Width - 2 * side, f.Height).Contains(local)) return c.Seat;
            }
        foreach (var c in front)
            if (discRects.TryGetValue(c.Seat, out var d) && d.Width > 0 && d.Height > 0)
            {
                double dx = (local.X - (d.X + d.Width / 2)) / (d.Width / 2), dy = (local.Y - (d.Y + d.Height / 2)) / (d.Height / 2);
                if (dx * dx + dy * dy <= 1) return c.Seat;
            }
        return null;
    }

    /// <summary>The point over a seat's disc where a spell leaves or lands: up at the figure's chest/head, clear of the ring's centre emblem, so bolts, settling shapes and numbers read against the felt rather than the stonework.</summary>
    internal Point CastPointOf(Seat seat) =>
        discRects.TryGetValue(seat, out var r) && figureRects.TryGetValue(seat, out var f)
            ? new Point(r.X + r.Width / 2, f.Y + f.Height * 0.26)      // as high on a small one far away as on a large one near by
            : new Point(ringBox.X + ringBox.Width / 2, ringBox.Y + ringBox.Height / 2);

    /// <summary>The cast as it lies on the ring now.</summary>
    internal CastScene CastSceneNow(CastPlan plan) => new(
        CastPointOf(plan.Caster),
        new Point(ringBox.X + ringBox.Width / 2, ringBox.Y + ringBox.Height * 0.44),
        plan.Targets.Select(t => (CastPointOf(t.Seat), t.Number, t.IsHeal, t.Defeated)).ToArray(),
        ringBox, viewH);

    /// <summary>The seats that should recoil: damaged targets.</summary>
    private static IReadOnlyList<Seat> HitSeats(CastPlan plan) =>
        plan.Targets.Where(t => CastPaint.IsHit(t.Number)).Select(t => t.Seat).Distinct().ToArray();

    // ---------------------------------------------------------------- building

    private Facing FacingOf(Seat seat) => seat.Team == 0 ? Facing.Away : Facing.Toward;

    private Pose PoseOf(WizardChrome ch) => ch.IsDefeated ? Pose.Down : poses.TryGetValue(ch.Seat, out var p) ? p : Pose.Stand;

    private SeatSpot SpotOf(Seat seat) => CircleLayout.Of(seat, sideSize, seat.Team == 0 ? sizeA : sizeB);

    private bool Wide => CircleLayout.IsWide(sideSize);

    /// <summary>The tree in its order: the ring, the needle, every disc (so a wizard stands in front of every disc), then each wizard with the back of its signs behind and the front before, the plates, the preview, the floating numbers and the cast.</summary>
    private void BuildTree()
    {
        ClearChildren();
        AddChild(ring);
        AddChild(needle);
        foreach (var c in chromes.OrderBy(c => SpotOf(c.Seat).Depth)) if (discs.TryGetValue(c.Seat, out var d)) AddChild(d);
        foreach (var c in chromes.OrderBy(c => SpotOf(c.Seat).Depth))
            if (figures.TryGetValue(c.Seat, out var f))
            {
                AddChild(signs[c.Seat].Back);
                AddChild(f);
                AddChild(signs[c.Seat].Front);
            }
        foreach (var seat in PlateOrder) AddChild(boxes[seat]);
        foreach (var a in swaps.Values) AddChild(a);
        AddChild(preview);
        AddChild(floatLayer);
        AddChild(shapesLayer);
        AddChild(cardLayer);
        AddChild(numbersLayer);
    }

    private void RebuildChildren()
    {
        var seats = chromes.Select(c => c.Seat).ToHashSet();
        foreach (var seat in discs.Keys.Where(s => !seats.Contains(s)).ToList())
        {
            discs.Remove(seat); figures.Remove(seat); plates.Remove(seat); boxes.Remove(seat); signs.Remove(seat);
            if (hovered == seat) hovered = null;
        }

        foreach (var chrome in chromes)
        {
            var seat = chrome.Seat;
            if (!discs.ContainsKey(seat))
            {
                var disc = new SigilDisc { IsHitTestVisible = true };
                disc.Clicked += () => SeatClicked?.Invoke(seat);
                discs[seat] = disc;
            }
            if (!figures.ContainsKey(seat))
            {
                figures[seat] = new WizardFigure { IsHitTestVisible = false };      // the circle finds a click or the mouse on a figure itself
                signs[seat] = new WizardSigns();
            }
            if (!plates.ContainsKey(seat))
            {
                var plate = new WizardBadge { Plate = new NamePlate(), ChosenView = ChosenFor };
                plate.Clicked += s => (PlateClicked ?? SeatClicked)?.Invoke(s);
                plate.MinionSpellsWanted += k => MinionSpellsWanted?.Invoke(k);
                plates[seat] = plate;
                boxes[seat] = new PartScale(plate, PartScale.Fixed(1));
            }
        }

        foreach (var chrome in chromes)
            discs[chrome.Seat].Set(chrome.ColourHex, chrome.Seat.Team, chrome.Mark, chrome.Pips,
                acting: acting == chrome.Seat, targetable: targetable.Contains(chrome.Seat), defeated: chrome.IsDefeated, picked: picked.Contains(chrome.Seat));
        foreach (var chrome in chromes)
        {
            var fig = figures[chrome.Seat];
            fig.Set(chrome.SchoolId, chrome.ColourHex, FacingOf(chrome.Seat), PoseOf(chrome), chrome.Picture, chrome.IsFigure);
            fig.Wearing = chrome.Wearing;
            fig.Opacity = chrome.Minion is { Arriving: true } ? 0.6 : 1;      // not really there before the next round
            signs[chrome.Seat].Set(chrome.Look, AtOnce, small: chrome is { Minion: not null, Shape: null });
        }
        // Pairs: a minion on a pet place with its wizard there too.
        var pairs = chromes.Where(c => c.Seat.Position < 0).Select(c => new Seat(c.Seat.Team, -1 - c.Seat.Position)).Where(seats.Contains).ToHashSet();
        foreach (var gone in swaps.Keys.Where(w => !pairs.Contains(w)).ToList()) swaps.Remove(gone);
        swapped.IntersectWith(pairs);                          // a new minion later starts with its wizard's plate big again
        foreach (var wizard in pairs.Where(w => !swaps.ContainsKey(w)))
        {
            var swap = new SwapArrow();
            swap.Swapped += () =>
            {
                if (!swapped.Remove(wizard)) swapped.Add(wizard);
                RebuildChildren();
                Reposition();
            };
            swaps[wizard] = swap;
        }

        foreach (var chrome in chromes)
        {
            var plate = plates[chrome.Seat];
            plate.Level = level;
            plate.SetRole(RoleOf(chrome.Seat));
            plate.Update(chrome, acting: acting == chrome.Seat, targetable: targetable.Contains(chrome.Seat), picked: picked.Contains(chrome.Seat));
        }
        BuildTree();
    }

    /// <summary>The small card of a spell a wizard chose, with the signs of the places it is aimed at after it. The mouse on the card shows the whole card.</summary>
    private static Element? ChosenFor(ChosenCard chosen, int level)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var card = new CardControl();
        card.Update(DisplayModels.Face(new CardView(0, chosen.Spell, false, true), level), selected: false);
        var small = new PartScale(card, PartScale.Fixed(WizardChosenScale));
        small.ToolTip = new HoverTip(250, () =>
        {
            var whole = new CardControl();
            whole.Update(DisplayModels.Face(new CardView(0, chosen.Spell, false, true), level), selected: false);
            return whole;
        }, HoverTip.Side.Left, () => HoverTip.OnScreen(small));
        row.Children.Add(small);
        if (chosen.Targets.Count == 0) return row;
        if (!NewLook.On) row.Children.Add(new TextBlock
        {
            Text = "→", FontSize = 20, FontWeight = FontWeight.Bold, Foreground = GlTheme.Paper, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 3, 0),
        });
        foreach (var (team, mark) in chosen.Targets)
            row.Children.Add(new SignDot(team, mark, NewLook.On && row.Children.Count == 1) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(1, 0, 1, 0) });
        return row;
    }

    /// <summary>How large the chosen card is beside a plate.</summary>
    internal const double WizardChosenScale = 0.3;

    // ---------------------------------------------------------------- layout (the arithmetic of the WPF CircleView.Reposition)

    protected override Size MeasureOverride(Size available) => new(double.IsInfinity(available.Width) ? 0 : available.Width, double.IsInfinity(available.Height) ? 0 : available.Height);

    public override Rect? ClipToBounds => RenderBounds;

    protected override Size ArrangeOverride(Size finalSize)
    {
        viewW = finalSize.Width;
        viewH = finalSize.Height;
        Reposition();
        return finalSize;
    }

    /// <summary>The smallest a figure may be drawn this layout: 96, less only when the scene would not fit between the rows of plates.</summary>
    private double figMin = 96;

    private void Reposition()
    {
        double w = viewW, h = viewH;
        if (w <= 0 || h <= 0) return;

        // Side gutters hold the name/stat plates. Wide enough that each plate clears ~200 px at 1280; the ring takes what is left. A wide circle (more than four a side) has its
        // plates in a row above (the other side) and below (yours), and the ring takes the whole width.
        bool wide = Wide;
        double gutter = wide ? 0 : Math.Clamp(w * 0.2, 190, 316);
        double inset = wide ? Math.Min(wideInset, w * 0.3) : 0, inner = w - 2 * inset;
        double ringLeft = wide ? inset + inner * 0.06 : gutter, ringW = wide ? inner * 0.88 : Math.Max(120, w - 2 * gutter);

        double discFrac = wide ? 0.072 : sideSize switch { 1 => 0.19, 2 => 0.165, 3 => 0.142, 4 => 0.122, _ => 0.15 };
        double figFrac = wide ? 0.34 : sideSize switch { 1 => 0.62, 2 => 0.54, 3 => 0.46, 4 => 0.40, _ => 0.5 };

        plateSpots.Clear();
        swapSpots.Clear();
        discRects.Clear();
        figureRects.Clear();

        // Fit the ring AND the figures: a far wizard's hat must clear the top bar and the near wizards keep their feet on screen. Reserve the figure extents above/below the
        // ring, shrinking the ring if the whole scene cannot fit.
        double topMargin = 6, botMargin = 6;
        if (wide)
        {
            topMargin += PlaceRow(chromes.Where(c => c.Seat.Team == 1), w, h, top: true) + 4;
            botMargin += PlaceRow(chromes.Where(c => c.Seat.Team == 0), w, h, top: false) + 4;
        }
        double ringH = Math.Min(ringW * 0.56, h - topMargin - botMargin);
        figMin = 96;
        for (int iter = 0; iter < 40; iter++)
        {
            var (mnTop, mxBot) = FigureExtents(ringH, ringW, discFrac, figFrac);
            double span = mxBot - mnTop, avail = h - topMargin - botMargin;
            if (span <= avail) break;
            // Nothing may spill under the plates (user, 2026-12-07): a smaller ring first, then a flatter one down to 84 (the people matter more than the floor),
            // then smaller figures, then a flatter ring still.
            if (ringH > 120) ringH = Math.Max(120, ringH * Math.Max(0.6, avail / span));
            else if (ringH > 84) ringH = Math.Max(84, ringH * 0.93);
            else if (figMin > 56) figMin = Math.Max(56, figMin * 0.95);
            else if (ringH > 60) ringH = Math.Max(60, ringH * 0.9);
            else break;
        }
        var (minTop, maxBot) = FigureExtents(ringH, ringW, discFrac, figFrac);
        double lowBound = topMargin - minTop, highBound = h - botMargin - maxBot;
        double ringTop = highBound >= lowBound ? Math.Clamp((h - ringH) / 2, lowBound, highBound) : lowBound;

        ring.Width = ringW; ring.Height = ringH;
        ringBox = new Rect(ringLeft, ringTop, ringW, ringH);

        foreach (var chrome in chromes)
        {
            var spot = SpotOf(chrome.Seat);
            double scale = CircleLayout.Scale(spot.Depth);
            double cx = ringLeft + spot.X * ringW;
            double cy = ringTop + spot.Y * ringH;

            double discW = ringW * discFrac * scale;
            double discH = discW * 0.5;
            discs[chrome.Seat].Width = discW; discs[chrome.Seat].Height = discH;
            discRects[chrome.Seat] = new Rect(cx - discW / 2, cy - discH / 2, discW, discH);

            double figH = Math.Clamp(ringH * figFrac * scale, figMin, 340);
            double figW = figH * 0.625;
            var fig = figures[chrome.Seat];
            fig.Width = figW; fig.Height = figH;
            foreach (var layer in new[] { signs[chrome.Seat].Back, signs[chrome.Seat].Front }) { layer.Width = figW; layer.Height = figH; }
            figureRects[chrome.Seat] = new Rect(cx - figW / 2, cy + discH * 0.16 - figH, figW, figH);
        }

        if (!wide)
        {
            PlaceColumn(chromes.Where(c => c.Seat.Team == 0), gutter, left: 8, h);
            PlaceColumn(chromes.Where(c => c.Seat.Team == 1), gutter, left: w - gutter + 8, h);
        }

        PlacePointer();
        PlacePreview();
        ArrangeAll();
    }

    /// <summary>The topmost and bottommost figure edges (relative to the ring top), across every seat, for a candidate ring height: the span the scene must leave room for so no head is clipped and no feet fall off the bottom.</summary>
    private (double MinTop, double MaxBot) FigureExtents(double ringH, double ringW, double discFrac, double figFrac)
    {
        if (chromes.Count == 0) return (0, ringH);
        double minTop = double.MaxValue, maxBot = double.MinValue;
        foreach (var chrome in chromes)
        {
            var spot = SpotOf(chrome.Seat);
            double scale = CircleLayout.Scale(spot.Depth);
            double discH = ringW * discFrac * scale * 0.5;
            double figH = Math.Clamp(ringH * figFrac * scale, figMin, 340);
            double cy = spot.Y * ringH;
            minTop = Math.Min(minTop, cy + discH * 0.16 - figH * (1 + SignLayer.AboveHead));
            maxBot = Math.Max(maxBot, cy + discH * 0.5);   // reserve the disc's front rim so the near disc is not clipped
        }
        return (minTop, maxBot);
    }

    /// <summary>The plates of one side in a row across the top or the bottom, in the order of their places (left to right, as they stand). Gives the height of the row.</summary>
    private double PlaceRow(IEnumerable<WizardChrome> side, double w, double h, bool top)
    {
        var slots = SlotsOf(side);
        if (slots.Count == 0) return 0;
        const double gap = 6;
        int count = Math.Max(slots.Count, 4);
        double plateW = Math.Min(230, (w - 16 - gap * (count - 1)) / count);
        double rowH = 0;
        foreach (var slot in slots)
            rowH = Math.Max(rowH, MeasureSlot(slot, Math.Min(1, plateW / 190), 1, plateW, null));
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

    private void PlaceColumn(IEnumerable<WizardChrome> side, double gutter, double left, double h)
    {
        double plateW = gutter - 12;
        var items = SlotsOf(side).Select(s => (slot: s, targetY: discRects.TryGetValue(s.Wizard, out var r) ? r.Y + r.Height / 2 : h / 2)).OrderBy(t => t.targetY).ToList();
        if (items.Count == 0) return;

        // Full plates when they fit, else smaller ones (the last resort below only takes effect in a window smaller than 1280x720).
        double gap = 6, avail = h - 8, total = 0;
        foreach (var (size, lines) in new (double, int?)[] { (1.35, null), (1.18, null), (1, null), (0.9, 2), (0.8, 2), (0.8, 1), (0.7, 1) })
        {
            gap = size < 1 ? 4 : 6;
            total = gap * (items.Count - 1);
            foreach (var (slot, _) in items) total += MeasureSlot(slot, Math.Min(size, plateW / 190), lines, plateW, null);
            if (total <= avail) break;
        }
        double scale = total > avail && total > 0 ? Math.Max(0.48, avail / total) : 1.0;
        double sgap = gap * scale;

        // Measure at the final scale and total the block, then place the whole column as one unit: anchored near the first wizard's disc but shifted up so the last plate is never clipped.
        var heights = new List<double>(items.Count);
        double blockH = sgap * (items.Count - 1);
        foreach (var (slot, _) in items)
        {
            double ph = MeasureSlot(slot, null, null, plateW, scale < 1.0 ? scale : null);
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

    /// <summary>Sizes a slot's plates and gives the height it takes: the plate in front with the band under it, where the plate behind shows (it takes no room of
    /// its own). A null <paramref name="size"/> keeps the sizes set before and only (re)measures, with <paramref name="scale"/> as a last-resort shrink.</summary>
    private double MeasureSlot(Slot slot, double? size, int? lines, double plateW, double? scale)
    {
        var front = boxes[slot.Front];
        front.Rule = PartScale.Fixed(scale ?? 1);
        if (size is { } z) plates[slot.Front].SetSize(z, lines, plateW);
        front.Measure(new Size(plateW, double.PositiveInfinity));
        if (slot.Back is { } backSeat)
        {
            double bz = plates[slot.Front].PlateSize, backW = BackWidth(plateW, bz);
            var back = boxes[backSeat];
            back.Rule = PartScale.Fixed(scale ?? 1);
            if (size is not null) plates[backSeat].SetSize(bz, 0, backW);
            back.Measure(new Size(backW, double.PositiveInfinity));
        }
        return front.DesiredSize.Height;
    }

    /// <summary>The plate behind starts <see cref="NamePlate.BackIn"/> right of the front plate's left edge and reaches <see cref="NamePlate.BackOut"/> past its right edge.</summary>
    private static double BackWidth(double plateW, double size) => plateW + (NamePlate.BackOut - NamePlate.BackIn) * size;

    /// <summary>The swap button: a disc this large (in the plate's units) pinned on the lower left corner of the front plate, over the left end of the band.</summary>
    internal const double SwapSize = 30, SwapLeft = 1, SwapTop = 72;

    /// <summary>Puts a slot at its place: the plate in front at (x, y), the plate behind it moved right and down so only its band shows under the front plate, the
    /// swap button on the corner of the two.</summary>
    private void PutSlot(Slot slot, double x, double y, double plateW, double scale)
    {
        plateSpots[slot.Front] = (x, y, plateW);
        if (slot.Back is not { } backSeat) return;
        double z = plates[slot.Front].PlateSize, k = z * scale;
        plateSpots[backSeat] = (x + NamePlate.BackIn * k, y + NamePlate.Hidden * k, BackWidth(plateW, z));
        swapSpots[slot.Wizard] = new Rect(x + SwapLeft * k, y + SwapTop * k, SwapSize * k, SwapSize * k);
    }

    /// <summary>A flat gold needle lying on the ring floor: it starts just outside the centre emblem and reaches toward (not over) the acting disc, stopping short of its rim. Squashed thin, built straight in ring coordinates so no figure is covered.</summary>
    private void PlacePointer()
    {
        if (acting is not { } a || !discRects.TryGetValue(a, out var r)) { needle.Set(null); return; }
        var centre = new Point(ringBox.X + ringBox.Width / 2, ringBox.Y + ringBox.Height / 2);
        var disc = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        double dx = disc.X - centre.X, dy = disc.Y - centre.Y, dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist < 2) { needle.Set(null); return; }
        (dx, dy) = (dx / dist, dy / dist);
        var start = new Point(centre.X + dx * dist * 0.26, centre.Y + dy * dist * 0.26);
        var end = new Point(centre.X + dx * (dist - r.Height * 0.55), centre.Y + dy * (dist - r.Height * 0.55));
        double hw = Math.Clamp(Math.Min(ringBox.Width, ringBox.Height) * 0.012, 3.0, 7.0);   // half-width of the needle base
        needle.Set((start, end, hw));
    }

    private Rect previewSpot;

    private void PlacePreview()
    {
        if (previewContent is null) { preview.Visibility = Visibility.Collapsed; return; }
        preview.Visibility = Visibility.Visible;
        preview.MaxWidth = Math.Min(360, ringBox.Width * 0.5);
        preview.Measure(new Size(preview.MaxWidth, double.PositiveInfinity));
        var sz = preview.DesiredSize;
        var at = FreeSpot(new Point(ringBox.X + ringBox.Width / 2, ringBox.Y + ringBox.Height / 2), sz);
        previewSpot = new Rect(at.X, at.Y, sz.Width, sz.Height);
    }

    /// <summary>The place nearest to the middle of the circle where a panel of this size covers no wizard.</summary>
    private Point FreeSpot(Point centre, Size size)
    {
        var bodies = figureRects.Values.Select(f =>
        {
            double side = f.Width * 0.2;   // the figure's box is wider than the wizard and staff in it
            return new Rect(f.X + side, f.Y, f.Width - 2 * side, f.Height);
        }).ToList();
        for (double r = 0; r <= 320; r += 8)
            for (int deg = 0; deg < 360; deg += 15)   // to the right first, then round
            {
                double a = deg * Math.PI / 180;
                var spot = new Rect(centre.X + r * Math.Cos(a) - size.Width / 2, centre.Y + r * Math.Sin(a) - size.Height / 2, size.Width, size.Height);
                if (!bodies.Any(b => Intersects(b, spot))) return new Point(spot.X, spot.Y);
            }
        return new Point(centre.X - size.Width / 2, centre.Y - size.Height / 2);
    }

    private static bool Intersects(Rect a, Rect b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    /// <summary>Puts every part where the last layout worked out (the circle's coordinates plus where the circle is).</summary>
    private void ArrangeAll()
    {
        double ox = RenderBounds.X, oy = RenderBounds.Y;
        void Put(Element e, double x, double y, double w, double h)
        {
            e.Measure(new Size(w, h));
            e.Arrange(new Rect(ox + x, oy + y, w, h));
        }
        Put(ring, ringBox.X, ringBox.Y, ringBox.Width, ringBox.Height);
        foreach (var layer in new Element[] { needle, floatLayer, shapesLayer, numbersLayer }) Put(layer, 0, 0, viewW, viewH);
        foreach (var chrome in chromes)
        {
            var seat = chrome.Seat;
            var d = discRects[seat];
            Put(discs[seat], d.X, d.Y, d.Width, d.Height);
            var f = figureRects[seat];
            Put(figures[seat], f.X, f.Y, f.Width, f.Height);
            Put(signs[seat].Back, f.X, f.Y, f.Width, f.Height);
            Put(signs[seat].Front, f.X, f.Y, f.Width, f.Height);
            if (plateSpots.TryGetValue(seat, out var spot))
            {
                var box = boxes[seat];
                box.Measure(new Size(spot.Width, double.PositiveInfinity));     // as it is now (a minion's Spells button makes it taller)
                box.Arrange(new Rect(ox + spot.X, oy + spot.Y, box.DesiredSize.Width, box.DesiredSize.Height));
            }
        }
        foreach (var (wizard, spot) in swapSpots)
            if (swaps.TryGetValue(wizard, out var swap)) Put(swap, spot.X, spot.Y, spot.Width, spot.Height);
        if (preview.Visibility == Visibility.Visible)
        {
            preview.Measure(new Size(preview.MaxWidth, double.PositiveInfinity));
            preview.Arrange(new Rect(ox + previewSpot.X, oy + previewSpot.Y, preview.DesiredSize.Width, preview.DesiredSize.Height));
        }
        ArrangeCast();
    }

    private void ArrangeCast()
    {
        cardLayer.Measure(new Size(CardControl.CardWidth, CardControl.CardHeight));
        cardLayer.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, CardControl.CardWidth, CardControl.CardHeight));
    }

    /// <summary>Puts the flying card where the cast's progress says: it comes up from the caster to the middle, stays to be read, and goes.</summary>
    private void PlaceCard()
    {
        if (cast is not { } plan || CastPaint.CardAt(CastSceneNow(plan), castT) is not { } card) { cardLayer.Hide(); return; }
        double cardH = Math.Min(CardControl.CardHeight * 1.3, viewH * 0.92);
        cardLayer.Place(card.At, cardH / CardControl.CardHeight * card.Scale, card.Opacity, card.Scale);
    }

    // ---------------------------------------------------------------- the mouse

    public override Element? HitTest(Point p)
    {
        if (Visibility != Visibility.Visible || !IsHitTestVisible) return null;
        foreach (var swap in swaps.Values) if (swap.HitTest(p) is { } onSwap) return onSwap;
        foreach (var seat in PlateOrder.Reverse())
            if (boxes[seat].HitTest(p) is { } onPlate) return onPlate;
        if (SeatAt(p) is not null && !OnDisc(p)) return this;
        return base.HitTest(p);
    }

    /// <summary>True when the point is on a disc and on no figure: the disc takes the click itself.</summary>
    private bool OnDisc(Point p)
    {
        var local = new Point(p.X - RenderBounds.X, p.Y - RenderBounds.Y);
        foreach (var c in chromes)
            if (figureRects.TryGetValue(c.Seat, out var f))
            {
                double side = f.Width * 0.2;
                if (new Rect(f.X + side, f.Y, f.Width - 2 * side, f.Height).Contains(local)) return false;
            }
        return true;
    }

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left) return;
        if (SeatAt(e.Position) is not { } seat) return;
        SeatClicked?.Invoke(seat);
        e.Handled = true;
    }

    /// <summary>The mouse on a figure (or a disc) shows the Spells button of a minion on its plate.</summary>
    public override void OnMouseMove(MouseEventArgs e) => Hover(SeatAt(e.Position));

    public override void OnMouseLeave(MouseEventArgs e) => Hover(null);

    private void Hover(Seat? seat)
    {
        if (seat == hovered) return;
        if (hovered is { } old && plates.TryGetValue(old, out var was)) was.FigureHovered = false;
        hovered = seat;
        if (seat is { } now && plates.TryGetValue(now, out var plate)) plate.FigureHovered = true;
    }

    // ---------------------------------------------------------------- what a cast looks like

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

    /// <summary>The distinct travelling/settling shape for a non-attack, non-heal spell, from its first laid effect: a blade planting, a shield doming, a trap snapping, a weakness drooping, an over-time cycle, or a plain settling sigil.</summary>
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
}

/// <summary>A round marker of a place in the ring (a ring of dark wood with the place's sign in its colour): where a chosen spell is aimed, beside the small card on a plate. The Gl2D twin of the WPF <c>SignDot</c>.</summary>
internal sealed class SignDot : Element
{
    private readonly int team, mark;
    private readonly bool arrow;

    /// <param name="arrow">New look: the first of a row has the arrow before it.</param>
    public SignDot(int team, int mark, bool arrow = false)
    {
        (this.team, this.mark, this.arrow) = (team, mark, arrow);
        (Width, Height) = (arrow ? 24 + DuelLook.ArrowWide : 24, 24);
        ToolTip = $"At the {PlaceSign.Name(team, mark)}";
    }

    protected override Size MeasureOverride(Size available) => new(Width, 24);

    public override void OnRender(DrawingContext dc)
    {
        if (NewLook.On) { DuelLook.Aim(new LookBoard(dc, RenderBounds), PlaceSign.Name(team, mark), PlaceSign.Colour(team, mark), arrow); return; }
        var c = new Point(RenderBounds.X + 12, RenderBounds.Y + 12);
        dc.DrawEllipse(GlTheme.Brush("#140c06"), new Pen(GlTheme.Brush("#e9cf97"), 1.2), c, 11.4, 11.4);
        PlaceSign.Draw(dc, PlaceSign.Name(team, mark), c, 7.6, GlTheme.Brush(PlaceSign.Colour(team, mark)), GlTheme.Brush("#140c06"));
    }
}
