using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Careers;

/// <summary>User, 2026-12-26: "I don't see where to get traps, the basic traps or anything that I have set up on the website ... which would be free at level 0", "Make it so that the free cards just start in your deck".</summary>
public class CareerFreeCardsTests
{
    private static readonly ContentPack Pack = CareerGear.Packed(Pooled());
    private static ContentPack Pooled()
    {
        var pools = RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!;
        return RunPools.Apply(SampleContent.PackWithLanes(pools.CardLanes()), pools);
    }
    private static Career New(string school) => Career.New(new Guid(1, 2, 3, new byte[8]), 7, school, Pack);
    private static int InDeck(Career c, string spell) => c.Wizard.Deck!.Cards.Where(d => d.SpellId == spell).Sum(d => d.Copies);

    [Fact]
    public void A_storm_wizard_starts_with_the_trap_the_blade_and_the_cards_for_every_school_in_the_deck()
    {
        var storm = New("storm");
        foreach (string id in new[] { "storm.snare-gust", "storm.arc-edge" }) Assert.Equal(2, InDeck(storm, id));
        foreach (string id in new[] { "balance.muted-resolve", "balance.steady-hand", "ice.bastion-pane", "life.kind-word" }) Assert.Equal(1, InDeck(storm, id));
        Assert.Equal(0, InDeck(storm, "fire.flare-edge"));
        Assert.Equal(0, storm.PointsSpent);
    }

    [Theory, InlineData("fire"), InlineData("ice"), InlineData("storm"), InlineData("myth"), InlineData("life"), InlineData("death"), InlineData("balance")]
    public void Every_school_has_all_its_level_0_cards_in_the_deck_and_the_deck_is_allowed(string school)
    {
        var c = New(school);
        var free = CareerSpells.Free(Pack, school);
        Assert.Contains(free, f => Pack.AnySpell(f.Spell)!.AllEffects.OfType<CharmEffect>().Any());
        Assert.All(free, f => { Assert.True(CareerSpells.IsTrained(c, f.Spell), f.Spell); Assert.Equal(f.Copies, InDeck(c, f.Spell)); });
        Assert.True(c.Wizard.Deck!.Cards.Sum(d => d.Copies) <= RunGear.Limits(c.Wizard, Pack).Cards);
        var pool = CareerSpells.Pool(c, Pack, c.Wizard.Deck!);
        Assert.All(free, f => Assert.Equal(4, pool[f.Spell]));
    }

    [Fact]
    public void An_older_career_gets_them_once_and_what_is_taken_out_stays_out()
    {
        var fresh = New("storm");
        string[] free = CareerSpells.Free(Pack, "storm").Select(f => f.Spell).ToArray();
        var old = fresh with
        {
            Trained = fresh.Trained.Except(free).ToArray(),
            Wizard = fresh.Wizard with { Deck = fresh.Wizard.Deck! with { Cards = fresh.Wizard.Deck!.Cards.Where(d => !free.Contains(d.SpellId)).ToArray() } },
        };
        var now = CareerGear.Ruled(old, Pack);
        Assert.Equal(2, InDeck(now, "storm.arc-edge"));
        Assert.Equal(1, InDeck(now, "life.kind-word"));
        var without = now with { Wizard = now.Wizard with { Deck = old.Wizard.Deck } };
        Assert.Same(without, CareerGear.Ruled(without, Pack));
    }

    [Fact]
    public void The_other_trainers_teach_their_level_0_cards_first_for_a_point()
    {
        var c = New("storm");
        c = c with { Wizard = c.Wizard with { Level = 12 } };
        var next = CareerSpells.Next(c, Pack, "fire")!;
        Assert.Equal(0, next.Spell.Level);
        Assert.Equal((1, null), (next.Points, next.WhyNot));
        c = CareerSpells.Learn(c, Pack, "fire");
        Assert.True(CareerSpells.IsTrained(c, next.Spell.Id));
        Assert.Equal(1, c.PointsSpent);
    }
}
