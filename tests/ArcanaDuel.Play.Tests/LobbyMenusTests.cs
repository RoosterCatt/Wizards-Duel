using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// Update 0.8.4.1, campaign C1 "menus", the shared half: the host's Sandbox Options for the lobby (<see cref="HostLobby.SetGameRules"/>), the host's
/// computer wizards (<see cref="HostLobby.SetComputer"/>, <see cref="LobbyState.Computers"/>) in an ordinary lobby and in a boss lobby, the boss
/// helpers of the single-player fight reaching the plan, and the list of boss fights. Each test names its control.
/// </summary>
public sealed class LobbyMenusTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();

    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private HostLobby Alone(int side = 2, DuelFormat format = DuelFormat.PvPAlternating, bool easy = true)
    {
        var lobby = HostLobby.Alone(Pack, "Hosty", new DuelChoices { Format = format, SideSize = side, Difficulty = easy ? Difficulty.Easy : Difficulty.Medium, PlayerSchool = "fire", Level = 20 }, out string? why);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private HostLobby Host(int side = 2)
    {
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = side, Difficulty = Difficulty.Easy, PlayerSchool = "fire", Level = 20 }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name, string? school = "ice")
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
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

    private static Deck ReadyDeck(string school) => DeckRules.Ready(Pack, school).First();

    // ---- item 3: the host's Sandbox Options in the lobby ----

    [Fact]
    public async Task The_host_sets_the_game_rules_and_they_reach_the_guest_the_plan_and_nobody_has_to_be_ready_again()
    {
        var host = Host();
        var guest = await Guest(host, "Ben");
        await Until(() => host.State.People.Count == 2, "Ben is there");
        guest.SetReady(true);
        await Until(() => host.State.People.Single(p => !p.IsHost).Ready, "Ben is ready");

        var rules = new GameRules { PvPSeconds = 45, PvESeconds = 0, FastPvP = true, Stats = new WizardStats { Health = 120 } };
        host.SetGameRules(rules);

        await Until(() => guest.State.Rules == rules, "the guest has the rules");        // CONTROL: with SetGameRules a no-op this never comes
        Assert.Equal(rules, host.State.Rules);
        Assert.True(host.State.People.Single(p => !p.IsHost).Ready);                     // not a change of places: no new ready
        Assert.True(guest.Me.Ready);

        // The duels of the lobby play by them: 45 s to choose in PvP, Fast PvP on, the stats fitted.
        var plan = host.State.Plan(5);
        Assert.Equal((45, true), (plan.TurnSeconds, plan.FastPvP));
        Assert.NotNull(plan.Stats);
        Assert.Equal(120, plan.Stats!.Health);
    }

    [Fact]
    public void Setting_the_same_rules_again_changes_nothing_and_a_closed_lobby_ignores_it()
    {
        var host = Alone();
        var rules = new GameRules { PvPSeconds = 10 };
        host.SetGameRules(rules);
        Assert.Equal(rules, host.State.Rules);
        while (host.TryTake() is not null) { }
        host.SetGameRules(new GameRules { PvPSeconds = 10 });                     // equal: no new state, no event
        Assert.Null(host.TryTake());
        Assert.Throws<ArgumentNullException>(() => host.SetGameRules(null!));
        host.Dispose();
        host.SetGameRules(new GameRules { PvPSeconds = 60 });
        Assert.Equal(rules, host.State.Rules);
    }

    // ---- item 11: the host's computer wizards in a lobby ----

    [Fact]
    public void A_computer_the_host_set_reaches_the_plan_and_the_others_stay_as_they_were()
    {
        var deck = ReadyDeck("storm");
        var seats = new[] { new LobbyPerson(0, "P0", "fire", new Seat(0, 0), true, false), new LobbyPerson(1, "P1", "ice", new Seat(1, 0), true, false) };
        var plain = new LobbyState(DuelFormat.PvE, 3, Difficulty: Difficulty.Easy, seats);
        var set = plain with { Computers = new[] { new ComputerPick(new Seat(0, 1), "storm", deck, Difficulty: Difficulty.Medium), new ComputerPick(new Seat(1, 2), "life", Difficulty: Difficulty.Medium) } };

        var before = plain.Plan(7);
        var after = set.Plan(7);
        // The seat set by the host: its school, its deck of that school, how it plays.
        Assert.Equal(("storm", deck.Id, Difficulty.Medium), (after.SideA[1].School, after.SideA[1].Deck!.Id, after.SideA[1].Difficulty));
        Assert.Equal(("life", null, Difficulty.Medium), (after.SideB[2].School, after.SideB[2].Deck?.Id, after.SideB[2].Difficulty));
        // Every other seat is what it was without the picks (random school, the lobby's Easy flag: people on both sides, so all computers play simply).
        Assert.Equal(before.SideA[0], after.SideA[0]);
        Assert.Equal(before.SideA[2], after.SideA[2]);
        Assert.Equal(before.SideB[0], after.SideB[0]);
        Assert.Equal(before.SideB[1], after.SideB[1]);
        // CONTROL: without the picks the seat is the plain computer (no school, no deck, the lobby's Easy flag), so the picks above are what set them.
        Assert.Equal((null, null, Difficulty.Easy), (before.SideA[1].School, before.SideA[1].Deck, before.SideA[1].Difficulty));
        Assert.Equal((null, Difficulty.Easy), (before.SideB[2].School, before.SideB[2].Difficulty));
    }

    [Fact]
    public void A_pick_never_lands_on_a_seat_with_a_person_and_a_deck_of_another_school_is_not_used()
    {
        var seats = new[] { new LobbyPerson(0, "P0", "fire", new Seat(0, 0), true, false), new LobbyPerson(1, "P1", "ice", new Seat(1, 0), true, false) };
        var state = new LobbyState(DuelFormat.PvE, 2, Difficulty: Difficulty.Medium, seats)
        {
            Computers = new[]
            {
                new ComputerPick(new Seat(0, 0), "storm"),                                    // a person sits here
                new ComputerPick(new Seat(1, 1), "life", ReadyDeck("storm")),                 // the deck is of another school
            },
        };
        var plan = state.Plan(3);
        Assert.Equal(new SeatPlan("fire", "P0"), plan.SideA[0]);
        Assert.Equal("life", plan.SideB[1].School);
        Assert.Null(plan.SideB[1].Deck);
    }

    [Fact]
    public void The_host_sets_a_computer_through_the_lobby_and_only_for_a_free_place_it_can_use()
    {
        var host = Alone(side: 2);
        var deck = ReadyDeck("storm");
        var free = new Seat(1, 1);
        while (host.TryTake() is not null) { }

        host.SetComputer(free, new ComputerPick(new Seat(0, 0), "storm", deck, Difficulty: Difficulty.Medium));        // the place asked for counts, whatever the pick says
        var set = Assert.Single(host.State.Computers!);
        Assert.Equal((free, "storm", deck.Id, (Difficulty?)Difficulty.Medium), (set.Seat, set.School, set.Deck!.Id, set.Difficulty));
        Assert.IsType<LobbyEvent.Changed>(host.TryTake());

        // The places it must not take: where the host sits, outside the circle, another team.
        var before = host.State.Computers;
        host.SetComputer(new Seat(0, 0), new ComputerPick(new Seat(0, 0), "ice"));
        host.SetComputer(new Seat(1, 2), new ComputerPick(new Seat(1, 2), "ice"));
        host.SetComputer(new Seat(2, 0), new ComputerPick(new Seat(2, 0), "ice"));
        host.SetComputer(new Seat(1, -1), new ComputerPick(new Seat(1, -1), "ice"));
        Assert.Same(before, host.State.Computers);                                                     // CONTROL: without the guards these four would have been added

        // A school that is not one of the seven is left out (here nothing is left, so the place is cleared); a deck that is not of the school is
        // left out too; a second pick for the place replaces the first.
        host.SetComputer(free, new ComputerPick(free, "shadow", deck));
        Assert.Null(host.State.Computers);
        host.SetComputer(free, new ComputerPick(free, "life", deck, Difficulty: Difficulty.Easy));
        Assert.Equal(("life", null, (Difficulty?)Difficulty.Easy), (host.State.Computers![0].School, host.State.Computers[0].Deck?.Id, host.State.Computers[0].Difficulty));

        // A pick that sets nothing clears the place.
        host.SetComputer(free, new ComputerPick(free));
        Assert.Null(host.State.Computers);
    }

    [Fact]
    public async Task What_the_host_set_for_a_computer_travels_to_the_guest_and_both_start_the_same_duel()
    {
        var host = Host(side: 2);
        var guest = await Guest(host, "Ben");
        await Until(() => host.State.People.Count == 2, "Ben is there");
        var deck = ReadyDeck("storm");
        var free = host.State.People.Single(p => !p.IsHost).Place.Team == 0 ? new Seat(1, 1) : new Seat(0, 1);
        host.SetComputer(free, new ComputerPick(free, "storm", deck, Difficulty: Difficulty.Medium));
        await Until(() => guest.State.Computers is { Count: 1 }, "Ben sees the computer");               // CONTROL: without the serialized property this stays null
        var seen = guest.State.Computers![0];
        Assert.Equal((free, "storm", deck.Id, (Difficulty?)Difficulty.Medium), (seen.Seat, seen.School, seen.Deck!.Id, seen.Difficulty));

        guest.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "everybody is ready");
        Assert.Null(host.StartDuel(seed: 11));
        LobbyEvent.DuelStarted? mine = null, theirs = null;
        await Until(() => (mine = host.TryTake() as LobbyEvent.DuelStarted ?? mine) is not null && (theirs = guest.TryTake() as LobbyEvent.DuelStarted ?? theirs) is not null, "both duels start");
        (string?, string?, Difficulty) Of(DuelPlan plan) => (plan.At(free).School, plan.At(free).Deck?.Id, plan.At(free).Difficulty);
        Assert.Equal(("storm", deck.Id, Difficulty.Medium), Of(mine!.Plan));
        Assert.Equal(Of(mine.Plan), Of(theirs!.Plan));
    }

    [Fact]
    public void The_plan_derives_only_from_the_state_and_the_seed()
    {
        var seats = new[] { new LobbyPerson(0, "P0", "fire", new Seat(0, 0), true, false), new LobbyPerson(1, "P1", "ice", new Seat(1, 0), true, false) };
        LobbyState Make() => new(DuelFormat.PvE, 3, Difficulty: Difficulty.Easy, seats)
        {
            Computers = new[] { new ComputerPick(new Seat(0, 2), "myth", Difficulty: Difficulty.Medium), new ComputerPick(new Seat(1, 1), null, Difficulty: Difficulty.Easy) },
        };
        (string?, string?, Difficulty)[] Of(DuelPlan p) => p.SideA.Concat(p.SideB).Select(s => (s.School, s.Person, s.Difficulty)).ToArray();
        var a = DuelSetup.DealRandomDecks(Pack, Make().Plan(21), Array.Empty<Deck>(), _ => false);
        var b = DuelSetup.DealRandomDecks(Pack, Make().Plan(21), Array.Empty<Deck>(), _ => false);
        Assert.Equal(Of(a), Of(b));
        Assert.Equal("myth", a.SideA[2].School);
        // CONTROL: another seed gives another duel (the other computers' schools are dealt from it), so the equality above is not a constant.
        var c = DuelSetup.DealRandomDecks(Pack, Make().Plan(22), Array.Empty<Deck>(), _ => false);
        Assert.NotEqual(Of(a), Of(c));
    }

    // ---- item 11: a boss lobby's helpers, and the single-player boss fight's ----

    [Fact]
    public void In_a_boss_lobby_a_helper_the_host_set_is_that_school_and_deck_and_an_unset_one_is_as_before()
    {
        var deck = ReadyDeck("ice");
        var host = new[] { new LobbyPerson(0, "P0", "fire", new Seat(0, 0), true, false) };
        var plain = new LobbyState(DuelFormat.PvE, BossFights.Wizards, Difficulty: Difficulty.Easy, host) { Boss = BossMode.Standard };
        var set = plain with { Computers = new[] { new ComputerPick(new Seat(0, 2), "ice", deck, Difficulty: Difficulty.Easy), new ComputerPick(new Seat(1, 0), "life") } };

        var before = plain.Plan(9);
        var after = set.Plan(9);
        Assert.Equal(("ice", deck.Id, Difficulty.Medium), (after.SideA[2].School, after.SideA[2].Deck!.Id, after.SideA[2].Difficulty));      // a leftover Easy pick does not count: the helpers of a boss fight always play well
        Assert.Equal(before.SideA[1], after.SideA[1]);
        Assert.Equal(before.SideA[3], after.SideA[3]);
        Assert.Equal(before.SideB, after.SideB);                                                      // the bosses are never touched, nor is a pick on their side
        // CONTROL: unset, the helper is the standard computer (no school, not easy; the lobby's Easy flag does not count).
        Assert.Equal(new SeatPlan(null), before.SideA[2]);
        Assert.All(before.SideB, b => Assert.NotNull(b.Character));
    }

    [Fact]
    public void The_helpers_the_player_set_for_the_boss_fight_reach_the_plan()
    {
        var baseline = BossFights.PlanFor(Pack, new BossChoices { School = "fire", Seed = 3 });
        string other1 = baseline.SideA[1].School == "ice" ? "storm" : "ice";
        string other3 = baseline.SideA[3].School == "life" ? "myth" : "life";
        var deck = ReadyDeck(other3);
        var plan = BossFights.PlanFor(Pack, new BossChoices
        {
            School = "fire", Seed = 3,
            Helpers = new[] { new ComputerPick(new Seat(0, 1), other1), new ComputerPick(new Seat(0, 3), other3, deck) },
        });
        Assert.Equal((other1, other3, deck.Id), (plan.SideA[1].School, plan.SideA[3].School, plan.SideA[3].Deck!.Id));
        Assert.Equal(baseline.SideA[2], plan.SideA[2]);                                                // the helper not set stays what the seed gives
        Assert.Equal(baseline.SideB, plan.SideB);
        // CONTROL: the picks are what made the difference (without Helpers the schools above are not those).
        Assert.NotEqual((other1, other3), (baseline.SideA[1].School, baseline.SideA[3].School));
    }

    // ---- item 1: the list of boss fights ----

    [Fact]
    public void The_list_of_boss_fights_has_the_four_against_eight_fight_with_its_eight_bosses()
    {
        var fight = Assert.Single(BossFights.List);
        Assert.Equal("4v8", fight.Id);
        Assert.False(string.IsNullOrWhiteSpace(fight.Title) || string.IsNullOrWhiteSpace(fight.About));
        Assert.Equal(BossFights.Schools, fight.Bosses);
        Assert.Equal(8, fight.Bosses.Distinct().Count());
        Assert.All(fight.Bosses, school => Assert.Contains(Pack.Characters, c => c.Id == BossFights.IdOf(school, BossMode.Standard)));
        Assert.DoesNotContain("Wizard101", fight.About + fight.Title, StringComparison.OrdinalIgnoreCase);
    }
}
