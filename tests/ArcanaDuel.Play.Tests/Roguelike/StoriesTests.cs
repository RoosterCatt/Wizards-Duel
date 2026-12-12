using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// C6, the stories of a question mark (spec 5.6, choice 5: "a short text story with 3 choices, each giving an unknown reward or nothing"). The rules: 3 choices each, only rewards the run
/// already has with numbers inside the ranges it already has, our own theme (no word of the game this one follows), the same story for the same seed, and a choice that changes the run by
/// exactly its reward through the existing code. Numbers by hand: storm 400 health at level 1; one enemy at level 1 pays 3.8 x 45 XP = 171 -> 170 (nearest 5); gold of one enemy at
/// node level 12 is 10 + 12 = 22.
/// </summary>
public class StoriesTests
{
    private static ContentPack Real => SampleContent.StarterPack;

    /// <summary>Words that must never be in a story: the game this one follows, its places and people (research only), and ways of saying "the real game".</summary>
    private static readonly string[] Banned =
    {
        "wizard101", "wizard 101", "malistaire", "spiral", "ravenwood", "krokotopia", "marleybone", "celestia", "dragonspyre", "grizzleheim", "mooshu", "zafaria", "azteca",
        "wizard city", "kingsisle", "sylvia", "halston", "ambrose", "moolinda", "cyrus", "real game", "the real", "wysteria", "polaris", "avalon",
    };

    /// <summary>Everything wrong with these stories, one line each; empty when every story has 3 choices, only known rewards with numbers in the ranges the run already has, and no banned word.</summary>
    private static List<string> ProblemsOf(IReadOnlyList<Story> stories)
    {
        var problems = new List<string>();
        int most = RunDuels.EnemyCountByLevel(RunLevels.MaxLevel);           // gold: the most enemies a duel is worth, 1 or 2 (the level divisor; two from the threshold)
        foreach (var story in stories)
        {
            if (story.Choices.Count != 3) problems.Add($"{story.Id}: {story.Choices.Count} choices");
            if (stories.Count(s => s.Id == story.Id) != 1) problems.Add($"{story.Id}: id is not unique");
            string[] words = new[] { story.Title, story.Intro }.Concat(story.Choices.SelectMany(c => new[] { c.Label, c.Result })).ToArray();
            if (words.Any(string.IsNullOrWhiteSpace)) problems.Add($"{story.Id}: an empty text");
            foreach (var w in words)
                foreach (var banned in Banned)
                    if (w.Contains(banned, StringComparison.OrdinalIgnoreCase)) problems.Add($"{story.Id}: '{banned}' in '{w}'");
            foreach (var choice in story.Choices)
            {
                var (kind, n) = (choice.Reward.Kind, choice.Reward.Amount);
                if (choice.Label.Length > 60 || choice.Label.Contains('\n')) problems.Add($"{story.Id}: label is not one short line: {choice.Label}");
                bool ok = kind switch
                {
                    StoryRewardKind.Nothing or StoryRewardKind.CardPick or StoryRewardKind.Pack => n == 0,
                    StoryRewardKind.Gold => n == Math.Floor(n) && n >= 1 && n <= most,
                    StoryRewardKind.Xp => n == Math.Floor(n) && n >= 1 && n <= most,
                    StoryRewardKind.Heal => n > 0 && n <= RunEvents.RestHeal,
                    _ => false,                                              // a kind the run does not have
                };
                if (!ok) problems.Add($"{story.Id}: reward {kind} {n} is not a known reward");
            }
        }
        return problems;
    }

    private static Story Story(string id) => Stories.All.Single(s => s.Id == id);
    private static int SeedOf(string id) => Enumerable.Range(0, 5000).First(seed => Stories.For(seed).Id == id);
    private static MapNode Node(int level = 12, int id = 7) => Fx.Node(level, EventKind.Mystery, id);

