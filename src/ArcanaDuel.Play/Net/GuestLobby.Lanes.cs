using ArcanaDuel.Content;
using ArcanaDuel.Play.Lanes;

namespace ArcanaDuel.Play.Net;

public sealed partial class GuestLobby
{
    /// <summary>Changes the prints this computer sends, for a test of boards that differ. Null in the game.</summary>
    internal Func<ulong, ulong>? PrintForTest;
    /// <summary>The line breaks, without a goodbye.</summary>
    internal void CutForTest() => _line.CutForTest();

    public override void SetLaneDeck(LaneDeck deck)
    {
        lock (Gate) if (!IsClosed && IsFine(deck, LaneCardsPack)) _line.Send(new NetMessage.LaneMine(deck));
    }

    public override void PlayLane(string card, int hand, int lane, int who = 0) => _line.Send(new NetMessage.LanePlays(LanesId, card, hand, lane, who));
    public override void PickLaneSpeed(PlaySpeed speed) => _line.Send(new NetMessage.LaneSpeed(LanesId, speed));
    public override void GiveUpLanes() => _line.Send(new NetMessage.LaneGivesUp(LanesId));
    public override void WatchLanes() => _line.Send(new NetMessage.LaneAsk());

    public override void LeaveLanes()
    {
        lock (Gate)
        {
            LanesHere = null;
            if (Kept is { Lanes: true }) RunEnded();             // whoever goes back to the lobby has left the match
        }
        _line.Send(new NetMessage.LaneBack());
    }

    private void OnLanes(NetMessage message)
    {
        lock (Gate)
        {
            if (IsClosed) return;
            switch (message)
            {
                case NetMessage.LaneBegins b:
                    if (!IsSane(b.All, LaneCardsPack))
                    {
                        _whyClosed = "The host started a match that this version does not understand.";
                        ThreadPool.QueueUserWorkItem(_ => _line.Dispose());      // not here: this is the line's own thread
                        return;
                    }
                    if (b.Secret is { Length: > 0 and <= 200 } secret)
                    {
                        Kept = new KeptPlace { Address = _address, Run = b.All.Match, Secret = secret, Player = _name, Host = Now.People.First(p => p.IsHost).Name, SinceUtc = DateTime.UtcNow, Lanes = true };
                        _places?.Save(Kept);
                    }
                    FollowLanes(b.All, (at, value) => _line.Send(new NetMessage.LanePrint(b.All.Match, b.Copy, at, PrintForTest?.Invoke(value) ?? value)));
                    break;
                case NetMessage.LanePuts p when p.Match == LanesId && p.New is not null && p.UpTo is >= 0 and <= MostSteps && LanesHere is { } here && p.New.All(n => IsSane(n, here.Match.Players)): here.Hear(p.UpTo, p.New); break;
                case NetMessage.LaneWaits w when w.Match == LanesId && w.Who is { Name: not null, Player: >= 0 and < 4, Seconds: >= 0 and <= 600 }: Tell(new LobbyEvent.LanesWait(w.Who)); break;
                case NetMessage.LanePaces v when v.Match == LanesId && LanesHere is { } mine && v.Pace is { Picks: not null } pace && Enum.IsDefined(pace.Counts) && pace.Picks.Count == mine.Match.Players && pace.Picks.All(one => one is null || Enum.IsDefined(one.Value)): mine.Pace = pace; break;
                case NetMessage.LaneOver o when o.Match == LanesId: Tell(new LobbyEvent.LanesOver(o.Why is { Length: > 0 and <= 200 } why ? why : "The host ended the match.")); break;
            }
        }
    }

    /// <summary>The match is over in the lobby: there is nothing to come back to any more. Call with the lock held.</summary>
    private void LanesMayBeOver(LobbyState now)
    {
        if (now.LanesOn is null && Kept is { Lanes: true }) RunEnded();
    }

    private const int MostSteps = 100_000;
    private static bool IsSane(LanePut? p, int players) => p is { At: >= 0 and <= MostSteps, Player: >= 0, Hand: >= -1 and < LaneRules.WholeHand, Lane: >= 0 } && p.Player < players && (p.Lane < LaneRules.Lanes || p.Hand >= LaneRules.Hand);
    private static bool IsSane(LaneSeat? s, ContentPack lanePack) => s is { Name: { Length: > 0 and <= 40 } } && IsFine(s.Deck, lanePack);

    /// <summary>Whether a match that came over the line can be one.</summary>
    internal static bool IsSane(LaneStart? s, ContentPack lanePack) =>
        s is { Place: { Length: <= 40 }, UpTo: >= 0 and <= MostSteps, Past.Count: <= 20_000, Seats.Count: 2 or 4 } && s.Seats.All(p => IsSane(p, lanePack) && (s.Seats.Count == 2 || p.Deck.Guards.Count <= 1))
        && s.Past.All(p => IsSane(p, s.Seats.Count)) && s.Past.Zip(s.Past.Skip(1)).All(p => p.First.At <= p.Second.At);
}
