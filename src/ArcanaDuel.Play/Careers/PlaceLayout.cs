using System.Text.Json;

namespace ArcanaDuel.Play.Careers;

/// <summary>A road of a place: its middle as a smooth line, and how far it goes to each side.</summary>
public sealed record LaidRoad(string Ground, double Half, IReadOnlyList<(double X, double Z)> Line);

/// <summary>A round piece of ground: a square, or the end of a road.</summary>
public sealed record LaidRound(string Ground, double X, double Z, double R);

/// <summary>Something that stands in a place and is only looked at (or bumped into). <see cref="Stand"/>: face, flat, box or far (docs/career-3d.md).</summary>
/// <param name="Deep">How thick a box is.</param><param name="Solid">Nobody comes nearer than this; 0 = walk through.</param>
public sealed record LaidThing(string Name, double X, double Z, double Turn, double Scale, string Stand, double Deep, double Solid)
{
    /// <summary>The room behind the door in the middle of its front ("in-hat"), or null.</summary>
    public string? Inside { get; init; }
    /// <summary>Who lives there ("trainer-fire", "library", "secret-seller-2"), or null: <see cref="CareerPeople"/>.</summary>
    public string? Home { get; init; }
    /// <summary>A house nobody can go into.</summary>
    public bool Shut { get; init; }
    /// <summary>What kind of body it has: "house" (walls, and a round roof from <see cref="Brim"/> up), "round", "stall" (an awning on posts), "block"; null = what its name says.</summary>
    public string? Body { get; init; }
    /// <summary>How high its roof begins, 0 to 1 of its picture; 0 = found in the picture.</summary>
    public double Brim { get; init; }

    /// <summary>How wide the way to a door is, and how near its front one has to come to be through.</summary>
    public const double DoorWide = 150, DoorNear = 70;

    /// <summary>A point seen from the front of the thing: how far before it, and how far to the side.</summary>
    public (double Out, double Side) From(double x, double z)
    {
        double a = Turn * Math.PI / 180, dx = x - X, dz = z - Z;
        return (dx * Math.Cos(a) + dz * Math.Sin(a) - Deep / 2, dx * Math.Sin(a) - dz * Math.Cos(a));
    }
    public (double X, double Z) Before(double far, double side = 0)
    {
        double a = Turn * Math.PI / 180, o = far + Deep / 2;
        return (X + Math.Cos(a) * o + Math.Sin(a) * side, Z + Math.Sin(a) * o - Math.Cos(a) * side);
    }
}

/// <summary>
/// The ground of a place to walk on in three dimensions (test of 2026-12-25): roads that wind, squares, where everything stands. X goes along the place; whoever walks along it has Z on the right hand.
/// Read from <c>Layouts/&lt;place&gt;.json</c>; a place without one gets a road made from <see cref="CareerWalk"/>'s spots.
/// </summary>
public sealed class PlaceLayout
{
    /// <summary>How far beside a road one can walk.</summary>
    public const double Verge = 260;
    /// <summary>How much longer a place is than the flat one, and how wide its road.</summary>
    public const double Longer = 2.4, RoadWide = 1400;

    private static readonly Dictionary<string, PlaceLayout> Known = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public string Place { get; }
    public IReadOnlyList<LaidRoad> Roads { get; }
    public IReadOnlyList<LaidRound> Rounds { get; }
    public IReadOnlyList<WalkSpot> Spots { get; }
    public IReadOnlyList<LaidThing> Things { get; }
    public (double X, double Z, double Turn) Start { get; }
    /// <summary>In a room: where the one who lives there stands, and looks.</summary>
    public (double X, double Z, double Turn) Person { get; private init; } = (430, 0, 180);
    /// <summary>Everything one can walk on lies in here.</summary>
    public double MinX { get; }
    public double MaxX { get; }
    public double MinZ { get; }
    public double MaxZ { get; }
    /// <summary>It was drawn by hand, not made by code.</summary>
    public bool IsDrawn { get; }

    public static PlaceLayout Of(string place)
    {
        lock (Known)
        {
            if (Known.TryGetValue(place, out var known)) return known;
            using var file = typeof(PlaceLayout).Assembly.GetManifestResourceStream($"layout.{place}.json");
            if (file is null) return Known[place] = Made(place);
            using var text = new StreamReader(file);
            return Known[place] = Read(place, text.ReadToEnd());
        }
    }

