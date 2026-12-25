using System;
using System.Collections.Generic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The retained base of the toolkit, shaped like WPF's <c>FrameworkElement</c>: a two-pass layout (<see cref="Measure"/> sets
/// <see cref="DesiredSize"/>, <see cref="Arrange"/> sets <see cref="RenderBounds"/>), the common layout properties (Margin, Width/Height,
/// Min/Max, alignment, Visibility, Opacity, RenderTransform), drawing in <see cref="OnRender"/>, hit testing, and the input virtuals.
/// Subclasses override <see cref="MeasureOverride"/>, <see cref="ArrangeOverride"/> and <see cref="OnRender"/>.
/// <para>Coordinates in <see cref="RenderBounds"/> are absolute (root space): panels arrange their children with absolute rectangles, so
/// hit testing and rendering share one coordinate space. <see cref="RenderTransform"/> and clipping are applied by the <see cref="UiHost"/> walk.</para>
/// </summary>
public class Element
{
    private readonly List<Element> children = new();

    // ---------------------------------------------------------------- layout properties
    public Thickness Margin { get; set; }
    public double Width { get; set; } = double.NaN;
    public double Height { get; set; } = double.NaN;
    public double MinWidth { get; set; }
    public double MaxWidth { get; set; } = double.PositiveInfinity;
    public double MinHeight { get; set; }
    public double MaxHeight { get; set; } = double.PositiveInfinity;
    public HorizontalAlignment HorizontalAlignment { get; set; } = HorizontalAlignment.Stretch;
    public VerticalAlignment VerticalAlignment { get; set; } = VerticalAlignment.Stretch;
    public Visibility Visibility { get; set; } = Visibility.Visible;
    public double Opacity { get; set; } = 1.0;

    /// <summary>An extra transform applied when drawing, relative to the element's top-left (WPF <c>RenderTransform</c> with origin 0,0). Null for none.</summary>
    public Matrix2D? RenderTransform { get; set; }

    /// <summary>The tooltip content (a string shows as parchment text; see <see cref="UiHost"/> timing). Null for none.</summary>
    public object? ToolTip { get; set; }

    /// <summary>When false, this element and its descendants take no mouse input (WPF semantics).</summary>
    public bool IsHitTestVisible { get; set; } = true;

    /// <summary>True while the mouse is over the element (the host maintains it).</summary>
    public bool IsMouseOver { get; internal set; }

    /// <summary>Whether the element can take keyboard focus.</summary>
    public bool Focusable { get; set; }

    /// <summary>True while the element holds keyboard focus (the host maintains it).</summary>
    public bool IsFocused { get; internal set; }

    // ---------------------------------------------------------------- layout outcomes / tree
    public Size DesiredSize { get; private set; }
    public Rect RenderBounds { get; protected set; }
    public Element? Parent { get; private set; }

    internal UiHost? OwnerHost { get; set; }
    internal IReadOnlyList<Element> VisualChildren => children;

    // ---------------------------------------------------------------- child plumbing (for subclasses)
    protected void AddChild(Element child)
    {
        ArgumentNullException.ThrowIfNull(child);
        child.Parent = this;
        children.Add(child);
    }

    protected void InsertChild(int index, Element child)
    {
        ArgumentNullException.ThrowIfNull(child);
        child.Parent = this;
        children.Insert(index, child);
    }

    protected bool RemoveChild(Element child)
    {
        if (children.Remove(child)) { child.Parent = null; return true; }
        return false;
    }

    protected void ClearChildren()
    {
        foreach (var c in children) c.Parent = null;
        children.Clear();
    }

    // ---------------------------------------------------------------- measure

    /// <summary>WPF <c>Measure</c>: constrain the available size by margin, explicit size and min/max, measure the content, and set <see cref="DesiredSize"/> (margin included).</summary>
    public void Measure(Size available)
    {
        if (Visibility == Visibility.Collapsed) { DesiredSize = Size.Empty; return; }

        double availW = Math.Max(0, available.Width - Margin.Horizontal);
        double availH = Math.Max(0, available.Height - Margin.Vertical);

        double measureW = double.IsNaN(Width) ? availW : Width;
        double measureH = double.IsNaN(Height) ? availH : Height;
        measureW = Math.Clamp(measureW, MinWidth, MaxWidth);
        measureH = Math.Clamp(measureH, MinHeight, MaxHeight);

        var measured = MeasureOverride(new Size(measureW, measureH)).Clamped();

        double desiredW = double.IsNaN(Width) ? measured.Width : Width;
        double desiredH = double.IsNaN(Height) ? measured.Height : Height;
        desiredW = Math.Clamp(desiredW, MinWidth, MaxWidth);
        desiredH = Math.Clamp(desiredH, MinHeight, MaxHeight);

        // Include the margin, and never claim more than was offered.
        desiredW = Math.Min(desiredW + Margin.Horizontal, available.Width);
        desiredH = Math.Min(desiredH + Margin.Vertical, available.Height);
        DesiredSize = new Size(Math.Max(0, desiredW), Math.Max(0, desiredH));
    }

