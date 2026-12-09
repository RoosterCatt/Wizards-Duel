using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// The small rules a screen of a run asks for, so no screen decides one itself: the start of a run, which nodes can be entered next, taking cards and
/// a deck into the run, and when a floor is cleared. Everything else a step does is in <see cref="RunEvents"/>, <see cref="Bazaar"/>, <see cref="Rewards"/>.
/// </summary>
public static class Runs
{
    /// <summary>[ours] The gold a new run starts with (ruling CW). Listed for C8.</summary>
    public const int StartGold = 0;

    /// <summary>
    /// The first state of a new run on <paramref name="floor"/> (1 to 5). The wizard is at the floor's start level (<see cref="Arc.StartLevel"/>: 1, 50, 100, 130, 170)
    /// with full health, no XP, <see cref="StartGold"/> gold and no cards: <see cref="Run.Deck"/> is null (a ready-made deck is dealt for each fight until C6 gives
    /// real start decks). The floor's map is made from the seed and the player is at its start (<see cref="Run.At"/> null). The floor's plain starting gear set (spec 5.4)
    /// is C7's: the gear lists stay empty. Which floors a player may choose is <see cref="RunStore.StartableFloors"/>, the screen's to offer; this only builds.
    /// </summary>
    public static Run New(int seed, string school, int floor)
    {
        if (floor < 1 || floor > Arcs.All.Count) throw new ArgumentOutOfRangeException(nameof(floor), floor, "A floor is numbered 1 to 5.");
        if (!DuelSetup.Schools.Contains(school ?? "", StringComparer.OrdinalIgnoreCase)) throw new ArgumentException($"'{school}' is not one of the seven schools.", nameof(school));
        var arc = Arcs.All[floor - 1];
        return new Run(
            Seed: seed, School: school!, Arc: floor, Level: arc.StartLevel, Xp: 0,
            Health: WizardLevels.Exact(school!, arc.StartLevel).Health, Gold: StartGold,
            Collection: new Dictionary<string, int>(), Deck: null,
            GearWorn: Array.Empty<string>(), GearBag: Array.Empty<string>(),      // C7 puts the plain universal gear set here
            Map: MapMaker.Make(seed, arc), At: null, Done: Array.Empty<int>(), Version: Run.CurrentVersion);
    }

    /// <summary>The nodes the player may enter now: at the floor's start the first row, else the nodes the node the player is on leads to (none after the boss).</summary>
    public static IReadOnlyList<MapNode> NextNodes(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var nodes = run.Map.Nodes;
        if (run.At is not { } at) return nodes.Where(n => n.Row == 1).ToArray();
        var here = nodes.FirstOrDefault(n => n.Id == at);
        return here is null ? Array.Empty<MapNode>() : nodes.Where(n => here.Next.Contains(n.Id)).ToArray();
    }

    /// <summary>True when the boss of the floor is finished: the floor is cleared (<see cref="Run.Arc"/> floors are then cleared for the player).</summary>
    public static bool IsFloorCleared(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Map.Nodes.Any(n => n.Kind == EventKind.Boss && run.Done.Contains(n.Id));
    }

    /// <summary>The run with one copy of each of these cards added to its collection (a card pick, a pack, a dungeon's prize).</summary>
    public static Run WithCards(Run run, IEnumerable<Spell> cards)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(cards);
        var collection = new Dictionary<string, int>(run.Collection);
        foreach (var card in cards) collection[card.Id] = collection.GetValueOrDefault(card.Id) + 1;
        return run with { Collection = collection };
    }

    /// <summary>The run with this deck (the wizard plays its own school's deck in a run).</summary>
    public static Run WithDeck(Run run, Deck deck)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(deck);
        if (!string.Equals(deck.School, run.School, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"A {run.School} wizard plays a {run.School} deck, not a {deck.School} one.", nameof(deck));
        return run with { Deck = deck };
    }

    /// <summary>The cards the deck editor may use for <paramref name="deck"/>: every card of the collection, and every card already in the deck (the ready-made
    /// deck a run starts with is not in the collection yet), each as many times as the more of the two.</summary>
    public static IReadOnlyDictionary<string, int> DeckPool(Run run, Deck deck)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(deck);
        var pool = new Dictionary<string, int>(run.Collection);
        foreach (var id in deck.Cards.Concat(deck.SideCards).Select(c => c.SpellId).Distinct())
            pool[id] = Math.Max(pool.GetValueOrDefault(id), DeckRules.Copies(deck, id, false) + DeckRules.Copies(deck, id, true));
        return pool;
    }

    /// <summary>How many copies of a card the player owns that are not in the deck (main and treasure cards both): the copies that may be sold.</summary>
    public static int FreeCopies(Run run, string spellId)
    {
        ArgumentNullException.ThrowIfNull(run);
        int inDeck = run.Deck is null ? 0 : DeckRules.Copies(run.Deck, spellId, false) + DeckRules.Copies(run.Deck, spellId, true);
        return Math.Max(0, run.Collection.GetValueOrDefault(spellId) - inDeck);
    }

    // ---- XP of a fight: content (C6) ----
    // The XP an event and its enemies give is content, set by C6 and tuned at the balance stop (RunEvents). Until C6 puts it in the card file there is no number to
    // read, and a screen must not make one up, so these three give 0: nothing levels yet. They are the ONE place C6 changes; the screens already call them.

    /// <summary>The XP of the event itself (the node's). C6.</summary>
    public static long EventXp(MapNode node) => 0;

    /// <summary>The XP of each enemy of this duel, in order (an elite seat will be worth more). The count is what gold is paid by. C6.</summary>
    public static IReadOnlyList<long> EnemyXp(RunDuelPlan duel)
    {
        ArgumentNullException.ThrowIfNull(duel);
        return duel.Plan.SideB.Select(_ => 0L).ToArray();
    }

    /// <summary>The XP of one elite at this level (what a campfire's strengthen is worth twice). C6.</summary>
    public static long EliteXp(int level) => 0;
}
