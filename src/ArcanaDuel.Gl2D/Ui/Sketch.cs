using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The Gl2D twin of the WPF <c>Sketch</c>: the look of the pages. Buttons are the boards (brown or red wood, a thin gold rim), popups are parchment like the name plates,
/// and everything has the pen line, the cream sticker edge and the hard little shadow of the doodles. The colours are the same strings (the shared ones come from
/// <see cref="ChromeKit"/>, the pages' own from the WPF file), so a page ported from WPF keeps its look. <see cref="StickerBorder"/> is the framed board,
/// <see cref="Ask"/> is the parchment dialog that replaces a MessageBox, <see cref="Sheet"/> and <see cref="Felt"/> are the brushes of parchment and of the page.
/// </summary>
public static class Sketch
{
    /// <summary>The dark line round a board and the pen line of the doodles.</summary>
    public const string Pen = ChromeKit.Pen;
    /// <summary>The sticker edge round a doodle.</summary>
    public const string Edge = ChromeKit.Edge;
    public const string Rim = ChromeKit.Rim, RimOver = ChromeKit.RimOver, RimDim = ChromeKit.RimDim, RimDull = "#8a7340";
    public const string Letters = ChromeKit.Letters, LettersOver = ChromeKit.LettersOver, LettersDim = ChromeKit.LettersDim, LetterEdge = ChromeKit.LetterEdge;
    /// <summary>The yellow of headings.</summary>
    public const string Heading = ChromeKit.Heading;
    /// <summary>Parchment, and the brown ink and line on it.</summary>
    public const string Parchment = "#ead8a6", ParchmentInk = "#3a2410", ParchmentLine = "#5a3a16";

    public static SolidColorBrush PenBrush => GlTheme.Brush(Pen);

    private static LinearGradientBrush Across(string a, string b, string c) => ChromeKit.Across(a, b, c, new Point(0, 0.1), new Point(1, 0.9), 0.45);

    public static readonly Brush Wood = Across("#7d1a2c", "#a3253b", "#7a1829"), WoodOver = Across("#932035", "#bf3048", "#8f1e33"),
        WoodDim = Across("#43101a", "#561622", "#43101a"), WoodDimOver = Across("#5a1621", "#71202e", "#5a1621");

    /// <summary>How a board looks: bright (an action, or the picked one of a row) or dim (a choice not picked), and under the mouse.</summary>
    public static (Brush Wood, SolidColorBrush Rim, SolidColorBrush Letters) Board(bool bright, bool over) => bright
        ? (over ? WoodOver : Wood, GlTheme.Brush(over ? RimOver : Rim), GlTheme.Brush(over ? LettersOver : Letters))
        : (over ? WoodDimOver : WoodDim, GlTheme.Brush(over ? Rim : RimDim), GlTheme.Brush(over ? LettersOver : LettersDim));

    /// <summary>Parchment for a box of any shape: an even sheet, a little darker at the edges.</summary>
    public static readonly Brush Sheet = BuildSheet();

    private static Brush BuildSheet()
    {
        var g = new RadialGradientBrush { RadiusX = 0.75, RadiusY = 0.9 };
        g.GradientStops.Add(new GradientStop(Color.Parse("#f1e2b6"), 0));
        g.GradientStops.Add(new GradientStop(Color.Parse("#ead8a6"), 0.6));
        g.GradientStops.Add(new GradientStop(Color.Parse("#d9c08a"), 1));
        return g;
    }

    private static Brush? felt;

    /// <summary>The felt of the pages with faint doodles on it: stars, swirls, dots and little crosses, as on the ring. A <see cref="PaintBrush"/>: use it as a Background or a fill.</summary>
    public static Brush Felt => felt ??= new FeltBrush();

    /// <summary>Letters on a board: the light letters of the boards with a hard brown edge below (WPF <c>OnBoard</c>).</summary>
    public static ShadowedText OnBoard(string text, double fontSize, bool bold = true) =>
        new(text, fontSize, bold, GlTheme.Brush(Letters), GlTheme.Brush(LetterEdge), 1.6, 290);

