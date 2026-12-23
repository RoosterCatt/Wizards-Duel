using System.Diagnostics;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>0.8.4.4, task 6.4: gear in duels and tournaments of a lobby, on real sockets. The host's rules and the host's pool file count; every computer has the same duel or none.</summary>
[Collection(Alone.Name)]
public sealed class DuelGearLobbyTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    /// <summary>A pool file with these hats (id, health).</summary>
    private static byte[] File(params (string Id, int Health)[] hats) => Encoding.UTF8.GetBytes(
        "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":{\"universal\":{},\"pools\":{}},\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{},\"custom\":["
        + string.Join(",", hats.Select(h => $"{{\"id\":\"{h.Id}\",\"name\":\"Hat {h.Id}\",\"slot\":\"hat\",\"school\":\"universal\",\"schoolOnly\":false,\"level\":10,\"modifiers\":{{\"maxHealth\":{h.Health}}}}}")) + "]}}");

    private static readonly byte[] HostFile = File(("t.host", 300), ("t.both", 100));
    private static readonly byte[] GuestFile = File(("t.guest", 700), ("t.both", 999));       // the same id, another piece: the host's counts

    private static void Wear(Lobby lobby, byte[]? file, params GearSet[] sets)
    {
        lobby.GearFile = () => file;
        lobby.WearGear(new DuelGear(file is null ? Pack : RunPools.FromBytes(file)!.Value.RunPack, sets, 10));
    }

    private static GearSet Hat(string school, string id, int level = 10) => new(school, level, new Dictionary<string, string> { ["hat"] = id });

    private HostLobby Host(int size = 1, GameRules? rules = null, DuelFormat format = DuelFormat.PvPAlternating)
    {
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = format, SideSize = size, Difficulty = Difficulty.Easy, PlayerSchool = "fire", Rules = rules ?? new GameRules() }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name = "Ben", string? school = "ice")
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 20)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}"); await Task.Delay(5); }
    }

    private static List<LobbyEvent> Drain(Lobby lobby) { var l = new List<LobbyEvent>(); while (lobby.TryTake() is { } e) l.Add(e); return l; }

    private static async Task<T> Next<T>(Lobby lobby, Func<T, bool>? which = null) where T : LobbyEvent
    {
        T? found = null;
        await Until(() => (found = Drain(lobby).OfType<T>().FirstOrDefault(e => which?.Invoke(e) ?? true) ?? found) is not null, typeof(T).Name);
        return found!;
    }

    private static async Task Begin(HostLobby host, int seed, params GuestLobby[] guests)
    {
        await Until(() => guests.All(g => !g.Me.InDuel), "the guests are back");
        foreach (var g in guests) g.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "everybody is ready");
        Assert.Null(host.StartDuel(seed));
    }

    private static Task<List<DuelStep>> Play(DuelSession duel, int seed) => Task.Factory.StartNew(() =>
    {
        var steps = new List<DuelStep>();
        new AutoPlayer(duel, AutoPlayer.Policy.Random, seed).Run(TimeSpan.FromSeconds(40), steps.Add);
        return steps;
    }, TaskCreationOptions.LongRunning);

    private static string[] Story(List<DuelStep> steps, int ownTeam) => PickOrder.Agreed(steps.Where(s => s is not DuelStep.ChoosePrompt).Select(s => s.GetType().Name + " " + string.Join(' ', s.After.Wizards
        .Select(w => (Team: ownTeam == 0 ? w.Seat.Team : 1 - w.Seat.Team, w)).OrderBy(p => p.Team).ThenBy(p => p.w.Seat.Position).Select(p => $"{p.Team}.{p.w.Seat.Position}:{p.w.Name}:{p.w.Health}"))).ToArray()).ToArray();

    /// <summary>Both play the duel to its end; every step is the same on both.</summary>
    private static async Task SameToTheEnd(LobbyEvent.DuelStarted a, LobbyEvent.DuelStarted b)
    {
        var (seenA, seenB) = (Play(a.Session, 1), Play(b.Session, 2));
        await Task.WhenAll(seenA, seenB);
        Assert.Equal(DuelEnding.Fought, Assert.IsType<DuelStep.DuelOver>((await seenA)[^1]).Ending);
        Assert.Equal(Story(await seenA, a.Own.Team), Story(await seenB, b.Own.Team));
    }

    private static int HealthOf(LobbyEvent.DuelStarted d, Seat seat)
    {
        var state = DuelGearTests.StateOf(d.Session);
        return (seat.Team == 0 ? state.TeamA : state.TeamB)[seat.Position].MaxHealth;
    }

    // ---- duels ----

    [Fact]
    public async Task Two_pool_files_that_differ_give_the_same_duel_with_the_gear_of_the_host_and_name_what_is_left_out()
    {
        var host = Host();
        var ben = await Guest(host);
        Wear(host, HostFile, Hat("fire", "t.host"));
        Wear(ben, GuestFile, Hat("ice", "t.both", 40), Hat("ice", "t.guest", 60), Hat("storm", "t.guest", 40));
        Assert.Null(host.GearWords);
        Assert.Null(ben.GearWords);                                                                 // at level 50 Ben's ice set of 40 is worn, and the host has that piece
        await Begin(host, 31, ben);
        var (a, b) = (await Next<LobbyEvent.DuelStarted>(host), await Next<LobbyEvent.DuelStarted>(ben));
        foreach (var d in new[] { a, b })
        {
            Assert.Equal(WizardLevels.Health("fire", 50) + 300, HealthOf(d, new Seat(0, 0)));
            Assert.Equal(WizardLevels.Health("ice", 50) + 100, HealthOf(d, new Seat(1, 0)));        // the host's t.both, not the 999 of Ben's own file
        }
        await SameToTheEnd(a, b);
        host.DuelDone(); ben.DuelDone();
        await Until(() => host.State.People.All(p => !p.InDuel), "both are back");

        // At level 60 it is the set with a piece the host's file does not have: left out on both, and only Ben is told.
        host.SetRules(DuelFormat.PvPAlternating, 1, Difficulty.Easy, 60);
        await Until(() => ben.GearWords is not null, "Ben is told");
        Assert.Equal("The host's game does not have this gear, so you do not wear it: Hat t.guest.", ben.GearWords);
        Assert.Null(host.GearWords);
        await Begin(host, 32, ben);
        (a, b) = (await Next<LobbyEvent.DuelStarted>(host), await Next<LobbyEvent.DuelStarted>(ben));
        Assert.All(new[] { a, b }, d => Assert.Equal((WizardLevels.Health("ice", 60), WizardLevels.Health("fire", 60) + 300), (HealthOf(d, new Seat(1, 0)), HealthOf(d, new Seat(0, 0)))));
        Assert.Null(a.Plan.SideB[0].GearIds);
        await SameToTheEnd(a, b);

        // Another school, another set.
        host.DuelDone(); ben.DuelDone();
        ben.PickSchool("life");
        await Until(() => ben.GearWords is null, "nothing is left out for a life wizard");
    }

    [Fact]
    public async Task The_file_goes_over_once_and_only_when_a_duel_needs_it()
    {
        var host = Host();
        var ben = await Guest(host);
        Wear(host, HostFile);
        Wear(ben, GuestFile);
        await Begin(host, 3, ben);
        var (a, b) = (await Next<LobbyEvent.DuelStarted>(host), await Next<LobbyEvent.DuelStarted>(ben));     // at once: nobody wears any
        a.Session.Flee(); b.Session.Flee();
        host.DuelDone(); ben.DuelDone();
        Drain(host);

        Wear(host, HostFile, Hat("fire", "t.host"));
        await Begin(host, 4, ben);
        await Next<LobbyEvent.News>(host, n => n.Text == "Sending the gear to Ben.");
        a = await Next<LobbyEvent.DuelStarted>(host);
        b = await Next<LobbyEvent.DuelStarted>(ben);
        Assert.Equal(HealthOf(a, new Seat(0, 0)), HealthOf(b, new Seat(0, 0)));
        a.Session.Flee(); b.Session.Flee();
        host.DuelDone(); ben.DuelDone();

        await Begin(host, 5, ben);                                                                  // the rematch: Ben has it, the duel is there when StartDuel comes back
        Assert.Contains(Drain(host), e => e is LobbyEvent.DuelStarted);

        // The host's file is another one by the next duel.
        (await Next<LobbyEvent.DuelStarted>(ben)).Session.Flee();
        host.DuelDone(); ben.DuelDone();
        Wear(host, File(("t.host", 450)), Hat("fire", "t.host"));
        await Begin(host, 6, ben);
        await Next<LobbyEvent.News>(host, n => n.Text == "Sending the gear to Ben.");
        a = await Next<LobbyEvent.DuelStarted>(host);
        b = await Next<LobbyEvent.DuelStarted>(ben);
        Assert.All(new[] { a, b }, d => Assert.Equal(WizardLevels.Health("fire", 50) + 450, HealthOf(d, new Seat(0, 0))));
    }

    [Fact]
    public async Task A_guest_with_the_same_file_or_the_one_inside_the_game_is_not_sent_any()
    {
        foreach (var (hosts, guests) in new[] { (HostFile, HostFile), (SampleContent.DefaultRoguePoolBytes, GuestFile) })
        {
            var host = Host();
            int sent = 0;
            host.ManglePoolBytesForTest = b => { sent++; return b; };
            var ben = await Guest(host);
            string hat = RunPools.FromBytes(hosts)!.Value.RunPack.Gear.First(g => g is { Slot: "hat", Level: 5 or 10, SchoolOnly: false } && RunGear.IsReal(g)).Id;
            Wear(host, hosts, Hat("fire", hat));
            Wear(ben, guests);
            await Begin(host, 3, ben);
            var (a, b) = (await Next<LobbyEvent.DuelStarted>(host), await Next<LobbyEvent.DuelStarted>(ben));
            Assert.Equal(HealthOf(a, new Seat(0, 0)), HealthOf(b, new Seat(0, 0)));
            Assert.Equal(new[] { hat }, b.Plan.SideA[0].GearIds);
            Assert.Equal(0, sent);
        }
    }

    [Fact]
    public async Task A_file_that_arrives_broken_starts_nothing_and_says_why_and_the_next_start_works()
    {
        var host = Host();
        var ben = await Guest(host);
        Wear(host, HostFile, Hat("fire", "t.host"));
        host.ManglePoolBytesForTest = b => { host.ManglePoolBytesForTest = null; return b[..^40]; };
        await Begin(host, 3, ben);
        var news = await Next<LobbyEvent.News>(host, n => n.Text.Contains("could not read"));
        Assert.Equal("Ben could not read the gear of your game, so it did not start. You can turn Gear off in the Sandbox Options.", news.Text);
        Assert.All(host.State.People, p => Assert.False(p.InDuel));
        await Begin(host, 3, ben);
        var (a, b) = (await Next<LobbyEvent.DuelStarted>(host), await Next<LobbyEvent.DuelStarted>(ben));
        Assert.Equal(HealthOf(a, new Seat(0, 0)), HealthOf(b, new Seat(0, 0)));
    }

    [Fact]
    public async Task While_the_file_is_on_its_way_a_second_start_says_so_and_a_guest_who_leaves_does_not_hold_it_up()
    {
        var host = Host(2);
        var (ben, cleo) = (await Guest(host), await Guest(host, "Cleo", "storm"));
        Wear(host, HostFile, Hat("fire", "t.host"));
        using var hold = new ManualResetEventSlim();
        cleo.GearFile = () => { hold.Wait(TimeSpan.FromSeconds(10)); return null; };                // Cleo's computer is slow to answer
        try
        {
            await Begin(host, 3, ben, cleo);
            await Until(() => host.StartDuel(3) == "The gear is still on its way to Cleo.", "only Cleo is waited for");
            Assert.False(host.Me.InDuel);
            Assert.DoesNotContain(Drain(ben), e => e is LobbyEvent.DuelStarted);
            _ = Task.Run(cleo.Dispose);
        }
        finally { hold.Set(); }
        var (a, b) = (await Next<LobbyEvent.DuelStarted>(host), await Next<LobbyEvent.DuelStarted>(ben));
        Assert.Equal(HealthOf(a, new Seat(0, 0)), HealthOf(b, new Seat(0, 0)));
    }

    [Fact]
    public async Task A_start_that_waited_looks_at_the_lobby_once_more()
    {
        var host = Host();
        var ben = await Guest(host);
        Wear(host, HostFile, Hat("fire", "t.host"));
        using var hold = new ManualResetEventSlim();
        ben.GearFile = () => { hold.Wait(TimeSpan.FromSeconds(10)); return null; };
        await Begin(host, 3, ben);
        host.SetRules(DuelFormat.PvE, 1, Difficulty.Easy, 70);                                      // everybody has to say ready again
        hold.Set();
        await Next<LobbyEvent.News>(host, n => n.Text == "Ben is not ready yet.");
        Assert.False(host.Me.InDuel);
    }

    [Fact]
    public async Task Gear_off_is_none_for_anybody_and_every_lobby_says_so()
    {
        var host = Host(2, new GameRules { ComputerGear = true });
        var ben = await Guest(host);
        Wear(host, HostFile, Hat("fire", "t.host"));
        Wear(ben, GuestFile, Hat("ice", "t.guest"));
        await Until(() => ben.GearWords is not null, "Ben is told");
        host.SetGameRules(host.State.Rules with { Gear = false });
        await Until(() => ben.GearWords == "Gear is off: nobody wears any.", "Ben sees gear off");
        Assert.Equal("Gear is off: nobody wears any.", host.GearWords);
        await Begin(host, 3, ben);
        Assert.All((await Next<LobbyEvent.DuelStarted>(ben)).Plan is var p ? p.SideA.Concat(p.SideB) : null!, s => Assert.Null(s.GearIds));
    }

    [Fact]
    public async Task Computers_and_random_schools_wear_the_same_on_both_computers()
    {
        var host = Host(4, new GameRules { ComputerGear = true });
        host.PickSchool(null);
        var ben = await Guest(host, school: null);
        byte[] file = SampleContent.DefaultRoguePoolBytes;
        Wear(host, file, DuelSetup.Schools.Select(s => Hat(s, RunPools.FromBytes(file)!.Value.RunPack.Gear.First(g => g is { Slot: "hat", Level: 10, SchoolOnly: false } && RunGear.IsReal(g)).Id)).ToArray());
        await Begin(host, 12, ben);
        var (a, b) = (await Next<LobbyEvent.DuelStarted>(host), await Next<LobbyEvent.DuelStarted>(ben));
        Assert.Single(a.Plan.SideA[0].GearIds!);
        Assert.Null(a.Plan.SideB[0].GearIds);
        Assert.All(a.Plan.SideA.Concat(a.Plan.SideB).Where(s => s.Person is null), s => Assert.True(s.GearIds!.Count >= 4));
        await SameToTheEnd(a, b);
    }

    [Fact]
    public async Task The_sets_for_every_school_are_worn_online_and_a_change_of_them_reaches_the_host()
    {
        var host = Host();
        var ben = await Guest(host);
        Wear(host, HostFile, Hat(GearSets.Every, "t.host"));
        Wear(ben, HostFile, Hat("storm", "t.both"), Hat(GearSets.Every, "t.both"));
        Wear(ben, HostFile, Hat("storm", "t.both"), Hat(GearSets.Every, "t.host"));            // changed before the start, the storm set is as it was
        await Begin(host, 7, ben);
        var (a, b) = (await Next<LobbyEvent.DuelStarted>(host), await Next<LobbyEvent.DuelStarted>(ben));
        foreach (var d in new[] { a, b })
        {
            Assert.Equal(new[] { "t.host" }, d.Plan.SideA[0].GearIds);
            Assert.Equal(new[] { "t.host" }, d.Plan.SideB[0].GearIds);
        }
        await SameToTheEnd(a, b);
    }

    [Fact]
    public async Task What_a_guest_sends_is_checked()
    {
        var host = Host();
        var ben = await Guest(host);
        Wear(host, HostFile);
        Wear(ben, HostFile, new GearSet("ice", 10, new Dictionary<string, string> { ["boots"] = "t.host" }), Hat("ice", "t.both", 15), Hat("ice", "t.both", 990));
        Assert.Empty(HostGear.Sane("ice", new GearSet?[] { null, Hat("fire", "t.both"), Hat("ice", "t.both", 15), Hat("ice", new string('x', 101)), new("ice", 10, null!), new("ice", 10, new Dictionary<string, string> { ["tail"] = "t.both" }) }));
        Assert.Single(HostGear.Sane("ice", new GearSet?[] { Hat("ice", "t.both"), Hat("ice", "t.host") }));
        await Begin(host, 3, ben);
        Assert.Null((await Next<LobbyEvent.DuelStarted>(ben)).Plan.SideB[0].GearIds);
    }

    [Fact]
    public void All_the_sets_of_one_school_fit_into_a_line()
    {
        var full = GearSets.Levels.Select(l => new GearSet("balance", l, RunGear.Slots.ToDictionary(s => s, _ => new string('x', 100)))).ToArray();
        int size = new NetMessage.MyGear("balance", full).ToLine().Length;
        Assert.True(size < Peer.MaxLine / 4, $"{size} bytes");
    }

    [Fact]
    public async Task Somebody_who_joins_late_gets_the_file_and_watches_the_same_duel()
    {
        var host = Host(2);
        var ben = await Guest(host);
        Wear(host, HostFile, Hat("fire", "t.host"));
        await Begin(host, 23, ben);
        var (a, b) = (await Next<LobbyEvent.DuelStarted>(host), await Next<LobbyEvent.DuelStarted>(ben));
        var cleo = await Guest(host, "Cleo");
        await Until(() => cleo.State.Live is { Count: 1 }, "Cleo sees the duel to watch");
        cleo.Watch(cleo.State.Live![0].Id);
        var seen = await Next<LobbyEvent.Watching>(cleo);
        Assert.Equal(HealthOf(a, new Seat(0, 0)), DuelGearTests.StateOf(seen.Session).TeamA[0].MaxHealth);
        a.Session.Flee(); b.Session.Flee();
    }

    [Fact]
    public async Task The_people_of_a_boss_fight_wear_their_gear()
    {
        var host = Host();
        var ben = await Guest(host);
        Wear(host, HostFile, Hat("fire", "t.host"));
        Wear(ben, GuestFile, Hat("ice", "t.both"));
        host.SetBoss(BossMode.Standard);
        await Until(() => ben.State.Boss is not null, "Ben is in the boss lobby");
        await Begin(host, 3, ben);
        var (a, b) = (await Next<LobbyEvent.DuelStarted>(host), await Next<LobbyEvent.DuelStarted>(ben));
        Assert.All(new[] { a, b }, d => Assert.Equal((WizardLevels.Health("fire", 150) + 300, WizardLevels.Health("ice", 150) + 100), (HealthOf(d, new Seat(0, 0)), HealthOf(d, new Seat(0, 1)))));
        a.Session.Flee(); b.Session.Flee();
    }

    // ---- tournaments ----

    [Fact]
    public async Task A_tournament_sends_the_file_at_the_start_and_keeps_its_gear_whatever_changes_later()
    {
        var host = Host(2);
        var ben = await Guest(host);
        host.SetTournament(new TournamentRules { Lives = 3 });
        host.SetTournamentSize(2);
        host.PickWizards(new[] { new WizardChoice("fire"), new WizardChoice("fire"), new WizardChoice("fire") });
        ben.PickWizards(new[] { new WizardChoice("ice"), new WizardChoice("ice"), new WizardChoice("ice") });
        Wear(host, HostFile, Hat("fire", "t.host"));
        Wear(ben, GuestFile, Hat("ice", "t.both"));
        ben.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "ready");
        Assert.Null(host.StartTournament(8));
        await Until(() => host.State.Standing is not null && ben.State.Standing is not null, "the tournament begins once Ben has the file");
        for (int round = 1; round <= 2; round++)
        {
            Assert.Null(host.NextRound());
            var (a, b) = (await Next<LobbyEvent.DuelStarted>(host), await Next<LobbyEvent.DuelStarted>(ben));
            foreach (var d in new[] { a, b })
            {
                bool hostFirst = d.Plan.SideA[0].Person == "Hosty";
                Assert.Equal(WizardLevels.Health("fire", 50) + 300, HealthOf(d, new Seat(hostFirst ? 0 : 1, 0)));
                Assert.Equal(WizardLevels.Health("ice", 50) + 100, HealthOf(d, new Seat(hostFirst ? 1 : 0, 0)));
            }
            var (seenA, seenB) = (Play(a.Session, round), Play(b.Session, round + 5));
            await Task.WhenAll(seenA, seenB);
            Assert.Equal(Story(await seenA, a.Own.Team), Story(await seenB, b.Own.Team));
            host.DuelDone((DuelStep.DuelOver)(await seenA)[^1]); ben.DuelDone((DuelStep.DuelOver)(await seenB)[^1]);
            await Until(() => host.State.People.All(p => !p.InDuel), "both are back");
            Wear(host, File(("t.host", 5)));                                                        // no set any more, and another file
            Wear(ben, null);
        }
    }

    [Fact]
    public async Task The_computers_of_a_tournament_wear_gear_too_with_the_option()
    {
        var host = Host(2, new GameRules { ComputerGear = true });
        var ben = await Guest(host);
        byte[] file = SampleContent.DefaultRoguePoolBytes;
        Wear(host, file);
        host.SetTournament(new TournamentRules());
        host.SetTournamentSize(8);
        ben.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "ready");
        Assert.Null(host.StartTournament(8));
        await Until(() => host.State.Standing is not null, "it begins");
        Assert.Null(host.NextRound());
        var a = await Next<LobbyEvent.DuelStarted>(host);
        Assert.All(a.Plan.SideA.Concat(a.Plan.SideB).Where(s => s.Person is null), s => Assert.NotEmpty(s.GearIds!));
        await Until(() => host.State.Standing!.Matches.Count(m => m.Winner is not null) >= 2, "the computers' duels are fought");
        a.Session.Flee();
    }
}
