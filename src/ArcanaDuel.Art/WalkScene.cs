using System.Globalization;
using System.IO.Compression;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace ArcanaDuel.Art;

/// <summary>One picture of a place, in colour and in pencil.</summary>
/// <param name="Pencil">Null in a scene without its flat parts.</param>
/// <param name="FootX">Where its foot is on it, in its own points.</param>
/// <param name="Points">Its points for one unit of the drawing.</param>
public sealed record WalkThing(string Name, Picture Colour, Picture? Pencil, double FootX, double FootY, double Points);

/// <summary>Something that stands in a place, in the units of the road (<c>CareerWalk</c>). <see cref="Up"/>: how high over the ground. <see cref="Kind"/>: s in the sky, h a hill, l a lamp, - anything else.</summary>
public sealed record WalkStand(WalkThing Thing, double X, double Z, double Up, double Scale, double Turn, char Kind);

/// <summary>
/// The places of career mode to walk through, in parts, so that near things pass faster than far ones (docs/new-look-art/source/ui-walkdeep.js): a sky, a floor that repeats and pictures that stand on it.
/// They are read beside the screen, the pencil ones are made from the coloured ones. Only the last two places are kept: each takes about 60 MB.
/// The places in three dimensions and the lanes only need the things: without its flat parts (the sky, the floor and everything in pencil) a scene is there in less than half of the time.
/// </summary>
public sealed class WalkScene
{
    /// <summary>The floor: so many units across before it repeats, one point each, and the rows of the screen it covers.</summary>
    public const int FloorWide = 2880, FloorTop = 430, FloorHigh = 650;
    /// <summary>The way from a drawn place to one nobody has walked yet.</summary>
    public const double Edge = 360;
    private const int Levels = 6;

    private static readonly LinkedList<(string Id, bool Flat, Task<WalkScene> Scene)> Kept = new();
    private static readonly Dictionary<(string, bool), Task<Picture>> Stamps = new();

    /// <summary>Null, as the pencil one and the floor, in a scene without its flat parts.</summary>
    public Picture? Sky { get; }
    public Picture? SkyPencil { get; }
    /// <summary>Everything that stands there, the farthest first.</summary>
    public IReadOnlyList<WalkStand> Stands { get; }
    /// <summary>The floor as whole points, then half as wide each time for the far rows.</summary>
    private readonly uint[][] _floor = [], _pencil = [];

    /// <summary>A place, or null while it is read. <paramref name="id"/>: as in <see cref="Places"/>.</summary>
    /// <param name="flat">With the sky, the floor and the pencil pictures.</param>
    public static WalkScene? Of(string id, bool flat = true)
    {
        Task<WalkScene> read;
        lock (Kept)
        {
            var n = Kept.First;
            while (n is not null && (n.Value.Id != id || n.Value.Flat != flat)) n = n.Next;
            if (n is null)
            {
                n = new LinkedListNode<(string, bool, Task<WalkScene>)>((id, flat, Task.Run(() => new WalkScene(id, flat))));
                if (Kept.Count > 1) Kept.RemoveLast();
            }
            else Kept.Remove(n);
            Kept.AddFirst(n);
            read = n.Value.Scene;
        }
        if (NewLook.Wait) read.Wait();
        return read.IsCompletedSuccessfully ? read.Result : null;
    }

    /// <summary>The place in three dimensions, or the lanes, took what they need of a scene without flat parts: it is not kept.</summary>
    public static void Forget(string id)
    {
        lock (Kept)
            for (var n = Kept.First; n is not null; n = n.Next)
                if (n.Value.Id == id && !n.Value.Flat) { Kept.Remove(n); return; }
    }