    /// <summary>A heading: yellow letters with a hard dark shadow (WPF <c>Title</c>).</summary>
    public static ShadowedText Title(string text, double fontSize, bool bold = true) =>
        new(text, fontSize, bold, GlTheme.Brush(Heading), GlTheme.Brush(LetterEdge), 2.6, 300);

    /// <summary>A tooltip of words as it looks, for a picture: a small parchment with brown ink, wrapped at 420 (multi-line text keeps its line breaks).</summary>
    public static Element TipLook(string text)
    {
        var words = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, FontSize = 15, Foreground = GlTheme.Brush(ParchmentInk) };
        return new Border
        {
            Background = Sheet, BorderBrush = GlTheme.Brush(ParchmentLine), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6),
            Padding = new Thickness(11, 6, 11, 8), Child = text.Contains('{') ? WithSigns(text) : words,
        };
    }

    /// <summary>Lines of which some have the signs of the cards in them ("445 {fire}{damage}").</summary>
    private static StackPanel WithSigns(string text)
    {
        var all = new StackPanel();
        foreach (string line in text.Split('\n'))
            all.Children.Add(line.Contains('{') ? new SignText { Text = line, FontSize = 16, Colour = ParchmentInk, HorizontalAlignment = HorizontalAlignment.Left }
                : new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, FontSize = 15, Foreground = GlTheme.Brush(ParchmentInk) });
        return all;
    }

    /// <summary>A box to type one line in, with a hint while it is empty, on a strip of parchment (the twin of the WPF <c>PageParts.Field</c>).</summary>
    public static (StickerBorder Box, TextBox Input) Field(string hint, double width, int maxLength)
    {
        var input = new TextBox { FontSize = 20, MaxLength = maxLength, Hint = hint };
        return (new StickerBorder
        {
            Child = input, Width = width, Height = 44, CornerRadius = new CornerRadius(6), Background = Sheet,
            BorderBrush = GlTheme.Brush(ParchmentLine), BorderThickness = new Thickness(2),
        }, input);
    }

    // ---------------------------------------------------------------- the dialog

    [ThreadStatic] private static Func<string, bool>? answer;

    /// <summary>Tests (and the autoplay) answer the questions here instead of a person (null: a person answers). Each thread has its own, as each test runs on a thread of its own.</summary>
    public static Func<string, bool>? Answer { get => answer; set => answer = value; }

    /// <summary>
    /// A question or a message on a parchment scroll over the game, instead of the plain box of the system. <paramref name="over"/> is the root panel of the page (a
    /// <see cref="Grid"/> is spanned over all its cells): the scroll is added on top of everything in it, takes the mouse and the keys (Enter says yes, Esc says no, or yes when
    /// there is no other answer), and goes away with the answer. A toolkit has no blocking box, so the answer comes to <paramref name="answered"/> (true for the first
    /// button, false for the second). <paramref name="no"/> null: one button only. When <see cref="Answer"/> is set, it answers at once and nothing is shown.
    /// </summary>
    public static void Ask(Panel over, string title, string text, string yes = "OK", string? no = null, Action<bool>? answered = null)
    {
        ArgumentNullException.ThrowIfNull(over);
        if (Answer is { } hook)
        {
            bool said = hook(text);                      // always heard, with or without a callback (a message with no callback is recorded by a test too)
            answered?.Invoke(said);
            return;
        }
        new AskOverlay(over, title, text, yes, no, answered).Show();
    }

    [ThreadStatic] private static bool? answerOption;

    /// <summary>What a test ticks in the "do not show again" box of an <see cref="AskOption"/> (null = unticked). Only read while <see cref="Answer"/> is set.</summary>
    public static bool? AnswerOption { get => answerOption; set => answerOption = value; }

    /// <summary>
    /// A yes/no question with a box in the SAME scroll, such as "Do not show this again" (user, 0.8.4.1, item 7a). As <see cref="Ask"/>, but <paramref name="answered"/> gets two
    /// things: whether they said yes, and whether the box is ticked (it is read whichever way they answer, so ticking it and then pressing "Keep building" still counts).
    /// When <see cref="Answer"/> is set, it answers at once with <see cref="AnswerOption"/> for the box and nothing is shown.
    /// </summary>
    public static void AskOption(Panel over, string title, string text, string optionLabel, string yes = "Yes", string no = "Cancel", Action<bool, bool>? answered = null)
    {
        ArgumentNullException.ThrowIfNull(over);
        if (Answer is { } hook)
        {
            answered?.Invoke(hook(text), AnswerOption ?? false);
            return;
        }
        var box = new OptionBox(optionLabel);
        new AskOverlay(over, title, text, yes, no, yes => answered?.Invoke(yes, box.IsOn), box).Show();
    }

    /// <summary>The parchment of <see cref="Ask"/>: a heading, the words, and one or two boards. <paramref name="option"/> is an optional box (item 7a) between the words and the boards.</summary>
    public static StickerBorder Scroll(string title, string text, string yes, string? no, Action onYes, Action onNo, Element? option = null)
    {
        var body = new StackPanel { MaxWidth = 520 };
        body.Children.Add(new TextBlock { Text = title, FontSize = 24, FontWeight = FontWeight.Bold, Foreground = GlTheme.Brush(ParchmentInk), Margin = new Thickness(0, 0, 0, 8) });
        body.Children.Add(new TextBlock { Text = text, FontSize = 17, Foreground = GlTheme.Brush(ParchmentInk), TextWrapping = TextWrapping.Wrap });
        if (option is not null) body.Children.Add(option);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
        var ok = new ActionButton(yes, primary: true) { FontSize = 19, Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0), MinWidth = 120 };
        ok.Click += onYes;
        buttons.Children.Add(ok);
        if (no is not null)
        {
            var cancel = new ActionButton(no) { FontSize = 19, Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(18, 0, 0, 0), MinWidth = 120 };
            cancel.Click += onNo;
            buttons.Children.Add(cancel);
        }
        body.Children.Add(buttons);
        return new StickerBorder
        {
            Margin = new Thickness(10, 10, 14, 16), Padding = new Thickness(28, 20, 28, 22), CornerRadius = new CornerRadius(10),
            Background = Sheet, BorderBrush = GlTheme.Brush(ParchmentLine), BorderThickness = new Thickness(3), Child = body,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// <summary>The dim sheet over the page with the scroll in its middle. It takes every click (so the page below is dead while it is up) and the keys.</summary>
    private sealed class AskOverlay : Border
    {
        private readonly Panel over;
        private readonly Action<bool>? answered;
        private readonly bool oneButton;
        private Element? before;
        private bool focusTaken, done;

        public AskOverlay(Panel over, string title, string text, string yes, string? no, Action<bool>? answered, Element? option = null)
        {
            this.over = over;
            this.answered = answered;
            oneButton = no is null;
            Focusable = true;
            Background = new SolidColorBrush(Color.FromArgb(0x78, 0x08, 0x12, 0x14));
            Child = Scroll(title, text, yes, no, () => Finish(true), () => Finish(false), option);
        }

        public void Show()
        {
            if (over is Grid g)
            {
                Grid.SetRowSpan(this, Math.Max(1, g.RowDefinitions.Count));
                Grid.SetColumnSpan(this, Math.Max(1, g.ColumnDefinitions.Count));
            }
            over.Children.Add(this);
            if (over.OwnerHost is { } host)
            {
                OwnerHost = host;
                host.InvalidateLayout();
                focusTaken = true;
                before = host.FocusedElement;
                host.SetFocus(this);          // the scroll has the keys from the start; a page not yet laid out gets them at its first draw
            }
        }

        private void Finish(bool yes)
        {
            if (done) return;
            done = true;
            over.Children.Remove(this);
            var host = OwnerHost ?? over.OwnerHost;
            host?.InvalidateLayout();
            if (focusTaken) host?.SetFocus(before);
            answered?.Invoke(yes);
        }

        public override void OnRender(DrawingContext dc)
        {
            if (!focusTaken && OwnerHost is { } host)
            {
                focusTaken = true;
                before = host.FocusedElement;
                host.SetFocus(this);
            }
            base.OnRender(dc);
        }

        public override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { Finish(true); e.Handled = true; }
            else if (e.Key == Key.Escape) { Finish(oneButton); e.Handled = true; }
        }
    }

    /// <summary>A tick box with its words, in the ink of the parchment: a click (or Space) ticks and unticks it. The "Do not show this again" of <see cref="AskOption"/>.</summary>
    public sealed class OptionBox : Border
    {
        private static readonly Pen InkPen = new(GlTheme.Brush(ParchmentInk), 2.6, LineCap.Round, LineJoin.Round);
        private readonly Border square = new() { Width = 22, Height = 22, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(2), BorderBrush = GlTheme.Brush(ParchmentInk), Background = GlTheme.Brush("#fff6dc"), VerticalAlignment = VerticalAlignment.Center };
        private readonly TickMark mark = new() { Visibility = Visibility.Collapsed };
        private bool on;

        /// <param name="label">The words next to the box.</param>
        /// <param name="labelColour">The colour of the words (U38: the gear pages put the box on the felt, so their words are paper); null = the ink of the parchment.</param>
        public OptionBox(string label, string? labelColour = null)
        {
            Focusable = true;
            Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));       // the words are part of the box: a click on them ticks it
            Margin = new Thickness(0, 14, 0, 0);
            HorizontalAlignment = HorizontalAlignment.Center;
            square.Child = mark;
            Element ticked = NewLook.On ? new TickSquare(this) : square;
            var words = new TextBlock { Text = label, FontSize = 16, Foreground = GlTheme.Brush(labelColour ?? ParchmentInk), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { ticked, words } };
        }

        /// <summary>The box is ticked.</summary>
        public bool IsOn
        {
            get => on;
            set
            {
                bool was = on;
                on = value;
                mark.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                OwnerHost?.InvalidateLayout();
                if (was != on) Changed?.Invoke(on);
            }
        }

        /// <summary>The box was ticked or unticked (by a click, Space or a test): its new state. Not raised when it is set to what it already was.</summary>
        public event Action<bool>? Changed;

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button != MouseButton.Left) return;
            IsOn = !IsOn;
            e.Handled = true;
        }

        public override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key != Key.Space) return;
            IsOn = !IsOn;
            e.Handled = true;
        }

        /// <summary>The box in the new look (<see cref="PackLook.Tick"/>).</summary>
        private sealed class TickSquare : Element
        {
            private readonly OptionBox box;

            public TickSquare(OptionBox box) => (this.box, Width, Height, VerticalAlignment, IsHitTestVisible) = (box, 26, 26, VerticalAlignment.Center, false);

            public override void OnRender(DrawingContext dc) => PackLook.Tick(new LookBoard(dc, RenderBounds), RenderBounds.Width, box.IsOn);
        }

        /// <summary>The tick, in the ink.</summary>
        private sealed class TickMark : Element
        {
            private static readonly Geometry Shape = Geometry.Parse("M3 11 L8 16 L18 4");

            public TickMark() { Width = 22; Height = 22; IsHitTestVisible = false; }

            public override void OnRender(DrawingContext dc)
            {
                dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));
                dc.DrawGeometry(null, InkPen, Shape);
                dc.Pop();
            }
        }
    }

    // ---------------------------------------------------------------- the felt

    private sealed class FeltBrush : PaintBrush
    {
        private const double Size = 420;
        private static readonly Pen DoodlePen = new(GlTheme.Blend("#5f9a98", Palette.Felt, 0.32), 2.2, LineCap.Round, LineJoin.Round);
        private static readonly Brush Faint = GlTheme.Blend("#5f9a98", Palette.Felt, 0.32);

        // A star, a swirl, a moon, crosses and dots, spread so the tile does not show its edges (the paths of the WPF felt).
        private static readonly (Geometry Shape, bool Fill)[] Doodles =
        {
            (Geometry.Parse("M60 40 L66 54 L81 55 L69 64 L73 79 L60 71 L47 79 L51 64 L39 55 L54 54 Z"), false),
            (Geometry.Parse("M300 90 Q312 78 324 90 Q334 104 318 112 Q302 116 300 100 Q302 92 312 94"), false),
            (Geometry.Parse("M170 300 Q150 286 160 264 Q166 288 190 292 Q182 304 170 300 Z"), false),
            (Geometry.Parse("M240 210 L252 210 M246 204 L246 216"), false),
            (Geometry.Parse("M370 330 L382 330 M376 324 L376 336"), false),
            (Geometry.Parse("M110 190 L118 198 M118 190 L110 198"), false),
            (Geometry.Parse("M30 330 Q45 318 60 330 Q75 342 90 330"), false),
            (Geometry.Parse("M330 250 L336 238 L342 250 Z"), false),
            (Geometry.Parse("M215 60 m-4 0 a4 4 0 1 0 8 0 a4 4 0 1 0 -8 0"), true),
            (Geometry.Parse("M395 160 m-3 0 a3 3 0 1 0 6 0 a3 3 0 1 0 -6 0"), true),
            (Geometry.Parse("M95 260 m-3 0 a3 3 0 1 0 6 0 a3 3 0 1 0 -6 0"), true),
            (Geometry.Parse("M260 380 m-4 0 a4 4 0 1 0 8 0 a4 4 0 1 0 -8 0"), true),
        };

        public override void Paint(DrawingContext dc, Rect area)
        {
            if (!NewLook.On) dc.DrawRectangle(GlTheme.Felt, null, area);
            if (area.IsEmpty) return;
            dc.PushClip(area);
            if (NewLook.On)
            {
                PageLook.DeskOf(new LookBoard(dc, area), area.Width, area.Height);
                dc.Pop();
                return;
            }
            // The tile starts at the top left of the painted area and repeats; the doodle paths are kept objects, so each is cut out once however many tiles.
            for (double y = 0; y < area.Height; y += Size)
                for (double x = 0; x < area.Width; x += Size)
                {
                    dc.PushTransform(Matrix2D.Translate((float)(area.X + x), (float)(area.Y + y)));
                    foreach (var (shape, fill) in Doodles)
                        if (fill) dc.DrawGeometry(Faint, null, shape);
                        else dc.DrawGeometry(null, DoodlePen, shape);
                    dc.Pop();
                }
            dc.Pop();
        }
    }
}

