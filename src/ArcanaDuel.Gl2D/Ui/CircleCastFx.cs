using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>One landing point of a cast: whose place it lands on, the number to show (with its sign), whether that is a heal, and whether the target fell. The WPF plan keeps the
/// point itself; here the place is kept and the point is worked out from the ring as it stands each time the cast is drawn, so a window that is resized in the middle of a cast
/// does not leave the cast where it was.</summary>
internal readonly record struct CastTarget(Seat Seat, string Number, bool IsHeal, bool Defeated);

/// <summary>Everything the cast layers need to draw one cast as a function of progress (the twin of the WPF <c>CastPlan</c>).</summary>
internal sealed class CastPlan
{
    public Seat Caster;
    public string Colour = "#c8452b";
    public CastShape Shape;
    public IconKind SettleIcon;
    /// <summary>The card's own picture. It is what runs, flies or pops up in the ring. Null = the plain sign of the kind.</summary>
    public CardDrawing? Doodle;
    public bool Stun, Crit, Blocked;
    public IReadOnlyList<CastTarget> Targets = Array.Empty<CastTarget>();
    public int CasterHealing;
    /// <summary>The real card face that flies up: the very same card the player holds.</summary>
    public CardControl? Card;
}

/// <summary>The cast as it lies on the ring now: the points of the places, in the circle's own coordinates.</summary>
internal sealed record CastScene(Point Caster, Point Centre, IReadOnlyList<(Point At, string Number, bool IsHeal, bool Defeated)> Targets, Rect Bounds, double Height);

/// <summary>
/// Draws one cast: the effect shape (one clearly different silhouette per kind) or the big damage/heal number, purely from the plan and the progress (0 to 1): nothing here reads a clock.
/// Two of these lie over the circle, the shapes under the flying card and the numbers over it. The twin of the WPF <c>CastFxLayer</c>; the differences are in how things are cut out (see
/// <see cref="CastPaint"/>), not in what is drawn.
/// </summary>
internal sealed class CastFxLayer : Element
{
    internal enum Part { Shapes, Numbers }

    private readonly CircleView owner;
    private readonly Part part;

    public CastFxLayer(CircleView owner, Part part)
    {
        (this.owner, this.part) = (owner, part);
        IsHitTestVisible = false;
    }

    protected override Size MeasureOverride(Size available) => new(double.IsInfinity(available.Width) ? 0 : available.Width, double.IsInfinity(available.Height) ? 0 : available.Height);

    public override bool Moves => true;

    public override void OnRender(DrawingContext dc)
    {
        if (owner.CastPlan is not { } plan || RenderBounds.Height <= 0) return;
        var scene = owner.CastSceneNow(plan);
        dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));
        double t = Math.Clamp(owner.CastProgress, 0, 1), vs = Math.Max(0.6, scene.Height / 720.0);
        if (part == Part.Shapes) CastPaint.Shape(dc, plan, scene, t, vs);
        else CastPaint.Numbers(dc, plan, scene, t, vs);
        dc.Pop();
    }
}

/// <summary>The flying card of a cast: the real card face (a <see cref="CardControl"/>) with a soft shadow under it. Its place and size are a transform set from the cast's progress
/// (<see cref="Place"/>), so a frame of the cast needs no new layout.</summary>
internal sealed class CastCardLayer : Element
{
    private CardControl? card;
    private double shadow = 1, scale = 1;

    public CastCardLayer() { IsHitTestVisible = false; Visibility = Visibility.Hidden; }

    public CardControl? Card => card;

    /// <summary>Put a card in, or take it out (null).</summary>
    public void Set(CardControl? face)
    {
        ClearChildren();
        card = face;
        if (face is not null) AddChild(face);
        Visibility = Visibility.Hidden;
    }

    /// <summary>Show the card with its middle at <paramref name="at"/> (the circle's coordinates) at <paramref name="size"/> times its own size, <paramref name="shadowSize"/> being the cast's own scale for the shadow.</summary>
    public void Place(Point at, double size, double opacity, double shadowSize)
    {
        if (card is null) { Visibility = Visibility.Hidden; return; }
        (scale, shadow) = (size, shadowSize);
        double w = CardControl.CardWidth * size, h = CardControl.CardHeight * size;
        RenderTransform = Matrix2D.Scale((float)size, (float)size) * Matrix2D.Translate((float)(at.X - w / 2), (float)(at.Y - h / 2));
        Opacity = Math.Clamp(opacity, 0, 1);
        Visibility = opacity > 0 ? Visibility.Visible : Visibility.Hidden;
    }

    public void Hide() => Visibility = Visibility.Hidden;

    protected override Size MeasureOverride(Size available)
    {
        card?.Measure(new Size(CardControl.CardWidth, CardControl.CardHeight));
        return new Size(CardControl.CardWidth, CardControl.CardHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        card?.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, CardControl.CardWidth, CardControl.CardHeight));
        return finalSize;
    }

    public override bool Moves => true;

    public override void OnRender(DrawingContext dc)
    {
        if (card is null) return;
        // A soft drop shadow so the card lifts off the ring (its offset and corner are as WPF's, in the card's own units).
        double k = scale <= 0 ? 1 : shadow / scale;
        var r = RenderBounds;
        dc.DrawRoundedRectangle(CastPaint.Fill("#0b1c1d", 0.35), null, new Rect(r.X + 5 * k, r.Y + 7 * k, r.Width, r.Height), 14 * k, 14 * k);
    }
}

