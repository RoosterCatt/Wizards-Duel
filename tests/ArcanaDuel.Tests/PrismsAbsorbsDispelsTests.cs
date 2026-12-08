using ArcanaDuel.Core;
using Kind = ArcanaDuel.Core.CombatantEffectKind;

namespace ArcanaDuel.Tests;

/// <summary>Prisms, absorbs, school dispels, bombs, detonation, stealing, pushing and cleansing, pips given and taken, X cards,
/// spells that hurt their caster and spells that leave something to chance. Every number is worked out by hand.</summary>
public class PrismsAbsorbsDispelsTests
{
    private static readonly Dictionary<string, double> HalfFire = new() { ["fire"] = 0.5 };

    private static Spell Hit(int amount, string school = "fire") => new("hit", "hit", school, 0, 1.0, new DamageEffect(amount));
    private static Spell At(params SpellEffect[] effects) => new("at", "at", "fire", 0, 1.0, TargetMode.SingleEnemy, effects);
    private static Spell At(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SingleEnemy, effects);
    private static Spell Own(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SelfOrAlly, effects);

    private static Combatant Fire(int pips = 0, int power = 0, double pierce = 0) => new("caster", "fire", 1000, pips, power, pierce: pierce);
    private static Combatant Foe(IReadOnlyDictionary<string, double>? resist = null, int pips = 0, int power = 0) =>
        new("foe", "life", 2000, pips, power, resist: resist);

    private static CastResult Cast(DuelState duel, Combatant caster, Spell spell, Combatant target, params double[] rolls)
    {
        var rng = new ScriptedRandom(rolls.Length == 0 ? [0.0] : rolls);
        var result = new TurnResolver(rng).CastAt(duel, caster, spell, [target]);
        Assert.Equal(0, rng.Remaining);
        return result;
    }

    private static int Dealt(DuelState duel, Combatant caster, Spell spell, Combatant target, params double[] rolls) =>
        Cast(duel, caster, spell, target, rolls).Targets[0].DamageDealt;

    private static Kind[] Kinds(Combatant c) => c.Effects.Select(e => e.Kind).ToArray();

    // ---- prisms ----

    [Fact]
    public void A_prism_turns_the_hit_past_the_resist_against_its_own_school()
    {
        var (me, foe) = (Fire(), Foe(HalfFire));
        var duel = new DuelState([me], [foe]);
        Assert.Equal(50, Dealt(duel, me, Hit(100), foe));              // the control: half is resisted
        Cast(duel, me, At(new PrismEffect("fire", "ice")), foe);
        Assert.Equal(80, Dealt(duel, me, Hit(80, "storm"), foe));      // another school leaves it alone
        Assert.Equal(100, Dealt(duel, me, Hit(100), foe));
        Assert.Empty(foe.Effects);
        Assert.Equal(50, Dealt(duel, me, Hit(100), foe));              // one hit only
    }

    [Theory]
    // Wards are met newest first. Prism last: the old ice trap +30% counts, the old fire trap +25% does not.
    [InlineData(true, 130, "fire")]
    // Prism first, traps on top: the fire trap is met before the prism, the ice trap waits.
    [InlineData(false, 125, "ice")]
    public void Traps_laid_before_a_prism_must_be_of_the_new_school_and_traps_laid_after_it_of_the_old_one(bool prismLast, int expected, string left)
    {
        var (me, foe) = (Fire(), Foe(HalfFire));
        var duel = new DuelState([me], [foe]);
        if (!prismLast) Cast(duel, me, At("prism", new PrismEffect("fire", "ice")), foe);
        Cast(duel, me, At("a", new TrapEffect(0.25, ["fire"])), foe);
        Cast(duel, me, At("b", new TrapEffect(0.30, ["ice"])), foe);
        if (prismLast) Cast(duel, me, At("prism", new PrismEffect("fire", "ice")), foe);
        Assert.Equal(expected, Dealt(duel, me, Hit(100), foe));
        Assert.Equal([left], Assert.Single(foe.Effects).Schools);
    }

