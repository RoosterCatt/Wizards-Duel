using System.Diagnostics;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [bugfix] An online roguelike fight used to crash when a seat wore POOL-ONLY gear — a piece present only in the host's custom pool-driven run pack, absent from the lobby's built-in
/// <see cref="Lobby.Cards"/>. <see cref="HostLobby"/>/<see cref="GuestLobby"/> built the fight's <c>NetDuel</c> on the built-in pack, so <see cref="DuelSetup.GearOf"/> → ContentPack.GearById
/// threw <see cref="KeyNotFoundException"/> for the pool-only id. The fix uses the RUN's pack (<see cref="Lobby.RunCards"/>) for a rogue/contest fight on both sides, while lobby PvP keeps the
/// built-in pack. Driven over REAL loopback sockets with a custom pool injected directly (Play never touches Documents). Each test names its control.
/// </summary>
[Collection(Alone.Name)]
public sealed class RoguePoolGearFightTests : IDisposable
{
    private static ContentPack BuiltIn => SampleContent.StarterPack;
    private const string CustomGearId = "g.coop.custom";
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    // A pool file that DEFINES a brand-new gear piece (gear.custom) absent from the built-in pack — the pool-only gear the bug tripped over. Injected as bytes; never read from disk.
    private const string Fixture = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},
         "gear":{"pools":{},"custom":[{"id":"g.coop.custom","name":"Co-op Test Hat","slot":"hat","school":"universal","schoolOnly":false,"level":1}]}}
        """;

    private static byte[] Bytes() => Encoding.UTF8.GetBytes(Fixture);

    private HostLobby Host()
    {
        var lobby = HostLobby.Open(BuiltIn, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby!;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name, string school)
    {
        var (lobby, why) = await GuestLobby.Join(BuiltIn, $"127.0.0.1:{host.Port}", name, school);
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
        await Until(() => (found = Drain(lobby).OfType<LobbyEvent.RogueFightStarting>().FirstOrDefault() ?? found) is not null, "the co-op fight is seated");
        return found!;
    }

    /// <summary>Opens a host + guest co-op run on the CUSTOM pool bytes (so the run pack carries the pool-only gear while the lobby's <see cref="Lobby.Cards"/> stays built-in).</summary>
    private async Task<(HostLobby Host, GuestLobby Ben)> StartPoolRun(int seed)
    {
        var host = Host();
        var ben = await Guest(host, "Ben", "ice");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Coop, "Ben sees co-op");
        Assert.Null(host.StartRoguelike(Bytes(), seed: seed));
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "both build a run session on the pool pack");
        return (host, ben);
    }

    /// <summary>Puts the pool-only gear onto player 0's worn set on the given sessions (kept in sync by passing the SAME run values). Reuses the public resume path (<see cref="RogueSession.RestoreRuns"/>)
    /// rather than walking a bazaar to buy+equip it — the gear's PRESENCE in the plan is what the bug needs, not how it got worn.</summary>
    private static void WearPoolGearOnPlayer0(params RogueSession[] sessions)
    {
        var src = sessions[0];
        var run0 = src.RunOf(0);
        var worn = run0 with { GearWorn = run0.GearWorn.Append(CustomGearId).ToArray() };
        var saves = src.PartyIds.ToDictionary(id => id, id => id == 0 ? worn : src.RunOf(id));
        foreach (var s in sessions) s.RestoreRuns(saves);
    }

    /// <summary>The custom pool defines a gear piece that lives ONLY in the run pack, not the built-in lobby pack — the exact asymmetry the bug tripped over. CONTROL: the built-in pack throws
    /// for the id, so a fight built on it (the old code) could not resolve the worn piece.</summary>
    [Fact]
    public async Task PoolOnlyGear_IsInTheRunPack_NotTheBuiltInPack()
    {
        var (host, _) = await StartPoolRun(2026);
        host.RogueState!.Pack.GearById(CustomGearId);                               // the run pack resolves it (no throw)
        Assert.Throws<KeyNotFoundException>(() => BuiltIn.GearById(CustomGearId));  // CONTROL: the built-in lobby pack does not
        Assert.Throws<KeyNotFoundException>(() => host.Cards.GearById(CustomGearId));
    }

    /// <summary>An online co-op fight with player 0 wearing POOL-ONLY gear SEATS on BOTH the host (which builds the duel in <c>Begin</c>) and the guest (which builds it from the host's relayed
    /// <c>Start</c>): both now build the duel on the run pack, so the pool-only id resolves and the fight's plan carries it. Before the fix neither side could build the duel (ContentPack.GearById
    /// threw on the built-in pack) and no <c>RogueFightStarting</c> ever arrived. CONTROL: the lobby PvP pack (<see cref="Lobby.Cards"/>) stays the built-in pack — the fix switched only the rogue branch.</summary>
    [Fact]
    public async Task OnlineFight_WithPoolOnlyWornGear_SeatsOnBothComputers()
    {
        var (host, ben) = await StartPoolRun(2026);
        WearPoolGearOnPlayer0(host.RogueState!, ben.RogueState!);

        int row1 = host.RogueState!.LegalNodes()[0].Id;
        Assert.Equal(EventKind.Duel, host.RogueState!.LegalNodes()[0].Kind);
        host.VotePath(row1);
        ben.VotePath(row1);

        var fa = await FightStart(host);
        var fb = await FightStart(ben);
        Assert.Contains(CustomGearId, fa.Plan.SideA[0].GearIds ?? Array.Empty<string>());   // the host's plan carries the pool-only worn gear
        Assert.Contains(CustomGearId, fb.Plan.SideA[0].GearIds ?? Array.Empty<string>());   // and so does the plan the guest received and built its duel from

        // CONTROL (scope guard): the fix did NOT make ordinary lobby duels use the run pack — Lobby.Cards is still the built-in pack with no pools, on both computers.
        Assert.Null(RunPools.Of(host.Cards));
        Assert.Null(RunPools.Of(ben.Cards));
        Assert.True(RunPools.Of(host.RunCards) is not null);                                 // while the RUN pack does carry the pool
    }

    /// <summary>The host alone can seat the pool-only-gear fight synchronously (the guest marked a leaver, so the host resolves the path on this thread): before the fix this threw
    /// <see cref="KeyNotFoundException"/> straight out of <see cref="HostLobby.VotePath"/>; after the fix it seats and the host's plan carries the gear. CONTROL: the plan's seat 0 wears the
    /// pool-only id — the very piece the built-in pack cannot resolve.</summary>
    [Fact]
    public async Task HostOnly_SeatsPoolOnlyGearFight_Synchronously()
    {
        var (host, ben) = await StartPoolRun(2026);
        WearPoolGearOnPlayer0(host.RogueState!);
        host.RogueState!.SetLeft(ben.MyId, left: true);     // the host is the only present voter, so VotePath resolves + seats on THIS thread

        int row1 = host.RogueState!.LegalNodes()[0].Id;
        host.VotePath(row1);                                // before the fix: throws KeyNotFoundException here (Begin → new NetDuel(built-in Pack, ...))

        var fa = await FightStart(host);
        Assert.Contains(CustomGearId, fa.Plan.SideA[0].GearIds ?? Array.Empty<string>());
    }
}
