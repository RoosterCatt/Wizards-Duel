using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E4e, user 2026-12-13: "the starting cards should be able to be sold"] A new run's start deck lives in the deck only, not in the collection (the collection is what was WON). Before this fix
/// a deck editor (the backpack's, or the bazaar's, U31: both save through <see cref="Runs.WithDeck"/>) that took a start card out dropped it: the deck no longer held it and the collection
/// never had it, so it was gone and could not be sold. Now <see cref="Runs.WithDeck"/> keeps the old deck's cards owned (as <see cref="Runs.ClearDeck"/> always did): every card of the old main
/// and treasure pile is in the collection at least as many times as the old deck held it, the max and never a sum, so no save makes an extra copy. Worked by hand from the card file's start deck.
/// </summary>
public sealed class StartCardsSellableTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-startcards-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static int InDeck(Run run, string id) => DeckRules.Copies(run.Deck!, id, false) + DeckRules.Copies(run.Deck!, id, true);

    /// <summary>What the player owns of a card, as the deck editor counts it (<see cref="Runs.DeckPool"/>: the collection or the deck, the more of the two).</summary>
    private static int Owned(Run run, string id) => Runs.DeckPool(run, run.Deck!).GetValueOrDefault(id);

    [Fact]
    public void AStartCardTakenOut_LandsInTheCollection_IsFreeToSell_AndOnceSoldIsGone()
    {
        var run = Runs.New(3, "fire", 1, Pack);
        Assert.Equal(9, DeckRules.Count(run.Deck!, false));                                  // the 9 start cards of floor 1 ...
        Assert.Empty(run.Collection);                                                        // ... are in the deck only (the premise of the bug)
        var card = run.Deck!.Cards[0];
        string id = card.SpellId;
        int copies = card.Copies;
        Assert.Equal(0, Runs.FreeCopies(run, id));                                           // CONTROL: in the deck, not for sale

        var edited = Runs.WithDeck(run, DeckRules.Remove(run.Deck, id, false));              // what the editor saves after one right click
        Assert.Equal(copies - 1, InDeck(edited, id));
        Assert.Equal(copies, edited.Collection[id]);                                         // never lost: owned as many times as before
        Assert.Equal(copies, Owned(edited, id));
        Assert.Equal(1, Runs.FreeCopies(edited, id));                                        // the copy taken out is free to sell

        var spell = Pack.Spell(id);
        var sold = Bazaar.Sell(edited, spell, Pack);
        Assert.True(sold.Ok);
        Assert.Equal(edited.Gold + Bazaar.SpellSellPrice(edited, Pack, spell), sold.Run.Gold);
        Assert.Equal(0, Runs.FreeCopies(sold.Run, id));                                      // sold: gone, nothing left to sell twice
        Assert.Equal(copies - 1, Owned(sold.Run, id));
        Assert.Equal(copies - 1, InDeck(sold.Run, id));                                      // the deck's copies stay in the deck

        // Saving again after the sale brings nothing back.
        var again = Runs.WithDeck(sold.Run, sold.Run.Deck!);
        Assert.Equal(copies - 1, Owned(again, id));
        Assert.Equal(0, Runs.FreeCopies(again, id));
    }

    /// <summary>[E4e-b, user 2026-12-25] The start deck holds a card and another copy is won: the player owns the deck's copies AND the new one, wherever it goes and whatever is done first.</summary>
    [Theory]
    [InlineData(CardDestination.Collection)]
    [InlineData(CardDestination.MainDeck)]
    [InlineData(CardDestination.Treasure)]
    public void AWonCopyOfAStartCard_IsOneMoreThanTheDeckHeld(CardDestination dest)
    {
        var run = Runs.New(3, "fire", 1, Pack);
        string id = run.Deck!.Cards[0].SpellId;
        int copies = InDeck(run, id);
        var card = Pack.Spell(id);

        var won = Runs.GainCards(run, new[] { card }, Pack, dest);
        Assert.Equal(copies + 1, Owned(won, id));
        Assert.Equal(copies + 1 - InDeck(won, id), Runs.FreeCopies(won, id));                 // the copy that is not in the deck is free to sell
        if (dest == CardDestination.Collection) Assert.Equal((copies, 1), (InDeck(won, id), Runs.FreeCopies(won, id)));
        Assert.Equal(copies + 2, Owned(Runs.GainCards(won, new[] { card }, Pack, dest), id));  // and the next one again just one more
        Assert.Equal(copies + 2, Owned(Runs.GainCards(run, new[] { card, card }, Pack, dest), id));
        Assert.Equal(copies + 1, Owned(Runs.WithDeck(won, won.Deck!), id));                    // saving the deck adds nothing
        Assert.Equal(copies + 1, Runs.ClearDeck(won, Pack).Collection[id]);

        Assert.Equal((9 + 5, 9 + 5 + 1), (Runs.CardsOwned(run), Runs.CardsOwned(won)));        // the 9 main and 5 treasure cards of the start deck: what the pages of a run say

        // CONTROL: a card the deck does not hold counts from none, and the other start cards are left as they were.
        var other = Pack.Spells.First(s => s.Level is not null && InDeck(run, s.Id) == 0);
        Assert.Equal(1, Runs.GainCards(run, new[] { other }, Pack, CardDestination.Collection).Collection[other.Id]);
        Assert.Equal(new[] { id }, won.Collection.Keys);
    }

    [Fact]
    public void OutBackInAndOutAgain_AndSavingTwice_NeverMakesAnExtraCopy()
    {
        var run = Runs.New(3, "fire", 1, Pack);
        var full = run.Deck!;
        var pool = Runs.DeckPool(run, full);                                                 // the editor's pool, read once when it opens (as both screens do)
        var before = pool.ToDictionary(p => p.Key, p => p.Value);                            // the empty collection: the pool is the start deck, main and treasure
        Assert.Equal(DeckRules.Count(full, false) + DeckRules.Count(full, true), before.Values.Sum());
        string id = full.Cards[0].SpellId;
        var less = DeckRules.Remove(full, id, false);

        // The editor saves on every change: out, back in, out, then Done saves the same deck again.
        var r = Runs.WithDeck(run, less);
        r = Runs.WithDeck(r, full);
        r = Runs.WithDeck(r, less);
        r = Runs.WithDeck(r, less);
        foreach (var (card, n) in before)
        {
            Assert.Equal(n, Owned(r, card));                                                 // every start card owned exactly as many times as at the start
            Assert.Equal(pool[card], Runs.DeckPool(r, r.Deck!)[card]);                       // the pool the editor opens next time is the same
        }
        Assert.Equal(before.Values.Sum(), r.Collection.Values.Sum());                        // and no copy of anything else appeared
        Assert.Equal(1, Runs.FreeCopies(r, id));

        // Take every start card out, one save each: all of them owned, all free, none twice.
        var all = r;
        foreach (var c in full.Cards)
            while (InDeck(all, c.SpellId) > 0) all = Runs.WithDeck(all, DeckRules.Remove(all.Deck!, c.SpellId, false));
        Assert.Equal(0, DeckRules.Count(all.Deck!, false));
        foreach (var (card, n) in before) Assert.Equal((n, n - DeckRules.Copies(all.Deck!, card, true)), (all.Collection[card], Runs.FreeCopies(all, card)));   // the treasure pile still holds its own
    }

    [Fact]
    public void ATreasureStartCard_TakenOut_IsKept_ItemCardsAndGearAreUntouched()
    {
        // Floor 2 wears the plain level 50 set (item cards) and here the deck carries 3 treasure copies of a card it does not own: the same loss would hit them, so they are kept too.
        var run = Runs.New(7, "fire", 2, Pack);
        string treasure = run.Deck!.Cards[0].SpellId;
        run = run with { Deck = run.Deck with { SideCards = new[] { new DeckCard(treasure, 3) } } };
        int main = DeckRules.Copies(run.Deck, treasure, false);
        Assert.True(RunGear.ItemCards(run, Pack).Count > 0);                                 // CONTROL: item cards are there
        var itemsBefore = RunGear.ItemCards(run, Pack);

        var edited = Runs.WithDeck(run, DeckRules.Remove(run.Deck, treasure, true));
        Assert.Equal(main + 3, edited.Collection[treasure]);                                 // the treasure copy is owned, not lost
        Assert.Equal(1, Runs.FreeCopies(edited, treasure));
        Assert.Equal(run.GearWorn, edited.GearWorn);                                         // gear and its item cards: as before (they are switched off, never in the collection)
        Assert.Equal(run.ItemCardsOff, edited.ItemCardsOff);
        Assert.Equal(itemsBefore, RunGear.ItemCards(edited, Pack));
    }

    [Fact]
    public void AnExistingSave_FromBeforeTheFix_LoadsAndItsStartCardsCanBeSoldToo()
    {
        // A save from before the fix is exactly what Runs.New made then and makes now (Runs.New is unchanged): the start deck in the deck, an empty collection. Save it, load it, edit.
        var store = new RunStore(_root);
        var old = Runs.New(5, "storm", 2, Pack);
        Assert.Empty(old.Collection);
        Assert.True(store.Save("Tester", old));
        Assert.True(store.TryLoad("Tester", out var loaded, out var problem), problem);
        Assert.Empty(loaded!.Collection);
        string id = loaded.Deck!.Cards[^1].SpellId;
        int copies = InDeck(loaded, id);

        var edited = Runs.WithDeck(loaded, DeckRules.Remove(loaded.Deck, id, false));
        Assert.Equal(1, Runs.FreeCopies(edited, id));
        var sold = Bazaar.Sell(edited, Pack.Spell(id), Pack);
        Assert.True(sold.Ok);
        Assert.True(store.Save("Tester", sold.Run));
        Assert.True(store.TryLoad("Tester", out var back, out _));
        Assert.Equal(copies - 1, Owned(back!, id));
        Assert.Equal(0, Runs.FreeCopies(back!, id));
    }

    [Fact]
    public void ACardOwnedMoreThanTheDeckHolds_KeepsItsCount_AndAWonCardIsUnchanged()
    {
        // The max, never a sum: a card owned 9 times with fewer in the deck stays 9 (as ClearDeck pins); a card never in the deck stays as it was.
        var run = Runs.New(3, "fire", 1, Pack);
        string id = run.Deck!.Cards[0].SpellId;
        run = run with { Collection = new Dictionary<string, int> { [id] = 9, ["spell.not.in.the.deck"] = 2 } };
        var edited = Runs.WithDeck(run, DeckRules.Remove(run.Deck, id, false));
        Assert.Equal(9, edited.Collection[id]);
        Assert.Equal(2, edited.Collection["spell.not.in.the.deck"]);

        // A run with no deck of its own yet: nothing to keep, the collection is as it was.
        var bare = run with { Deck = null };
        Assert.Equal(bare.Collection, Runs.WithDeck(bare, run.Deck).Collection);
    }
}
