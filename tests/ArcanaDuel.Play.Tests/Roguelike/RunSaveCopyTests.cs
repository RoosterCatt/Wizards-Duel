using System.Text.Json;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [U40, E2e] The setting "Keep a copy of the run save at every reward pick": OFF by default, saved with the settings (<see cref="Settings.KeepRunSaveCopyAtEveryRewardPick"/>), and the store's
/// <see cref="RunStore.SaveCopy"/>: a timestamped COPY of the run written beside the live save (never over it), bounded to the newest <see cref="RunStore.MaxCopies"/> (20). The store takes its
/// clock from the test, so no test depends on wall-clock timing; all files live in a temp folder. Whether the SCREENS write a copy at each pick (and only when the setting is on) is the screen
/// tests' (<c>RunSaveCopyScreenTests</c> in App.Tests and Gl2D.Tests).
/// </summary>
public class RunSaveCopyTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-runcopy-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private string CopiesDir => Path.Combine(_folder, RunStore.CopiesFolder);
    private string[] Copies(string? key = null) =>
        Directory.Exists(CopiesDir) ? Directory.GetFiles(CopiesDir, $"rogue-{key ?? "tester"}.*.json").Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToArray() : Array.Empty<string>();

    /// <summary>A clock that moves one millisecond a call, from a fixed start: every copy gets its own stamp.</summary>
    private static Func<DateTime> Ticking(DateTime start)
    {
        var at = start;
        return () => { var now = at; at = at.AddMilliseconds(1); return now; };
    }

    private static readonly DateTime T0 = new(2026, 12, 13, 8, 0, 0, DateTimeKind.Utc);

    /// <summary>The run after pick number <paramref name="pick"/>: the pick is told by the collection (one more Kind Word each time), so a copy says which pick it was taken at.</summary>
    private static Run AfterPick(int pick)
    {
        var run = Runs.New(21, "storm", 1, ArcanaDuel.Content.SampleContent.StarterPack);
        return run with { Collection = new Dictionary<string, int> { ["life.kind-word"] = pick } };
    }

    private static int PickOf(string file) => JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("collection").GetProperty("life.kind-word").GetInt32();

    // ---- the setting ----

    [Fact]
    public void TheSetting_IsOffByDefault_IsSavedAndReadBack_AndAnOldFileWithoutItReadsAsOff()
    {
        Assert.False(new Settings().KeepRunSaveCopyAtEveryRewardPick);                                       // OFF by default
        Assert.False(Settings.Load(_folder).KeepRunSaveCopyAtEveryRewardPick);                               // no file: defaults

        Assert.True((new Settings { KeepRunSaveCopyAtEveryRewardPick = true }).Save(_folder));
        Assert.True(Settings.Load(_folder).KeepRunSaveCopyAtEveryRewardPick);                                // read back as written
        Assert.True((Settings.Load(_folder) with { KeepRunSaveCopyAtEveryRewardPick = false }).Save(_folder));
        Assert.False(Settings.Load(_folder).KeepRunSaveCopyAtEveryRewardPick);                               // CONTROL: the value is read back, not always true

        // Written with its own key, beside the others, and nothing else moves.
        var all = new Settings { Speed = PlaySpeed.Fast, Volume = 0.3, AddWonCardsToDeck = false, KeepRunSaveCopyAtEveryRewardPick = true };
        Assert.Contains("\"keepRunSaveCopyAtEveryRewardPick\": true", all.ToJson());
        Assert.True(all.Save(_folder));
        var back = Settings.Load(_folder);
        Assert.Equal((PlaySpeed.Fast, 0.3, false, true), (back.Speed, back.Volume, back.AddWonCardsToDeck, back.KeepRunSaveCopyAtEveryRewardPick));

        // A settings file written before the setting existed: it reads as OFF and keeps the other values.
        File.WriteAllText(Path.Combine(_folder, Settings.FileName), "{ \"speed\": \"Fast\", \"addWonCardsToDeck\": false }");
        var old = Settings.Load(_folder);
        Assert.False(old.KeepRunSaveCopyAtEveryRewardPick);
        Assert.Equal((PlaySpeed.Fast, false), (old.Speed, old.AddWonCardsToDeck));
    }

    // ---- the copy ----

    [Fact]
    public void ACopy_IsWrittenBesideTheLiveSave_HoldsTheRunItWasGiven_AndNeverTouchesTheLiveSave()
    {
        var store = new RunStore(_folder, Ticking(T0));
        Assert.True(store.Save("Tester", AfterPick(1)));
        string live = Path.Combine(_folder, "rogue-tester.json");
        string liveBefore = File.ReadAllText(live);
        var liveStamp = File.GetLastWriteTimeUtc(live);

        Assert.True(store.SaveCopy("Tester", AfterPick(2)));
        Assert.Equal(new[] { "rogue-tester.20261213-080000-000-001.json" }, Copies());                   // timestamped (UTC, ms), counted, in the copies folder
        Assert.Equal(2, PickOf(Path.Combine(CopiesDir, Copies()[0])));                                      // the copy holds the run it was given (pick 2) ...
        Assert.Equal(liveBefore, File.ReadAllText(live));                                                   // ... while the live save is byte-identical: still pick 1
        Assert.Equal(liveStamp, File.GetLastWriteTimeUtc(live));
        Assert.True(store.TryLoad("Tester", out var loaded, out _));
        Assert.Equal(1, loaded!.Collection["life.kind-word"]);                                              // the live save loads as before, copies are no part of it
        Assert.Single(Directory.GetFiles(_folder, "rogue-*.json"));                                         // only ONE rogue-*.json beside the players: the copy is in its own folder

        // CONTROL: the live save is always current when the caller saves it (as the screens do after a step): Save moves it, SaveCopy does not.
        Assert.True(store.Save("Tester", AfterPick(5)));
        Assert.Equal(5, PickOf(live));
        Assert.Equal(2, PickOf(Path.Combine(CopiesDir, Copies()[0])));                                      // and the old copy is as it was written
    }

    [Fact]
    public void ACopyOfAPlayerWithNoLiveSave_IsWrittenAndCreatesNoLiveSave()
    {
        var store = new RunStore(_folder, Ticking(T0));
        Assert.True(store.SaveCopy("Tester", AfterPick(1)));
        Assert.Single(Copies());
        Assert.False(store.Exists("Tester"));                                                               // a copy never makes a live save
    }

    [Fact]
    public void ThePruning_KeepsTheNewestTwenty_TheOldestGoFirst_TheNewestStays()
    {
        var store = new RunStore(_folder, Ticking(T0));
        for (int pick = 1; pick <= RunStore.MaxCopies; pick++) Assert.True(store.SaveCopy("Tester", AfterPick(pick)));
        Assert.Equal(20, Copies().Length);                                                                  // 20 picks: all 20 kept
        Assert.Equal(Enumerable.Range(1, 20), Copies().Select(f => PickOf(Path.Combine(CopiesDir, f))));

        Assert.True(store.SaveCopy("Tester", AfterPick(21)));                                               // the 21st pick prunes
        var picks = Copies().Select(f => PickOf(Path.Combine(CopiesDir, f))).ToArray();
        Assert.Equal(20, picks.Length);                                                                     // at most 20 remain
        Assert.DoesNotContain(1, picks);                                                                    // the OLDEST is gone
        Assert.Equal(Enumerable.Range(2, 20), picks);                                                       // picks 2..21 remain, in order
        Assert.Equal(21, picks[^1]);                                                                        // the newest is kept

        for (int pick = 22; pick <= 45; pick++) Assert.True(store.SaveCopy("Tester", AfterPick(pick)));
        Assert.Equal(Enumerable.Range(26, 20), Copies().Select(f => PickOf(Path.Combine(CopiesDir, f))));  // a long run stays bounded at the newest 20
        Assert.Equal(20, Copies().Length);
    }

    [Fact]
    public void TwoCopiesInTheSameMillisecond_GetTheirOwnNames_AndKeepTheirOrder_EvenWhenPruned()
    {
        // A frozen clock: every copy has the very same stamp. The counter keeps the names apart (no overwrite) and in the order written.
        var store = new RunStore(_folder, () => T0);
        for (int pick = 1; pick <= 23; pick++) Assert.True(store.SaveCopy("Tester", AfterPick(pick)));
        var names = Copies();
        Assert.Equal(20, names.Length);                                                                     // 23 copies at ONE instant: 20 survive, none overwrote another
        Assert.Equal(20, names.Distinct().Count());
        Assert.Equal(Enumerable.Range(4, 20), names.Select(f => PickOf(Path.Combine(CopiesDir, f))));      // the three oldest went, in write order
        Assert.EndsWith("-004.json", names[0]);
        Assert.EndsWith("-023.json", names[^1]);
    }

    [Fact]
    public void ACopyOfOnePlayer_NeverTouchesAnotherPlayersCopies_NorStrayFiles()
    {
        var store = new RunStore(_folder, Ticking(T0));
        Assert.True(store.SaveCopy("Bob", AfterPick(1)));
        Directory.CreateDirectory(CopiesDir);
        File.WriteAllText(Path.Combine(CopiesDir, "rogue-tester.notes.json"), "{}");                         // a stray file of nearly the same shape
        File.WriteAllText(Path.Combine(CopiesDir, "readme.txt"), "keep");
        for (int pick = 1; pick <= 30; pick++) Assert.True(store.SaveCopy("Tester", AfterPick(pick)));

        Assert.Equal(20, Directory.GetFiles(CopiesDir, "rogue-tester.2*.json").Length);                     // Tester's copies are pruned ...
        Assert.Single(Copies("bob"));                                                                       // ... Bob's one copy is untouched
        Assert.True(File.Exists(Path.Combine(CopiesDir, "rogue-tester.notes.json")));                      // and so are the stray files
        Assert.True(File.Exists(Path.Combine(CopiesDir, "readme.txt")));
    }

    [Fact]
    public void ACopyThatCannotBeWritten_ReturnsFalse_AndDoesNotThrow_NorTouchTheLiveSave()
    {
        var store = new RunStore(_folder, Ticking(T0));
        Assert.True(store.Save("Tester", AfterPick(1)));
        string liveBefore = File.ReadAllText(Path.Combine(_folder, "rogue-tester.json"));
        File.WriteAllText(CopiesDir, "a file where the folder should be");                                  // the copies folder cannot be made
        Assert.False(store.SaveCopy("Tester", AfterPick(2)));
        Assert.Equal(liveBefore, File.ReadAllText(Path.Combine(_folder, "rogue-tester.json")));
    }
}
