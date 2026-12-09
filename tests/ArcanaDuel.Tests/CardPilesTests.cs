using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Hands, decks, discards, treasure cards, Reshuffle and duel events, one rule per test. Every script lists the exact
/// rolls, and <c>Remaining == 0</c> proves no roll was added or dropped. Expected cards are worked out by hand.
/// </summary>
public class CardPilesTests
{
    // ---- helpers ----

    private static Spell Skill(string id, int pips = 0, double accuracy = 1.0) =>
        new(id, id, "fire", pips, accuracy, TargetMode.Self, new SpellEffect[] { new BladeEffect(0.1) });

    private static readonly Spell Hit = new("hit", "hit", "fire", 0, 1.0, new DamageEffect(100));
    private static readonly Spell Kill = new("kill", "kill", "fire", 0, 1.0, new DamageEffect(5000));
    private static readonly Spell Daze = new("daze", "daze", "fire", 0, 1.0, new StunEffect());
    private static readonly Spell Mend = new("mend", "mend", "fire", 0, 1.0, new HealEffect(500));
    private static readonly Spell Again = new("again", "again", "fire", 0, 1.0, new ReshuffleEffect());

    private static Spell[] Skills(int count, int from = 1) =>
        Enumerable.Range(from, count).Select(i => Skill("s" + i)).ToArray();

    private static CardPiles Piles(Spell[] main, Spell[]? side = null, int level = 1) => new(main, side ?? [], level);

    private static Combatant Wizard(CardPiles? cards, string name = "wizard", int pips = 0) =>
        new(name, "fire", 1000, startingPips: pips, cards: cards);

    private static string Ids(IEnumerable<Card> cards) => string.Join(" ", cards.Select(c => c.Spell.Id));

