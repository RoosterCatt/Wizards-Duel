using ArcanaDuel.Core;
using ArcanaDuel.Play.Lanes;
using Xunit;

namespace ArcanaDuel.Play.Tests.Lanes;

/// <summary>Monster Lanes with friends (user, 2026-12-29: "this monster duels should also work in multiplayer"): one clock, and everybody goes the same steps with the same plays.</summary>
public sealed class LaneTableTests
{
    private readonly List<(int UpTo, LanePut[] New)> _told = new();
    private readonly List<LaneAway> _away = new();

    private readonly double?[] _quiet = new double?[2];

    private LaneTable New(int seed = 5, int? a = 0, int? b = 1) =>
        new(LaneKit.Pack, new LaneStart(7, seed, "ice", [new LaneSeat(a, "Ann", LaneDeck.Starter()), new LaneSeat(b, "Ben", LaneDeck.Random(LaneKit.Pack, seed, "storm"))], [], 0), Difficulty.Medium, new object(),
            (upTo, puts) => _told.Add((upTo, puts.ToArray())), away => _away.Add(away), inline: true) { Quiet = side => _quiet[side] };

    private static LaneFollow Follow(LaneTable t) => new(LaneKit.Pack, t.Start(), inline: true);
    private void Hear(params LaneFollow[] who)
    {
        foreach (var (upTo, puts) in _told) foreach (var f in who) f.Hear(upTo, puts);
        _told.Clear();
    }
    private static void Catch(LaneFollow f) { while (f.Step()) { } }

