using System;
using System.Collections.Generic;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Owns the retained UI tree and drives it: it lays the tree out to a size, routes <see cref="WindowEvent"/>s to it (mouse by hit test with
/// enter/leave and press capture, text and keys to the focused element, tooltip timing), advances timers and tweens on a frame clock, and
/// walks the tree to draw it through a <see cref="DrawingContext"/>. It takes a <see cref="Canvas2D"/> at render time, so the same host paints a
/// live window and an off-screen <see cref="Draw2DSurface"/> (tests and <c>--shot</c>).
/// </summary>
public sealed class UiHost
{
    private const double TooltipDelaySeconds = 0.5;

    private readonly IFontProvider fonts;
    private readonly DrawResources resources = new();
    internal DrawResources Resources => resources;
    private readonly List<ITickable> tickables = new();

    private Element? root;
    private int width, height;
    private bool layoutDirty = true;

    private Element? focused;
    private Element? captured;
    private Point mouse;
    private List<Element> overChain = new();

    private Element? tooltipHover;
    private double tooltipTime;
    private Element? tooltipShown;

    public UiHost(IFontProvider fonts) => this.fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));

    /// <summary>A host with the default Lato fonts.</summary>
    public UiHost() : this(UiFonts.Lato()) { }

    public IFontProvider Fonts => fonts;

    /// <summary>The root of the tree. Setting it (or changing the tree) marks a relayout.</summary>
    public Element? Root
    {
        get => root;
        set { root = value; layoutDirty = true; }
    }

    /// <summary>The page turns a view with the mouse, which is not to be seen meanwhile (<see cref="IGameWindow.PointerHidden"/>). The router shows it again with every new page.</summary>
    public bool PointerHidden { get; set; }

    public Element? FocusedElement => focused;

    /// <summary>Whether Shift is held: from its key, and from every move of the mouse (a Shift let go over another window is noticed then).</summary>
    public bool ShiftHeld { get; private set; }

    /// <summary>Ask for a fresh Measure/Arrange before the next render (used after a scroll or a tree change).</summary>
    public void InvalidateLayout() => layoutDirty = true;

    // ---------------------------------------------------------------- timers / tweens

    /// <summary>Register and start a timer on the frame clock.</summary>
    public void Run(DispatcherTimer timer)
    {
        ArgumentNullException.ThrowIfNull(timer);
        if (!tickables.Contains(timer)) tickables.Add(timer);
        timer.Start();
    }

    /// <summary>Register a tween on the frame clock.</summary>
    public void Run(DoubleAnimation animation)
    {
        ArgumentNullException.ThrowIfNull(animation);
        if (!tickables.Contains(animation)) tickables.Add(animation);
    }

    /// <summary>Has something done in every frame until it says that it is done.</summary>
    internal void Run(ITickable what)
    {
        if (!tickables.Contains(what)) tickables.Add(what);
    }

    /// <summary>Advance all timers and tweens by <paramref name="seconds"/> and tick the tooltip delay.</summary>
    public void Tick(double seconds)
    {
        for (int i = tickables.Count - 1; i >= 0; i--)
            if (!tickables[i].Advance(seconds)) tickables.RemoveAt(i);

        if (tooltipHover is not null)
        {
            tooltipTime += seconds;
            if (tooltipTime >= TooltipDelaySeconds) tooltipShown = tooltipHover;
        }
    }

    // ---------------------------------------------------------------- layout

    /// <summary>Measure and arrange the tree to <paramref name="w"/> x <paramref name="h"/> pixels.</summary>
    public void Layout(int w, int h)
    {
        width = w;
        height = h;
        EnsureHosts();
        if (root is null) { layoutDirty = false; return; }
        root.Measure(new Size(w, h));
        root.Arrange(new Rect(0, 0, w, h));
        layoutDirty = false;
    }

    private void EnsureHosts()
    {
        if (root is not null) SetHost(root);
    }

    private void SetHost(Element e)
    {
        e.OwnerHost = this;
        foreach (var c in e.VisualChildren) SetHost(c);
    }

    // ---------------------------------------------------------------- input

    /// <summary>Route one window event to the tree.</summary>
    public void Dispatch(WindowEvent e)
    {
        EnsureHosts();
        switch (e.Kind)
        {
            case WindowEventKind.Resized:
                width = e.X; height = e.Y; layoutDirty = true;
                break;
            case WindowEventKind.MouseMove:
                mouse = new Point(e.X, e.Y);
                ShiftHeld = e.Shift;
                UpdateOver();
                {
                    var target = captured ?? HitAt(mouse);
                    var args = new MouseEventArgs(mouse);
                    Bubble(target, args, el => el.OnMouseMove(args));
                }
                break;
            case WindowEventKind.MouseDown:
                mouse = new Point(e.X, e.Y);
                {
                    var target = HitAt(mouse);
                    captured = target;
                    var args = new MouseButtonEventArgs(mouse, e.Button);
                    Bubble(target, args, el => el.OnMouseDown(args));
                }
                HideTooltip();
                break;
            case WindowEventKind.MouseUp:
                mouse = new Point(e.X, e.Y);
                {
                    var target = captured ?? HitAt(mouse);
                    var args = new MouseButtonEventArgs(mouse, e.Button);
                    Bubble(target, args, el => el.OnMouseUp(args));
                    captured = null;
                }
                break;
            case WindowEventKind.MouseWheel:
                mouse = new Point(e.X, e.Y);
                {
                    var target = HitAt(mouse);
                    var args = new MouseWheelEventArgs(mouse, e.Wheel);
                    Bubble(target, args, el => el.OnMouseWheel(args));
                }
                break;
            case WindowEventKind.KeyUp:
                if (e.Key == Key.Shift) { ShiftHeld = false; break; }
                {
                    var args = new KeyEventArgs(e.Key);
                    Bubble(focused, args, el => el.OnKeyUp(args));
                }
                break;
            case WindowEventKind.KeyDown:
                if (e.Key == Key.Shift) { ShiftHeld = true; break; }
                {
                    var args = new KeyEventArgs(e.Key);
                    Bubble(focused, args, el => el.OnKeyDown(args));
                }
                break;
            case WindowEventKind.TextInput:
                {
                    var args = new TextInputEventArgs(e.Char);
                    Bubble(focused, args, el => el.OnTextInput(args));
                }
                break;
        }
    }

    /// <summary>Give keyboard focus to <paramref name="element"/> (null to clear).</summary>
    public void SetFocus(Element? element)
    {
        if (ReferenceEquals(focused, element)) return;
        if (focused is not null) { focused.IsFocused = false; focused.OnLostFocus(); }
        focused = element;
        if (focused is not null) { focused.IsFocused = true; focused.OnGotFocus(); }
    }

    /// <summary>The topmost hit-testable element at a point, or null.</summary>
    public Element? HitAt(Point p) => root?.HitTest(p);

    private static void Bubble(Element? from, RoutedEventArgs e, Action<Element> call)
    {
        for (var el = from; el is not null && !e.Handled; el = el.Parent) call(el);
    }

    private void UpdateOver()
    {
        var hit = HitAt(mouse);
        var newChain = new List<Element>();
        for (var el = hit; el is not null; el = el.Parent) newChain.Add(el);

        foreach (var el in overChain)
            if (!newChain.Contains(el)) { el.IsMouseOver = false; el.OnMouseLeave(new MouseEventArgs(mouse)); }
        foreach (var el in newChain)
            if (!overChain.Contains(el)) { el.IsMouseOver = true; el.OnMouseEnter(new MouseEventArgs(mouse)); }
        overChain = newChain;

        Element? hover = null;
        foreach (var el in newChain)
            if (el.ToolTip is not null) { hover = el; break; }
        if (!ReferenceEquals(hover, tooltipHover)) { tooltipHover = hover; tooltipTime = 0; tooltipShown = null; }
    }

    private void HideTooltip() { tooltipShown = null; tooltipTime = 0; }

    // ---------------------------------------------------------------- render

    /// <summary>Walk the tree and draw it (honouring Visibility, Opacity, RenderTransform and clip), then the tooltip. Relays out first if needed.</summary>
    public void Render(Canvas2D canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (layoutDirty) Layout(canvas.Width, canvas.Height);
        var dc = new DrawingContext(canvas, fonts, resources);
        if (root is not null) Draw(dc, root);
        DrawTooltip(dc);
    }

    private static void Draw(DrawingContext dc, Element e)
    {
        if (e.Visibility != Visibility.Visible || e.Unseen) return;
        int pushes = 0;
        if (e.RenderTransform is { } m)
        {
            float ox = (float)e.RenderBounds.X, oy = (float)e.RenderBounds.Y;
            var about = Matrix2D.Multiply(Matrix2D.Multiply(Matrix2D.Translate(-ox, -oy), m), Matrix2D.Translate(ox, oy));
            dc.PushTransform(about); pushes++;
        }
        if (e.Opacity < 1.0) { dc.PushOpacity(e.Opacity); pushes++; }
        if (e.ClipToBounds is { } clip) { dc.PushClip(clip); pushes++; }

        bool before = dc.Moves;
        dc.Moves = before || e.Moves && ArcanaDuel.Art.NewLook.On;
        e.OnRender(dc);
        foreach (var c in e.VisualChildren) Draw(dc, c);
        dc.Moves = before;

        for (int i = 0; i < pushes; i++) dc.Pop();
    }

    /// <summary>
    /// The tooltip, shown once the mouse has rested on an element that has one: words (a string, or anything else by its text) in the parchment look of
    /// <see cref="Sketch.TipLook"/> (wrapped at 420, line breaks kept), or an <see cref="Element"/> as itself (a picture, a card). It sits by the mouse and is kept on the screen.
    /// </summary>
    private void DrawTooltip(DrawingContext dc)
    {
        if (tooltipShown?.ToolTip is not { } tip) return;
        var el = TipElementFor(tip);
        if (el is null) return;

        el.Measure(new Size(width, height));
        var d = el.DesiredSize;
        double x = Math.Max(0, Math.Min(mouse.X + 12, width - d.Width));
        double y = Math.Max(0, Math.Min(mouse.Y + 18, height - d.Height));
        el.Arrange(new Rect(x, y, d.Width, d.Height));
        Draw(dc, el);
    }

    private Element? tipElement;
    private object? tipFor;

    private Element? TipElementFor(object tip)
    {
        if (tip is Element e)
        {
            e.OwnerHost = this;
            SetHost(e);
            return e;
        }
        if (tipElement is not null && Equals(tipFor, tip)) return tipElement;
        string text = tip.ToString() ?? "";
        if (text.Length == 0) return null;
        tipFor = tip;
        tipElement = Sketch.TipLook(text);
        SetHost(tipElement);
        return tipElement;
    }
}
