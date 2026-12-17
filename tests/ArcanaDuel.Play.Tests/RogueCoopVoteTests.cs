using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [P1, 0.8.4.4] Every computer SEES every co-op path vote (the screens draw a marker beside the voted room): the host relays each accepted vote to every guest, a changed vote
/// replaces the old one everywhere, and the votes are gone once the road is taken. Over REAL loopback sockets with a party of three, so two votes never settle the road.
/// The display never decides anything: <c>RogueSession.ResolvePath</c> reads the host's own vote table, not these views.
/// </summary>
[Collection(Alone.Name)]
public sealed class RogueCoopVoteTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private HostLobby Host()
    {
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby!;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name, string school)
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 20)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}"); await Task.Delay(5); }
    }

    private static List<LobbyEvent> Drain(Lobby lobby) { var l = new List<LobbyEvent>(); while (lobby.TryTake() is { } e) l.Add(e); return l; }

    /// <summary>The votes this computer's screen would draw for the local player.</summary>
    private static IReadOnlyDictionary<int, int> Seen(Lobby lobby) => lobby.RogueState!.ViewFor(lobby.MyId).Votes;

    private static bool Is(IReadOnlyDictionary<int, int> votes, params (int Player, int Node)[] want) =>
        votes.Count == want.Length && want.All(w => votes.TryGetValue(w.Player, out int n) && n == w.Node);

    private async Task<(HostLobby Host, GuestLobby Ben, GuestLobby Cy)> Party()
    {
        var host = Host();
        var ben = await Guest(host, "Ben", "ice");
        var cy = await Guest(host, "Cy", "storm");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Coop && cy.State.Roguelike == RoguelikeMode.Coop, "both guests see co-op");
        Assert.Null(host.StartRoguelike(null, seed: 1234));
        await Until(() => host.RogueState is not null && ben.RogueState is not null && cy.RogueState is not null, "all three build a run session");
        return (host, ben, cy);
    }

    /// <summary>Review Focus 4: a vote changed (A, then B) leaves only the latest marker, on every computer. CONTROL: before any vote nobody sees a marker, and a guest's own view
    /// is not told the HOST's vote until the host relays it (that is the bug this fixes: votes lived only on the host).</summary>
    [Fact]
    public async Task Coop_EveryVote_IsSeenOnEveryComputer()
    {
        var (host, ben, cy) = await Party();
        var legal = host.RogueState!.LegalNodes();
        Assert.True(legal.Count >= 2, "the first row has at least two rooms to vote between");
        int a = legal[0].Id, b = legal[1].Id;
        foreach (var lobby in new Lobby[] { host, ben, cy }) Assert.Empty(Seen(lobby));       // control: no vote, no marker
        Drain(ben);

        host.VotePath(a);                                    // the host (player 0) votes A
        await Until(() => Is(Seen(host), (0, a)), "the host sees its own vote");
        await Until(() => Is(Seen(ben), (0, a)) && Is(Seen(cy), (0, a)), "the guests see the HOST's vote");

        ben.VotePath(b);                                     // Ben (player 1) votes B
        foreach (var lobby in new Lobby[] { host, ben, cy })
        {
            var who = lobby;
            await Until(() => Is(Seen(who), (0, a), (1, b)), $"{lobby.MyId} sees {{0:A,1:B}}");
        }
        Assert.Contains(Drain(ben), e => e is LobbyEvent.RogueChanged { View.Votes.Count: 2 });   // the screen is told on each vote

        ben.VotePath(a);                                     // Ben changes his mind: A, not B
        foreach (var lobby in new Lobby[] { host, ben, cy })
        {
            var who = lobby;
            await Until(() => Is(Seen(who), (0, a), (1, a)), $"{lobby.MyId} sees {{0:A,1:A}} (the old marker is gone)");
        }

        // The road is taken once Cy votes too: the markers are cleared on every computer and the whole party moved on to A.
        cy.VotePath(a);
        await Until(() => new Lobby[] { host, ben, cy }.All(l => l.RogueState!.Phase != RoguePhase.Choosing), "the party moves on");
        foreach (var lobby in new Lobby[] { host, ben, cy }) Assert.Empty(Seen(lobby));
    }
}
