using System.Reflection;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// C7 item cards: an item-only spell (<see cref="Spell.ItemOnly"/>, 117 of them since E5d's 39 wand hits and 399 more for levels 55 to 180) is granted by gear and by nothing else. Every place that picks a spell for a player or an
/// enemy has to leave them out: the reward picks, the pack of a dungeon, the school spell, the bazaar shelves, a draft pack, the cards of a made-up wizard, an enemy with no deck of
/// its own, and the list of cards the deck editor browses. Each pool is asked many times for the REAL pack (none may come out) and for a CONTROL pack, the same pack with the flag taken off
/// (and a level given), which must offer them: so the check can tell, and a pool that stops leaving them out fails here.
/// </summary>
public class ItemCardLeakTests
{
    private static readonly ContentPack Real = SampleContent.StarterPack;

    /// <summary>The same pack with every item-only spell an ordinary card of level 1: what the pools WOULD hand out if they did not look at the flag.</summary>
    private static readonly ContentPack Leaky = Real with { Spells = Real.Spells.Select(s => s.ItemOnly ? s with { ItemOnly = false, Level = 1 } : s).ToArray() };

    /// <summary>The same pack with a level on every item-only spell (the real ones have none, which alone keeps them out of the reward pools): only the flag can keep these out.</summary>
    private static readonly ContentPack Leveled = Real with { Spells = Real.Spells.Select(s => s.ItemOnly ? s with { Level = 1 } : s).ToArray() };

    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };

    private static HashSet<string> ItemIds => Real.Spells.Where(s => s.ItemOnly).Select(s => s.Id).ToHashSet();

    /// <summary>Everything the reward, pack, school-spell, bazaar and chest/dungeon pools hand out over many seeds, schools and levels: the spell ids, with the pool each came from.</summary>
    private static IEnumerable<(string Pool, string Id)> Offered(ContentPack pack)
    {
        foreach (string school in Schools)
        {
            foreach (int level in new[] { 1, 5, 30, 50, 100, 180 })
                foreach (var s in Rewards.Eligible(pack, school, level)) yield return ("Eligible", s.Id);
            for (int seed = 1; seed <= 25; seed++)
            {
                var run = Fx.RunOf(school, 1 + seed % 3 * 24, seed: seed);       // levels 1, 25, 49
                foreach (var s in Rewards.CardPick(run, pack, seed)) yield return ("CardPick", s.Id);
                foreach (var s in Rewards.Pack(run, pack, seed)) yield return ("Pack", s.Id);
                if (Rewards.SchoolSpell(run, pack, seed) is { } one) yield return ("SchoolSpell", one.Id);
                for (int rerolls = 0; rerolls < 3; rerolls++)
                    foreach (var o in Bazaar.Stock(run, Fx.Node(run.Level, EventKind.Bazaar, 5), pack, rerolls).Spells) yield return ("Bazaar", o.Spell.Id);
                var dungeon = RunEvents.DungeonRewards(run, Fx.Node(run.Level, EventKind.Dungeon, 9), pack);
                foreach (var s in dungeon.Packs.SelectMany(p => p.Cards)) yield return ("Dungeon pack", s.Id);
                if (dungeon.SchoolSpell is { } sp) yield return ("Dungeon school spell", sp.Id);
            }
        }
    }

    private static IEnumerable<(string Pool, string Id)> Drafted(ContentPack pack)
    {
        var kinds = new List<PackKind> { new(PackTheme.AllCards), new(PackTheme.Basic), new(PackTheme.Support), new(PackTheme.Shadow), new(PackTheme.Enchant), new(PackTheme.Minion), new(PackTheme.Fusion) };
        kinds.AddRange(Schools.Select(s => new PackKind(PackTheme.School, s, 50)));
        var rules = new DraftRules(60, 20, kinds, 1234);
        foreach (var who in new[] { "Ann", "Ben", "Cy" })
            foreach (var p in Draft.Open(pack, rules, who, 50))
                foreach (var s in p) yield return ("Draft", s.Id);
    }

    private static IEnumerable<(string Pool, string Id)> MadeUpWizards(ContentPack pack)
    {
        var legal = typeof(DuelSetup).GetMethod("LegalSchoolSpells", BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (string school in Schools)
            foreach (var format in new[] { DuelFormat.PvE, DuelFormat.PvPAlternating })
                foreach (var s in (IEnumerable<Spell>)legal.Invoke(null, new object[] { pack, school, format, 50 })!) yield return ("DuelSetup legal cards", s.Id);
    }

    /// <summary>A mini pack with one ordinary 2-pip card and one 0-pip card that hits for 500, no deck for its creature: the creature's computer plays any card of the pack.</summary>
    private static string EnemyPack(bool itemOnly) => """
        {
          "id": "leak", "name": "Leak Pack", "provenance": "original-authored",
          "schools": [ { "id": "fire", "name": "Fire" }, { "id": "ice", "name": "Ice" } ],
          "spells": [
            { "id": "fire.zap", "name": "Zap", "school": "fire", "pipCost": 2, "accuracy": 1, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 42 } ] },
            { "id": "item.fire.big", "name": "Big", "school": "fire", "pipCost": 0, "accuracy": 1, __FLAG__ "looksLike": "fire.zap", "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 500 } ] }
          ],
          "characters": [
            { "id": "char.a", "name": "A", "school": "fire", "base": { "maxHealth": 1000, "startingPips": 0 } },
            { "id": "char.b", "name": "B", "school": "ice", "base": { "maxHealth": 1000, "startingPips": 0 } }
          ],
          "encounters": [
            { "id": "enc.duel", "name": "Duel", "teamA": [ { "character": "char.a", "controller": "ai" } ], "teamB": [ { "character": "char.b", "controller": "ai" } ] }
          ]
        }
        """.Replace("__FLAG__", itemOnly ? "\"itemOnly\": true," : "");

    private static string? WhatTheCreatureCasts(bool itemOnly)
    {
        var pack = ContentPackLoader.Load(EnemyPack(itemOnly));
        var (state, controllers) = EncounterBuilder.Build(pack, pack.Encounters[0]);
        var actor = state.TeamA[0];
        return controllers[actor].SelectAction(state, actor).Spell?.Id;
    }

    [Fact]
    public void NoItemOnlySpellLeaksIntoAnyPool()
    {
        var items = ItemIds;
        Assert.Equal(117 + 399, items.Count);

        // ---- the REAL pack: nothing item-only is offered by any pool ----
        var offered = Offered(Real).Concat(Drafted(Real)).Concat(MadeUpWizards(Real)).ToArray();
        Assert.True(offered.Length > 10_000, $"the pools were asked {offered.Length} times");           // a real sample, not a few picks
        Assert.Empty(offered.Where(o => items.Contains(o.Id)).Select(o => o.Pool).Distinct());

        // ---- the same pools over a pack where the item-only spells HAVE a level: the flag alone keeps them out of the reward pools (a level is the other thing that does) ----
        var withLevel = Offered(Leveled).Concat(Drafted(Leveled)).Concat(MadeUpWizards(Leveled)).ToArray();
        Assert.Empty(withLevel.Where(o => items.Contains(o.Id)).Select(o => o.Pool).Distinct());

        // ---- CONTROL: with the flag off every one of those pools DOES hand them out (so an empty result above means something) ----
        var control = Offered(Leaky).Concat(Drafted(Leaky)).Concat(MadeUpWizards(Leaky)).Where(o => items.Contains(o.Id)).Select(o => o.Pool).Distinct().Order().ToArray();
        Assert.Equal(new[] { "Bazaar", "CardPick", "Draft", "DuelSetup legal cards", "Dungeon pack", "Dungeon school spell", "Eligible", "Pack", "SchoolSpell" }, control);

        // ---- the enemy with no deck: the computer plays any card of the pack, so an item card (0 pips, 500 damage here) would be played at once ----
        Assert.NotEqual("item.fire.big", WhatTheCreatureCasts(itemOnly: true));
        Assert.Equal("item.fire.big", WhatTheCreatureCasts(itemOnly: false));         // CONTROL: the same pack without the flag: the creature casts it
        var candidates = typeof(EncounterBuilder).GetMethod("AiCandidates", BindingFlags.NonPublic | BindingFlags.Static)!;
        var deckless = ContentPackLoader.Load(EnemyPack(false)).Characters[0];
        Assert.DoesNotContain(((IEnumerable<Spell>)candidates.Invoke(null, new object[] { Real, deckless })!), s => items.Contains(s.Id));
        Assert.Contains(((IEnumerable<Spell>)candidates.Invoke(null, new object[] { Leaky, deckless })!), s => items.Contains(s.Id));      // CONTROL

        // ---- the deck editor's list of cards (CardFilter, behind both games' CardBrowser) ----
        Assert.DoesNotContain(new CardFilter(Real.Spells).Apply(new CardQuery()), s => items.Contains(s.Id));
        Assert.DoesNotContain(new CardFilter(Real.Spells, stacks: true).Apply(new CardQuery()), s => items.Contains(s.Id));
        Assert.Equal(1127, Real.Spells.Count - items.Count);
        Assert.Equal(1127 + 117 + 399, new CardFilter(Leaky.Spells).Apply(new CardQuery()).Count);         // CONTROL: the filter lists what it is given when none is item-only
    }

    [Fact]
    public void ItemCardsStillComeFromGear_TheyAreNotRemovedFromTheSpellList()
    {
        // The exclusions are about POOLS: the pack still holds every item-only spell, pack.Spell finds them, and a duel with the gear that carries one puts it in the hand.
        foreach (string id in ItemIds) Assert.True(Real.Spell(id).ItemOnly);
        Assert.Equal(117 + 399, Real.Spells.Count(s => s.ItemOnly));
        Assert.Contains(Real.Gear, g => g.ItemCards.Any(c => ItemIds.Contains(c.SpellId)));
    }
}
