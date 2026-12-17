using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>The synced draft (user, 0.8.4.1, item 7) and the rules lock (item 14): the host opens the packs for everybody only once every person
/// is draft-ready, and from then on the rules are locked until the tournament is over. Real lobbies on real sockets, all on this computer.</summary>
public sealed class DraftSyncTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();

    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private static DraftRules ADraft(bool playersPick = false) =>
        new(2, 10, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion) }, 7) { PlayersPick = playersPick };

    private HostLobby Host(int size = 1, string name = "Hosty", string? school = "fire")
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = size, PlayerSchool = school }, out string? why, port: 0);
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

    // ---- item 7: the draft-Ready gate and the synced start ----

    [Fact]
    public async Task The_packs_open_for_everybody_only_once_every_person_is_draft_ready()
    {
        var host = Host(size: 1);
        var guest = await Guest(host, "Ben");
        await Until(() => host.State.People.Count == 2, "Ben is there");
        host.SetTournament(new TournamentRules(1) { Draft = ADraft() });
        await Until(() => guest.State.Tournament?.Draft is not null, "the guest sees the draft");

        host.SetDraftReady(true);
        Assert.Null(host.State.DraftStartUtc);                      // the host alone is not enough: the guest has not readied

        guest.SetDraftReady(true);
        await Until(() => host.State.DraftStartUtc is not null, "the host opens the packs");
        await Until(() => guest.State.DraftStartUtc is not null, "the start reaches the guest");
        // The agreed start travels in the shared state (the same value on both), not made up by each computer.
        Assert.Equal(host.State.DraftStartUtc, guest.State.DraftStartUtc);
    }

    [Fact]
    public async Task Changing_your_packs_clears_your_draft_ready()
    {
        var host = Host(size: 1);
        var guest = await Guest(host, "Ben");
        await Until(() => host.State.People.Count == 2, "Ben is there");
        host.SetTournament(new TournamentRules(1) { Draft = ADraft(playersPick: true) });
        await Until(() => guest.State.Tournament?.Draft is not null, "the guest sees the draft");

        guest.SetDraftReady(true);
        await Until(() => host.State.People.First(p => p.Id == guest.MyId).DraftReady, "the host sees Ben draft-ready");

        guest.PickWizards(new[] { new WizardChoice("ice") { Packs = new[] { new PackKind(PackTheme.Fusion) } } });
        await Until(() => !host.State.People.First(p => p.Id == guest.MyId).DraftReady, "picking packs cleared Ben's draft-ready");
        Assert.Null(host.State.DraftStartUtc);                      // and so the packs never opened
    }

    // ---- item 14 (BG): the rules lock from the moment the draft opens ----

    [Fact]
    public async Task Once_the_draft_is_open_the_host_can_change_nothing()
    {
        var host = Host(size: 2);
        var guest = await Guest(host, "Ben");
        await Until(() => host.State.People.Count == 2, "Ben is there");
        var draft = ADraft();
        host.SetTournament(new TournamentRules(1) { Draft = draft });
        host.SetDraftReady(true);
        guest.SetDraftReady(true);
        await Until(() => host.State.DraftStartUtc is not null, "the packs opened");

        Assert.True(host.State.RulesLocked);
        var before = host.State;

        host.SetGameRules(new GameRules { PvPSeconds = 45 });               // item 14: SetGameRules had no guard before
        host.SetRules(DuelFormat.PvE, 4, difficulty: Difficulty.Easy, level: 100);
        host.SetComputer(new Seat(0, 1), new ComputerPick(new Seat(0, 1), "storm"));   // a free seat: would land if not locked
        host.SetBoss(BossMode.Standard);
        host.SetTournament(new TournamentRules(3) { Draft = draft with { Packs = 6 } });

        Assert.Equal(before.Rules, host.State.Rules);
        Assert.Equal((before.Format, before.SideSize, before.Difficulty, before.Level), (host.State.Format, host.State.SideSize, host.State.Difficulty, host.State.Level));
        Assert.Null(host.State.Computers);
        Assert.Null(host.State.Boss);
        Assert.Equal(2, host.State.Tournament!.Draft!.Packs);
        Assert.Equal(draft, host.State.Tournament!.Draft);
    }

    [Fact]
    public async Task Before_the_draft_opens_the_host_can_still_set_the_rules_and_reconfigure_the_draft()
    {
        var host = Host(size: 1);
        var guest = await Guest(host, "Ben");
        await Until(() => host.State.People.Count == 2, "Ben is there");
        host.SetTournament(new TournamentRules(1) { Draft = ADraft() });
        Assert.False(host.State.RulesLocked);

        host.SetGameRules(new GameRules { PvPSeconds = 45 });
        Assert.Equal(45, host.State.Rules.PvPSeconds);
        host.SetTournament(new TournamentRules(1) { Draft = ADraft() with { Packs = 6 } });
        Assert.Equal(6, host.State.Tournament!.Draft!.Packs);
    }
}
