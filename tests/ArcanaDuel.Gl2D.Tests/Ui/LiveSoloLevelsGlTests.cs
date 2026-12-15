using System;
using System.IO;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// [E7c/U43] The Gl2D router's live-solo-levels getter: the twin of the WPF <c>LiveSoloLevelsScreenTests</c>. The SoloPack (and the RunPack on top of it) are re-read from the roguelike
/// pool file once per write-time change; a missing or broken file gives the built-in levels; a website "push" (a new write time) is picked up with no restart. Points the router at its OWN
/// temp pool file through the internal test seam, never the developer's Documents.
/// </summary>
[Collection("GlSounds")]
public sealed class LiveSoloLevelsGlTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-e7c-gl-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static string MoveFixtureTo(int lane) =>
        "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1," +
        "\"spells\":{\"universal\":{},\"pools\":{\"death\":{\"" + lane + "\":[\"death.three-day-flu\"]}}}," +
        "\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}}}";

    [Fact]
    public void SoloPack_reads_the_live_pool_file_by_stamp_missing_and_broken_give_built_in_and_a_push_is_picked_up()
    {
        string folder = Path.Combine(_root, "router");
        new Settings { Speed = PlaySpeed.Instant }.Save(folder);
        var router = new AppRouter(folder, title: true);

        string pool = Path.Combine(_root, "pool.json");
        router.PoolFileForTest = pool;

        var builtIn = SampleContent.StarterPack;
        const string card = "death.three-day-flu";

        // (4) NO FILE: both getters give the built-in levels.
        Assert.False(File.Exists(pool));
        Assert.Equal(33, router.SoloPack.Spell(card).Level);
        Assert.Equal(33, router.RunPack.Spell(card).Level);

        // (4) BROKEN FILE: the last good read (none) is kept -> still the built-in levels.
        File.WriteAllText(pool, "{ this is not json");
        File.SetLastWriteTimeUtc(pool, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(33, router.SoloPack.Spell(card).Level);

        // A GOOD push: the SOLO pack re-levels to the live lane (box AND PvP level); the RunPack layers gear/pools on top; the BUILT-IN (online) pack is unchanged.
        File.WriteAllText(pool, MoveFixtureTo(7));
        File.SetLastWriteTimeUtc(pool, new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(7, router.SoloPack.Spell(card).Level);
        Assert.Equal(7, router.SoloPack.Spell(card).PvPLevel);
        Assert.Equal(7, router.RunPack.Spell(card).Level);
        Assert.Equal(33, builtIn.Spell(card).Level);        // (3) the online path keeps the built-in level with a moved fixture present

        // (6) A NEW push (a changed write time) is picked up with no restart.
        File.WriteAllText(pool, MoveFixtureTo(12));
        File.SetLastWriteTimeUtc(pool, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(12, router.SoloPack.Spell(card).Level);

        // CONTROL: without a changed write time the getter does NOT re-parse — overwrite the bytes (lane 3) but keep the SAME stamp, and the cached lane 12 stays.
        File.WriteAllText(pool, MoveFixtureTo(3));
        File.SetLastWriteTimeUtc(pool, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(12, router.SoloPack.Spell(card).Level);

        router.SaveAndClose();
    }
}
