using System.Text;

namespace ArcanaDuel.Render.Draw2D;

/// <summary>
/// Where one glyph sits in the atlas bitmap and how to place it. All sizes are in pixels of the atlas's size; the picture is top-down.
/// <see cref="Left"/> and <see cref="Top"/> place the top-left corner of the picture from the pen: x = pen + Left, y = baseline + Top
/// (<b>Top is measured from the baseline downward</b>, so it is negative for a letter that rises above the baseline, e.g. about -cap height for "A").
/// <see cref="UV"/> is the picture's rectangle in 0..1 texture coordinates of the atlas bitmap AS IT IS NOW (when the atlas grows the UVs change: ask again).
/// A glyph with nothing to draw (space) has <see cref="PixelW"/> = <see cref="PixelH"/> = 0 and an empty UV, but still an <see cref="Advance"/>.
/// </summary>
public readonly record struct GlyphBox(RectF UV, int PixelW, int PixelH, float Left, float Top, float Advance);

/// <summary>
/// The glyphs of one <see cref="TrueType"/> face at one pixel size, drawn by <see cref="Raster"/> (nonzero fill) into ONE alpha (R8) bitmap, top-down.
/// The scale is pixelSize / unitsPerEm and y is flipped, so a pixel size is the em height. Each glyph is drawn with its origin on a whole pixel;
/// glyphs are packed in rows (1 pixel apart) and the bitmap grows (power of two) when the next one does not fit.
/// <para>
/// The CPU side (everything but <see cref="Draw"/>) needs no GL context. <see cref="Draw"/> keeps one alpha texture on the canvas you draw with and
/// re-uploads it when glyphs were added. Not thread safe.
/// </para>
/// </summary>
public sealed class GlyphAtlas
{
    private readonly record struct Slot(int X, int Y, int W, int H, float Left, float Top);

    private readonly TrueType face;
    private readonly float scale;
    private readonly Dictionary<int, Slot> slots = new(); // by glyph index
    private readonly Dictionary<int, int> glyphOf = new(); // codepoint -> glyph index

    private byte[] bitmap;
    private int width = 256, height = 256;
    private int cursorX = 1, shelfY = 1, shelfH;
    private int version; // bumps when the bitmap changes

    private Canvas2D? canvas; // where the texture lives
    private int tex, texW, texH, texVersion = -1;

