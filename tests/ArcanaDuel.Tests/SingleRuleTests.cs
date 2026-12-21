using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Taunt and pacify, beguile, confusion, the guardian, polymorphs and the rules that only one card has. The sources are in
/// docs/w101-reference/mechanics.md, section 20.</summary>
public class SingleRuleTests
{
    private static Spell Card(string id, TargetMode mode, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, mode, effects);
    /// <summary>One treasure card nobody ever draws. Out of cards is a loss (2026-12-09): a wizard that casts all its cards and plays on would be knocked out, and
    /// these rules are about taunts, guardians and shapes, not about running dry, so every wizard keeps this one in its side deck. It is never drawn, so no roll and no hand changes.</summary>
    private static readonly Spell Reserve = new("reserve", "reserve", "fire", 0, 1.0, TargetMode.Self, [new HealEffect(0)]);

    private static Combatant With(string name, params Spell[] cards) => new(name, "fire", 1000, cards: cards.Length == 0 ? null : new CardPiles(cards, [Reserve], 1));

    /// <summary>One round or more with these people on side A (first) and B.</summary>
    private static List<DuelEvent> Go(Combatant[] a, Combatant[] b, Dictionary<Combatant, IDuelController> who, int rounds, params double[] rolls) =>
        W3Kit.Go(new DuelState(a, b), who.With(new W3Kit.Old()), rounds, DuelFormat.PvE, 0, rolls);

    // ---- taunt and pacify ----

    [Fact]
    public void A_computer_wizard_goes_for_who_taunts_and_leaves_the_pacified_alone()
    {
        Combatant a = With("a", Card("taunt", TargetMode.Self, new ThreatEffect(1)), Card("pacify", TargetMode.Self, new ThreatEffect(-1))), b = With("b");
        var foe = new Combatant("foe", "fire", 1000);
        // Both full: without a taunt the first one is hit. Round 1 plans before the taunt is there.
        Go([a, b], [foe], new() { [a] = new W3Kit.Play(W3Kit.Pass, W3Kit.Cast("pacify")), [foe] = new GreedyAiController([W3Kit.Hit]) }, 3, 0, 0, 0, 0);
        Assert.Equal((800, 900), (a.Health, b.Health));             // a, a (planned before the pacify), then b

        (a, b) = (With("a"), With("b", Card("taunt", TargetMode.Self, new ThreatEffect(1))));
        foe = new Combatant("foe", "fire", 1000);
        Go([a, b], [foe], new() { [b] = new W3Kit.Play(W3Kit.Cast("taunt")), [foe] = new GreedyAiController([W3Kit.Hit]) }, 3, 0, 0, 0, 0);
        Assert.Equal((800, 900), (a.Health, b.Health));             // the round it was cast in does not count, then one round, then it is over
    }

    [Fact]
    public void A_teammate_card_does_not_go_on_oneself()
    {
        Combatant a = With("a", Card("mega", TargetMode.OtherAlly, new ThreatEffect(-1)), Card("mega", TargetMode.OtherAlly, new ThreatEffect(-1))), b = With("b");
        var events = Go([a, b], [With("foe")], new() { [a] = new W3Kit.Play(W3Kit.Cast("mega", a), W3Kit.Cast("mega", b)) }, 2, 0);
        Assert.Equal([PassReason.TargetUnavailable], W3Kit.Passes(events, a));
        Assert.Equal(CombatantEffectKind.Pacified, Assert.Single(b.Effects).Kind);
    }

    // ---- beguile ----

    [Fact]
    public void A_beguiled_wizard_hits_its_own_side_and_helps_the_other_one_once()
    {
        var me = With("me", Card("beguile", TargetMode.SingleEnemy, new BeguileEffect()), Card("beguile", TargetMode.SingleEnemy, new BeguileEffect()));
        Combatant x = With("x", W3Kit.Hit, W3Kit.Hit, W3Kit.Mend), y = With("y", Card("big", TargetMode.SingleEnemy, new DamageEffect(600)));
        Go([me], [x, y], new()
        {
            [y] = new W3Kit.Play(W3Kit.Cast("big", me)),
            [me] = new W3Kit.Play(W3Kit.Cast("beguile", x), W3Kit.Cast("beguile", x)),
            [x] = new W3Kit.Play(W3Kit.Cast("hit", me), W3Kit.Cast("mend", x), W3Kit.Cast("hit", me)),
        }, 3, 0, 0, 0, 0, 0, 0);
        Assert.Equal((1000, 900), (x.Health, y.Health));            // its hit found the one beside it
        Assert.Equal(400 + 500 - 100, me.Health);                   // its heal found me; the third turn is its own again
        Assert.Empty(x.Effects);
    }

