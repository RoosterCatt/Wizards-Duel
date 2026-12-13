using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// 0.8.4.3 E3, U2/GF (W5): combining. At a bazaar or a campfire, three copies of a card's A are used up for one version (B or C) of it, free and with no roll.
/// The three A copies leave the FREE (not in the deck) copies first, then the treasure pile, then the main deck last (E3f), so the active main deck is kept as long as it can be.
/// Every pack, run and deck here is built by hand, so each expected count is worked out from the list and not read back from the code under test.
/// </summary>
public class CombineTests
{
    private const string A = "storm.a";

    private static Spell Card(string id, bool hasVersions = false, string? versionOf = null, string? letter = null) =>
        new(id, id, "storm", 1, 1.0, new DamageEffect(10)) { Level = 1, HasVersions = hasVersions, VersionOf = versionOf, Version = letter };

    /// <summary>storm.a has a B and a C; storm.d has only a B; storm.x says it has versions but the pack holds none of them; storm.plain has none; storm.z is filler.</summary>
    private static readonly ContentPack Pack = new("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), new[]
    {
        Card(A, hasVersions: true), Card("storm.a.b", versionOf: A, letter: "B"), Card("storm.a.c", versionOf: A, letter: "C"),
        Card("storm.d", hasVersions: true), Card("storm.d.b", versionOf: "storm.d", letter: "B"),
        Card("storm.x", hasVersions: true),
        Card("storm.plain"), Card("storm.z"), Card("storm.t"),
    });

    private static Spell Get(string id) => Pack.Spell(id);

    private static DeckCard Cards(string id, int copies) => new(id, copies);

    private static Deck DeckOf(DeckCard[] main, DeckCard[]? treasure = null) =>
        new("d", "d", "storm", main) { SideCards = treasure ?? Array.Empty<DeckCard>() };

    private static Run RunWith(int gold, Deck? deck, params (string Id, int Copies)[] owned) =>
        Fx.RunOf("storm", 50, gold: gold) with { Collection = owned.ToDictionary(o => o.Id, o => o.Copies), Deck = deck };

    private static int InMain(Run r, string id) => r.Deck is null ? 0 : DeckRules.Copies(r.Deck, id, false);
    private static int Side(Run r, string id) => r.Deck is null ? 0 : DeckRules.Copies(r.Deck, id, true);
    private static int Owned(Run r, string id) => r.Collection.GetValueOrDefault(id);

    // ============================================================ what is combinable ============================================================

    [Fact]
    public void Options_AreTheVersionsThePackHas_OfEachAWithThreeOrMoreCopies()
    {
        // a: 3 copies, pack has B and C -> two options (the player picks one). d: 5 copies, pack has only a B -> one. x: 9 copies but no version in the pack -> none.
        // plain: 4 copies, no versions at all -> none. storm.z: 2 copies of a card with no versions -> none.
        var run = RunWith(0, null, (A, 3), ("storm.d", 5), ("storm.x", 9), ("storm.plain", 4), ("storm.z", 2));
        var options = Bazaar.CombineOptions(run, Pack);
        Assert.Equal(new[] { "storm.a>storm.a.b", "storm.a>storm.a.c", "storm.d>storm.d.b" }, options.Select(o => $"{o.Base.Id}>{o.Upgrade.Id}"));   // pack order, never hash order
        Assert.All(options, o => Assert.Equal(o.Base.Id, o.Upgrade.VersionOf));
    }

    [Fact]
    public void Options_NeedThreeCopies_TwoIsNotEnough_ThreeIs()
    {
        Assert.Empty(Bazaar.CombineOptions(RunWith(0, null, (A, 2)), Pack));                       // CONTROL: one short offers nothing
        Assert.Equal(2, Bazaar.CombineOptions(RunWith(0, null, (A, 3)), Pack).Count);              // exactly three is enough (B and C)
        Assert.Equal(2, Bazaar.CombineOptions(RunWith(0, null, (A, 40)), Pack).Count);             // and more makes no more options
        Assert.Empty(Bazaar.CombineOptions(RunWith(0, null), Pack));                               // nothing owned
    }

