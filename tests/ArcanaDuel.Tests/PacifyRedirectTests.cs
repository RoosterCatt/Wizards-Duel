using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// U16: a computer wizard must not attack an enemy wizard that has been pacified (Threat &lt; 0) while that
/// wizard's own living minion still stands — it must redirect to the minion. Both wizard AIs filter minions
/// out of their enemy list before <see cref="DuelState.Heeding"/>, so without the fix the heed falls through
/// to the pacified wizard. These tests build the minion with a real summon cast through the engine and set
/// the pacify with a real <see cref="ThreatEffect"/>, then query the two controllers' single-target pick
/// directly (the pick is pure, so it consumes no rolls).
/// </summary>
public class PacifyRedirectTests
{
    private static readonly Spell Kill = new("kill", "kill", "fire", 0, 1.0, new DamageEffect(5000));
    private static readonly Spell Summon = new("summon", "summon", "fire", 0, 1.0, TargetMode.Self, new[] { new SummonEffect(new[] { Pal }) });
    private static readonly Spell Pacify = new("pacify", "pacify", "fire", 0, 1.0, new ThreatEffect(-9));
    private static readonly Spell Reserve = new("reserve", "reserve", "fire", 0, 1.0, TargetMode.Self, new[] { new HealEffect(0) });

    /// <summary>A rank-1 minion that only rests (six empty turns), so it stays on the circle and casts nothing during setup.</summary>
    private static MinionKind Pal => new("pal", "Pal", "fire", 1, new IReadOnlyList<MinionStep>[]
    {
        new[] { new MinionStep([]), new MinionStep([]), new MinionStep([]), new MinionStep([]), new MinionStep([]), new MinionStep([]) },
    });

    /// <summary>Builds a computer wizard (team A) facing a player wizard (team B) who summons a minion and, when
    /// <paramref name="pacify"/>, pacifies itself — all through the real engine. Returns the live state after setup
    /// with the computer still to act, plus the pacifier and its minion.</summary>
    private static (DuelState State, Combatant Foe, Combatant Pacifier, Combatant Minion) Setup(bool pacify)
    {
        var foe = new Combatant("foe", "fire", 1000, startingPips: 7);
        var player = new Combatant("player", "fire", 1000, startingPips: 7,
            cards: new CardPiles([Summon, Pacify], [Reserve], 1));
        var state = new DuelState([foe], [player]);

        var who = new Dictionary<Combatant, IDuelController>
        {
            [foe] = new W3Kit.Play(),                                                   // passes every round
            [player] = new W3Kit.Play(W3Kit.Cast("summon"), pacify ? W3Kit.Cast("pacify") : W3Kit.Pass),
        };
        // AlwaysHit never runs out, so the summon/pip rolls of setup are not hand-counted here (the pick under test rolls nothing).
        new DuelEngine(ScriptedRandom.AlwaysHit).Run(state, who, maxRounds: 2, DuelFormat.PvE, 0);

        var minion = Assert.Single(state.TeamB, c => c.AsMinion is not null);
        Assert.False(minion.AsMinion!.Arriving);                                        // present and actable
        Assert.Equal(pacify ? -9 : 0, player.Threat);                                   // pacify set through the real effect
        return (state, foe, player, minion);
    }

    [Fact]
    public void A_pacified_wizards_living_minion_is_what_the_greedy_computer_attacks()
    {
        var (state, foe, _, minion) = Setup(pacify: true);
        var action = new GreedyAiController([Kill]).SelectAction(state, foe);
        Assert.Same(minion, action.Target);
    }

    [Fact]
    public void A_pacified_wizards_living_minion_is_what_the_duelist_computer_attacks()
    {
        var (state, foe, _, minion) = Setup(pacify: true);
        var action = new DuelistAiController([Kill]).SelectAction(state, foe, null);
        Assert.Same(minion, action.Target);
    }

    /// <summary>Control: with nobody pacified the computer still attacks the WIZARD, not the minion — proof the fix
    /// did not make the AI start attacking minions in general. It also re-asserts the pacify redirect, so removing the
    /// redirect turns this test red both ways (verified: reverting PacifyRedirected to return enemyWizards makes the
    /// pacify half fail; keeping the old minion filter but forcing a redirect would make the no-pacify half fail).</summary>
    [Fact]
    public void Control_no_pacify_targets_the_wizard_pacify_targets_the_minion_for_both_ais()
    {
        // No pacify: both AIs target the wizard, never the minion (normal behaviour preserved).
        var (plain, pFoe, pWiz, pMin) = Setup(pacify: false);
        var greedyPlain = new GreedyAiController([Kill]).SelectAction(plain, pFoe);
        var duelistPlain = new DuelistAiController([Kill]).SelectAction(plain, pFoe, null);
        Assert.Same(pWiz, greedyPlain.Target);
        Assert.Same(pWiz, duelistPlain.Target);
        Assert.NotSame(pMin, greedyPlain.Target);
        Assert.NotSame(pMin, duelistPlain.Target);

        // Pacify: both AIs redirect to the minion.
        var (pac, qFoe, _, qMin) = Setup(pacify: true);
        Assert.Same(qMin, new GreedyAiController([Kill]).SelectAction(pac, qFoe).Target);
        Assert.Same(qMin, new DuelistAiController([Kill]).SelectAction(pac, qFoe, null).Target);
    }
}
