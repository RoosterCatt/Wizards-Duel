using ArcanaDuel.Play.Lanes;
using Xunit;

namespace ArcanaDuel.Play.Tests.Lanes;

public sealed class LaneMatchTests
{
    private static LaneMatch New(int seed = 1, LaneDeck? a = null, LaneDeck? b = null) => new(LaneKit.Pack, a ?? LaneDeck.Starter(), b ?? LaneDeck.Starter("ice"), seed, inline: true);
    private static void Steps(LaneMatch m, int steps) { for (int i = 0; i < steps && m.Result is null; i++) Assert.True(m.Step()); }
    private static int Cheapest(LaneMatch m, int side) => Array.IndexOf(m.Side(side).Hand, m.Side(side).Hand.MinBy(c => c.Cost)!);
    /// <summary>Plays the cheapest card as soon as there are pips for it.</summary>
    private static LaneMonster Put(LaneMatch m, int side, int lane)
    {
        int hand = Cheapest(m, side);
        while (m.WhyNot(side, hand, lane) is not null) Assert.True(m.Step());
        Assert.True(m.Play(side, hand, lane));
        return m.Monsters.Last(x => x.Side == side);
    }
    private static LaneDuelResult Known(LaneFight f) => f.Work!.Result;
    private static void Until(LaneMatch m, Func<bool> what, int atMost = 2500)
    {
        for (int i = 0; i < atMost && !what(); i++) Assert.True(m.Step(), "the match ended first");
        Assert.True(what(), "it never happened");
    }

    /// <summary>User, 2026-12-30: "in normal speed they move a little bit faster, not much though" and "Monsters should run even faster in overtime".</summary>
    [Fact]
    public void Monsters_walk_a_little_faster_than_they_did_and_twice_as_fast_in_overtime()
    {
        var m = New();
        Assert.Equal((46, 92), (LaneRules.Walk, LaneRules.OvertimeWalk));
        Assert.Equal(46, Step(m));
        while (m.Now < LaneRules.MatchSteps - 40) Assert.True(m.Step());
        Assert.False(m.IsOvertime);
        Assert.Equal(46, Step(m));                                          // the last minute walks as before
        while (!m.IsOvertime) Assert.True(m.Step());
        Assert.Equal(92, Step(m));

        static int Step(LaneMatch m)
        {
            var who = Put(m, 0, 0);
            while (who.State != LaneState.Walking) Assert.True(m.Step());
            int at = who.Way;
            Assert.True(m.Step());
            return who.Way - at;
        }
    }

    /// <summary>"if you don't use all of your pips for your minions, you get extra starting out" (user, 2026-12-29).</summary>
    [Fact]
    public void Late_in_overtime_guards_get_tired_and_then_the_wizard_so_it_always_ends()
    {
        var m = new LaneMatch(LaneKit.Pack, LaneDeck.Starter(), LaneDeck.Starter("ice"), 1, inline: true);
        while (m.Now < LaneRules.TiredFrom - 1) m.Step();
        Assert.All(m.Side(0).Guards, g => Assert.Equal(g.MaxHealth, g.Health));                                  // CONTROL
        m.Step();
        Assert.Contains(m.News, n => n.Kind == LaneNewsKind.Tired);
        Assert.All(m.Side(0).Guards, g => Assert.Equal(g.MaxHealth - g.MaxHealth / 10, g.Health));
        Assert.Equal(m.Side(0).Wizard.MaxHealth, m.Side(0).Wizard.Health);                                      // safe while a guard stands
        // No spell gives it back.
        var tired = m.Side(0).Guards[0];
        Assert.Equal(tired.Health, tired.Most);
        tired.Health -= 5;
        Assert.NotEqual("Nobody there is hurt.", Heal(m));
        tired.Health += 5;
        Assert.Equal("Nobody there is hurt.", Heal(m));
        static string? Heal(LaneMatch m)
        {
            m.Side(0).Spells[0] = LaneSpells.Of("life.pocket-nurse");
            m.Side(0).Pips = LaneRules.MostPips;
            return m.WhyNot(0, LaneRules.Hand, 0);
        }
        bool open = false;
        while (m.Result is null && m.Now < 20000) { m.Step(); open |= m.News.Any(n => n.Kind == LaneNewsKind.WizardOpen); }
        Assert.True(open);
        Assert.NotNull(m.Result);
        Assert.InRange(m.Now, LaneRules.TiredFrom + 18 * LaneRules.TiredEvery, LaneRules.TiredFrom + 24 * LaneRules.TiredEvery);
    }

