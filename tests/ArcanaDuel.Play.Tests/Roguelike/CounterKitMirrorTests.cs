using System.Collections.Concurrent;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using Xunit.Abstractions;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [P2-counters STEP 3] The ASYMMETRIC mirror guard: the P2-tune mirror (<c>HardMeasurementTests</c>, Hard A vs Medium B on the same wizards and decks, slot for slot,
/// 1v1 / 2v2 / 4v4, PvE and PvP) but with the HARD side's deck KITTED (<see cref="HardCounterKit"/>, size k) and Medium's deck NOT. It is deliberately NOT a symmetric
/// mirror any more: Hard+kit holds a different deck from Medium. Same protocol as the original (round cap 50, starting side = seed % 2, slot k school = (seed + k) % 7,
/// Team A = the controller under test), kit 0 reproduces the original Hard-vs-Medium mirror as the control. Test-only; nothing in src/ changes.
///
/// <para>The kitted deck is put on a COPY of the character (id + ".kit") in a content pack copy, so Team A and Team B can name different decks of the same school
/// through <see cref="EncounterBuilder"/>; Hard's candidates are read off the kitted deck. Runs only with ARCANA_MEASURE=1.</para>
/// </summary>
public sealed class CounterKitMirrorTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
    private const int RoundCap = 50;

    private readonly ITestOutputHelper _out;
    public CounterKitMirrorTests(ITestOutputHelper output) => _out = output;

    private static CharacterDef CharFor(string school) => Pack.Characters.First(c => c.Build.Deck?.Id == $"deck.wizard-{school}");

    private static readonly ConcurrentDictionary<(int Kit, DuelFormat Format), ContentPack> KitPacks = new();

    /// <summary>The pack plus a ".kit" copy of each school's wizard character whose deck carries the kit of size k (at the character's own level, the duel's format).</summary>
    private static ContentPack KitPackFor(int kit, DuelFormat format) => KitPacks.GetOrAdd((kit, format), key =>
        Pack with
        {
            Characters = Pack.Characters.Concat(Schools.Select(CharFor).Select(def =>
                def with { Id = def.Id + ".kit", Build = def.Build with { Deck = HardCounterKit.Apply(Pack, def.Build.Deck!, def.Build.SchoolId, key.Format, def.Build.Level, key.Kit) } })).ToList(),
        });

    private static int CounterCopies(Deck d) => d.Cards.Sum(c => (Pack.AnySpell(c.SpellId) is { } sp && PlayerLikeYardstickTests.IsCounterCard(sp)) ? c.Copies : 0);

    private sealed record Played(DuelState State, DuelOutcome Outcome, int KitCastsA);

    /// <summary>One duel: Team A = Hard on the (kitted, if kit &gt;= 1) wizard deck, Team B = Medium on the plain deck; kit 0 = both plain (the original mirror).</summary>
    private static Played Play(int size, DuelFormat format, int seed, int kit)
    {
        var schools = Enumerable.Range(0, size).Select(k => Schools[(seed + k) % Schools.Length]).ToArray();
        var pack = kit > 0 ? KitPackFor(kit, format) : Pack;
        EncounterSlot[] Team(string suffix) => schools.Select(s => new EncounterSlot(CharFor(s).Id + suffix, ControllerKind.Ai) { Wizard = true }).ToArray();
        var encounter = new EncounterDef($"km.{size}.{seed}", "kit mirror", Team(kit > 0 ? ".kit" : ""), Team("")) { Format = format };
        var (state, built) = EncounterBuilder.Build(pack, encounter);
        var controllers = new Dictionary<Combatant, IDuelController>(built);
        for (int k = 0; k < size; k++)
        {
            var a = state.TeamA[k];
            controllers[a] = new HardAiController(a.Deck!.Cards.Select(c => Pack.Spell(c.SpellId)).ToList());                                    // Hard plays the (kitted) deck it holds
            controllers[state.TeamB[k]] = new DuelistAiController(CharFor(schools[k]).Build.Deck!.Cards.Select(c => Pack.Spell(c.SpellId)).ToList());   // Medium, unkitted
        }
        int kitCasts = 0;
        var outcome = new DuelEngine(new SeededRandom(seed)).Run(state, controllers, RoundCap, format, seed % 2, e =>
        {
            if (e is DuelEvent.SpellCast { Result: { Landed: true } r } && state.TeamA.Contains(r.Caster) && PlayerLikeYardstickTests.IsCounterCard(r.Spell)) Interlocked.Increment(ref kitCasts);
        });
        return new Played(state, outcome, kitCasts);
    }

    private static string Fmt(DuelFormat f) => f == DuelFormat.PvE ? "PvE" : "PvP";

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Kitted_mirror_decks_really_hold_k_more_counters_and_a_kit_changes_the_duel(int size)
    {
        // Fast gate + CONTROL: the Hard side's built deck holds k more counter-card copies than the plain wizard deck (same main-card count), the plain side is untouched,
        // and the kit-0 duel (the original mirror) differs from the kit-4 one on at least one of a few seeds (the signature can see the kit).
        foreach (var format in new[] { DuelFormat.PvE, DuelFormat.PvPAlternating })
            foreach (int k in new[] { 2, 4, 6 })
            {
                var p = Play(size, format, 3, k);
                for (int i = 0; i < size; i++)
                {
                    string school = p.State.TeamA[i].OwnSchoolId;
                    var plain = CharFor(school).Build.Deck!;
                    var kitted = p.State.TeamA[i].Deck!;
                    Assert.Equal(plain.Cards.Sum(c => c.Copies), kitted.Cards.Sum(c => c.Copies));
                    Assert.Equal(k, CounterCopies(kitted) - CounterCopies(plain) + RemovedCounters(plain, kitted));
                    Assert.Equal(CounterCopies(plain), CounterCopies(p.State.TeamB[i].Deck!));
                }
            }
        int differ = Enumerable.Range(0, 6).Count(seed => Signature(Play(size, DuelFormat.PvE, seed, 0)) != Signature(Play(size, DuelFormat.PvE, seed, 4)));
        Assert.True(differ >= 3, $"kit 4 changed only {differ}/6 duels");
    }

    /// <summary>Counter-card copies the kit removed (a non-damaging counter already in the deck can be among the "weakest" cards swapped out).</summary>
    private static int RemovedCounters(Deck before, Deck after)
    {
        var a = after.Cards.ToDictionary(c => c.SpellId, c => c.Copies);
        return before.Cards.Sum(c => (Pack.AnySpell(c.SpellId) is { } sp && PlayerLikeYardstickTests.IsCounterCard(sp)) ? Math.Max(0, c.Copies - a.GetValueOrDefault(c.SpellId)) : 0);
    }

    private static string Signature(Played p) =>
        $"{(p.Outcome.Winner is null ? "-" : p.Outcome.Winner == p.State.TeamA ? "A" : "B")}/{p.Outcome.Rounds}/" + string.Join(",", p.State.TeamA.Concat(p.State.TeamB).Select(c => c.Health));

    private static bool Gated => Environment.GetEnvironmentVariable("ARCANA_MEASURE") != "1";
    private static int N => int.Parse(Environment.GetEnvironmentVariable("ARCANA_HARD_N") ?? "100");
    private static readonly object FileLock = new();

    /// <summary>One size, the kit sizes of ARCANA_MIR_KS (default "0,2,4,6"; 0 = the original symmetric mirror, the control), PvE and PvP, seeds 0..N-1. One line per cell:
    /// <c>MIRROR|size|fmt|k|N|HardWin%|Medium(B)Win%|draw%|avgRounds|hardKitCasts/duel</c>.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Sweep_asymmetric_mirror_Hard_plus_kit_vs_Medium(int size)
    {
        if (Gated || (Environment.GetEnvironmentVariable("ARCANA_MIR_SIZE") is { } only1 && only1 != size.ToString())) return;
        var ks = (Environment.GetEnvironmentVariable("ARCANA_MIR_KS") ?? "0,2,4,6").Split(',').Select(int.Parse).ToArray();
        var sb = new StringBuilder();
        string? only = Environment.GetEnvironmentVariable("ARCANA_MIR_FMT");   // "PvE" | "PvP": split a run so none nears the 5-minute hang limit
        foreach (var format in new[] { DuelFormat.PvE, DuelFormat.PvPAlternating }.Where(f => only is null || Fmt(f) == only))
            foreach (int k in ks)
            {
                int n = N, wins = 0, losses = 0, draws = 0; long rounds = 0, kitCasts = 0;
                Parallel.For(0, n, i =>
                {
                    var p = Play(size, format, i, k);
                    if (p.Outcome.Winner is null) Interlocked.Increment(ref draws);
                    else if (p.Outcome.Winner == p.State.TeamA) Interlocked.Increment(ref wins);
                    else Interlocked.Increment(ref losses);
                    Interlocked.Add(ref rounds, p.Outcome.Rounds); Interlocked.Add(ref kitCasts, p.KitCastsA);
                });
                sb.AppendLine($"MIRROR|{size}|{Fmt(format)}|{k}|{n}|{100.0 * wins / n:F1}|{100.0 * losses / n:F1}|{100.0 * draws / n:F1}|{(double)rounds / n:F2}|{(double)kitCasts / n:F2}");
            }
        string path = Environment.GetEnvironmentVariable("ARCANA_MEASURE_OUT") ?? Path.Combine(Path.GetTempPath(), "kit-mirror.txt");
        lock (FileLock) File.AppendAllText(path, sb.ToString());
        _out.WriteLine(sb.ToString());
    }
}
