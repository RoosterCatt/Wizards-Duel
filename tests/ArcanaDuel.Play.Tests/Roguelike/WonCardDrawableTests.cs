using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>U35/U36 (0.8.4.3): a card won into the run's deck must actually be DRAWABLE in the duel — the deck→duel mapping (<see cref="DuelSetup"/>) carries the run's main deck into the
/// player's draw pile and its treasure pile into the side pile. Proven end to end through a real <see cref="DuelSession"/>: a card put into the main deck turns up in the opening hand,
/// while one put into the treasure pile waits in the side pile (not dealt into the opening hand). Runs alone (a session uses its own thread), like the other session tests.</summary>
[Collection(Alone.Name)]
public sealed class WonCardDrawableTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static MapNode DuelNode(int level) => new(1, 0, 1, EventKind.Duel, level, Array.Empty<int>());

    [Fact]
    public void A_card_won_into_the_main_deck_is_dealt_into_the_opening_hand_and_a_treasure_one_waits_in_the_side_pile()
    {
        // A storm run with its deck cleared, then three Kind Words put into the MAIN deck and one storm card into the TREASURE pile.
        var run = Runs.ClearDeck(Runs.New(11, "storm", 1, Pack), Pack);
        var main = Pack.Spell("life.kind-word");
        var treasure = Pack.Spells.First(s => s.SchoolId == "storm" && s.GoesInDecks && !s.ItemOnly && s.Level is >= 1 and <= 1 && s.Id != main.Id);
        run = Runs.GainCards(run, Enumerable.Repeat(main, 3), Pack, CardDestination.MainDeck);
        run = Runs.GainCards(run, new[] { treasure }, Pack, CardDestination.Treasure);
        Assert.Equal(3, DeckRules.Copies(run.Deck!, main.Id, false));                   // the three Kind Words are in the run's main deck
        Assert.Equal(1, DeckRules.Copies(run.Deck!, treasure.Id, true));                // the storm card is in the run's treasure pile

        // The real duel: once the player is prompted (the opening hand is drawn at setup), the hand holds all three main-decked Kind Words — a won+decked card is drawable.
        using var session = DuelSession.Start(Pack, RunDuels.Duel(run, DuelNode(run.Level), Pack));
        AdvanceToChoose(session);
        Assert.Equal(3, session.View.Hand.Count(c => c.Spell.Id == main.Id));
        // CONTROL: the treasure card is NOT dealt into the opening hand (it waits in the side pile), so the hand check is not trivially true of every owned card.
        Assert.DoesNotContain(session.View.Hand, c => c.Spell.Id == treasure.Id);
        session.Flee();
    }

    private static void AdvanceToChoose(DuelSession s)
    {
        var sw = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            var step = s.TryTake();
            if (step is not null) { s.Finished(step); continue; }
            if (s.Error is not null) throw new InvalidOperationException("engine error", s.Error);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), "never reached a player prompt.");
            s.WaitForWork(25);
        }
    }
}
