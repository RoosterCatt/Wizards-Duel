using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E9 P3] The headless CO-OPERATIVE run core (<see cref="RunCoop"/>): the party model + enemy scaling (+1 per extra wizard, capped at 4, bosses too),
/// the one-map/one-run duel plan (the party on side A against the scaled enemies on side B), the path vote with the host's tie-break, each player's own
/// full solo XP and gold, and the knock-out / return / party-down state. Every expectation is worked out by hand from the brief and the rulings, never
/// read back from the code under test. Each rule carries a CONTROL that fails if it breaks, and the SOLO path (a party of one) is proven byte-identical
/// to <see cref="RunDuels.Duel"/> (enemy counts, schools, elite flags, decks and XP all unchanged).
/// </summary>
public sealed class RunCoopTests
{
    private static ContentPack Pack => SampleContent.StarterPack;   // the real Arc-1 enemy content (boss, regulars) — co-op seats the floor's characters

    private static Run RunOf(string school, int level, int health = 400, int seed = 77) => Fx.RunOf(school, level, health: health, seed: seed, arc: 1);

    private static MapNode DuelNode(int level, int id = 3) => new(id, 2, 1, EventKind.Duel, level, Array.Empty<int>());
    private static MapNode BossNode(int level = 45, int id = 99) => new(id, MapMaker.BossRow, 2, EventKind.Boss, level, Array.Empty<int>());

    private static CoopPlayer P(Run run, string person = "p") => new(run, person);

    // ---- comparing plans seat-for-seat (no record equality: SideA/SideB are lists) ----

    private static string SeatSig(SeatPlan s) =>
        $"school={s.School};char={s.Character};cap={s.CardLevelCap};lvl={s.Level};hp={s.StartHealth};person={s.Person};deck={DeckSig(s)};pips={s.ExtraStartingPips};extragear={(s.ExtraGear?.Count ?? 0)}";
    private static string DeckSig(SeatPlan s) => s.Deck is null ? "<none>" : string.Join(",", s.Deck.Cards.Select(c => $"{c.SpellId}x{c.Copies}"));

    private static IReadOnlyList<string> SideBSigs(RunDuelPlan d) =>
        d.Plan.SideB.Select((s, i) => $"{SeatSig(s)};elite={(i < d.EnemyElite.Count && d.EnemyElite[i])}").ToArray();

    // ========== 1. SOLO byte-identity: a party of one is EXACTLY a solo run ==========

    [Theory]
    [InlineData(10)]   // solo seats 1 enemy (level <= 14)
    [InlineData(40)]   // solo seats 2 enemies (level > 30)
    public void SoloByteIdentity_PartyOfOne_RegularDuel_IdenticalToSolo(int level)
    {
        var run = RunOf("fire", level);
        var node = DuelNode(level);
        var solo = RunDuels.Duel(run, node, pack: Pack);
        // A party of one with an EMPTY person (as the solo seat uses): the whole plan must match the solo plan, both sides.
        var coop = RunCoop.CoopDuel(new[] { P(run, "") }, node, Pack);

        Assert.Equal(solo.Plan.Seed, coop.Plan.Seed);
        Assert.Equal(solo.Plan.Level, coop.Plan.Level);
        Assert.Equal(solo.Plan.Format, coop.Plan.Format);
        Assert.Equal(solo.ScalesXpToHistoricSeats, coop.ScalesXpToHistoricSeats);
        Assert.Equal(solo.Plan.SideA.Select(SeatSig), coop.Plan.SideA.Select(SeatSig));   // seat 0 identical (same person, no boon gear, no extra pips)
        Assert.Equal(SideBSigs(solo), SideBSigs(coop));                                    // enemies: count, schools, characters, decks, elite flags
        Assert.Equal(solo.Plan.SideB.Count, coop.Plan.SideB.Count);

        // CONTROL: the check can see a change — a party of two seats one MORE enemy at the same node.
        var two = RunCoop.CoopDuel(new[] { P(run, ""), P(RunOf("ice", level), "") }, node, Pack);
        Assert.NotEqual(solo.Plan.SideB.Count, two.Plan.SideB.Count);
    }

