using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>[user 2026-12-22] The purple potion of a run: one full bottle at the start, one more after each floor, four at most. A full one fills health and mana between fights. An empty one is filled at a bazaar for
/// 60 + 3 x level gold, or at a campfire instead of resting or strengthening. It took the place of the two potions of the bazaar.</summary>
public sealed class PurplePotionTests : IDisposable
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "run-potion-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); }

    private static Run Hurt(int bottles = 1, int full = 1, int gold = 5000) => Runs.New(5, "fire", 1, Pack) with { Level = 10, Health = 50, Mana = 3, Gold = gold, Bottles = bottles, FullBottles = full };

    [Fact]
    public void A_run_starts_with_one_full_bottle()
    {
        var run = Runs.New(5, "fire", 1, Pack);
        Assert.Equal((1, 1), (run.Bottles, run.FullBottles));
    }

    [Fact]
    public void A_drink_fills_health_and_mana_and_empties_one_bottle()
    {
        var run = Hurt(bottles: 3, full: 2);
        var then = RunPotion.Drink(run, Pack);
        Assert.Equal((RunGear.MaxHealth(run), null, 3, 1, run.Gold), (then.Health, then.Mana, then.Bottles, then.FullBottles, then.Gold));
        Assert.Null(RunPotion.WhyNot(run, Pack));
        // Only one of the two missing is enough.
        Assert.Null(RunPotion.WhyNot(run with { Mana = null }, Pack));
        Assert.Null(RunPotion.WhyNot(run with { Health = RunGear.MaxHealth(run) }, Pack));
    }

    [Fact]
    public void No_bottle_is_wasted_or_drunk_empty()
    {
        var well = Hurt() with { Health = RunGear.MaxHealth(Hurt()), Mana = null };
        Assert.Same(well, RunPotion.Drink(well, Pack));
        Assert.Equal("Your health and mana are full.", RunPotion.WhyNot(well, Pack));
        Assert.Equal("Your health is full.", RunPotion.WhyNot(well with { ManaOff = true }, Pack));
        var empty = Hurt(bottles: 2, full: 0);
        Assert.Same(empty, RunPotion.Drink(empty, Pack));
        Assert.Equal("Your bottles are empty. Fill them at a bazaar or a campfire.", RunPotion.WhyNot(empty, Pack));
        Assert.Equal("Your bottle is empty. Fill it at a bazaar or a campfire.", RunPotion.WhyNot(Hurt(full: 0), Pack));
    }

    [Fact]
    public void Each_floor_gives_a_full_bottle_up_to_four()
    {
        var run = Hurt(full: 0);
        var seen = new List<(int, int)>();
        for (int floor = 1; floor < 5; floor++)
        {
            run = Runs.NextFloor(run with { Done = run.Map.Nodes.Where(n => n.Kind == EventKind.Boss).Select(n => n.Id).ToArray() })!;
            seen.Add((run.Bottles, run.FullBottles));
        }
        Assert.Equal(new[] { (2, 1), (3, 2), (4, 3), (4, 3) }, seen);           // the fourth after floor 3, nothing after floor 4
    }

    [Theory]
    [InlineData(1, 63)]
    [InlineData(10, 90)]
    [InlineData(50, 210)]
    [InlineData(180, 600)]
    public void A_bazaar_fills_one_bottle_for_60_and_3_a_level(int level, int price)
    {
        Assert.Equal(price, RunPotion.FillPrice(level));
        var run = Hurt(bottles: 3, full: 1, gold: 2 * price) with { Level = level };
        var once = RunPotion.Buy(run);
        Assert.True(once.Ok, once.Why);
        Assert.Equal((price, 3, 2, 50, 3), (once.Run.Gold, once.Run.Bottles, once.Run.FullBottles, once.Run.Health, once.Run.Mana));          // nothing is drunk
        var twice = RunPotion.Buy(once.Run);                    // as many as are empty in one visit
        Assert.Equal((0, 3), (twice.Run.Gold, twice.Run.FullBottles));
        var full = RunPotion.Buy(twice.Run with { Gold = 9999 });
        Assert.Equal((false, "No bottle is empty.", 9999), (full.Ok, full.Why, full.Run.Gold));
        var poor = RunPotion.Buy(run with { Gold = price - 1 });
        Assert.Equal((false, 1), (poor.Ok, poor.Run.FullBottles));
        Assert.Contains($"{price} gold", poor.Why);
    }

    [Fact]
    public void A_campfire_fills_one_bottle_instead_of_a_rest()
    {
        var node = Fx.Node(10, EventKind.Campfire);
        var run = Hurt(bottles: 3, full: 1);
        var then = RunPotion.FillAtFire(run, node).Run;
        Assert.Equal((3, 2, 50, 3, run.Gold), (then.Bottles, then.FullBottles, then.Health, then.Mana, then.Gold));
        Assert.Contains(node.Id, then.Done);
        Assert.Equal("No bottle is empty.", RunPotion.WhyNotFill(Hurt()));
        Assert.Null(RunPotion.WhyNotFill(run));
    }

    [Fact]
    public void Without_mana_it_fills_the_health()
    {
        var run = Hurt() with { ManaOff = true, Mana = null };
        Assert.Equal((RunGear.MaxHealth(run), 0), (RunPotion.Drink(run, Pack).Health, RunPotion.Drink(run, Pack).FullBottles));
        Assert.DoesNotContain("mana", RunWords.PotionTip(run, Pack), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("mana", RunWords.PotionDrunk(run), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("mana", RunWords.PotionTip(Hurt(), Pack));
    }

    [Fact]
    public void An_old_save_gets_one_full_bottle_and_a_broken_one_is_refused()
    {
        var store = new RunStore(_dir);
        Assert.True(store.Save("Me", Hurt(bottles: 3, full: 2)));
        Assert.True(store.TryLoad("Me", out var back, out _));
        Assert.Equal((3, 2), (back!.Bottles, back.FullBottles));
        string file = Directory.GetFiles(_dir, "*", SearchOption.AllDirectories).Single(), text = File.ReadAllText(file);
        var old = System.Text.RegularExpressions.Regex.Replace(text, "\"(full)?bottles\"\\s*:\\s*\\d+\\s*,?", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        old = System.Text.RegularExpressions.Regex.Replace(old, ",(\\s*})", "$1");
        Assert.NotEqual(text, old);
        File.WriteAllText(file, old);
        Assert.True(store.TryLoad("Me", out var before, out string? why), why);
        Assert.Equal((1, 1), (before!.Bottles, before.FullBottles));
        foreach (var (bottles, full) in new[] { (5, 1), (1, 2), (0, 0), (1, -1) })
        {
            store.Save("Me", Hurt(bottles, full));
            Assert.False(store.TryLoad("Me", out _, out _), $"{full} of {bottles}");
        }
    }

    // ---- online ----

    private static RogueSession Party(int seed = 1234) => RogueSession.StartCoop(7, seed, Pack, new (int, string, string?)[] { (0, "A", "fire"), (1, "B", "ice") });

    /// <summary>A party that has just walked into a room of this kind.</summary>
    private static RogueSession At(EventKind kind, Func<Run, Run> change)
    {
        for (int seed = 1; ; seed++)
        {
            var s = Party(seed);
            var map = s.RunOf(0).Map;
            if (map.Nodes.FirstOrDefault(n => n.Kind == kind) is not { } room || map.Nodes.FirstOrDefault(n => n.Next.Contains(room.Id)) is not { } before) continue;
            Set(s, r => change(r) with { At = before.Id, Done = new[] { before.Id } });
            s.MoveTo(room.Id);
            Assert.Equal(kind, s.ViewFor(0).NodeKind);
            return s;
        }
    }

    private static void Set(RogueSession s, Func<Run, Run> change) => s.RestoreRuns(s.PartyIds.ToDictionary(i => i, i => change(s.RunOf(i))));

    [Fact]
    public void Online_each_drinks_the_own_bottle_and_nobody_in_a_fight()
    {
        var s = Party();
        Set(s, r => r with { Health = 20, Mana = 1 });
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.PotionDrink);
        Assert.Equal((RunGear.MaxHealth(s.RunOf(0)), null, 0), (s.RunOf(0).Health, s.RunOf(0).Mana, s.RunOf(0).FullBottles));
        Assert.Equal((20, 1, 1), (s.RunOf(1).Health, s.RunOf(1).Mana, s.RunOf(1).FullBottles));            // CONTROL: the friend's is untouched
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.PotionDrink);                                   // empty: nothing
        Assert.Equal(0, s.RunOf(0).FullBottles);

        s.MoveTo(Runs.NextNodes(s.RunOf(0)).First(n => n.Kind == EventKind.Duel).Id);
        Assert.Equal(RoguePhase.Fighting, s.Phase);
        s.PickReward(1, RogueChoiceKind.Bazaar, RogueSession.PotionDrink);
        Assert.Equal((20, 1), (s.RunOf(1).Health, s.RunOf(1).FullBottles));                                 // not while they fight
    }

    [Fact]
    public void Online_a_bazaar_fills_only_at_a_bazaar_and_a_fire_only_once()
    {
        var s = Party();
        Run Empty(Run r) => r with { Bottles = 3, FullBottles = 0, Gold = 1000 };
        Set(s, Empty);
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.PotionBuy);
        s.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.CampfireFill);
        Assert.Equal((0, 1000), (s.RunOf(0).FullBottles, s.RunOf(0).Gold));                                 // CONTROL: no shop and no fire here

        var shop = At(EventKind.Bazaar, Empty);
        shop.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.PotionBuy);
        shop.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.PotionBuy);
        Assert.Equal((2, 1000 - 2 * RunPotion.FillPrice(shop.RunOf(0).Level)), (shop.RunOf(0).FullBottles, shop.RunOf(0).Gold));

        var fire = At(EventKind.Campfire, Empty);
        Assert.Equal("Choose at the fire first.", fire.ViewFor(0).OpenChoice);
        fire.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.CampfireFill);
        fire.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.CampfireFill);
        fire.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.CampfireRest);
        Assert.Equal((1, 1000), (fire.RunOf(0).FullBottles, fire.RunOf(0).Gold));
        Assert.Contains("fill", fire.ViewFor(0).Took);
        Assert.Null(fire.ViewFor(0).OpenChoice);
        // Nothing to fill: the choice is not used up.
        var again = At(EventKind.Campfire, r => r with { Bottles = 1, FullBottles = 1 });
        again.PickReward(0, RogueChoiceKind.Bazaar, RogueSession.CampfireFill);
        Assert.Empty(again.ViewFor(0).Took);
    }

    [Fact]
    public void A_drink_is_not_sent_again_after_the_line_broke()
    {
        Assert.False(new OpenChoice(RogueChoiceKind.Bazaar, RogueSession.PotionDrink).CanGoAgain);
    }
}
