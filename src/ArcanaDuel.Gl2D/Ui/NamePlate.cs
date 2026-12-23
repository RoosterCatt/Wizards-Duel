using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Name, health, mana and pips of somebody in a duel, the Gl2D twin of the WPF <c>NamePlate</c>: a torn piece of parchment with the name in black and the health in
/// red, on its left a diamond with the sign of their place and on that a round badge with the sign of their school. The pips sit on the edge of the parchment, on
/// the upper one for the other side and on the lower one for yours, and the badge is at the same end of the diamond. It is the plate a <see cref="WizardBadge"/> holds.
/// <para>Two things differ from WPF, both for want of a geometry clip: the old spots of the paper are clipped to a rectangle a little inside the torn edge (they stop two
/// pixels short of it), and the burnt rim is a band of the same torn shape drawn two and a half pixels wide just inside the edge instead of a wide pen clipped to it.</para>
/// </summary>
public sealed class NamePlate : Element, IBadgePlate
{
    /// <summary>The height everything is drawn for, the pips that stick out with it.</summary>
    private const double FullHeight = 74, Over = 12, PaperHeight = FullHeight - Over, PaperLeft = 50, TextLeft = 66;

    /// <summary>Pet places, the stacked plates (user's picture, 2026-12-07), as in WPF: the plate that lies behind its partner's is drawn whole but only its
    /// last <see cref="Band"/> shows, under the front plate; <see cref="Hidden"/> of it is under the front plate's top. <see cref="BackIn"/>: how far right of the
    /// front plate's left edge it starts, <see cref="BackOut"/>: how far past its right edge it reaches. All in the units of the plate's full height (74).</summary>
    public const double Band = 24, Hidden = 14, SliverHeight = FullHeight - Hidden + Band, BackIn = 22, BackOut = 3;
    /// <summary>Where the words of the band start, right of the swap button that is pinned on the stack's lower left corner.</summary>
    private const double BandLeft = 12;
    /// <summary>Between the health and the mana.</summary>
    private const double ManaGap = 7;
    /// <summary>Health and mana share a line while both keep this much of their size. Else the mana has a line of its own, in smaller letters (<see cref="ManaSmall"/> high), <see cref="ManaPitch"/>
    /// under the health, which moves up by <see cref="ManaLift"/> to leave the pips free: the plate is no taller for it (16 taller plates would push the ring and the figures together).</summary>
    private const double SharedLine = 0.9, ManaPitch = 15, ManaLift = 4, ManaSmall = 10.5;

    private WizardChrome? who;
    private Lettering? name, health, mana, manaSmall, note, bandHealth, bandMana, bandNote;
    /// <summary>A name that is too long for one line (U13): its lines, each cut at <see cref="PlateName.Wrapped"/>, and how much taller than <see cref="FullHeight"/> the plate is for them.</summary>
    private Lettering[]? nameLines;
    private double extra, nameExtra;
    private bool acting, targetable, picked;

    /// <summary>This is the plate behind its partner's: only the band under the front plate shows. A minion's band holds its health, "Spells left" and its
    /// Spells button, no name and no pips; a wizard's band its health and its pips (user, 2026-12-07).</summary>
    public bool Sliver { get; private set; }
    /// <summary>Room kept free at the right end of the band, in pixels: the Spells button stands there.</summary>
    public double BandReserve { get; set; }
    /// <summary>How wide the plate is laid out (0 = not known): a name that does not fit one line at <see cref="PlateName.Floor"/> goes in lines, which makes the plate taller.</summary>
    public double Wide { get; set; }

    /// <summary>Test seams: what the plate draws now. A plate behind shows no name, and a minion's plate behind no pips.</summary>
    public bool NameDrawn => !Sliver;
    public int PipsDrawn => Sliver && who?.Minion is not null ? 0 : Pips.Count;
    public bool NoteDrawn => NoteText.Length > 0 && (!Sliver || who?.Minion is not null);

    /// <summary>The element a <see cref="WizardBadge"/> lays out (this one).</summary>
    public Element View => this;