    /// <summary>A run as numbers and lists (a Run is a record of references: two runs with the same lists are not "equal" to the record).</summary>
    private static string Shape(Run r) =>
        $"L{r.Level} xp{r.Xp} hp{r.Health} gold{r.Gold} at{r.At} done[{string.Join(",", r.Done)}] cards[{string.Join(",", r.Collection.OrderBy(k => k.Key).Select(k => $"{k.Key}x{k.Value}"))}]";

    // ---- the rules ----

    [Fact]
    public void Stories_ThreeChoices_RewardsKnown()
    {
        Assert.True(Stories.All.Count >= 10, $"{Stories.All.Count} stories");
        Assert.Empty(ProblemsOf(Stories.All));
        // Not vacuous: every kind of reward is used somewhere (so the known-kinds check has all of them to look at), and every story has its three choices counted.
        var rewards = Stories.All.SelectMany(s => s.Choices).Select(c => c.Reward.Kind).ToArray();
        Assert.Equal(Enum.GetValues<StoryRewardKind>().Order(), rewards.Distinct().Order());
        Assert.Equal(Stories.All.Count * 3, rewards.Length);

        // CONTROLS: each way to break a rule is found. (The same checker, a doctored story each time.)
        var good = Stories.All[0];
        Assert.Empty(ProblemsOf(new[] { good }));                                                                                        // a copy of a good story passes
        var fourth = new StoryChoice("A fourth way", "It happens.", StoryReward.None);
        Assert.NotEmpty(ProblemsOf(new[] { good with { Choices = good.Choices.Append(fourth).ToArray() } }));                            // 4 choices
        Assert.NotEmpty(ProblemsOf(new[] { good with { Choices = good.Choices.Take(2).ToArray() } }));                                   // 2 choices
        StoryChoice Swap(StoryReward reward) => good.Choices[0] with { Reward = reward };
        Story With(StoryChoice c) => good with { Choices = new[] { c, good.Choices[1], good.Choices[2] } };
        Assert.NotEmpty(ProblemsOf(new[] { With(Swap(new StoryReward((StoryRewardKind)99, 1))) }));                                      // a reward kind the run does not have
        Assert.NotEmpty(ProblemsOf(new[] { With(Swap(StoryReward.Gold(3))) }));                                                          // more gold than any duel pays
        Assert.NotEmpty(ProblemsOf(new[] { With(Swap(StoryReward.Gold(0))) }));                                                          // a gold choice that gives none
        Assert.NotEmpty(ProblemsOf(new[] { With(Swap(StoryReward.Xp(3))) }));                                                            // more XP than a duel pays
        Assert.NotEmpty(ProblemsOf(new[] { With(Swap(StoryReward.Heal(0.90m))) }));                                                      // more health than a campfire's
        Assert.NotEmpty(ProblemsOf(new[] { With(Swap(new StoryReward(StoryRewardKind.Pack, 5))) }));                                     // a pack of an unknown size
        Assert.NotEmpty(ProblemsOf(new[] { good with { Intro = good.Intro + " Malistaire waves." } }));                                  // a banned word in the story
        Assert.NotEmpty(ProblemsOf(new[] { With(good.Choices[0] with { Label = "Go to the Spiral" }) }));                                // ... in a label, in another case
        Assert.NotEmpty(ProblemsOf(new[] { good, good }));                                                                               // the same id twice
    }

