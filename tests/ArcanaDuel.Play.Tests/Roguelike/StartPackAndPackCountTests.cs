using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// E3 W4 (Play rules only): U21 (the 5-card start pack of a new run) and U20 (every pack says how many cards it holds). Every pool and pack is built by hand so the expected cards are worked
/// out from the list (and from the seeded rolls read straight off <see cref="SeededRandom"/>), not read back from the code under test. Each rule carries a control that would be red without it.
/// <list type="bullet">
/// <item>A: <see cref="Rewards.StartPack"/> WITH a pool file — 2 cards of the lowest Universal lane, 2 of the school's lane 0, then the one Kind Word; never Kind Word among the four drawn; no card twice.</item>
/// <item>B: the same WITHOUT a file — the lowest level of the Universal snapshot and of the run's school.</item>
/// <item>C: <see cref="RunRewards.StartPackOffer"/> and the run itself — a plain 5-card pack offer, no kind choice, seeded off the run; <see cref="Runs.New"/> adds no Kind Word of its own (GE ruling).</item>
/// <item>D: U20 — the count a pack page names is read from the pack on show (4 for a victory pack, 5 for a dungeon/story/start pack), never a fixed number.</item>
/// </list>
/// </summary>
public class StartPackAndPackCountTests
{
    // ---- builders ----
    private static Spell Dmg(string id, string school, int level = 1, string? versionOf = null) =>
        new(id, id, school, 1, 1.0, new DamageEffect(10)) { Level = level, VersionOf = versionOf };

    private static ContentPack Pack(params Spell[] spells) => new("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), spells);
    private static ContentPack Applied(ContentPack pack, string pools) => RunPools.Apply(pack, RunPools.Parse(
        "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":" + pools + ",\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}}}")!);
    private static string[] Ids(IEnumerable<Spell> cards) => cards.Select(s => s.Id).ToArray();
    private const string KW = Rewards.KindWordId;

    // A storm wizard's hand pool file. Universal lane 1 = the lowest: Kind Word, u1, u2, u3 (and a spellement version of u1 that is never given); lane 5 = u4; lane 9 = u5.
    // The storm pool holds lane 0 = s0a, s0b, s0c; lane 1 = s1a; lane 3 = s3. Fire's lane 0 card f0 is another school's.
    private static ContentPack StormFile() => Applied(Pack(
            Dmg(KW, "life"), Dmg("u1", "sun"), Dmg("u2", "shadow"), Dmg("u3", "sun"), Dmg("u1.b", "sun", versionOf: "u1"), Dmg("u4", "shadow"), Dmg("u5", "sun"),
            Dmg("s0a", "storm"), Dmg("s0b", "storm"), Dmg("s0c", "storm"), Dmg("s1a", "storm"), Dmg("s3", "storm"), Dmg("f0", "fire")),
        """
            {"universal":{"1":["life.kind-word","u1","u2","u3","u1.b"],"5":["u4"],"9":["u5"]},
            "pools":{"storm":{"0":["s0a","s0b","s0c"],"1":["s1a"],"3":["s3"]},"fire":{"0":["f0"]}}}
            """);

    private static Run Storm(int level = 50) => Fx.RunOf("storm", level);

    // ============================================================ A: WITH a pool file ============================================================

    [Fact]
    public void A1_WithAFile_IsTwoLowestLaneUniversals_TwoLaneZeroOwnSchool_ThenTheOneKindWord()
    {
        var pack = StormFile();
        var run = Storm();
        var seenUniversal = new HashSet<string>();
        var seenOwn = new HashSet<string>();
        for (int seed = 1; seed <= 300; seed++)
        {
            var cards = Ids(Rewards.StartPack(run, pack, seed));
            Assert.Equal(5, cards.Length);
            Assert.Equal(KW, cards[4]);                                              // the guaranteed Kind Word, last
            Assert.Equal(1, cards.Count(c => c == KW));                              // CONTROL: exactly once — not 0, not 2
            Assert.All(cards[..2], c => Assert.Contains(c, new[] { "u1", "u2", "u3" }));     // the two Universal cards: lane 1 only, never Kind Word, never the version
            Assert.All(cards[2..4], c => Assert.Contains(c, new[] { "s0a", "s0b", "s0c" }));  // the two own-school cards: storm lane 0 only
            Assert.Equal(5, cards.Distinct().Count());                               // no card twice
            seenUniversal.UnionWith(cards[..2]);
            seenOwn.UnionWith(cards[2..4]);
        }
        // Every lane-1 / lane-0 card is reachable (the draw is really random over them, not fixed to two).
        Assert.Equal(new[] { "u1", "u2", "u3" }, seenUniversal.Order().ToArray());
        Assert.Equal(new[] { "s0a", "s0b", "s0c" }, seenOwn.Order().ToArray());
        // CONTROLS (excluded cards, named): a higher universal lane (u4 lane 5, u5 lane 9), the version u1.b, a higher own lane (s1a lane 1, s3 lane 3) and another school's lane 0 (f0) never appear.
        string[] never = { "u4", "u5", "u1.b", "s1a", "s3", "f0" };
        for (int seed = 1; seed <= 300; seed++) Assert.Empty(Ids(Rewards.StartPack(run, pack, seed)).Intersect(never));
    }

