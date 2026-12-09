using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Shadow pips, pacts and forms. The sources are in docs/w101-reference/mechanics.md, section 20.</summary>
public class ShadowTests
{
    private static Spell Card(string id, TargetMode mode, SpellEffect[] effects, SpellEffect[]? self = null, int shadow = 0, int pips = 0) =>
        new(id, id, "fire", pips, 1.0, mode, effects) { CasterEffects = self ?? [], ShadowPips = shadow };

    /// <summary>One treasure card nobody ever draws. Out of cards is a loss (2026-12-09): a wizard that casts all its cards and plays on would be knocked out, and
    /// these rules are about shadow, not about running dry, so every wizard keeps this one in its side deck. It is never drawn, so no roll and no hand changes.</summary>
    private static readonly Spell Reserve = new("reserve", "reserve", "fire", 0, 1.0, TargetMode.Self, [new HealEffect(0)]);

    private static Combatant With(int shadow, params Spell[] cards) => With("wizard", shadow, cards);
    private static Combatant With(string name, int shadow, params Spell[] cards)
    {
        var c = new Combatant(name, "fire", 1000, cards: cards.Length == 0 ? null : new CardPiles(cards, [Reserve], 1));
        for (int i = 0; i < shadow; i++) c.Pips.AddShadow();
        return c;
    }

    private static CombatantEffect One(Combatant c, CombatantEffectKind kind) => Assert.Single(c.Effects, e => e.Kind == kind);
    private static IEnumerable<(PactTurn, int Level, int Damage)> Pacts(IEnumerable<DuelEvent> events) =>
        events.OfType<DuelEvent.PactTurned>().Select(p => (p.Turn, p.Level, p.Damage));

    // ---- shadow pips ----

    [Fact]
    public void A_shadow_pip_pays_only_for_what_asks_for_one_and_there_are_two_at_most()
    {
        var dark = Card("dark", TargetMode.SingleEnemy, [new DamageEffect(75)], shadow: 1, pips: 2);
        var pool = new PipPool(2);
        Assert.False(pool.CanAfford(dark));                         // two pips, no shadow pip
        Assert.True(pool.AddShadow());
        Assert.True(pool.CanAfford(dark));
        Assert.Equal((2, 1), (pool.Count, pool.ShadowPips));        // not one of the seven
        Assert.True(pool.AddShadow());
        Assert.False(pool.AddShadow());
        Assert.False(pool.CanAfford(Card("three", TargetMode.Self, [new HealEffect(1)], pips: 3)));      // shadow pips are no pips
        Assert.True(pool.TrySpend(dark));
        Assert.Equal((0, 1), (pool.Count, pool.ShadowPips));
        Assert.Equal(4, dark.PipValue);
    }

    [Fact]
    public void In_PvE_the_gauge_gives_a_shadow_pip_between_turn_3_and_turn_5()
    {
        // 10 to 57 a round, a pip at 100. Rolls of 1 (nearly): 57, 114. Of 0: 10 a round. Half: 33.5 a round, so turn 3 has 100.5.
        Assert.Equal(new[] { 3 }, Turns(0.5, 3, DuelFormat.PvE));
        Assert.Equal(new[] { 2, 4 }, Turns(0.999999, 4, DuelFormat.PvE));
        Assert.Empty(Turns(0.5, 2, DuelFormat.PvE));
        Assert.Equal(new[] { 4 }, Turns(0.5, 4, DuelFormat.PvPAlternating));        // 4 to 46: 25 a round
    }