    private PlaceLayout(string place, IReadOnlyList<LaidRoad> roads, IReadOnlyList<LaidRound> rounds, IReadOnlyList<WalkSpot> spots, IReadOnlyList<LaidThing> things, (double, double, double) start, bool drawn)
    {
        (Place, Roads, Rounds, Spots, Things, Start, IsDrawn) = (place, roads, rounds, spots.OrderBy(s => s.X).ToArray(), things, start, drawn);
        var ends = roads.SelectMany(r => r.Line.Select(p => (p.X, p.Z, R: r.Half + Verge))).Concat(rounds.Select(r => (r.X, r.Z, R: r.R + Verge))).ToArray();
        if (ends.Length == 0) throw new InvalidDataException($"{place} has no road.");
        (MinX, MaxX) = (ends.Min(e => e.X - e.R), ends.Max(e => e.X + e.R));
        (MinZ, MaxZ) = (ends.Min(e => e.Z - e.R), ends.Max(e => e.Z + e.R));
    }

    // ---- the parts that are coloured one after the other

    /// <summary>Where the colours end at first, and after each spell that colours the next part; the last one is past everything. Nothing one can use stands where the wizard stops before them.</summary>
    public IReadOnlyList<double> Parts => _parts ??= MakeParts();
    private double[]? _parts;
    private const int PartCount = 5;

    private double[] MakeParts()
    {
        var spots = Spots.Where(s => s is not { Kind: SpotKind.Exit, Number: > 0 }).ToArray();
        // The way in and the landmark with the world door belong to the first part, so the way out is always in colour.
        double from = Math.Max(Start.X, 420), end = spots.Length > 0 ? spots[^1].X : MaxX;
        double Free(double edge) => spots.Length == 0 ? CareerWalk.Reach : Math.Min(CareerWalk.Reach + 40, spots.Min(s => Math.Abs(s.X - (edge - CareerWalk.Before))));
        return Enumerable.Range(1, PartCount - 1).Select(i => from + (end - from) * i / PartCount)
            .Select(wanted => Enumerable.Range(-20, 41).Select(k => wanted + k * 40).OrderByDescending(x => Math.Round(Free(x))).ThenBy(x => Math.Abs(x - wanted)).First())
            .Append(MaxX + 9000).ToArray();
    }

    /// <summary>How far a round house goes from front to back, for one unit of the round ground it stands on.</summary>
    private const double RoundDeep = 1.2;

    // ---- the ground

    /// <summary>How far a point is from the edge of the roads: below 0 on a road, above 0 beside it.</summary>
    public double Edge(double x, double z) => Nearest(x, z).Edge;

    /// <summary>What is under the feet there: the ground of a road, or grass; in a house its floor.</summary>
    public string GroundAt(double x, double z) => Nearest(x, z) is { Edge: < 0 } on ? on.Ground : !CareerWalk.IsRoom(Place) ? "grass" : Place switch { "in-castle" or "in-teapot" => "stones", "in-barn" or "in-bigtop" => "sand", _ => "wood" };

    /// <summary>The house whose door is right there, or null.</summary>
    public LaidThing? DoorAt(double x, double z)
    {
        foreach (var t in Things)
            if (t.Inside is not null && t.From(x, z) is var (o, side) && o < LaidThing.DoorNear && o > -60 && Math.Abs(side) <= LaidThing.DoorWide + 1) return t;
        return null;
    }

