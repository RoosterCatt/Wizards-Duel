using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Art;
using ArcanaDuel.Play.Careers;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>How a cut-out stands: turned to the camera, a sheet that keeps its turn, a thick piece of cardboard, or far behind everything.</summary>
internal enum PaperStand { Face, Flat, Box, Far }

/// <summary>One cut-out of a place, ready to draw. <see cref="Up"/>: how high over the ground its foot is.</summary>
internal sealed record PaperThing(WalkThing Of, float X, float Z, float Up, float Scale, float Turn, PaperStand Stand, float Deep, bool Hangs = false)
{
    /// <summary>What it looks like from behind, or null.</summary>
    public WalkThing? Back { get; init; }
    /// <summary>Only the light of its windows and door, or null: it shines blue when somebody in there has something new.</summary>
    public WalkThing? Light { get; init; }
    /// <summary>Who lives there.</summary>
    public string? Home { get; init; }
    /// <summary>A real body instead of a sheet or cardboard, or null.</summary>
    public PaperBody? Body { get; init; }
    /// <summary>It keeps its turn while the camera goes round it.</summary>
    public bool IsFixed => Body is not null || Stand is PaperStand.Flat or PaperStand.Box;
    /// <summary>The wall of a room: not there for one who looks from outside.</summary>
    public bool IsWall => Of.Name.EndsWith(".wall", StringComparison.Ordinal);
    /// <summary>Units for one point of its picture.</summary>
    public float Point => (float)(Scale / Of.Points);
    public float Wide => Of.Colour.Width * Point;
    public float High => (float)Of.FootY * Point;
    public bool IsLamp => Of.Name.StartsWith("lamp", StringComparison.Ordinal);
}

/// <summary>A place of career mode for <see cref="PaperWorld"/>: where everything stands, the pictures of the ground, how far every bit of ground is from the edge of the road, and the cut sides of the cardboard.
/// Made beside the screen; the last two are kept.</summary>
internal sealed class PaperPlace
{
    /// <summary>Units of the ground for one point of <see cref="Edges"/>.</summary>
    public const float EdgeStep = 16;
    /// <summary>Whether beside the road there is water: shallow as far as one can walk (<see cref="PlaceLayout.Verge"/>), then deep, where nobody gets on (user, 2026-12-30).</summary>
    public bool IsWater => Laid.Place == "bathtub-bay";

    /// <summary>How far a point is from the road. In water the ways to the doors count as near, because one walks there: they are painted shallow.</summary>
    private double Shallow(double x, double z)
    {
        double edge = Laid.Edge(x, z);
        if (!IsWater || edge <= DoorWater) return edge;
        foreach (var (door, far) in _doors ??= Laid.Things.Where(t => t.Inside is not null).Select(t =>
        {
            double o = 0;
            while (o < 1200 && t.Before(o) is var p && Laid.Edge(p.X, p.Z) > DoorWater) o += 20;
            return (t, o);
        }).ToArray())
        {
            var (o, side) = door.From(x, z);
            if (o < -60 || o > far) continue;
            edge = Math.Min(edge, DoorWater + Math.Max(0, Math.Abs(side) - LaidThing.DoorWide - .8 * Math.Max(0, o - LaidThing.DoorNear)));
        }
        return edge;
    }
    private (LaidThing Door, double Far)[]? _doors;
    private const double DoorWater = 150;

