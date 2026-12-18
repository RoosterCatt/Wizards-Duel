using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>What a question-mark node turned out to be (spec 5.6).</summary>
public enum MysteryKind
{
    /// <summary>Any other event but boss, dungeon and another question mark: see <see cref="MysteryOutcome.Event"/>.</summary>
    Event,

    /// <summary>A PvP duel against a wizard within 5 levels of the player's: <see cref="MysteryOutcome.WizardLevel"/>.</summary>
    PvP,

    /// <summary>A team duel, <see cref="MysteryOutcome.TeamSize"/> a side. The player is always place 1, the teammates are computer wizards.</summary>
    Team,

    /// <summary>A miniboss alone.</summary>
    Miniboss,

    /// <summary>One against <see cref="MysteryOutcome.Enemies"/> regular enemies (3 or 4), elite chance as usual.</summary>
    Ambush,

    /// <summary>A short story with three choices: C6 holds the texts and picks one by <see cref="MysteryOutcome.StorySeed"/>.</summary>
    Story,
}

/// <summary>The roll of a question mark. Only the fields of its <see cref="Kind"/> are set (the others are 0 or null).</summary>
public sealed record MysteryOutcome(MysteryKind Kind)
{
    public EventKind? Event { get; init; }
    public int WizardLevel { get; init; }
    public int TeamSize { get; init; }
    public int Enemies { get; init; }
    public int StorySeed { get; init; }
}

/// <summary>
/// The question mark node. One roll of <see cref="RunSeeds.For"/> (purpose "mystery") of the run, floor and node decides it, so a reload gives the same
/// outcome. Every weight here is [ours]; the spec only lists the outcomes and says 2v2 is commonest and 4v4 rarest.
/// </summary>
public static class Mystery
{
    /// <summary>[ours] The outcomes and their weights (percent).</summary>
    private static readonly (MysteryKind Kind, int Weight)[] Kinds =
    {
        (MysteryKind.Event, 40), (MysteryKind.Team, 15), (MysteryKind.Story, 15), (MysteryKind.Ambush, 12),
        (MysteryKind.PvP, 10), (MysteryKind.Miniboss, 8),
    };

    /// <summary>[ours] The events an <see cref="MysteryKind.Event"/> can be, with the weights the map gives them (never Boss, Dungeon or Mystery).</summary>
    private static readonly (EventKind Kind, int Weight)[] Events =
    {
        (EventKind.Duel, 45), (EventKind.PvPDuel, 8), (EventKind.Bazaar, 8), (EventKind.Campfire, 7), (EventKind.Treasure, 7),
    };

    /// <summary>[ours] Players a side in a team duel, and their weights: 2v2 commonest, 4v4 rarest.</summary>
    private static readonly (int Size, int Weight)[] TeamSizes = { (2, 60), (3, 30), (4, 10) };

    /// <summary>[ours] Enemies in an ambush, and their weights: 1v3 more often than 1v4.</summary>
    private static readonly (int Enemies, int Weight)[] Ambushes = { (3, 60), (4, 40) };

    /// <summary>[user] The PvP wizard's level is the player's plus or minus up to this much.</summary>
    public const int PvPLevelSpread = 5;

    public static MysteryOutcome Roll(Run run, MapNode node)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        var rng = new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, "mystery"));
        var kind = Pick(Kinds, rng);
        var outcome = kind switch
        {
            MysteryKind.Event => new MysteryOutcome(kind) { Event = Pick(EventsAt(node), rng) },
            // A wizard 5 below to 5 above (11 levels, equally likely), kept inside 1 to 180: at the ends the spread is only on one side.
            MysteryKind.PvP => new MysteryOutcome(kind)
                { WizardLevel = Math.Clamp(run.Level + (int)(rng.NextDouble() * (2 * PvPLevelSpread + 1)) - PvPLevelSpread, 1, RunLevels.MaxLevel) },
            MysteryKind.Team => new MysteryOutcome(kind) { TeamSize = Pick(TeamSizes, rng) },
            MysteryKind.Ambush => new MysteryOutcome(kind) { Enemies = Pick(Ambushes, rng) },
            MysteryKind.Story => new MysteryOutcome(kind) { StorySeed = RunSeeds.For(run.Seed, run.Arc, node.Id, "story") },
            _ => new MysteryOutcome(kind),
        };
        // [user 2026-12-18] In a competitive run PvP is only against another player (RunContest.WithPvPRooms): a question mark that rolled a computer PvP wizard is an ordinary duel. After the rolls: none moves.
        return run.PvPRooms && (outcome is { Kind: MysteryKind.PvP } or { Event: EventKind.PvPDuel })
            ? new MysteryOutcome(MysteryKind.Event) { Event = EventKind.Duel } : outcome;
    }

    /// <summary>[E2/U3, OURS] The events a question mark on this node can be: all of <see cref="Events"/>, but a treasure chest only where the map may put one
    /// (<see cref="MapMaker.TreasureAllowed"/>: row 3 or later AND level 5 or later). The roll is still one draw, so no other seed moves.</summary>
    private static (EventKind Kind, int Weight)[] EventsAt(MapNode node) =>
        MapMaker.TreasureAllowed(node.Row, node.Level) ? Events : Events.Where(e => e.Kind != EventKind.Treasure).ToArray();

    private static T Pick<T>((T Value, int Weight)[] table, IRandom rng)
    {
        double roll = rng.NextDouble() * table.Sum(t => t.Weight);
        foreach (var (value, weight) in table)
        {
            if (roll < weight) return value;
            roll -= weight;
        }
        return table[^1].Value; // not reached: roll < total
    }
}
