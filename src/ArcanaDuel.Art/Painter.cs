using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Art;

/// <summary>Paints a drawing into pixels. No screen, no clock, no shared state: the same call gives the same bytes, on any thread and in both versions of the game.</summary>
public static class Painter
{
    /// <summary>A picture never gets larger than this on a side.</summary>
    public const int MostPixels = 2600;

    /// <summary>The ground of the drawings' frame: the feet stand at 60 80.</summary>
    private const float FootX = 60, FootY = 80;

    /// <summary>The seed of all pictures: every card and figure has the same hand.</summary>
    private const double Seed = 3;

    /// <param name="book">The drawings.</param>
    /// <param name="pick">Which one (<see cref="ArtBook.Pick"/>).</param>
    /// <param name="colour">The school's colour, <c>#rrggbb</c>.</param>
    /// <param name="scale">Pixels for one unit of the 120 x 90 frame.</param>
    /// <param name="grey">0 = full colour, up to 1: for a card that cannot be paid for.</param>
    /// <param name="wear">The gear a wizard wears instead of its own (<see cref="PictureKey.Wear"/>).</param>
    public static Picture Paint(ArtBook book, ArtPick pick, string colour, double scale, double grey = 0, string wear = "")
    {
        ArgumentNullException.ThrowIfNull(book);
        if (!(scale > 0)) throw new ArgumentOutOfRangeException(nameof(scale));
        if (Look.Pieces.Is(pick.Entry))
        {
            var (made, under) = Look.Pieces.Make(book, pick.Entry, colour);
            return Paint(made, ArtStyle.Wild, 1, scale, grey, under);
        }
        var (parts, size) = book.Parts(pick, colour, wear);
        return Paint(parts, pick.Style, size, scale, grey);
    }

    internal static Picture Paint(IReadOnlyList<ArtPart> parts, ArtStyle style, double size, double scale, double grey, Look.Shadow under = default)
    {
        bool wild = style == ArtStyle.Wild;
        // A new drawing is painted in the units it was drawn in: its lines are as wide there as they are meant to be. An old one is drawn in the frame itself.
        float q = wild ? (float)(1 / size) : 1;
        var paint = wild ? Matrix2D.Translate(-FootX, -FootY) * Matrix2D.Scale(q, q) : Matrix2D.Identity;
        var strokes = Stroke.All(parts, paint, wild ? .9 : .42, Seed);
        double k = scale / q, footX = wild ? FootX * scale : 0, footY = wild ? FootY * scale : 0;
        if (strokes.Count == 0) return new Picture(1, 1, new byte[4], scale, 0, 0);

        double x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9;
        foreach (var s in strokes)
        {
            // A pressed line swells; five units of that fit into the room round the picture.
            double r = Math.Max(s.Width / 2, s.Width * (wild ? 1.25 : 1.06) * PenLine.Swell / 2 - 5);
            x0 = Math.Min(x0, s.X0 - r); x1 = Math.Max(x1, s.X1 + r);
            y0 = Math.Min(y0, s.Y0 - r); y1 = Math.Max(y1, s.Y1 + r);
        }
        double halo = wild ? 3.2 : 3.4, heavy = wild ? 1.6 : 1.7, pad = halo + heavy + 1 + (wild ? PenLine.LooseStray - 1 : 0);
        pad += 1 / k;     // and a pixel, for a very small picture
        x0 -= pad; y0 -= pad; x1 += pad; y1 += pad;
        if (under.Strength > 0) (x1, y1) = (x1 + under.X, y1 + under.Y);
        double most = Math.Max(x1 - x0, y1 - y0) * k;
        if (most > MostPixels) return Paint(parts, style, size, scale * MostPixels / (most + 1), grey, under);

        int w = Math.Max(1, (int)Math.Ceiling((x1 - x0) * k)), h = Math.Max(1, (int)Math.Ceiling((y1 - y0) * k));
        double ox = -x0 * k, oy = -y0 * k;
        var sheet = new Sheet(w, h);
        Ink ink = new(), inside = new(), lines = new();

        var masks = new CoverageMask?[strokes.Count];
        for (int i = 0; i < strokes.Count; i++)
            if (strokes[i].Part.Fill is not null) masks[i] = Fill(strokes[i], k, ox, oy, w, h);

        // The sticker edge under everything, then the heavy outline of the whole figure.
        string pen = wild ? ArtColours.WildInk : ArtColours.Ink;
        Edge(2 * (halo + heavy), under.Halo ?? ArtColours.Halo, true);
        Edge(2 * heavy, pen, false);

        for (int i = 0; i < strokes.Count; i++)
        {
            var s = strokes[i];
            double seed = Seed + i;
            if (masks[i] is { IsEmpty: false } mask)
            {
                inside.Clear(mask.OffsetX, mask.OffsetY, mask.OffsetX + mask.Width, mask.OffsetY + mask.Height, w, h).Shape(mask);
                sheet.Paint(inside, s.Part.Fill!);
                Shading.Lay(sheet, s, inside, lines, wild, k, ox, oy, Seed);
            }
            if (s.Width <= 0 || s.Part.Line is null) continue;
            bool isInk = s.Part.Line is ArtColours.Ink or ArtColours.OldInk, loose = wild && isInk && !s.Part.Detail && s.Least > 16;
            string line = isInk ? pen : s.Part.Line;
            double reach = s.Width * PenLine.Swell + 2 + (loose ? PenLine.LooseStray + 1 : 0);
            Window(s, reach);
            foreach (var t in s.Tracks)
            {
                PenLine.Pressed(ink, t, s.Width * (wild ? 1.25 : 1.06), seed, k, ox, oy);
                if (loose) PenLine.Loose(ink, t, Seed + i * 3 + 5, k, ox, oy);
            }
            sheet.Paint(ink, line);
        }
        if (under.Strength > 0) sheet.Under(under.X * k, under.Y * k, (float)under.Strength);
        // The foot is where a wild drawing is painted round; the frame's 0 0 lies up and left of it.
        return new Picture(w, h, sheet.Bytes(grey), scale, ox - footX, oy - footY);

        void Window(Stroke s, double reach) => ink.Clear((s.X0 - reach) * k + ox - 1, (s.Y0 - reach) * k + oy - 1, (s.X1 + reach) * k + ox + 1, (s.Y1 + reach) * k + oy + 1, w, h);

        void Edge(double more, string colour, bool fill)
        {
            ink.Clear(0, 0, w, h, w, h);
            for (int i = 0; i < strokes.Count; i++)
            {
                var s = strokes[i];
                if (s.Part.Detail) continue;
                if (fill && masks[i] is { IsEmpty: false } mask) ink.Shape(mask);
                foreach (var t in s.Tracks) PenLine.Even(ink, t, s.Width + more, k, ox, oy);
            }
            sheet.Paint(ink, colour);
        }
    }

    private static CoverageMask Fill(Stroke s, double k, double ox, double oy, int w, int h)
    {
        var path = new PathGeometry();
        foreach (var t in s.Tracks)
        {
            path.MoveTo(t.Points[0].X * k + ox, t.Points[0].Y * k + oy);
            for (int i = 1; i < t.Points.Length; i++) path.LineTo(t.Points[i].X * k + ox, t.Points[i].Y * k + oy);
            path.Close();
        }
        return Raster.Fill(path, FillRule.NonZero, w, h, Matrix2D.Identity);
    }
}
