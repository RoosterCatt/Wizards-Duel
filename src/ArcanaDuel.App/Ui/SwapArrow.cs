using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace ArcanaDuel.App.Ui;

/// <summary>Pet places (item 8a, user 2026-12-07): the button pinned on the lower left corner of a wizard and pet pair of plates that swaps which of the two
/// lies in front. A curved arrow with a head at each end in a red disc with the gold rim of the game's buttons (<see cref="Sketch.Board"/>). It changes only
/// what this screen shows, never the duel.</summary>
internal sealed class SwapArrow : FrameworkElement
{
    /// <summary>The arrow in a 24 by 24 box: one arc over the top, a head pointing down at each end.</summary>
    internal static readonly Geometry Shape = Geometry.Parse("M 4.5,15 A 7.5,7.5 0 0 1 19.5,15");
    internal static readonly Geometry Heads = Geometry.Parse("M 1,13.5 L 8,13.5 L 4.5,19.5 Z M 16,13.5 L 23,13.5 L 19.5,19.5 Z");

    public event Action? Swapped;

    public SwapArrow()
    {
        Cursor = Cursors.Hand;
        ToolTip = "Swap the plates: show the other one in front.";
        System.Windows.Automation.AutomationProperties.SetAutomationId(this, "SwapPlates");
        MouseLeftButtonDown += (_, e) => { e.Handled = true; Swapped?.Invoke(); };
        MouseEnter += (_, _) => InvalidateVisual();
        MouseLeave += (_, _) => InvalidateVisual();
    }

    /// <summary>As a click.</summary>
    internal void Tap() => Swapped?.Invoke();

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        var (wood, rim, _) = Sketch.Board(bright: true, over: IsMouseOver);
        var arrow = Theme.Brush(IsMouseOver ? Sketch.RimOver : Sketch.Heading);
        double r = size / 2;
        if (NewLook.On)
        {
            DuelLook.Swap(new LookBoard(dc, this), ActualWidth / 2, ActualHeight / 2, r, IsMouseOver);
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            return;
        }
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(Shadow, null, new Point(c.X + r * 0.06, c.Y + r * 0.1), r, r);
        dc.DrawEllipse(Sketch.PenBrush, null, c, r * 0.97, r * 0.97);                   // the dark line outside
        dc.DrawEllipse(rim, null, c, r * 0.88, r * 0.88);                                // the gold rim
        dc.DrawEllipse(wood, new Pen(Sketch.PenBrush, r * 0.06), c, r * 0.72, r * 0.72); // the red, with a thin dark line inside the rim
        // The arrow in the yellow of the boards' words, two thirds of the disc, with a dark edge so it reads on the red.
        double k = size * 0.62 / 24;
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, c.X - 12 * k, c.Y - 13.5 * k));
        dc.DrawGeometry(null, new Pen(Sketch.PenBrush, 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Shape);
        dc.DrawGeometry(Sketch.PenBrush, new Pen(Sketch.PenBrush, 2.4) { LineJoin = PenLineJoin.Round }, Heads);
        dc.DrawGeometry(null, new Pen(arrow, 2.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Shape);
        dc.DrawGeometry(arrow, null, Heads);
        dc.Pop();
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));            // all of it takes the click
    }

    private static readonly Brush Shadow = Frozen(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)));

    private static Brush Frozen(Brush b) { b.Freeze(); return b; }
}
