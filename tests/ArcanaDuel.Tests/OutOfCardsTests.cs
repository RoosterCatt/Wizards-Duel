using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Out of cards is a loss (user ruling 2026-12-09, question ES): a wizard that begins its turn with no card in its hand, none in its main
/// deck and none in its side deck is knocked out. Every test is worked out by hand, every roll is 0.0 (<see cref="ScriptedRandom.AlwaysHit"/>:
/// nothing here depends on a roll), and each rule has a control that fails if the rule breaks.
/// <para>The standard script: the wizard's whole deck is ONE card, Hit. Round 1 its opening hand is [Hit], it casts it (the card lands, goes to the
/// discard pile), and refills nothing. Round 2, at the start of its turn, hand, main and side are all empty.</para>
/// </summary>
public class OutOfCardsTests
{
    private static readonly Spell Hit = new("hit", "hit", "fire", 0, 1.0, new DamageEffect(100));
    private static readonly Spell Kill = new("kill", "kill", "fire", 0, 1.0, new DamageEffect(5000));
    private static readonly Spell Again = new("again", "again", "fire", 0, 1.0, new ReshuffleEffect());
    private static readonly Spell Guard = new("guard", "guard", "life", 0, 1.0, TargetMode.Self, [new GuardianEffect(0.5)]);

    private static Spell Skill(string id) => new(id, id, "fire", 0, 1.0, TargetMode.Self, [new BladeEffect(0.1)]);

    private static CardPiles Piles(Spell[] main, Spell[]? side = null) => new(main, side ?? [], 1);

    private static Combatant Wizard(string name, CardPiles? cards) => new(name, "fire", 1000, cards: cards);

