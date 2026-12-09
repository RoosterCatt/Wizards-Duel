using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Shared builders for the W3 independent tests (rules, conservation and the golden duels).</summary>
internal static class W3Kit
{
    /// <summary>A free card that does nothing (heals 0 on its caster). Cast it to prove where the card goes.</summary>
    public static Spell Skill(string id, int pips = 0, double accuracy = 1.0) =>
        new(id, id, "fire", pips, accuracy, TargetMode.Self, new SpellEffect[] { new HealEffect(0) });

    public static readonly Spell Hit = new("hit", "hit", "fire", 0, 1.0, new DamageEffect(100));
    public static readonly Spell Kill = new("kill", "kill", "fire", 0, 1.0, new DamageEffect(5000));
    public static readonly Spell Daze = new("daze", "daze", "fire", 0, 1.0, new StunEffect());
    public static readonly Spell Mend = new("mend", "mend", "fire", 0, 1.0, new HealEffect(500));
    public static readonly Spell Again = new("again", "again", "fire", 0, 1.0, new ReshuffleEffect());

    public static Spell[] Skills(int count, int from = 1) =>
        Enumerable.Range(from, count).Select(i => Skill("s" + i)).ToArray();

    public static CardPiles Piles(Spell[] main, Spell[]? side = null, int level = 1) => new(main, side ?? [], level);

    public static Combatant Wizard(CardPiles? cards, string name = "wizard", int pips = 0) =>
        new(name, "fire", 1000, startingPips: pips, cards: cards);

    public static string Ids(IEnumerable<Card> cards) => string.Join(" ", cards.Select(c => c.Spell.Id));

    public static string Nums(IEnumerable<Card> cards) => string.Join(" ", cards.Select(c => c.Id));

    /// <summary>Calls one function per selection, in turn; passes when there are none left.</summary>
    public sealed class Play(params Func<Combatant, CardSelection, DuelAction>[] turns) : IDuelController
    {
        private int _next;
        public DuelAction SelectAction(DuelState duel, Combatant actor) => throw new InvalidOperationException("The engine calls the other one.");
        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards) =>
            _next < turns.Length ? turns[_next++](actor, cards!) : DuelAction.Pass;
    }

    /// <summary>An older controller that only knows the two-argument call.</summary>
    public sealed class Old(params DuelAction[] actions) : IDuelController
    {
        private int _next;
        public DuelAction SelectAction(DuelState duel, Combatant actor) => _next < actions.Length ? actions[_next++] : DuelAction.Pass;
    }

    /// <summary>Casts the first card in hand with this spell id.</summary>
    public static Func<Combatant, CardSelection, DuelAction> Cast(string id, Combatant? target = null) =>
        (_, cards) => DuelAction.Cast(cards.Hand.First(c => c.Spell.Id == id), target);

    public static readonly Func<Combatant, CardSelection, DuelAction> Pass = (_, _) => DuelAction.Pass;

    /// <summary>Runs a duel on a script. Every scripted roll must be used. <paramref name="watch"/> sees each event
    /// after it was recorded.</summary>
    public static List<DuelEvent> Go(DuelState state, IReadOnlyDictionary<Combatant, IDuelController> who, int rounds,
        DuelFormat format, int? start, double[] rolls, Action<DuelEvent>? watch = null)
    {
        var events = new List<DuelEvent>();
        var rng = new ScriptedRandom(rolls);
        new DuelEngine(rng).Run(state, who, rounds, format, start, e => { events.Add(e); watch?.Invoke(e); });
        Assert.Equal(0, rng.Remaining);
        return events;
    }

    /// <summary>Two combatants, Team A (goes first) against Team B.</summary>
    public static List<DuelEvent> Run(Combatant a, IDuelController aHow, Combatant b, IDuelController bHow,
        int rounds = 1, DuelFormat format = DuelFormat.PvE, params double[] rolls) =>
        Go(new DuelState([a], [b]), new Dictionary<Combatant, IDuelController> { [a] = aHow, [b] = bHow }, rounds, format, 0, rolls);

    public static List<DuelEvent> Solo(Combatant wizard, IDuelController how, int rounds = 1, params double[] rolls) =>
        Run(wizard, how, Wizard(null, "foe"), new Old(), rounds, DuelFormat.PvE, rolls);

    public static PassReason[] Passes(IEnumerable<DuelEvent> events, Combatant who) =>
        events.OfType<DuelEvent.Passed>().Where(p => p.Combatant == who).Select(p => p.Reason).ToArray();

    /// <summary>The invariants of one wizard's cards: every card is in exactly one place, the hand fits, treasure is
    /// never in the discard pile.</summary>
    public static void Audit(CardPiles p, int total, string when)
    {
        var seen = p.Hand.Concat(p.DiscardPile).Concat(p.OutOfDuel).ToList();
        Assert.True(total == seen.Count + p.MainCount + p.SideCount, $"{when}: {seen.Count} seen + {p.MainCount} main + {p.SideCount} side != {total}");
        Assert.True(seen.Count == seen.Distinct(ReferenceEqualityComparer.Instance).Count(), $"{when}: one card is in two piles");
        Assert.True(seen.Count == seen.Select(c => c.Id).Distinct().Count(), $"{when}: two cards share an id");
        Assert.True(p.Hand.Count <= CardPiles.MaxHand, $"{when}: hand of {p.Hand.Count}");
        Assert.True(!p.DiscardPile.Any(c => c.IsTreasure), $"{when}: treasure in the discard pile");
    }

    /// <summary>Wraps a roll source and records every roll, so a test can compare the exact sequence.</summary>
    public sealed class Recording(IRandom inner) : IRandom
    {
        public List<double> Rolls { get; } = new();
        public double NextDouble() { var v = inner.NextDouble(); Rolls.Add(v); return v; }
    }
}

/// <summary>
/// W3 rule tests written by the independent tester. Each test is hand-worked from <c>docs/w3-spec.md</c>, with the rolls
/// listed and <c>Remaining == 0</c> proving no roll was added or dropped; most carry a control that gives the other answer
/// if the rule breaks.
/// <para><b>Row to test</b> (spec section 1): Who has a hand: <see cref="A_creature_never_runs_out_of_a_spell_but_a_wizard_with_one_card_casts_it_once"/>,
/// <c>CardPilesTests.A_hand_ignores_the_deck_list_but_a_creature_is_still_held_to_it</c>. Opening hand:
/// <c>CardPilesTests.Opening_hand_is_seven_random_cards_*</c>, <c>CardPilesTests.A_deck_of_seven_or_fewer_*</c>. Refill:
/// <c>CardPilesTests.PvE_refills_*</c>, <c>CardPilesTests.Alternating_refills_*</c>. Drawing:
/// <see cref="Returned_cards_land_in_a_random_place_of_the_deck"/>. Discarding: <c>CardPilesTests.Discards_are_free_*</c>,
/// <see cref="Selection_calls_after_the_end_are_refused_and_change_nothing_and_roll_nothing"/>. Treasure draw:
/// <see cref="A_treasure_draw_needs_a_hand_of_six_or_fewer"/>, <c>CardPilesTests.A_treasure_draw_needs_a_free_slot_*</c>. Drawn treasure:
/// <see cref="A_treasure_card_drawn_this_turn_cannot_be_discarded_by_any_route_but_can_next_turn"/>. Cast lands / fizzles:
/// <see cref="Where_a_cast_card_goes_depends_on_landing_and_on_treasure"/>. Cast never happens:
/// <see cref="A_cast_that_never_happens_leaves_the_card_and_the_pips"/>, <see cref="A_stunned_wizard_is_not_asked_to_choose_so_it_cannot_discard_or_draw"/>.
/// Plain cast of a spell: <see cref="A_plain_cast_uses_the_ordinary_copy_first_then_the_treasure_copy_then_passes"/>,
/// <see cref="Two_copies_of_one_spell_are_two_cards"/>. Reshuffle / used Reshuffle:
/// <see cref="Reshuffle_returns_discards_not_itself_not_the_hand_not_treasure_and_discarded_ones_come_back"/>. Discarded treasure:
/// <see cref="A_discarded_treasure_card_is_out_and_a_Reshuffle_does_not_return_it"/>. Treasure charm or ward:
/// <see cref="Treasure_and_ordinary_copies_of_a_charm_or_ward_stack_but_identical_ones_do_not"/>,
/// <see cref="Two_identical_treasure_blades_do_not_stack_and_the_second_waits_for_the_next_hit"/>. No cards left:
/// <c>CardPilesTests.An_empty_hand_passes_and_the_duel_goes_on</c>. Defeated:
/// <see cref="A_defeated_wizard_healed_back_holds_the_same_cards_in_PvE"/>, <see cref="A_defeated_wizard_healed_back_holds_the_same_cards_in_alternating_play"/>,
/// <see cref="A_wizard_that_falls_on_its_own_turn_in_alternating_play_gets_no_pip_and_no_refill"/>. Greedy AI with a hand:
/// <see cref="Greedy_with_a_hand_casts_Reshuffle_only_when_the_deck_is_empty_and_the_discard_pile_is_not"/>. Kept or foreign selections and cards:
/// <see cref="A_card_planned_in_PvE_is_cast_once_even_if_its_selection_is_used_during_resolution"/>,
/// <see cref="Returning_a_card_that_was_just_discarded_is_a_pass_and_costs_no_roll"/>, <see cref="A_plan_repeated_in_a_later_round_cannot_cast_the_same_card_twice"/>,
/// <see cref="Two_wizards_with_the_same_card_ids_cannot_touch_each_others_cards"/>. Every row at once, 320 random duels:
/// <see cref="W3ConservationTests"/>.
/// PvE / PvP permission and Card level: <see cref="Cards_a_duel_does_not_allow_can_never_be_drawn"/>,
/// <see cref="Banned_cards_are_never_in_a_hand_over_many_seeded_duels"/>. Deck limits: the validator tests in <c>W3ContentTests</c>.</para>
/// </summary>
public class W3RuleTests
{
    private static Spell Skill(string id, int pips = 0, double accuracy = 1.0) => W3Kit.Skill(id, pips, accuracy);
    private static Spell[] Skills(int count, int from = 1) => W3Kit.Skills(count, from);
    private static CardPiles Piles(Spell[] main, Spell[]? side = null, int level = 1) => W3Kit.Piles(main, side, level);
    private static Combatant Wizard(CardPiles? cards, string name = "wizard", int pips = 0) => W3Kit.Wizard(cards, name, pips);
    private static string Ids(IEnumerable<Card> cards) => W3Kit.Ids(cards);
    private static string Nums(IEnumerable<Card> cards) => W3Kit.Nums(cards);
    private static Func<Combatant, CardSelection, DuelAction> Cast(string id, Combatant? target = null) => W3Kit.Cast(id, target);
    private static readonly Func<Combatant, CardSelection, DuelAction> Pass = W3Kit.Pass;
    private static readonly Spell Hit = W3Kit.Hit;
    private static readonly Spell Kill = W3Kit.Kill;
    private static readonly Spell Daze = W3Kit.Daze;
    private static readonly Spell Mend = W3Kit.Mend;
    private static readonly Spell Again = W3Kit.Again;

