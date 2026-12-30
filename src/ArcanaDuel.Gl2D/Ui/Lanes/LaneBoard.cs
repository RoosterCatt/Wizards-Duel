using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ArcanaDuel.Art;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The ground of Monster Lanes as one painted picture (user, 2026-12-29: "make the lanes and everything look a lot nicer"): an island of career mode seen from above, its road as three lanes that meet before both
/// wizards, its houses and trees round them. Painted once beside the screen, then it costs no more than any other picture.
/// </summary>
internal sealed class LaneBoard
{
    /// <summary>Units of the ground from my end of a lane to the other, so that a circle on it is as flat as the ring of a duel.</summary>
    private const double Long = 1496;
    /// <summary>How far the grass stands over the road.</summary>
    private const double Turf = 24;
    /// <summary>Units of the ground for one tile of its picture.</summary>
    private const double Tile = 512;

    private static readonly object Door = new();
    private static readonly LinkedList<((string Place, int Wide, double Scale) Key, Task<Picture> Made)> Kept = new();

    /// <summary>The picture for a screen <paramref name="wide"/> units across, or null while it is painted.</summary>
    /// <param name="scale">Points for one unit of the screen.</param>
    public static Picture? Of(string place, double wide, double scale)
    {
        var key = (place, (int)Math.Ceiling(wide), Math.Round(Math.Clamp(scale, .5, 1.34), 2));
        Task<Picture> made;
        lock (Door)
        {
            var n = Kept.First;
            while (n is not null && n.Value.Key != key) n = n.Next;
            if (n is null)
            {
                n = new LinkedListNode<((string, int, double), Task<Picture>)>((key, Task.Run(() => new LaneBoard(place, key.Item2, key.Item3).Paint())));
                if (Kept.Count > 1) Kept.RemoveLast();
            }
            else Kept.Remove(n);
            Kept.AddFirst(n);
            made = n.Value.Made;
        }
        if (NewLook.Wait) made.Wait();
        if (made.IsFaulted) throw new InvalidOperationException($"The lanes of {place} could not be painted.", made.Exception);
        return made.IsCompletedSuccessfully ? made.Result : null;
    }

    private readonly string _place;
    private readonly double _wide, _scale;
    private readonly int _w, _h;
    private readonly byte[] _to;
    /// <summary>The road of this place is a pier over water: it stands higher than what is round it.</summary>
    private readonly bool _pier;

    private LaneBoard(string place, int wide, double scale)
    {
        (_place, _wide, _scale, _pier) = (place, wide, scale, place == "storm");
        (_w, _h) = ((int)Math.Ceiling(wide * scale), (int)Math.Ceiling(1080 * scale));
        _to = new byte[_w * _h * 4];
    }

    private Picture Paint()
    {
        WalkScene? scene;
        while ((scene = WalkScene.Of(_place, flat: false)) is null) System.Threading.Thread.Sleep(5);
        Ground(Smaller(WalkScene.Extra(_place, "ground.jpg")!), Smaller(WalkScene.Extra(_place, "road.jpg")!));
        Things(scene);
        Frame();
        WalkScene.Forget(_place);
        return new Picture(_w, _h, _to, 1, 0, 0);
    }

    // ---- the ground

    /// <summary>The place on the ground under a point of the screen, and how large things are there. The other way round: <see cref="LaneLook.At"/>.</summary>
    private (double X, double Z, double K) Under(double x, double y) => Spot(x - _wide / 2, y);
    /// <summary>The same from the middle of the screen.</summary>
    private static (double X, double Z, double K) Spot(double x, double y)
    {
        double part = (LaneLook.Near - y) / (LaneLook.Near - LaneLook.Far), along = part / (1.42 - .42 * part), k = 1 / (1 + .42 * along);
        return (x / k, along * Long, k);
    }

    private (double X, double Y, double K) On(double x, double z)
    {
        double along = z / Long, k = 1 / (1 + .42 * along);
        return (_wide / 2 + x * k, LaneLook.Near - (LaneLook.Near - LaneLook.Far) * 1.42 * along * k, k);
    }

