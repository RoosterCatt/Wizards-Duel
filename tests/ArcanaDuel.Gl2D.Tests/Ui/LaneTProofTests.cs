using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;
using GradientStop = ArcanaDuel.Gl2D.Ui.GradientStop;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The proof picture of Phase C Lane T: every polished toolkit part and page-chrome part in one off-screen render (written when WD_LANET_PNG names a file).</summary>
public class LaneTProofTests
{
    private const int W = 1000, H = 470;
    private readonly ITestOutputHelper output;
    public LaneTProofTests(ITestOutputHelper output) => this.output = output;

    private static readonly UiFonts Fonts = UiFonts.Lato();

    private static TextBlock Caption(string text, double x, double y, Canvas on)
    {
        var t = new TextBlock { Text = text, FontSize = 14, Foreground = GlTheme.Brush("#fbeed2"), TextWrapping = TextWrapping.Wrap, Width = 290 };
        Canvas.SetLeft(t, x); Canvas.SetTop(t, y);
        on.Children.Add(t);
        return t;
    }

    private static T At<T>(Canvas on, T e, double x, double y) where T : Element
    {
        Canvas.SetLeft(e, x); Canvas.SetTop(e, y);
        on.Children.Add(e);
        return e;
    }

    private static LinearGradientBrush Fire(bool across)
    {
        var b = new LinearGradientBrush(new Point(0, 0), across ? new Point(1, 0) : new Point(0, 1));
        b.GradientStops.Add(new GradientStop(Color.Parse("#ffe27a"), 0));
        b.GradientStops.Add(new GradientStop(Color.Parse("#e0432d"), 0.55));
        b.GradientStops.Add(new GradientStop(Color.Parse("#4b2bd1"), 1));
        return b;
    }