    [Fact]
    public void Guard_points_that_are_not_spent_are_pips_at_the_start_when_it_is_switched_on()
    {
        string three = LaneKit.Pack.Minions.First(m => LaneCards.GuardCost(m) == 7).Id;
        LaneDeck some = LaneDeck.Starter() with { Guards = [three] }, none = LaneDeck.Starter() with { Guards = [] };
        var on = new LaneMatch(LaneKit.Pack, some, none, 1, inline: true, saved: true);
        Assert.Equal((8000, 10000), (on.Side(0).Pips, on.Side(1).Pips));                                        // 5 + 3, and never more than ten
        var off = new LaneMatch(LaneKit.Pack, some, none, 1, inline: true);
        Assert.Equal((5000, 5000), (off.Side(0).Pips, off.Side(1).Pips));                                       // CONTROL
    }

    [Fact]
    public void It_begins_with_five_pips_four_cards_and_one_of_them_cheap()
    {
        for (int seed = 0; seed < 40; seed++)
            for (int side = 0; side < 2; side++)
            {
                var s = New(seed).Side(side);
                Assert.Equal(5000, s.Pips);
                Assert.Equal(4, s.Hand.Length);
                Assert.Contains(s.Hand, c => c.Cost <= 3);
                Assert.Equal(8, s.Hand.Concat(s.Pile).Distinct().Count());
            }
    }

    [Fact]
    public void Pips_come_every_28_steps_never_more_than_ten_and_twice_as_fast_at_the_end()
    {
        var m = New();
        Steps(m, 28);
        Assert.Equal(6008, m.Side(0).Pips);
        Steps(m, 400);
        Assert.Equal(10000, m.Side(0).Pips);
        Steps(m, LaneRules.MatchSteps - LaneRules.FastSteps - m.Now);
        Assert.True(m.IsFast);
        m.Play(0, Cheapest(m, 0), 0);
        int before = m.Side(0).Pips;
        Steps(m, 1);
        Assert.Equal(before + 72, m.Side(0).Pips);
    }

    [Fact]
    public void A_card_costs_its_pips_goes_under_the_pile_and_the_next_one_comes()
    {
        var m = New();
        int hand = Cheapest(m, 0);
        var (card, next) = (m.Side(0).Hand[hand], m.Side(0).Next);
        Assert.True(m.Play(0, hand, 1));
        Assert.Equal(5000 - 1000 * card.Cost, m.Side(0).Pips);
        Assert.Same(next, m.Side(0).Hand[hand]);
        Assert.Same(card, m.Side(0).Pile.Last());
        var one = Assert.Single(m.Monsters);
        Assert.Equal((0, 1, card, LaneState.Coming, card.Health), (one.Side, one.Lane, one.Card, one.State, one.Health));
    }

    [Fact]
    public void A_play_that_is_not_allowed_changes_nothing()
    {
        var m = New();
        m.Side(0).Pips = 900;
        string before = m.Text();
        int dear = Array.IndexOf(m.Side(0).Hand, m.Side(0).Hand.MaxBy(c => c.Cost)!);
        foreach (var (hand, lane) in new[] { (-1, 0), (4, 0), (0, 3), (0, -1), (dear, 0) }) Assert.False(m.Play(0, hand, lane));
        Assert.Equal($"You need {m.Side(0).Hand[dear].Cost} pips.", m.WhyNot(0, dear, 0));
        Assert.Equal(before, m.Text());
    }