    /// <summary>Casts what its script says, in order, on the target; passes once the script is spent. Only the engine's own call is used.</summary>
    private sealed class Script(params Func<Combatant, CardSelection?, DuelAction>[] turns) : IDuelController
    {
        private int _next;
        public DuelAction SelectAction(DuelState duel, Combatant actor) => throw new InvalidOperationException("The engine calls the other one.");
        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards) =>
            _next < turns.Length ? turns[_next++](actor, cards) : DuelAction.Pass;
    }

    private static Func<Combatant, CardSelection?, DuelAction> CastHand(string id, Combatant target) =>
        (_, cards) => DuelAction.Cast(cards!.Hand.First(c => c.Spell.Id == id), target);

    private static readonly Func<Combatant, CardSelection?, DuelAction> Pass = (_, _) => DuelAction.Pass;

    private static (DuelState Duel, DuelOutcome Outcome, List<DuelEvent> Events) Play(IReadOnlyList<Combatant> a, IReadOnlyList<Combatant> b,
        Dictionary<Combatant, IDuelController> controllers, int rounds, DuelFormat format)
    {
        var duel = new DuelState(a, b);
        var events = new List<DuelEvent>();
        var outcome = new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, controllers, rounds, format, 0, events.Add);
        return (duel, outcome, events);
    }

    /// <summary>One wizard of the standard script against a plain foe that never does anything. The wizard casts its single card at the foe in round 1.</summary>
    private static (DuelState Duel, DuelOutcome Outcome, List<DuelEvent> Events, Combatant Me, Combatant Foe) Solo(CardPiles piles, int rounds, DuelFormat format)
    {
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        var (duel, outcome, events) = Play([me], [foe], new()
        {
            [me] = new Script(CastHand("hit", foe)), [foe] = new Script(),
        }, rounds, format);
        return (duel, outcome, events, me, foe);
    }

    public static TheoryData<DuelFormat> Formats => new(DuelFormat.PvE, DuelFormat.PvPAlternating);

    // ---- the rule ----

    [Theory]
    [MemberData(nameof(Formats))]
    public void A_wizard_with_no_cards_anywhere_at_the_start_of_its_turn_is_out_and_the_duel_is_lost(DuelFormat format)
    {
        var piles = Piles([Hit]);
        var (duel, outcome, events, me, foe) = Solo(piles, 5, format);

        // Round 1: hand [Hit], cast on the foe (100 damage). Round 2: hand, main and side empty at the start of its turn.
        Assert.True(piles.OutOfCards);
        Assert.True(me.IsDefeated);
        Assert.Equal(900, foe.Health);                       // the hit of round 1 and nothing else: the knockout dealt no damage to anybody
        Assert.True(duel.IsOver);
        Assert.Same(duel.TeamB, outcome.Winner);
        Assert.Equal(2, outcome.Rounds);                     // lost at the start of round 2, nothing after it
        Assert.False(outcome.DrawByRoundLimit);

        var mine = events.Where(e => e is DuelEvent.OutOfCards { Combatant: var c } && c == me || e is DuelEvent.Defeated { Combatant: var d } && d == me).ToArray();
        Assert.Equal(2, mine.Length);
        Assert.IsType<DuelEvent.OutOfCards>(mine[0]);        // the cause, then the knockout
        Assert.IsType<DuelEvent.Defeated>(mine[1]);
        Assert.Equal(events.IndexOf(mine[0]) + 1, events.IndexOf(mine[1]));      // nothing in between
        Assert.True(events.IndexOf(mine[0]) > events.FindIndex(e => e is DuelEvent.RoundStarted { Round: 2 }));
        Assert.IsType<DuelEvent.DuelOver>(events[^1]);
        Assert.Empty(events.OfType<DuelEvent.Revived>());
        Assert.DoesNotContain(events.OfType<DuelEvent.Passed>(), p => p.Combatant == me);   // it had no turn: not even a pass
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void CONTROL_one_treasure_card_in_the_side_deck_means_it_is_not_out(DuelFormat format)
    {
        var piles = Piles([Hit], [Skill("treasure")]);
        var (duel, outcome, events, me, _) = Solo(piles, 3, format);

        Assert.Equal((0, 0, 1), (piles.Hand.Count, piles.MainCount, piles.SideCount));
        Assert.False(piles.OutOfCards);
        Assert.False(me.IsDefeated);
        Assert.False(duel.IsOver);
        Assert.True(outcome.DrawByRoundLimit);               // all three rounds were played
        Assert.Empty(events.OfType<DuelEvent.OutOfCards>());
        Assert.Empty(events.OfType<DuelEvent.Defeated>());
        // In rounds 2 and 3 it had a turn and passed for want of a card in hand (it may still draw the treasure card).
        Assert.Equal(2, events.OfType<DuelEvent.Passed>().Count(p => p.Combatant == me && p.Reason == PassReason.NoCards));
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void CONTROL_a_card_still_in_the_main_deck_means_it_is_not_out(DuelFormat format)
    {
        // Eight cards: the opening hand takes seven, one stays in the deck. After the first cast the refill brings it.
        var piles = Piles([Hit, .. Enumerable.Range(1, 7).Select(i => Skill("s" + i))]);
        var (_, outcome, events, me, _) = Solo(piles, 3, format);
        Assert.False(me.IsDefeated);
        Assert.Empty(events.OfType<DuelEvent.OutOfCards>());
        Assert.True(outcome.DrawByRoundLimit);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void CONTROL_a_Reshuffle_in_the_hand_means_it_is_not_out_even_with_nothing_in_the_decks(DuelFormat format)
    {
        // Main deck [Again] only: hand [Again], main and side empty. The hand is not empty, so there is a turn (and a reshuffle possible).
        var piles = Piles([Again]);
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        var (_, outcome, events) = Play([me], [foe], new() { [me] = new Script(), [foe] = new Script() }, 4, format);
        Assert.Equal((1, 0, 0), (piles.Hand.Count, piles.MainCount, piles.SideCount));
        Assert.False(piles.OutOfCards);
        Assert.False(me.IsDefeated);
        Assert.Empty(events.OfType<DuelEvent.OutOfCards>());
        Assert.True(outcome.DrawByRoundLimit);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void A_cast_Reshuffle_brings_the_discards_back_so_the_wizard_plays_on_and_is_out_only_when_they_are_spent_again(DuelFormat format)
    {
        // Deck [Hit, Again]. Round 1 casts Hit (discard [Hit]). Round 2 casts Again: Hit is back in the main deck, Again is out for good.
        // Round 3 the hand is refilled with Hit: a turn, cast. Round 4, at the start of its turn: nothing in hand, main or side: out.
        var piles = Piles([Hit, Again]);
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        var (duel, outcome, events) = Play([me], [foe], new()
        {
            [me] = new Script(CastHand("hit", foe), CastHand("again", me), CastHand("hit", foe)), [foe] = new Script(),
        }, 10, format);

        Assert.Single(events.OfType<DuelEvent.Reshuffled>());
        Assert.Equal(800, foe.Health);                                           // Hit landed in rounds 1 and 3
        Assert.True(me.IsDefeated);
        Assert.Equal(4, outcome.Rounds);                                         // out at the start of round 4, not before
        var out_ = Assert.Single(events.OfType<DuelEvent.OutOfCards>());
        Assert.Same(me, out_.Combatant);
        Assert.Equal(4, events.Take(events.IndexOf(out_)).OfType<DuelEvent.RoundStarted>().Count());     // four rounds had started when it fell
        Assert.Same(duel.TeamB, outcome.Winner);
    }

    // ---- who it never touches ----

    [Theory]
    [MemberData(nameof(Formats))]
    public void CONTROL_a_creature_without_a_hand_is_never_out_however_long_it_goes_on(DuelFormat format)
    {
        // The foe has no piles at all (Cards is null). The wizard has a hand to keep the duel going: eight cards, kept (it passes).
        var piles = Piles(Enumerable.Range(1, 8).Select(i => Skill("s" + i)).ToArray());
        var (me, foe) = (Wizard("me", piles), Wizard("foe", null));
        Assert.Null(foe.Cards);
        var (duel, outcome, events) = Play([me], [foe], new() { [me] = new Script(), [foe] = new Script() }, 6, format);
        Assert.False(foe.IsDefeated);
        Assert.False(duel.IsOver);
        Assert.True(outcome.DrawByRoundLimit);
        Assert.Empty(events.OfType<DuelEvent.OutOfCards>());
        Assert.Equal(6, events.OfType<DuelEvent.Passed>().Count(p => p.Combatant == foe));     // it had every one of its turns
    }

    [Fact]
    public void CONTROL_a_minion_has_no_hand_and_is_never_out_it_plays_its_whole_list()
    {
        // The wizard casts a minion card in round 1 and keeps six more cards so it is never out itself. The minion comes, acts, and leaves when its list is done.
        var summon = SampleContent.StarterPack.Spells.First(s => s.Summons.Any() && s.VersionOf is null && !s.IsX && s.ShadowPips == 0
            && !s.Id.Contains("moths") && !s.Id.Contains("grandma") && s.Mode == TargetMode.Self);
        var piles = new CardPiles([summon, .. Enumerable.Range(1, 6).Select(i => Skill("s" + i))], [], 100);
        var (me, foe) = (new Combatant("me", summon.SchoolId, 50000, startingPips: 7, cards: piles) { Level = 100 }, new Combatant("foe", "ice", 50000) { Level = 100 });
        var (_, _, events) = Play([me], [foe], new()
        {
            [me] = new Script((_, c) => DuelAction.Cast(c!.Hand.First(x => x.Spell.Id == summon.Id), me)), [foe] = new Script(),
        }, 12, DuelFormat.PvE);

        var came = Assert.Single(events.OfType<DuelEvent.MinionCame>());
        Assert.Null(came.Minion.Cards);
        Assert.Contains(events.OfType<DuelEvent.SpellCast>(), c => c.Result.Caster == came.Minion);      // it took turns of its own with nothing in hand
        Assert.DoesNotContain(events.OfType<DuelEvent.OutOfCards>(), e => e.Combatant == came.Minion);
        Assert.DoesNotContain(events.OfType<DuelEvent.OutOfCards>(), e => e.Combatant == me);
    }

    // ---- teams ----

    [Theory]
    [MemberData(nameof(Formats))]
    public void In_a_team_duel_one_wizard_running_out_does_not_end_the_duel_the_teammate_plays_on(DuelFormat format)
    {
        // Team A: runner (deck [Hit]) and keeper (eight cards, it casts one in each of the first three rounds). Team B: one plain foe.
        var runner = Wizard("runner", Piles([Hit]));
        var keeper = Wizard("keeper", Piles([Hit, Hit, .. Enumerable.Range(1, 6).Select(i => Skill("s" + i))]));
        var foe = Wizard("foe", null);
        var (duel, outcome, events) = Play([runner, keeper], [foe], new()
        {
            [runner] = new Script(CastHand("hit", foe)),
            [keeper] = new Script(Pass, CastHand("hit", foe), CastHand("hit", foe)),
            [foe] = new Script(),
        }, 4, format);

        Assert.True(runner.IsDefeated);
        Assert.Same(runner, Assert.Single(events.OfType<DuelEvent.OutOfCards>()).Combatant);
        Assert.False(keeper.IsDefeated);
        Assert.False(duel.IsOver);                           // the team is not wiped: one wizard stands
        Assert.Null(outcome.Winner);
        Assert.True(outcome.DrawByRoundLimit);               // all four rounds were played with the keeper in them
        Assert.Equal(4, outcome.Rounds);
        Assert.Equal(700, foe.Health);                       // the runner's Hit (round 1) and the keeper's two (rounds 2 and 3)
        Assert.Contains(events.OfType<DuelEvent.SpellCast>().Select(c => c.Result.Caster), c => c == keeper);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void CONTROL_when_every_wizard_of_a_team_runs_out_the_other_team_wins(DuelFormat format)
    {
        var (a, b) = (Wizard("a", Piles([Hit])), Wizard("b", Piles([Hit])));
        var foe = Wizard("foe", null);
        var (duel, outcome, events) = Play([a, b], [foe], new()
        {
            [a] = new Script(CastHand("hit", foe)), [b] = new Script(CastHand("hit", foe)), [foe] = new Script(),
        }, 5, format);
        Assert.True(a.IsDefeated && b.IsDefeated);
        Assert.Equal(2, events.OfType<DuelEvent.OutOfCards>().Count());
        Assert.True(duel.IsOver);
        Assert.Same(duel.TeamB, outcome.Winner);
        Assert.Equal(2, outcome.Rounds);
    }

    // ---- the guardian ----

    /// <summary>The wizard's deck is [Guard] alone (or with seven more cards, for the control), so round 1 it raises a guardian on itself; an ally and a foe make the rest of the duel go on around it.</summary>
    private static (List<DuelEvent> Events, Combatant Me, Combatant Ally) GuardianDuel(DuelFormat format, bool foeKillsItInRound1, bool moreCards = false)
    {
        var me = Wizard("me", Piles(moreCards ? [Guard, .. Enumerable.Range(1, 7).Select(i => Skill("g" + i))] : [Guard]));
        Func<Combatant, CardSelection?, DuelAction> kill = (_, _) => DuelAction.Cast(Kill, me);
        var ally = Wizard("ally", Piles([Hit, .. Enumerable.Range(1, 7).Select(i => Skill("s" + i))]));
        var foe = Wizard("foe", null);
        var (_, _, events) = Play([me, ally], [foe], new()
        {
            [me] = new Script(CastHand("guard", me)),
            [ally] = new Script(Pass, CastHand("hit", foe)),     // round 2: a cast, so every result is told and the guardians checked
            [foe] = new Script(foeKillsItInRound1 ? kill : Pass),
        }, 3, format);
        return (events, me, ally);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void CONTROL_a_guardian_does_bring_back_a_wizard_that_is_beaten_in_the_ordinary_way(DuelFormat format)
    {
        var (events, me, _) = GuardianDuel(format, foeKillsItInRound1: true, moreCards: true);
        Assert.Contains(events.OfType<DuelEvent.Defeated>(), d => d.Combatant == me);
        Assert.Contains(events.OfType<DuelEvent.Revived>(), r => r.Combatant == me);
        Assert.True(me.Health > 0);
        Assert.Empty(events.OfType<DuelEvent.OutOfCards>());      // it was beaten, it did not run out: it still had no turn to run out on
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void Out_of_cards_is_final_a_guardian_does_not_bring_the_wizard_back(DuelFormat format)
    {
        var (events, me, ally) = GuardianDuel(format, foeKillsItInRound1: false);
        Assert.Same(me, Assert.Single(events.OfType<DuelEvent.OutOfCards>()).Combatant);
        Assert.True(me.IsDefeated);
        Assert.Empty(events.OfType<DuelEvent.Revived>());     // not at the knockout, and not later when the ally's cast was told
        Assert.Contains(events.OfType<DuelEvent.SpellCast>(), c => c.Result.Caster == ally && c.Result.Targets.Count > 0);   // the pass that could have revived it did run
        Assert.Equal(0.0, me.Guardian);
    }
}
