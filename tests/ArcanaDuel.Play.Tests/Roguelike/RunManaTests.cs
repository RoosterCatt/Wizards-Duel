using System.Text.Json.Nodes;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>0.8.4.4, task 2.2: the mana of a run. By hand, from the level chart: 34 at level 10, 36 at 11, 39 at 12, 120 at 50. The rule in a fight: ManaTests and ManaPlayTests.</summary>
public sealed class RunManaTests : IDisposable
{
    private static readonly ContentPack Pack = SampleContent.StarterPack with
    {
        Gear = SampleContent.StarterPack.Gear.Concat(new[] { Piece("t.hat40", "hat", 40), Piece("t.hat10", "hat", 10), Piece("t.hat90", "hat", 90), Piece("t.ring5", "ring", 5) }).ToArray(),
    };

    private static Gear Piece(string id, string slot, int mana) => new(id, id) { Slot = slot, Level = 1, MaxMana = mana };

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "run-mana-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); }

    private static Run Hero(int level = 10, int? mana = null) => Fx.RunOf("fire", level, health: 200) with { Mana = mana };
    private static Run Holding(Run run, params string[] bag) => run with { GearBag = bag };
    private static Run On(Run run, string id) { var d = RunGear.Equip(run, Pack, id); Assert.True(d.Ok, d.Why); return d.Run; }
    private static Run Off(Run run, string id) { var d = RunGear.Unequip(run, Pack, id); Assert.True(d.Ok, d.Why); return d.Run; }

    private sealed class Passer : IDuelController { public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass; }
    private static Combatant Seated(DuelPlan plan, int place = 0) => DuelSetup.Build(Pack, plan, new Seat(0, place), _ => new Passer()).State.TeamA[place];

    private static DuelStep.DuelOver Over(int? winner, bool fled = false) => new(winner, 3, fled) { Before = null!, After = null! };
    private static StepResult After(Run run, DuelStep.DuelOver over, int? mana, long xp = 0, EventKind kind = EventKind.Duel) =>
        RunEvents.AfterDuel(run, Fx.Node(run.Level, kind), over, xp, new long[] { 0 }, 150, manaLeft: mana);

    // ---- 1: the field and the save ----

    /// <summary>Review Focus 1. The text is a save as 0.8.4.3 wrote it: no "mana" in it.</summary>
    [Fact]
    public void A_save_from_before_the_field_loads_full_and_goes_on_into_a_fight()
    {
        var store = new RunStore(_dir);
        Assert.True(store.Save("Tester", Runs.New(31, "fire", 2, Pack) with { Health = 900, Mana = 7 }));
        string file = Path.Combine(_dir, "rogue-tester.json");
        var json = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        Assert.Equal(7, json["mana"]!.GetValue<int>());                       // CONTROL: a save of now carries it
        Assert.True(store.TryLoad("Tester", out var kept, out _));
        Assert.Equal(7, kept!.Mana);

        json.Remove("mana");
        File.WriteAllText(file, json.ToJsonString());
        Assert.True(store.TryLoad("Tester", out var old, out string? problem), problem);
        Assert.Null(old!.Mana);
        Assert.Equal(1, Run.CurrentVersion);
        int most = RunGear.MaxMana(old, Pack);
        Assert.True(most >= 120);
        Assert.Equal(most, RunGear.ManaOf(old, Pack));

        var node = Runs.NextNodes(old).First(n => n.Kind == EventKind.Duel);
        var duel = RunDuels.Duel(old, node, Pack);
        Assert.Null(duel.Plan.SideA[0].StartMana);
        Assert.Equal((most, most), (Seated(duel.Plan).Mana, Seated(duel.Plan).MaxMana));
        var over = new AutoPlayer(DuelSession.Start(Pack, duel.Plan, new Seat(0, 0), null), AutoPlayer.Policy.Random, 3).Run(TimeSpan.FromSeconds(60));
        var next = RunEvents.AfterDuel(old, node, over, 0, new long[] { 0 }, Math.Max(1, over.After.Player.Health), manaLeft: over.After.Player.ManaLeft).Run;
        if (over.Winner == 0) Assert.Equal(over.After.Player.Mana, RunGear.ManaOf(next, Pack));
        Assert.True(store.Save("Tester", next));
    }

