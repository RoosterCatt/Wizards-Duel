using ArcanaDuel.App.Logic;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A frame round one child, as WPF's <c>Border</c>: a <see cref="Background"/> fill, a <see cref="BorderBrush"/> edge of
/// <see cref="BorderThickness"/>, rounded by <see cref="CornerRadius"/>, with inner <see cref="Padding"/>. Drawn through the
/// <see cref="DrawingContext"/>, so it mirrors the look of the WPF screens' parchment boxes.
/// </summary>
public class Border : Element
{
    private Element? child;

    /// <summary>The single child, or null. As WPF <c>Border.Child</c>.</summary>
    public Element? Child
    {
        get => child;
        set
        {
            if (ReferenceEquals(child, value)) return;
            ClearChildren();
            child = value;
            if (value is not null) AddChild(value);
        }
    }

    public Brush? Background { get; set; }
    public Brush? BorderBrush { get; set; }
    public Thickness BorderThickness { get; set; }
    public CornerRadius CornerRadius { get; set; }
    public Thickness Padding { get; set; }

    /// <summary>New look: the colour is used as it is, and words on it are light when it is dark.</summary>
    internal bool Exact { get; set; }

    /// <summary>New look: the box lies on top of the page and has a shadow.</summary>
    protected virtual bool Lifted => false;

    /// <summary>A dark box of the old look as a sheet of paper. False = it is no sheet, it is drawn as ever.</summary>
    private bool DrawSheet(DrawingContext dc)
    {
        var b = RenderBounds;
        if (b.Width <= 4 || b.Height <= 4) return false;
        if (Child is SchoolMarkGlyph && CornerRadius.TopLeft >= b.Width * .4) return true;      // the medal is all of it
        bool light = ReferenceEquals(Background, Sketch.Sheet);
        if (!light && Background is not SolidColorBrush { Color.A: >= 16 }) return false;
        var (kind, colour) = light ? (BoxKind.Sheet, PageLook.Pale) : Exact ? (BoxKind.Sheet, Ground.Hex(((SolidColorBrush)Background!).Color)) : PageLook.Box(Ground.Hex(((SolidColorBrush)Background!).Color), Ground.IsPaper(Parent));
        if (kind != BoxKind.Sheet) return false;
        string? edge = BorderThickness.Left > 0 && BorderBrush is SolidColorBrush { Color.A: > 60 } line ? PageLook.Edge(Ground.Hex(line.Color)) : null;
        PageLook.Sheet(new LookBoard(dc, b), b.Width, b.Height, colour, edge, CornerRadius.TopLeft, Lifted);
        return true;
    }

    private Thickness Inset => new(
        BorderThickness.Left + Padding.Left, BorderThickness.Top + Padding.Top,
        BorderThickness.Right + Padding.Right, BorderThickness.Bottom + Padding.Bottom);

    protected override Size MeasureOverride(Size available)
    {
        var inset = Inset;
        var inner = new Size(Math.Max(0, available.Width - inset.Horizontal), Math.Max(0, available.Height - inset.Vertical));
        double cw = 0, ch = 0;
        if (child is not null)
        {
            child.Measure(inner);
            cw = child.DesiredSize.Width;
            ch = child.DesiredSize.Height;
        }
        return new Size(cw + inset.Horizontal, ch + inset.Vertical);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        child?.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, finalSize.Width, finalSize.Height).Deflate(Inset));
        return finalSize;
    }

    public override void OnRender(DrawingContext dc)
    {
        if (NewLook.On && DrawSheet(dc)) return;
        double radius = CornerRadius.Max;
        if (Background is not null)
            dc.DrawRoundedRectangle(Background, null, RenderBounds, radius, radius);
        double t = BorderThickness.Left;
        if (BorderBrush is not null && t > 0)
        {
            // WPF borders draw inside the bounds: a stroke on the rectangle inset by half the thickness.
            var inner = RenderBounds.Deflate(new Thickness(t / 2));
            dc.DrawRoundedRectangle(null, new Pen(BorderBrush, t), inner, Math.Max(0, radius - t / 2), Math.Max(0, radius - t / 2));
        }
    }

    protected override bool HitSelf(Point p) => (Background is not null || BorderBrush is not null) && RenderBounds.Contains(p);
}