    /// <summary>How far a point is from the edge of the road, below 0 on it: three lanes that run together only under the ring of each wizard.</summary>
    internal static double Edge(double x, double z)
    {
        double mine = Along(LaneLook.MyRing), theirs = Along(LaneLook.TheirRing);
        double d = Math.Min(Math.Sqrt(x * x + (z - mine * Long) * (z - mine * Long)) - 150, Math.Sqrt(x * x + (z - theirs * Long) * (z - theirs * Long)) - 180);
        double bow = LaneLook.Bow(z / Long), steep = (LaneLook.Bow(z / Long + .01) - LaneLook.Bow(z / Long - .01)) / (.02 * Long) * LaneLook.LaneWide, ends = Math.Max(mine * Long - z, z - theirs * Long);
        for (int lane = -1; lane <= 1; lane++) d = Soft(d, Math.Max(ends, (Math.Abs(x - lane * LaneLook.LaneWide * bow) - LaneLook.Half(z / Long)) / Math.Sqrt(1 + lane * lane * steep * steep)), 30);
        return d + (Noise(x / 74, z / 74, 3) - .5) * 14 + (Noise(x / 23, z / 23, 4) - .5) * 7;

        // Where two meet, the corner between them is round.
        static double Soft(double a, double b, double r)
        {
            double h = Math.Max(r - Math.Abs(a - b), 0) / r;
            return Math.Min(a, b) - h * h * r / 4;
        }
    }

    /// <summary>How far along the lanes this height of the screen is.</summary>
    private static double Along(double y) => LaneRoom.Depth(y).Along;

    private void Ground(Tiled grass, Tiled road)
    {
        var (gr, gg, gb) = grass.Mean;
        var soil = _pier ? (R: 92.0, G: 60.0, B: 40.0) : (R: gr * .42 + 22, G: gg * .36 + 12, B: gb * .42 + 10);
        double line = 3.4, own = _place.Sum(c => c * 7) % 997;        // every place has patches of its own
        Parallel.For(0, _h, new ParallelOptions { MaxDegreeOfParallelism = 4 }, py =>
        {
            for (int px = 0; px < _w; px++)
            {
                double y = (py + .5) / _scale, x0 = (px + .5) / _scale;
                double r = 0, g = 0, b = 0;
                var (x, z, k) = Under(x0, y);
                double d = Edge(x, z), step = 1 / (_scale * k), deep = step / .446;
                bool stands = d < 0 == _pier;                         // on what is higher
                double front = Edge(x, z + Turf);
                bool side = !stands && front < 0 == _pier;
                if (side) (r, g, b) = soil;
                else
                {
                    var of = d < 0 ? road : grass;
                    for (int i = 0; i < 3; i++)
                        for (int j = 0; j < 2; j++) of.Add(x + (j - .5) * step * .5, z + (i - 1) * deep * .33, ref r, ref g, ref b);
                    (r, g, b) = (r / 6, g / 6, b / 6);
                    // Large soft patches, so that the tiles do not show.
                    double light = .93 + .15 * Noise(x / 310 + own, z / 310, 9);
                    if (d >= 0)
                    {
                        // Warmer here, cooler there, and worn down to the soil in a few places.
                        double warm = (Noise(x / 540 + own, z / 540, 21) - .5) * .2, worn = _pier ? 0 : .3 * Math.Clamp((Noise(x / 170 + own, z / 170, 13) - .66) * 5, 0, 1);
                        (r, b) = (r * (1 + warm), b * (1 - warm));
                        (r, g, b) = (r + (soil.R - r) * worn, g + (soil.G - g) * worn, b + (soil.B - b) * worn);
                    }
                    if (d < 0)
                    {
                        light *= 1 - .24 * Math.Clamp(1 + (d + (_pier ? 0 : 6)) / 52, 0, 1);
                        // A road is quieter than who walks on it.
                        double grey = (r * 77 + g * 151 + b * 28) / 256;
                        (r, g, b) = (r + (grey - r) * .12, g + (grey - g) * .12, b + (grey - b) * .12);
                        light *= .95;
                    }
                    else if (d < 46) light *= _pier ? .74 + .26 * d / 46 : .9 + .1 * d / 46;
                    (r, g, b) = (r * light, g * light, b * light);
                    // The middle, in chalk.
                    double half = Math.Abs(z - Long / 2);
                    if (d < -16 && half < 7) { double c = .55 * Math.Clamp(Noise(x / 9, z / 9, 5) * 2.2 - .35, 0, 1); (r, g, b) = (r + (255 - r) * c, g + (250 - g) * c, b + (235 - b) * c); }
                }
                // Ink along the edges, thicker here and thinner there.
                double thick = line * (.7 + .6 * Noise(x / 60, z / 60, 7)) * Math.Max(.7, k);
                double ink = Math.Max(Math.Clamp(thick - Math.Abs(d) * k * .8 + .5, 0, 1), side ? 0 : Math.Clamp(thick * .7 - Math.Abs(front) * k * .5 + .5, 0, 1) * (stands ? 0 : 1));
                (r, g, b) = (r + (42 - r) * ink, g + (18 - g) * ink, b + (48 - b) * ink);
                int t = (py * _w + px) * 4;
                (_to[t], _to[t + 1], _to[t + 2], _to[t + 3]) = (Byte(b), Byte(g), Byte(r), 255);
            }
        });
    }

