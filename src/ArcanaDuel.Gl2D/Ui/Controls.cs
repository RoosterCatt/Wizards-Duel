using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Scales a single child to a box, as WPF's <c>Viewbox</c>. The child is laid out at its natural size and a scale
/// <see cref="Element.RenderTransform"/> is set on it so it fills the viewbox per <see cref="Stretch"/>.
/// </summary>
public sealed class Viewbox : Element
{
    private Element? child;

    public Element? Child
    {
        get => child;
        set { if (ReferenceEquals(child, value)) return; ClearChildren(); child = value; if (value is not null) AddChild(value); }
    }

    public Stretch Stretch { get; set; } = Stretch.Uniform;

    private Size natural;

    protected override Size MeasureOverride(Size available)
    {
        if (child is null) return Size.Empty;
        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        natural = child.DesiredSize;
        var (sx, sy) = ScaleFor(available);
        double w = double.IsInfinity(available.Width) ? natural.Width * sx : Math.Min(available.Width, natural.Width * sx);
        double h = double.IsInfinity(available.Height) ? natural.Height * sy : Math.Min(available.Height, natural.Height * sy);
        return new Size(w, h);
    }

    private (double Sx, double Sy) ScaleFor(Size box)
    {
        if (child is null || natural.Width <= 0 || natural.Height <= 0 || Stretch == Stretch.None) return (1, 1);
        double aw = double.IsInfinity(box.Width) ? natural.Width : box.Width;
        double ah = double.IsInfinity(box.Height) ? natural.Height : box.Height;
        double fx = aw / natural.Width, fy = ah / natural.Height;
        return Stretch switch
        {
            Stretch.Fill => (fx, fy),
            Stretch.UniformToFill => (Math.Max(fx, fy), Math.Max(fx, fy)),
            _ => (Math.Min(fx, fy), Math.Min(fx, fy)), // Uniform
        };
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (child is null) return finalSize;
        var (sx, sy) = ScaleFor(finalSize);
        child.RenderTransform = Matrix2D.Scale((float)sx, (float)sy);
        child.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, natural.Width, natural.Height));
        return finalSize;
    }
}

/// <summary>
/// One child taller than the viewport, scrolled vertically by the mouse wheel and a draggable thumb on the right, as WPF's
/// <c>ScrollViewer</c>. The content is clipped to the viewport. Colours follow the game's parchment look.
/// </summary>
public sealed class ScrollViewer : Element
{
    private Element? content;

    public Element? Content
    {
        get => content;
        set { if (ReferenceEquals(content, value)) return; ClearChildren(); content = value; if (value is not null) AddChild(value); }
    }

    /// <summary>How many pixels the content is scrolled down from the top.</summary>
    public double VerticalOffset { get; private set; }

    /// <summary>The wheel or the thumb moved the content to this place.</summary>
    public event Action<double>? Scrolled;

    public void ScrollToTop()
    {
        VerticalOffset = 0;
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>Scrolls to a place, as WPF's <c>ScrollToVerticalOffset</c>; a place past the end becomes the end at the next layout.</summary>
    public void ScrollToVerticalOffset(double offset)
    {
        VerticalOffset = offset;
        OwnerHost?.InvalidateLayout();
    }

    public double BarWidth { get; set; } = 12;
    public Brush TrackBrush { get; set; } = GlTheme.Brush(NewLook.On ? PageLook.Groove : "#5a3a16");
    public Brush ThumbBrush { get; set; } = GlTheme.Brush(NewLook.On ? PageLook.Grip : "#9c8248");
    public double WheelStep { get; set; } = 48;

    private double viewportH, contentH, viewportW;
    private Rect thumbRect;
    private bool dragging;
    private double dragStartY, dragStartOffset;

    // Clips to the full width (bar column included) so the scrollbar is not clipped away; height is the viewport, which clips the taller content vertically.
    public override Rect? ClipToBounds => new Rect(RenderBounds.X, RenderBounds.Y, RenderBounds.Width, viewportH);

    /// <summary>True: what the viewport clips away is not clickable either (P1 note 5, the deck editor's list). The content that is scrolled out of sight lies over whatever is drawn below
    /// the viewport, and without this the invisible rows took the clicks meant for the Clear button under the list. WPF clips hit testing by itself. Off by default: other pages were written
    /// (and tested) with the old reach, so this is on only where it is needed; making it the default is a toolkit-wide change for later.</summary>
    public bool ClipHitTest { get; set; }

    public override Element? HitTest(Point p) => ClipHitTest && ClipToBounds is { } clip && !clip.Contains(p) ? null : base.HitTest(p);

    protected override Size MeasureOverride(Size available)
    {
        if (content is null) return Size.Empty;
        double w = double.IsInfinity(available.Width) ? 0 : available.Width;
        content.Measure(new Size(Math.Max(0, w - BarWidth), double.PositiveInfinity));
        double h = double.IsInfinity(available.Height) ? content.DesiredSize.Height : available.Height;
        double cw = double.IsInfinity(available.Width) ? content.DesiredSize.Width + BarWidth : available.Width;
        return new Size(cw, h);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        viewportW = Math.Max(0, finalSize.Width - BarWidth);
        viewportH = finalSize.Height;
        contentH = content?.DesiredSize.Height ?? 0;
        double max = Math.Max(0, contentH - viewportH);
        VerticalOffset = Math.Clamp(VerticalOffset, 0, max);
        content?.Arrange(new Rect(RenderBounds.X, RenderBounds.Y - VerticalOffset, viewportW, Math.Max(contentH, viewportH)));
        return finalSize;
    }

    public override void OnRender(DrawingContext dc)
    {
        if (contentH <= viewportH) { thumbRect = default; return; }
        double trackX = RenderBounds.X + viewportW;
        dc.DrawRectangle(TrackBrush, null, new Rect(trackX, RenderBounds.Y, BarWidth, viewportH));
        double thumbH = Math.Max(24, viewportH * viewportH / contentH);
        double max = contentH - viewportH;
        double thumbY = RenderBounds.Y + (max > 0 ? VerticalOffset / max * (viewportH - thumbH) : 0);
        thumbRect = new Rect(trackX + 2, thumbY, BarWidth - 4, thumbH);
        dc.DrawRoundedRectangle(ThumbBrush, null, thumbRect, 4, 4);
    }

    private void Scroll(double delta)
    {
        double max = Math.Max(0, contentH - viewportH);
        double v = Math.Clamp(VerticalOffset + delta, 0, max);
        if (v != VerticalOffset) { VerticalOffset = v; Scrolled?.Invoke(v); OwnerHost?.InvalidateLayout(); }
    }

    public override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Scroll(-e.Delta * WheelStep);
        e.Handled = true;
    }

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button == MouseButton.Left && !thumbRect.IsEmpty && thumbRect.Contains(PartScale.Local(this, e.Position)))
        {
            dragging = true;
            dragStartY = PartScale.Local(this, e.Position).Y;
            dragStartOffset = VerticalOffset;
            e.Handled = true;
        }
    }

    public override void OnMouseMove(MouseEventArgs e)
    {
        if (!dragging) return;
        double thumbH = Math.Max(24, viewportH * viewportH / contentH);
        double travel = viewportH - thumbH;
        double max = Math.Max(0, contentH - viewportH);
        if (travel > 0 && max > 0)
        {
            double v = dragStartOffset + (PartScale.Local(this, e.Position).Y - dragStartY) / travel * max;
            VerticalOffset = Math.Clamp(v, 0, max);
            Scrolled?.Invoke(VerticalOffset);
            OwnerHost?.InvalidateLayout();
        }
        e.Handled = true;
    }

    public override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (dragging && e.Button == MouseButton.Left) { dragging = false; e.Handled = true; }
    }
}

