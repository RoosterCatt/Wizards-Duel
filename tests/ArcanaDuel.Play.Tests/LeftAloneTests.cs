using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.9] An ordinary online team duel against the computer, over real loopback sockets: whoever is left alone in it still chooses every turn. (Their game passed for them to the end of the duel.)</summary>
[Collection(Alone.Name)]
public sealed class LeftAloneTests : IDisposable
{
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private static async Task Until(Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < 15, $"This did not happen: {what}"); await Task.Delay(3); }
    }

    /// <summary>Everybody else goes: the guest's line is lost, or the host or the guest flees.</summary>
    [Theory]
    [InlineData("the line of the guest is lost")]
    [InlineData("the guest flees")]
    [InlineData("the host flees")]
    public async Task Who_is_left_alone_still_chooses(string how)
    {
        var host = HostLobby.Open(SampleContent.StarterPack, "Hosty", new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(host is not null, why);
        _open.Add(host!);
        var (guest, no) = await GuestLobby.Join(SampleContent.StarterPack, $"127.0.0.1:{host!.Port}", "Ben", "ice");
        Assert.True(guest is not null, no);
        _open.Add(guest!);
        Lobby[] both = { host, guest! };
        await Until(() => both.All(l => l.State.People.Count == 2), "Ben is there");
        guest!.PickPlace(new Seat(0, 1));
        await Until(() => guest.Me.Place == new Seat(0, 1), "Ben sits beside the host");
        guest.SetReady(true);
        await Until(() => host.State.People[1].Ready, "Ben is ready");
        Assert.Null(host.StartDuel(seed: 5));
        var sessions = new Dictionary<Lobby, DuelSession>();
        await Until(() =>
        {
            foreach (var l in both) while (l.TryTake() is { } e) if (e is LobbyEvent.DuelStarted d) sessions[l] = d.Session;
            return sessions.Count == 2;
        }, "the duel");
        Lobby stays = how == "the host flees" ? guest : host, goes = stays == host ? guest : host;
        var duel = sessions[stays];
        async Task MyTurn()
        {
            await Until(() =>
            {
                while (!duel.IsChoosing && duel.TryTake() is { } step) duel.Finished(step);
                if (duel.TryTake() is { } prompt) duel.Finished(prompt);
                return duel.IsChoosing;
            }, "a turn to choose");
        }
        await MyTurn();
        if (how.Contains("line")) ReturnParts.Cut(goes);
        else { sessions[goes].Flee(); goes.DuelDone(); }
        await Task.Delay(300);
        await MyTurn();
        int Moves() => duel.Record("", "").Moves.Count(m => m.Choice is not null);
        Assert.Equal(0, Moves());                                        // nobody passed for them
        Assert.True(duel.Pass().Accepted);
        await Until(() => Moves() == 1, "their own pass counts");       // CONTROL
        await MyTurn();
        await Task.Delay(300);
        Assert.Equal(1, Moves());
    }
}
