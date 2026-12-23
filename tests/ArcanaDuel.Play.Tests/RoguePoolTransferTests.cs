using System.Diagnostics;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [F1, v0844] The HOST's roguelike pool file drives an online run. The host reads its own pool bytes (injected here directly via <see cref="HostLobby.StartRoguelike"/> — Play never
/// touches Documents), the gate is the HASH of those bytes, and every computer rebuilds the SAME run pack from them over real loopback sockets. A guest that cannot read the host's
/// pools aborts the run for everyone rather than diverging. Each test names its control.
/// </summary>
[Collection(Alone.Name)]
public sealed class RoguePoolTransferTests : IDisposable
{
    private static ContentPack BuiltIn => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    // A pool fixture that MOVES a real card off its shipped lane (death.three-day-flu, shipped 33 -> 7) AND carries a gear pool row (so RunPools.Of(pack).HasGearPools is true —
    // the built-in pack has neither). Built in-test as a STRING; the bytes are injected directly, never read from disk.
    private const string FixtureA = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{"death":{"7":["death.three-day-flu"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},
         "gear":{"pools":{"fire":{"5":["custom.gear.flametest"]}}}}
        """;

    // A DIFFERENT fixture: the same card moved to a DIFFERENT lane (3), so a pack built from it diverges from one built from FixtureA.
    private const string FixtureB = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{"death":{"3":["death.three-day-flu"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},
         "gear":{"pools":{}}}
        """;

    private static byte[] Bytes(string fixture) => Encoding.UTF8.GetBytes(fixture);

    /// <summary>The pool-observable fingerprint of a pack: its moved card lanes, as one string, so two computers compare directly. Throws if the pack carries no pools (a control catch).</summary>
    private static string LanesOf(ContentPack p) =>
        string.Join(",", RunPools.Of(p)!.CardLanes().OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key}={k.Value}"));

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

    private static async Task Until(Func<bool> done, string what, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}");
            await Task.Delay(5);
        }
    }

    /// <summary>True once this lobby has surfaced a <see cref="LobbyEvent.RogueAborted"/> (drains its event queue).</summary>
    private static async Task<bool> SawAbort(Lobby l, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            while (l.TryTake() is { } e) if (e is LobbyEvent.RogueAborted) return true;
            await Task.Delay(5);
        }
        return false;
    }

    /// <summary>Drains this lobby's events for the whole window and collects every <see cref="LobbyEvent.RogueAborted"/> text seen (to prove a single, specific abort dialog, not a double).</summary>
    private static async Task<List<string>> AbortTexts(Lobby l, double seconds = 2)
    {
        var seen = new List<string>();
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            while (l.TryTake() is { } e) if (e is LobbyEvent.RogueAborted a) seen.Add(a.Why);
            await Task.Delay(5);
        }
        return seen;
    }

    private async Task<(HostLobby Host, GuestLobby Ben)> Roguelike(RoguelikeMode mode)
    {
        var host = Host();
        var ben = await Guest(host, "Ben", "ice");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(mode);
        await Until(() => ben.State.Roguelike == mode, "Ben sees the sub-mode");
        return (host, ben);
    }

    // ============================================================ 1: transfer agrees (co-op) ============================================================

    /// <summary>The host starts a co-op run with the fixture bytes; after the handshake, the host's and the guest's run packs are equal on a pool-observable (same moved lanes, gear pools
    /// present) and DIFFER from the built-in pack. CONTROL: the guest reflects the HOST's fixture, not the built-in pack — were the transfer removed the guest would begin on the built-in
    /// pack (no pools) and the HasGearPools/lanes asserts would fail.</summary>
    [Fact]
    public async Task Coop_Transfer_AgreesAcrossComputers()
    {
        var (host, ben) = await Roguelike(RoguelikeMode.Coop);
        Assert.Null(host.StartRoguelike(Bytes(FixtureA), seed: 777));
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "both build a run session");

        var hp = host.RogueState!.Pack;
        var gp = ben.RogueState!.Pack;
        Assert.True(RunPools.Of(hp)!.HasGearPools);                      // the host's run pack carries the fixture's gear pool
        Assert.True(RunPools.Of(gp)!.HasGearPools);                      // and so does the GUEST's — it came from the host's bytes
        Assert.Equal(LanesOf(hp), LanesOf(gp));                          // the SAME moved lanes on both
        Assert.Equal("death.three-day-flu=7", LanesOf(gp));              // exactly the fixture's move

        // CONTROL: the built-in pack has no pools at all, so the guest did NOT quietly fall back to it.
        Assert.Null(RunPools.Of(BuiltIn));
        Assert.NotEqual(7, BuiltIn.Spell("death.three-day-flu").Level); // the built-in lane is the shipped 33, not the fixture's 7
    }

    /// <summary>[0.8.4.4] The game's own pool file with the gear of levels 5 to 180 (2.6 MB, 70 chunks) reaches the other computer whole: the same pieces with the same numbers on both.</summary>
    [Fact]
    public async Task Coop_Transfer_CarriesTheWholeDefaultPool()
    {
        var bytes = SampleContent.DefaultRoguePoolBytes;
        var (host, ben) = await Roguelike(RoguelikeMode.Coop);
        Assert.Null(host.StartRoguelike(bytes, seed: 777));
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "both build a run session");
        static string[] Said(ContentPack p) => p.Gear.Select(g => $"{g.Id} {g.Tier} {g.Level} " + string.Join(", ", GearText.Stats(g).Select(s => $"{s.Label} {s.Text}").Concat(g.ItemCards.Select(c => c.ToString())))).ToArray();
        Assert.Equal(876 + 1289 + 4775 + 56, ben.RogueState!.Pack.Gear.Count);
        Assert.Equal(Said(host.RogueState!.Pack), Said(ben.RogueState.Pack));
        Assert.All(RoguePoolChunks.Make(1, bytes), c => Assert.True(c.ToLine().Length < Peer.MaxLine));
    }

    // ============================================================ 2: divergence WITHOUT the transfer (the control that proves it is required) ============================================================

    /// <summary>Building each side from its OWN file yields DIFFERENT packs, which is why the host's bytes must travel. CONTROL: FixtureA and FixtureB move the same card to different lanes,
    /// so a guest reading its own file (B) would disagree with the host (A) — the hashes and lanes differ.</summary>
    [Fact]
    public void Divergence_WithoutTransfer_EachOwnFileDiffers()
    {
        var a = RunPools.FromBytes(Bytes(FixtureA));
        var b = RunPools.FromBytes(Bytes(FixtureB));
        Assert.NotNull(a);
        Assert.NotNull(b);

        Assert.Equal("death.three-day-flu=7", LanesOf(a!.Value.RunPack));
        Assert.Equal("death.three-day-flu=3", LanesOf(b!.Value.RunPack));   // CONTROL: the guest's own file would place the card at a DIFFERENT lane
        Assert.NotEqual(a.Value.Hash, b.Value.Hash);                        // so the gate (the byte hash) differs — a guest's own file cannot masquerade as the host's
    }

    // ============================================================ 3: determinism, no file either side ============================================================

    /// <summary>With no pool bytes, both computers build on the built-in pack and reconstruct the identical run — exactly today's behaviour. CONTROL: the run pack IS the built-in pack
    /// (reference-equal, no pools), unlike the transfer test where it differs.</summary>
    [Fact]
    public async Task NoFile_BothBuildOnBuiltIn_IdenticalRun()
    {
        var (host, ben) = await Roguelike(RoguelikeMode.Coop);
        Assert.Null(host.StartRoguelike(null, seed: 1234));
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "both build a run session");

        Assert.Equal(host.RogueState!.PartyIds, ben.RogueState!.PartyIds);
        Assert.Equal(host.RogueState!.RunOf(0).School, ben.RogueState!.RunOf(0).School);
        Assert.Equal(host.RogueState!.RunOf(1).Seed, ben.RogueState!.RunOf(1).Seed);

        // CONTROL: no file -> the built-in pack itself, carrying no pools, on both sides.
        Assert.Same(BuiltIn, host.RogueState!.Pack);
        Assert.Same(BuiltIn, ben.RogueState!.Pack);
        Assert.Null(RunPools.Of(host.RogueState!.Pack));
    }

    // ============================================================ 4: a guest that cannot read -> abort ============================================================

    /// <summary>A guest that cannot verify the host's pools makes the host abort the run; neither side begins and the guest surfaces the plain message. CONTROL: with the corruption removed
    /// the same inputs begin for both.</summary>
    [Fact]
    public async Task GuestCannotRead_AbortsForEveryone_ThenControlBegins()
    {
        var (host, ben) = await Roguelike(RoguelikeMode.Coop);

        // Mangle the bytes the guest RECEIVES (not the hash the host stamps), so the guest's rebuild fails and it replies failure.
        host.ManglePoolBytesForTest = b => { var c = (byte[])b.Clone(); c[^1] ^= 0x20; return c; };
        Assert.Null(host.StartRoguelike(Bytes(FixtureA), seed: 55));

        Assert.True(await SawAbort(host), "the host surfaces the abort");
        // The guest that could not read the pools surfaces EXACTLY ONE abort dialog — its own precise "could not be read" message — not a second, vaguer one relayed from the host.
        var benAborts = await AbortTexts(ben);
        Assert.Single(benAborts);
        Assert.Contains("could not be read", benAborts[0]);
        Assert.Null(host.RogueState);                                   // no run session anywhere
        Assert.Null(ben.RogueState);
        Assert.Null(host.ContestState);
        Assert.Null(ben.ContestState);

        // CONTROL: remove the corruption and the SAME fixture + seat begins for both — so the abort was caused by the failed verify, not by the setup.
        host.ManglePoolBytesForTest = null;
        Assert.Null(host.StartRoguelike(Bytes(FixtureA), seed: 55));
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "the matching-hash case begins for both");
        Assert.True(RunPools.Of(ben.RogueState!.Pack)!.HasGearPools);
    }

    // ============================================================ 5: lobby PvP pack unchanged ============================================================

    /// <summary>Even with a pool loaded into a RUN, the lobby's PvP/draft pack (<see cref="Lobby.Cards"/>) stays the built-in pack: only the roguelike run uses the pool. CONTROL: during the
    /// run <see cref="Lobby.RunCards"/> carries the pool but <see cref="Lobby.Cards"/> does not — the run pack never leaks into ordinary duels.</summary>
    [Fact]
    public async Task LobbyPvPPack_StaysBuiltIn_EvenWithAPoolRun()
    {
        var (host, ben) = await Roguelike(RoguelikeMode.Coop);

        // Before any run: Cards and RunCards are both the built-in pack.
        Assert.Null(RunPools.Of(host.Cards));
        Assert.Same(host.Cards, host.RunCards);

        Assert.Null(host.StartRoguelike(Bytes(FixtureA), seed: 90));
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "both build a run session");

        // During the run: the RUN pack carries the pool, but the LOBBY/PvP pack is still the built-in (no pools).
        Assert.True(RunPools.Of(host.RunCards)!.HasGearPools);
        Assert.Null(RunPools.Of(host.Cards));                           // CONTROL: the pool did NOT leak into Lobby.Cards
        Assert.Null(RunPools.Of(ben.Cards));
    }

    // ============================================================ 6: competitive mirror ============================================================

    /// <summary>The same barrier + pack transfer apply in COMPETITIVE mode (the mode branch only). CONTROL: the guest's contest pack reflects the host's fixture, not the built-in pack.</summary>
    [Fact]
    public async Task Competitive_Transfer_AgreesAcrossComputers()
    {
        var (host, ben) = await Roguelike(RoguelikeMode.Competitive);
        Assert.Null(host.StartRoguelike(Bytes(FixtureA), seed: 321));
        await Until(() => host.ContestState is not null && ben.ContestState is not null, "both build a contest session");

        var hp = host.ContestState!.Pack;
        var gp = ben.ContestState!.Pack;
        Assert.True(RunPools.Of(hp)!.HasGearPools);
        Assert.True(RunPools.Of(gp)!.HasGearPools);                     // CONTROL: the guest reflects the host's fixture, not built-in
        Assert.Equal(LanesOf(hp), LanesOf(gp));
        Assert.Null(RunPools.Of(BuiltIn));
    }

    // ============================================================ 7: GameStamp data-not-code ============================================================

    /// <summary>Loading a pool is DATA, not code: the GameStamp is identical with and without a pool loaded. CONTROL: a pool WAS loaded (the run pack differs from the built-in), yet the
    /// stamp did not move — F5 owns the win/linux byte-compare.</summary>
    [Fact]
    public void GameStamp_IsIdentical_WithAndWithoutAPoolLoaded()
    {
        string before = GameStamp.Value;
        var made = RunPools.FromBytes(Bytes(FixtureA));
        Assert.NotNull(made);
        string after = GameStamp.Value;

        Assert.Equal(before, after);

        // CONTROL: the load really did produce a pool-carrying pack distinct from the built-in, so the equality above is not vacuous.
        Assert.True(RunPools.Of(made!.Value.RunPack)!.HasGearPools);
        Assert.Null(RunPools.Of(BuiltIn));
    }
}
