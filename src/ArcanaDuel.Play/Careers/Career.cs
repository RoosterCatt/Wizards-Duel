using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>What a wizard has done on one place. <see cref="Level"/>: the level its first enemies have, set at the first visit and kept (0 = never visited; an arc has its own).
/// <see cref="Visit"/> counts the visits: who stands on the paths is rolled from it, so beaten enemies come back with the next one. <see cref="Beaten"/>: the spots beaten in this visit.
/// <see cref="Rooms"/>: the dungeon fights won in this visit. <see cref="Chests"/>: the chests taken, once for each level of the island (<see cref="CareerRules.Raise"/> refills them).</summary>
public sealed record PlaceState(int Level, bool Cleared, int Visit, IReadOnlyList<int> Beaten, int Rooms, IReadOnlyList<int> Chests)
{
    /// <summary>How far to the right the wizard has walked here: the place has its colours up to there (<see cref="CareerWalk"/>).</summary>
    public double Seen { get; init; }

    public static readonly PlaceState New = new(0, false, 0, Array.Empty<int>(), 0, Array.Empty<int>());
}

/// <summary>One saved wizard of career mode. The wizard itself is a <see cref="Run"/>, so gear, deck, bazaar, potion and duels are those of the roguelike; everything else here is what career mode adds.</summary>
public sealed record Career(int Version, Guid Id, Run Wizard, string At, IReadOnlyDictionary<string, PlaceState> Places, IReadOnlyList<string> Trained, int PointsSpent)
{
    public const int CurrentVersion = 1;

    /// <summary>The fights started so far: each has dice of its own, also one that was broken off.</summary>
    public int Fights { get; init; }
    /// <summary>The trips to an island so far: the bazaar has new goods after each.</summary>
    public int Trips { get; init; }
    public int Rerolls { get; init; }
    /// <summary>The arcs whose hidden character was found.</summary>
    public IReadOnlyList<int> Found { get; init; } = Array.Empty<int>();
    /// <summary>Where the wizard stood last in its place, for coming back.</summary>
    public double X { get; init; }
    public double Z { get; init; }
    /// <summary>How often each totem ("place/number") was used since the wizard was in Inkwell Square.</summary>
    public IReadOnlyDictionary<string, int> Totems { get; init; } = new Dictionary<string, int>();
    /// <summary>What was bought from the bazaar's own cards since the last trip (<see cref="CareerMarket"/>).</summary>
    public IReadOnlyList<int> Bought { get; init; } = Array.Empty<int>();
    /// <summary>The cards that were sold in this world's bazaar and wait for a buyer.</summary>
    public IReadOnlyList<MarketCard> Market { get; init; } = Array.Empty<MarketCard>();
    /// <summary>Spell cards that were found or bought, one by one: they go into the deck without being learned, and can be sold.</summary>
    public IReadOnlyDictionary<string, int> Cards { get; init; } = new Dictionary<string, int>();

    /// <summary>The place this wizard has marked, or null (<see cref="CareerRecall"/>).</summary>
    public CareerMark? Mark { get; init; }

    /// <summary>A fight was won that this wizard had joined by walking into its circle.</summary>
    public bool WonLate { get; init; }
    /// <summary>The places cleared in a world without "Boss cheats" or mana: they count for no badge.</summary>
    public IReadOnlyList<string> ClearedEasy { get; init; } = Array.Empty<string>();

    public string School => Wizard.School;
    public int Level => Wizard.Level;

    public PlaceState StateOf(string place) => Places.GetValueOrDefault(place, PlaceState.New);
    public bool IsCleared(string place) => StateOf(place).Cleared;
    public Career With(string place, PlaceState state) => this with { Places = new Dictionary<string, PlaceState>(Places) { [place] = state } };

    /// <summary>A new wizard of level 1 in Inkwell Square, with the school's start deck (its cards are trained already), one full bottle and full health.</summary>
    public static Career New(Guid id, int seed, string school, ContentPack pack)
    {
        var run = Runs.New(seed, school, 1, pack) with { Map = OnePlace, Career = true };
        var known = (run.Deck?.Cards ?? Array.Empty<DeckCard>()).Select(c => c.SpellId).Distinct().ToArray();
        return CareerSpells.WithFree(new Career(CurrentVersion, id, run, CareerMap.Square, new Dictionary<string, PlaceState>(), known, 0), pack);
    }

    /// <summary>The map of a <see cref="Run"/> that walks no run's map: a save needs one room.</summary>
    internal static readonly RunMap OnePlace = new(1, new[] { new MapNode(0, 1, 0, EventKind.Duel, 1, Array.Empty<int>()) });
}