/// <summary>
/// A border drawn as a doodle sticker: round its own line (the rim) a pen line, a cream edge outside that, and a hard shadow down and to the right. Nothing of that
/// takes room: it is drawn round the border, so keep a little margin free. The Gl2D twin of the WPF <c>StickerBorder</c>.
/// </summary>
public class StickerBorder : Border
{
    private static readonly Pen EdgePen = new(GlTheme.Brush(Sketch.Edge), 2.4);
    private static readonly Pen InkPen = new(GlTheme.Brush(Sketch.Pen), 2.2);
    private static readonly Pen InnerPen = new(GlTheme.Brush("#2a0a0a"), 1.2);
    private static readonly Brush Shadow = new SolidColorBrush(Color.FromArgb(0x78, 0x08, 0x12, 0x14));

    /// <summary>False for a plain border, as before.</summary>
    public bool Sticker { get; set; } = true;

    /// <summary>A thin dark line just inside the rim, as on the menu buttons of the picture.</summary>
    public bool InnerLine { get; set; }

    protected override bool Lifted => Sticker;

    /// <summary>New look: it is a tab of a page, in this colour.</summary>
    internal string? TabColour { get; set; }

    /// <summary>The board of a button in the new look.</summary>
    private bool DrawButton(DrawingContext dc)
    {
        bool bright = ReferenceEquals(Background, Sketch.Wood) || ReferenceEquals(Background, Sketch.WoodOver), over = ReferenceEquals(Background, Sketch.WoodOver) || ReferenceEquals(Background, Sketch.WoodDimOver);
        if (!bright && !over && !ReferenceEquals(Background, Sketch.WoodDim)) return false;
        bool chosen = this is PickButton { On: true };
        if (TabColour is { } tab)
        {
            DuelLook.Tab(new LookBoard(dc, RenderBounds), RenderBounds.Width, RenderBounds.Height, tab, chosen, over);
            return true;
        }
        DuelLook.Button(new LookBoard(dc, RenderBounds), "", RenderBounds.Width + 6, RenderBounds.Height + 6, PageLook.Button(bright, chosen), true, over || chosen, false, 0, -3, -3);
        return true;
    }

