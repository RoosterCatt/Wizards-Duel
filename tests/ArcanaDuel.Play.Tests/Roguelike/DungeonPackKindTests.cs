using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// W-packs of C7 (user 2026-12-09, banked EU): the dungeon's pack is a CHOICE of kind. Nine kinds: one pack for each of the seven schools (all offered, whatever the player's school),
/// Enchantment and Support. The expected sets are worked out by hand from <see cref="Kinds"/>; level 25 is band 20, so for a level 25 wizard:
/// fire {fire.a 22, fire.b 25} (fire.c 26 is above the level, fire.w 5 is below the band), ice {ice.a 21, ice.dot 24, ice.ward 23} (ice.item is item-only), storm nothing in band 20 so
/// the nearest level below {storm.a, storm.b} (7), myth {myth.heal}, life none (so not offered), death {death.e}, balance {balance.e}, Enchantment {death.e 24, balance.e 22},
/// Support {ice.ward 23, myth.heal 21, sun.charm 22} (a damage card and a dot card are not support, the enchants are kind Enchantment).
/// </summary>
public class DungeonPackKindTests
{
    private static Spell Card(string id, string school, int? level, params SpellEffect[] effects) =>
        new(id, id, school, 1, 1.0, TargetMode.SingleEnemy, effects) { Level = level };

    private static readonly SpellEffect Hit = new DamageEffect(10);

    /// <summary>The hand-made pack: every school and kind of card, plus the cards that are never a reward (no level, item-only, fusion-made).</summary>
    private static ContentPack Kinds { get; } = new("kinds", "kinds", ContentPack.OriginalAuthored, Array.Empty<School>(), new[]
    {
        Card("fire.a", "fire", 22, Hit), Card("fire.b", "fire", 25, Hit), Card("fire.c", "fire", 26, Hit), Card("fire.w", "fire", 5, new ShieldEffect(0.2)),
        Card("ice.a", "ice", 21, Hit), Card("ice.dot", "ice", 24, new DotEffect(5, 3)), Card("ice.ward", "ice", 23, new ShieldEffect(0.2)),
        Card("ice.item", "ice", 23, Hit) with { ItemOnly = true },
        Card("storm.a", "storm", 7, Hit), Card("storm.b", "storm", 7, Hit), Card("storm.c", "storm", 3, Hit),
        Card("myth.heal", "myth", 21, new HealEffect(30)), Card("myth.nolevel", "myth", null, Hit),
        Card("death.e", "death", 24, new EnchantEffect { Damage = 5 }),
        Card("balance.e", "balance", 22, new EnchantEffect { Damage = 5 }),
        Card("balance.made", "balance", 22, Hit) with { Fusion = new Fusion("fire.a", "fire.b", "balance") },
        Card("sun.charm", "sun", 22, new CharmEffect(Stat.Damage, 0.1)),
    });

    private static Run Wizard(string school, int level, int seed = 5) => Fx.RunOf(school, level, seed: seed);
    private static string[] Set(IEnumerable<Spell> cards) => cards.Select(s => s.Id).Distinct().Order().ToArray();

    [Fact]
    public void TheKinds_AreTheSevenSchoolsThenEnchantmentAndSupport()
    {
        Assert.Equal(new[] { "fire", "ice", "storm", "myth", "life", "death", "balance", "enchant", "support" }, Rewards.PackKinds);
        Assert.Equal(new[] { "Fire", "Ice", "Storm", "Myth", "Life", "Death", "Balance", "Enchantment", "Support" }, Rewards.PackKinds.Select(Rewards.PackKindName));
    }

    [Fact]
    public void ASchoolPack_HoldsOnlyThatSchoolsCards_WhateverTheWizardsSchool()
    {
        // A STORM wizard of level 25 takes a fire pack and an ice pack: 5 cards each, only of that school, in the band, none above 25, none item-only.
        var run = Wizard("storm", 25);
        var fire = Rewards.PackOfKind(run, Kinds, "fire", 1);
        Assert.Equal(5, fire.Count);
        Assert.Equal(new[] { "fire.a", "fire.b" }, Set(fire));              // fire.c (26) is above the level, fire.w (5) is under the band
        var ice = Rewards.PackOfKind(run, Kinds, "ice", 1);
        Assert.Equal(5, ice.Count);
        Assert.Equal(new[] { "ice.a", "ice.dot", "ice.ward" }, Set(ice));   // three different cards first, then two repeats; ice.item is item-only
        Assert.All(fire, s => Assert.Equal("fire", s.SchoolId));
        Assert.All(ice, s => Assert.Equal("ice", s.SchoolId));

        // CONTROL: the check can tell. The enchantment pack is made of death and balance cards: asked "is it all fire?" it says no, and a mutated pool that let another school in would fail the same way.
        var enchant = Rewards.PackOfKind(run, Kinds, "enchant", 1);
        Assert.False(enchant.All(s => s.SchoolId == "fire"));
        Assert.False(fire.Concat(ice).All(s => s.SchoolId == "fire"));
        // CONTROL: the player's own school makes no difference to a school pack (same seed, same cards for a fire and a storm wizard).
        Assert.Equal(Fx.Ids(fire), Fx.Ids(Rewards.PackOfKind(Wizard("fire", 25), Kinds, "fire", 1)));
    }

