using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>[user 2026-12-22, plan "Mana"] A share of the mana comes back after every fight, gear keeps the percent, and a run without mana. By hand, from the level chart: 34 at level 10,
/// 36 at 11, 120 at 50.</summary>
public sealed class ManaRulesTests : IDisposable
{
    private static readonly ContentPack Pack = SampleContent.StarterPack with
    {
        Gear = SampleContent.StarterPack.Gear.Concat(new[] { Piece("t.hat40", 40), Piece("t.hat10", 10), Piece("t.hat66", 66) }).ToArray(),
    };

    private static Gear Piece(string id, int mana) => new(id, id) { Slot = "hat", Level = 1, MaxMana = mana };

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "run-mana-rules-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); }

    private static ContentPack With(string section) => RunPools.Apply(Pack with { }, RunPools.Parse(
        "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":{\"universal\":{},\"pools\":{}},\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}}"
        + (section.Length == 0 ? "" : ",\"mana\":" + section) + "}")!);

    private static Run Hero(int level = 10, int? mana = null) => Fx.RunOf("fire", level, health: 200) with { Mana = mana, Gold = 5000 };
    private static DuelStep.DuelOver Over(int? winner, bool fled = false) => new(winner, 3, fled) { Before = null!, After = null! };
    private static Run After(Run run, int? left, ContentPack? pack = null, int? winner = 0, bool fled = false, long xp = 0) =>
        RunEvents.AfterDuel(run, Fx.Node(run.Level), Over(winner, fled), xp, new long[] { 0 }, 150, manaLeft: left, pack: pack ?? Pack).Run;

    // ---- after a fight ----

    [Theory]
    [InlineData(0, 2)]              // 5% of 34 is 1.7
    [InlineData(12, 14)]
    [InlineData(31, 33)]
    public void Five_percent_of_the_most_comes_back_after_a_fight_won_drawn_or_fled(int left, int then)
    {
        Assert.Equal(then, After(Hero(), left).Mana);
        Assert.Equal(then, After(Hero(), left, winner: null).Mana);
        Assert.Equal(then, After(Hero(), left, winner: 1, fled: true).Mana);
        Assert.Equal(then, After(Hero(mana: left), null).Mana);             // nothing spent in this fight, some in the one before
    }

    [Fact]
    public void Never_above_the_most_and_full_is_full()
    {
        Assert.Null(After(Hero(), 32).Mana);                                // 32 + 2 = 34
        Assert.Null(After(Hero(), 33).Mana);
        Assert.Null(After(Hero(), null).Mana);
        // The share is of the most with the gear on: 5% of 74 is 3.7. And it comes before the level of the fight: 0 + 2, then 34 to 36.
        Assert.Equal(4, After(Hero() with { GearWorn = new[] { "t.hat40" } }, 0).Mana);
        Assert.Equal(2 + 2, After(Hero(), 0, xp: RunLevels.XpFor(10)).Mana);
    }

    [Fact]
    public void A_lost_fight_gives_nothing() => Assert.Equal(3, RunEvents.AfterDuel(Hero(mana: 3), Fx.Node(10), Over(1), 0, new long[] { 0 }, 0, manaLeft: 1, pack: Pack).Run.Mana);

    [Theory]
    [InlineData("", 2)]
    [InlineData("{}", 2)]
    [InlineData("[]", 2)]
    [InlineData("{\"afterFight\":-1}", 2)]
    [InlineData("{\"afterFight\":101}", 2)]
    [InlineData("{\"afterFight\":\"40\"}", 2)]
    [InlineData("{\"afterFight\":0}", 0)]
    [InlineData("{\"afterFight\":40}", 14)]         // 13.6
    [InlineData("{\"afterFight\":100}", null)]
    public void The_percent_is_the_websites(string section, int? then) => Assert.Equal(then, After(Hero(), 0, With(section)).Mana);

    /// <summary>[user 2026-12-22: "lets do 5% for now", "make the core game have this alongside my pool"] The rule of the game and the pool file that comes with it say the same.</summary>
    [Fact]
    public void The_game_and_its_own_pool_file_say_five_percent()
    {
        Assert.Equal(5, RunGear.ManaBack);
        var pools = RunPools.Parse(Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!;
        Assert.Equal(5, pools.ManaBack);
        Assert.Contains("\"mana\":{\"afterFight\":5}", Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes));          // written out, not only the default
    }

    [Fact]
    public void A_coop_run_gives_it_to_each_of_the_party()
    {
        var s = RogueSession.StartCoop(1, 5150, With("{\"afterFight\":40}"), new[] { (0, "Ava", (string?)"fire"), (1, "Bo", "ice") });
        s.MoveTo(s.LegalNodes().First(n => n.Kind == EventKind.Duel).Id);
        s.ApplyFightResult(true, new Dictionary<int, int> { [0] = 300, [1] = 0 }, new Dictionary<int, int> { [0] = 0, [1] = 4 });
        // Level 1 has 15, so 6 come back; the fight may bring a level.
        Assert.Equal(6 + WizardLevels.Mana(s.RunOf(0).Level) - 15, s.RunOf(0).Mana);
        Assert.Equal(10 + WizardLevels.Mana(s.RunOf(1).Level) - 15, s.RunOf(1).Mana);

        var fled = RogueSession.StartCoop(1, 5150, With("{\"afterFight\":40}"), new[] { (0, "Ava", (string?)"fire"), (1, "Bo", "ice") });
        fled.MoveTo(fled.LegalNodes().First(n => n.Kind == EventKind.Duel).Id);
        fled.ApplyFightResult(false, new Dictionary<int, int> { [0] = 300, [1] = 300 }, new Dictionary<int, int> { [0] = 0, [1] = 4 }, fell: false, fled: new[] { 0, 1 });
        Assert.Equal((6, 10), (fled.RunOf(0).Mana!.Value, fled.RunOf(1).Mana!.Value));
    }

    private static RogueSession RogueBazaar(ContentPack pack, bool manaOff)
    {
        for (int seed = 1; ; seed++)
        {
            var s = RogueSession.StartCoop(1, seed, pack, new[] { (0, "Ava", (string?)"fire"), (1, "Bo", "ice") }, manaOff: manaOff);
            var map = s.RunOf(0).Map;
            if (map.Nodes.FirstOrDefault(n => n.Kind == EventKind.Bazaar) is not { } shop || map.Nodes.FirstOrDefault(n => n.Next.Contains(shop.Id)) is not { } before) continue;
            s.RestoreRuns(new[] { 0, 1 }.ToDictionary(id => id, id => s.RunOf(id) with { At = before.Id, Done = new[] { before.Id }, Gold = 5000, Mana = manaOff ? null : 1 }));
            s.MoveTo(shop.Id);
            Assert.NotNull(s.ViewFor(0).Shop);
            return s;
        }
    }

    // ---- gear keeps the percent ----

    private static Run On(Run run, string id) { var d = RunGear.Equip(run, Pack, id); Assert.True(d.Ok, d.Why); return d.Run; }
    private static Run Off(Run run, string id) { var d = RunGear.Unequip(run, Pack, id); Assert.True(d.Ok, d.Why); return d.Run; }

    [Fact]
    public void Thirty_of_sixty_becomes_fifty_of_a_hundred_and_back()
    {
        // Level 10 has 34: 100 with the hat of 66.
        var run = Hero(mana: 17) with { GearBag = new[] { "t.hat66" } };
        var on = On(run, "t.hat66");
        Assert.Equal((50, 100), (RunGear.ManaOf(on, Pack), RunGear.MaxMana(on, Pack)));
        Assert.Equal(17, Off(on, "t.hat66").Mana);
        Assert.Equal(0, On(run with { Mana = 0 }, "t.hat66").Mana);
        Assert.Null(On(run with { Mana = null }, "t.hat66").Mana);          // full stays full
    }

    [Fact]
    public void Swapping_never_makes_mana_and_loses_none()
    {
        foreach (int start in Enumerable.Range(0, 34))
        {
            var run = Hero(mana: start) with { GearBag = new[] { "t.hat40", "t.hat10", "t.hat66" } };
            for (int i = 0; i < 5; i++) run = Off(On(On(On(run, "t.hat40"), "t.hat10"), "t.hat66"), "t.hat66");
            Assert.Equal(start, run.Mana);
        }
        // After mana was spent with the piece on, that is what counts: 50 of 100, then 3 left, is 1 of 34 (1.02).
        var worn = On(Hero(mana: 17) with { GearBag = new[] { "t.hat66" } }, "t.hat66") with { Mana = 3 };
        Assert.Equal(1, Off(worn, "t.hat66").Mana);
    }

    // ---- no mana at all ----

    [Fact]
    public void A_run_without_mana_has_none_in_any_fight()
    {
        var run = Hero() with { ManaOff = true };
        var party = new[] { new CoopPlayer(run, "Ava"), new CoopPlayer(run, "Bo") };
        var plans = new List<DuelPlan>
        {
            RunDuels.Duel(run, Fx.Node(10), Pack).Plan, RunDuels.Duel(run, Fx.Node(10, EventKind.PvPDuel), Pack).Plan, RunDuels.Duel(run, Fx.Node(45, EventKind.Boss), Pack).Plan,
            RunDuels.ForMystery(run, Fx.Node(10, EventKind.Mystery), Pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 }).Plan,
            RunCoop.CoopDuel(party, Fx.Node(10), Pack).Plan, RunCoop.CoopDuel(party, Fx.Node(45, EventKind.Boss), Pack).Plan,
            RunCoop.CoopForMystery(party, Fx.Node(10, EventKind.Mystery), Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 3 }).Plan,
        };
        plans.AddRange(RunEvents.DungeonFights(run, Fx.Node(10, EventKind.Dungeon), Pack).Select(f => f.Duel.Plan));
        plans.AddRange(Enumerable.Range(0, 3).Select(i => RunCoop.CoopDungeonFight(party, Fx.Node(10, EventKind.Dungeon), Pack, i).Plan));
        Assert.Equal(13, plans.Count);
        foreach (var plan in plans)
        {
            var state = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new GreedyAiController(Array.Empty<Spell>())).State;
            Assert.All(state.TeamA.Concat(state.TeamB), w => Assert.Null(w.Mana));
            Assert.True(((NetMessage.Start)NetMessage.Parse(new NetMessage.Start(1, plan, new Seat(0, 0)).ToLine())!).Plan.NoMana);          // it travels
        }
        Assert.False(RunDuels.Duel(Hero(), Fx.Node(10), Pack).Plan.NoMana);
    }

    [Fact]
    public void And_no_number()
    {
        var run = Hero() with { ManaOff = true };
        Assert.Equal((0, 0, 0), (RunGear.MaxMana(run, Pack), RunGear.ManaOf(run, Pack), RunStats.For(run, Pack).MaxMana));
        Assert.Equal("", RunWords.Mana(run, Pack));
        Assert.DoesNotContain("mana", RunWords.RestLead(run), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("mana", RunWords.RestLead(Hero()), StringComparison.OrdinalIgnoreCase);
        Assert.Null(After(run, null).Mana);
        Assert.Null(On(run with { GearBag = new[] { "t.hat40" } }, "t.hat40").Mana);

        var s = RogueBazaar(Pack, manaOff: true);
        Assert.True(s.RunOf(1).ManaOff);
        Assert.Equal((0, ""), (s.ViewFor(0).MaxMana, RunWords.Mana(s.ViewFor(0))));
    }

    [Fact]
    public void The_rounds_against_other_players_have_none_either()
    {
        var contest = ContestSession.StartContest(1, 5150, Pack, new[] { (0, "Ava", (string?)"fire"), (1, "Bo", "ice"), (2, "Cy", "storm") }, manaOff: true);
        foreach (int id in new[] { 0, 1, 2 }) contest.ReportProgress(id, 0, new PlayerScore(), contest.RunOf(id));
        Assert.NotNull(contest.OpenRound());
        foreach (int id in new[] { 0, 1, 2 }) Assert.True(contest.PvPPlanFor(id).NoMana);        // the odd one out too
    }

    [Fact]
    public void The_switch_is_kept_in_the_settings_the_save_and_on_the_next_floor()
    {
        Assert.True(new GameRules().RunMana);
        Assert.False(Settings.Parse(new Settings { Rules = new GameRules { RunMana = false } }.ToJson()).Rules.RunMana);
        Assert.True(Settings.Parse("""{ "rules": { "pveSeconds": 45 } }""").Rules.RunMana);
        Assert.Contains("no mana", new GameRules { RunMana = false }.ManaOffWords);
        Assert.Null(new GameRules().ManaOffWords);

        var store = new RunStore(_dir);
        var run = Runs.New(5, "fire", 1, Pack) with { ManaOff = true, ManaShare = new(3, 7) };
        Assert.True(store.Save("Tester", run));
        Assert.True(store.TryLoad("Tester", out var back, out string? why), why);
        Assert.Equal((true, new ManaShare(3, 7)), (back!.ManaOff, back.ManaShare));
        Assert.True(Runs.NextFloor(run with { Done = run.Map.Nodes.Where(n => n.Kind == EventKind.Boss).Select(n => n.Id).ToArray() })!.ManaOff);
        Assert.True(RunBank.Fresh(5, "fire", 1, Pack, cheatsOff: false, manaOff: true, null).ManaOff);
    }
}
