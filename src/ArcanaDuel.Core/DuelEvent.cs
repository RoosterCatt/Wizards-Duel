namespace ArcanaDuel.Core;

/// <summary>Why a wizard's turn passed without a cast.</summary>
public enum PassReason
{
    /// <summary>The controller chose to pass.</summary>
    ChoseTo,

    /// <summary>The controller passed and the wizard's hand was empty.</summary>
    NoCards,

    Stunned,

    /// <summary>The chosen target is defeated, or was never a valid target for the spell.</summary>
    TargetUnavailable,

    /// <summary>The chosen card or spell is not in the hand (for a creature: not in its deck).</summary>
    NotInHand,

    /// <summary>PvE: the wizard was down when the round was planned and was healed back before its turn.</summary>
    NothingPlanned,

    /// <summary>There is no free place on its side for a minion.</summary>
    NoPlace,

    /// <summary>The card is for a minion, and it has none it can use it on.</summary>
    NoMinion,

    /// <summary>PvP allows the card only to be fused.</summary>
    OnlyForFusing,
}

/// <summary>
/// Something that happened in a duel, sent by <see cref="DuelEngine.Run"/> in the order things happen. An event is
/// sent after its change was made, so the duel can be read while handling it. Listening never uses a roll or changes
/// a result. Lists in events are copies.
/// <para>After a cast: <see cref="SpellCast"/>, then <see cref="Reshuffled"/>, then <see cref="PipReturned"/>, then for each target
/// <see cref="StunBlocked"/>, <see cref="Defeated"/> and <see cref="Revived"/>.</para>
/// </summary>
public abstract record DuelEvent
{
    /// <summary>Sent once the starting side is known, before anyone gains a pip or a card.
    /// <paramref name="StartingTeam"/> is 0 (Team A) or 1 (Team B).</summary>
    public sealed record DuelStarted(int StartingTeam, IReadOnlyList<Combatant> TurnOrder) : DuelEvent;

    public sealed record RoundStarted(int Round) : DuelEvent;

    /// <summary>Not sent when a full pool refused the pip.</summary>
    public sealed record PipGained(Combatant Combatant, bool IsPower) : DuelEvent;

    /// <summary>Stored power made one of its pips better: a plain one is a power pip now (<paramref name="School"/> is null), or a power
    /// pip is one of this school.</summary>
    public sealed record PipTurned(Combatant Combatant, string? School) : DuelEvent;

    /// <summary>An opening hand or a refill. Not sent when no card was drawn.</summary>
    public sealed record CardsDrawn(Combatant Combatant, IReadOnlyList<Card> Cards) : DuelEvent;

    public sealed record CardDiscarded(Combatant Combatant, Card Card) : DuelEvent;

    /// <summary>An enchant was put on another card of the hand.</summary>
    public sealed record CardEnchanted(Combatant Combatant, Card Enchant, Card On) : DuelEvent;

    /// <summary>Two cards of the hand became a third one.</summary>
    public sealed record CardsFused(Combatant Combatant, Card A, Card B, Card Made) : DuelEvent;

    public sealed record TreasureDrawn(Combatant Combatant, Card Card) : DuelEvent;

    /// <summary>The cards that went from the discard pile back into the main deck. Not sent when there were none.</summary>
    public sealed record Reshuffled(Combatant Combatant, IReadOnlyList<Card> Cards) : DuelEvent;

    /// <summary>One over-time effect ticked. <paramref name="Amount"/> is the health restored, or the damage of the hit.</summary>
    public sealed record OverTimeTicked(Combatant Combatant, int Amount, bool IsHeal) : DuelEvent
    {
        /// <summary>The school of the damage. Empty for a heal.</summary>
        public string SchoolId { get; init; } = "";

        /// <summary>Who cast the effect, so a listener can say whose damage or healing this is.</summary>
        public Combatant? Source { get; init; }
    }

    /// <summary>A cast that landed, fizzled or could not be paid for. <paramref name="Card"/> is null for a combatant
    /// without a hand.</summary>
    public sealed record SpellCast(Card? Card, CastResult Result) : DuelEvent
    {
        /// <summary>The cheat of the caster that cast it, out of its turn and for nothing (boss-4v8.md part C). Null for an ordinary cast.</summary>
        public Cheat? Cheat { get; init; }
    }

    /// <summary>A boss says something as a cheat of its goes off (our own words).</summary>
    public sealed record CheatSaid(Combatant Boss, string Words) : DuelEvent;

    /// <summary>A cheat of <paramref name="Boss"/> changed the spell <paramref name="Caster"/> is casting from <paramref name="Was"/> into
    /// <paramref name="Now"/> before it lands. <paramref name="ToBoss"/>: it goes to the boss instead of its targets.</summary>
    public sealed record CheatChanged(Combatant Boss, Combatant Caster, Spell Was, Spell Now, bool ToBoss) : DuelEvent;

    public sealed record Passed(Combatant Combatant, PassReason Reason) : DuelEvent;

    public sealed record StunBlocked(Combatant Combatant) : DuelEvent;

    /// <summary>A wizard began its turn with no card in its hand, its main deck or its side deck, so it is out (<see cref="CardPiles.OutOfCards"/>).
    /// Sent just before its <see cref="Defeated"/>, after the knockout was made. It was no one's hit: nobody is credited with it.</summary>
    public sealed record OutOfCards(Combatant Combatant) : DuelEvent;

    public sealed record Defeated(Combatant Combatant) : DuelEvent;

    public sealed record Revived(Combatant Combatant) : DuelEvent;

    /// <summary>A wizard or creature came into the running duel (<see cref="DuelEngine.Arrivals"/>). It acts from this round on.</summary>
    public sealed record Arrived(Combatant Who, IReadOnlyList<Combatant> TurnOrder) : DuelEvent;

    /// <summary>A minion came. It acts from the next round on. <paramref name="TurnOrder"/> is the new order of turns.</summary>
    public sealed record MinionCame(Combatant Owner, Combatant Minion, IReadOnlyList<Combatant> TurnOrder) : DuelEvent;

    /// <summary>A minion is no longer there, defeated ones included.</summary>
    public sealed record MinionLeft(Combatant Minion, MinionExit Reason, IReadOnlyList<Combatant> TurnOrder) : DuelEvent;

    /// <summary>An aura ran out of rounds. Not sent when one is replaced or lost to defeat.</summary>
    public sealed record AuraEnded(Combatant Combatant) : DuelEvent
    {
        /// <summary>It was a shadow form.</summary>
        public bool IsForm { get; init; }
    }

    /// <summary>A polymorph ran out of rounds. Not sent when it is lost to defeat.</summary>
    public sealed record ShapeEnded(Combatant Combatant, ShapeKind Was) : DuelEvent;

    public sealed record ShadowPipGained(Combatant Combatant) : DuelEvent;

    /// <summary>Something became of a pact. <paramref name="Level"/> is the size of the creature now, <paramref name="Damage"/> what its
    /// wizard took when it ended.</summary>
    public sealed record PactTurned(Combatant Caster, Combatant Holder, Thing What, PactTurn Turn, int Level, int Damage) : DuelEvent;

    public sealed record DuelOver(DuelOutcome Outcome) : DuelEvent;

    /// <summary>It paid more for a spell than it costs, and its pip conversion gave one plain pip back. Comes after the cast, whatever became of that.</summary>
    public sealed record PipReturned(Combatant Who) : DuelEvent;
}
