using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.App.Ui;

/// <summary>The look of Wizard101 for the rest of the game, as a parody in our doodle style (user, 2026-12-05, item 9b: "make it like w101 1:1
/// just parody in our style"). Buttons are the boards of Pass, Draw and Flee (brown wood, a thin yellow rim; the user's picture, see
/// docs/w101-reference/hud-and-sound.md), popups are parchment like the name plates, and everything has the pen line, the cream sticker edge
/// and the hard little shadow of the doodles. All drawn by our code, nothing taken from the game.</summary>
internal static class Sketch
{
    /// <summary>The dark line round a board and the pen line of the doodles: the dark brown of Pass, Draw and Flee.</summary>
    public const string Pen = "#1d0f05";
    /// <summary>The sticker edge round a doodle.</summary>
    public const string Edge = "#f3e4c0";
    /// <summary>The menu buttons of Wizard101 (the user's picture of its options page, 2026-12-05): deep red with a gold rim between a dark
    /// line outside and a thin dark line inside, light letters. A choice that is not picked is the same in darker red. (Pass, Draw and Flee
    /// stay wood, as in the duel picture.)</summary>
    public const string Rim = "#d9b558", RimOver = "#f0d27a", RimDim = "#9c8248", RimDull = "#8a7340";
    public const string Letters = "#fbeed2", LettersOver = "#ffffff", LettersDim = "#d8c3a4", LetterEdge = "#2a0a0a";
    /// <summary>The yellow of headings, as the yellow words on those buttons.</summary>
    public const string Heading = "#ffd84a";
    /// <summary>Parchment, and the brown ink and line on it.</summary>
    public const string Parchment = "#ead8a6", ParchmentInk = "#3a2410", ParchmentLine = "#5a3a16";

    public static SolidColorBrush PenBrush => Theme.Brush(Pen);

    public static readonly Brush Wood = Across("#7d1a2c", "#a3253b", "#7a1829"), WoodOver = Across("#932035", "#bf3048", "#8f1e33"),
        WoodDim = Across("#43101a", "#561622", "#43101a"), WoodDimOver = Across("#5a1621", "#71202e", "#5a1621");

    /// <summary>How a board looks: bright (an action, or the picked one of a row) or dim (a choice not picked), and under the mouse.</summary>
    public static (Brush Wood, SolidColorBrush Rim, SolidColorBrush Letters) Board(bool bright, bool over) => bright
        ? (over ? WoodOver : Wood, Theme.Brush(over ? RimOver : Rim), Theme.Brush(over ? LettersOver : Letters))
        : (over ? WoodDimOver : WoodDim, Theme.Brush(over ? Rim : RimDim), Theme.Brush(over ? LettersOver : LettersDim));

    /// <summary>Letters on a board: the yellow of the boards with a hard brown edge below.</summary>
    public static void OnBoard(TextBlock text) =>
        text.Effect = new DropShadowEffect { Color = (Color)ColorConverter.ConvertFromString(LetterEdge), ShadowDepth = 1.6, Direction = 290, BlurRadius = 0, Opacity = 1 };

    private static Brush? _felt;

    /// <summary>Parchment for a box of any shape: an even sheet, a little darker at the edges (the painted one is for card-shaped boxes).</summary>
    public static readonly Brush Sheet = BuildSheet();

    private static Brush BuildSheet()
    {
        var g = new RadialGradientBrush { RadiusX = 0.75, RadiusY = 0.9 };
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#f1e2b6"), 0));
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#ead8a6"), 0.6));
        g.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#d9c08a"), 1));
        g.Freeze();
        return g;
    }

    /// <summary>The felt of the pages with faint doodles on it: stars, swirls, dots and little crosses, as on the ring.</summary>
    public static Brush Felt => _felt ??= NewLook.On ? BuildDesk() : BuildFelt();

