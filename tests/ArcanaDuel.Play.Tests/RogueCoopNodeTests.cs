using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [E9 P5a, W8] The CO-OP non-fight node CONTENT + readiness gate over REAL loopback sockets: the party reaches a non-fight node, every computer shows it, a per-player choice (a bazaar buy)
/// is host-attributed and applied once on every computer, and the party moves on only once every present player has sent the "done" (Leave) signal. This is the new wire surface of W8
/// (the <see cref="RogueChoiceKind.Leave"/> gate and the bazaar choice reusing the W7 reward relay). Each test names its control.
/// </summary>
[Collection(Alone.Name)]
public sealed class RogueCoopNodeTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(60);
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

    private static async Task<LobbyEvent.RogueFightStarting> FightStart(Lobby lobby)
    {
        LobbyEvent.RogueFightStarting? found = null;
        await Until(() => (found = Drain(lobby).OfType<LobbyEvent.RogueFightStarting>().FirstOrDefault() ?? found) is not null, "the fight starts");
        return found!;
    }

    private static Task<DuelStep.DuelOver> Play(LobbyEvent.RogueFightStarting fight, int seed) =>
        Task.Factory.StartNew(() => new AutoPlayer(fight.Session, AutoPlayer.Policy.Random, seed).Run(Long), TaskCreationOptions.LongRunning);

    /// <summary>A seed whose row-1 Duel leads to a row-2 node of <paramref name="kind"/>, with the row-1 node id and the row-2 node id (computed from the shared map, which the sockets replay).</summary>
    private static (int Seed, int Fight, int Node) FindSeed(EventKind kind)
    {
        for (int seed = 1; seed < 5000; seed++)
        {
            var s = RogueSession.StartCoop(1, seed, Pack, new[] { (0, "Hosty", (string?)"fire"), (1, "Ben", (string?)"ice") });
            var map = s.RunOf(0).Map.Nodes.ToDictionary(n => n.Id);
            foreach (var n1 in s.LegalNodes().Where(n => Runs.LeadsToFight(s.RunOf(0), n)))
                foreach (int n2 in n1.Next)
                    if (map[n2].Kind == kind && !Runs.LeadsToFight(s.RunOf(0), map[n2]))
                        return (seed, n1.Id, n2);
        }
        throw new InvalidOperationException($"No seed reaches a row-2 {kind}.");
    }

    /// <summary>Starts the run, wins the row-1 fight over sockets, and leaves both parties Choosing at node <paramref name="fight"/> (its reward, if any, irrelevant here).</summary>
    private async Task<(HostLobby Host, GuestLobby Ben)> WinFirstFight(int seed, int fight)
    {
        var host = Host();
        var ben = await Guest(host, "Ben", "ice");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Coop, "Ben sees co-op");
        Assert.Null(host.StartRoguelike(null, seed: seed));
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "both build a run session");

        host.VotePath(fight); ben.VotePath(fight);
        await Until(() => host.RogueState!.FightingAt?.Id == fight && ben.RogueState!.FightingAt?.Id == fight, "both are fighting row 1");
        var (fa, fb) = (await FightStart(host), await FightStart(ben));
        var (sa, sb) = (Play(fa, 1), Play(fb, 2));
        await Task.WhenAll(sa, sb);
        host.RogueDone(await sa); ben.RogueDone(await sb);
        await Until(() => host.State.People.All(p => !p.InDuel), "back from the fight");
        Assert.Equal(0, (await sa).Winner);                                 // this seed's row-1 fight is a party win (so we can walk on)
        Assert.Equal(RoguePhase.Choosing, host.RogueState!.Phase);
        return (host, ben);
    }

    private static bool Got(Lobby lobby, int playerId, string cardId) =>
        lobby.RogueState is { } s && s.PartyIds.Contains(playerId) && s.RunOf(playerId).Collection.ContainsKey(cardId);

    [Fact]
    public async Task Coop_BazaarBuy_AttributedAndGated_OverSockets()
    {
        var (seed, fight, bazaar) = FindSeed(EventKind.Bazaar);
        var (host, ben) = await WinFirstFight(seed, fight);

        host.VotePath(bazaar); ben.VotePath(bazaar);
        await Until(() => host.RogueState!.Phase == RoguePhase.AtNode && ben.RogueState!.Phase == RoguePhase.AtNode, "both reach the bazaar");
        Assert.Equal(EventKind.Bazaar, host.RogueState!.ViewFor(0).NodeKind);
        Assert.Equal(EventKind.Bazaar, ben.RogueState!.ViewFor(0).NodeKind);

        // Player 0's own shelves are the same on both computers (identical post-fight run); give player 0 the price on BOTH so the buy is accepted identically.
        var offer = host.RogueState!.ViewFor(0).Shop!.Spells[0];
        host.RogueState!.GiveGoldForTest(0, offer.Price);
        ben.RogueState!.GiveGoldForTest(0, offer.Price);

        host.BuySpell(offer.Spell.Id);                                      // the host is player 0
        await Until(() => Got(host, 0, offer.Spell.Id) && Got(ben, 0, offer.Spell.Id), "player 0's buy is on every computer");
        // CONTROL: the buy is attributed to player 0 only — it never lands on the guest (player 1) on either computer.
        Assert.False(Got(host, 1, offer.Spell.Id));
        Assert.False(Got(ben, 1, offer.Spell.Id));

        // The readiness gate: the party moves on only when BOTH present players have left.
        host.LeaveNode();
        await Until(() => host.RogueState!.ViewFor(0).Done.Contains(0) && ben.RogueState!.ViewFor(0).Done.Contains(0), "the host's leave reached both");
        Assert.Equal(RoguePhase.AtNode, host.RogueState!.Phase);           // CONTROL: one leave is not enough — the party is still at the node
        Assert.Equal(RoguePhase.AtNode, ben.RogueState!.Phase);
        ben.LeaveNode();
        await Until(() => host.RogueState!.Phase == RoguePhase.Choosing && ben.RogueState!.Phase == RoguePhase.Choosing, "both move on once everyone is done");
        Assert.Contains(bazaar, host.RogueState!.RunOf(0).Done);           // the bazaar node is finished for the party
    }
}