    [Fact]
    public void A_save_with_mana_below_0_is_damaged_and_0_is_not()
    {
        var store = new RunStore(_dir);
        Assert.True(store.Save("Tester", Runs.New(31, "fire", 1, Pack) with { Mana = 0 }));
        Assert.True(store.TryLoad("Tester", out var run, out _));
        Assert.Equal(0, run!.Mana);
        string file = Path.Combine(_dir, "rogue-tester.json");
        var json = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        json["mana"] = -1;
        File.WriteAllText(file, json.ToJsonString());
        Assert.False(store.TryLoad("Tester", out _, out string? problem));
        Assert.Contains("out of range", problem);
    }

    // ---- 2: the most ----

    [Fact]
    public void The_most_is_that_of_the_wizard_the_duel_seats_with_and_without_gear()
    {
        foreach (int level in new[] { 1, 10, 11, 50, 100, 180 })
            foreach (var worn in new[] { Array.Empty<string>(), new[] { "t.hat40", "t.ring5" }, new[] { "t.hat40", "no.longer.there" } })
            {
                var run = Hero(level) with { GearWorn = worn };
                var me = Seated(RunDuels.Duel(run, Fx.Node(level), Pack).Plan);
                Assert.Equal(me.MaxMana, RunGear.MaxMana(run, Pack));
                Assert.Equal(WizardLevels.Mana(level) + (worn.Length == 0 ? 0 : worn.Contains("t.ring5") ? 45 : 40), me.MaxMana);
                Assert.Equal(me.MaxMana, RunStats.For(run, Pack).MaxMana);
            }
    }

    [Fact]
    public void The_number_to_show_is_all_of_it_for_null_and_never_above_the_most() =>
        Assert.Equal((34, 0, 12, 34), (RunGear.ManaOf(Hero(), Pack), RunGear.ManaOf(Hero(mana: 0), Pack), RunGear.ManaOf(Hero(mana: 12), Pack), RunGear.ManaOf(Hero(mana: 99), Pack)));

    // ---- 3: into the duel ----

    [Fact]
    public void Every_seat_that_takes_the_health_of_a_run_takes_its_mana()
    {
        var run = Hero(mana: 12);
        var party = new[] { new CoopPlayer(run, "Ava"), new CoopPlayer(Hero(mana: 0), "Bo") };
        var plans = new List<(DuelPlan Plan, int[] Mana)>
        {
            (RunDuels.Duel(run, Fx.Node(10), Pack).Plan, new[] { 12 }),
            (RunDuels.Duel(run, Fx.Node(45, EventKind.Boss), Pack).Plan, new[] { 12 }),
            (RunCoop.CoopDuel(party, Fx.Node(10), Pack).Plan, new[] { 12, 0 }),
            (RunCoop.CoopDuel(party, Fx.Node(45, EventKind.Boss), Pack).Plan, new[] { 12, 0 }),
        };
        plans.AddRange(RunEvents.DungeonFights(run, Fx.Node(10, EventKind.Dungeon), Pack).Select(f => (f.Duel.Plan, new[] { 12 })));
        plans.AddRange(Enumerable.Range(0, 3).Select(i => (RunCoop.CoopDungeonFight(party, Fx.Node(10, EventKind.Dungeon), Pack, i).Plan, new[] { 12, 0 })));
        Assert.Equal(10, plans.Count);
        foreach (var (plan, mana) in plans)
            for (int i = 0; i < mana.Length; i++)
            {
                Assert.Equal(200, plan.SideA[i].StartHealth);
                Assert.Equal(mana[i], plan.SideA[i].StartMana);
                Assert.Equal((mana[i], 34), (Seated(plan, i).Mana, Seated(plan, i).MaxMana));
            }
        Assert.All(plans, p => Assert.All(p.Plan.SideB, s => Assert.Null(s.StartMana)));
    }