    [Fact]
    public void SoloByteIdentity_PartyOfOne_Boss_IdenticalToSolo()
    {
        var run = RunOf("fire", 45);
        var node = BossNode();
        var solo = RunDuels.Duel(run, node, Pack);      // routes to RunDuels.Boss (grimble + the late missus)
        var coop = RunCoop.CoopDuel(new[] { P(run, "") }, node, Pack);

        Assert.Equal(solo.Plan.Seed, coop.Plan.Seed);
        Assert.Equal(solo.Plan.Level, coop.Plan.Level);
        Assert.Equal(solo.Plan.SideA.Select(SeatSig), coop.Plan.SideA.Select(SeatSig));
        Assert.Equal(SideBSigs(solo), SideBSigs(coop));
        Assert.Equal(2, coop.Plan.SideB.Count);         // boss + its elite, exactly as solo
        Assert.Equal(new[] { false, true }, coop.EnemyElite.Take(2));

        // CONTROL: a party of two makes the boss fight bigger (a regular beside the boss and its elite).
        Assert.Equal(3, RunCoop.CoopDuel(new[] { P(run, ""), P(RunOf("ice", 45), "") }, node, Pack).Plan.SideB.Count);
    }

    [Fact]
    public void SoloByteIdentity_SideBUnaffectedByPersonLabel()
    {
        // The player's own name on side A never shifts an enemy roll: a one-player party with a real name has the same side B as the solo fight.
        var run = RunOf("storm", 20);
        var node = DuelNode(20);
        var solo = RunDuels.Duel(run, node, Pack);
        var named = RunCoop.CoopDuel(new[] { P(run, "Rosamund") }, node, Pack);
        Assert.Equal(SideBSigs(solo), SideBSigs(named));
        Assert.Equal("Rosamund", named.Plan.SideA[0].Person);   // side A carries the name
    }

