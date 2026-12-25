using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Media;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// Name, health, mana and pips of somebody in a duel, laid out as in Wizard101 (the user's picture): a torn piece of parchment with the name in black and the health in
/// red, on its left a diamond with the sign of their place and on that a round badge with the sign of their school. The pips sit on the edge of the parchment, on
/// the upper one for the other side and on the lower one for yours, and the badge is at the same end of the diamond. All of it is drawn by us.
/// </summary>
internal sealed class NamePlate : FrameworkElement
{
    /// <summary>The height everything is drawn for, the pips that stick out with it.</summary>
    private const double FullHeight = 74, Over = 12, PaperHeight = FullHeight - Over, PaperLeft = 50, TextLeft = 66;

    /// <summary>Pet places, the stacked plates (user's picture, 2026-12-07): the plate that lies behind its partner's is drawn whole but only its last
    /// <see cref="Band"/> shows, under the front plate; <see cref="Hidden"/> of it is under the front plate's top. <see cref="BackIn"/>: how far right of the
    /// front plate's left edge it starts, <see cref="BackOut"/>: how far past its right edge it reaches. All in the units of <see cref="FullHeight"/>.</summary>
    internal const double Band = 24, Hidden = 14, SliverHeight = FullHeight - Hidden + Band, BackIn = 22, BackOut = 3;
    /// <summary>Where the words of the band start, right of the swap button that is pinned on the stack's lower left corner.</summary>
    private const double BandLeft = 12;
    /// <summary>Between the health and the mana.</summary>
    private const double ManaGap = 7;
    /// <summary>Health and mana share a line while both keep this much of their size. Else the mana has a line of its own, in smaller letters (<see cref="ManaSmall"/> high), <see cref="ManaPitch"/>
    /// under the health, which moves up by <see cref="ManaLift"/> to leave the pips free: the plate is no taller for it (16 taller plates would push the ring and the figures together).</summary>
    private const double SharedLine = 0.9, ManaPitch = 15, ManaLift = 4, ManaSmall = 10.5;

    private WizardChrome? _who;
    private Lettering? _name, _health, _mana, _manaSmall, _note, _bandHealth, _bandMana, _bandNote;
    /// <summary>A name that is too long for one line (U13): its lines, each cut at <see cref="PlateName.Wrapped"/>, and how much taller than <see cref="FullHeight"/> the plate is for them.</summary>
    private Lettering[]? _nameLines;
    private IReadOnlyList<string> _wrapped = Array.Empty<string>();
    private double _extra, _nameExtra;
    private bool _acting, _targetable, _picked;

    /// <summary>This is the plate behind its partner's: only the band under the front plate shows. A minion's band holds its health, "Spells left" and its
    /// Spells button, no name and no pips; a wizard's band its health and its pips (user, 2026-12-07).</summary>
    internal bool Sliver { get; private set; }
    /// <summary>Room kept free at the right end of the band, in pixels: the Spells button stands there.</summary>
    internal double BandReserve { get; set; }
    /// <summary>How wide the plate is laid out (0 = not known): a name that does not fit one line at <see cref="PlateName.Floor"/> goes in lines, which makes the plate taller.</summary>
    internal double Wide { get; set; }

    /// <summary>Test seams: what the plate draws now. A plate behind shows no name, and a minion's plate behind no pips.</summary>
    internal bool NameDrawn => !Sliver;
    internal int PipsDrawn => Sliver && _who?.Minion is not null ? 0 : Pips.Count;
    internal bool NoteDrawn => NoteText.Length > 0 && (!Sliver || _who?.Minion is not null);

