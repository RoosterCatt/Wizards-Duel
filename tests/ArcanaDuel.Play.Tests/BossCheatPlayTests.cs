using System.Diagnostics;
using System.Text.Json.Nodes;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using RunFx = ArcanaDuel.Play.Tests.Roguelike.Fx;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Cheats of bosses as the screens see them (0.8.3): the steps, the log words, and a challenge fight that plays to the end and back.</summary>
public sealed class BossCheatPlayTests
{
    private static readonly Seat Aria = new(0, 0), Boss = new(1, 0);
    private static readonly Spell Wall = Make("ice.tidewall", "Tidewall", "ice", 0, 1.0, TargetMode.SelfOrAlly, new ShieldEffect(0.60, new[] { "ice" }));
    private static readonly Spell Snare = Make("fire.kindled-snare", "Kindled Snare", "fire", 0, 1.0, TargetMode.SingleEnemy, new TrapEffect(0.40, new[] { "fire" }));

    private static DuelView V() => View(new[]
    {
        Wiz(0, 0, "Aria", "ice", player: true),
        Wiz(1, 0, "Deacon", "death"),
    }, null, Aria);

    private static string[] Log(DuelStep step) => Texts(LogText.For(step));
    private static string[] Short(DuelStep step) => Texts(LogText.Short(step));

    [Fact]
    public void The_log_says_what_a_boss_said_and_how_it_changed_a_spell()
    {
        var v = V();
        var says = new DuelStep.BossSays(Boss, "Here it comes.") { Before = v, After = v };
        Assert.Equal(new[] { "Deacon says: Here it comes." }, Log(says));
        Assert.Equal(Log(says), Short(says));                                    // the short log keeps it

        var half = Cheat.Changed(Wall, new CheatChange(0.5, Array.Empty<string>()));
        var changed = new DuelStep.SpellChanged(Boss, Aria, Wall, half, ToBoss: false) { Before = v, After = v };
        Assert.Equal(new[] { "Deacon cheats: Aria's Tidewall becomes 30% for every school (was 60% Ice)." }, Log(changed));
        Assert.Equal(Log(changed), Short(changed));

        var taken = new DuelStep.SpellChanged(Boss, Aria, Snare, Cheat.Changed(Snare, new CheatChange()), ToBoss: true) { Before = v, After = v };
        Assert.Equal(new[] { "Deacon cheats: Aria's Kindled Snare lands on it instead." }, Log(taken));
        var both = new DuelStep.SpellChanged(Boss, Aria, Snare, Cheat.Changed(Snare, new CheatChange(0.5, Array.Empty<string>())), ToBoss: true) { Before = v, After = v };
        Assert.Equal(new[] { "Deacon cheats: Aria's Kindled Snare lands on it instead and becomes 20% for every school (was 40% Fire)." }, Log(both));
    }

    [Fact]
    public void A_cheat_cast_says_cheats_and_an_ordinary_one_does_not()
    {
        var v = V();
        var cheat = new DuelStep.Cast(Boss, Snare, false, CastOutcome.Resolved, Array.Empty<CastHit>(), 0) { Before = v, After = v, IsCheat = true };
        Assert.Equal("Deacon cheats and casts Kindled Snare.", Log(cheat)[0]);
        var plain = cheat with { IsCheat = false };
        Assert.Equal("Deacon casts Kindled Snare.", Log(plain)[0]);
    }