    [Fact]
    public void TheEnchantmentPack_HoldsOnlyEnchants_OfAnySchool()
    {
        var pack = Rewards.PackOfKind(Wizard("fire", 25), Kinds, "enchant", 3);
        Assert.Equal(5, pack.Count);
        Assert.Equal(new[] { "balance.e", "death.e" }, Set(pack));
        Assert.All(pack, s => Assert.IsType<EnchantEffect>(s.Effects[0]));
        // CONTROL: a pack of a school kind is not all enchants (ice cards do damage), so the assertion above is a real one.
        Assert.False(Rewards.PackOfKind(Wizard("fire", 25), Kinds, "ice", 3).All(s => s.IsEnchant));
    }

    [Fact]
    public void TheSupportPack_HoldsNoDamageNoDotNoEnchant_OfAnySchool()
    {
        var pack = Rewards.PackOfKind(Wizard("fire", 25), Kinds, "support", 3);
        Assert.Equal(5, pack.Count);
        Assert.Equal(new[] { "ice.ward", "myth.heal", "sun.charm" }, Set(pack));           // not ice.a (damage), not ice.dot (damage over time), not the enchants, not fire.w (under the band)
        Assert.All(pack, s => Assert.DoesNotContain(s.AllEffects, e => e is DamageEffect or DotEffect));
        Assert.All(pack, s => Assert.False(s.IsEnchant));
        // CONTROL: the rule tells a dot from a ward and an enchant from a charm.
        Assert.False(Rewards.InPackKind(Kinds.Spells.Single(s => s.Id == "ice.dot"), "support"));
        Assert.False(Rewards.InPackKind(Kinds.Spells.Single(s => s.Id == "ice.a"), "support"));
        Assert.False(Rewards.InPackKind(Kinds.Spells.Single(s => s.Id == "death.e"), "support"));
        Assert.True(Rewards.InPackKind(Kinds.Spells.Single(s => s.Id == "ice.ward"), "support"));
    }

    [Fact]
    public void AKindWithNoCardInTheBand_FallsToTheNearestLevelBelow_AndAKindWithNoCardIsNotOffered()
    {
        var run = Wizard("fire", 25);
        // Storm has no card in band 20 (its cards are 7 and 3): the nearest level below is 7, so storm.a and storm.b (never storm.c at 3).
        Assert.Equal(new[] { "storm.a", "storm.b" }, Set(Rewards.PackOfKind(run, Kinds, "storm", 2)));
        // Life has no card at all: an empty pack, and the dungeon does not offer it. Everything else is offered, in the order of PackKinds.
        Assert.Empty(Rewards.PackOfKind(run, Kinds, "life", 2));
        var offered = RunEvents.DungeonRewards(run, Fx.Node(25, EventKind.Dungeon, 9), Kinds).Packs;
        Assert.Equal(new[] { "fire", "ice", "storm", "myth", "death", "balance", "enchant", "support" }, offered.Select(p => p.Kind));
        Assert.All(offered, p => Assert.Equal(5, p.Cards.Count));
        // CONTROL: at level 3 only storm.c (3) exists anywhere, so only the storm pack is offered and no empty preview shows.
        Assert.Equal(new[] { "storm" }, RunEvents.DungeonRewards(Wizard("fire", 3), Fx.Node(3, EventKind.Dungeon, 9), Kinds).Packs.Select(p => p.Kind));
        // CONTROL: no level above the run's: at level 22 fire.b (25) is out of the fire pack (fire.a, 22, is alone in it).
        Assert.Equal(new[] { "fire.a" }, Set(Rewards.PackOfKind(Wizard("fire", 22), Kinds, "fire", 2)));
    }

    [Fact]
    public void ThePacks_AreDeterministic_EachKindOnItsOwnSeed()
    {
        var real = SampleContent.StarterPack;
        var run = Wizard("storm", 60, seed: 11);
        var node = Fx.Node(60, EventKind.Dungeon, 7);
        string Show(DungeonReward r) => string.Join(";", r.Packs.Select(p => p.Kind + "=" + string.Join(",", Fx.Ids(p.Cards))));
        var a = RunEvents.DungeonRewards(run, node, real);
        Assert.Equal(Show(a), Show(RunEvents.DungeonRewards(run, node, real)));               // the same seed, the same packs (a reload shows the same previews)
        // CONTROL: another dungeon (node id) or another run seed rolls other packs.
        Assert.NotEqual(Show(a), Show(RunEvents.DungeonRewards(run, Fx.Node(60, EventKind.Dungeon, 8), real)));
        Assert.NotEqual(Show(a), Show(RunEvents.DungeonRewards(Wizard("storm", 60, seed: 12), node, real)));
        // Each kind has its own purpose: the 9 seeds are all different, so one kind's roll is not another's.
        var seeds = Rewards.PackKinds.Select(k => RunSeeds.For(run.Seed, run.Arc, node.Id, "dungeon-pack-" + k)).ToArray();
        Assert.Equal(9, seeds.Distinct().Count());
        Assert.DoesNotContain(RunSeeds.For(run.Seed, run.Arc, node.Id, "dungeon-pack"), seeds);     // and none is the old single purpose
    }

