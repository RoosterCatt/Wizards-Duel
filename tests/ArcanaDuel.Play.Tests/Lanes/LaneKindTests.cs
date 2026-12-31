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
    public void Every_cost_up_to_6_has_all_four_kinds_and_a_boss_of_the_tower_is_one_here()
    {
        for (int cost = 1; cost <= 6; cost++)
            foreach (var kind in new[] { LaneKind.Attack, LaneKind.Defend, LaneKind.Heal, LaneKind.Support })
                Assert.Contains(LaneCards.All, c => c.Cost == cost && c.Kind == kind);
        foreach (var card in LaneCards.All)
        {
            // User, 2026-12-30: "we should make a sub group for boss and call it mini boss so that the mini bosses are actually that".
            var there = LaneKit.Pack.Characters.First(c => c.Id == card.Id).Roguelike!.Kind;
            Assert.Equal((there == RoguelikeKind.Boss, there == RoguelikeKind.Miniboss), (card.Kind == LaneKind.Boss, card.Kind == LaneKind.Miniboss));
        }
        Assert.Equal((5, 16), (LaneCards.All.Count(c => c.Kind == LaneKind.Boss), LaneCards.All.Count(c => c.Kind == LaneKind.Miniboss)));
        Assert.Equal(5, LaneDeck.Starter().Monsters.Select(m => LaneCards.Of(m).Kind).Distinct().Count());
    }

    [Fact]
    public void The_cards_of_a_monster_fit_its_kind()
    {
        foreach (var card in LaneCards.All)
        {
            var helps = Spells(card.Id).Where(s => !LaneCards.Hurts(s)).ToArray();
            bool Shields(Spell s) => s.Effects.All(e => e is ShieldEffect);
            bool Softens(Spell s) => s.Effects.All(e => e is WeaknessEffect or StunEffect);
            bool Heals(Spell s) => s.Effects.Any(e => e is HealEffect or HotEffect);
            bool Boosts(Spell s) => s.Effects.All(e => e is BladeEffect or TrapEffect or WeaknessEffect);
            switch (card.Kind)
            {
                case LaneKind.Defend: Assert.True(helps.Length == 3 && helps.All(s => Shields(s) || Softens(s)), card.Id); break;
                case LaneKind.Heal: Assert.True(helps.Length == 3 && helps.All(Heals), card.Id); break;
                case LaneKind.Support: Assert.True(helps.Length == 3 && helps.All(Boosts), card.Id); break;
                case LaneKind.Boss or LaneKind.Miniboss: Assert.True(helps.Any(Shields) && helps.Any(s => Heals(s) || Softens(s)) && helps.Any(Boosts) && Spells(card.Id).Any(s => LaneCards.Hurts(s) && s.Mode == TargetMode.AllEnemies), card.Id); break;
                default: Assert.True(helps.All(s => !Shields(s) && !Heals(s)), card.Id); break;
            }
        }
    }

    /// <summary>User, 2026-12-30: "any monsters that are the same school and the same pip cost should have some level of variety".</summary>
    [Fact]
    public void No_two_of_the_same_school_and_cost_play_alike()
    {
        string School(LaneCard c) => LaneKit.Pack.Characters.First(x => x.Id == c.Id).Build.SchoolId;
        var alike = LaneCards.All.GroupBy(c => (School(c), c.Cost, Kind: c.Kind.IsBoss() ? LaneKind.Boss : c.Kind)).SelectMany(g => g.SelectMany((a, i) => g.Skip(i + 1).Select(b => (a, b))))
            .Where(p => Spells(p.a.Id).Select(s => s.Id).Except(Spells(p.b.Id).Select(s => s.Id)).Count() < 1 || Spells(p.b.Id).Select(s => s.Id).Except(Spells(p.a.Id).Select(s => s.Id)).Count() < 1).Select(p => $"{p.a.Id} and {p.b.Id}");
        Assert.Empty(alike);
    }

    /// <summary>User, 2026-12-30: "We should make sure that there's at least a mini boss of every type."</summary>
    [Fact]
    public void Every_school_has_a_mini_boss() =>
        Assert.Empty(LanePack.Schools.Except(LaneCards.All.Where(c => c.Kind == LaneKind.Miniboss).Select(c => LaneKit.Pack.Characters.First(x => x.Id == c.Id).Build.SchoolId)));

    /// <summary>User, 2026-12-30: "some of the monsters have like a lot more health than I would think", a 5 had more than the 9 "Master Mr. Last Page".</summary>
    [Fact]
    public void Health_goes_with_the_cost()
    {
        foreach (var card in LaneCards.All)
            Assert.All(LaneCards.All.Where(o => o.Cost >= card.Cost + (card.Cost < 6 ? 2 : 3)), dear => Assert.True(dear.Health > card.Health, $"{card.Id} {card.Health}, {dear.Id} {dear.Health}"));
    }

    /// <summary>User, 2026-12-30: "The bosses seem very strong, so we should definitely tune", "what if we have them win around 58-60%". The attack on everybody was most of it.</summary>
    [Fact]
    public void A_boss_has_its_attack_on_everybody_only_once_in_its_deck()
    {
        foreach (var card in LaneCards.All.Where(c => c.Kind.IsBoss()))
        {
            var deck = LaneKit.Pack.Characters.First(c => c.Id == card.Id).Build.Deck!.Cards;
            Assert.True(deck.Count(c => c.Copies == 1 && LaneKit.Pack.AnySpell(c.SpellId) is { Mode: TargetMode.AllEnemies } s && LaneCards.Hurts(s)) == 1, card.Id);
        }
    }

    [Fact]
    public void A_mini_boss_fights_exactly_as_a_boss_does()
    {
        var card = LaneCards.All.First(c => c.Kind == LaneKind.Miniboss);
        var (small, large) = (LanePack.Make(SampleContent.StarterPack, [card]), LanePack.Make(SampleContent.StarterPack, [card with { Kind = LaneKind.Boss }]));
        Assert.Equal(Deck(large), Deck(small));
        static string[] Deck(ContentPack pack) => pack.Characters.First(c => c.Id == LaneCards.All.First(o => o.Kind == LaneKind.Miniboss).Id).Build.Deck!.Cards.Select(c => $"{c.Copies} {c.SpellId}").ToArray();
    }

    [Fact]
    public void What_every_minion_and_every_wizard_casts_is_said_in_words()
    {
        // User, 2026-12-30: "Mousing over minions should also show what they do", "i also want to be able to see what the starter deck is by mousing over the wizards".
        foreach (var kind in LaneKit.Pack.Minions)
        {
            var moves = LaneWords.Of(kind);
            Assert.Equal(kind.Ways.SelectMany(w => w).SelectMany(s => s.Spells).Select(s => s.Id).Distinct().Order(), moves.Select(m => m.Spell.Id).Order());
            Assert.All(moves, m => Assert.False(string.IsNullOrWhiteSpace(m.Does), $"{kind.Id} {m.Spell.Id}"));
        }
        foreach (string school in LanePack.Schools)
        {
            var moves = LaneWords.OfWizard(LaneKit.Pack, school);
            Assert.Equal(LaneKit.Pack.DeckById($"deck.wizard-{school}").Cards.Sum(c => c.Copies), moves.Sum(m => m.Copies));
            Assert.All(moves, m => Assert.False(string.IsNullOrWhiteSpace(m.Does), $"{school} {m.Spell.Id}"));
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
        var (friend, self, hits) = Casts(LaneKind.Heal, s => s.Effects.Any(e => e is HealEffect or HotEffect), friends: 4);         // enemies go for the weakest first: here that is its friend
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
            foreach (var cast in LaneDuel.WorkOut(LaneKit.Pack, seed, [LaneKit.Monster(1, 0, 0, One(LaneKind.Miniboss, 5)), LaneKit.Monster(2, 1, 0, One(LaneKind.Attack, 5))], false).Rounds.SelectMany(r => r.Casts))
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
            Assert.InRange(kinds.Count(k => k.IsBoss()), 0, 2);
        }
    }

    [Fact]
    public void A_spell_that_takes_all_pips_says_so()
    {
        var healer = LaneCards.All.First(c => c.Kind == LaneKind.Heal);
        var fairy = LaneWords.Of(LaneKit.Pack, healer).Single(m => m.Spell.Id == "life.tip-jar-fairy");
        Assert.True(fairy.Spell.IsX);
        Assert.EndsWith(" for each pip", fairy.Does);
        // With the signs of the cards, and the same numbers as in words.
        Assert.Contains("per {pip}", fairy.Signs);
        foreach (var card in LaneCards.All)
            foreach (var m in LaneWords.Of(LaneKit.Pack, card))
            {
                Assert.Contains("{", m.Signs);
                foreach (var number in m.Spell.Effects.OfType<DamageEffect>()) Assert.Contains($"{(int)Math.Round(number.Max * card.Damage / 100.0, MidpointRounding.AwayFromZero)}", m.Signs);
            }
        Assert.All(LaneWords.Of(LaneKit.Pack, healer).Where(m => !m.Spell.IsX), m => Assert.DoesNotContain("each pip", m.Does));
    }
}
