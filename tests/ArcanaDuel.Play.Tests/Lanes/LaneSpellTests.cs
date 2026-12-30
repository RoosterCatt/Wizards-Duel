using ArcanaDuel.Core;
using ArcanaDuel.Play.Lanes;
using Xunit;

namespace ArcanaDuel.Play.Tests.Lanes;

/// <summary>The side deck (user, 2026-12-29: "gives you random spells that benefit monsters or harm monsters").</summary>
public sealed class LaneSpellTests
{
    private const string Heal = "life.tip-jar-fairy", Hit = "fire.spark", Trap = "death.ill-omen", Stun = "myth.camera-flash", All = "ice.rimeball-lob", Big = "storm.squall-ray", Blade = "myth.motivational-poster";
    private const string Bunny = LaneKit.Cheap;
    private static readonly string Dear = LaneCards.All.Last().Id;

    private static LaneDuelResult Duel(IReadOnlyList<LaneFighter> who, params LaneThrow[] thrown) => LaneDuel.WorkOut(LaneKit.Pack, 11, who, atWizard: false, thrown: thrown);
    /// <summary>Dice with which two of the dearest duel for more than this many rounds.</summary>
    private static int Long(int rounds) => Enumerable.Range(1, 500).First(seed => LaneDuel.WorkOut(LaneKit.Pack, seed, Two(Dear, Dear), false).Rounds.Count > rounds);
    private static LaneFighter[] Two(string a = Bunny, string b = Bunny) => [LaneKit.Monster(1, 0, 0, a), LaneKit.Monster(2, 1, 0, b)];

    [Fact]
    public void The_list_is_whole()
    {
        Assert.Equal(22, LaneSpells.All.Count);
        Assert.Equal((3, true, false), (LaneSpells.Of("ice.tidewall").Cost, LaneSpells.Of("ice.tidewall").Everyone, LaneSpells.Of("ice.tidewall").Harms));
        Assert.Equal(22, LaneSpells.All.Select(s => s.Id).Distinct().Count());
        foreach (var s in LaneSpells.All)
        {
            var spell = s.Of(LaneKit.Pack);
            Assert.InRange(s.Cost, 1, 4);
            Assert.Equal((s.Cost, 1.0), (spell.PipCost, spell.Accuracy));
            Assert.NotEmpty(CardSigns.Lines(spell));                        // the card says what it does
        }
        Assert.Null(LaneDeck.Starter().WhyNot(LaneKit.Pack));
        for (int seed = 0; seed < 60; seed++) Assert.Null(LaneDeck.Random(LaneKit.Pack, seed).WhyNot(LaneKit.Pack));
        Assert.Contains("needs 6 spells", (LaneDeck.Starter() with { Spells = [Heal] }).WhyNot(LaneKit.Pack));
        Assert.Contains("twice", (LaneDeck.Starter() with { Spells = [Heal, Heal, Hit, Trap, Stun, All] }).WhyNot(LaneKit.Pack));
        Assert.Contains("does not exist", (LaneDeck.Starter() with { Spells = [Heal, "fire.nothing", Hit, Trap, Stun, All] }).WhyNot(LaneKit.Pack));
    }

