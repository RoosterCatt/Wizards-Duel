using System.Text;
using ArcanaDuel.Render.Draw2D;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Text;

/// <summary>
/// The TrueType reader against the real embedded Lato Regular (numbers read from its tables by hand) and against a tiny font built here byte by byte
/// (cmap format 12, short loca, implied on-curve points, composite glyphs with offsets and a scale: things Lato does not exercise).
/// </summary>
public class TrueTypeTests
{
    private readonly ITestOutputHelper output;
    public TrueTypeTests(ITestOutputHelper output) => this.output = output;

    private static TrueType Lato() => TrueType.Read(Fonts.Regular());

    // ------------------------------------------------------------------------------------------------ real font

    [Fact]
    public void Lato_header_metrics_and_names()
    {
        var f = Lato();
        output.WriteLine($"UnitsPerEm={f.UnitsPerEm} GlyphCount={f.GlyphCount} Ascent={f.Ascent} Descent={f.Descent} LineGap={f.LineGap} HasKerning={f.HasKerning}");
        output.WriteLine("Copyright: " + f.NameCopyright());
        output.WriteLine("Family: " + f.NameFamily());

        Assert.Equal(2000, f.UnitsPerEm);          // read from 'head' offset 18 with a separate script
        Assert.True(f.GlyphCount > 100);
        Assert.Equal(1974f, f.Ascent);             // hhea: 1974 / -426 / 0 (also read independently)
        Assert.Equal(-426f, f.Descent);
        Assert.Equal(0f, f.LineGap);
        Assert.Contains("tyPoland", f.NameCopyright());
        Assert.Contains("Reserved Font Name \"Lato\"", f.NameCopyright());
        Assert.Equal("Lato", f.NameFamily());
        Assert.True(f.HasKerning);
    }

    [Fact]
    public void The_license_file_starts_with_the_fonts_own_copyright_string()
    {
        string copyright = Lato().NameCopyright();
        string license = Fonts.License();
        Assert.StartsWith(copyright, license);
        Assert.Contains("SIL OPEN FONT LICENSE Version 1.1", license);
        Assert.Contains("PERMISSION & CONDITIONS", license);
        Assert.Contains("DISCLAIMER", license);
    }

    [Fact]
    public void Letter_A_has_a_sane_glyph_advance_and_outline()
    {
        var f = Lato();
        int a = f.GlyphIndex('A');
        Assert.True(a > 0);
        Assert.NotEqual(a, f.GlyphIndex('B')); // control: different letters, different glyphs
        Assert.Equal(0, f.GlyphIndex(0x10FFFF)); // control: a codepoint the font lacks is the missing glyph 0

        int adv = f.AdvanceWidth(a);
        output.WriteLine($"glyph('A')={a} advance={adv}");
        Assert.InRange(adv, 1000, 1800); // a capital A is about 0.5 - 0.9 em wide

        var path = f.Outline(a);
        Assert.True(path.SubPaths.Count >= 1);
        Assert.Equal(2, path.SubPaths.Count); // outer shape + the triangular hole of the A
        var b = path.Bounds(Matrix2D.Identity);
        output.WriteLine($"A bounds (font units, y up): x={b.X} y={b.Y} w={b.W} h={b.H}");
        // y UP: the baseline is 0 and the top is the cap height (Lato: about 0.72 em = 1433 units). Hand ranges, not exact.
        Assert.InRange(b.Y, -30f, 30f);                    // sits on the baseline (a flipped axis would give a bottom near -1433)
        Assert.InRange(b.Y + b.H, 1300f, 1600f);           // top = cap height
        Assert.InRange(b.H, 1300f, 1600f);
        Assert.True(b.X >= -50 && b.X + b.W <= f.UnitsPerEm); // inside the em box
        Assert.True(b.W > 900 && b.W < adv + 100);         // roughly as wide as its advance
    }

    [Fact]
    public void Descender_goes_below_the_baseline_with_y_up()
    {
        var f = Lato();
        var g = f.Outline(f.GlyphIndex('g')).Bounds(Matrix2D.Identity);
        output.WriteLine($"g bounds: y={g.Y} top={g.Y + g.H}");
        Assert.True(g.Y < -200f, "the tail of g must be below the baseline (negative y in font space)");
        Assert.InRange(g.Y + g.H, 800f, 1200f); // x-height about 0.5 em
    }

    [Fact]
    public void Accented_letter_is_a_composite_with_more_contours_than_its_base()
    {
        var f = Lato();
        int e = f.GlyphIndex('e'), eAcute = f.GlyphIndex(0x00E9);
        output.WriteLine($"glyph e={e} eacute={eAcute}");
        if (eAcute == 0) { output.WriteLine("SKIPPED: this font has no U+00E9"); return; }
        int baseContours = f.Outline(e).SubPaths.Count;
        int accented = f.Outline(eAcute).SubPaths.Count;
        output.WriteLine($"contours: e={baseContours} eacute={accented}");
        Assert.True(accented > 1);
        Assert.Equal(baseContours + 1, accented); // the base e plus the acute accent
        // the accent rises above the plain e (control that the component was really placed, not left at the origin)
        Assert.True(f.Outline(eAcute).Bounds(Matrix2D.Identity).Y + f.Outline(eAcute).Bounds(Matrix2D.Identity).H
                    > f.Outline(e).Bounds(Matrix2D.Identity).Y + f.Outline(e).Bounds(Matrix2D.Identity).H + 100f);
    }

