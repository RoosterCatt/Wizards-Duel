using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// P1 note 5 (user 2026-12-09): a Clear button that resets the deck to 0 cards. The rules the screens ask for: <see cref="Runs.ClearDeck"/> (main, treasure and item cards; in a run the
/// cards go back to the collection and nothing is lost), <see cref="DeckRules.Clear"/> for an ordinary saved deck, and the guard that a run fight never starts with an empty deck
/// (<see cref="Runs.WhyNoFight"/>): out of cards is a loss, so that fight would be lost on the first turn. Worked by hand from the card file's start deck and start gear set.
/// </summary>
public class ClearDeckTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>A fire wizard on floor 2 (level 50, the plain universal level 50 set worn: a wand with item cards, an amulet with two), a deck with main cards and 3 treasure cards.</summary>
    private static Run Geared()
    {
        var run = Runs.New(7, "fire", 2, Pack);
        var treasure = run.Deck!.Cards[0].SpellId;
        return run with { Deck = run.Deck with { SideCards = new[] { new DeckCard(treasure, 3) } } };
    }

    [Fact]
    public void A_saved_deck_cleared_has_no_main_and_no_treasure_cards_and_keeps_its_name_school_and_limits()
    {
        var deck = Geared().Deck! with { Name = "My fire deck", MaxCards = 33, FirstPipSchool = "fire" };
        Assert.True(DeckRules.Count(deck, false) > 0 && DeckRules.Count(deck, true) == 3);      // CONTROL: there was something to clear

        var cleared = DeckRules.Clear(deck);
        Assert.Equal((0, 0), (DeckRules.Count(cleared, false), DeckRules.Count(cleared, true)));
        Assert.Equal(("My fire deck", "fire", 33, "fire", deck.Id), (cleared.Name, cleared.School, cleared.MaxCards, cleared.FirstPipSchool, cleared.Id));
        Assert.True(DeckRules.Count(deck, false) > 0);                                           // the deck it came from is a record: untouched
        Assert.Equal(0, DeckRules.Count(DeckRules.Clear(cleared), false));                       // clearing an empty deck is no harm
    }

    [Fact]
    public void A_run_cleared_empties_main_treasure_and_item_cards_keeps_the_gear_worn_and_every_card_goes_back_to_the_collection()
    {
        var run = Geared();
        var main = run.Deck!.Cards;
        string owned = main[0].SpellId;                                                           // owned 9 times, 2 or more in the deck: must stay 9, not 9 + deck
        run = run with { Collection = new Dictionary<string, int> { [owned] = 9, ["spell.not.in.the.deck"] = 2 } };
        int itemBefore = RunGear.ItemCards(run, Pack).Sum(i => i.Copies);
        Assert.True(itemBefore > 0 && RunGear.Worn(run, Pack).Any(g => g.ItemCards.Count > 0));   // CONTROL: item cards were there
        var wornBefore = run.GearWorn.Count;

        var after = Runs.ClearDeck(run, Pack);

        Assert.Equal((0, 0), (DeckRules.Count(after.Deck!, false), DeckRules.Count(after.Deck!, true)));
        Assert.Empty(RunGear.ItemCards(after, Pack));                                             // the item cards left the deck (switched off)...
        Assert.True(Runs.DeckIsEmpty(after, Pack));                                               // ...so nothing would be dealt: the fight guard still sees an empty deck
        Assert.All(run.GearWorn.Where(id => Pack.GearById(id).ItemCards.Count > 0), id => Assert.Contains(id, after.GearWorn));   // ...but the pieces that bring them stay WORN (user 2026-12-18)
        Assert.Equal(run.GearWorn, after.GearWorn);
        Assert.Equal(wornBefore, after.GearWorn.Count);
        Assert.Equal(run.GearBag, after.GearBag);                                                 // and nothing moved to the bag
        Assert.Equal((run.GearHealth, run.Health), (after.GearHealth, after.Health));             // with the health the gear gives
        var sources = RunGear.ItemCardSources(after, Pack);
        Assert.NotEmpty(sources);                                                                 // the cards are still listed, to switch back on...
        Assert.All(sources, s => Assert.Contains(RunGear.ItemKey(s.Piece.Id, s.Spell.Id), after.ItemCardsOff));   // ...each one of them off
        Assert.Empty(run.ItemCardsOff);                                                           // CONTROL: none was off before Clear

        // Nothing is lost: each card of the old deck (main and treasure) is owned at least as many times as it was in the deck; a card owned more times stays at what it was.
        foreach (var id in main.Concat(run.Deck.SideCards).Select(c => c.SpellId).Distinct())
        {
            int inDeck = DeckRules.Copies(run.Deck, id, false) + DeckRules.Copies(run.Deck, id, true);
            Assert.True(after.Collection[id] >= inDeck, $"{id}: owned {after.Collection[id]}, was in the deck {inDeck}");
        }
        Assert.Equal(9, after.Collection[owned]);                                                 // CONTROL: no double count of a card that was owned already
        Assert.Equal(2, after.Collection["spell.not.in.the.deck"]);                               // and a card that was never in the deck is as it was
        var pool = Runs.DeckPool(after, after.Deck!);
        Assert.All(main, c => Assert.True(pool[c.SpellId] >= c.Copies));                          // and the editor can put every one of them back
        Assert.Equal(("fire", run.Deck.Id, run.Deck.Name), (after.Deck!.School, after.Deck.Id, after.Deck.Name));
        Assert.Equal(run.Level, after.Level);                                                     // the run is the run: level, map, gold are as they were
        Assert.Equal(run.Gold, after.Gold);
    }

    [Fact]
    public void Clearing_a_run_with_no_deck_of_its_own_gives_an_empty_one_and_a_gearless_run_wears_nothing_off()
    {
        var bare = Runs.New(5, "fire", 1, Pack) with { Deck = null };                             // floor 1: no gear
        Assert.Empty(bare.GearWorn);
        var cleared = Runs.ClearDeck(bare, Pack);
        Assert.NotNull(cleared.Deck);
        Assert.Equal(0, DeckRules.Count(cleared.Deck!, false));
        Assert.Equal("fire", cleared.Deck!.School);
        Assert.Empty(cleared.GearWorn);
    }

    [Fact]
    public void DeckIsEmpty_means_no_main_no_treasure_and_no_item_card()
    {
        var run = Geared();
        Assert.False(Runs.DeckIsEmpty(run, Pack));                                               // CONTROL: a deck with cards
        var noMain = run with { Deck = run.Deck! with { Cards = Array.Empty<DeckCard>() } };
        Assert.False(Runs.DeckIsEmpty(noMain, Pack));                                            // only treasure cards (and item cards) left: it can fight
        var onlyItems = run with { Deck = DeckRules.Clear(run.Deck!) };
        Assert.False(Runs.DeckIsEmpty(onlyItems, Pack));                                         // the wand's and the amulet's item cards are cards
        Assert.True(Runs.DeckIsEmpty(Runs.ClearDeck(run, Pack), Pack));                          // the cleared run: nothing anywhere
        var floor1 = Runs.New(5, "fire", 1, Pack);
        Assert.False(Runs.DeckIsEmpty(floor1, Pack));
        Assert.True(Runs.DeckIsEmpty(floor1 with { Deck = DeckRules.Clear(floor1.Deck!) }, Pack));
        Assert.False(Runs.DeckIsEmpty(floor1 with { Deck = null }, Pack));                       // no deck of its own: a ready-made one is dealt
    }

    [Fact]
    public void A_cleared_run_cannot_start_a_fight_and_says_why_but_can_still_visit_a_bazaar_a_campfire_a_chest_or_a_story()
    {
        int fights = 0, calm = 0, mysteryFights = 0, mysteryCalm = 0;
        for (int seed = 1; seed <= 40; seed++)
        {
            var run = Runs.New(seed, "fire", 1, Pack);
            var cleared = Runs.ClearDeck(run, Pack);
            foreach (var node in run.Map.Nodes)
            {
                string? why = Runs.WhyNoFight(cleared, node, Pack);
                Assert.Null(Runs.WhyNoFight(run, node, Pack));                                    // CONTROL: with its deck the same run may enter every node
                bool fight = node.Kind switch
                {
                    EventKind.Duel or EventKind.PvPDuel or EventKind.Boss or EventKind.Dungeon => true,
                    EventKind.Mystery => Runs.LeadsToFight(run, node),
                    _ => false,
                };
                Assert.Equal(fight, why is not null);
                if (why is not null) Assert.Equal(Runs.EmptyDeckWhy, why);
                if (fight) fights++; else calm++;
                if (node.Kind == EventKind.Mystery) { if (fight) mysteryFights++; else mysteryCalm++; }
            }
        }
        Assert.True(fights > 100 && calm > 50, $"{fights} fights, {calm} calm nodes: the sample must have both");
        Assert.True(mysteryFights > 0 && mysteryCalm > 0, $"mystery nodes: {mysteryFights} fights, {mysteryCalm} calm: the sample must have both");
    }

    [Fact]
    public void Why_the_guard_is_there_an_empty_deck_loses_the_fight_on_the_first_turn_and_a_deck_with_cards_does_not()
    {
        foreach (bool cleared in new[] { true, false })
        {
            var run = Runs.New(5, "fire", 1, Pack);
            if (cleared) run = Runs.ClearDeck(run, Pack);
            var node = Runs.NextNodes(run).First(n => n.Kind == EventKind.Duel);
            using var session = DuelSession.Start(Pack, RunDuels.Duel(run, node, Pack));
            var steps = new List<DuelStep>();
            new AutoPlayer(session, AutoPlayer.Policy.Sensible, 3).Run(TimeSpan.FromSeconds(30), steps.Add);
            Assert.Equal(cleared, steps.OfType<DuelStep.OutOfCards>().Any(o => o.Seat == new Seat(0, 0)));
            if (cleared) Assert.Equal(1, steps.OfType<DuelStep.DuelOver>().Single().Rounds);      // lost in round 1, before it ever cast
        }
    }
}