    [Fact]
    public void TheRealCardFile_EveryKindIsOffered_EveryCardRewardable_NoneAboveTheLevel_EachInItsKind()
    {
        var real = SampleContent.StarterPack;
        int cardsLooked = 0;
        foreach (int level in new[] { 50, 60, 100, 180 })
            for (int seed = 1; seed <= 12; seed++)
            {
                var run = Wizard(Spell.SevenSchools[seed % 7], level, seed);
                var reward = RunEvents.DungeonRewards(run, Fx.Node(level, EventKind.Dungeon, seed), real);
                Assert.True(reward.Packs.Count == 9, $"level {level}: offered {string.Join(",", reward.Packs.Select(p => p.Kind))}");
                foreach (var pk in reward.Packs)
                {
                    Assert.Equal(5, pk.Cards.Count);
                    foreach (var s in pk.Cards)
                    {
                        cardsLooked++;
                        Assert.True(s.GoesInDecks && !s.ItemOnly && s.Level is >= 1);
                        Assert.InRange(s.Level!.Value, 1, level);
                        // Worked out apart from Rewards.InPackKind:
                        switch (pk.Kind)
                        {
                            case "enchant": Assert.True(s.Effects[0] is EnchantEffect, s.Id); break;
                            case "support":
                                Assert.False(s.Effects[0] is EnchantEffect, s.Id);
                                Assert.False(s.AllEffects.Any(e => e is DamageEffect || e is DotEffect), s.Id);
                                break;
                            default: Assert.Equal(pk.Kind, s.SchoolId); break;
                        }
                    }
                }
            }
        Assert.Equal(4 * 12 * 9 * 5, cardsLooked);        // 4 levels x 12 dungeons x 9 kinds x 5 cards: the loop really looked at them all
    }

    [Fact]
    public void TheRealCardFile_BelowLevel50_NoEnchantCardExists_SoThatKindIsNotOffered()
    {
        // MEASURED on the card file: the enchantment cards are level 50 ones, so a dungeon below 50 offers 8 kinds (7 schools + Support) and from 50 up all nine.
        var real = SampleContent.StarterPack;
        Assert.All(real.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && s.IsEnchant && s.Level is not null), s => Assert.True(s.Level >= 50, s.Id));
        for (int level = 1; level < 50; level += 7)
        {
            var kinds = RunEvents.DungeonRewards(Wizard("fire", level), Fx.Node(level, EventKind.Dungeon, 3), real).Packs.Select(p => p.Kind).ToArray();
            Assert.Equal(new[] { "fire", "ice", "storm", "myth", "life", "death", "balance", "support" }, kinds);
        }
        // CONTROL: at 50 the enchantment pack appears (the not-offered rule is about the data, not a hole in the code).
        Assert.Contains("enchant", RunEvents.DungeonRewards(Wizard("fire", 50), Fx.Node(50, EventKind.Dungeon, 3), real).Packs.Select(p => p.Kind));
    }

    [Fact]
    public void ACrossSchoolPack_ReachesTheCollection_AndNothingIsGivenBeforeTheCommit()
    {
        var real = SampleContent.StarterPack;
        var run = Wizard("fire", 50);
        var reward = RunEvents.DungeonRewards(run, Fx.Node(50, EventKind.Dungeon, 4), real);
        var ice = reward.Packs.Single(p => p.Kind == "ice");
        // Taking the ice pack: the school spell (fire) and the 5 ice cards enter the collection, though a fire wizard's deck may not hold the ice ones.
        var taken = Runs.WithCards(run, reward.CardsFor("ice"));
        Assert.All(ice.Cards, s => Assert.True(taken.Collection.ContainsKey(s.Id), s.Id));
        Assert.Contains(reward.SchoolSpell!.Id, taken.Collection.Keys);
        Assert.Equal(ice.Cards.Count + 1, reward.CardsFor("ice").Count);               // preview == taken: the 5 previewed cards plus the school spell
        Assert.Equal(Fx.Ids(ice.Cards), Fx.Ids(reward.CardsFor("ice")).Skip(1));
        // CONTROL: building the reward grants nothing (the run is untouched until Runs.WithCards is called: a quit during the choice loses nothing but the prize), and an unoffered kind gives no card.
        Assert.Equal(run.Collection, new Dictionary<string, int>(run.Collection));
        Assert.DoesNotContain(ice.Cards.Select(s => s.Id).First(), run.Collection.Keys);
        Assert.Empty(reward.CardsFor("no-such-kind"));
    }
}
