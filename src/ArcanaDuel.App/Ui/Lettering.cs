using System.Globalization;
using System.Windows;
using System.Windows.Media;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.App.Ui;

/// <summary>A line of text in our own capitals (<see cref="Letters"/>) as one shape, so that it can be filled and get an edge.</summary>
internal sealed class Lettering
{
    /// <summary>Its top left corner is 0, 0.</summary>
    public Geometry Shape { get; }
    public double Width { get; }
    public double Height { get; }

    /// <param name="height">How high a capital is.</param>
    /// <param name="heavy">How broad the pen is against the usual one.</param>
    public Lettering(string text, double height, double heavy = 1)
    {
        Height = height;
        if (!Letters.CanWrite(text))        // a name in another alphabet
        {
            var other = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(Theme.Heading, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), height * 1.32, Brushes.Black, 1.0);
            Shape = other.BuildGeometry(new Point(0, height - other.Baseline));
            Shape.Freeze();
            Width = other.WidthIncludingTrailingWhitespace;
            return;
        }

        double k = height / 10;
        var (placed, width) = Letters.Set(text);
        var all = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var (x, size, lines) in placed)
        {
            var line = Geometry.Parse(lines);
            // The pen is as broad on a small letter as on a capital: that is what makes it look cut by hand.
            var pen = new Pen(Brushes.Black, Letters.Pen * heavy / size) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat, LineJoin = PenLineJoin.Miter, MiterLimit = 2.2 };
            var shape = line.GetWidenedPathGeometry(pen, 0.02, ToleranceType.Absolute).GetOutlinedPathGeometry(0.02, ToleranceType.Absolute);
            shape.Transform = new MatrixTransform(k * size, 0, 0, k * size, x * k, (1 - size) * height);
            all.Children.Add(shape);
        }
        all.Freeze();
        Shape = all;
        Width = width * k;
    }

    /// <summary>Draws it with its top left corner there, shrunk when it is wider than it may be.</summary>
    public void Draw(DrawingContext dc, double x, double y, Brush fill, Pen? edge = null, double mostWide = double.PositiveInfinity)
    {
        double k = Width > mostWide ? mostWide / Width : 1;
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, x, y + Height * (1 - k) / 2));
        if (edge is not null) dc.DrawGeometry(null, edge, Shape);
        dc.DrawGeometry(fill, null, Shape);
        dc.Pop();
    }
}