    // ========== 2. enemy scaling: +1 per extra wizard, capped at 4 (bosses too) ==========

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    public void EnemyScaling_OnePerExtraWizard_FromSoloOne(int partySize, int expected)
    {
        // A node where solo seats exactly ONE enemy (level 10 <= 14): party 2 -> 2, 3 -> 3, 4 -> 4, as the brief lists.
        var node = DuelNode(10);
        var party = Party("fire", 10, partySize);
        Assert.Equal(1, RunDuels.EnemyCount(party[0].Run, node));                       // the solo base really is one
        Assert.Equal(expected, RunCoop.EnemyCount(party[0].Run, node, partySize));
        Assert.Equal(expected, RunCoop.CoopDuel(party, node, Pack).Plan.SideB.Count);   // the plan really seats that many
        // side A always has exactly the party size.
        Assert.Equal(partySize, RunCoop.CoopDuel(party, node, Pack).Plan.SideA.Count);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 4)]
    [InlineData(4, 4)]   // 2 + 3 = 5, capped at 4
    public void EnemyScaling_FromSoloTwo_CapsAtFour(int partySize, int expected)
    {
        // A node where solo seats TWO enemies (level 40 > 30): the +1-per-extra still caps at 4.
        var node = DuelNode(40);
        var party = Party("fire", 40, partySize);
        Assert.Equal(2, RunDuels.EnemyCount(party[0].Run, node));
        Assert.Equal(expected, RunCoop.EnemyCount(party[0].Run, node, partySize));
        Assert.Equal(expected, RunCoop.CoopDuel(party, node, Pack).Plan.SideB.Count);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 4)]
    [InlineData(4, 4)]   // boss(1) + elite(1) + 3 extra = 5, capped at 4
    public void BossScaling_RegularsBesideTheBoss_CapsAtFour(int partySize, int expectedSeats)
    {
        var node = BossNode();
        var party = Party("fire", 45, partySize);
        var coop = RunCoop.CoopDuel(party, node, Pack);
        Assert.Equal(expectedSeats, coop.Plan.SideB.Count);
        // The boss and its elite are always the first two seats, unchanged by the party size.
        Assert.Equal("rogue.grimble-drudge", coop.Plan.SideB[0].Character);
        Assert.Equal("rogue.the-late-missus-drudge", coop.Plan.SideB[1].Character);
        Assert.Equal(new[] { false, true }, coop.EnemyElite.Take(2));
        // The extras beside the boss are regular enemies (their own character or a plain wizard), never a boss-only seat.
        foreach (var extra in coop.Plan.SideB.Skip(2))
            Assert.NotEqual("rogue.grimble-drudge", extra.Character);
        Assert.Equal(expectedSeats, RunCoop.BossSeatCount(bossBaseSeats: 2, partySize: partySize));   // the pure count matches the seated count
    }

    // ========== 3. the extra enemy seats are seeded, deterministic, and never shift an existing roll ==========

    [Fact]
    public void ExtraSeats_AppendedAfterTheSoloEnemies_ExistingRollsUnchanged()
    {
        // The solo fight's enemies must still be the FIRST seats of the co-op fight: scaling appends, it never reorders a roll.
        var run = RunOf("fire", 10);
        var node = DuelNode(10);
        var soloSigs = SideBSigs(RunDuels.Duel(run, node, Pack));                // one enemy
        var party3 = new[] { P(run, "a"), P(RunOf("ice", 10), "b"), P(RunOf("storm", 10), "c") };
        var coopSigs = SideBSigs(RunCoop.CoopDuel(party3, node, Pack));          // three enemies
        Assert.Equal(3, coopSigs.Count);
        Assert.Equal(soloSigs, coopSigs.Take(soloSigs.Count));                   // the solo enemy is seat 0, byte-identical
    }

    [Fact]
    public void ExtraSeats_DeterministicPerSeedNodeAndPartySize()
    {
        // Plain wizards (no Arc-1 enemy content): the side-B SEAT SCHOOLS are rolled from the seed, so a seed change is visible here (a roguelike
        // character tier can collapse to one candidate and hide the roll).
        var plain = Fx.NoEnemyContent;
        var node = DuelNode(10);
        var a = SideBSigs(RunCoop.CoopDuel(PlainParty(10, 3, seed: 77), node, plain));
        var b = SideBSigs(RunCoop.CoopDuel(PlainParty(10, 3, seed: 77), node, plain));
        Assert.Equal(a, b);                                                      // same (seed, node, party size) -> identical seats
        Assert.Equal(3, a.Count);
        // CONTROL: a different run seed gives different enemy rolls.
        var c = SideBSigs(RunCoop.CoopDuel(PlainParty(10, 3, seed: 1234), node, plain));
        Assert.NotEqual(a, c);
    }

    private static CoopPlayer[] PlainParty(int level, int size, int seed)
    {
        var party = new CoopPlayer[size];
        for (int i = 0; i < size; i++) party[i] = new CoopPlayer(Fx.RunOf("fire", level, health: 400, seed: seed, arc: 1), $"p{i}");
        return party;
    }

    // ========== 4. the path vote: majority, host breaks a tie ==========

    [Fact]
    public void PathVote_MostVotesWins()
    {
        var legal = new[] { 10, 11, 12 };
        var votes = new Dictionary<int, int> { [1] = 11, [2] = 11, [3] = 12 };   // 11 has two, 12 one
        Assert.Equal(11, RunCoop.ResolvePathVote(legal, votes, hostId: 1));
        // CONTROL: votes for a node not on offer do not count.
        var stray = new Dictionary<int, int> { [1] = 999, [2] = 12, [3] = 999 };
        Assert.Equal(12, RunCoop.ResolvePathVote(legal, stray, hostId: 1));
    }

    [Fact]
    public void PathVote_Tie_HostBreaksItWithTheirOwnVote()
    {
        var legal = new[] { 10, 11, 12, 13 };
        // Four players, four different nodes: a four-way tie. The host (id 3) voted for 12, so 12 wins.
        var votes = new Dictionary<int, int> { [1] = 10, [2] = 11, [3] = 12, [4] = 13 };
        Assert.Equal(12, RunCoop.ResolvePathVote(legal, votes, hostId: 3));
        // A different host breaks the SAME tie their own way: the result follows the host, not the nodes.
        Assert.Equal(13, RunCoop.ResolvePathVote(legal, votes, hostId: 4));
        // CONTROL: break the tie down to a majority and the host no longer decides (host voted 12, but 11 wins).
        var major = new Dictionary<int, int> { [1] = 10, [2] = 11, [3] = 12, [4] = 11 };   // 11 has two
        Assert.Equal(11, RunCoop.ResolvePathVote(legal, major, hostId: 3));
    }

    [Fact]
    public void PathVote_Tie_HostNotAmongTied_FallsBackToLowestId()
    {
        var legal = new[] { 12, 10, 11 };                     // deliberately not sorted: the fallback is the lowest id, not the first listed
        var votes = new Dictionary<int, int> { [1] = 10, [2] = 11 };   // tie 10 vs 11; the host did not vote for either
        Assert.Equal(10, RunCoop.ResolvePathVote(legal, votes, hostId: 9));
    }

    // ========== 5. per-player XP and gold == the solo numbers (scaling must not change them) ==========

    [Fact]
    public void PerPlayerXp_IsExactlyTheSoloNumber_NotTheScaledPlans()
    {
        var run = RunOf("fire", 40, health: 400);
        var node = DuelNode(40);                              // solo seats 2 enemies; a party of 3 seats 4
        var party = new[] { P(run, "a"), P(RunOf("ice", 40), "b"), P(RunOf("storm", 40), "c") };
        var won = RunLevelsTests.Over(0, false);

        // What the net layer gives each player: the SOLO fight's XP values.
        var (eventXp, enemyXp) = RunCoop.SoloFightXp(run, node, Pack);
        var coopAward = RunEvents.AfterDuel(run, node, won, eventXp, enemyXp, healthLeft: 300);

        // A true solo player's award at the same node, from the same run state.
        var soloPlan = RunDuels.Duel(run, node, Pack);
        var soloAward = RunEvents.AfterDuel(run, node, won, Runs.EventXp(node), Runs.EnemyXp(Pack, soloPlan), healthLeft: 300);
        Assert.Equal((soloAward.Run.Gold, soloAward.Run.Xp, soloAward.Run.Level), (coopAward.Run.Gold, coopAward.Run.Xp, coopAward.Run.Level));

        // CONTROL: had we (wrongly) paid by the SCALED co-op plan (4 enemies), the gold would be HIGHER (gold is per seated enemy).
        var scaledPlan = RunCoop.CoopDuel(party, node, Pack);
        var wrongAward = RunEvents.AfterDuel(run, node, won, eventXp, Runs.EnemyXp(Pack, scaledPlan), healthLeft: 300);
        Assert.True(wrongAward.Run.Gold > coopAward.Run.Gold);
        Assert.Equal(2, enemyXp.Count);                      // the solo list really is the two-enemy fight, not the four-enemy one
        Assert.Equal(4, scaledPlan.Plan.SideB.Count);
    }

    [Fact]
    public void PerPlayerXp_Boss_IsExactlyTheSoloNumber()
    {
        // A boss node does NOT rescale its enemy XP to a historic total, so paying by the scaled plan would inflate the XP. Confirm the solo number holds.
        var run = RunOf("death", 45, health: 2000);
        var node = BossNode();
        var won = RunLevelsTests.Over(0, false);
        var (eventXp, enemyXp) = RunCoop.SoloFightXp(run, node, Pack);
        var soloPlan = RunDuels.Duel(run, node, Pack);
        Assert.Equal(Runs.EnemyXp(Pack, soloPlan), enemyXp);                      // SoloFightXp really is the solo boss fight (boss + its elite)
        Assert.Equal(100, eventXp);                                              // the boss event XP

        var coopAward = RunEvents.AfterDuel(run, node, won, eventXp, enemyXp, healthLeft: 1500);
        var soloAward = RunEvents.AfterDuel(run, node, won, Runs.EventXp(node), Runs.EnemyXp(Pack, soloPlan), healthLeft: 1500);
        Assert.Equal((soloAward.Run.Gold, soloAward.Run.Xp, soloAward.Run.Level), (coopAward.Run.Gold, coopAward.Run.Xp, coopAward.Run.Level));

        // CONTROL: a party of three makes the boss fight 4 seats, whose summed XP is MORE than the solo two-seat fight.
        var scaled = RunCoop.CoopDuel(new[] { P(run, "a"), P(RunOf("ice", 45), "b"), P(RunOf("storm", 45), "c") }, node, Pack);
        Assert.True(Runs.EnemyXp(Pack, scaled).Sum() > enemyXp.Sum());
    }

    // ========== 6. knock-out, return at low health, run ends only when the whole party is down ==========

    [Fact]
    public void ReturnHealth_IsLow_ButAtLeastOne()
    {
        Assert.Equal(100, RunCoop.ReturnHealth(400));        // 25% of 400
        Assert.Equal(1, RunCoop.ReturnHealth(2));            // round(0.5) away from zero = 1, never 0
        Assert.Equal(1, RunCoop.ReturnHealth(1));            // floor at 1
        // CONTROL: it really is a quarter, not full or half.
        Assert.NotEqual(400, RunCoop.ReturnHealth(400));
        Assert.NotEqual(200, RunCoop.ReturnHealth(400));
    }

    [Fact]
    public void PartyDown_OnlyWhenEveryWizardIsOut()
    {
        Assert.False(RunCoop.PartyDown(new[] { 0, 0, 120 }));   // one still up -> the run goes on
        Assert.False(RunCoop.PartyDown(new[] { 1 }));
        Assert.True(RunCoop.PartyDown(new[] { 0, 0, 0 }));      // all out -> the run ends
        Assert.True(RunCoop.PartyDown(new[] { 0, -5 }));        // below zero counts as out
        Assert.False(RunCoop.PartyDown(Array.Empty<int>()));    // no party is not "down"
    }

    [Fact]
    public void AfterWonFight_KnockedOutReturnLow_StandingKeepTheirHealth()
    {
        // Three players: one knocked out (0), two standing. The party won (not all down), so the KO'd one returns at a quarter of their max.
        var next = RunCoop.HealthsAfterWonFight(new[] { (Post: 0, Max: 400), (Post: 310, Max: 900), (Post: 55, Max: 220) });
        Assert.Equal(new[] { 100, 310, 55 }, next);             // 100 = 25% of 400; the standing two keep 310 and 55
        // CONTROL: without the return rule the knocked-out player would stay at 0 — it does not.
        Assert.NotEqual(0, next[0]);
        // The run-ending check is separate: this reconciliation is only called when the fight was WON (at least one standing).
        Assert.False(RunCoop.PartyDown(next));
    }

    // ---- helpers ----

    private static CoopPlayer[] Party(string school, int level, int size, int seed = 77)
    {
        // All players share the run seed/arc/map; each is the same shape here (the per-player school/deck differences are modelled elsewhere).
        var party = new CoopPlayer[size];
        for (int i = 0; i < size; i++) party[i] = new CoopPlayer(Fx.RunOf(school, level, health: 400, seed: seed, arc: 1), $"p{i}");
        return party;
    }
}
