using System;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Fast PvP's damage growing at a new round (user, 2026-12-05 night: "something to visualize the damage boosting when it happens"):
/// big gold words "Damage +30%" over the middle of the circle, with "Fast PvP" under them. They pop up, stand a moment and fade, about
/// 1.6 seconds, without taking clicks or holding up the duel. Drawn by us with our own letters. The Gl2D twin of the WPF <c>FastSurge</c>: the same
/// keyframes (fade in to 10%, stand to 65%, fade out; the pop from 0.55 to 1.12 with a back ease, to 1.0 at 24%, to 1.06), driven by the host's frame clock
/// (<see cref="UiHost.Tick"/>), so a test or a film steps it by hand.</summary>
public sealed class FastSurge : Element
{
    private const double High = 54, SmallHigh = 20, Seconds = 1.6;
    private Lettering? big, small;
    private double grow = 1, scale = 1;
    private DoubleAnimation? pending;
    private object? current;

    public FastSurge()
    {
        IsHitTestVisible = false;
        Opacity = 0;
    }

    /// <summary>What it says now, "" when it never showed.</summary>
    public string Words { get; private set; } = "";

    /// <summary>How much larger than drawn for: it grows with the window.</summary>
    public double Scale
    {
        get => scale;
        set => scale = value;
    }

    /// <summary>How far the pop has grown it now (1 at rest); for tests.</summary>
    internal double Growth => grow;

    /// <summary>Shows "Damage +<paramref name="percent"/>%".</summary>
    public void Show(int percent)
    {
        Words = $"Damage +{percent}%";
        big = Lettering.Of(Words, High, 1.35);
        small = Lettering.Of("Fast PvP", SmallHigh, 1.2);

        var token = new object();
        current = token;
        Apply(0);
        pending = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(Seconds), u => { if (ReferenceEquals(current, token)) Apply(u); });
        Start();
    }

    /// <summary>Stands still at its fullest, for a picture.</summary>
    internal void Hold()
    {
        current = null;
        pending = null;
        grow = 1;
        Opacity = 1;
    }

    /// <summary>The fade and the pop at <paramref name="u"/> (0 to 1 of the 1.6 seconds): (opacity, growth).</summary>
    internal static (double Opacity, double Growth) At(double u)
    {
        u = Math.Clamp(u, 0, 1);
        double opacity = u <= 0.1 ? u / 0.1 : u <= 0.65 ? 1 : 1 - (u - 0.65) / 0.35;
        double growth = u <= 0.14 ? Lerp(0.55, 1.12, BackOut(u / 0.14, 0.4))
            : u <= 0.24 ? Lerp(1.12, 1.0, (u - 0.14) / 0.10)
            : Lerp(1.0, 1.06, (u - 0.24) / 0.76);
        return (opacity, growth);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    /// <summary>WPF <c>BackEase</c>, EaseOut: runs past 1 and settles.</summary>
    private static double BackOut(double t, double amplitude)
    {
        double s = 1 - t;
        return 1 - (s * s * s - amplitude * s * Math.Sin(Math.PI * s));
    }

    private void Apply(double u) => (Opacity, grow) = At(u);

    private void Start()
    {
        if (pending is not { } animation || OwnerHost is not { } host) return;      // not on a screen yet: it starts at its first draw
        host.Run(animation);
        pending = null;
    }

    protected override Size MeasureOverride(Size available) => Size.Empty;

    public override bool Moves => true;

    public override void OnRender(DrawingContext dc)
    {
        Start();
        if (big is not { } b || small is not { } s) return;
        double k = scale * grow, cx = RenderBounds.X + RenderBounds.Width / 2, cy = RenderBounds.Y + RenderBounds.Height * 0.42;
        dc.PushTransform(new Matrix2D((float)k, 0, 0, (float)k, (float)cx, (float)cy));
        if (ArcanaDuel.Art.NewLook.On)
        {
            ArcanaDuel.App.Logic.SpellLook.Surge(new LookBoard(dc), Words, High, SmallHigh);
            dc.Pop();
            return;
        }
        // A soft dark glow behind, so the gold stands out on any floor.
        var glow = new RadialGradientBrush();
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(150, 20, 6, 2), 0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, 20, 6, 2), 1));
        dc.DrawEllipse(glow, null, new Point(0, 4), b.Width * 0.68, High * 1.25);
        var edge = GlTheme.Brush(ChromeKit.LetterEdge);
        b.Draw(dc, -b.Width / 2, -b.Height / 2, ChromeKit.Down("#fff09a", "#f0a822"), edge, 5);
        s.Draw(dc, -s.Width / 2, b.Height / 2 + 6, GlTheme.Brush(ChromeKit.Letters), edge, 3);
        dc.Pop();
    }
}
