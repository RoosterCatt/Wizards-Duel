using System;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// One child drawn at a scale that is decided by its size and the room it is given: the stand-in for the two WPF tools the start screen leans on, a <c>Viewbox</c> with
/// <c>StretchDirection.DownOnly</c> (a short window shrinks a column) and a <c>LayoutTransform</c> (the control strip grows on a wide window). The toolkit's own
/// <see cref="Viewbox"/> also stretches up and, like every <see cref="Element.RenderTransform"/>, leaves the mouse where the unscaled child stood. This one maps the mouse
/// back (<see cref="HitTest"/>), so a scaled column can still be clicked. The child is laid out at its own size and centred across the room.
/// </summary>
internal sealed class ScaleBox : Element
{
    private readonly Func<Size, Size, double> factor;
    private Element? child;
    private Size natural;
    private double k = 1;

    /// <param name="factor">The scale for a child of the first size given the room of the second.</param>
    public ScaleBox(Func<Size, Size, double> factor) => this.factor = factor ?? throw new ArgumentNullException(nameof(factor));

    /// <summary>Shrinks to the height it is given, never grows (a Viewbox that is DownOnly).</summary>
    public static ScaleBox DownOnly() => new((nat, room) => nat.Height > 0 && room.Height < nat.Height && !double.IsInfinity(room.Height) ? Math.Max(0.1, room.Height / nat.Height) : 1);

    public Element? Child
    {
        get => child;
        set { if (ReferenceEquals(child, value)) return; ClearChildren(); child = value; if (value is not null) AddChild(value); }
    }

    /// <summary>The scale in force at the last arrangement.</summary>
    public double Scale => k;

    protected override Size MeasureOverride(Size available)
    {
        if (child is null) return Size.Empty;
        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        natural = child.DesiredSize;
        k = factor(natural, available);
        return new Size(natural.Width * k, natural.Height * k);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (child is null) return finalSize;
        k = factor(natural, finalSize);
        child.RenderTransform = Math.Abs(k - 1) < 1e-9 ? null : Matrix2D.Scale((float)k, (float)k);
        double x = RenderBounds.X + Math.Max(0, (finalSize.Width - natural.Width * k) / 2);
        child.Arrange(new Rect(x, RenderBounds.Y, natural.Width, natural.Height));
        return finalSize;
    }

    /// <summary>Where a rectangle of the child (as it was laid out) is on the screen.</summary>
    public Rect ToScreen(Rect inChild)
    {
        if (child is null) return inChild;
        double ox = child.RenderBounds.X, oy = child.RenderBounds.Y;
        return new Rect(ox + (inChild.X - ox) * k, oy + (inChild.Y - oy) * k, inChild.Width * k, inChild.Height * k);
    }

    public override Element? HitTest(Point p)
    {
        if (Visibility != Visibility.Visible || !IsHitTestVisible) return null;
        if (child is not null)
        {
            double ox = child.RenderBounds.X, oy = child.RenderBounds.Y;
            if (child.HitTest(new Point(ox + (p.X - ox) / k, oy + (p.Y - oy) / k)) is { } hit) return hit;
        }
        return null;
    }
}