    public string NameText { get; private set; } = "";
    /// <summary>Test seams (U13): the lines the name is drawn in, and how high its smallest capital is in the units of the plate (74 high) once each line is shrunk evenly to its room.</summary>
    public IReadOnlyList<string> NameLines { get; private set; } = Array.Empty<string>();
    public double NameLetterHeight { get; private set; }
    public string HealthText { get; private set; } = "";
    /// <summary>The mana left, in blue after the health (<see cref="WizardChrome.ManaText"/>); "" = none is shown.</summary>
    public string ManaText { get; private set; } = "";
    /// <summary>Test seam: where the health, the mana and what comes after it (a note, the pips of the band) begin and end on the line they share, in the units of the plate.</summary>
    internal (double HealthEnd, double ManaFrom, double ManaEnd, double NextFrom) LineSpots { get; private set; }
    /// <summary>Test seam: how far the health and the mana are squeezed to fit, the worse of the two (1 = not at all).</summary>
    internal double Squeeze { get; private set; } = 1;
    /// <summary>Test seam: how far apart the pips of the band are.</summary>
    internal double PipGap { get; private set; }
    /// <summary>Test seam: the mana stands on its own line under the health, for want of room beside it.</summary>
    internal bool ManaBelow { get; private set; }
    /// <summary>What stands where the pips of a wizard are: what a minion has left to do.</summary>
    public string NoteText { get; private set; } = "";
    public IReadOnlyList<PipMark> Pips => who?.Pips ?? Array.Empty<PipMark>();

    /// <param name="size">1 = as large as it is drawn for.</param>
    /// <param name="sliver">The plate lies behind its partner's (<see cref="Sliver"/>).</param>
    public void Set(WizardChrome who, string name, string note, bool acting, bool targetable, bool picked, double size, bool sliver = false)
    {
        ArgumentNullException.ThrowIfNull(who);
        NameText = name ?? "";
        HealthText = who.HealthText;
        ManaText = who.ManaText;
        NoteText = note ?? "";
        double nameRoom = Wide > 0 && size > 0 && !sliver ? PlateName.Room(Wide, size) : double.PositiveInfinity;
        var lines = double.IsInfinity(nameRoom) ? new[] { NameText } : PlateName.Lines(NameText, nameRoom);
        NameLines = lines;
        double drawn = lines.Count > 1 ? PlateName.Wrapped : PlateName.OneLine;
        NameLetterHeight = lines.Min(l => drawn * Math.Min(1, nameRoom / Math.Max(1e-9, PlateName.Width(l, drawn))));
        this.name = Lettering.Of(NameText, PlateName.OneLine, 0.9);
        nameLines = lines.Count > 1 ? lines.Select(l => Lettering.Of(l, PlateName.Wrapped, 0.9)).ToArray() : null;
        nameExtra = PlateName.Extra(lines.Count);
        health = Lettering.Of(HealthText, 14, 0.82);
        mana = Lettering.Of(ManaText, 14, 0.82);
        manaSmall = Lettering.Of(ManaText, ManaSmall, 0.85);
        this.note = Lettering.Of(NoteText, 10.5, 0.85);
        bandHealth = Lettering.Of(ManaText.Length > 0 ? HealthText.Split('/')[0] : HealthText, 11.5, 0.85);      // the band has no room for the most of both and the pips
        bandMana = Lettering.Of(ManaText.Split('/')[0], 11.5, 0.85);      // the same for the mana: what is left
        bandNote = Lettering.Of(NoteText, 9.5, 0.85);
        (this.who, this.acting, this.targetable, this.picked, Sliver) = (who, acting, targetable, picked, sliver);
        double shared = NoteText.Length > 0 ? Math.Max(30, nameRoom - Math.Min(this.note.Width, nameRoom * 0.52) - 18) : nameRoom;      // as the line is laid in OnRender
        ManaBelow = !sliver && ManaText.Length > 0 && shared - ManaGap < SharedLine * (health.Width + mana.Width);
        extra = PlateName.Taller(lines.Count, pipsOnTop: who.Seat.Team != 0);
        Height = (sliver ? SliverHeight : FullHeight + extra) * size;
    }

    protected override Size MeasureOverride(Size available) => new(0, Height);