    public PlaceLayout Laid { get; }
    public IReadOnlyList<PaperThing> Things { get; }
    public Picture Sky { get; }
    /// <summary>The sky goes all the way round; else it is laid round in mirrored pieces.</summary>
    public bool IsRound { get; }
    public Picture Ground { get; }
    public Picture Road { get; }
    /// <summary>The ponds with the school trees in them: a thing "pond_fire" stands in the middle of one, as wide as nobody comes near (user, 2026-12-26).</summary>
    public IReadOnlyList<(float X, float Z, float R, string School)> Ponds => _ponds ??= Laid.Things.Where(t => t.Name.StartsWith("pond_", StringComparison.Ordinal)).Select(t => ((float)t.X, (float)t.Z, (float)t.Solid - PondRim, t.Name[5..])).ToArray();
    private IReadOnlyList<(float X, float Z, float R, string School)>? _ponds;
    /// <summary>How wide the stones round a pond are.</summary>
    public const float PondRim = 60;
    /// <summary>How far each point is from the edge of the road, in units; below 0 on it.</summary>
    public float[] Edges { get; }
    public int EdgesWide { get; }
    public int EdgesHigh { get; }
    /// <summary>The cut sides of the cardboard of a picture: triangles of x, y in its points (from the foot, up), z -0.5 to 0.5, which way they look, and the colour the picture has there.</summary>
    public IReadOnlyDictionary<WalkThing, float[]> Sides { get; }
    /// <summary>The same sides with the picture of the back going on round the corners, for what has one.</summary>
    public IReadOnlyDictionary<WalkThing, PaperBody> PaintedSides { get; }
    /// <summary>The bodies of the houses, by their front picture.</summary>
    public IReadOnlyDictionary<WalkThing, PaperBody> Bodies { get; private set; } = new Dictionary<WalkThing, PaperBody>();
    /// <summary>Every picture it is drawn with, each once.</summary>
    public IReadOnlyList<Picture> Pictures => _pictures ??= [Sky, Ground, Road, .. Things.Select(t => t.Of.Colour).Concat(Things.Where(t => t.Back is not null).Select(t => t.Back!.Colour)).Concat(Things.Where(t => t.Light is not null && t.Home is not null).Select(t => t.Light!.Colour)).Distinct()];
    private Picture[]? _pictures;
    /// <summary>The colour where ground and sky meet.</summary>
    public Vector3 Haze { get; }

    private static readonly LinkedList<(string Place, Task<PaperPlace> Made)> Kept = new();

    /// <summary>
    /// A place, or null while it is made. The last two are kept (the place one is in and what is behind the next door), and the square always: one comes home from everywhere, and making it again
    /// every time was an empty sheet of two seconds (user, 2026-12-30) and half a GB of working memory.
    /// </summary>
    public static PaperPlace? Of(string place)
    {
        Task<PaperPlace> made;
        lock (Kept)
        {
            var n = Kept.First;
            while (n is not null && n.Value.Place != place) n = n.Next;
            if (n is null)
            {
                n = new LinkedListNode<(string, Task<PaperPlace>)>((place, Task.Run(() => new PaperPlace(place))));
                while (Kept.Count(k => k.Place != CareerMap.Square) > (place == CareerMap.Square ? 2 : 1)) Kept.Remove(Kept.Last(k => k.Place != CareerMap.Square));
            }
            else Kept.Remove(n);
            Kept.AddFirst(n);
            made = n.Value.Made;
        }
        if (NewLook.Wait) made.Wait();
        if (made.IsFaulted) throw new InvalidOperationException($"{place} could not be made.", made.Exception);
        return made.IsCompletedSuccessfully ? made.Result : null;
    }

