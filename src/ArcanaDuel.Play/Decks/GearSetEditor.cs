using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play;

/// <summary>One slot of the open set: the piece in it (null when the slot is empty, or when the game does not have the piece now) and why a duel does not wear it (null when it does).</summary>
public sealed record GearSetSlot(string Slot, string? Id, Gear? Piece, string? WhyNot)
{
    /// <summary>What stands in the slot, in words.</summary>
    public string Words => Id is null ? "nothing" : Piece?.Name ?? "a piece the game does not have now";
}

/// <summary>[0.8.4.4, task 6.3] The gearset page of both games without its drawing: the open school, level and slot, what stands there, the words of the page and the clicks. Every change is saved at
/// once (<see cref="PlayerStore.SaveGearSet"/>). The rules are those of <see cref="GearSets"/>.</summary>
public sealed class GearSetEditor
{
    private readonly PlayerStore _players;
    private readonly ContentPack _pack;

    /// <param name="player">Who is signed in, or null.</param>
    /// <param name="pack"><see cref="GearSets.PackFor"/>.</param>
    /// <param name="level">The level the player duels at; the set of that ten is opened.</param>
    public GearSetEditor(PlayerStore players, Player? player, ContentPack pack, string school, int level)
    {
        _players = players ?? throw new ArgumentNullException(nameof(players));
        _pack = pack ?? throw new ArgumentNullException(nameof(pack));
        (Player, School) = (player, school);
        Level = GearSets.Levels.LastOrDefault(l => l <= level, GearSets.Levels[0]);
    }

    public Player? Player { get; private set; }
    public string School { get; set; }
    public int Level { get; set; }
    public string Slot { get; set; } = RunGear.Slots[0];

    /// <summary>False when the last change could not be written to the disk.</summary>
    public bool Saved { get; private set; } = true;

    /// <summary>A set was changed: the player as they are now.</summary>
    public event Action<Player>? Changed;

    /// <summary>What the page says instead of the sets when there is nothing to make one of, or null.</summary>
    public string? NothingYet =>
        Player is null ? "Sign in with your name first. The gear you find and your gearsets are kept with it."
        : Player.GearFound.Count == 0 ? "You have not found any gear yet. Play a Roguelike run: every piece you find, win or buy there is kept here for good, and you can wear it in your duels."
        : null;

    /// <summary>How the page works, in one line.</summary>
    public const string Rule = "A duel wears the set of its level, or else your nearest lower one. A gold line under a level: you have a set there.";

    /// <summary>What a deck piece does in a duel (it says "Deck holds ..." for a run).</summary>
    public const string DeckNote = "In a duel a deck piece gives its stats and item cards. The size of your deck stays the same.";

    private IReadOnlyList<GearSet> Sets => Player is null ? Array.Empty<GearSet>() : GearSets.Own(Player);

    /// <summary>The open set.</summary>
    public GearSet Set => GearSets.At(Sets, School, Level);

    /// <summary>The set a duel of the open level wears, or null.</summary>
    public GearSet? Worn => GearSets.ForDuel(Sets, School, Level);

    /// <summary>The lower set that is worn while the open one is empty (it can be copied), or null.</summary>
    public GearSet? Lower => Set.IsEmpty ? Worn : null;

    public bool HasSet(int level) => !GearSets.At(Sets, School, level).IsEmpty;

    /// <summary>Which duels wear the open set, or what a duel of its level wears while it is empty.</summary>
    public string Words
    {
        get
        {
            if (Set.IsEmpty)
                return Lower is { } lower ? $"This set is empty: a level {Level} duel wears your level {lower.Level} set." : $"This set is empty and you have no lower one: a level {Level} duel wears no gear.";
            int last = GearSets.Levels.TakeWhile(l => l <= Level || !HasSet(l)).Last();
            string duels = last == Level ? $"Level {Level} duels wear this set." : $"Duels of level {Level} to {last} wear this set.";
            return Set.BySlot.Count < RunGear.Slots.Count ? duels + " A slot that is empty here stays empty." : duels;
        }
    }

