using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The children of a <see cref="Panel"/>, as WPF's <c>UIElementCollection</c>: add, remove, index and clear.</summary>
public sealed class ElementCollection : IEnumerable<Element>
{
    private readonly Panel owner;
    internal ElementCollection(Panel owner) => this.owner = owner;

    public int Count => owner.VisualChildren.Count;
    public Element this[int index] => owner.VisualChildren[index];

    public void Add(Element child) => owner.AddChildPublic(child);
    public void Insert(int index, Element child) => owner.InsertChildPublic(index, child);
    public bool Remove(Element child) => owner.RemoveChildPublic(child);
    public void Clear() => owner.ClearChildrenPublic();

    public IEnumerator<Element> GetEnumerator() => owner.VisualChildren.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Attached layout values (Grid.Row, Canvas.Left, DockPanel.Dock …) kept off to the side, so a child need carry no panel-specific fields.</summary>
internal static class Attached
{
    private static readonly ConditionalWeakTable<Element, Dictionary<string, object>> table = new();

    public static void Set(Element e, string key, object value) => table.GetOrCreateValue(e)[key] = value;

    public static T Get<T>(Element e, string key, T fallback)
        => table.TryGetValue(e, out var d) && d.TryGetValue(key, out var v) && v is T t ? t : fallback;
}

/// <summary>A container of children, as WPF's <c>Panel</c>. Subclasses give the layout; <see cref="Children"/> holds them.</summary>
public abstract class Panel : Element
{
    protected Panel() => Children = new ElementCollection(this);

    public ElementCollection Children { get; }

    internal void AddChildPublic(Element c) => AddChild(c);
    internal void InsertChildPublic(int i, Element c) => InsertChild(i, c);
    internal bool RemoveChildPublic(Element c) => RemoveChild(c);
    internal void ClearChildrenPublic() => ClearChildren();

    /// <summary>A background to fill behind the children so the panel itself is hit-testable; null for a see-through panel (not hit).</summary>
    public Brush? Background { get; set; }

    public override void OnRender(DrawingContext dc)
    {
        if (Background is not null) dc.DrawRectangle(Background, null, RenderBounds);
    }

    protected override bool HitSelf(Point p) => Background is not null && RenderBounds.Contains(p);
}

/// <summary>A row of a <see cref="Grid"/>, as WPF's <c>RowDefinition</c>.</summary>
public sealed class RowDefinition
{
    public GridLength Height { get; set; } = GridLength.Star();
    public RowDefinition() { }
    public RowDefinition(GridLength height) => Height = height;
}

/// <summary>A column of a <see cref="Grid"/>, as WPF's <c>ColumnDefinition</c>.</summary>
public sealed class ColumnDefinition
{
    public GridLength Width { get; set; } = GridLength.Star();
    public ColumnDefinition() { }
    public ColumnDefinition(GridLength width) => Width = width;
}

/// <summary>
/// A grid of pixel/auto/star rows and columns, as WPF's <c>Grid</c>. Place a child with <see cref="SetRow"/>/<see cref="SetColumn"/>
/// (and the spans). After <see cref="Element.Arrange"/>, <see cref="ColumnWidths"/> and <see cref="RowHeights"/> hold the resolved sizes.
/// </summary>
public sealed class Grid : Panel
{
    public List<RowDefinition> RowDefinitions { get; } = new();
    public List<ColumnDefinition> ColumnDefinitions { get; } = new();

    private double[] colWidths = Array.Empty<double>();
    private double[] rowHeights = Array.Empty<double>();

    /// <summary>The resolved column widths after the last arrange (one entry per column definition).</summary>
    public IReadOnlyList<double> ColumnWidths => colWidths;
    /// <summary>The resolved row heights after the last arrange.</summary>
    public IReadOnlyList<double> RowHeights => rowHeights;

    public static void SetRow(Element e, int row) => Attached.Set(e, "Grid.Row", row);
    public static int GetRow(Element e) => Attached.Get(e, "Grid.Row", 0);
    public static void SetColumn(Element e, int col) => Attached.Set(e, "Grid.Column", col);
    public static int GetColumn(Element e) => Attached.Get(e, "Grid.Column", 0);
    public static void SetRowSpan(Element e, int span) => Attached.Set(e, "Grid.RowSpan", span);
    public static int GetRowSpan(Element e) => Math.Max(1, Attached.Get(e, "Grid.RowSpan", 1));
    public static void SetColumnSpan(Element e, int span) => Attached.Set(e, "Grid.ColumnSpan", span);
    public static int GetColumnSpan(Element e) => Math.Max(1, Attached.Get(e, "Grid.ColumnSpan", 1));

