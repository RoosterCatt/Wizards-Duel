using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>The little pictures in the text of the cards.</summary>
public class SignTests
{
    /// <summary>How far a sign may reach from its middle: the new ones have a wider edge.</summary>
    private static double Most => ArcanaDuel.Art.NewLook.On ? 27 : 24.5;

    /// <summary>What is seen of a drawing, round the point 0 0. A picture of the new look has an empty rim, which is no part of the sign.</summary>
    private static Rect Seen(System.Windows.Media.Drawing drawing)
    {
        if (!ArcanaDuel.Art.NewLook.On) return drawing.Bounds;
        const int side = 100, k = 4;
        var visual = new System.Windows.Media.DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new System.Windows.Media.MatrixTransform(k, 0, 0, k, side * k / 2, side * k / 2));
            dc.DrawDrawing(drawing);
        }
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(side * k, side * k, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        picture.Render(visual);
        var pixels = new byte[side * k * side * k * 4];
        picture.CopyPixels(pixels, side * k * 4, 0);
        var seen = Rect.Empty;
        for (int y = 0; y < side * k; y++)
            for (int x = 0; x < side * k; x++)
                if (pixels[(y * side * k + x) * 4 + 3] > 100) seen.Union(new Rect((double)x / k - side / 2, (double)y / k - side / 2, 1.0 / k, 1.0 / k));
        return seen;
    }

    [Fact]
    public void Every_sign_and_every_school_is_drawn_in_its_place()
    {
        Sta.Run(() =>
        {
            foreach (string sign in CardSigns.Legend.Select(l => l.Sign).Concat(SampleContent.StarterPack.Schools.Select(s => s.Id)))
                foreach (bool dim in new[] { false, true })
                {
                    var b = Seen(Doodles.Sign(sign, dim));
                    Assert.True(b.Width > 20 && b.Height > 20, $"{sign}: {b}");
                    Assert.True(b.Left >= -Most && b.Right <= Most && b.Top >= -Math.Max(Most, 25.5) && b.Bottom <= Most, $"{sign}: {b}");
                }
            Assert.Throws<FormatException>(() => Doodles.Sign("hat", false));
        });
    }

    [Fact]
    public void A_word_is_cut_into_letters_and_signs()
    {
        Assert.Equal(new[] { "(3", "{round}", ")" }, SignText.Parts("(3{round})"));
        Assert.Equal(new[] { "540", " ", "{fire}", "{damage}" }, SignText.Parts("540 {fire}{damage}"));
        Assert.Equal(new[] { "Clear" }, SignText.Parts("Clear"));
    }

    [Fact]
    public void The_short_text_of_every_card_stays_inside_and_readable_and_the_plain_words_are_in_the_tooltip()
    {
        Sta.Run(() =>
        {
            int large = 0, small = 0;
            var smallItems = new List<string>();
            foreach (var spell in SampleContent.StarterPack.Spells)
            {
                var card = new CardControl();
                card.Update(DisplayModels.Face(new CardView(1, spell, false, true), 50), false);
                card.Measure(new Size(CardControl.CardWidth, CardControl.CardHeight));
                card.Arrange(new Rect(0, 0, CardControl.CardWidth, CardControl.CardHeight));
                card.UpdateLayout();
                Assert.Equal(CardSigns.Lines(spell).Count + (spell.MaxCopies is null ? 0 : 1), card.Lines.Count());
                foreach (var line in card.Lines)
                {
                    Assert.True(line.ActualWidth > 140, $"{spell.Name}: {line.ActualWidth}");
                    Assert.True(line.WidestLine(line.ActualWidth) <= line.ActualWidth + 0.5, $"{spell.Name}: {line.Text} is {line.WidestLine(line.ActualWidth)} of {line.ActualWidth}");
                    Assert.True(line.FontSize >= 12, $"{spell.Name}: {line.FontSize}");
                }
                if (card.Lines.First().FontSize >= 16) large++;
                if (card.Lines.First().FontSize < 13 && spell.ItemOnly) smallItems.Add(spell.Id);
                else if (card.Lines.First().FontSize < 13) small++;
                foreach (string words in CardText.LineTexts(spell)) Assert.Contains(words, (string)card.ToolTip);
            }
            Assert.True(large > SampleContent.StarterPack.Spells.Count * 0.75, $"only {large} with large letters");
            Assert.True(smallItems.Count <= (ArcanaDuel.Art.NewLook.On ? 6 : 2), string.Join(", ", smallItems));        // item cards: Barbarian Between Meals and Group Hug
            Assert.True(small <= (ArcanaDuel.Art.NewLook.On ? 16 : 14), $"{small} with small letters");        // a few with two things for one to four enemies
        });
    }

    [Fact]
    public void A_page_says_what_every_sign_means()
    {
        Sta.Run(() =>
        {
            foreach (var (w, h) in new[] { (1280, 720), (2560, 1040) })
            {
                var page = new CardPage(SampleContent.StarterPack.Spells, 50);
                Sta.Layout(page, w, h);
                page.ShowSigns();
                page.UpdateLayout();
                var said = Sta.Words(page).ToHashSet();
                Assert.All(CardSigns.Legend, l => Assert.Contains(l.Meaning, said));
                if (ArcanaDuel.Art.NewLook.On) { Sta.EverythingHasItsRoom(page, w, h, "the signs", (FrameworkElement)page.Children[^1]); continue; }
                var panel = Sta.Descendants(page).OfType<SignList>().Single();
                Assert.True(panel.ActualHeight <= h - 20 && panel.ActualWidth <= w - 20, $"{panel.ActualWidth}x{panel.ActualHeight} at {w}x{h}");
            }
        });
    }
}