    private static byte Byte(double v) => (byte)Math.Clamp(v, 0, 255);

    /// <summary>Darker to the edges of the screen, so that the eye stays on the lanes.</summary>
    private void Frame()
    {
        Parallel.For(0, _h, new ParallelOptions { MaxDegreeOfParallelism = 4 }, py =>
        {
            double v = (py + .5) / _h * 2 - 1;
            for (int px = 0; px < _w; px++)
            {
                double u = (px + .5) / _w * 2 - 1, away = Math.Max(0, Math.Sqrt(u * u * .9 + v * v * .55) - .62), dark = Math.Min(.62, away * 1.15);
                int t = (py * _w + px) * 4;
                _to[t] = Byte(_to[t] + (52 - _to[t]) * dark);
                _to[t + 1] = Byte(_to[t + 1] + (20 - _to[t + 1]) * dark);
                _to[t + 2] = Byte(_to[t + 2] + (34 - _to[t + 2]) * dark);
            }
        });
    }

    // ---- what stands there

    /// <summary>One thing on the ground, and how this copy differs from the next one: its size, the other way round, leaning, its colours turned a little, lighter or darker.</summary>
    internal sealed record Stood(WalkThing Of, double X, double Z, double High, bool Flip = false, double Lean = 0, double Hue = 0, double Light = 1)
    {
        /// <summary>Half as wide as it is, in units of the ground.</summary>
        public double Half => High / Of.FootY * Of.Colour.Width / 2;
    }

    // These have letters or a sign on them.
    private static readonly string[] OneWay = ["hall", "stall", "books", "bigbook", "cards", "shelf"];

