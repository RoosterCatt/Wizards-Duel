using System;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The demo page of <c>WizardsDuelGL</c> (the live window and <c>--shot</c>): every part of the toolkit in one picture. A parchment board
/// holds a deep-red banner with a yellow Lato heading, body text in two sizes and bold, a doodle with a tooltip, a red-and-gold button with
/// words in our cut letters, and a scroll list with a scrollbar. It lays itself out to whatever size it is given (laid out for 1280 x 720).
/// Colours are those of <c>Sketch</c> and <see cref="Palette"/> (the hex of <c>Sketch</c> is copied here: it is internal to the WPF app).
/// The parts are public so a test can ask where each one landed instead of guessing pixels.
/// </summary>
public sealed class DemoPage : Element
{
    // Sketch's hex (App/Ui/Sketch.cs).
    private const string Rim = "#d9b558", Letters = "#fbeed2", LetterEdge = "#2a0a0a", Heading = "#ffd84a";
    private const string Parchment = "#ead8a6", ParchmentInk = "#3a2410", ParchmentLine = "#5a3a16";

    /// <summary>The colour behind the page (the felt of the screens). The host paints it; the page itself leaves it showing round the board.</summary>
    public const string Felt = Palette.Felt;

    /// <summary>The page edge to the board, in pixels.</summary>
    public const double Gap = 28;

    private readonly Grid layout = new();

    /// <summary>The parchment sheet everything sits on.</summary>
    public Border Board { get; }
    /// <summary>The yellow words on the red banner: Lato bold, 34 px.</summary>
    public TextBlock HeadingText { get; }
    /// <summary>The body text: Lato 18 px with a bold run.</summary>
    public TextBlock Body { get; }
    /// <summary>The doodle (the picture of a blade), with a tooltip.</summary>
    public DoodleView Doodle { get; }
    /// <summary>The red-and-gold button.</summary>
    public Button PlayButton { get; }
    /// <summary>The words on the button, in our cut letters.</summary>
    public LetteredText PlayWords { get; }
    /// <summary>The list that scrolls.</summary>
    public ScrollViewer List { get; }

    /// <summary>How many times the button was clicked.</summary>
    public int Clicks { get; private set; }

    public DemoPage()
    {
        AddChild(layout);

        // The sheet of Sketch.Sheet: lighter in the middle, a little darker at the edges.
        var sheet = new RadialGradientBrush { RadiusX = 0.75, RadiusY = 0.9 };
        sheet.GradientStops.Add(new GradientStop(Color.Parse("#f1e2b6"), 0));
        sheet.GradientStops.Add(new GradientStop(Color.Parse(Parchment), 0.6));
        sheet.GradientStops.Add(new GradientStop(Color.Parse("#d9c08a"), 1));

        // Left: banner, body, doodle and button.
        HeadingText = new TextBlock
        {
            Text = "Wizard's Duel", FontSize = 34, FontWeight = FontWeight.Bold, Foreground = SolidColorBrush.Hex(Heading),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var banner = new Border
        {
            Background = Wood(), BorderBrush = SolidColorBrush.Hex(Rim), BorderThickness = new Thickness(3),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 6, 18, 10), Child = HeadingText,
        };

        Body = new TextBlock { FontSize = 18, Foreground = SolidColorBrush.Hex(ParchmentInk), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 18, 0, 0),
            Width = 640, // a Grid cell measures its child without a width limit, so the text is told how wide to wrap
        };
        Body.Inlines.Add(new Run("Every word here is Lato, drawn by our own engine in two sizes: this is eighteen pixels, and "));
        Body.Inlines.Add(new Run("this part is bold", FontWeight.Bold));
        Body.Inlines.Add(new Run(". Rest the mouse on the blade to read its tip."));

        Doodle = new DoodleView
        {
            Id = "blade1", SchoolColour = Palette.SchoolColour("fire"), Scale = 3, Origin = new Point(25, 45),
            Width = 150, Height = 270, ToolTip = "A blade of the fire school",
        };

