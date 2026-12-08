using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// Task 5 of C4: the spell cards a win gives. The expected sets are worked out by hand from <see cref="Fx.Pack"/> (storm cards at levels 1, 1, 3, 5, 9, 10, 10, 11,
/// 12, 19, 25; fire x1, y2; universal sun.u 4 and shadow.v 30; and three cards that are never rewards: no level, level 0, and one only made by fusion).
/// A storm wizard may have: level 1 {a, b}; level 4 {a, b, c, u}; level 9 {a, b, c, d, e, u}; level 19 adds f, f2, f3, g, h.
/// </summary>
public class RewardsTests
{
    private static ContentPack Pack => Fx.Pack;
    private static Run Storm(int level) => Fx.RunOf("storm", level);

    [Fact]
    public void Pick_Below10_ThreeDistinctAtOrBelowLevel()
    {
        var allowed = new[] { "storm.a", "storm.b", "storm.c", "storm.d", "storm.e", "sun.u" };   // level 9, by hand
        var seen = new HashSet<string>();
        for (int seed = 1; seed <= 300; seed++)
        {
            var pick = Rewards.CardPick(Storm(9), Pack, seed);
            Assert.Equal(3, pick.Count);
            Assert.Equal(3, pick.Select(s => s.Id).Distinct().Count());
            Assert.All(pick, s => Assert.Contains(s.Id, allowed));
            Assert.All(pick, s => Assert.InRange(s.Level!.Value, 1, 9));
            foreach (var s in pick) seen.Add(s.Id);
        }
        // Not stuck on three cards: every card the wizard may have turns up, and none that it may not (fire, no level, level 0, fusion-made, level 10 and up).
        Assert.Equal(allowed.Order(), seen.Order());

        // CONTROL: the level is what limits the pool. At level 30 the same seeds do offer cards above 9.
        Assert.Contains(Enumerable.Range(1, 300).SelectMany(seed => Rewards.CardPick(Storm(30), Pack, seed)), s => s.Level > 9);
        // CONTROL: the school is what limits it. A fire wizard is offered fire.x (level 1) and never a storm card.
        Assert.Equal(new[] { "fire.x" }, Fx.Ids(Rewards.CardPick(Fx.RunOf("fire", 1), Pack, 5)));
    }

    [Fact]
    public void Pick_FewerThanThree_ShowsWhatExists()
    {
        // Level 1: only storm.a and storm.b exist for a storm wizard. Two cards, both, not three and not a crash.
        for (int seed = 1; seed <= 50; seed++)
            Assert.Equal(new[] { "storm.a", "storm.b" }, Fx.Ids(Rewards.CardPick(Storm(1), Pack, seed)).Order());

        // One card: a fire wizard at level 1 (fire.y is level 2). At least 1, never above the level.
        var one = Rewards.CardPick(Fx.RunOf("fire", 1), Pack, 9);
        Assert.Single(one);
        Assert.All(one, s => Assert.True(s.Level <= 1));

        // None: a life wizard has no life card and no universal card of level 1. An empty list, no exception. Same for an empty pack.
        Assert.Empty(Rewards.CardPick(Fx.RunOf("life", 1), Pack, 9));
        Assert.Empty(Rewards.CardPick(Storm(50), new ContentPack("empty", "empty", ContentPack.OriginalAuthored, Array.Empty<School>(), Array.Empty<Spell>()), 9));
        Assert.Empty(Rewards.Pack(Fx.RunOf("life", 1), Pack, 9));
        Assert.Null(Rewards.SchoolSpell(Fx.RunOf("life", 1), Pack, 9));

        // CONTROL: with more cards in the pool the same call does give three (level 4 has four).
        Assert.Equal(3, Rewards.CardPick(Storm(4), Pack, 9).Count);
    }

    [Fact]
    public void PackChance_Curve()
    {
        Assert.Equal(0.0, Rewards.PackChance(9));
        Assert.Equal(0.0, Rewards.PackChance(1));
        Assert.Equal(0.10, Rewards.PackChance(10));
        Assert.Equal(0.80, Rewards.PackChance(180));
        // In a straight line: halfway (level 95) is 0.10 + 0.70 x 85 / 170 = 0.45; level 50 is 0.10 + 0.70 x 40 / 170 = 0.2647...
        Assert.Equal(0.45, Rewards.PackChance(95), 12);
        Assert.Equal(0.10 + 0.70 * 40 / 170, Rewards.PackChance(50), 12);
        // No level above 180 is worth more.
        Assert.Equal(0.80, Rewards.PackChance(181));

        // CONTROL: it rises at every step from 10 to 180 by the same amount (0.70 / 170), so it is a line and not a step.
        for (int level = 10; level < 180; level++)
            Assert.Equal(0.70 / 170, Rewards.PackChance(level + 1) - Rewards.PackChance(level), 12);
    }

    [Fact]
    public void PackDrops_NeverBelow10_AndAtTheChanceAbove()
    {
        for (int seed = 1; seed <= 500; seed++)
            Assert.False(Rewards.PackDrops(Storm(9), seed));
        int at180 = Enumerable.Range(1, 1000).Count(seed => Rewards.PackDrops(Storm(180), seed));
        int at10 = Enumerable.Range(1, 1000).Count(seed => Rewards.PackDrops(Storm(10), seed));
        Assert.InRange(at180, 740, 860);   // 80% of 1000
        Assert.InRange(at10, 60, 140);     // 10% of 1000
        Assert.True(at180 > at10 * 3);     // control: the higher level drops far more
        Assert.Equal(Rewards.PackDrops(Storm(100), 42), Rewards.PackDrops(Storm(100), 42));
    }

