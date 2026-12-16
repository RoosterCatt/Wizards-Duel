using System;
using System.IO;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// [F1a] The 2D window's solo pack with NO Documents pool file is the embedded website pool (<see cref="SampleContent.DefaultRoguePoolBytes"/>), not the plain built-in pack. The window is pointed at
/// its OWN temp pool path through <c>PoolFileForTest</c> (never the developer's Documents). The Gl2D twin is <c>DefaultPoolGlTests</c>.
/// </summary>
public sealed class DefaultPoolScreenTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-f1a-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    // A tiny pool file that moves death.three-day-flu to a lane of its own and has no gear pools (the embedded default has them).
    private static string MoveFixtureTo(int lane) =>
        "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1," +
        "\"spells\":{\"universal\":{},\"pools\":{\"death\":{\"" + lane + "\":[\"death.three-day-flu\"]}}}," +
        "\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}}}";

    [Fact]
    public void With_no_pool_file_the_run_pack_is_the_embedded_default_a_fixture_file_overrides_it_and_removing_it_returns_to_the_default()
    {
        Sta.Run(() =>
        {
            string folder = Path.Combine(_root, "window");
            new Settings { Speed = PlaySpeed.Instant }.Save(folder);
            var window = new MainWindow(folder, title: true) { HostPort = 0 };
            const string card = "death.three-day-flu";

            // CONTROL (the real-folder gate): a test window with its own folder and no seam reads nothing, so the run pack is still the plain built-in pack with no pools.
            Assert.Null(RunPools.Of(window.RunPack));

            string pool = Path.Combine(_root, "pool.json");
            window.PoolFileForTest = pool;
            Assert.False(File.Exists(pool));

            // NO FILE: the run pack carries the embedded default's pools (this FAILS without F1a: it would be the plain pack, RunPools.Of null).
            var defaultRun = window.RunPack;
            var defaultPools = RunPools.Of(defaultRun);
            Assert.NotNull(defaultPools);
            Assert.True(defaultPools!.HasGearPools);
            Assert.NotSame(SampleContent.StarterPack, defaultRun);
            Assert.Same(defaultRun, window.RunPack);                         // built once: the next read is the cached pack, not a re-parse of 670 KB
            Assert.Null(RunPools.Of(window.SoloPack));                      // SoloPack is the live-levels pack only; the pools ride on the RunPack
            int defaultLane = defaultRun.Spell(card).Level ?? -1;
            Assert.Equal(SampleContent.StarterPack.Spell(card).Level, defaultLane);   // the snapshots agree: same lane as the built-in levels

            // A fixture file OVERRIDES the default: its lane and its (empty) gear pools win.
            File.WriteAllText(pool, MoveFixtureTo(defaultLane == 7 ? 8 : 7));
            File.SetLastWriteTimeUtc(pool, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.NotEqual(defaultLane, window.RunPack.Spell(card).Level);
            Assert.False(RunPools.Of(window.RunPack)!.HasGearPools);
            Assert.NotSame(defaultRun, window.RunPack);

            // The file goes away: back to the default.
            File.Delete(pool);
            Assert.True(RunPools.Of(window.RunPack)!.HasGearPools);
            Assert.Equal(defaultLane, window.RunPack.Spell(card).Level);

            window.SaveAndClose();
        });
    }

    [Fact]
    public void A_broken_pool_file_with_no_good_read_falls_to_the_default_not_the_plain_pack()
    {
        Sta.Run(() =>
        {
            string folder = Path.Combine(_root, "window2");
            new Settings { Speed = PlaySpeed.Instant }.Save(folder);
            var window = new MainWindow(folder, title: true) { HostPort = 0 };
            string pool = Path.Combine(_root, "broken.json");
            window.PoolFileForTest = pool;

            File.WriteAllText(pool, "{ this is not json");
            File.SetLastWriteTimeUtc(pool, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.True(RunPools.Of(window.RunPack)!.HasGearPools);

            window.SaveAndClose();
        });
    }
}
