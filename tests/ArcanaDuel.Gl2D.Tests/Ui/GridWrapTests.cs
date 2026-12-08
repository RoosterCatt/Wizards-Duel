using ArcanaDuel.Gl2D.Ui;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// A Grid measures a child at the width of its cell, so a wrapping TextBlock in a fixed or star column wraps there and the extra
/// lines grow an Auto row (as WPF). Each test has a control that keeps the old one-line answer when the thing is taken away.
/// </summary>
public class GridWrapTests
{
    private const string Long = "The quick brown fox jumps over the lazy dog and then keeps running far away across the field";
    private const double Size = 16;

    private static readonly UiFonts Fonts = UiFonts.Lato();

    private static TextBlock Text() => new()
    {
        Text = Long, FontSize = Size, FontProvider = Fonts, TextWrapping = TextWrapping.Wrap,
    };

    private static double LineHeight => Fonts.Atlas(bold: false, Size).LineHeight;

    private static Grid Build(TextBlock tb, GridLength col1)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(60)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(col1));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Grid.SetColumn(tb, 1);
        grid.Children.Add(tb);
        return grid;
    }

    // 300 wide, a 60px column and a star column of 240: the text is far wider than 240, so it takes more than one line;
    // the Auto row is exactly as tall as the lines, and the Grid itself reports that height.
    [Fact]
    public void Text_in_a_star_column_wraps_and_grows_the_auto_row()
    {
        var tb = Text();
        var grid = Build(tb, GridLength.Star());
        grid.Measure(new Size(300, double.PositiveInfinity));
        grid.Arrange(new Rect(0, 0, 300, 1000));

        double lines = tb.DesiredSize.Height / LineHeight;
        Assert.Equal(System.Math.Round(lines), lines, 6);          // whole lines
        Assert.InRange(lines, 3, 4);                                 // ~90 characters at 16px in 240: three or four lines
        Assert.True(tb.DesiredSize.Width <= 240 + 0.01, $"wrapped text is {tb.DesiredSize.Width} wide, the cell is 240");
        Assert.Equal(tb.DesiredSize.Height, grid.RowHeights[0], 0.01);   // the auto row took the wrapped height
        Assert.Equal(tb.DesiredSize.Height, grid.DesiredSize.Height, 0.01);
        Assert.Equal(240.0, grid.ColumnWidths[1], 0.01);
    }

    // CONTROL: the same text with an explicit huge Width is not narrowed by the cell: one line.
    [Fact]
    public void Same_text_with_an_explicit_huge_width_stays_one_line_control()
    {
        var tb = Text();
        tb.Width = 4000;
        var grid = Build(tb, GridLength.Star());
        grid.Measure(new Size(300, double.PositiveInfinity));

        Assert.Equal(1.0, tb.DesiredSize.Height / LineHeight, 6);
    }

    // CONTROL: a grid offered infinite width cannot wrap (a star column has no width to give): one line, so it is the cell width that wraps.
    [Fact]
    public void Infinite_offered_width_does_not_wrap_control()
    {
        var tb = Text();
        var grid = Build(tb, GridLength.Star());
        grid.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        Assert.Equal(1.0, tb.DesiredSize.Height / LineHeight, 6);
    }

    // CONTROL: an Auto column sizes to its content, so the very same text does not wrap there.
    [Fact]
    public void Text_in_an_auto_column_keeps_its_one_line_control()
    {
        var tb = Text();
        var grid = Build(tb, GridLength.Auto);
        grid.Measure(new Size(300, double.PositiveInfinity));

        Assert.Equal(1.0, tb.DesiredSize.Height / LineHeight, 6);
    }

    // A fixed (pixel) column wraps at its pixel width: 120 wide gives more lines than 240 wide.
    [Fact]
    public void Narrower_fixed_column_wraps_into_more_lines()
    {
        var wide = Text();
        Build(wide, new GridLength(240)).Measure(new Size(400, double.PositiveInfinity));
        var narrow = Text();
        Build(narrow, new GridLength(120)).Measure(new Size(400, double.PositiveInfinity));

        Assert.True(narrow.DesiredSize.Height > wide.DesiredSize.Height,
            $"120px column {narrow.DesiredSize.Height} high, 240px column {wide.DesiredSize.Height}");
        Assert.True(narrow.DesiredSize.Width <= 120 + 0.01);
    }

    // A child that spans two star columns is measured at the sum of both.
    [Fact]
    public void Column_span_measures_at_the_sum_of_the_spanned_columns()
    {
        var spanning = Text();
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Grid.SetColumnSpan(spanning, 2);
        grid.Children.Add(spanning);
        grid.Measure(new Size(400, double.PositiveInfinity));

        var single = Text();
        var one = new Grid();
        one.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        one.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        one.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        one.Children.Add(single);                                       // column 0 only: 200 wide
        one.Measure(new Size(400, double.PositiveInfinity));

        Assert.True(spanning.DesiredSize.Width <= 400 + 0.01);
        Assert.True(spanning.DesiredSize.Height < single.DesiredSize.Height,
            $"spanning 400 wide: {spanning.DesiredSize.Height}, one 200 column: {single.DesiredSize.Height}");
    }
}