    public override void OnRender(DrawingContext dc)
    {
        var b = RenderBounds;
        if (NewLook.On)
        {
            if (!DrawButton(dc)) base.OnRender(dc);
            return;
        }
        if (Sticker && b.Width > 4 && b.Height > 4)
        {
            double r = CornerRadius.TopLeft;
            var ink = new Rect(b.X - 1.1, b.Y - 1.1, b.Width + 2.2, b.Height + 2.2);
            var edge = new Rect(b.X - 3.4, b.Y - 3.4, b.Width + 6.8, b.Height + 6.8);
            var shadow = new Rect(edge.X + 2.6, edge.Y + 3.4, edge.Width, edge.Height);
            dc.DrawRoundedRectangle(Shadow, null, shadow, r + 3.4, r + 3.4);
            dc.DrawRoundedRectangle(null, EdgePen, edge, r + 3.4, r + 3.4);
            dc.DrawRoundedRectangle(null, InkPen, ink, r + 1.1, r + 1.1);
        }
        base.OnRender(dc);
        if (InnerLine && b.Width > 8 && b.Height > 8)
        {
            double t = BorderThickness.Left, r = Math.Max(0, CornerRadius.TopLeft - t);
            dc.DrawRoundedRectangle(null, InnerPen, new Rect(b.X + t + 0.6, b.Y + t + 0.6, b.Width - 2 * t - 1.2, b.Height - 2 * t - 1.2), r, r);
        }
    }
}

