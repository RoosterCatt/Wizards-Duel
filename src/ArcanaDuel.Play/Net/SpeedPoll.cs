namespace ArcanaDuel.Play.Net;

/// <summary>How a <see cref="SpeedPoll"/> stands: still waiting, or settled Yes (apply) or No (keep).</summary>
internal enum SpeedResult { Pending, Yes, No }

/// <summary>Item 9a (BD): the host's tally of one speed vote in one duel. The proposer counts as agreeing; every OTHER person of the duel must
/// also agree. One No settles it No at once; the last missing Yes settles it Yes; the 15 s timeout of its <see cref="SpeedTable"/> settles a still-open poll No. Pure:
/// it knows nothing of the clock or the network — the host owns the timer and the sending. A person who leaves is a person who never agreed, so
/// their silence keeps the old speed (the timeout), exactly as the rule says.</summary>
internal sealed class SpeedPoll
{
    public int Proposer { get; }
    public PlaySpeed Speed { get; }
    private readonly HashSet<int> _waiting;     // people who must still say Yes (never the proposer)

    /// <param name="voters">The people of the duel, the proposer included; the proposer is dropped (they already agree by proposing).</param>
    public SpeedPoll(int proposer, PlaySpeed speed, IEnumerable<int> voters)
    {
        Proposer = proposer;
        Speed = speed;
        _waiting = voters.Where(v => v != proposer).ToHashSet();
    }

    /// <summary>Nobody else is left to agree: the proposer is the only person, so it can apply at once.</summary>
    public bool Unanimous => _waiting.Count == 0;

    public bool Done { get; private set; }

    /// <summary>A person's Yes or No. A No settles it No; the last Yes settles it Yes; otherwise it waits.</summary>
    public SpeedResult Reply(int id, bool yes)
    {
        if (Done) return SpeedResult.Pending;
        if (!yes) return Settle(false);
        _waiting.Remove(id);
        return _waiting.Count == 0 ? Settle(true) : SpeedResult.Pending;
    }

    /// <summary>The 15 s ran out: a still-open poll keeps the old speed.</summary>
    public SpeedResult Timeout() => Done ? SpeedResult.Pending : Settle(false);

    private SpeedResult Settle(bool yes) { Done = true; return yes ? SpeedResult.Yes : SpeedResult.No; }
}