    [Fact]
    public void The_log_says_the_rolled_shape_the_lost_pips_and_the_cap_of_an_arc_boss_cheat()
    {
        var frog = new ShapeKind("shape.frog", "Frog", "life", 900, new[] { Wall });
        var cute = Make("boss.cute", "Cuteness", "moon", 0, 1.0, TargetMode.AllEnemies, new RandomShapeEffect(new[] { frog }, 99), new LosePipsEffect());
        var before = View(new[] { Wiz(0, 0, "Aria", "ice", player: true) with { PlainPips = 3 }, Wiz(1, 0, "Deacon", "death") }, null, Aria);
        var after = View(new[] { Wiz(0, 0, "Aria", "ice", player: true) with { Shape = new ShapeView(frog, 99) }, Wiz(1, 0, "Deacon", "death") }, null, Aria);
        var hit = new CastHit(Aria, 0, 0, 0, false, false, false, false, false, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>());
        var cast = new DuelStep.Cast(Boss, cute, false, CastOutcome.Resolved, new[] { hit }, 0) { Before = before, After = after, IsCheat = true };
        Assert.Equal(new[] { "Deacon cheats and casts Cuteness.", "Aria loses 3 pips.", "Aria is a Frog for 99 rounds: 900 health and other cards." }, Log(cast));

        // The cap is said where a global is said.
        var cap = Make("boss.cap", "Fork Cap", "storm", 0, 1.0, TargetMode.Self, new GlobalEffect(Array.Empty<Modifier>()) { HitCap = 7999 });
        var v = V();
        var capped = new DuelStep.Cast(Boss, cap, false, CastOutcome.Resolved, Array.Empty<CastHit>(), 0) { Before = v, After = v with { Global = cap }, IsCheat = true };
        Assert.Equal(new[] { "Deacon cheats and casts Fork Cap.", "For everyone now: no hit does more than 7,999 damage." }, Log(capped));
    }

    [Fact]
    public void The_new_cheat_spells_have_words_and_signs()
    {
        var frog = new ShapeKind("shape.frog", "Frog", "life", 900, new[] { Wall });
        var bunny = new ShapeKind("shape.bunny", "Bunny", "death", 800, new[] { Wall });
        var cute = Make("boss.cute", "Cuteness", "moon", 0, 1.0, TargetMode.AllEnemies, new RandomShapeEffect(new[] { frog, bunny }, 99), new LosePipsEffect());
        var give = Make("boss.give", "Gift", "moon", 0, 1.0, TargetMode.AllEnemies, new GiveCardEffect("x") { Card = Wall });
        var cap = Make("boss.cap", "Fork Cap", "storm", 0, 1.0, TargetMode.Self, new GlobalEffect(Array.Empty<Modifier>()) { HitCap = 7999 });
        Assert.Equal(new[] { "For 99 rounds each of them is one of these, by chance: Frog, Bunny", "They lose all pips" }, CardText.LineTexts(cute));
        Assert.Equal(new[] { "Puts the card Tidewall in their hand, for one use" }, CardText.LineTexts(give));
        Assert.Equal(new[] { "For everyone: no hit does more than 7,999 damage, until another global" }, CardText.LineTexts(cap));
        Assert.Equal(2, CardSigns.Lines(cute).Count);
        Assert.Single(CardSigns.Lines(give));
        Assert.Contains("7,999", Assert.Single(CardSigns.Lines(cap)));
    }

    [Fact]
    public void A_challenge_fight_cheats_from_round_one_plays_to_the_end_and_plays_back_the_same()
    {
        var pack = SampleContent.StarterPack;
        using var live = DuelSession.Start(pack, BossFights.PlanFor(pack, new BossChoices { School = "fire", Mode = BossMode.Challenge, Seed = 5 }), new Seat(0, 0), link: null);
        var steps = new List<DuelStep>();
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, 5).Run(TimeSpan.FromSeconds(180), steps.Add);
        Assert.IsType<DuelStep.DuelOver>(steps[^1]);

        // Round 1: the death boss's forecast on the wizards and the ice boss's fort on itself, before anybody casts.
        var round1 = steps.SkipWhile(s => s is not DuelStep.RoundStarted { Round: 1 }).Skip(1).TakeWhile(s => s is not DuelStep.RoundStarted).ToArray();
        var firstCasts = round1.OfType<DuelStep.Cast>().TakeWhile(c => c.IsCheat).Select(c => c.Spell.Id).ToArray();
        Assert.Equal(new[] { "boss.gloomy-forecast-1", "boss.ice-cube-fort" }, firstCasts);
        Assert.Contains(steps.SelectMany(s => s.Log), l => string.Concat(l.Parts.Select(p => p.Text)) == "Deacon Hollowquill cheats and casts Gloomy Forecast 1.");
        // Control: a standard fight never cheats.
        using var standard = DuelSession.Start(pack, BossFights.PlanFor(pack, new BossChoices { School = "fire", Mode = BossMode.Standard, Seed = 5 }), new Seat(0, 0), link: null);
        var calm = new List<DuelStep>();
        new AutoPlayer(standard, AutoPlayer.Policy.Sensible, 5).Run(TimeSpan.FromSeconds(180), calm.Add);
        Assert.DoesNotContain(calm, s => s is DuelStep.Cast { IsCheat: true } or DuelStep.BossSays or DuelStep.SpellChanged);

