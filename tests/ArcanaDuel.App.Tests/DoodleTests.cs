using System.Windows;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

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
            foreach (string id in pack.Spells.Select(s => s.PictureKey).Distinct().Concat(changed))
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

    /// <summary>C7: an item-only card has no drawing of its own, it wears the picture of the card it looks like, and the face of a card says that picture.</summary>
    [Fact]
    public void An_item_only_card_wears_the_picture_of_the_card_it_looks_like() => Sta.Run(() =>
    {
        var pack = SampleContent.StarterPack;
        var items = pack.Spells.Where(s => s.ItemOnly).ToArray();
        Assert.Equal(117 + 399, items.Length);   // 78 of C7 + the 39 wand hits of E5d + those of levels 55 to 180
        // 54 new cards and the hits of shadow have a drawing of their own, every other item card wears one of a card there is.
        var own = items.Where(s => s.LooksLike is null).ToArray();
        Assert.Equal(54 + 1, own.Length);
        Assert.All(own, s => Assert.True(Doodles.Has(s.Id), $"{s.Id} has no drawing"));
        Assert.All(own, s => Assert.Equal(s.Id, DisplayModels.Face(new CardView(1, s, false, true), 50).SpellId));
        foreach (var s in items.Except(own))
        {
            Assert.False(Doodles.Has(s.Id), $"{s.Id} should have no drawing of its own");
            Assert.True(Doodles.Has(s.PictureKey), $"{s.Id} looks like {s.LooksLike}, which has no picture");
            Assert.Equal(s.LooksLike, DisplayModels.Face(new CardView(1, s, false, true), 50).SpellId);
        }
        // CONTROL: a card that looks like no other one is drawn by its own family, and a version by its card.
        var plain = pack.Spell("fire.spark");
        Assert.Equal(plain.Family, DisplayModels.Face(new CardView(1, plain, false, true), 50).SpellId);
    });

    /// <summary>The spells only bosses have (0.8.3) are in no card list either, but a boss casts them in front of everybody.</summary>
    [Fact]
    public void Every_spell_of_the_bosses_has_its_own_picture_that_fits_the_frame() => Sta.Run(() =>
    {
        var pack = SampleContent.StarterPack;
        Assert.Equal(11 + 23 + 32, pack.BossSpells.Count);     // 11 in their decks, 23 only their cheats cast; 32 of the four arc bosses of a run (task 5.4)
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