    [Fact]
    public void A_plan_travels_with_the_mana_and_a_negative_one_is_refused()
    {
        var plan = RunDuels.Duel(Hero(mana: 12), Fx.Node(10), Pack).Plan;
        var back = ((NetMessage.Start)NetMessage.Parse(new NetMessage.Start(1, plan, new Seat(0, 0)).ToLine())!).Plan;
        Assert.Equal(12, back.SideA[0].StartMana);
        Assert.True(plan.HasSaneStart);
        Assert.True((plan with { SideA = new[] { plan.SideA[0] with { StartMana = 0 } } }).HasSaneStart);
        Assert.True((plan with { SideA = new[] { plan.SideA[0] with { StartMana = null } } }).HasSaneStart);
        Assert.False((plan with { SideA = new[] { plan.SideA[0] with { StartMana = -1 } } }).HasSaneStart);
        Assert.False((plan with { SideB = new[] { plan.SideB[0] with { StartMana = -1 } } }).HasSaneStart);

        // A file of a replay is asked the same.
        Directory.CreateDirectory(_dir);
        Replay? Read(int mana)
        {
            string path = Path.Combine(_dir, $"{mana}.replay");
            var named = plan with { SideA = new[] { plan.SideA[0] with { StartMana = mana } } };
            new Replay(GameStamp.Value, "now", "Ava", DateTime.UnixEpoch, named, new Seat(0, 0), Array.Empty<ReplayMove>()).Save(path);
            return Replay.Load(Pack, path, out _);
        }
        Assert.NotNull(Read(12));
        Assert.Null(Read(-1));
    }

    // ---- 4: after a fight ----

    [Theory]
    [InlineData(0, false)]
    [InlineData(null, false)]
    [InlineData(1, true)]
    [InlineData(0, true)]
    public void A_fight_that_the_run_survives_leaves_what_is_left_0_included(int? winner, bool fled)
    {
        foreach (int left in new[] { 12, 0 })
        {
            var run = After(Hero(), Over(winner, fled), left).Run;
            Assert.Equal(left, run.Mana);
            Assert.Equal(left, RunGear.ManaOf(run, Pack));
            Assert.Equal(left, Seated(RunDuels.Duel(run, Fx.Node(10), Pack).Plan).Mana);      // and the next one starts there
        }
    }

    [Fact]
    public void Nothing_spent_changes_nothing_and_a_full_wizard_stays_full_when_the_most_grows()
    {
        Assert.Null(After(Hero(), Over(0), null).Run.Mana);
        Assert.Equal(12, After(Hero(mana: 12), Over(0), null).Run.Mana);
        // Fire level 10 to 11 with exactly its XP: 34 to 36.
        var up = After(Hero(), Over(0), null, RunLevels.XpFor(10)).Run;
        Assert.Equal((11, null, 36), (up.Level, up.Mana, RunGear.ManaOf(up, Pack)));
    }

    /// <summary>Real duels: what the screen's last view says is what the run keeps.</summary>
    [Fact]
    public void The_view_of_a_finished_duel_says_what_is_left_and_null_for_nothing_spent()
    {
        var view = DuelSession.Start(Pack, RunDuels.Duel(Hero(), Fx.Node(10), Pack).Plan, new Seat(0, 0), null).View.Player;
        Assert.Equal((34, 34, null), (view.Mana, view.MaxMana, view.ManaLeft));
        Assert.Equal(33, (view with { Mana = 33 }).ManaLeft);
        Assert.Equal(0, (view with { Mana = 0 }).ManaLeft);
        Assert.Null((view with { Mana = null, MaxMana = 0 }).ManaLeft);
    }

