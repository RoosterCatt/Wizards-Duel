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
    [Fact]
    public void Every_sign_and_every_school_is_drawn_in_its_place()
    {
        Sta.Run(() =>
        {
            foreach (string sign in CardSigns.Legend.Select(l => l.Sign).Concat(SampleContent.StarterPack.Schools.Select(s => s.Id)))
                foreach (bool dim in new[] { false, true })
                {
                    var b = Doodles.Sign(sign, dim).Bounds;
                    Assert.True(b.Width > 20 && b.Height > 20, $"{sign}: {b}");
                    Assert.True(b.Left >= -24.5 && b.Right <= 24.5 && b.Top >= -25.5 && b.Bottom <= 24.5, $"{sign}: {b}");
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
            Assert.True(smallItems.Count <= 2, string.Join(", ", smallItems));        // item cards: Barbarian Between Meals and Group Hug
            Assert.True(small <= 14, $"{small} with small letters");        // a few with two things for one to four enemies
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
                var said = Sta.Descendants(page).OfType<TextBlock>().Select(t => t.Text).ToHashSet();
                Assert.All(CardSigns.Legend, l => Assert.Contains(l.Meaning, said));
                var panel = Sta.Descendants(page).OfType<SignList>().Single();
                Assert.True(panel.ActualHeight <= h - 20 && panel.ActualWidth <= w - 20, $"{panel.ActualWidth}x{panel.ActualHeight} at {w}x{h}");
            }
        });
    }
}