    [Fact]
    public void A2_TheDrawsAreHandWorked_UniversalRollsFirstThenTheOwnSchool_OneRollPerCard()
    {
        var pack = StormFile();
        var run = Storm();
        for (int seed = 1; seed <= 60; seed++)
        {
            // Worked off the rolls of the seed: the Universal pool is [u1,u2,u3] (Kind Word reserved), two draws (r1*3 then r2*2); the own pool is [s0a,s0b,s0c], two draws (r3*3 then r4*2).
            var rng = new SeededRandom(seed);
            var universal = new List<string> { "u1", "u2", "u3" };
            var own = new List<string> { "s0a", "s0b", "s0c" };
            var expected = new List<string>();
            foreach (var pool in new[] { universal, own })
                for (int n = 2; n > 0; n--)
                {
                    int i = (int)(rng.NextDouble() * pool.Count);
                    expected.Add(pool[i]);
                    pool.RemoveAt(i);
                }
            expected.Add(KW);
            Assert.Equal(expected, Ids(Rewards.StartPack(run, pack, seed)));
        }
    }

    [Fact]
    public void A3_IsDeterministic_SameSeedSamePack_AndTheSeedMatters()
    {
        var pack = StormFile();
        var run = Storm();
        Assert.Equal(Ids(Rewards.StartPack(run, pack, 42)), Ids(Rewards.StartPack(run, pack, 42)));
        var seqs = Enumerable.Range(1, 40).Select(seed => string.Join(",", Ids(Rewards.StartPack(run, pack, seed)))).ToArray();
        Assert.True(seqs.Distinct().Count() > 1, "start packs did not vary across seeds");     // CONTROL: not one fixed pack
    }

    [Fact]
    public void A4_ALowestLaneWithTooFewFreeCards_SpillsIntoTheNextLowest_AndKindWordDoesNotCountAsOne()
    {
        // Universal lane 1 holds only Kind Word and u1 -> one FREE card; the second spills into lane 5 (u4), not lane 9 (u5). The storm lane 0 holds one card; the second spills into lane 1 (s1a/s1b), not lane 3.
        var pack = Applied(Pack(Dmg(KW, "life"), Dmg("u1", "sun"), Dmg("u4", "shadow"), Dmg("u5", "sun"),
                Dmg("s0a", "storm"), Dmg("s1a", "storm"), Dmg("s1b", "storm"), Dmg("s3", "storm")),
            """
            {"universal":{"1":["life.kind-word","u1"],"5":["u4"],"9":["u5"]},"pools":{"storm":{"0":["s0a"],"1":["s1a","s1b"],"3":["s3"]}}}
            """);
        for (int seed = 1; seed <= 100; seed++)
        {
            var cards = Ids(Rewards.StartPack(Storm(), pack, seed));
            Assert.Equal(5, cards.Length);
            Assert.Equal(new[] { "u1", "u4" }, cards[..2]);                          // u1 (lane 1), spilled to u4 (lane 5) — in the order of the draw's lanes
            Assert.Equal("s0a", cards[2]);
            Assert.Contains(cards[3], new[] { "s1a", "s1b" });
            Assert.Equal(KW, cards[4]);
            Assert.DoesNotContain("u5", cards);                                      // CONTROL: no jump past a lane that still has a card
            Assert.DoesNotContain("s3", cards);
        }
    }

