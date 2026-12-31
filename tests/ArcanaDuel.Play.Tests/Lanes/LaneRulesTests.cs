using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Lanes;
using Xunit;

namespace ArcanaDuel.Play.Tests.Lanes;

/// <summary>The one card file of the lanes, for all tests here.</summary>
internal static class LaneKit
{
    public static readonly ContentPack Pack = LanePack.Make(SampleContent.StarterPack);
    public static LaneFighter Monster(int id, int side, int place, string monster, int from = 1) => new(id, side, place, LanePack.MonsterSeat(monster, LaneCards.Of(monster).Health), from);
    public const string Cheap = "rogue.wandering-dust-bunny";
}

public sealed class GuardSeatTests
{
    private static DuelSetup.Built Built(params SeatPlan[] left) =>
        DuelSetup.Build(LaneKit.Pack, new DuelPlan(DuelFormat.PvE, 5, left, [LanePack.MonsterSeat(LaneKit.Cheap, 40)]) { Level = 50, NoMana = true, GrowsFrom = 7, DownIsOut = true }, new Seat(0, 0), _ => throw new InvalidOperationException());

    [Fact]
    public void A_wounded_creature_starts_wounded()
    {
        var bunny = Built(LanePack.GuardSeat("minion.fairy", 100)).State.TeamB[0];
        Assert.Equal(40, bunny.Health);
        Assert.Equal(LaneCards.Of(LaneKit.Cheap).Health, bunny.MaxHealth);
    }

    [Fact]
    public void A_guard_stands_there_with_the_health_it_has_left_and_hides_the_wizard()
    {
        var state = Built(LanePack.WizardSeat(LaneKit.Pack, "fire", 900), LanePack.GuardSeat("minion.fairy", 100)).State;
        var kind = LaneKit.Pack.Minions.First(m => m.Id == "minion.fairy");
        Assert.Equal((900, 100, LanePack.GuardHealth(kind)), (state.TeamA[0].Health, state.TeamA[1].Health, state.TeamA[1].MaxHealth));
        Assert.True(state.TeamA[0].BehindGuards);
        Assert.False(state.TeamA[1].BehindGuards);
        Assert.Same(state.TeamA[1], Assert.Single(state.EnemiesOf(state.TeamB[0])));
        Assert.Equal((7, true), (state.GrowsFrom!.Value, state.DownIsOut));
    }

    [Fact]
    public void Without_a_guard_nobody_hides() => Assert.False(Built(LanePack.WizardSeat(LaneKit.Pack, "fire", 900)).State.TeamA[0].BehindGuards);

    [Fact]
    public void A_guard_begins_its_list_again()
    {
        var built = Built(LanePack.GuardSeat("minion.guard-3", 100));
        var guard = built.State.TeamA[0];
        var kind = LaneKit.Pack.Minions.First(m => m.Id == "minion.guard-3");
        var plays = new GuardController(kind);
        for (int i = 0; i < 7; i++) guard.Pips.AddPip(power: true);
        var cast = Enumerable.Range(0, kind.Ways[0].Count + 1).Select(_ => plays.SelectAction(built.State, guard)).ToArray();
        Assert.All(cast, c => Assert.NotNull(c.Spell));
        Assert.Equal(cast[0].Spell!.Id, cast[^1].Spell!.Id);
        Assert.Equal(kind.Ways[0].Select(s => s.Spells[0].Id), cast[..^1].Select(c => c.Spell!.Id));
    }

    [Fact]
    public void A_guard_saves_for_a_dear_spell_and_does_a_free_one_meanwhile()
    {
        // Spreadsheet: 1, 0, 0 and 3 pips.
        var kind = LaneKit.Pack.Minions.First(m => m.Id == "minion.spreadsheet");
        var built = Built(LanePack.WizardSeat(LaneKit.Pack, "fire", 900), LanePack.GuardSeat(kind.Id, LanePack.GuardHealth(kind)));
        var guard = built.State.TeamA[1];
        var plays = new GuardController(kind);
        while (guard.Pips.Count < 1) guard.Pips.AddPip(power: false);
        var first = Enumerable.Range(0, 5).Select(_ => plays.SelectAction(built.State, guard).Spell!).ToArray();
        Assert.Equal([1, 0, 0, 0, 0], first.Select(s => s.PipCost));
        while (guard.Pips.Count < 3) guard.Pips.AddPip(power: false);
        Assert.Equal(3, plays.SelectAction(built.State, guard).Spell!.PipCost);
    }

