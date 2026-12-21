using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// 0.8.4.4: mana in a fight (mechanics.md section 24). A spell costs its rank in mana, a fizzle too. Worked by hand; <see cref="ScriptedRandom"/> throws when a roll
/// too many is asked for, and <c>Remaining</c> shows one too few.
/// </summary>
public class ManaTests
{
    private static Spell Card(int pips, string school = "fire", double accuracy = 1.0, params SpellEffect[] effects) =>
        new("card", "Card", school, pips, accuracy, TargetMode.SingleEnemy, effects.Length == 0 ? [new DamageEffect(10)] : effects);

    private static readonly Spell All = Card(1) with { IsX = true };

    /// <summary>A wizard that has this much mana left of 100. null = it needs none.</summary>
    private static Combatant Me(int? mana, int pips = 0, int power = 0, CardPiles? cards = null, string name = "me", int health = 1000)
    {
        var me = new Combatant(name, "fire", health, pips, power, cards: cards);
        if (mana is not int left) return me;
        me.GiveMana(100);
        me.StartManaAt(left);
        return me;
    }

    private static Combatant Foe(int health = 1000) => new("foe", "ice", health);

    private static CastResult Cast(Combatant me, Spell spell, params double[] rolls)
    {
        var dice = new ScriptedRandom(rolls);
        var foe = Foe();
        var result = new TurnResolver(dice).CastAt(new DuelState([me], [foe]), me, spell, [foe]);
        Assert.Equal(0, dice.Remaining);
        return result;
    }

    // ---- what there is ----

    [Fact]
    public void Mana_starts_full_and_stays_between_nothing_and_the_most()
    {
        var me = new Combatant("me", "fire", 1000);
        Assert.Equal((null, 0), (me.Mana, me.MaxMana));
        me.StartManaAt(5);                                  // whoever needs none gets none
        Assert.Null(me.Mana);
        me.GiveMana(120);
        Assert.Equal((120, 120), (me.Mana, me.MaxMana));
        me.StartManaAt(500);
        Assert.Equal(120, me.Mana);
        me.StartManaAt(-3);
        Assert.Equal((0, 120), (me.Mana, me.MaxMana));
    }

    [Fact]
    public void Gear_adds_to_the_mana_of_a_wizard_and_gives_none_to_whoever_needs_none()
    {
        Gear hat = new("hat", "hat") { MaxMana = 40 }, ring = new("ring", "ring") { MaxMana = 5 };
        var build = new CharacterBuild("w", "fire") { BaseMaxHealth = 500, BaseMana = 120, Gear = [hat, ring] };
        Assert.Equal((165, 165), (build.Build().Mana, build.Build().MaxMana));
        Assert.Equal((120, 120), ((build with { Gear = [] }).Build().Mana, (build with { Gear = [] }).Build().MaxMana));
        var creature = (build with { BaseMana = null }).Build();
        Assert.Equal((null, 0), (creature.Mana, creature.MaxMana));
    }

    // ---- what a spell costs ----

    [Fact]
    public void A_spell_costs_its_rank()
    {
        Assert.Equal(5, Spell.ManaCost(Card(5)));
        Assert.Equal(0, Spell.ManaCost(Card(0)));
        Assert.Equal(3, Spell.ManaCost(Card(1) with { SchoolPips = ["ice"] }));         // a school pip is two, as in the rank
        Assert.Equal(2, Spell.ManaCost(Card(2) with { ShadowPips = 2 }));               // shadow pips cost none
    }

    [Fact]
    public void Five_mana_pays_for_a_card_of_rank_five_and_four_does_not()
    {
        var me = Me(5, pips: 5);
        Assert.True(me.CanPay(Card(5)));
        Assert.Equal(CastOutcome.Resolved, Cast(me, Card(5), 0.0).Outcome);
        Assert.Equal((0, 0), (me.Mana, me.Pips.Count));

        me = Me(4, pips: 5);
        Assert.False(me.CanPay(Card(5)));
        var refused = Cast(me, Card(5));                    // no roll
        Assert.Equal(CastOutcome.Rejected, refused.Outcome);
        Assert.Contains("5 mana", refused.Log, StringComparison.Ordinal);
        Assert.Equal((4, 5), (me.Mana, me.Pips.Count));

        // Pips missing: that is what is said, mana or not.
        Assert.DoesNotContain("mana", Cast(Me(0, pips: 4), Card(5)).Log, StringComparison.Ordinal);
        Assert.False(Me(100, pips: 4).CanPay(Card(5)));
    }

