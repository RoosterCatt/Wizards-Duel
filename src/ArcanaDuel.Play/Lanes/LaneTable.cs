using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

/// <summary>A play as it travels: before the step after <paramref name="At"/>. <paramref name="Hand"/> -1: this player gives up, and the team with them. A side spell
/// (<see cref="LaneMatch.WhyNot"/>) goes to a duel, there at <paramref name="Who"/>.</summary>
public sealed record LanePut(int At, int Player, int Hand, int Lane, int Who = 0);

/// <summary>One of the players (<see cref="LaneMatch.SideOf"/>). <paramref name="Person"/>: their id in the lobby, null = the computer.</summary>
public sealed record LaneSeat(int? Person, string Name, LaneDeck Deck)
{
    /// <summary>The badge they wear under their name, or null.</summary>
    public string? Badge { get; init; }
}

/// <summary>Everything a computer needs to stand where the others stand: how it began, what was played, and how far the clock is.</summary>
public sealed record LaneStart(int Match, int Seed, string Place, IReadOnlyList<LaneSeat> Seats, IReadOnlyList<LanePut> Past, int UpTo)
{
    /// <summary>One against one: guard points that were not spent are pips.</summary>
    public bool Saved { get; init; }

    /// <summary>Which player this person is, or null.</summary>
    public int? PlayerOf(int person)
    {
        for (int i = 0; i < Seats.Count; i++) if (Seats[i].Person == person) return i;
        return null;
    }

    internal LaneMatch Begin(ContentPack pack, bool inline) => new(pack, Seats.Select(s => s.Deck).ToArray(), Seed, inline, Saved);
}

/// <summary>How fast a match goes: the slowest pick of everybody who plays (user, 2026-12-29: "Both must agree"). null = the computer plays there, or they are away: it has no say.</summary>
public sealed record LanePace(PlaySpeed Counts, IReadOnlyList<PlaySpeed?> Picks)
{
    public static LanePace Normal { get; } = new(PlaySpeed.Normal, []);
}

/// <summary>Somebody's line is gone. <paramref name="Seconds"/> above 0: the match waits so long. 0: it goes on, with the <paramref name="Computer"/> in their place or with them back.</summary>
public sealed record LaneAway(int Player, string Name, int Seconds, bool Computer)
{
    /// <summary>They left on purpose: the computer plays for them to the end.</summary>
    public bool Left { get; init; }
}

/// <summary>
/// The one clock of a match with friends, at the host (user, 2026-12-29: "this monster duels should also work in multiplayer"). It goes ten steps a second on a thread of its own, takes in what everybody plays, and
/// tells how far one may go and what was played where; the screens, the host's too, follow it (<see cref="LaneFollow"/>). So a menu or a slow picture never stops the match for the others.
/// </summary>
public sealed class LaneTable : IDisposable
{
    /// <summary>The seconds somebody is waited for, once in a match.</summary>
    public const int Patience = 15;
    internal const int PrintEvery = 50;
    /// <summary>So long nothing is heard of somebody, then they are waited for: a line that broke without a goodbye is given up only after 20 seconds, and a match is short. A ping comes every 5.</summary>
    internal const double QuietAfter = 8;

    private readonly object _gate;
    private LaneStart _start;
    private readonly Difficulty _difficulty;
    private readonly Action<int, IReadOnlyList<LanePut>> _tell;
    private readonly Action<LaneAway> _away;
    private readonly List<LanePut> _all = new(), _new = new();
    private readonly LaneComputer?[] _computers;
    private readonly bool[] _waitedFor, _isQuiet;
    private readonly HashSet<int> _gaveUp = [];
    private readonly PlaySpeed[] _picks;
    private readonly Dictionary<int, ulong> _prints = new();
    private (int Player, int Steps)? _waits;
    private Timer? _timer;
    private bool _isOver;

    /// <param name="gate">The lock of the lobby: everything here happens under it, so there is only one lock.</param>
    /// <param name="tell">How far everybody may go, and what is new. Called with the lock held.</param>
    /// <param name="away">Somebody is waited for, replaced or back. Called with the lock held.</param>
    public LaneTable(ContentPack pack, LaneStart start, Difficulty difficulty, object gate, Action<int, IReadOnlyList<LanePut>> tell, Action<LaneAway> away, bool inline = false)
    {
        (_start, _difficulty, _gate, _tell, _away) = (start, difficulty, gate, tell, away);
        Match = start.Begin(pack, inline);
        (_computers, _waitedFor, _isQuiet, _picks) = (new LaneComputer?[Players], new bool[Players], new bool[Players], new PlaySpeed[Players]);
        Match.Played += (player, hand, lane, who) => _new.Add(new LanePut(Match.Now, player, hand, lane, who));
        for (int player = 0; player < Players; player++) if (Seat(player).Person is null) _computers[player] = Computer(player, difficulty);
        Pace = Count();
    }