    [Fact]
    public void Options_ABOrCIsNeverItselfCombinable_EvenWithThreeCopies()
    {
        // Three copies of the B and of the C, none of the A.
        Assert.Empty(Bazaar.CombineOptions(RunWith(0, null, ("storm.a.b", 3), ("storm.a.c", 3)), Pack));
        // CONTROL on the guard: a version that WRONGLY says it has versions (HasVersions true, VersionOf set) is still not a base, so it offers nothing even if a version of it exists.
        var odd = new ContentPack("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), new[]
        {
            Card(A, hasVersions: true), Card("storm.a.b", hasVersions: true, versionOf: A, letter: "B"), Card("storm.a.b.c", versionOf: "storm.a.b", letter: "C"),
        });
        Assert.Empty(Bazaar.CombineOptions(RunWith(0, null, ("storm.a.b", 3)), odd));
        Assert.Single(Bazaar.CombineOptions(RunWith(0, null, (A, 3)), odd));                        // the real A of the same pack still offers its B
    }

    [Fact]
    public void Combine_Refuses_WithFewerThanThreeCopies_ANonVersion_OrAVersionNotInThePack_AndChangesNothing()
    {
        var run = RunWith(30, null, (A, 2));
        var few = Bazaar.Combine(run, Get("storm.a.b"), Pack, CardDestination.Collection);
        Assert.False(few.Ok);
        Assert.Contains("3", few.Why);
        Assert.Contains("2", few.Why);
        Assert.Same(run, few.Run);
        // A card that is no version at all.
        var plain = Bazaar.Combine(RunWith(0, null, ("storm.plain", 3)), Get("storm.plain"), Pack, CardDestination.Collection);
        Assert.False(plain.Ok);
        // A version of a card the pack does not hold (its A is unknown here).
        var stray = Card("ghost.b", versionOf: "ghost", letter: "B");
        Assert.False(Bazaar.Combine(RunWith(0, null, ("ghost", 3)), stray, Pack, CardDestination.Collection).Ok);
        // A version that is not in the pack (same family as a real A, but not a card of the pack).
        Assert.False(Bazaar.Combine(RunWith(0, null, (A, 3)), Card("storm.a.z", versionOf: A, letter: "B"), Pack, CardDestination.Collection).Ok);
        // CONTROL: with the third copy the very same call goes through.
        Assert.True(Bazaar.Combine(run with { Collection = new Dictionary<string, int> { [A] = 3 } }, Get("storm.a.b"), Pack, CardDestination.Collection).Ok);
    }

    // ============================================================ the E3f removal order ============================================================

    [Fact]
    public void Removal_ThreeFreeCopies_AllComeFromFree_TheDeckIsUntouched()
    {
        // Three A owned, none in the deck (deck: 2 filler main, 1 filler treasure). All three are free.
        var deck = DeckOf(new[] { Cards("storm.z", 2) }, new[] { Cards("storm.t", 1) });
        var run = RunWith(7, deck, (A, 3), ("storm.z", 2), ("storm.t", 1));
        Assert.Equal(3, Runs.FreeCopies(run, A));
        var deal = Bazaar.Combine(run, Get("storm.a.b"), Pack, CardDestination.Collection);
        Assert.True(deal.Ok);
        Assert.Equal(0, Owned(deal.Run, A));                                    // -3, the entry is gone
        Assert.DoesNotContain(A, deal.Run.Collection.Keys);
        Assert.Equal(1, Owned(deal.Run, "storm.a.b"));
        Assert.Same(deck, deal.Run.Deck);                                       // the very same deck: not a card of it moved
        // CONTROL: a fourth free copy stays (3 are used, not 4).
        var four = Bazaar.Combine(RunWith(0, deck, (A, 4), ("storm.z", 2), ("storm.t", 1)), Get("storm.a.b"), Pack, CardDestination.Collection);
        Assert.Equal(1, Owned(four.Run, A));
        Assert.Same(deck, four.Run.Deck);
    }

