using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Play.Tests;

/// <summary>The files of the folder SoundsDuel stand in for the sounds the game makes itself: each must be there, be as loud, and have its height at the same time.</summary>
public class DuelRecordingsTests
{
    private static readonly string Folder = Find();

    private static string Find()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (at is not null && !Directory.Exists(Path.Combine(at.FullName, "SoundsDuel"))) at = at.Parent;
        return at is null ? throw new InvalidOperationException("The folder SoundsDuel is missing.") : Path.Combine(at.FullName, "SoundsDuel");
    }

    private static readonly Lazy<Dictionary<SoundId, Clip>> Files = new(() => SoundBook.All().Where(id => id.What != Sfx.ClockBeep).AsParallel()
        .ToDictionary(id => id, id => WalkBook.From(Vorbis.Decode(File.ReadAllBytes(Path.Combine(Folder, SoundBook.FileOf(id) + ".ogg"))))));

    /// <summary>Of each twentieth of a second, without what is very deep.</summary>
    private static double[] Loud(float[] c)
    {
        const int window = Clip.Rate / 20;
        double low = 0, was = 0;
        var d = c.Select(v => { low = 0.975 * (low + v - was); was = v; return low; }).ToArray();
        return Enumerable.Range(0, Math.Max(1, d.Length / window)).Select(i => Math.Sqrt(d.Skip(i * window).Take(window).Average(x => x * x))).ToArray();
    }

    [Fact]
    public void Every_sound_has_its_file_and_no_file_is_left_over()
    {
        var names = SoundBook.All().Where(id => id.What != Sfx.ClockBeep).Select(SoundBook.FileOf).Order(StringComparer.Ordinal);
        Assert.Equal(names, Directory.GetFiles(Folder, "*.ogg").Select(f => Path.GetFileNameWithoutExtension(f)!).Order(StringComparer.Ordinal));
        Assert.Equal("Cast fire fast", SoundBook.FileOf(new SoundId(Sfx.Cast, "Fire", true)));
        Assert.Equal("Pip", SoundBook.FileOf(new SoundId(Sfx.Pip, "fire", true)));
    }

    [Fact]
    public void None_is_silent_too_loud_cut_off_or_much_longer_than_the_one_it_replaces()
    {
        Parallel.ForEach(Files.Value, one =>
        {
            var (id, clip) = one;
            Assert.InRange(clip.Seconds, 0.02, 4);
            Assert.InRange(clip.Seconds, SoundBook.Make(id).Seconds * 0.7, SoundBook.Make(id).Seconds * 1.2 + 0.03);
            float most = clip.Left.Concat(clip.Right).Max(Math.Abs);
            Assert.True(most is > 0.05f and < 0.95f, $"{id}: {most}");
            foreach (var side in new[] { clip.Left, clip.Right }) Assert.True(Math.Abs(side[0]) < 0.02 && Math.Abs(side[^1]) < 0.02, $"{id} clicks at its ends: {side[0]} {side[^1]}");
        });
    }

    [Fact]
    public void Each_is_as_loud_as_the_one_it_replaces_in_both_ears()
    {
        Parallel.ForEach(Files.Value, one =>
        {
            var (now, was) = (one.Value, SoundBook.Make(one.Key));
            foreach (var (ear, mine, old) in new[] { ("left", now.Left, was.Left), ("right", now.Right, was.Right) })
            {
                double apart = 20 * Math.Log10(Loud(mine).Max() / Loud(old).Max());
                Assert.True(Math.Abs(apart) < 3, $"{one.Key}, {ear}: {apart:0.0} dB");
            }
        });
    }

    [Fact]
    public void Each_school_sounds_different_and_the_quick_ones_are_quicker()
    {
        foreach (var what in new[] { Sfx.Cast, Sfx.Fizzle, Sfx.Impact })
            Assert.Equal(SoundBook.Schools.Count, SoundBook.Schools.Select(s => Files.Value[new(what, s)].Left.Take(20000).Sum(x => x * x)).Distinct().Count());
        foreach (var what in new[] { Sfx.Cast, Sfx.Fizzle })
            Assert.All(SoundBook.Schools, s => Assert.True(Files.Value[new(what, s, true)].Seconds < Files.Value[new(what, s)].Seconds));
    }

    /// <summary>The flare of a cast carries the sound to the landing: it may be loudest there or before, never after.</summary>
    [Fact]
    public void A_cast_is_never_loudest_after_the_spell_has_landed()
    {
        foreach (string school in SoundBook.Schools)
            foreach (bool fast in new[] { false, true })
            {
                var id = new SoundId(Sfx.Cast, school, fast);
                double height = Array.IndexOf(Loud(Files.Value[id].Left), Loud(Files.Value[id].Left).Max()) * 0.05;
                Assert.True(height <= (fast ? 0.5 : 1.3), $"{id}: {height}");
            }
    }

    [Fact]
    public void A_wisp_stays_small_and_the_one_of_mana_deeper()
    {
        double Swings(Clip c) => c.Left.Zip(c.Left.Skip(1)).Take(c.Left.Length / 2).Count(p => p.First < 0 != p.Second < 0) / (c.Seconds / 2);
        Assert.True(Swings(Files.Value[new(Sfx.ManaWispCaught)]) < Swings(Files.Value[new(Sfx.WispCaught)]));
        Assert.True(Loud(Files.Value[new(Sfx.WispCaught)].Left).Max() < Loud(Files.Value[new(Sfx.TotemRest)].Left).Max());
    }
}
