using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E9 P4, W3-q2] Co-op seating of the node types W3 left out: the PvPDuel node and the question-mark (Mystery) fights. The brief's one co-op rule — the party on
/// side A, enemies scaled by +1 per extra wizard (capped at 4), rolled by the SAME <see cref="RunDuels.EnemySeats"/> seed purposes — now covers EVERY co-op fight,
/// not just Duel and Boss. Every expected count/format/level is worked out by hand from the brief and RunDuels; each rule carries a CONTROL that fails if it breaks.
/// A party of one seats side B exactly as the solo fight does (the enemy rolls are untouched), which is what W3-q2 asked to preserve.
/// </summary>
public sealed class RogueCoopSeatingTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static Run RunOf(string school, int level, int seed = 77) => Fx.RunOf(school, level, health: 400, seed: seed, arc: 1);
    private static CoopPlayer P(Run run, string person = "") => new(run, person);
    private static MapNode PvPNode(int level, int id = 4) => new(id, 2, 1, EventKind.PvPDuel, level, System.Array.Empty<int>());
    private static MapNode QNode(int level, int id = 5) => new(id, 2, 1, EventKind.Mystery, level, System.Array.Empty<int>());

    private static string SeatSig(SeatPlan s) => $"school={s.School};char={s.Character};cap={s.CardLevelCap};lvl={s.Level}";
    private static IReadOnlyList<string> SideBSigs(RunDuelPlan d) => d.Plan.SideB.Select((s, i) => $"{SeatSig(s)};elite={(i < d.EnemyElite.Count && d.EnemyElite[i])}").ToArray();

    // ---- PvPDuel node: an equal match, scaled by the party ----

    /// <summary>A co-op PvPDuel node is PvPAlternating and keeps the solo node's XP flag; a party of ONE seats exactly the solo PvP opponent (same side B), proving
    /// the rolls are untouched. CONTROL: a party of two seats one MORE opponent, so it is still an N-vs-N equal match (and the generic PvE path, which would have made
    /// it a PvE fight, is not taken — the format stays PvPAlternating).</summary>
    [Fact]
    public void PvPDuel_IsEqualMatch_PartyOfOne_MatchesSolo()
    {
        var run = RunOf("fire", 30);
        var node = PvPNode(30);
        var solo = RunDuels.Duel(run, node, Pack);
        var one = RunCoop.CoopDuel(new[] { P(run) }, node, Pack);

        Assert.Equal(DuelFormat.PvPAlternating, solo.Plan.Format);
        Assert.Equal(DuelFormat.PvPAlternating, one.Plan.Format);            // control: co-op did NOT fall through to the PvE path
        Assert.True(one.ScalesXpToHistoricSeats);
        Assert.Single(one.Plan.SideB);
        Assert.Equal(SideBSigs(solo), SideBSigs(one));                       // the opponent is rolled exactly as solo
        Assert.Equal(solo.Plan.SideA.Select(SeatSig), one.Plan.SideA.Select(SeatSig));

        var three = RunCoop.CoopDuel(new[] { P(run), P(RunOf("ice", 30), "B"), P(RunOf("myth", 30), "C") }, node, Pack);
        Assert.Equal(3, three.Plan.SideA.Count);
        Assert.Equal(3, three.Plan.SideB.Count);                            // min(4, 1 + 2) = 3 opponents: still N-vs-N
        Assert.Equal(DuelFormat.PvPAlternating, three.Plan.Format);
    }

    // ---- question-mark fights: the +1-per-extra rule, capped at 4 ----

    /// <summary>Each fight kind of a question mark seats the party against the right enemies: Team/Ambush/Miniboss PvE, PvP in PvPAlternating at the wizard's level (not
    /// the node's). The enemy count is the outcome's solo base + one per extra wizard, capped at 4. CONTROL: the per-kind expected count is spelt out, so a wrong base
    /// (or dropping the scaling) would fail; and the PvP fight's enemy level is the wizard level, not the node level.</summary>
    [Theory]
    [InlineData(MysteryKind.Team, 2, 1, 2)]       // solo base TeamSize=2, party 1 -> 2
    [InlineData(MysteryKind.Team, 2, 3, 4)]       // 2 + 2 extra = 4 (cap)
    [InlineData(MysteryKind.Ambush, 3, 1, 3)]     // base 3
    [InlineData(MysteryKind.Ambush, 3, 2, 4)]     // 3 + 1 = 4 (cap)
    [InlineData(MysteryKind.Ambush, 4, 1, 4)]
    [InlineData(MysteryKind.Miniboss, 1, 1, 1)]   // one miniboss
    [InlineData(MysteryKind.Miniboss, 1, 4, 4)]   // 1 + 3 = 4
    [InlineData(MysteryKind.PvP, 1, 1, 1)]
    [InlineData(MysteryKind.PvP, 1, 2, 2)]
    public void Mystery_Scales_ByPartySize(MysteryKind kind, int baseCount, int party, int expectedEnemies)
    {
        var run = RunOf("storm", 25);
        var node = QNode(25);
        var outcome = kind switch
        {
            MysteryKind.Team => new MysteryOutcome(kind) { TeamSize = baseCount },
            MysteryKind.Ambush => new MysteryOutcome(kind) { Enemies = baseCount },
            MysteryKind.PvP => new MysteryOutcome(kind) { WizardLevel = 22 },
            _ => new MysteryOutcome(kind),
        };
        var members = Enumerable.Range(0, party).Select(i => P(RunOf("storm", 25), $"P{i}")).ToArray();
        var plan = RunCoop.CoopForMystery(members, node, Pack, outcome);

        Assert.Equal(kind == MysteryKind.Team ? Math.Max(party, baseCount) : party, plan.Plan.SideA.Count);     // the whole party on side A, and in a team duel the teammates a solo player has (user 2026-12-21)
        Assert.Equal(expectedEnemies, plan.Plan.SideB.Count);               // control: the hand-worked scaled count
        Assert.Equal(kind == MysteryKind.PvP ? DuelFormat.PvPAlternating : DuelFormat.PvE, plan.Plan.Format);
        // The enemy level is the plan level: the wizard's level for PvP (22, not the node's 25), the node's level for a PvE fight.
        Assert.Equal(kind == MysteryKind.PvP ? 22 : 25, plan.Plan.Level);
    }

    /// <summary>A party of one's question-mark fight seats side B exactly as the solo fight does (same enemy rolls) for the kinds that scale off the lone player — Ambush,
    /// PvP and Miniboss. CONTROL: a party of two seats one more enemy, so the enemy rolls really were preserved for the party of one, not coincidentally equal.</summary>
    [Theory]
    [InlineData(MysteryKind.Ambush)]
    [InlineData(MysteryKind.PvP)]
    [InlineData(MysteryKind.Miniboss)]
    public void Mystery_PartyOfOne_SideB_MatchesSolo(MysteryKind kind)
    {
        var run = RunOf("ice", 25);
        var node = QNode(25);
        var outcome = kind switch
        {
            MysteryKind.Ambush => new MysteryOutcome(kind) { Enemies = 3 },
            MysteryKind.PvP => new MysteryOutcome(kind) { WizardLevel = 24 },
            _ => new MysteryOutcome(kind),
        };
        var solo = RunDuels.ForMystery(run, node, Pack, outcome);
        var one = RunCoop.CoopForMystery(new[] { P(run) }, node, Pack, outcome);
        Assert.Equal(SideBSigs(solo), SideBSigs(one));

        var two = RunCoop.CoopForMystery(new[] { P(run), P(RunOf("fire", 25), "B") }, node, Pack, outcome);
        Assert.Equal(solo.Plan.SideB.Count + 1, two.Plan.SideB.Count);      // control: scaling is live
    }

    /// <summary>The co-op question-mark seating is deterministic per (seed, node, party size), and a different run seed gives different enemies. CONTROL: the different-seed
    /// side B differs from the same-seed one, so the determinism assertion is not vacuous.</summary>
    [Fact]
    public void Mystery_Deterministic_PerSeed()
    {
        var node = QNode(25);
        var outcome = new MysteryOutcome(MysteryKind.Ambush) { Enemies = 4 };
        IReadOnlyList<string> Fight(int seed) =>
            SideBSigs(RunCoop.CoopForMystery(new[] { P(RunOf("life", 25, seed), "A"), P(RunOf("death", 25, seed), "B") }, node, Pack, outcome));

        Assert.Equal(Fight(100), Fight(100));                               // same seed -> identical seats
        // CONTROL: across several seeds the seated enemies are NOT all the same (so the determinism check above is not vacuous); the small Arc-1 pool can
        // coincide on any two seeds, so this scans a spread and asserts at least two differ.
        var sigs = new[] { 100, 200, 300, 400, 500 }.Select(Fight).Select(s => string.Join(",", s)).Distinct().Count();
        Assert.True(sigs > 1, "the seeded co-op enemy seating varies with the run seed");
    }

    /// <summary>An Event or Story outcome is not a fight of its own and throws, exactly as the solo <see cref="RunDuels.ForMystery"/> does (an Event node is replayed
    /// as its own kind; a Story is text). CONTROL: a real fight kind (Ambush) does NOT throw at the same node.</summary>
    [Fact]
    public void Mystery_EventAndStory_Throw()
    {
        var node = QNode(25);
        var party = new[] { P(RunOf("fire", 25)) };
        Assert.Throws<ArgumentException>(() => RunCoop.CoopForMystery(party, node, Pack, new MysteryOutcome(MysteryKind.Event) { Event = EventKind.Duel }));
        Assert.Throws<ArgumentException>(() => RunCoop.CoopForMystery(party, node, Pack, new MysteryOutcome(MysteryKind.Story) { StorySeed = 1 }));
        _ = RunCoop.CoopForMystery(party, node, Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 3 });   // control: a fight kind is fine
    }
}