    /// <summary>The eight slots of the open set, in order.</summary>
    public IReadOnlyList<GearSetSlot> Slots
    {
        get
        {
            var set = Set;
            return RunGear.Slots.Select(slot => !set.BySlot.TryGetValue(slot, out string? id) ? new GearSetSlot(slot, null, null, null)
                : new GearSetSlot(slot, id, _pack.Gear.FirstOrDefault(g => g.Id == id), GearSets.WhyNot(Player!, _pack, set, id))).ToArray();
        }
    }

    /// <summary>The found pieces that can go into the open slot, the best level first.</summary>
    public IReadOnlyList<Gear> Found => Player is null ? Array.Empty<Gear>() : GearSets.Found(Player, _pack, Set, Slot);

    /// <summary>What stands in the place of an empty list.</summary>
    public string NoneFound => $"You have found no {Slot} that a level {Level} {TextBits.School(School)} wizard can wear. Gear comes from Roguelike runs: chests, dungeons and the bazaar.";

    /// <summary>The line under the name of a found piece.</summary>
    public static string Details(Gear piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        return $"{piece.Tier}, level {piece.Level}, {(piece.SchoolOnly ? $"{TextBits.School(piece.School)} only" : "any school")}";
    }

    public bool IsOn(string gearId) => Set.BySlot.Values.Contains(gearId);

    /// <summary>A click on a found piece: it goes on in its slot, or off when it is on.</summary>
    public void Click(string gearId)
    {
        if (Player is null) return;
        var set = Set;
        Save(set, IsOn(gearId) ? GearSets.TakeOff(set, _pack.GearById(gearId).Slot) : GearSets.PutOn(Player, _pack, set, gearId));
    }

    public void TakeOff(string slot) => Save(Set, GearSets.TakeOff(Set, slot));

    /// <summary>The pieces of <see cref="Lower"/> into the open, empty set.</summary>
    public void CopyLower()
    {
        if (Lower is { } lower) Save(Set, Set with { BySlot = lower.BySlot });
    }

    private void Save(GearSet before, GearSet after)
    {
        if (Player is null || ReferenceEquals(before, after)) return;
        Player = _players.SaveGearSet(Player, after, out bool saved);
        Saved = saved;
        Changed?.Invoke(Player);
    }

    // ---- the numbers ----

    /// <summary>Whose numbers <see cref="Stats"/> are.</summary>
    public string StatsWords => $"Level {Level} {TextBits.School(School)} wizard " + (Worn is not { } worn ? "without gear" : worn.Level == Level ? "in this set" : $"in your level {worn.Level} set");

    /// <summary>The wizard as a duel of the open level has them, with what is worn there.</summary>
    public RunStats Stats
    {
        get
        {
            var ids = WornIds;
            return RunStats.Of(new SeatPlan(School, "") { Level = Level, GearIds = ids.Count == 0 ? null : ids }, seed: 1, _pack);
        }
    }

    private IReadOnlyList<string> WornIds => GearSets.Worn(Sets, _pack, School, Level).Ids;

    /// <summary>What the table of the numbers has no column for ("Also: stun resist 25%, healing given 10%."), then the item cards of the worn pieces. No line for what there is none of.</summary>
    public IReadOnlyList<string> MoreStats(RunStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        var worn = WornIds.Select(_pack.GearById).ToArray();
        var lines = new List<string>();
        var more = stats.Extras.Concat(GearText.Stats(new Gear("", "") { HealingOut = worn.Sum(g => g.HealingOut), HealingIn = worn.Sum(g => g.HealingIn) }).Select(s => (s.Label, s.Text)))
            .Select(e => $"{char.ToLowerInvariant(e.Label[0])}{e.Label[1..]} {e.Text}").ToArray();
        if (more.Length > 0) lines.Add($"Also: {string.Join(", ", more)}.");
        var cards = GearText.Cards(new Gear("", "") { ItemCards = worn.SelectMany(g => g.ItemCards).GroupBy(c => c.SpellId).Select(g => (g.Key, g.Sum(c => c.Copies))).ToArray() }, _pack);
        if (cards.Count > 0) lines.Add($"Item cards in your deck: {string.Join(", ", cards)}.");
        return lines;
    }
}
