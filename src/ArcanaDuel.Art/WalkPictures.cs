namespace ArcanaDuel.Art;

/// <summary>
/// The places of career mode to walk through: each is three pictures of 1920 x 1080 side by side (docs/new-look-art/source/ui-walk.js), in colour and as a pencil drawing for what nobody has walked yet.
/// They are read beside the screen, the pencil ones made from the coloured ones. Only the last two places are kept: each takes about 50 MB.
/// </summary>
public static class WalkPictures
{
    public const int Tiles = 3, TileWide = 1920, TileHigh = 1080;

    private sealed record Tile(Picture Colour, Picture Pencil);

    private static readonly LinkedList<(string Id, Task<Tile>[] Tiles)> Kept = new();

    /// <summary>One third of a place, or null while it is read. <paramref name="id"/>: as in <see cref="Places"/>.</summary>
    public static Picture? Of(string id, int tile, bool pencil)
    {
        var read = Ask(id)[tile];
        if (NewLook.Wait) read.Wait();
        return read.IsCompletedSuccessfully ? pencil ? read.Result.Pencil : read.Result.Colour : null;
    }

    /// <summary>True when the whole place can be shown.</summary>
    public static bool IsReady(string id) => Ask(id).All(t => t.IsCompleted);

    private static Task<Tile>[] Ask(string id)
    {
        lock (Kept)
        {
            for (var n = Kept.First; n is not null; n = n.Next)
                if (n.Value.Id == id)
                {
                    if (n != Kept.First) { Kept.Remove(n); Kept.AddFirst(n); }
                    return n.Value.Tiles;
                }
            var tiles = Enumerable.Range(0, Tiles).Select(i => Task.Run(() => Read(id, i))).ToArray();
            Kept.AddFirst((id, tiles));
            if (Kept.Count > 2) Kept.RemoveLast();
            return tiles;
        }
    }

    private static Tile Read(string id, int tile)
    {
        using var file = typeof(WalkPictures).Assembly.GetManifestResourceStream($"walk.{id}.{tile}.jpg") ?? throw new InvalidOperationException($"There is no picture of {id} to walk in.");
        var (w, h, pixels) = Jpeg.Read(file);
        return new Tile(new Picture(w, h, pixels, 1, 0, 0), new Picture(w, h, Pencil(pixels), 1, 0, 0));
    }

    /// <summary>Pencil on cream paper: the light of the picture and none of its colour, a little paler.</summary>
    private static byte[] Pencil(byte[] from)
    {
        var to = new byte[from.Length];
        for (int i = 0; i < to.Length; i += 4)
        {
            double v = (from[i] * .11 + from[i + 1] * .59 + from[i + 2] * .3) / 255;
            v = .30 + .70 * Math.Pow(v, .85);
            (to[i], to[i + 1], to[i + 2], to[i + 3]) = ((byte)(226 * v), (byte)(243 * v), (byte)(250 * v), 255);
        }
        return to;
    }
}