    [Fact]
    public void A_guard_helps_whom_its_list_says_and_shields_only_somebody_who_can_be_hit()
    {
        int own = 0, forWizard = 0, shields = 0;
        foreach (var kind in LaneKit.Pack.Minions)
        {
            var built = Built(LanePack.WizardSeat(LaneKit.Pack, "fire", 900), LanePack.GuardSeat(kind.Id, LanePack.GuardHealth(kind)));
            var (wizard, guard) = (built.State.TeamA[0], built.State.TeamA[1]);
            for (int i = 0; i < 7; i++) guard.Pips.AddPip(power: true);
            var plays = new GuardController(kind);
            for (int i = 0; i < 20; i++)
            {
                var cast = plays.SelectAction(built.State, guard);
                if (cast.Spell is not { Mode: TargetMode.SelfOrAlly } spell) continue;
                if (spell.Effects.Any(e => e is ShieldEffect or AbsorbEffect)) { shields++; Assert.True(ReferenceEquals(guard, cast.Target), $"{kind.Id}: {spell.Id}"); continue; }
                var aims = kind.Ways.SelectMany(w => w).Where(s => s.Spells.Any(x => x.Id == spell.Id)).Select(s => s.Aim).ToArray();
                if (aims.All(a => a == MinionAim.Self)) { own++; Assert.Same(guard, cast.Target); }
                else if (aims.All(a => a == MinionAim.Wizard)) { forWizard++; Assert.True(ReferenceEquals(wizard, cast.Target), $"{kind.Id}: {spell.Id}"); }
            }
        }
        Assert.True(own > 0 && forWizard > 0 && shields > 0, $"{own} {forWizard} {shields}");
    }

    [Fact]
    public void A_guard_takes_nothing_away_when_there_is_nothing_to_take()
    {
        foreach (var kind in LaneKit.Pack.Minions)
        {
            var built = Built(LanePack.WizardSeat(LaneKit.Pack, "fire", 900), LanePack.GuardSeat(kind.Id, LanePack.GuardHealth(kind)));
            var guard = built.State.TeamA[1];
            for (int i = 0; i < 7; i++) guard.Pips.AddPip(power: true);
            var plays = new GuardController(kind);
            for (int i = 0; i < 20; i++)
                if (plays.SelectAction(built.State, guard).Spell is { } spell) Assert.False(spell.Effects.All(e => e is CleanseEffect or DispelEffect or LengthenEffect), $"{kind.Id}: {spell.Id}");
        }
    }

    [Fact]
    public void A_plan_from_outside_with_a_guard_nobody_knows_is_refused()
    {
        DuelPlan Of(SeatPlan guard) => new(DuelFormat.PvE, 5, [guard], [LanePack.MonsterSeat(LaneKit.Cheap, 40)]);
        Assert.True(DuelSetup.HasCharacters(LaneKit.Pack, Of(LanePack.GuardSeat("minion.fairy", 100))));       // control
        Assert.False(DuelSetup.HasCharacters(LaneKit.Pack, Of(LanePack.GuardSeat("minion.nobody", 100))));
    }
}

public sealed class LaneCardsTests
{
    private static ContentPack Normal => SampleContent.StarterPack;

    [Fact]
    public void Every_enemy_that_can_be_fought_is_a_card() =>
        Assert.Equal(Normal.Characters.Where(LaneCards.IsMonster).Select(c => c.Id).Order(), LaneCards.All.Select(c => c.Id).Order());

    [Fact]
    public void Costs_go_from_1_to_9() => Assert.Equal(Enumerable.Range(1, 9), LaneCards.All.Select(c => c.Cost).Distinct().Order());

    [Fact]
    public void No_deck_summons_or_costs_more_than_4_and_each_has_enough_attacks()
    {
        foreach (var card in LaneCards.All)
        {
            var deck = LaneKit.Pack.Characters.First(c => c.Id == card.Id).Build.Deck!;
            var spells = deck.Cards.Select(c => (Spell: LaneKit.Pack.AnySpell(c.SpellId)!, c.Copies)).ToArray();
            Assert.All(spells, s => Assert.True(s.Spell.PipCost <= LanePack.MostPips && s.Spell.ShadowPips == 0 && s.Spell.SchoolPips.Count == 0 && !s.Spell.Summons.Any(), $"{card.Id}: {s.Spell.Id}"));
            Assert.True(spells.Count(s => LaneCards.Hurts(s.Spell)) >= 3, $"{card.Id} has too few attacks");
            Assert.True(spells.Any(s => LaneCards.Hurts(s.Spell) && s.Spell.PipCost <= 2), $"{card.Id} has no cheap attack");
        }
    }

