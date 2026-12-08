using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>A spell on all enemies against two teams of four (boss-4v8.md rule 5, 0.8.3): the player picks one enemy, its whole team is hit
/// and the other team is not. In an ordinary duel nothing is picked, as before.</summary>
public sealed class TeamTargetingTests
{
    private static readonly Seat Me = new(0, 0);
    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>The cheapest fire spell on all enemies that does damage (not an X card).</summary>
    private static Spell Wave => Pack.Spells.Where(s => s.Mode == TargetMode.AllEnemies && s.SchoolId == "fire" && s.IsDamaging && !s.IsX && s.GoesInDecks
        && s.ShadowPips == 0).OrderBy(s => s.PipCost).ThenBy(s => s.Id, StringComparer.Ordinal).First();

    private static DuelSession BossFight(int seed = 3)
    {
        var deck = DeckRules.New("mine", "Mine", "fire") with { Cards = new[] { new DeckCard(Wave.Id, Math.Min(4, Wave.MaxCopies ?? 4)) } };
        return DuelSession.Start(Pack, new BossChoices { School = "fire", Deck = deck, Seed = seed });
    }

    private static List<DuelStep> ToChoice(DuelSession s)
    {
        var seen = new List<DuelStep>();
        var clock = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            Assert.Null(s.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), "no turn");
            if (s.TryTake() is { } step) { seen.Add(step); s.Finished(step); } else s.WaitForWork(25);
        }
        return seen;
    }

    [Fact]
    public void Against_two_teams_the_card_asks_for_an_enemy_and_reaches_its_whole_team()
    {
        using var s = BossFight();
        ToChoice(s);
        var view = s.View;
        var options = Targeting.For(view, Wave);
        Assert.True(options.NeedsChoice);
        Assert.True(options.WholeTeam);
        Assert.False(options.Several);
        Assert.Equal(Enumerable.Range(0, 8).Select(p => new Seat(1, p)), options.Choices);
        Assert.Equal(Enumerable.Range(4, 4).Select(p => new Seat(1, p)), Targeting.Reached(view, Wave, new Seat(1, 6)));
        Assert.Equal(Enumerable.Range(0, 4).Select(p => new Seat(1, p)), Targeting.Reached(view, Wave, new Seat(1, 1)));
        Assert.Empty(Targeting.Reached(view, Wave, new Seat(0, 1)));                // a helper is no enemy
        Assert.False(Targeting.IsLegal(view, Wave, null));                           // it must be told which team
        Assert.True(Targeting.IsLegal(view, Wave, new Seat(1, 5)));
        Assert.Equal(new int?[] { 0, 0, 0, 0, 1, 1, 1, 1 }, view.Wizards.Where(w => w.Seat.Team == 1).OrderBy(w => w.Seat.Position).Select(w => w.Group));
        Assert.All(view.Wizards.Where(w => w.Seat.Team == 0), w => Assert.Null(w.Group));
        s.Flee();
    }

    [Fact]
    public void The_spell_lands_on_the_team_of_the_enemy_picked_and_not_on_the_other()
    {
        using var s = BossFight();
        ToChoice(s);
        DuelStep.Cast? mine = null;
        for (int i = 0; i < 24 && mine is null; i++)
        {
            var card = s.View.Hand.FirstOrDefault(c => c.Spell.Id == Wave.Id && c.CanPay);
            var result = card is null ? s.Pass() : s.Cast(card.Id, new Seat(1, 5));
            Assert.True(result.Accepted, result.Reason);
            mine = ToChoice(s).OfType<DuelStep.Cast>().FirstOrDefault(c => c.Caster == Me && c.Hits.Count > 0);
        }
        Assert.NotNull(mine);
        Assert.Equal(Enumerable.Range(4, 4).Select(p => new Seat(1, p)), mine!.Hits.Select(h => h.Target).OrderBy(t => t.Position));
        s.Flee();
    }

    [Fact]
    public void In_an_ordinary_duel_a_spell_on_all_enemies_still_asks_for_nobody()
    {
        using var s = DuelSession.Start(Pack, new DuelChoices { Seed = 5, SideSize = 4, PlayerSchool = "fire", OpponentSchool = "storm", Format = DuelFormat.PvE });
        ToChoice(s);
        var options = Targeting.For(s.View, Wave);
        Assert.False(options.NeedsChoice);
        Assert.False(options.WholeTeam);
        Assert.Equal(4, options.Affected.Count);
        Assert.All(s.View.Wizards, w => Assert.Null(w.Group));
        s.Flee();
    }

    [Fact]
    public void A_helper_aims_at_one_team_at_a_time()
    {
        // Every spell on all enemies a helper of the player casts hits four bosses at most, and all of one team.
        using var live = DuelSession.Start(Pack, new BossChoices { School = "storm", Seed = 9 });
        var steps = new List<DuelStep>();
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, 9).Run(TimeSpan.FromSeconds(120), steps.Add);
        var wide = steps.OfType<DuelStep.Cast>().Where(c => c.Caster.Team == 0 && c.Spell.Mode == TargetMode.AllEnemies && c.Hits.Count > 0).ToArray();
        Assert.NotEmpty(wide);
        Assert.All(wide, c =>
        {
            Assert.InRange(c.Hits.Count, 1, 4);
            Assert.Single(c.Hits.Select(h => h.Target.Position / DuelState.SplitSize).Distinct());
        });
    }
}
