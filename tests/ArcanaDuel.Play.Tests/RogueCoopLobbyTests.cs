using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [E9 P5a, W6] A co-op roguelike run over REAL loopback sockets: the host starts the run, the shared seed and roster travel, the party votes the next node, the host
/// resolves it (host tie-break), and the chosen node travels back — so the host and the guest reconstruct the SAME run from only the travelled choices. The live seating
/// of a shared FIGHT over the duel path is the documented remaining work; this proves the start + path-choice transport that drives it. Each test names its control.
/// </summary>
[Collection(Alone.Name)]
public sealed class RogueCoopLobbyTests : IDisposable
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

    /// <summary>The party has reached a node: either moved onto it (a non-fight step) or is fighting it (a fight node, whose node is finished only when the fight ends — the live fight seating is the documented seam).</summary>
    private static bool Reached(RogueSession s, int nodeId) => s.RunOf(0).At == nodeId || s.FightingAt?.Id == nodeId;

    private static async Task Until(Func<bool> done, string what, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}");
            await Task.Delay(5);
        }
    }

    /// <summary>The host starts a co-op run; the guest builds its own run session from the shared seed + roster; both vote the next node and both move the party to the SAME
    /// node with the same run state. CONTROL: before the start neither has a run session, and the guest's run is built only from the host's RogueStart (never on its own).</summary>
    [Fact]
    public async Task Coop_Start_And_Path_AgreeAcrossComputers()
    {
        var host = Host();
        var ben = await Guest(host, "Ben", "ice");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Coop, "Ben sees co-op");

        Assert.Null(host.RogueState);                                    // control: no run before the start
        Assert.Null(ben.RogueState);

        Assert.Null(host.StartRoguelike(null, seed: 1234));                    // null = started
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "both build a run session");

        // Both parties are the same two players, each with their own run from the shared seed.
        Assert.Equal(host.RogueState!.PartyIds, ben.RogueState!.PartyIds);
        Assert.Equal(2, host.RogueState!.PartyIds.Count);
        Assert.Equal(host.RogueState!.RunOf(0).Seed, ben.RogueState!.RunOf(0).Seed);
        Assert.Equal(host.RogueState!.RunOf(0).School, ben.RogueState!.RunOf(0).School);
        Assert.Equal(host.RogueState!.RunOf(1).School, ben.RogueState!.RunOf(1).School);

        // Both vote the SAME first-row node (unanimous), the host resolves it and the node travels back.
        int target = host.RogueState!.LegalNodes()[0].Id;
        host.VotePath(target);
        ben.VotePath(target);
        await Until(() => Reached(host.RogueState!, target), "HOST reaches the voted node");
        await Until(() => Reached(ben.RogueState!, target), "GUEST reaches the voted node");

        // The whole party reached the SAME node on BOTH computers, in the same phase.
        Assert.Equal(host.RogueState!.Phase, ben.RogueState!.Phase);
        Assert.Equal(host.RogueState!.RunOf(1).At, ben.RogueState!.RunOf(1).At);
        Assert.Equal(host.RogueState!.FightingAt?.Id, ben.RogueState!.FightingAt?.Id);
    }

    /// <summary>A tied path vote resolves to the HOST's node on both computers. CONTROL: the two players vote different nodes (a 1-1 tie); the host (its own vote) breaks it,
    /// so the resolved node is the host's, not the guest's.</summary>
    [Fact]
    public async Task Coop_PathTie_ResolvesToHostNode_AcrossComputers()
    {
        var host = Host();
        var ben = await Guest(host, "Ben", "ice");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Coop, "Ben sees co-op");
        Assert.Null(host.StartRoguelike(null, seed: 20260215));
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "both build a run session");

        var legal = host.RogueState!.LegalNodes();
        Assert.True(legal.Count >= 2, "the first row has at least two nodes to tie");
        int hostNode = legal[0].Id, benNode = legal[1].Id;

        host.VotePath(hostNode);
        ben.VotePath(benNode);                                           // a 1-1 tie; the host breaks it with its own vote
        await Until(() => Reached(host.RogueState!, hostNode) && Reached(ben.RogueState!, hostNode), "the tie resolves to the host's node on both");
        Assert.False(Reached(host.RogueState!, benNode));                // control: not the guest's node
        Assert.False(Reached(ben.RogueState!, benNode));
    }
}
