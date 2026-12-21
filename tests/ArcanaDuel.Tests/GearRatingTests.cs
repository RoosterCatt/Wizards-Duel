using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// 0.8.4.4: what gear can give beside the older numbers: stun resist, archmastery, shadow rating and pip conversion (mechanics.md sections 15, 20 and 24). Worked by
/// hand; <see cref="ScriptedRandom"/> throws when a roll too many is asked for, and <c>Remaining</c> shows one too few.
/// </summary>
public class GearRatingTests
{
    private static Dictionary<string, double> By(string school, double value) => new() { [school] = value };

    private static Spell Card(int pips, string school = "fire", double accuracy = 1.0, params SpellEffect[] effects) =>
        new("card", "Card", school, pips, accuracy, TargetMode.SingleEnemy, effects.Length == 0 ? [new DamageEffect(10)] : effects);

    private static Combatant Me(int pips = 0, int power = 0, double conversion = 0, Dictionary<string, double>? by = null, CardPiles? cards = null) =>
        new("me", "fire", 1000, pips, power, cards: cards) { PipConversion = conversion, PipConversionBySchool = by ?? [] };

    private static Combatant Foe(double stunResist = 0) => new("foe", "ice", 1000) { StunResist = stunResist };

    // ---- gear to wizard ----

    [Fact]
    public void Gear_adds_up_to_the_wizard_and_on_top_of_its_level()
    {
        Gear hat = new("hat", "hat") { StunResist = 0.25, Archmastery = 12, ShadowRating = 40, PipConversion = 60, PipConversionBySchool = By("fire", 30) };
        Gear ring = new("ring", "ring") { StunResist = 0.9, Archmastery = 3, ShadowRating = 5, PipConversion = 1, PipConversionBySchool = By("ice", 7) };
        var build = new CharacterBuild("w", "fire") { Level = 90, BaseMaxHealth = 500, Archmastery = 80, BaseShadowRating = 45 };
        var one = (build with { Gear = [hat] }).Build();
        Assert.Equal((0.25, 92.0, 85.0, 60.0), (one.StunResist, one.Archmastery, one.ShadowRating, one.PipConversion));
        Assert.Equal((90.0, 60.0, 90.0), (one.PipConversionFor("fire"), one.PipConversionFor("ice"), one.BestPipConversion));
        var two = (build with { Gear = [hat, ring] }).Build();
        Assert.Equal((1.0, 95.0, 90.0, 61.0, 68.0), (two.StunResist, two.Archmastery, two.ShadowRating, two.PipConversion, two.PipConversionFor("ice")));
        // Control: without gear it is the level and nothing else.
        var bare = build.Build();
        Assert.Equal((0.0, 80.0, 45.0, 0.0, 0.0), (bare.StunResist, bare.Archmastery, bare.ShadowRating, bare.PipConversion, bare.BestPipConversion));
    }

    // ---- stun resist ----

    /// <summary>True if the stun takes hold. The first roll is the accuracy.</summary>
    private static bool Stuns(Combatant foe, params double[] rolls)
    {
        var (me, dice) = (Me(), new ScriptedRandom([0.0, .. rolls]));
        var duel = new DuelState([me], [foe]);
        new TurnResolver(dice).CastAt(duel, me, Card(0, effects: new StunEffect()), [foe]);
        Assert.Equal(0, dice.Remaining);
        return foe.Effects.Any(e => e.Kind == CombatantEffectKind.Stun);
    }

    private static void Aura(Combatant foe) =>
        new TurnResolver(new ScriptedRandom(0.0)).CastAt(new DuelState([foe], [Me()]), foe,
            new Spell("aura", "Aura", "ice", 0, 1.0, TargetMode.Self, [new AuraEffect([new Modifier(Stat.StunResist, 0.5)], 4)]), [foe]);

    [Fact]
    public void Stun_resist_of_gear_is_one_roll_together_with_an_aura()
    {
        Assert.False(Stuns(Foe(0.25), 0.2));
        Assert.True(Stuns(Foe(0.25), 0.25));
        Assert.True(Stuns(Foe()));                      // control: without any there is no roll
        var both = Foe(0.25);
        Aura(both);
        Assert.False(Stuns(both, 0.74));
        both = Foe(0.25);
        Aura(both);
        Assert.True(Stuns(both, 0.75));
    }

