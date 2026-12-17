using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Play.Tests;

/// <summary>Out of cards is a loss (user 2026-12-09, ES), seen from the Play layer: a real duel through <see cref="DuelSession"/> that ends on it,
/// its steps, its words in the log, and what the duel record counts.</summary>
public sealed class OutOfCardsPlayTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>One free card of the school (no pips asked), once. Round 1 the opening hand is that card, it is cast, and round 2 nothing is left anywhere.</summary>
    private static Deck OneCardDeck(int copies = 1) =>
        new("tiny", "Tiny", "fire", [new DeckCard("fire.kindled-snare", copies)]) { MaxCopies = 10 };

    private static (List<DuelStep> Steps, DuelStep.DuelOver Over, DuelRecord? Record, Seat Own) Played(Deck deck, int seed, DuelFormat format)
    {
        var choices = new DuelChoices
        {
            Format = format, SideSize = 1, Seed = seed, Difficulty = Difficulty.Easy, PlayerSchool = "fire", OpponentSchool = "life",
            Decks = new Dictionary<string, Deck> { ["fire"] = deck },
        };
        using var session = DuelSession.Start(Pack, choices);
        var tally = new DuelTally(session.Plan, session.Own);
        var steps = new List<DuelStep>();
        var over = new AutoPlayer(session, AutoPlayer.Policy.Sensible, seed).Run(TimeSpan.FromSeconds(20), s => { steps.Add(s); tally.Add(s); });
        return (steps, over, tally.Finished, session.Own);
    }

    [Fact]
    public void A_player_who_runs_out_of_cards_loses_with_the_steps_the_log_and_the_record_of_a_knockout()
    {
        var (steps, over, record, own) = Played(OneCardDeck(), seed: 1, DuelFormat.PvE);

        var at = steps.FindIndex(s => s is DuelStep.OutOfCards);
        Assert.True(at >= 0, "no OutOfCards step: the rule did not fire");
        Assert.Equal(own, ((DuelStep.OutOfCards)steps[at]).Seat);
        Assert.Equal(own, Assert.IsType<DuelStep.Defeated>(steps[at + 1]).Seat);      // the knockout comes right behind it
        Assert.Equal(1, over.Winner);                          // the other side wins
        Assert.Equal(2, over.Rounds);                          // round 1 cast the one card; round 2 began with nothing left
        Assert.Equal(new[] { " has run out of cards." }, steps[at].Log.Single().Parts.Select(p => p.Text).Skip(1));      // after the name, in the duel log
        Assert.Contains(steps[at].Log, l => l.Parts.Any(p => p.Text == " has run out of cards."));

        // The record: a loss and one time down (like any knockout), and nobody on the other side is credited with a knockout for it.
        Assert.NotNull(record);
        Assert.Equal(DuelResult.Lost, record!.Result);
        Assert.Equal(1, record.TimesDown);
        Assert.Equal(0, record.Knockouts);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 4)]
    public void CONTROL_each_card_in_the_deck_gives_the_wizard_one_more_round(int copies, int roundItFalls)
    {
        // The wizard casts one card a round, so N cards means N turns with a card and the knockout at the start of round N + 1: not sooner.
        var (steps, over, _, _) = Played(OneCardDeck(copies), seed: 1, DuelFormat.PvE);
        Assert.Single(steps.OfType<DuelStep.OutOfCards>());
        Assert.Equal(roundItFalls, over.Rounds);
        Assert.Equal(1, over.Winner);
    }
}
