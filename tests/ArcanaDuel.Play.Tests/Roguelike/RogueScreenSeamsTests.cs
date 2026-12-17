using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E9 P5b] The small SHARED additions the roguelike-multiplayer screens needed (both games read them, no screen works them out): the boon words, the bazaar boon price on the shelves,
/// the boon-award decisions in the competitive view, and the lobby's run roster. Every number is worked out by hand; each test names its control.
/// </summary>
public sealed class RogueScreenSeamsTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    // ---- the boon words ----

    [Fact]
    public void Every_boon_has_a_plain_line_that_names_no_other_game()
    {
        foreach (var boon in Boons.All)
        {
            string line = Boons.Describe(boon);
            Assert.False(string.IsNullOrWhiteSpace(line), $"{boon.Id} has no line");
            Assert.DoesNotContain("Wizard101", line, StringComparison.OrdinalIgnoreCase);
        }
        // Control: an unknown boon says nothing, so a missing line can not hide behind a default.
        Assert.Equal("", Boons.Describe(new Boon("Z9", "Nothing", BoonKind.Good, BoonEffect.Gold, 1)));
        // The numbers are the list's (E9-boon-list.md): spot-check one good and one bad.
        Assert.Equal("+6% damage, all schools", Boons.Describe(Boons.ById("G1")!));
        Assert.Equal("Bazaar prices +20%", Boons.Describe(Boons.ById("B9")!));
    }

    // ---- the bazaar boon on the shelves ----

    private static Run Walker() => Runs.New(11, "fire", 1, Pack) with { Level = 8, Gold = 5000 };
    private static MapNode BazaarNode(Run run) => new(30, 6, 2, EventKind.Bazaar, run.Level, Array.Empty<int>());

    [Fact]
    public void A_bazaar_boon_scales_every_spell_price_on_the_shelves_and_null_leaves_them_alone()
    {
        var run = Walker();
        var node = BazaarNode(run);
        var plain = Bazaar.Stock(run, node, Pack);
        Assert.NotEmpty(plain.Spells);

        // null = the solo shelves, byte for byte (the same offers and prices).
        var none = Bazaar.Stock(run, node, Pack, boon: null);
        Assert.Equal(plain.Spells.Select(o => (o.Spell.Id, o.Price)), none.Spells.Select(o => (o.Spell.Id, o.Price)));

        // G11 Friendly Merchant: x0.80 of each price, half away from zero.
        var cheap = Bazaar.Stock(run, node, Pack, boon: Boons.ById("G11"));
        Assert.Equal(plain.Spells.Select(o => (o.Spell.Id, (int)Math.Round(o.Price * 0.8m, MidpointRounding.AwayFromZero))), cheap.Spells.Select(o => (o.Spell.Id, o.Price)));
        // B9 Price Gouger: x1.20.
        var dear = Bazaar.Stock(run, node, Pack, boon: Boons.ById("B9"));
        Assert.Equal(plain.Spells.Select(o => (int)Math.Round(o.Price * 1.2m, MidpointRounding.AwayFromZero)), dear.Spells.Select(o => o.Price));
        // CONTROL: a boon of another effect (G9 gold) must NOT move a price.
        var other = Bazaar.Stock(run, node, Pack, boon: Boons.ById("G9"));
        Assert.Equal(plain.Spells.Select(o => o.Price), other.Spells.Select(o => o.Price));

        // A buy still works against the scaled shelves, at the scaled price (the offer is matched by reference).
        var offer = cheap.Spells[0];
        var deal = Bazaar.Buy(run, cheap, offer, Pack);
        Assert.True(deal.Ok);
        Assert.Equal(run.Gold - offer.Price, deal.Run.Gold);
    }

    // ---- the boon-award decisions in the competitive view ----

    private static (int, string, string?)[] Roster(int n) =>
        Enumerable.Range(0, n).Select(i => (i, $"P{i}", (string?)DuelSetup.Schools[i % DuelSetup.Schools.Count])).ToArray();

    [Fact]
    public void The_view_says_who_owes_which_boon_decision_at_an_award()
    {
        var s = ContestSession.StartContest(1, 4242, Pack, Roster(3));
        foreach (int id in s.PartyIds) s.ReportProgress(id, 0, s.ScoreOf(id), s.RunOf(id));
        var pair = s.OpenRound()!;
        Assert.Empty(s.ViewFor(0).Decisions);                       // not awarding yet
        var (a, b) = pair.Duels[0];
        int odd = pair.OddOneOut!.Value;
        s.RecordDuel(a, b);                                         // a wins, b loses
        s.RecordOdd(true);                                          // the odd one out beat the computer
        Assert.Equal(ContestPhase.Awarding, s.Phase);

        // The LOSER b picks the winner a's GOOD boon from a's three, and (not being the odd one out) votes on the odd one's.
        var vb = s.ViewFor(b);
        var pick = Assert.Single(vb.Decisions, d => !d.Voting);
        Assert.Equal(a, pick.Recipient);
        Assert.Equal(BoonKind.Good, pick.Kind);
        Assert.Equal(s.OffersFor(a).Select(o => o.Id), pick.Offers.Select(o => o.Id));
        Assert.False(pick.Made);
        var vote = Assert.Single(vb.Decisions, d => d.Voting);
        Assert.Equal(odd, vote.Recipient);
        Assert.Equal(BoonKind.Good, vote.Kind);                     // the odd one out WON, so a good boon
        Assert.Equal(3, vote.Offers.Count);

        // The WINNER a picks the loser b's BAD boon; the odd one out has nothing to pick and does not vote on their own.
        Assert.Equal(BoonKind.Bad, Assert.Single(s.ViewFor(a).Decisions, d => !d.Voting).Kind);
        Assert.Empty(s.ViewFor(odd).Decisions);                     // CONTROL: the odd one out is nobody's chooser and no voter of their own boon

        // Once the pick is in, the decision reads Made; the round resolves after the vote too.
        s.PickBoon(b, a, pick.Offers[0].Id);
        Assert.True(s.ViewFor(b).Decisions.Single(d => !d.Voting && d.Recipient == a).Made);
        Assert.False(s.ViewFor(b).Decisions.Single(d => d.Voting).Made);    // CONTROL: the vote is a separate decision, still owed
        Assert.Equal(s.Round, s.ViewFor(b).Round);
    }

    // ---- the lobby's run roster ----

    [Fact]
    public void The_run_roster_is_the_seated_people_in_join_order_up_to_the_modes_cap()
    {
        LobbyPerson P(int id, int joined, Seat place) => new(id, $"P{id}", null, place, false, false) { JoinedAt = joined };
        // 10 people, SideSize 5 seats all ten; the 11th has no place.
        var people = Enumerable.Range(0, 10).Select(i => P(i, 10 - i, new Seat(i % 2, i / 2))).Append(P(10, 0, LobbyState.NoSeat)).ToArray();
        var state = new LobbyState(DuelFormat.PvPAlternating, 5, Difficulty.Medium, people);
        var comp = state.RunRoster(RoguelikeMode.Competitive);
        Assert.Equal(RunContest.MaxPlayers, comp.Count);
        Assert.Equal(new[] { 9, 8, 7, 6, 5, 4, 3, 2 }, comp.Select(p => p.Id));      // by JoinedAt (1..8), never by Id; the unseated 11th is out
        Assert.Equal(RunCoop.MaxPlayers, state.RunRoster(RoguelikeMode.Coop).Count);  // co-op takes four
        Assert.Null(state.WhyNotStartRun(RoguelikeMode.Competitive));
        // CONTROL: one person is too few for a competitive run, enough for co-op (a party of one).
        var alone = new LobbyState(DuelFormat.PvPAlternating, 1, Difficulty.Medium, new[] { P(0, 1, new Seat(0, 0)) });
        Assert.NotNull(alone.WhyNotStartRun(RoguelikeMode.Competitive));
        Assert.Null(alone.WhyNotStartRun(RoguelikeMode.Coop));
    }

    [Fact]
    public void The_roguelike_page_opens_places_for_a_full_run_and_seats_those_who_joined_with_none()
    {
        using var host = HostLobby.Open(Pack, "Host", new DuelChoices { PlayerSchool = "fire", SideSize = 1 }, out string? why, port: 0)!;
        Assert.NotNull(host);
        Assert.Equal(1, host.State.SideSize);
        // Two places only: a second guest would sit out. (CONTROL: the lobby really is small before the roguelike page.)
        Assert.Equal(2, Enumerable.Range(0, 2).Count(i => host.State.IsPlace(new Seat(i, 0))));
        host.GoTo(LobbyStep.Roguelike);
        Assert.Equal((RunContest.MaxPlayers + 1) / 2, host.State.SideSize);       // eight places
        Assert.Equal(LobbyStep.Roguelike, host.State.Step);
        // Back on the duel page the size stays as the host left it (the host may change it with SetRules): nothing is shrunk under anybody.
        host.GoTo(LobbyStep.Modes);
        Assert.Equal(4, host.State.SideSize);
    }

    [Fact]
    public void A_wizard_whose_own_run_has_ended_does_not_hold_the_others_at_the_gate()
    {
        var s = ContestSession.StartContest(1, 4242, Pack, Roster(3));
        s.ReportProgress(0, 0, s.ScoreOf(0), s.RunOf(0));
        s.ReportProgress(1, 0, s.ScoreOf(1), s.RunOf(1));
        Assert.False(s.GateReady);                                  // CONTROL: the third wizard has not arrived and is still playing, so the round waits
        s.ReportProgress(2, -1, s.ScoreOf(2), s.RunOf(2), runOver: true);   // the third wizard's run ended (their wizard fell)
        Assert.Equal(ContestPhase.Running, s.Phase);                // the others are not done, so the contest is not over
        Assert.True(s.GateReady);                                   // and the round is no longer held up
        Assert.NotNull(s.OpenRound());
    }
}
