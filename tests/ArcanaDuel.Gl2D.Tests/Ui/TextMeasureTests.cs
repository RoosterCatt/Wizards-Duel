using ArcanaDuel.Gl2D.Ui;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>A TextBlock measures a single line to the same width the backing <see cref="ArcanaDuel.Render.Draw2D.GlyphAtlas"/> gives, and bold differs from regular.</summary>
public class TextMeasureTests
{
    private const string Sample = "Wizards";
    private const double Size = 32;

    [Fact]
    public void TextBlock_measure_matches_the_atlas_width()
    {
        var fonts = UiFonts.Lato();
        double atlasWidth = fonts.Atlas(bold: false, Size).Measure(Sample, kern: true).Width;

        var tb = new TextBlock { Text = Sample, FontSize = Size, FontProvider = fonts };
        tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        Assert.Equal(atlasWidth, tb.DesiredSize.Width, 0.5);
    }

    [Fact]
    public void Bold_measures_wider_or_narrower_than_regular_but_different()
    {
        var fonts = UiFonts.Lato();
        var regular = new TextBlock { Text = Sample, FontSize = Size, FontProvider = fonts, FontWeight = FontWeight.Normal };
        var bold = new TextBlock { Text = Sample, FontSize = Size, FontProvider = fonts, FontWeight = FontWeight.Bold };
        regular.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        bold.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        Assert.True(System.Math.Abs(bold.DesiredSize.Width - regular.DesiredSize.Width) > 0.5,
            $"bold {bold.DesiredSize.Width} vs regular {regular.DesiredSize.Width}");
    }
}