    private static List<DuelEvent> Run(Combatant a, IDuelController aHow, Combatant b, IDuelController bHow,
        int rounds = 1, DuelFormat format = DuelFormat.PvE, params double[] rolls) => W3Kit.Run(a, aHow, b, bHow, rounds, format, rolls);

    private static List<DuelEvent> Solo(Combatant wizard, IDuelController how, int rounds = 1, params double[] rolls) =>
        W3Kit.Solo(wizard, how, rounds, rolls);

    private static PassReason[] Passes(IEnumerable<DuelEvent> events, Combatant who) => W3Kit.Passes(events, who);

    // ---- who has a hand, drawing ----

    [Fact]
    public void A_creature_never_runs_out_of_a_spell_but_a_wizard_with_one_card_casts_it_once()
    {
        // Four rounds of the same cast at a foe with 1000 health. The wizard has a single Hit card: it lands in round 1 and
        // is then in the discard pile, so rounds 2-4 pass (1 roll, 900 left). The creature has no hand: 4 rolls, 600 left.
        var foe = Wizard(null, "foe");
        var wizard = Wizard(Piles([Hit], [Skill("reserve")]));   // + a spare treasure card nobody draws: out of cards is a loss (2026-12-09)
        var cast = DuelAction.Cast(Hit, foe);
        var events = Run(wizard, new W3Kit.Old(cast, cast, cast, cast), foe, new W3Kit.Old(), 4, DuelFormat.PvE, 0.0);
        Assert.Single(events.OfType<DuelEvent.SpellCast>());
        Assert.Equal(new[] { PassReason.NotInHand, PassReason.NotInHand, PassReason.NotInHand }, Passes(events, wizard));
        Assert.Equal(900, foe.Health);

        var foe2 = Wizard(null, "foe2");
        var creature = Wizard(null, "creature");
        var cast2 = DuelAction.Cast(Hit, foe2);
        var events2 = Run(creature, new W3Kit.Old(cast2, cast2, cast2, cast2), foe2, new W3Kit.Old(), 4, DuelFormat.PvE, 0.0, 0.0, 0.0, 0.0);
        Assert.Equal(4, events2.OfType<DuelEvent.SpellCast>().Count());
        Assert.Equal(600, foe2.Health);
    }

    [Theory]
    [InlineData(0.0, "s8")]    // index 0 of [s8, fz]: the card that waited
    [InlineData(0.99, "fz")]   // index 1: the card that came back
    public void Returned_cards_land_in_a_random_place_of_the_deck(double refillRoll, string drawn)
    {
        // Deck fz s2 .. s8 (8 cards). Opening: seven rolls of 0.0 take fz s2 s3 s4 s5 s6 s7, s8 stays in the deck.
        // Round 1: fz (accuracy .5) casts on a roll of 0.9 and fizzles, so it joins the deck: [s8, fz].
        // Round 2 refills one card from those two with the refill roll: int(0.0 * 2) = 0 is s8, int(0.99 * 2) = 1 is fz.
        var main = new[] { Skill("fz", accuracy: 0.5) }.Concat(Skills(7, 2)).ToArray();
        var cards = Piles(main);
        var rolls = Enumerable.Repeat(0.0, 7).Concat([0.9, refillRoll]).ToArray();
        Solo(Wizard(cards), new W3Kit.Play(Cast("fz"), Pass), 2, rolls);
        Assert.Equal("s2 s3 s4 s5 s6 s7 " + drawn, string.Join(" ", cards.Hand.Select(c => c.Spell.Id)));
        Assert.Equal(1, cards.MainCount);
    }

    // ---- treasure draw, drawn this turn ----

    [Theory]
    [InlineData(6, CardRequestResult.Done)]
    [InlineData(7, CardRequestResult.HandFull)]
    public void A_treasure_draw_needs_a_hand_of_six_or_fewer(int held, CardRequestResult expected)
    {
        // Two treasure cards: a draw from them rolls once (0.0), a refused draw rolls nothing.
        var cards = Piles(Skills(held), [Skill("t1"), Skill("t2")]);
        CardRequestResult got = default;
        double[] rolls = expected == CardRequestResult.Done ? new[] { 0.0 } : Array.Empty<double>();
        Solo(Wizard(cards), new W3Kit.Play((_, c) => { got = c.DrawTreasure(out Card? _); return DuelAction.Pass; }), 1, rolls);
        Assert.Equal(expected, got);
        Assert.Equal(expected == CardRequestResult.Done ? 1 : 2, cards.SideCount);
        Assert.Equal(7, cards.Hand.Count);
    }

    [Theory]
    [InlineData(DuelFormat.PvE)]
    [InlineData(DuelFormat.PvPAlternating)]
    public void A_treasure_card_drawn_this_turn_cannot_be_discarded_by_any_route_but_can_next_turn(DuelFormat format)
    {
        // Hand: a b. Side: t1 t2. Turn 1: draw (2 left, roll 0.0 = t1), draw (1 left, no roll = t2).
        // Both treasure cards are refused whichever way they are named, and after discarding an ordinary card and
        // drawing nothing more they are still refused. Turn 2 (the next turn): both go, and are out of the duel.
        var cards = Piles([Skill("a"), Skill("b")], [Skill("t1"), Skill("t2")]);
        var results = new List<CardRequestResult>();
        var wizard = Wizard(cards);
        Run(wizard, new W3Kit.Play(
            (_, c) =>
            {
                c.DrawTreasure(out var t1);
                c.DrawTreasure(out var t2);
                results.Add(c.Discard(t1!));                                               // from the draw result
                results.Add(c.Discard(c.Hand.Single(x => x.Spell.Id == "t2")));            // looked up in the hand
                results.Add(c.Discard(c.Hand[0]));                                         // control: an ordinary card goes
                results.Add(c.Discard(t1!));                                               // still refused afterwards
                return DuelAction.Pass;
            },
            (_, c) =>
            {
                foreach (var t in c.Hand.Where(x => x.IsTreasure)) results.Add(c.Discard(t));
                return DuelAction.Pass;
            }), Wizard(null, "foe"), new W3Kit.Old(), 2, format, 0.0);
        Assert.Equal(new[]
        {
            CardRequestResult.DrawnThisTurn, CardRequestResult.DrawnThisTurn, CardRequestResult.Done, CardRequestResult.DrawnThisTurn,
            CardRequestResult.Done, CardRequestResult.Done,
        }, results);
        Assert.Equal("t1 t2", Ids(cards.OutOfDuel));
        Assert.Equal("a", Ids(cards.DiscardPile));
        Assert.Equal("b", Ids(cards.Hand));
    }

    [Theory]
    [InlineData(DuelFormat.PvE)]
    [InlineData(DuelFormat.PvPAlternating)]
    public void Where_a_cast_card_goes_depends_on_landing_and_on_treasure(DuelFormat format)
    {
        // Main: o, f (f has accuracy .5). Side: t, tf (tf has accuracy .5). Hand: o f. Piles after each cast, as
        // hand|discard|out|main|side:
        //   cast o lands (roll 0.0)                    -> f|o||0|2          ordinary: discard pile
        //   draw (2 left, roll 0.0 = t), cast t lands  -> f|o|t|0|1         treasure: out of the duel
        //   draw (1 left, no roll = tf), cast tf 0.9   -> f|o|t|0|1         fizzled treasure: back into the side deck
        //   cast f, roll 0.9 fizzles                   -> |o|t|1|1          fizzled ordinary: back into the main deck
        var cards = Piles([Skill("o"), Skill("f", accuracy: 0.5)], [Skill("t"), Skill("tf", accuracy: 0.5)]);
        var wizard = Wizard(cards);
        var foe = Wizard(null, "foe");
        var snaps = new List<string>();
        var how = new W3Kit.Play(Cast("o"),
            (_, c) => { c.DrawTreasure(out var t); return DuelAction.Cast(t!); },
            (_, c) => { c.DrawTreasure(out var t); return DuelAction.Cast(t!); },
            Cast("f"));
        W3Kit.Go(new DuelState([wizard], [foe]), new Dictionary<Combatant, IDuelController> { [wizard] = how, [foe] = new W3Kit.Old() },
            4, format, 0, [0.0, 0.0, 0.0, 0.9, 0.9],
            e =>
            {
                if (e is DuelEvent.SpellCast)
                    snaps.Add($"{Ids(cards.Hand)}|{Ids(cards.DiscardPile)}|{Ids(cards.OutOfDuel)}|{cards.MainCount}|{cards.SideCount}");
            });
        Assert.Equal(new[] { "f|o||0|2", "f|o|t|0|1", "f|o|t|0|1", "|o|t|1|1" }, snaps);
    }