    public override void OnRender(DrawingContext dc)
    {
        if (who is not { } w0 || RenderBounds.Width <= 0 || RenderBounds.Height <= 0) return;
        if (Sliver) { RenderSliver(dc, w0); return; }
        double k = RenderBounds.Height / (FullHeight + extra), w = RenderBounds.Width / k, paperHeight = PaperHeight + extra;
        bool ours = w0.Seat.Team == 0;
        dc.PushTransform(Matrix2D.Multiply(Matrix2D.Scale((float)k, (float)k), Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y)));
        if (NewLook.On)
        {
            DuelLook.Plate(new LookBoard(dc), w, FullHeight + extra, w0, NameLines, NoteText, PlaceSign.Name(w0.Seat.Team, w0.Mark), PlaceSign.Colour(w0.Seat.Team, w0.Mark), new Marked(acting, targetable, picked));
            dc.Pop();
            return;
        }

        double top = ours ? 1 : Over - 1, middle = top + paperHeight / 2, textMiddle = top + PaperHeight / 2;       // the lines of text keep to the top part of a taller paper
        double rx = PaperLeft, rw = w - 4 - PaperLeft;
        var paper = Torn(rx, top, rw, paperHeight, w0.Seat.Position * 3 + w0.Seat.Team);
        dc.PushTransform(Matrix2D.Translate(2f, 2.5f));
        dc.DrawGeometry(Shade, null, paper);
        dc.Pop();
        if (targetable || acting || picked)
            dc.DrawGeometry(null, new Pen(GlTheme.Brush(targetable || picked ? "#ffe14a" : "#f2cf63"), picked ? 9 : targetable ? 7 : 5, LineCap.Flat, LineJoin.Round), paper);
        dc.DrawGeometry(picked ? PickedPaper : acting ? Bright : Paper, null, paper);
        dc.PushClip(new Rect(rx + 2.2, top + 2.2, rw - 4.4, paperHeight - 4.4));
        for (int i = 0; i < 22; i++)        // old paper has spots
        {
            double x = PaperLeft + (w - PaperLeft) * Frac(i * 0.618 + 0.21), y = top + paperHeight * Frac(i * 0.367 + 0.1 * w0.Seat.Position);
            dc.DrawEllipse(i % 3 == 0 ? Light : Spot, null, new Point(x, y), 5 + 9 * Frac(i * 0.77), 3 + 6 * Frac(i * 0.53));
        }
        dc.Pop();
        // The burnt rim: the same shape pulled in by a pen's half and drawn 2.5 wide.
        double sx = (rw - 2.5) / rw, sy = (paperHeight - 2.5) / paperHeight;
        var pull = Matrix2D.Multiply(Matrix2D.Multiply(Matrix2D.Translate((float)-rx, (float)-top), Matrix2D.Scale((float)sx, (float)sy)), Matrix2D.Translate((float)(rx + 1.25), (float)(top + 1.25)));
        dc.PushTransform(pull);
        dc.DrawGeometry(null, new Pen(Burnt, 2.5, LineCap.Flat, LineJoin.Round), paper);
        dc.Pop();
        if (w0.Trim is { } trim)        // a trim earned with a badge: a broad edge, shining when it has a second colour
        {
            dc.DrawGeometry(null, new Pen(GlTheme.Brush(trim.Shine ?? trim.Edge), 4.6, LineCap.Flat, LineJoin.Round), paper);
            dc.DrawGeometry(null, new Pen(GlTheme.Brush(trim.Edge), 2.6, LineCap.Flat, LineJoin.Round), paper);
        }
        else dc.DrawGeometry(null, Outline, paper);

