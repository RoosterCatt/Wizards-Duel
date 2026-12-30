using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>The beaten enemies of a player and "Unlock everything" (user, 2026-12-29). Each test names its control.</summary>
public sealed class UnlocksTests : IDisposable
{
    private static readonly ContentPack Pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-unlocks-" + Guid.NewGuid().ToString("N"));
    private readonly PlayerStore _players;
    private Player _sam;

    public UnlocksTests() => _sam = (_players = new PlayerStore(_folder)).SignIn("Sam", out _)!;
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private Player Saved => _players.Find("Sam")!;
    private static DuelRecord Won(params string[] beaten) => new() { School = "fire", Result = DuelResult.Won, Opponent = OpponentKind.Hard, BadgeRules = 1, SideSize = 4, BiggestHit = 5000, Beaten = beaten };
    private static Run RunOf(int floor, int seed = 7) => Runs.New(seed, "fire", floor, Pack);

    [Fact]
    public void A_won_fight_puts_its_enemies_on_the_list_once()
    {
        _sam = _players.Add(_sam, Won("rogue.a", "rogue.b"), out _);
        _sam = _players.Add(_sam, Won("rogue.b", "rogue.c"), out _);
        Assert.Equal(new[] { "rogue.a", "rogue.b", "rogue.c" }, Saved.Beaten);
        Assert.Equal(new[] { "rogue.a", "rogue.b", "rogue.c" }, Unlocks.Owned(Saved).Order());
        Assert.Equal(2, Saved.Duels.Count);
        Assert.All(Saved.Duels, d => Assert.Empty(d.Beaten));                   // the record itself stays as small as it was
    }

    [Theory]
    [InlineData(0, false, 3)]
    [InlineData(1, false, 0)]        // CONTROL: lost
    [InlineData(0, true, 0)]         // CONTROL: fled
    public void The_tally_names_the_enemies_of_a_won_run_fight_and_of_who_came_later(int winner, bool fled, int many)
    {
        var plan = new DuelPlan(DuelFormat.PvE, 3, new[] { new SeatPlan("fire", "Sam") }, new[] { new SeatPlan("ice") { Character = "rogue.a" }, new SeatPlan("ice") { Character = "boss.ice" }, new SeatPlan("ice") { Character = "rogue.b" } });
        var made = RunDuels.Duel(RunOf(1), RunOf(1).Map.Nodes[0], Pack);
        using var session = DuelSession.Start(Pack, made);
        var view = session.View;
        var tally = new DuelTally(plan, new Seat(0, 0), () => new[] { new DuelJoin(2, new Seat(0, 1), new SeatPlan("ice", "Kim"), new SeatPlan("ice") { Character = "rogue.c" }, 0) });
        tally.Add(new DuelStep.DuelOver(winner, 3, fled) { Before = view, After = view });
        Assert.Equal(many, tally.Finished!.Beaten.Count);
        Assert.DoesNotContain("boss.ice", tally.Finished.Beaten);
    }

    [Fact]
    public void Cleared_floors_of_before_count_their_bosses()
    {
        Assert.Empty(Unlocks.Owned(_sam));
        _sam = _players.SetRogueFloors(_sam, 1, out _);
        Assert.Equal(RunEnemies.BossSeats(Arcs.For(1), 1).Order(), Unlocks.Owned(_sam).Order());
        Assert.All(Enumerable.Range(1, 5), n => Assert.All(RunEnemies.BossSeats(Arcs.For(n), 1), id => Assert.True(Unlocks.IsMonster(id))));
    }

