using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The duelling circle as a quiet backdrop for the title and the start screen: the ring floor, a sigil disc and a wizard on every place, nothing else (no plates, no signs).
/// A stand-in for the WPF <c>CircleView</c> that those pages use, built from the same Gl2D parts a duel is made of (<see cref="RingLayer"/>, <see cref="SigilDisc"/>,
/// <see cref="WizardFigure"/>) and laid out by the same arithmetic as <c>CircleView.Reposition</c> (the ring box, the sizes of the discs and figures by the size of a side),
/// so it stands where the WPF one does. The duel's own circle (Lane D1) takes the place of this in the duel; the page backdrops may switch to it too.
/// </summary>
public sealed class BackdropRing : Element
{
    private readonly RingLayer ring = new();
    private readonly List<(Seat Seat, string School)> seats = new();
    private readonly Dictionary<Seat, SigilDisc> discs = new();
    private readonly Dictionary<Seat, WizardFigure> figures = new();
    private IReadOnlyCollection<Seat> picked = Array.Empty<Seat>();
    private int sideSize = 1, sizeA = 1, sizeB = 1;
    private double wideInset;

    public BackdropRing() => AddChild(ring);

    /// <summary>A place was clicked: its disc or its wizard.</summary>
    public event Action<Seat>? SeatClicked;

    /// <summary>Where the wizards stand now, in the order they were shown.</summary>
    public IReadOnlyList<(Seat Seat, string School)> Seats => seats;

    /// <summary>Room kept free on the left and the right by a wide circle (more than four a side), for the columns a page puts over it.</summary>
    public double WideInset
    {
        get => wideInset;
        set { if (Math.Abs(value - wideInset) < 0.5) return; wideInset = Math.Max(0, value); OwnerHost?.InvalidateLayout(); }
    }

    private bool Wide => CircleLayout.IsWide(sideSize);

    public override Rect? ClipToBounds => RenderBounds;

    /// <summary>Puts the wizards on their places.</summary>
    /// <param name="side">The places a side has (1 to 4, or 8): a bigger side than that of any wizard shown still makes room.</param>
    /// <param name="wizards">Each place and the school of the wizard on it ("random" is a plain grey one).</param>
    /// <param name="chosen">The places drawn as picked (the gold ring round the disc).</param>
    /// <param name="pictures">The drawing of a place that stands a boss (its character id), as the boss page's ring shows them; every other place is a plain wizard of its school.</param>
    public void Show(int side, IEnumerable<(Seat Seat, string School)> wizards, IReadOnlyCollection<Seat>? chosen = null, IReadOnlyDictionary<Seat, string>? pictures = null)
    {
        seats.Clear();
        seats.AddRange(wizards);
        picked = chosen?.ToArray() ?? Array.Empty<Seat>();
        int most(int team) => Math.Clamp(seats.Where(s => s.Seat.Team == team).Select(s => s.Seat.Position + 1).DefaultIfEmpty(1).Max(), 1, CircleLayout.MaxSide);
        (sizeA, sizeB) = (most(0), most(1));
        sideSize = Math.Clamp(Math.Max(side, Math.Max(sizeA, sizeB)), 1, CircleLayout.MaxSide);
        ring.SetPlaces(sideSize, sizeA, sizeB);

        foreach (var gone in discs.Keys.Where(k => !seats.Any(s => s.Seat == k)).ToList()) { discs.Remove(gone); figures.Remove(gone); }
        foreach (var (seat, school) in seats)
        {
            if (!discs.TryGetValue(seat, out var disc))
            {
                disc = new SigilDisc { IsHitTestVisible = true };
                var at = seat;
                disc.Clicked += () => SeatClicked?.Invoke(at);
                discs[seat] = disc;
                figures[seat] = new WizardFigure { IsHitTestVisible = true };
            }
            string colour = Palette.SchoolColour(school);
            disc.Set(colour, seat.Team, SpotOf(seat).Mark, Array.Empty<PipMark>(), acting: false, targetable: false, defeated: false, picked: picked.Contains(seat));
            string? picture = pictures is not null && pictures.TryGetValue(seat, out var id) ? id : null;
            figures[seat].Set(school, colour, seat.Team == 0 ? Facing.Away : Facing.Toward, Pose.Stand, picture, isShape: picture is not null);
        }

        // The ring, then every disc (so a wizard stands in front of every disc), then the wizards.
        ClearChildren();
        AddChild(ring);
        foreach (var (seat, _) in seats) AddChild(discs[seat]);
        foreach (var (seat, _) in seats) AddChild(figures[seat]);
        OwnerHost?.InvalidateLayout();
    }

    private SeatSpot SpotOf(Seat seat) => CircleLayout.Of(seat, sideSize, seat.Team == 0 ? sizeA : sizeB);

    // ---------------------------------------------------------------- layout (the arithmetic of CircleView.Reposition, without the plates)

    protected override Size MeasureOverride(Size available) => new(double.IsInfinity(available.Width) ? 0 : available.Width, double.IsInfinity(available.Height) ? 0 : available.Height);