        PlayWords = new LetteredText
        {
            Text = "PLAY", LetterHeight = 22, Foreground = SolidColorBrush.Hex(Letters), EdgeBrush = SolidColorBrush.Hex(LetterEdge),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        PlayButton = new Button
        {
            Width = 190, Height = 58, Content = PlayWords, Margin = new Thickness(36, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = Wood(), HoverBackground = Wood(over: true), BorderBrush = SolidColorBrush.Hex(Rim), BorderThickness = 3,
            CornerRadius = new CornerRadius(10),
        };
        PlayButton.Click += () => Clicks++;

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        row.Children.Add(Doodle);
        row.Children.Add(PlayButton);

        var left = new StackPanel { Orientation = Orientation.Vertical };
        left.Children.Add(banner);
        left.Children.Add(Body);
        left.Children.Add(row);

        // Right: a title and the list that scrolls (a tall stack of text rows, so the bar shows).
        var rows = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(10, 6, 6, 6) };
        for (int i = 1; i <= 15; i++)
            rows.Children.Add(new TextBlock
            {
                Text = $"Scroll row {i}: the wheel or the bar moves it", FontSize = 18, Foreground = SolidColorBrush.Hex(ParchmentInk),
                Margin = new Thickness(0, 0, 0, 9),
            });
        List = new ScrollViewer { Content = rows, Height = 380 };
        var listFrame = new Border
        {
            Background = SolidColorBrush.Hex("#d9c08a"), BorderBrush = SolidColorBrush.Hex(ParchmentLine), BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(6), Padding = new Thickness(4), Child = List, VerticalAlignment = VerticalAlignment.Top,
        };
        var listTitle = new TextBlock { Text = "A scroll list", FontSize = 22, FontWeight = FontWeight.Bold, Foreground = SolidColorBrush.Hex(ParchmentInk), Margin = new Thickness(0, 0, 0, 10) };
        var right = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(40, 0, 0, 0) };
        right.Children.Add(listTitle);
        right.Children.Add(listFrame);

        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(640)));
        content.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 1);
        content.Children.Add(left);
        content.Children.Add(right);

        Board = new Border
        {
            Background = sheet, BorderBrush = SolidColorBrush.Hex(ParchmentLine), BorderThickness = new Thickness(4),
            CornerRadius = new CornerRadius(16), Padding = new Thickness(30), Margin = new Thickness(Gap), Child = content,
        };
        layout.Children.Add(Board);
    }

    /// <summary>
    /// Render a fresh page off screen (its own hidden GL context: do not call while a window's context is current) and return the
    /// straight-alpha top-down RGBA together with the laid-out page. This is what <c>--shot</c> writes and what the tests look at.
    /// With <paramref name="tooltip"/> the mouse is put on the blade's tip and half a second passes, so its tooltip is showing.
    /// </summary>
    public static (byte[] Rgba, DemoPage Page) Shoot(int width, int height, bool tooltip)
    {
        var page = new DemoPage();
        var host = new UiHost { Root = page };
        byte[] rgba = ArcanaDuel.Render.Draw2D.Draw2DSurface.RenderRgba(width, height, canvas =>
        {
            canvas.Clear(Color.Parse(Felt).ToColorF());
            host.Layout(width, height);
            if (tooltip)
            {
                var tip = page.Doodle.ToPixel(0, -40);
                host.Dispatch(new ArcanaDuel.Render.Windowing.WindowEvent(ArcanaDuel.Render.Windowing.WindowEventKind.MouseMove, (int)tip.X, (int)tip.Y));
                host.Tick(0.6);
            }
            host.Render(canvas);
        });
        return (rgba, page);
    }

    /// <summary>The deep red of Sketch.Wood, across the board; brighter when under the mouse.</summary>
    private static Brush Wood(bool over = false)
    {
        var g = new LinearGradientBrush(new Point(0, 0.1), new Point(1, 0.9));
        if (over)
        {
            g.GradientStops.Add(new GradientStop(Color.Parse("#932035"), 0));
            g.GradientStops.Add(new GradientStop(Color.Parse("#bf3048"), 0.45));
            g.GradientStops.Add(new GradientStop(Color.Parse("#8f1e33"), 1));
        }
        else
        {
            g.GradientStops.Add(new GradientStop(Color.Parse("#7d1a2c"), 0));
            g.GradientStops.Add(new GradientStop(Color.Parse("#a3253b"), 0.45));
            g.GradientStops.Add(new GradientStop(Color.Parse("#7a1829"), 1));
        }
        return g;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        layout.Measure(availableSize);
        return availableSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        layout.Arrange(RenderBounds);
        return finalSize;
    }
}