    private PaperPlace(string place)
    {
        Laid = PlaceLayout.Of(place);
        string id = WalkLook.PictureOf(place);
        // Three large pictures and the things, each read by a helper of its own.
        bool flat = !WalkScene.HasExtras(id);
        var (round, ground, road) = (Task.Run(() => WalkScene.Extra(id, "round.jpg")), Task.Run(() => WalkScene.Extra(id, "ground.jpg")), Task.Run(() => WalkScene.Extra(id, "road.jpg")));
        WalkScene? scene;
        while ((scene = WalkScene.Of(id, flat)) is null) System.Threading.Thread.Sleep(5);
        (Sky, IsRound) = round.Result is { } all ? (all, true) : (scene.Sky!, false);
        // Until there are pictures from straight above, today's floor is pulled flat: grass in front of the road, and the stones of the road.
        Ground = ground.Result ?? scene.FromAbove(905, 1190, CareerWalk.ZOf);
        Road = road.Result ?? scene.FromAbove(1290, 1740, CareerWalk.ZOf);
        var things = Laid.Things.Count > 0 ? Drawn(scene) : Made(scene);
        var sunk = Each(things.Select(t => t.Of).Distinct(), Sunk);
        Things = things.Select(t => t.Stand == PaperStand.Far ? t : t with { Up = t.Up + sunk[t.Of] * t.Point, Hangs = t.Up > 0 }).ToList();

        (EdgesWide, EdgesHigh) = ((int)((Laid.MaxX - Laid.MinX + 800) / EdgeStep) + 1, (int)((Laid.MaxZ - Laid.MinZ + 800) / EdgeStep) + 1);
        var edges = Edges = new float[EdgesWide * EdgesHigh];
        Parallel.For(0, EdgesHigh, Some, z =>
        {
            for (int x = 0; x < EdgesWide; x++) edges[z * EdgesWide + x] = (float)Shallow(Laid.MinX - 400 + x * EdgeStep, Laid.MinZ - 400 + z * EdgeStep);
        });
        Sides = Each(Things.Where(t => t.Body is null && t.Stand is PaperStand.Box or PaperStand.Flat).Select(t => t.Of).Distinct(), Cut);
        var painted = Things.Where(t => t.Body is null && t.Back is not null && t.Stand == PaperStand.Box).DistinctBy(t => t.Of).ToDictionary(t => t.Of);
        PaintedSides = Each(painted.Keys, of => PaperBody.Painted(painted[of].Back!, Sides[of], painted[of].Deep / painted[of].Point, of.Name.StartsWith("stall", StringComparison.Ordinal)));

        long r = 0, g = 0, b = 0;
        int from = (Sky.Height - 12) * Sky.Width * 4;
        for (int i = from; i < Sky.Pixels.Length; i += 4) (b, g, r) = (b + Sky.Pixels[i], g + Sky.Pixels[i + 1], r + Sky.Pixels[i + 2]);
        Haze = new Vector3(r, g, b) / (255f * 12 * Sky.Width);
        if (!flat) WalkScene.Forget(id);
    }