    [Theory]
    [InlineData("pass", 3, 1, "Passed ChoseTo")]
    [InlineData("stun", 3, 1, "Passed Stunned")]
    [InlineData("target", 3, 1, "Passed TargetUnavailable")]
    [InlineData("rejected", 3, 1, "SpellCast Rejected")]
    [InlineData("cast", 2, 0, "SpellCast Resolved")]   // control: the cast happens, so a pip is paid and the card is used
    public void A_cast_that_never_happens_leaves_the_card_and_the_pips(string kind, int pipsAfter, int cardsAfter, string what)
    {
        // The wizard starts with 2 pips and gains 1 in round 1: 3. Its card costs 1 (5 in the 'rejected' case).
        // Pass, stun (the foe, going first, stuns it after it planned), target (a team mate kills the chosen foe first) and
        // an unaffordable cast all keep the pips and leave the very same card in the hand. The control casts it.
        var zap = new Spell("zap", "zap", "fire", kind == "rejected" ? 5 : 1, 1.0, new DamageEffect(10));
        var cards = Piles([zap]);
        var wizard = Wizard(cards, pips: 2);
        var foeA = Wizard(null, "foeA");
        var foeB = Wizard(null, "foeB");
        var mate = Wizard(null, "mate");
        double[] rolls = kind is "stun" or "target" or "cast" ? new[] { 0.0 } : Array.Empty<double>();
        Card? original = null;
        void Watch(DuelEvent e) { if (e is DuelEvent.CardsDrawn d && d.Combatant == wizard) original = d.Cards[0]; }

        List<DuelEvent> events;
        switch (kind)
        {
            case "stun":
                // Team B starts: foeA stuns the wizard, which already planned a cast at foeB.
                events = W3Kit.Go(new DuelState([wizard], [foeA, foeB]), new Dictionary<Combatant, IDuelController>
                {
                    [wizard] = new W3Kit.Play(Cast("zap", foeB)), [foeA] = new W3Kit.Old(DuelAction.Cast(Daze, wizard)), [foeB] = new W3Kit.Old(),
                }, 1, DuelFormat.PvE, 1, rolls, Watch);
                break;
            case "target":
                events = W3Kit.Go(new DuelState([mate, wizard], [foeA, foeB]), new Dictionary<Combatant, IDuelController>
                {
                    [mate] = new W3Kit.Old(DuelAction.Cast(Kill, foeA)), [wizard] = new W3Kit.Play(Cast("zap", foeA)),
                    [foeA] = new W3Kit.Old(), [foeB] = new W3Kit.Old(),
                }, 1, DuelFormat.PvE, 0, rolls, Watch);
                break;
            default:
                events = W3Kit.Go(new DuelState([wizard], [foeA]), new Dictionary<Combatant, IDuelController>
                {
                    [wizard] = new W3Kit.Play(kind == "pass" ? Pass : Cast("zap", foeA)), [foeA] = new W3Kit.Old(),
                }, 1, DuelFormat.PvE, 0, rolls, Watch);
                break;
        }

        Assert.Equal(pipsAfter, wizard.Pips.Count);
        Assert.Equal(cardsAfter, cards.Hand.Count);
        if (cardsAfter == 1) Assert.Same(original, cards.Hand[0]);
        else Assert.Same(original, Assert.Single(cards.DiscardPile));
        string seen = events.Select(e => e switch
        {
            DuelEvent.Passed p when p.Combatant == wizard => $"Passed {p.Reason}",
            DuelEvent.SpellCast s when s.Result.Caster == wizard => $"SpellCast {s.Result.Outcome}",
            _ => "",
        }).Single(s => s != "");
        Assert.Equal(what, seen);
    }

    // ---- Reshuffle ----

    [Fact]
    public void Reshuffle_returns_discards_not_itself_not_the_hand_not_treasure_and_discarded_ones_come_back()
    {
        // Main s1 s2 s3 R1 R2 (ids 1-5, R1 and R2 are two copies of Reshuffle), side TR (id 6, a treasure Reshuffle).
        // Opening hand = the whole deck, no roll. Every cast uses roll 0.0. Piles after each round:
        //  1. discard s1 and R2 (ordinary discards), cast R1: it returns [s1 R2] to the deck and is itself out.
        //     hand s2 s3, deck s1 R2, out R1.
        //  2. refill takes the whole deck: hand s2 s3 s1 R2. Discard s3, cast R2 (a discarded Reshuffle, so it works and is
        //     now used): returns [s3]. hand s2 s1, deck s3, out R1 R2.
        //  3. refill: hand s2 s1 s3. Discard s2, draw TR (one card left, no roll), cast it: returns [s2]; the treasure
        //     Reshuffle is out. hand s1 s3 (untouched by the Reshuffle), deck s2, out R1 R2 TR.
        var cards = Piles([Skill("s1"), Skill("s2"), Skill("s3"), Again, Again], [Again]);
        var discarded = new Dictionary<int, Card>();
        var reshuffles = new List<string>();
        void Throw(CardSelection c, int id) { var card = c.Hand.Single(x => x.Id == id); discarded[id] = card; Assert.Equal(CardRequestResult.Done, c.Discard(card)); }
        var events = Solo(Wizard(cards), new W3Kit.Play(
            (_, c) => { Throw(c, 1); Throw(c, 5); return DuelAction.Cast(c.Hand.Single(x => x.Id == 4)); },
            (_, c) => { Assert.Equal("2 3 1 5", Nums(c.Hand)); Throw(c, 3); return DuelAction.Cast(c.Hand.Single(x => x.Id == 5)); },
            (_, c) =>
            {
                Assert.Equal("2 1 3", Nums(c.Hand));
                Throw(c, 2);
                c.DrawTreasure(out var t);
                Assert.Equal(6, t!.Id);
                return DuelAction.Cast(t);
            }), 3, 0.0, 0.0, 0.0);
        foreach (var r in events.OfType<DuelEvent.Reshuffled>()) reshuffles.Add(Nums(r.Cards));
        Assert.Equal(new[] { "1 5", "3", "2" }, reshuffles);
        // The very cards that were thrown away came back.
        var again = events.OfType<DuelEvent.Reshuffled>().ToArray();
        Assert.Same(discarded[1], again[0].Cards[0]);
        Assert.Same(discarded[5], again[0].Cards[1]);
        Assert.Equal("1 3", Nums(cards.Hand));
        Assert.Equal(1, cards.MainCount);
        Assert.Empty(cards.DiscardPile);
        Assert.Equal("4 5 6", Nums(cards.OutOfDuel));   // R1 and R2 were used, the treasure copy too
        Assert.Equal(0, cards.SideCount);
    }

    [Fact]
    public void A_discarded_treasure_card_is_out_and_a_Reshuffle_does_not_return_it()
    {
        // Main again s1, side t. Round 1: draw t (one card, no roll), pass. Round 2: discard s1 (ordinary) and t (treasure,
        // allowed now), cast Reshuffle (roll 0.0): only s1 returns. Control: the ordinary discard does come back.
        var cards = Piles([Again, Skill("s1")], [Skill("t")]);
        var events = Solo(Wizard(cards), new W3Kit.Play(
            (_, c) => { c.DrawTreasure(out Card? _); return DuelAction.Pass; },
            (_, c) =>
            {
                c.Discard(c.Hand.Single(x => x.Spell.Id == "s1"));
                c.Discard(c.Hand.Single(x => x.Spell.Id == "t"));
                return DuelAction.Cast(c.Hand.Single(x => x.Spell.Id == "again"));
            }), 2, 0.0);
        Assert.Equal("s1", Ids(Assert.Single(events.OfType<DuelEvent.Reshuffled>()).Cards));
        Assert.Equal("t again", Ids(cards.OutOfDuel));
        Assert.Equal(1, cards.MainCount);
        Assert.Empty(cards.Hand);
    }

    [Fact]
    public void A_Reshuffle_with_nothing_discarded_is_still_used_up_and_sends_no_event()
    {
        var cards = Piles([Again, Skill("s1")]);
        var events = Solo(Wizard(cards), new W3Kit.Play(Cast("again")), 1, 0.0);
        Assert.Empty(events.OfType<DuelEvent.Reshuffled>());
        Assert.True(Assert.Single(events.OfType<DuelEvent.SpellCast>()).Result.Landed);
        Assert.Equal("again", Ids(cards.OutOfDuel));
        Assert.Equal("s1", Ids(cards.Hand));
    }

    // ---- treasure charms, wards and traps ----

    [Theory]
    [InlineData("blade", true, 144)]     // 100 x 1.2 x 1.2: the treasure blade is another source
    [InlineData("blade", false, 120)]    // control: two ordinary copies are one source, the second waits
    [InlineData("shield", true, 25)]     // 100 x 0.5 x 0.5
    [InlineData("shield", false, 50)]
    [InlineData("trap", true, 144)]      // 100 x 1.2 x 1.2 (the traps sit on the foe)
    [InlineData("trap", false, 120)]
    public void Treasure_and_ordinary_copies_of_a_charm_or_ward_stack_but_identical_ones_do_not(string kind, bool treasure, int damage)
    {
        // Round 1: cast the ordinary card. Round 2: cast the treasure copy (drawn, one card in the side deck, no roll) or
        // the second ordinary copy. Round 3: one Hit of 100, landing on the foe (blade, trap) or on the wizard (shield,
        // cast by the foe). Three casts, three rolls of 0.0.
        SpellEffect effect = kind switch { "blade" => new BladeEffect(0.2), "shield" => new ShieldEffect(0.5), _ => new TrapEffect(0.2) };
        var buff = new Spell("buff", "buff", "fire", 0, 1.0, kind == "trap" ? TargetMode.SingleEnemy : TargetMode.SelfOrAlly, [effect]);
        var cards = treasure ? Piles([buff, Hit], [buff]) : Piles([buff, buff, Hit]);
        var wizard = Wizard(cards);
        var foe = Wizard(null, "foe");
        Combatant? buffTarget = kind == "trap" ? foe : null;
        var victim = kind == "shield" ? wizard : foe;
        Run(wizard, new W3Kit.Play(
                Cast("buff", buffTarget),
                (_, c) =>
                {
                    if (treasure) c.DrawTreasure(out Card? _);
                    return DuelAction.Cast(c.Hand.First(x => x.Spell.Id == "buff" && x.IsTreasure == treasure), buffTarget);
                },
                kind == "shield" ? Pass : Cast("hit", foe)),
            foe, kind == "shield" ? new W3Kit.Old(DuelAction.Pass, DuelAction.Pass, DuelAction.Cast(Hit, wizard)) : new W3Kit.Old(),
            3, DuelFormat.PvE, 0.0, 0.0, 0.0);
        Assert.Equal(1000 - damage, victim.Health);
    }

