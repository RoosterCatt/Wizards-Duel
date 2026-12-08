using System;
using System.Collections.Generic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Gives a <see cref="GlyphAtlas"/> for a weight and pixel size. The toolkit text elements measure and draw through this.</summary>
public interface IFontProvider
{
    /// <summary>The atlas for the weight at a pixel size (cached: the same size and weight give the same atlas, so a drawn glyph is cut once).</summary>
    GlyphAtlas Atlas(bool bold, double pixelSize);
}

/// <summary>
/// The toolkit's fonts: the embedded Lato Regular and Bold, each kept as one <see cref="TrueType"/> face, with a cache of atlases by
/// (weight, rounded pixel size) so a size drawn every frame is rasterised once. The pixel size is rounded to the nearest half-pixel for the key.
/// </summary>
public sealed class UiFonts : IFontProvider
{
    private readonly TrueType regular;
    private readonly TrueType bold;
    private readonly Dictionary<(bool Bold, int HalfPx), GlyphAtlas> atlases = new();

    /// <summary>Build from two TrueType faces.</summary>
    public UiFonts(TrueType regular, TrueType bold)
    {
        this.regular = regular ?? throw new ArgumentNullException(nameof(regular));
        this.bold = bold ?? throw new ArgumentNullException(nameof(bold));
    }

    /// <summary>The default fonts: the embedded Lato Regular and Bold.</summary>
    public static UiFonts Lato() => new(TrueType.Read(Fonts.Regular()), TrueType.Read(Fonts.Bold()));

    public GlyphAtlas Atlas(bool bold, double pixelSize)
    {
        if (!(pixelSize > 0)) pixelSize = 1;
        int halfPx = (int)Math.Round(pixelSize * 2);
        var key = (bold, halfPx);
        if (!atlases.TryGetValue(key, out var atlas))
            atlases[key] = atlas = new GlyphAtlas(bold ? this.bold : regular, halfPx / 2f);
        return atlas;
    }
}