    /// <summary>The desk of the new look, painted once: it fills the page whatever its size.</summary>
    private static Brush BuildDesk()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) PageLook.DeskOf(new LookBoard(dc, null), 1920, 1080);
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        var brush = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
        brush.Freeze();
        return brush;
    }

    private static Brush Across(string a, string b, string c)
    {
        Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0.1), EndPoint = new Point(1, 0.9) };
        g.GradientStops.Add(new GradientStop(C(a), 0));
        g.GradientStops.Add(new GradientStop(C(b), 0.45));
        g.GradientStops.Add(new GradientStop(C(c), 1));
        g.Freeze();
        return g;
    }

    private static Brush BuildFelt()
    {
        const double size = 420;
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Theme.Felt, null, new RectangleGeometry(new Rect(0, 0, size, size))));
        var faint = Theme.Blend("#5f9a98", Palette.Felt, 0.32);
        var pen = new Pen(faint, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        void Draw(string path, bool fill = false) =>
            group.Children.Add(new GeometryDrawing(fill ? faint : null, fill ? null : pen, Geometry.Parse(path)));
        // A star, a swirl, a moon, crosses and dots, spread so the tile does not show its edges.
        Draw("M60 40 L66 54 L81 55 L69 64 L73 79 L60 71 L47 79 L51 64 L39 55 L54 54 Z");
        Draw("M300 90 Q312 78 324 90 Q334 104 318 112 Q302 116 300 100 Q302 92 312 94");
        Draw("M170 300 Q150 286 160 264 Q166 288 190 292 Q182 304 170 300 Z");
        Draw("M240 210 L252 210 M246 204 L246 216");
        Draw("M370 330 L382 330 M376 324 L376 336");
        Draw("M110 190 L118 198 M118 190 L110 198");
        Draw("M30 330 Q45 318 60 330 Q75 342 90 330");
        Draw("M330 250 L336 238 L342 250 Z");
        Draw("M215 60 m-4 0 a4 4 0 1 0 8 0 a4 4 0 1 0 -8 0", fill: true);
        Draw("M395 160 m-3 0 a3 3 0 1 0 6 0 a3 3 0 1 0 -6 0", fill: true);
        Draw("M95 260 m-3 0 a3 3 0 1 0 6 0 a3 3 0 1 0 -6 0", fill: true);
        Draw("M260 380 m-4 0 a4 4 0 1 0 8 0 a4 4 0 1 0 -8 0", fill: true);
        group.Freeze();
        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile, Viewport = new Rect(0, 0, size, size), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
        };
        brush.Freeze();
        return brush;
    }

    /// <summary>A heading: yellow letters with a hard dark shadow.</summary>
    public static void Title(TextBlock text)
    {
        text.Foreground = Theme.Brush(Heading);
        text.Effect = new DropShadowEffect { Color = (Color)ColorConverter.ConvertFromString(LetterEdge), ShadowDepth = 2.6, Direction = 300, BlurRadius = 0, Opacity = 1 };
    }

    /// <summary>The look of every tooltip that only has words: a small parchment with brown ink. Tooltips that bring their own picture keep it.</summary>
    public static Style TipStyle()
    {
        var style = new Style(typeof(ToolTip));
        style.Setters.Add(new Setter(Control.BackgroundProperty, Sheet));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, Theme.Brush(ParchmentLine)));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(2)));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(11, 6, 11, 8)));
        style.Setters.Add(new Setter(Control.ForegroundProperty, Theme.Brush(ParchmentInk)));
        style.Setters.Add(new Setter(Control.FontFamilyProperty, Theme.Body));
        style.Setters.Add(new Setter(Control.FontSizeProperty, 15.0));
        style.Setters.Add(new Setter(ToolTip.HasDropShadowProperty, false));

        var words = new FrameworkElementFactory(typeof(TextBlock));
        words.SetBinding(TextBlock.TextProperty, new Binding());
        words.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        words.SetValue(FrameworkElement.MaxWidthProperty, 420.0);
        // Only words go into the text block. A picture (a card, a minion's spells) is shown as itself: a template for every content
        // showed its type name instead (user, 2026-12-05: "ArcanaDuel.App.Ui.CardControl" in the duel log).
        style.Setters.Add(new Setter(ContentControl.ContentTemplateSelectorProperty, new WordsOnly(new DataTemplate { VisualTree = words })));

        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        if (NewLook.On) border.SetValue(FrameworkElement.MarginProperty, new Thickness(4));       // room for the edge of the paper: a tooltip is a window and ends there
        border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = RelativeSource.TemplatedParent });
        border.SetBinding(Border.PaddingProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });
        border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(ToolTip)) { VisualTree = border }));
        return style;
    }

    /// <summary>New look: a tick box drawn with the pen. In the old look the box as it is.</summary>
    public static T Ticked<T>(T box) where T : FrameworkElement
    {
        if (!NewLook.On || box is not CheckBox) return box;
        var square = new FrameworkElementFactory(typeof(TickSquare));
        square.SetValue(DockPanel.DockProperty, Dock.Left);
        square.SetBinding(TickSquare.OnProperty, new Binding("IsChecked") { RelativeSource = RelativeSource.TemplatedParent, TargetNullValue = false });
        square.SetBinding(TickSquare.OverProperty, new Binding("IsMouseOver") { RelativeSource = RelativeSource.TemplatedParent });
        var words = new FrameworkElementFactory(typeof(ContentPresenter));
        words.SetValue(FrameworkElement.MarginProperty, new Thickness(9, 0, 0, 0));
        words.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        var row = new FrameworkElementFactory(typeof(DockPanel));
        row.SetValue(Panel.BackgroundProperty, Brushes.Transparent);        // a click between the box and the words counts
        row.AppendChild(square);
        row.AppendChild(words);
        ((CheckBox)(object)box).Template = new ControlTemplate(typeof(CheckBox)) { VisualTree = row };
        return box;
    }

    /// <summary>Puts the looks that WPF draws by itself (tooltips) into these resources.</summary>
    public static void Install(ResourceDictionary resources)
    {
        if (!resources.Contains(typeof(ToolTip))) resources[typeof(ToolTip)] = TipStyle();
    }

    /// <summary>Tests answer the questions here instead of a person (null: a person answers).</summary>
    internal static Func<string, bool>? Answer { get => _answer; set => _answer = value; }
    [ThreadStatic] private static Func<string, bool>? _answer;       // each test runs on a thread of its own

    /// <summary>What a test ticks in an <see cref="AskOption"/> "do not show again" box (null = unticked). Only read while <see cref="Answer"/> is set.</summary>
    internal static bool? AnswerOption { get => _answerOption; set => _answerOption = value; }
    [ThreadStatic] private static bool? _answerOption;

    /// <summary>A question or a message on a parchment scroll over the game, instead of the plain box of Windows. Gives true for the first
    /// answer. <paramref name="no"/> null: one button only.</summary>
    public static bool Ask(Window? over, string title, string text, string yes = "OK", string? no = null)
    {
        if (Answer is { } answer_) return answer_(text);
        bool answer = false;
        var window = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = over is null, Title = title,
            WindowStartupLocation = over is { IsVisible: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        if (over is { IsVisible: true }) window.Owner = over;
        window.Content = Scroll(title, text, yes, no, () => { answer = true; window.Close(); }, () => window.Close());
        window.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) window.DragMove(); };
        Install(window.Resources);
        window.ShowDialog();
        return answer;
    }

    /// <summary>A yes/no question with a "do not show again" box in the same scroll (user, 0.8.4.1, item 7a). Gives whether they said yes and
    /// whether the box is ticked. Tests answer through <see cref="Answer"/>; the box reads <see cref="AnswerOption"/> then.</summary>
    public static (bool Yes, bool OptionOn) AskOption(Window? over, string title, string text, string optionLabel, string yes = "Yes", string no = "Cancel")
    {
        if (Answer is { } answer_) return (answer_(text), AnswerOption ?? false);
        var box = new CheckBox
        {
            Content = new TextBlock { Text = optionLabel, FontFamily = Theme.Body, FontSize = 15, Foreground = Theme.Brush(ParchmentInk), TextWrapping = TextWrapping.Wrap },
            Foreground = Theme.Brush(ParchmentInk), Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(box, "AskDoNotShowAgain");
        bool answer = false;
        var window = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = over is null, Title = title,
            WindowStartupLocation = over is { IsVisible: true } ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        if (over is { IsVisible: true }) window.Owner = over;
        window.Content = Scroll(title, text, yes, no, () => { answer = true; window.Close(); }, () => window.Close(), box);
        window.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) window.DragMove(); };
        Install(window.Resources);
        window.ShowDialog();
        return (answer, box.IsChecked == true);
    }

    /// <summary>The parchment of <see cref="Ask"/>: a heading, the words, and one or two boards. <paramref name="option"/> is an optional box
    /// (item 7a) shown between the words and the boards.</summary>
    internal static FrameworkElement Scroll(string title, string text, string yes, string? no, Action onYes, Action onNo, FrameworkElement? option = null)
    {
        var body = new StackPanel { MaxWidth = 520 };
        var head = Theme.Label(title, 24, Theme.Heading, ParchmentInk, bold: true);
        head.Margin = new Thickness(0, 0, 0, 8);
        body.Children.Add(head);
        var words = Theme.Label(text, 17, Theme.Body, ParchmentInk);
        words.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(words);
        if (option is not null) body.Children.Add(Ticked(option));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
        var ok = PageParts.Button(yes, "AskYes", onYes, primary: true);
        ok.MinWidth = 120;
        ok.IsDefault = true;
        buttons.Children.Add(ok);
        if (no is not null)
        {
            var cancel = PageParts.Button(no, "AskNo", onNo);
            cancel.MinWidth = 120;
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(18, 0, 0, 0);
            buttons.Children.Add(cancel);
        }
        else ok.IsCancel = true;
        body.Children.Add(buttons);
        return new StickerBorder
        {
            Margin = new Thickness(10, 10, 14, 16), Padding = new Thickness(28, 20, 28, 22), CornerRadius = new CornerRadius(10),
            Background = Sheet, BorderBrush = Theme.Brush(ParchmentLine), BorderThickness = new Thickness(3), Child = body,
        };
    }

    /// <summary>A tooltip of words as it looks, for a picture.</summary>
    internal static FrameworkElement TipLook(string text)
    {
        var words = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, FontFamily = Theme.Body, FontSize = 15, Foreground = Theme.Brush(ParchmentInk) };
        return new Border { Background = Sheet, BorderBrush = Theme.Brush(ParchmentLine), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6), Padding = new Thickness(11, 6, 11, 8), Child = words };
    }
}

