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
    private static readonly ContentPack Pack = Fx.NoSmallPartyHelp;     // what it measures are the enemies as they are, so the numbers stay comparable with the older ones
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
    private static readonly PlayerLike[] Types = { PlayerLike.BladeStacker, PlayerLike.ShieldReactive, PlayerLike.Aggro, PlayerLike.MixedNoisy, PlayerLike.Medium };

    private readonly ITestOutputHelper _out;
    public PlayerLikeYardstickTests(ITestOutputHelper output) => _out = output;

    /// <summary>Which floor's enemies the party meets. The party itself is always a fresh FLOOR-2 start (level 50, the level-50 start deck and start gear): the
    /// level-1 start deck holds only plain attacks, so every scripted type would play identically with it and the yardstick would measure nothing.
    /// <see cref="Profile.Arc1"/>: arc 1's own roguelike characters (authored decks, capped to the node level). <see cref="Profile.Arc2"/>: the floor-2 map's enemies,
    /// as the game seated them before 0.8.4.4: plain wizards of the node's level with a ready-made deck of a random school (the pack without its enemies, so the measured profile stays what it was).</summary>
    internal enum Profile { Arc1 = 1, Arc2 = 2 }

    /// <summary>One cell of the sweep: party size, the node's (enemy) level, the party's profile and how many enemies at most (0 = as the co-op fight seats them).</summary>
    internal readonly record struct Fight(int Party, int NodeLevel, Profile Profile, int EnemyCap = 0, int PartyLevel = 0)
    {
        public override string ToString() => $"party {Party} | node lv {NodeLevel} | {Profile}{(EnemyCap > 0 ? $" | {EnemyCap} enemy max" : "")}{(PartyLevel > 0 ? $" | party wizards lv {PartyLevel}" : "")}";
    }

    private enum Enemy { Medium, Hard }

    // ---- the harness ---------------------------------------------------------------------------------

    private sealed class Tally { public int Down, Casts, Passes, Damage, NoDmg, Counters, AttacksDrawn, Drawn; public readonly int[] CounterBy = new int[CounterKinds.Length]; }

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
        var plan = RunCoop.CoopDuel(party, node, f.Profile == Profile.Arc2 ? Fx.NoEnemyContent : Pack).Plan;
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
        IReadOnlyDictionary<string, HabitPrior>? enemyPriorsBySchool = null, int kit = -1, bool native = false, bool? add = null)
    {
        var plan = PlanOf(f, seed);
        // [P2-counters STEP 3] kit >= 0 = the enemy decks go through the kit path (kit 0 = the path with an empty kit, a CONTROL that must equal -1 = the plain build); the ONLY difference between arms: same seats, seeds, party, dice.
        // native = the PRODUCTION injection (plain-wizard seats only): each side-B seat is just set to Difficulty.Hard and DuelSetup.Build itself applies HardCounterKit and makes the HardAiController (no manual kit, no pack copy, no controller swap).
        var buildPack = kit >= 0 && !native ? KitPackFor(kit, f.NodeLevel, plan.Format, add) : Pack;
        if (kit >= 0 && !native) plan = plan with { SideB = plan.SideB.Select(s => KitSeat(s, plan, kit, add)).ToList() };
        if (native) plan = plan with { SideB = plan.SideB.Select(s => s with { Difficulty = Difficulty.Hard }).ToList() };
        var built = DuelSetup.Build(buildPack, plan, new Seat(0, 0), _ => new NoController());
        var state = built.State;
        var controllers = new Dictionary<Combatant, IDuelController>(built.Controllers);
        for (int k = 0; k < state.TeamA.Count; k++) controllers[state.TeamA[k]] = PartyController(party, seed, k, state.TeamA[k]);
        // Medium (the plan's own DuelistAiController) stays as built; Hard replaces it seat for seat on the same wizards and decks.
        // enemyPriorsBySchool is the MEMORY column only: when null the ctor's priors arg is null, so Hard is byte-identical to the
        // no-prior Hard; when given, every Hard enemy is seeded with a prior for each PARTY wizard, keyed by that wizard's school.
        if (enemy == Enemy.Hard && !native)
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
                if (sc.Result.Landed)
                {
                    var t = Of(sc.Result.Caster); t.Casts++; t.Damage += sc.Result.TotalDamage;
                    if (sc.Result.TotalDamage <= 0) t.NoDmg++;        // the section-5 "wastes a spell" measure: a landed cast that did no damage
                    if (IsCounterCard(sc.Result.Spell)) { t.Counters++; t.CounterBy[CounterKindOf(sc.Result.Spell)]++; }
                }
            }
            else if (e is DuelEvent.CardsDrawn cd) { Of(cd.Combatant).AttacksDrawn += cd.Cards.Count(c => c.Spell.IsDamaging); Of(cd.Combatant).Drawn += cd.Cards.Count; }   // [P2-bigdeck] dilution: attack cards drawn (hand refills only, not treasure)
            else if (e is DuelEvent.Defeated d && d.Combatant.AsMinion is null) Of(d.Combatant).Down++;
        });
        return new Played(state, outcome, mine, theirs, state.TeamB.Count(c => c.AsMinion is null), trace, controllers);
    }

    /// <summary>Enemy wins, party wins and draws over the seeds, and party wizards lost, in parallel (each duel is its own state).</summary>
    private readonly record struct CellResult(int N, int EnemyWins, int PartyWins, int Draws, double Lost, double Rounds, double Enemies, string[] Signatures,
        double FoeNoDmg = 0, double FoeCasts = 0, double FoeCounters = 0, double FoeAttacksDrawn = 0, double[]? FoeCounterBy = null)
    {
        public double EnemyPct => 100.0 * EnemyWins / N;
        public double PartyPct => 100.0 * PartyWins / N;
        public double DrawPct => 100.0 * Draws / N;
    }

    private static CellResult Cell(Fight f, int firstSeed, int n, PlayerLike party, Enemy enemy,
        IReadOnlyDictionary<string, HabitPrior>? enemyPriorsBySchool = null, int kit = -1, bool native = false)
    {
        int enemyWins = 0, partyWins = 0, draws = 0; long lost = 0, rounds = 0, enemies = 0, foeNoDmg = 0, foeCasts = 0, foeCounters = 0, foeAtkDrawn = 0;
        var foeBy = new long[CounterKinds.Length];
        var sigs = new string[n];
        Parallel.For(0, n, i =>
        {
            var p = Play(f, firstSeed + i, party, enemy, enemyPriorsBySchool, kit, native);
            Interlocked.Add(ref foeNoDmg, p.Foes.NoDmg); Interlocked.Add(ref foeCasts, p.Foes.Casts); Interlocked.Add(ref foeCounters, p.Foes.Counters);
            Interlocked.Add(ref foeAtkDrawn, p.Foes.AttacksDrawn);
            for (int j = 0; j < foeBy.Length; j++) Interlocked.Add(ref foeBy[j], p.Foes.CounterBy[j]);
            if (p.Outcome.Winner is null) Interlocked.Increment(ref draws);
            else if (p.Outcome.Winner == p.State.TeamA) Interlocked.Increment(ref partyWins);
            else Interlocked.Increment(ref enemyWins);
            Interlocked.Add(ref lost, p.Party.Down); Interlocked.Add(ref rounds, p.Outcome.Rounds); Interlocked.Add(ref enemies, p.Enemies);
            sigs[i] = p.Signature;
        });
        return new CellResult(n, enemyWins, partyWins, draws, (double)lost / n, (double)rounds / n, (double)enemies / n, sigs,
            (double)foeNoDmg / n, (double)foeCasts / n, (double)foeCounters / n, (double)foeAtkDrawn / n, foeBy.Select(x => (double)x / n).ToArray());
    }

    // ---- the counter-kit arms (P2-counters STEP 3) ---------------------------------------------------------
    // The roguelike's enemies are CHARACTER seats (an authored deck the plan does not carry: SeatPlan.Deck is null and DuelSetup ignores it for a Character), so the
    // kit cannot ride on SeatPlan.Deck there. Instead the kitted deck is put on the CHARACTER of a copy of the content pack (capped to the node level exactly as
    // DuelSetup caps it, then HardCounterKit.Apply at that level) and DuelSetup.Build runs on that pack: the real build path, nothing in src/ touched, and a kit-0 arm
    // builds on the plain pack. A plain-wizard seat (Arc2 profile) has a real SeatPlan.Deck and is kitted directly.

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int Kit, int Level, DuelFormat Format, bool Add), ContentPack> KitPacks = new();

    // [P2-bigdeck] ARCANA_KIT_ADD=1 switches both kit call sites below (KitPackFor, KitSeat) to HardCounterKit's ADDITIVE mode (counters added on
    // top, deck grows by k) instead of the swap. Read once; the production (native) DuelSetup path is unaffected and never additive.
    private static readonly bool Additive = Environment.GetEnvironmentVariable("ARCANA_KIT_ADD") == "1";
    // [P2-bigdeck variant] ARCANA_KIT_MENU=weakness fills every kit slot from the Weakness archetype (the supervisor's one most-promising variant). Constant per process, so the KitPacks cache is safe; default false leaves every gate/pin unchanged.
    private static readonly bool WeaknessOnly = Environment.GetEnvironmentVariable("ARCANA_KIT_MENU") == "weakness";

    private static ContentPack KitPackFor(int kit, int nodeLevel, DuelFormat format, bool? add = null) => KitPacks.GetOrAdd((kit, nodeLevel, format, add ?? Additive), key =>
        Pack with
        {
            Characters = Pack.Characters.Select(def => def.Build.Deck is { } d && def.Roguelike is not null
                ? def with { Build = def.Build with { Deck = HardCounterKit.Apply(Pack, DeckRules.CapCharacterDeck(Pack, d, key.Level), def.Build.SchoolId, key.Format, key.Level, key.Kit, key.Add, WeaknessOnly) } }
                : def).ToList(),
        });

    // A kitted Character seat drops its CardLevelCap: the pack's deck is ALREADY capped (before the kit), and DuelSetup's own cap would otherwise strip any kit card whose
    // level box number is above the node level and top the deck up with filler, so the arm would hold fewer than k counters (found by the k-counter assertion, k=6, ice).
    private static SeatPlan KitSeat(SeatPlan s, DuelPlan plan, int kit, bool? add = null) =>
        s.Character is not null ? s with { CardLevelCap = null }
        : s.Deck is not null && s.School is { } school ? s with { Deck = HardCounterKit.Apply(Pack, s.Deck, school, plan.Format, s.Level ?? plan.Level, kit, add ?? Additive, WeaknessOnly) }
        : s;

    /// <summary>A counter card in the sense of <see cref="HardCounterKit"/>'s menu (weakness / mirror prism / pierce skewer / dispel-next / steal / dispel). Mirrors its own matcher.</summary>
    internal static bool IsCounterCard(Spell s) =>
        (s.Mode == TargetMode.SingleEnemy && s.AllEffects.Any(e => e is WeaknessEffect or CounterEffect or PrismEffect { IsCharm: false }))
        || (s.Mode is TargetMode.SelfOrAlly or TargetMode.Self && s.AllEffects.Any(e => e is CharmEffect { Stat: Stat.Pierce }))
        || s.AllEffects.Any(e => e is StealEffect or DispelEffect);

    /// <summary>[P2-bigdeck] which kit archetype a counter card is (the order of <see cref="HardCounterKit"/>'s menu), for the "which counter types were cast" breakdown.</summary>
    internal static readonly string[] CounterKinds = { "weakness", "prism", "skewer", "dispel-next", "steal", "dispel" };

    internal static int CounterKindOf(Spell s) =>
        s.Mode == TargetMode.SingleEnemy && s.AllEffects.Any(e => e is WeaknessEffect) ? 0
        : s.Mode == TargetMode.SingleEnemy && s.AllEffects.Any(e => e is PrismEffect { IsCharm: false }) ? 1
        : s.Mode is TargetMode.SelfOrAlly or TargetMode.Self && s.AllEffects.Any(e => e is CharmEffect { Stat: Stat.Pierce }) ? 2
        : s.Mode == TargetMode.SingleEnemy && s.AllEffects.Any(e => e is CounterEffect) ? 3
        : s.AllEffects.Any(e => e is StealEffect) ? 4 : 5;

    private static int CounterCopies(Deck d) =>
        d.Cards.Sum(c => (Pack.AnySpell(c.SpellId) is { } sp && IsCounterCard(sp)) ? c.Copies : 0);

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

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public void Kit_arm_puts_exactly_k_more_counter_cards_in_every_enemy_deck_and_nothing_else_changes(int k)
    {
        // The kit must really FIRE in the measured fight: for each seed, each side-B wizard built for the kit arm holds k more counter cards than the same wizard built
        // for the no-kit arm, at the same main-card count; the party (side A) and the seats are identical. Both decks are read off the BUILT combatants.
        var f = TwoParty(PlayerLike.Aggro);
        int checkedSeats = 0, charSeats = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            var plan = PlanOf(f, seed);
            var plain = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new NoController());
            var kitPlan = plan with { SideB = plan.SideB.Select(s => KitSeat(s, plan, k)).ToList() };
            var kitted = DuelSetup.Build(KitPackFor(k, f.NodeLevel, plan.Format), kitPlan, new Seat(0, 0), _ => new NoController());
            Assert.Equal(plain.State.TeamA.Select(c => c.Deck!.Cards.Sum(x => x.Copies)), kitted.State.TeamA.Select(c => c.Deck!.Cards.Sum(x => x.Copies)));   // party untouched
            for (int i = 0; i < plain.State.TeamB.Count; i++)
            {
                var (before, after) = (plain.State.TeamB[i].Deck!, kitted.State.TeamB[i].Deck!);
                Assert.Equal(before.Cards.Sum(x => x.Copies), after.Cards.Sum(x => x.Copies));            // same main-card count
                var delta = after.Cards.Select(c => (c.SpellId, c.Copies)).Concat(before.Cards.Select(c => (c.SpellId, -c.Copies)))
                    .GroupBy(x => x.SpellId).ToDictionary(g => g.Key, g => g.Sum(x => x.Item2));
                int added = delta.Values.Where(v => v > 0).Sum();
                Assert.Equal(k, added);                                                                      // exactly k cards swapped in...
                Assert.All(delta.Where(d => d.Value > 0), d => Assert.True(IsCounterCard(Pack.AnySpell(d.Key)!), $"{d.Key} added by the kit is a counter card"));   // ...all counters
                Assert.True(CounterCopies(after) >= CounterCopies(before) + 1, $"seed {seed} seat {i}: kit k={k} must raise the counter-card count");
                if (plan.SideB[i].Character is not null) charSeats++;
                checkedSeats++;
            }
        }
        Assert.True(checkedSeats >= 100, "enough enemy seats were checked");
        Assert.True(charSeats > 0, "the roguelike enemy seats are Character seats: the kit went through the character-deck path");
    }

    [Fact]
    public void Kit_path_with_an_empty_kit_is_byte_identical_to_the_plain_build_and_a_real_kit_changes_the_duel()
    {
        // CONTROL for the kit arms: routing the build through the kit path (kit pack, CardLevelCap dropped) with kit size 0 must reproduce the plain build exactly, so
        // any difference of a real kit is the kit and not the plumbing; and a real kit must change at least some duels (the signature can see it).
        var f = TwoParty(PlayerLike.Aggro);
        int differ = 0, n = 0;
        foreach (var type in Types)
            foreach (var enemy in new[] { Enemy.Medium, Enemy.Hard })
                for (int seed = 0; seed < 6; seed++, n++)
                {
                    string plain = Play(f, seed, type, enemy).Signature;
                    Assert.Equal(plain, Play(f, seed, type, enemy, null, 0).Signature);
                    if (plain != Play(f, seed, type, enemy, null, 4).Signature) differ++;
                }
        Assert.True(differ > n / 2, $"kit 4 changed only {differ}/{n} duels");
    }

    [Fact]
    public void Additive_kit_grows_the_enemy_deck_by_k_and_dilutes_the_attacks_it_draws()
    {
        // [P2-bigdeck] CONTROL for the dilution measure: with the ADDITIVE kit the enemy decks are exactly k cards BIGGER (nothing removed), the share of attack cards in the deck falls, and
        // over the same seeds the enemy draws a LOWER share of attack cards than the no-kit arm. (Attacks drawn PER DUEL can also move with how long the fights last, so the per-duel count is
        // reported by the sweep; this gate pins the mechanism: more cards in the deck, a smaller attack fraction drawn.)
        var f = TwoParty(PlayerLike.Aggro);
        long atkPlain = 0, drawnPlain = 0, atkKit = 0, drawnKit = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            var plan = PlanOf(f, seed);
            var plain = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new NoController());
            var kitPlan = plan with { SideB = plan.SideB.Select(s => KitSeat(s, plan, 6, true)).ToList() };
            var kitted = DuelSetup.Build(KitPackFor(6, f.NodeLevel, plan.Format, true), kitPlan, new Seat(0, 0), _ => new NoController());
            for (int i = 0; i < plain.State.TeamB.Count; i++)
            {
                var (before, after) = (plain.State.TeamB[i].Deck!, kitted.State.TeamB[i].Deck!);
                Assert.Equal(before.Cards.Sum(x => x.Copies) + 6, after.Cards.Sum(x => x.Copies));   // grew by exactly k = 6
                int atkBefore = before.Cards.Sum(c => Pack.AnySpell(c.SpellId)!.IsDamaging ? c.Copies : 0), atkAfter = after.Cards.Sum(c => Pack.AnySpell(c.SpellId)!.IsDamaging ? c.Copies : 0);
                Assert.True(atkAfter * (long)before.Cards.Sum(x => x.Copies) < atkBefore * (long)after.Cards.Sum(x => x.Copies), $"seed {seed} seat {i}: attack share must fall (the counters are not attacks)");
            }
            var a = Play(f, seed, PlayerLike.Aggro, Enemy.Medium); var b = Play(f, seed, PlayerLike.Aggro, Enemy.Medium, null, 6, false, true);
            atkPlain += a.Foes.AttacksDrawn; drawnPlain += a.Foes.Drawn; atkKit += b.Foes.AttacksDrawn; drawnKit += b.Foes.Drawn;
        }
        Assert.True(drawnPlain > 0 && drawnKit > 0, "the enemies drew cards");
        Assert.True(atkKit * (double)drawnPlain < atkPlain * (double)drawnKit, $"attack share of draws must fall: plain {atkPlain}/{drawnPlain}, additive k=6 {atkKit}/{drawnKit}");
    }

    [Fact]
    public void Additive_kit_on_Arc2_plain_wizard_seats_grows_the_BUILT_deck_by_k_and_the_controller_swap_is_the_only_A3_A4_difference()
    {
        // [P2-bigdeck] CONTROL for the Arc2 additive arms (A3/A4 on the kit-on-seat path, ARCANA_KIT_NONATIVE): every plain-wizard side-B seat's BUILT deck is exactly k cards bigger than the
        // plain build, all of the new cards are counters, and A3 (Medium) / A4 (Hard) hold the SAME kitted deck (only the controller differs).
        var f = Configured("2P", new Fight(2, 20, Profile.Arc2));
        int seats = 0;
        for (int seed = 0; seed < 30; seed++)
        {
            var plan = PlanOf(f, seed);
            var plain = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new NoController());
            var kitPlan = plan with { SideB = plan.SideB.Select(s => KitSeat(s, plan, 4, true)).ToList() };
            var kitted = DuelSetup.Build(Pack, kitPlan, new Seat(0, 0), _ => new NoController());
            for (int i = 0; i < plain.State.TeamB.Count; i++, seats++)
            {
                Assert.Null(plan.SideB[i].Character);
                var (before, after) = (plain.State.TeamB[i].Deck!, kitted.State.TeamB[i].Deck!);
                Assert.Equal(before.Cards.Sum(x => x.Copies) + 4, after.Cards.Sum(x => x.Copies));
                var delta = after.Cards.Select(c => (c.SpellId, c.Copies)).Concat(before.Cards.Select(c => (c.SpellId, -c.Copies))).GroupBy(x => x.SpellId).ToDictionary(g => g.Key, g => g.Sum(x => x.Item2));
                Assert.All(delta.Where(d => d.Value != 0), d => Assert.True(d.Value > 0 && IsCounterCard(Pack.AnySpell(d.Key)!)));   // nothing removed; only counters added
            }
        }
        Assert.True(seats >= 60, "enough seats checked");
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

    /// <summary>[P2-counters STEP 3] ONE arm of the kit measurement, for one cell, over all five player-like types, one machine-readable line per type
    /// (<c>KITARM|cell|arm|k|type|N|enemyWin%|draw%|partyLost|foeNoDmgCasts|foeCasts|foeCounterCasts|rounds|firstSeed</c>). Arms: A1 Medium no kit, A2 Hard no kit,
    /// A3 Medium + kit(k), A4 Hard + kit(k). Env: ARCANA_KIT_CELL (2P|1V1, default 2P), ARCANA_KIT_ARM (A1..A4), ARCANA_KIT_K (2|4|6; ignored for A1/A2). One
    /// invocation = one arm (so no single run nears the 5-minute hang limit); the doc aggregates the lines.</summary>
    [Fact]
    public void Sweep_kit_arm()
    {
        if (Gated) return;
        string cell = Environment.GetEnvironmentVariable("ARCANA_KIT_CELL") ?? "2P";
        string arm = Environment.GetEnvironmentVariable("ARCANA_KIT_ARM") ?? "A4";
        int k = arm is "A3" or "A4" ? int.Parse(Environment.GetEnvironmentVariable("ARCANA_KIT_K") ?? "4") : -1;   // -1 = the plain build (A1/A2)
        var enemy = arm is "A2" or "A4" ? Enemy.Hard : Enemy.Medium;
        // ARCANA_KIT_PROFILE: "1" (default, unset) = Arc1, the authored CHARACTER enemies (kit forced on via a pack copy); "2" = Arc2, plain-wizard enemies with a real SeatPlan.Deck,
        // 2P cell only, node level ARCANA_KIT_NODE (default 20: a node-50 fight is lost by the party ~100%, node 20 puts the Medium enemy at 36-54% for all five types, N=100). There A4 goes through the PRODUCTION injection (native: each side-B seat set to Difficulty.Hard, DuelSetup.Build itself kits it and makes the controller).
        bool arc2 = (Environment.GetEnvironmentVariable("ARCANA_KIT_PROFILE") ?? "1") == "2";
        if (arc2 && cell != "2P") throw new InvalidOperationException("ARCANA_KIT_PROFILE=2 is the 2P cell only.");
        // [P2-bigdeck] ARCANA_KIT_NONATIVE=1 keeps A4 on the kit-on-seat path with the Hard controller swapped in (the A3 mechanism + Enemy.Hard), as additive is not wired into DuelSetup.
        bool native = arc2 && arm == "A4" && Environment.GetEnvironmentVariable("ARCANA_KIT_NONATIVE") != "1";
        if (arc2 && arm == "A4" && Additive && native) throw new InvalidOperationException("Additive is not wired into DuelSetup: set ARCANA_KIT_NONATIVE=1 for Arc2 A4 with ARCANA_KIT_ADD=1.");
        if (native && k != HardCounterKit.DefaultSize) throw new InvalidOperationException($"The production injection kits {HardCounterKit.DefaultSize} cards: ARCANA_KIT_K must be {HardCounterKit.DefaultSize} for A4 on Arc2.");
        var sb = new StringBuilder();
        foreach (var t in Types)
        {
            var f = arc2 ? Configured("2P", new Fight(2, int.Parse(Environment.GetEnvironmentVariable("ARCANA_KIT_NODE") ?? "20"), Profile.Arc2, PartyLevel: t == PlayerLike.Medium ? 25 : 0))
                : cell == "2P" ? TwoParty(t) : OneVOne(t);
            if (native)
            {
                // The kit really fired through DuelSetup.Build, on EVERY seed of this sweep: count the seats, the ones kitted, the ones skipped for a null deck.
                int seats = 0, kitted = 0, noDeck = 0;
                for (int seed = First; seed < First + N; seed++) { var (s, kd, nd) = NativeKitFired(f, seed, k); seats += s; kitted += kd; noDeck += nd; }
                sb.AppendLine($"KITFIRED|{t}|seeds {First}..{First + N - 1}|side-B seats {seats}|kitted {kitted}|skipped (null deck) {noDeck}");
            }
            var r = Cell(f, First, N, t, enemy, null, k, native);
            sb.AppendLine($"KITARM|{cell}{(arc2 ? "-Arc2" : "")}|{arm}|{Math.Max(k, 0)}|{t}|{N}|{r.EnemyPct:F2}|{r.DrawPct:F2}|{r.Lost:F3}|{r.FoeNoDmg:F2}|{r.FoeCasts:F2}|{r.FoeCounters:F2}|{r.Rounds:F2}|{First}|{r.FoeAttacksDrawn:F2}");
            sb.AppendLine($"KITCNT|{cell}{(arc2 ? "-Arc2" : "")}{(Additive ? "-ADD" : "")}|{arm}|{Math.Max(k, 0)}|{t}|{N}|" + string.Join("|", CounterKinds.Select((ck, i) => $"{ck}={r.FoeCounterBy![i]:F3}")));
        }
        Emit(sb.ToString().TrimEnd());
    }

    /// <summary>The kit-fired-natively proof for one seed (Arc2 plain wizards): build the plan unkitted (A1) and with every side-B seat set to Difficulty.Hard (the real DuelSetup injection, A4); each built
    /// side-B wizard of the second must hold a counter card the first lacks, hold a HardAiController, have the same main-card count, and hold exactly the deck the A3 path (HardCounterKit.Apply on the seat deck)
    /// gives, so A3 and A4 differ only in the controller. A seat with a null Deck is skipped and counted. Returns (seats, kitted, skipped).</summary>
    private static (int Seats, int Kitted, int NoDeck) NativeKitFired(Fight f, int seed, int kit)
    {
        var plan = PlanOf(f, seed);
        var plain = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new NoController());
        var hard = DuelSetup.Build(Pack, plan with { SideB = plan.SideB.Select(s => s with { Difficulty = Difficulty.Hard }).ToList() }, new Seat(0, 0), _ => new NoController());
        int kitted = 0, noDeck = 0;
        for (int i = 0; i < plan.SideB.Count; i++)
        {
            var seat = plan.SideB[i];
            Assert.Null(seat.Character);                                                                  // Arc2 enemies are plain wizards, not authored characters
            if (seat.Deck is null) { noDeck++; continue; }
            var (before, after) = (plain.State.TeamB[i].Deck!, hard.State.TeamB[i].Deck!);
            Assert.IsType<DuelistAiController>(plain.Controllers[plain.State.TeamB[i]]);
            Assert.IsType<HardAiController>(hard.Controllers[hard.State.TeamB[i]]);
            Assert.Equal(before.Cards.Sum(x => x.Copies), after.Cards.Sum(x => x.Copies));
            Assert.True(CounterCopies(after) > CounterCopies(before), $"seed {seed} seat {i}: the production build added no counter card");
            var expected = KitSeat(seat, plan, kit).Deck!;
            Assert.Equal(expected.Cards.OrderBy(c => c.SpellId, StringComparer.Ordinal).Select(c => (c.SpellId, c.Copies)),
                after.Cards.OrderBy(c => c.SpellId, StringComparer.Ordinal).Select(c => (c.SpellId, c.Copies)));   // the production kit IS HardCounterKit.Apply(seat deck, DefaultSize)
            kitted++;
        }
        return (plan.SideB.Count, kitted, noDeck);
    }

    /// <summary>Prints the kitted decks the roguelike enemies of the 2P cell actually field (cards swapped out / in per character and kit size), for the doc's examples.</summary>
    [Fact]
    public void Kit_example_decks_of_the_enemy_characters()
    {
        if (Gated) return;
        var f = TwoParty(PlayerLike.Aggro);
        var seen = new SortedDictionary<string, SeatPlan>();
        for (int seed = 0; seed < 280; seed++)
            foreach (var s in PlanOf(f, seed).SideB.Where(s => s.Character is not null)) seen.TryAdd(s.Character!, s);
        var sb = new StringBuilder("== KIT EXAMPLES: roguelike enemy characters of the 2P cell (node lv 47, PvE), main-deck swap per kit size\n");
        foreach (string id in seen.Keys)
        {
            var def = Pack.CharacterById(id);
            var before = DeckRules.CapCharacterDeck(Pack, def.Build.Deck!, f.NodeLevel);
            foreach (int k in new[] { 2, 4, 6 })
            {
                var after = KitPackFor(k, f.NodeLevel, DuelFormat.PvE).CharacterById(id).Build.Deck!;
                var d = after.Cards.Select(c => (c.SpellId, c.Copies)).Concat(before.Cards.Select(c => (c.SpellId, -c.Copies))).GroupBy(x => x.SpellId).Where(g => g.Sum(x => x.Item2) != 0)
                    .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => (g.Key, N: g.Sum(x => x.Item2))).ToList();
                string Fmt(IEnumerable<(string Key, int N)> xs) => string.Join(", ", xs.Select(x => $"{x.Key}{(Pack.AnySpell(x.Key)?.Level is int lv && lv > f.NodeLevel ? $"(L{lv}>cap)" : "")} x{Math.Abs(x.N)}"));
                sb.AppendLine($"  {id} ({def.Build.SchoolId}) k={k}: OUT [{Fmt(d.Where(x => x.N < 0))}]  IN [{Fmt(d.Where(x => x.N > 0))}]");
            }
        }
        Emit(sb.ToString().TrimEnd());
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
        int afford = cards.Hand.Count(x => x.IsCastable && c.CanPay(x.Spell) && x.Spell.IsDamaging && x.Spell.PipValue > 0
            && x.Spell.Mode is TargetMode.SingleEnemy or TargetMode.AllEnemies);
        int handAtk = cards.Hand.Count(x => x.Spell.IsDamaging && x.Spell.PipValue > 0);
        return $"  [pips {c.Pips.PayableValue(true)}, affordable-attacks {afford}, attacks-in-hand {handAtk}]";
    }
}
