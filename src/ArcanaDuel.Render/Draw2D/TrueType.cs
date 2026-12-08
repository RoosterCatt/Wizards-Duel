using System.Text;

namespace ArcanaDuel.Render.Draw2D;

/// <summary>
/// A minimal TrueType reader (an sfnt with <c>glyf</c> outlines; no packages). It reads the tables text needs:
/// head, maxp, hhea, hmtx, cmap (formats 4 and 12), loca + glyf (simple and composite glyphs), name, and an optional kern (format 0).
/// <para>
/// <b>Axis:</b> every number that comes out in "font units" (<see cref="Outline"/>, <see cref="AdvanceWidth"/>, <see cref="Ascent"/> ...)
/// is in the font's own space: the origin is the pen position on the baseline, <b>y grows UP</b> (a capital letter has a positive top, a descender a negative one).
/// A caller that draws top-down flips it with its <see cref="Matrix2D"/> (scale (s, -s)).
/// </para>
/// Kerning comes from the GPOS <c>kern</c> feature (pair adjustment, formats 1 and 2, x advance only) when the font has one, else from the old <c>kern</c> table.
/// Left out on purpose: CFF (OpenType "OTTO") outlines, GSUB, the rest of GPOS (marks, contextual kerning, script/language selection: every <c>kern</c> lookup is used),
/// hinting, variations, TrueType collections, composite glyphs placed by matching points (their offset is taken as 0).
/// </summary>
public sealed class TrueType
{
    private readonly byte[] data;
    private readonly Dictionary<string, (int Offset, int Length)> tables = new();

    private readonly int glyfOffset, locaOffset, hmtxOffset;
    private readonly int numHMetrics;
    private readonly bool longLoca;
    private int cmap4 = -1, cmap12 = -1; // absolute offsets of the subtables, or -1
    private readonly List<(int Offset, int Pairs)> kernTables = new();
    private readonly List<List<int>> gposKern = new(); // per kern lookup: absolute offsets of its PairPos subtables
    private readonly Dictionary<uint, int> kernCache = new();

    /// <summary>Font design units per em (Lato: 2000).</summary>
    public int UnitsPerEm { get; }

    /// <summary>Distance from the baseline UP to the top of a line, in font units (hhea.ascender).</summary>
    public float Ascent { get; }

    /// <summary>Distance from the baseline to the bottom of a line, in font units, <b>negative</b> as in the font (hhea.descender): a line is Ascent - Descent + LineGap tall.</summary>
    public float Descent { get; }

    /// <summary>Extra space between two lines, in font units (hhea.lineGap).</summary>
    public float LineGap { get; }

    public int GlyphCount { get; }

    /// <summary>True when the font has kerning data we read: a GPOS <c>kern</c> feature or an old-style <c>kern</c> table.</summary>
    public bool HasKerning => gposKern.Count > 0 || kernTables.Count > 0;

    private TrueType(byte[] ttf)
    {
        data = ttf;
        if (data.Length < 12) throw new InvalidDataException("Not a TrueType font: too short.");
        uint version = U32(0);
        if (version == 0x4F54544F) throw new NotSupportedException("OpenType font with CFF outlines (OTTO) is not supported; a TrueType glyf font is needed.");
        if (version != 0x00010000 && version != 0x74727565) throw new InvalidDataException($"Not a TrueType font: sfnt version 0x{version:X8}.");

        int numTables = U16(4);
        for (int i = 0; i < numTables; i++)
        {
            int rec = 12 + 16 * i;
            string tag = Encoding.ASCII.GetString(data, rec, 4);
            int off = (int)U32(rec + 8), len = (int)U32(rec + 12);
            if (off < 0 || len < 0 || (long)off + len > data.Length) throw new InvalidDataException($"Table '{tag}' lies outside the file.");
            tables[tag] = (off, len);
        }

        int head = Need("head"), maxp = Need("maxp"), hhea = Need("hhea");
        hmtxOffset = Need("hmtx");
        locaOffset = Need("loca");
        if (!tables.ContainsKey("glyf")) throw new NotSupportedException("No glyf table: only TrueType outlines are supported.");
        glyfOffset = tables["glyf"].Offset;

        UnitsPerEm = U16(head + 18);
        if (UnitsPerEm <= 0) throw new InvalidDataException("unitsPerEm is 0.");
        longLoca = S16(head + 50) != 0;
        GlyphCount = U16(maxp + 4);
        Ascent = S16(hhea + 4);
        Descent = S16(hhea + 6);
        LineGap = S16(hhea + 8);
        numHMetrics = U16(hhea + 34);

        ReadCmap();
        ReadKern();
        ReadGposKern();
    }

