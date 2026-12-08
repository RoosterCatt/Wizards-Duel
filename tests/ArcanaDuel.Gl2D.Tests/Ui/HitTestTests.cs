using ArcanaDuel.Gl2D.Ui;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Hit testing: the topmost hit wins, invisible/non-hit-test-visible elements are skipped, and a point in a child's margin misses the child.</summary>
public class HitTestTests
{
    private static Border Opaque() => new() { Background = SolidColorBrush.Hex("#808080") };

    private static (Border Outer, Border Inner) Nested()
    {
        var inner = Opaque();
        inner.Margin = new Thickness(50);
        var outer = Opaque();
        outer.Child = inner;
        outer.Measure(new Size(400, 300));
        outer.Arrange(new Rect(0, 0, 400, 300));
        return (outer, inner);
    }

    [Fact]
    public void Topmost_overlapping_child_is_hit()
    {
        var canvas = new Canvas();
        var a = Opaque(); a.Width = 200; a.Height = 200;
        var b = Opaque(); b.Width = 200; b.Height = 200;
        Canvas.SetLeft(a, 0); Canvas.SetTop(a, 0);
        Canvas.SetLeft(b, 50); Canvas.SetTop(b, 50);
        canvas.Children.Add(a);
        canvas.Children.Add(b); // added last -> drawn/hit on top
        canvas.Measure(new Size(400, 400));
        canvas.Arrange(new Rect(0, 0, 400, 400));

        Assert.Same(b, canvas.HitTest(new Point(100, 100)));
    }

    [Fact]
    public void Inner_child_is_hit_inside_it()
    {
        var (outer, inner) = Nested();
        Assert.Same(inner, outer.HitTest(new Point(200, 150)));
    }

    [Fact]
    public void Point_in_the_childs_margin_misses_the_child()
    {
        var (outer, inner) = Nested();
        var hit = outer.HitTest(new Point(20, 20)); // inside outer, inside inner's 50-unit margin
        Assert.Same(outer, hit);
        Assert.NotSame(inner, hit);
    }

    [Fact]
    public void Collapsed_element_is_skipped()
    {
        var (outer, inner) = Nested();
        inner.Visibility = Visibility.Collapsed;
        Assert.Same(outer, outer.HitTest(new Point(200, 150)));
    }

    [Fact]
    public void Non_hit_test_visible_element_is_skipped()
    {
        var (outer, inner) = Nested();
        inner.IsHitTestVisible = false;
        Assert.Same(outer, outer.HitTest(new Point(200, 150)));
    }
}