    [Fact]
    public void Guards_cost_what_the_design_says()
    {
        Assert.Equal(48, Normal.Minions.Count);
        Assert.Equal(Normal.Minions.Select(m => m.Id).Order(), LaneMinions.All.Select(m => m.Id).Order());
        Assert.All(Normal.Minions, m => Assert.InRange(LaneCards.GuardCost(m) - m.Rank, 0, 1));
        Assert.True(LaneCards.IsAttacker(Normal.Minions.First(m => m.Id == "minion.guard-3")));
        Assert.False(LaneCards.IsAttacker(Normal.Minions.First(m => m.Id == "minion.fairy")));
    }

    /// <summary>User, 2026-12-30: "separate minions from if they attack, they heal, they defend, or if they support".</summary>
    [Fact]
    public void Every_minion_has_a_type_and_spells_that_fit_it()
    {
        foreach (var minion in LaneMinions.All)
        {
            var spells = LaneKit.Pack.Minions.First(m => m.Id == minion.Id).Ways[0].Select(s => s.Spells[0]).ToArray();
            Func<Spell, bool> fits = minion.Kind switch
            {
                LaneKind.Attack => LaneCards.Hurts,
                LaneKind.Defend => s => s.Effects.Any(e => e is ShieldEffect or AbsorbEffect or WeaknessEffect or StunEffect or ThreatEffect),
                LaneKind.Heal => s => s.Effects.Any(e => e is HealEffect or HotEffect),
                _ => s => s.Effects.Any(e => e is BladeEffect or TrapEffect or CharmEffect),
            };
            Assert.True(spells.Count(fits) * 3 >= spells.Length, $"{minion.Id} {minion.Kind}: {string.Join(' ', spells.Select(s => s.Id))}");
            Assert.True(spells.Sum(s => s.PipCost) <= spells.Length + 2, $"{minion.Id} waits for pips too often");
        }
        Assert.Equal(4, LaneMinions.All.Select(m => m.Kind).Distinct().Count());
    }

    /// <summary>User, 2026-12-30: "some of them don't really do any attacks, or their helps are kind of useless".</summary>
    [Fact]
    public void No_minion_has_a_turn_for_nothing()
    {
        foreach (var kind in LaneKit.Pack.Minions)
        {
            int idle = 0, turns = 0;
            for (int seed = 0; seed < 4; seed++)
                foreach (var round in LaneDuel.WorkOut(LaneKit.Pack, seed, [new(-1, 0, 0, LanePack.WizardSeat(LaneKit.Pack, "fire", LanePack.WizardHealth("fire")), 1), new(-2, 0, 1, LanePack.GuardSeat(kind.Id, LanePack.GuardHealth(kind)), 1), LaneKit.Monster(1, 1, 0, LaneCards.All.First(c => c.Cost == 4).Id)], true).Rounds)
                    if (round.Health[-2] > 0) { turns++; if (!round.Casts.Any(c => c.Who == -2)) idle++; }
            Assert.True(turns > 0 && idle * 3 <= turns, $"{kind.Id}: {idle} of {turns} turns for nothing");
        }
    }

    [Fact]
    public void The_starter_deck_can_be_played_and_has_something_cheap()
    {
        Assert.Null(LaneDeck.Starter().WhyNot(Normal));
        Assert.Contains(LaneDeck.Starter().Monsters, m => LaneCards.Of(m).Cost <= LaneRules.CheapStart);
    }

    [Fact]
    public void A_deck_that_breaks_a_rule_says_why()
    {
        var good = LaneDeck.Starter();
        Assert.Contains("cost", (good with { Guards = ["minion.librarian", "minion.director", "minion.egg"] }).WhyNot(Normal));
        Assert.Contains("twice", (good with { Guards = ["minion.egg", "minion.egg"] }).WhyNot(Normal));
        Assert.Contains("twice", (good with { Monsters = Enumerable.Repeat(LaneKit.Cheap, 8).ToArray() }).WhyNot(Normal));
        Assert.Contains("7", (good with { Monsters = good.Monsters.Skip(1).ToArray() }).WhyNot(Normal));
        Assert.NotNull((good with { School = "moon" }).WhyNot(Normal));
        Assert.Null((good with { Guards = [] }).WhyNot(Normal));
    }