    [Fact]
    public void Stories_AreOurOwn_AndTheBannedListIsReal()
    {
        // The list catches what it should: the game's own name in any spelling.
        Assert.Contains(Banned, b => "Wizard101".Contains(b, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(Banned, b => "the real game".Contains(b, StringComparison.OrdinalIgnoreCase));
        // Our world is in the texts (the Drudge's): at least some stories name the people the roguelike floor has.
        Assert.Contains(Stories.All, s => s.Intro.Contains("Grimble") || s.Intro.Contains("Spook") || s.Intro.Contains("Sphinx"));
    }

    // ---- which story ----

    [Fact]
    public void Story_SameSeedPicksTheSameStory_AndEveryStoryComesUp()
    {
        Assert.All(Enumerable.Range(-50, 3000), seed => Assert.Equal(Stories.For(seed).Id, Stories.For(seed).Id));
        // The seeds of real question marks (run, floor, node): every story turns up, none runs the others out.
        var picks = Enumerable.Range(0, 20000)
            .Select(i => Mystery.Roll(Fx.RunOf("storm", 50, seed: i / 40), Fx.Node(50, EventKind.Mystery, i % 40)))
            .Where(o => o.Kind == MysteryKind.Story).Select(o => Stories.For(o).Id).ToArray();
        Assert.True(picks.Length > 2000, $"{picks.Length} stories rolled");                           // 15% of 20000 = 3000
        var counts = picks.GroupBy(p => p).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(Stories.All.Select(s => s.Id).Order(), counts.Keys.Order());
        Assert.All(counts, kv => Assert.InRange(kv.Value, 120, 320));                                  // about 3000 / 14 = 214 each
        // CONTROL: another seed is allowed to pick another story, so the pick is a function of the seed and not a constant.
        Assert.True(Enumerable.Range(0, 100).Select(s => Stories.For(s).Id).Distinct().Count() > 5);
        // The story of a question mark is the one its seed picks; an outcome that is no story has none.
        var run = Fx.RunOf("storm", 12);
        var node = Enumerable.Range(0, 300).Select(i => Node(12, i)).First(n => Mystery.Roll(run, n).Kind == MysteryKind.Story);
        Assert.Equal(Stories.For(Mystery.Roll(run, node).StorySeed).Id, Stories.For(Mystery.Roll(run, node)).Id);
        Assert.Throws<ArgumentException>(() => Stories.For(new MysteryOutcome(MysteryKind.Ambush)));
    }

    // ---- a choice ----

    [Fact]
    public void Resolve_Gold_IsTheEnemiesGoldOfTheNodesLevel_AndNothingElse()
    {
        var run = Fx.RunOf("storm", 12, health: 100, gold: 5, xp: 3);
        var node = Node(12, id: 7);
        // "doormat" choice 0 is one enemy's gold: 10 + 12 = 22. "bunnybank" choice 0 is two enemies': 44.
        var one = Stories.Resolve(run, node, Real, SeedOf("doormat"), 0);
        Assert.Equal(5 + 22, one.Step.Run.Gold);
        Assert.Contains("22 gold", one.Words);
        Assert.Equal(5 + 44, Stories.Resolve(run, node, Real, SeedOf("bunnybank"), 0).Step.Run.Gold);
        // Only the gold and the node change: not health, XP, level, cards; the node is finished; no card reward, the run goes on.
        Assert.Equal("L12 xp3 hp100 gold27 at7 done[7] cards[]", Shape(one.Step.Run));
        Assert.False(one.Step.OffersReward);
        Assert.False(one.Step.RunOver);
        // Level 50 pays more (10 + 50 = 60), so the node's level is what counts, and a lower one pays less (10 + 1 = 11).
        Assert.Equal(60, Stories.Resolve(run with { Level = 50 }, Node(50), Real, SeedOf("doormat"), 0).Step.Run.Gold - 5);
        Assert.Equal(11, Stories.Resolve(run with { Level = 1 }, Node(1), Real, SeedOf("doormat"), 0).Step.Run.Gold - 5);
        // CONTROL: the choice that gives nothing leaves gold as it was.
        Assert.Equal(5, Stories.Resolve(run, node, Real, SeedOf("doormat"), 2).Step.Run.Gold);
    }

    [Fact]
    public void Resolve_Nothing_OnlyFinishesTheNode()
    {
        var run = Fx.RunOf("storm", 12, health: 100, gold: 5, xp: 3);
        var node = Node(12, id: 7);
        foreach (var story in Stories.All)
            for (int i = 0; i < 3; i++)
            {
                if (story.Choices[i].Reward.Kind != StoryRewardKind.Nothing) continue;
                var result = Stories.Resolve(run, node, Real, SeedOf(story.Id), i);
                Assert.Equal("L12 xp3 hp100 gold5 at7 done[7] cards[]", Shape(result.Step.Run));
                Assert.Equal(story.Choices[i].Result, result.Words);
                Assert.False(result.Step.OffersReward);
                Assert.Empty(result.Cards);
            }
        // CONTROL: a choice that does give something does change the run (so the line above is not true of everything).
        Assert.NotEqual("L12 xp3 hp100 gold5 at7 done[7] cards[]", Shape(Stories.Resolve(run, node, Real, SeedOf("doormat"), 0).Step.Run));
    }

    [Fact]
    public void Resolve_Heal_IsAShareOfTheMaximum_NeverAboveIt()
    {
        // Storm level 12: the maximum is WizardLevels.Exact. 30% of it, rounded away from zero, is added to 100.
        var run = Fx.RunOf("storm", 12, health: 100);
        int max = WizardLevels.Exact("storm", 12).Health;
        int third = (int)Math.Round(max * 0.30m, MidpointRounding.AwayFromZero);
        var healed = Stories.Resolve(run, Node(), Real, SeedOf("doormat"), 1);
        Assert.Equal(100 + third, healed.Step.Run.Health);
        Assert.Contains($"{third} health", healed.Words);
        // "pickpocket" choice 2 is 60%, the same as a campfire's rest, and the same code: Rest of the same run gives the same health.
        Assert.Equal(RunEvents.Rest(run, Node()).Run.Health, Stories.Resolve(run, Node(), Real, SeedOf("pickpocket"), 2).Step.Run.Health);
        // Capped: nearly full health stays at the maximum; full health changes nothing and says so.
        Assert.Equal(max, Stories.Resolve(Fx.RunOf("storm", 12, health: max - 3), Node(), Real, SeedOf("doormat"), 1).Step.Run.Health);
        var full = Stories.Resolve(Fx.RunOf("storm", 12, health: max), Node(), Real, SeedOf("doormat"), 1);
        Assert.Equal(max, full.Step.Run.Health);
        Assert.Contains("not hurt", full.Words);
        // CONTROL: 30% is less than 60%: the two choices do not give the same.
        Assert.True(Stories.Resolve(run, Node(), Real, SeedOf("pickpocket"), 2).Step.Run.Health > healed.Step.Run.Health);
    }

    [Fact]
    public void Resolve_Xp_IsOneEnemysXp_WithTheLevelsItReaches()
    {
        // Storm level 1, health 400: one enemy's XP is 170 (3.8 x 45 = 171, to the nearest 5). 45 pays level 2, 115 more pays level 3: 170 - 45 - 115 = 10 is left.
        // The levels reached are in the step, one card offer each.
        var run = Fx.RunOf("storm", 1, health: 400);
        var node = Node(1);
        Assert.Equal(170, Runs.FormulaXp(RoguelikeKind.Regular, 1));
        var result = Stories.Resolve(run, node, Real, SeedOf("kettles"), 0);
        Assert.Equal(new[] { 2, 3 }, result.Step.LevelsReached);
        Assert.Equal((3, 10L), (result.Step.Run.Level, result.Step.Run.Xp));
        Assert.Equal(RunLevels.Gain(RunEvents.Finished(run, node), 170).Run.Health, result.Step.Run.Health);   // the health share is kept, as in every other gain
        Assert.Contains("170 XP", result.Words);
        Assert.Contains("level 3", result.Words);
        Assert.False(result.Step.OffersReward);
        // A level 12 wizard with no XP: the same choice is one enemy's XP at that level, and it is what Gain makes of it.
        var low = Stories.Resolve(Fx.RunOf("storm", 12, health: 100), Node(12), Real, SeedOf("kettles"), 0);
        var (expected, _) = RunLevels.Gain(RunEvents.Finished(Fx.RunOf("storm", 12, health: 100), Node(12)), Runs.FormulaXp(RoguelikeKind.Regular, 12));
        Assert.Equal(Shape(expected), Shape(low.Step.Run));
        // CONTROL: the choice that gives nothing gains no XP and reaches no level.
        var none = Stories.Resolve(run, node, Real, SeedOf("kettles"), 1);
        Assert.Equal((1, 0L), (none.Step.Run.Level, none.Step.Run.Xp));
        Assert.Empty(none.Step.LevelsReached);
    }

    [Fact]
    public void Resolve_CardReward_IsOfferedByTheStep_ThePackIsKept()
    {
        var run = Fx.RunOf("storm", 12, health: 100);
        var node = Node(12, id: 9);
        // "receipt" choice 1: a card reward, as after a win; the window shows it. Nothing is in the collection yet, the node is finished.
        var card = Stories.Resolve(run, node, Real, SeedOf("receipt"), 1);
        Assert.True(card.Step.OffersReward);
        Assert.Empty(card.Step.Run.Collection);
        Assert.Equal(new[] { 9 }, card.Step.Run.Done);
        Assert.Empty(card.Cards);
        // The reward is the win's own, rolled for this node: the pick the window would show is a real one (cards at or below level 12 of the storm school or universal).
        var offers = RunRewards.For(node, card.Step, Real);
        Assert.Single(offers);
        Assert.NotEmpty(offers[0].Cards);
        Assert.All(offers[0].Cards, c => Assert.True(c.Level <= 12));

        // "pirate" choice 0: a pack of 5, all kept, at the level (the same pack Rewards.Pack gives for this run and node), and the same every time.
        var pack = Stories.Resolve(run, node, Real, SeedOf("pirate"), 0);
        Assert.Equal(Rewards.PackSize, pack.Cards.Count);
        Assert.Equal(Rewards.PackSize, pack.Step.Run.Collection.Values.Sum());
        Assert.Equal(pack.Cards.Select(c => c.Id).Order(), pack.Step.Run.Collection.SelectMany(kv => Enumerable.Repeat(kv.Key, kv.Value)).Order());
        Assert.All(pack.Cards, c => Assert.True(c.Level <= 12));
        Assert.Equal(Rewards.Pack(run, Real, RunSeeds.For(run.Seed, run.Arc, 9, "story-pack")).Select(c => c.Id), pack.Cards.Select(c => c.Id));
        Assert.Equal(pack.Cards.Select(c => c.Id), Stories.Resolve(run, node, Real, SeedOf("pirate"), 0).Cards.Select(c => c.Id));
        Assert.False(pack.Step.OffersReward);
        Assert.Contains("cards join your collection", pack.Words);
        // CONTROL: another choice of the same story gives no card.
        Assert.Empty(Stories.Resolve(run, node, Real, SeedOf("pirate"), 1).Step.Run.Collection);
    }

    [Fact]
    public void Resolve_EveryChoiceOfEveryStory_FinishesTheNodeAndSaysWhatHappened()
    {
        foreach (var (school, level) in new[] { ("fire", 1), ("storm", 12), ("death", 50), ("balance", 180) })
            foreach (var story in Stories.All)
                for (int i = 0; i < story.Choices.Count; i++)
                {
                    var run = Fx.RunOf(school, level, health: 50);
                    var result = Stories.Resolve(run, Node(level, id: 4), Real, SeedOf(story.Id), i);
                    string at = $"{story.Id}/{i}/{school}{level}";
                    Assert.True(result.Step.Run.Done.Contains(4), at);
                    Assert.Equal(4, result.Step.Run.At);
                    Assert.False(result.Step.RunOver, at);
                    Assert.StartsWith(story.Choices[i].Result, result.Words);
                    Assert.True(result.Step.Run.Gold >= 0 && result.Step.Run.Health >= 1, at);
                }
        // CONTROL: a choice that does not exist is refused, not guessed.
        var plain = Fx.RunOf("storm", 12);
        Assert.Throws<ArgumentOutOfRangeException>(() => Stories.Resolve(plain, Node(), Real, SeedOf("doormat"), 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => Stories.Resolve(plain, Node(), Real, SeedOf("doormat"), -1));
    }
}