/// <summary>
/// The flat gold needle that lies on the ring floor and points at the acting wizard's disc (the WPF <c>_pointer</c> path). Its shape is cut once for a place and a size.
/// </summary>
internal sealed class PointerNeedle : Element
{
    private Geometry? shape;
    private (double, double, double, double, double, double)? shapeFor;
    private static readonly SolidColorBrush Gold = GlTheme.Gold;
    private static readonly Pen Edge = new(GlTheme.Ink, 0.8, LineCap.Flat, LineJoin.Round);

    public PointerNeedle() { IsHitTestVisible = false; Visibility = Visibility.Hidden; }

    /// <summary>The needle from <paramref name="start"/> to <paramref name="end"/>: its blunt tail, half-width <paramref name="halfWidth"/>, in the circle's coordinates. Null = none.</summary>
    public void Set((Point Start, Point End, double HalfWidth)? needle)
    {
        if (needle is not { } n) { shape = null; shapeFor = null; Visibility = Visibility.Hidden; return; }
        var key = (n.Start.X, n.Start.Y, n.End.X, n.End.Y, n.HalfWidth, 0.0);
        Visibility = Visibility.Visible;
        if (shapeFor == key) return;
        shapeFor = key;
        double dx = n.End.X - n.Start.X, dy = n.End.Y - n.Start.Y, len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 0.001) { shape = null; return; }
        (dx, dy) = (dx / len, dy / len);
        (double px, double py) = (-dy, dx);
        double hw = n.HalfWidth, tail = hw * 1.6;
        var g = new PathGeometry();
        g.MoveTo(n.Start.X - dx * tail, n.Start.Y - dy * tail);      // blunt tail behind the emblem rim
        g.LineTo(n.Start.X + px * hw, n.Start.Y + py * hw);
        g.LineTo(n.End.X, n.End.Y);                                   // the point, aimed at the disc
        g.LineTo(n.Start.X - px * hw, n.Start.Y - py * hw);
        g.Close();
        shape = new Geometry(g);
    }

    protected override Size MeasureOverride(Size available) => new(double.IsInfinity(available.Width) ? 0 : available.Width, double.IsInfinity(available.Height) ? 0 : available.Height);

    public override void OnRender(DrawingContext dc)
    {
        if (shape is null) return;
        dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));
        dc.DrawGeometry(Gold, Edge, shape);
        dc.Pop();
    }
}

/// <summary>The numbers and words that rise over the places and fade (damage in its school colour, heal in green), drawn from the circle's list of them.</summary>
internal sealed class FloatLayer : Element
{
    private readonly CircleView owner;

    public FloatLayer(CircleView owner) { this.owner = owner; IsHitTestVisible = false; }

    protected override Size MeasureOverride(Size available) => new(double.IsInfinity(available.Width) ? 0 : available.Width, double.IsInfinity(available.Height) ? 0 : available.Height);

    public override bool Moves => true;

