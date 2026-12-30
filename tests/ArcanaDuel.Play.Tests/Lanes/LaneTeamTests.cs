using ArcanaDuel.Core;
using ArcanaDuel.Play.Lanes;
using Xunit;

namespace ArcanaDuel.Play.Tests.Lanes;

/// <summary>Two against two (user, 2026-12-29): "2 wizards", "They still get their side deck and main deck the same", everybody with points of their own for one guard.
/// Players 0 and 2 are one team, 1 and 3 the other.</summary>
public sealed class LaneTeamTests
{
    private static LaneDeck Deck(string school, params string[] guards) => LaneDeck.Starter(school) with { Guards = guards };
    private static LaneDeck[] Four => [Deck("fire", "minion.guard-3"), Deck("ice", "minion.fairy"), Deck("life", "minion.pack-rat"), Deck("storm")];
    private static LaneMatch New(int seed = 1, params LaneDeck[] decks) => new(LaneKit.Pack, decks.Length > 0 ? decks : Four, seed, inline: true);

    [Fact]
    public void Each_player_has_an_own_hand_pips_and_wizard_and_a_team_stands_together()
    {
        var m = New();
        Assert.Equal(4, m.Players);
        Assert.Equal((0, 1, 0, 1), (LaneMatch.SideOf(0), LaneMatch.SideOf(1), LaneMatch.SideOf(2), LaneMatch.SideOf(3)));
        Assert.Equal(["fire", "life"], m.Team(0).Select(p => p.Deck.School));
        Assert.Equal(2, m.Defenders(0).Count(d => d.Minion is null));
        Assert.Equal(2, m.Defenders(0).Count(d => d.Minion is not null));
        Assert.Single(m.Defenders(1), d => d.Minion is not null);
        Assert.Equal(7, m.Defenders(0).Concat(m.Defenders(1)).Select(d => d.Id).Distinct().Count());
        foreach (int side in new[] { 0, 1 }) foreach (var d in m.Defenders(side)) { Assert.Same(d, m.Defender(d.Id)); Assert.Equal(side, LaneMatch.SideOf(LaneMatch.PlayerOf(d.Id))); }

        int[] first = Enumerable.Range(0, 4).Select(p => m.Side(p).Pips).ToArray();
        int hand = Array.IndexOf(m.Side(2).Hand, m.Side(2).Hand.MinBy(c => c.Cost)!), cost = m.Side(2).Hand[hand].Cost;
        Assert.True(m.Play(2, hand, 1));
        Assert.Equal((first[0], first[2] - 1000 * cost), (m.Side(0).Pips, m.Side(2).Pips));
        var one = Assert.Single(m.Monsters);
        Assert.Equal((0, 2), (one.Side, one.Player));
        Assert.True(m.Step());
        Assert.Equal(first[0] + LaneRules.TeamPipsPerStep, m.Side(0).Pips);
        Assert.Equal(5000 + LaneRules.PipsPerStep, Alone().Side(0).Pips);                    // CONTROL: one against one as before

        static LaneMatch Alone() { var a = new LaneMatch(LaneKit.Pack, LaneDeck.Starter(), LaneDeck.Starter("ice"), 1, true); a.Step(); return a; }
    }

    /// <summary>"Own points" (user, 2026-12-29): ten for each player, one guard, and what it does not cost is what they begin with.</summary>
    [Fact]
    public void Each_player_of_a_team_has_ten_points_and_what_the_guard_leaves_are_the_first_pips()
    {
        string dear = Guard(8), cheap = Guard(2);
        var m = New(1, Deck("fire", dear), Deck("ice", cheap), Deck("life", dear), Deck("storm"));             // both partners may have the same one
        Assert.Equal([2000, 8000, 2000, 10000], Enumerable.Range(0, 4).Select(p => m.Side(p).Pips));
        Assert.Throws<ArgumentException>(() => New(1, Deck("fire", cheap, Guard(3)), Deck("ice"), Deck("life"), Deck("storm")));       // one for each player
        Assert.Equal(LaneRules.FirstPips, new LaneMatch(LaneKit.Pack, Deck("fire", dear), Deck("ice", cheap), 1, true).Side(0).Pips);   // CONTROL: one against one as before
    }