    protected override Size ArrangeOverride(Size finalSize)
    {
        double w = finalSize.Width, h = finalSize.Height;
        if (w <= 0 || h <= 0) return finalSize;
        double x0 = RenderBounds.X, y0 = RenderBounds.Y;
        bool wide = Wide;
        double gutter = wide ? 0 : Math.Clamp(w * 0.2, 190, 316);
        double inset = wide ? Math.Min(wideInset, w * 0.3) : 0, inner = w - 2 * inset;
        double ringLeft = wide ? inset + inner * 0.06 : gutter, ringW = wide ? inner * 0.88 : Math.Max(120, w - 2 * gutter);
        double discFrac = wide ? 0.072 : sideSize switch { 1 => 0.19, 2 => 0.165, 3 => 0.142, 4 => 0.122, _ => 0.15 };
        double figFrac = wide ? 0.34 : sideSize switch { 1 => 0.62, 2 => 0.54, 3 => 0.46, 4 => 0.40, _ => 0.5 };

        // Fit the ring and the figures: a far wizard's hat clears the top and the near wizards keep their feet on the screen.
        double topMargin = wide ? 10 : 6, botMargin = wide ? 10 : 6;      // a wide circle keeps a little room where its plates would go; here they are not shown
        double ringH = Math.Min(ringW * 0.56, h - topMargin - botMargin);
        for (int iter = 0; iter < 8; iter++)
        {
            var (mnTop, mxBot) = Extents(ringH, ringW, discFrac, figFrac);
            double span = mxBot - mnTop, avail = h - topMargin - botMargin;
            if (span <= avail || ringH <= 120) break;
            ringH = Math.Max(120, ringH * Math.Max(0.6, avail / span));
        }
        var (minTop, maxBot) = Extents(ringH, ringW, discFrac, figFrac);
        double lowBound = topMargin - minTop, highBound = h - botMargin - maxBot;
        double ringTop = highBound >= lowBound ? Math.Clamp((h - ringH) / 2, lowBound, highBound) : lowBound;

        ring.Width = ringW; ring.Height = ringH;
        ring.Measure(new Size(ringW, ringH));
        ring.Arrange(new Rect(x0 + ringLeft, y0 + ringTop, ringW, ringH));
        foreach (var (seat, _) in seats)
        {
            var spot = SpotOf(seat);
            double scale = CircleLayout.Scale(spot.Depth);
            double cx = ringLeft + spot.X * ringW, cy = ringTop + spot.Y * ringH;
            double discW = ringW * discFrac * scale, discH = discW * 0.5;
            var disc = discs[seat];
            disc.Width = discW; disc.Height = discH;
            disc.Measure(new Size(discW, discH));
            disc.Arrange(new Rect(x0 + cx - discW / 2, y0 + cy - discH / 2, discW, discH));
            double figH = Math.Clamp(ringH * figFrac * scale, 96, 340), figW = figH * 0.625;
            var fig = figures[seat];
            fig.Width = figW; fig.Height = figH;
            fig.Measure(new Size(figW, figH));
            fig.Arrange(new Rect(x0 + cx - figW / 2, y0 + cy + discH * 0.16 - figH, figW, figH));
        }
        return finalSize;
    }

    /// <summary>The topmost and bottommost figure edges (from the ring's top) over every place, for a ring of this height.</summary>
    private (double MinTop, double MaxBot) Extents(double ringH, double ringW, double discFrac, double figFrac)
    {
        if (seats.Count == 0) return (0, ringH);
        double minTop = double.MaxValue, maxBot = double.MinValue;
        foreach (var (seat, _) in seats)
        {
            var spot = SpotOf(seat);
            double scale = CircleLayout.Scale(spot.Depth);
            double discH = ringW * discFrac * scale * 0.5;
            double figH = Math.Clamp(ringH * figFrac * scale, 96, 340);
            double cy = spot.Y * ringH;
            minTop = Math.Min(minTop, cy + discH * 0.16 - figH * (1 + SignLayer.AboveHead));
            maxBot = Math.Max(maxBot, cy + discH * 0.5);       // the disc's front rim stays in
        }
        return (minTop, maxBot);
    }

    /// <summary>The screen box of a place's disc (for tests and pointers).</summary>
    public Rect DiscOf(Seat seat) => discs.TryGetValue(seat, out var d) ? d.RenderBounds : default;

    /// <summary>The screen box of a place's wizard.</summary>
    public Rect FigureOf(Seat seat) => figures.TryGetValue(seat, out var f) ? f.RenderBounds : default;

    // A click on a wizard (the figure has no click of its own): the place whose wizard it is, the nearest one in front first.
    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left) return;
        var at = PartScale.Local(this, e.Position);         // a page of the new look draws the ring smaller than it was laid out
        for (int i = seats.Count - 1; i >= 0; i--)
            if (figures[seats[i].Seat].RenderBounds.Contains(at))
            {
                SeatClicked?.Invoke(seats[i].Seat);
                e.Handled = true;
                return;
            }
    }
}
