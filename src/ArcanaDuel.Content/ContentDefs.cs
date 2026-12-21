using ArcanaDuel.Core;

namespace ArcanaDuel.Content;

/// <summary>Who drives an encounter slot. JSON vocabulary: <c>ai</c> | <c>player</c>.</summary>
public enum ControllerKind
{
    /// <summary>Driven by the engine's built-in <see cref="GreedyAiController"/>.</summary>
    Ai,

    /// <summary>Driven by an external <see cref="IDuelController"/> supplied to <see cref="EncounterBuilder"/>.</summary>
    Player,
}

/// <summary>Where an enemy of a roguelike run stands in the ladder of its floor: a plain one, an elite, a miniboss or the floor's boss. JSON: <c>regular</c> | <c>elite</c> | <c>miniboss</c> | <c>boss</c>.</summary>
public enum RoguelikeKind { Regular, Elite, Miniboss, Boss }

/// <summary>
/// What makes a character an enemy of a roguelike run (C6): its <see cref="Kind"/>, the floor it belongs to (<see cref="Arc"/>, 1 to 5), the XP a win over it gives
/// (<see cref="Xp"/>) and the levels of the map it is met at (<see cref="BandFrom"/> to <see cref="BandTo"/>, both included). The character's own <see cref="CharacterBuild.Level"/>
/// is the level it is built at, wherever on the map it stands. Optional: a character without it is no enemy of a run.
/// <see cref="Looks"/> (0.8.4.4, a variant): the id of the enemy whose drawing it wears, in the colours of its own school; null = its own drawing.
/// <see cref="LastRows"/> (user 2026-12-20): its band lies above its arc's last map rows, and it is met there too, at its own level.
/// </summary>
public sealed record RoguelikeInfo(RoguelikeKind Kind, int Arc, long Xp, int BandFrom, int BandTo, string? Looks = null, bool LastRows = false);

/// <summary>An authored character: its id, the fully resolved <see cref="CharacterBuild"/> (gear and deck already looked up in the pack) and, for an enemy of a roguelike run, its <see cref="RoguelikeInfo"/>.</summary>
public sealed record CharacterDef(string Id, CharacterBuild Build, RoguelikeInfo? Roguelike = null);

/// <summary>One seat in an encounter: which character stands there and who controls it.</summary>
public sealed record EncounterSlot(string CharacterId, ControllerKind Controller)
{
    /// <summary>On an <see cref="ControllerKind.Ai"/> slot: the AI draws cards from its character's deck, like a player.</summary>
    public bool Wizard { get; init; }
}

/// <summary>An authored encounter: a named layout of two teams of slots. Slot order is combatant order (it drives turn order).</summary>
public sealed record EncounterDef(
    string Id,
    string Name,
    IReadOnlyList<EncounterSlot> TeamA,
    IReadOnlyList<EncounterSlot> TeamB)
{
    /// <summary>How the duel is run. The caller passes this to <see cref="DuelEngine.Run"/>.</summary>
    public DuelFormat Format { get; init; } = DuelFormat.PvE;
}
