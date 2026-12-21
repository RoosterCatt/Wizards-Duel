using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [V12, user 2026-12-16] The FIRST fight of a run (row 1) always seats the 55 HP level-1 band-1 regular (rogue.wandering-dust-bunny), never an elite. The only deviation
/// before V12 was the per-seat elite roll (<see cref="RunDuels.EliteChance"/> ~8%), which could seat the nearest Arc-1 elite (rogue.honking-bugle, 285 HP) at row 1.
/// <see cref="RunDuels.EnemySeats"/> now forces every seat Regular for a REAL PvE fight (format PvE, enemyLevel null) at <c>node.Row == 1</c>. Every rule is hand-worked with a
/// CONTROL that fails if the force is removed; the controls scan for a seed whose row-1 elite roll fires under the OLD rule, so the test really exercises the ~8% branch.
/// </summary>
public sealed class V12FirstFightTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private const string Bunny = "rogue.wandering-dust-bunny";   // Death, char level 2, 55 HP, roguelike band 1-3 (holds level 1)
    private const string Bugle = "rogue.honking-bugle";          // Myth elite, 285 HP, nearest Arc-1 elite to level 1

    private static CoopPlayer P(Run run, string person = "") => new(run, person);
    private static string SeatSig(SeatPlan s) => $"school={s.School};char={s.Character};cap={s.CardLevelCap};lvl={s.Level}";
    private static IReadOnlyList<string> SideBSigs(RunDuelPlan d) => d.Plan.SideB.Select((s, i) => $"{SeatSig(s)};elite={(i < d.EnemyElite.Count && d.EnemyElite[i])}").ToArray();

    /// <summary>The real floor-1 start map's first row-1 node (as Row1PinTests uses: First row-1 node), at the floor start level (1), kind Duel.</summary>
    private static (Run Run, MapNode Node) Floor1Row1(int seed, string school = "fire")
    {
        var run = Runs.New(seed, school, 1, Pack);
        return (run, run.Map.Nodes.First(n => n.Row == 1));
    }

    /// <summary>True when, for the real floor-1 row-1 node of this seed, the OLD per-seat elite roll (seat 0, purpose "elite0") would have fired (&lt; EliteChance).</summary>
    private static bool OldEliteWouldFire(int seed, string school = "fire")
    {
        var (run, node) = Floor1Row1(seed, school);
        return new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, "elite0")).NextDouble() < RunDuels.EliteChance;
    }

    /// <summary>The first seed in 1..limit whose row-1 elite roll fires under the old rule (so the OLD code seated a 285 HP elite at row 1).</summary>
    private static int FirstEliteSeed(int limit = 5000)
    {
        for (int seed = 1; seed <= limit; seed++)
            if (OldEliteWouldFire(seed)) return seed;
        throw new Xunit.Sdk.XunitException("No seed in range rolled a row-1 elite under the old rule - the scan must find one for the control to be meaningful.");
    }

    // ---- Task A test 1: solo floor-1 row-1 is ALWAYS the 55 HP regular, never elite ----

    /// <summary>Across many seeds the solo floor-1 row-1 enemy is ALWAYS the 55 HP Wandering Dust Bunny and the slot is NOT flagged elite.</summary>
    [Fact]
    public void SoloRow1_IsAlwaysThe55HpRegular_NeverElite()
    {
        for (int seed = 1; seed <= 300; seed++)
        {
            var (run, node) = Floor1Row1(seed);
            var rd = RunDuels.Duel(run, node, Pack);
            Assert.Single(rd.Plan.SideB);                                  // level 1 -> one enemy
            Assert.Equal(Bunny, rd.Plan.SideB[0].Character);
            Assert.False(rd.EnemyElite[0], $"seed {seed} row-1 slot must not be elite");
            var built = DuelSetup.Build(Pack, rd.Plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));
            Assert.Equal(55, built.State.TeamB[0].MaxHealth);
        }
    }

    /// <summary>CONTROL: a seed whose row-1 elite roll FIRES under the old rule. Before V12 this seated the 285 HP Honking Bugle (elite); after V12 it is forced to the
    /// 55 HP Bunny, not elite. This asserts the POST-change behaviour; it FAILS on the pre-change code (the enemy was the Bugle, the flag true), which is the control.</summary>
    [Fact]
    public void Control_EliteFiringSeed_IsForcedToRegular()
    {
        int seed = FirstEliteSeed();
        Assert.True(OldEliteWouldFire(seed));                              // the old elite roll really fires for this seed
        var (run, node) = Floor1Row1(seed);
        var rd = RunDuels.Duel(run, node, Pack);

        Assert.Equal(Bunny, rd.Plan.SideB[0].Character);                  // NOT the Bugle the old rule seated
        Assert.NotEqual(Bugle, rd.Plan.SideB[0].Character);
        Assert.False(rd.EnemyElite[0]);                                   // NOT elite (the old rule flagged it true)
        var built = DuelSetup.Build(Pack, rd.Plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));
        Assert.Equal(55, built.State.TeamB[0].MaxHealth);                 // 55, not 285
    }

    // ---- Task A test 2: co-op row-1 ----

    /// <summary>[V12 spec: "in co-op every enemy of that first fight is 55 HP."] A co-op party of 2, 3 and 4 at floor-1 row-1 seats EVERY enemy as the SAME 55 HP level-1
    /// enemy (the Wandering Dust Bunny, Death, 55 HP) - repeats intended, bypassing the next-nearest-regular pick - and none is flagged elite. Uses an elite-firing seed so
    /// the force is exercised. CONTROL: every seat's character id, base health (55) and school match the Bunny and no flag is elite - before this revision the extra co-op
    /// seats were the 150 HP Candlewick Scout (and seat 0 could be the 285 HP elite Bugle), so this fails on the pre-revision code.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void CoopRow1_EveryEnemyIsThe55HpEnemy_NoneElite(int partySize)
    {
        int seed = FirstEliteSeed();
        var (run, node) = Floor1Row1(seed);
        var party = Enumerable.Range(0, partySize).Select(i => P(run, i == 0 ? "" : $"P{i}")).ToArray();
        var plan = RunCoop.CoopDuel(party, node, Pack);

        Assert.Equal(partySize, plan.Plan.SideB.Count);                   // solo 1 + one per extra wizard (capped at 4)
        Assert.All(plan.Plan.SideB, s =>
        {
            Assert.Equal(Bunny, s.Character);                             // every seat is the SAME 55 HP enemy, not the 150 HP Candlewick Scout
            Assert.Equal(55, Pack.CharacterById(s.Character!).Build.BaseMaxHealth);
            Assert.Equal("death", s.School);
        });
        Assert.All(plan.EnemyElite, e => Assert.False(e));                // none elite
    }

    /// <summary>A co-op party of ONE at floor-1 row-1 is byte-identical to the solo row-1 plan (same side-B seats, characters, levels, elite flags). Scanned over many seeds,
    /// including the elite-firing ones, so the parity holds through the forced branch.</summary>
    [Fact]
    public void CoopRow1_PartyOfOne_IsByteIdenticalToSolo()
    {
        for (int seed = 1; seed <= 200; seed++)
        {
            var (run, node) = Floor1Row1(seed);
            var solo = RunDuels.Duel(run, node, Pack);
            var one = RunCoop.CoopDuel(new[] { P(run) }, node, Pack);
            Assert.Equal(SideBSigs(solo), SideBSigs(one));
        }
    }

    // ---- Task A test 3: a NON-row-1 node is UNCHANGED (the elite roll still works off row 1) ----

    /// <summary>A mid-floor Duel node (row 2, level 8) still rolls elites: an elite-firing seed at that node seats the 285 HP Honking Bugle with the flag true, proving the
    /// force is gated on row 1 only. CONTROL: the same seed at ROW 1 is the 55 HP Bunny, not the Bugle - the one changed knob is the row.</summary>
    [Fact]
    public void MidFloorNode_StillRollsElite_OffRow1()
    {
        // A row-2 Duel node at level 8: an elite seat there is the Honking Bugle (band 6-10 holds level 8).
        MapNode Mid(int id) => new(id, 2, 1, EventKind.Duel, 8, Array.Empty<int>());
        int found = -1;
        for (int seed = 1; seed <= 5000 && found < 0; seed++)
        {
            var run = Fx.RunOf("fire", 8, seed: seed, arc: 1);
            var node = Mid(3);
            if (new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, "elite0")).NextDouble() < RunDuels.EliteChance)
                found = seed;
        }
        Assert.True(found > 0, "a mid-floor elite seed must exist for the control");

        var midRun = Fx.RunOf("fire", 8, seed: found, arc: 1);
        var midNode = Mid(3);
        var midPlan = RunDuels.Duel(midRun, midNode, Pack);
        Assert.Equal(Bugle, midPlan.Plan.SideB[0].Character);             // off row 1 the elite roll still fires
        Assert.True(midPlan.EnemyElite[0]);

        // CONTROL: the SAME seed at a real row-1 node is forced to the Bunny, not the Bugle.
        var (r1Run, r1Node) = Floor1Row1(found);
        var r1Plan = RunDuels.Duel(r1Run, r1Node, Pack);
        Assert.Equal(Bunny, r1Plan.Plan.SideB[0].Character);
        Assert.False(r1Plan.EnemyElite[0]);
    }

    /// <summary>A mid-floor node's side-B seat is pinned (school, character, deck cap, level, elite flag) so a regression that disturbed the off-row-1 rolls would fail here.
    /// These values are identical before and after the V12 change (the change touches row 1 only), which is the byte-identical proof the brief asks for: this same
    /// assertion passed on the pre-change code and passes after.</summary>
    [Fact]
    public void MidFloorNode_SideB_Fingerprint_Pinned()
    {
        var run = Fx.RunOf("fire", 8, seed: 77, arc: 1);
        var node = new MapNode(3, 2, 1, EventKind.Duel, 8, Array.Empty<int>());
        var rd = RunDuels.Duel(run, node, Pack);
        Assert.Equal(new[] { "school=fire;char=rogue.candlewick-scout;cap=8;lvl=;elite=False" }, SideBSigs(rd));
    }

    // ---- F-q22: an arc with NO 55 HP level-1 enemy keeps its row-1 fight FULLY unchanged (elite flag included) ----

    /// <summary>The V12 first-enemy gate resolves only for an arc that actually has the 55 HP level-1 regular: Arc 1 is the Wandering Dust Bunny; Arcs 2-5 (no roguelike
    /// content in the pack yet) resolve to null, so their row-1 fights keep ordinary seating. This pins the gate (F-q22).</summary>
    [Fact]
    public void FirstFightEnemy_IsArc1Bunny_NullForContentlessArcs()
    {
        Assert.Equal(Bunny, RunEnemies.FirstFightEnemy(Pack, 1));
        Assert.Equal(55, Pack.CharacterById(Bunny).Build.BaseMaxHealth);
        for (int arc = 2; arc <= 5; arc++)
            Assert.Null(RunEnemies.FirstFightEnemy(Pack, arc));          // no 55 HP level-1 regular on these floors -> gate off
    }

    /// <summary>F-q22 CONTROL: a row-1 fight on an arc WITHOUT the 55 HP enemy (Arc 2, start level 50) is left fully unchanged - the elite roll still decides the flag, so an
    /// elite-firing seed keeps its slot flagged elite (the V12 force does NOT fire). This is the behaviour that would REGRESS under an unconditional row-1 force (it would
    /// clear the flag); the firstFight-null gate preserves it. Since 0.8.4.4 the seat is an Arc-2 ELITE character (the kept flag picks the kind).</summary>
    [Fact]
    public void Arc2Row1_WithoutThe55HpEnemy_KeepsEliteFlag_Unchanged()
    {
        int found = -1;
        for (int seed = 1; seed <= 5000 && found < 0; seed++)
        {
            var run = Runs.New(seed, "fire", 2, Pack);                   // floor 2, start level 50; no 55 HP Arc-2 enemy
            var node = run.Map.Nodes.First(n => n.Row == 1);
            if (new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, "elite0")).NextDouble() < RunDuels.EliteChance)
                found = seed;
        }
        Assert.True(found > 0, "an Arc-2 row-1 elite seed must exist for the F-q22 control");

        var r = Runs.New(found, "fire", 2, Pack);
        var n = r.Map.Nodes.First(x => x.Row == 1);
        Assert.Null(RunEnemies.FirstFightEnemy(Pack, r.Arc));            // gate is OFF for this arc
        var plan = RunDuels.Duel(r, n, Pack);
        Assert.Equal((2, RoguelikeKind.Elite), (Pack.CharacterById(plan.Plan.SideB[0].Character!).Roguelike!.Arc, Pack.CharacterById(plan.Plan.SideB[0].Character!).Roguelike!.Kind));   // an Arc-2 elite
        Assert.True(plan.EnemyElite[0]);                                // the elite flag is NOT forced off -> F-q22 honored
    }
}
