using System.Text.Json;
using System.Text.Json.Nodes;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Play.Tests.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// Update 0.8.4.2, C9b (play-layer badge logic, no screens): (2.1) the damage and healing badges climb with the biggest single hit and heal (user, 2026-12-22), not the total of a duel or of all;
/// (2.2) a badge for each Roguelike arc cleared and for a whole run, from the floors a player has cleared (kept in the player's file, outside the run save);
/// (2.3) a badge for each full set of school gear worn (rule for 50, 100, 150 and 180; only 50 has data), kept in the player's file the same way.
/// Each test names its control. The tests that save files run in their own temp folder and must be run from Bash (own %LOCALAPPDATA%).
/// </summary>
public sealed class BadgeBasisAndRogueTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-badges-c9b-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>A duel with this biggest hit and heal; the whole duel did four times as much.</summary>
    private static DuelRecord Duel(OpponentKind against = OpponentKind.Hard, int rules = 1, int damage = 0, int healing = 0, DuelResult result = DuelResult.Won) =>
        new() { School = "fire", Result = result, SideSize = 1, Opponent = against, BadgeRules = rules, DamageDealt = 4 * damage, BiggestHit = damage, Healing = 4 * healing, BiggestHeal = healing, DamageTaken = 50 };

    private static Player With(params DuelRecord[] duels) => new("RoosterCat", DateTime.UtcNow, duels);

    private static string[] Earned(Player p) => Badges.EarnedBy(p).Select(b => b.Id).ToArray();

    // ---- 2.1 the biggest hit and heal ----

    [Fact]
    public void One_big_hit_and_heal_earn_the_damage_and_healing_steps_they_reach()
    {
        var p = With(Duel(damage: 10_000, healing: 3_000));
        var ids = Earned(p);
        Assert.Equal(10_000, Badges.DamageDone(p));
        Assert.Equal(3_000, Badges.HealingDone(p));
        Assert.Contains("damage.10000", ids);
        Assert.DoesNotContain("damage.50000", ids);
        Assert.Contains("heal.3000", ids);
        Assert.DoesNotContain("heal.10000", ids);
    }

    [Fact]
    public void CONTROL_a_whole_duel_over_a_step_does_not_earn_it_when_no_single_hit_does()
    {
        // Four hits and four heals of 3,000 in one duel: 12,000 in all (the old rule took the whole duel and gave the 10,000 step), but 3,000 at best.
        var p = With(Duel(damage: 3_000, healing: 3_000));
        var ids = Earned(p);
        Assert.Equal(3_000, Badges.DamageDone(p));
        Assert.Equal(3_000, Badges.HealingDone(p));
        Assert.Equal((12_000, 12_000), (p.Duels[0].DamageDealt, p.Duels[0].Healing));      // the duel really does cross the step
        Assert.Contains("damage.3000", ids);
        Assert.DoesNotContain("damage.10000", ids);                     // control: fails when the duel counts
        Assert.Contains("heal.3000", ids);
        Assert.DoesNotContain("heal.10000", ids);
    }

    [Fact]
    public void The_biggest_hit_counts_whichever_place_it_has_and_no_duels_is_zero_not_a_crash()
    {
        Assert.Equal(7_000, Badges.DamageDone(With(Duel(damage: 1_000), Duel(damage: 7_000), Duel(damage: 2_000))));
        Assert.Equal(7_000, Badges.DamageDone(With(Duel(damage: 7_000), Duel(damage: 1_000))));
        var none = With();
        Assert.Equal(0, Badges.DamageDone(none));
        Assert.Equal(0, Badges.HealingDone(none));
        Assert.Empty(Earned(none));
        Assert.Equal(0, Badges.DamageDone(With(Duel(OpponentKind.Gentle, damage: 50_000))));     // only Gentle duels: none counts
    }

    [Fact]
    public void The_duels_from_before_the_update_use_the_same_basis()
    {
        // Old duels (rules 0) against Gentle computers still earn what they did, on the same basis: a hit of 10,000 earns the step...
        Assert.Contains("damage.10000", Earned(With(Duel(OpponentKind.Gentle, rules: 0, damage: 10_000))));
        // ...and four of 3,000 do not, though together they pass it (control: the same four old duels would earn it on a total).
        var four = With(Enumerable.Repeat(Duel(OpponentKind.Gentle, rules: 0, damage: 3_000, healing: 3_000), 4).ToArray());
        Assert.DoesNotContain("damage.10000", Earned(four));
        Assert.DoesNotContain("heal.10000", Earned(four));
        Assert.Contains("damage.3000", Earned(four));
    }

    [Fact]
    public void The_steps_names_and_trims_did_not_change_only_the_words_say_one_hit_and_one_cast()
    {
        Assert.Equal(new[] { 1_000, 3_000, 10_000, 50_000, 100_000, 500_000, 1_000_000 }, Badges.TotalSteps);
        Assert.Equal(new[] { "Bruiser", "Brawler", "Wrecking Ball", "Siege Engine", "Avalanche", "Cataclysm", "World Breaker" },
            Badges.TotalSteps.Select(s => Badges.Find($"damage.{s}")!.Name));
        Assert.Equal(new[] { "Bandage Bearer", "Field Medic", "Mender", "Lifeline", "Wellspring", "Miracle Worker", "Fountain of Life" },
            Badges.TotalSteps.Select(s => Badges.Find($"heal.{s}")!.Name));
        Assert.Equal(new string?[] { null, null, "look.damage.common", null, "look.damage.uncommon", null, "look.damage.rare" },
            Badges.TotalSteps.Select(s => Badges.Find($"damage.{s}")!.Look));
        Assert.Equal(new string?[] { null, null, "look.heal.common", null, "look.heal.uncommon", null, "look.heal.rare" },
            Badges.TotalSteps.Select(s => Badges.Find($"heal.{s}")!.Look));
        Assert.Equal("Do 10,000 damage to one wizard in one hit.", Badges.Find("damage.10000")!.How);
        Assert.Equal("Heal one wizard for 10,000 in one cast.", Badges.Find("heal.10000")!.How);
    }

    // ---- 2.2 the Roguelike ----

    private static Player Cleared(int floors) => With() with { RogueFloorsCleared = floors };

    [Fact]
    public void Floor_1_cleared_earns_arc_1_and_not_arc_2_nor_the_whole_run()
    {
        var ids = Earned(Cleared(1));
        Assert.Contains("rogue.arc.1", ids);
        Assert.DoesNotContain("rogue.arc.2", ids);                      // control: ">= 1 for every arc" fails here
        Assert.DoesNotContain("rogue.arc.5", ids);
        Assert.DoesNotContain("rogue.run", ids);
        Assert.Empty(Earned(Cleared(0)));                               // control: nothing cleared, nothing earned
    }

    [Fact]
    public void Floor_5_cleared_earns_all_five_arcs_and_the_whole_run_and_every_floor_in_between_is_exact()
    {
        var ids = Earned(Cleared(5));
        for (int arc = 1; arc <= 5; arc++) Assert.Contains($"rogue.arc.{arc}", ids);
        Assert.Contains("rogue.run", ids);
        for (int floors = 0; floors <= 5; floors++)
            Assert.Equal(Enumerable.Range(1, floors).Select(a => $"rogue.arc.{a}").Concat(floors == 5 ? new[] { "rogue.run" } : Array.Empty<string>()).Order(),
                Earned(Cleared(floors)).Where(i => i.StartsWith("rogue.", StringComparison.Ordinal)).Order());
        Assert.Equal(Arcs.All.Count, Badges.All.Count(b => b.Id.StartsWith("rogue.arc.", StringComparison.Ordinal)));
        Assert.Equal(5, Arcs.All.Count);
    }

    [Fact]
    public void Duels_never_earn_a_roguelike_badge_and_the_whole_run_unlocks_the_Delvers_edge()
    {
        var wins = With(Enumerable.Repeat(Duel(), 30).ToArray());
        Assert.DoesNotContain(Earned(wins), i => i.StartsWith("rogue.", StringComparison.Ordinal));   // control: 30 wins earn the ranks
        Assert.Contains("rank.25", Earned(wins));

        Assert.DoesNotContain("look.run", Badges.LooksFor(Cleared(4), "ice").Select(l => l.Id));
        Assert.Contains("look.run", Badges.LooksFor(Cleared(5), "ice").Select(l => l.Id));
        Assert.Equal("Delver's edge", Badges.FindLook("look.run")!.Name);
        Assert.Null(Badges.Find("rogue.arc.1")!.Look);
        Assert.Equal("look.run", Badges.Find("rogue.run")!.Look);
        Assert.Equal("Clear arc 3 of the Roguelike.", Badges.Find("rogue.arc.3")!.How);
        Assert.All(Badges.All.Where(b => b.Id.StartsWith("rogue.", StringComparison.Ordinal) || b.Id.StartsWith("gear.", StringComparison.Ordinal)),
            b => Assert.DoesNotContain("izard101", b.Name + b.How));
    }

    [Fact]
    public void Both_histories_carry_the_floors_and_sets_so_the_either_or_rule_keeps_working()
    {
        var p = Cleared(3) with { GearSetsWorn = new[] { "ice.50" } };
        foreach (var h in new[] { Badges.Counting(p), Badges.FromBefore(p) })
        {
            Assert.Equal(3, h.RogueFloorsCleared);
            Assert.True(h.WoreSet("ice.50"));
            Assert.True(h.WoreSet("ICE.50"));
            Assert.False(h.WoreSet("fire.50"));
        }
        Assert.Equal(0, new BadgeHistory(Array.Empty<DuelRecord>(), Array.Empty<TournamentRecord>()).RogueFloorsCleared);   // the old two-part shape still builds
        Assert.False(new BadgeHistory(Array.Empty<DuelRecord>(), Array.Empty<TournamentRecord>()).WoreSet("ice.50"));
    }

    [Fact]
    public void A_lost_or_deleted_run_does_not_take_an_earned_arc_badge_away()
    {
        var players = new PlayerStore(_folder);
        var runs = new RunStore(_folder);
        var player = players.SignIn("Tester", out _)!;
        Assert.DoesNotContain("rogue.arc.1", Earned(player));          // control: before the clear, no badge

        Assert.True(runs.Save("Tester", Fx.RunOf("ice", 50, health: 400, seed: 5, arc: 1)));
        player = players.SetRogueFloors(player, 1, out bool saved);
        Assert.True(saved);
        Assert.Contains("rogue.arc.1", Earned(player));

        // The run is lost and its save deleted: the badge is read from the player's own file, which stays.
        Assert.True(runs.Delete("Tester"));
        Assert.False(runs.Exists("Tester"));
        var reread = new PlayerStore(_folder).Find("Tester")!;
        Assert.Equal(1, reread.RogueFloorsCleared);
        Assert.Contains("rogue.arc.1", Earned(reread));

        // Floors are only ever raised: a lower number (a run on an easier floor, a late save) never lowers it, so no badge goes.
        reread = players.SetRogueFloors(reread, 0, out _);
        Assert.Equal(1, reread.RogueFloorsCleared);
        Assert.Contains("rogue.arc.1", Earned(new PlayerStore(_folder).Find("Tester")!));
        reread = players.SetRogueFloors(reread, 5, out _);
        Assert.Contains("rogue.run", Earned(new PlayerStore(_folder).Find("Tester")!));
        Assert.Equal(5, players.SetRogueFloors(reread, 2, out _).RogueFloorsCleared);                  // control: a lower number after 5 changes nothing
    }

    // ---- 2.3 the sets of gear ----

    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    private static Gear[] SchoolPieces(string school, int level) =>
        Pack.Gear.Where(g => RunGear.IsReal(g) && g.SchoolOnly && g.Level == level && string.Equals(g.School, school, StringComparison.OrdinalIgnoreCase)).ToArray();

    /// <summary>One school piece of this level for every slot, the first the data has (what a full set is).</summary>
    private static string[] FullSet(string school, int level) =>
        RunGear.Slots.Select(slot => SchoolPieces(school, level).First(g => g.Slot == slot).Id).ToArray();

    private static Run Wearing(string school, int level, params string[] worn) => Fx.RunOf(school, level, health: 400, seed: 9, arc: 1) with { GearWorn = worn };

    [Fact]
    public void The_data_has_a_school_piece_in_all_eight_slots_at_level_50_for_every_school()
    {
        // The facts the set definition stands on (content/starter-pack.json): each school, level 50, school-only pieces in every standard slot.
        foreach (var school in Schools)
        {
            var slots = SchoolPieces(school, 50).Select(g => g.Slot).Distinct().Order().ToArray();
            Assert.Equal(RunGear.Slots.Order(), slots);
        }
        Assert.Equal(new[] { 50, 100, 150, 180 }, Badges.GearSetLevels);
        Assert.Equal(28, Badges.All.Count(b => b.Id.StartsWith("gear.", StringComparison.Ordinal)));
    }

    [Fact]
    public void Wearing_the_full_level_50_set_of_a_school_is_that_set_and_one_piece_short_is_not()
    {
        foreach (var school in Schools)
        {
            var set = FullSet(school, 50);
            Assert.Equal(8, set.Length);
            Assert.Equal($"{school}.50", RunGear.FullSchoolSetWorn(Wearing(school, 50, set), Pack));
            for (int missing = 0; missing < 8; missing++)                                              // control: any one of the eight slots empty breaks it
                Assert.Null(RunGear.FullSchoolSetWorn(Wearing(school, 50, set.Where((_, i) => i != missing).ToArray()), Pack));
        }
    }

    [Fact]
    public void Any_athame_or_ring_of_the_school_at_that_level_counts_but_a_universal_or_another_level_piece_does_not()
    {
        var set = FullSet("ice", 50).ToList();
        var athames = SchoolPieces("ice", 50).Where(g => g.Slot == "athame").ToArray();
        var rings = SchoolPieces("ice", 50).Where(g => g.Slot == "ring").ToArray();
        Assert.True(athames.Length >= 2 && rings.Length >= 2);
        int a = set.FindIndex(id => Pack.GearById(id).Slot == "athame"), r = set.FindIndex(id => Pack.GearById(id).Slot == "ring");
        foreach (var athame in athames)
            foreach (var ring in rings)
            {
                set[a] = athame.Id;
                set[r] = ring.Id;
                Assert.Equal("ice.50", RunGear.FullSchoolSetWorn(Wearing("ice", 50, set.ToArray()), Pack));
            }

        // CONTROL: a universal hat in place of the ice hat is not a school piece; so is a level 45 ice hat; an unknown id never throws.
        int hat = set.FindIndex(id => Pack.GearById(id).Slot == "hat");
        var universal = Pack.Gear.First(g => RunGear.IsReal(g) && !g.SchoolOnly && g.Level == 50 && g.Slot == "hat");
        var lower = SchoolPieces("ice", 45).First(g => g.Slot == "hat");
        foreach (var other in new[] { universal.Id, lower.Id, "gear.no-such-thing" })
        {
            var broken = set.ToArray();
            broken[hat] = other;
            Assert.Null(RunGear.FullSchoolSetWorn(Wearing("ice", 50, broken), Pack));
        }
    }

    [Fact]
    public void A_universal_set_and_a_set_of_a_level_with_no_badge_are_not_school_sets()
    {
        var universal = RunGear.StartSet(Pack, RunGear.StartSetFloor);
        Assert.Equal(8, universal.Count);
        Assert.Null(RunGear.FullSchoolSetWorn(Wearing("ice", 50, universal.ToArray()), Pack));
        Assert.Null(RunGear.FullSchoolSetWorn(Wearing("ice", 50), Pack));                              // nothing worn
        // Level 45 school gear has pieces in six slots only (no wand, no amulet for ice): a "set" of those six is no badge set (control for the level list).
        var six = RunGear.Slots.Select(slot => SchoolPieces("ice", 45).FirstOrDefault(g => g.Slot == slot)).Where(g => g is not null).Select(g => g!.Id).ToArray();
        Assert.True(six.Length is > 0 and < 8);
        Assert.Null(RunGear.FullSchoolSetWorn(Wearing("ice", 50, six), Pack));
        // Seven ice pieces and one fire piece (a wizard could not wear it, but the check does not trust that).
        var mixed = FullSet("ice", 50);
        mixed[2] = FullSet("fire", 50)[2];
        Assert.Null(RunGear.FullSchoolSetWorn(Wearing("ice", 50, mixed), Pack));
    }

    [Fact]
    public void Equipping_the_pieces_one_by_one_completes_the_set_only_on_the_eighth()
    {
        var set = FullSet("ice", 50);
        var run = Wearing("ice", 50) with { GearBag = set };
        for (int i = 0; i < set.Length; i++)
        {
            var deal = RunGear.Equip(run, Pack, set[i]);
            Assert.True(deal.Ok, deal.Why);
            run = deal.Run;
            Assert.Equal(i == set.Length - 1 ? "ice.50" : null, RunGear.FullSchoolSetWorn(run, Pack));     // control: 7 of 8 is null
        }
        // Taking one off again breaks the set (the badge is kept in the player's file, not here).
        Assert.Null(RunGear.FullSchoolSetWorn(RunGear.Unequip(run, Pack, set[0]).Run, Pack));
    }

    [Fact]
    public void Recording_a_set_adds_it_once_to_the_player_file_and_earns_the_badge()
    {
        var players = new PlayerStore(_folder);
        var player = players.SignIn("Tester", out _)!;
        Assert.Empty(player.GearSetsWorn);
        Assert.DoesNotContain("gear.ice.50", Earned(player));          // control: not worn, not earned

        var run = Wearing("ice", 50, FullSet("ice", 50));
        player = RunGear.RecordSetWorn(players, player, run, Pack, out bool saved);
        Assert.True(saved);
        Assert.Equal(new[] { "ice.50" }, player.GearSetsWorn);
        Assert.Contains("gear.ice.50", Earned(player));
        Assert.DoesNotContain("gear.fire.50", Earned(player));
        Assert.DoesNotContain("gear.ice.100", Earned(player));         // defined, waiting for data

        // Again: nothing to write. A second school adds to it, in order, and a lower-case/upper-case key is the same key.
        RunGear.RecordSetWorn(players, player, run, Pack, out saved);
        Assert.False(saved);
        Assert.Equal(new[] { "ice.50" }, players.RecordGearSet(player, "ICE.50", out _).GearSetsWorn);
        player = players.RecordGearSet(player, "fire.50", out _);
        Assert.Equal(new[] { "ice.50", "fire.50" }, new PlayerStore(_folder).Find("Tester")!.GearSetsWorn);
        Assert.Contains("gear.fire.50", Earned(new PlayerStore(_folder).Find("Tester")!));

        // 7 of 8 records nothing (control), and a universal set records nothing.
        var other = players.SignIn("Other", out _)!;
        var seven = Wearing("ice", 50, FullSet("ice", 50)[1..]);
        Assert.Empty(RunGear.RecordSetWorn(players, other, seven, Pack, out saved).GearSetsWorn);
        Assert.False(saved);
        Assert.Empty(RunGear.RecordSetWorn(players, other, Wearing("ice", 50, RunGear.StartSet(Pack, 2).ToArray()), Pack, out _).GearSetsWorn);
        Assert.Empty(new PlayerStore(_folder).Find("Other")!.GearSetsWorn);
    }

    [Fact]
    public void Saving_a_run_in_a_full_set_records_it_so_both_games_reach_it_and_a_lost_run_keeps_it()
    {
        var players = new PlayerStore(_folder);
        var runs = new RunStore(_folder);
        players.SignIn("Tester", out _);

        // CONTROLS first: a run of 7 of 8 pieces, then a universal set, saved: nothing is recorded.
        Assert.True(runs.Save("Tester", Wearing("ice", 50, FullSet("ice", 50)[1..])));
        Assert.True(runs.Save("Tester", Wearing("ice", 50, RunGear.StartSet(Pack, 2).ToArray())));
        Assert.Empty(players.Find("Tester")!.GearSetsWorn);

        Assert.True(runs.Save("Tester", Wearing("ice", 50, FullSet("ice", 50))));
        Assert.Equal(new[] { "ice.50" }, players.Find("Tester")!.GearSetsWorn);
        Assert.Contains("gear.ice.50", Earned(players.Find("Tester")!));

        // The run is lost: the set stays in the player's file. Saving a later run without the set takes nothing away.
        Assert.True(runs.Delete("Tester"));
        Assert.True(runs.Save("Tester", Wearing("ice", 50)));
        Assert.Equal(new[] { "ice.50" }, new PlayerStore(_folder).Find("Tester")!.GearSetsWorn);

        // A run saved for somebody who has no player file makes no player file (a test, a deleted player).
        Assert.True(runs.Save("Ghost", Wearing("ice", 50, FullSet("ice", 50))));
        Assert.Null(new PlayerStore(_folder).Find("Ghost"));
        Assert.Empty(Directory.GetFiles(_folder, "player-ghost*"));
    }

    [Fact]
    public void A_player_file_from_before_has_no_sets_and_still_loads()
    {
        var players = new PlayerStore(_folder);
        var made = players.SignIn("Old", out _)!;
        string path = Directory.GetFiles(_folder, "player-*.json").Single();

        // A file with the field cut out (as an older game wrote it), and one with it null: both load, with no sets.
        foreach (string patch in new[] { "remove", "null" })
        {
            var node = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            node.Remove("gearSetsWorn");
            if (patch == "null") node["gearSetsWorn"] = null;
            File.WriteAllText(path, node.ToJsonString());
            var loaded = new PlayerStore(_folder).Find("Old")!;
            Assert.Equal("Old", loaded.Name);
            Assert.Empty(loaded.GearSetsWorn ?? Array.Empty<string>());
            Assert.DoesNotContain(Earned(loaded), i => i.StartsWith("gear.", StringComparison.Ordinal));
            Assert.False(Badges.Counting(loaded).WoreSet("ice.50"));
        }
        // And a new set can still be recorded on such a file; it is written as a list the next read gets back.
        var after = players.RecordGearSet(made, "storm.50", out bool saved);
        Assert.True(saved);
        Assert.Equal(new[] { "storm.50" }, new PlayerStore(_folder).Find("Old")!.GearSetsWorn);
        Assert.Equal(JsonValueKind.Array, JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("gearSetsWorn").ValueKind);
        Assert.Single(after.GearSetsWorn);
    }

    [Fact]
    public void Every_gear_set_badge_is_defined_for_all_seven_schools_and_four_levels_with_its_own_name()
    {
        var sets = Badges.All.Where(b => b.Id.StartsWith("gear.", StringComparison.Ordinal)).ToArray();
        Assert.Equal(Schools.SelectMany(s => Badges.GearSetLevels.Select(l => $"gear.{s}.{l}")).Order(), sets.Select(b => b.Id).Order());
        Assert.Equal(28, sets.Select(b => b.Name).Distinct().Count());
        Assert.Equal("Wear a full set of level 50 Ice gear in the Roguelike.", Badges.Find("gear.ice.50")!.How);
        // Earned by the key and nothing else: each of the 28 is earned by its own key alone.
        foreach (var badge in sets)
        {
            string key = badge.Id["gear.".Length..];
            Assert.Equal(new[] { badge.Id }, Earned(With() with { GearSetsWorn = new[] { key } }).Where(i => i.StartsWith("gear.", StringComparison.Ordinal)));
        }
        Assert.Equal(Badges.All.Count, Badges.All.Select(b => b.Id).Distinct().Count());
        Assert.All(Badges.All.Where(b => b.Look is not null), b => Assert.NotNull(Badges.FindLook(b.Look)));
    }
}
