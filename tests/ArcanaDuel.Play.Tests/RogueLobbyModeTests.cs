using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// 0.8.4.3 E9 (net layer, lobby mode): Roguelike is now a lobby page like Duel/Tournament/Bosses, and the host picks competitive or co-op there (it travels to guests
/// in <see cref="LobbyState.Roguelike"/>). Real lobbies on real loopback sockets, as <see cref="ModesLobbyTests"/>. Every test names its control: a reading that would
/// fail if the rule broke. The existing modes must be UNCHANGED — a regression test proves their sub-mode stays null and their page/id are as before.
/// </summary>
[Collection(Alone.Name)]
public sealed class RogueLobbyModeTests : IDisposable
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

    private async Task<GuestLobby> Guest(HostLobby host, string name)
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, "ice");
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

    /// <summary>The host moves to the roguelike page; the guest follows, sees the "roguelike" mode id, and the sub-mode defaults to Competitive. The host picks Co-op and
    /// it travels; a guest cannot change it (it has no setter). CONTROL: before the move the sub-mode is null (on the mode-selection page), so a guest that never heard the
    /// host would fail every later assertion; and a guest's own ready-pick does not change the sub-mode.</summary>
    [Fact]
    public async Task Roguelike_Page_And_SubMode_FollowHost()
    {
        var host = Host();
        var ben = await Guest(host, "Ben");
        Assert.Null(host.State.Roguelike);                                   // control: no sub-mode on the selection page
        Assert.Equal(LobbyStep.Modes, ben.State.Step);

        host.GoTo(LobbyStep.Roguelike);
        await Until(() => ben.State.Step == LobbyStep.Roguelike, "Ben follows to Roguelike");
        Assert.Equal("roguelike", ben.State.ModeId);
        Assert.Equal(RoguelikeMode.Competitive, host.State.Roguelike);        // defaults to Competitive on entry
        await Until(() => ben.State.Roguelike == RoguelikeMode.Competitive, "Ben sees the default sub-mode");

        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Coop, "Ben sees Co-op");
        Assert.Equal(RoguelikeMode.Coop, host.State.Roguelike);

        // control: a guest's own pick does not move the sub-mode
        ben.SetReady(true);
        await Task.Delay(100);
        Assert.Equal(RoguelikeMode.Coop, host.State.Roguelike);
        Assert.Equal(RoguelikeMode.Coop, ben.State.Roguelike);
    }

    /// <summary>The sub-mode is page-scoped: it is cleared when the host leaves the roguelike page and defaults back to Competitive on re-entry. CONTROL: on the duel page
    /// the sub-mode is null (so it is really page-scoped), and SetRoguelike is ignored off the roguelike page (the Duel page's sub-mode stays null after a SetRoguelike call).</summary>
    [Fact]
    public async Task SubMode_IsPageScoped()
    {
        var host = Host();
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        Assert.Equal(RoguelikeMode.Coop, host.State.Roguelike);

        host.GoTo(LobbyStep.Duel);
        Assert.Null(host.State.Roguelike);                                   // control: cleared off the page

        host.SetRoguelike(RoguelikeMode.Competitive);                        // ignored off the roguelike page
        Assert.Null(host.State.Roguelike);

        host.GoTo(LobbyStep.Roguelike);
        Assert.Equal(RoguelikeMode.Competitive, host.State.Roguelike);       // re-entry defaults to Competitive

        host.SetRoguelike(RoguelikeMode.Coop);                               // a joiner mid-roguelike sees the page and the current sub-mode in its Welcome
        var cy = await Guest(host, "Cy");
        Assert.Equal((LobbyStep.Roguelike, "roguelike"), (cy.State.Step, cy.State.ModeId));
        Assert.Equal(RoguelikeMode.Coop, cy.State.Roguelike);
    }

    /// <summary>REGRESSION: the existing lobby modes are unchanged — Duel, Tournament and Bosses carry their old page id, set up tournament/boss state as before, and
    /// their roguelike sub-mode is always null. CONTROL: only the roguelike page ever has a non-null sub-mode, so a leak into another page would fail here.</summary>
    [Fact]
    public void ExistingModes_Unchanged_NoSubMode()
    {
        var host = Host();
        host.GoTo(LobbyStep.Duel);
        Assert.Equal((LobbyStep.Duel, "duel", (RoguelikeMode?)null, (TournamentRules?)null, (BossMode?)null),
            (host.State.Step, host.State.ModeId, host.State.Roguelike, host.State.Tournament, host.State.Boss));

        host.GoTo(LobbyStep.Tournament);
        Assert.Equal("tournament", host.State.ModeId);
        Assert.Equal(new TournamentRules(), host.State.Tournament);          // the old Tournament button's effect, unchanged
        Assert.Null(host.State.Roguelike);

        host.GoTo(LobbyStep.Bosses);
        host.SetBoss(BossMode.Challenge);
        Assert.Equal((BossMode?)BossMode.Challenge, host.State.Boss);
        Assert.Null(host.State.Roguelike);

        host.GoTo(LobbyStep.Modes);                                          // back to selection: everything clears, as before
        Assert.Equal((null, (string?)null, (RoguelikeMode?)null), (host.State.Boss is null ? null : "boss", host.State.ModeId, host.State.Roguelike));
    }
}
