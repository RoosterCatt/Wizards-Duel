using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>The signs round the wizards never stand still, so their numbers are pictures that are moved: cut out anew in every frame they cost a big duel its 60 frames a second.</summary>
public class MovingWordsTests : IDisposable
{
    public MovingWordsTests() => (NewLook.On, NewLook.Wait) = (false, false);
    public void Dispose() => Sta.AsStarted();

    private static IEnumerable<Drawing> All(Drawing? d) => d switch { null => [], DrawingGroup g => g.Children.SelectMany(All), _ => [d] };

    [Fact]
    public void The_number_on_a_sign_is_a_picture() => Sta.Run(() =>
    {
        (NewLook.On, NewLook.Wait) = (true, true);
        var signs = new WizardSigns();
        var effects = Enumerable.Range(0, 6).Select(i => new CombatantEffect(CombatantEffectKind.Blade, .3 + i * .05, ["fire"], 0, 1) { SpellId = "x" + i }).ToArray();
        signs.Set(ArenaSigns.Of(new WizardView(new Seat(0, 0), "A", "fire", 50, 100, 100, 1, 0, effects, false, true)), atOnce: true);
        foreach (var layer in new[] { signs.Back, signs.Front }) Sta.Layout(layer, 100, 160);
        var drawn = new[] { signs.Back, signs.Front }.SelectMany(l => All(VisualTreeHelper.GetDrawing(l))).ToList();
        Assert.Equal(12, drawn.OfType<ImageDrawing>().Count());      // the sign and its number
        Assert.DoesNotContain(drawn, d => d is GeometryDrawing { Pen: not null });
    });

    [Theory]
    [InlineData(14), InlineData(21), InlineData(33)]
    public void It_looks_like_the_number_that_is_cut_out(double size) => Sta.Run(() =>
    {
        byte[] Draw(bool moves)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.SeaGreen, null, new Rect(0, 0, 120, 60));
                new LookBoard(dc, null) { Moves = moves }.Words("35%", 60, 12, size, Inked.Gold);
            }
            var picture = new RenderTargetBitmap(120, 60, 96, 96, PixelFormats.Pbgra32);
            picture.Render(visual);
            var px = new byte[120 * 60 * 4];
            picture.CopyPixels(px, 480, 0);
            return px;
        }
        var (cut, moved) = (Draw(false), Draw(true));
        double apart = cut.Zip(moved, (a, b) => Math.Abs(a - b)).Average();
        Assert.True(cut.Zip(Draw(false), (a, b) => a == b).All(x => x));
        Assert.InRange(apart, 0.0001, 3);       // the edges are a little softer, everything is where it was
    });
}
