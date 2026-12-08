using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>The cheats of bosses (boss-4v8.md part C, 0.8.3), each moment and each answer with exact numbers. Every roll is 0 (all lands,
/// no critical); a wizard and a boss, both fire, 5000 health, PvE, the wizard's side first.</summary>
public class CheatTests
{
    private sealed class Zero : IRandom
    {
        public int Rolls;
        public double NextDouble() { Rolls++; return 0.0; }
    }

    private static readonly Spell Hit = W3Kit.Hit;                                         // 100 to one enemy
    private static Spell Zap(int amount) => new($"zap{amount}", $"zap{amount}", "fire", 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new DamageEffect(amount) });
    private static readonly Spell Heal50 = new("mend50", "mend50", "life", 0, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new HealEffect(50) });
    private static readonly Spell Blade = new("edge", "edge", "fire", 0, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new BladeEffect(0.40, new[] { "fire" }) });
    private static readonly Spell Shield = new("wall", "wall", "ice", 0, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new ShieldEffect(0.60, new[] { "fire" }) });
    private static readonly Spell Trap = new("snare", "snare", "fire", 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new TrapEffect(0.40, new[] { "fire" }) });

    private static Combatant Wizard(string name = "w") => new(name, "fire", 5000);
    private static Combatant Boss(params Cheat[] cheats) => new("boss", "fire", 5000) { Cheats = cheats };

    private static List<DuelEvent> Go(DuelState duel, Dictionary<Combatant, IDuelController> plays, int rounds, IRandom? rng = null)
    {
        var events = new List<DuelEvent>();
        var controllers = duel.TeamA.Concat(duel.TeamB).ToDictionary(c => c, c => plays.GetValueOrDefault(c) ?? new W3Kit.Old());
        new DuelEngine(rng ?? new Zero()).Run(duel, controllers, rounds, DuelFormat.PvE, startingTeam: 0, onEvent: events.Add);
        return events;
    }

    private static List<DuelEvent> Go(Combatant wizard, Combatant boss, int rounds, params DuelAction[] wizardDoes) =>
        Go(new DuelState(new[] { wizard }, new[] { boss }), new() { [wizard] = new W3Kit.Old(wizardDoes) }, rounds);

    private static int[] CheatRounds(List<DuelEvent> events)
    {
        int round = 0;
        var at = new List<int>();
        foreach (var e in events)
        {
            if (e is DuelEvent.RoundStarted r) round = r.Round;
            if (e is DuelEvent.SpellCast { Cheat: not null }) at.Add(round);
        }
        return at.ToArray();
    }

    [Fact]
    public void A_round_start_cheat_goes_off_in_its_round_and_every_so_many_after()
    {
        var w = Wizard();
        var events = Go(w, Boss(new Cheat { When = CheatWhen.RoundStart, Round = 1, Every = 3, Spells = new[] { Hit }, On = CheatOn.Enemies }), 7);
        Assert.Equal(new[] { 1, 4, 7 }, CheatRounds(events));
        Assert.Equal(5000 - 300, w.Health);

        // Control: a boss without cheats does nothing to it.
        var calm = Wizard();
        Go(calm, new Combatant("boss", "fire", 5000), 7);
        Assert.Equal(5000, calm.Health);
    }

    [Fact]
    public void A_round_start_cheat_comes_before_anybody_casts_and_a_round_end_one_after_everybody()
    {
        var w = Wizard();
        var boss = Boss(new Cheat { When = CheatWhen.RoundStart, Round = 2, Spells = new[] { Zap(10) }, On = CheatOn.Enemies },
                        new Cheat { When = CheatWhen.RoundEnd, Round = 2, Spells = new[] { Zap(20) }, On = CheatOn.Enemies });
        var events = Go(w, boss, 3, DuelAction.Cast(Hit, boss), DuelAction.Cast(Hit, boss), DuelAction.Cast(Hit, boss));
        var round2 = events.SkipWhile(e => e is not DuelEvent.RoundStarted { Round: 2 }).Skip(1).TakeWhile(e => e is not DuelEvent.RoundStarted).OfType<DuelEvent.SpellCast>()
            .Select(c => (c.Result.Caster.Name, c.Result.Spell.Id, c.Cheat is not null)).ToArray();
        Assert.Equal(new[] { ("boss", "zap10", true), ("w", "hit", false), ("boss", "zap20", true) }, round2);
        Assert.Equal(5000 - 30, w.Health);
    }

    [Fact]
    public void A_cheat_that_grows_casts_its_next_spell_each_time_and_then_the_last_again()
    {
        var w = Wizard();
        Go(w, Boss(new Cheat { When = CheatWhen.RoundStart, Every = 1, Spells = new[] { Zap(10), Zap(20), Zap(30) }, On = CheatOn.Enemies }), 5);
        Assert.Equal(5000 - (10 + 20 + 30 + 30 + 30), w.Health);
    }

    [Fact]
    public void A_cheat_costs_no_pips_rolls_no_accuracy_and_uses_no_turn()
    {
        (Combatant W, Combatant Boss, List<DuelEvent> Events) Run(params Cheat[] cheats)
        {
            var w = Wizard();
            var boss = Boss(cheats);
            var events = Go(new DuelState(new[] { w }, new[] { boss }), new() { [boss] = new W3Kit.Old(DuelAction.Cast(Hit, w)) }, 1);
            return (w, boss, events);
        }

        var (w, boss, events) = Run(new Cheat { When = CheatWhen.RoundStart, Spells = new[] { Zap(10) with { PipCost = 5, Accuracy = 0.0 } }, On = CheatOn.Enemies });
        var (w0, boss0, _) = Run();                                  // control: the same duel without the cheat
        Assert.Equal(5000 - 10 - 100, w.Health);                     // the cheat with 0% accuracy and 5 pips landed, and the boss still had its turn
        Assert.Equal(5000 - 100, w0.Health);
        Assert.Equal(1, events.OfType<DuelEvent.SpellCast>().Count(c => c.Cheat is null && c.Result.Caster == boss));
        Assert.Equal(boss0.Pips.ToString(), boss.Pips.ToString());   // no pips paid
    }

    [Fact]
    public void A_cast_cheat_answers_the_enemy_who_cast_that_kind_and_not_an_ally()
    {
        var (w, friend) = (Wizard(), new Combatant("friend", "fire", 5000));
        var answer = new Cheat { When = CheatWhen.Casts, By = CheatBy.Enemy, Kind = CheatKind.Blade, Spells = new[] { Hit }, On = CheatOn.Caster };
        var boss = Boss(answer);
        var duel = new DuelState(new[] { w }, new[] { boss, friend });
        Go(duel, new() { [w] = new W3Kit.Old(DuelAction.Cast(Blade, w)), [friend] = new W3Kit.Old(DuelAction.Cast(Blade, friend)) }, 1);
        Assert.Equal(4900, w.Health);                                // its blade was answered with a hit (the hit used no blade: it is the boss's)
        Assert.Equal(5000, friend.Health);                           // control: the ally's blade sets off nothing
    }

    [Fact]
    public void A_change_cheat_halves_an_enemy_shield_and_makes_it_universal()
    {
        var w = Wizard();
        var boss = Boss(new Cheat { When = CheatWhen.Casts, Kind = CheatKind.Shield, Change = new CheatChange(0.5, Array.Empty<string>()) });
        var events = Go(w, boss, 1, DuelAction.Cast(Shield, w));
        var ward = Assert.Single(w.Effects, e => e.Kind == CombatantEffectKind.Shield);
        Assert.Equal(-0.30, ward.Percent, 6);                          // a ward shows as less damage
        Assert.Empty(ward.Schools);
        var changed = Assert.Single(events.OfType<DuelEvent.CheatChanged>());
        Assert.Equal((0.60, 0.30), (((ShieldEffect)changed.Was.Effects[0]).Percent, ((ShieldEffect)changed.Now.Effects[0]).Percent));

        // Control: the boss's own shield is its own.
        var w2 = Wizard();
        var boss2 = Boss(new Cheat { When = CheatWhen.Casts, Kind = CheatKind.Shield, Change = new CheatChange(0.5, Array.Empty<string>()) });
        Go(new DuelState(new[] { w2 }, new[] { boss2 }), new() { [boss2] = new W3Kit.Old(DuelAction.Cast(Shield, boss2)) }, 1);
        Assert.Equal(-0.60, Assert.Single(boss2.Effects, e => e.Kind == CombatantEffectKind.Shield).Percent, 6);
    }

    [Fact]
    public void A_change_cheat_can_turn_a_blade_on_the_boss_into_a_bigger_one_of_its_school()
    {
        var w = Wizard();
        var boss = Boss(new Cheat { When = CheatWhen.Casts, By = CheatBy.Anybody, Kind = CheatKind.Blade, OnMe = true, Change = new CheatChange(2.0, new[] { "fire" }) });
        var balanceBlade = Blade with { Effects = new SpellEffect[] { new BladeEffect(0.25, new[] { "balance" }) } };
        Go(new DuelState(new[] { w }, new[] { boss }), new() { [boss] = new W3Kit.Old(DuelAction.Cast(balanceBlade, boss)), [w] = new W3Kit.Old(DuelAction.Cast(balanceBlade, w)) }, 1);
        var mine = Assert.Single(boss.Effects, e => e.Kind == CombatantEffectKind.Blade);
        Assert.Equal((0.50, "fire"), (mine.Percent, string.Join(",", mine.Schools)));
        var theirs = Assert.Single(w.Effects, e => e.Kind == CombatantEffectKind.Blade);   // control: a blade on somebody else stays
        Assert.Equal((0.25, "balance"), (theirs.Percent, string.Join(",", theirs.Schools)));
    }

    [Fact]
    public void A_change_cheat_can_take_a_trap_meant_for_an_ally_onto_the_boss()
    {
        var w = Wizard();
        var friend = new Combatant("friend", "fire", 5000);
        var boss = Boss(new Cheat { When = CheatWhen.Casts, Kind = CheatKind.Trap, Change = new CheatChange(1.0, new[] { "fire" }) { ToMe = true } });
        var events = Go(new DuelState(new[] { w }, new[] { boss, friend }), new() { [w] = new W3Kit.Old(DuelAction.Cast(Trap, friend)) }, 1);
        Assert.Single(boss.Effects, e => e.Kind == CombatantEffectKind.Trap);
        Assert.DoesNotContain(friend.Effects, e => e.Kind == CombatantEffectKind.Trap);
        Assert.True(Assert.Single(events.OfType<DuelEvent.CheatChanged>()).ToBoss);
    }

    [Fact]
    public void A_hurt_cheat_answers_each_cast_that_hurt_it_once_and_its_own_cheats_do_not_count()
    {
        var w = Wizard();
        var boss = Boss(new Cheat { When = CheatWhen.Hurt, Spells = new[] { Heal50 }, On = CheatOn.Self },
                        new Cheat { When = CheatWhen.RoundStart, Round = 3, Spells = new[] { Hit with { Mode = TargetMode.SelfOrAlly } }, On = CheatOn.Self });
        Go(w, boss, 3, DuelAction.Cast(Hit, boss), DuelAction.Cast(Hit, boss));
        // Round 1 and 2: hit 100, healed 50 each time. Round 3: its own cheat hits it 100, which sets off nothing; the wizard passes.
        Assert.Equal(5000 - 50 - 50 - 100, boss.Health);
    }

    [Fact]
    public void A_low_cheat_goes_off_once_when_its_health_runs_below_the_mark()
    {
        var w = Wizard();
        var boss = Boss(new Cheat { When = CheatWhen.Low, Below = 0.97, Spells = new[] { Zap(7) }, On = CheatOn.Enemies });
        var events = Go(w, boss, 4, DuelAction.Cast(Hit, boss), DuelAction.Cast(Hit, boss), DuelAction.Cast(Hit, boss), DuelAction.Cast(Hit, boss));
        Assert.Equal(new[] { 2 }, CheatRounds(events));            // 4900 is not below 4850, 4800 is; then never again
        Assert.Equal(5000 - 7, w.Health);
    }

    [Fact]
    public void A_warning_ends_in_its_spell_only_when_nobody_hurt_the_boss_in_between()
    {
        Cheat[] Warning() => new[]
        {
            new Cheat { When = CheatWhen.RoundEnd, Round = 1, Says = "Here it comes." },
            new Cheat { When = CheatWhen.RoundEnd, Round = 2, UnlessHurt = true, Spells = new[] { Zap(500) }, On = CheatOn.Enemies },
        };
        var w = Wizard();
        var events = Go(w, Boss(Warning()), 2);
        Assert.Equal("Here it comes.", Assert.Single(events.OfType<DuelEvent.CheatSaid>()).Words);
        Assert.Equal(4500, w.Health);

        var w2 = Wizard();
        var boss2 = Boss(Warning());
        Go(w2, boss2, 2, DuelAction.Pass, DuelAction.Cast(Hit, boss2));      // hurt in round 2: no spell
        Assert.Equal(5000, w2.Health);
        Assert.Equal(4900, boss2.Health);
    }

    [Fact]
    public void A_defeated_boss_cheats_no_more_and_a_cheat_once_goes_off_once()
    {
        var w = Wizard();
        var boss = Boss(new Cheat { When = CheatWhen.RoundStart, Every = 1, Spells = new[] { Zap(10) }, On = CheatOn.Enemies });
        var other = new Combatant("other", "fire", 5000) { Cheats = new[] { new Cheat { When = CheatWhen.RoundStart, Every = 1, Once = true, Spells = new[] { Zap(1) }, On = CheatOn.Enemies } } };
        Go(new DuelState(new[] { w }, new[] { boss, other }), new() { [w] = new W3Kit.Old(DuelAction.Cast(W3Kit.Kill, boss)) }, 3);
        Assert.True(boss.IsDefeated);
        Assert.Equal(5000 - 10 - 1, w.Health);                       // round 1 only from the boss; the other one once
    }

    [Fact]
    public void A_cast_cheat_can_ask_that_the_caster_carries_something()
    {
        // The wizard casts a heal on itself in rounds 1 and 2; the boss puts a burn on it in round 1 (after the wizard).
        // Round 1: no burn yet when it heals: nothing. Round 2: it heals with a burn on it: 300.
        var w = Wizard();
        var burn = new Spell("burn", "burn", "fire", 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new DotEffect(10, 5) });
        var boss = Boss(new Cheat { When = CheatWhen.Casts, Kind = CheatKind.Heal, CasterHas = CombatantEffectKind.DamageOverTime, Spells = new[] { Zap(300) }, On = CheatOn.Caster });
        var events = Go(new DuelState(new[] { w }, new[] { boss }),
            new() { [w] = new W3Kit.Old(DuelAction.Cast(Heal50, w), DuelAction.Cast(Heal50, w)), [boss] = new W3Kit.Old(DuelAction.Cast(burn, w)) }, 2);
        Assert.Equal(new[] { 2 }, CheatRounds(events));
    }

    [Fact]
    public void A_cheat_on_the_targets_lands_on_whoever_the_answered_spell_hit()
    {
        var (w, friend) = (Wizard(), new Combatant("friend", "fire", 5000));
        var boss = Boss(new Cheat { When = CheatWhen.Casts, By = CheatBy.Self, SpellId = "hit", Spells = new[] { Trap }, On = CheatOn.Targets });
        Go(new DuelState(new[] { w, friend }, new[] { boss }), new() { [boss] = new W3Kit.Old(DuelAction.Cast(Hit, friend)) }, 1);
        Assert.Single(friend.Effects, e => e.Kind == CombatantEffectKind.Trap);      // its hit landed on the friend, so the trap did
        Assert.DoesNotContain(w.Effects, e => e.Kind == CombatantEffectKind.Trap);   // control: not on the one it did not hit
        Assert.Equal(4900, friend.Health);
    }

    [Fact]
    public void A_change_without_schools_keeps_them_and_an_empty_list_makes_them_universal()
    {
        var keep = Cheat.Changed(Trap, new CheatChange(0.5, null));
        var all = Cheat.Changed(Trap, new CheatChange(0.5, Array.Empty<string>()));
        Assert.Equal((0.20, "fire"), (((TrapEffect)keep.Effects[0]).Percent, string.Join(",", ((TrapEffect)keep.Effects[0]).Schools!)));
        Assert.Empty(((TrapEffect)all.Effects[0]).Schools!);
    }

    [Fact]
    public void Taking_a_spell_that_is_already_on_the_boss_is_no_cheat()
    {
        var w = Wizard();
        var friend = new Combatant("friend", "fire", 5000);
        var boss = Boss(new Cheat { When = CheatWhen.Casts, Kind = CheatKind.Trap, Change = new CheatChange { ToMe = true } });
        var events = Go(new DuelState(new[] { w }, new[] { boss, friend }), new() { [w] = new W3Kit.Old(DuelAction.Cast(Trap, boss), DuelAction.Cast(Trap, friend)) }, 2);
        var told = Assert.Single(events.OfType<DuelEvent.CheatChanged>());       // only the one meant for the friend
        Assert.Equal(2, events.TakeWhile(e => !ReferenceEquals(e, told)).OfType<DuelEvent.RoundStarted>().Count());
        Assert.Equal(2, boss.Effects.Count(e => e.Kind == CombatantEffectKind.Trap));
        Assert.Equal("fire", string.Join(",", boss.Effects.First(e => e.Kind == CombatantEffectKind.Trap).Schools));   // its schools kept
    }
}
