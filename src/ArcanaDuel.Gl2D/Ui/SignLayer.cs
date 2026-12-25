using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Everything that goes round one wizard: the Gl2D twin of the WPF <c>WizardSigns</c>. Two layers draw it, <see cref="Back"/> (behind the wizard) and
/// <see cref="Front"/> (in front of it). The toolkit has no invalidation to ask for, the host draws every frame, so unlike the WPF one nothing here asks for a redraw:
/// whoever owns it calls <see cref="Set"/> when the wizard's look changes and <see cref="Tick"/> every frame.
/// </summary>
public sealed class WizardSigns
{
    public readonly SignOrbit Head = new(0.35), Feet = new(Math.PI * 0.75), Body = new(Math.PI * 0.25);
    public ArenaLook Look { get; private set; } = ArenaLook.Nothing;
    public double Ms { get; private set; }
    /// <summary>A minion is half as tall as a wizard.</summary>
    public bool IsSmall { get; private set; }
    public readonly SignLayer Back, Front;

    public WizardSigns()
    {
        Back = new SignLayer(this, front: false);
        Front = new SignLayer(this, front: true);
    }

    public IEnumerable<(SignRing Ring, SignOrbit Orbit)> Rings => new[] { (SignRing.Feet, Feet), (SignRing.Body, Body), (SignRing.Head, Head) };

    public void Set(ArenaLook look, bool atOnce, bool small = false)
    {
        (Look, IsSmall) = (look, small);
        foreach (var (ring, orbit) in Rings) orbit.Set(look.Signs.Where(s => s.Ring == ring), atOnce);
    }

    public bool IsEmpty => Rings.All(r => r.Orbit.Count == 0 && !r.Orbit.IsBusy) && Look is { IsStunned: false, HasGoodAura: false, HasBadAura: false, HasForm: false };

    public void Tick(double ms)
    {
        if (IsEmpty) return;
        Ms += ms;
        foreach (var (_, orbit) in Rings) orbit.Tick(ms);
    }
}

/// <summary>
/// One half of what goes round a wizard, in the same box as the figure (the Gl2D twin of the WPF <c>SignLayer</c>): the auras (behind only), the three rings
/// of signs (charms over the head, wards round the feet, the rest round the waist: <see cref="ArenaSigns"/>) with the half of each ring that is behind the wizard
/// here in the <see cref="WizardSigns.Back"/> layer and the near half in the <see cref="WizardSigns.Front"/> one, the burst of a used sign, and the stars of a stunned wizard.
/// <para>Differences from WPF, all in how things are painted: a sign fading while it bursts is faded shape by shape (WPF fades its baked picture as one), and
/// the size of an aura and of a sign are rounded to a small step so the toolkit's cut-out shapes are reused (see <see cref="SignArt"/>).</para>
/// </summary>
public sealed class SignLayer : Element
{
    private readonly WizardSigns signs;
    private readonly bool front;

    public SignLayer(WizardSigns signs, bool front)
    {
        (this.signs, this.front) = (signs ?? throw new ArgumentNullException(nameof(signs)), front);
        IsHitTestVisible = false;
    }

    /// <summary>How far above the figure's box the signs over the head go, as a share of its height.</summary>
    public const double AboveHead = 0.14;

    private static readonly Brush GoodGlow = Glow("#ffe07a", 0.62), BadGlow = Glow("#c23a2a", 0.5), FormGlow = Glow("#2b1a44", 0.85);
    private static readonly Geometry StunStar = SignArt.Star(5, 10, 4.4);
    private static readonly Geometry Spoke = Geometry.Parse("M0.7 0 L1 0");
    private static readonly Dictionary<double, Pen> SpokePens = new();

    private static Brush Glow(string hex, double strength)
    {
        var c = Color.Parse(hex);
        Color With(double a) => Color.FromArgb((byte)(255 * a), c.R, c.G, c.B);
        var brush = new RadialGradientBrush();
        brush.GradientStops.Add(new GradientStop(With(strength), 0.35));
        brush.GradientStops.Add(new GradientStop(With(strength * 0.55), 0.7));
        brush.GradientStops.Add(new GradientStop(With(0), 1));
        return brush;
    }

    public override bool Moves => true;