    /// <summary>
    /// What stands round the lanes. The two sides are no mirror of each other (user, 2026-12-30: "a lot of the maps are symmetrical and lots of repeated assets ... we should make them have varience"): on one a village, on the other a
    /// large landmark in a grove, small things in clusters, a few lamps, open grass between them; and no two copies of a thing look the same. A place always looks the same, and nothing lies over a lane.
    /// </summary>
    internal static IReadOnlyList<Stood> Plan(string place, WalkScene scene)
    {
        var all = scene.Stands.Select(s => s.Thing).DistinctBy(t => t.Name).ToArray();
        // Some are only painted small, for far away.
        WalkThing[] Some(int high, params string[] kinds) => all.Where(t => t.Colour.Height >= high && !t.Name.Contains('.') && kinds.Any(k => t.Name.StartsWith(k, StringComparison.Ordinal))).ToArray();
        // Things that are painted but stand nowhere are not in the list of what stands: the huts are.
        WalkThing[] homes = Some(200, "hut", "hat", "toaster", "fridge", "teapot", "barn", "bigtop", "stall", "cards", "books", "shelf"), trees = Some(105, "tree", "pine", "deadtree", "cactus", "mid", "scarecrow", "crystal", "bigpencil", "barrel", "teacup"),
            small = Some(34, "flower", "tuft", "bush", "rock", "mush", "tomb", "sugar"), lamps = Some(150, "lamp"), halls = Some(200, "hall"), large = Some(400, "ferris", "castle", "manor", "stove", "bigbook", "bigtop", "barn");
        if (homes.Length == 0) homes = halls;
        if (trees.Length == 0) trees = homes;
        if (small.Length == 0) small = trees;
        if (large.Length == 0) large = halls;
        var put = new List<Stood>();
        if (homes.Length == 0) return put;
        var dice = new Random(place.Sum(c => c * 31) + 5);
        double Off(double by) => (dice.NextDouble() - .5) * 2 * by;
        int village = dice.Next(2) * 2 - 1;
        bool few = trees.Length < 4;

        // The one of a kind whose like is farthest away.
        WalkThing Pick(WalkThing[] of, double x, double z) => of.OrderByDescending(t => Math.Min(900, put.Where(p => p.Of.Name.Split('.')[0] == t.Name).Select(p => Math.Abs(p.X - x) + Math.Abs(p.Z - z) * .7).DefaultIfEmpty(9999).Min()) + 260 * dice.NextDouble()).First();
        Stood Copy(WalkThing of, double x, double z, double high, double hue, double lean) =>
            new(of, x, z, high, !OneWay.Any(o => of.Name.StartsWith(o, StringComparison.Ordinal)) && dice.Next(2) == 0, Off(lean), Off(hue), .94 + .13 * dice.NextDouble());
        // It stands clear of the road up to its top, and does not hide who stands beside it.
        bool Fits(Stood one, double room)
        {
            if (put.Any(p => Math.Pow((p.X - one.X) / (p.Half + one.Half), 2) + Math.Pow((p.Z - one.Z) / (1.5 * (p.Half + one.Half)), 2) < room * room)) return false;
            // Nor does its like stand across from it.
            return !put.Any(p => p.X * one.X < 0 && Math.Abs(p.X + one.X) < 120 && Math.Abs(p.Z - one.Z) < 100 && p.Of.Name == one.Of.Name) && Clear(one);
        }
        bool Try(WalkThing[] of, Func<(double X, double Z)> where, double high, double hue, double lean, double room)
        {
            for (int i = 0; i < 60; i++)
            {
                var (x, z) = where();
                var one = Copy(Pick(of, x, z), x, z, high * (.8 + .42 * dice.NextDouble()), hue, lean);
                // From behind a house is another picture.
                if (hue > 15 && dice.Next(4) == 0 && all.FirstOrDefault(t => t.Name == one.Of.Name + ".back") is { } back) one = one with { Of = back };
                if (!Fits(one, room)) continue;
                put.Add(one);
                return true;
            }
            return false;
        }

        // The landmark, in the middle of the other side.
        double lz = (.42 + .3 * dice.NextDouble()) * Long;
        for (double x = 940; x < 1500; x += 20)
            if (Copy(large[dice.Next(large.Length)], -village * x, lz, 470, 0, 0) is var mark && Clear(mark)) { put.Add(mark); break; }
        // The village: two groups of homes, near and far, and one house alone on the other side.
        double near = (.02 + .12 * dice.NextDouble()) * Long, far = (.92 + .2 * dice.NextDouble()) * Long;
        for (int i = 0; i < 12; i++) { double z = i % 2 == 0 ? near : far; Try(homes, () => (village * (1130 + Off(250) + 60 * i * dice.NextDouble()), z + Off(420)), 290, 20, 0, .82); }
        for (int i = 0; i < 4; i++) Try(homes, () => (-village * (1250 + Off(330)), (i < 2 ? 1.28 : -.02) * Long + Off(200)), 280, 20, 0, .9);
        // The grove round the landmark, and single trees in the village.
        for (int i = 0; i < (few ? 9 : 15); i++) Try(trees, () => (-village * (1120 + Off(420)), lz + Off(900)), 215, 15, .07, .7);
        for (int i = 0; i < (few ? 3 : 6); i++) Try(trees, () => (village * (1050 + Off(330)), (.62 + Off(.75)) * Long), 200, 15, .07, .8);
        // Something near the player on both sides.
        for (int i = 0; i < 8; i++) { int side = i % 2 * 2 - 1; Try(i < 5 ? trees : homes, () => (side * (1180 + Off(480)), (.08 + Off(.2)) * Long), i < 5 ? 190 : 260, 15, .05, .85); }
        // Lamps along the road, as somebody put them up.
        if (lamps.Length > 0)
            for (int i = 0; i < 7; i++)
            {
                double z = (.02 + .16 * i + Off(.05)) * Long;
                int side = i % 3 == 1 ? -village : village;
                double x = 1500;
                while (x > 400 && Edge(side * (x - 8), z) > 44) x -= 8;
                var one = Copy(lamps[0], side * x, z, 205 + Off(14), 0, .02);
                if (Fits(one, .5) && !put.Any(p => p.Of == one.Of && Math.Abs(p.X - one.X) + Math.Abs(p.Z - one.Z) < 330)) put.Add(one);
            }
        // Behind the other wizard, of all heights.
        for (double x = -700 + Off(50); x <= 700; x += 95 + 130 * dice.NextDouble())
        {
            double z = (1.64 + .1 * dice.NextDouble()) * Long;
            put.Add(Copy(Pick(dice.Next(3) == 0 ? homes : trees, x, z), x, z, 105 + 85 * dice.NextDouble(), 15, .05));
        }
        // Small things: patches of one kind, and single ones, between the lanes too.
        void Low(WalkThing of, double x, double z, double high)
        {
            if (Edge(x, z) > 11 && Edge(x, z + 40) > 8 && !put.Any(p => Math.Abs(p.X - x) < (p.High > 80 ? 60 : 26) && Math.Abs(p.Z - z) < (p.High > 80 ? 70 : 34))) put.Add(Copy(of, x, z, high * (.62 + .75 * dice.NextDouble()), 12, .06));
        }
        for (int i = 0; i < (few ? 26 : 20); i++)
        {
            double x = Off(1500), z = (-.28 + 1.9 * dice.NextDouble()) * Long, wide = 60 + 110 * dice.NextDouble();
            if (Math.Abs(x) < 640 && z is > -100 and < 1.25 * Long) continue;
            var of = small[dice.Next(small.Length)];
            for (int n = 4 + dice.Next(7); n > 0; n--) Low(of, x + Off(wide), z + Off(wide * 1.3), 48);
        }
        for (int i = 0; i < 130; i++)
        {
            double x = Off(1500), z = (-.3 + 1.95 * dice.NextDouble()) * Long;
            Low(small[dice.Next(small.Length)], x, z, Math.Abs(x) < 640 && z is > 0 and < 1.2 * Long ? 32 : 46);
        }
        return put;
    }

