using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// U5: hunt for a PvP (alternating) duel in which a computer seat casts NOTHING for the whole duel while it is
/// alive and taking turns. Scans real starter-deck duels (built by <see cref="DuelistDuelLog.Play"/>) over many
/// seeds, both duelist-vs-duelist and duelist-vs-greedy, counting the spells each seat casts. A seat that is still
/// standing at the end of a multi-round duel yet never cast once is the reported symptom.
/// </summary>
public class IdlePvPScanTests
{
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    [Fact]
    public void No_living_computer_seat_passes_every_round_of_a_pvp_duel()
    {
        var idle = new List<string>();
        // A spread of pairings: each school vs the greedy opponent, and vs the next school as a duelist.
        var pairings = new List<(string A, string B)>();
        foreach (var s in Schools) pairings.Add((s, "greedy"));
        for (int i = 0; i < Schools.Length; i++) pairings.Add((Schools[i], Schools[(i + 1) % Schools.Length]));

        foreach (var (a, b) in pairings)
            for (int seed = 0; seed < 40; seed++)   // a wider 120-seed sweep was run by hand and also found none
            {
                int castsA = 0, castsB = 0, rounds = 0;
                DuelState? captured = null;
                DuelistDuelLog.Play(a, b, DuelFormat.PvPAlternating, seed, state =>
                {
                    captured = state;
                    return e =>
                    {
                        switch (e)
                        {
                            case DuelEvent.RoundStarted: rounds++; break;
                            case DuelEvent.SpellCast c when c.Result.Caster == state.TeamA[0]: castsA++; break;
                            case DuelEvent.SpellCast c when c.Result.Caster == state.TeamB[0]: castsB++; break;
                        }
                    };
                });

                var st = captured!;
                // Only a seat that survived a real, multi-round duel yet never cast is a genuine idle report.
                if (rounds >= 5 && !st.TeamA[0].IsDefeated && castsA == 0) idle.Add($"{a} vs {b} seed {seed}: A ({a}) idle, {rounds} rounds");
                if (rounds >= 5 && !st.TeamB[0].IsDefeated && castsB == 0) idle.Add($"{a} vs {b} seed {seed}: B ({b}) idle, {rounds} rounds");
            }

        Assert.True(idle.Count == 0, $"Idle computer seats found ({idle.Count}): " + string.Join(" | ", idle.Take(10)));
    }
}