    [Theory]
    [InlineData(true, 760)]     // two treasure blades: 1000 - 120 - 120 (one blade per hit, the second waits)
    [InlineData(false, 756)]    // control, an ordinary and a treasure blade: 1000 - 144 - 100 (both go on the first hit)
    public void Two_identical_treasure_blades_do_not_stack_and_the_second_waits_for_the_next_hit(bool bothTreasure, int foeHealth)
    {
        // Rounds 1 and 2 put a blade on the wizard, rounds 3 and 4 hit for 100. 4 casts, and one treasure draw of two cards
        // (0.0) in the first variant.
        var blade = new Spell("blade", "blade", "fire", 0, 1.0, new BladeEffect(0.2));
        var cards = bothTreasure ? Piles([Hit, Hit], [blade, blade]) : Piles([blade, Hit, Hit], [blade]);
        var foe = Wizard(null, "foe");
        double[] rolls = bothTreasure ? new[] { 0.0, 0.0, 0.0, 0.0, 0.0 } : new[] { 0.0, 0.0, 0.0, 0.0 };
        Run(Wizard(cards), new W3Kit.Play(
                (_, c) =>
                {
                    if (bothTreasure) c.DrawTreasure(out Card? _);        // two cards left: one roll
                    return DuelAction.Cast(c.Hand.First(x => x.Spell.Id == "blade"));
                },
                (_, c) =>
                {
                    c.DrawTreasure(out Card? _);                          // one card left: no roll
                    return DuelAction.Cast(c.Hand.First(x => x.Spell.Id == "blade" && x.IsTreasure));
                },
                Cast("hit", foe), Cast("hit", foe)),
            foe, new W3Kit.Old(), 4, DuelFormat.PvE, rolls);
        Assert.Equal(foeHealth, foe.Health);
    }

    // ---- defeated wizards ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_defeated_wizard_healed_back_holds_the_same_cards_in_PvE(bool healed)
    {
        // Team A: wizard (9 cards s1..s9), healer. Team B: foe. The wizard goes first. Opening hand: 7 rolls of 0.0 =
        // s1..s7, deck s8 s9. Pips: the wizard has 0, +1 each round it stands.
        //  Round 1: pips (wizard 1). The wizard casts s1 (roll 0.0), the foe kills it (0.0). Hand s2..s7, pips 1.
        //  Round 2: it is down: no pip, no refill. The healer mends it (0.0) when 'healed', else passes.
        //  Round 3: when healed: pip (2) and a refill of one card from [s8 s9]: roll 0.5 = s9; the wizard casts the s2 it
        //           was holding when it fell (roll 0.0). Not healed: nothing happens to it at all.
        var cards = Piles(Skills(9));
        var wizard = Wizard(cards);
        var healer = Wizard(null, "healer");
        var foe = Wizard(null, "foe");
        IReadOnlyList<Card> heldWhenDown = [];
        int pipsWhenDown = -1;
        double[] rolls = healed
            ? [.. Enumerable.Repeat(0.0, 7), 0.0, 0.0, 0.0, 0.5, 0.0]
            : [.. Enumerable.Repeat(0.0, 7), 0.0, 0.0];
        var events = W3Kit.Go(new DuelState([wizard, healer], [foe]), new Dictionary<Combatant, IDuelController>
        {
            [wizard] = new W3Kit.Play(Cast("s1"), (_, _) => DuelAction.Cast(heldWhenDown[0])),
            [healer] = new W3Kit.Old(DuelAction.Pass, healed ? DuelAction.Cast(Mend, wizard) : DuelAction.Pass),
            [foe] = new W3Kit.Old(DuelAction.Cast(Kill, wizard)),
        }, 3, DuelFormat.PvE, 0, rolls, e =>
        {
            if (e is DuelEvent.Defeated { Combatant: var d } && d == wizard) { heldWhenDown = cards.Hand; pipsWhenDown = wizard.Pips.Count; }
        });

        Assert.Equal("2 3 4 5 6 7", Nums(heldWhenDown));
        Assert.Equal(1, pipsWhenDown);
        var draws = events.OfType<DuelEvent.CardsDrawn>().Where(e => e.Combatant == wizard).ToArray();
        if (healed)
        {
            Assert.Single(events.OfType<DuelEvent.Revived>());
            Assert.Equal(2, wizard.Pips.Count);                                // +1 in round 3 only
            Assert.Equal(2, draws.Length);                                     // the opening hand and the round 3 refill
            Assert.Equal("9", Nums(draws[1].Cards));
            Assert.Same(heldWhenDown[0], events.OfType<DuelEvent.SpellCast>().Last().Card);   // the s2 it held when it fell
            Assert.Equal("3 4 5 6 7 9", Nums(cards.Hand));
            Assert.Equal("1 2", Nums(cards.DiscardPile));
            for (int i = 1; i < heldWhenDown.Count; i++) Assert.Same(heldWhenDown[i], cards.Hand[i - 1]);
        }
        else
        {
            Assert.Empty(events.OfType<DuelEvent.Revived>());
            Assert.True(wizard.IsDefeated);
            Assert.Equal(1, wizard.Pips.Count);
            Assert.Single(draws);                                              // the opening hand only
            Assert.Equal(heldWhenDown.Count, cards.Hand.Count);
            for (int i = 0; i < heldWhenDown.Count; i++) Assert.Same(heldWhenDown[i], cards.Hand[i]);
        }
    }

    [Fact]
    public void A_defeated_wizard_healed_back_holds_the_same_cards_in_alternating_play()
    {
        // Team A: wizard (9 cards), healer. Team B: foe. Turn order wizard, foe, healer. Opening hand s1..s7 (7 rolls of
        // 0.0), deck s8 s9. Pips: the wizard has 0; round 1 gives 1.
        //  Round 1: wizard casts s1 (0.0), pip (2), refill one of [s8 s9]: roll 0.99 = s9, hand s2..s7 s9. Foe kills the
        //           wizard (0.0). Healer passes.
        //  Round 2: wizard is down: no turn, no pip, no refill. Foe passes. Healer mends the wizard (0.0).
        //  Round 3: wizard casts s2 (0.0), pip (3), refill the last deck card s8, no roll.
        var cards = Piles(Skills(9));
        var wizard = Wizard(cards);
        var healer = Wizard(null, "healer");
        var foe = Wizard(null, "foe");
        IReadOnlyList<Card> heldWhenDown = [];
        var round = 0;
        var seenInRoundTwo = new List<DuelEvent>();
        var events = W3Kit.Go(new DuelState([wizard, healer], [foe]), new Dictionary<Combatant, IDuelController>
        {
            [wizard] = new W3Kit.Play(Cast("s1"), (_, c) => DuelAction.Cast(heldWhenDown[0])),
            [healer] = new W3Kit.Old(DuelAction.Pass, DuelAction.Cast(Mend, wizard)),
            [foe] = new W3Kit.Old(DuelAction.Cast(Kill, wizard)),
        }, 3, DuelFormat.PvPAlternating, 0,
        [.. Enumerable.Repeat(0.0, 7), 0.0, 0.99, 0.0, 0.0, 0.0],
        e =>
        {
            if (e is DuelEvent.RoundStarted r) round = r.Round;
            if (e is DuelEvent.Defeated { Combatant: var d } && d == wizard) heldWhenDown = cards.Hand;
            if (round == 2) seenInRoundTwo.Add(e);
        });

        Assert.Equal("2 3 4 5 6 7 9", Nums(heldWhenDown));
        Assert.DoesNotContain(seenInRoundTwo, e => e is DuelEvent.PipGained { Combatant: var c } && c == wizard);
        Assert.DoesNotContain(seenInRoundTwo, e => e is DuelEvent.CardsDrawn { Combatant: var c } && c == wizard);
        Assert.Single(seenInRoundTwo.OfType<DuelEvent.Revived>());
        var cast = events.OfType<DuelEvent.SpellCast>().Last();
        Assert.Same(heldWhenDown[0], cast.Card);
        Assert.Equal(3, wizard.Pips.Count);
        Assert.Equal("3 4 5 6 7 9 8", Nums(cards.Hand));
        Assert.Equal("1 2", Nums(cards.DiscardPile));
    }

    // ---- selections ----

    [Fact]
    public void A_card_planned_in_PvE_is_cast_once_even_if_its_selection_is_used_during_resolution()
    {
        // Team A: foe (resolves first, passes). Team B: wizard, which plans a cast of card a and keeps its selection.
        // While the foe's pass is announced (the wizard has not cast yet) a handler tries to discard the planned card, discard
        // the other one and draw treasure through the kept selection: all refused. The cast then happens, once.
        var cards = Piles([Skill("a"), Skill("b")], [Skill("t")]);
        var wizard = Wizard(cards);
        var foe = Wizard(null, "foe");
        CardSelection? kept = null;
        Card? planned = null;
        var results = new List<CardRequestResult>();
        var events = W3Kit.Go(new DuelState([foe], [wizard]), new Dictionary<Combatant, IDuelController>
        {
            [foe] = new W3Kit.Old(),
            [wizard] = new W3Kit.Play((_, c) => { kept = c; planned = c.Hand[0]; return DuelAction.Cast(planned); }),
        }, 1, DuelFormat.PvE, 0, [0.0], e =>
        {
            if (e is DuelEvent.Passed { Combatant: var p } && p == foe)
            {
                results.Add(kept!.Discard(planned!));
                results.Add(kept.Discard(kept.Hand[1]));
                results.Add(kept.DrawTreasure(out var t));
                Assert.Null(t);
            }
        });
        Assert.Equal(new[] { CardRequestResult.SelectionEnded, CardRequestResult.SelectionEnded, CardRequestResult.SelectionEnded }, results);
        Assert.Same(planned, events.OfType<DuelEvent.SpellCast>().Single().Card);
        Assert.Equal("a", Ids(cards.DiscardPile));
        Assert.Equal("b", Ids(cards.Hand));
        Assert.Equal(1, cards.SideCount);
        Assert.Empty(events.OfType<DuelEvent.CardDiscarded>());
    }

    [Fact]
    public void Returning_a_card_that_was_just_discarded_is_a_pass_and_costs_no_roll()
    {
        // Round 1: discard a, then name it anyway: a pass (not in hand), no roll. Round 2: cast b normally (one roll).
        var cards = Piles([Skill("a"), Skill("b")]);
        var wizard = Wizard(cards);
        var events = Solo(wizard, new W3Kit.Play(
            (_, c) => { var a = c.Hand[0]; Assert.Equal(CardRequestResult.Done, c.Discard(a)); return DuelAction.Cast(a); },
            Cast("b")), 2, 0.0);
        Assert.Equal(new[] { PassReason.NotInHand }, Passes(events, wizard));
        Assert.Equal("a b", Ids(cards.DiscardPile));
        Assert.Empty(cards.Hand);
    }

