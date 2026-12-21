using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>Saved duels (user, 2026-12-05): a replay is the plan and every choice of every person, played back as a watched duel. It must
/// go exactly as the duel went.</summary>
public sealed class ReplayTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(40);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-replays-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void The_title_of_a_fight_names_its_creatures_and_joins_more_than_two_with_commas()
    {
        var ants = Pack.Characters.Take(3).ToArray();
        SeatPlan Creature(CharacterDef c) => new(null) { Character = c.Id };
        var plan = new DuelPlan(DuelFormat.PvE, 1, new[] { new SeatPlan("fire", "Ben"), new SeatPlan("ice", "Cleo") }, ants.Select(Creature).ToArray());
        Assert.Equal($"Ben and Cleo against {ants[0].Build.Name}, {ants[1].Build.Name} and {ants[2].Build.Name}", Replay.TitleOf(plan));
        Assert.Equal("Ben against a computer wizard", Replay.TitleOf(plan with { SideA = new[] { new SeatPlan("fire", "Ben") }, SideB = new[] { new SeatPlan("storm") } }));
    }

    private static List<DuelStep> Play(DuelSession session, int seed, Func<DuelStep, bool>? flee = null)
    {
        var steps = new List<DuelStep>();
        new AutoPlayer(session, AutoPlayer.Policy.Sensible, seed).Run(Long, s =>
        {
            steps.Add(s);
            if (flee?.Invoke(s) == true) session.Flee();
        });
        return steps;
    }

    private static List<DuelStep> SeeAll(DuelSession session)
    {
        var steps = new List<DuelStep>();
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < Long)
        {
            if (session.TryTake() is not { } s) { Thread.Sleep(1); continue; }
            Assert.IsNotType<DuelStep.ChoosePrompt>(s);
            steps.Add(s);
            session.Finished(s);
            if (s is DuelStep.DuelOver) break;
        }
        return steps;
    }

    /// <summary>Every wizard's health after each step, and how it ended: two duels that went the same say the same.</summary>
    private static string Story(IEnumerable<DuelStep> steps) => string.Join("\n", steps
        .Where(s => s is not DuelStep.ChoosePrompt)
        .Select(s => s.GetType().Name + " " + string.Join(' ', s.After.Wizards.Select(w => $"{w.Seat.Team}.{w.Seat.Position}:{w.Health}"))
                     + (s is DuelStep.DuelOver o ? $" winner {o.Winner} {o.Ending}" : "")));

    [Theory]
    [InlineData(1, 1)]
    [InlineData(7, 2)]
    [InlineData(12, 4)]
    public void A_duel_against_computers_plays_back_exactly_as_it_went(int seed, int side)
    {
        using var live = DuelSession.Start(Pack, new DuelChoices { Seed = seed, SideSize = side, PlayerSchool = "fire", Format = DuelFormat.PvE });
        var played = Play(live, seed);
        Assert.IsType<DuelStep.DuelOver>(played[^1]);

        var book = new ReplayBook(_folder);
        string path = book.Save(live.Record("Me against the computers", "0.8.3"));
        var replay = Replay.Load(Pack, path, out string? why);
        Assert.True(replay is not null, why);
        Assert.Equal(("0.8.3", "Me against the computers", true), (replay.Version, replay.Title, replay.SameGame));
        Assert.Contains(replay.Moves, m => m.Choice is { Kind: ChoiceKind.Cast });

        using var again = replay.Play(Pack);
        Assert.True(again.IsWatching);
        Assert.Equal(Story(played), Story(SeeAll(again)));
    }

    [Fact]
    public void A_fled_duel_ends_where_it_was_fled()
    {
        int prompts = 0;
        using var live = DuelSession.Start(Pack, new DuelChoices { Seed = 5, SideSize = 2, PlayerSchool = "ice" });
        var played = Play(live, 5, s => s is DuelStep.ChoosePrompt && ++prompts == 3);
        var over = Assert.IsType<DuelStep.DuelOver>(played[^1]);
        Assert.Equal(DuelEnding.YouFled, over.Ending);

        var record = live.Record("Fled", "0.8.3");
        Assert.True(record.Moves[^1] is { Gone: true, Fled: true });
        using var again = record.Play(Pack);
        var seen = SeeAll(again);
        var end = Assert.IsType<DuelStep.DuelOver>(seen[^1]);
        Assert.Equal((DuelEnding.OtherSideLeft, 1), (end.Ending, end.Winner));      // seen from the side that fled: the other side won
        Assert.Equal(played.Count(s => s is DuelStep.RoundStarted), seen.Count(s => s is DuelStep.RoundStarted));
    }

    /// <summary>[task 7.8] The start decks from floor 3 on have 64 cards, more than a deck of the player may have. CONTROL: a deck bigger than any run has is still refused.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void A_fight_of_a_run_on_every_floor_is_a_replay(int floor)
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "run" + Replay.Extension);
        var run = Runs.New(7, "fire", floor, Pack);
        var plan = RunDuels.Duel(run, run.Map.Nodes.First(n => n.Kind == EventKind.Duel), Pack).Plan;
        using var live = DuelSession.Watch(Pack, plan, new Seat(0, 0));
        var replay = live.Record("A run", "0.8.4.4");
        replay.Save(path);
        Assert.True(Replay.Load(Pack, path, out string? why) is not null, why);

        var deck = plan.SideA[0].Deck!;
        var tooBig = replay with { Plan = plan with { SideA = new[] { plan.SideA[0] with { Deck = deck with { Cards = Enumerable.Repeat(deck.Cards, 20).SelectMany(c => c).ToArray() } } } } };
        tooBig.Save(path);
        Assert.Null(Replay.Load(Pack, path, out _));
    }

    [Fact]
    public void Nonsense_and_strange_files_are_no_replays()
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "x" + Replay.Extension);
        foreach (string text in new[] { "", "{", "null", "{\"version\":\"1\"}", "[1,2,3]" })
        {
            File.WriteAllText(path, text);
            Assert.Null(Replay.Load(Pack, path, out string? why));
            Assert.Equal("This file is not a replay this version can play.", why);
        }
        Assert.Null(Replay.Load(Pack, Path.Combine(_folder, "gone" + Replay.Extension), out string? gone));
        Assert.Equal("The replay is not there any more.", gone);

        // A wizard of no school, and a place to look from that is not in the duel.
        using var live = DuelSession.Start(Pack, new DuelChoices { Seed = 2 });
        var good = live.Record("Good", "0.8.3");
        foreach (var bad in new[]
                 {
                     good with { Plan = good.Plan with { SideB = new[] { new SeatPlan("plaid") } } },
                     good with { ViewFrom = new Seat(1, 3) },
                 })
        {
            bad.Save(path);
            Assert.Null(Replay.Load(Pack, path, out _));
        }
        good.Save(path);
        Assert.NotNull(Replay.Load(Pack, path, out _));
        Assert.Single(new ReplayBook(_folder).All(Pack), e => e.Replay is not null);
    }

    [Fact]
    public void The_book_lists_newest_first_names_files_from_the_title_and_deletes_only_its_own()
    {
        var book = new ReplayBook(_folder);
        using var live = DuelSession.Start(Pack, new DuelChoices { Seed = 2 });
        var first = book.Save(live.Record("Ben against Aric", "0.8.3"));
        File.SetLastWriteTimeUtc(first, DateTime.UtcNow.AddMinutes(-5));
        var second = book.Save(live.Record("Who? Me: <again>", "0.8.3"));
        Assert.DoesNotContain('?', Path.GetFileName(second));
        Assert.EndsWith(Replay.Extension, second);
        Assert.Equal(new[] { second, first }, book.All(Pack).Select(e => e.Path));

        string outside = Path.Combine(Path.GetTempPath(), "wd-not-mine-" + Guid.NewGuid().ToString("N") + Replay.Extension);
        File.WriteAllText(outside, "keep");
        try
        {
            book.Delete(outside);
            Assert.True(File.Exists(outside));
        }
        finally { File.Delete(outside); }
        book.Delete(first);
        Assert.Equal(new[] { second }, book.All(Pack).Select(e => e.Path));
    }
}
