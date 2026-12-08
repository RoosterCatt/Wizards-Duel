using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>The 4 against 8 format of the boss fight (docs/w101-reference/boss-4v8.md, rules 1 to 8; ruling V: every round counts).
/// Side B is split: places 0 to 3 are the first team, 4 to 7 the second.</summary>
public class FourAgainstEightTests
{
    private static readonly Spell Hit = W3Kit.Hit;
    private static readonly Spell Wave = new("wave", "wave", "fire", 0, 1.0, TargetMode.AllEnemies, new SpellEffect[] { new DamageEffect(100) });
    private static readonly Spell Hug = new("hug", "hug", "life", 0, 1.0, TargetMode.AllAllies, new SpellEffect[] { new BladeEffect(0.25) });
    private static readonly Spell Daze = W3Kit.Daze;
    private static readonly Spell Charm = new("charm", "charm", "fire", 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new BeguileEffect() });
    private static readonly Spell Burn = new("burn", "burn", "fire", 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new DotEffect(50, 3) });

    /// <summary>Every roll 0: every spell lands, no critical.</summary>
    private sealed class Zero : IRandom { public double NextDouble() => 0.0; }

    private static Combatant[] Wizards() => Enumerable.Range(0, 4).Select(i => new Combatant($"w{i}", "fire", 5000)).ToArray();
    private static Combatant[] Bosses(bool immune = false) =>
        Enumerable.Range(0, 8).Select(i => new Combatant($"b{i}", "fire", 5000) { StunImmune = immune, Unbeguilable = immune }).ToArray();

    private static List<DuelEvent> Go(DuelState duel, Func<Combatant, IDuelController> who, int rounds)
    {
        var events = new List<DuelEvent>();
        var controllers = duel.TeamA.Concat(duel.TeamB).ToDictionary(c => c, who);
        new DuelEngine(new Zero()).Run(duel, controllers, rounds, DuelFormat.PvE, startingTeam: 0, onEvent: events.Add);
        return events;
    }

    /// <summary>Who cast in each round.</summary>
    private static Dictionary<int, string[]> Casters(List<DuelEvent> events)
    {
        var by = new Dictionary<int, string[]>();
        int round = 0;
        var now = new List<string>();
        foreach (var e in events)
        {
            if (e is DuelEvent.RoundStarted r) { if (round > 0) by[round] = now.ToArray(); round = r.Round; now = new(); }
            if (e is DuelEvent.SpellCast c) now.Add(c.Result.Caster.Name);
        }
        by[round] = now.ToArray();
        return by;
    }

    private static IDuelController Hitting(Combatant target, int times = 10) => new W3Kit.Old(Enumerable.Repeat(DuelAction.Cast(Hit, target), times).ToArray());

    [Fact]
    public void The_two_teams_take_turns_and_the_wizards_cast_every_round()
    {
        var (a, b) = (Wizards(), Bosses());
        var events = Go(new DuelState(a, b) { SplitTeam = 1 }, c => Hitting(a.Contains(c) ? b[7] : a[0]), 3);
        var by = Casters(events);
        Assert.Equal(new[] { "w0", "w1", "w2", "w3", "b0", "b1", "b2", "b3" }, by[1]);
        Assert.Equal(new[] { "w0", "w1", "w2", "w3", "b4", "b5", "b6", "b7" }, by[2]);
        Assert.Equal(by[1], by[3]);
        // The resting team still planned nothing: the second team made only the casts of round 2 (its controllers were asked once).
        Assert.Equal(5000 - 3 * 400, b[7].Health);                   // the wizards hit it every round
        Assert.Equal(5000 - 3 * 400, a[0].Health);                   // four hits a round, from whichever team casts
    }

    [Fact]
    public void Control_without_a_split_all_eight_cast_every_round()
    {
        var (a, b) = (Wizards(), Bosses());
        var by = Casters(Go(new DuelState(a, b), c => Hitting(a.Contains(c) ? b[7] : a[0]), 2));
        Assert.Equal(12, by[1].Length);
        Assert.Equal(12, by[2].Length);
    }

    [Fact]
    public void Pips_come_only_in_odd_rounds_to_everybody()
    {
        var (a, b) = (Wizards(), Bosses());
        var events = Go(new DuelState(a, b) { SplitTeam = 1 }, _ => new W3Kit.Old(), 4);
        int round = 0;
        var pips = new Dictionary<int, int>();
        foreach (var e in events)
        {
            if (e is DuelEvent.RoundStarted r) round = r.Round;
            if (e is DuelEvent.PipGained) pips[round] = pips.GetValueOrDefault(round) + 1;
        }
        Assert.Equal(12, pips[1]);
        Assert.False(pips.ContainsKey(2));
        Assert.Equal(12, pips[3]);
        Assert.False(pips.ContainsKey(4));
        Assert.Equal(2, a[0].Pips.Count);
        Assert.Equal(2, b[5].Pips.Count);
    }

    [Theory]
    [InlineData(1, 0)]      // the second boss picked: the first team
    [InlineData(6, 1)]      // the seventh: the second team
    public void A_spell_on_all_enemies_reaches_the_team_of_the_one_picked(int picked, int team)
    {
        var (a, b) = (Wizards(), Bosses());
        Go(new DuelState(a, b) { SplitTeam = 1 }, c => c == a[0] ? new W3Kit.Old(DuelAction.Cast(Wave, b[picked])) : new W3Kit.Old(), 1);
        for (int i = 0; i < 8; i++) Assert.Equal(i / 4 == team ? 4900 : 5000, b[i].Health);
    }

    [Fact]
    public void Picking_nobody_goes_to_the_team_with_more_standing_and_a_tie_to_the_first()
    {
        var (a, b) = (Wizards(), Bosses());
        Go(new DuelState(a, b) { SplitTeam = 1 }, c => c == a[0] ? new W3Kit.Old(DuelAction.Cast(Wave)) : new W3Kit.Old(), 1);
        Assert.Equal(new[] { 4900, 4900, 4900, 4900, 5000, 5000, 5000, 5000 }, b.Select(x => x.Health));

        // The first boss falls in round 1; in round 2 the second team has more standing.
        (a, b) = (Wizards(), Bosses());
        Go(new DuelState(a, b) { SplitTeam = 1 }, c => c == a[0] ? new W3Kit.Old(DuelAction.Cast(W3Kit.Kill, b[0]), DuelAction.Cast(Wave)) : new W3Kit.Old(), 2);
        Assert.Equal(new[] { 0, 5000, 5000, 5000, 4900, 4900, 4900, 4900 }, b.Select(x => x.Health));
    }

    [Fact]
    public void A_boss_spell_on_all_enemies_reaches_all_four_wizards_and_on_all_allies_only_its_own_team()
    {
        var (a, b) = (Wizards(), Bosses());
        Go(new DuelState(a, b) { SplitTeam = 1 }, c => c == b[1] ? new W3Kit.Old(DuelAction.Cast(Wave)) : c == b[2] ? new W3Kit.Old(DuelAction.Cast(Hug)) : new W3Kit.Old(), 1);
        Assert.All(a, w => Assert.Equal(4900, w.Health));
        for (int i = 0; i < 8; i++) Assert.Equal(i < 4 ? 1 : 0, b[i].Effects.Count(e => e.Kind == CombatantEffectKind.Blade));
    }

    [Fact]
    public void Control_a_spell_on_all_allies_of_a_wizard_reaches_all_four()
    {
        var (a, b) = (Wizards(), Bosses());
        Go(new DuelState(a, b) { SplitTeam = 1 }, c => c == a[3] ? new W3Kit.Old(DuelAction.Cast(Hug)) : new W3Kit.Old(), 1);
        Assert.All(a, w => Assert.Single(w.Effects, e => e.Kind == CombatantEffectKind.Blade));
    }

    [Fact]
    public void A_resting_team_still_ticks_every_round()
    {
        // Ruling V: every round counts, so a 3 round burn on a boss of the second team ticks in rounds 2, 3 and 4 like any other.
        var (a, b) = (Wizards(), Bosses());
        Go(new DuelState(a, b) { SplitTeam = 1 }, c => c == a[0] ? new W3Kit.Old(DuelAction.Cast(Burn, b[5])) : new W3Kit.Old(), 4);
        Assert.Equal(5000 - 3 * 50, b[5].Health);
        Assert.DoesNotContain(b[5].Effects, e => e.Kind == CombatantEffectKind.DamageOverTime);
    }

    [Fact]
    public void One_team_down_the_other_still_casts_every_other_round()
    {
        // The wizards knock out the first team in round 1, before it casts.
        var (a, b) = (Wizards(), Bosses());
        var by = Casters(Go(new DuelState(a, b) { SplitTeam = 1 },
            c => a.Contains(c) ? new W3Kit.Old(new[] { DuelAction.Cast(W3Kit.Kill, b[Array.IndexOf(a, c)]) }.Concat(Enumerable.Repeat(DuelAction.Cast(Hit, b[7]), 5)).ToArray())
                : Hitting(a[0]), 3));
        Assert.Equal(4, by[1].Length);
        Assert.Equal(8, by[2].Length);
        Assert.Equal(4, by[3].Length);
    }

    [Fact]
    public void The_bosses_can_not_be_stunned_or_beguiled()
    {
        var (a, b) = (Wizards(), Bosses(immune: true));
        var events = Go(new DuelState(a, b) { SplitTeam = 1 },
            c => c == a[0] ? new W3Kit.Old(DuelAction.Cast(Daze, b[4])) : c == a[1] ? new W3Kit.Old(DuelAction.Cast(Charm, b[5])) : Hitting(a[3]), 1);
        Assert.False(b[4].StunnedNextAction);
        Assert.Null(b[5].Beguiler);
        Assert.Contains(events, e => e is DuelEvent.StunBlocked s && s.Combatant == b[4]);
        Assert.Equal(5000 - 400, a[3].Health);                       // all four of the first team still hit their own target

        var (c2, d) = (Wizards(), Bosses());                        // control: without the immunity both land
        Go(new DuelState(c2, d) { SplitTeam = 1 },
            c => c == c2[0] ? new W3Kit.Old(DuelAction.Cast(Daze, d[4])) : c == c2[1] ? new W3Kit.Old(DuelAction.Cast(Charm, d[5])) : new W3Kit.Old(), 1);
        Assert.True(d[4].StunnedNextAction);      // the second team rests in round 1, so it still holds it
        Assert.NotNull(d[5].Beguiler);
    }
}

