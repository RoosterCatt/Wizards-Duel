using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Lanes;
using Xunit;

namespace ArcanaDuel.Play.Tests.Lanes;

/// <summary>"we should make it have four different types: attack, defend, healer, and support ... defenders shield, healers heal, support makes others do more damage" and "add a 5th monster type called boss" (user, 2026-12-29).</summary>
public sealed class LaneKindTests
{
    private static Spell[] Spells(string id) => LaneKit.Pack.Characters.First(c => c.Id == id).Build.Deck!.Cards.Select(c => LaneKit.Pack.AnySpell(c.SpellId)!).ToArray();
    private static string One(LaneKind kind, int cost) => LaneCards.All.First(c => c.Kind == kind && c.Cost == cost).Id;

    [Fact]
    public void Every_cost_up_to_6_has_all_four_kinds_and_every_boss_of_the_tower_is_a_boss()
    {
        for (int cost = 1; cost <= 6; cost++)
            foreach (var kind in new[] { LaneKind.Attack, LaneKind.Defend, LaneKind.Heal, LaneKind.Support })
                Assert.Contains(LaneCards.All, c => c.Cost == cost && c.Kind == kind);
        foreach (var card in LaneCards.All)
            Assert.Equal(LaneKit.Pack.Characters.First(c => c.Id == card.Id).Roguelike!.Kind is RoguelikeKind.Boss or RoguelikeKind.Miniboss, card.Kind == LaneKind.Boss);
        Assert.Equal(20, LaneCards.All.Count(c => c.Kind == LaneKind.Boss));
        Assert.Equal(5, LaneDeck.Starter().Monsters.Select(m => LaneCards.Of(m).Kind).Distinct().Count());
    }

    [Fact]
    public void The_cards_of_a_monster_fit_its_kind()
    {
        foreach (var card in LaneCards.All)
        {
            var helps = Spells(card.Id).Where(s => !LaneCards.Hurts(s)).ToArray();
            bool Shields(Spell s) => s.Effects.All(e => e is ShieldEffect);
            bool Heals(Spell s) => s.Effects.All(e => e is HealEffect);
            bool Boosts(Spell s) => s.Effects.All(e => e is BladeEffect or TrapEffect or WeaknessEffect);
            switch (card.Kind)
            {
                case LaneKind.Defend: Assert.True(helps.Length == 3 && helps.All(Shields), card.Id); break;
                case LaneKind.Heal: Assert.True(helps.Length == 3 && helps.All(Heals), card.Id); break;
                case LaneKind.Support: Assert.True(helps.Length == 3 && helps.All(Boosts), card.Id); break;
                case LaneKind.Boss: Assert.True(helps.Any(Shields) && helps.Any(Heals) && helps.Any(Boosts) && Spells(card.Id).Any(s => LaneCards.Hurts(s) && s.Mode == TargetMode.AllEnemies), card.Id); break;
                default: Assert.True(helps.All(s => !Shields(s) && !Heals(s)), card.Id); break;
            }
        }
    }

    /// <summary>What a kind casts on its friends in many duels of two against two, and how often it attacks.</summary>
    private static (int OnFriend, int OnSelf, int Hits) Casts(LaneKind kind, Func<Spell, bool> which, int friends = 4)
    {
        int friend = 0, self = 0, hits = 0;
        for (int seed = 0; seed < 30; seed++)
        {
            LaneFighter[] all = [LaneKit.Monster(1, 0, 0, One(kind, 4)), LaneKit.Monster(3, 0, 1, One(LaneKind.Attack, friends)), LaneKit.Monster(2, 1, 0, One(LaneKind.Attack, 4)), LaneKit.Monster(4, 1, 1, One(LaneKind.Attack, 4))];
            foreach (var cast in LaneDuel.WorkOut(LaneKit.Pack, seed, all, false).Rounds.SelectMany(r => r.Casts).Where(c => c.Who == 1))
            {
                var spell = LaneKit.Pack.AnySpell(cast.SpellId)!;
                if (LaneCards.Hurts(spell)) hits++;
                else if (which(spell)) { if (cast.On.Contains(3)) friend++; else if (cast.On.Contains(1)) self++; }
            }
        }
        return (friend, self, hits);
    }

    [Fact]
    public void A_healer_heals_its_friend_and_attacks_too()
    {
        var (friend, self, hits) = Casts(LaneKind.Heal, s => s.Effects.Any(e => e is HealEffect), friends: 2);         // enemies go for the weakest first: here that is its friend
        Assert.True(friend >= 8 && hits >= 30, $"{friend} heals, {hits} attacks, {self} on itself");
        Assert.Equal(0, Casts(LaneKind.Attack, s => s.Effects.Any(e => e is HealEffect)).OnFriend);            // control
    }

    [Fact]
    public void A_defender_shields_its_friend_and_attacks_too()
    {
        var (friend, _, hits) = Casts(LaneKind.Defend, s => s.Effects.Any(e => e is ShieldEffect));
        Assert.True(friend >= 20 && hits >= 30, $"{friend} shields, {hits} attacks");
    }

    [Fact]
    public void A_supporter_makes_its_friend_hit_harder_and_attacks_too()
    {
        var (friend, _, hits) = Casts(LaneKind.Support, s => s.Effects.Any(e => e is BladeEffect));
        Assert.True(friend >= 20 && hits >= 30, $"{friend} blades, {hits} attacks");
    }

    [Fact]
    public void A_boss_looks_after_itself()
    {
        int own = 0;
        for (int seed = 0; seed < 20; seed++)
            foreach (var cast in LaneDuel.WorkOut(LaneKit.Pack, seed, [LaneKit.Monster(1, 0, 0, One(LaneKind.Boss, 5)), LaneKit.Monster(2, 1, 0, One(LaneKind.Attack, 5))], false).Rounds.SelectMany(r => r.Casts))
                if (cast.Who == 1 && !LaneCards.Hurts(LaneKit.Pack.AnySpell(cast.SpellId)!) && cast.On.Contains(1)) own++;
        Assert.True(own >= 15, $"{own}");
    }

    [Fact]
    public void A_deck_by_chance_mixes_the_kinds()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            var kinds = LaneDeck.Random(SampleContent.StarterPack, seed).Monsters.Select(m => LaneCards.Of(m).Kind).ToArray();
            Assert.True(kinds.Distinct().Count() >= 4, $"seed {seed}: {string.Join(' ', kinds)}");
            Assert.InRange(kinds.Count(k => k == LaneKind.Boss), 0, 2);
        }
    }

    [Fact]
    public void A_spell_that_takes_all_pips_says_so()
    {
        var healer = LaneCards.All.First(c => c.Kind == LaneKind.Heal);
        var fairy = LaneWords.Of(LaneKit.Pack, healer).Single(m => m.Spell.Id == "life.tip-jar-fairy");
        Assert.True(fairy.Spell.IsX);
        Assert.EndsWith(" for each pip", fairy.Does);
        Assert.All(LaneWords.Of(LaneKit.Pack, healer).Where(m => !m.Spell.IsX), m => Assert.DoesNotContain("each pip", m.Does));
    }
}
