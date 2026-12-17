using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>Task 2.3 over real sockets: the HOST puts what it knows of each person into the plan, the guest gets exactly those numbers in the plan it receives
/// (it has no file of its own to read), and a lobby that has no store, or no Hard computer, sends none. Both computers then add the fight to their own file.</summary>
public sealed class HabitLobbyTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-habitlobby-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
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

    private static LobbyEvent.DuelStarted Started(Lobby lobby, ref LobbyEvent.DuelStarted? found)
    {
        while (lobby.TryTake() is { } e) if (e is LobbyEvent.DuelStarted s) found = s;
        return found!;
    }

    private async Task<(LobbyEvent.DuelStarted Host, LobbyEvent.DuelStarted Guest)> StartWith(Difficulty difficulty, HabitStore? hostHabits)
    {
        var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, PlayerSchool = "fire", Difficulty = difficulty }, out string? why, port: 0);
        Assert.True(host is not null, why);
        _open.Add(host);
        host.Habits = hostHabits;
        var (guest, whyNot) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", "Guesty", "ice");
        Assert.True(guest is not null, whyNot);
        _open.Add(guest);
        guest.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "everybody is ready");
        Assert.Null(host.StartDuel(7));
        LobbyEvent.DuelStarted? h = null, g = null;
        await Until(() => Started(host, ref h) is not null && Started(guest, ref g) is not null, "the duel starts on both computers");
        return (h!, g!);
    }

    [Fact]
    public async Task The_guest_gets_the_hosts_numbers_in_the_plan_and_the_fight_is_added_to_each_computers_own_file()
    {
        var hostStore = new HabitStore(Path.Combine(_folder, "host"));
        var guestStore = new HabitStore(Path.Combine(_folder, "guest"));
        hostStore.Merge("Hosty", new HabitCounts(10, 6, 18, 2, 1, 1, new Dictionary<string, int> { ["storm"] = 6 }));
        hostStore.Merge("Guesty", new HabitCounts(8, 5, 15, 1, 1, 0, new Dictionary<string, int> { ["myth"] = 5 }));
        guestStore.Merge("Guesty", new HabitCounts(8, 5, 40, 0, 0, 0, new Dictionary<string, int> { ["death"] = 5 }));      // the guest's own file: never used for this fight

        var (host, guest) = await StartWith(Difficulty.Hard, hostStore);
        foreach (var plan in new[] { host.Plan, guest.Plan })
        {
            var people = plan.SideA.Concat(plan.SideB).Where(s => s.Person is not null).ToDictionary(s => s.Person!, s => s.Prior);   // the guest sits on the other side
            Assert.Equal(new[] { "storm" }, people["Hosty"]!.FavouriteSchools);
            Assert.Equal(new[] { "myth" }, people["Guesty"]!.FavouriteSchools);        // the host's "myth", not the guest's own "death"
            Assert.Equal(3.0, people["Guesty"]!.AvgPipsBeforeBigHit);
            Assert.All(plan.SideA.Concat(plan.SideB).Where(s => s.Person is null), s => Assert.Null(s.Prior));        // a computer seat carries none
        }

        // Both computers play the duel out and each adds it to its own file.
        var hosting = Task.Run(() => { new AutoPlayer(host.Session, AutoPlayer.Policy.Sensible, 1).Run(TimeSpan.FromSeconds(60)); host.Session.RememberHabits(hostStore); });
        var joined = Task.Run(() => { new AutoPlayer(guest.Session, AutoPlayer.Policy.Sensible, 2).Run(TimeSpan.FromSeconds(60)); guest.Session.RememberHabits(guestStore); });
        await Task.WhenAll(hosting, joined);
        Assert.Equal(2, hostStore.Find("Guesty")!.Fights);
        Assert.Equal(2, guestStore.Find("Guesty")!.Fights);
        Assert.Equal(2, hostStore.Find("Hosty")!.Fights);                                  // the host's own file learned of the host too
        Assert.Equal(1, guestStore.Find("Hosty")!.Fights);                                 // and the guest's file learned of the host it fought, from nothing
        Assert.Equal(hostStore.Find("Guesty")!.Counts.Casts - 8, guestStore.Find("Guesty")!.Counts.Casts - 8);   // the same fight, seen the same by both
    }

    [Fact]
    public async Task No_store_or_no_Hard_computer_means_no_prior_in_the_plan()
    {
        var store = new HabitStore(Path.Combine(_folder, "host"));
        store.Merge("Hosty", new HabitCounts(10, 6, 18, 2, 1, 1, new Dictionary<string, int> { ["storm"] = 6 }));
        var (noStoreHost, noStoreGuest) = await StartWith(Difficulty.Hard, null);
        Assert.All(noStoreHost.Plan.SideA.Concat(noStoreHost.Plan.SideB).Concat(noStoreGuest.Plan.SideA).Concat(noStoreGuest.Plan.SideB), s => Assert.Null(s.Prior));
        var (mediumHost, mediumGuest) = await StartWith(Difficulty.Medium, store);        // the control: a store, but nobody Hard to use it
        Assert.All(mediumHost.Plan.SideA.Concat(mediumHost.Plan.SideB).Concat(mediumGuest.Plan.SideA).Concat(mediumGuest.Plan.SideB), s => Assert.Null(s.Prior));
    }
}