    [Fact]
    public void Writes_the_lane_t_proof_picture_when_asked()
    {
        string? path = Environment.GetEnvironmentVariable("WD_LANET_PNG");
        if (string.IsNullOrEmpty(path)) return;

        // ---- the page on the left: felt, with the polished parts
        var left = new Canvas { Background = Sketch.Felt };

        // 1. StickerBorder
        At(left, new StickerBorder
        {
            Width = 270, Height = 70, CornerRadius = new CornerRadius(10), Background = Sketch.Sheet, BorderBrush = GlTheme.Brush(Sketch.ParchmentLine), BorderThickness = new Thickness(3),
            Padding = new Thickness(14, 10, 14, 8),
            Child = new TextBlock { Text = "A sticker board: pen line, cream edge, hard shadow", FontSize = 17, TextWrapping = TextWrapping.Wrap, Foreground = GlTheme.Brush(Sketch.ParchmentInk) },
        }, 30, 30);
        Caption("StickerBorder (Sheet brush inside, Felt brush behind)", 30, 112, left);

        // 2. TextBox with a caret and typed text
        var (field, input) = Sketch.Field("Your name", 270, 24);
        At(left, field, 340, 30);
        Caption("TextBox: caret, typed text, non-ASCII", 340, 112, left);

        // 3. DockPanel with only left/right children
        var dock = new DockPanel { LastChildFill = false };
        Border Block(double w, double h, string hex, Dock d) { var b = new Border { Width = w, Height = h, Background = SolidColorBrush.Hex(hex), CornerRadius = new CornerRadius(4) }; DockPanel.SetDock(b, d); return b; }
        dock.Children.Add(Block(70, 34, "#c0392b", Dock.Left));
        dock.Children.Add(Block(40, 52, "#2e86c1", Dock.Right));
        dock.Children.Add(Block(50, 66, "#27ae60", Dock.Left));
        var dockFrame = At(left, new Border { Child = dock, BorderBrush = GlTheme.Brush("#d9b558"), BorderThickness = new Thickness(2), Padding = new Thickness(4), Width = 270 }, 30, 160);
        Caption("DockPanel, left/right children only: as high as the tallest (66), not 0", 30, 250, left);

        // 4. gradient pens
        At(left, new Probe(270, 76, (dc, r) =>
        {
            dc.DrawLine(new Pen(Fire(true), 14, LineCap.Round), new Point(r.X + 14, r.Y + 14), new Point(r.X + 256, r.Y + 14));
            dc.DrawRectangle(null, new Pen(Fire(false), 7), new Rect(r.X + 10, r.Y + 36, 110, 34));
            dc.DrawGeometry(null, new Pen(Fire(true), 6, LineCap.Round, LineJoin.Round), new Geometry(PathGeometry.Parse($"M{r.X + 140} {r.Y + 66} L{r.X + 170} {r.Y + 40} L{r.X + 200} {r.Y + 66} L{r.X + 230} {r.Y + 40} L{r.X + 258} {r.Y + 64}")));
        }), 340, 160);
        Caption("Gradient pens: a line, a rectangle and a zigzag", 340, 250, left);

        // 5. rounded clip
        At(left, new Probe(270, 130, (dc, r) =>
        {
            var clip = new Rect(r.X + 4, r.Y + 4, 262, 122);
            dc.PushClip(clip, 40);
            dc.DrawRectangle(GlTheme.Brush("#7a1829"), null, clip);
            for (int i = -6; i < 12; i++)
                dc.DrawLine(new Pen(GlTheme.Brush("#d9b558"), 7), new Point(clip.X + i * 28, clip.Y - 10), new Point(clip.X + i * 28 + 150, clip.Y + 140));
            dc.DrawEllipse(Fire(false), new Pen(GlTheme.Brush("#fbeed2"), 3), new Point(clip.X + 131, clip.Y + 61), 150, 44);
            dc.Pop();
            dc.DrawRoundedRectangle(null, new Pen(GlTheme.Brush("#fbeed2"), 1.2), clip, 40, 40);
        }), 30, 292);
        Caption("Rounded clip (corner radius 40): stripes, a gradient ellipse and its pen are cut by the curve", 30, 428, left);

        // 6. a multi-line tooltip over this target
        var target = At(left, new Border
        {
            Width = 270, Height = 70, CornerRadius = new CornerRadius(8), Background = GlTheme.Brush("#2f6162"), BorderBrush = GlTheme.Brush("#3a6e6f"), BorderThickness = new Thickness(2),
            Child = new TextBlock { Text = "Hover here (mouse at rest)", FontSize = 18, Foreground = GlTheme.Brush("#fbeed2"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        }, 340, 300);
        target.ToolTip = "A tooltip of several lines.\nThe second line is under the first,\nand a very long line wraps at four hundred and twenty pixels like the WPF tip does, with the same parchment look.";
        Caption("Multi-line tooltip, shown after the mouse rests", 340, 380, left);

        // ---- the page on the right: a parchment dialog over a felt page (the dialog spans this page only)
        var right = new Grid { Background = Sketch.Felt };
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(630)));
        root.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        Grid.SetColumn(left, 0);
        Grid.SetColumn(right, 1);
        root.Children.Add(left);
        root.Children.Add(right);

        var host = new UiHost(Fonts) { Root = root };
        host.Layout(W, H);
        bool? answered = null;
        Sketch.Ask(right, "Leave the duel?", "If you leave now the duel counts as lost and the stars you won in it are gone.", "Leave", "Stay", a => answered = a);
        host.Layout(W, H);

        // type into the field (a click takes focus from the dialog), then rest the mouse on the target
        var p = new Point(input.RenderBounds.X + 40, input.RenderBounds.Y + 20);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: MouseButton.Left));
        foreach (char c in "Rowan Ñandú-Ödegård") host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: c));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, 420, 330));
        host.Tick(0.7);   // the mouse has rested; the caret has not yet blinked off (0.53 s)... it has: make sure it is on for the picture
        host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: '!'));       // typing shows the caret again
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Backspace));

        var img = Draw2DSurface.RenderRgba(W, H, c => host.Render(c));
        PngWriter.WriteFile(path, img, W, H);
        output.WriteLine($"wrote {path}; dialog answered={answered}; field text \"{input.Text}\"; caret visible={input.CaretVisible}; dock {dockFrame.RenderBounds}");

        Assert.Null(answered);                                       // nobody pressed a button
        Assert.True(input.CaretVisible);
        Assert.Equal("Rowan Ñandú-Ödegård", input.Text);
        Assert.True(dockFrame.RenderBounds.Height >= 66 + 8 + 4);    // 66 (tallest child) + padding 8 + border 4
    }
}
