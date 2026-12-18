using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>[item 5] Where a piece of gear's hover tip stands and how long it may be: plain numbers both UIs (WPF and Gl2D) take, so the two games place and trim the tip the same way. It decides
/// no words (those are <see cref="GearText"/>): only the room the tip takes. The tip stands beside the item it is about (on the right, else on the left), so it never lies over the pointer, and it
/// is kept inside the screen: a piece with more lines than the screen holds is cut with "and N more" (the tile's own cut).</summary>
public static class GearTipLayout
{
    /// <summary>The empty strip kept between the tip and the item it is about.</summary>
    public const double Gap = 6;

    /// <summary>The empty strip kept between the tip and the edge of the screen.</summary>
    public const double ScreenMargin = 6;

    /// <summary>The most characters of a name a tip shows; a longer name ends in an ellipsis. (Every name of the starter pack is shorter, so no word of it is cut.)</summary>
    public const int NameMax = 36;

    /// <summary>The name as the tip says it: as it is, or its first <see cref="NameMax"/> - 1 characters and an ellipsis when it is longer.</summary>
    public static string TipName(string name) =>
        name.Length <= NameMax ? name : name[..(NameMax - 1)].TrimEnd() + "\u2026";

    /// <summary>The most height a tip may have on a screen <paramref name="screenHeight"/> high.</summary>
    public static double MaxHeight(double screenHeight) => Math.Max(0, screenHeight - 2 * ScreenMargin);

    /// <summary>How many lines <see cref="GearText"/> has for a piece below its name and slot: each stat, the deck line, each item card (what the tile cuts at <c>lines</c>).</summary>
    public static int RowCount(Gear piece, ContentPack pack) =>
        GearText.Stats(piece).Count + (GearText.DeckLine(piece) is null ? 0 : 1) + GearText.Cards(piece, pack).Count;

    /// <summary>The top left corner for a tip <paramref name="tw"/> x <paramref name="th"/> about the item at (<paramref name="ax"/>, <paramref name="ay"/>) sized <paramref name="aw"/> x <paramref name="ah"/>, on a
    /// screen at (<paramref name="sx"/>, <paramref name="sy"/>) sized <paramref name="sw"/> x <paramref name="sh"/> (all in one space). It stands at the item's top, on the right of it, else on the left; when
    /// neither side has the width, below it, else above it. Every one of those lies clear of the item, so the pointer (which is on the item) is never under the tip. Only when nothing is clear (an item
    /// as wide as the screen) is it kept on the screen at the side with more room, and then it may reach over the item.</summary>
    public static (double X, double Y) Place(double ax, double ay, double aw, double ah, double tw, double th, double sx, double sy, double sw, double sh)
    {
        double left = sx + ScreenMargin, top = sy + ScreenMargin, right = sx + sw - ScreenMargin, bottom = sy + sh - ScreenMargin;
        double y = Clamp(ay, top, bottom - th);
        double x = ax + aw + Gap;
        if (x + tw <= right) return (x, y);
        x = ax - Gap - tw;
        if (x >= left) return (x, y);
        double across = Clamp(ax + (aw - tw) / 2, left, right - tw);
        double below = ay + ah + Gap;
        if (below + th <= bottom) return (across, below);
        double above = ay - Gap - th;
        if (above >= top) return (across, above);
        return right - (ax + aw) >= ax - left ? (Clamp(ax + aw + Gap, left, right - tw), y) : (Clamp(ax - Gap - tw, left, right - tw), y);
    }

    private static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(v, hi));
}
