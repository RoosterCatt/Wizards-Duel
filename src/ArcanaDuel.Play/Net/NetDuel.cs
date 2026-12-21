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

    /// <param name="send">Queues a message for everybody else in the duel. Must not wait or take a lock.</param>
    public NetDuel(ContentPack pack, int id, DuelPlan plan, Seat own, Action<NetMessage> send, bool locksCome = true)
    {
        LocksCome = locksCome;
        Id = id;
        Plan = plan;
        Own = own;
        _send = send;
        Session = DuelSession.Start(pack, plan, own, this);
    }

    // ---- out ----
    public void Chose(SeatChoice choice) => _send(new NetMessage.Choice(Id, Own, choice));
    public void Left() => _send(new NetMessage.Gone(Id, Own, Fled: true));

    // Item 12 (host-judge): PvE runs the take-back protocol — the pick travels as a tentative, a take-back as a retraction, the host locks.
    public bool HostJudges => Plan.Format == DuelFormat.PvE;
    public bool LocksCome { get; private set; }
    public void Tentative(int round, SeatChoice? choice) => _send(new NetMessage.Tentative(Id, Own, round, choice));
    public void Retract(int round) => _send(new NetMessage.Retract(Id, Own, round));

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
        foreach (var place in Plan.People)
            if (place != Own) Session.FeedGone(place, fled: false);
    }

    private void Disagree()
    {
        _send(new NetMessage.Disagree(Id));
        Session.StopOutOfStep();
    }
}