/// <summary>
/// A clickable button, as WPF's <c>Button</c>: a <see cref="Content"/> element (or a string, shown as text), a <see cref="Click"/> event,
/// hover and press backgrounds, and keyboard focus. The default look is the game's deep-red board.
/// </summary>
public sealed class Button : Element
{
    private object? contentValue;
    private Element? contentElement;
    private bool pressed;

    public Button() { Focusable = true; }

    public Button(string text) : this() => Content = text;

    /// <summary>An <see cref="Element"/> shown inside, or a string (shown as a white <see cref="TextBlock"/>).</summary>
    public object? Content
    {
        get => contentValue;
        set
        {
            contentValue = value;
            ClearChildren();
            contentElement = value switch
            {
                Element e => e,
                string s => new TextBlock { Text = s, Foreground = SolidColorBrush.Hex("#fbeed2"), FontSize = FontSize },
                not null => new TextBlock { Text = value.ToString() ?? "", Foreground = SolidColorBrush.Hex("#fbeed2"), FontSize = FontSize },
                _ => null,
            };
            if (contentElement is not null) AddChild(contentElement);
        }
    }

    public double FontSize { get; set; } = 19;
    public Thickness Padding { get; set; } = new(18, 8, 18, 9);
    public CornerRadius CornerRadius { get; set; } = new(8);
    public Brush Background { get; set; } = SolidColorBrush.Hex("#7d1a2c");
    public Brush HoverBackground { get; set; } = SolidColorBrush.Hex("#932035");
    public Brush PressBackground { get; set; } = SolidColorBrush.Hex("#5a1621");
    public Brush? BorderBrush { get; set; } = SolidColorBrush.Hex("#d9b558");
    public double BorderThickness { get; set; } = 2;

    /// <summary>Raised on a left-click (press and release over the button).</summary>
    public event Action? Click;

    protected override Size MeasureOverride(Size available)
    {
        double cw = 0, ch = 0;
        if (contentElement is not null)
        {
            contentElement.Measure(new Size(Math.Max(0, available.Width - Padding.Horizontal), Math.Max(0, available.Height - Padding.Vertical)));
            cw = contentElement.DesiredSize.Width;
            ch = contentElement.DesiredSize.Height;
        }
        return new Size(cw + Padding.Horizontal, ch + Padding.Vertical);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        contentElement?.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, finalSize.Width, finalSize.Height).Deflate(Padding));
        return finalSize;
    }

    public override void OnRender(DrawingContext dc)
    {
        var bg = pressed ? PressBackground : IsMouseOver ? HoverBackground : Background;
        double r = CornerRadius.Max;
        dc.DrawRoundedRectangle(bg, null, RenderBounds, r, r);
        if (BorderBrush is not null && BorderThickness > 0)
        {
            var inner = RenderBounds.Deflate(new Thickness(BorderThickness / 2));
            dc.DrawRoundedRectangle(null, new Pen(BorderBrush, BorderThickness), inner, Math.Max(0, r - BorderThickness / 2), Math.Max(0, r - BorderThickness / 2));
        }
    }

    protected override bool HitSelf(Point p) => RenderBounds.Contains(p);

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button == MouseButton.Left) { pressed = true; Focus(); e.Handled = true; }
    }

    public override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left) return;
        if (pressed && IsMouseOver) Click?.Invoke();
        pressed = false;
        e.Handled = true;
    }

    public override void OnMouseLeave(MouseEventArgs e) => pressed = false;

    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space) { Click?.Invoke(); e.Handled = true; }
    }
}