    [Fact]
    public void The_three_fights_of_a_dungeon_carry_it()
    {
        var node = Fx.Node(10, EventKind.Dungeon);
        var run = Hero();
        foreach (int left in new[] { 20, 9, 0 })
        {
            int i = new[] { 20, 9, 0 }.ToList().IndexOf(left);
            int before = RunGear.ManaOf(run, Pack);
            Assert.Equal(before, Seated(RunEvents.DungeonFights(run, node, Pack)[i].Duel.Plan).Mana);
            run = RunEvents.AfterDuel(run, node, Over(0), 0, new long[] { 0 }, 150, manaLeft: left).Run;
            Assert.Equal(left, run.Mana);
        }
    }

    // ---- 5: what fills it ----

    [Fact]
    public void A_rest_fills_it_whatever_a_boon_does_to_the_health_and_strengthen_and_arriving_do_not()
    {
        var camp = Fx.Node(10, EventKind.Campfire);
        foreach (var boon in Boons.All.Where(b => b.Effect == BoonEffect.CampfireHeal).Cast<Boon?>().Append(null))
            Assert.Null(RunEvents.Rest(Hero(mana: 3), camp, boon).Run.Mana);
        Assert.Equal(3, RunEvents.Strengthen(Hero(mana: 3), camp, 0).Run.Mana);
        Assert.Equal(3, Bazaar.Arrive(Hero(mana: 3)).Mana);
    }

    [Fact]
    public void The_mana_potion_fills_it_also_for_a_wizard_who_is_not_hurt()
    {
        var run = Hero(mana: 3) with { Gold = 1000 };
        run = run with { Health = RunGear.MaxHealth(run) };
        var deal = Bazaar.BuyManaPotion(run, Bazaar.Stock(run, Fx.Node(10, EventKind.Bazaar), Pack));
        Assert.True(deal.Ok);
        Assert.Null(deal.Run.Mana);
        var poor = run with { Gold = 0 };
        Assert.Equal(3, Bazaar.BuyManaPotion(poor, Bazaar.Stock(poor, Fx.Node(10, EventKind.Bazaar), Pack)).Run.Mana);
    }

    [Fact]
    public void The_next_floor_begins_full()
    {
        var run = Runs.New(5, "fire", 1, Pack);
        run = run with { Mana = 3, Done = new[] { run.Map.Nodes.First(n => n.Kind == EventKind.Boss).Id } };
        Assert.Null(Runs.NextFloor(run)!.Mana);
    }

    // ---- 6: levels and gear ----

    [Fact]
    public void A_level_up_adds_the_difference_of_the_chart_and_no_share_of_the_website()
    {
        // 34 at 10, 36 at 11, 39 at 12.
        long one = RunLevels.XpFor(10), two = one + RunLevels.XpFor(11);
        Assert.Equal(12 + 2, RunLevels.Gain(Hero(mana: 12), one).Run.Mana);
        Assert.Equal(0 + 5, RunLevels.Gain(Hero(mana: 0), two).Run.Mana);
        Assert.Null(RunLevels.Gain(Hero(), two).Run.Mana);
        Assert.Equal(12, RunLevels.Gain(Hero(mana: 12), one - 1).Run.Mana);                                                      // CONTROL: no level, nothing
        Assert.Equal(12 + 2, RunLevels.Gain(Hero(mana: 12), one, null, LevelUps.BuiltIn with { HealPercent = 50 }).Run.Mana);
        Assert.Equal(12 + 5, After(Hero(), Over(0), 12, two).Run.Mana);                                                          // a won fight: what is left, then the levels
    }

