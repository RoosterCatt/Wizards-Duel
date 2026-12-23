using System.Diagnostics;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>[0.8.4.4, task 7.3] The website's ambush settings (<c>ambush</c> in the pool file): the health of the enemies one player faces alone, and whether their pips come every other round.
/// Without the section, or with a number out of range, the plan is the one of <see cref="AmbushEaseTests"/>.</summary>
[Collection(Alone.Name)]
public class AmbushPoolTests
{
    private static string File(string ambush) =>
        "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":{\"universal\":{},\"pools\":{}},\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}}," + Fx.NoHelp
        + (ambush.Length == 0 ? "" : ",\"ambush\":" + ambush) + "}";

    private static ContentPack With(string ambush) => RunPools.Apply(SampleContent.StarterPack with { }, RunPools.Parse(File(ambush))!);
    private static Run Hero(ContentPack pack) => Runs.New(4242, "fire", 1, pack) with { Level = 20, Health = WizardLevels.Exact("fire", 20).Health };
    private static MapNode Qm => Fx.Node(20, EventKind.Mystery, 7);
    private static MysteryOutcome Ambush(int enemies) => new(MysteryKind.Ambush) { Enemies = enemies };
    private static DuelPlan Plan(ContentPack pack, int enemies) => RunDuels.ForMystery(Hero(pack), Qm, pack, Ambush(enemies)).Plan;
    private static (int, bool) Ease(DuelPlan plan) => plan.SideB.Select(s => (s.HealthPercent, s.SlowPips)).Distinct().Single();

    [Fact]
    public void Without_the_section_every_plan_is_the_one_it_was()
    {
        var plain = Fx.NoSmallPartyHelp;
        foreach (string file in new[] { "", "{}", "[]", "null" })
        {
            var pack = With(file);
            Assert.Equal((100, false), Ease(Plan(pack, 2)));
            Assert.Equal((60, true), Ease(Plan(pack, 3)));
            Assert.Equal((40, true), Ease(Plan(pack, 4)));
            for (int n = 2; n <= 4; n++) Assert.Equal(System.Text.Json.JsonSerializer.Serialize(Plan(plain, n)), System.Text.Json.JsonSerializer.Serialize(Plan(pack, n)));
        }
    }

    [Fact]
    public void The_numbers_of_the_file_are_in_the_plan_and_nothing_else_moves()
    {
        var pack = With("{\"threeHealth\":50,\"fourHealth\":30,\"slowPips\":false}");
        Assert.Equal((50, false), Ease(Plan(pack, 3)));
        Assert.Equal((30, false), Ease(Plan(pack, 4)));
        Assert.Equal((100, false), Ease(Plan(pack, 2)));                                    // two are never eased
        Assert.Equal((100, true), Ease(Plan(With("{\"threeHealth\":100}"), 3)));            // full health, still slow
        Assert.Equal((60, false), Ease(Plan(With("{\"slowPips\":false}"), 3)));             // one alone keeps the others
        Assert.Equal((1, true), Ease(Plan(With("{\"fourHealth\":1}"), 4)));
        for (int n = 3; n <= 4; n++)
        {
            var (now, was) = (Plan(pack, n), Plan(Fx.NoSmallPartyHelp, n));
            Assert.Equal(was.Seed, now.Seed);
            Assert.Equal(was.SideB.Select(s => (s.Character, s.CardLevelCap)), now.SideB.Select(s => (s.Character, s.CardLevelCap)));
        }

        // A party that is down to one is a lone player, a party of two is not.
        CoopPlayer[] party = { new(Hero(pack), "Ann"), new(Hero(pack) with { School = "ice" }, "Ben") };
        Assert.Equal((50, false), Ease(RunCoop.CoopForMystery(party.Take(1).ToArray(), Qm, pack, Ambush(3)).Plan));
        Assert.Equal((100, false), Ease(RunCoop.CoopForMystery(party, Qm, pack, Ambush(3)).Plan));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("-5")]
    [InlineData("\"50\"")]
    [InlineData("null")]
    [InlineData("1e30")]
    public void A_number_out_of_1_to_100_is_the_built_in_one(string bad)
    {
        var pack = With($"{{\"threeHealth\":{bad},\"fourHealth\":{bad},\"slowPips\":{bad}}}");
        Assert.Equal((60, true), Ease(Plan(pack, 3)));
        Assert.Equal((40, true), Ease(Plan(pack, 4)));
    }

    [Theory]
    [InlineData(RoguelikeMode.Coop)]
    [InlineData(RoguelikeMode.Competitive)]
    public async Task An_online_run_uses_the_hosts_file(RoguelikeMode mode)
    {
        using var host = HostLobby.Open(SampleContent.StarterPack, "Hosty", new DuelChoices { PlayerSchool = "fire", SideSize = 2 }, out string? why, port: 0);
        Assert.True(host is not null, why);
        var (ben, problem) = await GuestLobby.Join(SampleContent.StarterPack, $"127.0.0.1:{host!.Port}", "Ben", "ice");
        Assert.True(ben is not null, problem);
        using var guest = ben!;
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(mode);
        await Until(() => guest.State.Roguelike == mode);
        Assert.Null(host.StartRoguelike(Encoding.UTF8.GetBytes(File("{\"threeHealth\":50,\"fourHealth\":30,\"slowPips\":false}")), seed: 777));
        ContentPack? Of(Lobby l) => l.RogueState?.Pack ?? l.ContestState?.Pack;
        await Until(() => Of(host) is not null && Of(guest) is not null);
        foreach (var lobby in new Lobby[] { host, guest })
        {
            Assert.Equal((50, false), Ease(Plan(Of(lobby)!, 3)));
            Assert.Equal((30, false), Ease(Plan(Of(lobby)!, 4)));
        }
    }

    private static async Task Until(Func<bool> done)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < 15); await Task.Delay(5); }
    }
}
