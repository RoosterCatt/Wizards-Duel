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

    /// <summary>For a control whose words lie on a board of its own.</summary>
    public static void SetPaper(DependencyObject o, bool paper) => o.SetValue(IsPaperProperty, paper);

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
    private const double HeadingFrom = 18;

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

    private bool IsHeading => MayBeCut && FontWeight == FontWeights.Bold && FontSize >= HeadingFrom && ReferenceEquals(FontFamily, Theme.Heading) && Text is { Length: > 0 and < 60 } t && (FontSize >= 20 || !char.IsAsciiDigit(t[0])) && !t.Contains('\n') && Letters.CanWrite(t);

    private void Recut()
    {
        if (!NewLook.On || !IsInitialized && ActualWidth <= 0) return;
        int lines = (int)Math.Max(1, Math.Round(ActualHeight / (FontSize * 1.25)));
        bool heading = IsHeading && ActualHeight > 0 && (lines == 1 || lines <= 3 && PageLook.IsLongHeading(Text));
        if (heading)
        {
            double size = FontSize * .76, high = ActualHeight;
            var picture = new DrawingGroup();
            using (var dc = picture.Open())
            {
                var board = new LookBoard(dc, this);
                double edge = Math.Min(4, size * .2);       // the pale edge of the letters needs room: nothing is drawn outside a TextBlock
                double k = 1, line = high / lines;
                IReadOnlyList<string> rows = new[] { Text };
                if (lines == 1) k = Math.Min(1, (ActualWidth - edge) / Math.Max(1, board.Wide(Text, size)));
                else (rows, size) = PageLook.Lay(board.Wide, Text, size, Math.Max(1, ActualWidth - 2 * edge), lines);
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, high));
                dc.PushClip(new RectangleGeometry(new Rect(-3, 0, ActualWidth + 6, high)));
                double at = TextAlignment switch { TextAlignment.Center => ActualWidth / 2, TextAlignment.Right => ActualWidth - edge, _ => edge };
                double top = (high - line * rows.Count) / 2;
                for (int i = 0; i < rows.Count; i++)
                    board.Words(rows[i], at, top + i * line + (line - size * k) / 2 - size * .04, size * k, PageLook.Heading((_said as SolidColorBrush)?.Color.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "#ffffff"),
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
        if ((_exact && Background is SolidColorBrush own ? PageLook.Between(Hex(own), "#ffffff") < 3.2 : Under(Background)) is { } paper) SetValue(Ground.IsPaperProperty, paper);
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

    /// <summary>New look: the colour is used as it is, and words on it are light when it is dark.</summary>
    public bool Exact { get => _exact; set { _exact = value; Lay(); } }
    private bool _exact;

    /// <summary>The box lies on top of the page and has a shadow.</summary>
    protected virtual bool Lifted => false;

    protected override void OnRender(DrawingContext dc)
    {
        if (!NewLook.On || ActualWidth <= 4 || ActualHeight <= 4 || !Draw(dc)) base.OnRender(dc);
    }

    private bool Draw(DrawingContext dc)
    {
        if (Child is SchoolMarkGlyph && CornerRadius.TopLeft >= ActualWidth * .4) return true;      // the medal is all of it
        bool light = ReferenceEquals(Background, Sketch.Sheet);
        if (!light && Background is not SolidColorBrush { Color.A: >= 16 }) return false;
        bool outside = VisualTreeHelper.GetParent(this) is { } up && Ground.IsPaper(up);
        var (kind, colour) = light ? (BoxKind.Sheet, PageLook.Pale) : PageLook.Box(Hex((SolidColorBrush)Background), outside);
        if (_exact && Background is SolidColorBrush own) (kind, colour) = (BoxKind.Sheet, Hex(own));
        if (kind != BoxKind.Sheet) return false;
        string? edge = BorderThickness.Left > 0 && BorderBrush is SolidColorBrush { Color.A: > 60 } line ? PageLook.Edge(Hex(line)) : null;
        PageLook.Sheet(new LookBoard(dc, this), ActualWidth, ActualHeight, colour, edge, CornerRadius.TopLeft, Lifted);
        return true;
    }
}

/// <summary>What the screens need to stand in one of our places, and small sheets for words that lay on the bare felt before.</summary>
internal static class LookPage
{
    private static readonly Dictionary<string, Brush> Pictures = new();

    /// <summary>The picture of a place, to fill a page whatever its size.</summary>
    public static Brush Picture(Place place)
    {
        lock (Pictures)
        {
            if (Pictures.TryGetValue(place.Id, out var kept)) return kept;
            var picture = new System.Windows.Media.Imaging.BitmapImage();
            using (var file = place.Open())
            {
                picture.BeginInit();
                picture.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                picture.StreamSource = file;
                picture.EndInit();
            }
            picture.Freeze();
            var brush = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            if (Pictures.Count >= 3) Pictures.Clear();      // 8 MB each
            return Pictures[place.Id] = brush;
        }
    }

    /// <summary>The desk in a colour, painted once: it fills a page whatever its size.</summary>
    public static Brush Desk(string colour)
    {
        if (colour == PageLook.Desk) return Sketch.Felt;
        lock (Pictures)
        {
            if (Pictures.TryGetValue(colour, out var kept)) return kept;
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) PageLook.DeskOf(new LookBoard(dc, null), 1920, 1080, colour);
            var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
            picture.Render(visual);
            var brush = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            if (Pictures.Count >= 3) Pictures.Clear();
            return Pictures[colour] = brush;
        }
    }

    /// <summary>What a page stands on; it can be called again when the page becomes another one. The old look keeps its felt.</summary>
    public static void Lay(System.Windows.Controls.Grid page, PageGround ground, double header = PageGrounds.Head)
    {
        if (!NewLook.On) return;
        if (page.Children.OfType<System.Windows.Shapes.Rectangle>().FirstOrDefault(r => ReferenceEquals(r.Tag, Dark)) is { } old) page.Children.Remove(old);
        if (ground.Place is not { } place) { page.Background = Desk(ground.Desk); return; }
        page.Background = Picture(place);
        page.Children.Insert(0, HeaderDark(header));
    }

    private static readonly object Dark = new();

    /// <summary>A page that stands in a place: the picture, darker at the top where the words of its header lie.</summary>
    public static void StandIn(System.Windows.Controls.Grid page, Place place, double header)
    {
        if (!NewLook.On) return;
        page.Background = Picture(place);
        page.Children.Add(HeaderDark(header));
    }

    private static System.Windows.Shapes.Rectangle HeaderDark(double header)
    {
        var dark = new System.Windows.Shapes.Rectangle
        {
            Tag = Dark, Height = header, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            Fill = new LinearGradientBrush(new GradientStopCollection { new(Color.FromArgb(0xd0, 0x1c, 0x12, 0x30), 0), new(Color.FromArgb(0xb0, 0x1c, 0x12, 0x30), .7), new(Color.FromArgb(0, 0x1c, 0x12, 0x30), 1) }, 90),
        };
        System.Windows.Controls.Grid.SetRowSpan(dark, 9);
        System.Windows.Controls.Grid.SetColumnSpan(dark, 9);
        return dark;
    }

    /// <summary>In the new look the part on a sheet of paper that is there as long as the part is; in the old look the part itself.</summary>
    public static FrameworkElement OnSheet(FrameworkElement part, string colour, Thickness padding, bool lifted = false)
    {
        if (!NewLook.On) return part;
        Box sheet = lifted ? new StickerBorder() : new Box();
        sheet.Background = Theme.Brush(colour);
        sheet.Padding = padding;
        sheet.CornerRadius = new CornerRadius(8);
        sheet.Child = part;
        sheet.HorizontalAlignment = part.HorizontalAlignment is HorizontalAlignment.Stretch ? HorizontalAlignment.Left : part.HorizontalAlignment;
        sheet.VerticalAlignment = part.VerticalAlignment;
        sheet.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding(nameof(UIElement.Visibility)) { Source = part });
        return sheet;
    }
}
