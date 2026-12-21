using System.Diagnostics;
using System.Reflection;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>0.8.4.4: mana from the seat of a duel to what a screen is told of it. The rule itself: ManaTests (Core).</summary>
public sealed class ManaPlayTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly Seat Me = new(0, 0), Rival = new(1, 0);

    private sealed class Passer : IDuelController { public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass; }

    private static DuelState State(ContentPack pack, DuelPlan plan) => DuelSetup.Build(pack, plan, Me, _ => new Passer()).State;

    private static DuelPlan Plan(SeatPlan me, SeatPlan foe, int level, DuelFormat format = DuelFormat.PvE) => new(format, 3, new[] { me }, new[] { foe }) { Level = level };

    private static Gear Extra(int mana) => new("test.mana", "Mana") { MaxMana = mana };

    // ---- what a seat gets ----

    [Theory]
    [InlineData(50, 120)]
    [InlineData(100, 148)]
    public void A_wizard_has_the_mana_of_its_level_and_its_gear_person_or_computer(int level, int mana)
    {
        Assert.Equal(mana, WizardLevels.Mana(level));
        // Every way DuelSetup makes a wizard: the school's own one, and without one in the card file a build (gear) or a bare wizard.
        foreach (var pack in new[] { Pack, Pack with { Characters = Array.Empty<CharacterDef>() } })
            foreach (var format in Enum.GetValues<DuelFormat>())
                foreach (var difficulty in Enum.GetValues<Difficulty>())
                {
                    var bare = State(pack, Plan(new("ice", "You"), new("life", Difficulty: difficulty), level, format));
                    Assert.All(bare.TeamA.Concat(bare.TeamB), w => Assert.Equal((mana, mana), (w.Mana, w.MaxMana)));
                    var worn = State(pack, Plan(new("ice", "You") { ExtraGear = new[] { Extra(40), Extra(5) } }, new("life", Difficulty: difficulty) { ExtraGear = new[] { Extra(7) } }, level, format));
                    Assert.Equal((mana + 45, mana + 45, mana + 7), (worn.TeamA[0].Mana, worn.TeamA[0].MaxMana, worn.TeamB[0].Mana));
                }
    }

    [Fact]
    public void A_seat_with_a_level_of_its_own_has_the_mana_of_that_level_and_the_pieces_of_the_pack_count()
    {
        var piece = Pack.Gear.First(g => g.MaxMana > 0);
        var state = State(Pack, Plan(new SeatPlan("fire", "You") { Level = 10, GearIds = new[] { piece.Id } }, new SeatPlan("ice") { Level = 13 }, 50));
        Assert.Equal((34 + piece.MaxMana, WizardLevels.Exact("ice", 13).Mana), (state.TeamA[0].Mana, state.TeamB[0].Mana));
    }

    [Fact]
    public void The_chart_is_clamped_to_its_levels() =>
        Assert.Equal((15, 15, WizardLevels.Mana(180)), (WizardLevels.Mana(0), WizardLevels.Mana(1), WizardLevels.Mana(999)));

    [Fact]
    public void The_school_wizards_of_the_card_file_wear_nothing_so_a_run_can_work_out_the_most_itself() =>
        Assert.All(Pack.Characters.Where(c => c.Build.Level == 50 && c.Id.StartsWith("char.", StringComparison.Ordinal)), c => Assert.Equal(0, c.Build.Gear.Sum(g => g.MaxMana)));

    [Theory]
    [InlineData(BossMode.Standard)]
    [InlineData(BossMode.Challenge)]
    public void A_boss_needs_none_and_those_who_fight_it_do(BossMode mode)
    {
        var state = State(Pack, BossFights.PlanFor(Pack, new BossChoices { Seed = 3, Mode = mode }));
        Assert.All(state.TeamB, b => Assert.Equal((null, 0), (b.Mana, b.MaxMana)));
        Assert.All(state.TeamA, w => Assert.Equal(WizardLevels.Mana(BossFights.Level), w.Mana));
        var enemy = State(Pack, Plan(new SeatPlan("fire", "You"), new SeatPlan("ice") { Character = "rogue.gravel-sphinx-intern" }, 5));
        Assert.Null(enemy.TeamB[0].Mana);
    }

    // ---- in a duel ----

    private static readonly Spell Three = Pack.Spells.First(s => s is { SchoolId: "fire", PipCost: 3, ShadowPips: 0, SchoolPips.Count: 0, Mode: TargetMode.SingleEnemy, IsX: false } && s.IsDamaging);

    /// <summary>A wizard with seven pips, a sure hand, plenty of health, only cards of three pips, and this much mana.</summary>
    private static DuelSession Start(int mana, int pips = 7)
    {
        var deck = DeckRules.New("mine", "Mine", "fire") with { Cards = new[] { new DeckCard(Three.Id, 4) } };
        var kit = new Gear("test.kit", "Kit") { StartingPips = pips, AccuracyBonus = 1, MaxHealth = 100000, MaxMana = mana - WizardLevels.Mana(50) };
        return DuelSession.Start(Pack, Plan(new SeatPlan("fire", "You") { Deck = deck, ExtraGear = new[] { kit } }, new("life", Difficulty: Difficulty.Easy), 50), Me, null);
    }

    private static void ToChoice(DuelSession s)
    {
        var clock = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            Assert.Null(s.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "no turn");
            if (s.TryTake() is { } step) s.Finished(step); else s.WaitForWork(25);
        }
    }

    [Fact]
    public void Too_little_mana_is_told_apart_from_too_few_pips()
    {
        using var s = Start(mana: 5);
        ToChoice(s);
        Assert.Equal((5, 5), (s.View.Player.Mana, s.View.Player.MaxMana));
        Assert.Equal((120, 120), (s.View[Rival].Mana, s.View[Rival].MaxMana));
        var card = s.View.Hand[0];
        Assert.Equal((true, false), (card.CanPay, card.TooLittleMana));
        Assert.True(s.Cast(card.Id, Rival).Accepted);
        ToChoice(s);

        Assert.Equal((2, 5), (s.View.Player.Mana, s.View.Player.MaxMana));
        Assert.True(s.View.Player.PlainPips + s.View.Player.PowerPips >= 3);
        card = s.View.Hand[0];
        Assert.Equal((false, true), (card.CanPay, card.TooLittleMana));
        Assert.Equal("Not enough mana", WhyNot.Cast(s.View, card.Id));
        var no = s.Cast(card.Id, Rival);
        Assert.Equal((false, "Not enough mana for that card."), (no.Accepted, no.Reason));
        Assert.True(DisplayModels.HandFace(s.View, card).TooLittleMana);
        Assert.True(s.Pass().Accepted);                     // and the duel goes on
        ToChoice(s);
        s.Flee();

        // Pips missing too: the pips are what is said.
        using var poor = Start(mana: 2, pips: 0);
        ToChoice(poor);
        card = poor.View.Hand[0];
        Assert.Equal((false, false), (card.CanPay, card.TooLittleMana));
        Assert.Equal("Not enough pips", WhyNot.Cast(poor.View, card.Id));
        Assert.Equal("Not enough pips for that card.", poor.Cast(card.Id, Rival).Reason);
        poor.Flee();
    }

    [Fact]
    public void Two_computers_that_differ_in_mana_are_out_of_step()
    {
        ulong Print(int mana)
        {
            using var s = Start(mana);
            ToChoice(s);
            var print = (ulong)typeof(DuelSession).GetMethod("Fingerprint", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(s, null)!;
            s.Flee();
            return print;
        }
        Assert.Equal(Print(50), Print(50));
        Assert.NotEqual(Print(50), Print(49));
    }
}