    [Fact]
    public void Two_equal_prisms_do_not_stack_on_one_hit_and_a_prism_back_turns_it_back()
    {
        var (me, foe) = (Fire(), Foe(HalfFire));
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, At("p", new PrismEffect("fire", "ice")), foe);
        Cast(duel, me, At("p", new PrismEffect("fire", "ice")), foe);
        Assert.Equal(100, Dealt(duel, me, Hit(100), foe));
        Assert.Equal(Kind.Prism, Assert.Single(foe.Effects).Kind);

        Cast(duel, me, At("back", new PrismEffect("ice", "fire")), foe);       // newer, so an ice hit meets it first: fire, then ice again
        Assert.Equal(100, Dealt(duel, me, Hit(100, "ice"), foe));
        Assert.Empty(foe.Effects);
    }

    [Fact]
    public void A_prism_charm_turns_the_hit_for_the_blades_laid_after_it_and_for_the_wards_of_the_target()
    {
        // Oldest first: fire blade +10% (fire), prism to ice, ice blade +20%, and a second fire blade +50% that no longer fits.
        // 100 x 1.1 x 1.2 = 132, then the ice shield of half = 66; the fire shield is not met.
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, Own("f1", new BladeEffect(0.1, ["fire"])), me);
        Cast(duel, me, Own("p", new PrismEffect("fire", "ice", IsCharm: true)), me);
        Cast(duel, me, Own("i", new BladeEffect(0.2, ["ice"])), me);
        Cast(duel, me, Own("f2", new BladeEffect(0.5, ["fire"])), me);
        Cast(duel, foe, Own("s1", new ShieldEffect(0.5, ["ice"])), foe);
        Cast(duel, foe, Own("s2", new ShieldEffect(0.7, ["fire"])), foe);

        var seen = me.CharmsFor("fire");
        Assert.Equal([0.1, 0.0, 0.2], seen.Select(e => e.Percent));
        Assert.Equal("ice", Combatant.SchoolAfter("fire", seen));
        Assert.Equal(66, Dealt(duel, me, Hit(100), foe));
        Assert.Equal(0.5, Assert.Single(me.Effects).Percent);
        Assert.Equal(-0.7, Assert.Single(foe.Effects).Percent);
    }

    [Fact]
    public void Damage_over_time_meets_a_prism_with_its_first_tick_only()
    {
        // 300 over 3: the prism was laid later. 100 as ice, then 50 and 50 as fire against half resist.
        var (me, foe) = (Fire(), Foe(HalfFire));
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, At(DotEffect.Over(300, 3)), foe);
        Cast(duel, me, At("p", new PrismEffect("fire", "ice")), foe);
        Assert.Equal([100, 50, 50], Ticks(duel, foe, me, 3));
    }

    /// <summary>What ticks on the foe in the next rounds, with nobody casting.</summary>
    private static int[] Ticks(DuelState duel, Combatant foe, Combatant me, int rounds)
    {
        var ticks = new List<int>();
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Old(), [foe] = new W3Kit.Old() },
            rounds, DuelFormat.PvE, 0, e => { if (e is DuelEvent.OverTimeTicked t && t.Combatant == foe) ticks.Add(t.Amount); });
        return ticks.ToArray();
    }

    // ---- absorbs ----

    [Fact]
    public void An_absorb_takes_its_amount_keeps_what_is_left_and_pierce_does_not_weaken_it()
    {
        var (me, foe) = (Fire(pierce: 0.5), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, Own("wall", new AbsorbEffect(400)), foe);
        Assert.Equal(0, Dealt(duel, me, Hit(150), foe));
        Assert.Equal((Kind.Absorb, 250), (foe.Effects[0].Kind, foe.Effects[0].Amount));
        Assert.Equal(50, Dealt(duel, me, Hit(300), foe));
        Assert.Empty(foe.Effects);
    }

    [Theory]
    // Shield newer than the absorb: 300 halved is 150, all absorbed, 50 left.
    [InlineData(true, 0, 50)]
    // Absorb newer: 300 - 200 = 100, halved is 50, nothing left.
    [InlineData(false, 50, 0)]
    public void An_absorb_takes_its_turn_among_the_wards(bool shieldNewer, int expected, int left)
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        if (!shieldNewer) Cast(duel, foe, Own("half", new ShieldEffect(0.5)), foe);
        Cast(duel, foe, Own("wall", new AbsorbEffect(200)), foe);
        if (shieldNewer) Cast(duel, foe, Own("half", new ShieldEffect(0.5)), foe);
        Assert.Equal(expected, Dealt(duel, me, Hit(300), foe));
        Assert.Equal(left, foe.Effects.Sum(e => e.Amount));
    }

    [Fact]
    public void Two_equal_absorbs_meet_one_hit_each_and_a_drain_goes_past_them()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, Own("wall", new AbsorbEffect(100)), foe);
        Cast(duel, foe, Own("wall", new AbsorbEffect(100)), foe);
        Assert.Equal(150, Dealt(duel, me, Hit(250), foe));            // only one of them
        Assert.Equal(60, Dealt(duel, me, At(new DamageEffect(60) { DrainPercent = 0.5 }), foe));
        Assert.Single(foe.Effects);
    }

    // ---- dispels of a school ----

    [Fact]
    public void A_school_dispel_stops_the_next_spell_of_that_school_and_its_pips_are_gone()
    {
        var (me, foe) = (Fire(pips: 5), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, new Spell("stop", "stop", "life", 0, 1.0, TargetMode.SingleEnemy, [new CounterEffect("fire")]), me);

        var ice = new Spell("ice", "ice", "ice", 0, 1.0, new DamageEffect(10));
        Assert.Equal(CastOutcome.Resolved, Cast(duel, me, ice, foe).Outcome);                 // the control: another school
        var big = new Spell("big", "big", "fire", 3, 0.5, new DamageEffect(500));
        Assert.Equal(CastOutcome.Fizzled, Cast(duel, me, big, foe, 0.9).Outcome);             // an ordinary fizzle keeps it, and the pips
        Assert.Equal((5, Kind.Counter), (me.Pips.Count, Assert.Single(me.Effects).Kind));
        Assert.Equal(CastOutcome.Countered, Cast(duel, me, big, foe, 0.1).Outcome);
        Assert.Equal((2, 1990), (me.Pips.Count, foe.Health));
        Assert.Empty(me.Effects);
    }

    [Fact]
    public void In_PvP_a_dispel_leaves_a_cover_that_takes_the_next_cast_of_dispels()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Old(), [foe] = new W3Kit.Old() },
            1, DuelFormat.PvPAlternating, 0);       // a round in which nobody does anything makes it a PvP duel
        var stop = new Spell("stop", "stop", "life", 0, 1.0, TargetMode.SingleEnemy, [new CounterEffect("fire"), new CounterEffect("ice")]);
        Cast(duel, foe, stop, me);
        Assert.Equal([Kind.Counter, Kind.Counter, Kind.CounterCover], Kinds(me).Order());
        Cast(duel, foe, stop, me);
        Assert.Equal([Kind.Counter, Kind.Counter], Kinds(me).Order());                        // the second cast only took the cover
        Cast(duel, foe, stop, me);
        Assert.Equal(5, me.Effects.Count);

        var (pveMe, pveFoe) = (Fire(), Foe());                                                // the control: no cover outside PvP
        Cast(new DuelState([pveMe], [pveFoe]), pveFoe, stop, pveMe);
        Assert.Equal([Kind.Counter, Kind.Counter], Kinds(pveMe));
    }

    // ---- bombs, detonation, shorter damage over time ----

    [Fact]
    public void A_bomb_deals_everything_in_its_last_round()
    {
        // 300 after 3 rounds, with a +20% blade from the cast: 360 at once, against a shield of half that was there all the time: 180.
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, Own("b", new BladeEffect(0.2)), me);
        Cast(duel, me, At(DotEffect.After(300, 3)), foe);
        Cast(duel, foe, Own("half", new ShieldEffect(0.5)), foe);
        Assert.Equal((360, 3, true), foe.Effects.Where(e => e.Kind == Kind.DamageOverTime).Select(e => (e.Amount, e.Remaining, e.AtEnd)).Single());
        Assert.Empty(Ticks(duel, foe, me, 2));
        Assert.Equal([180], Ticks(duel, foe, me, 1));
        Assert.Empty(foe.Effects);
    }

    [Fact]
    public void Detonate_deals_what_is_left_of_the_newest_damage_over_time_as_one_hit()
    {
        // 300 over 3 with one tick gone leaves 200; 60 over 3 stays. A trap +25% counts for the one hit: 250.
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, At("old", DotEffect.Over(60, 3)), foe);
        Cast(duel, me, At("new", DotEffect.Over(300, 3)), foe);
        Assert.Equal([20, 100], Ticks(duel, foe, me, 1));
        Cast(duel, me, At("trap", new TrapEffect(0.25)), foe);
        var result = Cast(duel, me, At("bang", new DetonateEffect()), foe).Targets[0];
        Assert.Equal((250, 1), (result.DamageDealt, result.Strikes.Count));
        Assert.Equal(20, Assert.Single(foe.Effects).Amount);
        Assert.Equal(0, Dealt(duel, me, At("bang", new DetonateEffect(0)), foe));
    }

    [Fact]
    public void A_shorter_round_goes_for_every_ticking_damage_and_not_for_a_bomb()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, At(DotEffect.Over(300, 3)), foe);
        Cast(duel, me, At(DotEffect.After(300, 3)), foe);
        Cast(duel, foe, Own("cool", new ShortenEffect(2)), foe);
        Assert.Equal([1, 3], foe.Effects.Select(e => e.Remaining).Order());
    }

    // ---- handing things on ----

    [Fact]
    public void Steal_takes_the_newest_helpful_one_and_it_works_for_the_thief()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, Own("b1", new BladeEffect(0.3)), foe);
        Cast(duel, foe, Own("b2", new BladeEffect(0.4, ["fire"])), foe);
        Cast(duel, me, At("weak", new WeaknessEffect(0.25)), foe);                            // newer, but not helpful
        Cast(duel, me, At(new StealEffect(Hanging.Charm)), foe);
        Assert.Equal([-0.25, 0.3], foe.Effects.Select(e => e.Percent).Order());
        Assert.Equal(140, Dealt(duel, me, Hit(100), foe));

        Cast(duel, foe, Own("s", new ShieldEffect(0.5)), foe);
        Cast(duel, foe, Own("wall", new AbsorbEffect(80)), foe);
        Cast(duel, me, At(new StealEffect(Hanging.Ward, 2)), foe);
        Assert.Equal([Kind.Shield, Kind.Absorb], Kinds(me).Order());
        Cast(duel, me, At(new StealEffect(Hanging.Ward, 2)), foe);                            // nothing left to take
        Assert.Equal(2, me.Effects.Count);
    }

    [Fact]
    public void Steal_takes_a_heal_over_time_and_pips_arrive_plain()
    {
        var (me, foe) = (Fire(pips: 1), Foe(pips: 1, power: 2));
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, Own("hot", HotEffect.Over(300, 3)), foe);
        Cast(duel, me, At(new StealEffect(Hanging.OverTime)), foe);
        Assert.Equal((Kind.HealOverTime, 100), (me.Effects[0].Kind, me.Effects[0].Amount));
        Assert.Empty(foe.Effects);
        Cast(duel, me, At(new StealEffect(Hanging.Pip, 2)), foe);                             // the plain one first, then a power pip
        Assert.Equal((0, 1), (foe.Pips.PlainPips, foe.Pips.PowerPips));
        Assert.Equal((3, 0), (me.Pips.PlainPips, me.Pips.PowerPips));
    }

    [Fact]
    public void Push_hands_the_casters_newest_harmful_ones_over_and_cleanse_just_removes_them()
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        void Hurt()
        {
            Cast(duel, foe, At("w", new WeaknessEffect(0.25)), me);
            Cast(duel, foe, At("t", new TrapEffect(0.3)), me);
            Cast(duel, foe, At("d", DotEffect.Over(90, 3)), me);
        }
        Hurt();
        Cast(duel, me, Own("b", new BladeEffect(0.2)), me);
        Cast(duel, me, At(new PushEffect(Hanging.Charm), new PushEffect(Hanging.Ward), new PushEffect(Hanging.OverTime)), foe);
        Assert.Equal([Kind.Blade], Kinds(me));
        Assert.Equal([Kind.Weakness, Kind.Trap, Kind.DamageOverTime], Kinds(foe).OrderBy(k => Array.IndexOf([Kind.Weakness, Kind.Trap, Kind.DamageOverTime], k)));

        Hurt();                                                                               // the pushed weakness goes with the foe's own damage over time
        Cast(duel, me, Own("clean", new CleanseEffect(Hanging.Charm), new CleanseEffect(Hanging.Ward), new CleanseEffect(Hanging.OverTime, 3)), me);
        Assert.Equal([Kind.Blade], Kinds(me));
        Assert.Equal([Kind.Trap, Kind.DamageOverTime], Kinds(foe).Order());                                                   // the control: nobody else is cleaned
    }

    [Fact]
    public void Pips_are_given_up_to_seven_and_destroyed_plain_ones_first()
    {
        var (me, foe) = (Fire(pips: 5), Foe(pips: 1, power: 2));
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, Own("give", new PipsEffect(3)), me);
        Assert.Equal(7, me.Pips.Count);
        Cast(duel, me, At(new PipsEffect(-2)), foe);
        Assert.Equal((0, 1), (foe.Pips.PlainPips, foe.Pips.PowerPips));
        Cast(duel, me, At(new PipsEffect(-2)), foe);
        Assert.Equal(0, foe.Pips.Count);
    }

    // ---- X cards ----

    [Theory]
    [InlineData("fire", 2, 2, 600)]      // two power pips count double for the own school: 6 x 100
    [InlineData("ice", 2, 2, 400)]       // and single for another: 4 x 100
    [InlineData("fire", 0, 7, 1400)]     // 14 is the most there can be
    [InlineData("fire", 1, 0, 100)]
    public void An_X_card_takes_every_pip_and_hits_once_as_hard_for_each(string school, int plain, int power, int expected)
    {
        var (me, foe) = (Fire(plain, power), Foe());
        var x = new Spell("x", "x", school, 1, 1.0, new DamageEffect(100)) { IsX = true };
        var result = Cast(new DuelState([me], [foe]), me, x, foe);
        Assert.Equal((expected, 0), (result.TotalDamage, me.Pips.Count));
        Assert.Single(result.Targets[0].Strikes);
        Assert.Equal(x.Id, result.Spell.Id);
    }

    [Fact]
    public void An_X_card_needs_a_pip_and_a_fizzle_keeps_them_all()
    {
        var foe = Foe();
        var x = new Spell("x", "x", "fire", 1, 0.8, new DamageEffect(100)) { IsX = true };
        var poor = Fire();
        Assert.Equal(CastOutcome.Rejected, new TurnResolver(new ScriptedRandom()).CastAt(new DuelState([poor], [foe]), poor, x, [foe]).Outcome);
        var rich = Fire(pips: 4);
        Assert.Equal(CastOutcome.Fizzled, Cast(new DuelState([rich], [foe]), rich, x, foe, 0.9).Outcome);
        Assert.Equal(4, rich.Pips.Count);
    }

    [Fact]
    public void An_X_card_can_be_anything_that_is_counted_per_pip()
    {
        var me = Fire(pips: 3);
        var duel = new DuelState([me], [Foe()]);
        var x = new Spell("x", "x", "fire", 1, 1.0, TargetMode.SelfOrAlly, [new BladeEffect(0.1), new AbsorbEffect(50), HotEffect.Over(30, 3)]) { IsX = true };
        Cast(duel, me, x, me);
        Assert.Equal([(Kind.Blade, 0.3, 0), (Kind.Absorb, 0.0, 150), (Kind.HealOverTime, 0.0, 30)],
            me.Effects.OrderBy(e => Array.IndexOf([Kind.Blade, Kind.Absorb, Kind.HealOverTime], e.Kind)).Select(e => (e.Kind, e.Percent, e.Amount)));
    }

    // ---- hurting oneself, and chance ----

    [Fact]
    public void A_spell_that_hurts_its_caster_hits_it_first_with_the_same_blades_and_against_its_own_wards()
    {
        // 200 to oneself and 600 to the foe with a blade of half: 300 halved by the own shield is 150; 900 to the foe.
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, Own("b", new BladeEffect(0.5)), me);
        Cast(duel, me, Own("s", new ShieldEffect(0.5)), me);
        var burn = Hit(600) with { SelfHits = [new DamageEffect(200)] };
        var result = Cast(duel, me, burn, foe);
        Assert.Equal([("caster", 150), ("foe", 900)], result.Targets.Select(t => (t.Target.Name, t.DamageDealt)));
        Assert.Equal((850, 1100), (me.Health, foe.Health));
    }

    [Theory]
    [InlineData(0.0, 100)]       // the first of three: fire, against half
    [InlineData(0.34, 300)]      // the second: storm
    [InlineData(0.99, 250)]      // the third: ice
    public void One_of_three_hits_is_rolled_after_the_accuracy(double roll, int expected)
    {
        var (me, foe) = (Fire(), Foe(HalfFire));
        var spell = new Spell("three", "three", "balance", 0, 1.0, new DamageEffect(200)
        {
            School = "fire", Or = [new DamageEffect(300) { School = "storm" }, new DamageEffect(250) { School = "ice" }],
        });
        Assert.Equal(expected, Dealt(new DuelState([me], [foe]), me, spell, foe, 0.0, roll));
    }

    [Theory]
    [InlineData(0.0, "ice")]
    [InlineData(0.5, "life")]
    [InlineData(0.99, "balance")]
    public void A_random_school_is_any_of_the_seven_but_the_spells_own(double roll, string school)
    {
        var (me, foe) = (Fire(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, At(new PrismEffect("fire", Spell.RandomSchool)), foe, 0.0, roll);
        Assert.Equal(school, Assert.Single(foe.Effects).To);

        Cast(duel, me, At("t", new TrapEffect(0.5, [school])), foe);
        Assert.Equal(150, Dealt(duel, me, At(new DamageEffect(100) { School = Spell.RandomSchool }), foe, 0.0, roll));
    }

    // ---- the computer wizards ----

    private static string? Pick(Combatant me, Combatant foe, params Spell[] spells)
    {
        var action = new DuelistAiController(spells).SelectAction(new DuelState([me], [foe]), me);
        return action.IsPass ? null : action.Spell!.Id;
    }

    [Fact]
    public void The_computer_lays_a_prism_against_its_own_school_and_not_otherwise()
    {
        Spell prism = new("prism", "prism", "fire", 0, 1.0, TargetMode.SingleEnemy, [new PrismEffect("fire", "ice")]),
            big = new("big", "big", "fire", 4, 1.0, new DamageEffect(500));
        Assert.Equal("prism", Pick(Fire(pips: 3), new("foe", "fire", 2000, resist: new Dictionary<string, double> { ["fire"] = 0.8 }), prism, big));
        Assert.NotEqual("prism", Pick(Fire(pips: 4), new("foe", "ice", 2000, resist: new Dictionary<string, double> { ["ice"] = 0.8 }), prism, big));
    }

    [Fact]
    public void The_computer_spends_an_X_card_when_it_kills_and_stops_a_loaded_enemy()
    {
        var x = new Spell("x", "x", "fire", 1, 1.0, new DamageEffect(100)) { IsX = true };
        Assert.Equal("x", Pick(Fire(pips: 6), new("foe", "ice", 600), x, new Spell("small", "small", "fire", 1, 1.0, new DamageEffect(90))));

        var stop = new Spell("stop", "stop", "fire", 1, 1.0, TargetMode.SingleEnemy, [new CounterEffect("ice")]);
        Assert.Equal("stop", Pick(Fire(pips: 1), new("foe", "ice", 2000, startingPips: 7), stop));
        Assert.Null(Pick(Fire(pips: 1), new("foe", "storm", 2000, startingPips: 7), stop));                 // it would stop nothing
    }
}
