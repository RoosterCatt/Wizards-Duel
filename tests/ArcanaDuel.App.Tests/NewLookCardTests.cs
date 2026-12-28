using System.Windows;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>The cards of the new look: every card fits its frame, and the spikes grow with the sun card.</summary>
public class NewLookCardTests : IDisposable
{
    public NewLookCardTests() => (NewLook.On, NewLook.Wait) = (false, false);
    public void Dispose() => Sta.AsStarted();

    private static CardControl Card(CardFace face)
    {
        var card = new CardControl();
        card.Update(face, false);
        card.Measure(new Size(CardControl.CardWidth, CardControl.CardHeight));
        card.Arrange(new Rect(0, 0, CardControl.CardWidth, CardControl.CardHeight));
        return card;
    }

    [Fact]
    public void No_words_of_any_card_leave_their_sheet() => Sta.Run(() =>
    {
        NewLook.On = true;
        var pack = SampleContent.StarterPack;
        var bad = new List<string>();
        foreach (var spell in pack.Spells.Concat(pack.BossSpells))
        {
            var card = Card(DisplayModels.Face(new CardView(1, spell, false, true), 170));
            if (card.NeededHeight() > CardControl.CardHeight + 0.5) bad.Add($"{spell.Id}: needs {card.NeededHeight():0.0}");
            foreach (var line in card.Lines)
                if (line.WidestLine(line.ActualWidth) > line.ActualWidth + 0.5) bad.Add($"{spell.Id}: {line.Text} is {line.WidestLine(line.ActualWidth):0.0} wide in {line.ActualWidth:0.0}");
        }
        Assert.True(bad.Count == 0, string.Join('\n', bad));
    });

    [Fact]
    public void Every_name_stands_inside_its_band() => Sta.Run(() =>
    {
        var board = new LookBoard(null!, null);
        var pack = SampleContent.StarterPack;
        double least = 99;
        foreach (string name in pack.Spells.Concat(pack.BossSpells).Select(s => s.FullName).Distinct())
        {
            var lines = CardLook.NameLines(board, name);
            Assert.InRange(lines.Count, 1, 2);
            Assert.Equal(name, string.Join(' ', lines.Select(l => l.Text)));
            foreach (var (text, y, size) in lines)
            {
                Assert.True(board.Wide(text, size) <= 160.5, $"{name}: {text} is {board.Wide(text, size):0.0} wide");
                Assert.InRange(y + size, 5, 23.5);
                least = Math.Min(least, size);
            }
        }
        Assert.True(least >= 8, $"the smallest name is {least:0.0} high");
    });

    [Fact]
    public void The_spikes_grow_with_the_sun_card_and_stop()
    {
        double was = 0;
        foreach (int damage in new[] { 100, 125, 175, 225, 235, 275, 300 })
        {
            Assert.True(SunEdge.Size(damage) > was, $"{damage}");
            was = SunEdge.Size(damage);
        }
        Assert.Equal(new[] { 1.0, 2, 3, 4, 5, 6 }, new[] { 100, 125, 175, 225, 275, 300 }.Select(SunEdge.Size));
        Assert.Equal(SunEdge.Size(300), SunEdge.Size(315));
        Assert.Equal(1, SunEdge.Size(1));
    }

    [Fact]
    public void Every_kind_of_card_has_a_sign() => Assert.All(Enum.GetValues<IconKind>(),
        kind => Assert.True(ArtBook.Game.Has("icon." + kind.ToString().ToLowerInvariant()), kind.ToString()));
}
