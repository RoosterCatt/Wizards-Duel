using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>Small packs and runs for the reward, bazaar, mystery and event tests (Tasks 5 and 6 of C4). The pack is made by hand so every expected set is worked out
/// from this list and not read back from the code under test.</summary>
internal static class Fx
{
    /// <summary>The card file without the health help of small parties (<see cref="SmallPartyHelp"/>), for tests of the ambush alone.</summary>
    public static readonly ContentPack NoSmallPartyHelp = Unhelped(SampleContent.StarterPack);
    public static ContentPack Unhelped(ContentPack pack) => RunPools.Apply(pack with { }, RunPools.Parse("{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":{\"universal\":{},\"pools\":{}},\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}}," + NoHelp + "}")!);
    /// <summary>The part of a pool file that turns that help off.</summary>
    public const string NoHelp = "\"smallParty\":{\"one\":0,\"two\":0,\"three\":0,\"laterOne\":0,\"laterTwo\":0,\"laterThree\":0}";

    public static Spell S(string id, string school, int? level, int pipCost = 1, int schoolPips = 0, int shadowPips = 0) =>
        new(id, id, school, pipCost, 1.0, new DamageEffect(10))
            { Level = level, SchoolPips = Enumerable.Repeat(school, schoolPips).ToArray(), ShadowPips = shadowPips };

    /// <summary>Storm cards at levels 1, 1, 3, 5, 9, 10, 10, 11, 12, 19, 25; other schools and the cards that are never rewards.</summary>
    public static ContentPack Pack { get; } = new("test", "test", ContentPack.OriginalAuthored, Array.Empty<School>(), new[]
    {
        S("storm.a", "storm", 1), S("storm.b", "storm", 1), S("storm.c", "storm", 3), S("storm.d", "storm", 5), S("storm.e", "storm", 9),
        S("storm.f", "storm", 10), S("storm.f2", "storm", 10), S("storm.f3", "storm", 11), S("storm.g", "storm", 12), S("storm.h", "storm", 19),
        S("storm.i", "storm", 25),
        S("fire.x", "fire", 1), S("fire.y", "fire", 2),            // another main school: only a fire wizard may have them
        S("sun.u", "sun", 4), S("shadow.v", "shadow", 30),          // astral and shadow cards: any school may have them (universal)
        S("storm.nolevel", "storm", null),                          // no level box number: never a reward
        S("storm.zero", "storm", 0),                                // level 0 is no level either (C1: rewardable is 1 to 180)
        S("storm.made", "storm", 5) with { Fusion = new Fusion("storm.a", "storm.b", "storm") },   // only made in a duel, in no deck
    });

    /// <summary>The real card file with the characters of the roguelike floors (C6) taken out, so the enemies of a run are plain computer wizards again: for the tests of
    /// the seat rules that were written before the floors had their enemies. The tests of those enemies use the whole pack (RunEnemiesTests).</summary>
    public static ContentPack NoEnemyContent { get; } = SampleContent.StarterPack with
    {
        Characters = SampleContent.StarterPack.Characters.Where(c => c.Roguelike is null).ToArray(),
    };

    public static IEnumerable<string> Ids(IEnumerable<Spell> spells) => spells.Select(s => s.Id);

    public static Run RunOf(string school, int level, int health = 100, int seed = 77, long xp = 0, int gold = 0, int arc = 1) =>
        new(seed, school, arc, level, xp, health, gold, new Dictionary<string, int>(), null, Array.Empty<string>(), Array.Empty<string>(),
            MapMaker.Make(seed, Arcs.For(arc)), null, Array.Empty<int>(), Run.CurrentVersion);

    public static MapNode Node(int level, EventKind kind = EventKind.Duel, int id = 3) => new(id, 2, 1, kind, level, Array.Empty<int>());
}
