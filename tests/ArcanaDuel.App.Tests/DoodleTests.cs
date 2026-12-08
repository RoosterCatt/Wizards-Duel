using System.Windows;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.App.Tests;

public class DoodleTests
{
    /// <summary>A card without a picture would quietly get a plain star, and a spelling mistake in the drawings would only
    /// show once that card is dealt. So every card is drawn here, in both colours, and must stay inside its frame.</summary>
    [Fact]
    public void Every_card_has_its_own_picture_that_fits_the_frame()
    {
        Sta.Run(() =>
        {
            var pack = SampleContent.StarterPack;
            Assert.NotEmpty(pack.Spells);
            // The cards that other cards turn into are in nobody's card list, but they stand in a hand all the same.
            var changed = pack.Spells.SelectMany(s => s.Effects).OfType<EnchantEffect>().Where(e => e.Into is not null).Select(e => e.Into!.Id).ToArray();
            Assert.Equal(7, changed.Length);
            foreach (string id in pack.Spells.Select(s => s.Family).Distinct().Concat(changed))
            {
                Assert.True(Doodles.Has(id), $"{id} has no picture in doodles.txt");
                foreach (bool dim in new[] { false, true })
                {
                    Rect b = Doodles.For(id, "#c8442a", dim).Bounds;
                    Assert.True(b.Left >= -0.01 && b.Top >= -0.01 && b.Right <= Doodles.FrameWidth + 0.01 && b.Bottom <= Doodles.FrameHeight + 0.01, $"{id}: {b}");
                }
            }
        });
    }

    /// <summary>The spells only bosses have (0.8.3) are in no card list either, but a boss casts them in front of everybody.</summary>
    [Fact]
    public void Every_spell_of_the_bosses_has_its_own_picture_that_fits_the_frame() => Sta.Run(() =>
    {
        var pack = SampleContent.StarterPack;
        Assert.Equal(11 + 23, pack.BossSpells.Count);          // 11 in their decks, 23 only their cheats cast
        foreach (var spell in pack.BossSpells)
        {
            Assert.True(Doodles.Has(spell.Id), $"{spell.Id} has no picture in doodles.txt");
            foreach (bool dim in new[] { false, true })
            {
                Rect b = Doodles.For(spell.Id, "#c8442a", dim).Bounds;
                Assert.False(b.IsEmpty);
                Assert.True(b.Left >= -0.01 && b.Top >= -0.01 && b.Right <= Doodles.FrameWidth + 0.01 && b.Bottom <= Doodles.FrameHeight + 0.01, $"{spell.Id}: {b}");
            }
        }
    });

    /// <summary>A boss stands in the ring as its own figure (0.8.3, boss-4v8.md B2), drawn full size like the shape of a polymorph.</summary>
    [Fact]
    public void Every_boss_has_its_own_figure_that_fits_the_frame() => Sta.Run(() =>
    {
        Assert.Equal(8, ArcanaDuel.Play.BossFights.Schools.Count);
        foreach (string school in ArcanaDuel.Play.BossFights.Schools)
        {
            string id = $"boss.{school}";
            Assert.True(Doodles.Has(id), $"{id} has no figure in doodles.txt");
            Rect b = Doodles.For(id, "#c8442a").Bounds;
            Assert.True(b.Height > 60, $"{id} is too small: {b}");
            Assert.True(b.Left >= -0.01 && b.Top >= -0.01 && b.Right <= Doodles.FrameWidth + 0.01 && b.Bottom <= Doodles.FrameHeight + 0.01, $"{id}: {b}");
        }
    });

    [Fact]
    public void A_card_without_a_picture_gets_the_star_and_does_not_crash() =>
        Sta.Run(() =>
        {
            Assert.False(Doodles.Has("no.such-card"));
            Assert.False(Doodles.For("no.such-card", "#c8442a").Bounds.IsEmpty);
        });
}
