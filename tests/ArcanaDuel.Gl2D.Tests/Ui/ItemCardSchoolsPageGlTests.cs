using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>C7: the Schools page says how often a school's own hits land (the accuracy most of its damage cards have). An item-only card (granted by gear alone) is no card of the school's.</summary>
public class ItemCardSchoolsPageGlTests
{
    private static ContentPack Pack(bool itemOnly)
    {
        Spell Hit(string id, double accuracy, bool item) => new(id, id, "fire", 1, accuracy, new DamageEffect(10)) { ItemOnly = item, LooksLike = item ? "fire.a" : null };
        // 3 cards at 75 in 100, and 4 clones of them at 50 in 100 (an item card keeps its own numbers: its accuracy can differ).
        var spells = new[] { Hit("fire.a", 0.75, false), Hit("fire.b", 0.75, false), Hit("fire.c", 0.75, false),
            Hit("item.fire.w", 0.5, itemOnly), Hit("item.fire.x", 0.5, itemOnly), Hit("item.fire.y", 0.5, itemOnly), Hit("item.fire.z", 0.5, itemOnly) };
        return new ContentPack("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), spells);
    }

    [Fact]
    public void The_accuracy_of_a_school_is_of_its_own_cards_and_not_of_the_item_cards()
    {
        Assert.Equal(0.75, SchoolsPage.Accuracy(Pack(itemOnly: true), "fire"));
        Assert.Equal(0.5, SchoolsPage.Accuracy(Pack(itemOnly: false), "fire"));          // CONTROL: the same cards without the flag are the most of them
    }
}