    /// <summary>No part of it lies over the road on the screen.</summary>
    internal static bool Clear(Stood one)
    {
        double along = one.Z / Long, k = 1 / (1 + .42 * along), y = LaneLook.Near - (LaneLook.Near - LaneLook.Far) * 1.42 * along * k;
        for (double up = 0; up <= 1; up += .125)
            foreach (double part in new[] { -.8, 0, .8 })
            {
                var (x, z, _) = Spot((one.X + part * one.Half) * k, y - up * one.High * k);
                if (z < 1.34 * Long && Edge(x, z) < 10) return false;
            }
        return true;
    }

    private void Things(WalkScene scene)
    {
        foreach (var one in Plan(_place, scene).OrderByDescending(p => p.Z))
        {
            var (sx, sy, k) = On(one.X, one.Z);
            Stand(one, sx * _scale, sy * _scale, one.High * k * _scale);
        }
    }

    /// <summary>One picture with its foot there, <paramref name="high"/> points high, and its shadow.</summary>
    private void Stand(Stood one, double x, double y, double high)
    {
        var of = one.Of;
        // The colours turned round grey: dark ink stays ink.
        double c = Math.Cos(one.Hue * Math.PI / 180), s = Math.Sin(one.Hue * Math.PI / 180) * .57735, m = (1 - c) / 3, p = m + s, q = m - s, w = c + m;
        double foot = one.Flip ? of.Colour.Width - of.FootX : of.FootX;
        var from = of.Colour;
        double k = high / of.FootY, wide = from.Width * k;
        if (x + wide < 0 || x - wide > _w || y - high > _h) return;
        Shadow(x + wide * .06, y - 1, wide * .5, Math.Max(3, wide * .13));
        int left = (int)Math.Floor(x - foot * k), top = (int)Math.Floor(y - of.FootY * k), right = (int)Math.Ceiling(left + wide), down = (int)Math.Ceiling(top + from.Height * k);
        double by = 1 / k;
        for (int ty = Math.Max(0, top); ty < Math.Min(_h, down); ty++)
        {
            int row = left + (int)Math.Round(one.Lean * (y - ty));
            for (int tx = Math.Max(0, row); tx < Math.Min(_w, row + right - left); tx++)
            {
                // The mean of the points that come together in this one.
                int x0 = (int)((tx - row) * by), x1 = Math.Min(from.Width, Math.Max(x0 + 1, (int)((tx - row + 1) * by))), y0 = (int)((ty - top) * by), y1 = Math.Min(from.Height, Math.Max(y0 + 1, (int)((ty - top + 1) * by)));
                int b = 0, g = 0, r = 0, a = 0, n = 0;
                for (int fy = y0; fy < y1; fy++)
                    for (int fx = x0; fx < x1; fx++)
                    {
                        int f = (fy * from.Width + (one.Flip ? from.Width - 1 - fx : fx)) * 4;
                        (b, g, r, a, n) = (b + from.Pixels[f], g + from.Pixels[f + 1], r + from.Pixels[f + 2], a + from.Pixels[f + 3], n + 1);
                    }
                if (n == 0 || a == 0) continue;
                int t = (ty * _w + tx) * 4;
                double rest = 1 - a / (255.0 * n);
                double light = one.Light / n, r1 = (w * r + q * g + p * b) * light, g1 = (p * r + w * g + q * b) * light, b1 = (q * r + p * g + w * b) * light;
                (_to[t], _to[t + 1], _to[t + 2]) = (Byte(b1 + _to[t] * rest), Byte(g1 + _to[t + 1] * rest), Byte(r1 + _to[t + 2] * rest));
            }
        }
    }