    internal string NameText { get; private set; } = "";
    /// <summary>Test seams (U13): the lines the name is drawn in, and how high its smallest capital is in the units of the plate (74 high) once each line is shrunk evenly to its room.</summary>
    internal IReadOnlyList<string> NameLines => _wrapped;
    internal double NameLetterHeight { get; private set; }
    internal string HealthText { get; private set; } = "";
    /// <summary>The mana left, in blue after the health (<see cref="WizardChrome.ManaText"/>); "" = none is shown.</summary>
    internal string ManaText { get; private set; } = "";
    /// <summary>Test seam: where the health, the mana and what comes after it (a note, the pips of the band) begin and end on the line they share, in the units of the plate.</summary>
    internal (double HealthEnd, double ManaFrom, double ManaEnd, double NextFrom) LineSpots { get; private set; }
    /// <summary>Test seam: how far the health and the mana are squeezed to fit, the worse of the two (1 = not at all).</summary>
    internal double Squeeze { get; private set; } = 1;
    /// <summary>Test seam: how far apart the pips of the band are.</summary>
    internal double PipGap { get; private set; }
    /// <summary>Test seam: the mana stands on its own line under the health, for want of room beside it.</summary>
    internal bool ManaBelow { get; private set; }
    /// <summary>What stands where the pips of a wizard are: what a minion has left to do.</summary>
    internal string NoteText { get; private set; } = "";
    internal IReadOnlyList<PipMark> Pips => _who?.Pips ?? Array.Empty<PipMark>();

    /// <param name="size">1 = as large as it is drawn for.</param>
    /// <param name="sliver">The plate lies behind its partner's (<see cref="Sliver"/>).</param>
    public void Set(WizardChrome who, string name, string note, bool acting, bool targetable, bool picked, double size, bool sliver = false)
    {
        double nameRoom = Wide > 0 && size > 0 && !sliver ? PlateName.Room(Wide, size) : double.PositiveInfinity;
        var wrapped = double.IsInfinity(nameRoom) ? new[] { name } : PlateName.Lines(name, nameRoom);
        double drawn = wrapped.Count > 1 ? PlateName.Wrapped : PlateName.OneLine;
        NameLetterHeight = wrapped.Min(l => drawn * Math.Min(1, nameRoom / Math.Max(1e-9, PlateName.Width(l, drawn))));
        if (name != NameText || _name is null || !wrapped.SequenceEqual(_wrapped))
        {
            _name = new Lettering(NameText = name, PlateName.OneLine, 0.9);
            _nameLines = wrapped.Count > 1 ? wrapped.Select(l => new Lettering(l, PlateName.Wrapped, 0.9)).ToArray() : null;
            _wrapped = wrapped;
        }
        _nameExtra = PlateName.Extra(wrapped.Count);
        if (who.HealthText != HealthText || who.ManaText != ManaText || _health is null)
        {
            _health = new Lettering(HealthText = who.HealthText, 14, 0.82);
            _bandHealth = new Lettering(who.ManaText.Length > 0 ? HealthText.Split('/')[0] : HealthText, 11.5, 0.85);      // the band has no room for the most of both and the pips
        }
        if (who.ManaText != ManaText || _mana is null)
        {
            _mana = new Lettering(ManaText = who.ManaText, 14, 0.82);
            _manaSmall = new Lettering(ManaText, ManaSmall, 0.85);
            _bandMana = new Lettering(ManaText.Split('/')[0], 11.5, 0.85);      // the same for the mana: what is left
        }
        if (note != NoteText || _note is null)
        {
            _note = new Lettering(NoteText = note, 10.5, 0.85);
            _bandNote = new Lettering(NoteText, 9.5, 0.85);
        }
        (_who, _acting, _targetable, _picked, Sliver) = (who, acting, targetable, picked, sliver);
        double shared = NoteText.Length > 0 ? Math.Max(30, nameRoom - Math.Min(_note.Width, nameRoom * 0.52) - 18) : nameRoom;      // as the line is laid in OnRender
        ManaBelow = !sliver && ManaText.Length > 0 && shared - ManaGap < SharedLine * (_health!.Width + _mana!.Width);
        _extra = PlateName.Taller(wrapped.Count, pipsOnTop: who.Seat.Team != 0);
        Height = (sliver ? SliverHeight : FullHeight + _extra) * size;
        InvalidateVisual();
    }

