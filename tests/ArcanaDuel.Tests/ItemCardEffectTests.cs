using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// 0.8.4.4, task 3.1: the seven small things the item cards need (docs/w101-reference/mechanics.md section 24). Every number is worked out by hand, and each rule has a
/// control beside it. The cards here are made up for the tests.
/// </summary>
public class ItemCardEffectTests
{
    private static Spell Own(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SelfOrAlly, effects);
    private static Spell At(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SingleEnemy, effects);
    private static Combatant Wizard(string name, string school = "fire", int pips = 0) => new(name, school, 1000, pips);

    private static CastResult Cast(DuelState duel, Combatant caster, Spell spell, params Combatant[] targets) =>
        new TurnResolver(ScriptedRandom.AlwaysHit).CastAt(duel, caster, spell, targets);

    private static (Combatant Me, Combatant Foe, DuelState Duel) Two(string school = "fire")
    {
        var (me, foe) = (Wizard("me", school), Wizard("foe", "ice"));
        return (me, foe, new DuelState([me], [foe]));
    }

    /// <summary>"blade 0.4 storm": what hangs on somebody.</summary>
    private static string[] On(Combatant c) =>
        c.Effects.Select(e => FormattableString.Invariant($"{e.Kind.ToString().ToLowerInvariant()} {e.Percent} {string.Join('/', e.Schools)}").TrimEnd()).ToArray();

    // --- 1. protected ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_protected_blade_outlives_one_removal_and_another_does_not()
    {
        var blade = Own("blade", new BladeEffect(0.35, ["fire"]));
        foreach (bool safe in new[] { true, false })
        {
            var (me, foe, duel) = Two();
            Cast(duel, me, safe ? blade with { Protects = Protection.Helpful } : blade, me);
            Cast(duel, foe, At("clear", new DispelEffect(DispelKind.Charm)), me);
            Assert.Equal(safe ? ["blade 0.35 fire"] : [], On(me));
            Cast(duel, foe, At("clear", new DispelEffect(DispelKind.Charm)), me);
            Assert.Empty(On(me));
        }
    }

    // --- 2. an enchant for shields --------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_shield_enchant_adds_ten_points_to_a_shield_and_fits_nothing_else()
    {
        var more = new EnchantEffect { Shield = 0.1 };
        var strong = more.On(Own("shield", new ShieldEffect(0.5, ["ice"]), new ShieldEffect(0.4, ["target"]) { OnBalance = 0.3 }))!;
        Assert.Equal([0.6, 0.5], strong.Effects.Cast<ShieldEffect>().Select(s => s.Percent));
        Assert.Equal(0.4, ((ShieldEffect)strong.Effects[1]).OnBalance);
        Assert.Same(more, strong.Enchant);

        Assert.Null(more.On(Own("blade", new BladeEffect(0.35))));
        Assert.Null(more.On(At("trap", new TrapEffect(0.3))));
        Assert.Null(more.On(At("both", new DamageEffect(100), new ShieldEffect(0.5))));
        Assert.Null(new EnchantEffect { Blade = 0.1 }.On(Own("shield", new ShieldEffect(0.5))));
        Assert.Null(new EnchantEffect { Trap = 0.1 }.On(Own("shield", new ShieldEffect(0.5))));

        var (me, foe, duel) = Two();
        Cast(duel, me, more.On(Own("shield", new ShieldEffect(0.5)))!, me);
        Cast(duel, foe, At("hit", new DamageEffect(100)), me);
        Assert.Equal(1000 - 40, me.Health);
    }

    // --- 3. open blades ----------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_blade_of_another_school_becomes_an_open_one_of_half_its_strength()
    {
        var open = Own("open", new OpenBladesEffect(1) { Strength = 0.5, OtherSchoolOnly = true });
        var (me, _, duel) = Two();
        Cast(duel, me, Own("storm", new BladeEffect(0.4, ["storm"])), me);
        Cast(duel, me, Own("fire", new BladeEffect(0.35, ["fire"])), me);           // newer, and it stays
        Cast(duel, me, open, me);
        Assert.Equal(["blade 0.35 fire", "blade 0.2"], On(me));

        (me, _, duel) = Two();
        Cast(duel, me, Own("fire", new BladeEffect(0.35, ["fire"])), me);
        Cast(duel, me, Own("any", new BladeEffect(0.25)), me);
        Cast(duel, me, open, me);
        Assert.Equal(["blade 0.35 fire", "blade 0.25"], On(me));

        // Control: without the two words it takes the newest, at full strength, as always.
        Cast(duel, me, Own("old", new OpenBladesEffect(1)), me);
        Assert.Equal(["blade 0.25", "blade 0.35"], On(me));
    }