    [Fact]
    public void Every_random_deck_can_be_played()
    {
        for (int seed = 0; seed < 300; seed++) Assert.Null(LaneDeck.Random(Normal, seed).WhyNot(Normal));
        Assert.Equal(LaneDeck.Random(Normal, 4).Monsters, LaneDeck.Random(Normal, 4).Monsters);
    }

    [Fact]
    public void The_normal_pack_is_untouched()
    {
        int before = Normal.Characters.First(c => c.Id == LaneKit.Cheap).Build.BaseMaxHealth;
        _ = LanePack.Make(Normal);
        Assert.Equal(55, before);
        Assert.Equal(before, Normal.Characters.First(c => c.Id == LaneKit.Cheap).Build.BaseMaxHealth);
    }
}

public sealed class LaneDuelTests
{
    private const string B = "rogue.candlewick-scout";
    private static string Text(LaneDuelResult r) => r.Winner + "|" + string.Join('|', r.Rounds.Select(Text));
    private static string Text(LaneRound r) => $"{r.Number}: {string.Join(',', r.Casts.Select(c => $"{c.Who}>{c.SpellId}>{string.Join('+', c.On)}>{c.Landed}"))} / {string.Join(',', r.Health.OrderBy(h => h.Key))}";
    private static LaneFighter[] Two => [LaneKit.Monster(1, 0, 0, LaneKit.Cheap), LaneKit.Monster(2, 1, 0, B)];

    [Fact]
    public void The_same_seed_gives_the_same_duel() =>
        Assert.Equal(Text(LaneDuel.WorkOut(LaneKit.Pack, 9, Two, false)), Text(LaneDuel.WorkOut(LaneKit.Pack, 9, Two, false)));

    [Fact]
    public void A_newcomer_changes_nothing_before_it_comes()
    {
        for (int seed = 0; seed < 12; seed++)
        {
            var alone = LaneDuel.WorkOut(LaneKit.Pack, seed, Two, false);
            if (alone.Rounds.Count < 3) continue;
            var joined = LaneDuel.WorkOut(LaneKit.Pack, seed, [.. Two, LaneKit.Monster(3, 0, 1, "rogue.one-eyed-hall-monitor", 3)], false);
            Assert.Equal(alone.Rounds.Take(2).Select(Text), joined.Rounds.Take(2).Select(Text));
            Assert.DoesNotContain(3, joined.Rounds[1].Health.Keys);
            Assert.Contains(3, joined.Rounds[2].Health.Keys);
        }
    }

    [Fact]
    public void It_never_goes_on_after_its_last_round_and_somebody_always_wins()
    {
        for (int seed = 0; seed < 25; seed++)
        {
            var r = LaneDuel.WorkOut(LaneKit.Pack, seed, Two, false);
            Assert.InRange(r.Rounds.Count, 1, LaneDuel.Rounds);
            Assert.NotNull(r.Winner);
            Assert.Equal(Enumerable.Range(1, r.Rounds.Count), r.Rounds.Select(x => x.Number));
        }
        Assert.Equal((10, 13, 16, 16), (LaneDuel.LastRound(0), LaneDuel.LastRound(1), LaneDuel.LastRound(2), LaneDuel.LastRound(5)));
    }

    [Fact]
    public void The_loser_by_share_is_beaten()
    {
        // Guards that only help never hurt each other: the last round decides, by the share of the health that is left.
        LaneFighter Guard(int id, int side, int health) => new(id, side, 0, LanePack.GuardSeat("minion.swarm", health), 1);
        int full = LanePack.GuardHealth(LaneKit.Pack.Minions.First(m => m.Id == "minion.swarm"));
        var r = LaneDuel.WorkOut(LaneKit.Pack, 3, [Guard(1, 0, full / 2), Guard(2, 1, full)], false);
        Assert.Equal((LaneDuel.Rounds, 1), (r.Rounds.Count, r.Winner));
    }

