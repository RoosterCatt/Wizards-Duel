using System.Diagnostics;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using Xunit.Abstractions;

namespace ArcanaDuel.Tests;

/// <summary>
/// Phase 5 section-6 measurement for <see cref="DuelistAiController"/>, run against the shipped level-50
/// decks. Everything is seeded and deterministic.
///
/// <para><b>Protocol.</b> One duel per seed, 1000 seeds from ARCANA_SEED (default 0). The duelist always holds
/// Team A; the starting side alternates with the seed so each side goes first (and, in PvP, takes the second-side
/// extra pip) on exactly half the seeds. Round cap 50; a duel that does not finish by then is a draw. Both sides
/// draw a real hand from the SAME deck, so the only difference in table (a) is the controller.</para>
///
/// <para>The sweep runs only with ARCANA_MEASURE=1. ARCANA_MEASURE_OUT names the file to write (default: the temp
/// folder); ARCANA_MEASURE_PAIRS=0 leaves table (b) out. The always-on
/// <see cref="Every_ordered_school_pair_plays_to_an_end_in_both_formats"/> is the fast gate of the normal run.</para>
/// </summary>
public class DuelistMeasurementTests
{
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
    private static readonly DuelFormat[] Formats = { DuelFormat.PvE, DuelFormat.PvPAlternating };

    private readonly ITestOutputHelper _out;
    public DuelistMeasurementTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void Every_ordered_school_pair_plays_to_an_end_in_both_formats()
    {
        int draws = 0, total = 0;
        foreach (var fmt in Formats)
            foreach (var a in Schools)
                foreach (var b in Schools)
                {
                    var outcome = DuelistDuelLog.Play(a, b, fmt, seed: 0).Outcome;
                    total++;
                    // Every pair reaches a terminal state (a winner, or a round-limit draw — never a hang/throw).
                    Assert.True(outcome.HasWinner || outcome.DrawByRoundLimit, $"{a} vs {b} [{fmt}] did not terminate");
                    if (!outcome.HasWinner) draws++;
                }
        // Stalemates are rare (two heal-mirror decks can draw); a mass stall would be a regression.
        Assert.True(draws <= 8, $"{draws}/{total} ordered school-pair duels drew by the round limit (expected few)");
    }

    /// <summary>Wins, losses and draws of Team A, and the rounds of all duels.</summary>
    private static (int Wins, int Losses, int Draws, double AvgRounds) Cell(string a, string b, DuelFormat fmt, int firstSeed, int n)
    {
        int wins = 0, losses = 0, draws = 0; long rounds = 0;
        Parallel.For(firstSeed, firstSeed + n, seed =>
        {
            var (state, outcome) = DuelistDuelLog.Play(a, b, fmt, seed);
            if (outcome.Winner is null) Interlocked.Increment(ref draws);
            else if (outcome.Winner == state.TeamA) Interlocked.Increment(ref wins);
            else Interlocked.Increment(ref losses);
            Interlocked.Add(ref rounds, outcome.Rounds);
        });
        return (wins, losses, draws, (double)rounds / n);
    }

