using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace ArcanaDuel.App.Ui;

/// <summary>Fast PvP's damage growing at a new round (user, 2026-12-05 night: "something to visualize the damage boosting when it happens"):
/// big gold words "Damage +30%" over the middle of the circle, with "Fast PvP" under them. They pop up, stand a moment and fade, about
/// 1.6 seconds, without taking clicks or holding up the duel. Drawn by us with our own letters.</summary>
internal sealed class FastSurge : FrameworkElement
{
    private const double High = 54, SmallHigh = 20;
    private Lettering? _big, _small;
    private readonly ScaleTransform _grow = new(1, 1);

    public FastSurge()
    {
        IsHitTestVisible = false;
        Opacity = 0;
        RenderTransform = _grow;
        RenderTransformOrigin = new Point(0.5, 0.42);
    }

    /// <summary>What it says now, "" when it never showed.</summary>
    internal string Words { get; private set; } = "";

    /// <summary>How much larger than drawn for: it grows with the window.</summary>
    public double Scale
    {
        get => _scale;
        set { if (value == _scale) return; _scale = value; InvalidateVisual(); }
    }
    private double _scale = 1;

    /// <summary>Shows "Damage +<paramref name="percent"/>%".</summary>
    public void Show(int percent)
    {
        Words = $"Damage +{percent}%";
        _big = new Lettering(Words, High, 1.35);
        _small = new Lettering("Fast PvP", SmallHigh, 1.2);
        InvalidateVisual();

        var time = new Duration(TimeSpan.FromMilliseconds(1600));
        var fade = new DoubleAnimationUsingKeyFrames { Duration = time };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.1)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromPercent(0.65)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        var pop = new DoubleAnimationUsingKeyFrames { Duration = time };
        pop.KeyFrames.Add(new LinearDoubleKeyFrame(0.55, KeyTime.FromPercent(0)));
        pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromPercent(0.14), new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut }));
        pop.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromPercent(0.24)));
        pop.KeyFrames.Add(new LinearDoubleKeyFrame(1.06, KeyTime.FromPercent(1)));
        BeginAnimation(OpacityProperty, fade);
        _grow.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        _grow.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
    }

    /// <summary>Stands still at its fullest, for a picture.</summary>
    internal void Hold()
    {
        BeginAnimation(OpacityProperty, null);
        _grow.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _grow.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        Opacity = 1;
    }

    protected override Size MeasureOverride(Size available) => new(0, 0);

    protected override void OnRender(DrawingContext dc)
    {
        if (_big is not { } big || _small is not { } small) return;
        double k = _scale, cx = ActualWidth / 2, cy = ActualHeight * 0.42;
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, cx, cy));
        if (ArcanaDuel.Art.NewLook.On)
        {
            ArcanaDuel.App.Logic.SpellLook.Surge(new LookBoard(dc, this), Words, High, SmallHigh);
            dc.Pop();
            return;
        }
        // A soft dark glow behind, so the gold stands out on any floor.
        dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(150, 20, 6, 2), Color.FromArgb(0, 20, 6, 2)), null, new Point(0, 4), big.Width * 0.68, High * 1.25);
        var gold = new LinearGradientBrush(Color.FromRgb(0xff, 0xf0, 0x9a), Color.FromRgb(0xf0, 0xa8, 0x22), 90);
        big.Draw(dc, -big.Width / 2, -big.Height / 2, gold, new Pen(Theme.Brush(Sketch.LetterEdge), 5) { LineJoin = PenLineJoin.Round });
        small.Draw(dc, -small.Width / 2, big.Height / 2 + 6, Theme.Brush(Sketch.Letters), new Pen(Theme.Brush(Sketch.LetterEdge), 3) { LineJoin = PenLineJoin.Round });
        dc.Pop();
    }
}
