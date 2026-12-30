using System.Net;
using System.Net.Sockets;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>A guest clicks faster than the host's answers come back: an answer to an older click never undoes a newer one.</summary>
public sealed class LateAnswerTests
{
    private static async Task Until(Func<bool> done, string what)
    {
        for (int i = 0; i < 500; i++) { if (done()) return; await Task.Delay(10); }
        Assert.Fail(what);
    }

    [Fact]
    public async Task The_answer_to_an_older_click_does_not_undo_the_newer_ones()
    {
        // The host here is played by hand, so each answer comes exactly when the test says so.
        LobbyState lobby;
        using (var real = HostLobby.Open(SampleContent.StarterPack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 1, PlayerSchool = "fire" }, out _, 0, onlyHere: true)!) lobby = real.State;
        lobby = lobby with { People = [lobby.People[0], new LobbyPerson(1, "Ben", "ice", new Seat(1, 0), false, false)] };
        var door = new TcpListener(IPAddress.Loopback, 0);
        door.Start();
        var joining = GuestLobby.Join(SampleContent.StarterPack, $"127.0.0.1:{((IPEndPoint)door.LocalEndpoint).Port}", "Ben", null);
        using var client = await door.AcceptTcpClientAsync();
        var reader = new StreamReader(client.GetStream());
        await reader.ReadLineAsync();
        await client.GetStream().WriteAsync(new NetMessage.Welcome(1, lobby).ToLine());
        using var guest = (await joining).Lobby!;

        var gear = new RunUpgrades(true, false, 0);
        var both = gear with { Cards = true };
        guest.SetUpgrades(gear);
        guest.SetUpgrades(both);
        guest.SetReady(true);
        var heard = new List<NetMessage.Pick>();
        while (heard.Count < 3) if (NetMessage.Parse(Encoding.UTF8.GetBytes((await reader.ReadLineAsync())!)) is NetMessage.Pick p) heard.Add(p);
        async Task Answer(NetMessage.Pick to, string limitName)
        {
            var me = lobby.People[1] with { Ready = to.Ready, Take = to.Take, Heard = to.Number };
            await client.GetStream().WriteAsync(new NetMessage.LobbyIs(lobby with { People = [lobby.People[0] with { Name = limitName }, me] }).ToLine());
            await Until(() => guest.State.People[0].Name == limitName, "the answer is here");
        }

        await Answer(heard[0], "First");
        Assert.Equal((both, true), (guest.Me.Take, guest.Me.Ready));
        await Answer(heard[1], "Second");
        Assert.Equal((both, true), (guest.Me.Take, guest.Me.Ready));
        // CONTROL: once the last click is answered, what the host says counts.
        await Answer(heard[2] with { Take = null, Ready = false }, "Third");
        Assert.Equal((null, false), (guest.Me.Take, guest.Me.Ready));
        door.Stop();
    }
}