        using var again = live.Record("Boss fight", "0.8.3").Play(pack);
        var seen = new List<DuelStep>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(180))
        {
            if (again.TryTake() is not { } s) { Thread.Sleep(1); continue; }
            seen.Add(s);
            again.Finished(s);
            if (s is DuelStep.DuelOver) break;
        }
        static string Healths(IEnumerable<DuelStep> all) => string.Join("\n", all.Where(s => s is not DuelStep.ChoosePrompt)
            .Select(s => s.GetType().Name + " " + string.Join(' ', s.After.Wizards.Select(w => $"{w.Seat.Team}.{w.Seat.Position}:{w.Health}"))));
        Assert.Equal(Healths(steps), Healths(seen));
    }

    // ======================= task 5.5: "Boss cheats" off (spec 5.1 OURS) =======================

    private static readonly ContentPack Pack = SampleContent.StarterPack;

    /// <summary>Every character of the card file that has cheats: the eight challenge bosses, the four arc bosses and the queen's forms.</summary>
    private static CharacterDef[] Cheaters => Pack.Characters.Where(c => c.Build.Cheats.Count > 0).ToArray();

    /// <summary>The boss of a one-seat plan as the duel builds it.</summary>
    private static Combatant Built(ContentPack pack, string id, bool cheats)
    {
        var plan = new DuelPlan(DuelFormat.PvE, 3, new[] { new SeatPlan("fire", "") }, new[] { new SeatPlan(null) { Character = id } }) { Level = 100, BossCheats = cheats };
        return DuelSetup.Build(pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>())).State.TeamB[0];
    }

    [Fact]
    public void Off_every_boss_that_cheats_comes_into_the_duel_without_a_cheat_and_on_with_all_of_them()
    {
        Assert.Equal(15, Cheaters.Length);                                   // 8 challenge bosses, 4 arc bosses, 3 forms of the queen
        // Every kind of cheat: the card file has all but "low health"; a made-up boss carries that one, so "none of them" is every kind.
        var first = Cheaters[0];
        var low = new CharacterDef("test.low-boss", first.Build with { Cheats = first.Build.Cheats.Append(first.Build.Cheats[0] with { When = CheatWhen.Low }).ToArray() });
        var pack = Pack with { Characters = Pack.Characters.Append(low).ToArray() };
        var all = Cheaters.Append(low).ToArray();
        Assert.Equal(Enum.GetValues<CheatWhen>().OrderBy(w => w), all.SelectMany(c => c.Build.Cheats).Select(c => c.When).Distinct().OrderBy(w => w));
        foreach (var def in all)
        {
            Assert.Empty(Built(pack, def.Id, cheats: false).Cheats);
            Assert.Equal(def.Build.Cheats, Built(pack, def.Id, cheats: true).Cheats);      // control: on, they are the card file's
        }
    }

    [Fact]
    public void The_switch_is_on_by_default_everywhere_so_every_duel_is_built_as_before()
    {
        Assert.True(new GameRules().BossCheats);
        Assert.True(new DuelPlan(DuelFormat.PvE, 1, Array.Empty<SeatPlan>(), Array.Empty<SeatPlan>()).BossCheats);
        Assert.False(RunFx.RunOf("fire", 10).CheatsOff);
        Assert.True(BossFights.PlanFor(Pack, new BossChoices { Mode = BossMode.Challenge, Seed = 5 }).BossCheats);
        // A plan of before (written without the field, as a replay or the host of before has it) reads with cheats on.
        var json = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(new DuelPlan(DuelFormat.PvE, 1, Array.Empty<SeatPlan>(), Array.Empty<SeatPlan>()) { BossCheats = false }))!.AsObject();
        Assert.True(json.Remove("BossCheats"));
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<DuelPlan>(json.ToJsonString())!.BossCheats);
    }

    private static List<DuelStep> AutoPlayed(DuelPlan plan, int seed)
    {
        using var live = DuelSession.Start(Pack, plan, new Seat(0, 0), link: null);
        var steps = new List<DuelStep>();
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, seed).Run(TimeSpan.FromSeconds(180), steps.Add);
        Assert.IsType<DuelStep.DuelOver>(steps[^1]);
        return steps;
    }

    private static bool Cheated(DuelStep s) => s is DuelStep.Cast { IsCheat: true } or DuelStep.BossSays or DuelStep.SpellChanged;

    [Fact]
    public void A_challenge_fight_with_cheats_off_has_no_cheat_and_counts_for_no_badge()
    {
        var plan = BossFights.PlanFor(Pack, new BossChoices { School = "fire", Mode = BossMode.Challenge, Seed = 5, Rules = new GameRules { BossCheats = false } });
        Assert.False(plan.BossCheats);
        var steps = AutoPlayed(plan, 5);
        Assert.DoesNotContain(steps, Cheated);
        var tally = new DuelTally(plan, new Seat(0, 0));
        foreach (var s in steps) tally.Add(s);
        var record = tally.Finished!;
        Assert.True(record.BossCheatsOff);

        // Control: the same fight with cheats on cheats (round 1, as the pinned test above), and its record counts.
        var on = BossFights.PlanFor(Pack, new BossChoices { School = "fire", Mode = BossMode.Challenge, Seed = 5 });
        var onSteps = AutoPlayed(on, 5);
        Assert.Contains(onSteps, Cheated);
        var onTally = new DuelTally(on, new Seat(0, 0));
        foreach (var s in onSteps) onTally.Add(s);
        Assert.False(onTally.Finished!.BossCheatsOff);
    }

    [Fact]
    public void A_duel_with_cheats_off_earns_no_badge_and_the_same_duel_with_cheats_on_does()
    {
        var won = new DuelRecord { School = "fire", Result = DuelResult.Won, SideSize = 4, Opponent = OpponentKind.Hard, BadgeRules = 1, DamageDealt = 50_000, BiggestHit = 50_000, Knockouts = 8 };
        var off = new Player("RoosterCat", DateTime.UtcNow, new[] { won with { BossCheatsOff = true } });
        Assert.Empty(Badges.EarnedBy(off));
        Assert.Empty(Badges.Counting(off).Duels);
        Assert.Empty(Badges.FromBefore(off).Duels);
        Assert.Equal(0, Badges.DamageDone(off));
        var on = new Player("RoosterCat", DateTime.UtcNow, new[] { won });
        Assert.Contains("rank.1", Badges.EarnedBy(on).Select(b => b.Id));        // control
        Assert.Contains("feat.hit3000", Badges.EarnedBy(on).Select(b => b.Id));
        Assert.Contains("damage.50000", Badges.EarnedBy(on).Select(b => b.Id));
    }

    /// <summary>The boss fight of an arc's boss node for one wizard, played to its end by the computer on both sides. The cheat steps the engine reported, and the end.</summary>
    private static (int Cheats, string End) BossFight(int arc, bool cheatsOff)
    {
        var run = RunFx.RunOf("fire", Arcs.For(arc).BossMinLevel, health: 5000, seed: 77, arc: arc) with { CheatsOff = cheatsOff };
        var node = run.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        var plan = RunDuels.Duel(run, node, Pack).Plan;
        Assert.Equal(!cheatsOff, plan.BossCheats);
        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => DuelSetup.TakeOver(Pack, run.School, plan.Format, node.Level));
        int cheats = 0;
        var end = new DuelEngine(new SeededRandom(plan.Seed)).Run(built.State, built.Controllers, 30, plan.Format, built.StartingTeam,
            e => cheats += e is DuelEvent.SpellCast { Cheat: not null } or DuelEvent.CheatSaid or DuelEvent.CheatChanged ? 1 : 0);
        return (cheats, $"{end.Rounds}:{string.Join(",", built.State.TeamA.Concat(built.State.TeamB).Select(c => c.Health))}");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void An_arc_boss_with_cheats_off_cheats_never_and_with_them_on_does(int arc)
    {
        Assert.Equal(0, BossFight(arc, cheatsOff: true).Cheats);
        Assert.True(BossFight(arc, cheatsOff: false).Cheats > 0);                // control
    }

    [Fact]
    public void The_arc_1_boss_has_no_cheats_so_off_and_on_are_the_same_duel()
    {
        Assert.Empty(Pack.CharacterById(RunEnemies.BossSeats(Arcs.For(1), 1)[0]).Build.Cheats);
        var (offCheats, offEnd) = BossFight(1, cheatsOff: true);
        var (onCheats, onEnd) = BossFight(1, cheatsOff: false);
        Assert.Equal(0, offCheats);
        Assert.Equal(0, onCheats);
        Assert.Equal(onEnd, offEnd);
    }

    [Fact]
    public void A_co_op_boss_fight_keeps_the_runs_setting()
    {
        var runs = Enumerable.Range(0, 2).Select(i => RunFx.RunOf(DuelSetup.Schools[i], Arcs.For(2).BossMinLevel, health: 5000, seed: 77, arc: 2) with { CheatsOff = true }).ToArray();
        var node = runs[0].Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        Assert.False(RunCoop.CoopDuel(runs.Select((r, i) => new CoopPlayer(r, "p" + i)).ToArray(), node, Pack).Plan.BossCheats);
        Assert.True(RunCoop.CoopDuel(runs.Select((r, i) => new CoopPlayer(r with { CheatsOff = false }, "p" + i)).ToArray(), node, Pack).Plan.BossCheats);   // control
    }

    private static Run Loaded(RunStore store)
    {
        Assert.True(store.TryLoad("Tester", out var run, out string? problem), problem);
        return run!;
    }

    [Fact]
    public void A_run_keeps_its_setting_through_save_load_and_the_next_floor_and_a_run_of_before_loads_with_cheats_on()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wizardsduel-cheats-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RunStore(folder);
            var run = Runs.New(5, "fire", 1, Pack) with { CheatsOff = true };
            Assert.True(store.Save("Tester", run));
            Assert.True(Loaded(store).CheatsOff);
            Assert.True(Runs.NextFloor(run with { Done = run.Map.Nodes.Where(n => n.Kind == EventKind.Boss).Select(n => n.Id).ToArray() })!.CheatsOff);
            Assert.True(RunRecord.Of(run, cleared: true, DateTime.UtcNow).CheatsOff);
            Assert.False(RunRecord.Of(run with { CheatsOff = false }, cleared: true, DateTime.UtcNow).CheatsOff);

            // A save of before: the same file without the field.
            Assert.True(store.Save("Tester", run with { CheatsOff = false }));
            string path = Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Single(f => File.ReadAllText(f).Contains("\"cheatsOff\"", StringComparison.OrdinalIgnoreCase));
            var node = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            string key = node.Select(p => p.Key).Single(k => string.Equals(k, "cheatsOff", StringComparison.OrdinalIgnoreCase));
            Assert.True(node.Remove(key));
            File.WriteAllText(path, node.ToJsonString());
            var old = Loaded(store);
            Assert.False(old.CheatsOff);
            Assert.Equal(run.Seed, old.Seed);                                 // control: it is the saved run that loaded
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void A_floor_cleared_with_cheats_off_opens_the_next_floor_but_earns_no_floor_badge_and_no_gear_set()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wizardsduel-cheats-" + Guid.NewGuid().ToString("N"));
        try
        {
            var players = new PlayerStore(folder);
            var player = players.SignIn("Tester", out _)!;
            player = players.SetRogueFloors(player, 1, out bool saved);           // cheats on, as before
            Assert.True(saved);
            player = players.SetRogueFloors(player, 3, out _, forBadges: false);  // floors 2 and 3 with cheats off
            var read = new PlayerStore(folder).Find("Tester")!;
            Assert.Equal(3, read.RogueFloorsCleared);                             // the floors are open
            Assert.Equal(new[] { 1, 2, 3, 4 }, RunStore.StartableFloors(read.RogueFloorsCleared));
            var ids = Badges.EarnedBy(read).Select(b => b.Id).ToArray();
            Assert.Contains("rogue.arc.1", ids);
            Assert.DoesNotContain("rogue.arc.2", ids);
            Assert.DoesNotContain("rogue.arc.3", ids);
            read = players.SetRogueFloors(read, 4, out _);                          // control: a floor with cheats on earns again, up to it
            Assert.Contains("rogue.arc.4", Badges.EarnedBy(read).Select(b => b.Id));

            // A full set worn in a run with cheats off is not recorded; with cheats on it is (control).
            string[] slots = RunGear.Slots.Select(slot => Pack.Gear.First(g => RunGear.IsReal(g) && g.SchoolOnly && g.Level == 50 && g.School == "ice" && g.Slot == slot).Id).ToArray();
            var wearing = RunFx.RunOf("ice", 50, health: 400, seed: 9) with { GearWorn = slots };
            Assert.Same(read, RunGear.RecordSetWorn(players, read, wearing with { CheatsOff = true }, Pack, out bool none));
            Assert.False(none);
            Assert.Contains("ice.50", RunGear.RecordSetWorn(players, read, wearing, Pack, out _).GearSetsWorn);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }

    /// <summary>User 2026-12-25: a run without mana earns no badge: not by its fights, not by its floors, not by a set worn in it.</summary>
    [Fact]
    public void A_run_without_mana_earns_no_badge()
    {
        var run = RunFx.RunOf("ice", 50, health: 5000, seed: 9);
        var node = run.Map.Nodes.First(n => n.Kind == EventKind.Duel);
        DuelRecord Record(Run r)
        {
            var plan = RunDuels.Duel(r, node, Pack).Plan;
            var tally = new DuelTally(plan, new Seat(0, 0));
            foreach (var s in AutoPlayed(plan, 5)) tally.Add(s);
            return tally.Finished!;
        }
        Assert.True(Record(run with { ManaOff = true }).ManaOff);
        Assert.False(Record(run).ManaOff);                                                   // control

        var won = new DuelRecord { School = "fire", Result = DuelResult.Won, SideSize = 4, Opponent = OpponentKind.Hard, BadgeRules = 1, DamageDealt = 50_000, BiggestHit = 50_000, Knockouts = 8 };
        Assert.Empty(Badges.EarnedBy(new Player("RoosterCat", DateTime.UtcNow, new[] { won with { ManaOff = true } })));
        Assert.NotEmpty(Badges.EarnedBy(new Player("RoosterCat", DateTime.UtcNow, new[] { won })));

        Assert.Equal((true, false, false), (run.EarnsBadges, (run with { ManaOff = true }).EarnsBadges, (run with { CheatsOff = true }).EarnsBadges));
        Assert.DoesNotContain("EarnsBadges", System.Text.Json.JsonSerializer.Serialize(run), StringComparison.OrdinalIgnoreCase);      // worked out, not saved

        string folder = Path.Combine(Path.GetTempPath(), "wizardsduel-mana-" + Guid.NewGuid().ToString("N"));
        try
        {
            var players = new PlayerStore(folder);
            var player = players.SignIn("Tester", out _)!;
            string[] slots = RunGear.Slots.Select(slot => Pack.Gear.First(g => RunGear.IsReal(g) && g.SchoolOnly && g.Level == 50 && g.School == "ice" && g.Slot == slot).Id).ToArray();
            var wearing = run with { GearWorn = slots };
            Assert.Same(player, RunGear.RecordSetWorn(players, player, wearing with { ManaOff = true }, Pack, out bool none));
            Assert.False(none);
            Assert.Contains("ice.50", RunGear.RecordSetWorn(players, player, wearing, Pack, out _).GearSetsWorn);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        Assert.Contains("no badge", new GameRules { RunMana = false }.ManaOffWords);
    }

    [Fact]
    public void A_player_of_before_keeps_the_floor_badges_of_their_floors()
    {
        var before = new Player("RoosterCat", DateTime.UtcNow, Array.Empty<DuelRecord>()) { RogueFloorsCleared = 2 };
        Assert.Null(before.RogueFloorsForBadges);
        Assert.Contains("rogue.arc.2", Badges.EarnedBy(before).Select(b => b.Id));
    }

    [Fact]
    public void The_setting_is_saved_and_a_settings_file_of_before_reads_with_cheats_on()
    {
        var off = Settings.Parse(new Settings { Rules = new GameRules { BossCheats = false } }.ToJson());
        Assert.False(off.Rules.BossCheats);
        Assert.True(Settings.Parse(new Settings().ToJson()).Rules.BossCheats);
        Assert.True(Settings.Parse("""{ "rules": { "pveSeconds": 45 } }""").Rules.BossCheats);
        Assert.True(Settings.Parse("""{ "rules": { "bossCheats": "no" } }""").Rules.BossCheats);
        Assert.Equal(45, Settings.Parse("""{ "rules": { "pveSeconds": 45, "bossCheats": false } }""").Rules.PvESeconds);
        Assert.False(Settings.Parse("""{ "rules": { "pveSeconds": 45, "bossCheats": false } }""").Rules.BossCheats);
    }

    [Fact]
    public void The_words_for_the_lobby_say_only_when_cheats_are_off()
    {
        Assert.Null(new GameRules().CheatsOffWords);
        Assert.Contains("no badge", new GameRules { BossCheats = false }.CheatsOffWords);
    }
}