    [Fact]
    public void A_beguiled_wizard_alone_finds_nobody()
    {
        var me = With("me", Card("beguile", TargetMode.SingleEnemy, new BeguileEffect()));
        var x = With("x", W3Kit.Hit);
        var events = Go([me], [x], new() { [me] = new W3Kit.Play(W3Kit.Cast("beguile", x)), [x] = new W3Kit.Play(W3Kit.Cast("hit", me)) }, 1, 0);
        Assert.Equal([PassReason.TargetUnavailable], W3Kit.Passes(events, x));
        Assert.Equal((1000, 1000), (me.Health, x.Health));
    }

    // ---- confusion ----

    [Theory]
    [InlineData(0.49, 0.99, 1000, 900, 1000)]       // confused: the last of the circle
    [InlineData(0.49, 0.0, 900, 1000, 1000)]        // confused, but it finds the one it was meant for
    [InlineData(0.50, -1, 900, 1000, 1000)]         // not confused: no second roll
    public void A_confused_spell_may_find_anybody(double whether, double whom, int mine, int others, int own)
    {
        var me = With("me", Card("confuse", TargetMode.SingleEnemy, new ConfuseEffect(0.5)));
        Combatant x = With("x", W3Kit.Hit), y = With("y");
        Go([me], [x, y], new() { [me] = new W3Kit.Play(W3Kit.Cast("confuse", x)), [x] = new W3Kit.Play(W3Kit.Cast("hit", me)) }, 1,
            whom < 0 ? [0, whether, 0] : [0, whether, whom, 0]);
        Assert.Equal((mine, others, own), (me.Health, y.Health, x.Health));
        Assert.Empty(x.Effects);
    }

    // ---- the guardian ----

    [Fact]
    public void The_guardian_brings_a_wizard_back_once()
    {
        var me = With("me", Card("guard", TargetMode.SelfOrAlly, new GuardianEffect(0.15)));
        var friend = With("friend");
        var foe = With("foe", W3Kit.Kill, W3Kit.Kill);
        var events = Go([me, friend], [foe], new() { [me] = new W3Kit.Play(W3Kit.Cast("guard", friend)), [foe] = new W3Kit.Play(W3Kit.Cast("kill", friend), W3Kit.Cast("kill", friend)) }, 2, 0, 0, 0);
        Assert.Equal(2, events.OfType<DuelEvent.Defeated>().Count());
        Assert.Equal(friend, Assert.Single(events.OfType<DuelEvent.Revived>()).Combatant);
        Assert.True(friend.IsDefeated);

        friend = With("friend");
        foe = With("foe", W3Kit.Kill);
        me = With("me", Card("guard", TargetMode.SelfOrAlly, new GuardianEffect(0.15)));
        Go([me, friend], [foe], new() { [me] = new W3Kit.Play(W3Kit.Cast("guard", friend)), [foe] = new W3Kit.Play(W3Kit.Cast("kill", friend)) }, 1, 0, 0);
        Assert.Equal(150, friend.Health);
        Assert.Empty(friend.Effects);
    }

    // ---- auras ----