    internal LaneMatch Match { get; }
    private int Players => Match.Players;
    /// <summary>For how many seconds nothing was heard of this player; null = there is no line to them.</summary>
    internal Func<int, double?>? Quiet { get; init; }
    /// <summary>Who is waited for now, and how long still.</summary>
    internal LaneAway? Waiting { get { lock (_gate) return _waits is { } w ? new LaneAway(w.Player, Seat(w.Player).Name, (w.Steps + LaneRules.StepsPerSecond - 1) / LaneRules.StepsPerSecond, false) : null; } }
    public int Id => _start.Match;
    public LaneSeat Seat(int player) => _start.Seats[player];
    /// <summary>Which player this person is, or null.</summary>
    public int? PlayerOf(int person) => _start.PlayerOf(person);

    /// <summary>How fast it goes, and what everybody has picked.</summary>
    public LanePace Pace { get; private set; } = LanePace.Normal;
    /// <summary>The speed or a pick is another one. Called with the lock held.</summary>
    internal Action<LanePace>? Paced { get; init; }

    public void Pick(int player, PlaySpeed speed)
    {
        lock (_gate)
        {
            if (!Enum.IsDefined(speed) || _computers[player] is not null) return;
            _picks[player] = speed;
            Repace();
        }
    }

    private void Repace()
    {
        var now = Count();
        if (now.Counts == Pace.Counts && now.Picks.SequenceEqual(Pace.Picks)) return;
        Pace = now;
        Paced?.Invoke(now);
    }

    private LanePace Count()
    {
        var picks = Enumerable.Range(0, Players).Select(p => _computers[p] is null ? _picks[p] : (PlaySpeed?)null).ToArray();
        return new LanePace(picks.Min() ?? PlaySpeed.Normal, picks);
    }
    public bool IsOver { get { lock (_gate) return Match.Result is not null; } }

    private LaneComputer Computer(int player, Difficulty difficulty) => new(player, difficulty, unchecked(_start.Seed + Match.Now));

    /// <summary>Starts the clock.</summary>
    public void Run()
    {
        var clock = Stopwatch.StartNew();
        double done = 0, due = 0, last = 0;
        lock (_gate)
            _timer ??= new Timer(_ =>
            {
                lock (_gate)
                {
                    if (_isOver) return;
                    // Whoever is waited for has real seconds.
                    double now = clock.Elapsed.TotalSeconds;
                    int rate = _waits is null ? LaneRules.Rate(Pace.Counts) : 1;
                    due += (now - last) * LaneRules.StepsPerSecond * rate;
                    last = now;
                    // A computer that stood still for a while does not make up for it.
                    done = Math.Max(done, due - 5 * rate);
                    for (; done + 1 <= due; done++) Step();
                    if (Match.Result is not null) Stop();
                }
            }, null, 0, 40);
    }

    /// <summary>The match as it stands, for somebody who begins to follow it now. What was played since the last step comes with the next one that is told.</summary>
    public LaneStart Start()
    {
        lock (_gate) return _start with { Past = _all.ToArray(), UpTo = Match.Now };
    }

    /// <summary>One tenth of a second.</summary>
    internal void Step()
    {
        lock (_gate)
        {
            if (Match.Result is not null) return;
            Listen();
            if (_waits is { } waits)
            {
                if (waits.Steps > 1) { _waits = (waits.Player, waits.Steps - 1); return; }
                _waits = null;
                Replace(waits.Player);
            }
            if (!Match.Step()) return;                      // a duel is not worked out yet: everybody waits
            if (Match.Now % PrintEvery == 0) _prints[Match.Now] = Match.Print();
            Tell();
            foreach (var computer in _computers) computer?.Think(Match);
        }
    }

    /// <summary>Whether everybody who plays is still heard.</summary>
    private void Listen()
    {
        for (int player = 0; player < Players; player++)
        {
            if (Quiet?.Invoke(player) is not { } seconds) { _isQuiet[player] = false; continue; }
            bool quiet = seconds > QuietAfter;
            if (quiet == _isQuiet[player]) continue;
            _isQuiet[player] = quiet;
            if (quiet) Lost(player); else Back(player);
        }
    }

    private void Tell()
    {
        // What is played after this step belongs to the next one that is told.
        var news = _new.ToArray();
        _new.Clear();
        _all.AddRange(news);
        _tell(Match.Now, news);
    }

    /// <summary>A person plays the card with this id, which has to be at this place of the hand still. False: it can not be, and nothing happens.</summary>
    public bool Play(int player, string card, int hand, int lane, int who = 0)
    {
        lock (_gate)
            return _waits is null && _computers[player] is null && Match.Side(player).CardAt(hand) is { } at && at == card && Match.Play(player, hand, lane, who);
    }

