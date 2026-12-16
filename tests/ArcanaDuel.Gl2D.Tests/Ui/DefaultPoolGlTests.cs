using System;
using System.IO;
using ArcanaDuel.Content;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// [F1a] The Gl2D router's solo pack with NO Documents pool file is the embedded website pool (<see cref="SampleContent.DefaultRoguePoolBytes"/>), not the plain built-in pack: the twin of the WPF
/// <c>DefaultPoolScreenTests</c>. The router is pointed at its OWN temp pool path through <c>PoolFileForTest</c> (never the developer's Documents).
/// </summary>
[Collection("GlSounds")]
public sealed class DefaultPoolGlTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-f1a-gl-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static string MoveFixtureTo(int lane) =>
        "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1," +
        "\"spells\":{\"universal\":{},\"pools\":{\"death\":{\"" + lane + "\":[\"death.three-day-flu\"]}}}," +
        "\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}}}";

    [Fact]
    public void With_no_pool_file_the_run_pack_is_the_embedded_default_a_fixture_file_overrides_it_and_removing_it_returns_to_the_default()
    {
        string folder = Path.Combine(_root, "router");
        new Settings { Speed = PlaySpeed.Instant }.Save(folder);
        var router = new AppRouter(folder, title: true);
        const string card = "death.three-day-flu";

        // CONTROL (the real-folder gate): a test router with its own folder and no seam reads nothing, so the run pack is still the plain built-in pack with no pools.
        Assert.Null(RunPools.Of(router.RunPack));

        string pool = Path.Combine(_root, "pool.json");
        router.PoolFileForTest = pool;
        Assert.False(File.Exists(pool));

        // NO FILE: the run pack carries the embedded default's pools (this FAILS without F1a: it would be the plain pack, RunPools.Of null).
        var defaultRun = router.RunPack;
        var defaultPools = RunPools.Of(defaultRun);
        Assert.NotNull(defaultPools);
        Assert.True(defaultPools!.HasGearPools);
        Assert.NotSame(SampleContent.StarterPack, defaultRun);
        Assert.Same(defaultRun, router.RunPack);                         // built once: the next read is the cached pack, not a re-parse of 670 KB
        Assert.Null(RunPools.Of(router.SoloPack));                      // SoloPack is the live-levels pack only; the pools ride on the RunPack
        int defaultLane = defaultRun.Spell(card).Level ?? -1;
        Assert.Equal(SampleContent.StarterPack.Spell(card).Level, defaultLane);   // the snapshots agree

        // A fixture file OVERRIDES the default: its lane and its (empty) gear pools win.
        File.WriteAllText(pool, MoveFixtureTo(defaultLane == 7 ? 8 : 7));
        File.SetLastWriteTimeUtc(pool, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.NotEqual(defaultLane, router.RunPack.Spell(card).Level);
        Assert.False(RunPools.Of(router.RunPack)!.HasGearPools);
        Assert.NotSame(defaultRun, router.RunPack);

        // The file goes away: back to the default.
        File.Delete(pool);
        Assert.True(RunPools.Of(router.RunPack)!.HasGearPools);
        Assert.Equal(defaultLane, router.RunPack.Spell(card).Level);

        router.SaveAndClose();
    }

    [Fact]
    public void A_broken_pool_file_with_no_good_read_falls_to_the_default_not_the_plain_pack()
    {
        string folder = Path.Combine(_root, "router2");
        new Settings { Speed = PlaySpeed.Instant }.Save(folder);
        var router = new AppRouter(folder, title: true);
        string pool = Path.Combine(_root, "broken.json");
        router.PoolFileForTest = pool;

        File.WriteAllText(pool, "{ this is not json");
        File.SetLastWriteTimeUtc(pool, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.True(RunPools.Of(router.RunPack)!.HasGearPools);

        router.SaveAndClose();
    }
}