    [Fact]
    public void Space_has_an_advance_but_no_outline()
    {
        var f = Lato();
        int sp = f.GlyphIndex(' ');
        Assert.True(sp > 0);
        Assert.True(f.AdvanceWidth(sp) > 200);
        Assert.True(f.Outline(sp).IsEmpty);
    }

    [Fact]
    public void Kerning_is_read_from_the_GPOS_kern_feature()
    {
        // Values read out of Lato Regular's GPOS by a separate script (its own parser, all 95 x 95 ASCII pairs agreed with this reader:
        // 1867 non-zero pairs, 0 mismatches): L,T -188 and P,A -100 are class based (PairPos format 2); A,space -67 is a plain pair list (format 1).
        // Note: this Lato build has NO kerning for "AV" (0), so that pair is a control, not a target.
        var f = Lato();
        int G(char c) => f.GlyphIndex(c);
        Assert.True(f.HasKerning);
        Assert.Equal(-188, f.Kerning(G('L'), G('T')));
        Assert.Equal(-100, f.Kerning(G('P'), G('A')));
        Assert.Equal(-67, f.Kerning(G('A'), G(' ')));
        Assert.Equal(-204, f.Kerning(G('"'), G('.')));
        Assert.Equal(0, f.Kerning(G('A'), G('B')));      // control: pairs the font does not list are 0
        Assert.Equal(0, f.Kerning(G('A'), G('V')));
        Assert.Equal(0, f.Kerning(G('A'), 99999));       // control: a glyph that does not exist
        Assert.Equal(-188, f.Kerning(G('L'), G('T')));   // the cached answer is the same
    }

    // ------------------------------------------------------------------------------------------------ the little font

    [Fact]
    public void Tiny_font_cmap12_hmtx_and_short_loca()
    {
        var f = TrueType.Read(TinyFont.Build());
        Assert.Equal(4, f.GlyphCount);
        Assert.Equal(1000, f.UnitsPerEm);
        Assert.Equal(1, f.GlyphIndex('A'));
        Assert.Equal(2, f.GlyphIndex(0x1F600)); // beyond the BMP: only a format 12 table can say so
        Assert.Equal(3, f.GlyphIndex(0x1F601));
        Assert.Equal(0, f.GlyphIndex(0x1F602)); // control: just outside the group
        Assert.Equal(0, f.GlyphIndex('B'));
        Assert.Equal(500, f.AdvanceWidth(0));
        Assert.Equal(600, f.AdvanceWidth(1));
        Assert.Equal(600, f.AdvanceWidth(3)); // past the last long metric: shares the last advance
        Assert.Equal(0, f.Kerning(1, 1));      // no kern table
        Assert.Equal("", f.NameCopyright());   // no name table
        Assert.True(f.Outline(0).IsEmpty);
    }

    [Fact]
    public void Tiny_font_simple_glyph_is_one_closed_triangle()
    {
        var p = TrueType.Read(TinyFont.Build()).Outline(1);
        var sp = Assert.Single(p.SubPaths);
        Assert.True(sp.Closed);
        Assert.Equal(new PointD(0, 0), sp.Start);
        Assert.Equal(2, sp.Segments.Count);
        Assert.All(sp.Segments, s => Assert.Equal(SegmentKind.Line, s.Kind));
        Assert.Equal(new PointD(100, 0), sp.Segments[0].End);
        Assert.Equal(new PointD(50, 100), sp.Segments[1].End);
    }

    [Fact]
    public void Tiny_font_off_curve_ring_gets_implied_midpoints()
    {
        // four off-curve points (0,0) (100,0) (100,100) (0,100): the curve passes through their midpoints, never through the corners.
        var p = TrueType.Read(TinyFont.Build()).Outline(2);
        var sp = Assert.Single(p.SubPaths);
        Assert.Equal(new PointD(0, 50), sp.Start);
        Assert.Equal(4, sp.Segments.Count);
        Assert.All(sp.Segments, s => Assert.Equal(SegmentKind.Quad, s.Kind));
        Assert.Equal(new PointD(50, 0), sp.Segments[0].End);
        Assert.Equal(new PointD(0, 0), sp.Segments[0].C1); // control = the off-curve corner
        Assert.Equal(new PointD(100, 50), sp.Segments[1].End);
        Assert.Equal(new PointD(50, 100), sp.Segments[2].End);
        Assert.Equal(new PointD(0, 50), sp.Segments[3].End);
    }

