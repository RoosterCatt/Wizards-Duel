using System.Globalization;
using System.Text;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Play.Careers;

namespace ArcanaDuel.App.Logic.Career;

/// <summary>Where the islands lie on the map of all worlds and which roads are drawn (user, 2026-12-29: their own map was a rough draft that shows how one goes on). The way winds from the square at the top left to the last arc:
/// arcs 1 and 2 in the upper row, back through arc 3 in the middle, arcs 4 and 5 below. What opens what is only in <see cref="CareerMap"/>.</summary>
internal static class CareerIslands
{
    private static readonly Dictionary<string, (double X, double Y)> Places = new()
    {
        [CareerMap.Square] = (.06, .19),
        ["freezer-fjord"] = (.25, .06), ["toaster-peak"] = (.25, .32), ["arc-1"] = (.45, .22),
        ["rusty-fairground"] = (.45, .02), ["prop-attic"] = (.66, .06), ["bathtub-bay"] = (.66, .32), ["arc-2"] = (.92, .19),
        ["teapot-terrace"] = (.51, .47), ["salad-garden"] = (.70, .60), ["snoozing-hollow"] = (.72, .86), ["arc-3"] = (.48, .70),
        ["sandbox-desert"] = (.27, .57), ["hand-me-down-market"] = (.08, .43), ["crooked-fence-farm"] = (.46, .97),
        ["arc-4"] = (.26, .92), ["penny-wish-fountain"] = (.08, .95), ["arc-5"] = (.08, .655),
    };

    public static (double X, double Y) Of(CareerPlace place) => Places.TryGetValue(place.Id, out var at) ? at : (place.X, place.Y);

    /// <summary>The roads: from a place to one it helps to open. A need that another need has already (arc 1 for arc 2, whose islands wait for arc 1 themselves) gets no road of its own.</summary>
    public static IReadOnlyList<(CareerPlace From, CareerPlace To)> Roads { get; } = CareerMap.All
        .SelectMany(p => p.Needs.Where(n => !p.Needs.Any(other => other != n && Behind(other, n))).Select(n => (CareerMap.For(n), p)))
        // The two first islands are open from the start: a road leads there from the square.
        .Concat(CareerMap.All.Where(p => p.Kind != PlaceKind.Square && p.Needs.Count == 0).Select(p => (CareerMap.For(CareerMap.Square), p))).ToArray();

    /// <summary>One can not come to <paramref name="place"/> without <paramref name="need"/>.</summary>
    private static bool Behind(string place, string need) => CareerMap.For(place).Needs.Any(n => n == need || Behind(n, need));

    /// <summary>A road from the edge of one island to that of the other, with a point that says where it goes; dashes lead to an island one may leave out.</summary>
    public static void Road(IBoard on, double ax, double ay, double ar, double bx, double by, double br, string colour, double wide, bool dashes, bool lit)
    {
        double length = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
        if (length < ar + br + 30) return;
        double ux = (bx - ax) / length, uy = (by - ay) / length, under = uy < -.8 ? 46 : 0, head = wide * 2.4, from = ar + 8, to = length - br - 9 - under;            // a road from below ends under the name
        string At(double along, double beside = 0) => string.Create(CultureInfo.InvariantCulture, $"{ax + ux * along - uy * beside:0.0} {ay + uy * along + ux * beside:0.0}");
        var path = new StringBuilder();
        if (!dashes) path.Append(CultureInfo.InvariantCulture, $"M{At(from)} L{At(to - head)}");
        else for (double s = from; s < to - head - 6; s += 24) path.Append(CultureInfo.InvariantCulture, $"M{At(s)} L{At(Math.Min(to - head, s + 12))} ");
        string point = $"M{At(to)} L{At(to - head * 1.5, head)} L{At(to - head * 1.5, -head)} Z";
        string edge = lit ? "#fffbe0" : ArtColours.WildInk;
        on.Shape(path.ToString(), null, edge, wide + (lit ? 10 : 5));
        on.Shape(point, colour, edge, lit ? 10 : 5);
        on.Shape(path.ToString(), null, colour, wide);
        on.Shape(point, colour);
    }
}
