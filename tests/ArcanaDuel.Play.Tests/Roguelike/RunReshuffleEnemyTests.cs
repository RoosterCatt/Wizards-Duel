using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// N-duel item 13 (user ruling 2026-12-18, N-q5): in a roguelike fight an ENEMY wizard whose deck runs dry shuffles its discard pile back into its main deck instead of being
/// knocked out; the player and teammates keep today's rule. The engine rule itself (exact rolls, controls) is <c>ReshuffleWhenEmptyTests</c> in the Core tests. Here: the real
/// run plan builders (solo and co-op) put the flag on side B and only there, the flag reaches the built CardPiles, and it travels with the plan (no new net message).
/// </summary>
public class RunReshuffleEnemyTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static Run RunOf(string school, int level, int seed = 77) => Fx.RunOf(school, level, health: 400, seed: seed, arc: 1);
    private static MapNode Node(int level, EventKind kind, int id = 3) => new(id, 2, 1, kind, level, Array.Empty<int>());
    private static MapNode BossNode(int level = 45, int id = 99) => new(id, MapMaker.BossRow, 2, EventKind.Boss, level, Array.Empty<int>());
    private static CoopPlayer P(Run run, string person = "") => new(run, person);

    private static DuelSetup.Built Build(DuelPlan plan) =>
        DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>()));

    /// <summary>Every enemy seat flagged and every side-A seat (the player, teammates, co-op friends) not, in the plan AND in the piles the plan builds.</summary>
    private static void AssertEnemiesOnly(DuelPlan plan)
    {
        Assert.NotEmpty(plan.SideB);
        Assert.All(plan.SideB, s => Assert.True(s.ReshuffleWhenEmpty));
        Assert.All(plan.SideA, s => Assert.False(s.ReshuffleWhenEmpty));
        var built = Build(plan);
        Assert.All(built.State.TeamB, c => Assert.True(c.Cards!.ReshuffleWhenEmpty));       // it reaches the piles of every enemy (plain wizard and character alike)
        Assert.All(built.State.TeamA, c => Assert.False(c.Cards!.ReshuffleWhenEmpty));      // and of nobody on the player's side
    }

    /// <summary>Nobody flagged, in the plan AND in the built piles: today's rule (a PvP opponent of a run).</summary>
    private static void AssertNoneFlagged(DuelPlan plan)
    {
        Assert.All(plan.SideA.Concat(plan.SideB), s => Assert.False(s.ReshuffleWhenEmpty));
        var built = Build(plan);
        Assert.All(built.State.TeamA.Concat(built.State.TeamB), c => Assert.False(c.Cards!.ReshuffleWhenEmpty));
    }

    [Fact]
    public void A_solo_PvE_fight_flags_every_enemy_and_not_the_player()
    {
        var run = RunOf("fire", 45);
        AssertEnemiesOnly(RunDuels.Duel(run, Node(45, EventKind.Duel), Pack).Plan);
    }

    [Fact]
    public void A_solo_boss_fight_flags_the_boss_and_its_elite()
    {
        var plan = RunDuels.Duel(RunOf("fire", 45), BossNode(), Pack).Plan;
        Assert.All(plan.SideB, s => Assert.NotNull(s.Character));                          // the boss seats are characters of the card file: the other seating path
        Assert.True(plan.SideB.Count >= 2);
        AssertEnemiesOnly(plan);
    }

    [Fact]
    public void A_PvP_opponent_of_a_run_is_NOT_flagged_out_of_cards_stays_a_loss()
    {
        // Revision (cycle 1): item 13 is about PvE deck longevity. An opponent that can never run out would strengthen the computer in PvP, which only the user may order,
        // so a PvPDuel node's opponent and a question mark's PvP wizard stay on today's rule.
        var run = RunOf("fire", 30);
        var pvp = RunDuels.Duel(run, Node(30, EventKind.PvPDuel), Pack).Plan;
        Assert.Equal(DuelFormat.PvPAlternating, pvp.Format);
        AssertNoneFlagged(pvp);
        var mystery = RunDuels.ForMystery(RunOf("fire", 45), Node(45, EventKind.Mystery, 7), Pack, new MysteryOutcome(MysteryKind.PvP) { WizardLevel = 30 }).Plan;
        Assert.Equal(DuelFormat.PvPAlternating, mystery.Format);
        AssertNoneFlagged(mystery);
    }

    [Fact]
    public void A_question_mark_team_fight_flags_the_enemies_not_the_computer_teammates()
    {
        var plan = RunDuels.ForMystery(RunOf("fire", 45), Node(45, EventKind.Mystery, 7), Pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 }).Plan;
        Assert.Equal(3, plan.SideA.Count);                                                  // the player and two teammates: none flagged
        AssertEnemiesOnly(plan);
    }

    [Fact]
    public void Co_op_fights_flag_every_enemy_and_none_of_the_party()
    {
        var party = new[] { P(RunOf("fire", 45)), P(RunOf("ice", 45), "B") };
        AssertEnemiesOnly(RunCoop.CoopDuel(party, Node(45, EventKind.Duel), Pack).Plan);
        AssertNoneFlagged(RunCoop.CoopDuel(party, Node(30, EventKind.PvPDuel), Pack).Plan);          // a co-op PvPDuel node is PvP: unflagged, like solo
        var boss = RunCoop.CoopDuel(party, BossNode(), Pack).Plan;
        Assert.Equal(3, boss.SideB.Count);                                                  // boss, its elite and one extra regular for the second wizard: the extra seat is flagged too
        AssertEnemiesOnly(boss);
    }

    [Fact]
    public void CONTROL_a_plain_non_roguelike_seat_is_not_flagged_and_builds_unflagged_piles()
    {
        var plan = new DuelPlan(DuelFormat.PvE, 11, new[] { new SeatPlan("fire", "") }, new[] { new SeatPlan("storm") }) { Level = 50 };
        Assert.False(plan.SideB[0].ReshuffleWhenEmpty);                                     // the default
        var built = Build(plan);
        Assert.False(built.State.TeamA[0].Cards!.ReshuffleWhenEmpty);
        Assert.False(built.State.TeamB[0].Cards!.ReshuffleWhenEmpty);                       // a non-roguelike PvE enemy keeps "out of cards is a loss"
        // And the flag itself is what builds a flagged pile (so the assertions above see a change).
        var flagged = Build(plan with { SideB = new[] { plan.SideB[0] with { ReshuffleWhenEmpty = true } } });
        Assert.True(flagged.State.TeamB[0].Cards!.ReshuffleWhenEmpty);
        Assert.False(flagged.State.TeamA[0].Cards!.ReshuffleWhenEmpty);
    }

    [Fact]
    public void The_flag_travels_in_the_plan_so_no_net_message_is_needed()
    {
        // Every computer builds its piles from the plan the host sent: the Start message's JSON carries the seat flag, and an older seat (no field) reads false.
        var plan = RunDuels.Duel(RunOf("fire", 45), Node(45, EventKind.Duel), Pack).Plan;
        var sent = new NetMessage.Start(1, plan, new Seat(0, 0));
        var got = Assert.IsType<NetMessage.Start>(NetMessage.Parse(sent.ToLine()));
        Assert.All(got.Plan.SideB, s => Assert.True(s.ReshuffleWhenEmpty));
        Assert.All(got.Plan.SideA, s => Assert.False(s.ReshuffleWhenEmpty));
        AssertEnemiesOnly(got.Plan);                                                        // and it builds the same flagged piles on the receiving computer

        var old = (NetMessage.Start)NetMessage.Parse(System.Text.Encoding.UTF8.GetBytes(
            System.Text.Encoding.UTF8.GetString(sent.ToLine()).Replace("\"reshuffleWhenEmpty\":true", "\"x\":0")))!;
        Assert.All(old.Plan.SideB, s => Assert.False(s.ReshuffleWhenEmpty));               // CONTROL: without the field it is false, and the replace above really removed it
    }
}
