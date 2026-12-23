using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>The places of the bazaar (user, playtest of 0.8.4.4: nobody found the stash) and the comparison of a piece with the one that is worn (Shift).</summary>
public sealed class BazaarPlacesTests
{
    private static Gear Hat(string id, int health = 0, double damage = 0, double pierce = 0, int mana = 0) =>
        new(id, id) { Slot = "hat", Level = 10, MaxHealth = health, DamageBoost = damage, Pierce = pierce, MaxMana = mana };

    [Fact]
    public void The_bazaar_has_five_places_and_without_a_stash_four()
    {
        Assert.Equal(new[] { "Gear", "Cards", "Potions", "Sell", "Stash" }, BazaarTab.Places(stash: true).Select(p => p.ToString()));
        Assert.Equal(new[] { "Gear", "Cards", "Potions", "Sell" }, BazaarTab.Places(stash: false).Select(p => p.ToString()));
    }

    [Fact]
    public void A_list_of_cards_opens_the_cards_and_is_kept_while_somebody_looks_elsewhere()
    {
        var tab = new BazaarTab();
        var card = new BazaarOffer(ArcanaDuel.Content.SampleContent.StarterPack.Spells[0], 5);
        var sold = new BazaarStock(Array.Empty<BazaarOffer>(), new[] { "gear.some" });
        tab.See(sold);
        Assert.False(tab.HasLists);                     // CONTROL: a stock without lists has none
        tab.See(sold with { UniversalSpells = new[] { card } });
        tab.See(sold);
        Assert.True(tab.HasLists);                      // sold out: they stay
        Assert.Equal((BazaarPlace.Gear, "School", "Gear"), (tab.Place, tab.List, tab.Shown));
        Assert.True(tab.Choose("Universal"));
        Assert.Equal((BazaarPlace.Cards, "Universal", "Universal"), (tab.Place, tab.List, tab.Shown));
        Assert.True(tab.Choose("Stash"));
        Assert.Equal("Stash", tab.Shown);
        Assert.True(tab.Choose("Cards"));
        Assert.Equal("Universal", tab.Shown);
        Assert.False(tab.Choose("Nowhere"));            // CONTROL: an unknown name changes nothing
        Assert.False(tab.Choose("1"));
        Assert.Equal("Universal", tab.Shown);
    }

    [Fact]
    public void A_bazaar_without_gear_opens_on_the_cards_but_never_moves_a_page_that_is_open()
    {
        var none = new BazaarStock(Array.Empty<BazaarOffer>(), Array.Empty<string>());
        var some = none with { Gear = new[] { "gear.some" } };
        var early = new BazaarTab();
        early.See(none);
        Assert.Equal(BazaarPlace.Cards, early.Place);
        // CONTROL: with gear it opens there, and stays when the last piece is sold; a place that was picked stays too.
        var later = new BazaarTab();
        later.See(some);
        later.See(none);
        Assert.Equal(BazaarPlace.Gear, later.Place);
        var picked = new BazaarTab();
        picked.Choose("Gear");
        picked.See(none);
        Assert.Equal(BazaarPlace.Gear, picked.Place);
    }

    [Fact]
    public void The_comparison_says_every_stat_of_both_pieces_and_which_way_it_goes()
    {
        var worn = Hat("worn", health: 112, damage: 0.05, mana: 12);
        var other = Hat("other", health: 210, damage: 0.05, pierce: 0.03);
        Assert.Equal(new[] { ("Health +210 (+98)", 1), ($"Mana none ({TextBits.Minus}12)", -1), ("Damage +5%", 0), ("Armor piercing +3% (+3%)", 1) },
            GearText.Against(worn, other).Select(l => (l.Text, l.Way)));
        // CONTROL: the other way round, better and worse change places.
        Assert.Equal(new[] { -1, 1, 0, -1 }, GearText.Against(other, worn).Select(l => l.Way));
    }

    [Fact]
    public void Two_deck_pieces_are_compared_by_what_they_hold()
    {
        var small = new Gear("a", "a") { Slot = "deck", Level = 5, MaxCopies = 3 };
        var big = new Gear("b", "b") { Slot = "deck", Level = 15, MaxCopies = 4 };
        Assert.Equal(new[] { ("Cards in the deck 36 (+4)", 1), ("Copies of one card 4 (+1)", 1), ("Copies of a card of its school 6", 0), ("Treasure cards 13 (+2)", 1) },
            GearText.Against(small, big).Select(l => (l.Text, l.Way)));
    }

    [Fact]
    public void A_piece_is_compared_with_the_one_in_its_slot_but_not_with_itself()
    {
        var pack = ArcanaDuel.Content.SampleContent.StarterPack;
        var run = Runs.New(7, "fire", 2, pack);
        var hat = RunGear.Worn(run, pack).Single(g => g.Slot == "hat");
        var other = pack.Gear.First(g => g.Slot == "hat" && g.Id != hat.Id);
        Assert.Equal(hat.Id, RunGear.WornFor(run, pack, other)!.Id);
        Assert.Null(RunGear.WornFor(run, pack, hat));
        Assert.Null(RunGear.WornFor(run with { GearWorn = Array.Empty<string>() }, pack, other));
    }
}