    [Fact]
    public void Five_in_a_lane_and_six_on_the_board_are_the_most()
    {
        var m = New();
        for (int i = 0; i < 5; i++) Put(m, 0, 0).At = 400;      // they stay at home, so none is gone before the sixth comes
        Assert.All(m.Monsters.Where(x => x.Side == 0), x => Assert.Equal(0, x.Lane));
        int cheap = Cheapest(m, 0);
        while (m.Side(0).Pips < 9000) { Steps(m, 1); foreach (var x in m.Monsters) x.At = Math.Min(x.At, 400 + 100 * x.Id); }
        Assert.Contains("lane", m.WhyNot(0, cheap, 0));
        Assert.True(m.Play(0, cheap, 1));
        while (m.Side(0).Pips < 9000) { Steps(m, 1); foreach (var x in m.Monsters) x.At = Math.Min(x.At, 400 + 100 * x.Id); }
        Assert.Contains("6", m.WhyNot(0, Cheapest(m, 0), 2));
    }

    [Fact]
    public void A_monster_walks_the_whole_lane_in_about_22_seconds_and_attacks_the_wizard()
    {
        var m = New();
        var one = Put(m, 0, 2);
        Until(m, () => m.FightAt(1) is not null);
        Assert.InRange(m.Now, 205, 230);
        Assert.Equal(LaneState.Fighting, one.State);
        Assert.Equal(4, m.FightAt(1)!.Places.Count(p => p.Side == 1));       // the wizard and three guards
        Assert.Null(m.FightAt(0));
    }

    [Fact]
    public void Two_enemies_in_a_lane_meet_in_the_middle_and_one_walks_on_with_the_health_it_has_left()
    {
        var m = New(3);
        var (a, b) = (Put(m, 0, 1), Put(m, 1, 1));
        Until(m, () => m.Fights.Count == 1);
        Assert.Equal((LaneState.Fighting, LaneState.Fighting, 1, (int?)null), (a.State, b.State, m.Fights[0].Lane, m.Fights[0].Wizard));
        Assert.InRange(m.Fights[0].At, 4600, 5400);
        Until(m, () => m.Fights.Count == 0);
        var left = Assert.Single(m.Monsters);
        Assert.Equal(LaneState.Walking, left.State);
        Assert.InRange(left.Health, 1, left.MaxHealth);
        int at = left.Way;
        Steps(m, 5);
        Assert.Equal(at + 5 * LaneRules.Walk, left.Way);
    }

    [Fact]
    public void Monsters_in_other_lanes_never_meet()
    {
        var m = New();
        Put(m, 0, 0);
        Put(m, 1, 1);
        Until(m, () => m.FightAt(0) is not null && m.FightAt(1) is not null);
        Assert.All(m.Fights, f => Assert.NotNull(f.Wizard));
    }

    [Fact]
    public void A_friend_that_comes_to_a_duel_joins_it_with_the_next_round()
    {
        for (int seed = 0; seed < 30; seed++)
        {
            var m = New(seed);
            Put(m, 0, 1);
            Put(m, 1, 1);
            var friend = Put(m, 0, 1);
            for (int i = 0; i < 600 && friend.State is not LaneState.Fighting; i++) Steps(m, 1);
            if (friend.State != LaneState.Fighting || friend.Fight!.Wizard is not null) continue;
            Assert.Equal(2, friend.Fight.Taken(0));
            var place = friend.Fight.Places.Single(p => p.Id == friend.Id);
            Assert.Equal((1, true), (place.Place, place.Inside));
            Assert.Contains(friend.Id, friend.Fight.Now!.Health.Keys);
            return;
        }
        Assert.Fail("no friend ever joined");
    }

    [Fact]
    public void Whoever_finds_the_duel_full_walks_past_it_slowly_and_a_beaten_ones_place_stays_locked()
    {
        var m = New(3);
        Put(m, 0, 1);
        Put(m, 1, 1);
        Until(m, () => m.Fights.Count == 1);
        var f = m.Fights[0];
        // Three more places are taken by monsters that are already beaten: nobody gets them (user).
        for (int i = 1; i < 4; i++) f.Fighters.Add(LaneKit.Monster(900 + i, 0, i, LaneKit.Cheap, 99));
        var late = Put(m, 0, 1);
        late.At = f.At - LaneRules.Ring - 100;
        Until(m, () => late.State == LaneState.Passing, 60);
        Assert.Equal(4, f.Taken(0));
        int at = late.At;
        Steps(m, 1);
        Assert.Equal(at + LaneRules.Walk / 2, late.At);
        Until(m, () => late.State == LaneState.Walking, 80);
        Assert.True(late.At > f.At || !m.Fights.Contains(f));
    }

