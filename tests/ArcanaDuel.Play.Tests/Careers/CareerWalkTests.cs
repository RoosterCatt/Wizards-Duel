using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.Play.Tests.Careers;

public sealed class CareerWalkTests : IDisposable
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private readonly string _folder = Directory.CreateTempSubdirectory("career-walk").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private static Career New(int level = 1)
    {
        var c = Career.New(new Guid(1, 2, 3, new byte[8]), 7, "fire", Pack);
        return c with { Wizard = c.Wizard with { Level = level, Health = WizardLevels.Exact("fire", level).Health } };
    }

    /// <summary>Holds the keys until something is met or the time is up.</summary>
    private static WalkSpot? Hold(Walker w, Career c, int right, int down, double seconds)
    {
        for (double t = 0; t < seconds; t += .016) if (w.Step(.016, right, down, c, c) is { } met) return met;
        return null;
    }

    [Fact]
    public void The_first_enemy_stands_in_the_way_and_is_touched()
    {
        var c = CareerRules.Enter(New(), "toaster-peak");
        var w = new Walker();
        var met = Hold(w, c, 1, 0, 10);
        Assert.Equal((SpotKind.Enemy, 0), (met!.Kind, met.Number));
        Assert.Equal(CareerWalk.SpotX(0) - CareerWalk.Touch, w.X, 3);
        Assert.Null(Hold(w, c, -1, 0, .3));             // back is free
    }

    [Fact]
    public void Beaten_enemies_let_the_wizard_on_to_the_next()
    {
        var c = CareerRules.Enter(New(), "toaster-peak");
        c = c.With("toaster-peak", c.StateOf("toaster-peak") with { Beaten = new[] { 0, 1 } });
        var met = Hold(new Walker(), c, 1, 0, 10);
        Assert.Equal(2, met!.Number);
    }

    [Fact]
    public void Enemies_twenty_levels_below_let_everybody_past_and_can_still_be_fought_when_near()
    {
        var c = CareerRules.Enter(New(), "toaster-peak");
        c = c with { Wizard = New(22).Wizard };         // the road starts at level 1, its end is at 22
        var w = new Walker();
        var met = Hold(w, c, 1, 0, 10);
        int first = Enumerable.Range(0, 11).First(i => !CareerDuels.Branches.Contains(i) && CareerDuels.LevelOf(c, "toaster-peak", CareerFightKind.Path, i) > 2);
        Assert.Equal(first, met!.Number);
        w.Put(CareerWalk.SpotX(0));
        Assert.Equal((SpotKind.Enemy, 0), (w.Near(c, c)!.Kind, w.Near(c, c)!.Number));
    }

    [Theory]
    [InlineData(3, -1), InlineData(6, 1), InlineData(9, -1)]
    public void A_side_path_is_taken_with_its_own_key_its_guard_stands_before_the_chest(int branch, int key)
    {
        var c = CareerRules.Enter(New(), "toaster-peak");
        c = c.With("toaster-peak", c.StateOf("toaster-peak") with { Beaten = new[] { 0, 1, 2, 4, 5, 7, 8 } });
        var w = new Walker(CareerWalk.SpotX(branch) + 40);
        Assert.Null(Hold(w, c, 0, -key, 1));
        Assert.Null(w.Branch);
        var met = Hold(w, c, 0, key, 5);
        Assert.Equal((SpotKind.Enemy, branch), (met!.Kind, met.Number));
        Assert.Equal(branch, w.Branch);

        c = c.With("toaster-peak", c.StateOf("toaster-peak") with { Beaten = Enumerable.Range(0, 11).ToArray() });
        Hold(w, c, 0, key, 5);
        Assert.Equal(1, w.Depth, 3);
        Assert.Equal((SpotKind.Chest, branch), (w.Near(c, c)!.Kind, w.Near(c, c)!.Number));
        Hold(w, c, 0, -key, 5);
        Assert.Null(w.Branch);
    }

    [Fact]
    public void A_click_on_a_thing_walks_there_and_uses_it()
    {
        var c = New();
        var w = new Walker(520);
        var trainer = CareerWalk.Spots(CareerMap.Square).First(s => s.School == "life");
        w.GoTo(trainer);
        Assert.Same(trainer, Hold(w, c, 0, 0, 20));

        c = CareerRules.Enter(c, "freezer-fjord");
        c = c.With("freezer-fjord", c.StateOf("freezer-fjord") with { Beaten = Enumerable.Range(0, 11).ToArray() });
        w.Put(0);
        var chest = CareerWalk.Spots("freezer-fjord").First(s => s is { Kind: SpotKind.Chest, Number: 6 });
        w.GoTo(chest);
        Assert.Same(chest, Hold(w, c, 0, 0, 20));
        w.GoTo(CareerWalk.Spots("freezer-fjord").First(s => s.Kind == SpotKind.Exit));        // from a side path back to the road first
        Assert.Equal(SpotKind.Exit, Hold(w, c, 0, 0, 20)!.Kind);
    }

    [Fact]
    public void A_click_on_the_road_walks_there_and_stops_exactly()
    {
        var w = new Walker(520);
        w.GoTo(1500, 800, New());
        Assert.Null(Hold(w, New(), 0, 0, 5));
        Assert.InRange(w.X, 1485, 1515);
        Assert.False(w.Walks);
    }

    [Fact]
    public void Every_place_has_all_its_things_apart_from_each_other()
    {
        foreach (var place in CareerMap.All)
        {
            var spots = CareerWalk.Spots(place.Id);
            Assert.All(spots, s => Assert.InRange(s.X, CareerWalk.Left, CareerWalk.Right));
            foreach (var (a, b) in spots.Zip(spots.Skip(1))) Assert.True(b.X - a.X >= 100 || a.Branch is not null, $"{place.Id}: {a.Kind} {a.Number} and {b.Kind} {b.Number}");
            int fights = spots.Count(s => s.Kind is SpotKind.Enemy or SpotKind.Boss);
            Assert.Equal(place.Kind switch { PlaceKind.Square => 0, PlaceKind.Arc => 1, _ => 12 }, fights);
        }
    }

    [Fact]
    public void The_campfire_burns_before_the_dungeon_and_before_the_boss()
    {
        var c = CareerRules.Enter(New(), "toaster-peak");
        Assert.Equal("Somebody still stands on the road.", CareerRules.WhyNotRest(c, 1, "toaster-peak"));
        c = c.With("toaster-peak", c.StateOf("toaster-peak") with { Beaten = Enumerable.Range(0, 11).Except(CareerDuels.Branches).ToArray() });
        Assert.Null(CareerRules.WhyNotRest(c, 1, "toaster-peak"));
        c = c.With("toaster-peak", c.StateOf("toaster-peak") with { Rooms = 1 });
        Assert.Equal("It burns again when the dungeon is cleared.", CareerRules.WhyNotRest(c, 1, "toaster-peak"));
        c = c.With("toaster-peak", c.StateOf("toaster-peak") with { Rooms = 3 });
        Assert.Null(CareerRules.WhyNotRest(c, 1, "toaster-peak"));
        var hurt = c with { Wizard = c.Wizard with { Health = 3, Mana = 1 } };
        Assert.Equal((RunGear.MaxHealth(c.Wizard), (int?)null), (CareerRules.Rest(hurt).Wizard.Health, CareerRules.Rest(hurt).Wizard.Mana));
    }

    [Fact]
    public void Alone_a_fight_is_written_down_before_it_starts_and_after_it_ends()
    {
        var store = new CareerStore(_folder);
        var (game, why) = SoloCareer.Open(store, "Sam", 2, Pack, New());
        Assert.Null(why);
        CareerFight? wanted = null;
        game!.FightWanted += f => wanted = f;
        Assert.Null(game.Travel("toaster-peak"));
        Assert.Equal("Clear Toaster Peak and Freezer Fjord first.", game.Travel("arc-1"));
        WalkSpot? met = null;
        for (int i = 0; i < 400 && met is null; i++) met = game.Step(.016, 1, 0);
        Assert.Null(game.Fight(met!));
        Assert.NotNull(wanted);
        Assert.Equal((1, "toaster-peak"), (store.Load("Sam", 2).Career!.Fights, store.Load("Sam", 2).Career!.At));

        var result = game.Ended(true, 50, null);
        Assert.True(result.Won);
        var saved = store.Load("Sam", 2).Career!;
        Assert.Equal(new[] { 0 }, saved.StateOf("toaster-peak").Beaten);
        Assert.Equal(game.Mine.Wizard.Gold, saved.Wizard.Gold);
        Assert.Equal(game.Walker.X, saved.X, 3);
        Assert.True(saved.StateOf("toaster-peak").Seen > 1000);

        // Another window can not play it; this one gives it back.
        Assert.Equal(CareerWords.HeldElsewhere, SoloCareer.Open(store, "Sam", 2, Pack).WhyNot);
        game.Dispose();
        var (again, _) = SoloCareer.Open(store, "Sam", 2, Pack);
        Assert.Equal(saved.X, again!.Walker.X, 3);

        met = null;
        for (int i = 0; i < 400 && met is null; i++) met = again.Step(.016, 1, 0);
        Assert.Equal(1, met!.Number);
        again.Fight(met);
        Assert.False(again.Ended(false, 0, null).Won);
        Assert.Equal(CareerMap.Square, again.Mine.At);
        Assert.Equal(RunGear.MaxHealth(again.Mine.Wizard), again.Mine.Wizard.Health);
        again.Dispose();
    }

    [Fact]
    public void The_boss_is_beaten_once_a_visit()
    {
        var c = CareerRules.Enter(New(), "toaster-peak");
        c = c.With("toaster-peak", c.StateOf("toaster-peak") with { Beaten = Enumerable.Range(0, 11).ToArray(), Rooms = 3 });
        Assert.Null(CareerRules.WhyNotFight(c, 1, "toaster-peak", CareerFightKind.Boss, 0));
        c = CareerRules.Beat(c, CareerDuels.Fight(c, new[] { new CoopPlayer(c.Wizard, "") }, "toaster-peak", CareerFightKind.Boss, 0, Pack));
        Assert.Equal("They are beaten already.", CareerRules.WhyNotFight(c, 1, "toaster-peak", CareerFightKind.Boss, 0));
        c = CareerRules.Enter(CareerRules.ToSquare(c), "toaster-peak");
        Assert.Empty(c.StateOf("toaster-peak").Beaten);
    }
}
