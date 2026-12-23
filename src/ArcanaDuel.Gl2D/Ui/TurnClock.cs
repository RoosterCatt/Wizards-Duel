using ArcanaDuel.App.Logic;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The big "Your turn" over the top of the duel, the Gl2D twin of the WPF <c>TurnClock</c>: it ends a little left of the middle so it never covers the wizard who stands at
/// the top, and beside it the time that is left to choose on a round dial: the number in the middle and a ring that runs out with it, red in the last ten seconds.
/// Drawn with our own letters; it takes no clicks. The gold of the words is laid in bands (the toolkit has no gradient pen).
/// </summary>
public sealed class TurnClock : Element
{
    private const double Radius = 30, WordsHigh = 32, Gap = 14;

    /// <summary>From this many seconds on the dial is red, and the clock beeps each second.</summary>
    public const int HurryFrom = 10;

    private string words = "";
    private int total, secondsLeft;
    private bool stacked;
    private double scale = 1;

    public TurnClock()
    {
        IsHitTestVisible = false;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Top;
    }

    /// <summary>What it says now, "" when nothing.</summary>
    public string Words => words;

    /// <summary>The whole seconds on the dial, 0 when there is no dial.</summary>
    public int SecondsLeft => secondsLeft;

    /// <param name="words">"" for no words.</param>
    /// <param name="left">Whole seconds left.</param>
    /// <param name="total">The seconds a turn has, 0 for no dial.</param>
    public void Show(string words, int left, int total)
    {
        this.words = words ?? "";
        secondsLeft = left;
        this.total = total;
        Visibility = this.words.Length > 0 || total > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool HasDial => total > 0;

    /// <summary>The dial above the words, both in the middle, for a corner of the screen. Otherwise the dial beside the words.</summary>
    public bool Stacked { get => stacked; set => stacked = value; }

    /// <summary>Smaller words when stacked, so they fit the corner at 1280.</summary>
    private double WordsSize => stacked ? 22 : WordsHigh;

    private Lettering? Said => words.Length > 0 ? Lettering.Of(words, WordsSize, 1.3) : null;

    private double StackWidth => Math.Max(HasDial ? 2 * Radius + 8 : 0, Said is { } w ? w.Width + 10 : 0);
    private double StackHeight => (HasDial ? 2 * Radius + 8 : 0) + (Said is not null ? WordsSize + 10 : 0) + 4;

    /// <summary>How much larger than drawn for: it grows with the window.</summary>
    public double Scale { get => scale; set => scale = value; }

    private double ContentWidth => (HasDial ? 2 * Radius + 8 : 0) + (Said is { } w ? w.Width + (HasDial ? Gap : 0) + 10 : 0) + 8;

    protected override Size MeasureOverride(Size available) =>
        stacked ? new Size(StackWidth * scale, StackHeight * scale) : new Size(0, (2 * Radius + 10) * scale);

    public override void OnRender(DrawingContext dc)
    {
        var b = RenderBounds;
        double k = scale;
        var said = Said;
        if (stacked)
        {
            dc.PushTransform(Matrix2D.Multiply(Matrix2D.Scale((float)k, (float)k), Matrix2D.Translate((float)b.X, (float)b.Y)));
            if (HasDial) Dial(dc, new Point(StackWidth / 2, Radius + 4));
            if (said is not null) DrawWords(dc, said, (StackWidth - said.Width) / 2, HasDial ? 2 * Radius + 10 : 4);
            dc.Pop();
            return;
        }
        double from = Math.Max(0, b.Width / 2 - 46 * k - ContentWidth * k);
        dc.PushTransform(new Matrix2D((float)k, 0, 0, (float)k, (float)(b.X + from), (float)b.Y));
        double middle = Radius + 4, x = 4;
        if (HasDial)
        {
            Dial(dc, new Point(x + Radius + 2, middle));
            x += 2 * Radius + 8 + Gap;
        }
        if (said is not null) DrawWords(dc, said, x, middle - WordsHigh / 2);
        dc.Pop();
    }

    private void Dial(DrawingContext dc, Point c)
    {
        bool hurry = secondsLeft <= HurryFrom;
        if (NewLook.On)
        {
            DuelLook.Clock(new LookBoard(dc), c.X, c.Y, Radius * .92, secondsLeft, (double)secondsLeft / Math.Max(1, total), hurry);
            return;
        }
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)), null, new Point(c.X + 2.5, c.Y + 3.5), Radius, Radius);
        ChromeKit.Disc(dc, GlTheme.Brush(ChromeKit.Edge), new Pen(GlTheme.Brush(ChromeKit.Pen), 2), c, Radius, Radius);
        ChromeKit.Disc(dc, Wood, new Pen(GlTheme.Brush(ChromeKit.Rim), 3), c, Radius - 3, Radius - 3);
        double ring = Radius - 8, part = Math.Clamp((double)secondsLeft / Math.Max(1, total), 0, 1);
        ChromeKit.Ring(dc, new Pen(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)), 4.5), c, ring, ring);
        if (part > 0)
        {
            dc.PushTransform(Matrix2D.Translate((float)c.X, (float)c.Y));
            dc.DrawGeometry(null, new Pen(GlTheme.Brush(hurry ? "#ff6a4a" : ChromeKit.Heading), 4.5, LineCap.Round, LineJoin.Miter), Arc(ring, part));
            dc.Pop();
        }
        var n = Lettering.Of(secondsLeft.ToString(System.Globalization.CultureInfo.InvariantCulture), 23, 1.25);
        n.Draw(dc, c.X - n.Width / 2, c.Y - n.Height / 2, GlTheme.Brush(hurry ? "#ffb09a" : ChromeKit.Letters), GlTheme.Brush(ChromeKit.LetterEdge), 3);
    }

    private static readonly LinearGradientBrush Wood = ChromeKit.Across("#7d1a2c", "#a3253b", "#7a1829", new Point(0, 0.1), new Point(1, 0.9), 0.45);
    private static readonly LinearGradientBrush Gold = Fill();

    private static LinearGradientBrush Fill()
    {
        var g = ChromeKit.Down("#fffbb0", "#e0b400");
        g.GradientStops.Insert(1, new GradientStop(Color.Parse("#ffee00"), 0.45));
        return g;
    }

    private void DrawWords(DrawingContext dc, Lettering w, double x, double y)
    {
        if (NewLook.On)
        {
            new LookBoard(dc).Words(Words, x, y, w.Height, Inked.Title, 0);
            return;
        }
        w.Draw(dc, x + 3, y + 4, new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)));
        w.Draw(dc, x, y, Gold, GlTheme.Brush(ChromeKit.LetterEdge), 4);
    }

    private static readonly Dictionary<(double, double), Geometry> Arcs = new();

    /// <summary>The part of a ring that is left, from the top round to the right, round the point 0, 0 (kept).</summary>
    private static Geometry Arc(double r, double part)
    {
        lock (Arcs)
        {
            if (Arcs.TryGetValue((r, part), out var kept)) return kept;
            var g = new PathGeometry();
            if (part >= 0.999) g.MoveTo(0, -r).ArcTo(r, r, 0, false, true, 0, r).ArcTo(r, r, 0, false, true, 0, -r).Close();
            else
            {
                double a = part * 2 * Math.PI;
                g.MoveTo(0, -r).ArcTo(r, r, 0, part > 0.5, true, r * Math.Sin(a), -r * Math.Cos(a));
            }
            return Arcs[(r, part)] = new Geometry(g);
        }
    }
}