    /// <summary>The nearest road or square: how far its edge is, the point of its middle, and how far it goes from there.</summary>
    private (double Edge, double X, double Z, double Half, string Ground) Nearest(double x, double z)
    {
        (double Edge, double X, double Z, double Half, string Ground) best = (double.MaxValue, 0, 0, 0, "grass");
        foreach (var r in Rounds)
        {
            double edge = Math.Sqrt((x - r.X) * (x - r.X) + (z - r.Z) * (z - r.Z)) - r.R;
            if (edge < best.Edge) best = (edge, r.X, r.Z, r.R, r.Ground);
        }
        foreach (var road in Roads)
        {
            var line = road.Line;
            for (int i = 1; i < line.Count; i++)
            {
                var (a, b) = (line[i - 1], line[i]);
                double dx = b.X - a.X, dz = b.Z - a.Z, t = Math.Clamp(((x - a.X) * dx + (z - a.Z) * dz) / Math.Max(1e-9, dx * dx + dz * dz), 0, 1), px = a.X + t * dx, pz = a.Z + t * dz;
                double edge = Math.Sqrt((x - px) * (x - px) + (z - pz) * (z - pz)) - road.Half;
                if (edge < best.Edge) best = (edge, px, pz, road.Half, road.Ground);
            }
        }
        return best;
    }

    /// <summary>The ways to the doors: how far each goes out from the front, until there is free ground.</summary>
    private (LaidThing House, double Far)[] Lanes => _lanes ??= Things.Where(t => t.Inside is not null).Select(t =>
    {
        double far = 0;
        while (far < 1200 && !new[] { -1.0, 0, 1 }.All(s => t.Before(far, s * LaidThing.DoorWide) is var (x, z) && IsFree(x, z))) far += 10;
        return (t, far);
    }).ToArray();
    private (LaidThing, double)[]? _lanes;

    private bool IsFree(double x, double z) => Edge(x, z) <= Verge && Things.All(t => t.Solid <= 0 || (x - t.X) * (x - t.X) + (z - t.Z) * (z - t.Z) >= t.Solid * t.Solid);

    /// <summary>As <see cref="Hold(double,double)"/> for somebody who walks that way. A door can be walked up to: a lane as wide as the door goes to it, over the end of the ground and through the round ground of its house.
    /// Who walks to the house is taken into the lane, who only comes past slides on along the house.</summary>
    public (double X, double Z) Walk(double x, double z, double dx, double dz)
    {
        if (Lanes.Length == 0 || IsFree(x, z)) return Hold(x, z);
        foreach (var (t, far) in Lanes)
        {
            if (Math.Abs(t.X - x) + Math.Abs(t.Z - z) > far + t.Solid * 2 + 400) continue;
            var (o, side) = t.From(x, z);
            // The way to a door is a funnel: far out it is wide, at the door as wide as the door.
            double wide = LaidThing.DoorWide + .8 * Math.Max(0, o - LaidThing.DoorNear);
            if (o <= -60 || o >= far || Math.Abs(side) >= wide + 40) continue;
            if (Math.Abs(side) > LaidThing.DoorWide && Things.Any(other => !ReferenceEquals(other, t) && other.Solid > 0 && (x - other.X) * (x - other.X) + (z - other.Z) * (z - other.Z) < other.Solid * other.Solid)) continue;
            var lane = t.Before(Math.Max(o, 8), Math.Clamp(side, -wide, wide));
            double a = t.Turn * Math.PI / 180, to = -(dx * Math.Cos(a) + dz * Math.Sin(a)), half = Math.Sqrt(dx * dx + dz * dz) * .4;
            if (to > half) return lane;
            var held = Hold(x, z);
            return Far(held) < Far(lane) ? held : lane;
        }
        return Hold(x, z);
        double Far((double X, double Z) p) => (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z);
    }

    /// <summary>The house somebody walks into who stands before its front, looks that way and can not go on: the whole front leads in, not only the door (user, 2026-12-27). Null = none.</summary>
    public LaidThing? Entrance(double x, double z, double dx, double dz)
    {
        if (IsFree(x + dx * 60, z + dz * 60)) return null;
        foreach (var (t, far) in Lanes)
        {
            var (o, side) = t.From(x, z);
            double a = t.Turn * Math.PI / 180;
            if (o > -60 && o < far + 80 && Math.Abs(side) <= Math.Max(t.Solid, LaidThing.DoorWide + 40) && -(dx * Math.Cos(a) + dz * Math.Sin(a)) > .7) return t;
        }
        return null;
    }

