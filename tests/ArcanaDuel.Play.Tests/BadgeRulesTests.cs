using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>Update 0.8.4.1, items 4 and 4a (user): badges come only from duels against Hard computers and people, the ones earned before stay;
/// damage and healing badges for one hit and one heal (user, 2026-12-22) up to 1 million with a common, uncommon and rare trim; a badge for an enemy hit brought to 0.
/// Each test names its control.</summary>
public sealed class BadgeRulesTests
{
    /// <summary>A duel of this version (badge rules 1) or of an older one (0). Its biggest hit and heal; the whole duel did four times as much, which earns nothing.</summary>
    private static DuelRecord Duel(OpponentKind against, DuelResult result = DuelResult.Won, int rules = 1, string school = "fire",
        int damage = 0, int healing = 0) =>
        new() { School = school, Result = result, SideSize = 1, Opponent = against, BadgeRules = rules, DamageDealt = 4 * damage, BiggestHit = damage, Healing = 4 * healing, BiggestHeal = healing, DamageTaken = 50 };

    private static Player With(params DuelRecord[] duels) => new("RoosterCat", DateTime.UtcNow, duels);

    private static string[] Earned(Player p) => Badges.EarnedBy(p).Select(b => b.Id).ToArray();

    [Fact]
    public void Only_wins_over_Hard_computers_and_people_count_now()
    {
        Assert.DoesNotContain("rank.1", Earned(With(Duel(OpponentKind.Gentle))));       // control: counting Gentle duels again fails here
        Assert.Contains("rank.1", Earned(With(Duel(OpponentKind.Hard))));
        Assert.Contains("rank.1", Earned(With(Duel(OpponentKind.People))));
        Assert.False(Badges.Find("rank.1")!.Earned(With(Duel(OpponentKind.Gentle))));
        Assert.True(Badges.Find("rank.1")!.Earned(With(Duel(OpponentKind.Hard))));
    }

    [Fact]
    public void Badges_earned_before_the_update_stay_but_old_Gentle_wins_do_not_help_new_ones()
    {
        // Ten Gentle wins from an older version: Ring Regular was earned then, and it stays.
        var old = Enumerable.Repeat(Duel(OpponentKind.Gentle, rules: 0), 10).ToArray();
        Assert.Contains("rank.10", Earned(With(old)));              // control: dropping FromBefore fails here
        Assert.Equal("Ring Regular", Badges.Worn(With(old) with { Badge = "rank.10" })?.Name);

        // Nine old Gentle wins and one new Hard win: rank 10 was not earned before and the old Gentle wins do not count now.
        var mixed = Enumerable.Repeat(Duel(OpponentKind.Gentle, rules: 0), 9).Append(Duel(OpponentKind.Hard)).ToArray();
        var ids = Earned(With(mixed));
        Assert.Contains("rank.1", ids);
        Assert.DoesNotContain("rank.10", ids);
    }

    [Fact]
    public void A_Gentle_duel_neither_keeps_a_streak_going_nor_ends_it()
    {
        var duels = new[]
        {
            Duel(OpponentKind.Hard), Duel(OpponentKind.Hard), Duel(OpponentKind.Hard),
            Duel(OpponentKind.Gentle, DuelResult.Lost),                                     // does not count: no break
            Duel(OpponentKind.Gentle),                                                       // does not count: no extra win
            Duel(OpponentKind.People), Duel(OpponentKind.Hard),
        };
        Assert.Equal(5, Badges.BestStreak(With(duels), "fire"));
        Assert.Contains("streak.fire.5", Earned(With(duels)));
        Assert.Equal(4, Badges.BestStreak(With(duels[..4].Concat(duels[5..6]).ToArray()), "fire"));
    }

    [Fact]
    public void A_tournament_against_Gentle_computers_alone_does_not_count_and_an_old_one_does()
    {
        var p = With();
        TournamentRecord Won(bool? gentle) => new() { Place = 1, Entrants = 8, Gentle = gentle };
        Assert.DoesNotContain("tournament.1", Earned(p with { Tournaments = new[] { Won(true) } }));
        Assert.Contains("tournament.1", Earned(p with { Tournaments = new[] { Won(false) } }));
        Assert.Contains("tournament.1", Earned(p with { Tournaments = new[] { Won(null) } }));      // from before the update
    }