    public override void OnRender(DrawingContext dc)
    {
        if (owner.FloatingNow.Count == 0) return;
        dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));
        foreach (var f in owner.FloatingNow)
        {
            if (NewLook.On) { Painted(dc, f); continue; }
            if (f.Lasts > 0) { Message(dc, f); continue; }
            double rise = f.Linger ? 2100 : 1100, rose = f.Linger ? 70 : 52, fadeAt = f.Linger ? 1300 : 300, fadeFor = f.Linger ? 900 : 1100;
            double y = f.Y - rose * Math.Min(1, f.Age / rise);
            double opacity = f.Age <= fadeAt ? 1 : 1 - Math.Clamp((f.Age - fadeAt) / fadeFor, 0, 1);
            if (opacity <= 0) continue;
            var (tw, th) = dc.Fonts.Atlas(true, Math.Max(1, f.Size)).Measure(f.Text, true);
            const double border = 1.4, padL = 9, padT = 1, padR = 9, padB = 3;
            double w = tw + 2 * border + padL + padR, h = th + 2 * border + padT + padB;
            var box = new Rect(f.X - w / 2, y, w, h);
            dc.PushOpacity(opacity);
            dc.DrawRoundedRectangle(GlTheme.Paper, null, box, 7, 7);
            var edge = box.Deflate(new Thickness(border / 2));
            dc.DrawRoundedRectangle(null, new Pen(GlTheme.Brush(f.Colour), border), edge, 6.3, 6.3);
            dc.DrawText(f.Text, true, Math.Max(1, f.Size), GlTheme.Brush(f.Colour), new Point(box.X + border + padL, box.Y + border + padT));
            dc.Pop();
        }
        dc.Pop();
    }

    /// <summary>In the new look: cut out, or on a sheet of paper (<see cref="SpellLook.Say(ArcanaDuel.Art.Look.IBoard, string, double, double, double)"/>). They come, stand and go as in the old one.</summary>
    private void Painted(DrawingContext dc, CircleView.FloatItem f)
    {
        var on = new LookBoard(dc);
        var said = f.Said ??= SpellLook.Say(on, f.Text, Math.Max(1, f.Size), f.Lasts, Math.Clamp(RenderBounds.Width - 30, 100, 420));
        double x = f.X - said.Wide / 2, y = f.Y, opacity;
        if (f.Lasts > 0)
        {
            if (f.Box is null)
            {
                var taken = owner.FloatingNow.Where(o => o.Box is not null).Select(o => (o.Box!.Value.X, o.Box.Value.Y, o.Box.Value.Width, o.Box.Value.Height)).ToArray();
                var (bx, by) = MessagePlace.Of(x, y, said.Wide, said.High, RenderBounds.Width, RenderBounds.Height, taken);
                (f.Box, f.Lines) = (new Rect(bx, by, said.Wide, said.High), said.Lines ?? new[] { said.Text });
            }
            (x, y, opacity) = (f.Box.Value.X, f.Box.Value.Y, 1 - Math.Clamp((f.Age - (f.Lasts - 900)) / 900, 0, 1));
        }
        else
        {
            y -= (f.Linger ? 70 : 52) * Math.Min(1, f.Age / (f.Linger ? 2100 : 1100));
            opacity = 1 - Math.Clamp((f.Age - (f.Linger ? 1300 : 300)) / (f.Linger ? 900 : 1100), 0, 1);
        }
        if (opacity <= 0) return;
        on.Push(x, y, strength: opacity);
        SpellLook.Say(on, said, f.Colour);
        on.Pop();
    }

    /// <summary>Words to be read: wrapped, standing still where there is room for them (<see cref="MessagePlace"/>), gone by a fade at the end of their time.</summary>
    private void Message(DrawingContext dc, CircleView.FloatItem f)
    {
        double size = Math.Max(1, f.Size);
        var atlas = dc.Fonts.Atlas(true, size);
        const double border = 1.4, padL = 9, padT = 1, padR = 9, padB = 3;
        if (f.Box is null)
        {
            double most = Math.Clamp(RenderBounds.Width - 30, 100, 420);
            var lines = new List<string>();
            foreach (var word in f.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (lines.Count > 0 && atlas.Measure(lines[^1] + " " + word, true).Item1 <= most) lines[^1] += " " + word;
                else lines.Add(word);
            double wide = lines.Max(l => (double)atlas.Measure(l, true).Item1) + 2 * border + padL + padR;
            double high = lines.Count * atlas.Measure(f.Text, true).Item2 + 2 * border + padT + padB;
            var taken = owner.FloatingNow.Where(o => o.Box is not null).Select(o => (o.Box!.Value.X, o.Box.Value.Y, o.Box.Value.Width, o.Box.Value.Height)).ToArray();
            var (x, y) = MessagePlace.Of(f.X - wide / 2, f.Y, wide, high, RenderBounds.Width, RenderBounds.Height, taken);
            (f.Box, f.Lines) = (new Rect(x, y, wide, high), lines);
        }
        var box = f.Box.Value;
        double opacity = 1 - Math.Clamp((f.Age - (f.Lasts - 900)) / 900, 0, 1);
        if (opacity <= 0) return;
        dc.PushOpacity(opacity);
        dc.DrawRoundedRectangle(GlTheme.Paper, null, box, 7, 7);
        dc.DrawRoundedRectangle(null, new Pen(GlTheme.Brush(f.Colour), border), box.Deflate(new Thickness(border / 2)), 6.3, 6.3);
        double at = box.Y + border + padT, step = (box.Height - 2 * border - padT - padB) / f.Lines.Count;
        foreach (var line in f.Lines)
        {
            dc.DrawText(line, true, size, GlTheme.Brush(f.Colour), new Point(box.X + (box.Width - atlas.Measure(line, true).Item1) / 2, at));
            at += step;
        }
        dc.Pop();
    }
}

/// <summary>The drawing of a cast: the shapes and the numbers. A port of the WPF <c>CastFxLayer</c> drawing code, the same sizes, the same windows of progress, the same words.
/// <para>What differs is only how the toolkit paints: it cuts a shape out once per size it is drawn at, so a shape that grows or flies keeps its cut-out (the pieces are built once for a
/// rounded size and moved, turned and scaled by a transform) instead of being built new at every frame.</para></summary>
internal static class CastPaint
{
    // Progress windows across the cast (0..1). Of a 3.3 s cast the card is readable for ~0.9 s, its picture runs for ~0.9 s and the number stays ~1.3 s.
    internal const double CardInEnd = 0.07, CardHoldEnd = 0.33, CardOutEnd = 0.41, LaunchStart = 0.34, Contact = StepTiming.Contact, NumPopEnd = 0.72;
    private const string Cream = "#f6e6b0";

    private static readonly ConcurrentDictionary<(string, int), SolidColorBrush> Faded = new();

    /// <summary>The main travelling/settling shape size in device pixels: at least 70 px at 1920x1080.</summary>
    internal static double Unit(double vs) => Math.Max(78, 72 * vs);

    // ---- the effect shape (one clearly different silhouette per kind) ----

