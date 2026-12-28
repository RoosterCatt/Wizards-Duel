using ArcanaDuel.Content;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.Play.Tests.Careers;

/// <summary>User, 2026-12-25: "the starter deck holds way too many copies. It should be like max 4 for every single spell, and then as you buy your own decks, then it goes up from 4 for both school spells and non-school spells."</summary>
public sealed class CareerDeckCopiesTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private static Career New() => Career.New(new Guid(1, 2, 3, new byte[8]), 7, "fire", Pack);

    [Fact]
    public void Without_a_bought_deck_every_spell_goes_in_four_times()
    {
        var c = New();
        var limits = RunGear.Limits(c.Wizard, Pack);
        Assert.Equal((4, 4), (limits.Copies, limits.SchoolCopies));
        var pool = CareerSpells.Pool(c, Pack, c.Wizard.Deck!);
        // Four in all: not four in the deck and more of them beside it.
        Assert.All(c.Trained, id => Assert.Equal(Math.Min(4, Pack.Spell(id).MaxCopies ?? 4), pool[id]));
    }

    [Fact]
    public void Bought_decks_hold_more_copies_the_higher_their_level()
    {
        var was = (Copies: 4, School: 4);
        for (int level = 5; level <= 180; level += 5)
        {
            var now = CareerGear.CopiesAt(level);
            Assert.True(now.Copies >= was.Copies && now.School >= was.School && now.School >= now.Copies, $"level {level}");
            was = now;
        }
        Assert.Equal((4, 5), CareerGear.CopiesAt(5));
        Assert.True(was.Copies > 4 && was.School > 4);
    }

    [Fact]
    public void The_worn_deck_piece_counts_and_a_roguelike_run_stays_as_it_is()
    {
        foreach (var piece in Pack.Gear.Where(g => g.Slot == "deck"))
        {
            var c = New();
            var limits = RunGear.Limits(c.Wizard with { Level = 180, GearWorn = new[] { piece.Id } }, Pack);
            var least = CareerGear.CopiesAt(piece.Level);
            Assert.True(limits.Copies >= least.Copies && limits.SchoolCopies >= least.School, piece.Id);
        }
        var run = RunGear.Limits(Runs.New(7, "fire", 1, Pack), Pack);
        Assert.Equal((4, 6), (run.Copies, run.SchoolCopies));
    }

    [Fact]
    public void A_deck_piece_says_what_it_really_gives_here()
    {
        var pools = RunPools.Of(Pack);
        var packed = CareerGear.Packed(Pack);
        Assert.Same(packed, CareerGear.Packed(Pack));
        Assert.Same(pools, RunPools.Of(packed));
        foreach (var piece in packed.Gear.Where(g => g.Slot == "deck"))
        {
            var room = RunGear.Limits(New().Wizard with { Level = 180, GearWorn = new[] { piece.Id } }, Pack);
            Assert.Equal((room.Copies, room.SchoolCopies), (piece.MaxCopies, piece.MaxSchoolCopies));
            Assert.Contains($"{room.Copies} of one card", GearText.DeckLine(piece));
        }
    }

    [Fact]
    public void A_career_from_before_the_rule_gets_it_when_it_is_opened()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wd-copies-" + Guid.NewGuid().ToString("N"));
        try
        {
            var c = New();
            var own = c.Trained.First(id => Pack.Spell(id).SchoolId == "fire");
            var old = c with { Wizard = c.Wizard with { Career = false, Deck = c.Wizard.Deck! with { Cards = new[] { new DeckCard(own, 6), new DeckCard(c.Trained.First(id => id != own), 1) } } } };
            var (game, _) = SoloCareer.Open(new CareerStore(folder), "Ann", 1, Pack, old);
            Assert.True(game!.Mine.Wizard.Career);
            Assert.Equal(4, RunGear.Limits(game.Mine.Wizard, Pack).SchoolCopies);
            Assert.Equal(4, DeckRules.Copies(game.Mine.Wizard.Deck!, own, false));               // what is too many comes out
            game.Dispose();
        }
        finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
    }
}
