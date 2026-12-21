using System.Diagnostics;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>0.8.4.4: weaknesses, stun resist, archmastery, shadow rating and pip conversion from the seat of a duel to what a screen and the log say of them.</summary>
public sealed class GearRatingPlayTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly Seat Me = new(0, 0);

    private sealed class Passer : IDuelController { public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass; }

    private static readonly Gear Charm = new("test.charm", "Charm")
    {
        Slot = "amulet", StunResist = 0.25, Archmastery = 12, ShadowRating = 40, PipConversion = 60, PipConversionBySchool = new Dictionary<string, double> { ["fire"] = 60 },
    };

    private static DuelState State(DuelPlan plan) => DuelSetup.Build(Pack, plan, Me, _ => new Passer()).State;

    private static DuelPlan Plan(SeatPlan me, SeatPlan foe, int level) => new(DuelFormat.PvE, 3, new[] { me }, new[] { foe }) { Level = level };

    // ---- what a seat gets ----

    [Theory]
    [InlineData(50, 0)]
    [InlineData(80, 0)]
    [InlineData(90, 45)]
    [InlineData(180, 90)]
    public void Every_seat_has_the_shadow_rating_of_its_level_and_gear_on_top(int level, double rating)
    {
        Assert.Equal(rating, WizardLevels.ShadowRating(level));
        // A deck of its own, a built-in deck and gear: every way DuelSetup makes a wizard.
        var deck = DeckRules.New("mine", "Mine", "ice") with { Cards = new[] { new DeckCard("ice.icicle-eel", 4) } };
        var bare = State(Plan(new("ice", "") { Deck = deck }, new("life"), level));
        Assert.Equal((rating, rating), (bare.TeamA[0].ShadowRating, bare.TeamB[0].ShadowRating));
        Assert.Equal((0.0, 0.0), (bare.TeamA[0].StunResist, bare.TeamA[0].BestPipConversion));
        Assert.Equal((1.0, 1.0), (bare.ShadowSpeed(bare.TeamA[0]), bare.ShadowSpeed(bare.TeamB[0])));
        foreach (bool own in new[] { false, true })
        {
            var worn = State(Plan(new SeatPlan("fire", "") { Deck = own ? deck with { School = "fire" } : null, ExtraGear = new[] { Charm } }, new("life"), level));
            var (a, b) = (worn.TeamA[0], worn.TeamB[0]);
            Assert.Equal((0.25, b.Archmastery + 12, rating + 40, 120.0, 60.0), (a.StunResist, a.Archmastery, a.ShadowRating, a.PipConversionFor("fire"), a.PipConversionFor("ice")));
            Assert.True(worn.ShadowSpeed(a) > 1.0 && worn.ShadowSpeed(b) < 1.0);
        }
    }

    [Theory]
    [InlineData(BossMode.Standard)]
    [InlineData(BossMode.Challenge)]
    public void The_boss_fight_keeps_its_shadow_pips(BossMode mode)
    {
        var state = DuelSetup.Build(Pack, BossFights.PlanFor(Pack, new BossChoices { Seed = 3, Mode = mode }), Me, _ => new Passer()).State;
        Assert.All(state.TeamA.Concat(state.TeamB), w => Assert.Equal(1.0, state.ShadowSpeed(w)));
        Assert.True(state.TeamB[0].ShadowRating > 45);          // control: they do have one
    }

    [Fact]
    public void The_chart_begins_at_level_90() =>
        Assert.Equal((0.0, 45.0, 75.0, 90.0, 0.0, 90.0),
            (WizardLevels.ShadowRating(89), WizardLevels.ShadowRating(90), WizardLevels.ShadowRating(150), WizardLevels.ShadowRating(180), WizardLevels.ShadowRating(0), WizardLevels.ShadowRating(999)));

    // ---- a pip that comes back ----

    [Fact]
    public void A_pip_that_comes_back_is_a_step_of_its_own_after_the_cast_and_is_told_once()
    {
        // A rating so high that the roll always works, and a cheap spell paid with power pips of its own school.
        var lucky = new Gear("test.lucky", "Lucky") { PipConversion = 1e15, StartingPowerPips = 4, PowerPipChance = 1, AccuracyBonus = 1 };
        var card = Pack.Spells.First(s => s is { SchoolId: "fire", PipCost: 3, ShadowPips: 0, SchoolPips.Count: 0, Mode: TargetMode.SingleEnemy, IsX: false } && s.IsDamaging);
        var deck = DeckRules.New("mine", "Mine", "fire") with { Cards = new[] { new DeckCard(card.Id, 4) } };
        DuelSession Start(Gear[]? gear) => DuelSession.Start(Pack, Plan(new SeatPlan("fire", "You") { Deck = deck, ExtraGear = gear }, new("life", Difficulty: Difficulty.Easy), 50), Me, null);

        List<DuelStep> Cast(DuelSession s)
        {
            ToChoice(s);
            Assert.True(s.Cast(s.View.Hand.First(c => c.Spell.Id == card.Id).Id, new Seat(1, 0)).Accepted);
            var steps = ToChoice(s);
            s.Flee();
            return steps;
        }

        using var with = Start(new[] { lucky });
        var told = Cast(with);
        int at = told.FindIndex(s => s is DuelStep.Cast c && c.Caster == Me);
        var cast = (DuelStep.Cast)told[at];
        Assert.Equal((CastOutcome.Resolved, true), (cast.Outcome, cast.PipCameBack));
        var back = Assert.IsType<DuelStep.PipReturned>(told[at + 1]);
        Assert.Equal("You gets a pip back.", back.Log.Single().ToString());
        Assert.DoesNotContain(cast.Log, l => l.ToString().Contains("gets 1 pip", StringComparison.Ordinal));
        Assert.Single(told.OfType<DuelStep.PipReturned>());
        Assert.Equal(1, back.After.Player.PlainPips);
        Assert.Single(DuelSounds.AtStart(back, PlaySpeed.Normal));

        using var without = Start(new[] { lucky with { PipConversion = 0 } });      // control
        told = Cast(without);
        Assert.Empty(told.OfType<DuelStep.PipReturned>());
        Assert.False(told.OfType<DuelStep.Cast>().First(c => c.Caster == Me).PipCameBack);
    }

    private static List<DuelStep> ToChoice(DuelSession s)
    {
        var seen = new List<DuelStep>();
        var clock = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            Assert.Null(s.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "no turn");
            if (s.TryTake() is { } step) { seen.Add(step); s.Finished(step); if (step is DuelStep.DuelOver) break; } else s.WaitForWork(25);
        }
        return seen;
    }

    // ---- what is said of a weakness ----

    [Fact]
    public void The_enemy_of_the_first_arc_says_what_it_is_weak_to()
    {
        using var s = DuelSession.Start(Pack, Plan(new SeatPlan("fire", "You"), new SeatPlan("ice") { Character = "rogue.gravel-sphinx-intern" }, 5), Me, null);
        ToChoice(s);
        var foe = s.View[new Seat(1, 0)];
        Assert.Equal(new[] { ("fire", 0.2) }, foe.Weaknesses);
        Assert.Equal(new[] { "Takes 20% more from fire" }, DisplayModels.Chrome(foe, 1).Weaknesses);
        Assert.Empty(DisplayModels.Chrome(s.View.Player, 1).Weaknesses);        // control
        s.Flee();
    }

    [Fact]
    public void Weaknesses_are_put_together_by_how_much_the_biggest_first()
    {
        Assert.Equal(new[] { "takes 45% more from storm", "takes 30% more from life and death" },
            MinionText.Weaknesses(new[] { ("life", 0.3), ("storm", 0.45), ("death", 0.3) }));
        Assert.Empty(MinionText.Weaknesses(new[] { ("fire", 1e-17) }));          // the dust of adding up
        var shape = Pack.Shapes[0] with { Resist = new Dictionary<string, double> { ["ice"] = 0.3, ["fire"] = -0.25 }, Modifiers = Array.Empty<Modifier>() };
        Assert.Equal(new[] { "resists 30% of Ice", "takes 25% more from fire" }, MinionText.Traits(shape).Take(2));
    }

    // ---- the Stats tab ----

    [Fact]
    public void The_stats_tab_has_them_only_above_zero()
    {
        var pack = Pack with { Gear = Pack.Gear.Append(Charm).Append(Charm with { Id = "test.fire", PipConversion = 0, StunResist = 0 }).ToArray() };
        RunStats For(int level, params string[] worn) => RunStats.For(Runs.New(7, "fire", 1, pack) with { Level = level, Health = 100, GearWorn = worn }, pack);

        Assert.Empty(For(20).Extras);
        var all = For(20, Charm.Id);
        Assert.Equal((0.25, 40.0, 60.0), (all.StunResist, all.ShadowRating, all.PipConversion));
        Assert.Equal(120.0, all.Schools.Single(s => s.School == "fire").PipConversion);
        Assert.Equal(new[] { "Stun resist 25%", $"Archmastery {all.Archmastery}", "Shadow pip rating 40", "Fire pip conversion 120 (17%)" }, all.Extras.Select(e => $"{e.Label} {e.Text}"));
        Assert.Equal("Fire pip conversion 60 (9%)", For(20, "test.fire").Extras.Select(e => $"{e.Label} {e.Text}").Last());
        // At level 100 the level alone gives an archmastery and a shadow rating.
        Assert.Equal(new[] { "Archmastery", "Shadow pip rating" }, For(100).Extras.Select(e => e.Label));
    }
}
