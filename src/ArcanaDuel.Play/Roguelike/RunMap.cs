namespace ArcanaDuel.Play.Roguelike;

public enum EventKind { Duel, PvPDuel, Mystery, Bazaar, Dungeon, Campfire, Treasure, Boss }

/// <summary>
/// One step on a floor's map. <see cref="Row"/> is 1 to 15, the boss is row 16; <see cref="Next"/> are the ids of the nodes
/// of the following row this one leads to (empty for the boss).
/// </summary>
public sealed record MapNode(int Id, int Row, int Column, EventKind Kind, int Level, IReadOnlyList<int> Next);

/// <summary>A floor's map: <see cref="Nodes"/> in id order (row by row, column by column; the boss node is last).</summary>
public sealed record RunMap(int Arc, IReadOnlyList<MapNode> Nodes);
