using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// Item 10a (user, 0.8.4.1): the post-duel report counts EVERY wizard both sides. Its numbers for the player's own wizard are
/// re-derived here against <see cref="DuelTally"/> (a separate counter over the same steps) — an independent cross-check, not a
/// self-seeded one. Each test names its control.
/// </summary>
[Collection(Alone.Name)]
public sealed class BattleReportTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static (BattleReport Report, DuelRecord Me) Play(int seed, int side, DuelFormat format)
    {
        using var s = DuelSession.Start(Pack, new DuelChoices { Format = format, SideSize = side, Seed = seed, Difficulty = Difficulty.Easy });
        var tally = new DuelTally(s.Plan, s.Own);
        var report = new BattleReport();
        new AutoPlayer(s, AutoPlayer.Policy.Sensible, seed).Run(TimeSpan.FromSeconds(25), step => { tally.Add(step); report.Add(step); });
        Assert.NotNull(tally.Finished);
        return (report, tally.Finished!);
    }

    [Theory]
    [InlineData(3, 2, DuelFormat.PvE)]
    [InlineData(9, 3, DuelFormat.PvE)]
    [InlineData(21, 2, DuelFormat.PvPAlternating)]
    public void The_report_covers_both_sides_and_the_player_row_matches_the_duel_tally(int seed, int side, DuelFormat format)
    {
        var (report, me) = Play(seed, side, format);

        Assert.True(report.Done);
        // Every wizard both sides is a line (2 * side people, no minions counted).
        Assert.Equal(2 * side, report.Wizards.Count);
        Assert.All(report.Wizards, w => Assert.False(string.IsNullOrEmpty(w.Name)));

        var player = Assert.Single(report.Wizards, w => w.IsPlayer);

        // CONTROL vector: the player's own numbers, computed by the independent DuelTally, must equal the report's row.
        Assert.Equal(me.DamageDealt, player.DamageDealt);
        Assert.Equal(me.DamageTaken, player.DamageTaken);
        Assert.Equal(me.Healing, player.Healing);
        Assert.Equal(me.Casts, player.Casts);
        Assert.Equal(me.Knockouts, player.Knockouts);
        Assert.Equal(me.BiggestHit, player.BiggestHit);
        Assert.Equal(me.BiggestHitSpell, player.BiggestHitSpell);
        Assert.Equal(me.TimesDown > 0, player.Down);
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(9, 3)]
    public void The_wizard_who_did_the_most_damage_is_named(int seed, int side)
    {
        var (report, _) = Play(seed, side, DuelFormat.PvE);
        if (report.Wizards.All(w => w.DamageDealt == 0)) { Assert.Null(report.MostDamage); return; }

        var top = report.Wizards.Where(w => w.DamageDealt > 0).Max(w => w.DamageDealt);
        Assert.NotNull(report.MostDamage);
        var most = report.Wizards.Single(w => w.Seat == report.MostDamage!.Value);
        Assert.Equal(top, most.DamageDealt);                       // control: MostDamage points at a non-top wizard → fails
        var biggest = report.Wizards.Where(w => w.BiggestHit > 0);
        Assert.All(biggest, w => Assert.False(string.IsNullOrEmpty(w.BiggestHitSpellName)));   // the display name is filled when there was a hit
    }
}
