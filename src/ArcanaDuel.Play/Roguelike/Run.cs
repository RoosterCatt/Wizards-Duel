using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// The whole state of one roguelike run (the shape only; later steps add what happens to it). There is no mana: its rules are
/// not researched yet. <see cref="Deck"/> is null until a deck is chosen; the gear lists are empty until gear exists.
/// <see cref="At"/> is the node the player is on (null at the floor's start), <see cref="Done"/> the finished node ids.
/// </summary>
public sealed record Run(
    int Seed,
    string School,
    int Arc,
    int Level,
    long Xp,
    int Health,
    int Gold,
    IReadOnlyDictionary<string, int> Collection,
    Deck? Deck,
    IReadOnlyList<string> GearWorn,
    IReadOnlyList<string> GearBag,
    RunMap Map,
    int? At,
    IReadOnlyList<int> Done,
    int Version)
{
    /// <summary>The save format of this build; a run with another version can not be loaded.</summary>
    public const int CurrentVersion = 1;
}