    internal static void Shape(DrawingContext dc, CastPlan p, CastScene s, double t, double vs)
    {
        if (NewLook.On)
        {
            var on = new LookBoard(dc);
            if (p.Crit && t < LaunchStart) SpellLook.AskCritical(on, vs);
            SpellLook.Draw(on, new SpellStage(p.Shape, p.Colour, p.Stun, (s.Caster.X, s.Caster.Y), s.Centre.X, s.Targets.Select(g => (g.At.X, g.At.Y, IsHit(g.Number))).ToArray()), t, vs, (x, y, wide, opacity, left, turn) =>
            {
                if (p.Doodle is { } doodle) DrawDoodle(dc, doodle, new Point(x, y), wide, opacity, left, turn);
                else DrawGlyph(dc, p.SettleIcon, new Point(x, y), wide * .47, GlTheme.Brush(p.Colour), opacity, GlTheme.Brush(Cream), turn);
            });
            return;
        }
        Point subject = s.Targets.Count > 0 ? s.Targets[0].At : s.Caster;
        switch (p.Shape)
        {
            case CastShape.Bolt:
            case CastShape.Spread:
                foreach (var tg in s.Targets)
                    if (IsHit(tg.Number)) Bolt(dc, s.Caster, tg.At, t, vs, p.Colour, p.Doodle, s.Targets.Count > 2 ? 0.75 : 1);
                if (p.Shape == CastShape.Spread) SpreadBurst(dc, s.Caster, t, vs, p.Colour);
                break;
            case CastShape.Drain:
                foreach (var tg in s.Targets)
                    if (IsHit(tg.Number)) { Bolt(dc, s.Caster, tg.At, t, vs, p.Colour, p.Doodle, 1); DrainReturn(dc, tg.At, s.Caster, t, vs); }
                break;
            case CastShape.Heal:
                foreach (var tg in s.Targets) Heal(dc, s, tg.At, t, vs, p.Doodle);
                break;
            case CastShape.Blade: Blade(dc, s, subject, t, vs, p.Colour, p.Doodle); break;
            case CastShape.Shield: Shield(dc, s, subject, t, vs, p.Colour, p.Doodle); break;
            case CastShape.Trap: Trap(dc, s, subject, t, vs, p.Colour, p.Doodle); break;
            case CastShape.Weakness: Weakness(dc, s, subject, t, vs, p.Colour, p.Doodle); break;
            case CastShape.OverTime: OverTime(dc, s, subject, t, vs, p.Colour, p.SettleIcon, p.Doodle); break;
            case CastShape.Settle: Settle(dc, s, subject, t, vs, p.Colour, p.SettleIcon, p.Doodle); break;
            case CastShape.Fizzle: Fizzle(dc, s.Caster, t, vs, p.Doodle); break;
        }

        if (p.Stun && t >= Contact)
            foreach (var tg in s.Targets) StunStars(dc, tg.At, t, vs);
    }

    /// <summary>A target that was hurt (its number begins with the minus sign).</summary>
    internal static bool IsHit(string number) => number.StartsWith('−');

