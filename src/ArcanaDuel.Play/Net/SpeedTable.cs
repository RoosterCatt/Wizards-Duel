namespace ArcanaDuel.Play.Net;

/// <summary>Where a screen puts what its player says about the speed of a duel with others: a lobby, or a career world with friends.</summary>
public interface ISpeedVotes
{
    /// <summary>The duel is on this person's screen now, at this speed. When the people of the duel show it at different speeds, everybody is asked (<see cref="LobbyEvent.SpeedsDiffer"/>).</summary>
    void ShowsAt(PlaySpeed speed);
    /// <summary>The person's pick for everybody after a <see cref="LobbyEvent.SpeedsDiffer"/>; until it is settled they may pick again.</summary>
    void PickSpeed(PlaySpeed speed);
    /// <summary>In the middle of a duel: proposes a speed that all the others must agree to.</summary>
    void ProposeSpeed(PlaySpeed speed);
    /// <summary>The answer to a <see cref="LobbyEvent.SpeedProposed"/>.</summary>
    void VoteSpeed(bool yes);
}

/// <summary>One person of a duel: at which speed they show it, and which one they pick for everybody (null = not yet).</summary>
public sealed record SpeedOf(string Name, PlaySpeed Shows, PlaySpeed? Picked);

/// <summary>The speed of one duel with others, as the host judges it (user 2026-12-23). At the start every screen says its speed. All the same: nothing happens. Else everybody is asked to pick one for all: most
/// picks win when everybody has picked or <see cref="PickTime"/> is over, and a tie goes to the host's pick. Later one person can propose another speed, and all the others must agree (<see cref="SpeedPoll"/>).
/// Speed is outside the duel, so nothing here can change one. It has no lock and no clock of its own: every call, also what it asks to be done later, comes one at a time from its owner.</summary>
/// <param name="people">Who is in the duel now, by id; 0 is the host. Never a computer or somebody who watches.</param>
/// <param name="later">Does something after a while, one at a time with every other call.</param>
internal sealed class SpeedTable(int duel, Func<IEnumerable<int>> people, Func<int, string> nameOf, Action<int, NetMessage> send, Action<TimeSpan, Action> later)
{
    /// <summary>How long the first who shows the duel waits for the speeds of the others.</summary>
    internal static TimeSpan TellTime { get; set; } = TimeSpan.FromSeconds(10);
    /// <summary>How long everybody has to pick (user: about 20 seconds).</summary>
    internal static TimeSpan PickTime { get; set; } = TimeSpan.FromSeconds(20);
    /// <summary>How long the others have to agree to a proposed speed (user: 15 seconds).</summary>
    internal static TimeSpan VoteTime { get; set; } = TimeSpan.FromSeconds(15);

    private readonly Dictionary<int, PlaySpeed> _shown = new(), _picked = new();
    private DateTime _until;                // while everybody picks
    private bool _picks;
    private SpeedPoll? _poll;

    /// <summary>What everybody shows the duel at, once that is known.</summary>
    public PlaySpeed? Agreed { get; private set; }

    /// <summary>Most picks win. A tie goes to the host's pick, or, when that is none of the best, to the slowest of them, so nobody is rushed.</summary>
    public static PlaySpeed Winner(IEnumerable<PlaySpeed> picks, PlaySpeed? hosts)
    {
        var counts = picks.GroupBy(p => p).ToDictionary(g => g.Key, g => g.Count());
        var best = counts.Where(c => c.Value == counts.Values.Max()).Select(c => c.Key).ToArray();
        return hosts is { } h && best.Contains(h) ? h : best.Min();
    }

    // ---- at the start ----

    public void Shows(int who, PlaySpeed speed)
    {
        if (!Enum.IsDefined(speed) || !people().Contains(who)) return;
        bool first = _shown.Count == 0;
        _shown[who] = speed;
        if (Agreed is { } all)              // somebody who comes later, or comes back
        {
            if (speed != all) send(who, new NetMessage.SpeedSettled(duel, all));
            return;
        }
        if (_picks) { Ask(); return; }
        if (first) later(TellTime, () => { if (Agreed is null && !_picks) Compare(); });
        if (people().All(_shown.ContainsKey)) Compare();
    }

    private void Compare()
    {
        var here = Here();
        if (here.Length == 0) return;
        if (here.Select(p => _shown[p]).Distinct().Count() == 1) { Agreed = _shown[here[0]]; return; }
        (_picks, _until) = (true, DateTime.UtcNow + PickTime);
        later(PickTime, () => { if (_picks) Settle(); });
        Ask();
    }