    [Fact]
    public void Power_pips_pay_double_but_the_mana_is_the_cost_of_the_card()
    {
        var me = Me(10, power: 3);
        Cast(me, Card(5), 0.0);
        Assert.Equal((5, 0), (me.Mana, me.Pips.Count));
    }

    [Fact]
    public void A_fizzle_costs_the_mana_and_keeps_the_pips()
    {
        var me = Me(7, pips: 5);
        Assert.Equal(CastOutcome.Fizzled, Cast(me, Card(5, accuracy: 0.5), 0.9).Outcome);
        Assert.Equal((2, 5), (me.Mana, me.Pips.Count));
    }

    [Fact]
    public void A_card_without_pips_is_free()
    {
        var me = Me(0, pips: 3);
        Assert.Equal(CastOutcome.Resolved, Cast(me, Card(0), 0.0).Outcome);
        Assert.Equal((0, 3), (me.Mana, me.Pips.Count));
    }

    [Fact]
    public void An_X_card_costs_the_pips_it_takes_and_there_is_no_smaller_one()
    {
        var me = Me(9, pips: 1, power: 2);                  // worth five
        Assert.Equal(5, Cast(me, All, 0.0).Spell.PipCost);
        Assert.Equal((4, 0), (me.Mana, me.Pips.Count));

        me = Me(4, pips: 1, power: 2);
        Assert.False(me.CanPay(All));
        Assert.Equal(CastOutcome.Rejected, Cast(me, All).Outcome);
        Assert.Equal((4, 3), (me.Mana, me.Pips.Count));

        me = Me(9, pips: 1, power: 2);                      // a fizzle costs the same
        Cast(me, All with { Accuracy = 0.5 }, 0.9);
        Assert.Equal((4, 3), (me.Mana, me.Pips.Count));

        me = Me(3, pips: 1, power: 2);                      // a card with a most takes no more than that
        Assert.Equal(CastOutcome.Resolved, Cast(me, All with { MostPips = 3 }, 0.0).Outcome);
        Assert.Equal(0, me.Mana);
    }

    [Fact]
    public void A_pip_that_comes_back_brings_no_mana()
    {
        var me = new Combatant("me", "fire", 1000, 0, 3) { PipConversion = 600 };
        me.GiveMana(20);
        Assert.True(Cast(me, Card(5), 0.0, 0.1).PipReturned);
        Assert.Equal((15, 1), (me.Mana, me.Pips.Count));
    }

    [Fact]
    public void Whoever_needs_no_mana_casts_freely()
    {
        var me = Me(null, pips: 7);
        Assert.True(me.CanPay(Card(7)));
        Cast(me, Card(7), 0.0);
        Assert.Null(me.Mana);
    }

    // ---- stopped and late spells ----

    [Fact]
    public void A_countered_spell_has_paid()
    {
        var (me, foe) = (Me(10, pips: 3), Foe());
        new TurnResolver(new ScriptedRandom(0.0)).CastAt(new DuelState([foe], [me]), foe, Card(0, effects: new CounterEffect("fire")), [me]);
        Assert.Equal(CastOutcome.Countered, Cast(me, Card(3), 0.0).Outcome);
        Assert.Equal((7, 0), (me.Mana, me.Pips.Count));
    }

