using ArcanaDuel.Core;

namespace ArcanaDuel.Content;

/// <summary>
/// Turns an authored <see cref="EncounterDef"/> into a runnable duel: a <see cref="DuelState"/> plus the
/// controller map <see cref="DuelEngine.Run"/> needs. It lives in Content (not Core) because it
/// depends on <see cref="ContentPack"/>; it draws no randomness.
///
/// <para><b>Combatants:</b> one fresh <see cref="Combatant"/> per slot, built via the character's
/// <see cref="CharacterBuild"/>, in SLOT ORDER (slot order is combatant order, which drives the
/// engine's pinned interleaved turn order). Two slots naming the same character yield two distinct
/// combatants.</para>
///
/// <para><b>Controllers (keyed by the built combatant instance):</b></para>
/// <list type="bullet">
/// <item><see cref="ControllerKind.Ai"/>: a new controller whose candidates are the character's deck cards
/// resolved to pack spells IN DECK ORDER; a character with NO deck falls back to ALL pack spells in pack
/// order (the deckless combatant may cast anything). A slot with <see cref="EncounterSlot.Wizard"/> set gets
/// a <see cref="DuelistAiController"/> (it plays like a wizard); a plain ai slot is a creature and gets a
/// <see cref="GreedyAiController"/>.</item>
/// <item><see cref="ControllerKind.Player"/>: looked up in <c>playerControllers</c>, which is KEYED BY
/// CHARACTER ID (not slot index, not combatant). A missing map or missing key throws an
/// <see cref="ArgumentException"/> naming the encounter and the character: a slot with no controller is
/// never a silent pass. One controller instance may drive several player slots that share a character
/// id (it is reused for each such combatant; <see cref="IDuelController.SelectAction"/> is
/// actor-parameterized).</item>
/// </list>
///
/// <para><b>Hands:</b> a <see cref="ControllerKind.Player"/> slot whose character has a deck, and an
/// <see cref="ControllerKind.Ai"/> slot with <see cref="EncounterSlot.Wizard"/> set, get a fresh
/// <see cref="CardPiles"/> of their own: the main deck is the deck's cards with copies expanded in deck order, the
/// side deck is its side cards the same way, and the level is the character's level. The engine leaves out cards
/// that are not allowed in the duel's format, so the caller must run the duel with
/// <see cref="EncounterDef.Format"/>: <c>engine.Run(state, controllers, format: encounter.Format)</c>. Other ai
/// slots are creatures and behave as before.</para>
/// </summary>
public static class EncounterBuilder
{
    public static (DuelState State, IReadOnlyDictionary<Combatant, IDuelController> Controllers) Build(
        ContentPack pack,
        EncounterDef encounter,
        IReadOnlyDictionary<string, IDuelController>? playerControllers = null)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(encounter);

        var controllers = new Dictionary<Combatant, IDuelController>();
        var teamA = BuildTeam(pack, encounter, encounter.TeamA, playerControllers, controllers);
        var teamB = BuildTeam(pack, encounter, encounter.TeamB, playerControllers, controllers);
        return (new DuelState(teamA, teamB), controllers);
    }

    private static List<Combatant> BuildTeam(
        ContentPack pack,
        EncounterDef encounter,
        IReadOnlyList<EncounterSlot> slots,
        IReadOnlyDictionary<string, IDuelController>? playerControllers,
        Dictionary<Combatant, IDuelController> controllers)
    {
        var team = new List<Combatant>(slots.Count);
        foreach (var slot in slots)
        {
            var character = pack.CharacterById(slot.CharacterId);
            bool hasHand = character.Build.Deck is not null && (slot.Controller == ControllerKind.Player || slot.Wizard);
            var combatant = character.Build.Build(hasHand ? NewPiles(pack, character) : null);
            controllers[combatant] = slot.Controller switch
            {
                // A wizard ai slot plays like a wizard (DuelistAiController); a plain ai slot is a creature (greedy).
                ControllerKind.Ai => slot.Wizard
                    ? new DuelistAiController(AiCandidates(pack, character))
                    : new GreedyAiController(AiCandidates(pack, character)),
                ControllerKind.Player => PlayerController(encounter, slot, playerControllers),
                _ => throw new InvalidOperationException($"Unhandled controller kind '{slot.Controller}'."),
            };
            team.Add(combatant);
        }

        return team;
    }

    private static CardPiles NewPiles(ContentPack pack, CharacterDef character)
    {
        var deck = character.Build.Deck!;
        return new CardPiles(Expand(pack, deck.Cards), Expand(pack, deck.SideCards), character.Build.Level,
            pack.FusionsOf(character.Build.SchoolId));
    }

    private static List<Spell> Expand(ContentPack pack, IReadOnlyList<DeckCard> cards) =>
        cards.SelectMany(c => Enumerable.Repeat(pack.Spell(c.SpellId), c.Copies)).ToList();

    private static IReadOnlyList<Spell> AiCandidates(ContentPack pack, CharacterDef character) =>
        character.Build.Deck is { } deck
            ? deck.Cards.Select(c => pack.Spell(c.SpellId)).ToList()
            : pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly).ToArray();

    private static IDuelController PlayerController(
        EncounterDef encounter, EncounterSlot slot, IReadOnlyDictionary<string, IDuelController>? playerControllers)
    {
        if (playerControllers is not null && playerControllers.TryGetValue(slot.CharacterId, out var controller))
            return controller;

        throw new ArgumentException(
            $"Encounter '{encounter.Id}' has a player slot for character '{slot.CharacterId}' but no player controller " +
            "was supplied for it (playerControllers is keyed by character id).",
            nameof(playerControllers));
    }
}