    [Fact]
    public void Damage_and_healing_count_up_to_a_million_with_a_common_uncommon_and_rare_trim()
    {
        // The biggest hit counts: 6,000 and 10,000 damage against Hard and people make 10,000 as the best, not 16,000. A Gentle duel of 900,000 does not count.
        var p = With(Duel(OpponentKind.Hard, damage: 6_000), Duel(OpponentKind.People, damage: 10_000), Duel(OpponentKind.Gentle, damage: 900_000),
            Duel(OpponentKind.Hard, DuelResult.Lost, healing: 1_000_000));
        var ids = Earned(p);
        Assert.Equal(10_000, Badges.DamageDone(p));
        Assert.Equal(1_000_000, Badges.HealingDone(p));
        Assert.Contains("damage.1000", ids);
        Assert.Contains("damage.10000", ids);
        Assert.DoesNotContain("damage.50000", ids);                 // control: counting the Gentle duel (or the 16,000 of the two) would earn it
        foreach (int step in Badges.TotalSteps) Assert.Contains($"heal.{step}", ids);

        var looks = Badges.LooksFor(p, "ice").Select(l => l.Id).ToArray();
        Assert.Contains("look.damage.common", looks);
        Assert.DoesNotContain("look.damage.uncommon", looks);
        Assert.Contains("look.heal.common", looks);
        Assert.Contains("look.heal.uncommon", looks);
        Assert.Contains("look.heal.rare", looks);
        Assert.Equal(new[] { "common", "uncommon", "rare" },
            new[] { "look.heal.common", "look.heal.uncommon", "look.heal.rare" }.Select(id => Badges.FindLook(id)!.Rarity));
        Assert.Equal("Do 1,000,000 damage to one wizard in one hit.", Badges.Find("damage.1000000")!.How);
        Assert.Equal("Heal one wizard for 1,000,000 in one cast.", Badges.Find("heal.1000000")!.How);
    }

    [Fact]
    public void The_new_feats_and_every_badge_has_its_own_id_and_a_real_trim()
    {
        var p = With(Duel(OpponentKind.Hard) with { ZeroHits = 1, BiggestHeal = 1_200, Knockouts = 100 });
        var ids = Earned(p);
        Assert.Contains("feat.zero1", ids);
        Assert.DoesNotContain("feat.zero25", ids);
        Assert.Contains("feat.heal1000", ids);
        Assert.DoesNotContain("feat.heal3000", ids);
        Assert.Contains("feat.ko100", ids);
        Assert.Contains("feat.zero25", Earned(With(Enumerable.Repeat(Duel(OpponentKind.People, DuelResult.Lost) with { ZeroHits = 5 }, 5).ToArray())));

        Assert.Equal(Badges.All.Count, Badges.All.Select(b => b.Id).Distinct().Count());
        Assert.All(Badges.All.Where(b => b.Look is not null), b => Assert.NotNull(Badges.FindLook(b.Look)));
        Assert.Equal(Badges.Looks.Count, Badges.Looks.Select(l => l.Id).Distinct().Count());
    }

