using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;
using Xunit.Abstractions;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// STEP 1 yardstick: the ENEMY computer (Medium, then Hard on the SAME seeds) against scripted PLAYER-LIKE parties in the REAL co-op roguelike fight
/// (<see cref="RunCoop.CoopDuel"/>: the roguelike's own enemy characters, levels, elite rolls and scaling), so a later step can give Hard behaviours that beat
/// player-like habits MORE than Medium does. A symmetric Medium mirror has no exploitable weakness, which is why <c>HardMeasurementTests</c> alone gave a false
/// ceiling. MEASURE ONLY: nothing in src/ is touched, no number of any card, deck, health, pip or gear is changed; the only knob is the FIGHT LEVEL.
///
/// <para><b>The fight.</b> A party of 1 or 2 wizards on side A (seat k: school <c>(seed + k) % 7</c>), each built by <see cref="Runs.New"/> exactly as a fresh
/// FLOOR-2 run builds its wizard (level 50, the level-50 start deck, the start gear set, that level's health), against the node's enemies on side B as
/// <see cref="RunCoop.CoopDuel"/> seats them (see <see cref="Profile"/>). The fight is then built through <c>DuelSetup.Build</c> and run on <see cref="DuelEngine"/>
/// with the session's own seed, round cap, starting side and treasure dice; only the CONTROLLERS of the wizards are replaced (the enemy by Hard in the Hard
/// column, the party by a scripted player-like).</para>
///
/// <para><b>Metric.</b> ENEMY win% (side B wins), party wizards lost per fight (side A knocked out), draw% (round cap). Everything is a pure function of
/// the seed; the sweeps run only with ARCANA_MEASURE=1 (N from ARCANA_HARD_N, OUT file ARCANA_MEASURE_OUT), the normal run only the fast gates.</para>
/// </summary>
public sealed class PlayerLikeYardstickTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
    private static readonly PlayerLike[] Types = { PlayerLike.BladeStacker, PlayerLike.ShieldReactive, PlayerLike.Aggro, PlayerLike.MixedNoisy, PlayerLike.Medium };

    private readonly ITestOutputHelper _out;
    public PlayerLikeYardstickTests(ITestOutputHelper output) => _out = output;

    /// <summary>Which floor's enemies the party meets. The party itself is always a fresh FLOOR-2 start (level 50, the level-50 start deck and start gear): the
    /// level-1 start deck holds only plain attacks, so every scripted type would play identically with it and the yardstick would measure nothing.
    /// <see cref="Profile.Arc1"/>: arc 1's own roguelike characters (authored decks, capped to the node level). <see cref="Profile.Arc2"/>: the floor-2 map's enemies,
    /// which the game seats today as plain wizards of the node's level with a ready-made deck of a random school (arcs 2-5 have no enemy content yet).</summary>
    internal enum Profile { Arc1 = 1, Arc2 = 2 }

    /// <summary>One cell of the sweep: party size, the node's (enemy) level, the party's profile and how many enemies at most (0 = as the co-op fight seats them).</summary>
    internal readonly record struct Fight(int Party, int NodeLevel, Profile Profile, int EnemyCap = 0, int PartyLevel = 0)
    {
        public override string ToString() => $"party {Party} | node lv {NodeLevel} | {Profile}{(EnemyCap > 0 ? $" | {EnemyCap} enemy max" : "")}{(PartyLevel > 0 ? $" | party wizards lv {PartyLevel}" : "")}";
    }

    private enum Enemy { Medium, Hard }

    // ---- the harness ---------------------------------------------------------------------------------

    private sealed class Tally { public int Down, Casts, Passes, Damage; }

    private sealed record Played(DuelState State, DuelOutcome Outcome, Tally Party, Tally Foes, int Enemies, ulong Trace, IReadOnlyDictionary<Combatant, IDuelController> Controllers)
    {
        /// <summary>Who won, how long it took, what was left standing and a hash of every cast and pass in order: two runs are the same duel when this matches.</summary>
        public string Signature =>
            $"{(Outcome.Winner is null ? "-" : Outcome.Winner == State.TeamA ? "A" : "B")}/{Outcome.Rounds}/{Enemies}/{Trace:x16}/" +
            string.Join(",", State.TeamA.Concat(State.TeamB).Select(c => c.Health));
    }

    private static string[] SchoolsFor(int size, int seed) => Enumerable.Range(0, size).Select(k => Schools[(seed + k) % Schools.Length]).ToArray();

    /// <summary>The run of one party wizard: what <see cref="Runs.New"/> hands a player starting floor 2; for <see cref="Profile.Arc1"/> it is moved onto arc 1's map so
    /// the node's enemies are arc 1's characters, for <see cref="Profile.Arc2"/> it stays on floor 2's own map.</summary>
    private static Run PartyRun(string school, int seed, Profile profile, int partyLevel)
    {
        var run = Runs.New(seed, school, 2, Pack);
        if (profile == Profile.Arc1) run = run with { Arc = 1, Map = MapMaker.Make(seed, Arcs.For(1)) };
        // The wizard-LEVEL knob of the calibration: the same start deck and gear, at another level of the level chart (health and the rest are that level's own).
        return partyLevel > 0 ? run with { Level = partyLevel, Health = WizardLevels.Exact(school, partyLevel).Health + run.GearHealth } : run;
    }

    /// <summary>The plan of the fight, straight from the co-op core (a PvE Duel node, row 3 so the row-1 fixed enemy never applies), the enemies capped if asked.</summary>
    private static DuelPlan PlanOf(Fight f, int seed)
    {
        var party = SchoolsFor(f.Party, seed).Select((s, k) => new CoopPlayer(PartyRun(s, seed, f.Profile, f.PartyLevel), $"p{k}")).ToArray();
        var node = new MapNode(3, 3, 1, EventKind.Duel, f.NodeLevel, Array.Empty<int>());
        var plan = RunCoop.CoopDuel(party, node, Pack).Plan;
        return f.EnemyCap > 0 && plan.SideB.Count > f.EnemyCap ? plan with { SideB = plan.SideB.Take(f.EnemyCap).ToList() } : plan;
    }

    private static List<Spell> Candidates(Combatant c) =>
        c.Deck is { } d ? d.Cards.Select(x => Pack.AnySpell(x.SpellId) ?? Pack.Spell(x.SpellId)).ToList() : new List<Spell>();

    private static IDuelController PartyController(PlayerLike type, int seed, int slot, Combatant who) => type switch
    {
        PlayerLike.BladeStacker => new BladeStackerPlayer(),
        PlayerLike.ShieldReactive => new ShieldReactivePlayer(),
        PlayerLike.Aggro => new AggroPlayer(),
        PlayerLike.MixedNoisy => new MixedNoisyPlayer(seed, 0, slot),
        _ => new DuelistAiController(Candidates(who)),
    };

    private sealed class NoController : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    private static int ListIndex(IReadOnlyList<Combatant> list, Combatant c)
    {
        for (int i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], c)) return i;
        return -1;
    }

    private static ulong Fnv(ulong h, string s)
    {
        foreach (char ch in s) h = (h ^ ch) * 1099511628211UL;
        return h;
    }

    private static Played Play(Fight f, int seed, PlayerLike party, Enemy enemy,
        IReadOnlyDictionary<string, HabitPrior>? enemyPriorsBySchool = null)
    {
        var plan = PlanOf(f, seed);
        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new NoController());
        var state = built.State;
        var controllers = new Dictionary<Combatant, IDuelController>(built.Controllers);
        for (int k = 0; k < state.TeamA.Count; k++) controllers[state.TeamA[k]] = PartyController(party, seed, k, state.TeamA[k]);
        // Medium (the plan's own DuelistAiController) stays as built; Hard replaces it seat for seat on the same wizards and decks.
        // enemyPriorsBySchool is the MEMORY column only: when null the ctor's priors arg is null, so Hard is byte-identical to the
        // no-prior Hard; when given, every Hard enemy is seeded with a prior for each PARTY wizard, keyed by that wizard's school.
        if (enemy == Enemy.Hard)
            foreach (var b in state.TeamB)
                controllers[b] = new HardAiController(Candidates(b), enemyPriorsBySchool is null ? null
                    : state.TeamA.Where(a => a.AsMinion is null).ToDictionary(a => a, a => enemyPriorsBySchool[a.OwnSchoolId]));

        var (mine, theirs) = (new Tally(), new Tally());
        ulong trace = 14695981039346656037UL;
        Tally Of(Combatant c) => state.TeamA.Contains(c) ? mine : theirs;
        Seat PlaceOf(Combatant c) => state.TeamA.Contains(c) ? new Seat(0, ListIndex(state.TeamA, c)) : new Seat(1, ListIndex(state.TeamB, c));
        var engine = new DuelEngine(new SeededRandom(plan.Seed)) { TreasureDice = c => DuelSession.TreasureDiceFor(plan.Seed, PlaceOf(c)) };
        var outcome = engine.Run(state, controllers, DuelSession.MaxRounds, plan.Format, built.StartingTeam, e =>
        {
            if (e is DuelEvent.Passed p) { Of(p.Combatant).Passes++; trace = Fnv(trace, $"P{p.Combatant.Name}{p.Reason}"); }
            else if (e is DuelEvent.SpellCast sc)
            {
                trace = Fnv(trace, $"C{sc.Result.Caster.Name}{sc.Result.Spell.Id}{sc.Result.Outcome}{sc.Result.TotalDamage}");
                if (sc.Result.Landed) { var t = Of(sc.Result.Caster); t.Casts++; t.Damage += sc.Result.TotalDamage; }
            }
            else if (e is DuelEvent.Defeated d && d.Combatant.AsMinion is null) Of(d.Combatant).Down++;
        });
        return new Played(state, outcome, mine, theirs, state.TeamB.Count(c => c.AsMinion is null), trace, controllers);
    }

    /// <summary>Enemy wins, party wins and draws over the seeds, and party wizards lost, in parallel (each duel is its own state).</summary>
    private readonly record struct CellResult(int N, int EnemyWins, int PartyWins, int Draws, double Lost, double Rounds, double Enemies, string[] Signatures)
    {
        public double EnemyPct => 100.0 * EnemyWins / N;
        public double PartyPct => 100.0 * PartyWins / N;
        public double DrawPct => 100.0 * Draws / N;
    }

    private static CellResult Cell(Fight f, int firstSeed, int n, PlayerLike party, Enemy enemy,
        IReadOnlyDictionary<string, HabitPrior>? enemyPriorsBySchool = null)
    {
        int enemyWins = 0, partyWins = 0, draws = 0; long lost = 0, rounds = 0, enemies = 0;
        var sigs = new string[n];
        Parallel.For(0, n, i =>
        {
            var p = Play(f, firstSeed + i, party, enemy, enemyPriorsBySchool);
            if (p.Outcome.Winner is null) Interlocked.Increment(ref draws);
            else if (p.Outcome.Winner == p.State.TeamA) Interlocked.Increment(ref partyWins);
            else Interlocked.Increment(ref enemyWins);
            Interlocked.Add(ref lost, p.Party.Down); Interlocked.Add(ref rounds, p.Outcome.Rounds); Interlocked.Add(ref enemies, p.Enemies);
            sigs[i] = p.Signature;
        });
        return new CellResult(n, enemyWins, partyWins, draws, (double)lost / n, (double)rounds / n, (double)enemies / n, sigs);
    }

    // ---- the fast gates (always run) ------------------------------------------------------------------

    [Fact]
    public void Same_seed_plays_the_identical_duel_for_every_player_like_type_and_both_enemies()
    {
        // The core determinism claim: (seed) fully decides a fight. Every type, both enemy computers, both cells, three seeds each, played twice.
        foreach (var f in new[] { new Fight(2, 47, Profile.Arc1), new Fight(1, 47, Profile.Arc1, EnemyCap: 1, PartyLevel: 10), new Fight(1, 30, Profile.Arc2) })
            foreach (var type in Types)
                foreach (var enemy in new[] { Enemy.Medium, Enemy.Hard })
                    foreach (int seed in new[] { 0, 1, 2 })
                    {
                        var a = Play(f, seed, type, enemy);
                        var b = Play(f, seed, type, enemy);
                        Assert.True(a.Outcome.HasWinner || a.Outcome.DrawByRoundLimit, $"{type} {enemy} {f} seed {seed} did not terminate");
                        Assert.Equal(a.Signature, b.Signature);
                    }
    }

    [Fact]
    public void Control_signature_can_see_a_different_seed_and_a_different_controller()
    {
        // A determinism test that cannot fail proves nothing: the signature must differ for another seed, another party controller and the other enemy computer.
        var f = new Fight(2, 47, Profile.Arc1);
        var sigs = new HashSet<string>();
        for (int seed = 0; seed < 6; seed++) sigs.Add(Play(f, seed, PlayerLike.Aggro, Enemy.Medium).Signature);
        Assert.True(sigs.Count >= 5, "six seeds should give (nearly) six different duels");
        Assert.NotEqual(Play(f, 0, PlayerLike.Aggro, Enemy.Medium).Signature, Play(f, 0, PlayerLike.BladeStacker, Enemy.Medium).Signature);
        Assert.Contains(Enumerable.Range(0, 6), seed => Play(f, seed, PlayerLike.Aggro, Enemy.Medium).Signature != Play(f, seed, PlayerLike.Aggro, Enemy.Hard).Signature);
    }

    [Fact]
    public void Scripted_players_only_cast_cards_in_their_hand_and_every_type_acts()
    {
        // No invented spells: every cast of a party wizard names a card that was in its hand (the engine would throw otherwise; this checks the trail too),
        // and each scripted type really exercises its habit somewhere in a few seeds.
        var f = new Fight(2, 47, Profile.Arc1);
        foreach (var type in Types.Take(4))
        {
            int casts = 0, nonDamaging = 0;
            for (int seed = 0; seed < 4; seed++)
            {
                var plan = PlanOf(f, seed);
                var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new NoController());
                var controllers = new Dictionary<Combatant, IDuelController>(built.Controllers);
                for (int k = 0; k < built.State.TeamA.Count; k++) controllers[built.State.TeamA[k]] = PartyController(type, seed, k, built.State.TeamA[k]);
                var engine = new DuelEngine(new SeededRandom(plan.Seed));
                engine.Run(built.State, controllers, DuelSession.MaxRounds, plan.Format, built.StartingTeam, e =>
                {
                    if (e is DuelEvent.SpellCast { Result: { Landed: true } r } && built.State.TeamA.Contains(r.Caster))
                    {
                        casts++;
                        if (!r.Spell.IsDamaging) nonDamaging++;
                    }
                });
            }
            Assert.True(casts > 0, $"{type} never cast anything");
            if (type == PlayerLike.Aggro) Assert.Equal(0, nonDamaging);   // never defends or buffs: every spell it casts is an attack
            // CONTROL: the other scripted habits really show on this fight's start decks (blades/shields/heals/traps are cast), or the type would silently be Aggro.
            if (type is PlayerLike.BladeStacker or PlayerLike.ShieldReactive) Assert.True(nonDamaging > 0, $"{type} never cast a support card: its habit is not exercised");
        }
    }

    // ---- the sweeps (ARCANA_MEASURE=1) ----------------------------------------------------------------------

    private static readonly object FileLock = new();
    private static bool Gated => Environment.GetEnvironmentVariable("ARCANA_MEASURE") != "1";
    private static int N => int.Parse(Environment.GetEnvironmentVariable("ARCANA_HARD_N") ?? "100");
    private static int First => int.Parse(Environment.GetEnvironmentVariable("ARCANA_SEED") ?? "0");

    private void Emit(string section)
    {
        string path = Environment.GetEnvironmentVariable("ARCANA_MEASURE_OUT") ?? Path.Combine(Path.GetTempPath(), "yardstick-measurement.txt");
        lock (FileLock) File.AppendAllText(path, section + Environment.NewLine);
        _out.WriteLine(section);
    }

    /// <summary>Env override for calibration runs: ARCANA_YS_LEVEL (node level), ARCANA_YS_PROFILE (1|2), ARCANA_YS_CAP (enemy cap), per cell name.</summary>
    private static Fight Configured(string cell, Fight fallback)
    {
        string? lv = Environment.GetEnvironmentVariable($"ARCANA_YS_{cell}_LEVEL"), pr = Environment.GetEnvironmentVariable($"ARCANA_YS_{cell}_PROFILE"),
            cap = Environment.GetEnvironmentVariable($"ARCANA_YS_{cell}_CAP"), pl = Environment.GetEnvironmentVariable($"ARCANA_YS_{cell}_PLEVEL");
        return fallback with
        {
            NodeLevel = lv is null ? fallback.NodeLevel : int.Parse(lv),
            Profile = pr is null ? fallback.Profile : (Profile)int.Parse(pr),
            EnemyCap = cap is null ? fallback.EnemyCap : int.Parse(cap),
            PartyLevel = pl is null ? fallback.PartyLevel : int.Parse(pl),
        };
    }

    // The calibrated cells (band calibration, N=60 then N=100 on seeds 0..): per party type, the FIGHT LEVEL at which the MEDIUM enemy wins 20-60%. Only levels move:
    // the node's level, the party wizards' level and (1v1 of the Medium-as-player type only) whether the lone enemy is capped; no card, deck, health, pip or gear is touched.
    //   2 players, arc 1 node level 47 (3 enemies, as co-op scales 2+1): scripted types as a fresh floor-2 party (level 50); Medium-as-player at wizard level 25.
    //   1 player,  arc 1 node level 47: scripted types vs ONE enemy with wizard level 10; Medium-as-player vs the natural solo fight (2 enemies) at level 50, because
    //   no wizard level brings it into the band against a single enemy (it still wins ~87% at level 5).
    internal static Fight TwoParty(PlayerLike type) => Configured("2P", new Fight(2, 47, Profile.Arc1, PartyLevel: type == PlayerLike.Medium ? 25 : 0));
    internal static Fight OneVOne(PlayerLike type) => Configured("1V1", type == PlayerLike.Medium ? new Fight(1, 47, Profile.Arc1) : new Fight(1, 47, Profile.Arc1, EnemyCap: 1, PartyLevel: 10));

    /// <summary>Calibration: Medium enemy against every player-like type over a list of PARTY wizard levels (ARCANA_YS_LEVELS="50,40,30") at one node level (ARCANA_YS_NODE, profile ARCANA_YS_PROFILE), one section per cell.</summary>
    [Theory]
    [InlineData("2P")]
    [InlineData("1V1")]
    public void Calibrate_Medium_enemy_by_level(string cell)
    {
        if (Gated) return;
        var levels = (Environment.GetEnvironmentVariable("ARCANA_YS_LEVELS") ?? "50,40,30").Split(',').Select(int.Parse).ToArray();
        var profile = (Profile)int.Parse(Environment.GetEnvironmentVariable("ARCANA_YS_PROFILE") ?? "1");
        int nodeLevel = int.Parse(Environment.GetEnvironmentVariable("ARCANA_YS_NODE") ?? "47");
        var sb = new StringBuilder($"== CALIBRATION cell {cell} profile {profile} node level {nodeLevel}  N={N} seeds {First}..{First + N - 1}: MEDIUM enemy win% / draw% / party wizards lost per fight / avg enemies\n");
        foreach (int lvl in levels)
        {
            var f = cell == "2P" ? new Fight(2, nodeLevel, profile, PartyLevel: lvl) : new Fight(1, nodeLevel, profile, EnemyCap: int.Parse(Environment.GetEnvironmentVariable("ARCANA_YS_CAP") ?? "1"), PartyLevel: lvl);
            sb.Append($"  party wizard level {lvl,3}: ");
            foreach (var t in Types)
            {
                var r = Cell(f, First, N, t, Enemy.Medium);
                sb.Append($"{t} {r.EnemyPct:F0}%/{r.DrawPct:F0}%/{r.Lost:F2}/{r.Enemies:F1}   ");
            }
            sb.AppendLine();
        }
        Emit(sb.ToString());
    }

    /// <summary>THE BASELINE: for each player-like type and cell, Medium enemy vs Hard enemy on identical seeds.</summary>
    [Theory]
    [InlineData("2P")]
    [InlineData("1V1")]
    public void Sweep_baseline_enemy_Medium_vs_Hard_against_player_likes(string cell)
    {
        if (Gated) return;
        var sb = new StringBuilder($"== YARDSTICK BASELINE cell {cell}  N={N}/cell seeds {First}..{First + N - 1}  roundCap={DuelSession.MaxRounds}  (enemy = side B; party = side A, scripted player-like)\n");
        sb.AppendLine("   Identical seeds for Medium and Hard (same party, same enemy seats/decks, same dice); only the ENEMY controller differs.");
        sb.AppendLine("   type            fight                                              | Medium-enemy win% (draw%) lost/fight | Hard-enemy win% (draw%) lost/fight | delta win | duels that differ | avg enemies | avg rounds M/H");
        foreach (var t in Types)
        {
            var f = cell == "2P" ? TwoParty(t) : OneVOne(t);
            var med = Cell(f, First, N, t, Enemy.Medium);
            var hard = Cell(f, First, N, t, Enemy.Hard);
            int differ = med.Signatures.Zip(hard.Signatures).Count(z => z.First != z.Second);
            sb.AppendLine($"   {t,-14}  {f,-50} | {med.EnemyPct,6:F1} ({med.DrawPct,4:F1}) {med.Lost,5:F2}         | {hard.EnemyPct,6:F1} ({hard.DrawPct,4:F1}) {hard.Lost,5:F2}       | {hard.EnemyPct - med.EnemyPct,+6:F1}    | {differ,3}/{N}            | {med.Enemies:F2}        | {med.Rounds:F1}/{hard.Rounds:F1}");
        }
        Emit(sb.ToString());
    }

    /// <summary>The MEMORY a past fight against this player-like would leave of each party SCHOOL: Hard (no prior) plays the SAME
    /// fight on OFF-seeds (1_000_000+, well away from the sweep's 0..99), and what its own <see cref="EnemyModel"/> saw of each party
    /// wizard is aggregated by that wizard's school (counts add exactly) into a prior. Every school is present (empty prior if the
    /// off-seeds never showed it), so the sweep can key a prior to any party wizard. Pure function of the fight + type.</summary>
    private static IReadOnlyDictionary<string, HabitPrior> LearnedPriors(Fight f, PlayerLike type)
    {
        var bySchool = new Dictionary<string, HabitCounts>();
        for (int seed = 1_000_000; seed < 1_000_020; seed++)
        {
            var p = Play(f, seed, type, Enemy.Hard);          // Hard-no-prior enemy; it watches and learns the party
            foreach (var b in p.State.TeamB.Where(c => c.AsMinion is null))
                if (p.Controllers[b] is HardAiController hard)
                    foreach (var (who, counts) in hard.Learned())
                        if (p.State.TeamA.Contains(who))
                        {
                            string s = who.OwnSchoolId;
                            bySchool[s] = (bySchool.TryGetValue(s, out var acc) ? acc : HabitCounts.None).Plus(counts);
                        }
        }
        return Schools.ToDictionary(s => s, s => (bySchool.TryGetValue(s, out var c) ? c : HabitCounts.None).ToPrior());
    }

    /// <summary>MEMORY (behaviour d) check: for each player-like type, the 2P cell three ways on the SAME seeds — Medium enemy,
    /// Hard with no memory, and Hard seeded with a prior LEARNED from past fights against that type. Does "learning the player"
    /// lift Hard against the in-band player-likes? Medium and Hard-no-prior columns are byte-identical to the baseline sweep
    /// (priors only seed the third column). ARCANA_MEASURE=1.</summary>
    [Theory]
    [InlineData("2P")]
    public void Sweep_memory_prior_enemy_vs_player_likes(string cell)
    {
        if (Gated) return;
        var sb = new StringBuilder($"== YARDSTICK MEMORY cell {cell}  N={N}/cell seeds {First}..{First + N - 1}  roundCap={DuelSession.MaxRounds}  (enemy = side B; prior learned on off-seeds 1_000_000..1_000_019)\n");
        sb.AppendLine("   PRIOR PROFILE per party school (the runtime gate input): school pips/shield/heal/blade/perPip");
        foreach (var t in Types)
        {
            var f = cell == "2P" ? TwoParty(t) : OneVOne(t);
            var priors = LearnedPriors(f, t);
            var line = new StringBuilder($"   {t,-14} |");
            foreach (var s in Schools)
            {
                var p = priors[s];
                line.Append($" {s,-4} p{p.AvgPipsBeforeBigHit,4:F1}/s{p.ShieldFrequency,4:F2}/h{p.HealFrequency,4:F2}/b{p.BladeFrequency,4:F2}/pp{p.AvgDamagePerPip,5:F0} |");
            }
            sb.AppendLine(line.ToString());
        }
        sb.AppendLine("   type            | Medium-enemy win% | Hard-no-prior win% | Hard-WITH-prior win% | d(prior-noPrior) | duels differ (noPrior vs prior)");
        foreach (var t in Types)
        {
            var f = cell == "2P" ? TwoParty(t) : OneVOne(t);
            var priors = LearnedPriors(f, t);
            var med = Cell(f, First, N, t, Enemy.Medium);
            var hard = Cell(f, First, N, t, Enemy.Hard);
            var hardP = Cell(f, First, N, t, Enemy.Hard, priors);
            int differ = hard.Signatures.Zip(hardP.Signatures).Count(z => z.First != z.Second);
            sb.AppendLine($"   {t,-14} | {med.EnemyPct,13:F1}     | {hard.EnemyPct,14:F1}     | {hardP.EnemyPct,16:F1}     | {hardP.EnemyPct - hard.EnemyPct,+10:F1}       | {differ,3}/{N}");
        }
        Emit(sb.ToString());
    }

    // ---- DIAGNOSTIC trace (ARCANA_TRACE=1): why the scripted party beats Hard --------------------------
    // Test-only. Dumps, for 2P seeds where the scripted party BEATS the Hard enemy, the turn-by-turn casts of
    // both sides (round, side, caster, spell, target, damage, fizzle) with a per-wizard blade/shield/HP snapshot.
    // Gated behind ARCANA_TRACE so it never runs in the fast gates; writes to ARCANA_MEASURE_OUT.

    private static string Stacks(Combatant c)
    {
        int b = c.Effects.Count(e => e.Kind == CombatantEffectKind.Blade && e.Percent > 0);
        int s = c.Effects.Count(e => e.Kind == CombatantEffectKind.Shield);
        int t = c.Effects.Count(e => e.Kind == CombatantEffectKind.Trap);
        int h = c.Effects.Count(e => e.Kind == CombatantEffectKind.HealOverTime);
        return $"{c.Name,-10} hp{c.Health,5}{(b > 0 ? $" B{b}" : "")}{(s > 0 ? $" S{s}" : "")}{(t > 0 ? $" T{t}" : "")}{(h > 0 ? $" H{h}" : "")}";
    }

    [Theory]
    [InlineData("BladeStacker")]
    [InlineData("ShieldReactive")]
    [InlineData("Medium")]
    public void Trace_seeds_where_party_beats_Hard(string typeName)
    {
        if (Environment.GetEnvironmentVariable("ARCANA_TRACE") != "1") return;
        var type = Enum.Parse<PlayerLike>(typeName);
        var f = TwoParty(type);
        int want = int.Parse(Environment.GetEnvironmentVariable("ARCANA_TRACE_SEEDS") ?? "3");
        int scan = int.Parse(Environment.GetEnvironmentVariable("ARCANA_TRACE_SCAN") ?? "60");
        var sb = new StringBuilder($"== TRACE {type} {f}: seeds where the scripted PARTY beats the HARD enemy ==\n");
        int shown = 0;
        for (int seed = 0; seed < scan && shown < want; seed++)
        {
            var p = Play(f, seed, type, Enemy.Hard);
            if (p.Outcome.Winner != p.State.TeamA) continue;
            shown++;
            sb.AppendLine($"\n--- seed {seed}: PARTY WINS vs Hard (rounds {p.Outcome.Rounds}) ---");
            Replay(sb, f, seed, type, p.State);
        }
        if (shown == 0) sb.AppendLine("  (no party win in the scanned range)");
        Emit(sb.ToString());
    }

    /// <summary>Re-runs the same seeded duel with Hard and prints a turn log. Side A = party (scripted), side B = Hard enemy.</summary>
    private void Replay(StringBuilder sb, Fight f, int seed, PlayerLike party, DuelState shape)
    {
        var plan = PlanOf(f, seed);
        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new NoController());
        var state = built.State;
        var controllers = new Dictionary<Combatant, IDuelController>(built.Controllers);
        for (int k = 0; k < state.TeamA.Count; k++) controllers[state.TeamA[k]] = PartyController(party, seed, k, state.TeamA[k]);
        foreach (var b in state.TeamB) controllers[b] = new HardAiController(Candidates(b));
        string Side(Combatant c) => state.TeamA.Contains(c) ? "A" : "B";
        int round = 0;
        var engine = new DuelEngine(new SeededRandom(plan.Seed)) { TreasureDice = c => DuelSession.TreasureDiceFor(plan.Seed, PlaceOf(state, c)) };
        engine.Run(state, controllers, DuelSession.MaxRounds, plan.Format, built.StartingTeam, e =>
        {
            switch (e)
            {
                case DuelEvent.RoundStarted r:
                    round = r.Round;
                    sb.AppendLine($"  R{round,-2} | " + string.Join(" | ", state.TeamA.Concat(state.TeamB).Where(c => c.AsMinion is null).Select(Stacks)));
                    break;
                case DuelEvent.SpellCast sc when sc.Result.Outcome is not CastOutcome.Rejected:
                    var r2 = sc.Result;
                    string tgt = r2.Targets.Count == 0 ? "-" : string.Join(",", r2.Targets.Select(t => t.Target.Name));
                    string tag = r2.Outcome == CastOutcome.Fizzled ? " FIZZLE" : r2.Outcome == CastOutcome.Countered ? " COUNTERED" : "";
                    sb.AppendLine($"       {Side(r2.Caster)} {r2.Caster.Name} casts {r2.Spell.Id} -> {tgt}  dmg {r2.TotalDamage}{(r2.TotalHealing > 0 ? $" heal {r2.TotalHealing}" : "")}{tag}");
                    break;
                case DuelEvent.Passed pz:
                    sb.AppendLine($"       {Side(pz.Combatant)} {pz.Combatant.Name} passes ({pz.Reason}){WhyPass(state, pz.Combatant)}");
                    break;
                case DuelEvent.Defeated d when d.Combatant.AsMinion is null:
                    sb.AppendLine($"       *** {Side(d.Combatant)} {d.Combatant.Name} DEFEATED ***");
                    break;
            }
        });
    }

    private static Seat PlaceOf(DuelState state, Combatant c) =>
        state.TeamA.Contains(c) ? new Seat(0, ListIndex(state.TeamA, c)) : new Seat(1, ListIndex(state.TeamB, c));

    /// <summary>For a choose-to pass: the passer's pips and how many affordable damaging cards it held, so the trace shows whether it passed UP an attack.</summary>
    private static string WhyPass(DuelState state, Combatant c)
    {
        if (c.Cards is not { } cards) return "";
        int afford = cards.Hand.Count(x => x.IsCastable && c.Pips.CanAfford(x.Spell) && x.Spell.IsDamaging && x.Spell.PipValue > 0
            && x.Spell.Mode is TargetMode.SingleEnemy or TargetMode.AllEnemies);
        int handAtk = cards.Hand.Count(x => x.Spell.IsDamaging && x.Spell.PipValue > 0);
        return $"  [pips {c.Pips.PayableValue(true)}, affordable-attacks {afford}, attacks-in-hand {handAtk}]";
    }
}
