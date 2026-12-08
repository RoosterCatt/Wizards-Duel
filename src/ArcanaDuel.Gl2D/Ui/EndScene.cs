using System;
using System.Linq;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Puts the circle behind the end screen, as the WPF <c>EndScreen</c> has it: the duel's own <see cref="CircleView"/>, read-only, the name plates hidden, the winners with the staff
/// raised and the losers down (<see cref="EndScreen.Scene"/> is the slot; the end screen leaves the circle to whoever shows it). The wide circle keeps off the two side columns.
/// </summary>
public static class EndScene
{
    /// <summary>Gives <paramref name="end"/> its circle; returns it for chaining.</summary>
    public static EndScreen WithCircle(EndScreen end)
    {
        ArgumentNullException.ThrowIfNull(end);
        var circle = new CircleView { IsHitTestVisible = false };
        foreach (var seat in end.Standing) circle.SetPose(seat, Pose.Cast);
        circle.Show(end.View, end.Side, Array.Empty<Seat>(), null);
        foreach (var w in end.View.Wizards)
            if (circle.PlateOf(w.Seat) is { } plate) plate.Visibility = Visibility.Collapsed;
        end.Scene = new Gutters(circle);
        return end;
    }

    /// <summary>The circle over the whole row, with a gutter left on each side for the columns (19% of the width, 168 to 240: the end screen's own <see cref="EndScreen.Gutter"/>).</summary>
    private sealed class Gutters : Panel
    {
        private readonly CircleView circle;

        public Gutters(CircleView circle)
        {
            this.circle = circle;
            Children.Add(circle);
        }

        public override Rect? ClipToBounds => RenderBounds;

        protected override Size MeasureOverride(Size available)
        {
            double w = double.IsInfinity(available.Width) ? 1280 : available.Width;
            circle.WideInset = Math.Clamp(w * 0.19, 168, 240);
            circle.Measure(available);
            return Size.Empty;      // it fills the row it is given
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            circle.Arrange(RenderBounds);
            return finalSize;
        }
    }
}