/// <summary>A border drawn as a doodle sticker: round its own line (the rim) a pen line, a cream edge outside that, and a hard shadow down and
/// to the right. Nothing of that takes room: it is drawn round the border, so keep a little margin free.</summary>
internal class StickerBorder : Border
{
    private static readonly Pen EdgePen = Frozen(new Pen(Theme.Brush(Sketch.Edge), 2.4));
    private static readonly Pen InkPen = Frozen(new Pen(Theme.Brush(Sketch.Pen), 2.2));
    private static readonly Brush Shadow = Frozen(new SolidColorBrush(Color.FromArgb(0x78, 0x08, 0x12, 0x14)));

    /// <summary>False for a plain border, as before.</summary>
    public bool Sticker { get; set; } = true;

    /// <summary>A thin dark line just inside the rim, as on the menu buttons of the picture.</summary>
    public bool InnerLine
    {
        get => (bool)GetValue(InnerLineProperty);
        set => SetValue(InnerLineProperty, value);
    }

    public static readonly DependencyProperty InnerLineProperty = DependencyProperty.Register(nameof(InnerLine), typeof(bool), typeof(StickerBorder),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Pen InnerPen = Frozen(new Pen(Theme.Brush("#2a0a0a"), 1.2));

    protected override bool Lifted => Sticker;

    /// <summary>New look: it is a tab of a page, in this colour.</summary>
    internal string? TabColour { get; set; }

    /// <summary>The board of a button in the new look.</summary>
    private bool Button(DrawingContext dc)
    {
        bool bright = ReferenceEquals(Background, Sketch.Wood) || ReferenceEquals(Background, Sketch.WoodOver), over = ReferenceEquals(Background, Sketch.WoodOver) || ReferenceEquals(Background, Sketch.WoodDimOver);
        if (!bright && !over && !ReferenceEquals(Background, Sketch.WoodDim)) return false;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if ((TabColour ?? (TemplatedParent as ActionButton)?.TabColour) is { } tab)
        {
            DuelLook.Tab(new LookBoard(dc, this), ActualWidth, ActualHeight, tab, bright, over);
            return true;
        }
        bool chosen = bright && BorderThickness.Left >= 3 && (this is StartScreen.PickButton || ReferenceEquals(TextElement.GetForeground(this), Theme.Brush(Sketch.Heading)));
        DuelLook.Button(new LookBoard(dc, this), "", ActualWidth + 6, ActualHeight + 6, PageLook.Button(bright, chosen), true, over || chosen, false, 0, -3, -3);
        return true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (NewLook.On)
        {
            if (!Button(dc)) base.OnRender(dc);
            return;
        }
        if (Sticker && ActualWidth > 4 && ActualHeight > 4)
        {
            double r = CornerRadius.TopLeft;
            var ink = new Rect(-1.1, -1.1, ActualWidth + 2.2, ActualHeight + 2.2);
            var edge = new Rect(-3.4, -3.4, ActualWidth + 6.8, ActualHeight + 6.8);
            var shadow = edge;
            shadow.Offset(2.6, 3.4);
            dc.DrawRoundedRectangle(Shadow, null, shadow, r + 3.4, r + 3.4);
            dc.DrawRoundedRectangle(null, EdgePen, edge, r + 3.4, r + 3.4);
            dc.DrawRoundedRectangle(null, InkPen, ink, r + 1.1, r + 1.1);
        }
        base.OnRender(dc);
        if (InnerLine && ActualWidth > 8 && ActualHeight > 8)
        {
            double t = BorderThickness.Left, r = Math.Max(0, CornerRadius.TopLeft - t);
            dc.DrawRoundedRectangle(null, InnerPen, new Rect(t + 0.6, t + 0.6, ActualWidth - 2 * t - 1.2, ActualHeight - 2 * t - 1.2), r, r);
        }
    }

    private static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}

/// <summary>A line in our own cut letters (<see cref="Lettering"/>, the letters of the boards and the title): what the buttons say. They are in
/// the spirit of the comic lettering of Wizard101's menus (its own font is theirs, so it is not used; user, 2026-12-05). Small letters are
/// smaller capitals. Size and colour come from the button around it (font size and foreground), the edge is dark.</summary>
internal sealed class LetteredText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(LetteredText),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((LetteredText)d)._letters = null));
    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(typeof(LetteredText),
        new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((LetteredText)d)._letters = null));
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(LetteredText),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Pen Edge = MakeEdge();
    private Lettering? _letters;

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    private static Pen MakeEdge()
    {
        var pen = new Pen(Theme.Brush(Sketch.LetterEdge), 2.2) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    private Lettering Letters => _letters ??= new Lettering(Text ?? "", FontSize * 0.74, 1.15);

    protected override Size MeasureOverride(Size available) => new(Letters.Width + 3, Letters.Height + 3);

    protected override void OnRender(DrawingContext dc)
    {
        if (!NewLook.On) { Letters.Draw(dc, 1.5, 1.5, Foreground, Edge); return; }
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        string text = Text ?? "";
        var board = new LookBoard(dc, this);
        double size = FontSize * .74, wide = board.Wide(text, size);
        size *= Math.Min(1.12, Math.Min(Letters.Width, ActualWidth + 4) / Math.Max(1, wide));
        board.Words(text, ActualWidth / 2, (ActualHeight - size) / 2, size, PageLook.OnButton(ReferenceEquals(Foreground, Theme.Brush(Sketch.Heading)), ReferenceEquals(Foreground, Theme.Brush(Sketch.LettersOver))));
    }
}

/// <summary>Gives the words template to words only; anything else (a picture) is shown as itself.</summary>
internal sealed class WordsOnly(DataTemplate words) : DataTemplateSelector
{
    public override DataTemplate? SelectTemplate(object? item, DependencyObject container) => item is string ? words : null;
}

/// <summary>The box of a tick box in the new look (<see cref="PackLook.Tick"/>).</summary>
internal sealed class TickSquare : FrameworkElement
{
    public static readonly DependencyProperty OnProperty = DependencyProperty.Register("On", typeof(bool), typeof(TickSquare), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty OverProperty = DependencyProperty.Register("Over", typeof(bool), typeof(TickSquare), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public TickSquare() => (Width, Height, VerticalAlignment) = (26, 26, VerticalAlignment.Center);

    protected override void OnRender(DrawingContext dc) => PackLook.Tick(new LookBoard(dc, this), ActualWidth, (bool)GetValue(OnProperty), (bool)GetValue(OverProperty));
}
