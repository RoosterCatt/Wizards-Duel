using ArcanaDuel.App.Logic;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>GlTheme turns the palette's hex strings into brushes and the icon paths into geometries, as the WPF Theme does.</summary>
public class GlThemeTests
{
    // The expected colours are what WPF's ColorConverter gives for these strings (measured on this PC).
    [Theory]
    [InlineData("#ff8800", 255, 255, 136, 0)]
    [InlineData("#FF8800", 255, 255, 136, 0)]
    [InlineData("#f80", 255, 255, 136, 0)]
    [InlineData("#80ff8800", 128, 255, 136, 0)]
    [InlineData("#8f80", 136, 255, 136, 0)]
    public void Brush_reads_hex_like_the_WPF_ColorConverter(string hex, int a, int r, int g, int b)
    {
        var c = GlTheme.Brush(hex).Color;
        Assert.Equal(new Color((byte)r, (byte)g, (byte)b, (byte)a), c);
    }

    [Fact]
    public void Brush_is_cached_by_the_string_ignoring_case()
    {
        Assert.Same(GlTheme.Brush("#ff8800"), GlTheme.Brush("#FF8800"));
        Assert.NotSame(GlTheme.Brush("#ff8800"), GlTheme.Brush("#ff8801"));
    }

    [Fact]
    public void Brush_refuses_a_non_colour()
    {
        Assert.Throws<FormatException>(() => GlTheme.Brush("#12345"));
    }

    [Fact]
    public void Blend_mixes_each_channel()
    {
        // 50% red over blue: (255*.5, 0, 255*.5) = (127.5 -> 128, 0, 128); the WPF theme rounds the same way.
        Assert.Equal(new Color(128, 0, 128, 255), GlTheme.Blend("#ff0000", "#0000ff", 0.5).Color);
        // CONTROL: all of it is the first colour, none of it the second.
        Assert.Equal(new Color(255, 0, 0, 255), GlTheme.Blend("#ff0000", "#0000ff", 1.0).Color);
        Assert.Equal(new Color(0, 0, 255, 255), GlTheme.Blend("#ff0000", "#0000ff", 0.0).Color);
    }

    [Fact]
    public void Shared_brushes_are_the_palette_colours()
    {
        Assert.Equal(Color.Parse(Palette.Gold), GlTheme.Gold.Color);
        Assert.Equal(Color.Parse(Palette.Felt), GlTheme.Felt.Color);
        Assert.Equal(Color.Parse(Palette.Paper), GlTheme.Paper.Color);
        Assert.Equal(Color.Parse(Palette.Ink), GlTheme.Ink.Color);
        Assert.Equal(Color.Parse(Palette.Muted), GlTheme.Muted.Color);
        Assert.NotEqual(GlTheme.Gold.Color, GlTheme.Felt.Color);   // control: they are not all one colour
    }

    [Fact]
    public void Glyph_gives_a_non_empty_even_odd_geometry_inside_the_0_to_100_box()
    {
        var g = GlTheme.Glyph(IconKind.Heal);
        Assert.False(g.Path.IsEmpty);
        Assert.Equal(FillRule.EvenOdd, g.FillRule);               // the glyph strings start with F0
        var b = g.Path.Bounds(Matrix2D.Identity);
        Assert.InRange(b.X, 0, 100);
        Assert.InRange(b.Right, 1, 100);
        Assert.Same(g, GlTheme.Glyph(IconKind.Heal));            // cached
        Assert.NotSame(g, GlTheme.Glyph(IconKind.Damage));       // control: another kind is another geometry
    }

    // Every icon has a glyph that parses. CONTROL: the plain Geometry.Parse cannot read the "F0" command, which is why GlTheme has its own reader.
    [Fact]
    public void Every_icon_kind_has_a_parsable_glyph_and_plain_Parse_would_fail()
    {
        foreach (var kind in Enum.GetValues<IconKind>())
        {
            Assert.False(GlTheme.Glyph(kind).Path.IsEmpty, kind.ToString());
        }
        Assert.Throws<FormatException>(() => Geometry.Parse(IconGeometry.Path(IconKind.Heal)));
    }

    [Fact]
    public void ParseGeometry_reads_the_fill_rule_command()
    {
        Assert.Equal(FillRule.EvenOdd, GlTheme.ParseGeometry("F0 M0 0 H10 V10 H0 Z").FillRule);
        Assert.Equal(FillRule.NonZero, GlTheme.ParseGeometry("F1 M0 0 H10 V10 H0 Z").FillRule);
        Assert.Equal(FillRule.NonZero, GlTheme.ParseGeometry("M0 0 H10 V10 H0 Z").FillRule);
    }
}
