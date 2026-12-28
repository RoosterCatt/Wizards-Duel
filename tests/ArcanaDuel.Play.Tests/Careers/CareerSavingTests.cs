using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using Xunit;

namespace ArcanaDuel.Play.Tests.Careers;

/// <summary>A career is written down beside the game: a slow disk froze the picture for a second while somebody walked (the user's film of 2026-12-25).</summary>
public sealed class CareerSavingTests : IDisposable
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private const double Soon = 5;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-saving-" + Guid.NewGuid().ToString("N"));
    private readonly ManualResetEventSlim _disk = new(true);
    private readonly CareerStore _store;
    private int _writes;

    public CareerSavingTests() => _store = new CareerStore(_folder) { Writing = _ => { Interlocked.Increment(ref _writes); _disk.Wait(); } };

    public void Dispose()
    {
        _disk.Set();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private SoloCareer Open(int slot = 1) =>
        SoloCareer.Open(_store, "Sam", slot, Pack, Career.New(new Guid(1, 2, 3, new byte[8]), 7, "fire", Pack)).Game!;

    private static async Task<bool> Within(Task work, double seconds) => await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(seconds))) == work;

    private static Career Rich(CareerGame game, int gold) => game.Mine with { Wizard = game.Mine.Wizard with { Gold = gold } };

    [Fact]
    public async Task NobodyWaitsForTheDisk_NotForAStepNorForAFight()
    {
        using var game = Open();
        _store.Settle("Sam", 1);
        _disk.Reset();
        var played = Task.Run(() =>
        {
            game.Keep();
            game.Change(Rich(game, 77));
            Assert.Null(game.Travel("toaster-peak"));
            Assert.Null(game.Fight(CareerWalk.Spots("toaster-peak").First(s => s.Kind == SpotKind.Enemy)));
        });
        bool went = await Within(played, Soon);
        _disk.Set();
        await played;
        Assert.True(went, "the game stood still until the disk was ready");
        _store.Settle("Sam", 1);
        var kept = new CareerStore(_folder).Load("Sam", 1).Career!;
        Assert.Equal((77, "toaster-peak", 1), (kept.Wizard.Gold, kept.At, kept.Fights));
    }

    [Fact]
    public async Task WhatIsWrittenLast_IsTheNewest_AndWhatWasOvertakenIsLeftOut()
    {
        using var game = Open();
        _store.Settle("Sam", 1);
        (_writes, int before) = (0, _writes);
        Assert.True(before >= 1);
        _disk.Reset();
        var played = Task.Run(() => { for (int gold = 1; gold <= 50; gold++) game.Change(Rich(game, gold)); });
        await Within(played, Soon);
        _disk.Set();
        await played;
        // Another window of the same game asks: it gets the newest too, not what lies on the disk by chance.
        Assert.Equal(50, new CareerStore(_folder).Load("Sam", 1).Career!.Wizard.Gold);
        Assert.InRange(_writes, 1, 2);
    }

    [Fact]
    public async Task LeavingTheCareer_WaitsUntilAllIsWritten_AndThenGivesTheSlotBack()
    {
        var game = Open();
        _store.Settle("Sam", 1);
        _disk.Reset();
        var left = Task.Run(() => { game.Change(Rich(game, 31)); game.Dispose(); });
        Assert.False(await Within(left, .15), "it left before the career was written");
        _disk.Set();
        Assert.True(await Within(left, Soon));
        Assert.Contains("\"gold\": 31", File.ReadAllText(Directory.GetFiles(_folder, "career-*-1.json").Single()));
        using var free = _store.Hold("Sam", 1);
        Assert.NotNull(free);
    }

    [Fact]
    public void ACareerThatCouldNotBeWritten_IsToldOnce_AndTheNextTryCounts()
    {
        using var game = Open();
        _store.Settle("Sam", 1);
        Assert.Null(game.Trouble);
        string file = Directory.GetFiles(_folder, "career-*-1.json").Single();
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))        // another program holds it
        {
            game.Keep();
            _store.Settle("Sam", 1);
            Assert.Equal(CareerWords.NotSaved, game.Trouble);
            game.Trouble = null;
            Assert.Null(game.Trouble);
        }
        game.Keep();
        _store.Settle("Sam", 1);
        Assert.Null(game.Trouble);
    }

    [Fact]
    public async Task TwoSlots_DoNotWaitForEachOther()
    {
        using var game = Open();
        _store.Settle("Sam", 1);
        _disk.Reset();
        var kept = Task.Run(game.Keep);
        var other = Task.Run(() => new CareerStore(_folder).Load("Sam", 2));
        bool went = await Within(other, Soon);
        _disk.Set();
        await kept;
        Assert.True(went);
        Assert.True((await other).IsEmpty);
    }
}
