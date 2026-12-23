using ArcanaDuel.App.Logic;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Media;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The big "Your turn" over the top of the duel, ending a little left of the middle so it never covers the wizard who stands at the top, and beside it the time that is left to choose on a round dial: the number in the middle and a ring that runs
/// out with it, red in the last ten seconds (user, 2026-12-05: the timer and "your turn" have to stand out). Drawn by us with our own letters; it takes no clicks.
/// </summary>
internal sealed class TurnClock : FrameworkElement
{
    private const double Radius = 30, WordsHigh = 32, Gap = 14;

    /// <summary>From this many seconds on the dial is red, and the clock beeps each second: from 10, as on the user's recording of
    /// Wizard101's timer (2026-12-05: the number turns red at 10 and beeps on each second down to 1).</summary>
    public const int HurryFrom = 10;
    private Lettering? _words, _number;
    private int _total;

    public TurnClock()
    {
        IsHitTestVisible = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Top;
    }

    /// <summary>What it says now, "" when nothing.</summary>
    internal string Words { get; private set; } = "";

    /// <summary>The whole seconds on the dial, 0 when there is no dial.</summary>
    internal int SecondsLeft { get; private set; }

    /// <param name="words">"" for no words.</param>
    /// <param name="left">Whole seconds left.</param>
    /// <param name="total">The seconds a turn has, 0 for no dial.</param>
    public void Show(string words, int left, int total)
    {
        if (words == Words && left == SecondsLeft && total == _total) return;
        if (words != Words) _words = words.Length > 0 ? new Lettering(words, WordsSize, 1.3) : null;
        if (left != SecondsLeft || _number is null) _number = new Lettering(left.ToString(System.Globalization.CultureInfo.InvariantCulture), 23, 1.25);
        (Words, SecondsLeft, _total) = (words, left, total);
        Visibility = words.Length > 0 || total > 0 ? Visibility.Visible : Visibility.Collapsed;
        InvalidateMeasure();
        InvalidateVisual();
    }

    private bool HasDial => _total > 0;

    /// <summary>The dial above the words, both in the middle, for a corner of the screen (the boss fight, user 2026-12-06: above the health
    /// ball, where the ring leaves room). Otherwise the dial beside the words.</summary>
    public bool Stacked
    {
        get => _stacked;
        set
        {
            if (value == _stacked) return;
            _stacked = value;
            _words = Words.Length > 0 ? new Lettering(Words, WordsSize, 1.3) : null;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }
    private bool _stacked;

    /// <summary>Smaller words when stacked, so they fit the corner at 1280.</summary>
    private double WordsSize => _stacked ? 22 : WordsHigh;

    private double StackWidth => Math.Max(HasDial ? 2 * Radius + 8 : 0, _words is { } w ? w.Width + 10 : 0);
    private double StackHeight => (HasDial ? 2 * Radius + 8 : 0) + (_words is not null ? WordsSize + 10 : 0) + 4;

    /// <summary>How much larger than drawn for: it grows with the window.</summary>
    public double Scale
    {
        get => _scale;
        set { if (value == _scale) return; _scale = value; InvalidateMeasure(); InvalidateVisual(); }
    }
    private double _scale = 1;

    private double ContentWidth => (HasDial ? 2 * Radius + 8 : 0) + (_words is { } w ? w.Width + (HasDial ? Gap : 0) + 10 : 0) + 8;

    protected override Size MeasureOverride(Size available) =>
        _stacked ? new Size(StackWidth * _scale, StackHeight * _scale) : new Size(0, (2 * Radius + 10) * _scale);

    protected override void OnRender(DrawingContext dc)
    {
        double k = _scale;
        if (_stacked)
        {
            dc.PushTransform(new ScaleTransform(k, k));
            if (HasDial) Dial(dc, new Point(StackWidth / 2, Radius + 4));
            if (_words is { } sw) DrawWords(dc, sw, (StackWidth - sw.Width) / 2, HasDial ? 2 * Radius + 10 : 4);
            dc.Pop();
            return;
        }
        double from = Math.Max(0, ActualWidth / 2 - 46 * k - ContentWidth * k);
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, from, 0));
        double middle = Radius + 4, x = 4;
        if (HasDial)
        {
            Dial(dc, new Point(x + Radius + 2, middle));
            x += 2 * Radius + 8 + Gap;
        }
        if (_words is { } w) DrawWords(dc, w, x, middle - WordsHigh / 2);
        dc.Pop();
    }

    private void Dial(DrawingContext dc, Point c)
    {
        bool hurry = SecondsLeft <= HurryFrom;
        if (NewLook.On)
        {
            DuelLook.Clock(new LookBoard(dc, this), c.X, c.Y, Radius * .92, SecondsLeft, (double)SecondsLeft / _total, hurry);
            return;
        }
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)), null, new Point(c.X + 2.5, c.Y + 3.5), Radius, Radius);
        dc.DrawEllipse(Theme.Brush(Sketch.Edge), new Pen(Theme.Brush(Sketch.Pen), 2), c, Radius, Radius);
        dc.DrawEllipse(Sketch.Wood, new Pen(Theme.Brush(Sketch.Rim), 3), c, Radius - 3, Radius - 3);
        double ring = Radius - 8, part = Math.Clamp((double)SecondsLeft / _total, 0, 1);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), 4.5), c, ring, ring);
        if (part > 0) dc.DrawGeometry(null, new Pen(Theme.Brush(hurry ? "#ff6a4a" : Sketch.Heading), 4.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Arc(c, ring, part));
        var n = _number!;
        n.Draw(dc, c.X - n.Width / 2, c.Y - n.Height / 2, Theme.Brush(hurry ? "#ffb09a" : Sketch.Letters), new Pen(Theme.Brush(Sketch.LetterEdge), 3) { LineJoin = PenLineJoin.Round });
        n.Draw(dc, c.X - n.Width / 2, c.Y - n.Height / 2, Theme.Brush(hurry ? "#ffb09a" : Sketch.Letters));
    }

    private void DrawWords(DrawingContext dc, Lettering w, double x, double y)
    {
        if (NewLook.On)
        {
            new LookBoard(dc, this).Words(Words, x, y, WordsSize, Inked.Title, 0);
            return;
        }
        var shadow = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0));
        w.Draw(dc, x + 3, y + 4, shadow);
        var gold = new LinearGradientBrush(new GradientStopCollection
            { new(C("#fffbb0"), 0), new(C("#ffee00"), 0.45), new(C("#e0b400"), 1) }, 90);
        w.Draw(dc, x, y, gold, new Pen(Theme.Brush(Sketch.LetterEdge), 4) { LineJoin = PenLineJoin.Round });
        w.Draw(dc, x, y, gold);
    }

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    /// <summary>The part of a ring that is left, from the top round to the right.</summary>
    private static Geometry Arc(Point c, double r, double part)
    {
        if (part >= 0.999) return new EllipseGeometry(c, r, r);
        double a = part * 2 * Math.PI;
        var end = new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a));
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(new Point(c.X, c.Y - r), false, false);
            s.ArcTo(end, new Size(r, r), 0, part > 0.5, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        return g;
    }
}