    public override void OnRender(DrawingContext dc)
    {
        double w = RenderBounds.Width, h = RenderBounds.Height;
        if (w <= 0 || h <= 0) return;
        dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));
        Paint(dc, w, h);
        dc.Pop();
    }

    /// <summary>Draw the layer in a box of <paramref name="w"/> x <paramref name="h"/> at 0 0 of the space now in force.</summary>
    internal void Paint(DrawingContext dc, double w, double h)
    {
        double s = signs.Ms / 1000;

        if (!front)
        {
            double breath = 1 + Math.Round(0.05 * Math.Sin(s * 2.4) * 80) / 80;   // in steps of 1/80: a glow is cut out once per size
            double tall = signs.IsSmall ? 0.6 : 1;
            var middle = new Point(w / 2, h * (1 - 0.44 * tall));
            void Aura(Brush brush, double size) => dc.DrawEllipse(brush, null, middle, w * 0.62 * size * breath, h * 0.56 * tall * size * breath);
            if (signs.Look.HasForm) Aura(FormGlow, 1.12);
            if (signs.Look.HasGoodAura) Aura(GoodGlow, 1);
            if (signs.Look.HasBadAura) Aura(BadGlow, 1);
        }

        foreach (var (ring, orbit) in signs.Rings)
        {
            var places = orbit.Places();
            if (places.Count == 0) continue;
            var (cx, cy, rx, ry) = Ellipse(ring, w, h, signs.IsSmall);
            double size = Size(h, orbit.Count, rx);
            foreach (var p in places)
            {
                double near = Math.Sin(p.Angle);
                if (near >= 0 != front) continue;
                var at = new Point(cx + rx * Math.Cos(p.Angle), cy + ry * near);
                double r = size / 2 * (0.9 + 0.1 * near) * Pop(p.Coming) * (1 + 0.9 * p.Going);
                if (r <= 0.5) continue;
                double bob = Math.Sin(s * 1.8 + p.Angle * 2) * h * 0.006;
                dc.PushOpacity((1 - p.Going) * (near < 0 ? 0.86 : 1));
                if (NewLook.On) DuelLook.ArenaSign(new LookBoard(dc), p.Sign, at.X, at.Y + bob, r);
                else SignArt.DrawAt(dc, p.Sign, new Point(at.X, at.Y + bob), r);
                dc.Pop();
                if (p.Going > 0) Burst(dc, at, size * (0.4 + 0.7 * p.Going), 1 - p.Going);
            }
        }

        if (signs.Look.IsStunned)
            for (int i = 0; i < 4; i++)
            {
                double a = s * 3.2 + i * Math.PI / 2, near = Math.Sin(a);
                if (near >= 0 != front) continue;
                double k = Math.Round(Math.Clamp(h / 220, 0.6, 1.5) * (0.85 + 0.15 * near) * 50) / 50;
                dc.PushTransform(Matrix2D.Translate((float)(w / 2 + w * 0.30 * Math.Cos(a)), (float)(h * (signs.IsSmall ? 0.50 : 0.20) + h * 0.035 * near)));
                dc.PushTransform(Matrix2D.Scale((float)k, (float)k));
                if (NewLook.On) DuelLook.Sign(new LookBoard(dc), "critical", 0, 0, 13);
                else dc.DrawGeometry(GlTheme.Brush("#ffd24a"), CardShapes.RoundPen(DoodleRender.Ink, 2), StunStar);
                dc.Pop();
                dc.Pop();
            }
    }

    /// <summary>Where a ring of signs lies in the box: the middle and the two radii of the ellipse they go round.</summary>
    public static (double Cx, double Cy, double Rx, double Ry) Ellipse(SignRing ring, double w, double h, bool small) => ring switch
    {
        SignRing.Head => (w / 2, h * (small ? 0.42 : 0.015), w * 0.42, h * 0.045),
        SignRing.Feet => (w / 2, h * 0.865, w * 0.60, h * 0.075),
        _ => (w / 2, h * (small ? 0.72 : 0.60), w * 0.52, h * 0.05),
    };

    /// <summary>How large the signs of a ring are, with the empty edge of their pictures: large enough to tell them apart, smaller when there are many.</summary>
    public static double Size(double figureHeight, int count, double rx)
    {
        double size = Math.Clamp(figureHeight * 0.30, 38, 76);
        double room = 2 * Math.PI * rx * 0.8 / Math.Max(1, count);     // the ring is seen from the side, so they may lie over each other a little
        return Math.Clamp(room, size * 0.62, size);
    }

    private static double Pop(double t) => t >= 1 ? 1 : 1 + 2.2 * Math.Pow(t - 1, 3) + 1.2 * Math.Pow(t - 1, 2);

    /// <summary>The spokes of a burst: eight short lines out of the sign's place. Each is the same line turned and scaled, so the toolkit cuts it out once per (rounded) size.</summary>
    private static void Burst(DrawingContext dc, Point at, double r, double opacity)
    {
        double size = Math.Round(r * 2) / 2;
        if (!(size > 0)) return;
        Pen pen;
        lock (SpokePens)
        {
            double width = Math.Round(2.6 / size * 1000) / 1000;
            if (!SpokePens.TryGetValue(width, out pen!)) SpokePens[width] = pen = new Pen(GlTheme.Brush("#ffd24a"), width, LineCap.Round, LineJoin.Round);
        }
        dc.PushOpacity(opacity);
        dc.PushTransform(Matrix2D.Translate((float)at.X, (float)at.Y));
        dc.PushTransform(Matrix2D.Scale((float)size, (float)size));
        for (int i = 0; i < 8; i++)
        {
            dc.PushTransform(Matrix2D.Rotate((float)(i * Math.PI / 4 + 0.3)));
            dc.DrawGeometry(null, pen, Spoke);
            dc.Pop();
        }
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }
}