    [Fact]
    public void Two_duels_in_a_lane_have_room_beside_each_other()
    {
        var m = New(3);
        Put(m, 0, 1);
        Put(m, 1, 1);
        Until(m, () => m.Fights.Count == 1);
        var f = m.Fights[0];
        // Full on both sides with monsters that are down, so whoever comes next walks past.
        for (int i = 1; i < 4; i++) for (int side = 0; side < 2; side++) f.Fighters.Add(LaneKit.Monster(900 + 10 * side + i, side, i, LaneKit.Cheap, 99));
        var (a, b) = (Put(m, 0, 1), Put(m, 1, 1));
        (a.At, b.At) = (f.At + 100, f.At + 1100);
        (a.State, a.Fight, b.State) = (LaneState.Passing, f, LaneState.Walking);
        Until(m, () => a.State == LaneState.Fighting, 60);
        Assert.NotSame(f, a.Fight);
        Assert.Same(a.Fight, b.Fight);
        Assert.True(Math.Abs(a.Fight!.At - f.At) >= LaneRules.Apart, $"{a.Fight.At} beside {f.At}");
    }

    /// <summary>"so a max of 2 duels going on" (user, 2026-12-29): the next two enemies walk past each other.</summary>
    [Fact]
    public void There_is_never_a_third_duel_in_a_lane()
    {
        var m = New(3);
        var (a, b, c, d) = (Put(m, 0, 1), Put(m, 1, 1), Put(m, 0, 0), Put(m, 1, 0));
        Assert.Empty(m.Fights);
        foreach (int at in new[] { 5600, 8400 })
        {
            var f = new LaneFight(at, 1, at, null, 5, m.Now);
            for (int side = 0; side < 2; side++) f.Fighters.Add(LaneKit.Monster(at + side, side, 0, LaneKit.Cheap, 1));
            f.Work = Task.FromResult(LaneDuel.WorkOut(LaneKit.Pack, 5, f.Fighters.ToArray(), false));
            ((List<LaneFight>)m.Fights).Add(f);
        }
        (a.At, b.At, c.At, d.At) = (2000, 2600, 2000, 2600);
        a.State = b.State = c.State = d.State = LaneState.Walking;
        Steps(m, 3);
        Assert.Equal(2, m.Fights.Count(x => x.Lane == 1));
        Assert.Equal(LaneState.Walking, a.State);
        Assert.Equal(2000 + 3 * LaneRules.Walk, a.At);
        Assert.Equal(LaneState.Fighting, c.State);                      // CONTROL: in a lane with room the same two begin
        Assert.Same(c.Fight, d.Fight);
    }

    [Fact]
    public void Whoever_is_past_a_full_duel_never_turns_back_to_it()
    {
        var m = New(3);
        Put(m, 0, 1);
        Put(m, 1, 1);
        Until(m, () => m.Fights.Count == 1);
        var f = m.Fights[0];
        for (int i = 1; i < 4; i++) f.Fighters.Add(LaneKit.Monster(900 + i, 0, i, LaneKit.Cheap, 99));
        // A second full duel, so near that both are ahead at once.
        var g = new LaneFight(99, 1, f.At + 200, null, 5, m.Now);
        for (int i = 0; i < 4; i++) g.Fighters.Add(LaneKit.Monster(950 + i, 0, i, LaneKit.Cheap, 1));
        g.Fighters.Add(LaneKit.Monster(960, 1, 0, LaneKit.Cheap, 1));
        g.Work = Task.FromResult(LaneDuel.WorkOut(LaneKit.Pack, 5, g.Fighters.ToArray(), false));
        ((List<LaneFight>)m.Fights).Add(g);
        var late = Put(m, 0, 1);
        (late.State, late.At) = (LaneState.Walking, f.At - 100);
        int at = late.At, passes = 0;
        for (int i = 0; i < 8; i++) { Steps(m, 1); passes += m.News.Count(n => n.Kind == LaneNewsKind.Passes); }
        Assert.True(late.At > at, "it stands still");
        Assert.InRange(passes, 1, 2);
    }