    /// <summary>Calls a function for each selection, in turn; passes when there are none left.</summary>
    private sealed class Play(params Func<Combatant, CardSelection, DuelAction>[] turns) : IDuelController
    {
        private int _next;
        public DuelAction SelectAction(DuelState duel, Combatant actor) => throw new InvalidOperationException("The engine calls the other one.");
        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards) =>
            _next < turns.Length ? turns[_next++](actor, cards!) : DuelAction.Pass;
    }

    /// <summary>An older controller: it only knows the two-argument call.</summary>
    private sealed class Old(params DuelAction[] actions) : IDuelController
    {
        private int _next;
        public DuelAction SelectAction(DuelState duel, Combatant actor) => _next < actions.Length ? actions[_next++] : DuelAction.Pass;
    }

    private static Func<Combatant, CardSelection, DuelAction> Cast(string id, Combatant? target = null) =>
        (_, cards) => DuelAction.Cast(cards.Hand.First(c => c.Spell.Id == id), target);

    private static readonly Func<Combatant, CardSelection, DuelAction> Pass = (_, _) => DuelAction.Pass;

    /// <summary>Runs wizard (Team A, goes first) against foe and returns the events. Every scripted roll must be used.</summary>
    private static List<DuelEvent> Run(Combatant wizard, IDuelController how, Combatant foe, IDuelController foeHow,
        int rounds = 1, DuelFormat format = DuelFormat.PvE, params double[] rolls)
    {
        var events = new List<DuelEvent>();
        var rng = new ScriptedRandom(rolls);
        new DuelEngine(rng).Run(new DuelState([wizard], [foe]),
            new Dictionary<Combatant, IDuelController> { [wizard] = how, [foe] = foeHow }, rounds, format, 0, events.Add);
        Assert.Equal(0, rng.Remaining);
        return events;
    }

    private static List<DuelEvent> Solo(Combatant wizard, IDuelController how, int rounds = 1, params double[] rolls) =>
        Run(wizard, how, Wizard(null, "foe"), new Old(), rounds, DuelFormat.PvE, rolls);

    private static PassReason[] Passes(List<DuelEvent> events, Combatant who) =>
        events.OfType<DuelEvent.Passed>().Where(p => p.Combatant == who).Select(p => p.Reason).ToArray();

    // ---- opening hand and refill ----

    [Fact]
    public void Opening_hand_is_seven_random_cards_one_roll_each_from_the_cards_that_are_left()
    {
        var cards = Piles(Skills(9));
        // 9 left: 0.0 -> index 0 = s1. 8 left (s2..s9): 0.99 -> 7 = s9. 7 left (s2..s8): 0.5 -> 3 = s5.
        // 6 left (s2 s3 s4 s6 s7 s8): 0.5 -> 3 = s6. Then index 0 three times: s2 s3 s4.
        Solo(Wizard(cards), new Play(), 1, 0.0, 0.99, 0.5, 0.5, 0.0, 0.0, 0.0);
        Assert.Equal("s1 s9 s5 s6 s2 s3 s4", Ids(cards.Hand));
        Assert.Equal(2, cards.MainCount);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(4)]
    [InlineData(0)]
    public void A_deck_of_seven_or_fewer_is_drawn_whole_without_a_roll(int size)
    {
        var cards = Piles(Skills(size));
        var events = Solo(Wizard(cards), new Play());
        Assert.Equal(Ids(cards.Hand), string.Join(" ", Enumerable.Range(1, size).Select(i => "s" + i)));
        Assert.Equal(size == 0 ? 0 : 1, events.OfType<DuelEvent.CardsDrawn>().Count());   // none for zero cards
    }

    [Fact]
    public void PvE_refills_at_round_start_before_planning_and_after_every_pip()
    {
        var cards = Piles(Skills(9));
        string seen = "";
        // Opening: index 0 seven times, s1..s7. Round 2 draws one of s8 s9: 0.5 -> s9.
        var events = Solo(Wizard(cards), new Play(Cast("s1"), (_, c) => { seen = Ids(c.Hand); return DuelAction.Pass; }),
            2, 0, 0, 0, 0, 0, 0, 0, 0 /* accuracy */, 0.5);
        Assert.Equal("s2 s3 s4 s5 s6 s7 s9", seen);
        var round2 = events.SkipWhile(e => e is not DuelEvent.RoundStarted { Round: 2 }).Skip(1).Take(3).Select(e => e.GetType().Name);
        Assert.Equal(new[] { "PipGained", "PipGained", "CardsDrawn" }, round2);
    }

    [Fact]
    public void Alternating_refills_right_after_the_wizards_own_turn()
    {
        var cards = Piles(Skills(8));
        var foe = Wizard(null, "foe");
        int seenByFoe = -1;
        var watcher = new Play((_, _) => { seenByFoe = cards.Hand.Count; return DuelAction.Pass; });
        var wizard = Wizard(cards);
        var events = Run(wizard, new Play(Cast("s1")), foe, watcher, 1, DuelFormat.PvPAlternating, 0, 0, 0, 0, 0, 0, 0, 0);
        Assert.Equal(7, seenByFoe);
        Assert.Equal(0, cards.MainCount);
        int cast = events.FindIndex(e => e is DuelEvent.SpellCast);
        Assert.IsType<DuelEvent.PipGained>(events[cast + 1]);
        Assert.Equal("s8", Ids(Assert.IsType<DuelEvent.CardsDrawn>(events[cast + 2]).Cards));
    }

    [Fact]
    public void A_wizard_that_falls_on_its_own_turn_in_alternating_play_keeps_its_cards_and_draws_nothing()
    {
        var backfire = new Spell("backfire", "backfire", "fire", 0, 1.0, TargetMode.Self, [new DamageEffect(5000)]);
        var cards = Piles([backfire, .. Skills(8)]);
        var wizard = Wizard(cards);
        var ally = Wizard(null, "ally");
        var foe = Wizard(null, "foe");
        var rng = new ScriptedRandom(0, 0, 0, 0, 0, 0, 0, /* accuracy */ 0);
        new DuelEngine(rng).Run(new DuelState([wizard, ally], [foe]), new Dictionary<Combatant, IDuelController>
        {
            [wizard] = new Play(Cast("backfire")), [ally] = new Old(), [foe] = new Old(),
        }, 2, DuelFormat.PvPAlternating, 0);
        Assert.Equal(0, rng.Remaining);
        Assert.True(wizard.IsDefeated);
        Assert.Equal((6, 2), (cards.Hand.Count, cards.MainCount));
        Assert.Equal(1, wizard.Pips.Count);   // the round 1 pip, kept; none for the turn it fell on
    }

    [Fact]
    public void A_defeated_wizard_is_not_refilled_in_PvE_until_it_is_healed_back()
    {
        var cards = Piles(Skills(8));
        var wizard = Wizard(cards);
        var healer = Wizard(null, "healer");
        var foe = Wizard(null, "foe");
        var events = new List<DuelEvent>();
        // Wizard goes first: casts s1 (6 in hand), is then beaten. Round 2: no draw; healed back. Round 3: draws s8.
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(new DuelState([wizard, healer], [foe]), new Dictionary<Combatant, IDuelController>
        {
            [wizard] = new Play(Cast("s1")),
            [healer] = new Old(DuelAction.Pass, DuelAction.Cast(Mend, wizard)),
            [foe] = new Old(DuelAction.Cast(Kill, wizard)),
        }, 3, DuelFormat.PvE, 0, events.Add);
        int RoundOf(int index) => events.Take(index).OfType<DuelEvent.RoundStarted>().Count();
        var draws = events.Select((e, i) => (e, i)).Where(x => x.e is DuelEvent.CardsDrawn).Select(x => RoundOf(x.i));
        Assert.Equal(new[] { 0, 3 }, draws);
        Assert.Equal(7, cards.Hand.Count);
        Assert.Single(events.OfType<DuelEvent.Defeated>());
        Assert.Single(events.OfType<DuelEvent.Revived>());
    }

    // ---- discards and treasure cards ----

    [Fact]
    public void Discards_are_free_and_the_slot_stays_empty_this_turn()
    {
        var cards = Piles(Skills(8));
        var wizard = Wizard(cards);
        var events = Solo(wizard, new Play((_, c) =>
        {
            foreach (var card in c.Hand.Take(2)) Assert.Equal(CardRequestResult.Done, c.Discard(card));
            Assert.Equal(5, c.Hand.Count);
            return DuelAction.Cast(c.Hand[0]);
        }), 1, 0, 0, 0, 0, 0, 0, 0, 0);
        Assert.Equal("s4 s5 s6 s7", Ids(cards.Hand));
        Assert.Equal("s1 s2 s3", Ids(cards.DiscardPile));
        Assert.Equal(2, events.OfType<DuelEvent.CardDiscarded>().Count());
    }

    [Fact]
    public void A_treasure_draw_needs_a_free_slot_rolls_once_and_the_card_can_be_cast_at_once()
    {
        var cards = Piles(Skills(7), [Skill("t1"), Skill("t2"), Skill("t3")]);
        Solo(Wizard(cards), new Play((_, c) =>
        {
            Assert.Equal(CardRequestResult.HandFull, c.DrawTreasure(out var none));
            Assert.Null(none);
            c.Discard(c.Hand[0]);
            Assert.Equal(CardRequestResult.Done, c.DrawTreasure(out var drawn));
            Assert.Equal("t2", drawn!.Spell.Id);
            Assert.True(drawn.IsTreasure);
            return DuelAction.Cast(drawn);
        }), 1, 0.5 /* 3 left -> index 1 */, 0.0 /* accuracy */);
        Assert.Equal("t2", Ids(cards.OutOfDuel));
        Assert.Equal(2, cards.SideCount);
        Assert.Equal("s1", Ids(cards.DiscardPile));
    }

    [Fact]
    public void The_last_treasure_card_needs_no_roll_and_an_empty_side_deck_is_refused()
    {
        Solo(Wizard(Piles(Skills(1), [Skill("t1")])), new Play((_, c) =>
        {
            Assert.Equal(CardRequestResult.Done, c.DrawTreasure(out Card? _));
            Assert.Equal(CardRequestResult.SideDeckEmpty, c.DrawTreasure(out Card? _));
            return DuelAction.Pass;
        }));
    }

    [Fact]
    public void A_treasure_card_cannot_be_discarded_the_turn_it_was_drawn_but_can_later_and_is_then_out()
    {
        var cards = Piles(Skills(1), [Skill("t1")]);
        var results = new List<CardRequestResult>();
        Solo(Wizard(cards), new Play(
            (_, c) => { c.DrawTreasure(out var t); results.Add(c.Discard(t!)); return DuelAction.Pass; },
            (_, c) => { results.Add(c.Discard(c.Hand.Single(x => x.IsTreasure))); return DuelAction.Pass; }), 2);
        Assert.Equal(new[] { CardRequestResult.DrawnThisTurn, CardRequestResult.Done }, results);
        Assert.Equal("t1", Ids(cards.OutOfDuel));
        Assert.Empty(cards.DiscardPile);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_selection_stops_working_when_the_controller_returns_or_throws(bool throws)
    {
        var cards = Piles(Skills(3), [Skill("t1")]);
        CardSelection? kept = null;
        var how = new Play((_, c) => { kept = c; return throws ? throw new InvalidOperationException("left") : DuelAction.Pass; });
        var ex = Record.Exception(() => Solo(Wizard(cards), how));
        Assert.Equal(throws, ex is InvalidOperationException);
        Assert.Equal(CardRequestResult.SelectionEnded, kept!.Discard(kept.Hand[0]));
        Assert.Equal(CardRequestResult.SelectionEnded, kept.DrawTreasure(out Card? _));
        Assert.Equal((3, 1), (cards.Hand.Count, cards.SideCount));
    }

    [Fact]
    public void Another_wizards_card_with_the_same_id_is_not_in_this_hand()
    {
        var mine = Piles([Skill("a")]);
        var theirs = Piles([Skill("a")]);
        Solo(Wizard(theirs), new Play());                     // deals their hand
        var wizard = Wizard(mine);
        var events = Solo(wizard, new Play((_, c) =>
        {
            Assert.Equal(theirs.Hand[0].Id, c.Hand[0].Id);
            Assert.Equal(CardRequestResult.NotInHand, c.Discard(theirs.Hand[0]));
            return DuelAction.Cast(theirs.Hand[0]);
        }));
        Assert.Equal(new[] { PassReason.NotInHand }, Passes(events, wizard));
        Assert.Single(mine.Hand);
        Assert.Single(theirs.Hand);
    }

    // ---- where a cast card goes ----

    [Fact]
    public void Two_copies_of_a_spell_are_two_cards_and_the_named_one_is_used()
    {
        var twin = Skill("twin");
        var cards = Piles([twin, twin]);
        Solo(Wizard(cards), new Play((_, c) => DuelAction.Cast(c.Hand[1])), 1, 0.0);
        Assert.Equal(1, Assert.Single(cards.Hand).Id);
        Assert.Equal(2, Assert.Single(cards.DiscardPile).Id);
    }

    [Fact]
    public void A_fizzled_card_goes_back_to_the_deck_it_came_from_and_pips_are_kept()
    {
        var cards = Piles([Skill("s", pips: 1, accuracy: 0.5)], [Skill("t", pips: 1, accuracy: 0.5)]);
        var wizard = Wizard(cards);
        var events = Solo(wizard, new Play(Cast("s"), (_, c) => { c.DrawTreasure(out var t); return DuelAction.Cast(t!); }), 2, 0.9, 0.9);
        Assert.All(events.OfType<DuelEvent.SpellCast>(), e => Assert.Equal(CastOutcome.Fizzled, e.Result.Outcome));
        Assert.Equal("s", Ids(cards.Hand));                   // fizzled in round 1, drawn again in round 2
        Assert.Equal(1, cards.SideCount);
        Assert.Equal(2, wizard.Pips.Count);
    }

    [Fact]
    public void A_card_that_cannot_be_paid_for_stays_in_hand_and_uses_no_roll()
    {
        var cards = Piles([Skill("dear", pips: 5)]);
        var events = Solo(Wizard(cards), new Play(Cast("dear")));
        var cast = Assert.Single(events.OfType<DuelEvent.SpellCast>());
        Assert.Equal(CastOutcome.Rejected, cast.Result.Outcome);
        Assert.Same(cards.Hand[0], cast.Card);
    }

    [Fact]
    public void A_card_stays_in_hand_when_its_caster_is_stunned_before_its_turn()
    {
        var cards = Piles([Hit]);
        var wizard = Wizard(cards);
        var foe = Wizard(null, "foe");
        // The foe goes first and stuns the wizard, which had already planned its cast.
        var events = Run(foe, new Old(DuelAction.Cast(Daze, wizard)), wizard, new Play(Cast("hit", foe)), 1, DuelFormat.PvE, 0.0);
        Assert.Equal(new[] { PassReason.Stunned }, Passes(events, wizard));
        Assert.Single(cards.Hand);
        Assert.Equal(1000, foe.Health);
    }

    [Fact]
    public void A_card_stays_in_hand_when_its_target_is_already_defeated()
    {
        var cards = Piles([Hit]);
        var first = Wizard(null, "first");
        var wizard = Wizard(cards);
        var foeA = Wizard(null, "foeA");
        var foeB = Wizard(null, "foeB");
        var events = new List<DuelEvent>();
        new DuelEngine(new ScriptedRandom(0.0)).Run(new DuelState([first, wizard], [foeA, foeB]), new Dictionary<Combatant, IDuelController>
        {
            [first] = new Old(DuelAction.Cast(Kill, foeA)), [wizard] = new Play(Cast("hit", foeA)),
            [foeA] = new Old(), [foeB] = new Old(),
        }, 1, DuelFormat.PvE, 0, events.Add);
        Assert.Equal(new[] { PassReason.TargetUnavailable }, Passes(events, wizard));
        Assert.Single(cards.Hand);
    }

    [Fact]
    public void Plain_spell_casts_use_an_ordinary_copy_first_then_treasure_then_pass()
    {
        // Round 1 draws the treasure copy into the hand ahead of the ordinary one (which fizzled back and was redrawn).
        // A spare treasure card "reserve" stays in the side deck (out of cards is a loss, 2026-12-09: without it round 4 would never be reached). The treasure
        // draw now picks of two cards, so it takes one more roll first: 0.0 is index 0, the treasure copy of s.
        var s = Skill("s", accuracy: 0.5);
        var cards = Piles([s], [s, Skill("reserve")]);
        var wizard = Wizard(cards);
        var plain = DuelAction.Cast(new Spell("s", "other object, same id", "fire", 9, 0.0, new DamageEffect(1)));
        var events = Solo(wizard, new Play((_, c) => { c.DrawTreasure(out Card? _); return plain; }, (_, c) =>
        {
            Assert.Equal(new[] { true, false }, c.Hand.Select(x => x.IsTreasure));
            return plain;
        }, (_, _) => plain, (_, _) => plain), 4, 0.0, 0.9, 0.0, 0.0);
        Assert.Equal(new[] { false, false, true }, events.OfType<DuelEvent.SpellCast>().Select(e => e.Card!.IsTreasure));
        Assert.All(events.OfType<DuelEvent.SpellCast>(), e => Assert.Same(s, e.Result.Spell));   // the card's own spell
        Assert.Equal(new[] { PassReason.NotInHand }, Passes(events, wizard));
    }

    [Fact]
    public void An_empty_hand_passes_and_the_duel_goes_on()
    {
        // One treasure card nobody draws stays in the side deck: with nothing anywhere the wizard is out (2026-12-09, OutOfCardsTests), not asked to pass.
        var wizard = Wizard(Piles([], [Skill("reserve")]));
        var foe = Wizard(null, "foe");
        var events = Solo(wizard, new Play(Pass, Pass), 2);
        Assert.Equal(new[] { PassReason.NoCards, PassReason.NoCards }, Passes(events, wizard));
        Assert.Equal(2, events.OfType<DuelEvent.RoundStarted>().Count());
        Assert.Equal(new[] { PassReason.ChoseTo }, Passes(Solo(foe, new Old()), foe));   // control: no hand at all
    }

    [Fact]
    public void A_hand_ignores_the_deck_list_but_a_creature_is_still_held_to_it()
    {
        var list = new Deck("d", "d", "fire", [new DeckCard("other", 1)]);
        var wizard = new Combatant("wizard", "fire", 1000, deck: list, cards: Piles([Skill("s")]));
        Assert.Single(Solo(wizard, new Play(Cast("s")), 1, 0.0).OfType<DuelEvent.SpellCast>());
        var creature = new Combatant("creature", "fire", 1000, deck: list);
        Assert.Equal(new[] { PassReason.NotInHand }, Passes(Solo(creature, new Old(DuelAction.Cast(Skill("s")))), creature));
    }

    // ---- Reshuffle ----

    [Fact]
    public void Reshuffle_returns_ordinary_discards_but_not_itself_the_hand_or_treasure()
    {
        Assert.Equal(TargetMode.Self, Again.Mode);
        var cards = Piles([Skill("s1"), Skill("s2"), Skill("s3"), Again, Again], [Skill("t1")]);
        var wizard = Wizard(cards);
        var events = Solo(wizard, new Play(
            (_, c) => { c.DrawTreasure(out var t); return DuelAction.Cast(t!); },
            (_, c) => { c.Discard(c.Hand[0]); c.Discard(c.Hand.Last()); return DuelAction.Cast(c.Hand[0]); },
            Cast("again")), 3, 0.0, 0.0, 0.0);
        Assert.Equal("t1 again", Ids(cards.OutOfDuel));       // the one that was used
        Assert.Equal("s3", Ids(cards.Hand));
        Assert.Equal(3, cards.MainCount);                     // s1, the discarded Reshuffle and s2
        Assert.Empty(cards.DiscardPile);
        int i = events.FindIndex(e => e is DuelEvent.Reshuffled);
        Assert.Equal("s1 again s2", Ids(((DuelEvent.Reshuffled)events[i]).Cards));
        Assert.Same(Again, Assert.IsType<DuelEvent.SpellCast>(events[i - 1]).Result.Spell);
    }

    [Fact]
    public void A_fizzled_Reshuffle_returns_nothing_and_goes_back_to_the_deck()
    {
        var shaky = new Spell("again", "again", "fire", 0, 0.5, new ReshuffleEffect());
        var cards = Piles([Skill("s1"), shaky]);
        var events = Solo(Wizard(cards), new Play((_, c) => { c.Discard(c.Hand[0]); return DuelAction.Cast(c.Hand[0]); }), 1, 0.9);
        Assert.Equal("s1", Ids(cards.DiscardPile));
        Assert.Equal(1, cards.MainCount);
        Assert.Empty(cards.OutOfDuel);
        Assert.Empty(events.OfType<DuelEvent.Reshuffled>());
    }

    [Fact]
    public void Reshuffle_cast_by_a_creature_does_nothing()
    {
        var creature = Wizard(null, "creature");
        var events = Solo(creature, new Old(DuelAction.Cast(Again)), 1, 0.0);
        Assert.True(Assert.Single(events.OfType<DuelEvent.SpellCast>()).Result.Landed);
        Assert.Empty(events.OfType<DuelEvent.Reshuffled>());
    }

    // ---- what may be used where ----

    [Theory]
    [InlineData(DuelFormat.PvE, 1, "free pve high")]
    [InlineData(DuelFormat.PvPAlternating, 49, "free pvp")]
    [InlineData(DuelFormat.PvPAlternating, 50, "free pvp high")]
    public void Cards_not_allowed_in_this_kind_of_duel_are_left_out_of_both_decks(DuelFormat format, int level, string expected)
    {
        Spell[] all =
        [
            Skill("free"), Skill("pve") with { AllowedInPvP = false }, Skill("pvp") with { AllowedInPvE = false },
            Skill("high") with { PvPLevel = 50 },
        ];
        var cards = Piles(all, all, level);
        Run(Wizard(cards), new Play(), Wizard(null, "foe"), new Old(), 1, format);
        int kept = expected.Split(' ').Length;
        Assert.Equal(expected, Ids(cards.Hand));
        Assert.Equal(kept, cards.SideCount);
        Assert.Equal(2 * (4 - kept), cards.OutOfDuel.Count);
    }

    // ---- treasure charms, greedy AI ----

    [Theory]
    [InlineData(true, 144)]     // 100 x 1.2 x 1.2: the treasure blade is a different source
    [InlineData(false, 120)]    // control: two ordinary copies do not stack
    public void A_treasure_blade_stacks_with_the_ordinary_one(bool secondIsTreasure, int damage)
    {
        var blade = new Spell("blade", "blade", "fire", 0, 1.0, new BladeEffect(0.2));
        var cards = secondIsTreasure ? Piles([blade, Hit], [blade]) : Piles([blade, blade, Hit]);
        var foe = Wizard(null, "foe");
        Run(Wizard(cards), new Play(Cast("blade"),
            (_, c) => { if (secondIsTreasure) c.DrawTreasure(out Card? _); return DuelAction.Cast(c.Hand.First(x => x.Spell.Id == "blade")); },
            Cast("hit", foe)), foe, new Old(), 3, DuelFormat.PvE, 0, 0, 0);
        Assert.Equal(1000 - damage, foe.Health);
    }

    [Fact]
    public void Greedy_plays_the_dearest_card_in_hand_first_copy_first_and_not_its_list()
    {
        var one = Skill("one", pips: 1);
        var cards = Piles([Skill("zero"), one, one, Skill("nine", pips: 9)]);
        var wizard = Wizard(cards);
        var events = Solo(wizard, new GreedyAiController([Kill]), 1, 0.0);
        Assert.Equal(2, Assert.Single(events.OfType<DuelEvent.SpellCast>()).Card!.Id);
    }

    [Fact]
    public void Greedy_reshuffles_only_with_an_empty_deck_and_something_to_return()
    {
        var dear = new Spell("again", "again", "fire", 1, 1.0, new ReshuffleEffect());
        var cards = Piles([Skill("s1"), dear]);
        var wizard = Wizard(cards);
        // Round 1 nothing is discarded, so s1 is played although Reshuffle costs more. Round 2 Reshuffle. Round 3 s1 again.
        var events = Solo(wizard, new GreedyAiController([]), 3, 0, 0, 0);
        Assert.Equal(new[] { "s1", "again", "s1" }, events.OfType<DuelEvent.SpellCast>().Select(e => e.Result.Spell.Id));
        var creature = Wizard(null, "creature", pips: 5);
        Assert.True(new GreedyAiController([dear]).SelectAction(new DuelState([creature], [Wizard(null)]), creature).IsPass);
    }

    // ---- events ----

    [Fact]
    public void Events_come_in_the_order_things_happen()
    {
        var burn = new Spell("burn", "burn", "fire", 0, 1.0, new DotEffect(150, 2));
        var glow = new Spell("glow", "glow", "fire", 0, 1.0, TargetMode.Self, [new AuraEffect(0, 0, 1)]);
        var wizard = Wizard(Piles([burn, glow]));
        var foe = new Combatant("foe", "fire", 250, startingPips: 7);
        var events = Run(wizard, new Play(Cast("burn", foe), Cast("glow")), foe, new Old(DuelAction.Cast(Daze, wizard)),
            3, DuelFormat.PvPAlternating, 0, 0);

        // The foe's pool is full, so it never gains a pip. The foe's stun costs the wizard round 2; glow stays in hand.
        // Second tick: 150 on the 100 health that is left.
        string Show(DuelEvent e) => e switch
        {
            DuelEvent.DuelStarted d => $"start {d.StartingTeam} {string.Join(",", d.TurnOrder.Select(c => c.Name))}",
            DuelEvent.RoundStarted r => $"round {r.Round}",
            DuelEvent.PipGained p => $"pip {p.Combatant.Name} {p.IsPower}",
            DuelEvent.CardsDrawn d => $"draw {Ids(d.Cards)}",
            DuelEvent.OverTimeTicked t => $"tick {t.Combatant.Name} {t.Amount} {t.IsHeal}",
            DuelEvent.SpellCast s => $"cast {s.Result.Spell.Id} {s.Result.Outcome} {s.Card?.Id}",
            DuelEvent.Passed p => $"pass {p.Combatant.Name} {p.Reason}",
            DuelEvent.Defeated d => $"defeated {d.Combatant.Name}",
            DuelEvent.DuelOver o => $"over {o.Outcome.Winner![0].Name} {o.Outcome.Rounds}",
            _ => e.ToString(),
        };
        Assert.Equal(new[]
        {
            "start 0 wizard,foe", "draw burn glow",
            "round 1", "pip wizard False", "cast burn Resolved 1", "pip wizard False", "tick foe 150 False", "cast daze Resolved ",
            "round 2", "pass wizard Stunned", "pip wizard False", "tick foe 150 False", "defeated foe", "over wizard 2",
        }, events.Select(Show));
    }

    [Fact]
    public void Stun_blocks_auras_and_wizards_with_no_plan_are_reported()
    {
        var glow = new Spell("glow", "glow", "fire", 0, 1.0, TargetMode.Self, [new AuraEffect(0, 0, 2)]);
        var wizard = Wizard(null);
        var ally = Wizard(null, "ally");
        var foe = Wizard(null, "foe");
        var events = new List<DuelEvent>();
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(new DuelState([foe], [wizard, ally]), new Dictionary<Combatant, IDuelController>
        {
            // Two stuns running on the ally: the second is blocked. Then the ally is beaten, healed and left without a plan.
            [foe] = new Old(DuelAction.Cast(Daze, ally), DuelAction.Cast(Daze, ally), DuelAction.Cast(Kill, ally)),
            [wizard] = new Old(DuelAction.Cast(glow), DuelAction.Pass, DuelAction.Pass, DuelAction.Cast(Mend, ally)),
            [ally] = new Old(),
        }, 4, DuelFormat.PvE, 0, events.Add);
        Assert.Equal(new[] { PassReason.Stunned, PassReason.ChoseTo, PassReason.NothingPlanned }, Passes(events, ally));
        Assert.Same(ally, Assert.Single(events.OfType<DuelEvent.StunBlocked>()).Combatant);
        int ended = events.FindIndex(e => e is DuelEvent.AuraEnded);
        Assert.IsType<DuelEvent.RoundStarted>(events[ended + 1]);
        Assert.Equal(2, events.Take(ended).OfType<DuelEvent.RoundStarted>().Count());
    }

    [Fact]
    public void One_cast_that_defeats_and_heals_back_reports_both_in_order()
    {
        var wizard = Wizard(null);
        var foe = Wizard(null, "foe");
        var both = new Spell("both", "both", "fire", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(5000), new HealEffect(10)]);
        var events = Run(wizard, new Old(DuelAction.Cast(both, foe)), foe, new Old(), 1, DuelFormat.PvE, 0.0);
        int cast = events.FindIndex(e => e is DuelEvent.SpellCast);
        Assert.IsType<DuelEvent.Defeated>(events[cast + 1]);
        Assert.IsType<DuelEvent.Revived>(events[cast + 2]);
    }

    [Theory]
    [InlineData(DuelFormat.PvE)]
    [InlineData(DuelFormat.PvPAlternating)]
    public void Listening_changes_nothing_and_no_card_is_lost_or_copied(DuelFormat format)
    {
        for (int seed = 0; seed < 50; seed++)
            Assert.Equal(Transcript(seed, format, listen: false), Transcript(seed, format, listen: true));
    }

    private static string Transcript(int seed, DuelFormat format, bool listen)
    {
        var strike = new Spell("strike", "strike", "fire", 1, 0.75, new DamageEffect(60, 120));
        Spell[] main = [strike, strike, strike, strike, Skill("s", accuracy: 0.6), Skill("s", accuracy: 0.6), Again, Again, Daze, Mend];
        var a = new Combatant("a", "fire", 1000, powerPipChance: 0.5, critChance: 0.2, cards: Piles(main, [strike, Again, Mend]));
        var b = new Combatant("b", "fire", 1000, powerPipChance: 0.5, blockChance: 0.5, cards: Piles(main, [strike, strike]));
        var choices = new Random(seed + 1000);

        DuelAction Choose(Combatant me, CardSelection c)
        {
            foreach (var card in c.Hand)
                if (choices.NextDouble() < 0.2) c.Discard(card);
            if (choices.NextDouble() < 0.5) c.DrawTreasure(out Card? _);
            if (c.Hand.Count == 0) return DuelAction.Pass;
            var pick = c.Hand[choices.Next(c.Hand.Count)];
            return DuelAction.Cast(pick, pick.Spell.Mode == TargetMode.SingleEnemy ? (me == a ? b : a) : me);
        }

        static void Check(CardPiles p, int total)
        {
            var seen = p.Hand.Concat(p.DiscardPile).Concat(p.OutOfDuel).ToArray();
            Assert.Equal(total, seen.Length + p.MainCount + p.SideCount);
            Assert.Equal(seen.Length, seen.Select(x => x.Id).Distinct().Count());
        }

        var turns = Enumerable.Repeat<Func<Combatant, CardSelection, DuelAction>>(Choose, 40).ToArray();
        var rng = new SeededRandom(seed);
        var outcome = new DuelEngine(rng).Run(new DuelState([a], [b]),
            new Dictionary<Combatant, IDuelController> { [a] = new Play(turns), [b] = new Play(turns) },
            40, format, null, listen ? _ => { Check(a.Cards!, 13); Check(b.Cards!, 12); } : null);
        Check(a.Cards!, 13);
        Check(b.Cards!, 12);

        string Pile(IEnumerable<Card> cards) => string.Join(",", cards.Select(x => x.Id));
        string State(Combatant c) => $"{c.Health} {c.Pips.PlainPips}+{c.Pips.PowerPips} {c.StunBlocks} {c.ActiveCharms.Count} " +
            $"{Pile(c.Cards!.Hand)}|{Pile(c.Cards.DiscardPile)}|{Pile(c.Cards.OutOfDuel)}|{c.Cards.MainCount}|{c.Cards.SideCount}";
        return $"{outcome.Rounds} {outcome.Winner?[0].Name} / {State(a)} / {State(b)} / {rng.NextDouble()}";   // the next roll is the same too
    }
}
