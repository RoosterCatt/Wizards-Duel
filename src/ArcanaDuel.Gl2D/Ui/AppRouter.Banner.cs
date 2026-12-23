using System;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>[2026-12-22] One line on top of whatever page of a run with others is shown: the host does not answer ("Not sent yet", and the page takes no clicks), or what was lost with the line.</summary>
public sealed partial class AppRouter
{
    private string? notice;                 // said until then
    private DateTime noticeUntil;
    private bool locked;                    // the page takes no clicks now
    private Element? onTop;
    private string? onTopSays;

    /// <summary>What it says; null = nothing.</summary>
    internal string? Banner { get; private set; }

    private void SyncBanner()
    {
        string? waits = current is DuelScreen ? null : lobby?.NotSentYet;       // a fight has its own words for a slow line
        locked = waits is not null;
        Banner = waits ?? (lobby is not null && notice is not null && DateTime.UtcNow < noticeUntil ? notice : null);
        if (onTop is not null && (onTopSays != Banner || !root.Children.Contains(onTop)))
        {
            root.Children.Remove(onTop);
            onTop = null;
            Host.InvalidateLayout();
        }
        if (onTop is not null || Banner is not { } words) return;
        onTop = Sketch.TipLook(words);
        onTopSays = words;
        onTop.IsHitTestVisible = false;
        onTop.HorizontalAlignment = HorizontalAlignment.Center;
        onTop.VerticalAlignment = VerticalAlignment.Top;
        onTop.Margin = new Thickness(0, 10, 0, 0);
        root.Children.Add(onTop);
        Host.InvalidateLayout();
    }

    /// <summary>A press is not heard while the page is locked. Letting go is: what was pressed before may not hang.</summary>
    private bool IsLockedOut(WindowEvent e) => locked && (e.Kind is WindowEventKind.MouseDown or WindowEventKind.KeyDown or WindowEventKind.TextInput);
}
