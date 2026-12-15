using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// How a player who LEFT a multiplayer run is played by the computer (E9-q4): the run keeps them in and the computer makes their travelling CHOICES for them, so the
/// player field stays stable (the competitive pairing's no-repeat rule needs it, W2) and the party is never short a member. Every substitute choice is a NEW seeded
/// roll (<see cref="RunSeeds.For"/>), so it comes from the shared seed, never a clock or a hash order — every computer produces the SAME choice for the absent player
/// and all agree. The computer's play of the leaver's actual fights is the duel engine's own computer play (the net layer seats the leaver's wizard as a computer);
/// this class only fills the leaver's run decisions (path, boon pick) that would otherwise travel as a human choice. Pure and deterministic.
/// </summary>
public static class RogueLeaver
{
    /// <summary>A seeded index into <paramref name="count"/> options, from a NEW purpose keyed by the run seed, a scope (the current node id, or the PvP round) and the
    /// absent player's lobby id, so every computer picks the same option for them.</summary>
    private static int Index(int count, int runSeed, int scope, int playerId, string purpose) =>
        Math.Min(count - 1, (int)(new SeededRandom(RunSeeds.For(runSeed, scope, playerId, purpose)).NextDouble() * count));

    /// <summary>The node an absent player's run moves to next: a seeded pick among the legal nodes (<see cref="Runs.NextNodes"/>), keyed by the node they are on
    /// (<paramref name="atNodeId"/>) so a reload picks the same one. In co-op this is the leaver's vote; in competitive it is their own path.</summary>
    public static int PathPick(int runSeed, int atNodeId, int playerId, IReadOnlyList<int> legalNodes)
    {
        ArgumentNullException.ThrowIfNull(legalNodes);
        if (legalNodes.Count == 0) throw new ArgumentException("An absent player has no node to move to.", nameof(legalNodes));
        return legalNodes[Index(legalNodes.Count, runSeed, atNodeId, playerId, "leaver-path")];
    }

    /// <summary>The boon an absent player picks from the three offered at a PvP round (<see cref="RunContest.OffersFor"/>): a seeded pick keyed by the round, so the
    /// computer's choice for the leaver is fixed and every computer agrees. Used whenever the leaver is the one who must pick (a winner picking the loser's Bad, or a
    /// loser picking the winner's Good).</summary>
    public static Boon BoonPick(IReadOnlyList<Boon> offers, int runSeed, int round, int playerId)
    {
        ArgumentNullException.ThrowIfNull(offers);
        if (offers.Count == 0) throw new ArgumentException("There is no boon to pick.", nameof(offers));
        return offers[Index(offers.Count, runSeed, round, playerId, "leaver-boon")];
    }
}
