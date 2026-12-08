using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// The Phase-1 golden duel (<see cref="GoldenDuelTests"/>), re-run with its six spells and two
/// schools loaded from a JSON pack instead of built inline. Same scripted plans, same ten scripted
/// rolls, same pinned end-state: proves JSON-loaded content drives engine-identical behaviour.
/// </summary>
public class ContentPackJsonGoldenDuelTests
{
    private const string GoldenPackJson = """
        {
          "id": "golden",
          "name": "Golden Duel Pack",
          "provenance": "original-authored",
          "schools": [
            { "id": "fire", "name": "Fire" },
            { "id": "ice",  "name": "Ice" }
          ],
          "spells": [
            { "id": "fire.blade", "name": "Blade", "school": "fire", "pipCost": 1, "accuracy": 1.0,
              "targetMode": "selfOrAlly", "effects": [ { "type": "blade", "percent": 0.50 } ] },
            { "id": "fire.strike", "name": "Strike", "school": "fire", "pipCost": 2, "accuracy": 1.0,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 100 } ] },
            { "id": "fire.firestorm", "name": "Firestorm", "school": "fire", "pipCost": 2, "accuracy": 1.0,
              "targetMode": "singleEnemy", "effects": [ { "type": "dot", "perTick": 40, "ticks": 3 } ] },
            { "id": "ice.shield", "name": "Shield", "school": "ice", "pipCost": 1, "accuracy": 1.0,
              "targetMode": "selfOrAlly", "effects": [ { "type": "shield", "percent": 0.50 } ] },
            { "id": "ice.strike", "name": "Surge", "school": "ice", "pipCost": 2, "accuracy": 1.0,
              "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 60 } ] },
            { "id": "ice.mend", "name": "Mend", "school": "ice", "pipCost": 2, "accuracy": 1.0,
              "targetMode": "selfOrAlly", "effects": [ { "type": "heal", "amount": 100 } ] }
          ]
        }
        """;

    [Fact]
    public void Scripted_duel_driven_by_json_loaded_spells_reaches_the_identical_pinned_end_state()
    {
        var pack = ContentPackLoader.Load(GoldenPackJson);

        var pyra = new Combatant("Pyra", "fire", maxHealth: 400, startingPips: 7);
        var vexa = new Combatant("Vexa", "ice", maxHealth: 300, startingPips: 7);
        var duel = new DuelState(new[] { pyra }, new[] { vexa });

        var blade = pack.Spell("fire.blade");
        var strike = pack.Spell("fire.strike");
        var firestorm = pack.Spell("fire.firestorm");
        var shield = pack.Spell("ice.shield");
        var vexaStrike = pack.Spell("ice.strike");
        var mend = pack.Spell("ice.mend");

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

        var rng = new ScriptedRandom(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        var engine = new DuelEngine(rng);
        var outcome = engine.Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [pyra] = pyraPlan,
            [vexa] = vexaPlan,
        }, maxRounds: 10, startingTeam: 0);

        // Same JSON-loaded scenario as GoldenDuelTests, re-derived for the W2 per-turn DoT timing:
        // the DoT ticks on Vexa's own turn (before it casts), so Vexa ends R5 at 5 (alive) -> draw.
        Assert.Equal(0, rng.Remaining);          // exactly the ten scripted rolls were consumed
        Assert.Equal(220, pyra.Health);
        Assert.Equal(5, vexa.Health);
        Assert.False(vexa.IsDefeated);
        Assert.False(duel.IsOver);
        Assert.Null(outcome.Winner);
        Assert.Equal(10, outcome.Rounds);
        Assert.True(outcome.DrawByRoundLimit);
    }

    [Fact]
    public void Golden_control_changing_one_json_number_changes_the_outcome()
    {
        // Control: if the JSON really drives the engine, retuning a value in the JSON must move the
        // end-state. Strike 100 -> 90 changes Pyra's pinned numbers, so the identical-outcome
        // result above is attributable to the JSON values and is not coincidental.
        var pack = ContentPackLoader.Load(GoldenPackJson.Replace("\"amount\": 100", "\"amount\": 90"));

        var pyra = new Combatant("Pyra", "fire", maxHealth: 400, startingPips: 7);
        var vexa = new Combatant("Vexa", "ice", maxHealth: 300, startingPips: 7);
        var duel = new DuelState(new[] { pyra }, new[] { vexa });
        var strike = pack.Spell("fire.strike");

        var plan = new ScriptController(DuelAction.Cast(strike, vexa));
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [pyra] = plan,
            [vexa] = new ScriptController(),
        }, maxRounds: 1);

        Assert.Equal(210, vexa.Health);   // 300 - 90 (vs 200 with the pinned 100)
    }

    private sealed class ScriptController(params DuelAction[] actions) : IDuelController
    {
        private readonly Queue<DuelAction> _queue = new(actions);
        public DuelAction SelectAction(DuelState duel, Combatant actor) =>
            _queue.Count > 0 ? _queue.Dequeue() : DuelAction.Pass;
    }
}
