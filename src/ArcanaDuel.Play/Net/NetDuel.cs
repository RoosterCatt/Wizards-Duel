using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Net;

/// <summary>One duel over the network at this computer: the session, and what goes out and comes in for it.</summary>
internal sealed class NetDuel : IDuelLink
{
    private readonly Action<NetMessage> _send;
    private readonly object _prints = new();
    private readonly Dictionary<int, ulong> _mine = new();
    private readonly Dictionary<(int Round, Seat Place), ulong> _early = new();   // theirs, for rounds not reached here yet

    public int Id { get; }
    public DuelPlan Plan { get; }
    public Seat Own { get; }
    public DuelSession Session { get; }

    private readonly Action<int, IReadOnlyList<Seat>>? _sitsOut;

    /// <param name="send">Queues a message for everybody else in the duel. Must not wait or take a lock.</param>
    /// <param name="inStep">A co-op fight: somebody whose line was lost can come back into it.</param>
    /// <param name="past">What happened in it before it began here, in its order.</param>
    /// <param name="isReturn">The person here was in it before, so the past has their own choices too.</param>
    /// <param name="open">Others may come into it while it runs. Who came into it like that finds themselves in the past.</param>
    /// <param name="sitsOut">At the host: hears which of the others do not choose in a round.</param>
    public NetDuel(ContentPack pack, int id, DuelPlan plan, Seat own, Action<NetMessage> send, bool locksCome = true, bool inStep = false, IReadOnlyList<NetMessage>? past = null, bool isReturn = false,
        Action<int, IReadOnlyList<Seat>>? sitsOut = null, bool open = false)
    {
        _sitsOut = sitsOut;
        LocksCome = locksCome;
        Id = id;
        Plan = plan;
        Own = own;
        _send = send;
        var enters = past?.OfType<NetMessage.CareerJoin>().FirstOrDefault(j => j.Join.Place == own)?.Join;
        Session = DuelSession.Start(pack, plan, own, this, inStep, past is null ? null : session => { foreach (var m in past) Lobby.FeedWatched(session, m); }, isReturn, open, enters);
    }

    // ---- out ----
    public void Chose(SeatChoice choice) => _send(new NetMessage.Choice(Id, Own, choice));
    public void Left() => _send(new NetMessage.Gone(Id, Own, Fled: true));

    // Item 12 (host-judge): PvE runs the take-back protocol — the pick travels as a tentative, a take-back as a retraction, the host locks.
    public bool HostJudges => Plan.Format == DuelFormat.PvE;
    public bool LocksCome { get; private set; }
    public void Tentative(int round, SeatChoice? choice) => _send(new NetMessage.Tentative(Id, Own, round, choice));
    public void Retract(int round) => _send(new NetMessage.Retract(Id, Own, round));

    public void SitsOut(int round, IReadOnlyList<Seat> places) => _sitsOut?.Invoke(round, places);

    public void Round(int round, ulong fingerprint)
    {
        _send(new NetMessage.Print(Id, Own, round, fingerprint));
        bool differs;
        lock (_prints)
        {
            _mine[round] = fingerprint;
            var theirs = _early.Where(e => e.Key.Round == round).ToArray();
            differs = theirs.Any(e => e.Value != fingerprint);
            foreach (var e in theirs) _early.Remove(e.Key);
        }
        if (differs) Disagree();
    }

    // ---- in ----
    public void Take(NetMessage message)
    {
        switch (message)
        {
            case NetMessage.Choice c when c.What is not null: Session.Feed(c.Place, c.What); break;
            case NetMessage.Gone g: Session.FeedGone(g.Place, g.Fled); break;
            case NetMessage.Away a: Session.NoteAway(a.Place, a.Seconds); break;
            case NetMessage.BackIn b: Session.FeedBack(b.Place, b.Round); break;
            case NetMessage.CareerJoin j: Session.FeedJoin(j.Join); break;
            case NetMessage.Disagree: Session.StopOutOfStep(); break;
            case NetMessage.Tentative t: Session.FeedTentative(t.Place, t.What); break;     // a teammate's tentative pick, for the preview
            case NetMessage.Retract r: Session.RetractTentative(r.Place); break;
            case NetMessage.Locked l: Session.Lock(l.Round, l.Picks); break;                // the host's one authoritative set for the side
            case NetMessage.TakeBackRefused: Session.NoteTakeBackRefused(); break;
            case NetMessage.TakeBackTaken: Session.TakeBackTaken(); break;
            case NetMessage.Print p:
                bool differs = false;
                lock (_prints)
                {
                    if (_mine.TryGetValue(p.Round, out ulong mine)) differs = mine != p.Value;
                    else if (p.Round is > 0 and <= 1000) _early[(p.Round, p.Place)] = p.Value;
                }
                if (differs) Disagree();
                break;
        }
    }

    /// <summary>The line is gone: nothing more comes from anybody.</summary>
    public void LineLost()
    {
        LocksCome = false;
        foreach (var place in Session.Others)
            Session.FeedGone(place, fled: false);
        Session.Nudge();
    }

    private void Disagree()
    {
        _send(new NetMessage.Disagree(Id));
        Session.StopOutOfStep();
    }
}