    [Fact]
    public void On_opens_everything_and_off_is_where_they_were()
    {
        var gear = Pack.Gear.First(g => RunGear.IsReal(g) && RunGear.Slots.Contains(g.Slot) && !g.SchoolOnly && g.Level <= 50);
        var other = Pack.Gear.First(g => RunGear.IsReal(g) && g.Slot == gear.Slot && g.Id != gear.Id && !g.SchoolOnly && g.Level <= 50);
        _sam = _players.Found(_sam, new[] { gear.Id }, out _);
        _sam = _players.SaveGearSet(_sam, GearSets.PutOn(_sam, Pack, GearSets.At(_sam.GearSets, "fire", 50), gear.Id), out _);
        _sam = _players.Add(_sam, Won("rogue.a"), out _);
        var before = Saved;
        var badges = Badges.EarnedBy(before).Select(b => b.Id).ToArray();
        Assert.Equal(new[] { 1 }, Unlocks.Floors(before));
        Assert.NotNull(GearSets.WhyNot(before, Pack, GearSets.At(before.GearSets, "fire", 50), other.Id));       // CONTROL: locked

        _sam = _players.SetAllOpen(_sam, true, out bool saved);
        Assert.True(saved && Unlocks.IsAllOpen(Saved));
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, Unlocks.Floors(_sam));
        _sam = _players.SaveGearSet(_sam, GearSets.PutOn(_sam, Pack, GearSets.At(GearSets.Own(_sam), "fire", 50), other.Id), out _);
        Assert.Equal(other.Id, GearSets.At(GearSets.Own(_sam), "fire", 50).BySlot[gear.Slot]);
        _sam = _players.Add(_sam, Won("rogue.z") with { Healing = 9000, BiggestHeal = 9000, TimesDown = 0 }, out _);
        _sam = _players.Add(_sam, new TournamentRecord { Place = 1, Entrants = 8, Gentle = false }, out _);
        _sam = _players.SetRogueFloors(_sam, 5, out _);
        _sam = _players.Found(_sam, new[] { other.Id }, out _);
        _sam = _players.Did(_sam, new[] { "late" }, out _);
        _sam = _players.Beat(_sam, new[] { "rogue.y" }, out _);
        _sam = _players.RecordGearSet(_sam, "fire.50", out _);
        _sam = _players.Add(_sam, new RunRecord { Seed = 5, Arc = 5, Points = 90, Stashed = 40, Cleared = true, School = "fire" }, out _);
        Assert.Equal(badges, Badges.EarnedBy(_sam).Select(b => b.Id));

        _players.SetAllOpen(_sam, false, out _);
        var after = Saved;
        Assert.Equal((before.RogueFloorsCleared, before.RunPoints, before.StashGold), (after.RogueFloorsCleared, after.RunPoints, after.StashGold));
        Assert.Equal((before.GearFound, before.Beaten, before.CareerDeeds, before.GearSetsWorn), (after.GearFound, after.Beaten, after.CareerDeeds, after.GearSetsWorn), Same);
        Assert.Equal(gear.Id, GearSets.At(GearSets.Own(after), "fire", 50).BySlot[gear.Slot]);
        Assert.Equal(new[] { 1 }, Unlocks.Floors(after));
        Assert.Equal(badges, Badges.EarnedBy(after).Select(b => b.Id));
        Assert.Equal(0, RunHistoryStats.Of(after.Runs).Runs);
        Assert.Equal(2, after.Duels.Count);                                     // the duels themselves stay in the stats
    }

    private static bool Same((IReadOnlyList<string>, IReadOnlyList<string>, IReadOnlyList<string>, IReadOnlyList<string>) a, (IReadOnlyList<string>, IReadOnlyList<string>, IReadOnlyList<string>, IReadOnlyList<string>) b) =>
        a.Item1.SequenceEqual(b.Item1) && a.Item2.SequenceEqual(b.Item2) && a.Item3.SequenceEqual(b.Item3) && a.Item4.SequenceEqual(b.Item4);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]              // CONTROL: the same run begun without the switch
    public void A_run_begun_with_everything_unlocked_brings_nothing_also_after_the_switch_went_off(bool open)
    {
        if (open) _sam = _players.SetAllOpen(_sam, true, out _);
        var run = RunOf(1) with { GearFound = new[] { Pack.Gear.First(RunGear.IsReal).Id }, Stashed = 30 };
        Assert.True(new RunStore(_folder).Save("Sam", run));
        _sam = _players.SetAllOpen(Saved, false, out _);
        Assert.True(new RunStore(_folder).Save("Sam", run));
        _sam = Unlocks.Cleared(_players, Saved, run, 1);
        _sam = _players.Add(_sam, RunRecord.Of(run, true, DateTime.UtcNow), out _);
        var plan = RunDuels.Duel(run, run.Map.Nodes[0], Pack).Plan;
        _sam = _players.Add(_sam, Unlocks.Of(_sam, run, plan, Won("rogue.a")), out _);
        Assert.Equal(open ? (0, 0, 0, 0) : (1, 30, 1, 1), (_sam.RogueFloorsCleared, _sam.StashGold, _sam.GearFound.Count, _sam.Beaten.Count));
        Assert.Equal(open, _sam.Duels[^1].AllOpen);
        Assert.Equal(open, RunBankText.Ended(run, _sam)[0].Contains("unlocked", StringComparison.Ordinal));
    }

    [Fact]
    public void A_run_with_others_on_a_floor_that_is_locked_again_brings_nothing()
    {
        _sam = Unlocks.Began(_players, _sam, RunOf(4), together: true);
        Assert.False(Unlocks.Counts(_sam, RunOf(4)));
        _sam = Unlocks.Began(_players, _sam, RunOf(1, seed: 8), together: true);
        Assert.True(Unlocks.Counts(_sam, RunOf(1, seed: 8)));                   // CONTROL: the open floor
    }
}
