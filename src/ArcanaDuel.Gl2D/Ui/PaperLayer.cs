using System;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>One of the layers of a page of the new look: where nothing stands on it, the mouse reaches the layer below, as through a WPF canvas without a ground.</summary>
internal sealed class PaperLayer : Border
{
    public override Element? HitTest(Point p) => base.HitTest(p) is { } hit && !ReferenceEquals(hit, this) && !ReferenceEquals(hit, Child) && hit is not Canvas ? hit : null;

    /// <summary>A part in the largest size that fits its place.</summary>
    public static PartScale Fit(Element part) => new(part, (room, natural) => Math.Min(room.Width / Math.Max(1, natural.Width), room.Height / Math.Max(1, natural.Height))) { Centre = true };

    /// <summary>Where a part stands on the screen, through everything that makes it larger or smaller.</summary>
    public static Rect OnScreen(Element part, Rect at)
    {
        for (var on = part; on.Parent is { } up; on = up)
            if (up is PartScale scale)
            {
                var (o, k) = (on.RenderBounds, scale.Factor);
                at = new Rect(o.X + (at.X - o.X) * k, o.Y + (at.Y - o.Y) * k, at.Width * k, at.Height * k);
            }
        return at;
    }
}
