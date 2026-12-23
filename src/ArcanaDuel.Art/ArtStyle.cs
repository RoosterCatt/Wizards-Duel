namespace ArcanaDuel.Art;

/// <summary>How a drawing is painted.</summary>
public enum ArtStyle
{
    /// <summary>A card: today's drawing with the new lines, shading and grain (called "new" in the sources of the pictures).</summary>
    Middle,
    /// <summary>Everything else, and a damage card with a damage sun card on it: loose double lines, scribbled shadows.</summary>
    Wild,
}

/// <summary>Which drawing to paint, and how.</summary>
/// <param name="Entry">The name in the file.</param>
/// <param name="New">In the new file (<c>wilder.txt</c>); else in the old one (<c>doodles.txt</c>).</param>
public readonly record struct ArtPick(string Entry, bool New, ArtStyle Style);

/// <summary>A painted drawing: <see cref="Width"/> x <see cref="Height"/> pixels, blue green red alpha, premultiplied, top row first.</summary>
/// <param name="Scale">Pixels for one unit of the drawing's frame (120 x 90, ground at 80).</param>
/// <param name="OriginX">The pixel where the frame's 0 0 is, from the left of the picture.</param>
/// <param name="OriginY">The same from the top.</param>
public sealed record Picture(int Width, int Height, byte[] Pixels, double Scale, double OriginX, double OriginY)
{
    /// <summary>The place of the picture in the frame of the drawing, in frame units.</summary>
    public (double X, double Y, double Width, double Height) Place => (-OriginX / Scale, -OriginY / Scale, Width / Scale, Height / Scale);
}