    [Fact]
    public void A5_ACardInBothPools_IsNotTakenTwice_AndKindWordInTheOwnSchoolPoolIsStillExcludedFromTheFourDrawn()
    {
        // A BALANCE wizard: b.shared is in the Universal lane 1 AND in balance lane 0. Universal draws first and takes it (only two free: b.shared, u1), so the own-school draw must take the other two.
        var balance = Applied(Pack(Dmg(KW, "life"), Dmg("b.shared", "balance"), Dmg("u1", "sun"), Dmg("b0x", "balance"), Dmg("b0y", "balance")),
            """
            {"universal":{"1":["life.kind-word","b.shared","u1"]},"pools":{"balance":{"0":["b.shared","b0x","b0y"]}}}
            """);
        for (int seed = 1; seed <= 100; seed++)
        {
            var cards = Ids(Rewards.StartPack(Fx.RunOf("balance", 50), balance, seed));
            Assert.Equal(new[] { "b.shared", "u1" }, cards[..2].Order().ToArray());
            Assert.Equal(new[] { "b0x", "b0y" }, cards[2..4].Order().ToArray());     // CONTROL: b.shared is not offered a second time
            Assert.Equal(5, cards.Distinct().Count());
        }

        // A LIFE wizard: Kind Word is ALSO in life's own lane 0 (as in the live file) — still excluded from the two own-school cards, and still exactly one in the pack.
        var life = Applied(Pack(Dmg(KW, "life"), Dmg("u1", "sun"), Dmg("u2", "shadow"), Dmg("l0a", "life"), Dmg("l0b", "life"), Dmg("l0c", "life")),
            """
            {"universal":{"1":["life.kind-word","u1","u2"]},"pools":{"life":{"0":["life.kind-word","l0a","l0b","l0c"]}}}
            """);
        for (int seed = 1; seed <= 100; seed++)
        {
            var cards = Ids(Rewards.StartPack(Fx.RunOf("life", 50), life, seed));
            Assert.Equal(5, cards.Length);
            Assert.Equal(1, cards.Count(c => c == KW));                              // CONTROL: one Kind Word, not two (pool + guarantee)
            Assert.All(cards[2..4], c => Assert.Contains(c, new[] { "l0a", "l0b", "l0c" }));
        }
    }

    [Fact]
    public void A6_APackWithNoKindWordCard_GivesTheFourDrawnOnly_NeverAnError()
    {
        var pack = Applied(Pack(Dmg("u1", "sun"), Dmg("u2", "shadow"), Dmg("s0a", "storm"), Dmg("s0b", "storm")),
            """
            {"universal":{"1":["u1","u2"]},"pools":{"storm":{"0":["s0a","s0b"]}}}
            """);
        var cards = Ids(Rewards.StartPack(Storm(), pack, 7));
        Assert.Equal(4, cards.Length);
        Assert.DoesNotContain(KW, cards);
        // CONTROL: an empty pack gives an empty start pack, and the offer is then null (nothing to show).
        Assert.Empty(Rewards.StartPack(Storm(), Pack(), 7));
        Assert.Null(RunRewards.StartPackOffer(Storm(), Pack()));
    }

    // ============================================================ B: WITHOUT a file (fallback) ============================================================

    [Fact]
    public void B1_WithoutAFile_IsTheLowestLevelOfTheSnapshotAndOfTheRunsSchool_ThenKindWord_NoVersions()
    {
        // Real snapshot ids at hand-set own levels. Lowest level 1 holds muted-resolve and steady-hand (Kind Word, level 1 too, is reserved); bastion-pane is level 3 (a higher level: not drawn).
        // storm: sa and sb at level 1, sc at 4 (not drawn); a storm VERSION at level 1 and a fire card at level 1 and a non-snapshot sun card at level 1 are never drawn.
        var pack = Pack(
            Dmg(KW, "life"), Dmg("balance.muted-resolve", "balance"), Dmg("balance.steady-hand", "balance"), Dmg("ice.bastion-pane", "ice", 3),
            Dmg("storm.sa", "storm"), Dmg("storm.sb", "storm"), Dmg("storm.sc", "storm", 4), Dmg("storm.sa.b", "storm", 1, "storm.sa"),
            Dmg("fire.fx", "fire"), Dmg("sun.plain", "sun"));
        Assert.Null(RunPools.Of(pack));                                              // the fallback path
        Assert.Contains("balance.steady-hand", SampleContent.UniversalPoolIds);
        Assert.DoesNotContain("sun.plain", SampleContent.UniversalPoolIds);
        for (int seed = 1; seed <= 100; seed++)
        {
            var cards = Ids(Rewards.StartPack(Fx.RunOf("storm", 10), pack, seed));
            Assert.Equal(5, cards.Length);
            Assert.Equal(new[] { "balance.muted-resolve", "balance.steady-hand" }, cards[..2].Order().ToArray());
            Assert.Equal(new[] { "storm.sa", "storm.sb" }, cards[2..4].Order().ToArray());
            Assert.Equal(KW, cards[4]);
            Assert.Equal(1, cards.Count(c => c == KW));
            // CONTROLS: a higher level (bastion-pane 3, storm.sc 4), a version, another school's card and a card outside the snapshot are not among the four.
            Assert.Empty(cards.Intersect(new[] { "ice.bastion-pane", "storm.sc", "storm.sa.b", "fire.fx", "sun.plain" }));
        }
    }