    [Fact]
    public void A_plan_repeated_in_a_later_round_cannot_cast_the_same_card_twice()
    {
        // One card. The same action object is returned in rounds 1 and 2. Round 1 casts (roll 0.0); in round 2 the card
        // is in the discard pile, so it is a pass and uses no roll.
        var cards = Piles([Skill("only")], [Skill("reserve")]);   // + a spare treasure card nobody draws: out of cards is a loss (2026-12-09)
        var wizard = Wizard(cards);
        DuelAction? plan = null;
        var events = Solo(wizard, new W3Kit.Play(
            (_, c) => plan = DuelAction.Cast(c.Hand[0]),
            (_, _) => plan!), 2, 0.0);
        Assert.Single(events.OfType<DuelEvent.SpellCast>());
        Assert.Equal(new[] { PassReason.NotInHand }, Passes(events, wizard));
        Assert.Equal("only", Ids(cards.DiscardPile));
    }

    [Fact]
    public void Two_wizards_with_the_same_card_ids_cannot_touch_each_others_cards()
    {
        // Both wizards hold cards 1 and 2 (spells a and b). Wizard 1 plans a cast of its a and keeps its selection;
        // wizard 2, planning after it, calls the kept selection (ended), discards wizard 1's card through its own selection
        // (not in its hand) and names it in its action (a pass). Round 2: wizard 2 names wizard 1's SPELL, which only
        // matches its own copy (by spell id), and casts that.
        var mine = Piles([Skill("a"), Skill("b")]);
        var theirs = Piles([Skill("a"), Skill("b")]);
        var w1 = Wizard(mine, "w1");
        var w2 = Wizard(theirs, "w2");
        CardSelection? first = null;
        Card? w1a = null;
        var results = new List<CardRequestResult>();
        var events = W3Kit.Go(new DuelState([w1], [w2]), new Dictionary<Combatant, IDuelController>
        {
            [w1] = new W3Kit.Play((_, c) => { first = c; w1a = c.Hand[0]; return DuelAction.Cast(w1a); }),
            [w2] = new W3Kit.Play(
                (_, c) =>
                {
                    results.Add(first!.Discard(first.Hand[0]));
                    results.Add(c.Discard(w1a!));
                    Assert.Equal(w1a!.Id, c.Hand[0].Id);   // same id, another wizard's card
                    return DuelAction.Cast(w1a);
                },
                (_, _) => DuelAction.Cast(w1a!.Spell)),
        }, 2, DuelFormat.PvE, 0, [0.0, 0.0]);

        Assert.Equal(new[] { CardRequestResult.SelectionEnded, CardRequestResult.NotInHand }, results);
        Assert.Equal(new[] { PassReason.NotInHand }, Passes(events, w2));
        Assert.Equal("a", Ids(mine.DiscardPile));
        Assert.Equal("b", Ids(mine.Hand));
        Assert.Equal("a", Ids(theirs.DiscardPile));          // round 2: its own a, by spell id
        Assert.Same(theirs.DiscardPile[0], events.OfType<DuelEvent.SpellCast>().Last().Card);
        Assert.NotSame(mine.DiscardPile[0], theirs.DiscardPile[0]);
        Assert.Equal("b", Ids(theirs.Hand));
    }