    private static string Guard(int cost) => LaneKit.Pack.Minions.First(m => LaneCards.GuardCost(m) == cost).Id;

    [Fact]
    public void Computers_of_a_team_bring_one_guard_each_and_not_always_the_same()
    {
        var all = Enumerable.Range(0, 30).SelectMany(seed => LaneDeck.RandomTeams(LaneKit.Pack, seed)).ToArray();
        Assert.All(all, d => { Assert.Single(d.Guards); Assert.Null(d.WhyNot(LaneKit.Pack)); });
        Assert.True(all.Select(d => d.Guards[0]).Distinct().Count() > 10);
    }

    [Fact]
    public void A_team_loses_when_both_its_wizards_are_down_and_who_is_down_still_plays_cards()
    {
        var m = New();
        m.Side(0).Wizard.Health = 0;
        m.Step();
        Assert.Null(m.Result);
        Assert.Null(m.WhyNot(0, Array.IndexOf(m.Side(0).Hand, m.Side(0).Hand.MinBy(c => c.Cost)!), 0));
        m.Side(2).Wizard.Health = 0;
        m.Step();
        Assert.Equal(1, m.Result);
    }

    [Fact]
    public void At_the_wizards_both_stand_with_the_guards_that_are_left()
    {
        var m = New();
        m.Play(1, Array.IndexOf(m.Side(1).Hand, m.Side(1).Hand.MinBy(c => c.Cost)!), 1);
        var walker = m.Monsters[0];
        for (int i = 0; i < 12; i++) m.Step();
        walker.At = LaneRules.Gate + 50;
        for (int i = 0; i < 40 && m.FightAt(0) is null; i++) m.Step();
        var places = m.FightAt(0)!.Places.Where(p => p.Side == 0).OrderBy(p => p.Place).ToArray();
        Assert.Equal([-1, -21, -2, -22], places.Select(p => p.Id));
        Assert.Equal([0, 1, 2, 3], places.Select(p => p.Place));
    }

    [Fact]
    public void A_player_has_four_monsters_out_at_most_and_a_lane_five_of_a_side()
    {
        var m = New();
        void Fill(int player, int lane) { m.Side(player).Pips = LaneRules.MostPips; Assert.True(m.Play(player, 0, lane), m.WhyNot(player, 0, lane)); }
        Fill(0, 0); Fill(0, 0); Fill(0, 0); Fill(0, 1);
        m.Side(0).Pips = m.Side(2).Pips = LaneRules.MostPips;
        Assert.Contains("4 monsters", m.WhyNot(0, 0, 2));
        Fill(2, 0); Fill(2, 0);
        m.Side(2).Pips = LaneRules.MostPips;
        Assert.Contains("lane", m.WhyNot(2, 0, 0));
        Assert.Null(m.WhyNot(2, 0, 1));
    }

    [Fact]
    public void Four_computers_play_a_match_to_its_end_and_the_same_one_again()
    {
        string Play(int seed)
        {
            var decks = LaneDeck.RandomTeams(LaneKit.Pack, seed);
            var m = new LaneMatch(LaneKit.Pack, decks, seed, inline: true);
            var all = Enumerable.Range(0, 4).Select(p => new LaneComputer(p, Difficulty.Medium, seed + p)).ToArray();
            var came = new HashSet<int>();
            while (m.Result is null && m.Now < 12000) { m.Step(); foreach (var c in all) c.Think(m); foreach (var x in m.Monsters) came.Add(x.Player); }
            Assert.NotNull(m.Result);
            Assert.Equal(4, came.Count);
            return m.Text();
        }
        Assert.Equal(Play(3), Play(3));
    }
}