    [Fact]
    public void Removal_OneFree_OneTreasure_OneMain_TakesFreeThenTreasureThenTheMainCopyLast()
    {
        // Owned 3: one in the main deck, one in the treasure pile, so exactly one is free. All three go, and every pile loses its copy.
        var deck = DeckOf(new[] { Cards(A, 1), Cards("storm.z", 2) }, new[] { Cards(A, 1) });
        var run = RunWith(0, deck, (A, 3), ("storm.z", 2));
        Assert.Equal(1, Runs.FreeCopies(run, A));
        var deal = Bazaar.Combine(run, Get("storm.a.c"), Pack, CardDestination.Collection);
        Assert.True(deal.Ok);
        Assert.Equal(0, Owned(deal.Run, A));
        Assert.Equal((0, 0), (InMain(deal.Run, A), Side(deal.Run, A)));          // main and treasure copies both used
        Assert.Equal(2, InMain(deal.Run, "storm.z"));                             // the filler is untouched
        Assert.Equal(1, Owned(deal.Run, "storm.a.c"));
    }

    [Fact]
    public void Removal_TheMainDeckCopyGoesOnlyAfterFreeAndTreasureAreExhausted()
    {
        // 4 owned: 1 main, 1 treasure, 2 free. The three used are 2 free + 1 treasure; the main copy is NOT touched (free and treasure covered the three).
        var run = RunWith(0, DeckOf(new[] { Cards(A, 1) }, new[] { Cards(A, 1) }), (A, 4));
        Assert.Equal(2, Runs.FreeCopies(run, A));
        var covered = Bazaar.Combine(run, Get("storm.a.b"), Pack, CardDestination.Collection);
        Assert.Equal(1, Owned(covered.Run, A));
        Assert.Equal((1, 0), (InMain(covered.Run, A), Side(covered.Run, A)));    // main kept, treasure used

        // 3 owned: 1 main, 2 treasure, none free. Two treasure copies go first, then the one main copy: all three.
        var none = Bazaar.Combine(RunWith(0, DeckOf(new[] { Cards(A, 1) }, new[] { Cards(A, 2) }), (A, 3)), Get("storm.a.b"), Pack, CardDestination.Collection);
        Assert.Equal((0, 0), (InMain(none.Run, A), Side(none.Run, A)));
        Assert.Equal(0, Owned(none.Run, A));

        // 4 owned: 3 main, 1 treasure, none free. The treasure copy goes first (1), then only the 2 still needed come off the main deck: one main copy stays.
        var short3 = Bazaar.Combine(RunWith(0, DeckOf(new[] { Cards(A, 3) }, new[] { Cards(A, 1) }), (A, 4)), Get("storm.a.b"), Pack, CardDestination.Collection);
        Assert.Equal(0, Side(short3.Run, A));
        Assert.Equal(1, InMain(short3.Run, A));                                   // 3 - 2 = 1
        Assert.Equal(1, Owned(short3.Run, A));
    }

    [Fact]
    public void Removal_TwoFreeOneTreasureThreeMain_LeavesTheMainDeckUntouched()
    {
        // The pinned case: 2 free + 1 treasure + 3 main = 6 owned; one combine uses 3 A: the 2 free and the 1 treasure. The three main copies survive.
        var deck = DeckOf(new[] { Cards(A, 3), Cards("storm.z", 1) }, new[] { Cards(A, 1) });
        var run = RunWith(0, deck, (A, 6), ("storm.z", 1));
        Assert.Equal(2, Runs.FreeCopies(run, A));
        var deal = Bazaar.Combine(run, Get("storm.a.b"), Pack, CardDestination.Collection);
        Assert.True(deal.Ok);
        Assert.Equal(3, Owned(deal.Run, A));                                    // 6 - 3
        Assert.Equal(3, InMain(deal.Run, A));                                     // CONTROL: the main deck still holds all three copies
        Assert.Equal(0, Side(deal.Run, A));                                     // the treasure copy was the one that went after the free ones
        Assert.Equal(1, InMain(deal.Run, "storm.z"));
        Assert.Equal(0, Runs.FreeCopies(deal.Run, A));
    }