    [Fact]
    public void An_amplify_turns_the_school_of_hits_and_then_adds_to_it()
    {
        var sand = new Spell("sand", "sand", "balance", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(100)]);
        var dust = Card("dust", TargetMode.Self, new AuraEffect([new Modifier(Stat.Damage, 0.3, "storm"), new Modifier(Stat.Turn, 0, "balance") { To = "storm" }], 4));
        var me = With("me", dust, sand, W3Kit.Hit);
        var foe = new Combatant("foe", "ice", 1000, resist: new Dictionary<string, double> { ["storm"] = 0.5, ["balance"] = 0.0 });
        Go([me], [foe], new() { [me] = new W3Kit.Play(W3Kit.Cast("dust"), W3Kit.Cast("sand", foe), W3Kit.Cast("hit", foe)) }, 3, 0, 0, 0);
        Assert.Equal(1000 - 65 - 100, foe.Health);                  // 130 storm, half resisted; the fire hit is not touched
    }

    [Fact]
    public void An_attenuate_does_the_same_to_what_its_holder_takes()
    {
        var sand = new Spell("sand", "sand", "balance", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(100)]);
        var drought = Card("drought", TargetMode.SingleEnemy, new AuraEffect([new Modifier(Stat.Damage, 0.35, "death", true), new Modifier(Stat.Turn, 0, "balance", true) { To = "death" }], 4));
        var me = With("me", drought, sand);
        var foe = new Combatant("foe", "ice", 1000, resist: new Dictionary<string, double> { ["balance"] = 0.9 });
        Go([me], [foe], new() { [me] = new W3Kit.Play(W3Kit.Cast("drought", foe), W3Kit.Cast("sand", foe)) }, 2, 0, 0);
        Assert.Equal(1000 - 135, foe.Health);
        Assert.False(Assert.Single(foe.Effects).IsHelpful);
    }

    [Fact]
    public void Empowerment_gives_a_pip_for_each_dear_spell_of_the_other_side()
    {
        Spell Dear(string id, int pips) => new(id, id, "fire", pips, 1.0, TargetMode.SingleEnemy, [new DamageEffect(1)]);
        var x = Dear("x", 0) with { IsX = true };
        foreach (var (card, power, gains) in new[] { (Dear("four", 4), false, 1), (Dear("three", 3), false, 0), (x, false, 0), (Dear("four", 4), true, 1) })
        {
            var me = With("me", Card("empower", TargetMode.Self, new AuraEffect(Array.Empty<Modifier>(), 4) { PipFromRank = 4, PowerFromRank = power }));
            var foe = new Combatant("foe", "fire", 1000, startingPips: 6, cards: new CardPiles([card], [], 1));
            Go([me], [foe], new() { [me] = new W3Kit.Play(W3Kit.Cast("empower")), [foe] = new W3Kit.Play(W3Kit.Cast(card.Id, me)) }, 1, 0, 0);
            Assert.Equal((power ? 1 : 1 + gains, power ? 1 : 0), (me.Pips.PlainPips, me.Pips.PowerPips));     // one pip is that of the round
        }
    }

    [Fact]
    public void Conviction_resists_most_stuns_and_a_resisted_one_uses_up_nothing()
    {
        var me = With("me", Card("conviction", TargetMode.Self, new AuraEffect([new Modifier(Stat.StunResist, 0.9)], 4)));
        var foe = With("foe", W3Kit.Daze, W3Kit.Daze);
        var events = Go([me], [foe], new() { [me] = new W3Kit.Play(W3Kit.Cast("conviction")), [foe] = new W3Kit.Play(W3Kit.Cast("daze", me), W3Kit.Cast("daze", me)) }, 2, 0, 0, 0.89, 0, 0.9);
        Assert.Single(events.OfType<DuelEvent.StunBlocked>());
        Assert.Single(me.Effects, e => e.Kind == CombatantEffectKind.Stun);
    }

    // ---- hits ----

    [Fact]
    public void Each_hit_of_an_insane_bolt_may_strike_its_caster()
    {
        var bolt = Card("bolt", TargetMode.SingleEnemy, Enumerable.Repeat((SpellEffect)new DamageEffect(145) { Backfires = 0.2 }, 3).ToArray());
        var me = With("me", bolt);
        var foe = With("foe");
        Go([me], [foe], new() { [me] = new W3Kit.Play(W3Kit.Cast("bolt", foe)) }, 1, 0, 0.2, 0.19, 0.9);
        Assert.Equal((1000 - 145, 1000 - 290), (me.Health, foe.Health));
    }

    [Fact]
    public void A_burn_for_each_pip_of_the_target()
    {
        var burn = Card("burn", TargetMode.SingleEnemy, new DamageEffect(50) { PerTargetPip = true }, new PipsEffect(-3));
        var me = With("me", burn);
        var foe = new Combatant("foe", "fire", 1000, startingPips: 2, startingPowerPips: 2);
        Go([me], [foe], new() { [me] = new W3Kit.Play(W3Kit.Cast("burn", foe)) }, 1, 0);
        Assert.Equal((1000 - 250, 2), (foe.Health, foe.Pips.Count));         // four and the one of the round
    }

    [Fact]
    public void What_is_left_of_an_absorb_becomes_a_blade()
    {
        var me = With("me", Card("wrap", TargetMode.Self, new AbsorbEffect(600)), Card("king", TargetMode.SingleEnemy, new DamageEffect(100)) with { CasterEffects = [new AbsorbToBladeEffect(0.1, "fire")] }, W3Kit.Hit);
        var foe = With("foe", W3Kit.Hit);
        Go([me], [foe], new() { [me] = new W3Kit.Play(W3Kit.Cast("wrap"), W3Kit.Cast("king", foe), W3Kit.Cast("hit", foe)), [foe] = new W3Kit.Play(W3Kit.Cast("hit", me)) }, 3, 0, 0, 0, 0);
        Assert.Equal(1000 - 100 - 150, foe.Health);                 // 500 left: +50% for the next fire hit
        Assert.Equal(1000, me.Health);
        Assert.Empty(me.Effects);
    }

    // ---- polymorphs ----

    private static readonly ShapeKind Rock = new("shape.rock", "Rock", "ice", 3000, [new Spell("crush", "crush", "ice", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(200)])])
    {
        Resist = new Dictionary<string, double> { ["fire"] = 0.5 }, Modifiers = [new Modifier(Stat.Damage, 0.4, "ice"), new Modifier(Stat.Damage, 0.2, "storm", true)],
    };

    [Fact]
    public void A_polymorph_changes_health_school_resist_and_cards_and_gives_everything_back()
    {
        var me = new Combatant("me", "fire", 1000, pierce: 0.5, cards: new CardPiles([Card("be", TargetMode.Self, new ShapeEffect(Rock, 2)), W3Kit.Skill("mine")], [], 1));
        var bolt = new Spell("bolt", "bolt", "storm", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(300)]);
        var foe = new Combatant("foe", "fire", 1000, resist: new Dictionary<string, double> { ["ice"] = 0.5 }, cards: new CardPiles([W3Kit.Hit, bolt], [Reserve], 1));   // the spare card: it casts both and is then asked to pass in round 4, not knocked out
        List<string> seen = new(), itself = new();
        W3Kit.Go(new DuelState([me], [foe]), new Dictionary<Combatant, IDuelController>
        {
            [me] = new W3Kit.Play(W3Kit.Cast("be"), W3Kit.Cast("crush", foe)), [foe] = new W3Kit.Play(W3Kit.Pass, W3Kit.Cast("hit", me), W3Kit.Cast("bolt", me)),
        }, 4, DuelFormat.PvE, 0, [0, 0, 0, 0], e =>
        {
            if (e is DuelEvent.RoundStarted) { seen.Add($"{me.Health}/{me.MaxHealth} {me.SchoolId} {W3Kit.Ids(me.Cards!.Hand)}"); itself.Add($"{me.OwnHealth}/{me.OwnMaxHealth}"); }
            if (e is DuelEvent.ShapeEnded s) seen.Add("over " + s.Was.Id);
        });
        Assert.Equal(1000 - 140, foe.Health);       // 200 x 1.4, half resisted: the pierce of the gear does not count meanwhile
        // Round 2: hit 100, half resisted: 2950. Round 3: 300 x 1.2: 2590 of 3000 is 863 of 1000.
        Assert.Equal(new[] { "1000/1000 fire be mine", "3000/3000 ice ", "2950/3000 ice ", "over shape.rock", "863/1000 fire mine" }, seen);
        Assert.Equal(new[] { "1000/1000", "1000/1000", "983/1000", "863/1000" }, itself);      // what is left of the wizard when the duel ends now
        Assert.Equal("be", W3Kit.Ids(me.Cards!.DiscardPile));
    }
}
