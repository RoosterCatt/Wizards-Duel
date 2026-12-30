using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Careers;

/// <summary>The badge somebody wears shows wherever their name plate does (user, 2026-12-29), so friends in a career world have to hear of it.</summary>
public sealed class CareerBadgeSeenTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "career-badge-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }

    private CareerStore Store(string who, string school)
    {
        var store = new CareerStore(Path.Combine(_folder, who));
        var (game, why) = SoloCareer.Open(store, who, 1, SampleContent.StarterPack, Career.New(Guid.NewGuid(), 3, school, SampleContent.StarterPack));
        Assert.True(game is not null, why);
        game!.Dispose();
        return store;
    }

    [Fact]
    public async Task Host_and_guest_see_each_others_badge()
    {
        var pack = SampleContent.StarterPack;
        var (host, why) = HostCareer.Open(Store("Hosty", "fire"), "Hosty", 1, pack, null, port: 0, dress: new CareerDress("Off the Page"), onlyHere: true);
        Assert.True(host is not null, why);
        using var world = host!;
        var joining = GuestCareer.Join(Store("Ben", "ice"), "Ben", 1, pack, null, $"127.0.0.1:{world.Port}", new CareerDress("Untangled"));
        var clock = Stopwatch.StartNew();
        while (!joining.IsCompleted) { world.Pump(); await Task.Delay(3); Assert.True(clock.Elapsed.TotalSeconds < 20, "Ben never came in"); }
        var (ben, not) = await joining;
        Assert.True(ben is not null, not);
        using var guest = ben!;
        while (guest.Friends.Count == 0 || world.Friends.Count == 0) { world.Pump(); guest.Pump(); await Task.Delay(3); Assert.True(clock.Elapsed.TotalSeconds < 20, "They do not see each other"); }
        Assert.Equal("Untangled", Assert.Single(world.Friends).Badge);
        Assert.Equal("Off the Page", Assert.Single(guest.Friends).Badge);
    }
}
