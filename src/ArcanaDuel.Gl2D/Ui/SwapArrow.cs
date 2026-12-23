using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using System;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Pet places (item 8a, user 2026-12-07), the Gl2D twin of the WPF <c>SwapArrow</c>: the button pinned on the lower left corner of a wizard and pet pair of
/// plates that swaps which of the two lies in front. A curved arrow with a head at each end in a red disc with the gold rim of the game's buttons
/// (<see cref="Sketch.Board"/>). It changes only what this screen shows, never the duel.</summary>
public sealed class SwapArrow : Element
{
    // The arrow in a 24 by 24 box: one arc over the top, a head pointing down at each end (the same paths as the WPF one).
    private static readonly Geometry Shape = Geometry.Parse("M 4.5,15 A 7.5,7.5 0 0 1 19.5,15");
    private static readonly Geometry Heads = Geometry.Parse("M 1,13.5 L 8,13.5 L 4.5,19.5 Z M 16,13.5 L 23,13.5 L 19.5,19.5 Z");
    private static readonly Pen InkLine = new(Sketch.PenBrush, 5, LineCap.Round, LineJoin.Round);
    private static readonly Pen InkEdge = new(Sketch.PenBrush, 2.4, LineCap.Round, LineJoin.Round);
    private static readonly Brush Shadow = ChromeKit.Clear("#000000", 0.35);

    public event Action? Swapped;

    public SwapArrow()
    {
        IsHitTestVisible = true;
        ToolTip = "Swap the plates: show the other one in front.";
    }

    /// <summary>As a click.</summary>
    public void Tap() => Swapped?.Invoke();

    protected override Size MeasureOverride(Size available) => new(double.IsNaN(Width) ? 24 : Width, double.IsNaN(Height) ? 24 : Height);

    public override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(RenderBounds.Width, RenderBounds.Height);
        if (size <= 0) return;
        if (NewLook.On)
        {
            DuelLook.Swap(new LookBoard(dc, RenderBounds), RenderBounds.Width / 2, RenderBounds.Height / 2, size / 2, IsMouseOver);
            return;
        }
        var (wood, rim, _) = Sketch.Board(bright: true, over: IsMouseOver);
        var arrow = GlTheme.Brush(IsMouseOver ? Sketch.RimOver : Sketch.Heading);
        double r = size / 2;
        var c = new Point(RenderBounds.X + RenderBounds.Width / 2, RenderBounds.Y + RenderBounds.Height / 2);
        dc.DrawEllipse(Shadow, null, new Point(c.X + r * 0.06, c.Y + r * 0.1), r, r);
        dc.DrawEllipse(Sketch.PenBrush, null, c, r * 0.97, r * 0.97);                                       // the dark line outside
        dc.DrawEllipse(rim, null, c, r * 0.88, r * 0.88);                                                    // the gold rim
        dc.DrawEllipse(wood, null, c, r * 0.72, r * 0.72);                                                   // the red
        dc.DrawEllipse(null, new Pen(Sketch.PenBrush, r * 0.06, LineCap.Flat, LineJoin.Round), c, r * 0.72, r * 0.72);   // a thin dark line inside the rim
        // The arrow in the yellow of the boards' words, two thirds of the disc, with a dark edge so it reads on the red.
        double k = size * 0.62 / 24;
        dc.PushTransform(Matrix2D.Multiply(Matrix2D.Scale((float)k, (float)k), Matrix2D.Translate((float)(c.X - 12 * k), (float)(c.Y - 13.5 * k))));
        dc.DrawGeometry(null, InkLine, Shape);
        dc.DrawGeometry(Sketch.PenBrush, InkEdge, Heads);
        dc.DrawGeometry(null, new Pen(arrow, 2.6, LineCap.Round, LineJoin.Round), Shape);
        dc.DrawGeometry(arrow, null, Heads);
        dc.Pop();
    }

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != ArcanaDuel.Render.Windowing.MouseButton.Left) return;
        e.Handled = true;
        Swapped?.Invoke();
    }
}
