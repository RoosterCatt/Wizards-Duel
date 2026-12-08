using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// THE headline Phase-1 deliverable, re-derived for the W2 engine: scripted controllers + a fixed
/// RNG drive a full multi-round 1v1 to an EXACT pinned end-state. Crit/block/power-pip chances are 0,
/// so the only rolls are the per-cast accuracy checks — exactly ten of them, all scripted to land.
/// Scripting precisely ten values makes the duel double as an RNG-contract check: if the engine
/// consumed a different number of rolls, <see cref="ScriptedRandom"/> would throw "ran out". The duel
/// runs PvE with an explicit starting side (Team A first), so setup consumes NO roll and the ten
/// values are exactly the ten accuracy checks.
///
/// <para><b>Moved from Phase 1 by W2 rule: over-time ticks now land on the AFFECTED wizard's own turn
/// (just before it casts), not at end of round.</b> Turn order is Pyra then Vexa each round. The DoT
/// placed by Pyra (acting first) on Vexa therefore ticks later the SAME round, on Vexa's turn, BEFORE
/// Vexa casts — so Vexa's R3 mend heals from the already-ticked 185 (no cap waste), and the third tick
/// in R5 leaves Vexa at 5 (alive) instead of killing it.</para>
/// <list type="number">
/// <item>R1: Pyra blades self (+50%); Vexa shields self (-50%). 400/300.</item>
/// <item>R2: Pyra strikes (100 x1.5 x0.5 = 75) -> Vexa 225; Vexa surges (60) -> Pyra 340.</item>
/// <item>R3: Pyra lays a DoT (40x3) on Vexa; Vexa's turn: tick 40 -> 185, then mend +100 -> 285.</item>
/// <item>R4: Pyra strikes 100 -> Vexa 185; Vexa's turn: tick 40 -> 145, surge 60 -> Pyra 280.</item>
/// <item>R5: Pyra strikes 100 -> Vexa 45; Vexa's turn: tick 40 -> 5 (alive), surge 60 -> Pyra 220.</item>
/// </list>
/// R6..R10: both scripts exhausted -> passes (no rolls). Final: Pyra 220, Vexa 5, a draw by the
/// round limit (10). Net to Vexa: 300 - (75+100+100) - 120 DoT + 100 mend = 5.
/// </summary>
public class GoldenDuelTests
{
    private const string Fire = "fire";
    private const string Ice = "ice";

    [Fact]
    public void Scripted_multi_round_duel_reaches_the_pinned_end_state()
    {
        var pyra = new Combatant("Pyra", Fire, maxHealth: 400, startingPips: 7);
        var vexa = new Combatant("Vexa", Ice, maxHealth: 300, startingPips: 7);
        var duel = new DuelState(new[] { pyra }, new[] { vexa });

        var blade = new Spell("fire.blade", "Blade", Fire, 1, 1.0, new BladeEffect(0.50));
        var strike = new Spell("fire.strike", "Strike", Fire, 2, 1.0, new DamageEffect(100));
        var firestorm = new Spell("fire.firestorm", "Firestorm", Fire, 2, 1.0, new DotEffect(PerTick: 40, Ticks: 3));
        var shield = new Spell("ice.shield", "Shield", Ice, 1, 1.0, new ShieldEffect(0.50));
        var vexaStrike = new Spell("ice.strike", "Surge", Ice, 2, 1.0, new DamageEffect(60));
        var mend = new Spell("ice.mend", "Mend", Ice, 2, 1.0, new HealEffect(100));

        var pyraPlan = new ScriptController(
            DuelAction.Cast(blade, pyra),
            DuelAction.Cast(strike, vexa),
            DuelAction.Cast(firestorm, vexa),
            DuelAction.Cast(strike, vexa),
            DuelAction.Cast(strike, vexa));

        var vexaPlan = new ScriptController(
            DuelAction.Cast(shield, vexa),
            DuelAction.Cast(vexaStrike, pyra),
            DuelAction.Cast(mend, vexa),
            DuelAction.Cast(vexaStrike, pyra),
            DuelAction.Cast(vexaStrike, pyra));

        // Exactly ten accuracy rolls (5 casts each), all landing; no crit/block/power-pip rolls.
        // Explicit Team-A-first start (PvE) so setup consumes no roll.
        var rng = new ScriptedRandom(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        var engine = new DuelEngine(rng);
        var outcome = engine.Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [pyra] = pyraPlan,
            [vexa] = vexaPlan,
        }, maxRounds: 10, startingTeam: 0);

        // RNG contract: the engine consumed EXACTLY the ten scripted rolls, no more, no fewer.
        Assert.Equal(0, rng.Remaining);
        Assert.Equal(220, pyra.Health);
        Assert.Equal(5, vexa.Health);          // W2: last DoT tick (R5, Vexa's turn) leaves Vexa alive
        Assert.False(vexa.IsDefeated);
        Assert.False(duel.IsOver);
        Assert.Null(outcome.Winner);
        Assert.Equal(10, outcome.Rounds);
        Assert.True(outcome.DrawByRoundLimit);
    }

    private sealed class ScriptController(params DuelAction[] actions) : IDuelController
    {
        private readonly Queue<DuelAction> _queue = new(actions);
        public DuelAction SelectAction(DuelState duel, Combatant actor) =>
            _queue.Count > 0 ? _queue.Dequeue() : DuelAction.Pass;
    }
}