    [Fact]
    public void Which_side_is_told_first_changes_nothing()
    {
        LaneMatch a = New(4), b = New(4);
        for (int i = 0; i < 1500 && a.Result is null; i++)
        {
            if (i % 60 == 0)
            {
                int lane = i / 60 % 3;
                foreach (int side in new[] { 0, 1 }) a.Play(side, Cheapest(a, side), lane);
                foreach (int side in new[] { 1, 0 }) b.Play(side, Cheapest(b, side), lane);
            }
            Steps(a, 1);
            Steps(b, 1);
            Assert.Equal(a.News, b.News);
        }
        Assert.Equal(a.Text(), b.Text());
    }

    [Fact]
    public void A_friend_that_comes_as_a_round_ends_does_not_hold_the_picture()
    {
        LaneMatch m;
        LaneFight f;
        LaneMonster late;
        int seed = 0;
        do
        {
            Assert.True(seed < 60, "no duel lasts long enough");
            m = New(seed++);
            Put(m, 0, 1);
            Put(m, 1, 1);
            Until(m, () => m.Fights.Count == 1 && m.Fights[0].Round == 1);
            f = m.Fights[0];
            late = Put(m, 0, 1);
            while (m.Now + 1 < f.Ends) { late.At = LaneRules.Start; Steps(m, 1); }
        } while (Known(f).Rounds.Count < f.Round + 3);
        (late.State, late.At) = (LaneState.Walking, f.At - LaneRules.Ring + 10);
        var known = f.Work;
        Assert.True(m.Step());                                    // the round ends in this step: it comes in with the next one
        Assert.Same(known, f.Work);
        Assert.True(m.Step());
        Assert.NotSame(known, f.Work);
        Assert.Equal(f.Round + 1, f.Fighters.Single(x => x.Id == late.Id).FromRound);
    }

    [Fact]
    public void Friends_do_not_walk_into_each_other()
    {
        var m = New();
        var (a, b) = (Put(m, 0, 0), Put(m, 0, 0));
        b.At = a.At;
        Until(m, () => b.State == LaneState.Walking && a.State == LaneState.Walking && a.At - b.At >= LaneRules.Gap, 60);
        for (int i = 0; i < 50; i++) { Steps(m, 1); Assert.True(a.At - b.At >= LaneRules.Gap); }
    }

    [Fact]
    public void The_wizard_can_only_be_hurt_when_the_guards_are_down()
    {
        for (int seed = 0; seed < 6; seed++)
        {
            var m = New(seed);
            for (int i = 0; m.Result is null; i++)
            {
                if (m.WhyNot(0, Cheapest(m, 0), i % 3) is null) m.Play(0, Cheapest(m, 0), i % 3);
                Assert.True(m.Step());
                var other = m.Side(1);
                if (other.Guards.Any(g => g.Health > 0) && other.Wizard.Health < other.Wizard.MaxHealth) Assert.Fail("hurt behind its guards");
            }
        }
    }

    [Fact]
    public void Knocked_out_wizards_lose_at_once()
    {
        var m = New();
        m.Side(1).Wizard.Health = 0;
        Steps(m, 1);
        Assert.Equal(0, m.Result);
        Assert.False(m.Step());
        Assert.Equal("The match is over.", m.WhyNot(0, 0, 0));
    }