    /// <summary>The nearest point one can stand on: near a road, and not inside a thing.</summary>
    public (double X, double Z) Hold(double x, double z)
    {
        for (int round = 0; round < 3; round++)
        {
            foreach (var t in Things)
            {
                if (t.Solid <= 0) continue;
                double ox = x - t.X, oz = z - t.Z, away = Math.Sqrt(ox * ox + oz * oz);
                if (away >= t.Solid) continue;
                if (away < 1) (ox, oz, away) = (-1, 0, 1);
                (x, z) = (t.X + ox / away * t.Solid, t.Z + oz / away * t.Solid);
            }
            var on = Nearest(x, z);
            if (on.Edge <= Verge + 1e-6) continue;
            double far = on.Edge + on.Half, k = (on.Half + Verge) / far;
            (x, z) = (on.X + (x - on.X) * k, on.Z + (z - on.Z) * k);
        }
        // Squeezed between a thing and the end of the ground: it comes out on the side of the road.
        foreach (var t in Things)
        {
            if (t.Solid <= 0 || (x - t.X) * (x - t.X) + (z - t.Z) * (z - t.Z) >= (t.Solid - 1e-3) * (t.Solid - 1e-3)) continue;
            var road = Nearest(t.X, t.Z);
            double rx = road.X - t.X, rz = road.Z - t.Z, far = Math.Sqrt(rx * rx + rz * rz);
            return far < 1 ? (t.X - t.Solid, t.Z) : (t.X + rx / far * t.Solid, t.Z + rz / far * t.Solid);
        }
        return (x, z);
    }

    // ---- the way after a click

    private const double Field = 100;
    private bool[,]? _open;

    /// <summary>The ground in fields of 100: where one walks without touching an edge or a thing. Made when it is first asked for.</summary>
    private bool[,] Open()
    {
        if (_open is { } made) return made;
        int wide = (int)Math.Ceiling((MaxX - MinX) / Field), deep = (int)Math.Ceiling((MaxZ - MinZ) / Field);
        var solid = Things.Where(t => t.Solid > 0).ToArray();
        var open = new bool[wide, deep];
        Parallel.For(0, wide, i =>
        {
            double x = MinX + (i + .5) * Field;
            var near = solid.Where(t => Math.Abs(t.X - x) < t.Solid + 30).ToArray();
            for (int j = 0; j < deep; j++)
            {
                double z = MinZ + (j + .5) * Field;
                open[i, j] = Edge(x, z) < Verge - 60 && !near.Any(t => (t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z) < (t.Solid + 30) * (t.Solid + 30));
            }
        });
        return _open = open;
    }