    /// <summary>A small picture of a place for the map of the islands, 640 x 360, or null while it is made.</summary>
    public static Picture? Stamp(string id, bool pencil)
    {
        Task<Picture>? made;
        lock (Stamps)
            if (!Stamps.TryGetValue((id, pencil), out made)) Stamps[(id, pencil)] = made = Task.Run(() =>
            {
                using var file = Places.Of(id).Open();
                var (w, h, all) = Jpeg.Read(file);
                int n = Math.Max(1, w / 640), sw = w / n, sh = h / n;
                var to = new byte[sw * sh * 4];
                for (int y = 0; y < sh; y++)
                    for (int x = 0; x < sw; x++)
                        for (int c = 0; c < 4; c++)
                        {
                            int sum = 0;
                            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) sum += all[((y * n + j) * w + x * n + i) * 4 + c];
                            to[(y * sw + x) * 4 + c] = (byte)(sum / (n * n));
                        }
                return new Picture(sw, sh, pencil ? Pencil(to) : to, 1, 0, 0);
            });
        if (NewLook.Wait) made.Wait();
        return made.IsCompletedSuccessfully ? made.Result : null;
    }

    private static Stream Open(string id, string what) => typeof(WalkScene).Assembly.GetManifestResourceStream($"walk.{id}.{what}") ?? throw new InvalidOperationException($"There is no {what} of {id} to walk in.");

    /// <summary>A picture made for the places in three dimensions (ground.jpg, road.jpg, round.jpg), or null when the place has none.</summary>
    public static Picture? Extra(string id, string what) => typeof(WalkScene).Assembly.GetManifestResourceInfo($"walk.{id}.{what}") is null ? null : Photo(id, what);
    /// <summary>Whether it has all three of them.</summary>
    public static bool HasExtras(string id) => new[] { "ground.jpg", "road.jpg", "round.jpg" }.All(what => typeof(WalkScene).Assembly.GetManifestResourceInfo($"walk.{id}.{what}") is not null);

    /// <summary>A strip of the floor as it is seen from straight above, one point for each unit, <see cref="FloorWide"/> across: from <paramref name="near"/> to <paramref name="far"/> units away, and back again so that it repeats.</summary>
    /// <param name="zOf">How far away a row of the floor is.</param>
    public Picture FromAbove(double near, double far, Func<double, double> zOf)
    {
        int half = (int)(far - near), row = FloorHigh - 1;
        var to = new byte[FloorWide * half * 2 * 4];
        for (int z = 0; z < half; z++)
        {
            while (row > 0 && zOf(FloorTop + row + .5) < near + z) row--;
            foreach (int at in new[] { z, 2 * half - 1 - z }) Buffer.BlockCopy(_floor[0], row * FloorWide * 4, to, at * FloorWide * 4, FloorWide * 4);
        }
        return new Picture(FloorWide, half * 2, to, 1, 0, 0);
    }

    private static Picture Photo(string id, string what)
    {
        using var file = Open(id, what);
        var (w, h, pixels) = Jpeg.Read(file);
        return new Picture(w, h, pixels, 1, 0, 0);
    }

    private WalkScene(string id, bool flat)
    {
        Picture? sky = null, floor = null, sheet = null;
        Parallel.Invoke(() => sky = flat ? Photo(id, "sky.jpg") : null, () => floor = flat ? Photo(id, "floor.jpg") : null, () => sheet = Photo(id, "things.jpg"));
        if (sky is not null) (Sky, SkyPencil) = (sky, new Picture(sky.Width, sky.Height, Pencil(sky.Pixels), 1, 0, 0));
        if (floor is not null) (_floor, _pencil) = (Smaller(floor.Pixels), Smaller(Pencil(floor.Pixels)));

        var seen = new byte[sheet!.Width * sheet.Height];
        using (var file = Open(id, "cut"))
        using (var cut = new ZLibStream(file, CompressionMode.Decompress)) cut.ReadExactly(seen);
        using var text = new StreamReader(Open(id, "txt"));
        double Number(string s) => double.Parse(s, CultureInfo.InvariantCulture);
        int count = int.Parse(text.ReadLine()!.Split(' ')[0], CultureInfo.InvariantCulture);
        var things = new WalkThing[count];
        var grey = flat ? Pencil(sheet.Pixels) : null;
        for (int i = 0; i < count; i++)
        {
            var p = text.ReadLine()!.Split(' ');
            int x = (int)Number(p[1]), y = (int)Number(p[2]), w = (int)Number(p[3]), h = (int)Number(p[4]);
            things[i] = new WalkThing(p[0], Cut(sheet.Pixels, x, y, w, h), grey is null ? null : Cut(grey, x, y, w, h), Number(p[5]), Number(p[6]), Number(p[7]));
        }
        var stands = new List<WalkStand>();
        while (text.ReadLine() is { Length: > 0 } line)
        {
            var p = line.Split(' ');
            stands.Add(new WalkStand(things[(int)Number(p[0])], Number(p[1]), Number(p[2]), Number(p[3]), Number(p[4]), Number(p[5]), p[6][0]));
        }
        Stands = stands;

        Picture Cut(byte[] from, int left, int top, int w, int h)
        {
            var to = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int f = (top + y) * sheet.Width + left + x, t = (y * w + x) * 4, a = seen[f];
                    if (a == 0) continue;
                    for (int c = 0; c < 3; c++) to[t + c] = (byte)((from[f * 4 + c] * a + 127) / 255);
                    to[t + 3] = (byte)a;
                }
            return new Picture(w, h, to, 1, 0, 0);
        }
    }

    /// <summary>Pencil on cream paper: the light of the picture and none of its colour, a little paler.</summary>
    private static byte[] Pencil(byte[] from)
    {
        var light = new double[256];
        for (int i = 0; i < 256; i++) light[i] = .30 + .70 * Math.Pow(i / 255.0, .85);
        var to = new byte[from.Length];
        for (int i = 0; i < to.Length; i += 4)
        {
            double v = light[(from[i] * 28 + from[i + 1] * 151 + from[i + 2] * 77) >> 8];
            (to[i], to[i + 1], to[i + 2], to[i + 3]) = ((byte)(226 * v), (byte)(243 * v), (byte)(250 * v), from[i + 3]);
        }
        return to;
    }

    private static uint[][] Smaller(byte[] from)
    {
        var all = new uint[Levels + 1][];
        all[0] = new uint[FloorWide * FloorHigh];
        Buffer.BlockCopy(from, 0, all[0], 0, FloorWide * FloorHigh * 4);
        for (int l = 1; l <= Levels; l++)
        {
            var big = all[l - 1];
            var small = all[l] = new uint[big.Length / 2];
            for (int i = 0; i < small.Length; i++) small[i] = Mix(big[2 * i], big[2 * i + 1], 128);
        }
        return all;
    }

    /// <summary>Between two points, <paramref name="t"/> of 256 to the second.</summary>
    private static uint Mix(uint a, uint b, uint t)
    {
        uint rb = ((a & 0xff00ff) * (256 - t) + (b & 0xff00ff) * t >> 8) & 0xff00ff, g = ((a & 0xff00) * (256 - t) + (b & 0xff00) * t >> 8) & 0xff00;
        return 0xff000000 | rb | g;
    }

    /// <summary>Paints the floor as it is seen from <paramref name="camera"/>: rows <see cref="FloorTop"/> to its end of a screen this wide, blue green red alpha. Every row is only stretched. All on the thread that asks: helpers
    /// that do not get their turn, because other programs are busy too, held up every picture.</summary>
    /// <param name="to">Room for <paramref name="wide"/> x <see cref="FloorHigh"/> points.</param>
    /// <param name="seen">How far the colours go, in units of the road.</param>
    /// <param name="size">How large a unit is on a row of the floor.</param>
    public void Floor(byte[] to, int wide, double camera, double seen, Func<double, double> size)
    {
        for (int row = 0; row < FloorHigh; row++)
        {
            double k = Math.Max(.012, size(FloorTop + row + .5)), step = 1 / k, first = camera + (.5 - wide / 2.0) * step;
            int level = Math.Clamp((int)Math.Log2(step), 0, Levels), length = FloorWide >> level;
            var line = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(to.AsSpan(row * wide * 4, wide * 4));
            // Where the colours begin to fade and where they end on this row.
            int fade = (int)Math.Clamp((seen - Edge - first) * k, 0, wide), end = (int)Math.Clamp((seen - first) * k, 0, wide);
            Row(line, _floor[level].AsSpan(row * length, length), _pencil[level].AsSpan(row * length, length), first / (1 << level) - .5, step / (1 << level), fade, end);
        }
    }

    /// <summary>One row: the floor from point <paramref name="at"/> of it on, <paramref name="by"/> further for each point of the line. In colour up to <paramref name="fade"/>, in pencil from <paramref name="end"/> on.</summary>
    internal static void Row(Span<uint> line, ReadOnlySpan<uint> colour, ReadOnlySpan<uint> pencil, double at, double by, int fade, int end)
    {
        int length = colour.Length;
        at -= Math.Floor(at / length) * length;
        long u = (long)(at * 65536), d = (long)(by * 65536), all = (long)length << 16;
        int done = Avx2.IsSupported && 8 * d < all ? Eights(line, colour, pencil, ref u, d, all, fade, end) : 0;
        for (int x = done; x < line.Length; x++)
        {
            int i = (int)(u >> 16), j = i + 1 == length ? 0 : i + 1;
            uint t = (uint)(u >> 8) & 255;
            if (x < fade) line[x] = Mix(colour[i], colour[j], t);
            else if (x >= end) line[x] = Mix(pencil[i], pencil[j], t);
            else line[x] = Mix(Mix(colour[i], colour[j], t), Mix(pencil[i], pencil[j], t), (uint)((x - fade + 1) * 256L / (end - fade + 1)));
            if ((u += d) >= all) u -= all;
        }
    }

    /// <summary>The same for eight points at once, as far as whole eights go: one thread is as quick with it as all of them were without. Gives how many points are done.</summary>
    private static unsafe int Eights(Span<uint> line, ReadOnlySpan<uint> colour, ReadOnlySpan<uint> pencil, ref long u, long d, long all, int fade, int end)
    {
        var whole = Vector256.Create((int)all);
        var last = Vector256.Create((int)all - 1);
        var length = Vector256.Create(colour.Length);
        var step = Vector256.Create((int)(8 * d));
        var at = Vector256.Create((int)u) + Vector256.Create(0, 1, 2, 3, 4, 5, 6, 7) * (int)d;
        at -= Avx2.CompareGreaterThan(at, last) & whole;
        // How far each point is from colour to pencil, of 256.
        var count = Vector256.Create(1f, 2, 3, 4, 5, 6, 7, 8) - Vector256.Create((float)fade);
        var (steps, full) = (Vector256.Create((float)(end - fade + 1)), Vector256.Create(256f));
        int x = 0;
        fixed (uint* to = line, inColour = colour, inPencil = pencil)
            for (; x + 8 <= line.Length; x += 8)
            {
                var i = at >>> 16;
                var j = i + Vector256<int>.One;
                j = Avx2.AndNot(Avx2.CompareEqual(j, length), j);
                var t = ((at >>> 8) & Vector256.Create(255)).AsUInt32();
                Vector256<uint> Of(uint* from) => Mix(Avx2.GatherVector256(from, i, 4), Avx2.GatherVector256(from, j, 4), t);
                Vector256<uint> made;
                if (x + 8 <= fade) made = Of(inColour);
                else if (x >= end) made = Of(inPencil);
                else
                {
                    var share = Vector256.ConvertToInt32(Vector256.Max(Vector256<float>.Zero, Vector256.Min(full, Vector256.Floor((count + Vector256.Create((float)x)) * full / steps)))).AsUInt32();
                    var after = Vector256.GreaterThanOrEqual(Vector256.Create(x) + Vector256.Create(0, 1, 2, 3, 4, 5, 6, 7), Vector256.Create(end)).AsUInt32();
                    made = Mix(Of(inColour), Of(inPencil), Vector256.ConditionalSelect(after, Vector256.Create(256u), share));
                }
                made.Store(to + x);
                at += step;
                at -= Avx2.CompareGreaterThan(at, last) & whole;
            }
        u = at[0];
        return x;
    }

    private static Vector256<uint> Mix(Vector256<uint> a, Vector256<uint> b, Vector256<uint> t)
    {
        var two = Vector256.Create(0xff00ffu);
        var one = Vector256.Create(0xff00u);
        var (rb, g) = (a & two, a & one);
        rb = ((rb << 8) + ((b & two) - rb) * t >>> 8) & two;
        g = ((g << 8) + ((b & one) - g) * t >>> 8) & one;
        return Vector256.Create(0xff000000u) | rb | g;
    }
}
