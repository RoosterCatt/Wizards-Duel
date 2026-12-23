global using Border = ArcanaDuel.App.Ui.Box;
global using TextBlock = ArcanaDuel.App.Ui.Words;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// Whether something lies on paper: a box says it to everything in it, and words choose their ink by it (<see cref="PageLook"/>). Only the new look asks. The three classes below stand in for
/// WPF's own Border, TextBlock and Run in this whole project (the global usings above); in the old look they do nothing more than those.
/// </summary>
internal static class Ground
{
    public static readonly DependencyProperty IsPaperProperty = DependencyProperty.RegisterAttached("IsPaper", typeof(bool), typeof(Ground),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, (d, _) => { if (d is IOnGround on) on.GroundChanged(); }));

    public static bool IsPaper(DependencyObject o) => (bool)o.GetValue(IsPaperProperty);

    /// <summary>The ink for words in <paramref name="brush"/> there.</summary>
    public static object Ink(DependencyObject o, object value) =>
        NewLook.On && IsPaper(o) && value is SolidColorBrush { Color: { A: > 0 } c } ? Theme.Brush(PageLook.OnPaper(c.ToString(System.Globalization.CultureInfo.InvariantCulture))) : value;
}

internal interface IOnGround { void GroundChanged(); }

/// <summary>Words that know what they lie on, and headings in our own cut letters.</summary>
internal class Words : System.Windows.Controls.TextBlock, IOnGround
{
    static Words()
    {
        ForegroundProperty.OverrideMetadata(typeof(Words), new FrameworkPropertyMetadata((d, _) => ((Words)d).Recut(), (d, v) => ((Words)d).Inked(v)));
        TextProperty.OverrideMetadata(typeof(Words), new FrameworkPropertyMetadata((d, _) => ((Words)d).Recut()));
    }

    private Brush? _said;       // the colour the page gave it
    private bool _cut;

    /// <summary>A heading is at least this large.</summary>
    private const double HeadingFrom = 19;

    public Words()
    {
        if (NewLook.On) SizeChanged += (_, _) => Recut();
    }

    /// <summary>False for large bold words that are no heading (a number that is set to the pixel).</summary>
    public bool MayBeCut { get; set; } = true;

    public void GroundChanged() => CoerceValue(ForegroundProperty);

    private object Inked(object value)
    {
        if (!NewLook.On) return value;
        _said = value as Brush;
        return _cut ? Brushes.Transparent : Ground.Ink(this, value);
    }

    private bool IsHeading => MayBeCut && FontWeight == FontWeights.Bold && FontSize >= HeadingFrom && ReferenceEquals(FontFamily, Theme.Heading) && Text is { Length: > 0 and < 60 } t && !t.Contains('\n') && Letters.CanWrite(t);

    private void Recut()
    {
        if (!NewLook.On || !IsInitialized && ActualWidth <= 0) return;
        bool heading = IsHeading && ActualHeight > 0 && ActualHeight < FontSize * 1.9;      // one line
        if (heading)
        {
            double size = FontSize * .72, high = ActualHeight;
            var picture = new DrawingGroup();
            using (var dc = picture.Open())
            {
                var board = new LookBoard(dc, this);
                double wide = board.Wide(Text, size), k = Math.Min(1, ActualWidth / Math.Max(1, wide));
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, high));
                dc.PushClip(new RectangleGeometry(new Rect(-3, 0, ActualWidth + 6, high)));
                double at = TextAlignment switch { TextAlignment.Center => ActualWidth / 2, TextAlignment.Right => ActualWidth, _ => 0 };
                board.Words(Text, at, (high - size * k) / 2 - size * .04, size * k, PageLook.Heading((_said as SolidColorBrush)?.Color.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "#ffffff"),
                    TextAlignment switch { TextAlignment.Center => .5, TextAlignment.Right => 1, _ => 0 });
                dc.Pop();
            }
            picture.Freeze();
            Effect = null;
            Background = new DrawingBrush(picture) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, ActualWidth, high), ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, ActualWidth, high) };
        }
        else if (_cut) Background = null;
        if (heading == _cut) return;
        _cut = heading;
        CoerceValue(ForegroundProperty);
    }
}

/// <summary>A piece of a line with a colour of its own.</summary>
internal sealed class Dash : System.Windows.Documents.Run, IOnGround
{
    static Dash() => ForegroundProperty.OverrideMetadata(typeof(Dash), new FrameworkPropertyMetadata(null, (d, v) => Ground.Ink(d, v)));

    public Dash() { }
    public Dash(string text) : base(text) { }

    public void GroundChanged() => CoerceValue(ForegroundProperty);
}

/// <summary>A box that is a sheet of paper in the new look when it was a dark one in the old.</summary>
internal class Box : System.Windows.Controls.Border
{
    static Box() => BackgroundProperty.OverrideMetadata(typeof(Box), new FrameworkPropertyMetadata((d, _) => ((Box)d).Lay()));

    private void Lay()
    {
        if (!NewLook.On) return;
        if (Under(Background) is { } paper) SetValue(Ground.IsPaperProperty, paper);
        else ClearValue(Ground.IsPaperProperty);
    }

    /// <summary>Whether what is in a box with this background lies on paper; null when the box is see-through and what is round it counts.</summary>
    private static bool? Under(Brush? brush) => brush switch
    {
        null => null,
        SolidColorBrush { Color.A: < 16 } => null,
        SolidColorBrush s => PageLook.Box(Hex(s), false).Kind == BoxKind.Sheet,
        _ => ReferenceEquals(brush, Sketch.Sheet),
    };

    private static string Hex(SolidColorBrush b) => b.Color.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The box lies on top of the page and has a shadow.</summary>
    protected virtual bool Lifted => false;

    protected override void OnRender(DrawingContext dc)
    {
        if (!NewLook.On || ActualWidth <= 4 || ActualHeight <= 4 || !Draw(dc)) base.OnRender(dc);
    }

    private bool Draw(DrawingContext dc)
    {
        bool light = ReferenceEquals(Background, Sketch.Sheet);
        if (!light && Background is not SolidColorBrush { Color.A: >= 16 }) return false;
        bool outside = VisualTreeHelper.GetParent(this) is { } up && Ground.IsPaper(up);
        var (kind, colour) = light ? (BoxKind.Sheet, PageLook.Pale) : PageLook.Box(Hex((SolidColorBrush)Background), outside);
        if (kind != BoxKind.Sheet) return false;
        string? edge = BorderThickness.Left > 0 && BorderBrush is SolidColorBrush { Color.A: > 60 } line ? PageLook.Edge(Hex(line)) : null;
        PageLook.Sheet(new LookBoard(dc, this), ActualWidth, ActualHeight, colour, edge, CornerRadius.TopLeft, Lifted);
        return true;
    }
}