    private IReadOnlyList<GridLength> Cols => ColumnDefinitions.Count > 0
        ? ColumnDefinitions.ConvertAll(c => c.Width)
        : new List<GridLength> { GridLength.Star() };
    private IReadOnlyList<GridLength> Rows => RowDefinitions.Count > 0
        ? RowDefinitions.ConvertAll(r => r.Height)
        : new List<GridLength> { GridLength.Star() };

    protected override Size MeasureOverride(Size available)
    {
        var cols = Cols;
        var rows = Rows;
        // Pass 1: measure children against generous slots to learn the auto column widths.
        foreach (var child in VisualChildren) child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        double[] minCol = AutoSizes(cols, horizontal: true);

        // Pass 2 (as WPF): a child is offered the width of its cell (the spanned columns, resolved against what the grid was offered), so
        // wrapping text wraps there. A child on an Auto column keeps the infinite width of pass 1 (auto sizes to content), and so does a
        // star column when the grid itself was offered infinite width. The height stays infinite: the child's natural height is what
        // the auto rows need, and Arrange clamps it to the final cell, so a wrapped TextBlock grows its auto row.
        double[] cellCols = Resolve(cols, minCol, available.Width);
        foreach (var child in VisualChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            int c = Math.Clamp(GetColumn(child), 0, cols.Count - 1);
            int cs = Math.Min(GetColumnSpan(child), cols.Count - c);
            double w = 0;
            bool anyAuto = false;
            for (int i = c; i < c + cs; i++) { w += cellCols[i]; anyAuto |= cols[i].IsAuto; }
            if (anyAuto || double.IsInfinity(w)) continue;
            child.Measure(new Size(w, double.PositiveInfinity));
        }

        double[] minRow = AutoSizes(rows, horizontal: false);
        return new Size(SumFixed(cols, minCol), SumFixed(rows, minRow));
    }

    private double[] AutoSizes(IReadOnlyList<GridLength> defs, bool horizontal)
    {
        var sizes = new double[defs.Count];
        foreach (var child in VisualChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            int index = horizontal ? GetColumn(child) : GetRow(child);
            int span = horizontal ? GetColumnSpan(child) : GetRowSpan(child);
            if (index < 0 || index >= defs.Count || span != 1) continue; // auto accounts for single-cell children only
            if (defs[index].IsAuto)
            {
                double d = horizontal ? child.DesiredSize.Width : child.DesiredSize.Height;
                sizes[index] = Math.Max(sizes[index], d);
            }
        }
        return sizes;
    }

    private static double SumFixed(IReadOnlyList<GridLength> defs, double[] auto)
    {
        double sum = 0;
        for (int i = 0; i < defs.Count; i++)
            sum += defs[i].IsAbsolute ? defs[i].Value : defs[i].IsAuto ? auto[i] : 0;
        return sum;
    }

    private static double[] Resolve(IReadOnlyList<GridLength> defs, double[] auto, double total)
    {
        var sizes = new double[defs.Count];
        double used = 0, starWeight = 0;
        for (int i = 0; i < defs.Count; i++)
        {
            if (defs[i].IsAbsolute) { sizes[i] = defs[i].Value; used += sizes[i]; }
            else if (defs[i].IsAuto) { sizes[i] = auto[i]; used += sizes[i]; }
            else starWeight += Math.Max(0, defs[i].Value);
        }
        double leftover = Math.Max(0, total - used);
        if (starWeight > 0)
            for (int i = 0; i < defs.Count; i++)
                if (defs[i].IsStar) sizes[i] = defs[i].Value > 0 ? leftover * defs[i].Value / starWeight : 0; // (0 * infinity would be NaN)
        return sizes;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var cols = Cols;
        var rows = Rows;
        colWidths = Resolve(cols, AutoSizes(cols, horizontal: true), finalSize.Width);
        rowHeights = Resolve(rows, AutoSizes(rows, horizontal: false), finalSize.Height);

        var colX = Offsets(colWidths, RenderBounds.X);
        var rowY = Offsets(rowHeights, RenderBounds.Y);

        foreach (var child in VisualChildren)
        {
            if (child.Visibility == Visibility.Collapsed) { child.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, 0, 0)); continue; }
            int c = Math.Clamp(GetColumn(child), 0, cols.Count - 1);
            int r = Math.Clamp(GetRow(child), 0, rows.Count - 1);
            int cs = Math.Min(GetColumnSpan(child), cols.Count - c);
            int rs = Math.Min(GetRowSpan(child), rows.Count - r);
            double x = colX[c], y = rowY[r];
            double w = colX[c + cs] - x, h = rowY[r + rs] - y;
            child.Arrange(new Rect(x, y, w, h));
        }
        return finalSize;
    }

    private static double[] Offsets(double[] sizes, double start)
    {
        var o = new double[sizes.Length + 1];
        o[0] = start;
        for (int i = 0; i < sizes.Length; i++) o[i + 1] = o[i] + sizes[i];
        return o;
    }
}

