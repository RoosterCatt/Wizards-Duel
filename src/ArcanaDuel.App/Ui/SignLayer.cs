using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Media;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.App.Ui;

/// <summary>Everything that goes round one wizard. Two layers draw it: what is behind the wizard, and what is in front.</summary>
internal sealed class WizardSigns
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
        Draw();
    }

    public bool IsEmpty => Rings.All(r => r.Orbit.Count == 0 && !r.Orbit.IsBusy) && Look is { IsStunned: false, HasGoodAura: false, HasBadAura: false, HasForm: false };

    public void Tick(double ms)
    {
        if (IsEmpty) return;
        Ms += ms;
        foreach (var (_, orbit) in Rings) orbit.Tick(ms);
        Draw();
    }

    private void Draw() { Back.InvalidateVisual(); Front.InvalidateVisual(); }
}

/// <summary>One half of what goes round a wizard, in the same box as the figure.</summary>
internal sealed class SignLayer : FrameworkElement
{
    private readonly WizardSigns _signs;
    private readonly bool _front;

    public SignLayer(WizardSigns signs, bool front)
    {
        (_signs, _front) = (signs, front);
        if (NewLook.On) RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        IsHitTestVisible = false;
    }

    /// <summary>How far above the figure's box the signs over the head go, as a share of its height.</summary>
    public const double AboveHead = 0.14;

    private static readonly Brush Good = Glow("#ffe07a", 0.62), Bad = Glow("#c23a2a", 0.5), Form = Glow("#2b1a44", 0.85);
    private static readonly Geometry StunStar = SignArt.Star(5, 10, 4.4);

    private static Brush Glow(string hex, double strength)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        Color With(double a) => Color.FromArgb((byte)(255 * a), c.R, c.G, c.B);
        var brush = new RadialGradientBrush(new GradientStopCollection { new(With(strength), 0.35), new(With(strength * 0.55), 0.7), new(With(0), 1) });
        brush.Freeze();
        return brush;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double s = _signs.Ms / 1000;

        if (!_front)
        {
            double breath = 1 + 0.05 * Math.Sin(s * 2.4);
            double tall = _signs.IsSmall ? 0.6 : 1;
            var middle = new Point(w / 2, h * (1 - 0.44 * tall));
            void Aura(Brush brush, double size) => dc.DrawEllipse(brush, null, middle, w * 0.62 * size * breath, h * 0.56 * tall * size * breath);
            if (_signs.Look.HasForm) Aura(Form, 1.12);
            if (_signs.Look.HasGoodAura) Aura(Good, 1);
            if (_signs.Look.HasBadAura) Aura(Bad, 1);
        }

        foreach (var (ring, orbit) in _signs.Rings)
        {
            var places = orbit.Places();
            if (places.Count == 0) continue;
            var (cx, cy, rx, ry) = ring switch
            {
                SignRing.Head => (w / 2, h * (_signs.IsSmall ? 0.42 : 0.015), w * 0.42, h * 0.045),
                SignRing.Feet => (w / 2, h * 0.865, w * 0.60, h * 0.075),
                _ => (w / 2, h * (_signs.IsSmall ? 0.72 : 0.60), w * 0.52, h * 0.05),
            };
            double size = Size(h, orbit.Count, rx);
            foreach (var p in places)
            {
                double near = Math.Sin(p.Angle);
                if (near >= 0 != _front) continue;
                var at = new Point(cx + rx * Math.Cos(p.Angle), cy + ry * near);
                double r = size / 2 * (0.9 + 0.1 * near) * Pop(p.Coming) * (1 + 0.9 * p.Going);
                if (r <= 0.5) continue;
                double bob = Math.Sin(s * 1.8 + p.Angle * 2) * h * 0.006;
                dc.PushOpacity((1 - p.Going) * (near < 0 ? 0.86 : 1));
                if (NewLook.On) DuelLook.ArenaSign(new LookBoard(dc, this) { Moves = true }, p.Sign, at.X, at.Y + bob, r);
                else dc.DrawImage(SignArt.Picture(p.Sign), new Rect(at.X - r, at.Y - r + bob, 2 * r, 2 * r));
                dc.Pop();
                if (p.Going > 0) Burst(dc, at, size * (0.4 + 0.7 * p.Going), 1 - p.Going);
            }
        }

        if (_signs.Look.IsStunned)
            for (int i = 0; i < 4; i++)
            {
                double a = s * 3.2 + i * Math.PI / 2, near = Math.Sin(a);
                if (near >= 0 != _front) continue;
                double k = Math.Clamp(h / 220, 0.6, 1.5) * (0.85 + 0.15 * near);
                dc.PushTransform(new TranslateTransform(w / 2 + w * 0.30 * Math.Cos(a), h * (_signs.IsSmall ? 0.50 : 0.20) + h * 0.035 * near));
                dc.PushTransform(new ScaleTransform(k, k));
                if (NewLook.On) DuelLook.Sign(new LookBoard(dc, this), "critical", 0, 0, 13);
                else dc.DrawGeometry(Theme.Brush("#ffd24a"), DoodlePart.RoundPen(DoodlePart.Ink, 2), StunStar);
                dc.Pop();
                dc.Pop();
            }
    }

    /// <summary>How large the signs of a ring are, with the empty edge of their pictures: large enough to tell them apart, smaller when there are many.</summary>
    internal static double Size(double figureHeight, int count, double rx)
    {
        double size = Math.Clamp(figureHeight * 0.30, 38, 76);
        double room = 2 * Math.PI * rx * 0.8 / Math.Max(1, count);     // the ring is seen from the side, so they may lie over each other a little
        return Math.Clamp(room, size * 0.62, size);
    }

    private static double Pop(double t) => t >= 1 ? 1 : 1 + 2.2 * Math.Pow(t - 1, 3) + 1.2 * Math.Pow(t - 1, 2);

    private static void Burst(DrawingContext dc, Point at, double r, double opacity)
    {
        dc.PushOpacity(opacity);
        var pen = DoodlePart.RoundPen("#ffd24a", 2.6);
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4 + 0.3;
            dc.DrawLine(pen, new Point(at.X + r * 0.7 * Math.Cos(a), at.Y + r * 0.7 * Math.Sin(a)), new Point(at.X + r * Math.Cos(a), at.Y + r * Math.Sin(a)));
        }
        dc.Pop();
    }
}
