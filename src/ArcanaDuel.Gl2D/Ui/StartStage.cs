using System;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The middle of the start screen: the circle fills it and the two school columns sit in the side gutters the circle leaves free (19% of the width, 168 to 240; the WPF
/// <c>SceneBackdrop.FitGutters</c> does this on <c>SizeChanged</c>, here the stage does it when it is laid out). A wide circle keeps the gutters free too. The popup of the
/// computer's decks is the last layer.
/// </summary>
internal sealed class StartStage : Element
{
    private readonly BackdropRing ring;
    private readonly StickerBorder left, right;
    private readonly PopupLayer popup;

    public StartStage(BackdropRing ring, StickerBorder left, StickerBorder right, PopupLayer popup, Func<Rect> deckAnchor)
    {
        (this.ring, this.left, this.right, this.popup) = (ring, left, right, popup);
        popup.Anchor = deckAnchor;
        AddChild(ring);
        AddChild(left);
        AddChild(right);
        AddChild(popup);
    }

    /// <summary>The width of a column at this stage width.</summary>
    public static double ColumnWidth(double stageWidth) => Math.Max(150, Math.Clamp(stageWidth * 0.19, 168, 240) - 16);

    public double LeftColumnWidth => left.Width;

    public override Rect? ClipToBounds => RenderBounds;

    // The toolkit's grid offers a star row an infinite height while it measures (it only gives the real one when it arranges), so the stage measures its parts again at the size it is
    // arranged to: the columns need the height to know how far to shrink.
    private void Fit(Size room)
    {
        ring.WideInset = Math.Clamp(room.Width * 0.19, 168, 240);
        foreach (var p in new[] { left, right })
        {
            p.Width = ColumnWidth(room.Width);
            if (p.Child is ScaleBox { Child: { } inner })
                inner.Width = p.Width - p.Padding.Horizontal - p.BorderThickness.Left - p.BorderThickness.Right;
        }
        ring.Measure(room);
        left.Measure(room);
        right.Measure(room);
        popup.Measure(room);
    }

    protected override Size MeasureOverride(Size available)
    {
        var all = new Size(double.IsInfinity(available.Width) ? 0 : available.Width, double.IsInfinity(available.Height) ? 0 : available.Height);
        Fit(all);
        return all;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Fit(finalSize);
        var box = new Rect(RenderBounds.X, RenderBounds.Y, finalSize.Width, finalSize.Height);
        ring.Arrange(box);
        left.Arrange(box);
        right.Arrange(box);
        popup.Arrange(box);
        return finalSize;
    }
}

/// <summary>
/// What WPF does with a <c>Popup</c> (<c>StaysOpen=false</c>, placed to the left of a button): a box beside the button that is open until a click outside it. It covers the
/// stage while open (so the click that shuts it does not reach what is below), and takes no room when shut.
/// </summary>
internal sealed class PopupLayer : Element
{
    private readonly Border box;
    private readonly ScrollViewer scroll = new();
    private bool open;

    public PopupLayer()
    {
        box = new Border
        {
            Background = GlTheme.Brush("#1d4547"), BorderBrush = GlTheme.Brush(Palette.Gold), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 7, 8, 4), Child = scroll,
        };
        AddChild(box);
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Where the button is (the box opens to its left); read when the stage is laid out.</summary>
    public Func<Rect>? Anchor { get; set; }

    public bool IsOpen
    {
        get => open;
        set
        {
            if (open == value) return;
            open = value;
            Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            OwnerHost?.InvalidateLayout();
        }
    }

    /// <summary>The box.</summary>
    public Border Box => box;

    /// <summary>Opens the box with <paramref name="list"/> in it (at most 420 high, a scrollbar beyond that).</summary>
    public void Open(Element list)
    {
        if (!ReferenceEquals(scroll.Content, list)) scroll.Content = list;
        FitList();
        IsOpen = true;
        OwnerHost?.InvalidateLayout();
    }

    // The scroll viewer measures its content at width 0 when it is given none, so the box is told the width of the list itself (and its height, up to 420).
    private void FitList()
    {
        if (scroll.Content is not { } list) return;
        list.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        scroll.Width = list.DesiredSize.Width + scroll.BarWidth;
        scroll.Height = Math.Min(list.DesiredSize.Height, 420);
    }

    protected override Size MeasureOverride(Size available)
    {
        FitList();
        box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(double.IsInfinity(available.Width) ? 0 : available.Width, double.IsInfinity(available.Height) ? 0 : available.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var d = box.DesiredSize;
        var at = Anchor?.Invoke() ?? default;
        double x = Math.Max(RenderBounds.X, at.X - 6 - d.Width);
        double y = Math.Clamp(at.Y - 8, RenderBounds.Y, Math.Max(RenderBounds.Y, RenderBounds.Bottom - d.Height));
        box.Arrange(new Rect(x, y, d.Width, d.Height));
        return finalSize;
    }

    // A click outside the box shuts it (and is taken, so it does not press what is below).
    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (!box.RenderBounds.Contains(e.Position)) IsOpen = false;
        e.Handled = true;
    }

    protected override bool HitSelf(Point p) => open && RenderBounds.Contains(p);
}