    /// <summary>The corners of a short way from one point to another, along the roads and round what stands there. The last one is the goal; when no way leads there, it is the only one.</summary>
    public IReadOnlyList<(double X, double Z)> Way(double fromX, double fromZ, double toX, double toZ)
    {
        var open = Open();
        int wide = open.GetLength(0), deep = open.GetLength(1);
        bool Free(int i, int j) => i >= 0 && j >= 0 && i < wide && j < deep && open[i, j];
        (int I, int J) At(double x, double z) => ((int)Math.Floor((x - MinX) / Field), (int)Math.Floor((z - MinZ) / Field));
        (double X, double Z) Middle((int I, int J) f) => (MinX + (f.I + .5) * Field, MinZ + (f.J + .5) * Field);
        bool Clear((double X, double Z) a, (double X, double Z) b)
        {
            int steps = (int)Math.Ceiling(Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z)) / 40);
            for (int s = 0; s <= steps; s++)
            {
                double t = steps == 0 ? 0 : (double)s / steps;
                var f = At(a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t);
                if (!Free(f.I, f.J)) return false;
            }
            return true;
        }
        (int I, int J)? Nearest(double x, double z)
        {
            var f = At(x, z);
            (int, int)? best = null;
            double least = double.MaxValue;
            for (int i = f.I - 6; i <= f.I + 6; i++)
                for (int j = f.J - 6; j <= f.J + 6; j++)
                    if (Free(i, j) && Middle((i, j)) is var m && (m.X - x) * (m.X - x) + (m.Z - z) * (m.Z - z) is var away && away < least) (best, least) = ((i, j), away);
            return best;
        }

        var goal = new[] { (toX, toZ) };
        if (Clear((fromX, fromZ), (toX, toZ)) || Nearest(fromX, fromZ) is not { } start || Nearest(toX, toZ) is not { } end) return goal;
        var cost = new double[wide, deep];
        var from = new (int I, int J)[wide, deep];
        var next = new PriorityQueue<(int I, int J), double>();
        double Left((int I, int J) f) => Math.Sqrt((f.I - end.I) * (f.I - end.I) + (f.J - end.J) * (f.J - end.J));
        cost[start.I, start.J] = 1;
        next.Enqueue(start, Left(start));
        while (next.TryDequeue(out var f, out _) && f != end)
            for (int di = -1; di <= 1; di++)
                for (int dj = -1; dj <= 1; dj++)
                {
                    var g = (I: f.I + di, J: f.J + dj);
                    if (di == 0 && dj == 0 || !Free(g.I, g.J) || !Free(g.I, f.J) || !Free(f.I, g.J)) continue;       // not across the corner of a thing
                    double c = cost[f.I, f.J] + (di != 0 && dj != 0 ? Math.Sqrt(2) : 1);
                    if (cost[g.I, g.J] > 0 && cost[g.I, g.J] <= c) continue;
                    (cost[g.I, g.J], from[g.I, g.J]) = (c, f);
                    next.Enqueue(g, c + Left(g));
                }
        if (cost[end.I, end.J] == 0) return goal;

        var fields = new List<(double X, double Z)>();
        for (var f = end; f != start; f = from[f.I, f.J]) fields.Add(Middle(f));
        fields.Add(Middle(start));
        fields.Reverse();
        // Only the corners: from each the farthest field that is seen from it.
        var way = new List<(double X, double Z)> { fields[0] };
        for (int at = 0; at < fields.Count - 1;)
        {
            int to = fields.Count - 1;
            while (to > at + 1 && !Clear(fields[at], fields[to])) to--;
            way.Add(fields[at = to]);
        }
        way.Add((toX, toZ));
        return way;
    }

    /// <summary>The middle of the main road where it passes this X.</summary>
    public double MiddleAt(double x)
    {
        var line = Roads.Count > 0 ? Roads[0].Line : new[] { (Rounds[0].X, Rounds[0].Z) };
        var before = line[0];
        foreach (var p in line)
        {
            if (p.X >= x) return p.X - before.X < 1 ? p.Z : before.Z + (p.Z - before.Z) * (x - before.X) / (p.X - before.X);
            before = p;
        }
        return before.Z;
    }

    /// <summary>In front of a thing, looking at it: where a wizard stands that comes from it.</summary>
    public (double X, double Z, double Turn) Before(WalkSpot spot, double away = 330)
    {
        double turn = spot.Turn * Math.PI / 180;
        var (x, z) = Hold(spot.X + Math.Cos(turn) * away, spot.Z + Math.Sin(turn) * away);
        return (x, z, spot.Turn + 180);
    }

    // ---- a smooth line

    /// <summary>A smooth line through some points, in pieces of about 120.</summary>
    public static IReadOnlyList<(double X, double Z)> Smooth(IReadOnlyList<(double X, double Z)> p)
    {
        if (p.Count < 2) return p;
        var line = new List<(double, double)> { p[0] };
        for (int i = 0; i + 1 < p.Count; i++)
        {
            (double X, double Z) a, b, c, d;
            (a, b, c, d) = (i > 0 ? p[i - 1] : (2 * p[0].X - p[1].X, 2 * p[0].Z - p[1].Z), p[i], p[i + 1], i + 2 < p.Count ? p[i + 2] : (2 * p[i + 1].X - p[i].X, 2 * p[i + 1].Z - p[i].Z));
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((c.X - b.X) * (c.X - b.X) + (c.Z - b.Z) * (c.Z - b.Z)) / 120));
            for (int s = 1; s <= steps; s++)
            {
                double t = (double)s / steps;
                double On(double e, double f, double g, double h) => .5 * (2 * f + (g - e) * t + (2 * e - 5 * f + 4 * g - h) * t * t + (3 * f - e - 3 * g + h) * t * t * t);
                line.Add((On(a.X, b.X, c.X, d.X), On(a.Z, b.Z, c.Z, d.Z)));
            }
        }
        return line;
    }

    // ---- from a file

    private sealed record RoadText(string? Ground, double Wide, double[][] Points);
    private sealed record RoundText(string? Ground, double X, double Z, double R);
    private sealed record SpotText(string Kind, int Number, double X, double Z, double Turn, double? Scale);
    private sealed record ThingText(string Name, double X, double Z, double Turn, double? Scale, string? Stand, double Deep, double Solid, string? Inside, string? Body, double Brim, string? Home, bool Shut);
    private sealed record PlaceText(RoadText[]? Roads, RoundText[]? Rounds, double[]? Start, SpotText[]? Spots, ThingText[]? Things, double[]? Person);

    /// <summary>Reads a drawn place. Spots it leaves out stand where the code puts them, beside its own road.</summary>
    public static PlaceLayout Read(string place, string json)
    {
        var text = JsonSerializer.Deserialize<PlaceText>(json, Json) ?? throw new InvalidDataException($"The layout of {place} is empty.");
        var roads = (text.Roads ?? Array.Empty<RoadText>()).Select(r => new LaidRoad(r.Ground ?? "stones", (r.Wide > 0 ? r.Wide : RoadWide) / 2, Smooth(r.Points.Select(p => (p[0], p[1])).ToArray()))).ToArray();
        var rounds = (text.Rounds ?? Array.Empty<RoundText>()).Select(r => new LaidRound(r.Ground ?? "stones", r.X, r.Z, r.R)).ToArray();
        var spots = new List<WalkSpot>();
        foreach (var old in CareerWalk.Flat(place))
        {
            var own = text.Spots?.FirstOrDefault(s => string.Equals(s.Kind, old.Kind.ToString(), StringComparison.OrdinalIgnoreCase) && s.Number == old.Number);
            if (own is not null) spots.Add(old with { X = own.X, Z = own.Z, Turn = own.Turn, Scale = own.Scale ?? old.Scale });
        }
        // The enemies on the street of an arc are only in its drawing.
        if (!CareerWalk.IsRoom(place) && CareerMap.For(place).Kind == PlaceKind.Arc)
            spots.AddRange((text.Spots ?? Array.Empty<SpotText>()).Where(s => string.Equals(s.Kind, nameof(SpotKind.Enemy), StringComparison.OrdinalIgnoreCase) && s.Number < CareerLevels.ArcSpots)
                .Select(s => new WalkSpot(SpotKind.Enemy, s.Number, s.X, s.Z, s.Scale ?? 1) { Turn = s.Turn }));
        var things = (text.Things ?? Array.Empty<ThingText>()).Select(t => new LaidThing(t.Name, t.X, t.Z, t.Turn, t.Scale ?? 1, t.Stand ?? "face", t.Deep > 0 || t.Body != "round" || t.Inside is null ? t.Deep : t.Solid * RoundDeep, t.Solid) { Inside = t.Inside, Body = t.Body, Brim = t.Brim, Home = t.Home, Shut = t.Shut && t.Inside is null }).ToArray();
        // Whoever has a house is in it.
        bool Lives(WalkSpot s) => things.Any(t => t.Inside is not null && CareerPeople.Same(CareerPeople.Of(t.Home, place), s));
        spots.RemoveAll(Lives);
        var start = text.Start is { Length: >= 2 } s0 ? (s0[0], s0[1], s0.Length > 2 ? s0[2] : 0) : (300.0, roads.Length > 0 ? roads[0].Line[0].Z : rounds[0].Z, 0.0);
        var person = text.Person is { Length: >= 3 } p0 ? (p0[0], p0[1], p0[2]) : (430.0, 0.0, 180.0);
        var laid = new PlaceLayout(place, roads, rounds, spots, things, start, true) { Person = person };
        if (CareerWalk.IsRoom(place)) return laid;
        var rest = CareerWalk.Flat(place).Where(o => !Lives(o) && spots.All(s => s.Kind != o.Kind || s.Number != o.Number)).Select(o => Beside(o, laid.MiddleAt, roads.Length > 0 ? roads[0].Half : RoadWide / 2));
        return WithFarDoor(new PlaceLayout(place, roads, rounds, spots.Concat(rest).ToArray(), things, start, true));
    }

    // ---- made by code

    /// <summary>A road that winds past everything that stands in the flat place.</summary>
    public static PlaceLayout Made(string place)
    {
        int number = CareerMap.All.TakeWhile(p => p.Id != place).Count();
        bool square = CareerMap.For(place).Kind == PlaceKind.Square;
        double bend = square ? 260 : 900, phase = number * 1.7, end = CareerWalk.Wide * Longer;
        double Middle(double x) => bend * Math.Sin(x / 2300 + phase) + bend * .45 * Math.Sin(x / 1130 + phase * 2) - bend * Math.Sin(phase) - bend * .45 * Math.Sin(phase * 2);
        var points = Enumerable.Range(0, 15).Select(i => (X: i * end / 14, Z: Middle(i * end / 14))).ToArray();
        var road = new LaidRoad(CareerMap.For(place).Kind == PlaceKind.Arc ? "wood" : "stones", (square ? RoadWide * 1.25 : RoadWide) / 2, Smooth(points));
        var spots = CareerWalk.Flat(place).Select(s => Beside(s, Middle, road.Half)).ToArray();
        var rounds = spots.Where(s => s.Kind == SpotKind.Boss).Select(s => new LaidRound(road.Ground, s.X, s.Z, 1150)).Append(new LaidRound(road.Ground, 300, Middle(300), square ? 1300 : 950)).ToArray();
        return WithFarDoor(new PlaceLayout(place, new[] { road }, rounds, spots, Array.Empty<LaidThing>(), (420, Middle(420), 0), false));
    }

    /// <summary>The same place with a second world door, where the boss is: it opens when the boss is beaten, so nobody has to walk all the way back.</summary>
    private static PlaceLayout WithFarDoor(PlaceLayout laid)
    {
        if (laid.Spots.FirstOrDefault(s => s.Kind == SpotKind.Boss) is not { } boss) return laid;
        var best = (Score: double.MaxValue, X: boss.X, Z: boss.Z);
        for (int ring = 0; ring < 4; ring++)
            for (int i = 0; i < 16; i++)
            {
                // Behind the boss first, then further and further round.
                double turn = (i + 1) / 2 * 22.5 * (i % 2 == 0 ? 1 : -1), a = (boss.Turn + 180 + turn) * Math.PI / 180, r = 620 + ring * 90;
                var (x, z) = (boss.X + Math.Cos(a) * r, boss.Z + Math.Sin(a) * r);
                var (hx, hz) = laid.Hold(x, z);
                double moved = Math.Abs(hx - x) + Math.Abs(hz - z), close = laid.Spots.Where(s => s.Kind != SpotKind.Boss).Min(s => Math.Sqrt((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z)));
                double score = moved * 10 + Math.Max(0, 500 - close) * 4 + Math.Max(0, laid.Edge(x, z) + 120) * 3 + Math.Abs(turn) + ring * 20;
                if (score < best.Score) best = (score, x, z);
            }
        double look = Math.Atan2(boss.Z - best.Z, boss.X - best.X) * 180 / Math.PI;
        return new PlaceLayout(laid.Place, laid.Roads, laid.Rounds, laid.Spots.Append(new WalkSpot(SpotKind.Exit, 1, best.X, best.Z) { Turn = look }).ToArray(), laid.Things, laid.Start, laid.IsDrawn);
    }

    /// <summary>A spot of the flat place on or beside a road: enemies on it, left and right in turn, what one uses at its edge and looking at it.</summary>
    private static WalkSpot Beside(WalkSpot flat, Func<double, double> middle, double half)
    {
        double x = flat.X * Longer, side = flat.Number % 2 == 0 ? -1 : 1;
        double off = flat.Kind switch
        {
            SpotKind.Enemy => side * (120 + 90 * (flat.Number % 3)),
            SpotKind.Boss => 0,
            SpotKind.Chest => (flat.Number == CareerDuels.Branches[1] ? 1 : -1) * (half - 40),
            SpotKind.Bazaar or SpotKind.Decks or SpotKind.Library => half - 60,
            SpotKind.Trainer => side * (half - 60),
            SpotKind.Hidden => half + 130,
            SpotKind.Exit => -(half - 120),
            _ => -(half - 60),
        };
        return flat with { X = x, Z = middle(x) + off, Turn = flat.Kind is SpotKind.Enemy or SpotKind.Boss ? 180 : off < 0 ? 90 : 270 };
    }
}
