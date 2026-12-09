using ArcanaDuel.Content;
using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

public class CardFilterTests
{
    private static readonly Spell[] Cards =
    {
        Make("s1", "Sunray", "sun", 1, 1.0, TargetMode.Self, new AuraEffect(0.1, 0, 4)),
        Make("x1", "Odd One", "dream", 0, 1.0, TargetMode.SelfOrAlly, new HealEffect(10)),
        Make("t1", "Starfall", "star", 2, 1.0, TargetMode.Self, new AuraEffect(0.2, 0, 4)),
        Make("b1", "Even Edge", "balance", 0, 1.0, TargetMode.SelfOrAlly, new BladeEffect(0.25)),
        Make("i1", "Frost Wall", "ice", 1, 1.0, TargetMode.AllAllies, new ShieldEffect(0.45)) with { PvPLevel = 30 },
        Make("f3", "Zeal Strike", "fire", 3, 0.75, TargetMode.SingleEnemy, new DamageEffect(295, 355)),
        Make("f2", "Arson", "fire", 3, 0.75, TargetMode.AllEnemies, new DotEffect(50, 3)) with { AllowedInPvP = false },
        Make("f1", "Kindled Snare", "fire", 0, 1.0, TargetMode.SingleEnemy, new TrapEffect(0.4, new[] { "fire" })),
        Make("f9", "Great Blaze", "fire", 9, 0.75, TargetMode.SingleEnemy, new DamageEffect(900)) with { MaxCopies = 1 },
        Make("f7", "Big Blaze", "fire", 7, 0.75, TargetMode.SingleEnemy, new DamageEffect(700)),
        Make("f6", "Blaze", "fire", 6, 0.75, TargetMode.SingleEnemy, new DamageEffect(600)),
        Make("l1", "Wyrm’s Breath", "life", 2, 0.9, TargetMode.SelfOrAlly, new HotEffect(100, 3)),
        Make("d1", "Dull Mist", "death", 0, 1.0, TargetMode.SingleEnemy, new WeaknessEffect(0.35)),
    };

    private static string[] Ids(CardQuery query) => new CardFilter(Cards).Apply(query).Select(s => s.Id).ToArray();

    private static CardQuery Words(string text) => new() { Text = text };

    [Fact]
    public void Order_is_school_then_pips_then_name_and_unknown_schools_come_last()
    {
        Assert.Equal(new[] { "f1", "f2", "f3", "f6", "f7", "f9", "i1", "l1", "d1", "b1", "t1", "s1", "x1" }, Ids(new CardQuery()));
        var filter = new CardFilter(Cards);
        Assert.Equal(new[] { "fire", "ice", "life", "death", "balance", "star", "sun", "dream" }, filter.Schools);
        Assert.Equal(13, filter.Total);
    }

    [Fact]
    public void Schools_can_be_combined_and_ignore_case()
    {
        Assert.Equal(new[] { "i1", "t1" }, Ids(new CardQuery { Schools = new[] { "STAR", "ice" } }));
        Assert.Empty(Ids(new CardQuery { Schools = new[] { "storm" } }));
    }

    [Theory]
    [InlineData(CardGroup.Attack, "f2 f3 f6 f7 f9")]
    [InlineData(CardGroup.Heal, "l1 x1")]
    [InlineData(CardGroup.BladeOrTrap, "f1 b1")]
    [InlineData(CardGroup.Shield, "i1")]
    [InlineData(CardGroup.Other, "d1 t1 s1")]
    public void Every_kind_finds_its_cards(CardGroup group, string ids) =>
        Assert.Equal(ids.Split(' '), Ids(new CardQuery { Groups = new[] { group } }));

    [Fact]
    public void Pips_match_exactly_and_the_last_choice_means_that_many_or_more()
    {
        Assert.Equal(new[] { "f6" }, Ids(new CardQuery { Pips = new[] { 6 } }));
        Assert.Equal(new[] { "f7", "f9" }, Ids(new CardQuery { Pips = new[] { CardFilter.ManyPips } }));
        Assert.Equal(new[] { "f1", "i1", "d1", "b1", "s1", "x1" }, Ids(new CardQuery { Pips = new[] { 0, 1 } }));
    }

    [Fact]
    public void PvP_only_drops_what_PvP_forbids_and_keeps_cards_with_a_level()
    {
        var ids = Ids(new CardQuery { PvPOnly = true });
        Assert.DoesNotContain("f2", ids);
        Assert.Contains("i1", ids);
        Assert.Equal(12, ids.Length);
    }

    [Theory]
    [InlineData("  ", 13)]
    [InlineData("BLAZE", 3)]          // the name, any case
    [InlineData("blaze big", 1)]      // every word, any order
    [InlineData("blaze frost", 0)]
    [InlineData("one per deck", 1)]   // the copy limit
    [InlineData("whole team", 1)]     // the kind line
    [InlineData("-45%", 1)]           // a keyboard minus finds the printed one
    [InlineData("295-355", 1)]        // and the range dash
    [InlineData("wyrm's", 1)]         // and a curly apostrophe
    [InlineData("dream", 1)]          // the school
    public void Text_looks_in_the_name_and_the_words_on_the_card(string text, int found) =>
        Assert.Equal(found, Ids(Words(text)).Length);

    [Fact]
    public void All_parts_of_a_query_must_hold() =>
        Assert.Equal(new[] { "f3" }, Ids(new CardQuery
        {
            Schools = new[] { "fire" }, Groups = new[] { CardGroup.Attack }, Pips = new[] { 3 }, PvPOnly = true, Text = "damage",
        }));

    [Fact]
    public void Every_card_of_the_pack_is_listed_once_and_is_in_exactly_one_kind()
    {
        // C7: an item card (only gear grants it) is no card to browse, so the browser lists the pack's cards without the 78 item-only spells.
        var spells = SampleContent.StarterPack.Spells.Where(s => !s.ItemOnly).ToArray();
        Assert.Equal(1127, spells.Length);
        var filter = new CardFilter(SampleContent.StarterPack.Spells);          // the whole pack goes in, the item-only spells do not come out
        Assert.Equal(spells.Select(s => s.Id).Order(), filter.Apply(new CardQuery()).Select(s => s.Id).Order());
        var byGroup = Enum.GetValues<CardGroup>().SelectMany(g => filter.Apply(new CardQuery { Groups = new[] { g } })).Select(s => s.Id);
        Assert.Equal(spells.Select(s => s.Id).Order(), byGroup.Order());
        // The kind button a player would press for a card is the one its printed kind line names.
        foreach (var s in spells)
        {
            string kind = CardText.For(s).Kind.Split(' ')[0];
            Assert.StartsWith(CardFilter.GroupOf(s) switch
            {
                CardGroup.Attack => kind is "Detonation" ? kind : "Attack",
                CardGroup.Heal => "Heal",
                CardGroup.Shield => kind is "Absorb" ? kind : "Shield",
                CardGroup.BladeOrTrap => kind is "Blade" or "Prism" ? kind : "Trap",
                _ => "",
            }, kind, StringComparison.Ordinal);
        }
    }
}
