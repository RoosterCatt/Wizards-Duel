using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// [user 2026-12-18] What an enemy of a lone player's ambush gets: less health from the start (<see cref="Combatant.WeakenTo"/>) and a pip only every other round (<see cref="Combatant.SlowPips"/>).
/// The rolls are worked out by hand and driven by <see cref="ScriptedRandom"/>, which throws when it runs out, so an extra or a missing roll is caught.
/// </summary>
public class AmbushEaseTests
{
    private sealed class PassController : IDuelController
    {
        public static readonly PassController Instance = new();
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    private static (Combatant Player, Combatant Foe, ScriptedRandom Dice) Play(bool slow, int rounds, params double[] rolls)
    {
        var player = new Combatant("Pyra", "fire", 500, startingPips: 0, powerPipChance: 0.0);      // chance 0: a plain pip, no roll
        var foe = new Combatant("Vexa", "ice", 500, startingPips: 0, powerPipChance: 0.5) { SlowPips = slow };
        var dice = new ScriptedRandom(rolls);
        new DuelEngine(dice).Run(new DuelState(new[] { player }, new[] { foe }),
            new Dictionary<Combatant, IDuelController> { [player] = PassController.Instance, [foe] = PassController.Instance }, maxRounds: rounds, startingTeam: 0);
        return (player, foe, dice);
    }

    [Fact]
    public void A_slow_enemy_gains_a_pip_in_rounds_1_and_3_only_and_rolls_nothing_in_between()
    {
        // Five rounds would be 1, 3, 5. Four rounds: round 1 rolls 0.10 (< 0.5, power), round 2 nothing, round 3 rolls 0.90 (plain), round 4 nothing.
        var (player, foe, dice) = Play(slow: true, rounds: 4, 0.10, 0.90);
        Assert.Equal(2, foe.Pips.Count);
        Assert.Equal(1, foe.Pips.PowerPips);
        Assert.Equal(4, player.Pips.Count);         // the player gains one every round
        Assert.Equal(0, dice.Remaining);

        // CONTROL: the same four rounds without it take four rolls and give four pips.
        var (_, quick, all) = Play(slow: false, rounds: 4, 0.10, 0.90, 0.10, 0.90);
        Assert.Equal(4, quick.Pips.Count);
        Assert.Equal(0, all.Remaining);
    }

    [Theory]
    [InlineData(495, 60, 297)]      // 297.0
    [InlineData(495, 40, 198)]
    [InlineData(55, 50, 28)]        // 27.5 rounds away from zero
    [InlineData(1, 40, 1)]          // never below 1
    [InlineData(495, 100, 495)]     // control: the full share changes nothing
    public void A_weakened_wizard_starts_full_at_its_lower_maximum(int full, int percent, int expected)
    {
        var foe = new Combatant("Vexa", "ice", full);
        foe.WeakenTo(percent);
        Assert.Equal((expected, expected), (foe.Health, foe.MaxHealth));
    }
}
