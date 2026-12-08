using ArcanaDuel.Gl2D.Ui;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// Hand-worked layout maths for the toolkit's Measure/Arrange, each with a control that flips the asserted number when the rule breaks.
/// </summary>
public class LayoutTests
{
    // "100px, *, 2*" in a 500-wide grid: 100 fixed, 400 left over, split 1:2 -> 133.33 and 266.67.
    [Fact]
    public void Grid_star_columns_split_the_leftover()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(100)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star(2)));
        grid.Measure(new Size(500, 100));
        grid.Arrange(new Rect(0, 0, 500, 100));

        Assert.Equal(100.0, grid.ColumnWidths[0], 0.5);
        Assert.Equal(133.33, grid.ColumnWidths[1], 0.5);
        Assert.Equal(266.67, grid.ColumnWidths[2], 0.5);
    }

    // CONTROL: making the third column "*" instead of "2*" moves column 1 from 133.33 to 200.
    [Fact]
    public void Grid_equal_stars_split_evenly_control()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(100)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        grid.Measure(new Size(500, 100));
        grid.Arrange(new Rect(0, 0, 500, 100));

        Assert.Equal(200.0, grid.ColumnWidths[1], 0.5);
        Assert.Equal(200.0, grid.ColumnWidths[2], 0.5);
    }

    // A vertical StackPanel stacks children by their DesiredSize height: 20 then 30, second at y=20, total 50.
    [Fact]
    public void StackPanel_vertical_stacks_by_desired_height()
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        var a = new Border { Height = 20 };
        var b = new Border { Height = 30 };
        panel.Children.Add(a);
        panel.Children.Add(b);
        panel.Measure(new Size(200, 1000));
        panel.Arrange(new Rect(0, 0, 200, 1000));

        Assert.Equal(50.0, panel.DesiredSize.Height, 0.001);
        Assert.Equal(0.0, a.RenderBounds.Y, 0.001);
        Assert.Equal(20.0, b.RenderBounds.Y, 0.001);
    }

    // Margin is part of DesiredSize: a 50x20 element with a 5-unit margin all round desires 60x30.
    [Fact]
    public void Margin_adds_to_desired_size()
    {
        var e = new Border { Width = 50, Height = 20, Margin = new Thickness(5) };
        e.Measure(new Size(1000, 1000));
        Assert.Equal(60.0, e.DesiredSize.Width, 0.001);
        Assert.Equal(30.0, e.DesiredSize.Height, 0.001);
    }

    // A Border of Padding(10) and BorderThickness(2) wraps a 50x20 child to 50+2*(10+2) x 20+2*(10+2) = 74 x 44.
    [Fact]
    public void Border_padding_and_thickness_grow_desired_size()
    {
        var child = new Border { Width = 50, Height = 20 };
        var border = new Border { Padding = new Thickness(10), BorderThickness = new Thickness(2), Child = child };
        border.Measure(new Size(1000, 1000));
        Assert.Equal(74.0, border.DesiredSize.Width, 0.001);
        Assert.Equal(44.0, border.DesiredSize.Height, 0.001);
    }

    // A 100x20 child, HorizontalAlignment.Center, in a 300-wide slot lands at x = (300-100)/2 = 100.
    [Fact]
    public void Center_alignment_places_child_in_the_middle()
    {
        var child = new Border { Width = 100, Height = 20, HorizontalAlignment = HorizontalAlignment.Center };
        child.Measure(new Size(300, 100));
        child.Arrange(new Rect(0, 0, 300, 100));
        Assert.Equal(100.0, child.RenderBounds.X, 0.001);
        Assert.Equal(100.0, child.RenderBounds.Width, 0.001);
    }

    // CONTROL: Left alignment puts the same child at x = 0.
    [Fact]
    public void Left_alignment_places_child_at_the_start_control()
    {
        var child = new Border { Width = 100, Height = 20, HorizontalAlignment = HorizontalAlignment.Left };
        child.Measure(new Size(300, 100));
        child.Arrange(new Rect(0, 0, 300, 100));
        Assert.Equal(0.0, child.RenderBounds.X, 0.001);
    }
}
