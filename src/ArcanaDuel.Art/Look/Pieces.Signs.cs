using static ArcanaDuel.Art.Look.PenBox;

namespace ArcanaDuel.Art.Look;

/// <summary>
/// The signs that go round a wizard in a duel (user, 2026-12-24: the ward, the trap or the charm itself in the colour of its school as before the new look, without the round school mark, with a
/// gold trim when a treasure card brought it). They are drawn <see cref="SignSize"/> from the middle to the edge.
/// </summary>
public static partial class Pieces
{
    /// <summary>The edge of what a treasure card brought.</summary>
    public const string TreasureEdge = "#ffb300";

    /// <summary>The edge of what an enchant of this school made stronger. The sun's own colour is too near the gold of a treasure card, so it is a deeper orange (user, 2026-12-24).</summary>
    public static string BoostedEdge(string school) => school == "sun" ? "#ff6a00" : ArtColours.School(school) ?? "";

    /// <summary>From the middle of a sign to its edge. The shapes below are 18; they are drawn larger, so that the outline and the paper edge are not too heavy for something this small.</summary>
    public const double SignSize = 18 * Larger;
    private const double Larger = 1.75;

    /// <summary>What is for any school.</summary>
    private const string AnySchool = "#8a93ac";

    /// <summary>The name of a sign: its shape, the colour of its edge (empty = paper), its schools, and the sign that stands in it instead of the school's.</summary>
    /// <param name="shape"><c>ward trap blade weakness prism flame charm</c>, or <c>as</c> for the sign <paramref name="inside"/> alone.</param>
    public static string SignName(string shape, string edge, IEnumerable<string> schools, string inside = "") => $"ui/sign/{shape}/{edge}/{string.Join('+', schools)}/{inside}";

    private static readonly (double X, double Y)[]
        WardShape = Bent((-17, -14), (-7, -13), (0, -19), (7, -13), (17, -14), (20, 8), (0, 20), (-20, 8), (-17, -14)),
        FlameShape = Bent((2, -21), (5, -11), (12, -5), (19, 2), (17, 10), (13, 20), (0, 20), (-15, 20), (-17, 8), (-18, 0), (-11, -8), (-9, -2), (-5, -3), (-4, -14), (2, -21)),
        TrapShape = Enumerable.Range(0, 18).Select(i => (Math.Sin(i * Math.PI / 9) * (i % 2 == 0 ? 21.5 : 14.6), -Math.Cos(i * Math.PI / 9) * (i % 2 == 0 ? 21.5 : 14.6))).ToArray(),
        PrismShape = { (0, -20), (21, 16), (-21, 16) },
        CharmShape = Bent((-17, -12), (-17, -17), (-12, -17), (0, -15), (12, -17), (17, -17), (17, -12), (15, 0), (17, 12), (17, 17), (12, 17), (0, 15), (-12, 17), (-17, 17), (-17, 12), (-15, 0), (-17, -12)),
        BladeShape = { (-6.4, 8), (-6.8, -11), (0, -22), (6.8, -11), (6.4, 8) },
        StumpShape = { (-6.4, 8), (-6.6, -4), (-2, -1), (1, -8), (6.6, -3), (6.4, 8) },
        TipShape = { (-6.6, 7), (-2, 10), (1.4, 4), (6.6, 8), (6.8, -3), (0, -14), (-6.8, -3) };

    private static Shadow SchoolSign(ArtBook book, PenBox pen, string shape, string edge, string schoolWords, string inside)
    {
        pen.At(0, 0, Larger, 0, p => Sign(book, p, shape, schoolWords, inside));
        return new Shadow(2, 3, .35, edge.Length > 0 ? edge : null);
    }