/// <summary>Children stacked in one direction, as WPF's <c>StackPanel</c>.</summary>
public sealed class StackPanel : Panel
{
    public Orientation Orientation { get; set; } = Orientation.Vertical;

    protected override Size MeasureOverride(Size available)
    {
        bool v = Orientation == Orientation.Vertical;
        double main = 0, cross = 0;
        var childAvail = v ? new Size(available.Width, double.PositiveInfinity) : new Size(double.PositiveInfinity, available.Height);
        foreach (var child in VisualChildren)
        {
            if (child.Visibility == Visibility.Collapsed) { child.Measure(Size.Empty); continue; }
            child.Measure(childAvail);
            if (v) { main += child.DesiredSize.Height; cross = Math.Max(cross, child.DesiredSize.Width); }
            else { main += child.DesiredSize.Width; cross = Math.Max(cross, child.DesiredSize.Height); }
        }
        return v ? new Size(cross, main) : new Size(main, cross);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        bool v = Orientation == Orientation.Vertical;
        double pos = v ? RenderBounds.Y : RenderBounds.X;
        foreach (var child in VisualChildren)
        {
            if (child.Visibility == Visibility.Collapsed) { child.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, 0, 0)); continue; }
            if (v)
            {
                double h = child.DesiredSize.Height;
                child.Arrange(new Rect(RenderBounds.X, pos, finalSize.Width, h));
                pos += h;
            }
            else
            {
                double w = child.DesiredSize.Width;
                child.Arrange(new Rect(pos, RenderBounds.Y, w, finalSize.Height));
                pos += w;
            }
        }
        return finalSize;
    }
}

/// <summary>Children placed by absolute Left/Top, as WPF's <c>Canvas</c>.</summary>
public sealed class Canvas : Panel
{
    public static void SetLeft(Element e, double left) => Attached.Set(e, "Canvas.Left", left);
    public static double GetLeft(Element e) => Attached.Get(e, "Canvas.Left", 0.0);
    public static void SetTop(Element e, double top) => Attached.Set(e, "Canvas.Top", top);
    public static double GetTop(Element e) => Attached.Get(e, "Canvas.Top", 0.0);

    protected override Size MeasureOverride(Size available)
    {
        foreach (var child in VisualChildren) child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Size.Empty; // a Canvas does not size to its content
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in VisualChildren)
        {
            double x = RenderBounds.X + GetLeft(child), y = RenderBounds.Y + GetTop(child);
            child.Arrange(new Rect(x, y, child.DesiredSize.Width, child.DesiredSize.Height));
        }
        return finalSize;
    }
}

/// <summary>Which edge a <see cref="DockPanel"/> child sticks to.</summary>
public enum Dock { Left, Top, Right, Bottom }

/// <summary>Children docked to the edges, the last optionally filling, as WPF's <c>DockPanel</c>.</summary>
public sealed class DockPanel : Panel
{
    public bool LastChildFill { get; set; } = true;

    public static void SetDock(Element e, Dock dock) => Attached.Set(e, "DockPanel.Dock", dock);
    public static Dock GetDock(Element e) => Attached.Get(e, "DockPanel.Dock", Dock.Left);