    [Fact]
    public void Pack_LevelRoundedDownTo10()
    {
        Assert.Equal(5, Rewards.PackSize);
        // Level 19: band 10 holds the cards of level 10 to 19: f, f2, f3, g, h (five, so five different ones). Not e (9) and not i (25).
        for (int seed = 1; seed <= 30; seed++)
            Assert.Equal(new[] { "storm.f", "storm.f2", "storm.f3", "storm.g", "storm.h" }, Fx.Ids(Rewards.Pack(Storm(19), Pack, seed)).Order());

        // Level 10: band 10, cards up to 10: f and f2 only. Five cards, so repeats; none of the lower or higher ones.
        var ten = Rewards.Pack(Storm(10), Pack, 3);
        Assert.Equal(5, ten.Count);
        Assert.All(ten, s => Assert.Contains(s.Id, new[] { "storm.f", "storm.f2" }));

        // Level 29 is still band 20: storm.i (25) is the one card there. Level 30 is band 30: the universal shadow.v and no longer storm.i.
        Assert.All(Rewards.Pack(Storm(29), Pack, 3), s => Assert.Equal("storm.i", s.Id));
        Assert.All(Rewards.Pack(Storm(30), Pack, 3), s => Assert.Equal("shadow.v", s.Id));

        // A band with no card gives the nearest level below it: level 20 (band 20, no card of 20) falls back to storm.h (19), still not above the level.
        Assert.All(Rewards.Pack(Storm(20), Pack, 3), s => Assert.Equal("storm.h", s.Id));

        // CONTROL: the rounding is the band: levels 19 and 20 differ, and so do 29 and 30, though they are one level apart.
        Assert.NotEqual(Fx.Ids(Rewards.Pack(Storm(19), Pack, 3)).Order(), Fx.Ids(Rewards.Pack(Storm(20), Pack, 3)).Order());
        Assert.NotEqual(Fx.Ids(Rewards.Pack(Storm(29), Pack, 3)).Order(), Fx.Ids(Rewards.Pack(Storm(30), Pack, 3)).Order());
    }

    [Fact]
    public void SchoolSpell_IsTheSchoolsBestAtOrBelowLevel_NeverUniversal()
    {
        // Storm: level 25 -> i (25); level 20 -> h (19); level 9 -> e; level 4 -> c (3), not sun.u (4: universal, so not "your school's spell").
        Assert.Equal("storm.i", Rewards.SchoolSpell(Storm(25), Pack, 1)!.Id);
        Assert.Equal("storm.h", Rewards.SchoolSpell(Storm(20), Pack, 1)!.Id);
        Assert.Equal("storm.e", Rewards.SchoolSpell(Storm(9), Pack, 1)!.Id);
        Assert.Equal("storm.c", Rewards.SchoolSpell(Storm(4), Pack, 1)!.Id);
        // Two cards at the best level (a and b at level 1): the roll chooses, and over many seeds both come up.
        var ones = Enumerable.Range(1, 100).Select(seed => Rewards.SchoolSpell(Storm(1), Pack, seed)!.Id).Distinct().Order().ToArray();
        Assert.Equal(new[] { "storm.a", "storm.b" }, ones);
    }

    [Fact]
    public void NoReward_AboveLevel()
    {
        // Over 1000 seeds, on the hand-made pack AND on the real card file: every card of every kind of reward is a rewardable card (in decks, level 1 or more), at
        // or below the level, of the school or universal.
        var real = SampleContent.StarterPack;
        string[] schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
        int checkedCards = 0;
        for (int seed = 1; seed <= 1000; seed++)
        {
            int level = seed % 181;
            if (level == 0) level = 1;
            var run = Fx.RunOf(schools[seed % 7], level, seed: seed);
            foreach (var pack in new[] { Pack, real })
            {
                var cards = Rewards.CardPick(run, pack, seed).Concat(Rewards.Pack(run, pack, seed))
                    .Concat(Rewards.SchoolSpell(run, pack, seed) is { } one ? new[] { one } : Array.Empty<Spell>())
                    .Concat(Bazaar.Stock(run, Fx.Node(level), pack).Spells.Select(o => o.Spell));
                foreach (var card in cards)
                {
                    checkedCards++;
                    Assert.True(card.GoesInDecks);
                    Assert.NotNull(card.Level);
                    Assert.InRange(card.Level!.Value, 1, level);
                    Assert.True(card.SchoolId == run.School || !Spell.SevenSchools.Contains(card.SchoolId), $"{card.Id} for a {run.School} wizard");
                }
            }
        }
        Assert.True(checkedCards > 5000);   // the loop really looked at cards

        // CONTROL: the real pack has cards above those levels, so the check could fail; and some of the first seeds have levels low enough for that to matter.
        Assert.Contains(real.Spells, s => s.Level > 100);
        Assert.Contains(real.Spells, s => s.Level is null);
        Assert.Contains(real.Spells, s => !s.GoesInDecks);
    }

    [Fact]
    public void Rewards_AreDeterministic_AndSeedMatters()
    {
        Assert.Equal(Fx.Ids(Rewards.CardPick(Storm(30), Pack, 7)), Fx.Ids(Rewards.CardPick(Storm(30), Pack, 7)));
        Assert.Equal(Fx.Ids(Rewards.Pack(Storm(30), Pack, 7)), Fx.Ids(Rewards.Pack(Storm(30), Pack, 7)));
        // CONTROL: another seed is another pick (over 40 seeds there is more than one result).
        Assert.True(Enumerable.Range(1, 40).Select(seed => string.Join(",", Fx.Ids(Rewards.CardPick(Storm(9), Pack, seed)))).Distinct().Count() > 1);
    }
}