    private void Shadow(double x, double y, double rx, double ry)
    {
        for (int ty = Math.Max(0, (int)(y - ry)); ty < Math.Min(_h, y + ry); ty++)
            for (int tx = Math.Max(0, (int)(x - rx)); tx < Math.Min(_w, x + rx); tx++)
            {
                double u = (tx - x) / rx, v = (ty - y) / ry, dark = .5 * Math.Clamp((1 - u * u - v * v) * 1.6, 0, 1);
                if (dark <= 0) continue;
                int t = (ty * _w + tx) * 4;
                (_to[t], _to[t + 1], _to[t + 2]) = (Byte(_to[t] * (1 - dark) + 40 * dark), Byte(_to[t + 1] * (1 - dark) + 16 * dark), Byte(_to[t + 2] * (1 - dark) + 34 * dark));
            }
    }

    // ---- tools

    /// <summary>A picture that repeats.</summary>
    private sealed record Tiled(int W, int H, float[] Points, (double R, double G, double B) Mean)
    {
        public void Add(double x, double z, ref double r, ref double g, ref double b)
        {
            double u = x * W / Tile, v = -z * H / Tile;
            int x0 = (int)Math.Floor(u), y0 = (int)Math.Floor(v);
            double fx = u - x0, fy = v - y0;
            int xa = ((x0 % W) + W) % W, ya = ((y0 % H) + H) % H, xb = xa + 1 == W ? 0 : xa + 1, yb = ya + 1 == H ? 0 : ya + 1;
            int p = (ya * W + xa) * 3, q = (ya * W + xb) * 3, s = (yb * W + xa) * 3, t = (yb * W + xb) * 3;
            double k1 = (1 - fx) * (1 - fy), k2 = fx * (1 - fy), k3 = (1 - fx) * fy, k4 = fx * fy;
            b += Points[p] * k1 + Points[q] * k2 + Points[s] * k3 + Points[t] * k4;
            g += Points[p + 1] * k1 + Points[q + 1] * k2 + Points[s + 1] * k3 + Points[t + 1] * k4;
            r += Points[p + 2] * k1 + Points[q + 2] * k2 + Points[s + 2] * k3 + Points[t + 2] * k4;
        }
    }

    /// <summary>Half as wide and high: the ground is seen smaller than it was painted.</summary>
    private static Tiled Smaller(Picture p)
    {
        int w = p.Width / 2, h = p.Height / 2;
        var to = new float[w * h * 3];
        double r = 0, g = 0, b = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                for (int c = 0; c < 3; c++)
                {
                    int f = (y * 2 * p.Width + x * 2) * 4 + c, n = p.Width * 4;
                    float v = (p.Pixels[f] + p.Pixels[f + 4] + p.Pixels[f + n] + p.Pixels[f + n + 4]) / 4f;
                    to[(y * w + x) * 3 + c] = v;
                    if (c == 0) b += v; else if (c == 1) g += v; else r += v;
                }
        double all = w * h;
        return new Tiled(w, h, to, (r / all, g / all, b / all));
    }

    /// <summary>Soft noise from 0 to 1.</summary>
    private static double Noise(double x, double y, int seed)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        (fx, fy) = (fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy));
        double a = At(x0, y0), b = At(x0 + 1, y0), c = At(x0, y0 + 1), d = At(x0 + 1, y0 + 1);
        return a + (b - a) * fx + (c + (d - c) * fx - a - (b - a) * fx) * fy;

        double At(int i, int j)
        {
            uint n = unchecked((uint)(i * 374761393 + j * 668265263 + seed * 1274126177));
            n = unchecked((n ^ (n >> 13)) * 1274126177u);
            return ((n ^ (n >> 16)) & 0xffff) / 65535.0;
        }
    }
}
