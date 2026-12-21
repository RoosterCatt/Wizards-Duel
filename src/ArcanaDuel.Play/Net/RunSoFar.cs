using ArcanaDuel.Content;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Net;

/// <summary>[task 7.7] A run with others from its start to now, for the computer of somebody who comes back into it. Every computer makes its run out of the first five values, also when it starts, so a run that is made
/// again is the same one. A co-op run then goes through everything the host relayed, in its order (<see cref="Past"/>): it is all choices, and the offers of a room are worked out again. A competitive run is taken as it
/// stands (<see cref="Contest"/>): there the players report whole runs, so the way to it would be long.</summary>
internal sealed record RunSoFar(int Run, int Seed, RoguelikeMode Mode, bool CheatsOff, IReadOnlyList<RunPlayer> Players)
{
    /// <summary>A resumed run: the saved run of each player it started with.</summary>
    public IReadOnlyList<NetMessage.RogueSave>? Saves { get; init; }
    public IReadOnlyList<NetMessage>? Past { get; init; }
    public ContestSoFar? Contest { get; init; }
    /// <summary>[task 7.8] The floor all start on. A resumed run stands where its save stands.</summary>
    public int Floor { get; init; } = 1;

    private IReadOnlyDictionary<int, RunUpgrades> Takes => Players.Where(p => p.Take is not null).ToDictionary(p => p.Id, p => p.Take!);
    private IReadOnlyList<(int, string, string?)> Roster => Players.Select(p => (p.Id, p.Name, p.School)).ToArray();

    public RogueSession Coop(ContentPack pack)
    {
        var session = RogueSession.StartCoop(Run, Seed, pack, Roster, hostId: 0, CheatsOff, Floor, Takes);
        if (Saves is { Count: > 0 }) session.RestoreRuns(Saves.ToDictionary(s => s.Player, s => s.Run));
        foreach (var said in Past ?? Array.Empty<NetMessage>()) session.Redo(said);
        return session;
    }

    public ContestSession Competitive(ContentPack pack)
    {
        var session = ContestSession.StartContest(Run, Seed, pack, Roster, hostId: 0, CheatsOff, Floor, Takes);
        if (Saves is { Count: > 0 }) session.RestoreRuns(Saves.ToDictionary(s => s.Player, s => s.Run));
        if (Contest is { } now) session.Take(now);
        return session;
    }

    /// <summary>What came over the line can be made into a run in which this player is. What is wrong inside it shows when it is made.</summary>
    public bool IsSane(int run, int player) =>
        Run == run && Floor is >= 1 and <= 5 && Players is not null && Players.All(p => p is not null && RunBank.IsSane(p.Take) && PlayerName.Clean(p.Name, out _) == p.Name && (p.School is null || DuelSetup.IsMainSchool(p.School)))
        && Players.Select(p => p.Id).Distinct().Count() == Players.Count && Players.Any(p => p.Id == player)
        && (Mode == RoguelikeMode.Coop ? Past is not null
            : Mode == RoguelikeMode.Competitive && Contest is { Members: not null } c && Enum.IsDefined(c.Phase) && c.Members.Select(m => m?.Id).SequenceEqual(Players.Select(p => (int?)p.Id)));
}

/// <summary>Somebody who started the run, as they were then.</summary>
internal sealed record RunPlayer(int Id, string Name, string? School)
{
    /// <summary>[task 7.8] What they bought for this run.</summary>
    public RunUpgrades? Take { get; init; }
}

/// <summary>[task 7.7] Everything a <see cref="ContestSession"/> holds, for the line. Boons go by their id, a pairing as pairs.</summary>
internal sealed record ContestSoFar(ContestPhase Phase, int Round, RunGate? Gate, ContestPairs? Pairing, IReadOnlyList<ContestPairs> Past, IReadOnlyList<int> WonPvP, IReadOnlyList<int> Resolved,
    IReadOnlyDictionary<int, string> Awarded, IReadOnlyDictionary<int, string> Votes, IReadOnlyList<ContestPlayer> Members);

internal sealed record ContestPlayer(int Id, Run Run, PlayerScore Score, string? Boon, bool Left, bool Done, StepResult? Pay, int PreRoundHealth, int Arrived);

internal sealed record ContestPairs(IReadOnlyList<RoguePair> Duels, int? OddOneOut)
{
    public static ContestPairs? Of(RunPvPPairing? p) => p is null ? null : new(p.Duels.Select(d => new RoguePair(d.A, d.B)).ToArray(), p.OddOneOut);
    public RunPvPPairing Back() => new(Duels.Select(d => (d.A, d.B)).ToArray(), OddOneOut);
}