    // ---- shadow rating ----

    [Theory]
    [InlineData(90, 90, 1.0)]
    [InlineData(167, 90, 1.22)]
    [InlineData(90, 167, 0.78)]
    [InlineData(0, 0, 1.0)]
    public void Shadow_speed_by_the_two_ratings(double own, double other, double speed)
    {
        Combatant me = new("me", "fire", 1) { ShadowRating = own }, foe = new("foe", "ice", 1) { ShadowRating = other };
        var duel = new DuelState([me], [new("weaker", "ice", 1), foe]);
        Assert.Equal(speed, duel.ShadowSpeed(me), 2);       // the best one of the other side counts
        if (own == other) Assert.Equal(1.0, duel.ShadowSpeed(me));
    }

    private static double Gauge(double own, double other)
    {
        var dark = Card(0) with { ShadowPips = 1 };
        Combatant me = new("me", "fire", 1000, cards: W3Kit.Piles([dark], [W3Kit.Skill("side")])) { ShadowRating = own }, foe = new("foe", "ice", 1000) { ShadowRating = other };
        W3Kit.Go(new DuelState([me], [foe]), new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Play(), [foe] = new W3Kit.Old() }, 1, DuelFormat.PvE, 0, [0.37]);
        return me.ShadowGauge;
    }

    [Fact]
    public void The_gauge_fills_by_the_speed_and_equal_ratings_change_no_digit()
    {
        double plain = Gauge(0, 0);                         // 10 + 0.37 x 47 = 27.39
        Assert.Equal(27.39, plain);
        Assert.Equal(plain, Gauge(90, 90));
        Assert.Equal(plain, Gauge(133.7, 133.7));
        Assert.Equal(27.39 * 424 / 347, Gauge(167, 90), 5);
        Assert.Equal(27.39 * 270 / 347, Gauge(90, 167), 5);
    }

    // ---- pip conversion: a pip back ----

    [Theory]
    [InlineData(5, 0, 3, "fire", 1)]        // three power pips are six
    [InlineData(5, 1, 2, "fire", 0)]
    [InlineData(5, 2, 3, "fire", 0)]        // the plain one saves the third power pip
    [InlineData(5, 5, 0, "ice", 0)]
    [InlineData(3, 0, 3, "ice", 0)]         // of another school a power pip is one
    [InlineData(0, 0, 3, "fire", 0)]
    public void What_was_paid_above_the_cost(int cost, int plain, int power, string school, int over)
    {
        var pool = new PipPool(plain, power, "fire");
        Assert.True(pool.TrySpend(Card(cost, school), out int overpaid));
        Assert.Equal(over, overpaid);
    }

    [Fact]
    public void The_school_pips_a_card_asks_for_and_shadow_pips_do_not_count()
    {
        var pool = new PipPool(1, 1, "fire", ["ice"]);
        pool.AddShadow();
        var card = Card(1) with { SchoolPips = ["ice"], ShadowPips = 1 };
        Assert.True(pool.TrySpend(card, out int overpaid));
        Assert.Equal((0, 0, 1, 0), (overpaid, pool.PlainPips, pool.PowerPips, pool.ShadowPips));
        Assert.False(pool.TrySpend(Card(5), out overpaid));
        Assert.Equal(0, overpaid);
    }

    [Theory]
    [InlineData(600, 0.5)]
    [InlineData(200, 0.25)]
    [InlineData(0, 0.0)]
    public void The_chance_of_a_rating(double rating, double chance) => Assert.Equal(chance, PipPool.ConversionChance(rating), 10);

    private static (int Pips, bool Returned) Cast(Combatant me, Spell spell, params double[] rolls)
    {
        var dice = new ScriptedRandom(rolls);
        var foe = Foe();
        var result = new TurnResolver(dice).CastAt(new DuelState([me], [foe]), me, spell, [foe]);
        Assert.Equal(0, dice.Remaining);
        return (me.Pips.PlainPips, result.PipReturned);
    }

    [Fact]
    public void A_pip_comes_back_by_the_rating()
    {
        Assert.Equal((1, true), Cast(Me(power: 3, conversion: 600), Card(5), 0.0, 0.49));
        Assert.Equal((0, false), Cast(Me(power: 3, conversion: 600), Card(5), 0.0, 0.51));
        Assert.Equal((1, true), Cast(Me(power: 3, conversion: 300, by: By("fire", 300)), Card(5), 0.0, 0.49));       // all schools and that of the spell
        // No roll: no rating, the rating of another school, nothing paid too much, a fizzle (nothing is paid).
        Assert.Equal((0, false), Cast(Me(power: 3), Card(5), 0.0));
        Assert.Equal((0, false), Cast(Me(power: 3, by: By("ice", 600)), Card(5), 0.0));
        Assert.Equal((0, false), Cast(Me(power: 2, pips: 1, conversion: 600), Card(5), 0.0));
        Assert.Equal((0, false), Cast(Me(power: 3, conversion: 600), Card(5, accuracy: 0.5), 0.9));
    }

    [Fact]
    public void A_card_that_takes_all_pips_overpays_nothing()
    {
        var all = Card(0) with { IsX = true, MostPips = 5 };
        Assert.Equal((0, false), Cast(Me(power: 3, conversion: 600), all, 0.0));
    }

    [Theory]
    [InlineData("lands")]
    [InlineData("countered")]
    [InlineData("delayed")]
    public void The_pip_is_told_right_after_the_cast_whatever_becomes_of_it(string how)
    {
        var spell = Card(5) with { Delay = how == "delayed" ? Delay.After : Delay.None };
        // Two power pips and the one of the round: three are six, one above the cost.
        var me = new Combatant("me", "fire", 1000, 0, 2, powerPipChance: 1, cards: W3Kit.Piles([spell], [W3Kit.Skill("side")])) { PipConversion = 600 };
        var foe = Foe();
        if (how == "countered")
            new TurnResolver(new ScriptedRandom(0.0)).CastAt(new DuelState([foe], [me]), foe, Card(0, effects: new CounterEffect("fire")), [me]);
        // Accuracy, then the pip. A countered or delayed cast is told with what it came to.
        var events = W3Kit.Run(me, new W3Kit.Play(W3Kit.Cast("card", foe)), foe, new W3Kit.Old(), 1, DuelFormat.PvE, 0.0, 0.1);
        int cast = events.FindIndex(e => e is DuelEvent.SpellCast);
        var told = (DuelEvent.SpellCast)events[cast];
        Assert.Equal((how == "lands" ? CastOutcome.Resolved : how == "delayed" ? CastOutcome.Delayed : CastOutcome.Countered, true), (told.Result.Outcome, told.Result.PipReturned));
        Assert.Equal(me, Assert.IsType<DuelEvent.PipReturned>(events[cast + 1]).Who);
        Assert.Single(events.OfType<DuelEvent.PipReturned>());
        Assert.Equal((1, 0), (me.Pips.PlainPips, me.Pips.PowerPips));
    }

    // ---- pip conversion: a better pip ----

    /// <summary>One round of a wizard that does nothing: what happened to its pips.</summary>
    private static string Round(Combatant me, params double[] rolls)
    {
        var events = W3Kit.Run(me, new W3Kit.Old(), Foe(), new W3Kit.Old(), 1, DuelFormat.PvE, rolls);
        return $"{me.Pips.PlainPips} plain, {me.Pips.PowerPips} power, turned {events.OfType<DuelEvent.PipTurned>().Count(t => t.Combatant == me && t.School is null)}";
    }

    [Fact]
    public void With_seven_pips_a_plain_one_may_become_a_power_pip()
    {
        Assert.Equal("6 plain, 1 power, turned 1", Round(Me(pips: 6, conversion: 600), 0.49));      // the seventh comes with the round
        Assert.Equal("7 plain, 0 power, turned 0", Round(Me(pips: 7, conversion: 600), 0.51));
        Assert.Equal("6 plain, 1 power, turned 1", Round(Me(pips: 7, by: By("storm", 600)), 0.49)); // the best school counts
        // No roll: six pips, no plain one, no rating.
        Assert.Equal("6 plain, 0 power, turned 0", Round(Me(pips: 5, conversion: 600)));
        Assert.Equal("0 plain, 7 power, turned 0", Round(Me(power: 7, conversion: 600)));
        Assert.Equal("7 plain, 0 power, turned 0", Round(Me(pips: 7)));
    }

    [Fact]
    public void It_is_the_last_thing_of_the_next_pip_and_a_seat_with_slow_pips_waits_for_its_round()
    {
        // Archmastery comes first: one power pip of seven becomes a fire pip, then a plain one turns.
        var me = new Combatant("me", "fire", 1000, 6, 1) { PipConversion = 600, Archmastery = 40 };
        var events = W3Kit.Run(me, new W3Kit.Old(), Foe(), new W3Kit.Old(), 1, DuelFormat.PvE, 0.0);
        Assert.Equal(["fire", null], events.OfType<DuelEvent.PipTurned>().Where(t => t.Combatant == me).Select(t => t.School));

        var slow = new Combatant("slow", "fire", 1000, 7) { PipConversion = 600, SlowPips = true };
        int rolls = 0;
        new DuelEngine(new Counted(() => rolls++)).Run(new DuelState([slow], [Foe()]), new Dictionary<Combatant, IDuelController> { [slow] = new W3Kit.Old() }.With(new W3Kit.Old()), 4, DuelFormat.PvE, 0);
        int slowly = rolls;
        rolls = 0;
        var fast = new Combatant("fast", "fire", 1000, 7) { PipConversion = 600 };
        new DuelEngine(new Counted(() => rolls++)).Run(new DuelState([fast], [Foe()]), new Dictionary<Combatant, IDuelController> { [fast] = new W3Kit.Old() }.With(new W3Kit.Old()), 4, DuelFormat.PvE, 0);
        Assert.Equal((2, 4), (slowly, rolls));
    }

    /// <summary>Never lucky, and counts.</summary>
    private sealed class Counted(Action asked) : IRandom { public double NextDouble() { asked(); return 0.999; } }

    // ---- the control of all ----

    [Fact]
    public void A_duel_where_nobody_has_any_of_it_rolls_exactly_as_before()
    {
        // The same duel with everything at 0, and with ratings that can never matter (no stun, the same shadow rating on both sides): the same rolls, one for one.
        (List<double> Rolls, string End) Fight(double shadow)
        {
            Spell One(string id, int pips) => new(id, id, "fire", pips, 0.8, TargetMode.SingleEnemy, [new DamageEffect(60 * pips)]);
            var deck = new[] { One("big", 5), One("small", 2), W3Kit.Daze, One("dark", 2) with { ShadowPips = 1 } };
            Combatant Side(string name) => new(name, "fire", 400, 1, 1, powerPipChance: 0.4, cards: W3Kit.Piles([.. deck, .. deck, .. deck], [W3Kit.Skill("side")])) { ShadowRating = shadow };
            Combatant a = Side("a"), b = Side("b");
            var dice = new W3Kit.Recording(new SeededRandom(11));
            new DuelEngine(dice).Run(new DuelState([a], [b]), new Dictionary<Combatant, IDuelController> { [a] = new GreedyAiController(deck), [b] = new GreedyAiController(deck) }, 30, DuelFormat.PvE);
            return (dice.Rolls, $"{a.Health} {b.Health} {a.ShadowGauge} {b.ShadowGauge} {a.Pips.Count} {b.Pips.Count}");
        }
        var (plain, same) = (Fight(0), Fight(90));
        Assert.Equal(plain.Rolls, same.Rolls);
        Assert.Equal(plain.End, same.End);
        Assert.Equal((35, "0 160 37.035105 28.876836 2 0"), (plain.Rolls.Count, plain.End));         // counted with the engine of before these numbers
    }
}
