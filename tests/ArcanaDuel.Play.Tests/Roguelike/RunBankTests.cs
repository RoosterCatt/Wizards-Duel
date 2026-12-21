using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>Items 10 and 11: the points of a solo run, the upgrades they buy, and the gold stash (<see cref="RunBank"/>). Design: docs/superpowers/specs/2026-12-18-stash-and-points-design.md.</summary>
public sealed class RunBankTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-bank-" + Guid.NewGuid().ToString("N"));
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly DateTime When = new(2026, 12, 18, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static Run New(int floor = 1, string school = "fire", int seed = 7) => Runs.New(seed, school, floor, Pack);
    private static MapNode Node(EventKind kind, int id = 40) => new(id, 5, 2, kind, 10, Array.Empty<int>());

    private static DuelStep.DuelOver Over(int winner, bool fled) => new(winner, 3, fled) { Before = null!, After = null! };

    // ---- points ----

    [Fact]
    public void Only_a_won_step_scores_by_the_competitive_rule()
    {
        int After(EventKind kind, bool won) => RunBank.Scored(new StepResult(New(), RunOver: false, OffersReward: won) { Won = won }, Node(kind)).Score.Total;
        Assert.Equal(1, After(EventKind.Duel, true));
        Assert.Equal(1, After(EventKind.PvPDuel, true));
        Assert.Equal(1, After(EventKind.Dungeon, true));
        Assert.Equal(6, After(EventKind.Boss, true));
        foreach (var kind in new[] { EventKind.Bazaar, EventKind.Campfire, EventKind.Treasure }) Assert.Equal(0, After(kind, true));
        Assert.InRange(After(EventKind.Mystery, true), 1, 4);      // a question mark that was a fight (N-q17): 1, or 3 or 4 for an ambush
        foreach (var kind in new[] { EventKind.Duel, EventKind.PvPDuel, EventKind.Dungeon, EventKind.Boss, EventKind.Mystery }) Assert.Equal(0, After(kind, false));      // fled
    }

    [Fact]
    public void The_floor_boss_beaten_adds_the_floor_and_fleeing_it_adds_nothing()
    {
        var run = New();
        var boss = run.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        var done = RunEvents.Finished(run, boss);
        Assert.Equal(1 + 5 + 2, RunBank.Scored(new StepResult(done, false, true) { Won = true }, boss).Score.Total);
        Assert.Equal(0, RunBank.Scored(new StepResult(done, false, false), boss).Score.Total);
    }

    [Fact]
    public void A_run_s_record_pays_five_points_for_each_point_of_score_won_or_lost()
    {
        var run = New() with { Score = new PlayerScore(Fights: 9), Stashed = 150 };
        foreach (bool cleared in new[] { true, false })
        {
            var record = RunRecord.Of(run, cleared, When);
            Assert.Equal((45, 150, (int?)7), (record.Points, record.Stashed, record.Seed));
        }
        Assert.Equal((0, 0), (RunRecord.Of(New(), false, When).Points, RunRecord.Of(New(), false, When).Stashed));
    }

    // ---- the player's file ----

    private (PlayerStore Store, Player Player) SignedIn()
    {
        var store = new PlayerStore(_folder);
        return (store, store.SignIn("Tess", out _)!);
    }

    [Fact]
    public void A_run_that_ends_puts_its_points_and_gold_in_the_player_s_file_once()
    {
        var (store, player) = SignedIn();
        var run = New() with { Score = new PlayerScore(Fights: 3), Stashed = 80 };
        player = store.Add(player, RunRecord.Of(run, false, When), out bool saved);
        Assert.True(saved);
        Assert.Equal((15, 80), (player.RunPoints, player.StashGold));

        // The save of an ended run could not be deleted, so the same run ends again: it is not paid twice.
        player = store.Add(player, RunRecord.Of(run, false, When), out _);
        Assert.Equal((15, 80), (player.RunPoints, player.StashGold));

        // CONTROL: another run is paid; a record from before this update (no seed) pays nothing and blocks nothing.
        player = store.Add(player, new RunRecord { School = "fire", Arc = 1 }, out _);
        player = store.Add(player, RunRecord.Of(run with { Seed = 8 }, false, When), out _);
        Assert.Equal((30, 160), (player.RunPoints, player.StashGold));
        var read = store.Find("Tess")!;
        Assert.Equal((30, 160), (read.RunPoints, read.StashGold));
    }

    [Fact]
    public void A_player_s_file_from_before_has_no_points_and_no_stash()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, $"player-{PlayerName.Key("Old")}.json"), "{\"name\":\"Old\",\"sinceUtc\":\"2026-01-01T00:00:00Z\",\"duels\":[]}");
        var old = new PlayerStore(_folder).Find("Old")!;
        Assert.Equal((0, 0), (old.RunPoints, old.StashGold));
    }

    [Fact]
    public void Spending_takes_the_points_and_the_gold_and_refuses_what_is_no_longer_there()
    {
        var (store, player) = SignedIn();
        player = store.Add(player, RunRecord.Of(New() with { Score = new PlayerScore(Fights: 50), Stashed = 90 }, true, When), out _);       // 250 points, 90 gold
        var both = new RunUpgrades(Gear: true, Cards: true, Gold: 60);
        Assert.Equal(200, both.Points);
        var after = store.Spend(player, both, 1, out bool paid);
        Assert.True(paid);
        Assert.Equal((50, 30), (after.RunPoints, after.StashGold));

        // A second open copy of the game still shows 250 points: the file decides, nothing is taken.
        var late = store.Spend(player, both, 1, out bool again);
        Assert.False(again);
        Assert.Equal((50, 30), (late.RunPoints, late.StashGold));
        Assert.Equal(50, store.Find("Tess")!.RunPoints);
    }

    [Fact]
    public void What_can_be_bought_and_how_much_gold_goes_along()
    {
        Assert.Equal((100, 100, 100, 5), (RunBank.GearPrice, RunBank.CardsPrice, RunBank.GoldPerFloor, RunBank.PointsPerScore));
        Assert.Equal(100, RunBank.MaxGold(340, 1));
        Assert.Equal(300, RunBank.MaxGold(340, 3));
        Assert.Equal(340, RunBank.MaxGold(340, 4));
        Assert.Equal(0, RunBank.MaxGold(0, 1));
        Assert.Null(RunBank.WhyNot(0, 0, new RunUpgrades(), 1));
        Assert.Null(RunBank.WhyNot(100, 0, new RunUpgrades(Gear: true), 1));
        Assert.NotNull(RunBank.WhyNot(99, 0, new RunUpgrades(Cards: true), 1));
        Assert.NotNull(RunBank.WhyNot(199, 0, new RunUpgrades(Gear: true, Cards: true), 1));
        Assert.NotNull(RunBank.WhyNot(0, 500, new RunUpgrades(Gold: 101), 1));
        Assert.NotNull(RunBank.WhyNot(0, 50, new RunUpgrades(Gold: 51), 1));
        Assert.NotNull(RunBank.WhyNot(0, 50, new RunUpgrades(Gold: -1), 1));
    }

    // ---- the stash ----

    [Fact]
    public void Gold_goes_into_the_stash_and_back_until_the_bazaar_is_left()
    {
        var run = New() with { Gold = 70, Stashed = 40 };          // 40 from an earlier bazaar of this run
        var put = RunBank.PutIn(run, 50);
        Assert.Equal((20, 90), (put.Gold, put.Stashed));
        Assert.Equal((0, 110), (RunBank.PutIn(put, 50).Gold, RunBank.PutIn(put, 50).Stashed));       // never more than the purse holds
        Assert.Equal(put, RunBank.PutIn(put, 0));
        Assert.Equal(put, RunBank.PutIn(put, -5));
        Assert.Equal(run, RunBank.TakeBack(put, stashedBefore: 40));                                 // what came in here goes back, the 40 stay
        Assert.Equal(run, RunBank.TakeBack(run, stashedBefore: 40));
    }

    [Fact]
    public void The_stash_and_the_score_are_in_the_run_s_save_and_an_old_save_has_none()
    {
        var store = new RunStore(_folder);
        var run = RunBank.PutIn(New() with { Gold = 70, Score = new PlayerScore(Fights: 4, Bosses: 1), StartGear = "x" }, 50);
        Assert.True(store.Save("Tess", run));
        Assert.True(store.TryLoad("Tess", out var back, out _));
        Assert.Equal((20, 50, 9, "x"), (back!.Gold, back.Stashed, back.Score.Total, back.StartGear));

        string path = Directory.GetFiles(_folder, "rogue-*.json").Single();
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        foreach (string field in new[] { "score", "stashed", "startGear" }) Assert.True(json.Remove(field));
        File.WriteAllText(path, json.ToJsonString());
        Assert.True(store.TryLoad("Tess", out var old, out _));
        Assert.Equal((0, 0, null), (old!.Stashed, old.Score.Total, old.StartGear));

        json["stashed"] = -1;
        File.WriteAllText(path, json.ToJsonString());
        Assert.False(store.TryLoad("Tess", out _, out string? problem));
        Assert.NotNull(problem);
    }

    // ---- the upgrades ----

    /// <summary>[task 7.8] On floors 2 to 5 the wizard starts in a set: a piece of it would be 100 points for nothing. CONTROL: without the rule these runs were offered one.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void No_piece_is_offered_that_the_wizard_starts_in(int floor)
    {
        var pools = RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!;          // the start sets stand in the pools
        var pack = RunPools.Apply(SampleContent.PackWithLanes(pools.CardLanes()), pools);
        foreach (string school in DuelSetup.Schools)
            for (int seed = 1; seed <= 60; seed++)
            {
                var run = Runs.New(seed, school, floor, pack);
                Assert.NotEmpty(run.GearWorn);
                var pieces = RunBank.GearPieces(run, pack);
                Assert.Equal(3, pieces.Distinct().Count());
                Assert.Empty(pieces.Intersect(run.GearWorn));
                Assert.All(pieces, id => Assert.Contains(id, RunBank.WearStartGear(run, pack, id).GearWorn));
            }
    }

    [Fact]
    public void The_floor_1_piece_is_a_level_5_one_and_is_worn_at_level_1()
    {
        foreach (string school in DuelSetup.Schools)
        {
            var run = New(school: school);
            var pieces = RunBank.GearPieces(run, Pack);
            Assert.Equal(3, pieces.Distinct().Count());
            Assert.Equal(pieces, RunBank.GearPieces(run, Pack));                       // the same run offers the same three
            foreach (string id in pieces)
            {
                var piece = Pack.GearById(id);
                Assert.Equal(5, piece.Level);
                Assert.True(RunGear.FitsSchool(piece, school));
                Assert.False(RunGear.CanWear(run, piece));                             // control: not without the upgrade
                var worn = RunBank.WearStartGear(run, Pack, id);
                Assert.Contains(id, worn.GearWorn);
                Assert.Empty(worn.GearBag);
                Assert.Equal(run.Health + piece.MaxHealth, worn.Health);

                // Off and on again at level 1, and every other level 5 piece keeps its level.
                var off = RunGear.Unequip(worn, Pack, id).Run;
                Assert.True(RunGear.Equip(off, Pack, id).Ok);
                var other = Pack.Gear.First(g => RunGear.IsReal(g) && g.Level == 5 && g.Id != id && RunGear.FitsSchool(g, school));
                Assert.False(RunGear.CanWear(worn, other));
            }
        }
    }

    [Fact]
    public void Floor_2_offers_gear_of_its_own_level_and_makes_no_exception()
    {
        var run = New(floor: 2);
        foreach (string id in RunBank.GearPieces(run, Pack))
        {
            Assert.Equal(50, Pack.GearById(id).Level);
            var worn = RunBank.WearStartGear(run, Pack, id);
            Assert.Contains(id, worn.GearWorn);
            Assert.Null(worn.StartGear);
        }
    }

    [Fact]
    public void The_bought_pack_is_the_victory_pack_and_moves_no_other_roll()
    {
        var run = New();
        var offer = RunRewards.BoughtPackOffer(run, Pack)!;
        Assert.True(offer.IsPack);
        Assert.Contains(offer.PackChoices!, o => o.IsUniversal);
        Assert.Equal(7, offer.PackChoices!.Count(o => o.IsSchool));
        Assert.InRange(offer.PackCount, 1, Rewards.VictoryPackSize);
        Assert.Equal(offer.PackChoices!.SelectMany(o => o.Cards).Select(c => c.Id), RunRewards.BoughtPackOffer(run, Pack)!.PackChoices!.SelectMany(o => o.Cards).Select(c => c.Id));

        var start = RunRewards.StartPackOffer(run, Pack)!.Cards.Select(c => c.Id).ToArray();
        var geared = RunBank.WearStartGear(run, Pack, RunBank.GearPieces(run, Pack)[0]);
        Assert.Equal(start, RunRewards.StartPackOffer(geared, Pack)!.Cards.Select(c => c.Id));
    }

    [Fact]
    public void A_won_duel_says_so_and_a_fled_one_does_not()
    {
        Assert.False(new StepResult(New(), false, true).Won);
        var run = New();
        var node = Runs.NextNodes(run)[0] with { Kind = EventKind.Duel };
        Assert.True(RunEvents.AfterDuel(run, node, Over(winner: 0, fled: false), 10, new long[] { 5 }).Won);
        Assert.False(RunEvents.AfterDuel(run, node, Over(winner: 1, fled: true), 10, new long[] { 5 }).Won);
        Assert.False(RunEvents.AfterDuel(run, node, Over(winner: 1, fled: false), 10, new long[] { 5 }).Won);
    }
}