    /// <summary>A single attack: the card's own doodle goes for the target in three hops, with a short trail, then a strike flash.</summary>
    private static void Bolt(DrawingContext dc, Point from, Point to, double t, double vs, string colour, CardDrawing? doodle, double share)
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
            dc.DrawEllipse(Fill(DoodleRender.Halo, 0.5 / i), null, tp, head * 0.2, head * 0.2);
        }
        if (f < 1 && doodle is not null)
        {
            double hop = Math.Abs(Math.Sin(f * 3 * Math.PI)) * 14 * vs;
            double tilt = Math.Cos(f * 3 * Math.PI) * 9;
            DrawDoodle(dc, doodle, new Point(at.X, at.Y - hop), head * 1.9 * share, 1, to.X < from.X, tilt);
        }
        else if (f < 1)
        {
            DrawGlyph(dc, IconKind.Damage, at, head, GlTheme.Brush(colour), 0.97, GlTheme.Brush(Cream));
            dc.DrawEllipse(Fill("#fff3df", 0.9), null, at, head * 0.13, head * 0.13);   // white-hot core
        }
        if (t >= Contact)
        {
            double b = Smooth(Clamp01((t - Contact) / (NumPopEnd - Contact)));
            dc.DrawEllipse(Fill(colour, 0.5 * (1 - b)), null, to, (16 + 36 * b) * vs, (16 + 36 * b) * vs);
            OutlineRing(dc, Fill(Cream, 0.8 * (1 - b)), 3 * vs, to, (14 + 46 * b) * vs, (14 + 46 * b) * vs);
        }
    }

    /// <summary>Attack on all: a ring of bursting rays out of the caster, under the several bolts, so the spread reads.</summary>
    private static void SpreadBurst(DrawingContext dc, Point from, double t, double vs, string colour)
    {
        double f = Smooth(Clamp01((t - LaunchStart) / (Contact - LaunchStart)));
        if (f <= 0) return;
        double r = Math.Round(Unit(vs) * (0.4 + 0.9 * f) / 2) * 2;        // in steps of two pixels: a ray is cut out once per length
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
    private static void Heal(DrawingContext dc, CastScene s, Point at, double t, double vs, CardDrawing? doodle)
    {
        string life = Palette.SchoolColour("life");
        double f = EaseOutBack(Clamp01((t - 0.30) / 0.34));
        if (f <= 0) return;
        double unit = Unit(vs);
        double gr = Clamp01((t - 0.30) / 0.5);
        var ground = new Point(at.X, at.Y + 12 * vs);
        OutlineRing(dc, Fill(life, 0.55 * (1 - gr)), 3.5 * vs, ground, unit * 0.95 * gr, unit * 0.42 * gr);
        Sign(dc, s, vs, doodle, IconKind.Heal, new Point(at.X, at.Y - 6 * vs), unit * f, life, Math.Min(1, f), 0);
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
    private static void Blade(DrawingContext dc, CastScene s, Point at, double t, double vs, string colour, CardDrawing? doodle)
    {
        double f = EaseOutBack(Clamp01((t - 0.30) / 0.34));
        if (f <= 0) return;
        double unit = Unit(vs);
        double swing = 1 - Clamp01((t - 0.30) / 0.28);
        double angle = -58 * swing;                       // sweeps from steep to level
        var c = new Point(at.X, at.Y - 6 * vs);
        // Slash streak behind the blade.
        double sr = Math.Round(unit * (0.6 + 0.3 * f) / 2) * 2;
        if (doodle is null) dc.DrawLine(new Pen(Fill(Cream, 0.5 * f), 4 * vs), new Point(c.X - sr, c.Y + sr * 0.35), new Point(c.X + sr, c.Y - sr * 0.35));
        Sign(dc, s, vs, doodle, IconKind.Blade, c, unit * f, colour, 1, angle);
    }

    private static readonly Dictionary<(int, int), Geometry> Domes = new();

    /// <summary>The half-ellipse of a shield's dome, a rounded size, round its own middle (kept, so it is cut out once for each size).</summary>
    private static Geometry Dome(int dw, int dh)
    {
        lock (Domes)
        {
            if (Domes.TryGetValue((dw, dh), out var kept)) return kept;
            if (Domes.Count > 200) Domes.Clear();
            var g = new PathGeometry();
            g.MoveTo(-dw, 0).ArcTo(dw, dh, 0, false, true, dw, 0).Close();
            return Domes[(dw, dh)] = new Geometry(g);
        }
    }

    /// <summary>Shield: a wide translucent dome arcing up in front of the subject, with the shield sigil on it.</summary>
    private static void Shield(DrawingContext dc, CastScene s, Point at, double t, double vs, string colour, CardDrawing? doodle)
    {
        double f = EaseOutBack(Clamp01((t - 0.30) / 0.34));
        if (f <= 0) return;
        double unit = Unit(vs);
        var c = new Point(at.X, at.Y - 2 * vs);
        double dw = unit * 1.15 * Math.Min(1, f), dh = unit * 0.98 * Math.Min(1, f);
        int qw = (int)Math.Round(dw), qh = (int)Math.Round(dh);
        if (qw > 0 && qh > 0)
        {
            dc.PushTransform(Matrix2D.Translate((float)c.X, (float)c.Y));
            dc.DrawGeometry(Fill(colour, 0.22), new Pen(GlTheme.Brush(colour), 2.6 * vs), Dome(qw, qh));
            dc.Pop();
        }
        Sign(dc, s, vs, doodle, IconKind.Shield, new Point(c.X, c.Y - dh * 0.40), unit * 0.85 * f, colour, 1, 0);
    }

    private static readonly Geometry Teeth = MakeTeeth();

    /// <summary>The nine teeth of a trap, for a ring of radius 1 (the ring is squashed to 0.6 high, as the floor is): they are scaled to the size they are drawn at.</summary>
    private static Geometry MakeTeeth()
    {
        var g = new PathGeometry();
        for (int i = 0; i < 9; i++)
        {
            double a = i * 2 * Math.PI / 9;
            g.MoveTo(Math.Cos(a), Math.Sin(a) * 0.6);
            g.LineTo(Math.Cos(a) * 0.62, Math.Sin(a) * 0.62 * 0.6);
            g.LineTo(Math.Cos(a + 0.22), Math.Sin(a + 0.22) * 0.6);
            g.Close();
        }
        return new Geometry(g);
    }

    /// <summary>Trap: a ring of inward-pointing teeth that snaps shut over the target, with the trap sigil inside.</summary>
    private static void Trap(DrawingContext dc, CastScene s, Point at, double t, double vs, string colour, CardDrawing? doodle)
    {
        double f = Clamp01((t - 0.30) / 0.34);
        if (f <= 0) return;
        double unit = Unit(vs);
        var c = new Point(at.X, at.Y - 4 * vs);
        double ring = Math.Round(unit * (1.25 - 0.55 * EaseOutBack(f)));   // contracts as it snaps (a whole pixel at a time: cut out once for each)
        if (ring >= 1)
        {
            dc.PushTransform(Matrix2D.Scale((float)ring, (float)ring) * Matrix2D.Translate((float)c.X, (float)c.Y));
            dc.DrawGeometry(Fill(colour, 0.85), null, Teeth);
            dc.Pop();
        }
        Sign(dc, s, vs, doodle, IconKind.Trap, c, unit * 0.85 * f, colour, Math.Min(1, f), 0);
    }

    private static readonly Geometry Chevron = new(new PathGeometry().MoveTo(-1, -0.5).LineTo(0, 0.4).LineTo(1, -0.5));

    /// <summary>Weakness: a drooping double chevron that falls down onto the target, with the weakness sigil.</summary>
    private static void Weakness(DrawingContext dc, CastScene s, Point at, double t, double vs, string colour, CardDrawing? doodle)
    {
        double f = Clamp01((t - 0.28) / 0.4);
        if (f <= 0) return;
        double unit = Unit(vs);
        double drop = (1 - EaseOutBack(f)) * 46 * vs;
        var c = new Point(at.X, at.Y - 6 * vs + drop);
        double wch = unit * 0.5;
        for (int k = 0; k < 2; k++)
        {
            double y = c.Y + k * unit * 0.3;
            dc.PushTransform(Matrix2D.Scale((float)wch, (float)wch) * Matrix2D.Translate((float)c.X, (float)y));
            dc.DrawGeometry(null, new Pen(Fill(colour, 0.85 * (1 - k * 0.3)), 5 * vs / wch, LineCap.Round, LineJoin.Round), Chevron);
            dc.Pop();
        }
        Sign(dc, s, vs, doodle, IconKind.Weakness, new Point(c.X, c.Y - unit * 0.1), unit * 0.85 * f, colour, Math.Min(1, f), 0);
    }

    /// <summary>Over-time: a cycle, a ring with two motes orbiting it, under the heal- or damage-over-time sigil.</summary>
    private static void OverTime(DrawingContext dc, CastScene s, Point at, double t, double vs, string colour, IconKind icon, CardDrawing? doodle)
    {
        double f = EaseOutBack(Clamp01((t - 0.32) / 0.34));
        if (f <= 0) return;
        double unit = Unit(vs);
        var c = new Point(at.X, at.Y - 4 * vs);
        double r = unit * 0.55 * Math.Min(1, f);
        OutlineRing(dc, Fill(colour, 0.8), 3.2 * vs, c, r, r * 0.6);
        for (int i = 0; i < 2; i++)
        {
            double a = t * 4.5 + i * Math.PI;
            var mote = new Point(c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r * 0.6);
            dc.DrawEllipse(Fill(colour, 0.95), null, mote, 5.5 * vs, 5.5 * vs);
            dc.DrawEllipse(Fill(Cream, 0.9), null, mote, 2.4 * vs, 2.4 * vs);
        }
        Sign(dc, s, vs, doodle, icon, c, unit * 0.85 * f, colour, Math.Min(1, f), 0);
    }

    /// <summary>A plain settling sigil on a dark badge (aura, dispel, reshuffle and the like).</summary>
    private static void Settle(DrawingContext dc, CastScene s, Point at, double t, double vs, string colour, IconKind icon, CardDrawing? doodle)
    {
        double f = EaseOutBack(Clamp01((t - 0.34) / 0.34));
        if (f <= 0) return;
        double unit = Unit(vs);
        double bob = 1 + 0.04 * Math.Sin(t * 10);
        var c = new Point(at.X, at.Y - 4 * vs);
        double rad = unit * 0.5 * Math.Min(1, f);
        if (doodle is null) dc.DrawEllipse(GlTheme.Blend(Palette.Ink, Palette.Paper, 0.74), new Pen(GlTheme.Brush(colour), 2.4 * vs), c, Math.Round(rad), Math.Round(rad));
        dc.DrawEllipse(Fill(colour, 0.18), null, c, rad * 1.5, rad * 1.5);
        Sign(dc, s, vs, doodle, icon, c, unit * 0.9 * f * bob, colour, Math.Min(1, f), 0);
    }

    private static void Fizzle(DrawingContext dc, Point at, double t, double vs, CardDrawing? doodle)
    {
        const string grey = "#aab2af";
        if (t < 0.40) return;
        double f = Clamp01((t - 0.40) / 0.5);
        double size = Unit(vs) * (1 - 0.55 * f);                // swells then collapses
        double jitter = Math.Sin(t * 40) * 5 * f * vs;
        var c = new Point(at.X + jitter, at.Y - 6 * vs);
        if (doodle is not null) DrawDoodle(dc, doodle, c, Math.Max(2, size * 1.5), 1 - f, false, 50 * f);
        else DrawGlyph(dc, IconKind.Damage, c, Math.Max(2, size), GlTheme.Brush(grey), 0.8 * (1 - f), GlTheme.Brush("#6f7a77"));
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
            DrawGlyph(dc, IconKind.Stun, sp, 15 * vs, GlTheme.Gold, 0.9 * b, GlTheme.Brush("#8a6a12"));
        }
    }

    // ---- the numbers (at least ~48 px, clamped inside the ring) ----

    internal static void Numbers(DrawingContext dc, CastPlan p, CastScene s, double t, double vs)
    {
        if (p.Shape == CastShape.Fizzle)
        {
            if (t >= 0.5 && NewLook.On)
            {
                var at = Clamp(s, s.Caster, 120 * vs, 60 * vs);
                SpellLook.Rising(new LookBoard(dc), at.X, at.Y, "Fizzle", t, vs);
            }
            else if (t >= 0.5) RisingWord(dc, Clamp(s, s.Caster, 120 * vs, 60 * vs), "Fizzle", "#c7cecb", t, vs);
            return;
        }
        if (t < Contact) return;
        double pop = EaseOutBack(Clamp01((t - Contact) / (NumPopEnd - Contact)));

        // Far targets first; a number that would land on one already there goes below it.
        double words = p.Stun && (p.Crit || p.Blocked) ? 48 : p.Stun || p.Crit || p.Blocked ? 28 : 0;
        double apartY = Math.Max(48, 42 * vs) * 1.3 + (12 + words) * vs;
        var taken = new List<(Point At, double Width)>();
        foreach (var tg in s.Targets.OrderBy(x => x.At.Y))
        {
            if (tg.Number.Length == 0) continue;
            string colour = tg.IsHeal ? Palette.SchoolColour("life") : p.Blocked ? Palette.Muted : p.Colour;
            var at = Clamp(s, new Point(tg.At.X, tg.At.Y - 16 * vs), 90 * vs, 40 * vs);
            double wide = dc.Fonts.Atlas(true, Math.Max(48, 42 * vs)).Measure(tg.Number, true).Width + 28 * vs;
            foreach (var (other, otherWide) in taken.OrderBy(x => x.At.Y))
                if (Math.Abs(other.X - at.X) < (wide + otherWide) / 2 && Math.Abs(other.Y - at.Y) < apartY) at = at with { Y = other.Y + apartY };
            taken.Add((at, wide));
            if (NewLook.On)
            {
                var on = new LookBoard(dc);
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
            var at = Clamp(s, new Point(s.Caster.X, s.Caster.Y - 16 * vs), 90 * vs, 40 * vs);
            SpellLook.Number(new LookBoard(dc), at.X, at.Y, $"+{p.CasterHealing}", true, false, false, pop, vs);
        }
        else if (p.CasterHealing > 0)
            NumberChip(dc, Clamp(s, new Point(s.Caster.X, s.Caster.Y - 16 * vs), 90 * vs, 40 * vs), $"+{p.CasterHealing}", Palette.SchoolColour("life"), pop, vs);
    }

    /// <summary>Keeps a point inside the ring rectangle (inset by the item's half extents), so a number or word never lands over a side plate or is cut off by the top bar.
    /// Falls back to the raw point when the ring box is unset.</summary>
    private static Point Clamp(CastScene s, Point pt, double halfW, double halfH)
    {
        var b = s.Bounds;
        if (b.Width <= 1 || b.Height <= 1) return pt;
        double x = Math.Clamp(pt.X, b.Left + halfW, Math.Max(b.Left + halfW, b.Right - halfW));
        double y = Math.Clamp(pt.Y, b.Top + halfH, Math.Max(b.Top + halfH, b.Bottom - halfH));
        return new Point(x, y);
    }

    private static void NumberChip(DrawingContext dc, Point centre, string text, string colour, double pop, double vs)
    {
        double size = Math.Max(48, 42 * vs);
        var (tw, th) = dc.Fonts.Atlas(true, size).Measure(text, true);
        double w = tw + 22 * vs, hh = th + 8 * vs;
        double k = 0.3 + 0.7 * pop;
        dc.PushOpacity(Math.Min(1, pop * 1.4));
        dc.PushTransform(AboutPoint(Matrix2D.Scale((float)k, (float)k), centre));
        var rect = new Rect(centre.X - w / 2, centre.Y - hh / 2, w, hh);
        dc.DrawRoundedRectangle(GlTheme.Paper, null, rect, 9, 9);
        dc.DrawRoundedRectangle(null, new Pen(GlTheme.Brush(colour), 2 * vs), rect.Deflate(new Thickness(vs)), Math.Max(0, 9 - vs), Math.Max(0, 9 - vs));
        dc.DrawText(text, true, size, GlTheme.Brush(colour), new Point(centre.X - tw / 2, centre.Y - th / 2));
        dc.Pop(); dc.Pop();
    }

    private static void Word(DrawingContext dc, Point centre, string text, string colour, double pop, double vs)
    {
        double size = 18 * vs;
        var (tw, th) = dc.Fonts.Atlas(true, Math.Max(1, size)).Measure(text, true);
        double w = tw + 12 * vs, hh = th + 4 * vs;
        dc.PushOpacity(Math.Min(1, pop * 1.4));
        var rect = new Rect(centre.X - w / 2, centre.Y - hh / 2, w, hh);
        dc.DrawRoundedRectangle(GlTheme.Brush(Palette.Ink), null, rect, 6, 6);
        dc.DrawRoundedRectangle(null, new Pen(GlTheme.Brush(colour), 1.3 * vs), rect.Deflate(new Thickness(0.65 * vs)), 5.4, 5.4);
        dc.DrawText(text, true, Math.Max(1, size), GlTheme.Brush(colour), new Point(centre.X - tw / 2, centre.Y - th / 2));
        dc.Pop();
    }

    private static void RisingWord(DrawingContext dc, Point at, string text, string colour, double t, double vs)
    {
        double f = Clamp01((t - 0.5) / 0.5);
        var centre = new Point(at.X, at.Y - 10 * vs - f * 34 * vs);
        double size = 22 * vs;
        var (tw, th) = dc.Fonts.Atlas(true, Math.Max(1, size)).Measure(text, true);
        double w = tw + 14 * vs, hh = th + 5 * vs;
        dc.PushOpacity(Math.Min(1, (0.3 + f) * (1 - f * 0.3)));
        var rect = new Rect(centre.X - w / 2, centre.Y - hh / 2, w, hh);
        dc.DrawRoundedRectangle(GlTheme.Brush(Palette.Ink), null, rect, 6, 6);
        dc.DrawRoundedRectangle(null, new Pen(GlTheme.Brush(colour), 1.3 * vs), rect.Deflate(new Thickness(0.65 * vs)), 5.4, 5.4);
        dc.DrawText(text, true, Math.Max(1, size), GlTheme.Brush(colour), new Point(centre.X - tw / 2, centre.Y - th / 2));
        dc.Pop();
    }

    // ---- helpers ----

    /// <summary>What a spell puts down: the card's own doodle beside the wizard, on the side of the ring's middle so it never hides a face, or the plain sign of its kind on the wizard when there is no doodle.</summary>
    private static void Sign(DrawingContext dc, CastScene s, double vs, CardDrawing? doodle, IconKind kind, Point c, double size, string colour, double opacity, double turn)
    {
        if (doodle is not null)
        {
            double beside = Unit(Math.Max(0.6, s.Height / 720.0)) * 1.12;
            DrawDoodle(dc, doodle, new Point(c.X + (c.X <= s.Centre.X ? beside : -beside), c.Y), size * 1.7, opacity, false, turn);
        }
        else DrawGlyph(dc, kind, c, size * 0.8, GlTheme.Brush(colour), opacity, GlTheme.Brush(Cream), turn);
    }

    /// <summary>A card's doodle with its middle at <paramref name="c"/>; mirrored when it has to run to the left. The size goes in steps of about 4%: the toolkit cuts the doodle out once for each.</summary>
    private static void DrawDoodle(DrawingContext dc, CardDrawing doodle, Point c, double width, double opacity, bool left, double turn)
    {
        if (opacity <= 0 || width <= 0) return;
        double s = Step(width / CardArt.FrameWidth);
        var m = Matrix2D.Translate(-(float)CardArt.FrameWidth / 2, -(float)CardArt.FrameHeight / 2)
              * Matrix2D.Scale((float)(left ? -s : s), (float)s)
              * Matrix2D.RotateDegrees((float)turn)
              * Matrix2D.Translate((float)c.X, (float)c.Y);
        dc.PushOpacity(Math.Min(1, opacity));
        dc.PushTransform(m);
        doodle.Draw(dc);
        dc.Pop();
        dc.Pop();
    }

    private static void DrawGlyph(DrawingContext dc, IconKind kind, Point c, double size, Brush fill, double opacity, Brush? stroke = null, double rotateDeg = 0)
    {
        if (opacity <= 0 || size <= 0) return;
        size = Step(size);
        var geo = GlTheme.Glyph(kind);
        dc.PushOpacity(Math.Min(1, opacity));
        var m = Matrix2D.Scale((float)(size / 100.0), (float)(size / 100.0)) * Matrix2D.Translate((float)(c.X - size / 2), (float)(c.Y - size / 2));
        if (rotateDeg != 0) m *= AboutPoint(Matrix2D.RotateDegrees((float)rotateDeg), c);
        dc.PushTransform(m);
        dc.DrawGeometry(fill, stroke is null ? null : new Pen(stroke, 3), geo);
        dc.Pop(); dc.Pop();
    }

    /// <summary>An outline of an ellipse, the radii in whole pixels (the toolkit cuts an outline out once for each size).</summary>
    private static void OutlineRing(DrawingContext dc, Brush brush, double width, Point c, double rx, double ry)
    {
        rx = Math.Round(rx); ry = Math.Round(ry);
        if (rx < 1 || ry < 1) return;
        dc.DrawEllipse(null, new Pen(brush, width), c, rx, ry);
    }

    private static Matrix2D AboutPoint(Matrix2D m, Point c) => Matrix2D.Translate((float)-c.X, (float)-c.Y) * m * Matrix2D.Translate((float)c.X, (float)c.Y);

    /// <summary>A size in steps of about 4.4% (a sixteenth of an octave).</summary>
    private static double Step(double size) => size <= 0 ? 0 : Math.Pow(2, Math.Round(Math.Log2(size) * 16) / 16);

    /// <summary>A solid colour at an opacity (a hundredth at most away), kept.</summary>
    internal static SolidColorBrush Fill(string hex, double opacity)
    {
        int o = (int)Math.Round(Math.Clamp(opacity, 0, 1) * 100);
        return Faded.GetOrAdd((hex, o), k => new SolidColorBrush(Color.Parse(k.Item1)) { Opacity = k.Item2 / 100.0 });
    }

    private static Point Lerp(Point a, Point b, double f) => new(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
    private static Point Arc(Point a, Point b, double f, double lift) => new(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f - lift * Math.Sin(Math.PI * f));
    internal static double Clamp01(double x) => Math.Clamp(x, 0, 1);
    internal static double Smooth(double x) { x = Clamp01(x); return x * x * (3 - 2 * x); }
    internal static double EaseOutBack(double x)
    {
        x = Clamp01(x);
        const double c1 = 1.70158, c3 = c1 + 1;
        return 1 + c3 * Math.Pow(x - 1, 3) + c1 * Math.Pow(x - 1, 2);
    }

    /// <summary>Where the card of a cast is at a point of its progress: the middle, the size (a share of its full size) and the opacity, or null when it is not there.</summary>
    internal static (Point At, double Scale, double Opacity)? CardAt(CastScene s, double t)
    {
        if (t > CardOutEnd) return null;
        double scale, op; Point pos;
        if (t <= CardInEnd) { double f = Smooth(t / CardInEnd); pos = Lerp(s.Caster, s.Centre, f); scale = 0.4 + 0.6 * f; op = 0.3 + 0.7 * f; }
        else if (t <= CardHoldEnd) { pos = s.Centre; scale = 1; op = 1; }
        else { double f = Smooth((t - CardHoldEnd) / (CardOutEnd - CardHoldEnd)); pos = s.Centre; scale = 1 - 0.25 * f; op = 1 - f; }
        return (pos, scale, op);
    }
}
