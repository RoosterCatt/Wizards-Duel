using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>[user 2026-12-22] Fewer than four wizards face enemies with less health: on floors 1 and 2 the help fades with the level, on floors 3 to 5 it stays. Enemies with a base health of 150 or less
/// (the Wandering Dust Bunny and the Candlewick Scout) keep all of theirs. The numbers are on the website (<c>smallParty</c> in the pool file).</summary>
public class SmallPartyHelpTests
{
    private const string Mine = "{\"one\":60,\"two\":30,\"three\":10,\"goneAtLevel\":101,\"laterOne\":50,\"laterTwo\":20,\"laterThree\":5,\"fullHealthUpTo\":150}";
    private static readonly string[] Schools = { "fire", "ice", "storm", "life" };

    private static ContentPack With(string help) => RunPools.Apply(SampleContent.StarterPack with { }, RunPools.Parse(
        "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":{\"universal\":{},\"pools\":{}},\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}}"
        + (help.Length == 0 ? "" : ",\"smallParty\":" + help) + "}")!);

    private static CoopPlayer[] Party(ContentPack pack, int players, int level, int floor = 1) => Schools.Take(players)
        .Select((s, i) => new CoopPlayer(Runs.New(4242, s, floor, pack) with { Level = level, Health = WizardLevels.Exact(s, level).Health }, "P" + i)).ToArray();

    private static int[] Shares(RunDuelPlan fight) => fight.Plan.SideB.Select(s => s.HealthPercent).Distinct().ToArray();

    [Theory]
    [InlineData(1, 1, 41, 64)]      // 60 off at level 1, nothing at 101: at 41 there is 36 off
    [InlineData(2, 1, 41, 82)]
    [InlineData(3, 1, 41, 94)]
    [InlineData(4, 1, 41, 100)]
    [InlineData(1, 2, 81, 88)]
    [InlineData(1, 2, 101, 100)]
    [InlineData(1, 3, 110, 50)]     // floors 3 to 5: always the same
    [InlineData(2, 4, 150, 80)]
    [InlineData(3, 5, 175, 95)]
    [InlineData(4, 5, 175, 100)]
    public void Fewer_wizards_face_weaker_enemies(int players, int floor, int level, int share)
    {
        var pack = With(Mine);
        var party = Party(pack, players, level, floor);
        var arc = Arcs.For(floor);
        var duel = Fx.Node(level, EventKind.Duel, 5);
        var boss = Fx.Node(arc.BossMinLevel, EventKind.Boss, 16);
        Assert.Equal(new[] { share }, Shares(RunCoop.CoopDuel(party, duel, pack)));
        Assert.Equal(new[] { share }, Shares(RunCoop.CoopDuel(party, boss, pack)));
        for (int fight = 0; fight < RunCoop.DungeonFightCount; fight++) Assert.Equal(new[] { share }, Shares(RunCoop.CoopDungeonFight(party, Fx.Node(level, EventKind.Dungeon, 8), pack, fight)));
        Assert.Equal(new[] { share }, Shares(RunCoop.CoopForMystery(party, Fx.Node(level, EventKind.Mystery, 7), pack, new MysteryOutcome(MysteryKind.Miniboss))));
        if (players > 1) return;

        // A run alone, and a competitive one, which is played alone too: the same numbers.
        var run = party[0].Run;
        Assert.Equal(new[] { share }, Shares(RunDuels.Duel(run, duel, pack)));
        Assert.Equal(new[] { share }, Shares(RunDuels.Duel(run, boss, pack)));
        Assert.All(RunEvents.DungeonFights(run, Fx.Node(level, EventKind.Dungeon, 8), pack), f => Assert.Equal(new[] { share }, Shares(f.Duel)));
    }

    [Fact]
    public void Nothing_else_in_the_plan_moves_and_experience_stays()
    {
        var (with, without) = (With(Mine), With("{\"one\":0,\"two\":0,\"three\":0,\"laterOne\":0,\"laterTwo\":0,\"laterThree\":0}"));
        var node = Fx.Node(41, EventKind.Duel, 5);
        var (now, then) = (RunDuels.Duel(Party(with, 1, 41)[0].Run, node, with), RunDuels.Duel(Party(without, 1, 41)[0].Run, node, without));
        Assert.Equal(new[] { 100 }, Shares(then));
        Assert.Equal(JsonSerializer.Serialize(then.Plan), JsonSerializer.Serialize(now.Plan with { SideB = now.Plan.SideB.Select(s => s with { HealthPercent = 100 }).ToArray() }));
        Assert.Equal(Runs.EnemyXp(without, then), Runs.EnemyXp(with, now));
    }

    [Fact]
    public void Enemies_of_150_base_health_or_less_keep_all_of_it()
    {
        // The first fight of a run is the Wandering Dust Bunny (55); at level 4 only the Candlewick Scout (150) comes.
        var pack = With(Mine);
        foreach (var (level, row, who) in new[] { (1, 1, "rogue.wandering-dust-bunny"), (4, 2, "rogue.candlewick-scout") })
        {
            var fight = RunDuels.Duel(Party(pack, 1, level)[0].Run, Fx.Node(level, EventKind.Duel, row), pack);
            Assert.All(fight.Plan.SideB, s => Assert.Equal((who, 100), (s.Character, s.HealthPercent)));
        }
        // The limit is on the website too, and it goes by the health the enemy has there.
        Assert.All(RunDuels.Duel(Party(pack, 1, 4)[0].Run, Fx.Node(4, EventKind.Duel, 2), With("{\"fullHealthUpTo\":149}")).Plan.SideB, s => Assert.True(s.HealthPercent < 100));
        Assert.Equal(new[] { 100 }, Shares(RunDuels.Duel(Party(pack, 1, 41)[0].Run, Fx.Node(41, EventKind.Duel, 5), With("{\"fullHealthUpTo\":100000}"))));
    }

    [Fact]
    public void A_fight_between_wizards_and_a_full_side_get_no_help()
    {
        var pack = With(Mine);
        var party = Party(pack, 1, 41);
        var qm = Fx.Node(41, EventKind.Mystery, 7);
        Assert.Equal(new[] { 100 }, Shares(RunDuels.Duel(party[0].Run, Fx.Node(41, EventKind.PvPDuel, 5), pack)));
        Assert.Equal(new[] { 100 }, Shares(RunDuels.ForMystery(party[0].Run, qm, pack, new MysteryOutcome(MysteryKind.PvP) { WizardLevel = 40 })));
        Assert.Equal(new[] { 100 }, Shares(RunCoop.CoopDuel(Party(pack, 2, 41), Fx.Node(41, EventKind.PvPDuel, 5), pack)));
        // A team fight: the computer teammates count as wizards of the side.
        Assert.Equal(new[] { 100 }, Shares(RunDuels.ForMystery(party[0].Run, qm, pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 4 })));
        Assert.Equal(new[] { 94 }, Shares(RunDuels.ForMystery(party[0].Run, qm, pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 })));
    }

    [Theory]
    [InlineData(2, 64)]       // an ambush of two is not eased of itself
    [InlineData(3, 60)]       // eased to 60 already: the lower of the two, never both
    [InlineData(4, 40)]
    public void An_ambush_takes_the_bigger_help_and_not_both(int enemies, int share)
    {
        var pack = With(Mine);
        var ambush = RunDuels.ForMystery(Party(pack, 1, 41)[0].Run, Fx.Node(41, EventKind.Mystery, 7), pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = enemies });
        Assert.Equal(new[] { share }, Shares(ambush));
        var deep = RunDuels.ForMystery(Party(pack, 1, 110, 3)[0].Run, Fx.Node(110, EventKind.Mystery, 7), pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 3 });
        Assert.Equal(new[] { 50 }, Shares(deep));
    }

    [Fact]
    public void Without_the_section_or_with_a_bad_number_the_built_in_help_counts()
    {
        var node = Fx.Node(41, EventKind.Duel, 5);
        int[] Of(string help) { var pack = With(help); return Shares(RunDuels.Duel(Party(pack, 1, 41)[0].Run, node, pack)); }
        Assert.Equal(new SmallPartyHelp(60, 30, 10, 200, SmallPartyHelp.BuiltIn.LaterOne, SmallPartyHelp.BuiltIn.LaterTwo, SmallPartyHelp.BuiltIn.LaterThree, 150), SmallPartyHelp.BuiltIn);
        var usual = Shares(RunDuels.Duel(Party(SampleContent.StarterPack, 1, 41)[0].Run, node, SampleContent.StarterPack));
        Assert.Equal(new[] { 52 }, usual);                  // 60 x 159 / 199 = 47.9 off
        foreach (string file in new[] { "", "{}", "[]", "null", "{\"one\":-1}", "{\"one\":100}", "{\"one\":\"5\"}", "{\"goneAtLevel\":1}" }) Assert.Equal(usual, Of(file));
        Assert.Equal(new[] { 100 }, Of("{\"one\":0}"));
        Assert.Equal(new[] { 21 }, Of("{\"one\":99}"));     // 99 x 159 / 199 = 79.1 off
    }
}
