using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// E1/U30 engine setup step S2b: a combatant with <see cref="Combatant.ExtraStartingPips"/> &gt; 0 gains that many pips
/// AFTER the PvP second-side pip (S2) and BEFORE the opening hands (S3), each one a <c>GeneratePip</c> that rolls for
/// power like a round pip. Every expected roll is worked out by hand and driven by <see cref="ScriptedRandom"/>, which
/// throws when it runs out — so an extra or missing roll is caught. The CONTROL proves a seat left at 0 consumes NO
/// roll (a non-ambush duel is byte-identical), and that granting the extra pips unconditionally breaks that.
/// </summary>
public class ExtraStartingPipsTests
{
    private const string Fire = "fire";
    private const string Ice = "ice";

    private sealed class PassController : IDuelController
    {
        public static readonly PassController Instance = new();
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    [Fact]
    public void S2b_grants_the_extra_pips_in_the_pinned_position_each_rolling_for_power()
    {
        // Player has a 0.5 power-pip chance and 2 extra starting pips; the opponent has chance 0 (plain, no roll) and none.
        // Both are cardless, so the opening hands (S3) draw nothing and PvE adds no S2 pip. The rolls, in order, are:
        //   S2b pip 1: 0.10 < 0.5 -> POWER   | S2b pip 2: 0.90 >= 0.5 -> PLAIN   (the two extra pips, during setup)
        //   round-1 R1: 0.40 < 0.5 -> POWER  (the ordinary first-round pip)
        // => after setup the player holds 2 pips (1 power, 1 plain) BEFORE round 1; after round 1, 3 pips (2 power, 1 plain).
        var player = new Combatant("Pyra", Fire, 500, startingPips: 0, powerPipChance: 0.5);
        player.GrantStartingPips(2);
        var foe = new Combatant("Vexa", Ice, 500, startingPips: 0, powerPipChance: 0.0);
        var duel = new DuelState(new[] { player }, new[] { foe });

        int pipsAtRoundStart = -1, powerAtRoundStart = -1, pipGainedBeforeRound = 0;
        bool roundStarted = false;
        var rng = new ScriptedRandom(0.10, 0.90, 0.40);
        var outcome = new DuelEngine(rng).Run(duel, new Dictionary<Combatant, IDuelController>
        {
            [player] = PassController.Instance,
            [foe] = PassController.Instance,
        }, maxRounds: 1, startingTeam: 0, onEvent: e =>
        {
            if (e is DuelEvent.PipGained g && !roundStarted && g.Combatant == player) pipGainedBeforeRound++;
            if (e is DuelEvent.RoundStarted && !roundStarted)
            {
                roundStarted = true;
                pipsAtRoundStart = player.Pips.Count;
                powerAtRoundStart = player.Pips.PowerPips;
            }
        });

        // The two extra pips were granted DURING setup (before round 1): 2 pips, 1 of them power, already in hand at round start.
        Assert.Equal(2, pipGainedBeforeRound);
        Assert.Equal(2, pipsAtRoundStart);
        Assert.Equal(1, powerAtRoundStart);
        // After the whole first round: the two extra (1 power, 1 plain) plus the round pip (power).
        Assert.True(outcome.DrawByRoundLimit);
        Assert.Equal(3, player.Pips.Count);
        Assert.Equal(2, player.Pips.PowerPips);
        Assert.Equal(1, player.Pips.PlainPips);
        Assert.Equal(0, rng.Remaining);            // exactly 3 rolls: 2 for S2b, 1 for R1 — no more, no fewer
        // The opponent got no extra pip (it was left at 0) and only its plain round pip.
        Assert.Equal(1, foe.Pips.Count);
        Assert.Equal(0, foe.Pips.PowerPips);
    }

    [Fact]
    public void CONTROL_zero_extra_pips_consumes_no_setup_roll_and_granting_one_to_everyone_breaks_it()
    {
        // Baseline: BOTH seats at ExtraStartingPips 0 (every non-ambush duel). Setup rolls NOTHING; the only rolls in one
        // round are the two power-pip rolls of R1 (both chance 0.5). A 2-value script is consumed exactly, and NO PipGained
        // is emitted before round 1 — proof the setup step is a no-op when nobody is granted extra pips.
        static (Combatant P, Combatant F, DuelState D) Fresh()
        {
            var p = new Combatant("Pyra", Fire, 500, startingPips: 0, powerPipChance: 0.5);
            var f = new Combatant("Vexa", Ice, 500, startingPips: 0, powerPipChance: 0.5);
            return (p, f, new DuelState(new[] { p }, new[] { f }));
        }

        var (p0, f0, d0) = Fresh();
        int gainedBeforeRound = 0;
        bool started = false;
        var rng = new ScriptedRandom(0.40, 0.60);
        new DuelEngine(rng).Run(d0, new Dictionary<Combatant, IDuelController>
        {
            [p0] = PassController.Instance,
            [f0] = PassController.Instance,
        }, maxRounds: 1, startingTeam: 0, onEvent: e =>
        {
            if (e is DuelEvent.RoundStarted) started = true;
            if (e is DuelEvent.PipGained && !started) gainedBeforeRound++;
        });
        Assert.Equal(0, gainedBeforeRound);        // setup gained nobody a pip
        Assert.Equal(0, rng.Remaining);            // exactly the two R1 rolls, nothing extra

        // CONTROL goes RED under the unconditional-grant bug: granting 1 extra pip to EVERYONE adds two S2b rolls, so the
        // same tight 2-value script now runs out mid-setup. (This is exactly what would happen if S2b ignored the per-seat value.)
        var (p1, f1, d1) = Fresh();
        p1.GrantStartingPips(1);
        f1.GrantStartingPips(1);
        var tight = new ScriptedRandom(0.40, 0.60);
        Assert.Throws<InvalidOperationException>(() => new DuelEngine(tight).Run(d1, new Dictionary<Combatant, IDuelController>
        {
            [p1] = PassController.Instance,
            [f1] = PassController.Instance,
        }, maxRounds: 1, startingTeam: 0));
    }
}