    [Theory]
    [InlineData("fire")] [InlineData("ice")] [InlineData("storm")] [InlineData("myth")] [InlineData("life")] [InlineData("death")] [InlineData("balance")]
    public void B2_TheRealCardFile_WithoutAPoolFile_AtFloorTwo_GivesFiveCards_OneKindWord_NoVersions_ForEverySchool(string school)
    {
        // Floor 2 (level 50): the snapshot's lowest own levels (7, 8) and every school's lowest levels (1, 5) are all within the level. (Floor 1 is the next test.)
        var pack = SampleContent.StarterPack;
        Assert.Null(RunPools.Of(pack));
        var run = Runs.New(5, school, 2, pack);
        var cards = Rewards.StartPack(run, pack, RunSeeds.For(run.Seed, run.Arc, 0, "start-pack"));
        Assert.Equal(5, cards.Count);
        Assert.Equal(KW, cards[4].Id);
        Assert.Equal(1, cards.Count(c => c.Id == KW));
        Assert.Equal(5, cards.Select(c => c.Id).Distinct().Count());
        Assert.All(cards.Take(2), c => Assert.Contains(c.Id, SampleContent.UniversalPoolIds));                       // universal = the snapshot
        Assert.All(cards.Skip(2).Take(2), c => Assert.Equal(school, c.SchoolId, ignoreCase: true));                   // own school
        Assert.All(cards, c => Assert.Null(c.VersionOf));
    }

    [Theory]
    [InlineData("fire")] [InlineData("storm")] [InlineData("life")]
    public void B3_TheRealCardFile_WithoutAPoolFile_AtFloorOne_NeverGivesACardAboveTheLevel_AndStillEndsWithTheOneKindWord(string school)
    {
        // MEASURED: the snapshot's own levels start at 7, so at level 1 (floor 1) with no pool file NO universal card is within the level, and a school has 1-8 level-1 cards. The start pack keeps the
        // "no card above the level" rule, so this fallback pack is SHORTER than five (banked question to the user). What must still hold: nothing above level 1, Kind Word last and once.
        var pack = SampleContent.StarterPack;
        var run = Runs.New(5, school, 1, pack);
        var cards = Rewards.StartPack(run, pack, RunSeeds.For(run.Seed, run.Arc, 0, "start-pack"));
        Assert.InRange(cards.Count, 1, 5);
        Assert.Equal(KW, cards[^1].Id);
        Assert.Equal(1, cards.Count(c => c.Id == KW));
        Assert.All(cards.Take(cards.Count - 1), c => Assert.InRange(c.Level!.Value, 1, run.Level));
        Assert.Equal(cards.Count, cards.Select(c => c.Id).Distinct().Count());
    }

    // ============================================================ C: the offer, the run ============================================================

    [Fact]
    public void C1_TheStartPackOffer_IsAPlainFiveCardPack_NoKindChoice_SeededOffTheRun()
    {
        var pack = StormFile();
        var run = Fx.RunOf("storm", 50, seed: 123);
        var offer = RunRewards.StartPackOffer(run, pack)!;
        Assert.True(offer.IsPack);
        Assert.Null(offer.ForLevel);
        Assert.Null(offer.PackChoices);                                              // the start pack is EXCEPTED from the U26 kind choice
        Assert.Equal(5, offer.Cards.Count);
        Assert.Equal(offer.Cards.Select(c => c.Id), Rewards.StartPack(run, pack, RunSeeds.For(123, run.Arc, 0, "start-pack")).Select(c => c.Id));   // the documented seed
        Assert.Equal(Ids(offer.Cards), Ids(RunRewards.StartPackOffer(run, pack)!.Cards));                                                       // a reload shows the same cards
        // CONTROL: the run's seed is what seeds it — across many runs the packs differ.
        var seqs = Enumerable.Range(1, 40).Select(s => string.Join(",", Ids(RunRewards.StartPackOffer(Fx.RunOf("storm", 50, seed: s), pack)!.Cards))).ToArray();
        Assert.True(seqs.Distinct().Count() > 1);
    }