/// <summary>Task 5.5 online: the host's "Boss cheats" counts for everybody; both computers build the same duel and the same runs.</summary>
public sealed class BossCheatsOffLobbyTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();

    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private HostLobby Host(GameRules rules)
    {
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 1, PlayerSchool = "fire", Rules = rules }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private async Task<GuestLobby> Guest(HostLobby host)
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", "Ben", "storm");
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}");
            await Task.Delay(5);
        }
    }

    private static async Task<LobbyEvent.DuelStarted> Started(Lobby lobby)
    {
        LobbyEvent.DuelStarted? found = null;
        await Until(() =>
        {
            while (lobby.TryTake() is { } e) if (e is LobbyEvent.DuelStarted d) found = d;
            return found is not null;
        }, "the duel starts");
        return found!;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_hosts_setting_counts_for_the_boss_duel_on_both_computers(bool cheats)
    {
        var host = Host(new GameRules { BossCheats = cheats });
        var guest = await Guest(host);
        await Until(() => host.State.People.Count == 2, "Ben is there");
        host.SetBoss(BossMode.Challenge);
        await Until(() => guest.State.Boss == BossMode.Challenge && guest.Me.Place.Team == 0, "Ben is in the boss lobby");
        Assert.Equal(cheats, guest.State.Rules.BossCheats);                   // the guest sees the host's setting
        guest.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "everybody is ready");
        Assert.Null(host.StartDuel(seed: 20260));
        var (a, b) = (await Started(host), await Started(guest));
        Assert.Equal(cheats, a.Plan.BossCheats);
        Assert.Equal(cheats, b.Plan.BossCheats);
        Assert.All(new[] { a.Session.Plan, b.Session.Plan }, p => Assert.Equal(cheats, p.BossCheats));
    }

    [Fact]
    public async Task A_guests_own_setting_does_not_count_the_hosts_does()
    {
        // The guest's settings are not sent anywhere: only the host's rules are in the lobby. Here the host's are on.
        var host = Host(new GameRules());
        var guest = await Guest(host);
        await Until(() => host.State.People.Count == 2, "Ben is there");
        Assert.True(guest.State.Rules.BossCheats);
        host.SetGameRules(host.State.Rules with { BossCheats = false });       // the host turns it off in the lobby
        await Until(() => !guest.State.Rules.BossCheats, "Ben sees cheats off");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_hosts_setting_counts_for_a_co_op_run_on_both_computers(bool cheats)
    {
        var host = Host(new GameRules { BossCheats = cheats, RunMana = !cheats });
        var ben = await Guest(host);
        await Until(() => host.State.People.Count == 2, "Ben is there");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Coop, "Ben sees co-op");
        Assert.Null(host.StartRoguelike(null, seed: 1234));
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "both build a run session");
        foreach (var lobby in new Lobby[] { host, ben })
            foreach (int id in lobby.RogueState!.PartyIds)
                Assert.Equal((!cheats, cheats), (lobby.RogueState!.RunOf(id).CheatsOff, lobby.RogueState!.RunOf(id).ManaOff));      // and "Mana", the other way round
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_hosts_setting_counts_for_a_competitive_run_on_both_computers(bool cheats)
    {
        var host = Host(new GameRules { BossCheats = cheats, RunMana = !cheats });
        var ben = await Guest(host);
        await Until(() => host.State.People.Count == 2, "Ben is there");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Competitive);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Competitive, "Ben sees competitive");
        Assert.Null(host.StartRoguelike(null, seed: 1234));
        await Until(() => host.ContestState is not null && ben.ContestState is not null, "both build a contest");
        foreach (var lobby in new Lobby[] { host, ben })
            foreach (int id in lobby.ContestState!.PartyIds)
                Assert.Equal((!cheats, cheats), (lobby.ContestState!.RunOf(id).CheatsOff, lobby.ContestState!.RunOf(id).ManaOff));      // and "Mana", the other way round
    }
}
