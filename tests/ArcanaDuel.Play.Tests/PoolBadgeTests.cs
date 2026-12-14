using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>[U4] The tile of a card in a deck editor with a pool (a run's collection) counts EVERY owned version of the card, A, B and C: <see cref="DeckRules.PoolBadge"/>
/// is the one string both games show.</summary>
public sealed class PoolBadgeTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private const string Wurm = "balance.dune-skipper";
    private const string Dot = " \u00B7 ";

    private static IReadOnlyList<Spell> Family(params string[] ids) => ids.Select(Pack.Spell).ToArray();

    [Fact]
    public void A_card_with_one_owned_version_keeps_the_used_of_owned_words()
    {
        var deck = DeckRules.New("d", "Mine", "balance") with { Cards = [new DeckCard(Wurm, 1)] };
        Assert.Equal("1 of 2", DeckRules.PoolBadge(deck, Family(Wurm), new Dictionary<string, int> { [Wurm] = 2 }));
    }

    [Fact]
    public void Two_A_and_one_B_show_the_copies_of_each_version_not_only_the_first()
    {
        var pool = new Dictionary<string, int> { [Wurm] = 2, [Wurm + ".b"] = 1 };
        var none = DeckRules.New("d", "Mine", "balance");
        Assert.Equal($"A 0/2{Dot}B 0/1", DeckRules.PoolBadge(none, Family(Wurm, Wurm + ".b"), pool));
        // Used copies count per version, main and treasure pile together.
        var used = none with { Cards = [new DeckCard(Wurm, 1)], SideCards = [new DeckCard(Wurm + ".b", 1)] };
        Assert.Equal($"A 1/2{Dot}B 1/1", DeckRules.PoolBadge(used, Family(Wurm, Wurm + ".b"), pool));
    }

    [Fact]
    public void Three_versions_are_listed_in_the_order_A_B_C()
    {
        var pool = new Dictionary<string, int> { [Wurm] = 3, [Wurm + ".b"] = 2, [Wurm + ".c"] = 1 };
        var deck = DeckRules.New("d", "Mine", "balance") with { Cards = [new DeckCard(Wurm + ".c", 1), new DeckCard(Wurm, 2)] };
        Assert.Equal($"A 2/3{Dot}B 0/2{Dot}C 1/1", DeckRules.PoolBadge(deck, Family(Wurm, Wurm + ".b", Wurm + ".c"), pool));
    }
}
