using System.Diagnostics;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>What the fight screens of both games ask (user, playtest of 2026-12-22): signs of treasure cards, item cards, the click on your own wizard, what your minions cast next, the stats of a friend.</summary>
public sealed class FightScreenTests
{
    private static readonly Seat Me = new(0, 0), Friend = new(0, 1), Foe = new(1, 0), TheirPet = new(1, 1);
    private static ContentPack Pack => SampleContent.StarterPack;

    // ---- signs of treasure cards ----

    private static CombatantEffect Fx(CombatantEffectKind kind, double percent, bool treasure, int amount = 0) =>
        new(kind, percent, new[] { "fire" }, amount, 1) { SpellId = "x", FromTreasure = treasure };

    [Theory]
    [InlineData(CombatantEffectKind.Blade, 0.30, "30%")]
    [InlineData(CombatantEffectKind.Weakness, -0.25, "25%")]
    [InlineData(CombatantEffectKind.Shield, -0.5, "50%")]
    [InlineData(CombatantEffectKind.Trap, 0.35, "35%")]
    [InlineData(CombatantEffectKind.Trap, 0.125, "12.5%")]
    public void A_sign_has_its_percent_and_the_one_of_a_treasure_card_says_so(CombatantEffectKind kind, double percent, string number)
    {
        var sign = ArenaSigns.Of(Fx(kind, percent, treasure: true))!;
        Assert.True(sign.IsTreasure);
        Assert.Equal(number, sign.Number);
        // Control: the same thing of an ordinary card has the same number (user, 2026-12-24) but no gold trim.
        var plain = ArenaSigns.Of(Fx(kind, percent, treasure: false))!;
        Assert.False(plain.IsTreasure);
        Assert.Equal(number, plain.Number);
        Assert.NotEqual(plain.Look, sign.Look);
    }

    [Fact]
    public void A_sign_an_enchant_made_stronger_knows_the_school_of_that_card()
    {
        var plain = ArenaSigns.Of(Fx(CombatantEffectKind.Blade, 0.35, treasure: false))!;
        var boosted = ArenaSigns.Of(Fx(CombatantEffectKind.Blade, 0.35, treasure: false) with { BoostedBy = "sun" })!;
        Assert.Null(plain.BoostedBy);
        Assert.Equal("sun", boosted.BoostedBy);
        Assert.NotEqual(plain.Look, boosted.Look);
        Assert.NotEqual(plain.Key, boosted.Key);
    }

    [Fact]
    public void Two_treasure_signs_that_differ_in_the_number_do_not_look_the_same()
    {
        Assert.NotEqual(ArenaSigns.Of(Fx(CombatantEffectKind.Blade, 0.30, true))!.Look, ArenaSigns.Of(Fx(CombatantEffectKind.Blade, 0.35, true))!.Look);
        Assert.Equal("400", ArenaSigns.Of(Fx(CombatantEffectKind.Absorb, 0, true, amount: 400))!.Number);       // it has no percent: what it still takes
        Assert.Equal("", ArenaSigns.Of(Fx(CombatantEffectKind.Prism, 0, true) with { To = "ice" })!.Number);     // and this one has no number at all
    }

    // ---- item cards ----

    [Fact]
    public void The_face_of_an_item_card_says_so()
    {
        var hit = Attack("a", "Hit", "fire", 0, 1, 1, 1.0);
        Assert.True(DisplayModels.Face(Card(1, hit) with { IsItem = true }, 50).IsItem);
        Assert.True(DisplayModels.Face(Card(1, hit with { ItemOnly = true }), 50).IsItem);       // only gear brings it, so it is one wherever it is shown
        Assert.False(DisplayModels.Face(Card(1, hit), 50).IsItem);
        Assert.DoesNotContain(Palette.ItemCard, Pack.Schools.Select(s => Palette.SchoolColour(s.Id)).Append(Palette.SchoolColour("shadow")));
    }

    // ---- a click on your own wizard ----

    [Fact]
    public void A_card_that_works_on_you_is_cast_with_a_click_on_your_own_wizard()
    {
        var view = TwoVsTwo();
        IReadOnlyList<Seat> Click(Spell spell) => Targeting.For(view, spell).Clickable;
        Assert.Equal(new[] { Me }, Click(Make("u", "Aura", "ice", 0, 1.0, TargetMode.Self, new AuraEffect(0, -0.1, 3))));
        Assert.Equal(new[] { Me }, Click(Make("w", "Wall", "ice", 0, 1.0, TargetMode.AllAllies, new ShieldEffect(0.5))));
        // A card that asks for a target is clicked on its targets, as before.
        Assert.Equal(new[] { Me, Friend }, Click(Make("h", "Heal", "life", 0, 1.0, TargetMode.SelfOrAlly, new HealEffect(100))));
        Assert.Equal(new[] { Foe, new Seat(1, 1) }, Click(Attack("a", "Hit", "fire", 0, 1, 1, 1.0)));
        // Control: what goes to the enemies, and an enchant (it goes on a card).
        Assert.Empty(Click(Attack("s", "Sweep", "fire", 0, 1, 1, 1.0, TargetMode.AllEnemies)));
        Assert.Empty(Click(Pack.Spells.First(s => s.IsEnchant)));
    }