    [Fact]
    public void C2_RunsNew_AddsNoKindWordOfItsOwn_TheStartPackIsTheOnlySource()
    {
        var pack = SampleContent.StarterPack;
        foreach (int floor in new[] { 1, 2 })
        {
            var run = Runs.New(5, "storm", floor, pack);
            Assert.Empty(run.Collection);                                            // a fresh run owns nothing until the start pack is taken
            Assert.Equal(0, run.Collection.GetValueOrDefault(KW));
        }
        // And taking the start pack (collection only) gives exactly ONE Kind Word, plus one of each other card.
        var fresh = Runs.New(5, "storm", 2, pack);       // floor 2: with no pool file the real card file only fills five cards from level 50 (see B3)
        var taken = Runs.GainCards(fresh, RunRewards.StartPackOffer(fresh, pack)!.Cards, pack, CardDestination.Collection);
        Assert.Equal(1, taken.Collection[KW]);
        Assert.Equal(5, taken.Collection.Count);
        Assert.Equal(Runs.CardsOwned(fresh) + 5, Runs.CardsOwned(taken));
    }

    // ============================================================ D: U20 — every pack names its count ============================================================

    [Fact]
    public void D1_CardCountAndPackTitle_SayTheRealNumber()
    {
        Assert.Equal("5 cards", RunRewards.CardCount(5));
        Assert.Equal("4 cards", RunRewards.CardCount(4));
        Assert.Equal("1 card", RunRewards.CardCount(1));
        Assert.Equal("A pack of 5 cards", RunRewards.PackTitle(5));
        Assert.Equal("A pack of 4 cards", RunRewards.PackTitle(4));
        Assert.Equal("A pack of 7 cards", RunRewards.PackTitle(7));                  // a draft pack (Draft.CardsInPack)
        Assert.NotEqual(RunRewards.PackTitle(5), RunRewards.PackTitle(4));            // CONTROL: the number follows the argument, it is not a fixed 5
    }

    [Fact]
    public void D2_ThePackCountOfAnOffer_IsReadFromThePack_4ForAVictoryPack_5ForAStartOrPlainPack()
    {
        var pack = Applied(Pack(Dmg(KW, "life"), Dmg("u1", "sun"), Dmg("u2", "shadow"), Dmg("s0a", "storm"), Dmg("s1a", "storm"), Dmg("s2a", "storm"), Dmg("s3a", "storm"), Dmg("f1", "fire")),
            """
            {"universal":{"1":["life.kind-word","u1","u2"]},"pools":{"storm":{"0":["s0a"],"1":["s1a"],"2":["s2a"],"3":["s3a"]},"fire":{"1":["f1"]}}}
            """);
        var run = Storm();

        // A victory pack (the offer the win builds: a choice of kinds, each the 4-card layout): the page names the size of the layout.
        var victory = new RewardOffer(true, Array.Empty<Spell>(), null)
        {
            PackChoices = new[] { new PackKindOption("storm", "Storm", Rewards.VictoryPack(run, pack, "storm", 3)) },
        };
        Assert.Equal(4, victory.PackChoices![0].Cards.Count);
        Assert.Equal(4, victory.PackCount);
        Assert.Equal("A pack of 4 cards", RunRewards.PackTitle(victory.PackCount));

        // The start pack (5), a plain 5-card pack, and a short pack (3): the count is the pack's own, never a constant.
        var start = RunRewards.StartPackOffer(run, pack)!;
        Assert.Equal(5, start.PackCount);
        Assert.Equal("A pack of 5 cards", RunRewards.PackTitle(start.PackCount));
        var five = new RewardOffer(true, Rewards.PackOfKind(run, pack, "storm", 1), null);
        Assert.Equal(5, five.PackCount);
        var three = new RewardOffer(true, five.Cards.Take(3).ToArray(), null);
        Assert.Equal(3, three.PackCount);
        Assert.Equal("A pack of 3 cards", RunRewards.PackTitle(three.PackCount));      // CONTROL: 3 says 3
    }

    [Fact]
    public void D3_AStoryPackRewardName_NamesTheDungeonAndStoryPackSize()
    {
        Assert.Equal(Rewards.PackSize, 5);
        Assert.Equal(RunRewards.PackTitle(Rewards.PackSize), StoryReward.CardPack.Name);
        Assert.Equal("A pack of 5 cards", StoryReward.CardPack.Name);
    }
}
