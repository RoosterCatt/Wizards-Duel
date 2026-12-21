using ArcanaDuel.Content;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Net;

/// <summary>[task 7.7] What a player of a competitive run had on their own screen when their line was lost. The others know only what was reported last.</summary>
/// <param name="Mine">Their run between two steps: a step that was on is not in it, but its try is counted (<see cref="Runs.CountFightTry"/>), as in a saved solo run.</param>
/// <param name="AtGate">They had reported their arrival at a PvP round, so <paramref name="Mine"/> has not changed since.</param>
/// <param name="Over">Their run had ended.</param>
public sealed record OwnRun(Run Mine, PlayerScore Score, bool AtGate, bool Over);

/// <summary>[task 7.7] How a player of a competitive run goes on after they came back. Both games ask this, so no screen decides it.</summary>
/// <param name="Mine">The run they go on with.</param>
/// <param name="AtGate">They stand at a PvP round that has not begun, or in the one that is on, and wait.</param>
/// <param name="Ended">Their run has ended: they watch.</param>
/// <param name="IsOwn">It is the run of their own screen, so the others have to hear it (<see cref="Lobby.ReportProgress"/>, with <paramref name="Round"/>). Else it is the one everybody has.</param>
/// <param name="Round">The PvP round they stand at, or -1.</param>
/// <param name="StartPack">Nothing was done yet: the picks of the start are open.</param>
public sealed record RunReturn(Run Mine, PlayerScore Score, bool AtGate, bool Ended, bool IsOwn, int Round, bool StartPack)
{
    /// <param name="own">What was on their own screen, or null when the game was closed since.</param>
    /// <param name="pack">The cards of the run.</param>
    public static RunReturn Into(RogueView view, int myId, OwnRun? own, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(pack);
        var score = view.Scores.FirstOrDefault(s => s.Id == myId)?.Score ?? new PlayerScore();
        bool ended = view.Ended.Contains(myId);
        // The run everybody has counts when nothing is left of the own one, when it has ended, and when the own one was reported last at a PvP round: the round may have paid since.
        bool isOwn = own is not null && !ended && !(own.AtGate && own.Mine.At is { } at && view.Me.Arc == own.Mine.Arc && view.Me.Done.Contains(at));
        var mine = isOwn ? own!.Mine : view.Me;
        if (isOwn) score = own!.Score with { PvPWins = score.PvPWins };          // the rounds are counted by the host
        ended |= isOwn && own!.Over;

        int round = -1;
        bool atGate = false;
        if (!ended && mine.Map.Nodes.FirstOrDefault(n => n.Id == mine.At) is { } room && RunContest.IsPvPRoom(mine, room) && RunContest.RoundAfter(mine.Arc, room.Row) is { } r)
        {
            bool inIt = view.PvP is { } p && (p.OddOneOut == myId || p.OpponentOf(myId) is not null);
            atGate = r > view.Round || (r == view.Round && inIt);
            if (atGate) round = r;
        }
        // The pack of the start is open when no card of it is in the run: it may have been reported with it. A run with bought upgrades says itself what is open.
        bool packOpen = !ended && mine is { FloorsBefore: 0, At: null, Done.Count: 0 }
            && (mine.ToPick is not null || (own is null && Cards(mine) == Cards(Runs.New(mine.Seed, mine.School, mine.Arc, pack))));
        return new RunReturn(mine, score, atGate, ended, isOwn, round, packOpen);

        static int Cards(Run r) => r.Collection.Values.Sum() + (r.Deck is { } d ? d.Cards.Concat(d.SideCards).Sum(c => c.Copies) : 0);
    }
}
