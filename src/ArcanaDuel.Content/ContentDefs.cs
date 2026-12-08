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

/// <summary>An authored character: its id and the fully resolved <see cref="CharacterBuild"/> (gear and deck already looked up in the pack).</summary>
public sealed record CharacterDef(string Id, CharacterBuild Build);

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