/// <summary>
/// Text with a hard, unblurred shadow behind it (the WPF <c>DropShadowEffect</c> with a blur of 0): the heading of a page, the words on a board. The shadow lies
/// <c>depth</c> pixels off in the direction given in degrees as WPF does (0 to the right, 90 up, counter-clockwise). It takes no room of its own.
/// </summary>
public sealed class ShadowedText : Element
{
    private readonly TextBlock shadow = new(), face = new();
    private readonly double dx, dy;

    public ShadowedText(string text, double fontSize, bool bold, Brush foreground, Brush shadowBrush, double depth, double directionDegrees)
    {
        double a = directionDegrees * Math.PI / 180;
        dx = depth * Math.Cos(a);
        dy = -depth * Math.Sin(a);
        foreach (var t in new[] { shadow, face })
        {
            t.Text = text;
            t.FontSize = fontSize;
            t.FontWeight = bold ? FontWeight.Bold : FontWeight.Normal;
        }
        shadow.Foreground = shadowBrush;
        face.Foreground = foreground;
        AddChild(shadow);
        AddChild(face);
    }

    public string Text
    {
        get => face.Text;
        set { face.Text = value; shadow.Text = value; }
    }

    public TextWrapping TextWrapping
    {
        get => face.TextWrapping;
        set { face.TextWrapping = value; shadow.TextWrapping = value; }
    }

    protected override Size MeasureOverride(Size available)
    {
        shadow.Measure(available);
        face.Measure(available);
        return face.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var b = RenderBounds;
        shadow.Visibility = NewLook.On ? Visibility.Collapsed : Visibility.Visible;      // cut letters have an edge of their own
        shadow.Arrange(new Rect(b.X + dx, b.Y + dy, finalSize.Width, finalSize.Height));
        face.Arrange(new Rect(b.X, b.Y, finalSize.Width, finalSize.Height));
        return finalSize;
    }
}
