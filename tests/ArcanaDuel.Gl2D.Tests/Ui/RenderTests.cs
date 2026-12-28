using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Render.Draw2D;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// A real off-screen render of a small tree through GL + <see cref="Draw2DSurface"/>: a parchment <see cref="Border"/> holding a
/// <see cref="TextBlock"/> and a <see cref="Button"/>. Asserts the parchment colour shows in an empty interior pixel and the button's
/// red shows where the button sits.
/// </summary>
public class RenderTests
{
    private const int W = 300, H = 200;
    private readonly ITestOutputHelper output;
    public RenderTests(ITestOutputHelper output) => this.output = output;

    // Button geometry (Canvas coordinates): left 40, top 120, 120 x 44 -> centre (100, 142).
    private const int BtnLeft = 40, BtnTop = 120, BtnW = 120, BtnH = 44;

    private static UiHost BuildHost()
    {
        var canvas = new Canvas();

        var title = new TextBlock { Text = "Wizards Duel", FontSize = 24, Foreground = SolidColorBrush.Hex("#3a2410") };
        Canvas.SetLeft(title, 20); Canvas.SetTop(title, 20);
        canvas.Children.Add(title);

        var button = new Button("Play")
        {
            Width = BtnW, Height = BtnH,
            Background = SolidColorBrush.Hex("#7d1a2c"),  // the game's deep-red board
        };
        Canvas.SetLeft(button, BtnLeft); Canvas.SetTop(button, BtnTop);
        canvas.Children.Add(button);

        var root = new Border { Background = SolidColorBrush.Hex("#ead8a6"), Child = canvas };
        return new UiHost(UiFonts.Lato()) { Root = root };
    }

    private static (int R, int G, int B) Pixel(byte[] img, int x, int y)
    {
        int i = (y * W + x) * 4;
        return (img[i], img[i + 1], img[i + 2]);
    }

    [Fact]
    public void Tree_renders_parchment_background_and_a_red_button()
    {
        using var look = Seen.OldLook();          // the plain colours of the toolkit; the new look lays paper there
        var host = BuildHost();
        byte[] img = Draw2DSurface.RenderRgba(W, H, c =>
        {
            host.Layout(W, H);
            host.Render(c);
        });

        var parchment = Pixel(img, 10, 10);           // interior, above/left of the text -> parchment
        output.WriteLine($"parchment @10,10 = {parchment}");
        Assert.InRange(parchment.R, 228, 240);         // #ead8a6 = (234, 216, 166)
        Assert.InRange(parchment.G, 210, 222);
        Assert.InRange(parchment.B, 160, 172);

        var button = Pixel(img, BtnLeft + BtnW / 2, BtnTop + BtnH / 2); // button centre
        output.WriteLine($"button @{BtnLeft + BtnW / 2},{BtnTop + BtnH / 2} = {button}");
        Assert.InRange(button.R, 105, 145);            // #7d1a2c = (125, 26, 44)
        Assert.InRange(button.G, 10, 55);
        Assert.InRange(button.B, 25, 65);
    }
}
