using System.Runtime.CompilerServices;
using ArcanaDuel.Art;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The painted pictures of the new look (<see cref="NewLook"/>) for the GL screens: painted by <see cref="ArcanaDuel.Art.Painter"/> beside the screen, sent to the graphics card once and kept there
/// while they are used. The screen is drawn again every frame, so a picture that is ready simply shows; until then <see cref="Draw"/> says no and the caller draws the old one.
/// The graphics card only halves a picture well, so it is painted at about the size it is seen.
/// </summary>
internal static class PaintedArt
{
    private static readonly PictureStore<Picture> Store = new(ArtBook.Game, p => p, 128L << 20);
    private static readonly ConditionalWeakTable<Canvas2D, Sent> OnCard = new();

    /// <summary>The last size shown of a picture, for the moment a new size is being painted.</summary>
    private static readonly Dictionary<PictureKey, PictureKey> LastSize = new();

    public static bool Has(string name) => NewLook.On && ArtBook.Game.Has(name);

    /// <summary>Asks for a picture that is needed soon, at the size last used for that kind.</summary>
    public static void Ask(PictureKey key) => Store.Take(key);

    /// <summary>Draws the picture in the 120 x 90 frame (or a wizard's 100 x 160) now in force. False = it is not painted yet, nothing was drawn.</summary>
    /// <param name="fit">One that pokes out of the 120 x 90 frame is made smaller, as on a card.</param>
    public static bool Draw(DrawingContext dc, string name, string colour, bool dim = false, bool wild = false, string wear = "", bool fit = false)
    {
        double scale = StepAbove(dc.Scale());
        var key = new PictureKey(name, wild, ArtColours.Fresh(colour), scale, dim, wear);
        var anySize = key with { Scale = 0 };
        var picture = Store.Take(key);
        lock (LastSize)
        {
            if (picture is not null) LastSize[anySize] = key;
            else if (LastSize.TryGetValue(anySize, out var last)) picture = Store.Take(last);
        }
        if (picture is null) return false;

        var (x, y, w, h) = picture.Place;
        if (fit)
        {
            double l = Math.Min(0, x), t = Math.Min(0, y), r = Math.Max(120, x + w), b = Math.Max(90, y + h), k = Math.Min(1, Math.Min(120 / (r - l), 90 / (b - t)));
            if (k < 1) (x, y, w, h) = ((120 - k * (r - l)) / 2 + k * (x - l), (90 - k * (b - t)) / 2 + k * (y - t), k * w, k * h);
        }
        dc.DrawImage(OnCard.GetOrCreateValue(dc.Canvas).Texture(dc.Canvas, picture), new Rect(x, y, w, h));
        return true;
    }

    /// <summary>A picture that is not one of the drawings, on the graphics card.</summary>
    internal static int TextureOf(DrawingContext dc, Picture picture) => OnCard.GetOrCreateValue(dc.Canvas).Texture(dc.Canvas, picture);

    /// <summary>A picture without holes that changes every time, on the graphics card. The last size used is kept.</summary>
    internal static int MovingOf(DrawingContext dc, byte[] points, int wide, int high)
    {
        var last = Movings.GetOrCreateValue(dc.Canvas);
        if (last.Texture == 0 || last.Wide != wide || last.High != high)
        {
            if (last.Texture != 0) dc.Canvas.DeleteTexture(last.Texture);
            (last.Texture, last.Wide, last.High) = (dc.Canvas.CreateTexture(default, wide, high, alphaOnly: false), wide, high);
        }
        else dc.Canvas.Flush();              // what was drawn with the picture before this one
        dc.Canvas.UpdateSolid(last.Texture, points);
        return last.Texture;
    }

    private sealed class MovingTexture { public int Texture, Wide, High; }
    private static readonly ConditionalWeakTable<Canvas2D, MovingTexture> Movings = new();

    /// <summary>The next size up: every step is 1.41 times the one before, so a picture is never blown up and never shrunk to less than 0.7.</summary>
    internal static double StepAbove(double scale) => Math.Clamp(Math.Pow(2, Math.Ceiling(Math.Log2(Math.Max(scale, 0.01)) * 2 - 0.05) / 2), 0.5, 8);

    /// <summary>The pictures one canvas has on the graphics card.</summary>
    private sealed class Sent
    {
        private const long Room = 160L << 20;
        private readonly Dictionary<Picture, LinkedListNode<(Picture Picture, int Texture)>> kept = new(ReferenceEqualityComparer.Instance);
        private readonly LinkedList<(Picture Picture, int Texture)> newest = new();
        private long bytes;

        public int Texture(Canvas2D canvas, Picture picture)
        {
            if (kept.TryGetValue(picture, out var node))
            {
                newest.Remove(node);
                newest.AddFirst(node);
                return node.Value.Texture;
            }
            int texture = canvas.CreateTexture(Straight(picture), picture.Width, picture.Height, alphaOnly: false);
            kept[picture] = newest.AddFirst((picture, texture));
            bytes += picture.Pixels.LongLength;
            while (bytes > Room && newest.Count > 1)
            {
                var last = newest.Last!.Value;
                newest.RemoveLast();
                kept.Remove(last.Picture);
                bytes -= last.Picture.Pixels.LongLength;
                canvas.DeleteTexture(last.Texture);
            }
            return texture;
        }

        /// <summary>Red green blue alpha with plain colours, as the canvas takes them.</summary>
        private static byte[] Straight(Picture p)
        {
            var to = new byte[p.Pixels.Length];
            for (int i = 0; i < to.Length; i += 4)
            {
                int a = p.Pixels[i + 3];
                if (a == 0) continue;
                byte Plain(byte v) => (byte)Math.Min(255, (v * 255 + a / 2) / a);
                (to[i], to[i + 1], to[i + 2], to[i + 3]) = (Plain(p.Pixels[i + 2]), Plain(p.Pixels[i + 1]), Plain(p.Pixels[i]), (byte)a);
            }
            return to;
        }
    }
}