    [Fact]
    public void Tiny_font_composite_applies_offsets_and_a_scale()
    {
        var p = TrueType.Read(TinyFont.Build()).Outline(3);
        Assert.Equal(2, p.SubPaths.Count);
        // component 1: the triangle moved by (10, 20) (word arguments)
        Assert.Equal(new PointD(10, 20), p.SubPaths[0].Start);
        Assert.Equal(new PointD(110, 20), p.SubPaths[0].Segments[0].End);
        Assert.Equal(new PointD(60, 120), p.SubPaths[0].Segments[1].End);
        // component 2: scaled by 0.5, then moved by (100, -5) (byte arguments): (0,0) (50,0) (25,50) + offset
        Assert.Equal(new PointD(100, -5), p.SubPaths[1].Start);
        Assert.Equal(new PointD(150, -5), p.SubPaths[1].Segments[0].End);
        Assert.Equal(new PointD(125, 45), p.SubPaths[1].Segments[1].End);
    }

    /// <summary>A four-glyph TrueType file assembled from bytes: notdef (empty), a triangle, a ring of off-curve points, and a composite of two triangles.</summary>
    private static class TinyFont
    {
        public static byte[] Build()
        {
            // glyf, each glyph padded to a multiple of 4 (the short loca stores offsets / 2)
            var glyphs = new List<byte[]> { Array.Empty<byte>() };
            glyphs.Add(Pad(new B()
                .I16(1).I16(0).I16(0).I16(100).I16(100)          // one contour, bbox
                .U16(2).U16(0)                                   // last point 2, no instructions
                .U8(1).U8(1).U8(1)                               // flags: on-curve, x and y as 16-bit deltas
                .I16(0).I16(100).I16(-50)                        // x deltas -> (0,0) (100,0) (50,100)
                .I16(0).I16(0).I16(100).Bytes()));               // y deltas
            glyphs.Add(Pad(new B()
                .I16(1).I16(0).I16(0).I16(100).I16(100)
                .U16(3).U16(0)
                .U8(0).U8(0).U8(0).U8(0)                         // four OFF-curve points
                .I16(0).I16(100).I16(0).I16(-100)                // -> (0,0) (100,0) (100,100) (0,100)
                .I16(0).I16(0).I16(100).I16(0).Bytes()));
            glyphs.Add(Pad(new B()
                .I16(-1).I16(0).I16(-5).I16(150).I16(120)        // composite
                .U16(0x23).U16(1).I16(10).I16(20)                // words + xy values + more: glyph 1 at (10, 20)
                .U16(0x0A).U16(1).U8(100).U8(unchecked((byte)-5)) // xy values + scale (byte args): glyph 1 at (100, -5) ...
                .I16(0x2000).Bytes()));                          // ... scaled by 0.5 (F2Dot14)

            var glyf = new B();
            var loca = new B();
            int off = 0;
            foreach (var g in glyphs) { loca.U16(off / 2); glyf.Raw(g); off += g.Length; }
            loca.U16(off / 2);

            var head = new byte[54];
            Put16(head, 18, 1000); Put16(head, 50, 0); // unitsPerEm, short loca
            var maxp = new byte[32]; Put16(maxp, 4, 4);
            var hhea = new byte[36]; Put16(hhea, 4, 800); Put16(hhea, 6, unchecked((ushort)-200)); Put16(hhea, 34, 2);
            var hmtx = new B().U16(500).I16(0).U16(600).I16(0).I16(0).I16(0).Bytes(); // two long metrics + two lsb

            var cmap = new B()
                .U16(0).U16(1).U16(3).U16(10).U32(12)            // version, one record: platform 3, encoding 10, subtable at 12
                .U16(12).U16(0).U32(16 + 24).U32(0).U32(2)       // format 12, length, language, two groups
                .U32(0x41).U32(0x41).U32(1)
                .U32(0x1F600).U32(0x1F601).U32(2).Bytes();

            var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["cmap"] = cmap, ["glyf"] = glyf.Bytes(), ["head"] = head, ["hhea"] = hhea, ["hmtx"] = hmtx, ["loca"] = loca.Bytes(), ["maxp"] = maxp,
            };
            var file = new B().U32(0x00010000).U16(tables.Count).U16(0).U16(0).U16(0);
            int pos = 12 + 16 * tables.Count;
            foreach (var (tag, bytes) in tables)
            {
                file.Raw(Encoding.ASCII.GetBytes(tag)).U32(0).U32(pos).U32(bytes.Length);
                pos += (bytes.Length + 3) & ~3;
            }
            foreach (var bytes in tables.Values) file.Raw(Pad(bytes));
            return file.Bytes();
        }

        private static byte[] Pad(byte[] b) => b.Concat(new byte[((b.Length + 3) & ~3) - b.Length]).ToArray();

        private static void Put16(byte[] b, int o, int v) { b[o] = (byte)(v >> 8); b[o + 1] = (byte)v; }

        private sealed class B
        {
            private readonly List<byte> bytes = new();
            public B U8(byte v) { bytes.Add(v); return this; }
            public B U16(int v) { bytes.Add((byte)(v >> 8)); bytes.Add((byte)v); return this; }
            public B I16(int v) => U16(v & 0xFFFF);
            public B U32(long v) { U16((int)(v >> 16) & 0xFFFF); return U16((int)v & 0xFFFF); }
            public B Raw(byte[] v) { bytes.AddRange(v); return this; }
            public byte[] Bytes() => bytes.ToArray();
        }
    }
}