    /// <summary>Somebody gives up. In a team whose other player is a person the computer plays on for them, so nobody loses because of a friend.</summary>
    public void GiveUp(int player)
    {
        lock (_gate)
        {
            if (Match.Result is not null) return;
            // A partner whose line is gone does not hold it up.
            if (Match.IsTeams && Seat(player ^ 2).Person is not null && _computers[player ^ 2] is null)
            {
                string name = Seat(player).Name;
                _gaveUp.Add(player);
                _start = _start with { Seats = _start.Seats.Select((s, i) => i == player ? new LaneSeat(null, "Computer", s.Deck) : s).ToArray() };
                if (_waits?.Player == player) _waits = null;
                _computers[player] = Computer(player, Difficulty.Medium);
                _away(new LaneAway(player, name, 0, true) { Left = true });
                Repace();
                return;
            }
            Match.GiveUp(player);
            _new.Add(new LanePut(Match.Now, player, -1, 0));
            Tell();
            Stop();
        }
    }

    /// <summary>Whether a follower's board is the one here. True when that step is not known here.</summary>
    public bool Agrees(int at, ulong value)
    {
        lock (_gate) return !_prints.TryGetValue(at, out ulong mine) || mine == value;
    }

    /// <summary>The line of this player is gone.</summary>
    public void Lost(int player)
    {
        lock (_gate)
        {
            if (Match.Result is not null || _computers[player] is not null || _waits?.Player == player) return;
            if (_waitedFor[player] || _waits is not null) { Replace(player); return; }
            _waitedFor[player] = true;
            _waits = (player, Patience * LaneRules.StepsPerSecond);
            _away(new LaneAway(player, Seat(player).Name, Patience, false));
        }
    }

    private void Replace(int player)
    {
        _computers[player] = Computer(player, Difficulty.Medium);
        // Their partner has given up before, and nobody else plays: four computers need no table.
        if (_gaveUp.Contains(player ^ 2) && !Enumerable.Range(0, Players).Any(p => Seat(p).Person is not null && _computers[p] is null)) { GiveUp(player); return; }
        _away(new LaneAway(player, Seat(player).Name, 0, true));
        Repace();
    }

    /// <summary>They are back.</summary>
    public void Back(int player)
    {
        lock (_gate)
        {
            if (Seat(player).Person is null) return;
            if (_waits?.Player == player) _waits = null;
            _computers[player] = null;
            _away(new LaneAway(player, Seat(player).Name, 0, false));
            Repace();
        }
    }

    private void Stop()
    {
        _isOver = true;
        _timer?.Dispose();
    }

    public void Dispose()
    {
        lock (_gate) Stop();
    }
}

/// <summary>A screen's own copy of a match that goes on at the host (<see cref="LaneTable"/>): the same steps with the same plays, never further than the clock there.</summary>
public sealed class LaneFollow
{
    private readonly object _gate = new();
    private readonly Queue<LanePut> _puts = new();
    private int _upTo;

    public LaneFollow(ContentPack pack, LaneStart start, bool inline = false)
    {
        Match = start.Begin(pack, inline);
        Hear(start.UpTo, start.Past);
    }

    public LaneMatch Match { get; }
    private volatile LanePace _pace = LanePace.Normal;
    /// <summary>How fast the host goes.</summary>
    public LanePace Pace { get => _pace; internal set => _pace = value; }
    /// <summary>The steps the host is ahead.</summary>
    public int Behind { get { lock (_gate) return Math.Max(0, _upTo - Match.Now); } }
    /// <summary>Now and then: the step, and a print of the board after it.</summary>
    public event Action<int, ulong>? Printed;

    /// <summary>From the host, on any thread.</summary>
    public void Hear(int upTo, IReadOnlyList<LanePut> puts)
    {
        lock (_gate)
        {
            foreach (var p in puts) _puts.Enqueue(p);
            _upTo = Math.Max(_upTo, upTo);
        }
    }

    /// <summary>One step, if the host was there already and every duel it needs is worked out.</summary>
    public bool Step()
    {
        lock (_gate)
        {
            while (_puts.TryPeek(out var put) && put.At <= Match.Now)
            {
                _puts.Dequeue();
                if (put.Hand < 0) Match.GiveUp(put.Player);
                else Match.Play(put.Player, put.Hand, put.Lane, put.Who);
            }
            if (Match.Now >= _upTo) return false;
        }
        if (!Match.Step()) return false;
        if (Match.Now % LaneTable.PrintEvery == 0) Printed?.Invoke(Match.Now, Match.Print());
        return true;
    }
}
