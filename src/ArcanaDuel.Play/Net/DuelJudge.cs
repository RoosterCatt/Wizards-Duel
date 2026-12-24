using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Net;

/// <summary>
/// The single judge of one PvE duel's take-back (item 12, Coordinator 2026-12-07). It lives at the host and is the ONLY thing that decides
/// when a side is locked, so every computer resolves the same picks and no clock or hash ever decides. It is pure: it holds the tentative of
/// each person of a round, and a side is locked the moment every person still on that side holds a pick for the round. Picks are tagged with
/// the round they are for; a tentative or take-back for a round the side has already locked is stale and does nothing (a take-back is refused).
/// Because a person can not reach the next round until they have the lock of this one (the engine runs in lockstep), and one person's messages
/// arrive in order, a stale message is never mistaken for the next round's.
/// </summary>
/// <remarks>Not thread-safe: the host calls it under its own lock.</remarks>
internal sealed class DuelJudge
{
    /// <summary>What the judge decided for one message. <paramref name="Lock"/>: the side (team) just locked, with its authoritative picks for
    /// <paramref name="Round"/>. <paramref name="Refused"/>: a take-back that came too late — tell that person.</summary>
    internal readonly record struct Verdict(int? Lock, int Round, IReadOnlyList<LockedPick> Picks, Seat? Refused)
    {
        public static readonly Verdict Nothing = new(null, 0, System.Array.Empty<LockedPick>(), null);
    }

    private readonly Dictionary<Seat, int> _team = new();                 // the person seats still in the duel, and their side
    private readonly Dictionary<Seat, int> _from = new();                 // who came back: the first round they choose in
    private readonly Dictionary<int, int> _lockedThrough = new();         // the highest round each side has locked (default 0)
    private readonly Dictionary<Seat, (int Round, SeatChoice? What)> _pending = new();   // each person's tentative/skip of the round being gathered

    /// <summary>The people and their sides at the start of the duel.</summary>
    public DuelJudge(IReadOnlyDictionary<Seat, int> people)
    {
        foreach (var (seat, team) in people) _team[seat] = team;
    }

    /// <summary>A person's tentative pick (or a skip when <paramref name="what"/> is null) for a round.</summary>
    public Verdict Tentative(Seat seat, int round, SeatChoice? what)
    {
        if (!_team.TryGetValue(seat, out int team)) return Verdict.Nothing;    // not a person of this duel, or already gone
        if (round <= Locked(team) || round < _from.GetValueOrDefault(seat)) return Verdict.Nothing;      // stale: that round is already locked, or the computer plays it for somebody who came back
        _pending[seat] = (round, what);
        return Complete(team, round);
    }

    /// <summary>A person takes their tentative pick of a round back.</summary>
    public Verdict Retract(Seat seat, int round)
    {
        if (!_team.TryGetValue(seat, out int team)) return Verdict.Nothing;
        if (round <= Locked(team)) return new Verdict(null, 0, System.Array.Empty<LockedPick>(), seat);   // too late: the side is locked
        if (_pending.TryGetValue(seat, out var had) && had.Round == round) { _pending.Remove(seat); return Verdict.Nothing; }
        return new Verdict(null, 0, System.Array.Empty<LockedPick>(), seat);     // nothing of this round to take back
    }

    /// <summary>A person left the duel: the judge stops waiting for them, which may complete a side.</summary>
    public Verdict Left(Seat seat)
    {
        if (!_team.Remove(seat, out int team)) return Verdict.Nothing;
        _pending.Remove(seat);
        return _team.Values.Contains(team) ? Complete(team, Locked(team) + 1) : Verdict.Nothing;
    }

    /// <summary>Somebody who left the duel is back. Gives the first round they choose in: the one after the round being gathered now, which some computer may already have planned with the computer in their place (no
    /// computer is further: each waits for the lock of a round before it plans the next one). Null when they were never given up, so they are waited for as before.</summary>
    public int? Returned(Seat seat)
    {
        if (_team.ContainsKey(seat)) return null;
        _team[seat] = seat.Team;
        return _from[seat] = Locked(seat.Team) + 2;
    }

    /// <summary>Somebody new comes into the duel. Gives the first round they are in, as for <see cref="Returned"/>.</summary>
    public int Joined(Seat seat)
    {
        _team[seat] = seat.Team;
        return _from[seat] = Locked(seat.Team) + 2;
    }

    /// <summary>What somebody held for this round counts no more: they are back at the start of their turn. True when there was something.</summary>
    public bool Forget(Seat seat) => _pending.Remove(seat);

    private int Locked(int team) => _lockedThrough.GetValueOrDefault(team);

    /// <summary>Locks a side when every person still on it holds a pick for the round being gathered. Nobody chooses in it when those who are left come back only after it.</summary>
    private Verdict Complete(int team, int round)
    {
        if (round != Locked(team) + 1) return Verdict.Nothing;                   // not the round we are gathering now
        var mine = _team.Where(p => p.Value == team).Select(p => p.Key).ToArray();
        if (mine.Length == 0) return Verdict.Nothing;
        mine = mine.Where(s => _from.GetValueOrDefault(s) <= round).ToArray();
        if (!mine.All(s => _pending.TryGetValue(s, out var p) && p.Round == round)) return Verdict.Nothing;

        var picks = mine.Where(s => _pending[s].What is not null)
            .OrderBy(s => s.Team).ThenBy(s => s.Position)
            .Select(s => new LockedPick(s, _pending[s].What!)).ToArray();
        _lockedThrough[team] = round;
        foreach (var s in mine) _pending.Remove(s);
        return new Verdict(team, round, picks, null);
    }
}