    /// <summary>Reads a TrueType font file (a <c>.ttf</c>). The bytes are copied.</summary>
    /// <exception cref="InvalidDataException">Not a font, or damaged.</exception>
    /// <exception cref="NotSupportedException">A font without glyf outlines (CFF).</exception>
    public static TrueType Read(ReadOnlySpan<byte> ttf) => new(ttf.ToArray());

    // ------------------------------------------------------------------------------------------------ raw reads

    private int Need(string tag)
        => tables.TryGetValue(tag, out var t) ? t.Offset : throw new InvalidDataException($"The font has no '{tag}' table.");

    private void Check(int o, int n)
    {
        if (o < 0 || n < 0 || (long)o + n > data.Length) throw new InvalidDataException("Read outside the font data.");
    }

    private int U16(int o) { Check(o, 2); return (data[o] << 8) | data[o + 1]; }
    private int S16(int o) => (short)U16(o);
    private uint U32(int o) { Check(o, 4); return ((uint)data[o] << 24) | ((uint)data[o + 1] << 16) | ((uint)data[o + 2] << 8) | data[o + 3]; }

    // ------------------------------------------------------------------------------------------------ cmap

    private void ReadCmap()
    {
        if (!tables.TryGetValue("cmap", out var t)) return;
        int n = U16(t.Offset + 2);
        for (int i = 0; i < n; i++)
        {
            int rec = t.Offset + 4 + 8 * i;
            int platform = U16(rec), encoding = U16(rec + 2);
            int sub = t.Offset + (int)U32(rec + 4);
            int format = U16(sub);
            bool unicode = platform == 0 || (platform == 3 && (encoding == 1 || encoding == 10));
            if (!unicode) continue;
            if (format == 12 && cmap12 < 0) cmap12 = sub;
            else if (format == 4 && cmap4 < 0) cmap4 = sub;
        }
    }

    /// <summary>The glyph that draws the Unicode codepoint, or 0 (the font's "missing glyph") when the font has none.</summary>
    public int GlyphIndex(int codepoint)
    {
        if (codepoint < 0 || codepoint > 0x10FFFF) return 0;
        int g = 0;
        if (cmap12 >= 0) g = LookupFormat12(cmap12, codepoint);
        if (g == 0 && cmap4 >= 0 && codepoint <= 0xFFFF) g = LookupFormat4(cmap4, codepoint);
        return g < GlyphCount ? g : 0;
    }