    private static int[] Turns(double roll, int rounds, DuelFormat format)
    {
        var dark = Card("dark", TargetMode.SingleEnemy, [new DamageEffect(75)], shadow: 1);
        var me = With(0, dark);
        var foe = With("foe", 0);
        var turns = new List<int>();
        int round = 0;
        // PvP: the first pip comes in round 1, every next one after the own turn, so one more than there are rounds.
        int rolls = format == DuelFormat.PvE ? rounds : rounds + 1;
        W3Kit.Go(new DuelState([me], [foe]), new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Play(), [foe] = new W3Kit.Old() }, rounds, format, 0,
            Enumerable.Repeat(roll, rolls).ToArray(), e =>
            {
                if (e is DuelEvent.RoundStarted r) round = r.Round;
                if (e is DuelEvent.ShadowPipGained) turns.Add(round + (format == DuelFormat.PvE ? 0 : 1));
            });
        return turns.Where(t => t <= rounds).ToArray();
    }

    [Fact]
    public void Without_a_card_for_it_nobody_rolls_for_shadow_pips()
    {
        var me = With(0, W3Kit.Skill("plain"));
        W3Kit.Solo(me, new W3Kit.Play(), rounds: 5);                // the script has no rolls at all
        Assert.Equal(0, me.Pips.ShadowPips);
    }

    [Fact]
    public void A_fusion_that_needs_a_shadow_pip_counts_as_a_card_for_it()
    {
        Spell a = W3Kit.Skill("a"), b = W3Kit.Skill("b");
        var made = W3Kit.Skill("made") with { ShadowPips = 1, Fusion = new Fusion("a", "b", "fire") };
        var me = new Combatant("w", "fire", 1000, cards: new CardPiles([a, b], [], 1, [made]));
        W3Kit.Solo(me, new W3Kit.Play(), rounds: 3, 0.5, 0.5, 0.5);
        Assert.Equal(1, me.Pips.ShadowPips);

        me = new Combatant("w", "fire", 1000, cards: new CardPiles([a], [], 1, [made]));        // one half is missing
        W3Kit.Solo(me, new W3Kit.Play(), rounds: 3);
    }

    [Fact]
    public void Pips_of_a_school_and_shadow_pips_are_given()
    {
        var ice = new Combatant("ice", "ice", 1000, startingPips: 6) { FirstPipSchool = "storm" };
        var me = With(1, Card("surge", TargetMode.SelfOrAlly, [new PipsEffect(1) { School = Spell.TargetSchool }, new PipsEffect(1) { School = PipsEffect.ChosenSchool }, new PipsEffect(1) { Shadow = true }],
            [new LoseHealthEffect(0.05)], shadow: 1));
        W3Kit.Go(new DuelState([me, ice], [With("foe", 0)]), new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Play(W3Kit.Cast("surge", ice)), [ice] = new W3Kit.Old() }
            .With(new W3Kit.Old()), 1, DuelFormat.PvE, 0, [0.5, 0.0]);
        // It had 6 and got its pip of the round: 7. Each school pip pushes out a plain one.
        Assert.Equal(("ice storm", 5, 1), (string.Join(" ", ice.Pips.SchoolPips), ice.Pips.PlainPips, ice.Pips.ShadowPips));
        Assert.Equal((950, 0), (me.Health, me.Pips.ShadowPips));
    }

    // ---- pacts ----

    private static Spell Dark(string id, Thing what, bool onCaster = false, double percent = 0.05, params SpellEffect[] more) =>
        Card(id, TargetMode.SingleEnemy, [new DamageEffect(10), .. more], [new PactEffect(what, percent, onCaster)]);

    [Fact]
    public void Each_turn_the_creature_takes_one_or_grows_and_at_the_end_it_costs_health_for_what_it_grew()
    {
        // The foe has two shields: fed on turn 2 and 3, on turn 4 there is none. One level above the first: 5% of 1000.
        var foe = With("foe", 0);
        var shields = Enumerable.Range(0, 2).Select(_ => (SpellEffect)new ShieldEffect(0.1)).ToArray();
        var me = With(0, Dark("dark", Thing.HelpfulWard, more: shields));
        var events = W3Kit.Run(me, new W3Kit.Play(W3Kit.Cast("dark", foe)), foe, new W3Kit.Old(), 4, rolls: 0.0);
        Assert.Equal(new[] { (PactTurn.Fed, 1, 0), (PactTurn.Fed, 1, 0), (PactTurn.Grew, 2, 0), (PactTurn.Ended, 2, 50) }, Pacts(events));
        Assert.Equal((950, 990), (me.Health, foe.Health));
        Assert.Empty(me.Effects);
        Assert.Empty(foe.Effects);
    }

    [Fact]
    public void While_it_runs_both_wizards_show_it()
    {
        var foe = With("foe", 0);
        var me = With(0, Dark("dark", Thing.HarmfulWard));
        W3Kit.Run(me, new W3Kit.Play(W3Kit.Cast("dark", foe)), foe, new W3Kit.Old(), 2, rolls: 0.0);
        var owes = One(foe, CombatantEffectKind.Contract);
        Assert.Equal((Thing.HarmfulWard, 2, 2, true, 0.05), (owes.What, owes.Amount, owes.Remaining, owes.ByOther, owes.Percent));       // level 2, two turns left
        Assert.Equal((2, 2), (One(me, CombatantEffectKind.Pact).Amount, One(me, CombatantEffectKind.Pact).Remaining));
    }

    [Fact]
    public void A_contract_on_the_caster_asks_the_caster()
    {
        var foe = With("foe", 0);
        var me = With(0, Dark("dark", Thing.HelpfulCharm, onCaster: true, percent: 0.10), Card("blade", TargetMode.Self, [new BladeEffect(0.3)]));
        var events = W3Kit.Run(me, new W3Kit.Play(W3Kit.Cast("dark", foe), W3Kit.Cast("blade"), W3Kit.Pass, W3Kit.Pass), foe, new W3Kit.Old(), 4, rolls: [0.0, 0.0]);
        // Turn 2: nothing yet. Turn 3: the blade. Turn 4: nothing. Level 3, so twice 10%.
        Assert.Equal(new[] { (PactTurn.Grew, 2, 0), (PactTurn.Fed, 2, 0), (PactTurn.Grew, 3, 0), (PactTurn.Ended, 3, 200) }, Pacts(events));
        Assert.Equal(800, me.Health);
    }

    [Fact]
    public void A_new_pact_ends_the_old_one_with_everything_it_could_still_have_cost()
    {
        var foe = With("foe", 0);
        var me = With(0, Dark("one", Thing.HelpfulWard), Dark("two", Thing.HelpfulWard));
        var events = W3Kit.Run(me, new W3Kit.Play(W3Kit.Cast("one", foe), W3Kit.Cast("two", foe)), foe, new W3Kit.Old(), 2, rolls: [0.0, 0.0]);
        // At the start of turn 2 it grows to level 2 with 2 turns left: (1 + 2) x 5%.
        Assert.Equal(new[] { (PactTurn.Grew, 2, 0), (PactTurn.Replaced, 2, 150) }, Pacts(events));
        Assert.Equal(850, me.Health);
        Assert.Equal(3, One(foe, CombatantEffectKind.Contract).Remaining);
    }

    [Fact]
    public void On_several_enemies_the_first_one_still_standing_owes_it()
    {
        Combatant a = new("a", "ice", 5), b = new("b", "ice", 1000);
        var me = With(0, Card("dark", TargetMode.AllEnemies, [new DamageEffect(10)], [new PactEffect(Thing.HelpfulWard)]));
        W3Kit.Go(new DuelState([me], [a, b]), new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Play(W3Kit.Cast("dark")), [a] = new W3Kit.Old(), [b] = new W3Kit.Old() }, 1, DuelFormat.PvE, 0, [0.0]);
        Assert.True(a.IsDefeated);
        One(b, CombatantEffectKind.Contract);
    }

    [Fact]
    public void The_pact_can_defeat_its_maker()
    {
        var foe = With("foe", 0);
        var me = new Combatant("w", "fire", 1000, cards: new CardPiles([Dark("dark", Thing.HelpfulWard), Card("hurt", TargetMode.Self, [new LoseHealthEffect(0.9)])], [], 1));
        var events = W3Kit.Run(me, new W3Kit.Play(W3Kit.Cast("dark", foe), W3Kit.Cast("hurt")), foe, new W3Kit.Old(), 4, rolls: [0.0, 0.0]);
        Assert.True(me.IsDefeated);                                 // 100 left, three levels cost 150
        Assert.Contains(events, e => e is DuelEvent.Defeated d && d.Combatant == me);
        Assert.DoesNotContain(foe.Effects, e => e.Kind == CombatantEffectKind.Contract);
    }

    // ---- forms ----

    private static Spell Form(string id, params Modifier[] modifiers) => Card(id, TargetMode.Self, [new AuraEffect(modifiers, 3) { IsForm = true }]);

    [Fact]
    public void A_form_stands_beside_an_aura_and_another_form_replaces_it()
    {
        var me = With(0, Form("fiend", new Modifier(Stat.Damage, 0.25)), Form("shrike", new Modifier(Stat.Damage, 0.45)), Card("aura", TargetMode.Self, [new AuraEffect(0.15, 0, 4)]), W3Kit.Hit);
        var foe = With("foe", 0);
        var events = W3Kit.Run(me, new W3Kit.Play(W3Kit.Cast("fiend"), W3Kit.Cast("aura"), W3Kit.Cast("shrike"), W3Kit.Cast("hit", foe)), foe, new W3Kit.Old(), 5, rolls: [0, 0, 0, 0]);
        Assert.Equal(1000 - 160, foe.Health);                       // 100 x (1 + 15% + 45%)
        Assert.Equal(new[] { false, true }, events.OfType<DuelEvent.AuraEnded>().Select(e => e.IsForm).Order());
        Assert.Empty(me.Effects);
    }

    [Fact]
    public void The_sentinel_takes_half_of_what_hits_a_teammate()
    {
        var guard = With("guard", 0, Form("sentinel", new Modifier(Stat.Damage, -0.3, null, true), new Modifier(Stat.Intercept, 0.5)));
        var friend = With("friend", 0);
        var foe = With("foe", 0, Card("hit", TargetMode.SingleEnemy, [new DamageEffect(101)]), Card("burn", TargetMode.SingleEnemy, [new DotEffect(60, 1)]), Card("own", TargetMode.SingleEnemy, [new DamageEffect(100)]));
        W3Kit.Go(new DuelState([guard, friend], [foe]), new Dictionary<Combatant, IDuelController>
        {
            [guard] = new W3Kit.Play(W3Kit.Cast("sentinel")), [friend] = new W3Kit.Old(),
            [foe] = new W3Kit.Play(W3Kit.Cast("hit", friend), W3Kit.Cast("own", guard)),
        }, 2, DuelFormat.PvE, 0, [0, 0, 0]);
        // 101: half is 50.5, so 51 go to the guard as they are, 50 stay. Then 100 on the guard itself: 70.
        Assert.Equal((1000 - 51 - 70, 1000 - 50), (guard.Health, friend.Health));
    }

    [Fact]
    public void The_shepherd_makes_only_drains_stronger()
    {
        var drain = new Spell("drain", "drain", "death", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(100) { DrainPercent = 0.5 }]);
        var plain = new Spell("plain", "plain", "death", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(100)]);
        var me = With(0, Form("shepherd", new Modifier(Stat.Drain, 0.55, "death")), drain, plain);
        var foe = With("foe", 0);
        W3Kit.Run(me, new W3Kit.Play(W3Kit.Cast("shepherd"), W3Kit.Cast("drain", foe), W3Kit.Cast("plain", foe)), foe, new W3Kit.Old(), 3, rolls: [0, 0, 0]);
        Assert.Equal(1000 - 155 - 100, foe.Health);
    }
}

internal static class ControllerMap
{
    /// <summary>Everybody who has no controller yet gets this one.</summary>
    public static IReadOnlyDictionary<Combatant, IDuelController> With(this Dictionary<Combatant, IDuelController> map, IDuelController rest) => new Rest(map, rest);

    private sealed class Rest(Dictionary<Combatant, IDuelController> map, IDuelController rest) : IReadOnlyDictionary<Combatant, IDuelController>
    {
        public IDuelController this[Combatant key] => map.GetValueOrDefault(key, rest);
        public IEnumerable<Combatant> Keys => map.Keys;
        public IEnumerable<IDuelController> Values => map.Values;
        public int Count => map.Count;
        public bool ContainsKey(Combatant key) => true;
        public bool TryGetValue(Combatant key, out IDuelController value) { value = this[key]; return true; }
        public IEnumerator<KeyValuePair<Combatant, IDuelController>> GetEnumerator() => map.GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => map.GetEnumerator();
    }
}
