using System.Diagnostics;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>What the wizards of a Roguelike fight wear for the eye (playtest of 0.8.4.4, bugs 5 and 6): the badge and the plate trim of every person, and the gear on everybody's figure, in solo runs, co-op fights and
/// PvP rounds, the same on every computer (real loopback sockets). None of it may change the duel.</summary>
[Collection(Alone.Name)]
public sealed class RunDressTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private static readonly IReadOnlyDictionary<string, string> HostLooks = new Dictionary<string, string> { ["fire"] = "look.fire", ["ice"] = "look.ice" };
    private static readonly IReadOnlyDictionary<string, string> BenLooks = new Dictionary<string, string> { ["ice"] = "look.gold", ["fire"] = "look.run" };

    private const string PoolHat = "g.coop.custom";
    private const string Pools = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},
         "gear":{"pools":{},"custom":[{"id":"g.coop.custom","name":"Co-op Test Hat","slot":"hat","school":"universal","schoolOnly":false,"level":1,"look":"gear.hat.storm"}]}}
        """;

    /// <summary>The host "Hosty" (fire) and "Ben" (ice), each with a badge and trims, in a started run.</summary>
    private async Task<(HostLobby Host, GuestLobby Ben)> Started(RoguelikeMode mode, int seed, byte[]? pool = null)
    {
        var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire", PlayerBadge = "Ring Rookie", PlayerLooks = HostLooks }, out string? why, port: 0);
        Assert.True(host is not null, why);
        _open.Add(host!);
        var (ben, whyBen) = await GuestLobby.Join(Pack, $"127.0.0.1:{host!.Port}", "Ben", "ice", badge: "Hot Hand", looks: BenLooks);
        Assert.True(ben is not null, whyBen);
        _open.Add(ben!);
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(mode);
        await Until(() => ben!.State.Roguelike == mode, "Ben sees the mode");
        Assert.Null(host.StartRoguelike(pool, seed: seed));
        await Until(() => mode == RoguelikeMode.Coop ? host.RogueState is not null && ben!.RogueState is not null : host.ContestState is not null && ben!.ContestState is not null, "both build the run");
        return (host, ben!);
    }

    private static async Task Until(Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < 20, $"This did not happen: {what}"); await Task.Delay(5); }
    }

    private static async Task<DuelSession> Fight(Lobby lobby)
    {
        DuelSession? found = null;
        await Until(() =>
        {
            while (lobby.TryTake() is { } e) if (e is LobbyEvent.RogueFightStarting f) found = f.Session;
            return found is not null;
        }, "the fight starts");
        return found!;
    }

    private static (string?, string?)[] Dress(IEnumerable<SeatPlan> seats) => seats.Select(s => (s.Badge, s.Look)).ToArray();
    private static WizardView Named(DuelSession session, string name) => session.View.Wizards.Single(w => w.Name == name);

    [Fact]
    public async Task A_coop_fight_shows_everybodys_badge_and_trim_on_every_computer()
    {
        var (host, ben) = await Started(RoguelikeMode.Coop, 5150);
        int node = host.RogueState!.LegalNodes()[0].Id;
        host.VotePath(node);
        ben.VotePath(node);
        var expected = new (string?, string?)[] { ("Ring Rookie", "look.fire"), ("Hot Hand", "look.gold") };
        foreach (var session in new[] { await Fight(host), await Fight(ben) })
        {
            Assert.Equal(expected, Dress(session.Plan.SideA));
            Assert.All(session.Plan.SideB, s => Assert.Null(s.Badge));                       // CONTROL: the enemies wear none
            Assert.Equal(("Ring Rookie", "look.fire"), (Named(session, "Hosty").Badge, Named(session, "Hosty").Look));
            Assert.Equal(("Hot Hand", "look.gold"), (Named(session, "Ben").Badge, Named(session, "Ben").Look));
        }
        // Every computer builds the plan itself as well (the page before a fight): the same there.
        Assert.Equal(expected, Dress(host.RogueState!.FightPlan().Plan.SideA));
        Assert.Equal(expected, Dress(ben.RogueState!.FightPlan().Plan.SideA));
    }

    /// <summary>The player of side B sees themselves on their own side: their badge must still be theirs, not the other one's.</summary>
    [Fact]
    public async Task A_pvp_round_shows_both_badges_and_trims_at_the_right_wizard_on_both_computers()
    {
        var (host, ben) = await Started(RoguelikeMode.Competitive, 5150);
        foreach (Lobby l in new Lobby[] { host, ben }) l.ReportProgress(0, l.ContestState!.ScoreOf(l.MyId), l.ContestState.RunOf(l.MyId));
        foreach (var session in new[] { await Fight(host), await Fight(ben) })
        {
            Assert.Equal(("Ring Rookie", "look.fire"), (session.Plan.SideA[0].Badge, session.Plan.SideA[0].Look));
            Assert.Equal(("Hot Hand", "look.gold"), (session.Plan.SideB[0].Badge, session.Plan.SideB[0].Look));
            Assert.Equal(("Ring Rookie", "look.fire"), (Named(session, "Hosty").Badge, Named(session, "Hosty").Look));
            Assert.Equal(("Hot Hand", "look.gold"), (Named(session, "Ben").Badge, Named(session, "Ben").Look));
        }
    }

    /// <summary>[task 7.7] Somebody who comes back gets the run over the line and builds it again: the badges come with it.</summary>
    [Fact]
    public async Task A_run_made_again_from_what_travels_has_the_same_badges()
    {
        var (host, _) = await Started(RoguelikeMode.Coop, 5150);
        var sent = (RunSoFar)typeof(Lobby).GetField("Started", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(host)!;
        var again = NetMessage.FromBytes<RunSoFar>(NetMessage.ToBytes(sent with { Past = Array.Empty<NetMessage>() }))!.Coop(Pack);
        int node = again.LegalNodes()[0].Id;
        foreach (int id in again.PartyIds) again.VotePath(id, node);
        again.MoveTo(node);
        Assert.Equal(new (string?, string?)[] { ("Ring Rookie", "look.fire"), ("Hot Hand", "look.gold") }, Dress(again.FightPlan().Plan.SideA));
    }

    private static Player Champion(string? badge = "rank.1") =>
        new("RoosterCat", DateTime.UtcNow, Enumerable.Repeat(new DuelRecord { School = "ice", Result = DuelResult.Won, SideSize = 1 }, 100).ToArray())
        { Badge = badge, Looks = new Dictionary<string, string> { ["fire"] = "look.gold" } };

    private static readonly MapNode Room = new(40, 5, 2, EventKind.Duel, 50, Array.Empty<int>());

    [Fact]
    public void A_solo_fight_gets_the_players_own_badge_and_the_trim_of_the_runs_school()
    {
        var fight = RunDuels.Duel(Runs.New(7, "fire", 2, Pack), Room, Pack);
        var dressed = RunDuels.Dressed(fight, Champion());
        Assert.Equal(("Ring Rookie", "look.gold"), (dressed.Plan.SideA[0].Badge, dressed.Plan.SideA[0].Look));
        Assert.All(dressed.Plan.SideB, s => Assert.Null(s.Badge));
        // CONTROLS: a badge that is not earned is not worn, another school has its own trim, and nobody signed in wears nothing.
        Assert.Null(RunDuels.Dressed(fight, Champion("rank.500")).Plan.SideA[0].Badge);
        Assert.Null(RunDuels.Dressed(RunDuels.Duel(Runs.New(7, "storm", 2, Pack), Room, Pack), Champion()).Plan.SideA[0].Look);
        Assert.Same(fight, RunDuels.Dressed(fight, null));
    }

    [Fact]
    public void A_badge_and_a_trim_change_nothing_in_the_duel()
    {
        var bare = RunDuels.Duel(Runs.New(7, "fire", 2, Pack), Room, Pack).Plan;
        var dressed = bare with { SideA = bare.SideA.Select(s => s with { Badge = "Ring Rookie", Look = "look.gold" }).ToArray() };
        string[] Course(DuelPlan plan)
        {
            var prints = new List<string>();
            var fingerprint = typeof(DuelSession).GetMethod("Fingerprint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            using var session = DuelSession.Start(Pack, new RunDuelPlan(plan, Array.Empty<bool>()));
            var over = new AutoPlayer(session, AutoPlayer.Policy.Random, 3).Run(TimeSpan.FromSeconds(60), step => prints.Add(string.Join(",", step.After.Wizards.Select(w => $"{w.Health}/{w.Mana}"))));
            prints.Add($"{over.Winner} {over.Rounds} {fingerprint.Invoke(session, null)}");
            return prints.ToArray();
        }
        var course = Course(bare);
        Assert.True(course.Length > 5);
        Assert.Equal(course, Course(dressed));
        Assert.NotEqual(course, Course(bare with { Seed = bare.Seed + 1 }));                 // CONTROL: other dice do show
    }

    // ---- the gear on the figures ----

    /// <summary>A piece that only the host's pool file has is known by its look on both computers, on the friend's wizard as on one's own.</summary>
    [Fact]
    public async Task Everybody_sees_the_gear_of_everybody_in_a_coop_fight_also_a_piece_of_the_hosts_pool()
    {
        var (host, ben) = await Started(RoguelikeMode.Coop, 2026, Encoding.UTF8.GetBytes(Pools));
        string own = Pack.Gear.First(g => g.Slot == "robe" && g.Look.Length > 0).Id;
        var saves = host.RogueState!.PartyIds.ToDictionary(id => id, id => host.RogueState.RunOf(id) with { GearWorn = id == 0 ? new[] { PoolHat } : new[] { own } });
        foreach (var s in new[] { host.RogueState, ben.RogueState! }) s.RestoreRuns(saves);
        int node = host.RogueState.LegalNodes()[0].Id;
        host.VotePath(node);
        ben.VotePath(node);
        foreach (var session in new[] { await Fight(host), await Fight(ben) })
        {
            Assert.Equal(new[] { "gear.hat.storm" }, Named(session, "Hosty").Wearing);
            Assert.Equal(new[] { Pack.GearById(own).Look }, Named(session, "Ben").Wearing);
            Assert.All(session.View.Wizards.Where(w => w.Seat.Team == 1), w => Assert.Empty(w.Wearing));       // CONTROL: enemies of the card file have no gear in the plan
        }
    }

    [Fact]
    public void In_pvp_each_wizard_wears_their_own_gear_seen_from_either_side_and_a_computer_wears_its_gear_too()
    {
        string[] Of(string look) => new[] { Pack.Gear.First(g => g.Look == look).Id };
        var plan = new DuelPlan(DuelFormat.PvPAlternating, 5, new[] { new SeatPlan("fire", "Ava") { GearIds = Of("gear.hat.fire") } }, new[] { new SeatPlan("ice") { GearIds = Of("gear.robe.ice") } }) { Level = 50 };
        using var ava = DuelSession.Start(Pack, new RunDuelPlan(plan, Array.Empty<bool>()));
        Assert.Equal(new[] { "gear.hat.fire" }, ava.View.Player.Wearing);
        Assert.Equal(new[] { "gear.robe.ice" }, ava.View.Wizards.Single(w => !w.IsPlayer).Wearing);
    }
}