    [Fact]
    public void Putting_a_piece_on_keeps_the_percent_and_full_stays_full()
    {
        var run = On(Holding(Hero(mana: 12), "t.hat40"), "t.hat40");
        Assert.Equal((26, 74), (RunGear.ManaOf(run, Pack), RunGear.MaxMana(run, Pack)));       // 12 of 34 is 26.1 of 74
        var full = On(Holding(Hero(), "t.hat40"), "t.hat40");
        Assert.Equal((null, 74), (full.Mana, RunGear.ManaOf(full, Pack)));
    }

    [Fact]
    public void Taking_off_or_swapping_keeps_the_percent_and_off_and_on_never_gives_any()
    {
        var worn = Hero(mana: 60) with { GearWorn = new[] { "t.hat40" }, GearBag = new[] { "t.hat10", "t.hat90" } };
        var off = Off(worn, "t.hat40");
        Assert.Equal(27, off.Mana);                                            // 60 of 74 is 27.6 of 34
        Assert.Equal(60, RunGear.ManaOf(On(off, "t.hat40"), Pack));
        Assert.Equal(35, On(worn, "t.hat10").Mana);                            // swapped for a smaller one: 35.7 of 44
        Assert.Equal(100, On(worn, "t.hat90").Mana);                           // and for a bigger one: 100.5 of 124
        Assert.Equal(20, On(Off(worn with { Mana = 20 }, "t.hat40"), "t.hat40").Mana);

        // A fight without the piece, 20 of 34 left, then on again: 43 of 74 (43.5), counted from what is left now.
        Assert.Equal(43, RunGear.ManaOf(On(After(off, Over(0), 20).Run, "t.hat40"), Pack));
    }

    // ---- 7: co-op ----

    private static RogueSession Pair() => RogueSession.StartCoop(1, 5150, Pack, new[] { (0, "Ava", (string?)"fire"), (1, "Bo", "ice") });

    private static RogueSession AtFight()
    {
        var s = Pair();
        s.MoveTo(s.LegalNodes().First(n => n.Kind == EventKind.Duel).Id);
        Assert.Equal(RoguePhase.Fighting, s.Phase);
        return s;
    }

    [Fact]
    public void Coop_each_keeps_their_own_the_knocked_out_too()
    {
        var s = AtFight();
        s.ApplyFightResult(true, new Dictionary<int, int> { [0] = 300, [1] = 0 }, new Dictionary<int, int> { [0] = 0, [1] = 4 });
        // Level 1 has 15, 1 of them comes back (5% is 0.75); the fight may bring a level, which adds the chart's difference.
        Assert.Equal(1 + WizardLevels.Mana(s.RunOf(0).Level) - 15, s.RunOf(0).Mana);
        Assert.Equal(5 + WizardLevels.Mana(s.RunOf(1).Level) - 15, s.RunOf(1).Mana);
        var party = s.ViewFor(0).Party;
        Assert.Equal((s.RunOf(1).Mana, RunGear.MaxMana(s.RunOf(1), Pack)), (party[1].Mana, party[1].MaxMana));

        var full = AtFight();
        full.ApplyFightResult(true, new Dictionary<int, int> { [0] = 300, [1] = 0 });       // CONTROL: nobody spent anything
        Assert.Null(full.RunOf(0).Mana);
        Assert.Null(full.RunOf(1).Mana);
        Assert.Equal(WizardLevels.Mana(full.RunOf(1).Level), full.ViewFor(0).Party[1].Mana);
    }

    // ---- 8: competitive ----

