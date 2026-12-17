using System.Windows;
using System.Windows.Media;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>[P4.1] Every doodle <see cref="GearLooks"/> can name (<c>gearpart.*</c>) reads under the real drawing code (a typo in a path or a colour token would only show once a piece is drawn), makes
/// something, and stays where its kind belongs: silhouettes in the card frame, trims/gems/emblems small round 0 0.</summary>
public class GearPartDoodleTests
{
    private static Rect BoundsOf(string name)
    {
        var parts = Doodles.Parts(name, "#5b4a8a", Matrix.Identity);
        Assert.NotNull(parts);
        Assert.NotEmpty(parts!);
        return parts.Select(p => p.Shape.Bounds).Aggregate(Rect.Union);
    }

    [Fact]
    public void Every_gear_part_reads_and_stays_in_its_frame() => Sta.Run(() =>
    {
        foreach (string name in GearLooks.AllPartNames())
        {
            Rect b = BoundsOf(name);
            if (name.StartsWith("gearpart.trim.", StringComparison.Ordinal))
                Assert.True(b.Left >= -18 && b.Right <= 18 && b.Top >= -8 && b.Bottom <= 8, $"{name}: {b}");
            else if (name.StartsWith("gearpart.gem.", StringComparison.Ordinal))
                Assert.True(b.Left >= -10 && b.Right <= 10 && b.Top >= -10 && b.Bottom <= 10, $"{name}: {b}");
            else if (name.StartsWith("gearpart.emblem.", StringComparison.Ordinal))
                Assert.True(b.Left >= -24 && b.Right <= 24 && b.Top >= -24 && b.Bottom <= 24, $"{name}: {b}");
            else
                Assert.True(b.Left >= 0 && b.Top >= 0 && b.Right <= Doodles.FrameWidth && b.Bottom <= Doodles.FrameHeight, $"{name}: {b}");
        }
    });
}