    /// <summary>A place is made by a few helpers at once, beside a game that goes on.</summary>
    private static readonly ParallelOptions Some = new() { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 2, 1, 6) };

    private static Dictionary<TOf, TMade> Each<TOf, TMade>(IEnumerable<TOf> all, Func<TOf, TMade> make) where TOf : notnull
    {
        var of = all.ToArray();
        var made = new TMade[of.Length];
        Parallel.For(0, of.Length, Some, i => made[i] = make(of[i]));
        return of.Select((o, i) => (o, i)).ToDictionary(p => p.o, p => made[p.i]);
    }

    /// <summary>How many rows of a picture are under its foot. In the flat place they lay over the ground; here the ground would hide them, and the thing would look cut off. What swims (a bathtub) stays in its water.</summary>
    private static float Sunk(WalkThing of)
    {
        var p = of.Colour;
        for (int y = p.Height - 1; y > of.FootY; y--)
            for (int x = 0; x < p.Width; x++)
                if (p.Pixels[(y * p.Width + x) * 4 + 3] >= 235) return y - of.FootY > 40 ? 0 : (float)(y - of.FootY);
        return 0;
    }

    private List<PaperThing> Drawn(WalkScene scene)
    {
        var pictures = scene.Stands.Select(s => s.Thing).Distinct().ToArray();
        var known = pictures.Where(k => !k.Name.EndsWith(".back", StringComparison.Ordinal)).ToArray();
        // The number in a name is only which of the same kind it is: "tree2" also finds "tree2_ff8a2e_1".
        WalkThing? Find(string name) => known.FirstOrDefault(k => k.Name == name) ?? known.FirstOrDefault(k => k.Name.StartsWith(name, StringComparison.Ordinal) && !k.Name.EndsWith(".lit", StringComparison.Ordinal) && !k.Name.EndsWith(".dark", StringComparison.Ordinal));
        // Drawn in more than one way: "deadtree", "deadtree~2", "deadtree~3" (docs/new-look-art/source/ui-walkkinds.js). Which one stands there comes from its place, so it is the same for everybody and every time.
        var kinds = known.Where(k => k.Name.Contains('~')).GroupBy(k => k.Name[..k.Name.IndexOf('~')]).ToDictionary(g => g.Key, g => g.ToArray());
        WalkThing Kind(WalkThing of, LaidThing t)
        {
            if (t.Inside is not null || t.Home is not null || !kinds.TryGetValue(of.Name, out var more)) return of;
            uint n = (uint)((int)t.X * 73856093 ^ (int)t.Z * 19349663);
            n = (n ^ n >> 15) * 2246822519;
            int which = (int)((n ^ n >> 13) % (uint)(more.Length + 1));
            return which == 0 ? of : more[which - 1];
        }
        var all = new List<PaperThing>();
        var bodies = new Dictionary<WalkThing, PaperBody?>();
        foreach (var t in Laid.Things)
        {
            if (Find(t.Name) is not { } of) { GlAppPaths.LogError($"the layout of {Laid.Place}", new InvalidOperationException($"There is no picture '{t.Name}'.")); continue; }
            of = Kind(of, t);
            var thing = new PaperThing(of, (float)t.X, (float)t.Z, 0, (float)t.Scale, (float)t.Turn, Enum.TryParse<PaperStand>(t.Stand, true, out var stand) ? stand : PaperStand.Face, (float)t.Deep) { Back = pictures.FirstOrDefault(k => k.Name == of.Name + ".back"), Light = pictures.FirstOrDefault(k => k.Name == of.Name + ".lit"), Home = t.Home };
            // What turns with the camera looks round as it is: only a house with a front needs a body for that.
            if (t.Body is { } kind && (kind != "round" || t.Inside is not null || t.Shut))
            {
                if (!bodies.TryGetValue(of, out var body)) bodies[of] = body = PaperBody.Of(of, kind, t.Brim);
                if (body is not null)
                {
                    // Its front stays where the layout has it, the rest goes back from there.
                    float deep = body.Deep * thing.Point, back = kind == "round" ? 0 : (deep - thing.Deep) / 2, a = thing.Turn * MathF.PI / 180;
                    thing = thing with { Body = body, Deep = deep, X = thing.X - MathF.Cos(a) * back, Z = thing.Z - MathF.Sin(a) * back };
                }
            }
            all.Add(thing);
        }
        Bodies = bodies.Where(b => b.Value is not null).ToDictionary(b => b.Key, b => b.Value!);
        foreach (var s in scene.Stands.Where(s => s.Kind == 's')) all.Add(Hung(s));
        if (all.All(t => t.Stand != PaperStand.Far)) all.AddRange(Hills(scene));
        return all;
    }

    /// <summary>Sun and clouds hang on their strings, spread all round.</summary>
    private PaperThing Hung(WalkStand s)
    {
        double share = (s.X + 10000) / 28000, a = share * Math.PI * 2 * 1.618, r = 9500;
        return new PaperThing(s.Thing, (float)((Laid.MinX + Laid.MaxX) / 2 + Math.Cos(a) * (r + (Laid.MaxX - Laid.MinX) / 2)), (float)((Laid.MinZ + Laid.MaxZ) / 2 + Math.Sin(a) * r), (float)(1500 + s.Up * .9), (float)s.Scale, 0, PaperStand.Far, 0);
    }

    /// <summary>The hills stand round the whole place in two rows.</summary>
    private IEnumerable<PaperThing> Hills(WalkScene scene)
    {
        var hills = scene.Stands.Where(s => s.Kind == 'h').GroupBy(s => s.Z).OrderBy(g => g.Key).Take(2).ToArray();
        double mx = (Laid.MinX + Laid.MaxX) / 2, mz = (Laid.MinZ + Laid.MaxZ) / 2, rx = (Laid.MaxX - Laid.MinX) / 2, rz = (Laid.MaxZ - Laid.MinZ) / 2;
        for (int row = 0; row < hills.Length; row++)
        {
            var kinds = hills[row].Select(h => h.Thing).Distinct().ToArray();
            double away = 4200 + row * 2600, scale = hills[row].First().Scale * .62;
            const int count = 22;
            for (int i = 0; i < count; i++)
            {
                double a = (i + row * .5) * Math.PI * 2 / count;
                yield return new PaperThing(kinds[i % kinds.Length], (float)(mx + Math.Cos(a) * (rx + away)), (float)(mz + Math.Sin(a) * (rz + away)), -70, (float)scale, 0, PaperStand.Far, 0);
            }
        }
    }

    private static bool Is(WalkThing t, params string[] kinds) => kinds.Any(k => t.Name.StartsWith(k, StringComparison.Ordinal));

    /// <summary>What stands in the flat place, on both sides of the road that was made by code.</summary>
    private List<PaperThing> Made(WalkScene scene)
    {
        var all = new List<PaperThing>();
        double half = Laid.Roads[0].Half;
        var shops = Laid.Spots.Where(s => s.Kind is SpotKind.Board or SpotKind.Bazaar or SpotKind.Potions or SpotKind.Decks or SpotKind.Bets or SpotKind.Library or SpotKind.Trainer).ToArray();
        var dice = new Random(7);
        int number = 0;
        foreach (var s in scene.Stands.OrderBy(s => s.X))
        {
            if (s.Kind == 's') { all.Add(Hung(s)); continue; }
            if (s.Kind == 'h' || s.X < -900 || s.X > CareerWalk.Wide + 900) continue;
            double x = s.X * PlaceLayout.Longer;
            bool small = Is(s.Thing, "tuft", "mush", "flower", "rock", "bush", "barrel", "sugar", "bubble"), face = small || Is(s.Thing, "tree", "pine", "deadtree", "cactus", "lamp", "crystal", "tomb", "web", "bunting", "washing");
            if (face)
            {
                int copies = small ? 4 : 3;
                for (int i = 0; i < copies; i++)
                {
                    double at = x + (i - copies / 2.0) * 390 + dice.NextDouble() * 260, side = ((number + i) & 1) == 0 ? 1 : -1;
                    double off = Is(s.Thing, "lamp") ? half + 40 : small ? half + 60 + dice.NextDouble() * 900 : half + 420 + dice.NextDouble() * 1500;
                    all.Add(new PaperThing(s.Thing, (float)at, (float)(Laid.MiddleAt(at) + side * off), (float)s.Up, (float)s.Scale, 0, PaperStand.Face, 0));
                    if (Is(s.Thing, "lamp") && i == 1) break;
                }
            }
            else
            {
                // A house belongs to the one who stands before it.
                var owner = shops.OrderBy(o => Math.Abs(o.X - x)).FirstOrDefault(o => Math.Abs(o.X - x) < 420);
                double side = owner is not null ? Math.Sign(owner.Z - Laid.MiddleAt(owner.X)) : (number & 1) == 0 ? 1 : -1, at = owner?.X ?? x, wide = s.Thing.Colour.Width / s.Thing.Points * s.Scale;
                float deep = (float)Math.Clamp(wide * .42, 40, 420);
                all.Add(new PaperThing(s.Thing, (float)at, (float)(Laid.MiddleAt(at) + side * (half + 170 + deep / 2)), (float)Math.Max(0, s.Up), (float)s.Scale, side > 0 ? 270 : 90, PaperStand.Box, deep));
            }
            number++;
        }
        // Nothing stands on a road that winds back.
        all.RemoveAll(t => t.Stand is PaperStand.Face && Laid.Edge(t.X, t.Z) < 20);
        all.AddRange(Hills(scene));
        return all;
    }

    /// <summary>The cut edge round a picture, one small wall for each bit of its outline.</summary>
    private static float[] Cut(WalkThing of)
    {
        const int step = 5;
        const double solid = 215;
        var p = of.Colour;
        int w = p.Width / step + 2, h = p.Height / step + 2;
        double At(int x, int y)
        {
            int px = (x - 1) * step + step / 2, py = (y - 1) * step + step / 2;
            return px < 0 || py < 0 || px >= p.Width || py >= p.Height ? 0 : p.Pixels[(py * p.Width + px) * 4 + 3];
        }
        // The colour a little inside the edge, past the white border and the ink: the side of the house has it too.
        (float R, float G, float B) Inside(double x, double y, double nx, double ny)
        {
            double r = 0, g = 0, b = 0, n = 0;
            for (int far = 16; far <= 46; far += 5)
            {
                int px = (int)((x - 1) * step + step / 2 - nx * far), py = (int)((y - 1) * step + step / 2 - ny * far);
                if (px < 0 || py < 0 || px >= p.Width || py >= p.Height) continue;
                int i = (py * p.Width + px) * 4;
                double light = (p.Pixels[i] + p.Pixels[i + 1] + p.Pixels[i + 2]) / 765.0, counts = p.Pixels[i + 3] < 250 ? 0 : light < .22 ? .06 : 1;
                (b, g, r, n) = (b + p.Pixels[i] * counts, g + p.Pixels[i + 1] * counts, r + p.Pixels[i + 2] * counts, n + counts);
            }
            return n < .05 ? (.93f, .84f, .68f) : ((float)(r / n / 255), (float)(g / n / 255), (float)(b / n / 255));
        }
        var walls = new List<float>();
        void Wall(double ax, double ay, double bx, double by, double nx, double ny)
        {
            double long2 = Math.Sqrt(nx * nx + ny * ny);
            if (long2 < 1e-6) return;
            float Px(double x) => (float)((x - 1) * step + step / 2 - of.FootX);
            float Py(double y) => (float)(of.FootY - ((y - 1) * step + step / 2));
            var (x0, y0, x1, y1, n0, n1) = (Px(ax), Py(ay), Px(bx), Py(by), (float)(nx / long2), (float)(-ny / long2));
            var (r, g, b) = Inside((ax + bx) / 2, (ay + by) / 2, nx / long2, ny / long2);
            foreach (var (x, y, z) in new[] { (x0, y0, -.5f), (x1, y1, -.5f), (x0, y0, .5f), (x1, y1, -.5f), (x1, y1, .5f), (x0, y0, .5f) }) { walls.Add(x); walls.Add(y); walls.Add(z); walls.Add(n0); walls.Add(n1); walls.Add(r); walls.Add(g); walls.Add(b); }
        }
        for (int y = 0; y + 1 < h; y++)
            for (int x = 0; x + 1 < w; x++)
            {
                double a = At(x, y), b = At(x + 1, y), c = At(x + 1, y + 1), d = At(x, y + 1);
                bool ia = a >= solid, ib = b >= solid, ic = c >= solid, id = d >= solid;
                if (ia == ib && ib == ic && ic == id) continue;
                var cuts = new List<(double X, double Y)>(4);
                double Share(double from, double to) => Math.Clamp((solid - from) / (to - from), 0, 1);
                if (ia != ib) cuts.Add((x + Share(a, b), y));
                if (ib != ic) cuts.Add((x + 1, y + Share(b, c)));
                if (id != ic) cuts.Add((x + Share(d, c), y + 1));
                if (ia != id) cuts.Add((x, y + Share(a, d)));
                double nx = a + d - b - c, ny = a + b - c - d;           // out of the cardboard
                for (int i = 0; i + 1 < cuts.Count; i += 2) Wall(cuts[i].X, cuts[i].Y, cuts[i + 1].X, cuts[i + 1].Y, nx, ny);
            }
        // One colour blends into the next up and down the wall: no thin stripe for every little thing at the edge.
        const int each = 8, wall = 6 * each;
        int count = walls.Count / wall;
        var was = Enumerable.Range(0, count).Select(i => (Y: walls[i * wall + 1], Out: walls[i * wall + 3], R: walls[i * wall + 5], G: walls[i * wall + 6], B: walls[i * wall + 7])).ToArray();
        for (int i = 0; i < count; i++)
        {
            double r = 0, g = 0, b = 0, n = 0;
            foreach (var o in was)
            {
                double d = (o.Y - was[i].Y) / 34, share = Math.Exp(-d * d) * (o.Out * was[i].Out < 0 ? .1 : 1);
                (r, g, b, n) = (r + o.R * share, g + o.G * share, b + o.B * share, n + share);
            }
            for (int v = 0; v < 6; v++) (walls[i * wall + v * each + 5], walls[i * wall + v * each + 6], walls[i * wall + v * each + 7]) = ((float)(r / n), (float)(g / n), (float)(b / n));
        }
        return walls.ToArray();
    }
}