    [Fact]
    public void A_PvP_round_is_fought_full_and_leaves_the_mana_of_the_run_alone_Second_Wind_too()
    {
        Assert.Equal(12, RunContest.AfterRound(Hero(mana: 12), null).Mana);
        var wind = Boons.All.First(b => b.Effect == BoonEffect.PvPFullHeal);
        var after = RunContest.AfterRound(Hero(mana: 12), wind);
        Assert.Equal((12, RunGear.MaxHealth(after)), (after.Mana, after.Health));            // health only
        var contest = ContestSession.StartContest(1, 5150, Pack, new[] { (0, "Ava", (string?)"fire"), (1, "Bo", "ice") });
        foreach (int id in new[] { 0, 1 }) contest.ReportProgress(id, 0, new PlayerScore(), contest.RunOf(id) with { Mana = 5 });
        var pair = contest.OpenRound()!;
        foreach (int id in new[] { 0, 1 })
        {
            var plan = contest.PvPPlanFor(id);
            Assert.All(plan.SideA.Concat(plan.SideB), seat => Assert.Null(seat.StartMana));
            Assert.Equal(15, Seated(plan).Mana);
        }
        Assert.Equal((5, 15), (contest.ViewFor(0).Party[1].Mana, contest.ViewFor(0).Party[1].MaxMana));
        var (a, b) = pair.Duels[0];
        contest.RecordDuel(a, b);
        contest.PickBoon(b, a, contest.OffersFor(a)[0].Id);
        contest.PickBoon(a, b, contest.OffersFor(b)[0].Id);
        Assert.Equal((5, 5), (contest.RunOf(a).Mana, contest.RunOf(b).Mana));                // afterwards what it was before
    }

    // ---- 9: a resumed run ----

    [Fact]
    public void A_resumed_party_goes_on_with_its_mana()
    {
        var store = new RunStore(_dir);
        var s = AtFight();
        s.ApplyFightResult(true, new Dictionary<int, int> { [0] = 300, [1] = 200 }, new Dictionary<int, int> { [0] = 6, [1] = 0 });
        Assert.True(s.SaveAll(store));
        Assert.True(store.TryLoad("Ava", out var ava, out _) & store.TryLoad("Bo", out var bo, out _));
        var again = Pair();
        again.RestoreRuns(new Dictionary<int, Run> { [0] = ava!, [1] = bo! });
        Assert.Equal((s.RunOf(0).Mana, s.RunOf(1).Mana), (again.RunOf(0).Mana, again.RunOf(1).Mana));
        Assert.NotNull(again.RunOf(1).Mana);
    }

    // ---- the words ----

    [Fact]
    public void The_fire_says_what_comes_back_and_only_nothing_when_nothing_does()
    {
        var camp = Fx.Node(10, EventKind.Campfire);
        string Says(Run run) => RunWords.RestGives(run, RunEvents.Rest(run, camp).Run, Pack);
        int most = RunGear.MaxHealth(Hero());
        Assert.Equal($"+{RunEvents.Rest(Hero(mana: 3), camp).Run.Health - 200} health, to {RunEvents.Rest(Hero(), camp).Run.Health} of {most}. Your mana is back to 34.", Says(Hero(mana: 3)));
        Assert.Equal($"+{RunEvents.Rest(Hero(), camp).Run.Health - 200} health, to {RunEvents.Rest(Hero(), camp).Run.Health} of {most}", Says(Hero()));
        Assert.Equal("Your mana is back to 34.", Says(Hero(mana: 3) with { Health = most }));
        Assert.Equal("You are not hurt: it changes nothing.", Says(Hero() with { Health = most }));
        Assert.Equal("You are not hurt: it changes nothing.", Says(Hero(mana: 34) with { Health = most }));
        Assert.Contains("all your mana", RunWords.RestLead(Hero()));
        Assert.Equal("Mana 3 of 34", RunWords.Mana(Hero(mana: 3), Pack));
        Assert.Equal(("Health potion (70 gold)", "Mana potion (35 gold)"), (RunWords.PotionButton(70), RunWords.ManaPotionButton(35)));
        Assert.Contains("health", RunWords.PotionDrunk);
        Assert.Contains("mana", RunWords.ManaPotionDrunk);
    }

    [Fact]
    public void A_piece_lists_its_mana() =>
        Assert.Contains(GearText.Stats(Piece("t", "hat", 140)), s => s is { Label: "Mana", Value: 140, Percent: false });
}