    // --- 4. critical charm -------------------------------------------------------------------------------------------------------------------

    private static readonly Spell Wind = new("wind", "wind", "storm", 1, 1.0, TargetMode.Self, [new CharmEffect(Stat.Critical, 0.07, ["storm"])]) { IsX = true };
    private static Spell Bolt(double accuracy = 1.0, string school = "storm") => new("bolt", "bolt", school, 0, accuracy, TargetMode.SingleEnemy, [new DamageEffect(100)]);

    private static CastResult Roll(DuelState duel, Combatant caster, Spell spell, Combatant target, params double[] rolls)
    {
        var dice = new ScriptedRandom(rolls);
        var result = new TurnResolver(dice).CastAt(duel, caster, spell, [target]);
        Assert.Equal(0, dice.Remaining);
        return result;
    }

    private static (Combatant Me, Combatant Foe, DuelState Duel) WithCharm(int pips = 4)
    {
        var (me, foe) = (Wizard("me", "storm", pips), Wizard("foe", "ice"));
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, Wind, me);
        return (me, foe, duel);
    }

    [Fact]
    public void Four_pips_give_28_percent_critical_to_the_next_attack_and_it_is_gone()
    {
        var (me, foe, duel) = WithCharm();
        Assert.Equal(["charm 0.28 storm"], On(me));
        Assert.Equal(Stat.Critical, me.Effects[0].Stat);
        Assert.True(Roll(duel, me, Bolt(), foe, 0.0, 0.279).Targets[0].WasCrit);
        Assert.Empty(me.Effects);
        Assert.False(Roll(duel, me, Bolt(), foe, 0.0).Targets[0].WasCrit);              // gone: not even a roll

        (me, foe, duel) = WithCharm();
        Assert.False(Roll(duel, me, Bolt(), foe, 0.0, 0.281).Targets[0].WasCrit);
        Assert.Empty(me.Effects);                                                        // used up without a critical too
        Assert.Equal(["charm 0.14 storm"], On(WithCharm(pips: 2).Me));
    }

    [Fact]
    public void A_fizzle_a_heal_and_another_school_leave_the_critical_charm()
    {
        var (me, foe, duel) = WithCharm();
        Assert.Equal(CastOutcome.Fizzled, Roll(duel, me, Bolt(accuracy: 0.5), foe, 0.9).Outcome);
        Roll(duel, me, new("mend", "mend", "storm", 0, 1.0, TargetMode.SelfOrAlly, [new HealEffect(10)]), me, 0.0);
        Roll(duel, me, Bolt(school: "fire"), foe, 0.0);
        Assert.Equal(["charm 0.28 storm"], On(me));
    }

    // --- 5. by the school of the caster ------------------------------------------------------------------------------------------------------

    private static Dictionary<string, IReadOnlyList<SpellEffect>> For(SpellEffect effect, params string[] schools) =>
        schools.ToDictionary(s => s, _ => (IReadOnlyList<SpellEffect>)[effect]);

    /// <summary>Storm, life and death: blades for the friends. Fire, ice and myth: traps for the enemies. Balance: 15% of both.</summary>
    private static Spell Beam()
    {
        var blades = For(new BladeEffect(0.25), "storm", "life", "death");
        var traps = For(new TrapEffect(0.25), "fire", "ice", "myth");
        blades["balance"] = [new BladeEffect(0.15)];
        traps["balance"] = [new TrapEffect(0.15)];
        return new("beam", "beam", "balance", 0, 1.0, TargetMode.AllAllies, [new CasterSchoolEffect(blades)]) { Also = [new(TargetMode.AllEnemies, [new CasterSchoolEffect(traps)])] };
    }

    [Theory]
    [InlineData("storm", "blade 0.25", null)]
    [InlineData("myth", null, "trap 0.25")]
    [InlineData("balance", "blade 0.15", "trap 0.15")]
    [InlineData("shadow", null, null)]
    public void What_the_card_does_goes_by_the_school_of_its_caster(string school, string? friends, string? enemies)
    {
        Combatant[] ours = [Wizard("me", school), Wizard("pal", "life")], theirs = [Wizard("a"), Wizard("b")];
        Cast(new DuelState(ours, theirs), ours[0], Beam(), ours);
        Assert.All(ours, c => Assert.Equal(friends is null ? [] : [friends], On(c)));
        Assert.All(theirs, c => Assert.Equal(enemies is null ? [] : [enemies], On(c)));
    }

    // --- 6. a blade that grows ----------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0, 0.30)]
    [InlineData(3, 0.45)]
    [InlineData(5, 0.55)]
    [InlineData(7, 0.55)]
    public void A_growing_blade_counts_the_good_charms_that_are_there(int charms, double percent)
    {
        Combatant[] ours = [Wizard("me"), Wizard("pal")];
        var foe = Wizard("foe");
        var duel = new DuelState(ours, [foe]);
        for (int i = 0; i < charms; i++) Cast(duel, ours[0], Own("c" + i, i % 2 == 0 ? new BladeEffect(0.1) : new CharmEffect(Stat.Pierce, 0.1)), ours[0]);
        Cast(duel, foe, At("weak", new WeaknessEffect(0.2)), ours[0]);                   // no good charm
        Cast(duel, ours[0], Own("ward", new ShieldEffect(0.2)), ours[0]);                // no charm
        var grows = new Spell("grows", "grows", "storm", 0, 1.0, TargetMode.AllAllies, [new BladeEffect(0.30) { PerCharm = 0.05, MostCharms = 5 }]);
        Cast(duel, ours[0], grows, ours);
        Assert.Equal(percent, ours[0].Effects.Single(e => e.SpellId == "grows").Percent);
        Assert.Equal(0.30, ours[1].Effects.Single().Percent);                             // each friend by itself
    }

    // --- 7. the steps of an aura, and pips that come double -------------------------------------------------------------------------------------

    private static AuraEffect Coffee(int step) => new(step == 1 ? 0.3 : 0.4, step switch { 1 => 0.4, 2 => 0.3, _ => 0.0 }, 4) { Step = step, DoublePipEvery = step == 3 ? 2 : 0 };
    private static readonly Spell Refill = At("refill", new DamageEffect(10)) with { CasterEffects = [new AuraStepEffect([Coffee(2), Coffee(3)])] };
    private static (double Out, double In, int Step, int Left)? AuraOn(Combatant c) =>
        c.Effects.SingleOrDefault(e => e.Kind == CombatantEffectKind.Aura) is { } a ? (a.Percent, a.IncomingPercent, a.Step, a.Remaining) : null;

    [Fact]
    public void An_aura_goes_up_a_step_and_lasts_four_rounds_again()
    {
        var me = Wizard("me");
        var foe = Wizard("foe", "ice");
        var seen = new List<(double, double, int, int)?>();
        // Seen at the start of each turn: step 1 was cast in round 1 and has lost a round each time.
        DuelAction Look(Combatant c, Spell? spell) { seen.Add(AuraOn(c)); return spell is null ? DuelAction.Pass : DuelAction.Cast(spell, spell.Mode == TargetMode.SingleEnemy ? foe : me); }
        W3Kit.Run(me, new W3Kit.Play((c, _) => Look(c, Own("coffee", Coffee(1))), (c, _) => Look(c, null), (c, _) => Look(c, Refill), (c, _) => Look(c, Refill), (c, _) => Look(c, Refill), (c, _) => Look(c, null)),
            foe, new W3Kit.Old(), rounds: 6, rolls: [0.0, 0.0, 0.0, 0.0]);
        Assert.Equal([null, (0.3, 0.4, 1, 3), (0.3, 0.4, 1, 2), (0.4, 0.3, 2, 3), (0.4, 0.0, 3, 3), (0.4, 0.0, 3, 2)], seen);      // the last refill changed nothing: no new rounds either
    }

    [Fact]
    public void No_aura_stays_none_and_an_aura_without_a_step_stays()
    {
        var (me, foe, duel) = Two();
        Cast(duel, me, Refill, foe);
        Assert.Null(AuraOn(me));
        Cast(duel, me, Own("plain", new AuraEffect(0.2, 0.1, 4)), me);
        Cast(duel, me, Refill, foe);
        Assert.Equal((0.2, 0.1, 0, 4), AuraOn(me));
    }

    [Fact]
    public void The_third_step_deals_40_percent_more_and_takes_nothing_more()
    {
        var (me, foe, duel) = Two();
        Cast(duel, me, Own("pot", Coffee(3)), me);
        Cast(duel, me, At("hit", new DamageEffect(100)), foe);
        Cast(duel, foe, At("hit", new DamageEffect(100)), me);
        Assert.Equal((1000 - 140, 1000 - 100), (foe.Health, me.Health));
    }

    /// <summary>What a wizard that casts this in round 1 (for the pip it has) gains in each round: p for a plain pip, P for a power pip. Every roll must be used.</summary>
    private static string[] Gains(AuraEffect aura, DuelFormat format, int rounds, params double[] rolls)
    {
        var me = new Combatant("me", "fire", 1000, powerPipChance: 0.5);
        var events = W3Kit.Run(me, new W3Kit.Old(DuelAction.Cast(Own("pot", aura) with { PipCost = 1 }, me)), Wizard("foe"), new W3Kit.Old(), rounds, format, rolls);
        var gains = new List<string>();
        foreach (var e in events)
            if (e is DuelEvent.RoundStarted) gains.Add("");
            else if (e is DuelEvent.PipGained p && p.Combatant == me) gains[^1] += p.IsPower ? "P" : "p";
        return gains.ToArray();
    }

    [Fact]
    public void Of_four_pips_in_the_third_step_the_second_and_the_fourth_come_double()
    {
        // Round 1: the first pip, the cast, the pip after the turn. Then one after each turn. Each pip has its own roll.
        Assert.Equal(["pp", "pP", "p", "Pp", "p"], Gains(Coffee(3), DuelFormat.PvPAlternating, 5, 0.9, 0.0, 0.9, 0.9, 0.1, 0.9, 0.1, 0.9, 0.9));
        Assert.Equal(["pp", "p", "p", "p", "p"], Gains(Coffee(2), DuelFormat.PvPAlternating, 5, 0.9, 0.0, 0.9, 0.9, 0.9, 0.9, 0.9));
    }

    [Fact]
    public void Against_the_computer_two_pips_come_double_too()
    {
        // N-q48 (user 2026-12-20): there the pips come at the start of a round, so the pip of the round it is cast in came before it and counts as its
        // first. Then the second (round 2) and the fourth (round 4) come double, as between wizards. Was: only 3 pips counted, one double (round 3).
        Assert.Equal(["p", "pP", "p", "pP", "p"], Gains(Coffee(3), DuelFormat.PvE, 5, 0.9, 0.0, 0.9, 0.1, 0.9, 0.9, 0.1, 0.9));
        Assert.Equal(["p", "p", "p", "p", "p"], Gains(Coffee(2), DuelFormat.PvE, 5, 0.9, 0.0, 0.9, 0.9, 0.9, 0.9));      // control: no double pips, no count
    }

    // --- the card file -------------------------------------------------------------------------------------------------------------------------

    private static string Pack(string effects, string extra, string mode) => $$"""
        {
          "id": "p", "name": "P", "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" }, { "id": "storm", "name": "Storm" } ],
          "spells": [ { "id": "fire.x", "name": "X", "school": "fire", "pipCost": 0, "accuracy": 1, {{extra}} "targetMode": "{{mode}}", "effects": [ {{effects}} ] } ]
        }
        """;

    private static Spell Load(string effects, string extra = "", string mode = "selfOrAlly")
    {
        var pack = ContentPackLoader.Load(Pack(effects, extra, mode));
        string saved = ContentPackWriter.Serialize(pack);
        var again = ContentPackLoader.Load(saved);
        ContentPackStructuralAssert.AssertEqual(pack, again);
        Assert.Equal(saved, ContentPackWriter.Serialize(again));
        return again.Spells[0];                        // what the file says after it was saved
    }

    private static void Refused(string effects, string because, string extra = "", string mode = "selfOrAlly")
    {
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(Pack(effects, extra, mode)));
        Assert.Contains(ex.Errors, e => e.Contains("fire.x") && e.Contains(because));
    }

    private const string Blade = """{ "type": "blade", "percent": 0.3 }""";

    [Fact]
    public void The_card_file_can_say_protected_open_blades_growing_blades_and_the_critical_charm()
    {
        Assert.Equal(Protection.Helpful, Load(Blade, """ "protects": "helpful", """).Protects);
        Assert.Equal(Protection.Harmful, Load(Blade, """ "protects": "harmful", """).Protects);
        Assert.Equal(Protection.None, Load(Blade).Protects);
        Refused(Blade, "unknown protects 'all'", """ "protects": "all", """);

        Assert.Equal(new EnchantEffect { Shield = 0.1 }, Load("""{ "type": "enchant", "enchant": { "shield": 0.1 } }""", mode: "self").Effects[0]);
        Refused("""{ "type": "enchant", "enchant": { "shield": 0.1, "blade": 0.1 } }""", "does one thing", mode: "self");
        Refused("""{ "type": "enchant", "enchant": { "shield": -0.1 } }""", "shield must be above 0", mode: "self");

        Assert.Equal(new OpenBladesEffect(1) { Strength = 0.5, OtherSchoolOnly = true }, Load("""{ "type": "openBlades", "strength": 0.5, "otherSchool": true }""").Effects[0]);
        Assert.Equal(new OpenBladesEffect(3), Load("""{ "type": "openBlades", "count": 3 }""").Effects[0]);
        Refused("""{ "type": "openBlades", "strength": 0 }""", "strength must be above 0 and at most 1");

        Assert.Equal(new BladeEffect(0.3) { PerCharm = 0.05, MostCharms = 5 }, Load("""{ "type": "blade", "percent": 0.3, "perCharm": 0.05, "mostCharms": 5 }""").Effects[0]);
        Refused("""{ "type": "blade", "percent": 0.3, "perCharm": 0.05 }""", "perCharm and mostCharms go together");
        Refused("""{ "type": "blade", "percent": 0.3, "perCharm": 0, "mostCharms": 5 }""", "perCharm must be above 0");
        Refused("""{ "type": "trap", "percent": 0.3, "perCharm": 0.05, "mostCharms": 5 }""", "'perCharm' is not valid");

        Assert.Equal((Stat.Critical, 0.07), Load("""{ "type": "charm", "stat": "critical", "percent": 0.07, "schools": ["storm"] }""").Effects[0] is CharmEffect c ? (c.Stat, c.Percent) : default);
    }

    [Fact]
    public void The_card_file_can_say_what_each_school_gets()
    {
        const string both = """{ "type": "casterSchool", "bySchool": { "fire": [ { "type": "blade", "percent": 0.3 } ], "storm": [ { "type": "trap", "percent": 0.2 }, { "type": "pips", "count": 1 } ] } }""";
        var by = Assert.IsType<CasterSchoolEffect>(Load(both).Effects[0]).BySchool;
        Assert.Equal([new BladeEffect(0.3)], by["fire"]);
        Assert.Equal([new TrapEffect(0.2), new PipsEffect(1)], by["storm"]);

        Refused("""{ "type": "casterSchool" }""", "missing required field 'bySchool'");
        Refused("""{ "type": "casterSchool", "bySchool": { } }""", "bySchool must have at least one school");
        Refused("""{ "type": "casterSchool", "bySchool": { "moss": [ { "type": "blade", "percent": 0.3 } ] } }""", "unknown school 'moss' in bySchool");
        Refused("""{ "type": "casterSchool", "bySchool": { "fire": [ ] } }""", "needs at least one effect");
        Refused("""{ "type": "casterSchool", "bySchool": { "fire": [ { "type": "blade", "percent": 0.3, "amount": 3 } ] } }""", "'amount' is not valid");
        Refused("""{ "type": "casterSchool", "bySchool": { "fire": [ { "type": "damage", "amount": 3 } ] } }""", "'damage' cannot go by the school of the caster");
        Refused("""{ "type": "oneOf", "of": [ """ + both + ", " + Blade + " ] }", "'casterSchool' stands by itself");
    }

    [Fact]
    public void The_card_file_can_say_the_steps_of_an_aura()
    {
        var one = Assert.IsType<AuraEffect>(Load("""{ "type": "aura", "outgoingPercent": 0.3, "incomingPercent": 0.4, "rounds": 4, "step": 1 }""").Effects[0]);
        Assert.Equal(Coffee(1), one);
        Assert.NotEqual(new AuraEffect(0.3, 0.4, 4), one);
        const string up = """
            "casterEffects": [ { "type": "auraStep", "steps": [
              { "type": "aura", "outgoingPercent": 0.4, "incomingPercent": 0.3, "rounds": 4, "step": 2 },
              { "type": "aura", "outgoingPercent": 0.4, "incomingPercent": 0, "rounds": 4, "step": 3, "doublePipEvery": 2 } ] } ],
            """;
        Assert.Equal(new AuraStepEffect([Coffee(2), Coffee(3)]), Load(Blade, up).CasterEffects[0]);

        Refused("""{ "type": "auraStep" }""", "missing required field 'steps'");
        Refused("""{ "type": "auraStep", "steps": [ ] }""", "steps must list auras with a step from 2 up");
        Refused("""{ "type": "auraStep", "steps": [ { "type": "aura", "outgoingPercent": 0.4, "incomingPercent": 0.3, "rounds": 4 } ] }""", "steps must list auras with a step from 2 up");
        Refused("""{ "type": "aura", "outgoingPercent": 0.3, "incomingPercent": 0.4, "rounds": 4, "step": 0 }""", "step must be >= 1");
        Refused("""{ "type": "aura", "outgoingPercent": 0.3, "incomingPercent": 0.4, "rounds": 4, "doublePipEvery": 1 }""", "doublePipEvery must be >= 2");
    }

    // --- the computer players --------------------------------------------------------------------------------------------------------------------

    private static Spell[] AllNew() =>
    [
        Own("safe", new BladeEffect(0.35, ["storm"])) with { Protects = Protection.Helpful },
        Own("open", new OpenBladesEffect(1) { Strength = 0.5, OtherSchoolOnly = true }),
        Wind, Beam(),
        new("grows", "grows", "storm", 1, 1.0, TargetMode.AllAllies, [new BladeEffect(0.30) { PerCharm = 0.05, MostCharms = 5 }]),
        Own("coffee", Coffee(1)), Refill,
        new("strong", "strong", "sun", 0, 1.0, TargetMode.Self, [new EnchantEffect { Shield = 0.1 }]), Own("shield", new ShieldEffect(0.5)),
        new("bolt", "bolt", "storm", 2, 0.8, TargetMode.SingleEnemy, [new DamageEffect(200)]),
    ];

    [Theory]
    [InlineData("easy")]
    [InlineData("medium")]
    [InlineData("hard")]
    public void Every_computer_player_can_hold_all_of_them(string how)
    {
        IDuelController New() => how switch { "easy" => new GreedyAiController(AllNew()), "medium" => new DuelistAiController(AllNew()), _ => new HardAiController(AllNew()) };
        for (int seed = 1; seed <= 10; seed++)
        {
            var all = Enumerable.Range(0, 4).Select(i => new Combatant("w" + i, i % 2 == 0 ? "storm" : "myth", 1500, 2, powerPipChance: 0.4, cards: W3Kit.Piles([.. AllNew(), .. AllNew()]))).ToArray();
            var outcome = new DuelEngine(new SeededRandom(seed)).Run(new DuelState(all[..2], all[2..]), all.ToDictionary(c => c, _ => New()), 60, seed % 2 == 0 ? DuelFormat.PvE : DuelFormat.PvPAlternating, 0);
            Assert.True(outcome.Rounds > 0);
        }
    }

    [Fact]
    public void Medium_lays_a_critical_charm_once_and_then_attacks()
    {
        var charm = new Spell("charm", "charm", "storm", 0, 1.0, TargetMode.Self, [new CharmEffect(Stat.Critical, 0.28, ["storm"])]);
        var me = new Combatant("me", "storm", 1000, 2, cards: W3Kit.Piles([charm, charm, charm, new("bolt", "bolt", "storm", 5, 1.0, TargetMode.SingleEnemy, [new DamageEffect(500)])]));
        var foe = new Combatant("foe", "ice", 600);
        var events = new List<DuelEvent>();
        new DuelEngine(new SeededRandom(1)).Run(new DuelState([me], [foe]), new Dictionary<Combatant, IDuelController> { [me] = new DuelistAiController([]), [foe] = new W3Kit.Old() }, 6, DuelFormat.PvE, 0, events.Add);
        var cast = events.OfType<DuelEvent.SpellCast>().Select(e => e.Result.Spell.Id).ToArray();
        Assert.Equal(["charm", "bolt"], cast[..2]);                                       // it waits for the pips without laying the other two
    }
}