    [Fact]
    public void At_the_wizard_the_guards_fall_first()
    {
        int wizard = LanePack.WizardHealth("ice"), hurt = 0;
        for (int seed = 0; seed < 10; seed++)
        {
            LaneFighter[] all = [new(-1, 0, 0, LanePack.WizardSeat(LaneKit.Pack, "ice", wizard), 1), new(-2, 0, 1, LanePack.GuardSeat("minion.fairy", 300), 1),
                .. LaneCards.All.Where(c => c.Cost >= 8).Take(4).Select((c, i) => LaneKit.Monster(i + 1, 1, i, c.Id))];
            foreach (var r in LaneDuel.WorkOut(LaneKit.Pack, seed, all, true, 60).Rounds)
            {
                if (r.Casts.LastOrDefault(c => c.Health[-2] > 0) is { } up) Assert.Equal(wizard, up.Health[-1]);
                if (r.Health[-1] < wizard) { hurt++; Assert.Equal(0, r.Health[-2]); }
            }
        }
        Assert.True(hurt > 0);
    }
}

/// <summary>The numbers of the monsters: "Even them out by cost" (user, 2026-12-29).</summary>
public sealed class LaneNumbersTests
{
    [Fact]
    public void Same_cost_wins_about_half()
    {
        // A sample: of each cost the first, the middle and the last one, each against ten others at the most, both ways round. Against a single one it may well lose: the schools are not alike.
        var jobs = Enumerable.Range(1, 6).SelectMany(cost =>
        {
            var all = LaneCards.All.Where(c => c.Cost == cost).ToArray();
            return new[] { 0, all.Length / 2, all.Length - 1 }.SelectMany(i => Enumerable.Range(1, Math.Min(10, all.Length - 1)).Select(far => (Me: all[i], You: all[(i + far) % all.Length])));
        }).SelectMany(p => Enumerable.Range(0, 12).Select(s => (p.Me, p.You, s))).ToArray();
        var won = jobs.Select((j, n) => (j, n)).AsParallel().WithDegreeOfParallelism(4).Select(x =>
        {
            var (j, n) = x;                                       // every duel its own dice: the same ones for all would count one unlucky row many times
            bool first = j.s % 2 == 0;
            var (a, b) = first ? (j.Me, j.You) : (j.You, j.Me);
            var end = LaneDuel.WorkOut(LaneKit.Pack, n * 7919 + 13, [new(1, 0, 0, LanePack.MonsterSeat(a.Id, a.Health), 1), new(2, 1, 0, LanePack.MonsterSeat(b.Id, b.Health), 1)], false);
            return (j.Me.Id, Won: end.Winner == (first ? 0 : 1));
        }).ToArray();
        Assert.Empty(won.GroupBy(w => w.Id).Select(g => (g.Key, Share: g.Count(w => w.Won) / (double)g.Count())).Where(g => g.Share is < .25 or > .75).Select(g => $"{g.Key} wins {g.Share:0.00}"));
        Assert.InRange(won.Count(w => w.Won) / (double)won.Length, .42, .58);
    }

    [Fact]
    public void Dearer_monsters_are_stronger()
    {
        // Bosses by themselves: they have a spell more and help themselves, so their bare numbers are lower.
        foreach (var kind in LaneCards.All.GroupBy(c => c.Kind.IsBoss()))
        {
            var means = kind.GroupBy(c => c.Cost).OrderBy(g => g.Key).Select(g => (g.Key, Mean: g.Average(c => (double)c.Health * c.Damage))).ToArray();
            for (int i = 1; i < means.Length; i++) Assert.True(means[i].Mean > means[i - 1].Mean, $"boss {kind.Key}, cost {means[i].Key}");
        }
    }

    /// <summary>User, 2026-12-30: "bosses should still make a slight difference". Alone against each other a dear boss at least holds its own with the dearest of the others, which cost less.</summary>
    [Fact]
    public void A_dear_boss_is_worth_its_pips()
    {
        int top = LaneCards.All.Where(c => !c.Kind.IsBoss()).Max(c => c.Cost);
        var others = LaneCards.All.Where(c => c.Cost == top && !c.Kind.IsBoss()).ToArray();
        var bosses = LaneCards.All.Where(c => c.Cost > top).ToArray();
        Assert.All(bosses, b => Assert.True(b.Kind.IsBoss()));
        int won = 0, fought = 0;
        foreach (var boss in bosses)
            for (int s = 0; s < 40; s++, fought++)
            {
                var other = others[s / 2 % others.Length];
                LaneFighter[] who = [new(1, s % 2, 0, LanePack.MonsterSeat(boss.Id, boss.Health), 1), new(11, 1 - s % 2, 0, LanePack.MonsterSeat(other.Id, other.Health), 1)];
                if (LaneDuel.WorkOut(LaneKit.Pack, 7919 * s + boss.Health, who, false).Winner == s % 2) won++;
            }
        Assert.InRange(won / (double)fought, .52, .85);
    }
}