    /// <summary>Measure the content against <paramref name="availableSize"/> (margin already removed). Default: no content, zero.</summary>
    protected virtual Size MeasureOverride(Size availableSize) => Size.Empty;

    // ---------------------------------------------------------------- arrange

    /// <summary>WPF <c>Arrange</c>: place the element within <paramref name="finalRect"/> (absolute) by its alignment, set <see cref="RenderBounds"/>, and arrange the content.</summary>
    public void Arrange(Rect finalRect)
    {
        if (Visibility == Visibility.Collapsed) { RenderBounds = new Rect(finalRect.X, finalRect.Y, 0, 0); return; }

        double clientW = Math.Max(0, finalRect.Width - Margin.Horizontal);
        double clientH = Math.Max(0, finalRect.Height - Margin.Vertical);
        double innerDesiredW = Math.Max(0, DesiredSize.Width - Margin.Horizontal);
        double innerDesiredH = Math.Max(0, DesiredSize.Height - Margin.Vertical);

        double renderW = ArrangeAxis(Width, HorizontalAlignment == HorizontalAlignment.Stretch, innerDesiredW, clientW, MinWidth, MaxWidth);
        double renderH = ArrangeAxis(Height, VerticalAlignment == VerticalAlignment.Stretch, innerDesiredH, clientH, MinHeight, MaxHeight);

        double offsetX = HorizontalAlignment switch
        {
            HorizontalAlignment.Center => (clientW - renderW) / 2,
            HorizontalAlignment.Right => clientW - renderW,
            _ => 0,
        };
        double offsetY = VerticalAlignment switch
        {
            VerticalAlignment.Center => (clientH - renderH) / 2,
            VerticalAlignment.Bottom => clientH - renderH,
            _ => 0,
        };

        double x = finalRect.X + Margin.Left + offsetX;
        double y = finalRect.Y + Margin.Top + offsetY;
        RenderBounds = new Rect(x, y, renderW, renderH);
        ArrangeOverride(new Size(renderW, renderH));
    }

    private static double ArrangeAxis(double explicitSize, bool stretch, double innerDesired, double client, double min, double max)
    {
        double size = !double.IsNaN(explicitSize) ? explicitSize
            : stretch ? client
            : Math.Min(innerDesired, client);
        return Math.Clamp(size, min, max);
    }

    /// <summary>Lay out the content inside a box of <paramref name="finalSize"/> whose top-left is <see cref="RenderBounds"/>'s. Default: nothing.</summary>
    protected virtual Size ArrangeOverride(Size finalSize) => finalSize;

    // ---------------------------------------------------------------- render / hit test

    /// <summary>Draw the element's own visuals (background, border, text). Children are drawn by the host walk after this. Default: nothing.</summary>
    public virtual void OnRender(DrawingContext dc) { }

    /// <summary>It and its children change their size all the time (new look): see <see cref="DrawingContext.Moves"/>.</summary>
    public virtual bool Moves => false;

    /// <summary>It is there and laid out, but outside of what can be seen: it is not drawn.</summary>
    internal virtual bool Unseen => false;

    /// <summary>A rectangle (absolute) the host clips this element and its children to while drawing; null for no clip. A <see cref="ScrollViewer"/> uses it.</summary>
    public virtual Rect? ClipToBounds => null;

    /// <summary>The topmost visible, hit-test-visible element at <paramref name="p"/> (absolute coordinates), or null.</summary>
    public virtual Element? HitTest(Point p)
    {
        if (Visibility != Visibility.Visible || !IsHitTestVisible) return null;
        for (int i = children.Count - 1; i >= 0; i--)
        {
            var hit = children[i].HitTest(p);
            if (hit is not null) return hit;
        }
        return HitSelf(p) ? this : null;
    }

    /// <summary>Whether the element's own surface is hit at <paramref name="p"/>. Default: inside <see cref="RenderBounds"/>.</summary>
    protected virtual bool HitSelf(Point p) => RenderBounds.Contains(p);

    // ---------------------------------------------------------------- focus

    /// <summary>Take keyboard focus (if <see cref="Focusable"/> and attached to a host). As WPF <c>Focus()</c>.</summary>
    public bool Focus()
    {
        if (!Focusable || OwnerHost is null) return false;
        OwnerHost.SetFocus(this);
        return true;
    }

    // ---------------------------------------------------------------- input virtuals (overridable by controls)
    public virtual void OnMouseEnter(MouseEventArgs e) { }
    public virtual void OnMouseLeave(MouseEventArgs e) { }
    public virtual void OnMouseMove(MouseEventArgs e) { }
    public virtual void OnMouseDown(MouseButtonEventArgs e) { }
    public virtual void OnMouseUp(MouseButtonEventArgs e) { }
    public virtual void OnMouseWheel(MouseWheelEventArgs e) { }
    public virtual void OnKeyDown(KeyEventArgs e) { }
    public virtual void OnKeyUp(KeyEventArgs e) { }
    public virtual void OnTextInput(TextInputEventArgs e) { }
    public virtual void OnGotFocus() { }
    public virtual void OnLostFocus() { }
}
