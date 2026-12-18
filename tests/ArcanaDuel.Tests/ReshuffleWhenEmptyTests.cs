using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// N-duel item 13 (user ruling 2026-12-18, N-q5): in a roguelike fight an ENEMY wizard whose deck runs dry shuffles its discard pile back into its main deck and is never
/// knocked out for running out; a player keeps today's rule (out of cards = out of the duel). The flag is <see cref="CardPiles.ReshuffleWhenEmpty"/> (set by the plan's
/// <c>SeatPlan.ReshuffleWhenEmpty</c>; the plan wiring is <c>RunReshuffleEnemyTests</c> in the Play tests). Every test is worked out by hand with the exact rolls, and each
/// rule has a CONTROL (the same duel with the flag off) that fails if the flag is what changed it.
/// <para>Roll facts used below (read from CardPiles / TurnResolver): a draw takes one roll per card, index = (int)(roll * cards left), EXCEPT a refill that takes everything that is
/// left of the main deck (no roll); <see cref="CardPiles"/>.Reshuffle moves the discard pile to the END of the main deck and rolls nothing; every cast rolls exactly once
/// (accuracy, 1.0 here so any roll below 1 lands); a fixed-damage Hit rolls nothing else.</para>
/// </summary>
public class ReshuffleWhenEmptyTests
{
    private static Spell C(int i) => new($"c{i}", $"c{i}", "fire", 0, 1.0, new DamageEffect(100));
    private static readonly Spell Hit = new("hit", "hit", "fire", 0, 1.0, new DamageEffect(100));
    private static readonly Spell Again = new("again", "again", "fire", 0, 1.0, new ReshuffleEffect());

    private static Combatant Wizard(string name, CardPiles? cards) => new(name, "fire", 100000, cards: cards);

