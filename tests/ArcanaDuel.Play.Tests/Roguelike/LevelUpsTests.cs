using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [E10] The website's level-up settings (<c>levelUps</c> in the pool file): a card pick only every N levels, and a share of the new maximum health back with each level.
/// Every number is worked by hand from the level chart (fire health 415, 437, 459, 481, 503 at levels 1 to 5; XP to the next level 45, 115, 205, 340, 495 at levels 1 to 5), never read back
/// from the code. Pool files are built in strings with <see cref="RunPools.Parse"/>: nothing here touches the disk, least of all the player's live pool file.
/// </summary>
public class LevelUpsTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static string File(string levelUps) =>
        "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":{\"universal\":{},\"pools\":{}},\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}}"
        + (levelUps.Length == 0 ? "" : ",\"levelUps\":" + levelUps) + "}";

    private static LevelUps Read(string levelUps) => RunPools.Parse(File(levelUps))!.LevelUps;

    private static StepResult StepOf(Run run, IReadOnlyList<int> levels) => new(run, RunOver: false, OffersReward: false) { LevelsReached = levels };

    private static int[] Levels(IEnumerable<RewardOffer> offers) => offers.Select(o => o.ForLevel!.Value).ToArray();

    // ============================================================ the reward: a pick only at levels that divide by N ============================================================

    [Fact]
    public void Every1_IsTodaysRule_AndTheSameCardsAsWithNoSetting()
    {
        // Fire, level 1, 705 XP = 45 + 115 + 205 + 340: levels 2, 3, 4 and 5 are reached with nothing held.
        var gained = RunLevels.Gain(Fx.RunOf("fire", 1, health: 415), 705);
        Assert.Equal(new[] { 2, 3, 4, 5 }, gained.LevelsReached);
        Assert.Equal((5, 0L), (gained.Run.Level, gained.Run.Xp));
        var node = Fx.Node(3);
        var step = StepOf(gained.Run, gained.LevelsReached);

        var today = RunRewards.For(node, step, Pack);
        var explicitOne = RunRewards.For(node, step, Pack, new LevelUps(1, 0));
        var builtIn = RunRewards.For(node, step, Pack, LevelUps.BuiltIn);
        Assert.Equal(new[] { 2, 3, 4, 5 }, Levels(today));
        Assert.Equal(Levels(today), Levels(explicitOne));
        Assert.Equal(Levels(today), Levels(builtIn));
        for (int i = 0; i < today.Count; i++)
        {
            Assert.NotEmpty(today[i].Cards);
            Assert.Equal(Fx.Ids(today[i].Cards), Fx.Ids(explicitOne[i].Cards));
            Assert.Equal(Fx.Ids(today[i].Cards), Fx.Ids(builtIn[i].Cards));
        }
        // CONTROL: this run does reach several levels, so "one pick for each" is a real count here (a run reaching none would prove nothing).
        Assert.True(gained.LevelsReached.Count >= 2);
    }

    [Fact]
    public void Every2_OffersPicksOnlyAtEvenLevels_Every3OnlyAtMultiplesOf3()
    {
        var gained = RunLevels.Gain(Fx.RunOf("fire", 1, health: 415), 705);   // levels 2, 3, 4, 5
        var node = Fx.Node(3);
        var step = StepOf(gained.Run, gained.LevelsReached);

        Assert.Equal(new[] { 2, 4 }, Levels(RunRewards.For(node, step, Pack, new LevelUps(2, 0))));      // 2 and 4 divide by 2; 3 and 5 do not
        Assert.Equal(new[] { 3 }, Levels(RunRewards.For(node, step, Pack, new LevelUps(3, 0))));         // only 3 divides by 3 (6 is not reached)
        Assert.Equal(new[] { 4 }, Levels(RunRewards.For(node, step, Pack, new LevelUps(4, 0))));
        Assert.Equal(new[] { 5 }, Levels(RunRewards.For(node, step, Pack, new LevelUps(5, 0))));
        Assert.Empty(RunRewards.For(node, step, Pack, new LevelUps(6, 0)));                               // none of 2 to 5 divides by 6

        // The levels reached themselves are NOT filtered: health, "you reach level 5" and the chest's top level all still see 2, 3, 4, 5.
        Assert.Equal(new[] { 2, 3, 4, 5 }, step.LevelsReached);

        // CONTROL: with every level (N = 1) the same step offers all four, so the filter above really removed levels 3 and 5 for N = 2.
        Assert.Equal(4, RunRewards.For(node, step, Pack, new LevelUps(1, 0)).Count);
        Assert.DoesNotContain(3, Levels(RunRewards.For(node, step, Pack, new LevelUps(2, 0))));
    }

    [Fact]
    public void TheRemainingPicks_KeepTheirOwnSeed_SoTheyAreTheSameCardsAsWithEveryLevel()
    {
        var gained = RunLevels.Gain(Fx.RunOf("fire", 1, health: 415), 705);
        var node = Fx.Node(3);
        var step = StepOf(gained.Run, gained.LevelsReached);
        var all = RunRewards.For(node, step, Pack).ToDictionary(o => o.ForLevel!.Value, o => Fx.Ids(o.Cards).ToArray());
        var evens = RunRewards.For(node, step, Pack, new LevelUps(2, 0));
        Assert.Equal(2, evens.Count);
        foreach (var offer in evens)
            Assert.Equal(all[offer.ForLevel!.Value], Fx.Ids(offer.Cards).ToArray());       // level 4's pick under N = 2 is level 4's pick under N = 1: not renumbered
        // CONTROL: level 2 and level 4 draw different seeds, so their cards are not simply one list repeated (a renumbered seed would make a level take another's cards).
        Assert.NotEqual(all[2], all[4]);
    }

    [Fact]
    public void AJumpOfSeveralLevelsAtOnce_GivesOnePickForEachLevelThatCounts()
    {
        // Fire, level 2, 660 XP = 115 (to level 3) + 205 (to level 4) + 340 (to level 5): levels 3, 4, 5 in one Gain.
        var gained = RunLevels.Gain(Fx.RunOf("fire", 2, health: 437), 660);
        Assert.Equal(new[] { 3, 4, 5 }, gained.LevelsReached);
        Assert.Equal((5, 0L), (gained.Run.Level, gained.Run.Xp));
        var node = Fx.Node(3);
        var step = StepOf(gained.Run, gained.LevelsReached);

        Assert.Equal(new[] { 3, 4, 5 }, Levels(RunRewards.For(node, step, Pack)));                         // every level: three picks
        Assert.Equal(new[] { 4 }, Levels(RunRewards.For(node, step, Pack, new LevelUps(2, 0))));           // even levels: just 4
        Assert.Equal(new[] { 3 }, Levels(RunRewards.For(node, step, Pack, new LevelUps(3, 0))));           // multiples of 3: just 3
        Assert.Equal(new[] { 3, 4, 5 }, Levels(RunRewards.For(node, step, Pack, new LevelUps(1, 0))));
        // CONTROL: 5 divides by 5 and by nothing else in the jump.
        Assert.Equal(new[] { 5 }, Levels(RunRewards.For(node, step, Pack, new LevelUps(5, 0))));
    }

    [Fact]
    public void AWinsOwnPick_IsNotAffectedByRewardEvery()
    {
        // The win's card pick (ForLevel null) is no level-up pick: with N = 3 it stays, and a level-up pick that does not divide is dropped.
        var gained = RunLevels.Gain(Fx.RunOf("fire", 1, health: 415), 45);       // level 2 only
        var node = Fx.Node(3);
        var step = new StepResult(gained.Run, RunOver: false, OffersReward: true) { LevelsReached = gained.LevelsReached };
        var offers = RunRewards.For(node, step, Pack, new LevelUps(3, 0));
        var win = Assert.Single(offers);
        Assert.Null(win.ForLevel);
        // CONTROL: with every level the same step has the win's pick and level 2's pick.
        Assert.Equal(new int?[] { null, 2 }, RunRewards.For(node, step, Pack).Select(o => o.ForLevel).ToArray());
    }

    [Fact]
    public void LevelUpPickCount_IsTheSameCountThatForOffers()
    {
        var levels = new[] { 2, 3, 4, 5 };
        Assert.Equal(4, RunRewards.LevelUpPickCount(levels));                       // null = built-in = every level
        Assert.Equal(4, RunRewards.LevelUpPickCount(levels, LevelUps.BuiltIn));
        Assert.Equal(2, RunRewards.LevelUpPickCount(levels, new LevelUps(2, 0)));   // 2, 4
        Assert.Equal(1, RunRewards.LevelUpPickCount(levels, new LevelUps(3, 0)));   // 3
        Assert.Equal(0, RunRewards.LevelUpPickCount(levels, new LevelUps(6, 0)));
        Assert.Equal(0, RunRewards.LevelUpPickCount(Array.Empty<int>(), new LevelUps(2, 0)));
        // CONTROL: the count equals the number of level offers For makes, for every N from 1 to 6.
        var gained = RunLevels.Gain(Fx.RunOf("fire", 1, health: 415), 705);
        for (int n = 1; n <= 6; n++)
        {
            var lu = new LevelUps(n, 0);
            Assert.Equal(RunRewards.For(Fx.Node(3), StepOf(gained.Run, gained.LevelsReached), Pack, lu).Count, RunRewards.LevelUpPickCount(gained.LevelsReached, lu));
        }
    }

    // ============================================================ the health: a share of the new maximum back with each level ============================================================

    [Fact]
    public void HealPercent_AddsThatShareOfTheNewMaximum_OnTopOfTheKeptShare()
    {
        // Fire level 1 -> 2 with 45 XP, health 100 of 415. Kept share: (2 x 100 x 437 + 415) / (2 x 415) = 87815 / 830 = 105.8 -> 105 (whole-number division).
        Assert.Equal(105, RunLevels.Gain(Fx.RunOf("fire", 1, health: 100), 45).Run.Health);                       // today, 0%
        // 10% of the new maximum 437 = 43.7 -> 44: 105 + 44 = 149.
        Assert.Equal(149, RunLevels.Gain(Fx.RunOf("fire", 1, health: 100), 45, levelUps: new LevelUps(1, 10)).Run.Health);
        // 50% of 437 = 218.5, a half: rounds away from zero to 219 (banker's rounding would give 218): 105 + 219 = 324.
        Assert.Equal(324, RunLevels.Gain(Fx.RunOf("fire", 1, health: 100), 45, levelUps: new LevelUps(1, 50)).Run.Health);
        // The reward setting has no say in health: N = 7 with 10% heals exactly the same.
        Assert.Equal(149, RunLevels.Gain(Fx.RunOf("fire", 1, health: 100), 45, levelUps: new LevelUps(7, 10)).Run.Health);
    }

    [Fact]
    public void HealPercent_IsPaidAfterEachLevelOfAJump_OnTheMaximumOfThatLevel()
    {
        // Fire level 1, health 100, 160 XP = 45 + 115: levels 2 and 3, 10%.
        //  level 2: kept share 105 (above), + 10% of 437 = 44 -> 149.
        //  level 3: kept share (2 x 149 x 459 + 437) / (2 x 437) = 137219 / 874 = 157.0 -> 157, + 10% of 459 = 45.9 -> 46 -> 203.
        var healed = RunLevels.Gain(Fx.RunOf("fire", 1, health: 100), 160, levelUps: new LevelUps(1, 10));
        Assert.Equal(new[] { 2, 3 }, healed.LevelsReached);
        Assert.Equal(203, healed.Run.Health);
        // CONTROL: today (0%): level 2 keeps 105; level 3 keeps (2 x 105 x 459 + 437) / 874 = 96827 / 874 = 110.8 -> 110.
        Assert.Equal(110, RunLevels.Gain(Fx.RunOf("fire", 1, health: 100), 160).Run.Health);
        // A heal once at the end (10% of 459 = 46 on 110 = 156) would be a different number: the heal is per level.
        Assert.NotEqual(156, healed.Run.Health);
    }

    [Fact]
    public void HealPercent_UsesTheGearsHealthInTheNewMaximum()
    {
        // Fire level 1 -> 2 wearing +50 health: maximums 465 and 487. Kept share (2 x 100 x 487 + 465) / (2 x 465) = 97865 / 930 = 105.2 -> 105. 10% of 487 = 48.7 -> 49: 154.
        var run = Fx.RunOf("fire", 1, health: 100) with { GearHealth = 50 };
        Assert.Equal(105, RunLevels.Gain(run, 45).Run.Health);
        Assert.Equal(154, RunLevels.Gain(run, 45, levelUps: new LevelUps(1, 10)).Run.Health);
        // CONTROL: the same heal without gear is 149 (10% of 437), so the gear's 50 really entered the maximum.
        Assert.Equal(149, RunLevels.Gain(Fx.RunOf("fire", 1, health: 100), 45, levelUps: new LevelUps(1, 10)).Run.Health);
    }

    [Fact]
    public void HealPercent_NeverGoesAboveTheNewMaximum()
    {
        // Fire level 1 at full 415 -> level 2: kept share is the full 437. Even 10% (44) and 100% (437) cannot pass 437.
        Assert.Equal(437, RunLevels.Gain(Fx.RunOf("fire", 1, health: 415), 45).Run.Health);
        Assert.Equal(437, RunLevels.Gain(Fx.RunOf("fire", 1, health: 415), 45, levelUps: new LevelUps(1, 10)).Run.Health);
        Assert.Equal(437, RunLevels.Gain(Fx.RunOf("fire", 1, health: 415), 45, levelUps: new LevelUps(1, 100)).Run.Health);
        // A wound that 100% more than covers: 1 health -> kept share (2 x 1 x 437 + 415) / 830 = 1289 / 830 = 1.55 -> 1; 100% of 437 = 437 -> capped at 437 (not 438).
        Assert.Equal(437, RunLevels.Gain(Fx.RunOf("fire", 1, health: 1), 45, levelUps: new LevelUps(1, 100)).Run.Health);
        // CONTROL: the cap is only the maximum, not a clamp to something lower: 100 -> 105 -> 149 stays well under 437.
        Assert.True(RunLevels.Gain(Fx.RunOf("fire", 1, health: 100), 45, levelUps: new LevelUps(1, 10)).Run.Health < 437);
    }

    [Fact]
    public void ZeroPercent_AndNull_AreByteIdenticalToToday_AndNoLevelMeansNoHeal()
    {
        var run = Fx.RunOf("storm", 6, health: 300, xp: 10, gold: 77) with { GearHealth = 25 };
        var today = RunLevels.Gain(run, 2000);
        Assert.True(today.LevelsReached.Count >= 2);                                                // CONTROL: a jump of several levels, so a stray heal would show
        var zero = RunLevels.Gain(run, 2000, levelUps: new LevelUps(1, 0));
        var zeroWithOther = RunLevels.Gain(run, 2000, levelUps: new LevelUps(4, 0));                // the reward setting never touches health or levels
        var builtIn = RunLevels.Gain(run, 2000, levelUps: LevelUps.BuiltIn);
        foreach (var other in new[] { zero, zeroWithOther, builtIn })
        {
            Assert.Equal(today.Run, other.Run);
            Assert.Equal(today.LevelsReached, other.LevelsReached);
        }
        // CONTROL: 20% does change it, so the equality above is not an accident of a heal that cannot happen.
        Assert.NotEqual(today.Run.Health, RunLevels.Gain(run, 2000, levelUps: new LevelUps(1, 20)).Run.Health);
        // No level reached = no heal: 44 XP at level 1 is one short of 45, health untouched even at 100%.
        var none = RunLevels.Gain(Fx.RunOf("fire", 1, health: 100), 44, levelUps: new LevelUps(1, 100));
        Assert.Empty(none.LevelsReached);
        Assert.Equal(100, none.Run.Health);
    }

    [Fact]
    public void TheSharedEventMethods_PassTheSettingsOn_AndNullPlaysAsToday()
    {
        // Fire level 1, health 100, 45 XP at the level-1 campfire... Strengthen gives 2 x elite XP: elite XP 23 -> 46 XP = level 2 (45) and 1 held.
        var node = Fx.Node(1, EventKind.Campfire, 4);
        var run = Fx.RunOf("fire", 1, health: 100);
        var plain = RunEvents.Strengthen(run, node, 23);
        var healed = RunEvents.Strengthen(run, node, 23, new LevelUps(1, 10));
        Assert.Equal((2, 1L, 105), (plain.Run.Level, plain.Run.Xp, plain.Run.Health));
        Assert.Equal((2, 1L, 149), (healed.Run.Level, healed.Run.Xp, healed.Run.Health));
        Assert.Equal(new[] { 2 }, healed.LevelsReached);                                           // the levels reached are never filtered
        var viaNull = RunEvents.Strengthen(run, node, 23, null);
        Assert.Equal((plain.Run.Level, plain.Run.Xp, plain.Run.Health, plain.Run.At), (viaNull.Run.Level, viaNull.Run.Xp, viaNull.Run.Health, viaNull.Run.At));

        // A chest at a level-1 node pays 51 XP (30% of 170): level 2 and 6 held -> same two numbers.
        var chestNode = Fx.Node(1, EventKind.Treasure, 6);
        var chestPlain = RunEvents.Chest(run, chestNode, Pack);
        var chestHealed = RunEvents.Chest(run, chestNode, Pack, new LevelUps(1, 10));
        Assert.Equal((2, 6L, 105), (chestPlain.Step.Run.Level, chestPlain.Step.Run.Xp, chestPlain.Step.Run.Health));
        Assert.Equal((2, 6L, 149), (chestHealed.Step.Run.Level, chestHealed.Step.Run.Xp, chestHealed.Step.Run.Health));
        Assert.Equal(chestPlain.GearPicks, chestHealed.GearPicks);                                  // the settings never reach the gear dice

        // A won duel (event 20 + enemies 25 = 45 XP): level 2.
        var win = LevelUpsOver(0);
        var duelPlain = RunEvents.AfterDuel(run, Fx.Node(1), win, 20, new long[] { 25 }, healthLeft: 100);
        var duelHealed = RunEvents.AfterDuel(run, Fx.Node(1), win, 20, new long[] { 25 }, healthLeft: 100, levelUps: new LevelUps(1, 10));
        Assert.Equal((2, 105), (duelPlain.Run.Level, duelPlain.Run.Health));
        Assert.Equal((2, 149), (duelHealed.Run.Level, duelHealed.Run.Health));
        Assert.Equal(duelPlain.Run.Gold, duelHealed.Run.Gold);
    }

    private static DuelStep.DuelOver LevelUpsOver(int? winner) => RunLevelsTests.Over(winner, fled: false);

    // ============================================================ the file: read, defaults, normalised ============================================================

    [Fact]
    public void ALevelUpsObject_IsRead()
    {
        var lu = Read("{\"rewardEvery\":3,\"healPercent\":25}");
        Assert.Equal(new LevelUps(3, 25), lu);
        Assert.Equal(3, lu.RewardEvery);
        Assert.Equal(25, lu.HealPercent);
        // JSON may write a whole number with a point; it is still 2.
        Assert.Equal(new LevelUps(2, 40), Read("{\"rewardEvery\":2.0,\"healPercent\":40.0}"));
    }

    [Fact]
    public void AMissingLevelUps_IsTheBuiltIn_AndARunIsByteIdenticalToNoFile()
    {
        var missing = RunPools.Parse(File(""))!;
        Assert.Equal(LevelUps.BuiltIn, missing.LevelUps);
        Assert.Equal(new LevelUps(1, 0), missing.LevelUps);
        // The same two bad shapes: not an object, and an empty object.
        Assert.Equal(LevelUps.BuiltIn, Read("5"));
        Assert.Equal(LevelUps.BuiltIn, Read("\"x\""));
        Assert.Equal(LevelUps.BuiltIn, Read("null"));
        Assert.Equal(LevelUps.BuiltIn, Read("{}"));

        // A run played with the file's (missing) setting is the run played with no file at all: same seed, same XP, field for field, and the same offers.
        var start = Fx.RunOf("fire", 1, health: 100, seed: 21);
        var noFile = RunLevels.Gain(start, 705);
        var withFile = RunLevels.Gain(start, 705, levelUps: missing.LevelUps);
        Assert.Equal(noFile.Run, withFile.Run);
        Assert.Equal(noFile.LevelsReached, withFile.LevelsReached);
        var node = Fx.Node(3);
        var offersNoFile = RunRewards.For(node, StepOf(noFile.Run, noFile.LevelsReached), Pack);
        var offersFile = RunRewards.For(node, StepOf(withFile.Run, withFile.LevelsReached), Pack, missing.LevelUps);
        Assert.Equal(Levels(offersNoFile), Levels(offersFile));
        for (int i = 0; i < offersNoFile.Count; i++) Assert.Equal(Fx.Ids(offersNoFile[i].Cards), Fx.Ids(offersFile[i].Cards));
        // CONTROL: a file that DOES set it changes the same run, so the equality above is a real finding.
        Assert.NotEqual(noFile.Run.Health, RunLevels.Gain(start, 705, levelUps: Read("{\"healPercent\":10}")).Run.Health);
    }

    [Fact]
    public void AMissingOrBadSubKey_KeepsTheBuiltInValueOfThatField()
    {
        Assert.Equal(new LevelUps(1, 30), Read("{\"healPercent\":30}"));                // no rewardEvery
        Assert.Equal(new LevelUps(4, 0), Read("{\"rewardEvery\":4}"));                   // no healPercent
        Assert.Equal(new LevelUps(4, 0), Read("{\"rewardEvery\":4,\"healPercent\":\"lots\"}"));   // text where a number belongs
        Assert.Equal(new LevelUps(1, 30), Read("{\"rewardEvery\":null,\"healPercent\":30}"));
        Assert.Equal(new LevelUps(1, 0), Read("{\"rewardEvery\":\"2\",\"healPercent\":true}"));
        Assert.Equal(new LevelUps(1, 0), Read("{\"rewardEvery\":1e99,\"healPercent\":-1e99}"));          // too big for a whole number: ignored, not wrapped
    }

    [Fact]
    public void TheValuesAreNormalised()
    {
        // rewardEvery below 1 is 1; healPercent is held between 0 and 100.
        Assert.Equal(1, Read("{\"rewardEvery\":0}").RewardEvery);
        Assert.Equal(1, Read("{\"rewardEvery\":-4}").RewardEvery);
        Assert.Equal(7, Read("{\"rewardEvery\":7}").RewardEvery);
        Assert.Equal(100, Read("{\"healPercent\":150}").HealPercent);
        Assert.Equal(100, Read("{\"healPercent\":100}").HealPercent);
        Assert.Equal(0, Read("{\"healPercent\":-5}").HealPercent);
        Assert.Equal(55, Read("{\"healPercent\":55}").HealPercent);
        // The same rule as a function, and the built-in is itself normal.
        Assert.Equal(new LevelUps(1, 100), LevelUps.Normalized(-9, 101));
        Assert.Equal(new LevelUps(2, 0), LevelUps.Normalized(2, -1));
        Assert.Equal(LevelUps.BuiltIn, LevelUps.Normalized(LevelUps.BuiltIn.RewardEvery, LevelUps.BuiltIn.HealPercent));
        // CONTROL: a normal value is not touched (a clamp that always returned 1 / 0 would fail here).
        Assert.Equal(new LevelUps(9, 99), LevelUps.Normalized(9, 99));
    }

    // ============================================================ solo reads the file, online never does ============================================================

    [Fact]
    public void WithNoSettingPassed_EveryCallIsTheBuiltIn_EvenWhenAFileWithOtherSettingsExists()
    {
        // A file that sets every 2 levels and 50% exists (built in a string; the live file is never written).
        var pools = RunPools.Parse(File("{\"rewardEvery\":2,\"healPercent\":50}"))!;
        Assert.Equal(new LevelUps(2, 50), pools.LevelUps);
        var start = Fx.RunOf("fire", 1, health: 100);
        var node = Fx.Node(3);

        // ONLINE: the shared code is called with no setting (RogueSession passes none): built-in, as if the file did not exist.
        var online = RunLevels.Gain(start, 705);
        Assert.Equal(RunLevels.Gain(start, 705, levelUps: LevelUps.BuiltIn).Run, online.Run);
        Assert.Equal(new[] { 2, 3, 4, 5 }, Levels(RunRewards.For(node, StepOf(online.Run, online.LevelsReached), Pack)));

        // SOLO: the same calls with the file's setting differ in both health and picks.
        var solo = RunLevels.Gain(start, 705, levelUps: pools.LevelUps);
        Assert.NotEqual(online.Run.Health, solo.Run.Health);
        Assert.Equal(new[] { 2, 4 }, Levels(RunRewards.For(node, StepOf(solo.Run, solo.LevelsReached), Pack, pools.LevelUps)));
        Assert.Equal(online.LevelsReached, solo.LevelsReached);                         // the levels themselves are the same either way
    }

    [Fact]
    public void ThePackDecidesWhoReadsTheFile_ThePlainPackGivesBuiltIn_ThePoolsPackGivesTheFile()
    {
        // The screens read RunPools.Of(pack)?.LevelUps ?? LevelUps.BuiltIn. The solo run's pack has the pools applied; the online lobby's pack never does.
        var pools = RunPools.Parse(File("{\"rewardEvery\":3,\"healPercent\":20}"))!;
        var solo = RunPools.Apply(Pack with { }, pools);       // a COPY: Apply with nothing to merge returns the pack it was given, and the shared StarterPack must never carry pools
        Assert.Equal(new LevelUps(3, 20), RunPools.Of(solo)?.LevelUps ?? LevelUps.BuiltIn);
        Assert.Equal(LevelUps.BuiltIn, RunPools.Of(Pack)?.LevelUps ?? LevelUps.BuiltIn);          // the built-in pack (online) carries none
        // CONTROL: the plain pack is still the same object and still carries no pools after the solo pack was made from it.
        Assert.Null(RunPools.Of(Pack));
        Assert.NotNull(RunPools.Of(solo));
    }
}