    [Theory]
    [InlineData(Delay.Before)]
    [InlineData(Delay.After)]
    public void A_delayed_spell_pays_once(Delay delay)
    {
        var later = Card(3) with { Delay = delay };
        var me = Me(10, pips: 3, cards: W3Kit.Piles([later], [W3Kit.Skill("side")]));
        var foe = Foe();
        var left = new List<int?>();
        var events = W3Kit.Go(new DuelState([me], [foe]), new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Play(W3Kit.Cast("card", foe)), [foe] = new W3Kit.Old() },
            2, DuelFormat.PvE, 0, [0.0], e => { if (e is DuelEvent.SpellCast) left.Add(me.Mana); });
        Assert.Equal([CastOutcome.Delayed, CastOutcome.Resolved], events.OfType<DuelEvent.SpellCast>().Select(c => c.Result.Outcome));
        Assert.Equal([7, 7], left);
        Assert.Equal(990, foe.Health);
    }

    // ---- who else is there ----

    [Fact]
    public void A_minion_needs_none_and_a_shape_pays_from_the_mana_of_the_wizard()
    {
        var kind = new MinionKind("k", "K", "fire", 1, [[new MinionStep([W3Kit.Skill("rest")])]]);
        var me = Me(10, pips: 7);
        var duel = new DuelState([me], [Foe()]);
        var call = DuelAction.Cast(new Spell("call", "Call", "fire", 2, 1.0, TargetMode.Self, [new SummonEffect([kind])]), me);
        W3Kit.Go(duel, new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Old(call) }.With(new W3Kit.Old()), 1, DuelFormat.PvE, 0, [0.0]);
        Assert.Equal((null, 0), (me.Minion!.Mana, me.Minion.MaxMana));
        Assert.Equal(8, me.Mana);

        var shape = new ShapeKind("s", "S", "ice", 500, [Card(1)]);
        new TurnResolver(new ScriptedRandom(0.0)).CastAt(duel, me, new Spell("turn", "Turn", "fire", 1, 1.0, TargetMode.Self, [new ShapeEffect(shape, 3)]), [me]);
        Assert.NotNull(me.Shape);
        Assert.Equal((7, 100), (me.Mana, me.MaxMana));
        Cast(me, Card(4, "ice"), 0.0);
        Assert.Equal(3, me.Mana);
        Assert.Equal(CastOutcome.Rejected, Cast(me, Card(4, "ice")).Outcome);
    }

    // ---- the computers ----

    private static IDuelController Computer(string kind) => kind switch
    {
        "greedy" => new GreedyAiController([]), "duelist" => new DuelistAiController([]), _ => new HardAiController([]),
    };

    private static Spell Hit(string id, int pips, double accuracy = 1.0) => new(id, id, "fire", pips, accuracy, TargetMode.SingleEnemy, [new DamageEffect(60 * pips)]);

    private static readonly Spell[] Kit =
    [
        Hit("one", 1), Hit("three", 3), Hit("five", 5, 0.75), Hit("all", 1) with { IsX = true },
        new("blade", "blade", "fire", 1, 1.0, TargetMode.SelfOrAlly, [new BladeEffect(0.4)]),
        new("shield", "shield", "fire", 1, 1.0, TargetMode.SelfOrAlly, [new ShieldEffect(0.5)]),
        new("heal", "heal", "life", 2, 0.9, TargetMode.SelfOrAlly, [new HealEffect(200)]),
    ];

    [Theory]
    [InlineData("greedy", 1000)]
    [InlineData("duelist", 1000)]
    [InlineData("hard", 1000)]
    [InlineData("greedy", 100)]             // in danger: a heal or a shield would be the thing
    [InlineData("duelist", 100)]
    [InlineData("hard", 100)]
    public void A_computer_without_mana_ends_its_turn(string kind, int health)
    {
        DuelAction Chosen(int? mana)
        {
            var me = Me(mana, pips: 7, cards: W3Kit.Piles(Kit, [W3Kit.Skill("side", 2)]));
            me.StartAt(health);
            var foe = Foe(50);                                  // any hit would do
            DuelAction? chosen = null;
            var events = W3Kit.Go(new DuelState([me], [foe]), new Dictionary<Combatant, IDuelController> { [me] = new Spy(Computer(kind), a => chosen = a), [foe] = new W3Kit.Old() },
                1, DuelFormat.PvE, 0, mana == 0 ? [] : [0.0]);
            Assert.DoesNotContain(events, e => e is DuelEvent.SpellCast { Result.Outcome: CastOutcome.Rejected });
            return chosen!;
        }
        Assert.Null(Chosen(0).Spell);
        Assert.NotNull(Chosen(null).Spell);                     // control: with the same hand it casts
        Assert.Equal(Chosen(null).Spell!.Id, Chosen(100).Spell!.Id);
    }

    private sealed class Spy(IDuelController inner, Action<DuelAction> told) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => SelectAction(duel, actor, null);
        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
        {
            var action = inner.SelectAction(duel, actor, cards);
            told(action);
            return action;
        }
    }

    [Theory]
    [InlineData("greedy")]
    [InlineData("duelist")]
    [InlineData("hard")]
    public void A_duel_where_both_run_dry_ends(string kind)
    {
        Combatant Side(string name) => Me(12, pips: 1, cards: W3Kit.Piles([.. Kit, .. Kit, .. Kit], [W3Kit.Skill("side", 2)]), name: name, health: 100000);
        Combatant a = Side("a"), b = Side("b");
        var events = new List<DuelEvent>();
        var end = new DuelEngine(new SeededRandom(5)).Run(new DuelState([a], [b]), new Dictionary<Combatant, IDuelController> { [a] = Computer(kind), [b] = Computer(kind) }, 40, DuelFormat.PvE, 0, events.Add);
        Assert.Equal(40, end.Rounds);
        Assert.All(new[] { a, b }, w => Assert.InRange(w.Mana!.Value, 0, 4));
        Assert.DoesNotContain(events, e => e is DuelEvent.SpellCast { Result.Outcome: CastOutcome.Rejected });
        Assert.All(events.TakeLast(6), e => Assert.IsNotType<DuelEvent.SpellCast>(e));
    }

    [Theory]
    [InlineData("duelist")]
    [InlineData("hard")]
    public void The_planner_does_not_count_on_a_second_cast_it_cannot_pay(string kind)
    {
        // The blade and then the hit defeat the foe: 400 x 1.4. With mana for one of them the blade would leave it without the hit.
        Spell blade = new("blade", "blade", "fire", 1, 1.0, TargetMode.SelfOrAlly, [new BladeEffect(0.4)]);
        Spell hit = new("hit", "hit", "fire", 4, 1.0, TargetMode.SingleEnemy, [new DamageEffect(400)]);
        string Chosen(int? mana)
        {
            var me = Me(mana, pips: 3, cards: W3Kit.Piles([blade, hit], [W3Kit.Skill("side", 2)]));
            var foe = Foe(550);
            DuelAction? chosen = null;
            var events = W3Kit.Go(new DuelState([me], [foe]), new Dictionary<Combatant, IDuelController> { [me] = new Spy(Computer(kind), a => chosen ??= a), [foe] = new W3Kit.Old() },
                1, DuelFormat.PvE, 0, [0.0]);
            Assert.NotEmpty(events);
            return chosen!.Spell?.Id ?? "pass";
        }
        Assert.Equal("blade", Chosen(null));
        Assert.Equal("blade", Chosen(5));
        Assert.Equal("hit", Chosen(4));
    }

    /// <summary>What a Medium wizard does round by round with two attacks, a sure one and one that may fizzle, against somebody who does nothing.</summary>
    private static string Rounds(int? mana, int pips, int foeHealth, int rounds, params Spell[] hand)
    {
        var me = Me(mana, pips: pips, cards: W3Kit.Piles(hand, [W3Kit.Skill("side", 2)]), health: 600);
        var foe = Foe(foeHealth);
        var did = new List<string>();
        new DuelEngine(new SeededRandom(1)).Run(new DuelState([me], [foe]), new Dictionary<Combatant, IDuelController>
            { [me] = new Spy(new DuelistAiController([]), a => did.Add(a.Spell?.Id ?? "pass")), [foe] = new W3Kit.Old() }, rounds, DuelFormat.PvE, 0);
        return string.Join(" ", did);
    }

    private static Spell Attack(string id, int pips, int damage, double accuracy) => new(id, id, "fire", pips, accuracy, TargetMode.SingleEnemy, [new DamageEffect(damage)]);

    [Fact]
    public void The_planner_knows_that_a_fizzle_costs_mana()
    {
        // Both hits together defeat the foe. Mana 8 is for each of them once. If it took a fizzle for free it would begin with the sure one, as with plenty.
        Spell[] hand = [Attack("risky", 4, 500, 0.7), Attack("sure", 3, 250, 1.0)];
        Assert.Equal("risky", Rounds(8, 6, 700, 1, hand));
        Assert.Equal("sure", Rounds(100, 6, 700, 1, hand));
        Assert.Equal("sure", Rounds(null, 6, 700, 1, hand));
    }

    [Fact]
    public void Nobody_sits_on_the_last_spell_because_it_may_fizzle() =>
        Assert.Contains("risky", Rounds(3, 3, 350, 12, Attack("risky", 3, 300, 0.3), Attack("sure", 2, 150, 1.0)), StringComparison.Ordinal);

    // ---- the control of all ----

    [Theory]
    [InlineData("greedy")]
    [InlineData("duelist")]
    [InlineData("hard")]
    public void With_plenty_of_mana_every_roll_and_the_end_are_as_without(string kind)
    {
        (List<double> Rolls, string End) Fight(int? mana)
        {
            Combatant Side(string name) => Me(mana, pips: 1, power: 1, cards: W3Kit.Piles([.. Kit, .. Kit, .. Kit], [W3Kit.Skill("side", 2)]), name: name);
            Combatant a = Side("a"), b = Side("b");
            var dice = new W3Kit.Recording(new SeededRandom(11));
            var end = new DuelEngine(dice).Run(new DuelState([a], [b]), new Dictionary<Combatant, IDuelController> { [a] = Computer(kind), [b] = Computer(kind) }, 60, DuelFormat.PvE);
            return (dice.Rolls, $"{end.Rounds} {a.Health} {b.Health} {a.Pips.Count} {b.Pips.Count}");
        }
        var (without, with) = (Fight(null), Fight(100));
        Assert.NotEmpty(without.Rolls);
        Assert.Equal(without.Rolls, with.Rolls);
        Assert.Equal(without.End, with.End);
        Assert.NotEqual(without.End, Fight(5).End);             // control: too little does change it
    }
}
