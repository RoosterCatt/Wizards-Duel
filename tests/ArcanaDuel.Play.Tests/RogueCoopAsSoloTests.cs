using ArcanaDuel.Content;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.9, user 2026-12-21, "yes to all five"] The fights of a co-op run have what the fights of a solo run have: teammates in a team duel, the starting pips of an ambush, no elite in a dungeon's first fight.
/// Each beside the solo plan of the same room.</summary>
public sealed class RogueCoopAsSoloTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static IReadOnlyList<CoopPlayer> Party(Run run, int n) => new[] { "fire", "ice", "life", "storm" }.Take(n).Select(s => new CoopPlayer(run with { School = s }, s)).ToArray();

    private static IEnumerable<(Run Run, MapNode Node, MysteryOutcome What)> Marks(MysteryKind kind)
    {
        for (int seed = 1; seed < 60; seed++)
        {
            var run = Runs.New(seed, "fire", 1, Pack);
            foreach (var node in run.Map.Nodes.Where(n => n.Kind == EventKind.Mystery))
                if (Mystery.Roll(run, node) is var o && o.Kind == kind) yield return (run, node, o);
        }
    }

    [Fact]
    public void A_team_duel_fills_the_side_up_to_what_a_solo_player_has()
    {
        var sizes = new HashSet<int>();
        foreach (var (run, node, what) in Marks(MysteryKind.Team))
        {
            sizes.Add(what.TeamSize);
            var solo = RunDuels.ForMystery(run, node, Pack, what).Plan;
            for (int n = 1; n <= 4; n++)
            {
                var plan = RunCoop.CoopForMystery(Party(run, n), node, Pack, what).Plan;
                Assert.Equal(Math.Max(n, solo.SideA.Count), plan.SideA.Count);
                Assert.InRange(plan.SideA.Count, n, 4);
                Assert.Equal(n, plan.SideA.Count(s => s.Person is not null));
                Assert.All(plan.SideA.Skip(n), mate => Assert.True(mate is { Person: null, Deck: not null } && mate.Level == run.Level));
                Assert.Equal(solo.SideA.Skip(1).Take(plan.SideA.Count - n).Select(s => s.School), plan.SideA.Skip(n).Select(s => s.School));        // the first of the solo player's
                Assert.Equal(Math.Min(4, what.TeamSize + n - 1), plan.SideB.Count);                                                                   // CONTROL: the enemies as before
            }
        }
        Assert.True(sizes.Count > 1, "every size of a team");
    }

    [Fact]
    public void An_ambush_gives_everybody_a_pip_for_each_enemy_after_the_first()
    {
        foreach (var (run, node, what) in Marks(MysteryKind.Ambush).Take(20))
            for (int n = 1; n <= 4; n++)
            {
                var plan = RunCoop.CoopForMystery(Party(run, n), node, Pack, what).Plan;
                Assert.All(plan.SideA, s => Assert.Equal(plan.SideB.Count - 1, s.ExtraStartingPips));
                if (n == 1) Assert.Equal(RunDuels.ForMystery(run, node, Pack, what).Plan.SideA[0].ExtraStartingPips, plan.SideA[0].ExtraStartingPips);
            }
        foreach (var (run, node, what) in Marks(MysteryKind.Miniboss).Take(5))
            Assert.All(RunCoop.CoopForMystery(Party(run, 3), node, Pack, what).Plan.SideA, s => Assert.Equal(0, s.ExtraStartingPips));                // CONTROL
    }

    [Fact]
    public void A_dungeons_first_fight_has_no_elite()
    {
        int rooms = 0, elites = 0;
        for (int seed = 1; seed < 80; seed++)
        {
            var run = Runs.New(seed, "fire", 1, Pack);
            foreach (var node in run.Map.Nodes.Where(n => n.Kind == EventKind.Dungeon))
            {
                rooms++;
                var party = Party(run, 3);
                Assert.DoesNotContain(true, RunCoop.CoopDungeonFight(party, node, Pack, 0).EnemyElite);
                elites += RunCoop.CoopDungeonFight(party, node, Pack, 1).EnemyElite.Count(e => e);                                                     // CONTROL: the second is all elites
            }
        }
        Assert.True(rooms > 30 && elites >= 2 * rooms, $"{rooms} {elites}");
    }
}