    public GlyphAtlas(TrueType face, float pixelSize)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (!(pixelSize > 0f) || !float.IsFinite(pixelSize)) throw new ArgumentOutOfRangeException(nameof(pixelSize));
        this.face = face;
        PixelSize = pixelSize;
        scale = pixelSize / face.UnitsPerEm;
        bitmap = new byte[width * height];
    }

    public TrueType Face => face;
    public float PixelSize { get; }

    /// <summary>Height from the baseline UP to the top of a line, in px.</summary>
    public float Ascent => face.Ascent * scale;

    /// <summary><b>Negative</b>, as in the font: the baseline's distance to the bottom of a line is -Descent px.</summary>
    public float Descent => face.Descent * scale;

    public float LineGap => face.LineGap * scale;

    /// <summary>The distance from one baseline to the next: Ascent - Descent + LineGap, in px.</summary>
    public float LineHeight => (face.Ascent - face.Descent + face.LineGap) * scale;

    public int BitmapWidth => width;
    public int BitmapHeight => height;

    /// <summary>The atlas picture: <see cref="BitmapWidth"/> x <see cref="BitmapHeight"/> alpha bytes, top row first. Changes (and may grow) when glyphs are added.</summary>
    public ReadOnlySpan<byte> Bitmap => bitmap.AsSpan(0, width * height);

    // ------------------------------------------------------------------------------------------------ adding glyphs

    /// <summary>Makes sure every glyph of the text is in the atlas.</summary>
    public void AddString(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        foreach (var r in s.EnumerateRunes()) AddCodepoint(r.Value);
    }

    /// <summary>Makes sure the glyph of the Unicode codepoint is in the atlas (a codepoint the font lacks gets the font's missing-glyph box).</summary>
    public void AddCodepoint(int codepoint) => AddGlyph(GlyphOf(codepoint));

    /// <summary>The box of a codepoint's glyph (adds it first when it is not there yet).</summary>
    public GlyphBox Glyph(int codepoint)
    {
        int g = GlyphOf(codepoint);
        AddGlyph(g);
        return Box(g);
    }

    private int GlyphOf(int codepoint)
    {
        if (!glyphOf.TryGetValue(codepoint, out int g)) glyphOf[codepoint] = g = face.GlyphIndex(codepoint);
        return g;
    }

    private GlyphBox Box(int g)
    {
        var s = slots[g];
        float advance = face.AdvanceWidth(g) * scale;
        if (s.W == 0 || s.H == 0) return new GlyphBox(new RectF(0, 0, 0, 0), 0, 0, 0, 0, advance);
        var uv = new RectF((float)s.X / width, (float)s.Y / height, (float)s.W / width, (float)s.H / height);
        return new GlyphBox(uv, s.W, s.H, s.Left, s.Top, advance);
    }

    private void AddGlyph(int g)
    {
        if (slots.ContainsKey(g)) return;
        var path = face.Outline(g);
        var b = path.Bounds(Matrix2D.Identity); // font units, y up
        if (b.IsEmpty)
        {
            slots[g] = new Slot(0, 0, 0, 0, 0, 0);
            return;
        }

        // Pixel box on the pen/baseline grid (y down): x from xMin*s to xMax*s, y from -yMax*s to -yMin*s.
        int ix0 = (int)MathF.Floor(b.X * scale), ix1 = (int)MathF.Ceiling(b.Right * scale);
        int iy0 = (int)MathF.Floor(-b.Bottom * scale), iy1 = (int)MathF.Ceiling(-b.Y * scale);
        int w = Math.Max(1, ix1 - ix0), h = Math.Max(1, iy1 - iy0);
        // x' = x*s - ix0, y' = -y*s - iy0: the box's top-left lands on pixel (0, 0).
        var m = new Matrix2D(scale, 0f, 0f, -scale, -ix0, -iy0);
        var mask = Raster.Fill(path, FillRule.NonZero, w, h, m);
        if (mask.IsEmpty)
        {
            slots[g] = new Slot(0, 0, 0, 0, 0, 0);
            return;
        }

        var (px, py) = Place(mask.Width, mask.Height);
        for (int row = 0; row < mask.Height; row++)
            Buffer.BlockCopy(mask.Alpha, row * mask.Width, bitmap, (py + row) * width + px, mask.Width);
        slots[g] = new Slot(px, py, mask.Width, mask.Height, ix0 + mask.OffsetX, iy0 + mask.OffsetY);
        version++;
    }

    // Row (shelf) packing with one pixel of room round every glyph.
    private (int X, int Y) Place(int w, int h)
    {
        while (w + 2 > width) Grow(width * 2, height);
        if (cursorX + w + 1 > width)
        {
            shelfY += shelfH + 1;
            cursorX = 1;
            shelfH = 0;
        }
        while (shelfY + h + 1 > height) Grow(width, height * 2);
        int x = cursorX, y = shelfY;
        cursorX += w + 1;
        shelfH = Math.Max(shelfH, h);
        return (x, y);
    }

    private void Grow(int newW, int newH)
    {
        var grown = new byte[newW * newH];
        for (int row = 0; row < height; row++) Buffer.BlockCopy(bitmap, row * width, grown, row * newW, width);
        bitmap = grown;
        width = newW;
        height = newH;
        version++;
    }

    // ------------------------------------------------------------------------------------------------ measuring

    /// <summary>
    /// The size of a single line of text in px: the sum of the advances (plus the kerning between neighbours when <paramref name="kern"/>),
    /// and <see cref="LineHeight"/> tall. Control characters (newline, tab) have no width. No wrapping. Needs no glyph in the atlas.
    /// </summary>
    public (float Width, float Height) Measure(string s, bool kern)
    {
        ArgumentNullException.ThrowIfNull(s);
        float pen = 0f;
        int prev = -1;
        foreach (var r in s.EnumerateRunes())
        {
            if (Rune.IsControl(r)) continue;
            int g = GlyphOf(r.Value);
            if (kern && prev >= 0) pen += face.Kerning(prev, g) * scale;
            pen += face.AdvanceWidth(g) * scale;
            prev = g;
        }
        return (pen, LineHeight);
    }

    // ------------------------------------------------------------------------------------------------ drawing (needs a GL context)

    /// <summary>
    /// Draws one line of text with the canvas: the pen starts at (<paramref name="x"/>, <paramref name="y"/>) where <b>y is the BASELINE</b> (top-left origin canvas).
    /// Adds missing glyphs, (re)uploads the atlas texture when needed (one alpha texture per canvas, kept between calls) and draws each glyph with
    /// <see cref="Canvas2D.DrawMask(int, RectF, RectF, ColorF)"/> on a whole-pixel position. The only method here that needs a current GL context.
    /// </summary>
    public void Draw(Canvas2D c, string s, float x, float y, ColorF color, bool kern)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(s);
        AddString(s);
        EnsureTexture(c);

        float pen = x;
        float baseline = MathF.Round(y);
        int prev = -1;
        foreach (var r in s.EnumerateRunes())
        {
            if (Rune.IsControl(r)) continue;
            int g = GlyphOf(r.Value);
            if (kern && prev >= 0) pen += face.Kerning(prev, g) * scale;
            var box = Box(g);
            if (box.PixelW > 0)
                c.DrawMask(tex, new RectF(MathF.Round(pen) + box.Left, baseline + box.Top, box.PixelW, box.PixelH), box.UV, color);
            pen += box.Advance;
            prev = g;
        }
    }

    private void EnsureTexture(Canvas2D c)
    {
        if (!ReferenceEquals(canvas, c))
        {
            canvas = c; // an old texture belongs to another canvas, which deletes it itself
            tex = 0;
        }
        if (tex != 0 && (texW != width || texH != height))
        {
            c.DeleteTexture(tex); // flushes what was queued with the old picture first
            tex = 0;
        }
        if (tex == 0)
        {
            tex = c.CreateTexture(bitmap.AsSpan(0, width * height), width, height, alphaOnly: true);
            texW = width;
            texH = height;
            texVersion = version;
        }
        else if (texVersion != version)
        {
            c.UpdateTexture(tex, 0, 0, width, height, bitmap.AsSpan(0, width * height));
            texVersion = version;
        }
    }
}
