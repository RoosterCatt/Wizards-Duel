using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// P1 note 7 (user 2026-12-09): the setting "Add won cards to my deck", ON by default. A won card (the pick of a win or a level-up, a pack, a dungeon prize, a story's pack, a bazaar buy) joins the
/// collection as always and ALSO the run's main deck when the run's deck limits allow one more copy (<see cref="Runs.GainCards"/>, the limits of the run's deck editor: <see cref="RunGear.Limits"/> with
/// <see cref="DeckRules.WhyNotAdd"/>); else it is in the collection only. Off: the collection only. The setting is saved with the other settings; a missing or odd value means ON. It changes the state
/// of a run and never a roll. Each test names its control: flipping the setting (or the limit) changes where the card lands.
/// </summary>
public class WonCardsToDeckTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "woncards-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_folder, true); } catch (IOException) { } }

    private const string SmallDeckPiece = "gear.scuffed-cinder-deck";      // fire, level 5: deck size 32, 3 copies, 6 school copies, 11 treasure

    private static Run Fire(int level = 5, params string[] worn) =>
        Runs.New(5, "fire", 1, Pack) with { Level = level, GearWorn = worn };

    /// <summary>A fire card at or below the level that the deck has no copy of: the won card of a test.</summary>
    private static Spell Fresh(Run run, int skip = 0) =>
        Pack.Spells.Where(s => s.SchoolId == "fire" && s.GoesInDecks && !s.ItemOnly && s.Level is >= 1 && s.Level <= run.Level && (s.MaxCopies ?? 99) >= 3
                && DeckRules.FamilyCopies(run.Deck!, s.Family, false) == 0).Skip(skip).First();

    private static int InDeck(Run run, Spell s) => DeckRules.Copies(run.Deck!, s.Id, false);

    // ---------------------------------------------------------------- the setting ----------------------------------------------------------------

    [Fact]
    public void TheSetting_IsOnByDefault_AndRoundTripsThroughTheSavedSettings()
    {
        Assert.True(new Settings().AddWonCardsToDeck);                                          // ON by default
        Assert.True(Settings.Load(_folder).AddWonCardsToDeck);                                  // no file: defaults

        Assert.True((new Settings { AddWonCardsToDeck = false }).Save(_folder));
        Assert.False(Settings.Load(_folder).AddWonCardsToDeck);                                 // CONTROL: the value is read back, not always true
        Assert.True((new Settings { AddWonCardsToDeck = false } with { AddWonCardsToDeck = true }).Save(_folder));
        Assert.True(Settings.Load(_folder).AddWonCardsToDeck);

        // The other settings stay as they were when this one is changed (it is one more field of the same file).
        var s = new Settings { Speed = PlaySpeed.Fast, Volume = 0.3, AddWonCardsToDeck = false };
        Assert.True(s.Save(_folder));
        var back = Settings.Load(_folder);
        Assert.Equal((PlaySpeed.Fast, 0.3, false), (back.Speed, back.Volume, back.AddWonCardsToDeck));
    }

    [Theory]
    [InlineData("{ \"speed\": \"Fast\", \"volume\": 0.4 }")]                                    // an older save: no such field
    [InlineData("{ \"addWonCardsToDeck\": \"yes\" }")]                                          // a wrong kind of value
    [InlineData("{ \"addWonCardsToDeck\": null }")]
    [InlineData("not json at all")]
    public void AnOldOrBrokenSave_MeansOn(string json)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, Settings.FileName), json);
        Assert.True(Settings.Load(_folder).AddWonCardsToDeck);
    }

    [Fact]
    public void AnExplicitOffInTheFile_StaysOff()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, Settings.FileName), "{ \"addWonCardsToDeck\": false }");
        Assert.False(Settings.Load(_folder).AddWonCardsToDeck);
    }

    // ---------------------------------------------------------------- where a won card lands ----------------------------------------------------------------

    [Fact]
    public void On_AWonCardWithinTheLimits_LandsInTheDeckAndInTheCollection_OffItIsTheCollectionOnly()
    {
        var run = Fire();
        var card = Fresh(run);
        int before = DeckRules.Count(run.Deck!, false);

        var on = Runs.GainCards(run, new[] { card }, Pack, addToDeck: true);
        Assert.Equal(1, InDeck(on, card));
        Assert.Equal(before + 1, DeckRules.Count(on.Deck!, false));
        Assert.Equal(1, on.Collection[card.Id]);                                                 // owned as always: sells, Clear and the editor's pool see it

        // CONTROL: the same card, the same run, the setting flipped: collection only, deck untouched.
        var off = Runs.GainCards(run, new[] { card }, Pack, addToDeck: false);
        Assert.Equal(0, InDeck(off, card));
        Assert.Equal(before, DeckRules.Count(off.Deck!, false));
        Assert.Equal(1, off.Collection[card.Id]);
        Assert.Equal(Runs.WithCards(run, new[] { card }).Collection.OrderBy(k => k.Key).ToArray(), off.Collection.OrderBy(k => k.Key).ToArray());      // OFF is exactly what it always was
        Assert.Equal(run.Deck, off.Deck);
    }

    [Fact]
    public void TheLimitsAreTheDeckEditors_ACardOverTheCopyLimitGoesToTheCollectionOnly_OneUnderItGoesIn()
    {
        var run = Fire();
        var card = Fresh(run);
        var limits = RunGear.Limits(run, Pack);
        int most = DeckRules.CopyLimit(run.Deck!, card, limits);
        Assert.InRange(most, 3, 6);

        var under = run with { Deck = WithCopies(run.Deck!, card, most - 1) };
        var landed = Runs.GainCards(under, new[] { card }, Pack, true);
        Assert.Equal(most, InDeck(landed, card));                                                // room for one more: in

        var full = run with { Deck = WithCopies(run.Deck!, card, most) };                        // CONTROL: one copy more in the deck and the same card is refused
        var refused = Runs.GainCards(full, new[] { card }, Pack, true);
        Assert.Equal(most, InDeck(refused, card));
        Assert.Equal(most + 1, refused.Collection[card.Id]);                                     // ...but still owned, beside the deck's copies
        Assert.Equal(full.Deck, refused.Deck);
        Assert.NotNull(DeckRules.WhyNotAdd(full.Deck!, card, false, limits));                    // the editor would refuse it with the very same rule
    }

    [Fact]
    public void ADeckAtItsSize_TakesNoMoreCards_StandardAndWithAWornDeckPiece()
    {
        // No deck piece worn: the 30 a run starts with (user 2026-12-22).
        var run = Fire();
        var card = Fresh(run);
        var thirty = run with { Deck = FilledTo(run, 30, except: card) };
        Assert.Equal(30, DeckRules.Count(thirty.Deck!, false));
        var refused = Runs.GainCards(thirty, new[] { card }, Pack, true);
        Assert.Equal((30, 1), (DeckRules.Count(refused.Deck!, false), refused.Collection[card.Id]));
        var room = run with { Deck = FilledTo(run, 29, except: card) };                          // CONTROL: one card less in the deck and it fits
        Assert.Equal(30, DeckRules.Count(Runs.GainCards(room, new[] { card }, Pack, true).Deck!, false));

        // A deck piece worn sets the limits of the run's deck editor, so it sets them here too: this one holds 32 cards.
        var worn = Fire(5, SmallDeckPiece);
        var limits = RunGear.Limits(worn, Pack);
        Assert.Equal((32, 3, 6), (limits.Cards, limits.Copies, limits.SchoolCopies));
        var wornFull = worn with { Deck = FilledTo(worn, 32, except: card) };
        Assert.Equal(32, DeckRules.Count(wornFull.Deck!, false));
        Assert.Equal(32, DeckRules.Count(Runs.GainCards(wornFull, new[] { card }, Pack, true).Deck!, false));         // 32 of 32: refused
        var wornRoom = worn with { Deck = FilledTo(worn, 31, except: card) };
        Assert.Equal(32, DeckRules.Count(Runs.GainCards(wornRoom, new[] { card }, Pack, true).Deck!, false));         // 31 of 32: in
        // CONTROL: the same 32 cards in a run from before the rule: its 60 has room, so the card goes in.
        var old = wornFull with { GearWorn = Array.Empty<string>(), GrowingDeck = false };
        Assert.Equal(33, DeckRules.Count(Runs.GainCards(old, new[] { card }, Pack, true).Deck!, false));
    }

    [Fact]
    public void APackIsTriedCardByCard_AgainstTheDeckAsItIsByThen_AndEveryCardIsOwned()
    {
        var run = Fire();
        var card = Fresh(run);
        int most = DeckRules.CopyLimit(run.Deck!, card, RunGear.Limits(run, Pack));
        var other = Pack.Spells.First(s => s.SchoolId == "fire" && s.GoesInDecks && !s.ItemOnly && s.Level is >= 1 && s.Level <= run.Level && s.Family != card.Family && (s.MaxCopies ?? 99) >= 3
            && DeckRules.FamilyCopies(run.Deck!, s.Family, false) == 0);      // another family: the versions of a card share one copy limit
        var start = run with { Deck = WithCopies(run.Deck!, card, most - 2) };                   // room for two more copies of the card
        var pack = new[] { card, other, card, card, other };

        var got = Runs.GainCards(start, pack, Pack, true);
        Assert.Equal(most, InDeck(got, card));                                                   // two of the three copies came in, the third did not
        Assert.Equal(2, InDeck(got, other));
        Assert.Equal(most - 2 + 3, got.Collection[card.Id]);                                     // all five are owned, beside the deck's copies
        Assert.Equal(2, got.Collection[other.Id]);
        Assert.Equal(Runs.CardsOwned(start) + 5, Runs.CardsOwned(got));

        var off = Runs.GainCards(start, pack, Pack, false);                                      // CONTROL: off, nothing goes in
        Assert.Equal(start.Deck, off.Deck);
        Assert.Equal(Runs.CardsOwned(start) + 5, Runs.CardsOwned(off));
    }

    [Fact]
    public void ACardMadeOnlyInADuel_AndARunWithNoDeckYet_NeverGoToTheDeck()
    {
        var run = Fire();
        var made = Pack.Spells.FirstOrDefault(s => !s.GoesInDecks && s.Fusion is not null);
        Assert.NotNull(made);                                                                    // the card file has fusion results
        var got = Runs.GainCards(run, new[] { made! }, Pack, true);
        Assert.Equal(0, InDeck(got, made!));
        Assert.Equal(1, got.Collection[made!.Id]);

        var card = Fresh(run);
        var noDeck = run with { Deck = null };                                                   // a ready-made deck is dealt for each fight: there is no deck to add to
        var kept = Runs.GainCards(noDeck, new[] { card }, Pack, true);
        Assert.Null(kept.Deck);
        Assert.Equal(1, kept.Collection[card.Id]);
        Assert.Equal(1, Runs.GainCards(run, new[] { card }, Pack, true).Collection[card.Id]);   // CONTROL: with a deck the same card goes in
        Assert.Equal(1, InDeck(Runs.GainCards(run, new[] { card }, Pack, true), card));
    }

    [Fact]
    public void ItChangesOnlyTheDeckAndTheCollection_NeverASeedAGoldOrTheMap()
    {
        foreach (var school in new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" })
            foreach (int level in new[] { 1, 10, 50 })
            {
                var run = Runs.New(11, school, 1, Pack) with { Level = level };
                var pack = Rewards.Pack(run, Pack, RunSeeds.For(run.Seed, run.Arc, 3, "wontest"));
                var on = Runs.GainCards(run, pack, Pack, true);
                var off = Runs.GainCards(run, pack, Pack, false);
                Assert.Equal(off.Collection.OrderBy(k => k.Key).ToArray(), on.Collection.OrderBy(k => k.Key).ToArray());   // the same cards are owned either way
                Assert.Equal((off.Seed, off.School, off.Arc, off.Level, off.Xp, off.Health, off.Gold, off.At, off.GearHealth), (on.Seed, on.School, on.Arc, on.Level, on.Xp, on.Health, on.Gold, on.At, on.GearHealth));   // nothing else differs: no roll, no seed
                Assert.Same(off.Map, on.Map);
                Assert.Equal(off.Done, on.Done);
                Assert.Equal((off.GearWorn, off.GearBag), (on.GearWorn, on.GearBag));
                // Every card that went in fits the editor's limits: the deck stays legal.
                var limits = RunGear.Limits(on, Pack);
                foreach (var c in on.Deck!.Cards)
                    Assert.True(c.Copies <= DeckRules.CopyLimit(on.Deck, Pack.Spell(c.SpellId), limits) || DeckRules.Copies(run.Deck!, c.SpellId, false) >= c.Copies, $"{school} {level} {c.SpellId}");
                Assert.True(DeckRules.Count(on.Deck, false) <= Math.Max(limits.Cards, DeckRules.Count(run.Deck!, false)));
            }
    }

    // ---------------------------------------------------------------- the other card-gain sites ----------------------------------------------------------------

    [Fact]
    public void ABazaarBuy_GoesToTheDeckWhenItIsOn_ToTheCollectionOnlyWhenItIsOff_AndTheGoldIsPaidEitherWay()
    {
        var run = Fire(level: 12) with { Gold = 100000 };
        var node = Fx.Node(12, EventKind.Bazaar);
        var stock = Bazaar.Stock(run, node, Pack);
        var offer = stock.Spells.First(o => DeckRules.WhyNotAdd(run.Deck!, o.Spell, false, RunGear.Limits(run, Pack)) is null);

        var on = Bazaar.Buy(run, stock, offer, Pack, addToDeck: true);
        Assert.True(on.Ok);
        Assert.Equal(DeckRules.Copies(run.Deck!, offer.Spell.Id, false) + 1, InDeck(on.Run, offer.Spell));
        Assert.Equal(run.Collection.GetValueOrDefault(offer.Spell.Id) + 1, on.Run.Collection[offer.Spell.Id]);
        Assert.Equal(100000 - offer.Price, on.Run.Gold);
        Assert.DoesNotContain(on.Stock!.Spells, o => o.Spell.Id == offer.Spell.Id);

        // CONTROL: off, and the old three-argument call: the collection only.
        foreach (var off in new[] { Bazaar.Buy(run, stock, offer, Pack, addToDeck: false), Bazaar.Buy(run, stock, offer) })
        {
            Assert.True(off.Ok);
            Assert.Equal(DeckRules.Copies(run.Deck!, offer.Spell.Id, false), InDeck(off.Run, offer.Spell));
            Assert.Equal(run.Collection.GetValueOrDefault(offer.Spell.Id) + 1, off.Run.Collection[offer.Spell.Id]);
            Assert.Equal(100000 - offer.Price, off.Run.Gold);
        }

        // Selling the card back is still by free copies: the copy that went into the deck is not for sale, a spare one is.
        Assert.Equal(0, Runs.FreeCopies(on.Run, offer.Spell.Id));
        Assert.Equal(1, Runs.FreeCopies(Bazaar.Buy(run, stock, offer).Run, offer.Spell.Id));
    }

    [Fact]
    public void ABazaarBuy_ThatDoesNotFit_StaysInTheCollection_AndARefusedBuyChangesNothing()
    {
        var run = Fire(level: 12) with { Gold = 100000 };
        var stock = Bazaar.Stock(run, Fx.Node(12, EventKind.Bazaar), Pack);
        var offer = stock.Spells[0];
        int most = DeckRules.CopyLimit(run.Deck!, offer.Spell, RunGear.Limits(run, Pack));
        var full = run with { Deck = WithCopies(run.Deck!, offer.Spell, most) };
        var bought = Bazaar.Buy(full, stock, offer, Pack, addToDeck: true);
        Assert.True(bought.Ok);
        Assert.Equal(most, InDeck(bought.Run, offer.Spell));                                     // the deck is full of it
        Assert.Equal(most + 1, bought.Run.Collection[offer.Spell.Id]);                             // the deck's copies and the bought one

        var poor = Bazaar.Buy(run with { Gold = 0 }, stock, offer, Pack, addToDeck: true);       // no gold: refused, nothing moves
        Assert.False(poor.Ok);
        Assert.Equal(run with { Gold = 0 }, poor.Run);
    }

    [Fact]
    public void AStoryPack_GoesToTheDeckWhenItIsOn_AndToTheCollectionOnlyWhenItIsOff()
    {
        var run = Fire(level: 12);
        var node = Fx.Node(12, EventKind.Mystery, 9);
        int seed = Enumerable.Range(0, 5000).First(s => Stories.For(s).Id == "pirate");          // "pirate" choice 0 is a pack of five
        var on = Stories.Resolve(run, node, Pack, seed, 0, addToDeck: true);
        var off = Stories.Resolve(run, node, Pack, seed, 0);
        Assert.Equal(Rewards.PackSize, on.Cards.Count);
        Assert.Equal(on.Cards.Select(c => c.Id), off.Cards.Select(c => c.Id));                  // the same pack: the setting rolls nothing
        Assert.Equal(Runs.CardsOwned(run) + Rewards.PackSize, Runs.CardsOwned(on.Step.Run));
        Assert.Equal(off.Step.Run.Collection.OrderBy(k => k.Key).ToArray(), on.Step.Run.Collection.OrderBy(k => k.Key).ToArray());
        Assert.True(DeckRules.Count(on.Step.Run.Deck!, false) > DeckRules.Count(run.Deck!, false));      // some went into the deck...
        Assert.Equal(run.Deck, off.Step.Run.Deck);                                                         // CONTROL: ...and none when it is off
    }

    // ---------------------------------------------------------------- helpers ----------------------------------------------------------------

    /// <summary>The deck with exactly this many copies of the card (the others as they were).</summary>
    private static Deck WithCopies(Deck deck, Spell card, int copies) =>
        deck with { Cards = deck.Cards.Where(c => c.SpellId != card.Id).Concat(copies > 0 ? new[] { new DeckCard(card.Id, copies) } : Array.Empty<DeckCard>()).ToArray() };

    /// <summary>A main deck of exactly <paramref name="total"/> cards of the run's school, with as many copies of each as the limits allow and none of <paramref name="except"/>.</summary>
    private static Deck FilledTo(Run run, int total, Spell except)
    {
        var limits = RunGear.Limits(run, Pack);
        var cards = new List<DeckCard>();
        int left = total;
        foreach (var s in Pack.Spells.Where(s => s.SchoolId == run.School && s.GoesInDecks && !s.ItemOnly && s.Family != except.Family && s.Level is >= 1 && s.Level <= run.Level))
        {
            if (left == 0) break;
            int copies = Math.Min(left, Math.Min(2, DeckRules.CopyLimit(run.Deck!, s, limits)));
            cards.Add(new DeckCard(s.Id, copies));
            left -= copies;
        }
        // Not enough fire cards at this level: top up with the copies the limits allow of cards of the pack.
        foreach (var s in Pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && s.Family != except.Family && cards.All(c => c.SpellId != s.Id)))
        {
            if (left == 0) break;
            int copies = Math.Min(left, Math.Min(2, DeckRules.CopyLimit(run.Deck!, s, limits)));
            cards.Add(new DeckCard(s.Id, copies));
            left -= copies;
        }
        Assert.Equal(0, left);
        return run.Deck! with { Cards = cards.ToArray() };
    }

    [Theory]
    [InlineData(true, null, CardDestination.MainDeck)]
    [InlineData(false, null, CardDestination.Collection)]
    [InlineData(true, CardDestination.Treasure, CardDestination.Treasure)]
    [InlineData(true, CardDestination.Collection, CardDestination.Collection)]
    public void ThePlacePickedLast_IsSaved_AndSaysWhereAPageStarts(bool toDeck, CardDestination? last, CardDestination starts)
    {
        Assert.True((new Settings { AddWonCardsToDeck = toDeck, LastCardPlace = last }).Save(_folder));
        var back = Settings.Load(_folder);
        Assert.Equal((toDeck, last, starts), (back.AddWonCardsToDeck, back.LastCardPlace, back.CardPlace));
    }
}
