using ArcanaDuel.Content;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// Who the enemies of a run are (C6): the content characters of the card file that carry a <see cref="RoguelikeInfo"/>. This resolves a floor's boss placeholder
/// (<see cref="Arc.BossEncounter"/>, <c>arc1-boss</c>) to its characters, and picks the character for an enemy seat of a node from the map level.
/// A floor with no characters in the pack (Arcs 2 to 5 until their content comes) gives nothing, and <see cref="RunDuels"/> then seats plain computer wizards as before.
/// </summary>
public static class RunEnemies
{
    /// <summary>The characters a floor's boss node seats, boss first: Arc 1 is Grimble Drudge and his ghost wife (the elite beside him). Empty for a floor without content.</summary>
    public static IReadOnlyList<string> BossSeats(Arc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return arc.BossEncounter switch
        {
            "arc1-boss" => new[] { "rogue.grimble-drudge", "rogue.the-late-missus-drudge" },
            _ => Array.Empty<string>(),
        };
    }

    /// <summary>True for a character that only a boss node seats, so no ordinary elite or miniboss pick may be it.</summary>
    public static bool IsBossSeat(string characterId) => Arcs.All.Any(a => BossSeats(a).Contains(characterId));

    /// <summary>
    /// [V12, user 2026-12-16] The one fixed enemy a floor's FIRST fight (row 1) always seats: the arc's regular character whose band holds level 1 and whose base health is
    /// exactly 55 (Arc 1's Wandering Dust Bunny), or null for a floor with no such enemy (Arcs 2 to 5 until their content comes, or any content-less pack). The V12 "first
    /// fight is always the 55 HP level-1 enemy" rule applies ONLY where this returns non-null, so a floor without it (or a higher start level) keeps its ordinary seating
    /// (F-q22). The boss seats are never picked.
    /// </summary>
    public static string? FirstFightEnemy(ContentPack pack, int arc)
    {
        ArgumentNullException.ThrowIfNull(pack);
        return pack.Characters.FirstOrDefault(c => c.Roguelike is { Kind: RoguelikeKind.Regular } r && r.Arc == arc
            && r.BandFrom <= 1 && r.BandTo >= 1 && c.Build.BaseMaxHealth == 55 && c.Build.Deck is not null && !IsBossSeat(c.Id))?.Id;
    }

    /// <summary>The boss seats of this floor if every one of them is in the pack, else null (the boss node is then an ordinary duel).</summary>
    public static IReadOnlyList<string>? BossSeats(ContentPack pack, Arc arc)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var seats = BossSeats(arc);
        return seats.Count > 0 && seats.All(id => pack.Characters.Any(c => c.Id == id && c.Build.Deck is not null)) ? seats : null;
    }

    /// <summary>
    /// The character of floor <paramref name="arc"/> and <paramref name="kind"/> for a seat at map level <paramref name="level"/>, or null when the floor has none of
    /// that kind. The ones whose band holds the level come first; if none does, the nearest band (a tie: all of them). One of a tier that is not yet <paramref name="taken"/>
    /// in this duel (a duel never seats the same character twice while another is as near), picked by <paramref name="roll"/> (0 up to but not including 1) in the order of
    /// the card file. The boss node's own seats are never picked.
    /// </summary>
    public static string? Pick(ContentPack pack, int arc, int level, RoguelikeKind kind, double roll, IReadOnlyCollection<string> taken)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(taken);
        var all = pack.Characters.Where(c => c.Roguelike is { } r && r.Arc == arc && r.Kind == kind && c.Build.Deck is not null && !IsBossSeat(c.Id)).ToList();
        if (all.Count == 0) return null;
        int Distance(CharacterDef c) => level < c.Roguelike!.BandFrom ? c.Roguelike.BandFrom - level : level > c.Roguelike.BandTo ? level - c.Roguelike.BandTo : 0;
        var free = all.Where(c => !taken.Contains(c.Id)).ToList();
        if (free.Count == 0) free = all;
        int nearest = free.Min(Distance);
        var tier = free.Where(c => Distance(c) == nearest).ToList();
        return tier[Math.Min((int)(roll * tier.Count), tier.Count - 1)].Id;
    }
}
