using System.Text.Json;
using System.Text.Json.Nodes;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>Task 4 of C4: the saved run, what a quit loses, a broken or older save, and the floors a player has cleared.</summary>
public class RunStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-runstore-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }
    private RunStore Store => new(_folder);
    private string FileOf(string key) => Path.Combine(_folder, $"rogue-{key}.json");

    private static Run Sample()
    {
        var map = MapMaker.Make(21, Arcs.For(2));
        return new Run(
            Seed: 21, School: "storm", Arc: 2, Level: 57, Xp: 1234, Health: 1500, Gold: 88,
            Collection: new Dictionary<string, int> { ["storm.bolt"] = 2, ["fire.ember"] = 1 },
            Deck: new Deck("deck.run", "Run deck", "storm", new[] { new DeckCard("storm.bolt", 2), new DeckCard("fire.ember", 1) })
                { SideCards = new[] { new DeckCard("storm.zap", 1) }, MaxCards = 20, MaxSchoolCopies = 4, FirstPipSchool = "storm", About = "x" },
            GearWorn: new[] { "hat.one" }, GearBag: new[] { "boots.two", "ring.three" },
            Map: map, At: map.Nodes[2].Id, Done: new[] { map.Nodes[0].Id, map.Nodes[2].Id }, Version: Run.CurrentVersion);
    }

    /// <summary>Every field, collections by what they hold (records compare lists by reference, so == would say two equal runs differ).</summary>
    private static void AssertSameRun(Run a, Run b)
    {
        Assert.Equal((a.Seed, a.School, a.Arc, a.Level, a.Xp, a.Health, a.Gold, a.At, a.Version), (b.Seed, b.School, b.Arc, b.Level, b.Xp, b.Health, b.Gold, b.At, b.Version));
        Assert.Equal(a.Collection.OrderBy(p => p.Key), b.Collection.OrderBy(p => p.Key));
        Assert.Equal(a.GearWorn, b.GearWorn);
        Assert.Equal(a.GearBag, b.GearBag);
        Assert.Equal(a.Done, b.Done);
        Assert.Equal(a.Deck is null, b.Deck is null);
        if (a.Deck is { } da && b.Deck is { } db)
        {
            Assert.Equal((da.Id, da.Name, da.School, da.MaxCards, da.MaxCopies, da.MaxSchoolCopies, da.MaxTreasure, da.About, da.FirstPipSchool),
                (db.Id, db.Name, db.School, db.MaxCards, db.MaxCopies, db.MaxSchoolCopies, db.MaxTreasure, db.About, db.FirstPipSchool));
            Assert.Equal(da.Cards, db.Cards);
            Assert.Equal(da.SideCards, db.SideCards);
        }
        Assert.Equal(a.Map.Arc, b.Map.Arc);
        Assert.Equal(a.Map.Nodes.Count, b.Map.Nodes.Count);
        for (int i = 0; i < a.Map.Nodes.Count; i++)
        {
            var x = a.Map.Nodes[i];
            var y = b.Map.Nodes[i];
            Assert.Equal((x.Id, x.Row, x.Column, x.Kind, x.Level), (y.Id, y.Row, y.Column, y.Kind, y.Level));
            Assert.Equal(x.Next, y.Next);
        }
    }

    private static Run Loaded(RunStore store, string player = "Tester")
    {
        Assert.True(store.TryLoad(player, out var run, out var problem), problem);
        Assert.Null(problem);
        return run!;
    }

    // ---- saving ----

    [Fact]
    public void SaveLoad_RoundTrip()
    {
        var run = Sample();
        Assert.True(Store.Save("Tester", run));
        var back = Loaded(Store);
        AssertSameRun(run, back);

        // The file is rogue-<lower-case name>.json, and upper and lower case are one player.
        Assert.Equal(new[] { FileOf("tester") }, Directory.GetFiles(_folder));
        AssertSameRun(run, Loaded(Store, "TESTER"));

        // Control: the comparison is not vacuous. A run that differs in one number or one node does not pass it.
        Assert.ThrowsAny<Exception>(() => AssertSameRun(run with { Gold = run.Gold + 1 }, back));
        Assert.ThrowsAny<Exception>(() => AssertSameRun(run with { Deck = null }, back));
        var changedMap = run.Map with { Nodes = run.Map.Nodes.Select((n, i) => i == 5 ? n with { Level = n.Level + 1 } : n).ToArray() };
        Assert.ThrowsAny<Exception>(() => AssertSameRun(run with { Map = changedMap }, back));
        // Control: another player has no run.
        Assert.False(Store.TryLoad("Other", out _, out string? none));
        Assert.Null(none);
        // A run without a deck and at the floor start (At null) is also whole.
        Assert.True(Store.Save("Tester", run with { Deck = null, At = null, Done = Array.Empty<int>() }));
        var plain = Loaded(Store);
        Assert.Null(plain.Deck);
        Assert.Null(plain.At);
        Assert.Empty(plain.Done);
    }

    [Fact]
    public void Load_AfterQuitMidEvent_IsBeforeTheEvent()
    {
        var before = Sample() with { At = null, Done = Array.Empty<int>() };
        Assert.True(Store.Save("Tester", before));

        // The player steps into an event (health lost, gold spent, the node taken) and the window closes: nothing was saved.
        var inEvent = before with { Health = 10, Gold = before.Gold - 50, At = before.Map.Nodes[0].Id };
        Assert.NotEqual(before.Health, inEvent.Health);
        AssertSameRun(before, Loaded(Store));
        Assert.ThrowsAny<Exception>(() => AssertSameRun(inEvent, Loaded(Store)));   // the half-done event is not in the file

        // Control: once the step is finished and saved, loading gives the new state (the save works, so the above was not a dead file).
        Assert.True(Store.Save("Tester", inEvent));
        AssertSameRun(inEvent, Loaded(Store));
    }

    [Fact]
    public void Reward_NotKept_WhenQuitBeforeStepEnds()
    {
        var run = Sample() with { Xp = 0, Gold = 0, Level = 1, Health = 100, At = null, Done = Array.Empty<int>() };
        Assert.True(Store.Save("Tester", run));

        // A win gives XP, gold and a reward offer; the window closes while the reward is being picked: the step result was never saved.
        var node = run.Map.Nodes[0];
        var step = RunEvents.AfterDuel(run, node, RunLevelsTests.Over(0, false, 4), 30, new long[] { 5 });
        Assert.True(step.OffersReward);
        int gold = (int)Math.Round((10 + node.Level) * RunEvents.GoldMultiplier, MidpointRounding.AwayFromZero);   // one enemy, x1.2 (P1 note 9)
        Assert.Equal((35L, gold), (step.Run.Xp, step.Run.Gold));
        var after = Loaded(Store);
        Assert.Equal((0L, 0, 100, (int?)null), (after.Xp, after.Gold, after.Health, after.At));
        Assert.Empty(after.Done);

        // Control: saved at the end of the step, the reward's gold and XP are there.
        Assert.True(Store.Save("Tester", step.Run));
        var kept = Loaded(Store);
        Assert.Equal((35L, gold, (int?)node.Id), (kept.Xp, kept.Gold, kept.At));
    }

    // ---- a broken save ----

    [Fact]
    public void Load_Corrupt_ReturnsProblem()
    {
        var store = Store;
        Assert.True(store.Save("Tester", Sample()));
        string good = File.ReadAllText(FileOf("tester"));

        string Without(params string[] names)
        {
            var node = JsonNode.Parse(good)!.AsObject();
            foreach (string n in names) Assert.True(node.Remove(n), n);   // the field is really in a good save
            return node.ToJsonString();
        }
        string With(string name, JsonNode? value)
        {
            var node = JsonNode.Parse(good)!.AsObject();
            node[name] = value;
            return node.ToJsonString();
        }

        var broken = new Dictionary<string, string>
        {
            ["garbage"] = "this is not json {{{",
            ["empty file"] = "",
            ["cut off"] = good[..(good.Length / 2)],
            ["json null"] = "null",
            ["not an object"] = "[1,2,3]",
            ["gold missing"] = Without("gold"),
            ["map missing"] = Without("map"),
            ["school missing"] = Without("school"),
            ["version missing"] = Without("version"),
            ["school null"] = With("school", null),
            ["school unknown"] = With("school", "plaid"),
            ["level 0"] = With("level", 0),
            ["level 181"] = With("level", 181),
            ["gold text"] = With("gold", "lots"),
            ["standing on a place that is not on the map"] = With("at", 9999),
        };
        foreach (var (what, text) in broken)
        {
            File.WriteAllText(FileOf("tester"), text);
            bool ok = store.TryLoad("Tester", out var run, out string? problem);   // must not throw
            Assert.False(ok, what);
            Assert.Null(run);
            Assert.False(string.IsNullOrWhiteSpace(problem), what);
            Assert.Equal(text, File.ReadAllText(FileOf("tester")));   // TryLoad does not change the file

            // A new save does not write over it either; the caller deletes it first (the player is asked).
            Assert.False(store.Save("Tester", Sample()), what);
            Assert.Equal(text, File.ReadAllText(FileOf("tester")));
        }
        Assert.Single(Directory.GetFiles(_folder));   // no stray temp or broken-copy files

        // After the delete, saving works again.
        Assert.True(store.Delete("Tester"));
        Assert.True(store.Save("Tester", Sample()));
        AssertSameRun(Sample(), Loaded(store));

        // Control: the good save loaded fine to begin with and has the very fields removed above.
        File.WriteAllText(FileOf("tester"), good);
        AssertSameRun(Sample(), Loaded(store));
    }

    [Fact]
    public void Load_UnknownVersion_ReturnsProblem()
    {
        var store = Store;
        Assert.True(store.Save("Tester", Sample()));
        string good = File.ReadAllText(FileOf("tester"));
        Assert.Equal(1, Run.CurrentVersion);

        foreach (int version in new[] { Run.CurrentVersion + 1, 0, 99 })
        {
            var node = JsonNode.Parse(good)!.AsObject();
            node["version"] = version;
            string text = node.ToJsonString();
            File.WriteAllText(FileOf("tester"), text);
            Assert.False(store.TryLoad("Tester", out var run, out string? problem), $"version {version}");
            Assert.Null(run);
            Assert.Contains("version", problem);
            Assert.Equal(text, File.ReadAllText(FileOf("tester")));
            Assert.False(store.Save("Tester", Sample()));   // an unknown save is not written over
        }

        // A later version may have another shape altogether: still a problem about the version, not a crash.
        File.WriteAllText(FileOf("tester"), "{\"version\":2,\"somethingNew\":[1,2]}");
        Assert.False(store.TryLoad("Tester", out _, out string? later));
        Assert.Contains("version", later);

        // Control: the same file at the current version loads.
        File.WriteAllText(FileOf("tester"), good);
        AssertSameRun(Sample(), Loaded(store));
    }

    // ---- floors cleared ----

    [Fact]
    public void FloorsCleared_SurvivesLostRun()
    {
        var players = new PlayerStore(_folder);
        var runs = Store;
        var player = players.SignIn("Tester", out _)!;
        Assert.Equal(0, player.RogueFloorsCleared);   // control: a new player has cleared none

        Assert.True(runs.Save("Tester", Sample()));
        player = players.SetRogueFloors(player, 2, out bool saved);
        Assert.True(saved);
        Assert.Equal(2, player.RogueFloorsCleared);

        // The run is lost: its save goes. The player's file, and the floors in it, stay (read again from disk by a new store).
        Assert.True(runs.Delete("Tester"));
        Assert.False(runs.TryLoad("Tester", out _, out _));
        Assert.Equal(2, new PlayerStore(_folder).Find("Tester")!.RogueFloorsCleared);
        Assert.Equal(2, new PlayerStore(_folder).SignIn("tester", out _)!.RogueFloorsCleared);

        // Floors are never un-cleared: a smaller number changes nothing, a bigger one counts.
        Assert.Equal(2, players.SetRogueFloors(player, 1, out _).RogueFloorsCleared);
        Assert.Equal(3, players.SetRogueFloors(player, 3, out _).RogueFloorsCleared);
        Assert.Equal(3, new PlayerStore(_folder).Find("Tester")!.RogueFloorsCleared);
        // The run save and the player file are two files: the run's is gone, the player's is there.
        Assert.Empty(Directory.GetFiles(_folder, "rogue-*"));
        Assert.Single(Directory.GetFiles(_folder, "player-*.json"));
    }

    [Fact]
    public void StartFloor_OnlyUpToNextAfterCleared()
    {
        Assert.Equal(new[] { 1 }, RunStore.StartableFloors(0));
        Assert.Equal(new[] { 1, 2 }, RunStore.StartableFloors(1));
        Assert.Equal(new[] { 1, 2, 3 }, RunStore.StartableFloors(2));
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, RunStore.StartableFloors(4));
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, RunStore.StartableFloors(5));    // there is no sixth floor
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, RunStore.StartableFloors(99));
        Assert.Equal(new[] { 1 }, RunStore.StartableFloors(-3));               // control: nonsense is the start
    }
}
