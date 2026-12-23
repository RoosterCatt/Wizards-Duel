using System;
using System.Diagnostics;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A tooltip that is an element made only when it is wanted, that waits longer than the host's half second, and that stands beside the thing it is about, as the WPF
/// <c>ToolTip</c> with <c>InitialShowDelay</c> and <c>Placement</c> that the minion spells and the log's cards use. Set it as <see cref="Element.ToolTip"/>: the host measures and draws it
/// once the mouse has rested on the element, and this places its content itself (the host only asks for a size).
/// <para>The wait is counted from the first frame the host asks to draw it, so it is <c>delay - 500 ms</c> on top of the host's own. A gap of 400 ms between two frames means it was gone and it starts again.</para>
/// </summary>
internal sealed class HoverTip : Element
{
    /// <summary>Where the content stands: beside the anchor on the left (the right when there is no room), or above it (below when there is no room), or [item 5] beside it on the right (the left when
    /// there is no room; below or above when there is no room at either side), at the anchor's top and kept on the screen: it is never over the anchor, so never over the pointer.</summary>
    internal enum Side { Left, Top, Beside }

    private const long HostDelay = 500, Gap = 400;
    private static readonly Stopwatch Wall = Stopwatch.StartNew();

    /// <summary>A clock in milliseconds for tests (each test thread its own); null: the wall clock.</summary>
    [ThreadStatic] internal static Func<long>? TestClock;

    private readonly int delay;
    private readonly Func<Element?> make;
    private readonly Side side;
    private readonly Func<Rect?>? anchor;
    private Element? inner;
    private readonly Func<bool>? look;
    private bool looked;
    private long since = -1, last;

    /// <param name="delayMs">How long the mouse rests before it shows (the host's own half second counts).</param>
    /// <param name="make">Builds the content, once, when it is first to be shown.</param>
    /// <param name="anchor">What it stands beside, in screen coordinates; null: where the host puts a tip.</param>
    /// <param name="look">What the content depends on while it shows (Shift held or not): it is built again when this changes.</param>
    public HoverTip(int delayMs, Func<Element?> make, Side side, Func<Rect?>? anchor, Func<bool>? look = null)
    {
        this.look = look;
        (delay, this.make, this.side, this.anchor) = (delayMs, make ?? throw new ArgumentNullException(nameof(make)), side, anchor);
        IsHitTestVisible = false;
    }

    /// <summary>The content once it has been made, else null.</summary>
    public Element? Content => inner;

    /// <summary>True from the frame it is allowed to show.</summary>
    public bool IsReady { get; private set; }

    private static long Now() => TestClock?.Invoke() ?? Wall.ElapsedMilliseconds;

    protected override Size MeasureOverride(Size available)
    {
        long now = Now();
        if (since < 0 || now - last > Gap) since = now;
        last = now;
        IsReady = now - since >= Math.Max(0, delay - HostDelay);
        if (!IsReady) return Size.Empty;
        if (inner is not null && look is not null && look() != looked)
        {
            RemoveChild(inner);
            inner = null;
        }
        if (inner is null)
        {
            looked = look?.Invoke() ?? false;
            inner = make();
            if (inner is null) { IsReady = false; return Size.Empty; }
            AddChild(inner);
            Host(inner, OwnerHost);
        }
        inner.Measure(available);
        return inner.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (inner is null || !IsReady) return finalSize;
        var d = inner.DesiredSize;
        var screen = OwnerHost?.Root?.RenderBounds ?? new Rect(0, 0, 4000, 4000);
        double x = RenderBounds.X, y = RenderBounds.Y;
        if (anchor?.Invoke() is { } a)
        {
            if (side == Side.Beside)
                (x, y) = ArcanaDuel.Play.Roguelike.GearTipLayout.Place(a.X, a.Y, a.Width, a.Height, d.Width, d.Height, screen.X, screen.Y, screen.Width, screen.Height);
            else if (side == Side.Left)
            {
                x = a.Left - d.Width >= screen.Left ? a.Left - d.Width : a.Right;
                y = a.Top;
            }
            else
            {
                x = a.Left;
                y = a.Top - d.Height >= screen.Top ? a.Top - d.Height : a.Bottom;
            }
        }
        x = Math.Max(screen.Left, Math.Min(x, screen.Right - d.Width));
        y = Math.Max(screen.Top, Math.Min(y, screen.Bottom - d.Height));
        inner.Arrange(new Rect(x, y, d.Width, d.Height));
        return finalSize;
    }

    private static void Host(Element e, UiHost? host)
    {
        e.OwnerHost = host;
        foreach (var c in e.VisualChildren) Host(c, host);
    }

    /// <summary>Where an element is on the screen: its layout box taken through the scales (<see cref="PartScale"/>) of itself and its parents.</summary>
    internal static Rect OnScreen(Element e)
    {
        var r = e.RenderBounds;
        double x0 = r.Left, y0 = r.Top, x1 = r.Right, y1 = r.Bottom;
        for (var a = e; a is not null; a = a.Parent)
        {
            if (a.RenderTransform is not { } m) continue;
            float ox = (float)a.RenderBounds.X, oy = (float)a.RenderBounds.Y;
            var (ax, ay) = m.TransformPoint((float)(x0 - ox), (float)(y0 - oy));
            var (bx, by) = m.TransformPoint((float)(x1 - ox), (float)(y1 - oy));
            (x0, y0, x1, y1) = (ox + ax, oy + ay, ox + bx, oy + by);
        }
        return new Rect(Math.Min(x0, x1), Math.Min(y0, y1), Math.Abs(x1 - x0), Math.Abs(y1 - y0));
    }
}