    /// <summary>Plays any card that can be played, like a person who clicks a lot.</summary>
    private int _thrown;
    private void Any(LaneTable t, Random dice, int side)
    {
        int hand = dice.Next(6), lane = dice.Next(3);
        if (hand > 3) lane = t.Match.Fights.Count > 0 ? t.Match.Fights[dice.Next(t.Match.Fights.Count)].Id : 0;
        if (t.Play(side, t.Match.Side(side).CardAt(hand)!, hand, lane, dice.Next(2) * dice.Next(9)) && hand > 3) _thrown++;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Everybody_has_the_same_board_after_any_plays_and_however_late_they_hear_of_them(int seed)
    {
        var t = New(seed);
        var (fast, slow) = (Follow(t), Follow(t));
        var dice = new Random(seed);
        for (int i = 0; t.Match.Result is null; i++)
        {
            if (dice.Next(9) == 0) Any(t, dice, dice.Next(2));
            t.Step();
            var news = _told.ToArray();
            Hear(fast);
            foreach (var (upTo, puts) in news) slow.Hear(upTo, puts);
            Catch(fast);
            Assert.Equal(t.Match.Text(), fast.Match.Text());
            if (dice.Next(40) == 0) Catch(slow);
            Assert.True(slow.Match.Now <= fast.Match.Now);
        }
        Catch(slow);
        Assert.Equal(t.Match.Text(), slow.Match.Text());
        Assert.NotNull(slow.Match.Result);
        Assert.True(_thrown > 5, $"only {_thrown} side spells");             // CONTROL
    }

    [Fact]
    public void Nobody_goes_further_than_the_clock()
    {
        var t = New();
        var f = Follow(t);
        Assert.False(f.Step());
        for (int i = 0; i < 5; i++) t.Step();
        Hear(f);
        Catch(f);
        Assert.Equal(5, f.Match.Now);
    }

    [Fact]
    public void Somebody_who_comes_later_gets_everything_so_far()
    {
        var t = New(4);
        var dice = new Random(4);
        for (int i = 0; i < 900; i++) { if (i % 30 == 0) Any(t, dice, i / 30 % 2); t.Step(); }
        Any(t, dice, 0);                    // a play after the last step that was told
        _told.Clear();
        var late = Follow(t);
        for (int i = 0; i < 100; i++) t.Step();
        Hear(late);
        Catch(late);
        Assert.Equal(1000, late.Match.Now);
        Assert.Equal(t.Match.Text(), late.Match.Text());
    }

    [Fact]
    public void Nobody_who_comes_later_hears_of_a_play_twice()
    {
        for (int seed = 1; seed < 9; seed++)
        {
            var t = New(seed);
            var dice = new Random(seed);
            for (int i = 0; i < 300; i++) t.Step();
            _told.Clear();
            int before = t.Match.Monsters.Count;
            while (t.Match.Monsters.Count == before) Any(t, dice, 0);       // it waits to be told
            var start = t.Start();
            t.Step();
            var all = start.Past.Concat(_told.SelectMany(n => n.New)).ToArray();
            Assert.Equal(all.Length, all.Distinct().Count());
            Assert.Single(all, p => p.At == 300 && p.Player == 0);
        }
    }

    [Fact]
    public void Whoever_is_not_heard_any_more_is_waited_for_before_the_line_is_given_up()
    {
        var t = New();
        (_quiet[0], _quiet[1]) = (null, 3);                                 // the host itself has no line
        for (int i = 0; i < 10; i++) t.Step();
        Assert.Empty(_away);
        _quiet[1] = LaneTable.QuietAfter + .5;
        t.Step();
        Assert.Equal((1, LaneTable.Patience, false), (_away.Single().Player, _away.Single().Seconds, _away.Single().Computer));
        Assert.Equal(_away.Single(), t.Waiting);
        int now = t.Match.Now;
        for (int i = 0; i < 30; i++) t.Step();
        Assert.Equal(now, t.Match.Now);
        Assert.Equal(12, t.Waiting!.Seconds);
        t.Lost(1);                                                          // the line is given up meanwhile: nothing begins anew
        Assert.Single(_away);
        _quiet[1] = .1;                                                     // heard again
        t.Step();
        Assert.Equal((0, false), (_away[^1].Seconds, _away[^1].Computer));
        Assert.Null(t.Waiting);
        Assert.Equal(now + 1, t.Match.Now);
        _quiet[1] = 100;                                                    // the second time nobody waits
        t.Step();
        Assert.True(_away[^1].Computer);
        Assert.True(t.Match.Now > now + 1);
        _quiet[1] = 0;
        t.Step();
        Assert.False(_away[^1].Computer);
        Assert.Equal(4, _away.Count);
    }

    [Fact]
    public void A_play_that_can_not_be_is_refused()
    {
        var t = New();
        var hand = t.Match.Side(1).Hand;
        int cheap = Array.IndexOf(hand, hand.MinBy(c => c.Cost)!);
        Assert.False(t.Play(1, "nobody", cheap, 1));                                    // another card is there by now
        Assert.False(t.Play(1, hand[cheap].Id, -5, 1));
        Assert.False(t.Play(1, hand[cheap].Id, 99, 1));
        Assert.False(t.Play(1, hand[cheap].Id, cheap, 3));
        Assert.Empty(t.Match.Monsters);
        Assert.True(t.Play(1, hand[cheap].Id, cheap, 1));                              // CONTROL
        Assert.Equal(1, Assert.Single(t.Match.Monsters).Side);
    }

    [Fact]
    public void Giving_up_ends_it_for_everybody()
    {
        var t = New();
        var f = Follow(t);
        t.Step();
        t.GiveUp(1);
        t.GiveUp(0);                        // too late
        Hear(f);
        Catch(f);
        Assert.Equal((0, 0), (t.Match.Result, f.Match.Result));
        t.Step();
        Assert.Equal(1, t.Match.Now);
    }

    [Fact]
    public void An_empty_place_is_played_by_the_computer()
    {
        var t = New(b: null);
        var f = Follow(t);
        for (int i = 0; i < 300; i++) t.Step();
        Hear(f);
        Catch(f);
        Assert.Contains(t.Match.Monsters, m => m.Side == 1);
        Assert.Equal(t.Match.Text(), f.Match.Text());
    }

    [Fact]
    public void A_board_that_differs_is_noticed()
    {
        var t = New();
        var f = Follow(t);
        var prints = new List<(int At, ulong Value)>();
        f.Printed += (at, value) => prints.Add((at, value));
        for (int i = 0; i < 120; i++) t.Step();
        Hear(f);
        Catch(f);
        Assert.Equal([50, 100], prints.Select(p => p.At));
        Assert.All(prints, p => Assert.True(t.Agrees(p.At, p.Value)));
        Assert.False(t.Agrees(50, prints[0].Value + 1));
        Assert.True(t.Agrees(777, 1));                          // nothing is known of that step
    }

    [Fact]
    public void Whoever_loses_the_line_is_waited_for_once_and_then_the_computer_plays()
    {
        var t = New();
        for (int i = 0; i < 10; i++) t.Step();
        t.Lost(1);
        Assert.Equal(new LaneAway(1, "Ben", LaneTable.Patience, false), Assert.Single(_away));
        for (int i = 0; i < LaneTable.Patience * 10 - 1; i++) t.Step();
        Assert.Equal(10, t.Match.Now);
        t.Back(1);
        Assert.Equal(new LaneAway(1, "Ben", 0, false), _away[^1]);
        for (int i = 0; i < 300; i++) t.Step();
        Assert.Equal(310, t.Match.Now);
        Assert.Empty(t.Match.Monsters);                         // CONTROL: nobody plays for a person who is there

        t.Lost(1);                                              // the second time nobody waits
        Assert.Equal(new LaneAway(1, "Ben", 0, true), _away[^1]);
        for (int i = 0; i < 300; i++) t.Step();
        Assert.Equal(610, t.Match.Now);
        Assert.Contains(t.Match.Monsters, m => m.Side == 1);
        t.Back(1);
        int came = t.Match.Side(1).Pips;
        for (int i = 0; i < 20; i++) t.Step();
        Assert.True(t.Match.Side(1).Pips >= came);
    }

    [Fact]
    public void After_the_wait_the_computer_plays_until_they_are_back()
    {
        var t = New();
        t.Lost(1);
        for (int i = 0; i < LaneTable.Patience * 10 + 200; i++) t.Step();
        Assert.Equal(new LaneAway(1, "Ben", 0, true), _away[^1]);
        Assert.InRange(t.Match.Now, 199, 201);
        Assert.Contains(t.Match.Monsters, m => m.Side == 1);
    }

    [Fact]
    public void The_clock_runs_by_itself_ten_steps_a_second()
    {
        var t = New();
        t.Run();
        Thread.Sleep(1500);
        t.Dispose();
        int now = t.Match.Now;
        Assert.InRange(now, 6, 24);
        Thread.Sleep(300);
        Assert.Equal(now, t.Match.Now);
    }

    [Fact]
    public void It_can_travel()
    {
        var start = New().Start() with { Past = [new LanePut(3, 1, 2, 0)], UpTo = 9 };
        var back = System.Text.Json.JsonSerializer.Deserialize<LaneStart>(System.Text.Json.JsonSerializer.Serialize(start))!;
        Assert.Equal((start.Match, start.Seed, start.Place, start.Seats[0].Name, start.Seats[1].Person, 9), (back.Match, back.Seed, back.Place, back.Seats[0].Name, back.Seats[1].Person, back.UpTo));
        Assert.Equal((start.Seats[0].Deck.School, string.Join(",", start.Seats[0].Deck.Monsters), string.Join(",", start.Seats[0].Deck.Guards)), (back.Seats[0].Deck.School, string.Join(",", back.Seats[0].Deck.Monsters), string.Join(",", back.Seats[0].Deck.Guards)));
        Assert.Equal(start.Past, back.Past);
    }

    /// <summary>"Both must agree" (user, 2026-12-29): the slowest pick counts, and whoever is away or a computer has no say.</summary>
    [Fact]
    public void The_slowest_pick_of_the_people_counts()
    {
        var t = New();
        t.Pick(0, PlaySpeed.Instant);
        Assert.Equal((PlaySpeed.Normal, PlaySpeed.Instant), (t.Pace.Counts, t.Pace.Picks[0]!.Value));
        t.Pick(1, PlaySpeed.Fast);
        Assert.Equal(PlaySpeed.Fast, t.Pace.Counts);
        t.Pick(1, (PlaySpeed)9);
        Assert.Equal(PlaySpeed.Fast, t.Pace.Counts);
        t.Lost(1); t.Back(1); t.Lost(1);                        // the computer plays for them now
        Assert.Equal((PlaySpeed.Instant, (PlaySpeed?)null), (t.Pace.Counts, t.Pace.Picks[1]));
        t.Back(1);
        Assert.Equal(PlaySpeed.Fast, t.Pace.Counts);

        var alone = New(b: null);
        alone.Pick(0, PlaySpeed.Fast);
        Assert.Equal(PlaySpeed.Fast, alone.Pace.Counts);
        Assert.Equal((1, 2, 4), (LaneRules.Rate(PlaySpeed.Normal), LaneRules.Rate(PlaySpeed.Fast), LaneRules.Rate(PlaySpeed.Instant)));
    }

    [Fact]
    public void In_a_team_of_two_people_one_can_leave()
    {
        var decks = LaneDeck.RandomTeams(LaneKit.Pack, 3);
        string[] names = ["Ann", "Ben", "Cid", "Dot"];
        var t = new LaneTable(LaneKit.Pack, new LaneStart(7, 3, "ice", decks.Select((d, i) => new LaneSeat(i, names[i], d)).ToArray(), [], 0), Difficulty.Medium, new object(), (_, _) => { }, away => _away.Add(away), inline: true);
        t.GiveUp(2);
        Assert.Equal(new LaneAway(2, "Cid", 0, true) { Left = true }, Assert.Single(_away));
        Assert.Null(t.Match.Result);
        Assert.Null(t.PlayerOf(2));
        t.Back(2);                                              // they left for good
        Assert.Single(_away);
        t.GiveUp(0);                                            // nobody but the computer is left on that side
        Assert.Equal(1, t.Match.Result);
    }

    [Theory, InlineData(true), InlineData(false)]
    public void A_team_that_has_given_up_and_lost_the_line_has_lost(bool lineFirst)
    {
        var decks = LaneDeck.RandomTeams(LaneKit.Pack, 3);
        var t = new LaneTable(LaneKit.Pack, new LaneStart(7, 3, "ice", decks.Select((d, i) => new LaneSeat(i % 2 == 0 ? i : null, $"P{i}", d)).ToArray(), [], 0), Difficulty.Medium, new object(), (_, _) => { }, _ => { }, inline: true);
        void Gone() { t.Lost(2); for (int i = 0; i < (LaneTable.Patience + 1) * LaneRules.StepsPerSecond; i++) t.Step(); }
        if (lineFirst) { Gone(); Assert.Null(t.Match.Result); t.GiveUp(0); }
        else { t.GiveUp(0); Assert.Null(t.Match.Result); Gone(); }
        Assert.Equal(1, t.Match.Result);
    }
}