    /// <summary>Casts what its script says, in order, on the target (a card id missing from the hand throws: the test fails); passes once the script is spent.</summary>
    private sealed class Script(params Func<Combatant, CardSelection?, DuelAction>[] turns) : IDuelController
    {
        private int _next;
        public DuelAction SelectAction(DuelState duel, Combatant actor) => throw new InvalidOperationException("The engine calls the other one.");
        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards) =>
            _next < turns.Length ? turns[_next++](actor, cards) : DuelAction.Pass;
    }

    private static Func<Combatant, CardSelection?, DuelAction> CastHand(string id, Combatant target) =>
        (_, cards) => DuelAction.Cast(cards!.Hand.First(c => c.Spell.Id == id), target);

    private static Func<Combatant, CardSelection?, DuelAction> CastFirst(Combatant target) =>
        (_, cards) => DuelAction.Cast(cards!.Hand.First(), target);

    /// <summary>Hands out scripted values, then fails; logs every roll so a test can compare the exact roll sequences of two duels.</summary>
    private sealed class Dice(IRandom inner) : IRandom
    {
        public List<double> Log { get; } = new();
        public double NextDouble() { double v = inner.NextDouble(); Log.Add(v); return v; }
    }

    private static string Ids(IEnumerable<Card> cards) => string.Join(" ", cards.Select(c => c.Spell.Id));

    private static (DuelState Duel, DuelOutcome Outcome, List<DuelEvent> Events) Play(Combatant me, Combatant foe, IDuelController mine, IRandom rng, int rounds, DuelFormat format)
    {
        var duel = new DuelState([me], [foe]);
        var events = new List<DuelEvent>();
        var outcome = new DuelEngine(rng).Run(duel, new Dictionary<Combatant, IDuelController> { [me] = mine, [foe] = new Script() }, rounds, format, 0, events.Add);
        return (duel, outcome, events);
    }

    public static TheoryData<DuelFormat> Formats => new(DuelFormat.PvE, DuelFormat.PvPAlternating);

    // ---- the rule: a one-card deck ----

    [Theory]
    [MemberData(nameof(Formats))]
    public void A_flagged_enemy_with_one_card_reshuffles_it_every_round_and_is_never_out(DuelFormat format)
    {
        // Deck [Hit]. Hand [Hit] after the deal; it casts Hit (100 damage) every round. After each cast main, hand and side are empty and the discard pile is [Hit]:
        // today that is "out of cards" at the next turn. Flagged, the discard comes back (Reshuffle: no roll), the refill takes the one card left (no roll): a cast every round.
        var piles = new CardPiles([Hit], [], 1) { ReshuffleWhenEmpty = true };
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        var dice = new Dice(ScriptedRandom.AlwaysHit);
        var (duel, outcome, events) = Play(me, foe, new Script(Enumerable.Repeat(CastFirst(foe), 5).ToArray()), dice, 5, format);

        Assert.False(me.IsDefeated);
        Assert.False(duel.IsOver);
        Assert.True(outcome.DrawByRoundLimit);
        Assert.Equal(5, outcome.Rounds);                                   // all five rounds were played
        Assert.Equal(100000 - 500, foe.Health);                            // a Hit landed in every round
        Assert.Empty(events.OfType<DuelEvent.OutOfCards>());
        Assert.Empty(events.OfType<DuelEvent.Defeated>());
        Assert.Equal(5, events.OfType<DuelEvent.SpellCast>().Count(c => c.Result.Caster == me));
        Assert.Equal(5, dice.Log.Count);                                   // exactly one roll per cast (the accuracy roll): the reshuffle and the one-card draw rolled nothing
        Assert.False(piles.OutOfCards);                                    // after its last cast the discard pile holds the card (PvE) or the hand does (PvP): not out either way
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void CONTROL_the_same_duel_with_the_flag_off_is_knocked_out_for_running_out(DuelFormat format)
    {
        // Identical deck, script and dice; only the flag differs. Round 1 Hit is cast; round 2 starts with nothing in hand, main or side: out (today's rule).
        var piles = new CardPiles([Hit], [], 1);
        Assert.False(piles.ReshuffleWhenEmpty);                            // the default is today's rule
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        var dice = new Dice(ScriptedRandom.AlwaysHit);
        var (duel, outcome, events) = Play(me, foe, new Script(Enumerable.Repeat(CastFirst(foe), 5).ToArray()), dice, 5, format);

        Assert.True(me.IsDefeated);
        Assert.True(duel.IsOver);
        Assert.Equal(2, outcome.Rounds);
        Assert.Equal(100000 - 100, foe.Health);                            // only the round-1 Hit
        var out_ = Assert.Single(events.OfType<DuelEvent.OutOfCards>());
        Assert.Same(me, out_.Combatant);
        Assert.Single(events.OfType<DuelEvent.Defeated>());
        Assert.Single(dice.Log);                                           // the one accuracy roll of round 1, nothing else
        Assert.True(piles.OutOfCards);                                     // and its discard pile was not empty: the flag, not the pile, made the difference
        Assert.Equal("hit", Ids(piles.DiscardPile));
    }

    // ---- the draw goes through the duel's dice ----

    [Fact]
    public void The_reshuffled_cards_are_drawn_with_the_duel_dice_like_any_draw()
    {
        // PvE, flagged enemy, deck c1..c8, scripted dice. Hand-worked, in the order the engine rolls:
        //   deal (setup S3): hand empty, main 8, room 7 -> 7 draws, roll 0.0 each = index 0 each: hand c1..c7, main [c8].              rolls 1-7: 0 0 0 0 0 0 0
        //   round 1: its refill adds nothing (hand full). It casts c1 (accuracy roll).                                                    roll 8: 0.0   discard [c1]
        //   round 2: refill: main [c8] is not dry, room 1 = all of the main deck: no roll, hand c2..c8. It casts c2 (accuracy).         roll 9: 0.0   discard [c1 c2]
        //   round 3: refill: main is dry, discard [c1 c2], room 1: Reshuffle (no roll) -> main [c1 c2]; a draw of ONE of two cards: roll 10: 0.75 -> index (int)(0.75*2)=1 = c2.
        //            Hand c3..c8 c2. It casts c2 - a card that is only in its hand because the 0.75 chose it (accuracy).                  roll 11: 0.0   main [c1], discard [c2]
        var script = new[] { 0, 0, 0, 0, 0, 0, 0, 0.0, 0.0, 0.75, 0.0 };
        var scripted = new ScriptedRandom(script);
        var dice = new Dice(scripted);
        var piles = new CardPiles(Enumerable.Range(1, 8).Select(C).ToArray(), [], 1) { ReshuffleWhenEmpty = true };
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        var (_, outcome, events) = Play(me, foe, new Script(CastHand("c1", foe), CastHand("c2", foe), CastHand("c2", foe)), dice, 3, DuelFormat.PvE);

        Assert.Equal(script, dice.Log);                                    // exactly these 11 rolls, in this order
        Assert.Equal(0, scripted.Remaining);                               // none added, none dropped
        Assert.False(me.IsDefeated);
        Assert.True(outcome.DrawByRoundLimit);
        Assert.Equal(100000 - 300, foe.Health);                            // c1, c2, c2: the third cast needed the reshuffled draw to have picked c2
        Assert.Equal("c3 c4 c5 c6 c7 c8", Ids(piles.Hand));
        Assert.Equal(1, piles.MainCount);                                  // c1 is the one card left in the main deck
        Assert.Equal("c2", Ids(piles.DiscardPile));
        var third = events.OfType<DuelEvent.CardsDrawn>().Where(e => e.Combatant == me).ToArray();
        Assert.Equal("c2", Ids(third[^1].Cards));                          // the round-3 refill drew exactly c2
        Assert.Empty(events.OfType<DuelEvent.OutOfCards>());
    }

    [Fact]
    public void CONTROL_the_draw_roll_picks_the_card_a_different_roll_picks_the_other()
    {
        // Same duel, but the round-3 draw roll is 0.25 -> index (int)(0.25*2)=0 = c1. Its script casts c2, which is then NOT in the hand (c2 stays in the main deck):
        // the hand's cast fails. This proves it is the duel's roll that decides the reshuffled draw, not the flag's own order.
        var scripted = new ScriptedRandom(0, 0, 0, 0, 0, 0, 0, 0.0, 0.0, 0.25, 0.0);
        var dice = new Dice(scripted);
        var piles = new CardPiles(Enumerable.Range(1, 8).Select(C).ToArray(), [], 1) { ReshuffleWhenEmpty = true };
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        Assert.Throws<InvalidOperationException>(() =>                      // "Sequence contains no matching element": c2 was not drawn
            Play(me, foe, new Script(CastHand("c1", foe), CastHand("c2", foe), CastHand("c2", foe)), dice, 3, DuelFormat.PvE));
        Assert.Equal(10, dice.Log.Count);                                  // it stopped right after the round-3 draw roll (0.25), before the third cast's accuracy roll
        Assert.Equal(0.25, dice.Log[^1]);
        Assert.Equal("c3 c4 c5 c6 c7 c8 c1", Ids(piles.Hand));            // the 0.25 drew c1
    }

    // ---- truly out is still out ----

    [Theory]
    [MemberData(nameof(Formats))]
    public void A_flagged_enemy_with_nothing_left_anywhere_discard_included_is_still_out(DuelFormat format)
    {
        // Deck [Again] (a Reshuffle card): round 1 it casts it; a cast Reshuffle goes out of the duel for good and the discard pile was empty, so main, hand, side AND discard
        // are all empty at the next turn. The flag only keeps a wizard that still has a discard pile to bring back.
        var piles = new CardPiles([Again], [], 1) { ReshuffleWhenEmpty = true };
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        var (duel, outcome, events) = Play(me, foe, new Script(CastHand("again", me)), ScriptedRandom.AlwaysHit, 5, format);

        Assert.Empty(piles.DiscardPile);
        Assert.True(piles.OutOfCards);
        Assert.True(me.IsDefeated);
        Assert.True(duel.IsOver);
        Assert.Equal(2, outcome.Rounds);
        Assert.Same(me, Assert.Single(events.OfType<DuelEvent.OutOfCards>()).Combatant);
    }

    // ---- the out-of-cards test itself (a hand emptied by its own planning, before the turn) ----

    private static Func<Combatant, CardSelection?, DuelAction> DiscardHandThenPass() =>
        (_, cards) => { foreach (var card in cards!.Hand) cards.Discard(card); return DuelAction.Pass; };

    [Fact]
    public void A_flagged_enemy_that_discards_its_whole_hand_while_planning_is_not_out_at_its_turn_and_draws_it_back_next_round()
    {
        // PvE, deck [Hit]. Round 1 it plans a discard of its only card: at its turn the hand, main and side are empty but the discard pile holds Hit. Flagged: not out, it
        // passes. Round 2's refill reshuffles Hit back (no roll), draws it (all of the main deck: no roll) and it casts it: one roll in the whole duel (the accuracy).
        var piles = new CardPiles([Hit], [], 1) { ReshuffleWhenEmpty = true };
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        var dice = new Dice(ScriptedRandom.AlwaysHit);
        var (_, outcome, events) = Play(me, foe, new Script(DiscardHandThenPass(), CastFirst(foe)), dice, 2, DuelFormat.PvE);

        Assert.False(me.IsDefeated);
        Assert.Empty(events.OfType<DuelEvent.OutOfCards>());
        Assert.True(outcome.DrawByRoundLimit);
        Assert.Equal(100000 - 100, foe.Health);                            // the round-2 cast of the card that came back
        Assert.Single(dice.Log);
    }

    [Fact]
    public void CONTROL_the_same_discard_with_the_flag_off_knocks_the_wizard_out_at_that_turn()
    {
        var piles = new CardPiles([Hit], [], 1);
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        var dice = new Dice(ScriptedRandom.AlwaysHit);
        var (_, outcome, events) = Play(me, foe, new Script(DiscardHandThenPass(), CastFirst(foe)), dice, 2, DuelFormat.PvE);

        Assert.True(me.IsDefeated);
        Assert.Equal(1, outcome.Rounds);                                   // knocked out in round 1, at its own turn
        Assert.Same(me, Assert.Single(events.OfType<DuelEvent.OutOfCards>()).Combatant);
        Assert.Equal(100000, foe.Health);
        Assert.Empty(dice.Log);                                            // it never cast
    }

    // ---- nothing else moves ----

    private static (List<double> Rolls, string Events, string Hand, bool Out) Duel(bool flag, int deck, int rounds)
    {
        var dice = new Dice(new SeededRandom(2026));
        var piles = new CardPiles(Enumerable.Range(1, deck).Select(C).ToArray(), [], 1) { ReshuffleWhenEmpty = flag };
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        var (_, _, events) = Play(me, foe, new Script(Enumerable.Repeat(CastFirst(foe), rounds).ToArray()), dice, rounds, DuelFormat.PvE);
        return (dice.Log, string.Join(",", events.Select(e => e.GetType().Name)), Ids(piles.Hand), piles.OutOfCards);
    }

    [Fact]
    public void A_flagged_enemy_whose_deck_never_runs_dry_rolls_and_plays_exactly_like_an_unflagged_one()
    {
        // 12 cards, four rounds: the deal takes 7 (5 left), then one refill a round (4, 3, 2): the main deck is never dry, the reshuffle branch is never entered.
        var off = Duel(flag: false, deck: 12, rounds: 4);
        var on = Duel(flag: true, deck: 12, rounds: 4);
        Assert.Equal(7 + 4 + 3, off.Rolls.Count);                          // 7 deal draws + 4 accuracy rolls + the round 2, 3 and 4 refills (one card out of several each)
        Assert.Equal(off.Rolls, on.Rolls);                                 // byte-identical dice, in the same order
        Assert.Equal(off.Events, on.Events);                               // the same events, in the same order
        Assert.Equal(off.Hand, on.Hand);
        Assert.False(on.Out);
    }

    [Fact]
    public void CONTROL_once_the_deck_does_run_dry_the_flag_changes_the_dice_and_the_hand()
    {
        // 8 cards, four rounds: round 3's refill finds the main deck dry. Flagged it reshuffles and draws (one more roll); unflagged it does not.
        var off = Duel(flag: false, deck: 8, rounds: 4);
        var on = Duel(flag: true, deck: 8, rounds: 4);
        Assert.NotEqual(off.Rolls, on.Rolls);
        Assert.True(on.Rolls.Count > off.Rolls.Count);
        Assert.NotEqual(off.Hand, on.Hand);
    }
}