        double room = w - 4 - TextLeft - 8;
        double up = ours ? -4 : 1.5;
        if (nameLines is { } many)
            for (int i = 0; i < many.Length; i++) many[i].Draw(dc, TextLeft, textMiddle - 17.5 + up + 1 + i * PlateName.Pitch, Ink, null, 0, room);
        else name!.Draw(dc, TextLeft, textMiddle - 17.5 + up, Ink, null, 0, room);
        // What a minion has left to do sits at the end of the health line, so its pips keep the whole edge.
        double noteWide = NoteText.Length > 0 ? Math.Min(note!.Width, room * 0.52) + 12 : 0;
        var blue = ManaBelow ? manaSmall : mana;
        double line = noteWide > 0 ? Math.Max(30, room - noteWide - 6) : room, manaWide = ManaText.Length > 0 ? blue!.Width : 0;
        // Too long for the plate: both numbers get smaller alike. A mana that has its own line starts where the health does.
        bool shares = manaWide > 0 && !ManaBelow;
        if (shares) manaWide *= Math.Min(1, (line - ManaGap) / (health!.Width + manaWide));
        else manaWide = Math.Min(manaWide, room);
        double healthLine = shares ? line - manaWide - ManaGap : line, manaFrom = shares ? TextLeft + Math.Min(health!.Width, healthLine) + ManaGap : TextLeft;
        double healthAt = textMiddle + 3.5 + up + nameExtra - (ManaBelow ? ManaLift : 0);
        health!.Draw(dc, TextLeft, healthAt, Red, RedEdge, 1.1, healthLine);
        if (manaWide > 0)
        {
            blue!.Draw(dc, manaFrom, healthAt + (ManaBelow ? ManaPitch : 0), Blue, BlueEdge, 1.1, manaWide);
            LineSpots = (TextLeft + Math.Min(health.Width, healthLine), manaFrom, manaFrom + manaWide, noteWide > 0 && !ManaBelow ? w - 4 - 6 - noteWide : w - 4);
            Squeeze = Math.Min(Math.Min(health.Width, healthLine) / health.Width, manaWide / blue.Width);
        }
        if (noteWide > 0)
        {
            double from = w - 4 - 6 - noteWide, at = textMiddle + 2 + up + nameExtra;
            dc.DrawRoundedRectangle(GlTheme.Brush("#4a2d16"), null, new Rect(from, at, noteWide, 17), 4, 4);
            dc.DrawRoundedRectangle(null, new Pen(GlTheme.Brush("#e9cf97"), 1.2), new Rect(from, at, noteWide, 17), 4, 4);
            note!.Draw(dc, from + 6, at + 3.4, GlTheme.Brush("#ffe9b0"), null, 0, noteWide - 12);
        }

        Diamond(dc, new Point(28, middle), w0);
        var badge = new Point(13.5, ours ? middle + 20 : middle - 20);
        dc.DrawEllipse(GlTheme.Brush("#140c06"), null, badge, 14.6, 14.6);
        dc.DrawEllipse(GlTheme.Brush("#e9cf97"), null, badge, 13.3, 13.3);
        dc.DrawEllipse(BadgeWood, null, badge, 11.2, 11.2);
        SchoolMarkGlyph.Draw(dc, w0.SchoolId, GlTheme.Brush(Lively(w0.SchoolId)), new Rect(badge.X - 8.6, badge.Y - 8.6, 17.2, 17.2));