    protected override Size MeasureOverride(Size available)
    {
        // As WPF's DockPanel: what is docked left/right asks the height of what is already docked above/below plus its own, what is docked top/bottom asks the
        // width of what is docked beside plus its own; the panel is the largest of those and of the sums along each axis.
        double usedW = 0, usedH = 0, parentW = 0, parentH = 0;
        var items = new List<Element>(VisualChildren);
        foreach (var child in items)
        {
            if (child.Visibility == Visibility.Collapsed) { child.Measure(Size.Empty); continue; }
            child.Measure(new Size(Math.Max(0, available.Width - usedW), Math.Max(0, available.Height - usedH)));
            var d = child.DesiredSize;
            if (GetDock(child) is Dock.Left or Dock.Right)
            {
                parentH = Math.Max(parentH, usedH + d.Height);
                usedW += d.Width;
            }
            else
            {
                parentW = Math.Max(parentW, usedW + d.Width);
                usedH += d.Height;
            }
        }
        return new Size(Math.Max(parentW, usedW), Math.Max(parentH, usedH));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double l = RenderBounds.X, t = RenderBounds.Y, r = RenderBounds.Right, b = RenderBounds.Bottom;
        var items = new List<Element>(VisualChildren);
        for (int i = 0; i < items.Count; i++)
        {
            var child = items[i];
            if (child.Visibility == Visibility.Collapsed) { child.Arrange(new Rect(l, t, 0, 0)); continue; }
            bool last = LastChildFill && i == items.Count - 1;
            var d = child.DesiredSize;
            if (last) { child.Arrange(new Rect(l, t, Math.Max(0, r - l), Math.Max(0, b - t))); continue; }
            switch (GetDock(child))
            {
                case Dock.Left: child.Arrange(new Rect(l, t, d.Width, Math.Max(0, b - t))); l += d.Width; break;
                case Dock.Right: child.Arrange(new Rect(r - d.Width, t, d.Width, Math.Max(0, b - t))); r -= d.Width; break;
                case Dock.Top: child.Arrange(new Rect(l, t, Math.Max(0, r - l), d.Height)); t += d.Height; break;
                default: child.Arrange(new Rect(l, b - d.Height, Math.Max(0, r - l), d.Height)); b -= d.Height; break;
            }
        }
        return finalSize;
    }
}

/// <summary>Children laid in lines that wrap, as WPF's <c>WrapPanel</c>.</summary>
public sealed class WrapPanel : Panel
{
    public Orientation Orientation { get; set; } = Orientation.Horizontal;

    protected override Size MeasureOverride(Size available)
    {
        bool h = Orientation == Orientation.Horizontal;
        double limit = h ? available.Width : available.Height;
        double lineMain = 0, lineCross = 0, totalMain = 0, totalCross = 0;
        foreach (var child in VisualChildren)
        {
            if (child.Visibility == Visibility.Collapsed) { child.Measure(Size.Empty); continue; }
            child.Measure(available);
            double m = h ? child.DesiredSize.Width : child.DesiredSize.Height;
            double c = h ? child.DesiredSize.Height : child.DesiredSize.Width;
            if (lineMain + m > limit && lineMain > 0)
            {
                totalMain = Math.Max(totalMain, lineMain);
                totalCross += lineCross;
                lineMain = 0; lineCross = 0;
            }
            lineMain += m;
            lineCross = Math.Max(lineCross, c);
        }
        totalMain = Math.Max(totalMain, lineMain);
        totalCross += lineCross;
        return h ? new Size(totalMain, totalCross) : new Size(totalCross, totalMain);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        bool h = Orientation == Orientation.Horizontal;
        double limit = h ? finalSize.Width : finalSize.Height;
        double mainStart = h ? RenderBounds.X : RenderBounds.Y;
        double crossStart = h ? RenderBounds.Y : RenderBounds.X;
        double main = mainStart, cross = crossStart, lineCross = 0;
        foreach (var child in VisualChildren)
        {
            if (child.Visibility == Visibility.Collapsed) { child.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, 0, 0)); continue; }
            double m = h ? child.DesiredSize.Width : child.DesiredSize.Height;
            double c = h ? child.DesiredSize.Height : child.DesiredSize.Width;
            // 0.8.4.2 (C7): a tiny rounding of a long sum at a fractional place (a board centred in a wide window) must not push the last item of a full line down: the used length is a sum of the items alone, as in the measure, and a hair's room is allowed.
            if (main - mainStart > 0 && main - mainStart + m > limit + 0.001)
            {
                main = mainStart; cross += lineCross; lineCross = 0;
            }
            child.Arrange(h ? new Rect(main, cross, m, c) : new Rect(cross, main, c, m));
            main += m;
            lineCross = Math.Max(lineCross, c);
        }
        return finalSize;
    }
}
