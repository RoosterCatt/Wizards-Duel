using System.Windows;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>C6: the 17 enemies of Arc 1 are complete: a drawing, a deck and a XP each, with the kinds in order. (The numbers themselves are pinned in
/// ArcanaDuel.Play.Tests RunEnemiesTests; the doodles are placeholders until the drawing lane.)</summary>
public class Arc1CharactersTests
{
    private static readonly string[] Slugs =
    {
        "wandering-dust-bunny", "candlewick-scout", "one-eyed-hall-monitor", "gravel-sphinx-intern", "thundercloud-doorman", "sleepy-pickpocket", "flaming-courier",
        "pebble-pirate", "tin-foil-knight", "honking-bugle", "tea-kettle-tyrant", "rented-spook", "the-late-missus-drudge", "lord-deadly-berry", "dr-von-sparkenstein",
        "scales-of-justice-sphinx", "grimble-drudge",
    };

    [Fact]
    public void Arc1_Characters_Complete() => Sta.Run(() =>
    {
        var pack = SampleContent.StarterPack;
        Assert.Equal(17, Slugs.Length);
        foreach (string slug in Slugs)
        {
            var def = pack.CharacterById($"rogue.{slug}");
            Assert.Equal(1, def.Roguelike!.Arc);
            // A deck of its own, an XP, and a drawing that has strokes and fits the frame (both colours).
            Assert.Equal($"deck.rogue.{slug}", def.Build.Deck?.Id);
            Assert.True(def.Roguelike.Xp > 0, slug);
            Assert.True(Doodles.Has($"rogue.{slug}"), $"rogue.{slug} has no drawing in doodles.txt");
            foreach (bool dim in new[] { false, true })
            {
                Rect b = Doodles.For($"rogue.{slug}", "#c8442a", dim).Bounds;
                Assert.False(b.IsEmpty, slug);
                Assert.True(b.Left >= -0.01 && b.Top >= -0.01 && b.Right <= Doodles.FrameWidth + 0.01 && b.Bottom <= Doodles.FrameHeight + 0.01, $"{slug}: {b}");
            }
        }
        // The kinds in order, as the XP is: the boss pays more than every miniboss, a miniboss more than every elite of its own band's level or lower.
        long Top(RoguelikeKind k) => pack.Characters.Where(c => c.Roguelike?.Kind == k).Max(c => c.Roguelike!.Xp);
        Assert.True(Top(RoguelikeKind.Regular) < Top(RoguelikeKind.Elite) && Top(RoguelikeKind.Elite) < Top(RoguelikeKind.Miniboss) && Top(RoguelikeKind.Miniboss) < Top(RoguelikeKind.Boss));
        // CONTROL: the check is real: a drawing that is not in the file is found missing, and the 17 are exactly the enemies of arc 1 in the card file (arcs 2 to 5: task 5.2).
        Assert.False(Doodles.Has("rogue.nobody-at-all"));
        Assert.Equal(Slugs.Select(s => $"rogue.{s}").OrderBy(x => x), pack.Characters.Where(c => c.Roguelike is { Arc: 1 }).Select(c => c.Id).OrderBy(x => x));
    });
}