    [Theory]
    [InlineData(-1, 1)]   // a plain cast of the spell takes the first copy
    [InlineData(1, 2)]    // control: naming the second copy takes the second
    public void Two_copies_of_one_spell_are_two_cards(int named, int usedId)
    {
        var twin = Skill("twin");
        var cards = Piles([twin, twin]);
        Solo(Wizard(cards), new W3Kit.Play((_, c) => named < 0 ? DuelAction.Cast(twin) : DuelAction.Cast(c.Hand[named])), 1, 0.0);
        Assert.Equal(3 - usedId, Assert.Single(cards.Hand).Id);
        Assert.Equal(usedId, Assert.Single(cards.DiscardPile).Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Selection_calls_after_the_end_are_refused_and_change_nothing_and_roll_nothing(bool throws)
    {
        // The controller keeps its selection and the engine goes on (or the controller throws). Afterwards every call on
        // the selection says SelectionEnded; the piles, the events and the roll count are the same as before the calls.
        var cards = Piles(Skills(3), [Skill("t1"), Skill("t2")]);
        CardSelection? kept = null;
        var counter = new W3Kit.Recording(new ScriptedRandom());
        var events = new List<DuelEvent>();
        var wizard = Wizard(cards);
        var foe = Wizard(null, "foe");
        var duel = new DuelState([wizard], [foe]);
        var who = new Dictionary<Combatant, IDuelController>
        {
            [wizard] = new W3Kit.Play((_, c) => { kept = c; return throws ? throw new InvalidOperationException("left") : DuelAction.Pass; }),
            [foe] = new W3Kit.Old(),
        };
        var ex = Record.Exception(() => new DuelEngine(counter).Run(duel, who, 1, DuelFormat.PvE, 0, events.Add));
        Assert.Equal(throws, ex is InvalidOperationException);

        string State() => $"{Nums(cards.Hand)}|{Nums(cards.DiscardPile)}|{Nums(cards.OutOfDuel)}|{cards.MainCount}|{cards.SideCount}";
        string before = State();
        int eventsBefore = events.Count;
        Assert.Equal(CardRequestResult.SelectionEnded, kept!.Discard(kept.Hand[0]));
        Assert.Equal(CardRequestResult.SelectionEnded, kept.DrawTreasure(out Card? drawn));
        Assert.Null(drawn);
        Assert.Equal(CardRequestResult.SelectionEnded, kept.Discard(kept.Hand[2]));
        Assert.Equal(before, State());
        Assert.Equal(eventsBefore, events.Count);
        Assert.Empty(counter.Rolls);
        // Control: an open selection does act (a stale answer must not be a refusal of everything).
        var open = Wizard(Piles(Skills(1)));
        Solo(open, new W3Kit.Play((_, c) => { Assert.Equal(CardRequestResult.Done, c.Discard(c.Hand[0])); return DuelAction.Pass; }));
    }

    // ---- what a duel allows ----

    [Theory]
    [InlineData(DuelFormat.PvE, 1, "free noPvP lv5")]                  // PvE ignores the level, drops the card not allowed in PvE
    [InlineData(DuelFormat.PvE, 99, "free noPvP lv5")]
    [InlineData(DuelFormat.PvPAlternating, 4, "free noPvE")]          // one level below the card: left out
    [InlineData(DuelFormat.PvPAlternating, 5, "free noPvE lv5")]      // the same level: allowed
    [InlineData(DuelFormat.PvPAlternating, 6, "free noPvE lv5")]
    public void Cards_a_duel_does_not_allow_can_never_be_drawn(DuelFormat format, int level, string kept)
    {
        // The same four cards in the main deck and the side deck. The main deck is the opening hand (at most 4 cards, no
        // roll). The side deck is then drawn card by card (k left: k-1 rolls of 0.0 = first, second, ...), so the exact
        // set that can come out is observed, and the cards left out are all in the out-of-duel pile.
        Spell[] all =
        [
            Skill("free"), Skill("noPvP") with { AllowedInPvP = false }, Skill("noPvE") with { AllowedInPvE = false },
            Skill("lv5") with { PvPLevel = 5 },
        ];
        var cards = Piles(all, all, level);
        int k = kept.Split(' ').Length;
        var drawn = new List<string>();
        CardRequestResult last = default;
        Run(Wizard(cards), new W3Kit.Play((_, c) =>
            {
                Assert.Equal(kept, Ids(c.Hand));
                while (true)
                {
                    last = c.DrawTreasure(out var t);
                    if (last != CardRequestResult.Done) break;
                    drawn.Add(t!.Spell.Id);
                }
                return DuelAction.Pass;
            }), Wizard(null, "foe"), new W3Kit.Old(), 1, format, Enumerable.Repeat(0.0, k - 1).ToArray());
        Assert.Equal(kept, string.Join(" ", drawn));
        Assert.Equal(CardRequestResult.SideDeckEmpty, last);
        Assert.Equal(2 * (4 - k), cards.OutOfDuel.Count);
        Assert.DoesNotContain(cards.Hand.Concat(cards.OutOfDuel).Where(c => !kept.Split(' ').Contains(c.Spell.Id)), c => cards.Hand.Contains(c));
    }

    [Theory]
    [InlineData(DuelFormat.PvE)]
    [InlineData(DuelFormat.PvPAlternating)]
    public void Banned_cards_are_never_in_a_hand_over_many_seeded_duels(DuelFormat format)
    {
        // 12 cards a wizard may use and 8 it may not in this format (PvE: not allowed in PvE; PvP: not allowed in PvP, or
        // a PvP level of 9 against level 3), then the same again in the side deck. The wizard discards three cards and
        // draws three treasure cards every turn, so refills and draws both have to pick around the banned ones.
        // Every card that ever reaches a hand (opening hand, refill, treasure draw) is an allowed one.
        bool pve = format == DuelFormat.PvE;
        Spell Ok(int i) => Skill("ok" + i, accuracy: 0.5);
        Spell Banned(int i) => pve ? Skill("ban" + i, accuracy: 0.5) with { AllowedInPvE = false }
            : i % 2 == 0 ? Skill("ban" + i, accuracy: 0.5) with { AllowedInPvP = false }
            : Skill("ban" + i, accuracy: 0.5) with { PvPLevel = 9 };
        for (int seed = 0; seed < 40; seed++)
        {
            var main = Enumerable.Range(0, 12).Select(Ok).Concat(Enumerable.Range(0, 8).Select(Banned)).ToArray();
            var side = Enumerable.Range(0, 4).Select(i => Skill("okside" + i)).Concat(Enumerable.Range(0, 4).Select(i => Banned(100 + i))).ToArray();
            var cards = Piles(main, side, level: 3);
            var wizard = Wizard(cards);
            var foe = Wizard(null, "foe");
            var seen = new List<Card>();
            var turn = new Func<Combatant, CardSelection, DuelAction>((_, c) =>
            {
                foreach (var card in c.Hand.Take(3)) c.Discard(card);
                for (int i = 0; i < 3; i++) c.DrawTreasure(out Card? _);
                return c.Hand.Count > 0 ? DuelAction.Cast(c.Hand[0]) : DuelAction.Pass;
            });
            new DuelEngine(new SeededRandom(seed)).Run(new DuelState([wizard], [foe]), new Dictionary<Combatant, IDuelController>
            {
                [wizard] = new W3Kit.Play(Enumerable.Repeat(turn, 12).ToArray()), [foe] = new W3Kit.Old(),
            }, 12, format, 0, e =>
            {
                if (e is DuelEvent.CardsDrawn { Combatant: var w } d && w == wizard) seen.AddRange(d.Cards);
                if (e is DuelEvent.TreasureDrawn t) seen.Add(t.Card);
            });
            Assert.True(seen.Count >= 12, $"seen {seen.Count}");
            Assert.All(seen, c => Assert.StartsWith("ok", c.Spell.Id));
            Assert.Equal(12, cards.OutOfDuel.Count(c => c.Spell.Id.StartsWith("ban")));   // all of them, from both decks
        }
    }

    // ---- more engine rules ----

    [Fact]
    public void A_plain_cast_uses_the_ordinary_copy_first_then_the_treasure_copy_then_passes()
    {
        // Hand: ordinary s (id 1), treasure s (id 2, drawn in round 1; one card left, no roll). The controller only ever
        // names the spell. Rounds 1 and 2 cast the ordinary and then the treasure copy (rolls 0.0, 0.0); in round 3 neither
        // is left, so it is a pass with no roll.
        // A spare treasure card "reserve" stays in the side deck (out of cards is a loss, 2026-12-09: without it round 3 would never be reached). It is never
        // cast, and the treasure draw now picks of two cards, so it takes one more roll: 0.0 is index 0, the treasure copy of s.
        var s = Skill("s");
        var cards = Piles([s], [s, Skill("reserve")]);
        var wizard = Wizard(cards);
        var plain = DuelAction.Cast(s);
        var events = Solo(wizard, new W3Kit.Play(
            (_, c) => { c.DrawTreasure(out Card? _); return plain; }, (_, _) => plain, (_, _) => plain), 3, 0.0, 0.0, 0.0);
        Assert.Equal(new[] { 1, 2 }, events.OfType<DuelEvent.SpellCast>().Select(e => e.Card!.Id));
        Assert.Equal(new[] { PassReason.NotInHand }, Passes(events, wizard));
        Assert.Equal("1", Nums(cards.DiscardPile));
        Assert.Equal("2", Nums(cards.OutOfDuel));
    }

    [Theory]
    [InlineData(true, 1, 6, 0)]    // it falls on its own turn: no pip, no refill (hand 6, 2 cards still in the deck)
    [InlineData(false, 2, 7, 1)]   // control: it survives: a pip, and a refill of one of the two deck cards
    public void A_wizard_that_falls_on_its_own_turn_in_alternating_play_gets_no_pip_and_no_refill(bool dies, int pips, int hand, int refills)
    {
        // Team A: wizard (deck: the spell, then s2 .. s9), an ally to keep the duel going. Team B: a foe. The opening hand
        // is s1 + s2 .. s7 (7 rolls of 0.0), the deck s8 s9. The wizard's spell, rolled at 0.0, is a 5000-damage hit on
        // itself ('dies') or harmless. It starts with 0 pips and gains one in round 1.
        var spell = dies ? new Spell("s1", "s1", "fire", 0, 1.0, TargetMode.Self, [new DamageEffect(5000)]) : Skill("s1");
        var cards = Piles([spell, .. Skills(8, 2)]);
        var wizard = Wizard(cards);
        var ally = Wizard(null, "ally");
        var foe = Wizard(null, "foe");
        var events = W3Kit.Go(new DuelState([wizard, ally], [foe]), new Dictionary<Combatant, IDuelController>
        {
            [wizard] = new W3Kit.Play(Cast("s1")), [ally] = new W3Kit.Old(), [foe] = new W3Kit.Old(),
        }, 1, DuelFormat.PvPAlternating, 0, dies ? [.. Enumerable.Repeat(0.0, 7), 0.0] : [.. Enumerable.Repeat(0.0, 7), 0.0, 0.5]);
        Assert.Equal(dies, wizard.IsDefeated);
        Assert.Equal(pips, wizard.Pips.Count);
        Assert.Equal(hand, cards.Hand.Count);
        Assert.Equal(1 + refills, events.OfType<DuelEvent.CardsDrawn>().Count(e => e.Combatant == wizard));
    }

    [Theory]
    [InlineData(DuelFormat.PvE)]
    [InlineData(DuelFormat.PvPAlternating)]
    public void A_stunned_wizard_is_not_asked_to_choose_so_it_cannot_discard_or_draw(DuelFormat format)
    {
        // The wizard is first. Round 1: it chooses (asked), then the foe stuns it (roll 0.0). Round 2: stunned, so its
        // controller is not called at all; the stun is used up. Round 3: asked again.
        var cards = Piles(Skills(2), [Skill("t")]);
        var wizard = Wizard(cards);
        var foe = Wizard(null, "foe");
        var asked = new List<int>();
        int round = 0;
        Func<Combatant, CardSelection, DuelAction> ask = (_, _) => { asked.Add(round); return DuelAction.Pass; };
        var events = W3Kit.Go(new DuelState([wizard], [foe]), new Dictionary<Combatant, IDuelController>
        {
            [wizard] = new W3Kit.Play(ask, ask), [foe] = new W3Kit.Old(DuelAction.Cast(Daze, wizard)),
        }, 3, format, 0, [0.0], e => { if (e is DuelEvent.RoundStarted r) round = r.Round; });
        Assert.Equal(new[] { 1, 3 }, asked);
        Assert.Equal(new[] { PassReason.ChoseTo, PassReason.Stunned, PassReason.ChoseTo }, Passes(events, wizard));
    }

    [Fact]
    public void Greedy_with_a_hand_casts_Reshuffle_only_when_the_deck_is_empty_and_the_discard_pile_is_not()
    {
        // Deck: Reshuffle (1 pip, so the dearest card) and s1 (free). The wizard has 1 pip in round 1 (affordable) but the
        // deck is empty and nothing is discarded, so Reshuffle would do nothing: it casts s1. In round 2 the deck is
        // still empty and s1 is in the discard pile: now it casts Reshuffle. Round 3: s1 is back in hand and Reshuffle is out.
        var dear = new Spell("again", "again", "fire", 1, 1.0, new ReshuffleEffect());
        var cards = Piles([dear, Skill("s1")]);
        var events = Solo(Wizard(cards), new GreedyAiController([]), 3, 0.0, 0.0, 0.0);
        Assert.Equal(new[] { "s1", "again", "s1" }, events.OfType<DuelEvent.SpellCast>().Select(e => e.Result.Spell.Id));
    }

    [Fact]
    public void Greedy_with_a_hand_keeps_Reshuffle_while_there_are_cards_left_to_draw()
    {
        // Reshuffle and eight free cards. Opening hand: seven rolls of 0.0 = again s1..s6, deck s7 s8. Round 1 casts s1. Round 2
        // refills one of two (roll 0.0 = s7) with s1 in the discard pile and s8 still in the deck: it casts s2, not the dearer
        // Reshuffle. Round 3 refills the last card (no roll), the deck is empty: now it casts Reshuffle.
        var dear = new Spell("again", "again", "fire", 1, 1.0, new ReshuffleEffect());
        var cards = Piles([dear, .. Skills(8)]);
        var events = Solo(Wizard(cards), new GreedyAiController([]), 3, [.. Enumerable.Repeat(0.0, 7), 0.0, 0.0, 0.0, 0.0]);
        Assert.Equal(new[] { "s1", "s2", "again" }, events.OfType<DuelEvent.SpellCast>().Select(e => e.Result.Spell.Id));
    }
}

/// <summary>
/// Conservation and listener-neutrality over hundreds of seeded random duels (both formats, 1v1 to 3v3, creatures and
/// wizards mixed). The controllers are chaotic: they discard at random, draw treasure at random, keep old selections and call
/// them, discard cards that are not in hand, and name stale, foreign or unknown cards. After every event the cards of every
/// wizard are counted; at the end every card id is reconciled against the event stream.
/// </summary>
public class W3ConservationTests
{
    private const int Duels = 320;

    // ---- the cast of cards ----

    private static Spell One(string id, int pips, double accuracy, SpellEffect effect) => new(id, id, "fire", pips, accuracy, effect);
    private static Spell One(string id, int pips, double accuracy, TargetMode mode, SpellEffect effect) => new(id, id, "fire", pips, accuracy, mode, [effect]);

    private static readonly Spell[] Pool =
    [
        One("strike", 1, 0.75, new DamageEffect(60, 120)),
        One("zap", 0, 0.5, new DamageEffect(40)),                       // low accuracy
        One("smash", 3, 0.6, new DamageEffect(400, 600)),
        One("exec", 2, 0.7, new DamageEffect(5000)),                    // kills
        One("burn", 1, 0.9, new DotEffect(80, 3)),
        One("daze", 0, 0.6, new StunEffect()),
        One("mend", 1, 0.9, new HealEffect(600)),                       // heals, so it revives
        One("rally", 2, 0.9, TargetMode.AllAllies, new HealEffect(300)),
        One("blade", 0, 1.0, new BladeEffect(0.2)),
        One("ward", 0, 1.0, new ShieldEffect(0.3)),
        One("snare", 0, 1.0, new TrapEffect(0.3)),
        One("sweep", 2, 0.8, TargetMode.AllEnemies, new DamageEffect(100, 150)),
        One("glow", 0, 1.0, TargetMode.Self, new AuraEffect(0.1, -0.1, 2)),
        One("again", 0, 0.7, new ReshuffleEffect()),                    // low accuracy Reshuffle
        One("again1", 1, 1.0, new ReshuffleEffect()),
        One("noPvP", 0, 0.8, new DamageEffect(50)) with { AllowedInPvP = false },
        One("noPvE", 0, 0.8, new DamageEffect(50)) with { AllowedInPvE = false },
        One("lvl3", 0, 0.8, new DamageEffect(50)) with { PvPLevel = 3 },
        One("lvl6", 0, 0.8, new DamageEffect(50)) with { PvPLevel = 6 },
    ];

    private static readonly Spell[] Reshuffles = [Pool[13], Pool[14]];

    // ---- bookkeeping ----

    private sealed class Tally
    {
        private readonly Dictionary<string, int> _n = new();
        public int this[string key] => _n.GetValueOrDefault(key);
        public void Hit(string key) => _n[key] = _n.GetValueOrDefault(key) + 1;
        public string Dump() => string.Join(", ", _n.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}"));
        /// <summary>Every selection any wizard was ever given, so one wizard can call another's closed selection.</summary>
        public List<CardSelection> Selections { get; } = new();
    }

    private sealed class Model(int main, int total)
    {
        public readonly HashSet<int> Main = new(Enumerable.Range(1, main));
        public readonly HashSet<int> Side = new(Enumerable.Range(main + 1, total - main));
        public readonly HashSet<int> Hand = new(), Discard = new(), Out = new();
        public bool ReshufflePending;

        public static void Move(HashSet<int> from, HashSet<int> to, int id, string what)
        {
            Assert.True(from.Remove(id), $"{what}: card {id} was not where the events say");
            Assert.True(to.Add(id), $"{what}: card {id} is in two places");
        }
    }

    private sealed class Rig
    {
        public required DuelState State;
        public required Dictionary<Combatant, IDuelController> Who;
        public required List<Combatant> All;
        public required DuelFormat Format;
        public required Dictionary<Combatant, int> Total;
        public required Dictionary<Combatant, int> MainAtStart;
        public required List<Chaos> Controllers;
        public IEnumerable<Combatant> Wizards => All.Where(c => c.Cards is not null);
    }

    private sealed record Result(string Outcome, string State, List<double> Rolls, string Log);

    // ---- the chaotic controller ----

    private sealed class Chaos(Random r, IReadOnlyList<Combatant> everyone, Tally tally, W3Kit.Recording rng) : IDuelController
    {
        public List<string> Log { get; } = new();
        private readonly List<Card> _gone = new();

        private Combatant? RandomTarget() => r.NextDouble() < 0.1 ? null : everyone[r.Next(everyone.Count)];

        private static string Snap(CardPiles p) =>
            $"{W3Kit.Nums(p.Hand)}|{W3Kit.Nums(p.DiscardPile)}|{W3Kit.Nums(p.OutOfDuel)}|{p.MainCount}|{p.SideCount}";

        private void Expect(CardRequestResult actual, params CardRequestResult[] allowed)
        {
            Assert.Contains(actual, allowed);
            tally.Hit("result:" + actual);
        }

        /// <summary>A creature (no hand): any spell of the pool at a random target, or a pass.</summary>
        public DuelAction SelectAction(DuelState duel, Combatant actor)
        {
            if (r.NextDouble() < 0.15) { Log.Add($"{actor.Name} pass"); return DuelAction.Pass; }
            var spell = Pool[r.Next(Pool.Length)];
            var target = RandomTarget();
            Log.Add($"{actor.Name} {spell.Id} {target?.Name}");
            return DuelAction.Cast(spell, target);
        }

        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
        {
            if (cards is null) return SelectAction(duel, actor);
            var piles = actor.Cards!;

            // Old selections, mine and others': every call is refused and changes nothing, rolls nothing.
            foreach (var old in tally.Selections.Where(_ => r.NextDouble() < 0.4).ToList())
            {
                string before = Snap(piles);
                int rolls = rng.Rolls.Count;
                var hand = piles.Hand;
                if (hand.Count > 0) Expect(old.Discard(hand[r.Next(hand.Count)]), CardRequestResult.SelectionEnded);
                Expect(old.DrawTreasure(out var t), CardRequestResult.SelectionEnded);
                Assert.Null(t);
                Assert.Equal(before, Snap(piles));
                Assert.Equal(rolls, rng.Rolls.Count);
            }
            tally.Selections.Add(cards);
            if (tally.Selections.Count > 8) tally.Selections.RemoveAt(0);

            var drawn = new HashSet<Card>();

            void Discard(Card card)
            {
                var hand = piles.Hand;
                var expected = !hand.Contains(card) ? CardRequestResult.NotInHand
                    : drawn.Contains(card) ? CardRequestResult.DrawnThisTurn : CardRequestResult.Done;
                string before = Snap(piles);
                int rolls = rng.Rolls.Count;
                var actual = cards.Discard(card);
                Expect(actual, expected);
                Assert.Equal(rolls, rng.Rolls.Count);
                if (actual == CardRequestResult.Done)
                {
                    Assert.DoesNotContain(card, piles.Hand);
                    Assert.Equal(hand.Count - 1, piles.Hand.Count);
                    _gone.Add(card);
                    tally.Hit(card.IsTreasure ? "discard:treasure" : "discard:ordinary");
                }
                else Assert.Equal(before, Snap(piles));
            }

            void Draw()
            {
                var hand = piles.Hand;
                int side = piles.SideCount;
                bool full = hand.Count >= CardPiles.MaxHand, empty = side == 0;
                var allowed = full && empty ? [CardRequestResult.HandFull, CardRequestResult.SideDeckEmpty]
                    : full ? [CardRequestResult.HandFull] : empty ? [CardRequestResult.SideDeckEmpty] : new[] { CardRequestResult.Done };
                string before = Snap(piles);
                int rolls = rng.Rolls.Count;
                var actual = cards.DrawTreasure(out var t);
                Expect(actual, allowed);
                if (actual == CardRequestResult.Done)
                {
                    Assert.True(t!.IsTreasure);
                    Assert.Contains(t, piles.Hand);
                    Assert.Equal(side - 1, piles.SideCount);
                    Assert.Equal(rolls + (side > 1 ? 1 : 0), rng.Rolls.Count);   // one roll when there is a choice
                    drawn.Add(t);
                    tally.Hit("draw");
                    if (r.NextDouble() < 0.5) Discard(t);                          // refused: it was drawn this turn
                }
                else
                {
                    Assert.Null(t);
                    Assert.Equal(before, Snap(piles));
                    Assert.Equal(rolls, rng.Rolls.Count);
                }
            }

            int steps = r.Next(0, 6);
            for (int i = 0; i < steps; i++)
            {
                double p = r.NextDouble();
                var hand = piles.Hand;
                if (p < 0.30 && hand.Count > 0) Discard(hand[r.Next(hand.Count)]);
                else if (p < 0.62) Draw();
                else if (p < 0.72)
                {
                    var others = everyone.Where(c => c != actor && c.Cards is { Hand.Count: > 0 }).ToList();
                    if (others.Count > 0) Discard(others[r.Next(others.Count)].Cards!.Hand[0]);    // someone else's card
                }
                else if (p < 0.82 && _gone.Count > 0) Discard(_gone[r.Next(_gone.Count)]);          // a card thrown or cast before
                else if (p < 0.90 && hand.Count > 0) { var c = hand[r.Next(hand.Count)]; Discard(c); Discard(c); }
                else if (drawn.Count > 0) Discard(drawn.First());
            }

            // The action: a card in hand, someone else's card, an old card, a spell that may not be in hand, a card just
            // thrown away, or a pass.
            double q = r.NextDouble();
            var now = piles.Hand;
            DuelAction action;
            if (q < 0.50 && now.Count > 0)
            {
                var card = now[r.Next(now.Count)];
                _gone.Add(card);
                action = DuelAction.Cast(card, RandomTarget());
            }
            else if (q < 0.60 && everyone.Any(c => c != actor && c.Cards is { Hand.Count: > 0 }))
            {
                var others = everyone.Where(c => c != actor && c.Cards is { Hand.Count: > 0 }).ToList();
                action = DuelAction.Cast(others[r.Next(others.Count)].Cards!.Hand[0], RandomTarget());
            }
            else if (q < 0.68 && _gone.Count > 0) action = DuelAction.Cast(_gone[r.Next(_gone.Count)], RandomTarget());
            else if (q < 0.78) action = DuelAction.Cast(Pool[r.Next(Pool.Length)], RandomTarget());
            else if (q < 0.86 && now.Count > 0)
            {
                var card = now[r.Next(now.Count)];
                if (!drawn.Contains(card)) { Discard(card); action = DuelAction.Cast(card, RandomTarget()); }   // then name it
                else action = DuelAction.Pass;
            }
            else action = DuelAction.Pass;

            Log.Add($"{actor.Name} {(action.IsPass ? "pass" : action.Spell!.Id + "#" + action.Card?.Id)} {action.Target?.Name}");
            return action;
        }
    }

    // ---- building and running a duel ----

    private static CardPiles RandomPiles(Random r)
    {
        var main = Enumerable.Range(0, 4 + r.Next(13)).Select(_ => Pool[r.Next(Pool.Length)]).ToList();
        if (r.NextDouble() < 0.85) main.Insert(r.Next(main.Count + 1), Reshuffles[r.Next(2)]);
        var side = Enumerable.Range(0, r.Next(6)).Select(_ => Pool[r.Next(Pool.Length)]).ToList();
        if (r.NextDouble() < 0.3) side.Add(Reshuffles[r.Next(2)]);
        return new CardPiles(main, side, wizardLevel: 1 + r.Next(6));
    }

    private static Rig Build(int seed, W3Kit.Recording rng, Tally tally)
    {
        var r = new Random(seed * 7 + 13);
        var format = seed % 2 == 0 ? DuelFormat.PvE : DuelFormat.PvPAlternating;
        int na = seed % 7 == 0 ? 3 : 1 + r.Next(3), nb = seed % 7 == 0 ? 3 : 1 + r.Next(3);
        var a = new List<Combatant>();
        var b = new List<Combatant>();
        for (int i = 0; i < na + nb; i++)
        {
            bool teamA = i < na;
            bool wizard = i == 0 || r.NextDouble() < 0.7;
            var c = new Combatant((teamA ? "A" : "B") + (teamA ? i : i - na), "fire",
                maxHealth: wizard ? 250 + r.Next(650) : 300 + r.Next(400),
                startingPips: r.Next(5),
                powerPipChance: r.NextDouble() < 0.3 ? 0.25 : 0.0,
                critChance: r.NextDouble() < 0.3 ? 0.2 : 0.0,
                blockChance: r.NextDouble() < 0.3 ? 0.5 : 0.0,
                cards: wizard ? RandomPiles(r) : null);
            (teamA ? a : b).Add(c);
        }
        var all = a.Concat(b).ToList();
        var controllers = all.Select((_, i) => new Chaos(new Random(seed * 131 + i), all, tally, rng)).ToList();
        return new Rig
        {
            State = new DuelState(a, b),
            Who = all.Select((c, i) => (c, i)).ToDictionary(x => x.c, x => (IDuelController)controllers[x.i]),
            All = all,
            Format = format,
            Total = all.Where(c => c.Cards is not null).ToDictionary(c => c, c => c.Cards!.MainCount + c.Cards.SideCount),
            MainAtStart = all.Where(c => c.Cards is not null).ToDictionary(c => c, c => c.Cards!.MainCount),
            Controllers = controllers,
        };
    }

    private static string Describe(Combatant c)
    {
        string s = $"{c.Name} hp{c.Health} pips{c.Pips.PlainPips}+{c.Pips.PowerPips} stun{c.StunBlocks}/{c.StunnedNextAction} " +
                   $"ch{c.ActiveCharms.Count} wd{c.ActiveWards.Count} ot{c.ActiveOverTimeCount} au{c.ActiveAuraCount}";
        if (c.Cards is { } p) s += $" [{W3Kit.Nums(p.Hand)}|{W3Kit.Nums(p.DiscardPile)}|{W3Kit.Nums(p.OutOfDuel)}|{p.MainCount}|{p.SideCount}]";
        return s;
    }

    /// <summary>Runs one seeded duel. With <paramref name="listen"/> every event is counted against the cards, the model
    /// built from the event stream is reconciled at the end, and coverage is tallied.</summary>
    private static Result Execute(int seed, bool listen, Tally tally)
    {
        var rng = new W3Kit.Recording(new SeededRandom(seed));
        var rig = Build(seed, rng, tally);
        var models = rig.Wizards.ToDictionary(w => w, w => new Model(rig.MainAtStart[w], rig.Total[w]));
        int round = 0;

        void Observe(DuelEvent e)
        {
            foreach (var w in rig.Wizards) W3Kit.Audit(w.Cards!, rig.Total[w], e.GetType().Name);
            foreach (var (w, m) in models.Where(x => x.Value.ReshufflePending))
                Assert.True(e is DuelEvent.Reshuffled rs && rs.Combatant == w, $"{w.Name}: a Reshuffle that landed with a discard pile sent no Reshuffled event");
            Apply(e, models, tally, ref round);
        }

        var outcome = new DuelEngine(rng).Run(rig.State, rig.Who, 40, rig.Format, null, listen ? Observe : null);

        if (listen)
        {
            foreach (var (w, m) in models)
            {
                Assert.False(m.ReshufflePending);
                var p = w.Cards!;
                Assert.Equal(m.Hand.Order(), p.Hand.Select(c => c.Id).Order());
                Assert.Equal(m.Discard.Order(), p.DiscardPile.Select(c => c.Id).Order());
                Assert.Equal(m.Out.Order(), p.OutOfDuel.Select(c => c.Id).Order());
                Assert.Equal(m.Main.Count, p.MainCount);
                Assert.Equal(m.Side.Count, p.SideCount);
                var union = m.Main.Concat(m.Side).Concat(m.Hand).Concat(m.Discard).Concat(m.Out).ToList();
                Assert.Equal(Enumerable.Range(1, rig.Total[w]), union.Order());   // every id exactly once
            }
            tally.Hit(rig.Format == DuelFormat.PvE ? "format:PvE" : "format:PvP");
            if (rig.State.TeamA.Count == 3 && rig.State.TeamB.Count == 3) tally.Hit("3v3");
            if (rig.All.Any(c => c.Cards is null)) tally.Hit("has creature");
            tally.Hit(outcome.HasWinner ? "won" : "no winner");
        }

        string summary = $"{outcome.Rounds} {outcome.DrawByRoundLimit} {string.Join(",", outcome.Winner?.Select(c => c.Name) ?? [])}";
        return new Result(summary, string.Join("\n", rig.All.Select(Describe)), rng.Rolls, string.Join("\n", rig.Controllers.Select(c => string.Join(";", c.Log))));
    }

    private static void Apply(DuelEvent e, Dictionary<Combatant, Model> models, Tally tally, ref int round)
    {
        switch (e)
        {
            case DuelEvent.DuelStarted:
                foreach (var (w, m) in models)
                {
                    foreach (var card in w.Cards!.OutOfDuel)
                    {
                        Assert.True(m.Main.Remove(card.Id) || m.Side.Remove(card.Id), "a filtered card was not in a deck");
                        m.Out.Add(card.Id);
                        tally.Hit("filtered at start");
                    }
                }
                break;
            case DuelEvent.RoundStarted r:
                round = r.Round;
                break;
            case DuelEvent.CardsDrawn d when models.TryGetValue(d.Combatant, out var m):
                foreach (var c in d.Cards) Model.Move(m.Main, m.Hand, c.Id, "drawn");
                if (round > 1) tally.Hit("refill");
                break;
            case DuelEvent.TreasureDrawn t when models.TryGetValue(t.Combatant, out var m):
                Model.Move(m.Side, m.Hand, t.Card.Id, "treasure drawn");
                tally.Hit("treasure drawn");
                break;
            case DuelEvent.CardDiscarded x when models.TryGetValue(x.Combatant, out var m):
                Model.Move(m.Hand, x.Card.IsTreasure ? m.Out : m.Discard, x.Card.Id, "discarded");
                break;
            case DuelEvent.SpellCast s:
            {
                var caster = s.Result.Caster;
                Assert.Equal(caster.Cards is null, s.Card is null);
                string kind = s.Card is null ? "creature" : s.Card.IsTreasure ? "treasure" : "ordinary";
                tally.Hit($"cast {s.Result.Outcome} {kind}");
                if (s.Card is not null && models.TryGetValue(caster, out var m))
                {
                    Assert.Contains(s.Card.Id, m.Hand);
                    bool reshuffle = s.Result.Spell.IsReshuffle;
                    if (s.Result.Landed)
                    {
                        Model.Move(m.Hand, s.Card.IsTreasure || reshuffle ? m.Out : m.Discard, s.Card.Id, "landed");
                        if (reshuffle)
                        {
                            tally.Hit(s.Card.IsTreasure ? "reshuffle landed treasure" : "reshuffle landed");
                            if (m.Discard.Count > 0) m.ReshufflePending = true; else tally.Hit("reshuffle landed on nothing");
                        }
                    }
                    else if (s.Result.Outcome == CastOutcome.Fizzled)
                    {
                        Model.Move(m.Hand, s.Card.IsTreasure ? m.Side : m.Main, s.Card.Id, "fizzled");
                        if (reshuffle) tally.Hit("reshuffle fizzled");
                    }
                }
                break;
            }
            case DuelEvent.Reshuffled rs when models.TryGetValue(rs.Combatant, out var m):
                Assert.True(m.ReshufflePending);
                Assert.Equal(m.Discard.Order(), rs.Cards.Select(c => c.Id).Order());   // the whole discard pile goes back
                foreach (var c in rs.Cards)
                {
                    Assert.False(c.IsTreasure);
                    Model.Move(m.Discard, m.Main, c.Id, "reshuffled");
                }
                m.ReshufflePending = false;
                tally.Hit("reshuffled");
                break;
            case DuelEvent.Passed p:
                tally.Hit("pass " + p.Reason);
                if (p.Reason == PassReason.Stunned && models.ContainsKey(p.Combatant)) tally.Hit("wizard stunned");
                break;
            case DuelEvent.Defeated df:
                tally.Hit(models.ContainsKey(df.Combatant) ? "wizard defeated" : "defeated");
                break;
            case DuelEvent.Revived rv:
                tally.Hit(models.ContainsKey(rv.Combatant) ? "wizard revived" : "revived");
                break;
            case DuelEvent.StunBlocked:
                tally.Hit("stun blocked");
                break;
        }
    }

    // ---- the tests ----

    [Fact]
    public void No_card_is_ever_lost_or_copied_in_hundreds_of_random_duels()
    {
        var tally = new Tally();
        for (int seed = 0; seed < Duels; seed++) Execute(seed, listen: true, tally);

        string[] seen =
        [
            "format:PvE", "format:PvP", "3v3", "has creature", "won", "filtered at start", "refill",
            "treasure drawn", "draw", "discard:ordinary", "discard:treasure",
            "cast Resolved ordinary", "cast Resolved treasure", "cast Fizzled ordinary", "cast Fizzled treasure",
            "cast Rejected ordinary", "cast Resolved creature", "cast Fizzled creature",
            "reshuffled", "reshuffle landed", "reshuffle landed treasure", "reshuffle landed on nothing", "reshuffle fizzled",
            "pass ChoseTo", "pass NoCards", "pass Stunned", "pass TargetUnavailable", "pass NotInHand", "pass NothingPlanned",
            "defeated", "revived", "wizard defeated", "wizard revived", "wizard stunned", "stun blocked",
            "result:Done", "result:SelectionEnded", "result:NotInHand", "result:DrawnThisTurn", "result:HandFull", "result:SideDeckEmpty",
        ];
        foreach (var key in seen) Assert.True(tally[key] > 0, $"never happened in {Duels} duels: {key} (counts: {tally.Dump()})");
    }

    [Fact]
    public void The_same_duels_play_out_identically_with_and_without_a_listener()
    {
        // Outcome, the full end state of every combatant (health, pips, effects, every pile), the exact sequence of
        // rolls and every choice the controllers made, event by event.
        for (int seed = 0; seed < Duels; seed++)
        {
            var quiet = Execute(seed, listen: false, new Tally());
            var heard = Execute(seed, listen: true, new Tally());
            Assert.Equal(quiet.Outcome, heard.Outcome);
            Assert.Equal(quiet.State, heard.State);
            Assert.Equal(quiet.Log, heard.Log);
            Assert.True(quiet.Rolls.SequenceEqual(heard.Rolls), $"seed {seed}: {quiet.Rolls.Count} rolls without a listener, {heard.Rolls.Count} with one");
            Assert.True(quiet.Rolls.Count > 0);
        }
    }
}