    /// <summary>"There should be an overtime though until one wins, and then when overtime kicks in, they gain pips a lot faster" (user, 2026-12-29).</summary>
    [Fact]
    public void After_five_minutes_there_is_overtime_until_a_wizard_falls_with_pips_four_times_as_fast()
    {
        var m = New();
        m.Side(0).Wizard.Health /= 2;
        m.Side(1).Guards[0].Health /= 2;
        Steps(m, LaneRules.MatchSteps - 1);
        Assert.False(m.IsOvertime);
        Steps(m, 1);
        Assert.Null(m.Result);                                          // who has more health left does not matter
        Assert.True(m.IsOvertime);
        Assert.Contains(m.News, n => n.Kind == LaneNewsKind.MoreTime);
        Assert.Equal((0, 4), (m.Left, m.PipSpeed));
        m.Side(0).Pips = 1000;
        Steps(m, 1);
        Assert.Equal(1000 + 4 * LaneRules.PipsPerStep, m.Side(0).Pips);
        Assert.DoesNotContain(m.News, n => n.Kind == LaneNewsKind.MoreTime);
        Steps(m, 900);
        Assert.Null(m.Result);
        m.Side(1).Wizard.Health = 0;
        Steps(m, 1);
        Assert.Equal(0, m.Result);
    }

    [Fact]
    public void Only_two_wizards_that_fall_in_the_same_step_are_a_draw()
    {
        var m = New();
        Steps(m, LaneRules.MatchSteps + 5);
        m.Side(0).Wizard.Health = m.Side(1).Wizard.Health = 0;
        Steps(m, 1);
        Assert.Equal(LaneMatch.Draw, m.Result);
    }

    /// <summary>Both play what they can, wherever the dice of the test say.</summary>
    private static void Any(LaneMatch m, Random dice)
    {
        for (int side = 0; side < 2; side++)
            if (dice.Next(20) == 0) m.Play(side, dice.Next(4), dice.Next(3));
    }

    [Fact]
    public void The_same_plays_give_the_same_match_in_the_background_too()
    {
        for (int seed = 0; seed < 4; seed++)
        {
            LaneMatch a = New(seed), b = new(LaneKit.Pack, LaneDeck.Starter(), LaneDeck.Starter("ice"), seed);
            Random x = new(seed), y = new(seed);
            for (int i = 0; i < 3000 && a.Result is null; i++)
            {
                Any(a, x);
                Any(b, y);
                a.Step();
                Assert.True(SpinWait.SpinUntil(b.Step, 20_000));
                if (i % 50 == 0) Assert.Equal(a.Text(), b.Text());
            }
            Assert.Equal(a.Text(), b.Text());
        }
    }

    [Fact]
    public void Matches_with_any_decks_always_end_and_never_hold_a_dead_or_lost_monster()
    {
        for (int seed = 0; seed < 25; seed++)
        {
            var m = New(seed, LaneDeck.Random(LaneKit.Pack, seed), LaneDeck.Random(LaneKit.Pack, seed + 1000));
            var dice = new Random(seed);
            while (m.Result is null && m.Now < 3 * LaneRules.MatchSteps)
            {
                Any(m, dice);
                Assert.True(m.Step());
                Assert.All(m.Monsters, x => { Assert.InRange(x.Health, 1, x.MaxHealth); Assert.InRange(x.At, 0, LaneRules.Length); Assert.True(x.Fight is null || m.Fights.Contains(x.Fight) || x.State == LaneState.Passing); });
                Assert.All(m.Fights, f => Assert.All(new[] { 0, 1 }, s => Assert.InRange(f.Taken(s), 1, 4)));
                Assert.All(new[] { 0, 1 }, s => Assert.True(m.Monsters.Count(x => x.Side == s) <= LaneRules.MostInPlay));
            }
            Assert.True(m.Result is not null, $"seed {seed} never ended");
        }
    }

    [Fact]
    public void A_duel_that_is_not_ready_holds_the_match_and_changes_nothing()
    {
        var m = New(3);
        Put(m, 0, 1);
        Put(m, 1, 1);
        Until(m, () => m.Fights.Count == 1);
        var (f, wait) = (m.Fights[0], new TaskCompletionSource<LaneDuelResult>());
        var ready = Known(f);
        f.Work = wait.Task;
        while (m.Now + 1 < f.Ends) Steps(m, 1);
        string before = m.Text();
        Assert.False(m.Step());
        Assert.Equal(before, m.Text());
        wait.SetResult(ready);
        Assert.True(m.Step());
        Assert.Equal(1, f.Round);
    }
}