        double edge = ours ? top + paperHeight : top;
        const double r = 8.6;
        double apart = Math.Min(17.6, (w - 4 - TextLeft - 2 * r) / Math.Max(1, w0.Pips.Count - 1));
        for (int i = 0; i < w0.Pips.Count; i++) PipOrb.Draw(dc, new Point(TextLeft + r + i * apart, ours ? edge + 1.5 : edge - 0.5), r, w0.Pips[i]);
        dc.Pop();
    }

    /// <summary>The plate behind: a sheet of the same parchment, a shade darker, whose band under the front plate holds the health and, for a minion, what it
    /// has left to do, for a wizard the pips.</summary>
    private void RenderSliver(DrawingContext dc, WizardChrome w0)
    {
        double k = RenderBounds.Height / SliverHeight, w = RenderBounds.Width / k;
        dc.PushTransform(Matrix2D.Multiply(Matrix2D.Scale((float)k, (float)k), Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y)));
        if (NewLook.On)
        {
            DuelLook.Sliver(new LookBoard(dc), w, SliverHeight, Band, BandReserve / k, w0, NoteText, new Marked(acting, targetable, picked));
            dc.Pop();
            return;
        }
        double rx = 1, top = 1, rw = w - 3, rh = SliverHeight - 3;
        var paper = Torn(rx, top, rw, rh, w0.Seat.Position * 3 + w0.Seat.Team + 11);
        dc.PushTransform(Matrix2D.Translate(2f, 2.5f));
        dc.DrawGeometry(Shade, null, paper);
        dc.Pop();
        if (targetable || acting || picked)
            dc.DrawGeometry(null, new Pen(GlTheme.Brush(targetable || picked ? "#ffe14a" : "#f2cf63"), picked ? 7 : targetable ? 5.5 : 4, LineCap.Flat, LineJoin.Round), paper);
        dc.DrawGeometry(picked ? PickedPaper : acting ? Bright : Paper, null, paper);
        dc.DrawGeometry(Behind, null, paper);
        double sx = (rw - 2.5) / rw, sy = (rh - 2.5) / rh;
        var pull = Matrix2D.Multiply(Matrix2D.Multiply(Matrix2D.Translate((float)-rx, (float)-top), Matrix2D.Scale((float)sx, (float)sy)), Matrix2D.Translate((float)(rx + 1.25), (float)(top + 1.25)));
        dc.PushTransform(pull);
        dc.DrawGeometry(null, new Pen(Burnt, 2.5, LineCap.Flat, LineJoin.Round), paper);
        dc.Pop();
        if (w0.Trim is { } trim)
        {
            dc.DrawGeometry(null, new Pen(GlTheme.Brush(trim.Shine ?? trim.Edge), 4.6, LineCap.Flat, LineJoin.Round), paper);
            dc.DrawGeometry(null, new Pen(GlTheme.Brush(trim.Edge), 2.6, LineCap.Flat, LineJoin.Round), paper);
        }
        else dc.DrawGeometry(null, Outline, paper);

        double mid = SliverHeight - 2 - Band / 2, right = w - 4 - BandReserve / k, x = BandLeft;
        double healthRoom = Math.Max(20, (right - x) * (w0.Minion is null ? 0.5 : 0.4)), manaRoom = 0;
        if (ManaText.Length > 0)
        {
            double both = bandHealth!.Width + bandMana!.Width, share = Math.Min(1, ((right - x) * 0.66 - 5) / both);
            (healthRoom, manaRoom) = (bandHealth.Width * share, bandMana.Width * share);
        }
        double healthW = Math.Min(bandHealth!.Width, healthRoom);
        bandHealth.Draw(dc, x, mid - bandHealth.Height / 2, Red, RedEdge, 1.1, healthRoom);
        x += healthW + 5;
        if (ManaText.Length > 0)
        {
            double manaW = Math.Min(bandMana!.Width, manaRoom);
            bandMana.Draw(dc, x, mid - bandMana.Height / 2, Blue, BlueEdge, 1.1, manaRoom);
            LineSpots = (x - 5, x, x + manaW, x + manaW + 5);
            Squeeze = Math.Min(healthW / bandHealth.Width, manaW / bandMana.Width);
            x += manaW + 5;
        }
        if (w0.Minion is not null)
        {
            if (NoteText.Length > 0 && right - x >= 16)
            {
                double wide = Math.Min(bandNote!.Width + 10, right - x);
                dc.DrawRoundedRectangle(GlTheme.Brush("#4a2d16"), null, new Rect(x, mid - 7.5, wide, 15), 3.5, 3.5);
                dc.DrawRoundedRectangle(null, new Pen(GlTheme.Brush("#e9cf97"), 1.1), new Rect(x, mid - 7.5, wide, 15), 3.5, 3.5);
                bandNote.Draw(dc, x + 5, mid - bandNote.Height / 2, GlTheme.Brush("#ffe9b0"), null, 0, wide - 10);
            }
        }
        else if (w0.Pips.Count > 0)
        {
            const double r = 6.4;
            double apart = PipGap = Math.Min(13.4, (right - x - 2 * r) / Math.Max(1, w0.Pips.Count - 1));
            for (int i = 0; i < w0.Pips.Count; i++) PipOrb.Draw(dc, new Point(x + r + i * apart, mid), r, w0.Pips[i]);
        }
        dc.Pop();
    }

    private static void Diamond(DrawingContext dc, Point c, WizardChrome who)
    {
        Geometry Of(double r) => CardStuff.Shape(true, (c.X, c.Y - r), (c.X + r, c.Y), (c.X, c.Y + r), (c.X - r, c.Y));
        string sign = PlaceSign.Name(who.Seat.Team, who.Mark), colour = PlaceSign.Colour(who.Seat.Team, who.Mark);
        dc.DrawGeometry(GlTheme.Brush("#140c06"), null, Of(27.5));
        dc.DrawGeometry(Frame, null, Of(25.6));
        dc.DrawGeometry(GlTheme.Brush("#2a1608"), null, Of(21));
        dc.DrawGeometry(GlTheme.Brush(colour), null, Of(19));
        dc.PushOpacity(0.3);
        dc.DrawGeometry(GlTheme.Brush("#ffffff"), null, CardStuff.Shape(true, (c.X, c.Y - 19), (c.X + 19, c.Y), (c.X, c.Y - 4), (c.X - 19, c.Y)));
        dc.Pop();
        PlaceSign.Draw(dc, sign, new Point(c.X + 0.8, c.Y + 1), 11.5, GlTheme.Brush("#2a1608"), GlTheme.Brush("#2a1608"));
        PlaceSign.Draw(dc, sign, c, 11.5, GlTheme.Brush("#ffedb8"), GlTheme.Brush("#6a3c10"));
    }

    /// <summary>The colour of a school as it stands on dark wood.</summary>
    private static string Lively(string school) => school.ToLowerInvariant() switch
    {
        "fire" => "#ff6a3a", "ice" => "#7fd4ff", "storm" => "#c39bff", "myth" => "#ffd84a", "life" => "#63d94f", "death" => "#e6e8ee", "balance" => "#f0b06a", _ => "#ffedb8",
    };

    private static readonly Dictionary<(double, double, double, double, int), Geometry> TornKept = new();

    /// <summary>A piece of parchment whose edges are torn, for each place in another way but always the same one (kept, so it is cut out once).</summary>
    private static Geometry Torn(double x, double y, double w, double h, int seed)
    {
        lock (TornKept)
        {
            if (TornKept.TryGetValue((x, y, w, h, seed), out var kept)) return kept;
            if (TornKept.Count > 64) TornKept.Clear();
            return TornKept[(x, y, w, h, seed)] = Make(x, y, w, h, seed);
        }
    }

    private static Geometry Make(double x, double y, double w, double h, int seed)
    {
        double Rough(int i) => 2.6 * (Frac(Math.Sin((i + 1) * 12.9898 + seed * 78.233) * 43758.5453) - 0.5) + 0.9 * Math.Sin(i * 1.7 + seed);
        var g = new PathGeometry();
        g.MoveTo(x + 1, y + 1);
        int n = 0;
        void Side((double X, double Y) from, (double X, double Y) to, double step, bool across)
        {
            double len = Math.Sqrt((to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y));
            int parts = Math.Max(2, (int)(len / step));
            for (int i = 1; i <= parts; i++)
            {
                double t = i / (double)parts, px = from.X + (to.X - from.X) * t, py = from.Y + (to.Y - from.Y) * t;
                double off = i == parts ? 0.4 : Rough(n++);
                if (across) g.LineTo(px, py + off); else g.LineTo(px + off, py);
            }
        }
        Side((x, y), (x + w, y), 6.5, true);
        Side((x + w, y), (x + w, y + h), 5.5, false);
        Side((x + w, y + h), (x, y + h), 6.5, true);
        Side((x, y + h), (x, y), 5.5, false);
        g.Close();
        return new Geometry(g);
    }

    private static double Frac(double x) => x - Math.Floor(x);

    private static readonly Brush Paper = Across("#e6c98c", "#dcb877", "#e2c486"), Bright = Across("#fbe6ae", "#f3d692", "#f9e2a6"), PickedPaper = Across("#ffe56a", "#ffd83a", "#ffe56a"),
        Frame = Across("#fff0bf", "#e3b552", "#f6dc93"), BadgeWood = Across("#5a3b22", "#39220f", "#4a2d16"),
        Ink = GlTheme.Brush("#15100a"), Red = GlTheme.Brush("#d31f16"), Shade = ChromeKit.Clear("#000000", 0.38), Spot = ChromeKit.Clear("#a9793a", 0.10),
        Light = ChromeKit.Clear("#fff3cf", 0.16), Behind = ChromeKit.Clear("#3a2410", 0.13), Burnt = ChromeKit.Clear("#8a5a22", 0.5), RedEdge = ChromeKit.Clear("#5a0a04", 0.35),
        Blue = GlTheme.Brush("#1d4fb8"), BlueEdge = ChromeKit.Clear("#06194a", 0.35);
    private static readonly Pen Outline = new(GlTheme.Brush("#4a2f14"), 1.3, LineCap.Flat, LineJoin.Round);

    private static Brush Across(string a, string b, string c) => ChromeKit.Across(a, b, c, new Point(0, 0), new Point(1, 1), 0.55);
}
