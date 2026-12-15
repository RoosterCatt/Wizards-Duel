using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E9 P5a, W8] The co-op dungeon's three scaled fights (<see cref="RunCoop.CoopDungeonFight"/>): the co-op analogue of the solo <see cref="RunEvents.DungeonFights"/>. The load-bearing
/// gate is byte-identity — a party of ONE seats each of the three fights exactly as the solo dungeon does (same enemies, same rolls, same XP-seat flag), because co-op reuses the SAME seed
/// purposes and stages; a bigger party seats more enemies the one +1-per-extra-wizard way. Each test names its control (a reading that fails if the rule breaks).
/// </summary>
public sealed class RunCoopDungeonTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static Run RunAt(string school, int seed) => Runs.New(seed, school, 1, Pack);
    private static MapNode Dungeon(int level = 10, int id = 20) => new(id, 5, 1, EventKind.Dungeon, level, Array.Empty<int>());

    private static IEnumerable<(string? School, string? Character, int? Level)> SideB(RunDuelPlan p) =>
        p.Plan.SideB.Select(s => (s.School, s.Character, s.Level));

    [Fact]
    public void PartyOfOne_EachDungeonFight_IsByteIdenticalToSolo()
    {
        var run = RunAt("storm", 778899);
        var node = Dungeon();
        var solo = RunEvents.DungeonFights(run, node, Pack);
        var one = new[] { new CoopPlayer(run, "") };

        Assert.Equal(RunCoop.DungeonFightCount, solo.Count);               // three fights, as the net layer sequences
        for (int i = 0; i < RunCoop.DungeonFightCount; i++)
        {
            var coop = RunCoop.CoopDungeonFight(one, node, Pack, i);
            Assert.Equal(SideB(solo[i].Duel), SideB(coop));               // same enemies, same seeded rolls, same stage
            Assert.Equal(solo[i].Duel.EnemyElite, coop.EnemyElite);       // same elite flags
            Assert.Equal(solo[i].Duel.ScalesXpToHistoricSeats, coop.ScalesXpToHistoricSeats);
            Assert.Single(coop.Plan.SideA);                               // one party wizard on side A
        }

        // CONTROL: a party of two seats the party on side A and (for the regular/elite fights) one more enemy, so the equality above is a real party-of-one match, not a constant.
        var two = new[] { new CoopPlayer(run, "A"), new CoopPlayer(run with { School = "ice" }, "B") };
        var coop0Two = RunCoop.CoopDungeonFight(two, node, Pack, 0);
        Assert.Equal(2, coop0Two.Plan.SideA.Count);
        Assert.True(coop0Two.Plan.SideB.Count >= RunCoop.CoopDungeonFight(one, node, Pack, 0).Plan.SideB.Count);
        Assert.True(coop0Two.Plan.SideB.Count > 1 || RunDuels.EnemyCount(run, node) + 1 > RunCoop.MaxEnemies);  // +1 per extra wizard (unless capped)
    }

    [Fact]
    public void DungeonFightIndex_OutOfRange_Throws()
    {
        var one = new[] { new CoopPlayer(RunAt("fire", 11), "") };
        Assert.Throws<ArgumentOutOfRangeException>(() => RunCoop.CoopDungeonFight(one, Dungeon(), Pack, 3));
    }

    [Fact]
    public void Dungeon_MinibossFight_SeatsMinibossKind_NotScaledPastTheCap()
    {
        // The third fight is the miniboss: in solo one miniboss; co-op scales it the +1-per-extra way like the mystery miniboss (capped at MaxEnemies). It is byte-identical to solo at party-of-one.
        var run = RunAt("myth", 4242);
        var node = Dungeon(level: 12);
        var one = new[] { new CoopPlayer(run, "") };
        var solo = RunEvents.DungeonFights(run, node, Pack)[2].Duel;
        var coop = RunCoop.CoopDungeonFight(one, node, Pack, 2);
        Assert.Equal(SideB(solo), SideB(coop));
        Assert.False(coop.ScalesXpToHistoricSeats);                        // the miniboss fight keeps its count (no historic-XP rescale), as solo
        var four = Enumerable.Range(0, 4).Select(i => new CoopPlayer(run, $"P{i}")).ToArray();
        Assert.True(RunCoop.CoopDungeonFight(four, node, Pack, 2).Plan.SideB.Count <= RunCoop.MaxEnemies);
    }
}
