using System;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// One child shown larger or smaller than it is laid out: the WPF <c>LayoutTransform</c> of a <c>ScaleTransform</c> (and the DownOnly <c>Viewbox</c>) for the duel's leaf parts. The child is measured
/// at its natural size and the box takes its scaled size; the scale is a <see cref="Element.RenderTransform"/> on the child, and
/// <see cref="HitTest"/> undoes it, so the mouse finds what is drawn (the toolkit's own <see cref="Viewbox"/> draws scaled but hit-tests unscaled).
/// <para>Put the margin on the box, not on the child: the scale turns about the child's own top left corner.</para>
/// </summary>
internal sealed class PartScale : Element
{
    private readonly Element child;
    private Size natural;
    private double k = 1;

    /// <param name="rule">The scale for (the room offered, the natural size); default <see cref="FitDown"/>.</param>
    public PartScale(Element child, Func<Size, Size, double>? rule = null)
    {
        this.child = child ?? throw new ArgumentNullException(nameof(child));
        Rule = rule ?? FitDown;
        AddChild(child);
    }

    public Func<Size, Size, double> Rule { get; set; }

    /// <summary>Draw the scaled child in the middle of the room the box is given (0.8.4.2, C7: an event page is stretched over the room and its board centred in it); off, it sits at the top left.</summary>
    public bool Centre { get; set; }

    /// <summary>The scale in force after the last measure/arrange.</summary>
    public double Factor => k;

    /// <summary>A mouse place of the screen as a place where the element was laid out, through everything that draws it larger or smaller.</summary>
    public static Point Local(Element part, Point screen)
    {
        if (part.Parent is not { } up) return screen;
        var at = Local(up, screen);
        double by = up is PartScale scale ? scale.k : up is ScaleBox box ? box.Scale : 1;
        var from = part.RenderBounds;
        return by == 1 || by <= 0 ? at : new Point(from.X + (at.X - from.X) / by, from.Y + (at.Y - from.Y) / by);
    }

    /// <summary>Never larger than natural, as small as it takes to fit the room (a <c>Viewbox</c> with <c>StretchDirection.DownOnly</c>).</summary>
    public static double FitDown(Size room, Size natural) => Math.Min(1, Math.Min(Ratio(room.Width, natural.Width), Ratio(room.Height, natural.Height)));

    /// <summary>Always <paramref name="scale"/>.</summary>
    public static Func<Size, Size, double> Fixed(double scale) => (_, _) => scale;

    private static double Ratio(double room, double size) => size <= 0 || double.IsInfinity(room) ? double.PositiveInfinity : room / size;

    private static double Clean(double scale) => double.IsNaN(scale) || double.IsInfinity(scale) ? 1 : Math.Max(0.01, scale);

    protected override Size MeasureOverride(Size available)
    {
        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        natural = child.DesiredSize;
        k = Clean(Rule(available, natural));
        return new Size(natural.Width * k, natural.Height * k);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        k = Clean(Rule(finalSize, natural));
        child.RenderTransform = k == 1 ? null : Matrix2D.Scale((float)k, (float)k);
        double dx = Centre ? Math.Max(0, (finalSize.Width - natural.Width * k) / 2) : 0, dy = Centre ? Math.Max(0, (finalSize.Height - natural.Height * k) / 2) : 0;
        child.Arrange(new Rect(RenderBounds.X + dx, RenderBounds.Y + dy, natural.Width, natural.Height));
        return finalSize;
    }

    public override Element? HitTest(Point p)
    {
        if (Visibility != Visibility.Visible || !IsHitTestVisible) return null;
        double ox = child.RenderBounds.X, oy = child.RenderBounds.Y;
        return child.HitTest(k == 1 ? p : new Point(ox + (p.X - ox) / k, oy + (p.Y - oy) / k));
    }
}