    private int LookupFormat12(int sub, int cp)
    {
        int lo = 0, hi = (int)U32(sub + 12) - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1, grp = sub + 16 + 12 * mid;
            uint start = U32(grp), end = U32(grp + 4);
            if (cp < start) hi = mid - 1;
            else if (cp > end) lo = mid + 1;
            else return (int)(U32(grp + 8) + (uint)cp - start);
        }
        return 0;
    }

    private int LookupFormat4(int sub, int cp)
    {
        int segCount = U16(sub + 6) / 2;
        int endCodes = sub + 14, startCodes = endCodes + 2 * segCount + 2, deltas = startCodes + 2 * segCount, rangeOffsets = deltas + 2 * segCount;
        int lo = 0, hi = segCount - 1, seg = -1;
        while (lo <= hi) // first segment whose end code is >= cp
        {
            int mid = (lo + hi) >> 1;
            if (U16(endCodes + 2 * mid) >= cp) { seg = mid; hi = mid - 1; }
            else lo = mid + 1;
        }
        if (seg < 0 || U16(startCodes + 2 * seg) > cp) return 0;
        int delta = U16(deltas + 2 * seg), ro = U16(rangeOffsets + 2 * seg);
        if (ro == 0) return (cp + delta) & 0xFFFF;
        int g = U16(rangeOffsets + 2 * seg + ro + 2 * (cp - U16(startCodes + 2 * seg)));
        return g == 0 ? 0 : (g + delta) & 0xFFFF;
    }

    // ------------------------------------------------------------------------------------------------ metrics

    /// <summary>How far the pen moves after the glyph, in font units (0 for a glyph the font does not have).</summary>
    public int AdvanceWidth(int glyphIndex)
    {
        if (glyphIndex < 0 || glyphIndex >= GlyphCount || numHMetrics == 0) return 0;
        int i = Math.Min(glyphIndex, numHMetrics - 1); // glyphs past the last long metric share its advance
        return U16(hmtxOffset + 4 * i);
    }

    private void ReadKern()
    {
        if (!tables.TryGetValue("kern", out var t) || t.Length < 4) return;
        if (U16(t.Offset) != 0) return; // version 0 (Microsoft); the Apple 32-bit version is not read
        int count = U16(t.Offset + 2), o = t.Offset + 4;
        for (int i = 0; i < count; i++)
        {
            if (o + 6 > t.Offset + t.Length) break;
            int coverage = U16(o + 4);
            // Bit 0 horizontal, bit 1 minimum (values are limits, not kerns), bit 2 cross-stream; the high byte is the format.
            if ((coverage >> 8) != 0) break; // other formats: their length field is all we have, and we do not trust it
            int pairs = U16(o + 6);
            if ((coverage & 1) != 0 && (coverage & 6) == 0) kernTables.Add((o + 14, pairs));
            o += 14 + 6 * pairs; // not the length field: it is only 16 bits and a big font's subtable overflows it
        }
    }

    /// <summary>The extra pen movement between two glyphs, in font units (usually negative, e.g. "AV"). 0 when the font has no pair or no kerning data.</summary>
    public int Kerning(int leftGlyph, int rightGlyph)
    {
        if (!HasKerning || leftGlyph < 0 || rightGlyph < 0 || leftGlyph > 0xFFFF || rightGlyph > 0xFFFF) return 0;
        uint key = ((uint)leftGlyph << 16) | (uint)rightGlyph;
        if (kernCache.TryGetValue(key, out int cached)) return cached;
        int value = gposKern.Count > 0 ? GposPair(leftGlyph, rightGlyph) : KernTablePair(key);
        kernCache[key] = value;
        return value;
    }

    private int KernTablePair(uint key)
    {
        int sum = 0;
        foreach (var (offset, pairs) in kernTables)
        {
            int lo = 0, hi = pairs - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1, p = offset + 6 * mid;
                uint k = U32(p);
                if (key < k) hi = mid - 1;
                else if (key > k) lo = mid + 1;
                else { sum += S16(p + 4); break; }
            }
        }
        return sum;
    }

    // ------------------------------------------------------------------------------------------------ GPOS kerning

    // GPOS: header (version, scriptList, featureList, lookupList offsets) -> the features tagged "kern" -> their lookups -> PairPos subtables
    // (type 2, possibly behind an Extension lookup, type 9). Only the first glyph's XAdvance is used.
    private void ReadGposKern()
    {
        if (!tables.TryGetValue("GPOS", out var t) || t.Length < 10) return;
        int featureList = t.Offset + U16(t.Offset + 6), lookupList = t.Offset + U16(t.Offset + 8);
        var wanted = new SortedSet<int>();
        int features = U16(featureList);
        for (int i = 0; i < features; i++)
        {
            int rec = featureList + 2 + 6 * i;
            Check(rec, 6);
            if (data[rec] != (byte)'k' || data[rec + 1] != (byte)'e' || data[rec + 2] != (byte)'r' || data[rec + 3] != (byte)'n') continue;
            int feature = featureList + U16(rec + 4), n = U16(feature + 2);
            for (int j = 0; j < n; j++) wanted.Add(U16(feature + 4 + 2 * j));
        }
        int lookups = U16(lookupList);
        foreach (int index in wanted)
        {
            if (index >= lookups) continue;
            int lookup = lookupList + U16(lookupList + 2 + 2 * index);
            int type = U16(lookup), count = U16(lookup + 4);
            var subs = new List<int>();
            for (int k = 0; k < count; k++)
            {
                int sub = lookup + U16(lookup + 6 + 2 * k), subType = type;
                if (type == 9) // Extension: format, real lookup type, 32-bit offset from here
                {
                    subType = U16(sub + 2);
                    sub += (int)U32(sub + 4);
                }
                if (subType == 2) subs.Add(sub);
            }
            if (subs.Count > 0) gposKern.Add(subs);
        }
    }

    private int GposPair(int left, int right)
    {
        int sum = 0;
        foreach (var subs in gposKern)
            foreach (int sub in subs)
                if (PairAdjust(sub, left, right, out int v)) { sum += v; break; } // the first subtable that has the pair wins within a lookup
        return sum;
    }

    private bool PairAdjust(int sub, int left, int right, out int xAdvance)
    {
        xAdvance = 0;
        int format = U16(sub);
        int first = CoverageIndex(sub + U16(sub + 2), left);
        if (first < 0) return false;
        int vf1 = U16(sub + 4), vf2 = U16(sub + 6);
        int size1 = 2 * int.PopCount(vf1), size2 = 2 * int.PopCount(vf2);
        int xAdvanceAt = (vf1 & 4) != 0 ? 2 * int.PopCount(vf1 & 3) : -1;
        if (format == 1)
        {
            int set = sub + U16(sub + 10 + 2 * first), n = U16(set), rec = 2 + size1 + size2; // pair records: second glyph + two value records
            int lo = 0, hi = n - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1, p = set + 2 + rec * mid;
                int second = U16(p);
                if (right < second) hi = mid - 1;
                else if (right > second) lo = mid + 1;
                else
                {
                    xAdvance = xAdvanceAt >= 0 ? S16(p + 2 + xAdvanceAt) : 0;
                    return true;
                }
            }
            return false;
        }
        if (format == 2)
        {
            int class1 = ClassOf(sub + U16(sub + 8), left), class2 = ClassOf(sub + U16(sub + 10), right);
            int count1 = U16(sub + 12), count2 = U16(sub + 14);
            if (class1 >= count1 || class2 >= count2) return true; // covered but out of the table: no adjustment, and this subtable decides
            int recordSize = size1 + size2;
            int p = sub + 16 + recordSize * (class1 * count2 + class2);
            xAdvance = xAdvanceAt >= 0 ? S16(p + xAdvanceAt) : 0;
            return true;
        }
        return false;
    }

    // The position of the glyph in a Coverage table, or -1.
    private int CoverageIndex(int cov, int glyph)
    {
        int format = U16(cov), n = U16(cov + 2);
        int lo = 0, hi = n - 1;
        if (format == 1)
        {
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1, g = U16(cov + 4 + 2 * mid);
                if (glyph < g) hi = mid - 1;
                else if (glyph > g) lo = mid + 1;
                else return mid;
            }
            return -1;
        }
        if (format == 2)
        {
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1, r = cov + 4 + 6 * mid;
                int start = U16(r), end = U16(r + 2);
                if (glyph < start) hi = mid - 1;
                else if (glyph > end) lo = mid + 1;
                else return U16(r + 4) + glyph - start;
            }
        }
        return -1;
    }

    // The class of the glyph in a ClassDef table (0 when it is not listed).
    private int ClassOf(int def, int glyph)
    {
        int format = U16(def);
        if (format == 1)
        {
            int start = U16(def + 2), n = U16(def + 4);
            return glyph >= start && glyph < start + n ? U16(def + 6 + 2 * (glyph - start)) : 0;
        }
        if (format == 2)
        {
            int n = U16(def + 2), lo = 0, hi = n - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1, r = def + 4 + 6 * mid;
                int start = U16(r), end = U16(r + 2);
                if (glyph < start) hi = mid - 1;
                else if (glyph > end) lo = mid + 1;
                else return U16(r + 4);
            }
        }
        return 0;
    }

    // ------------------------------------------------------------------------------------------------ name

    /// <summary>The copyright notice (name id 0), or an empty string.</summary>
    public string NameCopyright() => Name(0);

    /// <summary>The family name (name id 1, for example "Lato"), or an empty string.</summary>
    public string NameFamily() => Name(1);

    private string Name(int id)
    {
        if (!tables.TryGetValue("name", out var t)) return "";
        int count = U16(t.Offset + 2), strings = t.Offset + U16(t.Offset + 4);
        string? best = null;
        int bestRank = -1;
        for (int i = 0; i < count; i++)
        {
            int rec = t.Offset + 6 + 12 * i;
            if (U16(rec + 6) != id) continue;
            int platform = U16(rec), encoding = U16(rec + 2), language = U16(rec + 4), len = U16(rec + 8), off = strings + U16(rec + 10);
            Check(off, len);
            // Windows English (UTF-16BE) first, any other Windows / Unicode name next, Mac Roman last.
            int rank = platform == 3 && language == 0x409 ? 4 : platform == 3 || platform == 0 ? 3 : platform == 1 && language == 0 ? 2 : 0;
            if (rank == 0 || rank <= bestRank) continue;
            best = platform == 1 && encoding == 0 ? Encoding.Latin1.GetString(data, off, len) : Encoding.BigEndianUnicode.GetString(data, off, len);
            bestRank = rank;
        }
        return best ?? "";
    }

    // ------------------------------------------------------------------------------------------------ outlines

    private readonly record struct Pt(double X, double Y, bool On);

    /// <summary>
    /// The outline of a glyph in <b>font units, y UP</b>, origin on the baseline at the pen position. Quadratic splines come out as <see cref="PathGeometry.QuadTo"/>,
    /// every contour is closed; composite glyphs are already put together. Fill it with the NonZero rule. A glyph with no outline (space) gives an empty path.
    /// </summary>
    public PathGeometry Outline(int glyphIndex)
    {
        var path = new PathGeometry();
        var contours = new List<Pt[]>();
        Collect(glyphIndex, 0, contours);
        foreach (var c in contours) AddContour(path, c);
        return path;
    }

    private (int Start, int End) GlyphRange(int glyph)
    {
        if (glyph < 0 || glyph >= GlyphCount) return (0, 0);
        int a, b;
        if (longLoca) { a = (int)U32(locaOffset + 4 * glyph); b = (int)U32(locaOffset + 4 * glyph + 4); }
        else { a = 2 * U16(locaOffset + 2 * glyph); b = 2 * U16(locaOffset + 2 * glyph + 2); }
        return (glyfOffset + a, glyfOffset + b);
    }

    private void Collect(int glyph, int depth, List<Pt[]> dest)
    {
        if (depth > 8) throw new InvalidDataException("Composite glyphs nested too deep.");
        var (start, end) = GlyphRange(glyph);
        if (end <= start) return; // no outline (space)
        int o = start;
        int nContours = S16(o);
        o += 10;
        if (nContours >= 0) ReadSimple(o, nContours, dest);
        else ReadComposite(o, depth, dest);
    }

    private void ReadSimple(int o, int nContours, List<Pt[]> dest)
    {
        if (nContours == 0) return;
        var ends = new int[nContours];
        for (int i = 0; i < nContours; i++)
        {
            ends[i] = U16(o + 2 * i);
            if (i > 0 && ends[i] < ends[i - 1]) throw new InvalidDataException("Glyph contour ends are not in order.");
        }
        int nPoints = ends[^1] + 1;
        o += 2 * nContours;
        o += 2 + U16(o); // instructions: skipped

        var flags = new byte[nPoints];
        for (int i = 0; i < nPoints;)
        {
            Check(o, 1);
            byte f = data[o++];
            flags[i++] = f;
            if ((f & 8) != 0)
            {
                Check(o, 1);
                int repeat = data[o++];
                while (repeat-- > 0 && i < nPoints) flags[i++] = f;
            }
        }

        var xs = new double[nPoints];
        var ys = new double[nPoints];
        int v = 0;
        for (int i = 0; i < nPoints; i++) // x
        {
            byte f = flags[i];
            if ((f & 2) != 0) { Check(o, 1); int d = data[o++]; v += (f & 0x10) != 0 ? d : -d; }
            else if ((f & 0x10) == 0) { v += S16(o); o += 2; }
            xs[i] = v;
        }
        v = 0;
        for (int i = 0; i < nPoints; i++) // y
        {
            byte f = flags[i];
            if ((f & 4) != 0) { Check(o, 1); int d = data[o++]; v += (f & 0x20) != 0 ? d : -d; }
            else if ((f & 0x20) == 0) { v += S16(o); o += 2; }
            ys[i] = v;
        }

        int first = 0;
        foreach (int last in ends)
        {
            var pts = new Pt[last - first + 1];
            for (int i = first; i <= last; i++) pts[i - first] = new Pt(xs[i], ys[i], (flags[i] & 1) != 0);
            dest.Add(pts);
            first = last + 1;
        }
    }

    private void ReadComposite(int o, int depth, List<Pt[]> dest)
    {
        const int Words = 0x1, XyValues = 0x2, HaveScale = 0x8, More = 0x20, XyScale = 0x40, TwoByTwo = 0x80, ScaledOffset = 0x800;
        int flags;
        do
        {
            flags = U16(o);
            int component = U16(o + 2);
            o += 4;
            double dx = 0, dy = 0;
            if ((flags & Words) != 0)
            {
                if ((flags & XyValues) != 0) { dx = S16(o); dy = S16(o + 2); } // else: point numbers to match; not supported, offset 0
                o += 4;
            }
            else
            {
                Check(o, 2);
                if ((flags & XyValues) != 0) { dx = (sbyte)data[o]; dy = (sbyte)data[o + 1]; }
                o += 2;
            }
            double a = 1, b = 0, c = 0, d = 1; // x' = a*x + c*y, y' = b*x + d*y
            if ((flags & HaveScale) != 0) { a = d = S16(o) / 16384.0; o += 2; }
            else if ((flags & XyScale) != 0) { a = S16(o) / 16384.0; d = S16(o + 2) / 16384.0; o += 4; }
            else if ((flags & TwoByTwo) != 0)
            {
                a = S16(o) / 16384.0; b = S16(o + 2) / 16384.0; c = S16(o + 4) / 16384.0; d = S16(o + 6) / 16384.0;
                o += 8;
            }
            if ((flags & ScaledOffset) != 0) // the offset is in the component's scaled space
            {
                double sdx = a * dx + c * dy, sdy = b * dx + d * dy;
                dx = sdx; dy = sdy;
            }

            var sub = new List<Pt[]>();
            Collect(component, depth + 1, sub);
            foreach (var contour in sub)
            {
                var moved = new Pt[contour.Length];
                for (int i = 0; i < contour.Length; i++)
                {
                    var p = contour[i];
                    moved[i] = new Pt(a * p.X + c * p.Y + dx, b * p.X + d * p.Y + dy, p.On);
                }
                dest.Add(moved);
            }
        } while ((flags & More) != 0);
    }

    // A TrueType contour is a ring of on-curve and off-curve points. Two off-curve points in a row imply an on-curve point halfway between them.
    private static void AddContour(PathGeometry g, Pt[] p)
    {
        int n = p.Length;
        if (n < 2) return;
        double sx, sy;
        int from, count;
        if (p[0].On) { sx = p[0].X; sy = p[0].Y; from = 1; count = n - 1; }
        else if (p[n - 1].On) { sx = p[n - 1].X; sy = p[n - 1].Y; from = 0; count = n - 1; }
        else { sx = (p[0].X + p[n - 1].X) / 2; sy = (p[0].Y + p[n - 1].Y) / 2; from = 0; count = n; }

        g.MoveTo(sx, sy);
        bool haveControl = false;
        double cx = 0, cy = 0;
        for (int k = 0; k < count; k++)
        {
            var q = p[from + k];
            if (q.On)
            {
                if (haveControl) g.QuadTo(cx, cy, q.X, q.Y);
                else g.LineTo(q.X, q.Y);
                haveControl = false;
            }
            else
            {
                if (haveControl) g.QuadTo(cx, cy, (cx + q.X) / 2, (cy + q.Y) / 2);
                cx = q.X; cy = q.Y;
                haveControl = true;
            }
        }
        if (haveControl) g.QuadTo(cx, cy, sx, sy);
        g.Close();
    }
}