    [Fact]
    public void The_tally_counts_an_enemy_hit_brought_to_0_the_biggest_heal_and_marks_the_new_rules()
    {
        var pack = SampleContent.StarterPack;
        using var s = DuelSession.Start(pack, new DuelChoices { Seed = 3, SideSize = 1 });
        var view = s.View;
        Seat me = view.Player.Seat, enemy = new(1 - me.Team, 0);
        var damaging = pack.Spells.First(sp => sp.IsDamaging);
        var other = pack.Spells.First(sp => !sp.IsDamaging);
        CastHit Hit(Seat target, int damage = 0, int healing = 0) =>
            new(target, damage, healing, 0, false, false, false, false, false, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>());
        DuelStep.Cast Cast(Seat caster, Spell spell, int casterHealing, params CastHit[] hits) =>
            new(caster, spell, false, CastOutcome.Resolved, hits, casterHealing) { Before = view, After = view };

        var tally = new DuelTally(s.Plan, s.Own);
        tally.Add(Cast(enemy, damaging, 0, Hit(me)));                       // brought to 0: counts
        tally.Add(Cast(enemy, damaging, 0, Hit(me, damage: 120)));          // hurt: does not
        tally.Add(Cast(enemy, other, 0, Hit(me)));                          // not a damage spell: does not
        tally.Add(Cast(me, other, 300, Hit(me, healing: 700)));             // heals itself 700 + 300 = 1,000 with one cast
        tally.Add(Cast(me, other, 900));                                    // heals its caster 900
        tally.Add(new DuelStep.DuelOver(0, 4, false) { Before = view, After = view });

        var d = tally.Finished!;
        Assert.Equal(1, d.ZeroHits);                                        // control: removing the ZeroHits line in DuelTally fails here
        Assert.Equal(1_000, d.BiggestHeal);
        Assert.Equal(1, d.BadgeRules);
        Assert.Equal(120, d.DamageTaken);
    }

    [Fact]
    public void The_biggest_heal_is_what_one_wizard_got_of_one_cast_past_full_health_too_and_the_healing_done_stays_what_was_missing()
    {
        var pack = SampleContent.StarterPack;
        using var s = DuelSession.Start(pack, new DuelChoices { Seed = 3, SideSize = 2 });
        var view = s.View;
        Seat me = view.Player.Seat, friend = new(me.Team, 1), enemy = new(1 - me.Team, 0);
        var spell = pack.Spells.First(sp => sp.IsDamaging);
        CastHit Hit(Seat target, int damage = 0, int healing = 0, int drained = 0) =>
            new(target, damage, healing, drained, false, false, false, false, false, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>());
        DuelRecord Of(params (int CasterHealing, Dictionary<Seat, int> Over, CastHit[] Hits)[] casts)
        {
            var tally = new DuelTally(s.Plan, s.Own);
            foreach (var c in casts) tally.Add(new DuelStep.Cast(me, spell, false, CastOutcome.Resolved, c.Hits, c.CasterHealing) { Before = view, After = view, Overheal = c.Over });
            tally.Add(new DuelStep.DuelOver(0, 4, false) { Before = view, After = view });
            return tally.Finished!;
        }

        // A drain of 6,000,000 at full health: a heal of 3,000,000 of which nothing was missing.
        var drain = Of((0, new() { [me] = 3_000_000 }, [Hit(enemy, damage: 6_000_000)]));
        Assert.Equal((3_000_000, 0, 6_000_000), (drain.BiggestHeal, drain.Healing, drain.BiggestHit));
        // 400 and 300 over for a friend, 500 for the caster: the friend got the most. Two casts are not added up, nor are two wizards.
        var heal = Of((500, new() { [friend] = 300 }, [Hit(friend, healing: 400)]), (0, new(), [Hit(friend, healing: 600)]));
        Assert.Equal((700, 1_500), (heal.BiggestHeal, heal.Healing));
        // CONTROL: nothing over.
        Assert.Equal((500, 900), Of((500, new(), [Hit(friend, healing: 400)])) is var d ? (d.BiggestHeal, d.Healing) : default);
    }

    [Fact]
    public void A_badge_that_is_no_longer_earned_is_simply_not_worn()
    {
        // Earned by the 12,000 of a whole duel under the old rule; the best single hit and heal were 900.
        var p = With(Duel(OpponentKind.Hard, damage: 12_000, healing: 12_000) with { BiggestHit = 900, BiggestHeal = 900 })
            with { Badge = "damage.10000", Looks = new Dictionary<string, string> { ["fire"] = "look.damage.common" } };
        Assert.Null(Badges.Worn(p));
        Assert.Null(Badges.WornLook(p, "fire"));
        Assert.DoesNotContain(Earned(p), id => id.StartsWith("damage.", StringComparison.Ordinal) || id.StartsWith("heal.", StringComparison.Ordinal));
        // CONTROL: with a hit of 10,000 it is.
        Assert.Equal("damage.10000", Badges.Worn(p with { Duels = new[] { p.Duels[0] with { BiggestHit = 10_000 } } })?.Id);
    }
}
