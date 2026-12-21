using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Usernames, what is counted from a duel, the statistics, and the files.</summary>
public sealed class PlayerTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-players-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }
    private PlayerStore Store => new(_folder);

    // ---- names ----

    [Theory]
    [InlineData("RoosterCat", "RoosterCat")]
    [InlineData("  RoosterCat ", "RoosterCat")]
    [InlineData("a1", "a1")]
    [InlineData("x-_-x", "x-_-x")]
    [InlineData("con", "con")]
    public void Good_names(string typed, string shown) => Assert.Equal(shown, PlayerName.Clean(typed, out _));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a")]
    [InlineData("Rooster Cat")]
    [InlineData("12345678901234567")]
    [InlineData("..\\up")]
    [InlineData("a/b")]
    [InlineData("--")]
    [InlineData("Rööster")]
    [InlineData("tab\tname")]
    public void Bad_names_say_why(string? typed)
    {
        Assert.Null(PlayerName.Clean(typed, out string? why));
        Assert.False(string.IsNullOrWhiteSpace(why));
    }

    // ---- files ----

    [Fact]
    public void Roostercat_and_RoosterCat_are_one_player()
    {
        var first = Store.SignIn("RoosterCat", out _)!;
        Store.Add(first, new DuelRecord { School = "fire" }, out bool saved);
        Assert.True(saved);
        foreach (string typed in new[] { "roostercat", "ROOSTERCAT", " rOOSTERcAT " })
        {
            var again = Store.SignIn(typed, out _)!;
            Assert.Equal("RoosterCat", again.Name);      // as it was first written
            Assert.Single(again.Duels);
        }
        Assert.Single(Store.All());
        Store.SignIn("RoosterCat2", out _);              // control: another name is another player
        Assert.Equal(2, Store.All().Count);
    }

    [Fact]
    public void A_duel_comes_back_from_the_file_as_it_was()
    {
        var duel = new DuelRecord
        {
            WhenUtc = new DateTime(2026, 12, 3, 20, 15, 0, DateTimeKind.Utc), Result = DuelResult.Fled, Format = DuelFormat.PvPAlternating, SideSize = 4,
            Opponent = OpponentKind.People, School = "myth", Against = new[] { "ice", "ice" }, PeopleAgainst = new[] { "Friend" }, PeopleWith = new[] { "Mate" },
            Rounds = 12, DamageDealt = 3456, DamageTaken = 222, Healing = 99, BiggestHit = 700, BiggestHitSpell = "myth.x", Knockouts = 2, TimesDown = 1,
            Casts = 9, Fizzles = 2, Criticals = 1, Spells = new Dictionary<string, int> { ["myth.x"] = 5, ["myth.y"] = 4 },
        };
        Store.Add(Store.SignIn("Tester", out _)!, duel, out _);
        var back = Assert.Single(Store.Find("TESTER")!.Duels);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(duel), System.Text.Json.JsonSerializer.Serialize(back));
        Assert.Equal(DateTimeKind.Utc, back.WhenUtc.Kind);
    }

    [Fact]
    public void Two_open_games_do_not_lose_each_others_duels()
    {
        var inOne = Store.SignIn("Tester", out _)!;
        var inOther = Store.SignIn("tester", out _)!;
        Store.Add(inOne, new DuelRecord { School = "fire" }, out _);
        var after = Store.Add(inOther, new DuelRecord { School = "ice" }, out _);
        Assert.Equal(new[] { "fire", "ice" }, after.Duels.Select(d => d.School));
    }

    [Fact]
    public void An_older_game_keeps_what_a_newer_one_counted()
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "player-tester.json");
        File.WriteAllText(path, """
            {"name":"Tester","sinceUtc":"2026-01-01T00:00:00Z","laterToo":"x","duels":[{"school":"fire","prismsUsed":3}]}
            """);
        Store.Add(Store.SignIn("Tester", out _)!, new DuelRecord { School = "ice" }, out bool saved);
        Assert.True(saved);
        using var file = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal("x", file.RootElement.GetProperty("laterToo").GetString());
        Assert.Distinct(file.RootElement.EnumerateObject().Select(p => p.Name));
        var duels = file.RootElement.GetProperty("duels");
        Assert.Equal(2, duels.GetArrayLength());
        Assert.Equal(3, duels[0].GetProperty("prismsUsed").GetInt32());
        Assert.False(duels[1].TryGetProperty("prismsUsed", out _));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("{\"name\":\"Tester\"}")]
    [InlineData("{\"name\":\"Tester\",\"sinceUtc\":\"2026-01-01T00:00:00Z\",\"duels\":[null]}")]
    public void A_broken_file_is_put_aside_not_written_over(string text)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "player-tester.json"), text);
        var fresh = Store.SignIn("Tester", out _)!;
        Assert.Empty(fresh.Duels);
        Assert.Equal(text, File.ReadAllText(Assert.Single(Directory.GetFiles(_folder, "*.broken-*"))));
        Assert.Single(Store.All());
    }

    [Fact]
    public void A_file_that_is_held_by_another_program_is_left_alone()
    {
        Store.Add(Store.SignIn("Tester", out _)!, new DuelRecord { School = "fire" }, out _);
        using (File.Open(Path.Combine(_folder, "player-tester.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(Store.SignIn("Tester", out string? why));
            Assert.Contains("could not be opened", why);
        }
        Assert.Single(Store.SignIn("Tester", out _)!.Duels);
    }

    [Fact]
    public void Everybody_is_listed_last_played_first()
    {
        foreach (string name in new[] { "Old", "Newer" }) Store.SignIn(name, out _);
        Store.Add(Store.Find("Old")!, new DuelRecord { WhenUtc = DateTime.UtcNow.AddDays(1) }, out _);
        Assert.Equal(new[] { "Old", "Newer" }, Store.All().Select(p => p.Name));
        Assert.Empty(new PlayerStore(Path.Combine(_folder, "nowhere")).All());
    }

    // ---- roguelike runs (item 14) ----

    private static RunRecord FinishedRun(string school = "fire", int arc = 1, int level = 20, bool cleared = false) =>
        new() { WhenUtc = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc), School = school, Arc = arc, RowsDone = 7, NodesDone = 7, Level = level, Gold = 345, Cleared = cleared };

    [Fact]
    public void A_run_is_saved_with_the_player_and_read_back_whole_and_nothing_else_changes()
    {
        var made = Store.SignIn("Tester", out _)!;
        var withDuel = Store.Add(made, new DuelRecord { School = "fire" }, out _);
        Assert.Empty(made.Runs);                                                              // control: a new player has none

        var after = Store.Add(withDuel, FinishedRun("ice", 2, 61, cleared: true), out bool saved);
        Assert.True(saved);
        after = Store.Add(after, FinishedRun("fire", 1, 20), out _);
        var read = new PlayerStore(_folder).Find("Tester")!;
        Assert.Equal(2, read.Runs.Count);
        Assert.Equal(FinishedRun("ice", 2, 61, cleared: true), read.Runs[0] with { FromLater = null });
        Assert.Equal(FinishedRun("fire", 1, 20), read.Runs[1] with { FromLater = null });              // oldest first
        Assert.Equal(("ice", 2, 7, 7, 61, 345, true), (read.Runs[0].School, read.Runs[0].Arc, read.Runs[0].RowsDone, read.Runs[0].NodesDone, read.Runs[0].Level, read.Runs[0].Gold, read.Runs[0].Cleared));
        Assert.Equal(after.Runs.Count, read.Runs.Count);

        // A run is no duel: the duels, their statistics and the other fields are as before.
        Assert.Single(read.Duels);
        Assert.Equal(1, read.Stats.All.Duels);
        Assert.Equal((withDuel.RogueFloorsCleared, withDuel.GearSetsWorn.Count, withDuel.Badge), (read.RogueFloorsCleared, read.GearSetsWorn.Count, read.Badge));
        Assert.Null(read.Tournaments);
    }

    [Fact]
    public void A_player_file_from_before_has_no_runs_and_still_loads_and_a_later_runs_field_is_written_back()
    {
        Store.Add(Store.SignIn("Old", out _)!, new DuelRecord { School = "fire" }, out _);
        string path = Path.Combine(_folder, "player-old.json");

        // As an older game wrote it (no "runs" at all), and with "runs": null: both load with no runs, and a run can be added.
        foreach (string patch in new[] { "remove", "null" })
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            node.Remove("runs");
            if (patch == "null") node["runs"] = null;
            File.WriteAllText(path, node.ToJsonString());
            var loaded = new PlayerStore(_folder).Find("Old")!;
            Assert.Single(loaded.Duels);
            Assert.Empty(loaded.Runs ?? Array.Empty<RunRecord>());
            Assert.Equal(0, RunHistoryStats.Of(loaded.Runs).Runs);
            var after = Store.Add(loaded, FinishedRun(), out bool saved);
            Assert.True(saved);
            Assert.Single(new PlayerStore(_folder).Find("Old")!.Runs);
            Assert.Single(after.Runs);
            Assert.Single(after.Duels);
        }

        // A field of a LATER version inside a run record is kept when the file is written again.
        var raw = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        raw["runs"]![0]!["laterToo"] = "x";
        File.WriteAllText(path, raw.ToJsonString());
        Store.Add(Store.Find("Old")!, FinishedRun("ice"), out _);
        using var file = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        var runs = file.RootElement.GetProperty("runs");
        Assert.Equal(2, runs.GetArrayLength());
        Assert.Equal("x", runs[0].GetProperty("laterToo").GetString());
    }

    // ---- gear found (0.8.4.4, task 6.1) ----

    private static readonly ContentPack RunPack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;

    [Fact]
    public void Found_gear_is_listed_once_in_the_order_found_and_nothing_new_writes_nothing()
    {
        var made = Store.SignIn("Tester", out _)!;
        Assert.Empty(made.GearFound);                                                         // control: a new player has none
        var after = Store.Found(made, new[] { "gear.a", "gear.b", "gear.a" }, out bool saved);
        Assert.True(saved);
        Assert.Equal(new[] { "gear.a", "gear.b" }, after.GearFound);

        string path = Path.Combine(_folder, "player-tester.json");
        File.SetLastWriteTimeUtc(path, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(new[] { "gear.a", "gear.b" }, Store.Found(after, new[] { "gear.b" }, out saved).GearFound);
        Assert.False(saved);
        Store.Found(after, Array.Empty<string>(), out _);
        // The player as they were before: the file knows better, so nothing is written, and the list comes back whole.
        Assert.Equal(new[] { "gear.a", "gear.b" }, Store.Found(made, new[] { "gear.a" }, out saved).GearFound);
        Assert.False(saved);
        Assert.Equal(2020, File.GetLastWriteTimeUtc(path).Year);

        Store.Found(made, new[] { "gear.c" }, out saved);                                     // an old copy of the player adds to the file's list, it does not replace it
        Assert.True(saved);
        Assert.Equal(new[] { "gear.a", "gear.b", "gear.c" }, new PlayerStore(_folder).Find("Tester")!.GearFound);
    }

    [Fact]
    public void Every_piece_that_reaches_a_run_is_found_when_the_run_is_saved_and_stays_found_when_the_run_is_lost()
    {
        var runs = new RunStore(_folder);
        Store.SignIn("Tester", out _);
        Store.SignIn("Other", out _);
        IReadOnlyList<string> Found() => Store.Find("Tester")!.GearFound;
        string[] hats = RunPack.Gear.Where(g => RunGear.IsReal(g) && !g.SchoolOnly && g.Slot == "hat" && g.Level <= 50).OrderBy(g => g.Level).ThenBy(g => g.Id).Select(g => g.Id).ToArray();

        // The start set of floor 2.
        var run = Runs.New(5, "ice", 2, RunPack) with { Gold = 100000 };
        Assert.NotEmpty(run.GearWorn);
        Assert.True(runs.Save("Tester", run));
        Assert.Equal(run.GearWorn, Found());

        // A piece won or found (a chest, a dungeon): to the bag, and one that is worn at once.
        run = RunGear.Gain(run, RunPack, hats[0], equip: false);
        run = RunGear.Gain(run, RunPack, hats[^1], equip: true);
        // Bought and sold again before the save; bought to replace the worn hat, which is sold; the new one sold off the wizard.
        var stock = new BazaarStock(Array.Empty<BazaarOffer>(), new[] { hats[1], hats[^2] });
        run = Bazaar.BuyGear(run, stock, RunPack, hats[1]).Run;
        run = Bazaar.SellGear(run, RunPack, hats[1]).Run;
        var replaced = Bazaar.BuyGearReplacing(run, stock, RunPack, hats[^2]);
        Assert.True(replaced.Ok);
        run = replaced.Run.GearWorn.Contains(hats[^2]) ? Bazaar.SellWorn(replaced.Run, RunPack, hats[^2]).Run : Bazaar.SellGear(replaced.Run, RunPack, hats[^2]).Run;
        string[] sold = { hats[1], hats[^2] };
        Assert.All(sold, id => Assert.DoesNotContain(id, run.GearWorn.Concat(run.GearBag)));
        Assert.DoesNotContain(hats[1], Found());                                             // control: nothing is written before the run is saved
        Assert.True(runs.Save("Tester", run));
        Assert.Superset(new HashSet<string>(new[] { hats[0], hats[1], hats[^1], hats[^2] }), Found().ToHashSet());
        Assert.Equal(Found().Distinct(), Found());

        // The run is lost, sold out or given up: the list stays. A new run adds the piece bought with points.
        int before = Found().Count;
        Assert.True(runs.Delete("Tester"));
        var second = Runs.New(6, "fire", 1, RunPack);
        string start = RunBank.GearPieces(second, RunPack)[0];
        Assert.True(runs.Save("Tester", RunBank.WearStartGear(second, RunPack, start)));
        Assert.Contains(start, Found());
        Assert.InRange(Found().Count, before, before + 1);
        var third = Runs.New(7, "storm", 3, RunPack);                                         // a start piece sold before the run was ever recorded
        string soldFirst = third.GearWorn.First(id => !Found().Contains(id));
        Assert.True(runs.Save("Tester", Bazaar.SellWorn(third, RunPack, soldFirst).Run));
        Assert.Contains(soldFirst, Found());
        Assert.Empty(Store.Find("Other")!.GearFound);                                         // control: nobody else found anything
        Assert.True(runs.Save("Ghost", run));                                                 // somebody without a player file: no file is made
        Assert.Null(Store.Find("Ghost"));
    }

    [Fact]
    public void A_run_saved_before_there_was_a_list_counts_what_it_holds_and_a_save_keeps_its_list()
    {
        var runs = new RunStore(_folder);
        Store.SignIn("Tester", out _);
        var run = Roguelike.Fx.RunOf("fire", 50) with { GearWorn = new[] { "gear.worn" }, GearBag = new[] { "gear.bag" } };
        Assert.True(runs.Save("Tester", RunGear.Take(run, "gear.new")));
        Assert.Equal(new[] { "gear.new", "gear.worn", "gear.bag" }, Store.Find("Tester")!.GearFound);
        Assert.True(runs.TryLoad("Tester", out var loaded, out _));
        Assert.Equal(new[] { "gear.new" }, loaded!.GearFound);

        string path = Directory.GetFiles(_folder, "rogue-*.json").Single();
        var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.True(node.Remove("gearFound"));
        File.WriteAllText(path, node.ToJsonString());
        Assert.True(runs.TryLoad("Tester", out loaded, out string? problem), problem);
        Assert.Empty(loaded!.GearFound);
    }

    [Fact]
    public void A_player_file_from_before_has_no_gear_and_a_broken_list_does_not_lose_the_player()
    {
        Store.Add(Store.SignIn("Old", out _)!, new DuelRecord { School = "fire" }, out _);
        string path = Path.Combine(_folder, "player-old.json");
        foreach (var (found, sets, left, whole) in new[]
        {
            ("", "", 0, 0), ("null", "null", 0, 0), ("7", "\"x\"", 0, 0), ("{}", "{}", 0, 0),
            ("[1, null, \"gear.a\", {}, \"\", \"gear.a\"]", "[7, null, {}, {\"school\":\"fire\"}, {\"school\":\"fire\",\"level\":\"high\",\"bySlot\":{}}, {\"school\":\"fire\",\"level\":50,\"bySlot\":{\"hat\":null}}, {\"school\":\"fire\",\"level\":50,\"bySlot\":[1]}, {\"school\":\"ice\",\"level\":50,\"bySlot\":{\"hat\":\"gear.a\"}}]", 1, 1),
        })
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            node.Remove("gearFound");
            node.Remove("gearSets");
            if (found != "") node["gearFound"] = System.Text.Json.Nodes.JsonNode.Parse(found);
            if (sets != "") node["gearSets"] = System.Text.Json.Nodes.JsonNode.Parse(sets);
            File.WriteAllText(path, node.ToJsonString());
            var read = Store.Find("Old")!;
            Assert.Single(read.Duels);
            Assert.Equal((left, whole), (read.GearFound.Count, read.GearSets.Count));
            Assert.Equal(whole, GearSets.Worn(GearSets.Own(read), RunPack, "ice", 60).LeftOut.Count);       // and it can be asked for a duel ("gear.a" is in no pack)
            Assert.True(Store.Found(read, new[] { "gear.z" }, out bool saved).GearFound.Contains("gear.z") && saved);
        }
        Assert.Empty(Directory.GetFiles(_folder, "*.broken-*"));
    }

    [Fact]
    public void A_later_versions_fields_stay_in_the_file_when_gear_and_sets_are_saved()
    {
        Store.SignIn("Tester", out _);
        string path = Path.Combine(_folder, "player-tester.json");
        var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        node["later"] = "x";
        node["gearSets"] = System.Text.Json.Nodes.JsonNode.Parse("[{\"school\":\"ice\",\"level\":50,\"bySlot\":{\"hat\":\"gear.a\"},\"laterToo\":\"y\"}]");
        File.WriteAllText(path, node.ToJsonString());
        var player = Store.Found(Store.Find("Tester")!, new[] { "gear.a" }, out _);
        player = Store.SaveGearSet(player, GearSets.TakeOff(player.GearSets[0], "hat"), out bool saved);
        Assert.True(saved);
        Store.SaveGearSet(player, GearSets.At(player.GearSets, "fire", 60), out _);
        using var file = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal("x", file.RootElement.GetProperty("later").GetString());
        Assert.Equal("y", file.RootElement.GetProperty("gearSets")[0].GetProperty("laterToo").GetString());
        Assert.Empty(file.RootElement.GetProperty("gearSets")[0].GetProperty("bySlot").EnumerateObject());
        Assert.Equal(2, file.RootElement.GetProperty("gearSets").GetArrayLength());
    }

    // ---- counting ----

    private static readonly Spell Bolt = Attack("fire.bolt", "Bolt", "fire", 2, 100, 200);
    private static readonly Seat Me = new(0, 0), Friend = new(0, 1), Rival = new(1, 0), Rival2 = new(1, 1);

    private static CastHit Hit(Seat who, int damage = 0, int healing = 0, bool crit = false, bool down = false) =>
        new(who, damage, healing, 0, crit, false, false, down, false, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>());

    private static DuelPlan TwoPlan(string? rival = null, bool easy = false, Difficulty? difficulty = null) => new(DuelFormat.PvE, 1,
        new[] { new SeatPlan("fire", "You"), new SeatPlan("storm", "Friend") },
        new[] { new SeatPlan("ice", rival, difficulty ?? (easy ? Difficulty.Easy : Difficulty.Medium)), new SeatPlan("death", null, difficulty ?? (easy ? Difficulty.Easy : Difficulty.Medium)) });

    private static DuelRecord? Count(DuelPlan plan, params DuelStep[] steps)
    {
        var tally = new DuelTally(plan, Me);
        foreach (var s in steps) tally.Add(s);
        return tally.Finished;
    }

    [Fact]
    public void Only_what_the_players_own_wizard_did_is_counted()
    {
        var v = TwoVsTwo();
        var down = TwoVsTwo(enemy1Down: true);
        DuelStep.Cast Cast(Seat who, CastOutcome outcome, int own, params CastHit[] hits) => new(who, Bolt, false, outcome, hits, own) { Before = v, After = v };

        var d = Count(TwoPlan(),
            Cast(Me, CastOutcome.Resolved, 0, Hit(Rival, 150, crit: true), Hit(Rival2, 90, down: true)),   // 240, best 150, one down, one critical
            Cast(Me, CastOutcome.Fizzled, 0),
            Cast(Me, CastOutcome.Rejected, 0),
            Cast(Me, CastOutcome.Resolved, 40, Hit(Friend, healing: 60)),                                  // 100 healing
            Cast(Friend, CastOutcome.Resolved, 30, Hit(Rival, 999, down: true)),                           // not mine
            Cast(Rival, CastOutcome.Resolved, 0, Hit(Me, 70), Hit(Friend, 80)),                            // 70 taken
            new DuelStep.OverTimeTicked(Rival2, 25, false, "fire") { Before = v, After = down, Source = Me },      // 25 dealt, one down
            new DuelStep.OverTimeTicked(Rival, 500, false, "storm") { Before = v, After = v, Source = Friend },    // not mine
            new DuelStep.OverTimeTicked(Me, 15, false, "ice") { Before = v, After = v, Source = Rival },           // 15 taken
            new DuelStep.OverTimeTicked(Friend, 33, true, "") { Before = v, After = v, Source = Me },              // 33 healing
            new DuelStep.OverTimeTicked(Me, 44, true, "") { Before = v, After = v, Source = Friend },              // not mine
            new DuelStep.Defeated(Me) { Before = v, After = v },
            new DuelStep.Defeated(Friend) { Before = v, After = v },
            new DuelStep.DuelOver(0, 7, false) { Before = v, After = v })!;

        Assert.Equal((265, 85, 133, 150, "fire.bolt"), (d.DamageDealt, d.DamageTaken, d.Healing, d.BiggestHit, d.BiggestHitSpell));
        Assert.Equal((2, 1, 2, 1, 1), (d.Knockouts, d.TimesDown, d.Casts, d.Fizzles, d.Criticals));
        Assert.Equal(2, Assert.Single(d.Spells).Value);
        Assert.Equal((DuelResult.Won, 7, 2, "fire", DuelFormat.PvE), (d.Result, d.Rounds, d.SideSize, d.School, d.Format));
        Assert.Equal(new[] { "ice", "death" }, d.Against);
        Assert.Equal(new[] { "Friend" }, d.PeopleWith);
        Assert.Empty(d.PeopleAgainst);
    }

    [Theory]
    [InlineData(Difficulty.Easy, OpponentKind.Gentle)]
    [InlineData(Difficulty.Medium, OpponentKind.Hard)]
    [InlineData(Difficulty.Hard, OpponentKind.Hard)]
    public void Only_Easy_computers_are_Gentle_for_the_badges_Medium_and_Hard_both_count_as_Hard(Difficulty difficulty, OpponentKind kind)
    {
        var v = TwoVsTwo();
        var over = new DuelStep.DuelOver(0, 3, false) { Before = v, After = v };
        Assert.Equal(kind, Count(TwoPlan(difficulty: difficulty), over)!.Opponent);
        // One Easy computer beside a Medium one is not a Gentle duel (as before: every computer has to be simple).
        var mixed = TwoPlan() with { SideB = new[] { new SeatPlan("ice", null, Difficulty.Easy), new SeatPlan("death", null, difficulty) } };
        Assert.Equal(difficulty == Difficulty.Easy ? OpponentKind.Gentle : OpponentKind.Hard, Count(mixed, over)!.Opponent);
    }

    [Fact]
    public void Results_and_opponents()
    {
        var v = TwoVsTwo();
        DuelRecord? Over(int? winner, bool fled, DuelEnding? ending = null, DuelPlan? plan = null)
        {
            var over = new DuelStep.DuelOver(winner, 3, fled) { Before = v, After = v };
            return Count(plan ?? TwoPlan(), ending is { } e ? over with { Ending = e } : over);
        }
        Assert.Equal(DuelResult.Won, Over(0, false)!.Result);
        Assert.Equal(DuelResult.Lost, Over(1, false)!.Result);
        Assert.Equal(DuelResult.Drawn, Over(null, false)!.Result);
        Assert.Equal(DuelResult.Fled, Over(1, true)!.Result);
        Assert.Equal(DuelResult.Won, Over(0, false, DuelEnding.OtherSideLeft)!.Result);
        Assert.Null(Over(null, false, DuelEnding.ConnectionLost));
        Assert.Null(Over(null, false, DuelEnding.OutOfStep));

        Assert.Equal(OpponentKind.Hard, Over(0, false)!.Opponent);
        Assert.Equal(OpponentKind.Gentle, Over(0, false, plan: TwoPlan(easy: true))!.Opponent);
        var people = Over(0, false, plan: TwoPlan("Friendo", easy: true))!;
        Assert.Equal(OpponentKind.People, people.Opponent);
        Assert.Equal(new[] { "Friendo" }, people.PeopleAgainst);
    }

    /// <summary>In one against one, what one player deals the other takes. Each side counts on its own, so this checks both.</summary>
    [Fact]
    public async Task Two_players_counts_of_one_duel_fit_together()
    {
        int ticks = 0, minions = 0;
        for (int seed = 1; seed <= 25; seed++)
        {
            var plan = new DuelPlan(DuelFormat.PvPAlternating, seed, new[] { new SeatPlan(null, "Ann") }, new[] { new SeatPlan(null, "Ben") });
            var sessions = new DuelSession[2];
            var links = new[] { new Cross(() => sessions[1], new Seat(0, 0)), new Cross(() => sessions[0], new Seat(1, 0)) };
            // Ann's first message may only go out once Ben's session is there, so Ben starts first and his link waits for hers.
            sessions[1] = DuelSession.Start(SampleContent.StarterPack, plan, new Seat(1, 0), links[1]);
            sessions[0] = DuelSession.Start(SampleContent.StarterPack, plan, new Seat(0, 0), links[0]);
            var tallies = new[] { new DuelTally(plan, new Seat(0, 0)), new DuelTally(plan, new Seat(1, 0)) };
            // Taken, but not dealt by the other person: what a wizard does to itself (Eyebrows on Fire) and what minions do to it.
            var own = new (int Damage, int Falls)[2];
            var onMinions = new int[2];   // dealt, but taken by no person
            await Task.WhenAll(Enumerable.Range(0, 2).Select(i => Task.Factory.StartNew(() =>
                new AutoPlayer(sessions[i], AutoPlayer.Policy.Sensible, seed).Run(TimeSpan.FromSeconds(30), s =>
                {
                    if (s is DuelStep.OverTimeTicked) Interlocked.Increment(ref ticks);
                    Seat me = new(0, 0), other = new(1, 0);   // as each of them sees it
                    Assert.Equal(me, s.After.Player.Seat);
                    if (s is DuelStep.Cast c)
                        foreach (var h in c.Hits)
                        {
                            if (h.Target == me && c.Caster != other) own[i] = (own[i].Damage + h.Damage, own[i].Falls + (h.Defeated ? 1 : 0));
                            if (c.Caster == me && h.Target.Team != me.Team && h.Target != other) onMinions[i] += h.Damage;
                        }
                    if (s is DuelStep.OverTimeTicked { IsHeal: false } t)
                    {
                        if (t.Seat == me && t.Source != other)
                            own[i] = (own[i].Damage + t.Amount, own[i].Falls + (!s.Before[me].IsDefeated && s.After[me].IsDefeated ? 1 : 0));
                        if (t.Source == me && t.Seat.Team != me.Team && t.Seat != other) onMinions[i] += t.Amount;
                    }
                    tallies[i].Add(s);
                }), TaskCreationOptions.LongRunning)).ToArray());
            var (a, b) = (tallies[0].Finished!, tallies[1].Finished!);
            minions += onMinions[0] + onMinions[1];
            Assert.Equal((a.DamageDealt - onMinions[0], a.Knockouts, a.Rounds), (b.DamageTaken - own[1].Damage, b.TimesDown - own[1].Falls, b.Rounds));
            Assert.Equal((b.DamageDealt - onMinions[1], b.Knockouts), (a.DamageTaken - own[0].Damage, a.TimesDown - own[0].Falls));
            Assert.True(a.DamageDealt + b.DamageDealt > 0);
            Assert.Contains((a.Result, b.Result), new[] { (DuelResult.Won, DuelResult.Lost), (DuelResult.Lost, DuelResult.Won), (DuelResult.Drawn, DuelResult.Drawn) });
            Assert.Equal(new[] { "Ben" }, a.PeopleAgainst);
            Assert.Equal(new[] { "Ann" }, b.PeopleAgainst);
            foreach (var s in sessions) s.Dispose();
        }
        Assert.True(minions > 0); // control: somebody's minion was hit
        Assert.True(ticks > 0);   // control: over-time damage, whose caster has to be known, did happen
    }

    private sealed class Cross(Func<DuelSession?> other, Seat place) : IDuelLink
    {
        public void Chose(SeatChoice c) { SpinWait.SpinUntil(() => other() is not null); other()!.Feed(place, c); }
        public void Round(int round, ulong fingerprint) { }
        public void Left() { }
        public bool HostJudges => false;            // the direct-fed path: picks commit at once, no host-judge take-back
        public void Tentative(int round, SeatChoice? choice) { }
        public void Retract(int round) { }
    }

    // ---- statistics ----

    [Fact]
    public void Statistics_from_a_handful_of_duels()
    {
        DuelRecord D(DuelResult r, string school, string against, OpponentKind kind = OpponentKind.Hard, int hit = 0, int rounds = 5, string? person = null) => new()
        {
            Result = r, School = school, Against = new[] { against, against }, Opponent = kind, BiggestHit = hit, Rounds = rounds, SideSize = 2,
            PeopleAgainst = person is null ? Array.Empty<string>() : new[] { person }, Spells = new Dictionary<string, int> { [school + ".a"] = 2 },
        };
        var s = new PlayerStats(new[]
        {
            D(DuelResult.Won, "fire", "ice", hit: 300, rounds: 9), D(DuelResult.Won, "fire", "ice", hit: 800, rounds: 4),
            D(DuelResult.Lost, "ice", "fire", OpponentKind.Gentle), D(DuelResult.Won, "fire", "storm", OpponentKind.People, person: "pal"),
            D(DuelResult.Fled, "fire", "storm", OpponentKind.People, person: "Pal"), D(DuelResult.Won, "fire", "ice"), D(DuelResult.Drawn, "fire", "ice"),
        });
        Assert.Equal(new Score(7, 4, 2, 1, 1), s.All);
        Assert.Equal(57, s.All.WinPercent);
        Assert.Equal((0, 2), (s.Streak, s.BestStreak));
        Assert.Equal(new[] { ("fire", 6), ("ice", 1) }, s.BySchool.Select(l => (l.Id, l.Score.Duels)));
        Assert.Equal(("ice", 4), (s.AgainstSchool[0].Id, s.AgainstSchool[0].Score.Duels));   // two ice wizards are one duel
        Assert.Equal(new ScoreLine("Pal", new Score(2, 1, 1, 0, 1)), Assert.Single(s.AgainstPeople));
        Assert.Equal((800, 4), (s.BiggestHit!.BiggestHit, s.FastestWin!.Rounds));
        Assert.Equal(("fire.a", 12), s.Spells[0]);
        Assert.Equal(38, s.Rounds);
        Assert.Empty(s.ByDeck);                                                              // duels from before there were decks

        var decks = new PlayerStats(new[]
        {
            D(DuelResult.Won, "fire", "ice") with { Deck = "Mine" }, D(DuelResult.Lost, "fire", "ice") with { Deck = "Mine" },
            D(DuelResult.Won, "ice", "ice") with { Deck = "Mine" }, D(DuelResult.Won, "ice", "ice"),
        }).ByDeck;
        Assert.Equal(new[] { ("fire", "Mine", new Score(2, 1, 1, 0, 0)), ("ice", "Mine", new Score(1, 1, 0, 0, 0)) }, decks);

        var none = new PlayerStats(Array.Empty<DuelRecord>());
        Assert.Null(none.All.WinPercent);
        Assert.Null(none.BiggestHit);
        Assert.Null(none.FastestWin);
    }
}