    [Fact]
    public void Removal_ACollectionSmallerThanTheDeck_StillRemovesFromTheDeckWithoutGoingNegative()
    {
        // A ready-made deck can hold cards the collection does not list (DeckPool): collection 3, main deck 3 -> none free, all three come off the main deck.
        var run = RunWith(0, DeckOf(new[] { Cards(A, 3) }), (A, 3));
        var deal = Bazaar.Combine(run, Get("storm.a.b"), Pack, CardDestination.Collection);
        Assert.True(deal.Ok);
        Assert.Equal(0, InMain(deal.Run, A));
        Assert.DoesNotContain(A, deal.Run.Collection.Keys);
        Assert.All(deal.Run.Collection.Values, n => Assert.True(n > 0));
    }

    // ============================================================ what is gained ============================================================

    [Fact]
    public void TheGainedCard_IsOneVersionOfTheA_AtTheChosenDestination()
    {
        var deck = DeckOf(new[] { Cards("storm.z", 1) });
        var run = RunWith(0, deck, (A, 3), ("storm.z", 1));

        // Collection only: one B in the collection, in no pile.
        var col = Bazaar.Combine(run, Get("storm.a.b"), Pack, CardDestination.Collection);
        Assert.Equal(1, Owned(col.Run, "storm.a.b"));
        Assert.Equal((0, 0), (InMain(col.Run, "storm.a.b"), Side(col.Run, "storm.a.b")));
        Assert.Equal("storm.a", Get("storm.a.b").VersionOf);                  // it is a version of the A that was used up

        // Main deck: the B joins the collection AND the main deck, one copy; the C is not given.
        var main = Bazaar.Combine(run, Get("storm.a.b"), Pack, CardDestination.MainDeck);
        Assert.Equal(1, Owned(main.Run, "storm.a.b"));
        Assert.Equal((1, 0), (InMain(main.Run, "storm.a.b"), Side(main.Run, "storm.a.b")));
        Assert.Equal(0, Owned(main.Run, "storm.a.c"));

        // Treasure: the chosen version (the C this time) joins the treasure pile.
        var side = Bazaar.Combine(run, Get("storm.a.c"), Pack, CardDestination.Treasure);
        Assert.Equal(1, Owned(side.Run, "storm.a.c"));
        Assert.Equal((0, 1), (InMain(side.Run, "storm.a.c"), Side(side.Run, "storm.a.c")));
        Assert.Equal(0, Owned(side.Run, "storm.a.b"));                          // the player picks ONE: the other version is not given
    }