/// <summary>A combatant's own damage and healing boosts (a creature's sheet, the sandbox's wizard stats).</summary>
public class OwnBoostTests
{
    private static readonly Spell Blade = new("blade", "blade", "fire", 0, 1.0, TargetMode.Self, new SpellEffect[] { new BladeEffect(0.25) });

    private static List<DuelEvent> Two(Combatant a, Combatant b, params DuelAction[] aDoes) =>
        W3Kit.Go(new DuelState([a], [b]), new Dictionary<Combatant, IDuelController> { [a] = new W3Kit.Old(aDoes), [b] = new W3Kit.Old() },
            aDoes.Length, DuelFormat.PvE, 0, Enumerable.Repeat(0.0, aDoes.Length).ToArray());

    [Theory]
    [InlineData(0.0, false, 900)]         // control: no boost
    [InlineData(0.5, false, 850)]         // 100 x 1.5
    [InlineData(0.5, true, 812)]          // 100 x 1.5 x 1.25 = 187.5, away from zero 188
    public void A_damage_boost_multiplies_the_hit(double boost, bool bladed, int left)
    {
        var a = new Combatant("a", "fire", 1000) { DamageBoost = boost };
        var b = new Combatant("b", "fire", 1000);
        if (bladed) Two(a, b, DuelAction.Cast(Blade), DuelAction.Cast(W3Kit.Hit, b));
        else Two(a, b, DuelAction.Cast(W3Kit.Hit, b));
        Assert.Equal(left, b.Health);
    }

    [Fact]
    public void Healing_boosts_given_and_got_multiply()
    {
        var hurt = new Combatant("a", "life", 3000) { HealingOut = 0.42, HealingIn = 0.47 };
        var b = new Combatant("b", "fire", 1000);
        var kick = new Spell("kick", "kick", "fire", 0, 1.0, new DamageEffect(2000));
        W3Kit.Go(new DuelState([hurt], [b]), new Dictionary<Combatant, IDuelController> { [hurt] = new W3Kit.Old(DuelAction.Pass, DuelAction.Cast(W3Kit.Mend)), [b] = new W3Kit.Old(DuelAction.Cast(kick, hurt)) },
            2, DuelFormat.PvE, 0, new[] { 0.0, 0.0 });
        Assert.Equal(1000 + 1044, hurt.Health);   // 500 x 1.42 x 1.47 = 1043.7
    }
}