    private static void Sign(ArtBook book, PenBox p, string shape, string schoolWords, string inside)
    {
        var schools = schoolWords.Split('+', StringSplitOptions.RemoveEmptyEntries).Where(s => ArtColours.School(s) is not null).ToArray();
        var colours = schools.Length == 0 ? new[] { AnySchool } : schools.Select(s => ArtColours.School(s)!).ToArray();
        switch (shape)
        {
            case "as":
                p.Use(book, "sign." + inside, 0, 0, 1);
                break;
            case "blade":
                p.At(-1, -3, 1, 36, q => Sword(q, BladeShape, colours));
                break;
            case "weakness":
                p.At(-4, -1, .95, 36, q => Sword(q, StumpShape, colours));
                p.At(11, -12, .95, 78, q => Coloured(q, TipShape, colours));
                break;
            default:
                var outline = shape switch { "trap" => TrapShape, "flame" => FlameShape, "prism" => PrismShape, "charm" => CharmShape, _ => WardShape };
                Coloured(p, outline, colours);
                if (inside.Length > 0) p.Use(book, "sign." + inside, 0, 0, .66);
                else Marks(book, p, schools, shape switch { "flame" => 5, "prism" => 5, _ => 0 }, shape is "prism" or "trap" ? .8 : 1);
                break;
        }
    }

    /// <summary>The school's own sign, or a small one in each stripe; a star for any school.</summary>
    private static void Marks(ArtBook book, PenBox p, string[] schools, double y, double size)
    {
        if (schools.Length == 0)
        {
            p.Q("#fff4da", Path(Enumerable.Range(0, 10).Select(i => (Math.Sin(i * Math.PI / 5) * (i % 2 == 0 ? 9.5 : 4.2), y - Math.Cos(i * Math.PI / 5) * (i % 2 == 0 ? 9.5 : 4.2))).ToArray(), true), 1.6);
            return;
        }
        double wide = 30.0 / schools.Length, k = schools.Length switch { 1 => .72, 2 => .46, 3 => .36, _ => .28 } * size;
        for (int i = 0; i < schools.Length; i++)
            if (book.Has("school." + schools[i])) p.Use(book, "school." + schools[i], (i - (schools.Length - 1) / 2.0) * wide * size * .92, y, k);
    }

    private static void Sword(PenBox p, (double X, double Y)[] blade, string[] colours)
    {
        Coloured(p, blade, colours);
        p.F("#ffc61a", "M-12 7 Q0 10 12 7 L12 12 Q0 15 -12 12 Z", 1.5).F("#8a4a22", "M-3 13 L3 13 L3.4 21 L-3.4 21 Z", 1.5);
    }

    /// <summary>A shape in one colour, or in upright stripes, one for each school.</summary>
    private static void Coloured(PenBox p, (double X, double Y)[] shape, string[] colours)
    {
        string whole = Path(shape, true);
        p.F(colours[0], whole, 1.9);
        double left = shape.Min(q => q.X), wide = shape.Max(q => q.X) - left;
        for (int i = 1; i < colours.Length; i++)
            p.Fill(colours[i], Path(RightOf(RightOf(shape, left + wide * i / colours.Length, 1), -(left + wide * (i + 1) / colours.Length), -1), true));
        if (colours.Length > 1) p.Thin(1.9, ArtColours.Ink, whole);
    }

    /// <summary>What of a shape lies at <c>side * x &gt;= from</c>.</summary>
    private static (double X, double Y)[] RightOf((double X, double Y)[] shape, double from, int side)
    {
        var kept = new List<(double, double)>();
        for (int i = 0; i < shape.Length; i++)
        {
            var (a, b) = (shape[i], shape[(i + 1) % shape.Length]);
            double p = side * a.X - from, q = side * b.X - from;
            if (p >= 0) kept.Add(a);
            if (p >= 0 != q >= 0) kept.Add((a.X + (b.X - a.X) * p / (p - q), a.Y + (b.Y - a.Y) * p / (p - q)));
        }
        return kept.ToArray();
    }

    /// <summary>A shape of bent lines as points: the start, then a bending point and an end for each.</summary>
    private static (double X, double Y)[] Bent(params (double X, double Y)[] q)
    {
        var points = new List<(double, double)>();
        for (int i = 0; i + 2 < q.Length; i += 2)
            for (int j = 0; j < 8; j++)
            {
                double t = j / 8.0, u = 1 - t;
                points.Add((u * u * q[i].X + 2 * u * t * q[i + 1].X + t * t * q[i + 2].X, u * u * q[i].Y + 2 * u * t * q[i + 1].Y + t * t * q[i + 2].Y));
            }
        return points.ToArray();
    }
}