    /// <summary>The paper edge and its shadow reach over the plate behind: a click there is a click on that one.</summary>
    protected override HitTestResult? HitTestCore(PointHitTestParameters hit) => new Rect(RenderSize).Contains(hit.HitPoint) ? base.HitTestCore(hit) : null;

    protected override void OnRender(DrawingContext dc)
    {
        if (_who is not { } who || ActualWidth <= 0 || ActualHeight <= 0) return;
        if (Sliver) { RenderSliver(dc, who); return; }
        double k = ActualHeight / (FullHeight + _extra), w = ActualWidth / k, paperHeight = PaperHeight + _extra;
        bool ours = who.Seat.Team == 0;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));      // all of it takes the click
        dc.PushTransform(new ScaleTransform(k, k));
        if (NewLook.On)
        {
            DuelLook.Plate(new LookBoard(dc, this), w, FullHeight + _extra, who, _wrapped, NoteText, PlaceSign.Name(who.Seat.Team, who.Mark), PlaceSign.Colour(who.Seat.Team, who.Mark), new Marked(_acting, _targetable, _picked));
            dc.Pop();
            return;
        }

        double top = ours ? 1 : Over - 1, middle = top + paperHeight / 2, textMiddle = top + PaperHeight / 2;       // the lines of text keep to the top part of a taller paper
        var paper = Torn(PaperLeft, top, w - 4 - PaperLeft, paperHeight, who.Seat.Position * 3 + who.Seat.Team);
        dc.PushTransform(new TranslateTransform(2, 2.5));
        dc.DrawGeometry(Shade, null, paper);
        dc.Pop();
        if (_targetable || _acting || _picked)
            dc.DrawGeometry(null, new Pen(Theme.Brush(_targetable || _picked ? "#ffe14a" : "#f2cf63"), _picked ? 9 : _targetable ? 7 : 5) { LineJoin = PenLineJoin.Round }, paper);
        dc.DrawGeometry(_picked ? Picked : _acting ? Bright : Paper, null, paper);
        dc.PushClip(paper);
        for (int i = 0; i < 22; i++)        // old paper has spots
        {
            double x = PaperLeft + (w - PaperLeft) * Frac(i * 0.618 + 0.21), y = top + paperHeight * Frac(i * 0.367 + 0.1 * who.Seat.Position);
            dc.DrawEllipse(i % 3 == 0 ? Light : Spot, null, new Point(x, y), 5 + 9 * Frac(i * 0.77), 3 + 6 * Frac(i * 0.53));
        }
        dc.DrawGeometry(null, Burnt, paper);
        dc.Pop();
        if (who.Trim is { } trim)        // a trim earned with a badge: a broad edge, shining when it has a second colour
        {
            dc.DrawGeometry(null, new Pen(Theme.Brush(trim.Shine ?? trim.Edge), 4.6) { LineJoin = PenLineJoin.Round }, paper);
            dc.DrawGeometry(null, new Pen(Theme.Brush(trim.Edge), 2.6) { LineJoin = PenLineJoin.Round }, paper);
        }
        else dc.DrawGeometry(null, Outline, paper);

        double room = w - 4 - TextLeft - 8;
        double up = ours ? -4 : 1.5;
        if (_nameLines is { } lines)
            for (int i = 0; i < lines.Length; i++) lines[i].Draw(dc, TextLeft, textMiddle - 17.5 + up + 1 + i * PlateName.Pitch, Ink, null, room);
        else _name!.Draw(dc, TextLeft, textMiddle - 17.5 + up, Ink, null, room);
        // What a minion has left to do sits at the end of the health line, so its pips keep the whole edge (user, 2026-12-05: pips and "spells left" both).
        double noteWide = NoteText.Length > 0 ? Math.Min(_note!.Width, room * 0.52) + 12 : 0;
        var mana = ManaBelow ? _manaSmall : _mana;
        double line = noteWide > 0 ? Math.Max(30, room - noteWide - 6) : room, manaWide = ManaText.Length > 0 ? mana!.Width : 0;
        // Too long for the plate: both numbers get smaller alike. A mana that has its own line starts where the health does.
        bool shares = manaWide > 0 && !ManaBelow;
        if (shares) manaWide *= Math.Min(1, (line - ManaGap) / (_health!.Width + manaWide));
        else manaWide = Math.Min(manaWide, room);
        double healthLine = shares ? line - manaWide - ManaGap : line, manaFrom = shares ? TextLeft + Math.Min(_health!.Width, healthLine) + ManaGap : TextLeft;
        double healthAt = textMiddle + 3.5 + up + _nameExtra - (ManaBelow ? ManaLift : 0);
        _health!.Draw(dc, TextLeft, healthAt, Red, RedEdge, healthLine);
        if (manaWide > 0)
        {
            mana!.Draw(dc, manaFrom, healthAt + (ManaBelow ? ManaPitch : 0), Blue, BlueEdge, manaWide);
            LineSpots = (TextLeft + Math.Min(_health.Width, healthLine), manaFrom, manaFrom + manaWide, noteWide > 0 && !ManaBelow ? w - 4 - 6 - noteWide : w - 4);
            Squeeze = Math.Min(Math.Min(_health.Width, healthLine) / _health.Width, manaWide / mana.Width);
        }
        if (noteWide > 0)
        {
            double from = w - 4 - 6 - noteWide, at = textMiddle + 2 + up + _nameExtra;
            dc.DrawRoundedRectangle(Theme.Brush("#4a2d16"), new Pen(Theme.Brush("#e9cf97"), 1.2), new Rect(from, at, noteWide, 17), 4, 4);
            _note!.Draw(dc, from + 6, at + 3.4, Theme.Brush("#ffe9b0"), null, noteWide - 12);
        }

        Diamond(dc, new Point(28, middle), who);
        var badge = new Point(13.5, ours ? middle + 20 : middle - 20);
        dc.DrawEllipse(Theme.Brush("#140c06"), null, badge, 14.6, 14.6);
        dc.DrawEllipse(Theme.Brush("#e9cf97"), null, badge, 13.3, 13.3);
        dc.DrawEllipse(BadgeWood, null, badge, 11.2, 11.2);
        SchoolMarkGlyph.Draw(dc, who.SchoolId, Theme.Brush(Lively(who.SchoolId)), new Rect(badge.X - 8.6, badge.Y - 8.6, 17.2, 17.2));

        double edge = ours ? top + paperHeight : top;
        const double r = 8.6;
        double apart = Math.Min(17.6, (w - 4 - TextLeft - 2 * r) / Math.Max(1, who.Pips.Count - 1));
        for (int i = 0; i < who.Pips.Count; i++) PipOrb.Draw(dc, this, new Point(TextLeft + r + i * apart, ours ? edge + 1.5 : edge - 0.5), r, who.Pips[i]);
        dc.Pop();
    }

    /// <summary>The plate behind: a sheet of the same parchment, a shade darker, whose band under the front plate holds the health and, for a minion, what it
    /// has left to do, for a wizard the pips.</summary>
    private void RenderSliver(DrawingContext dc, WizardChrome who)
    {
        double k = ActualHeight / SliverHeight, w = ActualWidth / k;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));      // all of it takes the click
        dc.PushTransform(new ScaleTransform(k, k));
        if (NewLook.On)
        {
            DuelLook.Sliver(new LookBoard(dc, this), w, SliverHeight, Band, BandReserve / k, who, NoteText, new Marked(_acting, _targetable, _picked));
            dc.Pop();
            return;
        }
        var paper = Torn(1, 1, w - 3, SliverHeight - 3, who.Seat.Position * 3 + who.Seat.Team + 11);
        dc.PushTransform(new TranslateTransform(2, 2.5));
        dc.DrawGeometry(Shade, null, paper);
        dc.Pop();
        if (_targetable || _acting || _picked)
            dc.DrawGeometry(null, new Pen(Theme.Brush(_targetable || _picked ? "#ffe14a" : "#f2cf63"), _picked ? 7 : _targetable ? 5.5 : 4) { LineJoin = PenLineJoin.Round }, paper);
        dc.DrawGeometry(_picked ? Picked : _acting ? Bright : Paper, null, paper);
        dc.PushClip(paper);
        dc.DrawRectangle(Behind, null, new Rect(0, 0, w, SliverHeight));
        dc.DrawGeometry(null, Burnt, paper);
        dc.Pop();
        if (who.Trim is { } trim)
        {
            dc.DrawGeometry(null, new Pen(Theme.Brush(trim.Shine ?? trim.Edge), 4.6) { LineJoin = PenLineJoin.Round }, paper);
            dc.DrawGeometry(null, new Pen(Theme.Brush(trim.Edge), 2.6) { LineJoin = PenLineJoin.Round }, paper);
        }
        else dc.DrawGeometry(null, Outline, paper);

        double mid = SliverHeight - 2 - Band / 2, right = w - 4 - BandReserve / k, x = BandLeft;
        double healthRoom = Math.Max(20, (right - x) * (who.Minion is null ? 0.5 : 0.4)), manaRoom = 0;
        if (ManaText.Length > 0)
        {
            double both = _bandHealth!.Width + _bandMana!.Width, share = Math.Min(1, ((right - x) * 0.66 - 5) / both);
            (healthRoom, manaRoom) = (_bandHealth.Width * share, _bandMana.Width * share);
        }
        double healthW = Math.Min(_bandHealth!.Width, healthRoom);
        _bandHealth.Draw(dc, x, mid - _bandHealth.Height / 2, Red, RedEdge, healthRoom);
        x += healthW + 5;
        if (ManaText.Length > 0)
        {
            double manaW = Math.Min(_bandMana!.Width, manaRoom);
            _bandMana.Draw(dc, x, mid - _bandMana.Height / 2, Blue, BlueEdge, manaRoom);
            LineSpots = (x - 5, x, x + manaW, x + manaW + 5);
            Squeeze = Math.Min(healthW / _bandHealth.Width, manaW / _bandMana.Width);
            x += manaW + 5;
        }
        if (who.Minion is not null)
        {
            if (NoteText.Length == 0 || right - x < 16) { dc.Pop(); return; }
            double wide = Math.Min(_bandNote!.Width + 10, right - x);
            dc.DrawRoundedRectangle(Theme.Brush("#4a2d16"), new Pen(Theme.Brush("#e9cf97"), 1.1), new Rect(x, mid - 7.5, wide, 15), 3.5, 3.5);
            _bandNote.Draw(dc, x + 5, mid - _bandNote.Height / 2, Theme.Brush("#ffe9b0"), null, wide - 10);
        }
        else if (who.Pips.Count > 0)
        {
            const double r = 6.4;
            double apart = PipGap = Math.Min(13.4, (right - x - 2 * r) / Math.Max(1, who.Pips.Count - 1));
            for (int i = 0; i < who.Pips.Count; i++) PipOrb.Draw(dc, this, new Point(x + r + i * apart, mid), r, who.Pips[i]);
        }
        dc.Pop();
    }

    private static void Diamond(DrawingContext dc, Point c, WizardChrome who)
    {
        Geometry Of(double r) => CardStuff.Shape(true, (c.X, c.Y - r), (c.X + r, c.Y), (c.X, c.Y + r), (c.X - r, c.Y));
        string sign = PlaceSign.Name(who.Seat.Team, who.Mark), colour = PlaceSign.Colour(who.Seat.Team, who.Mark);
        dc.DrawGeometry(Theme.Brush("#140c06"), null, Of(27.5));
        dc.DrawGeometry(Frame, null, Of(25.6));
        dc.DrawGeometry(Theme.Brush("#2a1608"), null, Of(21));
        dc.DrawGeometry(Theme.Brush(colour), null, Of(19));
        dc.PushOpacity(0.3);
        dc.DrawGeometry(Brushes.White, null, CardStuff.Shape(true, (c.X, c.Y - 19), (c.X + 19, c.Y), (c.X, c.Y - 4), (c.X - 19, c.Y)));
        dc.Pop();
        PlaceSign.Draw(dc, sign, new Point(c.X + 0.8, c.Y + 1), 11.5, Theme.Brush("#2a1608"), Theme.Brush("#2a1608"));
        PlaceSign.Draw(dc, sign, c, 11.5, Theme.Brush("#ffedb8"), Theme.Brush("#6a3c10"));
    }

    /// <summary>The colour of a school as it stands on dark wood.</summary>
    private static string Lively(string school) => school.ToLowerInvariant() switch
    {
        "fire" => "#ff6a3a", "ice" => "#7fd4ff", "storm" => "#c39bff", "myth" => "#ffd84a", "life" => "#63d94f", "death" => "#e6e8ee", "balance" => "#f0b06a", _ => "#ffedb8",
    };

    /// <summary>A piece of parchment whose edges are torn, for each place in another way but always the same one.</summary>
    private static Geometry Torn(double x, double y, double w, double h, int seed)
    {
        double Rough(int i) => 2.6 * (Frac(Math.Sin((i + 1) * 12.9898 + seed * 78.233) * 43758.5453) - 0.5) + 0.9 * Math.Sin(i * 1.7 + seed);
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            int n = 0;
            s.BeginFigure(new Point(x + 1, y + 1), true, true);
            void Side(Point from, Point to, double step, bool across)
            {
                int parts = Math.Max(2, (int)((to - from).Length / step));
                for (int i = 1; i <= parts; i++)
                {
                    var p = from + (to - from) * (i / (double)parts);
                    double off = i == parts ? 0.4 : Rough(n++);
                    s.LineTo(across ? new Point(p.X, p.Y + off) : new Point(p.X + off, p.Y), true, true);
                }
            }
            Side(new(x, y), new(x + w, y), 6.5, true);
            Side(new(x + w, y), new(x + w, y + h), 5.5, false);
            Side(new(x + w, y + h), new(x, y + h), 6.5, true);
            Side(new(x, y + h), new(x, y), 5.5, false);
        }
        g.Freeze();
        return g;
    }

    private static double Frac(double x) => x - Math.Floor(x);

    private static readonly Brush Paper = Across("#e6c98c", "#dcb877", "#e2c486"), Bright = Across("#fbe6ae", "#f3d692", "#f9e2a6"), Picked = Across("#ffe56a", "#ffd83a", "#ffe56a"),
        Frame = Across("#fff0bf", "#e3b552", "#f6dc93"), BadgeWood = Across("#5a3b22", "#39220f", "#4a2d16"),
        Ink = Theme.Brush("#15100a"), Red = Theme.Brush("#d31f16"), Blue = Theme.Brush("#1d4fb8"), Shade = Clear("#000000", 0.38), Spot = Clear("#a9793a", 0.10), Light = Clear("#fff3cf", 0.16),
        Behind = Clear("#3a2410", 0.13);
    private static readonly Pen Burnt = Make(Clear("#8a5a22", 0.5), 5), Outline = Make(Theme.Brush("#4a2f14"), 1.3), RedEdge = Make(Clear("#5a0a04", 0.35), 1.1), BlueEdge = Make(Clear("#06194a", 0.35), 1.1);

    private static Pen Make(Brush brush, double width) { var p = new Pen(brush, width) { LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }

    private static Brush Clear(string hex, double opacity)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    private static Brush Across(string a, string b, string c)
    {
        Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        g.GradientStops.Add(new GradientStop(C(a), 0)); g.GradientStops.Add(new GradientStop(C(b), 0.55)); g.GradientStops.Add(new GradientStop(C(c), 1));
        g.Freeze();
        return g;
    }
}