    [Fact]
    public void TheUpgrade_IsJudgedAfterTheAsAreGone_SoTheRoomTheyLeaveCounts_AndAFullPileKeepsItInTheCollection()
    {
        // The treasure pile is full (DeckRules.MaxTreasure = 25): three A and 22 fillers, and the collection owns exactly those three A (none free). The three A are used FIRST, so the
        // pile has 22 when the upgrade is judged and it fits (23).
        int fill = DeckRules.MaxTreasure - 3;
        var deck = DeckOf(Array.Empty<DeckCard>(), new[] { Cards(A, 3), Cards("storm.t", fill) });
        var run = RunWith(0, deck, (A, 3), ("storm.t", fill));
        Assert.Equal(DeckRules.MaxTreasure, DeckRules.Count(deck, true));
        var fits = Bazaar.Combine(run, Get("storm.a.b"), Pack, CardDestination.Treasure);
        Assert.Equal((0, 1), (Side(fits.Run, A), Side(fits.Run, "storm.a.b")));
        Assert.Equal(fill + 1, DeckRules.Count(fits.Run.Deck!, true));          // 22 fillers + the upgrade
        // CONTROL: a pile that is full of OTHER cards (the three A are free, so no room is made) keeps the upgrade out of the pile: it stays in the collection.
        var full = DeckOf(Array.Empty<DeckCard>(), new[] { Cards("storm.t", DeckRules.MaxTreasure) });
        var stay = Bazaar.Combine(RunWith(0, full, (A, 3), ("storm.t", DeckRules.MaxTreasure)), Get("storm.a.b"), Pack, CardDestination.Treasure);
        Assert.True(stay.Ok);
        Assert.Equal(1, Owned(stay.Run, "storm.a.b"));
        Assert.Equal(0, Side(stay.Run, "storm.a.b"));
        Assert.Equal(DeckRules.MaxTreasure, DeckRules.Count(stay.Run.Deck!, true));
    }

    [Fact]
    public void ARunWithNoDeckOfItsOwn_CombinesInTheCollectionOnly()
    {
        var deal = Bazaar.Combine(RunWith(0, null, (A, 3)), Get("storm.a.b"), Pack, CardDestination.MainDeck);
        Assert.True(deal.Ok);
        Assert.Null(deal.Run.Deck);
        Assert.Equal(1, Owned(deal.Run, "storm.a.b"));
        Assert.Equal(0, Owned(deal.Run, A));
    }

    // ============================================================ free, and no roll ============================================================

    [Fact]
    public void Combine_IsFree_GoldAndEveryOtherNumberOfTheRunStay()
    {
        var run = RunWith(123, DeckOf(new[] { Cards("storm.z", 1) }), (A, 3), ("storm.z", 1)) with { Xp = 777, Health = 41 };
        var deal = Bazaar.Combine(run, Get("storm.a.b"), Pack, CardDestination.MainDeck);
        Assert.True(deal.Ok);
        Assert.Equal(123, deal.Run.Gold);                                       // FREE: not a gold piece moved
        Assert.Equal((run.Seed, run.Arc, run.Level, run.Xp, run.Health), (deal.Run.Seed, deal.Run.Arc, deal.Run.Level, deal.Run.Xp, deal.Run.Health));
        Assert.Equal(run.Done, deal.Run.Done);
        Assert.Equal(run.At, deal.Run.At);
        // CONTROL: the same combine with no gold at all goes through too (nothing is charged).
        Assert.True(Bazaar.Combine(run with { Gold = 0 }, Get("storm.a.b"), Pack, CardDestination.Collection).Ok);
    }

    [Fact]
    public void Combine_IsDeterministic_SoItRollsNothing()
    {
        // Same run, same pick -> the very same result, twice, and the run's seed is not touched: there is no roll to shift (the rule takes no seed and no IRandom).
        var run = RunWith(5, DeckOf(new[] { Cards(A, 1) }, new[] { Cards(A, 1) }), (A, 3));
        var one = Bazaar.Combine(run, Get("storm.a.b"), Pack, CardDestination.MainDeck).Run;
        var two = Bazaar.Combine(run, Get("storm.a.b"), Pack, CardDestination.MainDeck).Run;
        Assert.Equal(one.Collection.OrderBy(p => p.Key), two.Collection.OrderBy(p => p.Key));
        Assert.Equal(one.Deck!.Cards, two.Deck!.Cards);
        Assert.Equal(one.Deck.SideCards, two.Deck.SideCards);
        Assert.Equal(run.Seed, one.Seed);
        // The run that went in is not changed.
        Assert.Equal(3, Owned(run, A));
        Assert.Equal(1, InMain(run, A));
    }
}