    private sealed class Timed(IDuelController inner, List<double> milliseconds) : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => inner.SelectAction(duel, actor);

        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
        {
            long start = Stopwatch.GetTimestamp();
            var action = inner.SelectAction(duel, actor, cards);
            milliseconds.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            return action;
        }
    }

    private static string Summary(List<double> times)
    {
        times.Sort();
        return $"{times.Count} decisions, average {times.Average():F3} ms, 99% under {times[times.Count * 99 / 100]:F3} ms, longest {times[^1]:F1} ms";
    }

    private static void FourAgainstFour(int seed, List<double> times)
    {
        EncounterSlot[] Team(params string[] schools) =>
            schools.Select(s => new EncounterSlot(DuelistDuelLog.CharFor(s).Id, ControllerKind.Ai) { Wizard = true }).ToArray();
        var encounter = new EncounterDef("m.teams", "teams", Team("fire", "ice", "storm", "myth"), Team("life", "death", "balance", "fire"));
        var (state, built) = EncounterBuilder.Build(SampleContent.StarterPack, encounter);
        var timed = built.ToDictionary(p => p.Key, p => (IDuelController)new Timed(p.Value, times));
        new DuelEngine(new SeededRandom(seed)).Run(state, timed, DuelistDuelLog.RoundCap, encounter.Format, seed % 2);
    }

    [Fact]
    public void Measurement_sweep_vs_greedy_and_school_pairs()
    {
        if (Environment.GetEnvironmentVariable("ARCANA_MEASURE") != "1")
            return;   // gated: the normal suite skips the heavy sweep

        const int n = 1000;
        int first = int.Parse(Environment.GetEnvironmentVariable("ARCANA_SEED") ?? "0");
        string path = Environment.GetEnvironmentVariable("ARCANA_MEASURE_OUT") ?? Path.Combine(Path.GetTempPath(), "duelist-measurement.txt");
        var sb = new StringBuilder();
        sb.AppendLine($"ArcanaDuel duelist measurement  N={n}/cell  seeds {first}..{first + n - 1}  roundCap={DuelistDuelLog.RoundCap}");
        sb.AppendLine("Protocol: duelist=TeamA; startingTeam=seed%2 (alternates); same deck both sides.");
        sb.AppendLine();

        // ---- (a) duelist vs greedy, same deck both sides --------------------------------------
        int grandWins = 0, worstWins = n, worstDraws = 0;
        sb.AppendLine("(a) DUELIST vs GREEDY, same wizard/deck both sides");
        sb.AppendLine("fmt            school    win%   loss%   draw%  avgRounds");
        foreach (var fmt in Formats)
        {
            int fmtWins = 0;
            foreach (var school in Schools)
            {
                var c = Cell(school, "greedy", fmt, first, n);
                sb.AppendLine($"{fmt,-14} {school,-8} {100.0 * c.Wins / n,5:F1}  {100.0 * c.Losses / n,6:F1}  {100.0 * c.Draws / n,6:F1}  {c.AvgRounds,9:F2}");
                fmtWins += c.Wins;
                worstWins = Math.Min(worstWins, c.Wins);
                worstDraws = Math.Max(worstDraws, c.Draws);
            }
            grandWins += fmtWins;
            sb.AppendLine($"  {fmt} overall: {100.0 * fmtWins / (n * Schools.Length):F1}%");
        }
        double grandPct = 100.0 * grandWins / (n * Schools.Length * Formats.Length);
        sb.AppendLine($"GRAND overall duelist win%: {grandPct:F1}   worst cell: {100.0 * worstWins / n:F1}%   worst draw%: {100.0 * worstDraws / n:F1}");

        // Decision time, one duel at a time so that nothing else runs.
        var times = new List<double>();
        DuelistDuelLog.Play("fire", "greedy", DuelFormat.PvE, first, wrap: c => new Timed(c, new List<double>()));   // warm up
        foreach (var fmt in Formats)
            foreach (var school in Schools)
                for (int seed = first; seed < first + 20; seed++)
                    DuelistDuelLog.Play(school, "greedy", fmt, seed, wrap: c => new Timed(c, times));
        sb.AppendLine($"Decision time, 1 against 1: {Summary(times)}");
        times.Clear();
        for (int seed = first; seed < first + 20; seed++) FourAgainstFour(seed, times);
        sb.AppendLine($"Decision time, 4 against 4: {Summary(times)}");
        sb.AppendLine();

        // ---- (b) every ordered school pair, duelist both sides (report only) ------------------
        if (Environment.GetEnvironmentVariable("ARCANA_MEASURE_PAIRS") != "0")
            foreach (var fmt in Formats)
            {
                sb.AppendLine($"(b) DUELIST vs DUELIST, TeamA (row) against TeamB (col): win/loss/draw % of TeamA [{fmt}]");
                sb.AppendLine("row\\col " + string.Concat(Schools.Select(b => $"{b,15}")));
                foreach (var a in Schools)
                {
                    sb.Append($"{a,-8}");
                    foreach (var b in Schools)
                    {
                        var c = Cell(a, b, fmt, first, n);
                        sb.Append($"{$"{100.0 * c.Wins / n:F0}/{100.0 * c.Losses / n:F0}/{100.0 * c.Draws / n:F0}",15}");
                    }
                    sb.AppendLine();
                }
                sb.AppendLine();
            }

        File.WriteAllText(path, sb.ToString());
        _out.WriteLine(sb.ToString());

        // ---- targets (assert AFTER writing, so the numbers survive a failure). Average rounds is report only. ----
        Assert.True(grandPct >= 75.0, $"overall duelist win% {grandPct:F1} < 75 (see {path})");
        Assert.True(worstWins >= 0.55 * n, $"worst cell {100.0 * worstWins / n:F1}% < 55 (see {path})");
        Assert.True(worstDraws <= 0.01 * n, $"worst draw rate {100.0 * worstDraws / n:F1}% > 1 (see {path})");
    }
}