    public void Picks(int who, PlaySpeed speed)
    {
        if (!_picks || !Enum.IsDefined(speed) || !Here().Contains(who)) return;
        _picked[who] = speed;
        if (Here().All(_picked.ContainsKey)) Settle(); else Ask();
    }

    /// <summary>Somebody is not in the duel any more: nobody waits for their speed or their pick.</summary>
    public void Look()
    {
        if (_picks) { if (Here() is { Length: > 0 } here && here.All(_picked.ContainsKey)) Settle(); }
        else if (Agreed is null && _shown.Count > 0 && people().All(_shown.ContainsKey)) Compare();
    }

    /// <summary>Those in the duel whose screen shows it.</summary>
    private int[] Here() => people().Where(_shown.ContainsKey).ToArray();

    private void Ask()
    {
        var here = Here();
        var all = here.Select(p => new SpeedOf(nameOf(p), _shown[p], _picked.TryGetValue(p, out var s) ? s : null)).ToArray();
        int seconds = Math.Max(1, (int)Math.Ceiling((_until - DateTime.UtcNow).TotalSeconds));
        foreach (int p in here) send(p, new NetMessage.SpeedsDiffer(duel, all, seconds));
    }

    /// <summary>When nobody has picked, what everybody shows counts as their pick.</summary>
    private void Settle()
    {
        _picks = false;
        var here = Here();
        if (here.Length == 0) return;
        var votes = here.Any(_picked.ContainsKey) ? _picked : _shown;
        PlaySpeed? hosts = !here.Contains(0) ? null : votes.TryGetValue(0, out var h) ? h : _shown[0];
        Tell(Winner(here.Where(votes.ContainsKey).Select(p => votes[p]), hosts));
    }

    private void Tell(PlaySpeed? speed)
    {
        if (speed is not null) Agreed = speed;
        foreach (int p in people()) send(p, new NetMessage.SpeedSettled(duel, speed));
    }

    // ---- in the middle of it ----

    /// <summary>One vote at a time: a wish while one is open is not heard.</summary>
    public void Wishes(int who, PlaySpeed speed)
    {
        if (_poll is not null || _picks || !Enum.IsDefined(speed) || !people().Contains(who)) return;
        var poll = _poll = new SpeedPoll(who, speed, people());
        if (poll.Unanimous) { Close(true); return; }
        foreach (int p in people().Where(p => p != who)) send(p, new NetMessage.SpeedAsked(duel, nameOf(who), speed));
        later(VoteTime, () => { if (_poll == poll) Close(false); });
    }

    public void Says(int who, bool yes)
    {
        if (_poll is not { } poll || !people().Contains(who)) return;
        var result = poll.Reply(who, yes);
        if (result != SpeedResult.Pending) Close(result == SpeedResult.Yes);
    }

    private void Close(bool apply)
    {
        var speed = _poll!.Speed;
        _poll = null;
        Tell(apply ? speed : null);
    }

    // ---- for a line ----

    /// <summary>A message of somebody in the duel about its speed. False: it is about something else.</summary>
    public bool Take(int who, NetMessage message)
    {
        switch (message)
        {
            case NetMessage.SpeedShown m: Shows(who, m.Speed); return true;
            case NetMessage.SpeedPick m: Picks(who, m.Speed); return true;
            case NetMessage.SpeedWish m: Wishes(who, m.Speed); return true;
            case NetMessage.SpeedVote m: Says(who, m.Yes); return true;
            default: return false;
        }
    }

    /// <summary>What a message of the host about the speed says to the screen, or null when it makes no sense.</summary>
    public static LobbyEvent? Heard(NetMessage message) => message switch
    {
        NetMessage.SpeedAsked m when Enum.IsDefined(m.Speed) && PlayerName.Clean(m.From, out _) is { } from => new LobbyEvent.SpeedProposed(from, m.Speed),
        NetMessage.SpeedSettled m when m.Applied is null || Enum.IsDefined(m.Applied.Value) => new LobbyEvent.SpeedSettled(m.Applied),
        NetMessage.SpeedsDiffer { People: { Count: > 0 and <= 32 } people } m when people.All(p => p is not null && Enum.IsDefined(p.Shows) && (p.Picked is null || Enum.IsDefined(p.Picked.Value)) && PlayerName.Clean(p.Name, out _) == p.Name)
            => new LobbyEvent.SpeedsDiffer(people, Math.Clamp(m.Seconds, 1, 60)),
        _ => null,
    };
}
