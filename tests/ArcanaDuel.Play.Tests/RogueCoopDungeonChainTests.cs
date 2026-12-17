using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [bugfix 2026-12-17, user report] A co-op DUNGEON runs three fights in a row. The host used to seat the next fight the moment ITS OWN screen ended the last one
/// (<see cref="HostLobby.RogueDone"/>), so a guest still on the "duel over" page got a <c>Start</c> while it was still in the old duel, refused it ("The host started a duel
/// that this version does not understand.") and dropped out; the host's own <c>DuelDone</c> then ran AFTER the new fight was seated and tore down its bookkeeping. The next
/// dungeon fight must wait until EVERY seated player is back from the last one. Over real loopback sockets.
/// </summary>
[Collection(Alone.Name)]
public sealed class RogueCoopDungeonChainTests : IDisposable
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

    private static async Task Until(Func<bool> done, string what, double seconds = 30)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}"); await Task.Delay(5); }
    }

    /// <summary>Every event the lobby has told so far is kept here, so a Closed or a fight start is never lost between two looks.</summary>
    private static readonly Dictionary<Lobby, List<LobbyEvent>> Seen = new();

    private static List<LobbyEvent> Events(Lobby lobby)
    {
        lock (Seen)
        {
            if (!Seen.TryGetValue(lobby, out var l)) Seen[lobby] = l = new List<LobbyEvent>();
            while (lobby.TryTake() is { } e) l.Add(e);
            return l;
        }
    }

    /// <summary>The <paramref name="n"/>-th fight start (1-based) this lobby has told.</summary>
    private static async Task<LobbyEvent.RogueFightStarting> FightStart(Lobby lobby, int n)
    {
        await Until(() => Events(lobby).OfType<LobbyEvent.RogueFightStarting>().Count() >= n
                          || Events(lobby).OfType<LobbyEvent.Closed>().Any(), $"fight {n} starts");
        var closed = Events(lobby).OfType<LobbyEvent.Closed>().FirstOrDefault();
        Assert.True(closed is null, $"The lobby closed: {closed?.Why}");
        return Events(lobby).OfType<LobbyEvent.RogueFightStarting>().ElementAt(n - 1);
    }

    private static Task<DuelStep.DuelOver> Play(LobbyEvent.RogueFightStarting fight, int seed) =>
        Task.Factory.StartNew(() => new AutoPlayer(fight.Session, AutoPlayer.Policy.Sensible, seed).Run(Long), TaskCreationOptions.LongRunning);

    /// <summary>A co-op run walked in memory (every fight counted as won, every node left at once) up to the first time a DUNGEON is a legal next node; both runs are
    /// saved under the lobby names in <paramref name="store"/>, so the host can resume right there. Gives the dungeon's id.</summary>
    private static int SaveBeforeADungeon(RunStore store)
    {
        // The run whose first legal dungeon has the LOWEST level, so its fights are easy wins (the bug is about the chain, not the fight).
        (int Level, Run A, Run B, int Id)? best = null;
        for (int seed = 1; seed < 300; seed++)
        {
            var s = RogueSession.StartCoop(1, seed, Pack, new[] { (0, "Hosty", (string?)"fire"), (1, "Ben", (string?)"ice") });
            for (int step = 0; step < 60 && s.Phase != RoguePhase.Over; step++)
            {
                if (s.Phase == RoguePhase.Fighting) { s.ApplyFightResult(true, new Dictionary<int, int>()); continue; }
                if (s.Phase == RoguePhase.AtNode) { s.LeaveNode(0); s.LeaveNode(1); if (s.NodeGateReady) s.FinishNode(); continue; }
                if (s.Phase != RoguePhase.Choosing) break;
                var nodes = s.LegalNodes();
                if (nodes.FirstOrDefault(n => n.Kind == EventKind.Dungeon) is { } dungeon)
                {
                    if (best is null || dungeon.Level < best.Value.Level) best = (dungeon.Level, s.RunOf(0), s.RunOf(1), dungeon.Id);
                    break;
                }
                s.MoveTo((nodes.FirstOrDefault(n => !Runs.LeadsToFight(s.RunOf(0), n)) ?? nodes[0]).Id);
            }
        }
        Assert.True(best is not null, "No run reaches a dungeon.");
        // Strong wizards too, so the chain goes on.
        Assert.True(store.Save("Hosty", best!.Value.A with { Level = 50, Health = 5000 }));
        Assert.True(store.Save("Ben", best.Value.B with { Level = 50, Health = 5000 }));
        return best.Value.Id;
    }

    [Fact]
    public async Task Coop_DungeonNextFight_WaitsForEveryPlayer_WhenTheHostEndsFirst()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wd-dungeon-chain-" + Guid.NewGuid().ToString("N"));
        _open.Add(new Cleanup(folder));
        var store = new RunStore(folder);
        int dungeon = SaveBeforeADungeon(store);
        var host = Host();
        var ben = await Guest(host, "Ben", "ice");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Coop, "Ben sees co-op");
        Assert.Null(host.ResumeRoguelike(store));
        await Until(() => host.RogueState is { Phase: RoguePhase.Choosing } && ben.RogueState is { Phase: RoguePhase.Choosing }, "both resume before the dungeon");

        // The dungeon's first fight, won.
        host.VotePath(dungeon); ben.VotePath(dungeon);
        var (da, db) = (await FightStart(host, 1), await FightStart(ben, 1));
        Assert.Equal(1, host.RogueState!.DungeonFightNumber);
        var (ta, tb) = (Play(da, 3), Play(db, 4));
        await Task.WhenAll(ta, tb);
        Assert.Equal(0, (await ta).Winner);                                 // a party win, so the dungeon goes on

        // The HOST leaves the "duel over" page first; Ben is still on it.
        host.RogueDone(await ta);
        await Task.Delay(500);                                              // time for a too-early Start to reach Ben
        Assert.Empty(Events(ben).OfType<LobbyEvent.Closed>());             // the bug: Ben dropped out here
        Assert.Single(Events(ben).OfType<LobbyEvent.RogueFightStarting>());   // CONTROL: nothing new is seated while Ben is still in the last fight
        Assert.Single(Events(host).OfType<LobbyEvent.RogueFightStarting>());

        // Ben leaves the page too: now the dungeon's second fight is seated for both, and both are in it.
        ben.RogueDone(await tb);
        var (na, nb) = (await FightStart(host, 2), await FightStart(ben, 2));
        Assert.Equal(2, host.RogueState!.DungeonFightNumber);
        Assert.Equal(2, ben.RogueState!.DungeonFightNumber);
        await Until(() => host.State.People.All(p => p.InDuel), "both are in the second dungeon fight");

        // The host can still play its seat: the second fight runs to its end on both computers.
        var (ua, ub) = (Play(na, 5), Play(nb, 6));
        await Task.WhenAll(ua, ub);
        Assert.Equal((await ua).Winner, (await ub).Winner);
    }

    /// <summary>A guest whose line drops in the MIDDLE of a co-op fight: the host plays on to the end of the fight (the user saw the host unable to cast after the drop).
    /// CONTROL: the host's own seat is driven by the auto player, which only ends when the fight ends; a host that waited for the lost guest would time out here.</summary>
    [Fact]
    public async Task Coop_GuestDropsMidFight_HostPlaysTheFightToTheEnd()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wd-dungeon-drop-" + Guid.NewGuid().ToString("N"));
        _open.Add(new Cleanup(folder));
        var store = new RunStore(folder);
        int dungeon = SaveBeforeADungeon(store);
        var host = Host();
        var ben = await Guest(host, "Ben", "ice");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Coop, "Ben sees co-op");
        Assert.Null(host.ResumeRoguelike(store));
        await Until(() => host.RogueState is { Phase: RoguePhase.Choosing } && ben.RogueState is { Phase: RoguePhase.Choosing }, "both resume before the dungeon");

        host.VotePath(dungeon); ben.VotePath(dungeon);
        var (da, _) = (await FightStart(host, 1), await FightStart(ben, 1));
        ben.Dispose();                                                      // Ben's line is lost before he has made a single choice
        var over = await Play(da, 7);
        Assert.True(over.Counts, $"The host's fight broke off: {over.Ending}");
        Assert.NotNull(over.Winner);
    }

    private sealed class Cleanup(string folder) : IDisposable
    {
        public void Dispose() { try { Directory.Delete(folder, recursive: true); } catch { /* best effort */ } }
    }
}