    // ---- what your minions cast next ----

    private static List<DuelStep> ToChoice(DuelSession s)
    {
        var seen = new List<DuelStep>();
        var clock = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            Assert.Null(s.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "no turn");
            if (s.TryTake() is { } step) { seen.Add(step); s.Finished(step); } else s.WaitForWork(25);
        }
        return seen;
    }

    private static DuelSession Robots(DuelFormat format)
    {
        var deck = DeckRules.New("mine", "Mine", "myth") with { Cards = new[] { new DeckCard("myth.cardboard-robot", 4), new DeckCard("myth.duct-tape", 3) } };
        return DuelSession.Start(Pack, new DuelPlan(format, 1, new[] { new SeatPlan("myth", "You") { Deck = deck } },
            new[] { new SeatPlan("myth", Difficulty: Difficulty.Easy) { Deck = deck } }) { Level = 100, StartingTeam = 0 }, Me, null);
    }

    [Fact]
    public void Against_the_computer_your_minion_shows_the_spell_it_casts_this_round()
    {
        using var s = Robots(DuelFormat.PvE);
        ToChoice(s);
        Assert.True(s.Cast(s.View.Hand.First(c => c.Spell.Id == "myth.cardboard-robot").Id, null).Accepted);
        ToChoice(s);
        int shown = 0;
        bool theirs = false;
        for (int i = 0; i < 6 && s.View.Wizards.Any(w => w.Seat == Friend); i++)
        {
            theirs |= s.View.Wizards.Any(w => w.Seat == TheirPet);
            Assert.DoesNotContain(s.View.Plans, p => p.Seat == TheirPet);            // the other side keeps its secret
            var plan = s.View.Plans.SingleOrDefault(p => p.Seat == Friend);
            Assert.True(s.Pass().Accepted);
            var cast = ToChoice(s).OfType<DuelStep.Cast>().FirstOrDefault(c => c.Caster == Friend);
            if (cast is null) continue;
            shown++;
            Assert.Equal(cast.Spell.Id, plan?.Spell.Id);
            Assert.Contains(cast.Before.Plans, p => p.Seat == Friend);
            Assert.DoesNotContain(cast.After.Plans, p => p.Seat == Friend);          // it is cast: nothing is to come
        }
        Assert.Equal(3, shown);
        Assert.True(theirs, "the rival never had a minion, so nothing was tested about it");
        s.Flee();
    }

    [Fact]
    public void In_PvP_a_minion_chooses_on_its_turn_so_there_is_nothing_to_show()
    {
        using var s = Robots(DuelFormat.PvPAlternating);
        ToChoice(s);
        Assert.True(s.Cast(s.View.Hand.First(c => c.Spell.Id == "myth.cardboard-robot").Id, null).Accepted);
        ToChoice(s);
        Assert.Contains(s.View.Wizards, w => w.Seat == Friend);
        Assert.DoesNotContain(s.View.Plans, p => p.Seat == Friend);
        s.Flee();
    }

    // ---- the stats of a friend ----

    [Fact]
    public void The_stats_of_a_friend_are_those_the_duel_uses()
    {
        var robe = Pack.Gear.First(g => g is { Slot: "robe", School: "storm", Level: > 20 and <= 60 });
        var friend = new SeatPlan("storm", Difficulty: Difficulty.Easy) { Level = 60, GearIds = new[] { robe.Id } };
        var plan = new DuelPlan(DuelFormat.PvE, 3, new[] { new SeatPlan("fire", "You"), friend },
            new[] { new SeatPlan("life", Difficulty: Difficulty.Easy), new SeatPlan("ice", Difficulty: Difficulty.Easy) }) { Level = 60 };
        using var s = DuelSession.Start(Pack, plan, Me, null);
        ToChoice(s);
        var stats = s.StatsOf(Friend)!;
        var same = RunStats.Of(friend, 3, Pack);
        Assert.Equal((same.Level, same.MaxHealth, same.PowerPipChance, same.StartingPips), (stats.Level, stats.MaxHealth, stats.PowerPipChance, stats.StartingPips));
        Assert.Equal(same.Schools, stats.Schools);
        Assert.NotEqual(RunStats.Of(friend with { GearIds = null }, 3, Pack).Schools, stats.Schools);       // control: the robe is in them
        Assert.NotNull(s.StatsOf(Me));
        Assert.Null(s.StatsOf(Foe));             // the other side keeps its numbers to itself
        Assert.Null(s.StatsOf(new Seat(0, 2)));
        s.Flee();
    }
}