    [Fact]
    public void Every_side_spell_is_in_one_group_and_the_groups_hold_them_all()
    {
        // User, 2026-12-30: "we should organize the side spells by type as well".
        Assert.Equal([5, 4, 3, 4, 6], Enum.GetValues<LaneSpellType>().Select(t => LaneSpells.In(t).Count));
        Assert.Equal(LaneSpells.All.Select(s => s.Id).Order(), Enum.GetValues<LaneSpellType>().SelectMany(LaneSpells.In).Select(s => s.Id).Order());
        foreach (var type in Enum.GetValues<LaneSpellType>())
        {
            Assert.All(LaneSpells.In(type), s => Assert.Equal(type, s.Type));
            Assert.Equal(LaneSpells.In(type).Select(s => s.Cost).Order(), LaneSpells.In(type).Select(s => s.Cost));       // the cheapest first
        }
        Assert.Equal((LaneSpellType.Boost, LaneSpellType.Weaken, LaneSpellType.Protect), (LaneSpells.Of("death.ill-omen").Type, LaneSpells.Of("myth.camera-flash").Type, LaneSpells.Of("ice.igloo-to-go").Type));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void It_lands_first_in_its_round_for_exactly_its_amount_and_nothing_before_it_changes(int round)
    {
        var who = Two(Dear, Dear);
        int seed = Long(round);
        var (without, with) = (LaneDuel.WorkOut(LaneKit.Pack, seed, who, false), LaneDuel.WorkOut(LaneKit.Pack, seed, who, false, thrown: [new LaneThrow(round, 0, Hit, 0)]));
        for (int r = 0; r < round - 1; r++) Assert.Equal(Told(without.Rounds[r]), Told(with.Rounds[r]));
        var first = with.Rounds[round - 1].Casts[0];
        Assert.Equal((LaneCast.Outside(0), Hit, true, 0), (first.Who, first.SpellId, first.Landed, first.Thrower));
        Assert.Equal([2], first.On);
        int before = round == 1 ? LaneCards.Of(Dear).Health : without.Rounds[round - 2].Health[2];
        Assert.Equal(before - 325, first.Health[2]);
        Assert.All(with.Rounds.SelectMany(r => r.Casts).Skip(1).Where(c => c != first), c => Assert.Null(c.Thrower));
        static string Told(LaneRound r) => string.Join(' ', r.Casts.Select(c => $"{c.Who} {c.SpellId} {c.Landed} {string.Join(',', c.Health)}"));
    }

    [Fact]
    public void Harm_goes_to_the_weakest_help_to_the_most_hurt_and_a_blade_to_the_strongest()
    {
        LaneFighter[] who = [LaneKit.Monster(1, 0, 0, Dear), LaneKit.Monster(3, 0, 1, Bunny) with { Seat = LanePack.MonsterSeat(Bunny, 20) }, LaneKit.Monster(2, 1, 0, Dear), LaneKit.Monster(4, 1, 1, Bunny)];
        int On(string spell, int at = 0) => Duel(who, new LaneThrow(1, 0, spell, at)).Rounds[0].Casts[0].On.Single();
        Assert.Equal(4, On(Hit));
        Assert.Equal(2, On(Stun));
        Assert.Equal(2, On(Trap));
        Assert.Equal(3, On(Heal));
        Assert.Equal(1, On(Blade));
        // Picked: that one, if it is on the right side.
        Assert.Equal(2, On(Hit, 2));
        Assert.Equal(4, On(Hit, 1));
        Assert.Equal(1, On(Heal, 1));
        Assert.Equal(4, On(Hit, 99));
        Assert.Equal([2, 4], Duel(who, new LaneThrow(1, 0, All, 0)).Rounds[0].Casts[0].On.Order());
    }

    [Fact]
    public void Harm_reaches_no_wizard_behind_guards()
    {
        LaneFighter[] who = [LaneKit.Monster(1, 0, 0, Dear), new(-11, 1, 0, LanePack.WizardSeat(LaneKit.Pack, "ice", 50), 1), new(-12, 1, 1, LanePack.GuardSeat("minion.fairy", 400), 1)];
        foreach (int at in new[] { 0, -11 })
            foreach (string spell in new[] { Big, All })
                Assert.Equal([-12], LaneDuel.WorkOut(LaneKit.Pack, 3, who, true, 4, [new LaneThrow(1, 0, spell, at)]).Rounds[0].Casts[0].On);
    }

    [Fact]
    public void A_hit_can_end_a_duel_and_a_stun_takes_a_turn()
    {
        var ended = Duel(Two(), new LaneThrow(1, 1, Big, 0));
        Assert.Equal(1, ended.Winner);
        Assert.Single(Assert.Single(ended.Rounds).Casts);
        var stunned = LaneDuel.WorkOut(LaneKit.Pack, Long(2), Two(Dear, Dear), false, thrown: [new LaneThrow(2, 0, Stun, 0)]).Rounds[1];
        Assert.DoesNotContain(stunned.Casts, c => c.Who == 2);
    }

    [Fact]
    public void Its_numbers_never_grow_with_the_rounds()
    {
        // Round 8 is half as much again for the monsters. Some have a shield or a trap on them, so many duels are asked.
        var hits = Enumerable.Range(1, 120).Select(seed => LaneDuel.WorkOut(LaneKit.Pack, seed, Two(Dear, Dear), false, thrown: [new LaneThrow(LaneDuel.Grows + 1, 0, Hit, 0)]))
            .Where(r => r.Rounds.Count > LaneDuel.Grows).Select(r => r.Rounds[LaneDuel.Grows - 1].Health[2] - r.Rounds[LaneDuel.Grows].Casts[0].Health[2]).ToArray();
        Assert.Contains(325, hits);
        Assert.DoesNotContain(488, hits);
    }

    [Theory]
    [InlineData("ice.igloo-to-go")]
    [InlineData("life.moss-mattress")]
    [InlineData("ice.bastion-pane")]
    public void What_protects_goes_to_a_guard_not_to_the_wizard_nobody_can_hurt(string spell)
    {
        LaneFighter[] who = [new(-1, 0, 0, LanePack.WizardSeat(LaneKit.Pack, "ice", LanePack.WizardHealth("ice")), 1), new(-2, 0, 1, LanePack.GuardSeat("minion.fairy", LanePack.GuardHealth(LaneKit.Pack.Minions.First(m => m.Id == "minion.fairy"))), 1), LaneKit.Monster(2, 1, 0, Dear)];
        foreach (int at in new[] { 0, -1 })
            Assert.Equal([-2], LaneDuel.WorkOut(LaneKit.Pack, 3, who, true, 4, [new LaneThrow(1, 0, spell, at)]).Rounds[0].Casts[0].On);
    }

    [Fact]
    public void A_second_stun_looks_for_somebody_else_and_one_that_is_blocked_says_so()
    {
        LaneFighter[] who = [LaneKit.Monster(1, 0, 0, Dear), LaneKit.Monster(2, 1, 0, Dear), LaneKit.Monster(4, 1, 1, Bunny)];
        var casts = Duel(who, new LaneThrow(1, 0, Stun, 0), new LaneThrow(1, 0, Stun, 0), new LaneThrow(1, 0, Stun, 0)).Rounds[0].Casts;
        Assert.Equal([2], casts[0].On);
        Assert.Equal([4], casts[1].On);
        Assert.Equal((true, true, false), (casts[0].Landed, casts[1].Landed, casts[2].Landed));
    }

    // ---- in a match

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void The_first_thrown_lands_first_and_what_could_not_land_any_more_is_paid_back(int first)
    {
        var m = New();
        for (int side = 0; side < 2; side++)
        {
            m.Side(side).Hand[0] = LaneCards.Of(Bunny);
            Assert.True(m.Play(side, 0, 1));
            m.Side(side).Spells[0] = LaneSpells.Of(Big);
        }
        while (m.Fights.Count == 0) Assert.True(m.Step());
        var f = m.Fights[0];
        m.Side(0).Pips = m.Side(1).Pips = 5000;
        Assert.True(m.Play(first, 4, f.Id));
        Assert.True(m.Step());
        Assert.True(m.Play(1 - first, 4, f.Id));
        while (m.Fights.Contains(f)) Assert.True(m.Step());
        Assert.Equal(first, m.Monsters.Single().Side);
        Assert.Contains(m.News, n => n.Kind == LaneNewsKind.PipsBack && n.Side == 1 - first);
        Assert.DoesNotContain(m.News, n => n.Kind == LaneNewsKind.PipsBack && n.Side == first);
        Assert.Equal(4000, m.Side(1 - first).Pips - m.Side(first).Pips);
    }
    private static LaneDuelResult Known(LaneFight f) => f.Work!.Result;

    private static LaneMatch New(int seed = 1, params string[] spells) => new(LaneKit.Pack, LaneDeck.Starter() with { Spells = spells.Concat(LaneSpells.All.Select(s => s.Id).Where(s => !spells.Contains(s))).Take(6).ToArray() }, LaneDeck.Starter("ice"), seed, inline: true);

    /// <summary>A duel in the middle lane, both with full pips.</summary>
    private static (LaneMatch Match, LaneFight Fight) Fighting(int seed = 1)
    {
        var m = New(seed);
        for (int side = 0; side < 2; side++)
        {
            int hand = Array.IndexOf(m.Side(side).Hand, m.Side(side).Hand.MaxBy(c => c.Cost)!);
            while (m.WhyNot(side, hand, 1) is not null) Assert.True(m.Step());
            Assert.True(m.Play(side, hand, 1));
        }
        while (m.Fights.Count == 0 || m.Fights[0].Round < 1) Assert.True(m.Step());
        return (m, m.Fights[0]);
    }

    [Fact]
    public void The_hand_has_two_side_spells_out_of_six_and_the_monsters_come_as_before()
    {
        var m = New();
        var me = m.Side(0);
        Assert.Equal(2, me.Spells.Length);
        Assert.Equal(6, me.Spells.Concat(me.SpellPile).Distinct().Count());
        Assert.Equal((me.Hand[3].Id, me.Spells[0].Id, me.Spells[1].Id, null, null), (me.CardAt(3), me.CardAt(4), me.CardAt(5), me.CardAt(6), me.CardAt(-1)));
    }

    [Fact]
    public void A_thrown_one_costs_its_pips_hangs_over_the_duel_and_lands_in_the_next_round()
    {
        var (m, f) = Enumerable.Range(1, 60).Select(Fighting).First(x =>
        {
            while (x.Match.Fights.Contains(x.Fight) && (x.Match.Side(0).Pips < 4000 || x.Fight.Ends <= x.Match.Now + 3)) Assert.True(x.Match.Step());
            return x.Match.Fights.Contains(x.Fight) && Known(x.Fight).Rounds.Count > x.Fight.Round + 1;
        });
        var spell = m.Side(0).Spells[0];
        int pips = m.Side(0).Pips, round = f.Round;
        Assert.NotNull(m.WhyNot(0, 4, 77));                                 // no such duel
        Assert.NotNull(m.WhyNot(0, 6, f.Id));
        Assert.True(m.Play(0, 4, f.Id));
        Assert.Equal(pips - spell.Cost * 1000, m.Side(0).Pips);
        Assert.NotEqual(spell, m.Side(0).Spells[0]);
        Assert.Same(spell, m.Side(0).SpellPile.Last());
        Assert.Equal((0, spell.Id, 0), Assert.Single(f.Waiting));
        while (f.Round == round) Assert.True(m.Step());
        Assert.Empty(f.Waiting);
        Assert.Equal((0, spell.Id), (f.Now!.Casts[0].Thrower, f.Now.Casts[0].SpellId));
    }

    [Fact]
    public void One_that_comes_too_late_gives_its_pips_back()
    {
        for (int seed = 1; seed < 200; seed++)
        {
            var (m, f) = Fighting(seed);
            while (m.Fights.Contains(f) && !(Known(f).Winner is not null && f.Round >= Known(f).Rounds.Count)) Assert.True(m.Step());
            if (!m.Fights.Contains(f) || m.Side(1).Pips < 4000 || m.Side(1).Pips > 5000) continue;
            int cost = m.Side(1).Spells[1].Cost;
            Assert.True(m.Play(1, 5, f.Id));
            int pips = m.Side(1).Pips;
            while (m.Fights.Contains(f)) { Assert.True(m.Step()); pips += LaneRules.PipsPerStep; }
            Assert.Contains(m.News, n => n is { Kind: LaneNewsKind.PipsBack, Side: 1 });
            Assert.Equal(Math.Min(LaneRules.MostPips, pips + cost * 1000), m.Side(1).Pips);
            return;
        }
        Assert.Fail("no duel like that");
    }

    [Fact]
    public void Between_duels_only_a_heal_reaches_the_guards_that_are_hurt()
    {
        for (int seed = 1; ; seed++)
        {
            var m = New(seed, Heal, Hit);
            var me = m.Side(0);
            int heal = Array.FindIndex(me.Spells, s => s.Id == Heal), hit = Array.FindIndex(me.Spells, s => s.Id == Hit);
            if (heal < 0 || hit < 0) continue;
            Assert.Contains("hurt", m.WhyNot(0, 4 + heal, 0));
            Assert.Contains("duel", m.WhyNot(0, 4 + hit, 0));
            var (a, b) = (me.Guards[0], me.Guards[1]);
            a.Health = a.MaxHealth - 100;
            b.Health = 0;                                                   // down stays down
            Assert.True(m.Play(0, 4 + heal, 0));
            Assert.Equal((a.MaxHealth, 0), (a.Health, b.Health));
            Assert.Equal(4000, me.Pips);
            return;
        }
    }
}
