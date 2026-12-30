using System.Text.Json;
using System.Text.Json.Serialization;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play;

/// <summary>What a player wears in duels and tournaments of one school at one level: gear ids by slot (<see cref="RunGear.Slots"/>). Kept in the player's file (<see cref="Player.GearSets"/>).</summary>
public sealed record GearSet(string School, int Level, IReadOnlyDictionary<string, string> BySlot)
{
    [JsonIgnore] public bool IsEmpty => BySlot.Count == 0;

    /// <summary>What a later version of the game saved here; written back as it was.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? FromLater { get; init; }
}

/// <summary>What a duel wears: the ids its pack knows, in the order of the slots, and the pieces of the set that are left out.</summary>
public sealed record WornGear(IReadOnlyList<string> Ids, IReadOnlyList<string> LeftOut);

/// <summary>[0.8.4.4, task 6.2] The gearsets of a player: one for each school and each 10 levels, made of the pieces they have found (<see cref="Player.GearFound"/>). A duel wears the set of its
/// level, else the nearest lower one, else nothing. The sets for every school (<see cref="Every"/>) are looked up the same way and fill the slots the school's own set leaves empty. Which slot, school and level a piece is for are the rules of <see cref="RunGear"/>. A deck piece gives its stats and its cards; the limits of
/// the decks people make (<see cref="DeckLimits.Standard"/>) stay as they are.</summary>
public static class GearSets
{
    /// <summary>The school of the sets for every school (user, playtest of 0.8.4.4): their pieces fill the slots a school's own set leaves empty.</summary>
    public const string Every = "every";

    /// <summary>The levels a set can be for: 10, 20 ... 180.</summary>
    public static readonly IReadOnlyList<int> Levels = Enumerable.Range(1, 18).Select(n => n * 10).ToArray();

    /// <summary>The pack a duel with gear is played with, and the one the gearset page shows: the cards and enemies the duel has always had, with the gear of the run pack (the pool file's pieces are
    /// only in there).</summary>
    public static ContentPack PackFor(ContentPack cards, ContentPack runPack)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(runPack);
        return cards with { Gear = runPack.Gear };
    }

    /// <summary>The set a duel of this level wears: the highest one of the school at or below the level that has a piece in it, or null.</summary>
    public static GearSet? ForDuel(IReadOnlyList<GearSet> sets, string school, int duelLevel) =>
        sets.Where(s => s.Level >= Levels[0] && s.Level <= duelLevel && !s.IsEmpty && Same(s.School, school)).MaxBy(s => s.Level);

    /// <summary>The set of this school and level, or an empty one.</summary>
    public static GearSet At(IReadOnlyList<GearSet> sets, string school, int level) =>
        sets.FirstOrDefault(s => IsFor(s, school, level)) ?? new GearSet(school, level, new Dictionary<string, string>());

    internal static bool IsFor(GearSet set, string school, int level) => set.Level == level && Same(set.School, school);

    /// <summary>Why the piece can not go into the set, in words for the player, or null when it can.</summary>
    public static string? WhyNot(Player player, ContentPack pack, GearSet set, string gearId)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (WhyNotWorn(pack, set, gearId) is { } why) return why;
        return Unlocks.HasGear(player, gearId) ? null : $"You have not found {pack.GearById(gearId).Name} yet.";
    }

    // Everything but "found": what a duel can check of a set that came from another computer.
    private static string? WhyNotWorn(ContentPack pack, GearSet set, string gearId)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(set);
        if (pack.Gear.FirstOrDefault(g => g.Id == gearId) is not { } gear || gear.ItemCards.Any(c => pack.Spells.All(s => s.Id != c.SpellId))) return "The game does not have this piece now.";
        if (!RunGear.IsReal(gear) || !RunGear.Slots.Contains(gear.Slot)) return $"{gear.Name} can not be worn in a gearset.";
        if (gear.SchoolOnly && Same(set.School, Every)) return $"{gear.Name} is {TextBits.School(gear.School)} gear. The Every school set takes only gear that any school can wear.";
        if (!RunGear.FitsSchool(gear, set.School)) return $"{gear.Name} is {TextBits.School(gear.School)} gear. A {TextBits.School(set.School)} wizard can not wear it.";
        if (gear.Level > set.Level) return $"{gear.Name} is level {gear.Level}. This gearset is for level {set.Level}.";
        return null;
    }

    /// <summary>The found pieces that can go into this slot of the set: the best level first, then by name.</summary>
    public static IReadOnlyList<Gear> Found(Player player, ContentPack pack, GearSet set, string slot)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(player);
        var found = player.GearFound.ToHashSet();                      // first: WhyNot looks through the whole pack for each piece it is asked about
        return pack.Gear.Where(g => g.Slot == slot && (player.AllOpen || found.Contains(g.Id)) && WhyNot(player, pack, set, g.Id) is null)
            .OrderByDescending(g => g.Level).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Id, StringComparer.Ordinal).ToArray();
    }

    /// <summary>The set with the piece in its slot, in the place of what was there. A piece that can not go in (<see cref="WhyNot"/>) changes nothing.</summary>
    public static GearSet PutOn(Player player, ContentPack pack, GearSet set, string gearId) =>
        WhyNot(player, pack, set, gearId) is not null ? set
            : set with { BySlot = new Dictionary<string, string>(set.BySlot) { [pack.GearById(gearId).Slot] = gearId } };

    /// <summary>The set with nothing in this slot.</summary>
    public static GearSet TakeOff(GearSet set, string slot)
    {
        ArgumentNullException.ThrowIfNull(set);
        return !set.BySlot.ContainsKey(slot) ? set : set with { BySlot = set.BySlot.Where(p => p.Key != slot).ToDictionary(p => p.Key, p => p.Value) };
    }

    /// <summary>The player's sets with only the pieces they have found in them (a set written into the file by hand can hold others). These are the ones a duel is given.</summary>
    public static IReadOnlyList<GearSet> Own(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return Unlocks.Sets(player).Select(s => s with { BySlot = s.BySlot.Where(p => Unlocks.HasGear(player, p.Value)).ToDictionary(p => p.Key, p => p.Value) }).ToArray();
    }

    /// <summary>What a wizard of this school with these sets (<see cref="Own"/>) wears in a duel of this level, its own set over the one for every school, with the pack the duel is played with. A piece that pack does not have, or has for
    /// another slot, school or a higher level than the set's, is left out and given back in <see cref="WornGear.LeftOut"/>.</summary>
    public static WornGear Worn(IReadOnlyList<GearSet> sets, ContentPack pack, string school, int duelLevel)
    {
        ArgumentNullException.ThrowIfNull(pack);
        List<string> ids = new(), leftOut = new();
        var (own, every) = (ForDuel(sets, school, duelLevel), ForDuel(sets, Every, duelLevel));
        foreach (string slot in RunGear.Slots)
            if (InSlot(own, every, slot) is { } worn)
                (WhyNotWorn(pack, worn.Set, worn.Id) is null && pack.GearById(worn.Id).Slot == slot ? ids : leftOut).Add(worn.Id);
        return new WornGear(ids, leftOut);
    }

    /// <summary>What stands in a slot of a duel and the set it comes from: the piece of the school's own set, else the one for every school, else nothing.</summary>
    internal static (GearSet Set, string Id)? InSlot(GearSet? own, GearSet? every, string slot) =>
        own?.BySlot.GetValueOrDefault(slot) is { } id ? (own, id) : every?.BySlot.GetValueOrDefault(slot) is { } other ? (every, other) : null;

    internal static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
