using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Item U6 (user): the regular and elite roguelike enemies carry no summon (minion) spells; the decks are made by <c>tools/make-arc1-roster.py</c>, which
/// leaves a summon card out of a regular or elite deck and keeps it in a miniboss's or a boss's.</summary>
public class RogueNoSummonTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static bool Summons(Spell s) => s.Effects.Concat(s.CasterEffects).OfType<SummonEffect>().Any();

    private static IEnumerable<string> SummonCardsOf(CharacterDef c) =>
        c.Build.Deck!.Cards.Concat(c.Build.Deck.SideCards).Select(d => d.SpellId).Where(id => Summons(Pack.AnySpell(id) ?? Pack.Spell(id))).Distinct();

    private static IEnumerable<CharacterDef> Rogues(params RoguelikeKind[] kinds) =>
        Pack.Characters.Where(c => c.Roguelike is { Arc: 1 } r && kinds.Contains(r.Kind));

    [Fact]
    public void No_regular_or_elite_arc_1_enemy_holds_a_summon_card()
    {
        var enemies = Rogues(RoguelikeKind.Regular, RoguelikeKind.Elite).ToArray();
        Assert.Equal(13, enemies.Length);                                           // 9 regular + 4 elite
        foreach (var e in enemies) Assert.True(!SummonCardsOf(e).Any(), $"{e.Id} holds {string.Join(", ", SummonCardsOf(e))}");
        // They still have a full deck of attacking cards (the generator asserts 7+ cards and one attack at least).
        foreach (var e in enemies) Assert.True(e.Build.Deck!.Cards.Sum(c => c.Copies) >= 7, e.Id);
    }

    [Fact]
    public void The_check_is_real_the_six_that_held_a_summon_before_could_hold_one_and_the_detector_sees_it()
    {
        // CONTROL 1: the detector finds a summon in the cards that were taken out, and none in an ordinary attack.
        string[] taken = ["myth.troll-temp-agency", "storm.leaky-faucet", "balance.coach-crocodile", "fire.grumpy-campfire"];
        Assert.All(taken, id => Assert.True(Summons(Pack.Spell(id)), id));
        Assert.False(Summons(Pack.Spell("fire.spark")));
        // CONTROL 2: each of the six enemies had one of these in its deck (one-eyed-hall-monitor and honking-bugle: the Myth one), and the card is still in the pack,
        // in the school of the enemy: only the deck changed, not the pack.
        (string Enemy, string Card)[] before =
        [
            ("rogue.one-eyed-hall-monitor", "myth.troll-temp-agency"), ("rogue.honking-bugle", "myth.troll-temp-agency"), ("rogue.thundercloud-doorman", "storm.leaky-faucet"),
            ("rogue.sleepy-pickpocket", "balance.coach-crocodile"), ("rogue.tea-kettle-tyrant", "balance.coach-crocodile"), ("rogue.flaming-courier", "fire.grumpy-campfire"),
        ];
        foreach (var (enemy, card) in before)
        {
            var def = Pack.CharacterById(enemy);
            Assert.Equal(Pack.Spell(card).SchoolId, def.Build.SchoolId);
            Assert.DoesNotContain(def.Build.Deck!.Cards, c => c.SpellId == card);
        }
    }
}
