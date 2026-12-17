using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using Xunit.Abstractions;

namespace ArcanaDuel.Tests;

/// <summary>
/// Task 2.4 measurement of <see cref="HardAiController"/>: computer against computer, N against N, on the shipped
/// level-50 decks. MEASURE ONLY: nothing here tunes anything. Everything is seeded and deterministic (no clock decides
/// a duel).
///
/// <para><b>Protocol.</b> One duel per seed, seeds ARCANA_SEED.. (default 0) for ARCANA_HARD_N duels per cell (default
/// 280, a multiple of 14 so every school rotation meets both starting sides equally). Team A is the controller under
/// test. The starting side alternates with the seed (<c>seed % 2</c>), so each side goes first (and, in PvP, takes the
/// second-side extra pip) on exactly half the seeds. Round cap <see cref="DuelistDuelLog.RoundCap"/>; a duel that does
/// not finish by then is a draw. Both teams hold the SAME wizards with the SAME decks, slot for slot (slot k is school
/// <c>(seed + k) % 7</c>, so every school is met), and a controller is the ONLY difference. A controller is built per
/// slot, as the game builds them, and Hard learns in-fight through the engine's watcher wrap.</para>
///
/// <para>The sweep runs only with ARCANA_MEASURE=1 (ARCANA_MEASURE_OUT names the file, default the temp folder), so
/// the normal suite stays fast; only <see cref="Every_size_and_format_plays_to_an_end_with_every_seat"/> runs always.</para>
/// </summary>
public class HardMeasurementTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
    private static readonly (string Name, DuelFormat Format)[] Formats = { ("PvE", DuelFormat.PvE), ("PvP", DuelFormat.PvPAlternating) };
    private static readonly int[] Sizes = { 1, 2, 4 };

    private readonly ITestOutputHelper _out;
    public HardMeasurementTests(ITestOutputHelper output) => _out = output;

    // ---- the harness ------------------------------------------------------------------------------

    /// <summary>Makes the controller of one seat. <paramref name="schools"/> are the wizards of the team, slot by slot.</summary>
    private delegate IDuelController Seat(DuelState state, string school, string[] schools);

    /// <summary>What one team did over a duel: turns it passed (any reason), spells that landed (and how many of those did no damage),
    /// damage it dealt, and how many of its own wizards were knocked out.</summary>
    private sealed class TeamTally { public int Passes, Casts, Support, Damage, Down; }

    private sealed record Played(DuelState State, DuelOutcome Outcome, IReadOnlyDictionary<Combatant, IDuelController> Controllers,
        TeamTally A, TeamTally B)
    {
        /// <summary>Who won, how long it took and what was left standing: two runs are the same duel when this matches.</summary>
        public string Signature =>
            $"{(Outcome.Winner is null ? "-" : Outcome.Winner == State.TeamA ? "A" : "B")}/{Outcome.Rounds}/" +
            string.Join(",", State.TeamA.Concat(State.TeamB).Select(c => c.Health));
    }

    private static string[] SchoolsFor(int size, int seed) =>
        Enumerable.Range(0, size).Select(k => Schools[(seed + k) % Schools.Length]).ToArray();

    private static List<Spell> Candidates(string school) =>
        DuelistDuelLog.CharFor(school).Build.Deck!.Cards.Select(c => Pack.Spell(c.SpellId)).ToList();

    /// <summary>Plays one N-against-N duel. A null seat keeps the controller the game builds for a computer wizard (Medium).</summary>
    private static Played Play(int size, DuelFormat format, int seed, Seat? seatA, Seat? seatB)
    {
        string[] schools = SchoolsFor(size, seed);
        EncounterSlot[] Team() =>
            schools.Select(s => new EncounterSlot(DuelistDuelLog.CharFor(s).Id, ControllerKind.Ai) { Wizard = true }).ToArray();
        var encounter = new EncounterDef($"h.{size}.{seed}", "hard measurement", Team(), Team()) { Format = format };
        var (state, built) = EncounterBuilder.Build(Pack, encounter);

        var controllers = new Dictionary<Combatant, IDuelController>(built);
        for (int k = 0; k < size; k++)
        {
            if (seatA is not null) controllers[state.TeamA[k]] = seatA(state, schools[k], schools);
            if (seatB is not null) controllers[state.TeamB[k]] = seatB(state, schools[k], schools);
        }
        var (a, b) = (new TeamTally(), new TeamTally());
        TeamTally Of(Combatant c) => state.TeamA.Contains(c) ? a : b;
        var outcome = new DuelEngine(new SeededRandom(seed)).Run(state, controllers, DuelistDuelLog.RoundCap, format, seed % 2, e =>
        {
            if (e is DuelEvent.Passed p) Of(p.Combatant).Passes++;
            else if (e is DuelEvent.SpellCast { Result: { Landed: true } r })
            {
                var t = Of(r.Caster);
                t.Casts++;
                t.Damage += r.TotalDamage;
                if (r.TotalDamage <= 0) t.Support++;
            }
            else if (e is DuelEvent.Defeated d && d.Combatant.AsMinion is null) Of(d.Combatant).Down++;
        });
        return new Played(state, outcome, controllers, a, b);
    }

    private static readonly Seat Medium = (_, school, _) => new DuelistAiController(Candidates(school));
    private static readonly Seat HardNoPrior = (_, school, _) => new HardAiController(Candidates(school));
    private static Seat HardWithPriors(IReadOnlyDictionary<string, HabitPrior> bySchool) => (state, school, schools) =>
        new HardAiController(Candidates(school),
            state.TeamB.Select((c, k) => (c, k)).ToDictionary(p => p.c, p => bySchool[schools[p.k]]));
    private static readonly Seat Fixed = (_, _, _) => new FixedHabitController();

    /// <summary>
    /// The scripted fixed-habit player: whatever happens it casts its biggest attack it can pay for, at the first enemy
    /// still standing, and passes when it cannot. It never shields, heals, blades, discards or draws treasure, so what a
    /// past fight would show of it (its school, how many pips it hits with) is exactly what it does in every fight.
    /// </summary>
    private sealed class FixedHabitController : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;

        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards)
        {
            var foes = DuelState.Heeding(duel.EnemiesOf(actor).Where(c => c.AsMinion is null && !c.IsDefeated).ToArray());
            if (foes.Count == 0 || cards is null) return DuelAction.Pass;
            var attacks = cards.Hand
                .Where(c => c.IsCastable && c.Spell.IsDamaging && c.Spell.PipValue > 0
                            && c.Spell.Mode is TargetMode.SingleEnemy or TargetMode.AllEnemies
                            && actor.Pips.CanAfford(c.Spell) && duel.IsUsable(actor, c.Spell))
                .OrderByDescending(c => c.Spell.PipValue)                  // stable: ties keep hand order
                .FirstOrDefault();
            return attacks is null ? DuelAction.Pass
                : DuelAction.Cast(attacks, attacks.Spell.Mode == TargetMode.AllEnemies ? null : foes[0]);
        }
    }

    // ---- one cell -----------------------------------------------------------------------------------

    private readonly record struct CellResult(int N, int Wins, int Losses, int Draws, double AvgRounds, string[] Signatures,
        double[] PassesPerDuel, double[] CastsPerDuel, double[] DamagePerDuel, double[] SupportPerDuel, double[] DownPerDuel)
    {
        /// <summary>Team A then Team B: passes, landed casts and damage per duel.</summary>
        public string Tally => $"A pass {PassesPerDuel[0]:F1} cast {CastsPerDuel[0]:F1} (no-dmg {SupportPerDuel[0]:F1}) dmg {DamagePerDuel[0]:F0} lost {DownPerDuel[0]:F1} | B pass {PassesPerDuel[1]:F1} cast {CastsPerDuel[1]:F1} (no-dmg {SupportPerDuel[1]:F1}) dmg {DamagePerDuel[1]:F0} lost {DownPerDuel[1]:F1}";
        public double WinPct => 100.0 * Wins / N;
        public double LossPct => 100.0 * Losses / N;
        public double DrawPct => 100.0 * Draws / N;
    }

    /// <summary>Team A's wins, losses and draws over <paramref name="n"/> seeds, in parallel (each duel is its own state).</summary>
    private static CellResult Cell(int size, DuelFormat format, int firstSeed, int n, Seat seatA, Seat seatB)
    {
        int wins = 0, losses = 0, draws = 0; long rounds = 0;
        var tally = new long[10];   // passes, casts, damage, no-damage casts, wizards lost; each A then B
        var signatures = new string[n];
        Parallel.For(0, n, i =>
        {
            var p = Play(size, format, firstSeed + i, seatA, seatB);
            if (p.Outcome.Winner is null) Interlocked.Increment(ref draws);
            else if (p.Outcome.Winner == p.State.TeamA) Interlocked.Increment(ref wins);
            else Interlocked.Increment(ref losses);
            Interlocked.Add(ref rounds, p.Outcome.Rounds);
            signatures[i] = p.Signature;
            Interlocked.Add(ref tally[0], p.A.Passes); Interlocked.Add(ref tally[1], p.B.Passes);
            Interlocked.Add(ref tally[2], p.A.Casts); Interlocked.Add(ref tally[3], p.B.Casts);
            Interlocked.Add(ref tally[4], p.A.Damage); Interlocked.Add(ref tally[5], p.B.Damage);
            Interlocked.Add(ref tally[6], p.A.Support); Interlocked.Add(ref tally[7], p.B.Support);
            Interlocked.Add(ref tally[8], p.A.Down); Interlocked.Add(ref tally[9], p.B.Down);
        });
        double Per(int k) => (double)tally[k] / n;
        return new CellResult(n, wins, losses, draws, (double)rounds / n, signatures,
            new[] { Per(0), Per(1) }, new[] { Per(2), Per(3) }, new[] { Per(4), Per(5) }, new[] { Per(6), Per(7) }, new[] { Per(8), Per(9) });
    }

    /// <summary>The prior a past fight would leave of the fixed player of each school: Hard (no prior) plays it five times in
    /// 1 against 1 PvE on seeds well away from the sweep's, and what Hard's own model saw is what the player page would save.</summary>
    private static IReadOnlyDictionary<string, HabitPrior> PastFightPriors()
    {
        var priors = new Dictionary<string, HabitPrior>();
        foreach (string school in Schools)
        {
            var seen = HabitCounts.None;
            for (int seed = 1_000_000; seed < 1_000_005; seed++)
            {
                var p = Play(1, DuelFormat.PvE, seed + Array.IndexOf(Schools, school) - seed % Schools.Length, HardNoPrior, Fixed);
                var hard = (HardAiController)p.Controllers[p.State.TeamA[0]];
                foreach (var counts in hard.Learned().Where(l => l.Key == p.State.TeamB[0]).Select(l => l.Value))
                    seen = seen.Plus(counts);
            }
            priors[school] = seen.ToPrior();
        }
        return priors;
    }

    // ---- the tests ------------------------------------------------------------------------------------

    [Fact]
    public void Every_size_and_format_plays_to_an_end_with_every_seat()
    {
        // The fast gate of the normal run: one seed of every size, format and seating terminates, and a duel is repeatable (checked up to 2v2).
        foreach (int size in Sizes)
            foreach (var (name, fmt) in Formats)
                foreach (int seed in new[] { 0 })
                {
                    foreach (var (a, b) in new[] { (HardNoPrior, Medium), (Medium, Medium), (HardNoPrior, Fixed) })
                    {
                        var p = Play(size, fmt, seed, a, b);
                        Assert.True(p.Outcome.HasWinner || p.Outcome.DrawByRoundLimit, $"{size}v{size} {name} seed {seed} did not terminate");
                    }
                    if (size <= 2) Assert.Equal(Play(size, fmt, seed, HardNoPrior, Medium).Signature, Play(size, fmt, seed, HardNoPrior, Medium).Signature);
                }
    }

    // ---- the sweep: one test per section and size, so none runs near the 5-minute hang limit (tests/hang.runsettings) ----

    private static readonly object FileLock = new();
    private static bool _gated => Environment.GetEnvironmentVariable("ARCANA_MEASURE") != "1";
    private static int N => int.Parse(Environment.GetEnvironmentVariable("ARCANA_HARD_N") ?? "280");
    private static int First => int.Parse(Environment.GetEnvironmentVariable("ARCANA_SEED") ?? "0");

    /// <summary>Prints the section and appends it to ARCANA_MEASURE_OUT (default the temp folder), so the numbers survive a failure.</summary>
    private void Emit(string section)
    {
        string path = Environment.GetEnvironmentVariable("ARCANA_MEASURE_OUT") ?? Path.Combine(Path.GetTempPath(), "hard-measurement.txt");
        lock (FileLock) File.AppendAllText(path, section + Environment.NewLine);
        _out.WriteLine(section);
    }

    private static string Header(string title) =>
        $"== {title}  N={N}/cell  seeds {First}..{First + N - 1}  roundCap={DuelistDuelLog.RoundCap}\n" +
        "   TeamA = controller under test; startingTeam = seed%2 (alternates); same wizards+decks both teams, slot k school = (seed+k)%7;\n" +
        "   PvP: the side going second gets the extra pip. win/loss/draw % are Team A's.";

    private const string Columns = "size  fmt    seeds   win%  loss%  draw%  avgRounds  per duel: passes / landed casts (of which no-damage) / damage dealt / own wizards lost";

    private static string Row(int size, string name, CellResult r, string verdict = "") =>
        $"{size}v{size}  {name,-5} {r.N,6} {r.WinPct,6:F1} {r.LossPct,6:F1} {r.DrawPct,6:F1} {r.AvgRounds,10:F2}  {verdict}{r.Tally}";

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Sweep_Hard_vs_Medium(int size)
    {
        if (_gated) return;   // the normal suite skips the heavy sweep
        var sb = new StringBuilder(Header($"HARD (A) vs MEDIUM (B), {size}v{size}   [H-q5 bar: Hard >= 55% win in each size, never < 50%]")).AppendLine().AppendLine(Columns);
        foreach (var (name, fmt) in Formats)
        {
            var r = Cell(size, fmt, First, N, HardNoPrior, Medium);
            sb.AppendLine(Row(size, name, r, (r.WinPct >= 55.0 ? "PASS " : r.WinPct >= 50.0 ? "FAIL<55 " : "FAIL<50 ")));
        }
        Emit(sb.ToString());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Sweep_Medium_vs_Medium_baseline(int size)
    {
        if (_gated) return;
        var sb = new StringBuilder(Header($"MEDIUM (A) vs MEDIUM (B), {size}v{size}   [harness fairness baseline: ~50% expected]")).AppendLine().AppendLine(Columns);
        foreach (var (name, fmt) in Formats)
            sb.AppendLine(Row(size, name, Cell(size, fmt, First, N, Medium, Medium)));
        Emit(sb.ToString());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Sweep_control_seats_swapped(int size)
    {
        // If Hard really is weaker or stronger, its share must follow it to the other seat; if it does not, the harness favours a seat.
        if (_gated) return;
        var sb = new StringBuilder(Header($"CONTROL: MEDIUM (A) vs HARD (B), {size}v{size}   [seats swapped; Hard is Team B, so Hard win% = loss% below]")).AppendLine().AppendLine(Columns);
        foreach (var (name, fmt) in Formats)
            sb.AppendLine(Row(size, name, Cell(size, fmt, First, N, Medium, HardNoPrior)));
        Emit(sb.ToString());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Sweep_memory_Hard_vs_fixed_habit(int size)
    {
        if (_gated) return;
        var priors = PastFightPriors();
        var sb = new StringBuilder(Header($"MEMORY: HARD (A) vs FIXED-HABIT player (B), {size}v{size}   [B: biggest affordable attack, first enemy, never defends]")).AppendLine();
        sb.AppendLine("   Prior from a past fight (Hard x5 vs the fixed player, 1v1 PvE, seeds 1000000+), by school:");
        foreach (var (school, p) in priors)
            sb.AppendLine($"     {school,-8} favourites [{string.Join(",", p.FavouriteSchools)}]  avgPips {p.AvgPipsBeforeBigHit:F2}  dmg/pip {p.AvgDamagePerPip:F2}  shield {p.ShieldFrequency:F2} heal {p.HealFrequency:F2} blade {p.BladeFrequency:F2}");
        sb.AppendLine("size  fmt    seeds  no-prior win%  with-prior win%  draw% (no/with)  duels that differ (signature)  | Medium (A) vs same player, win% (reference)");
        var withPrior = HardWithPriors(priors);
        foreach (var (name, fmt) in Formats)
        {
            var without = Cell(size, fmt, First, N, HardNoPrior, Fixed);
            var with = Cell(size, fmt, First, N, withPrior, Fixed);
            int differ = without.Signatures.Zip(with.Signatures).Count(z => z.First != z.Second);
            var medium = Cell(size, fmt, First, N, Medium, Fixed);
            sb.AppendLine($"{size}v{size}  {name,-5} {N,6} {without.WinPct,13:F1} {with.WinPct,16:F1}   {without.DrawPct,5:F1}/{with.DrawPct,-5:F1}      {differ}/{N}                          | {medium.WinPct:F1}");
        }
        Emit(sb.ToString());
    }
}
