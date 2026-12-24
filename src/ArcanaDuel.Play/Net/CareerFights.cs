using System.Collections.Concurrent;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Careers;

namespace ArcanaDuel.Play.Net;

/// <summary>The fights of a career world with friends, at the host's computer. It passes every choice on, judges the picks of each round (<see cref="DuelJudge"/>) and waits for somebody whose line was lost. Everything
/// happens on one thread of its own, in order: the lines, the host's own duel and the screen only put work in, so no lock is ever held while another is wanted, and a host who stands still at the screen stops nobody.</summary>
internal sealed class CareerFights : IDisposable
{
    private sealed class Table
    {
        public required int Id { get; init; }
        public required CareerFight Fight { get; init; }
        public required Dictionary<int, Seat> Seats { get; init; }          // by person; 0 is the host
        public required DuelJudge Judge { get; init; }
        public SpeedTable Speeds = null!;
        public readonly Dictionary<int, string> Joined = new();            // the names of those who came later
        public readonly Dictionary<int, Peer> Lines = new();
        public readonly Dictionary<int, DateTime> Awaits = new();           // whose line was lost, and until when it is waited for them
        public readonly HashSet<int> Fled = new();
        public readonly Dictionary<Seat, int> SatOut = new();
        public readonly List<NetMessage> Past = new();
        public NetDuel? Here;
        public bool Over;
    }

    private readonly BlockingCollection<Action> _work = new();
    private readonly Dictionary<int, Table> _tables = new();
    private readonly Thread _thread;
    private readonly ContentPack _pack;
    private int _last;

    /// <summary>How long a fight waits for somebody whose line was lost, before the computer plays for them.</summary>
    internal TimeSpan Waits { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>On the thread of the fights: nobody is in this one any more and nobody is waited for.</summary>
    public event Action<int>? Empty;
    /// <summary>On the thread of the fights: what is said to the host's screen about the speed of a fight.</summary>
    public event Action<int, NetMessage>? SpeedSaid;
    /// <summary>On the thread of the fights: something went wrong that nobody expected.</summary>
    public event Action<Exception>? Failed;

    public CareerFights(ContentPack pack)
    {
        _pack = pack;
        _thread = new Thread(Work) { IsBackground = true, Name = "WizardsDuel career fights" };
        _thread.Start();
    }

    private void Post(Action work)
    {
        try { _work.Add(work); }
        catch (InvalidOperationException) { }       // closed
    }

    private void Work()
    {
        while (!_work.IsCompleted)
        {
            try
            {
                if (_work.TryTake(out var work, 200)) work();
                foreach (var t in _tables.Values.Where(t => t.Awaits.Count > 0).ToArray())
                    foreach (int id in t.Awaits.Where(a => a.Value <= DateTime.UtcNow).Select(a => a.Key).ToArray())
                    {
                        t.Awaits.Remove(id);
                        GoneFrom(t, id, fled: false);
                    }
            }
            catch (InvalidOperationException) when (_work.IsAddingCompleted) { return; }
            catch (Exception ex) { Failed?.Invoke(ex); }
        }
    }

    // ---- from the screen ----

    /// <summary>The number of the next fight.</summary>
    public int Next() => ++_last;

    /// <summary>Begins a fight. <paramref name="here"/>: hears the host's own duel, on the thread of the fights, when the host is in it.</summary>
    public void Begin(int id, CareerFight fight, IReadOnlyDictionary<int, Seat> seats, IReadOnlyDictionary<int, Peer> lines, Func<int, string> nameOf, Action<DuelSession> here)
    {
        Post(() =>
        {
            var t = new Table { Id = id, Fight = fight, Seats = seats.ToDictionary(s => s.Key, s => s.Value), Judge = new DuelJudge(seats.Values.ToDictionary(s => s, s => s.Team)) };
            t.Speeds = new SpeedTable(id, () => t.Lines.Keys.Concat(t.Here is null ? Array.Empty<int>() : new[] { 0 }).Except(t.Fled), who => t.Joined.GetValueOrDefault(who) ?? nameOf(who),
                (who, m) => { if (who == 0) SpeedSaid?.Invoke(id, m); else t.Lines[who].Send(m); }, (after, work) => Task.Delay(after).ContinueWith(_ => Post(work), TaskScheduler.Default));
            _tables[id] = t;
            foreach (var (who, line) in lines) t.Lines[who] = line;
            if (seats.TryGetValue(0, out var mine)) t.Here = OwnDuel(t, mine, null);
            foreach (var (who, line) in t.Lines) line.Send(new NetMessage.CareerStart(id, fight, t.Seats[who]));
            if (t.Here is { } own) here(own.Session);
        });
    }

    private NetDuel OwnDuel(Table t, Seat mine, IReadOnlyList<NetMessage>? past) =>
        new(_pack, t.Id, t.Fight.Duel.Plan, mine, m => Post(() => Own(t, mine, m)), inStep: true, past: past, isReturn: past is not null, open: true, sitsOut: (round, sitting) => Post(() =>
        {
            foreach (var seat in sitting) t.SatOut[seat] = round;
            foreach (int away in t.Awaits.Keys.Where(a => sitting.Contains(t.Seats[a])).ToArray()) SitOut(t, t.Seats[away], round);
        }));

    /// <summary>Somebody walks into a running fight: everybody in it hears from which round on they are there, and they get the fight so far. <paramref name="line"/>: null for the host itself, who hears
    /// its duel through <paramref name="here"/>. <paramref name="gone"/>: the fight is over.</summary>
    public void Join(int fight, int who, SeatPlan wizard, SeatPlan? enemy, int turnSeconds, Seat place, Peer? line, Action<DuelSession> here, Action gone) => Post(() =>
    {
        if (!_tables.TryGetValue(fight, out var t) || t.Over) { gone(); return; }
        t.Seats[who] = place;
        t.Joined[who] = wizard.Person ?? "Somebody";
        ToAll(t, new NetMessage.CareerJoin(t.Id, new DuelJoin(t.Judge.Joined(place), place, wizard, enemy, turnSeconds)));
        var past = t.Past.Concat(t.Awaits.Select(a => new NetMessage.Away(t.Id, t.Seats[a.Key], Left(a.Value)))).ToArray();
        if (line is null)
        {
            t.Here = OwnDuel(t, place, past);
            here(t.Here.Session);
            return;
        }
        line.Send(new NetMessage.CareerStart(t.Id, t.Fight, place, past));
        t.Lines[who] = line;
    });

    /// <summary>Somebody's screen has ended the fight: nothing more goes to them.</summary>
    public void Done(int fight, int who) => Post(() =>
    {
        if (!_tables.TryGetValue(fight, out var t)) return;
        if (who == 0) t.Here = null; else t.Lines.Remove(who);
        t.Speeds.Look();
        Look(t);
    });

    /// <summary>The fight has an end that counts: nobody is waited for any more.</summary>
    public void Over(int fight) => Post(() =>
    {
        if (!_tables.TryGetValue(fight, out var t)) return;
        t.Over = true;
        t.Awaits.Clear();
        Look(t);
    });

    /// <summary>Somebody is back whose line was lost: their computer goes through the fight so far, and then they choose again.</summary>
    public void Back(int fight, int who, Peer line, Action gone) => Post(() =>
    {
        if (!_tables.TryGetValue(fight, out var t) || t.Over || t.Fled.Contains(who) || !t.Seats.TryGetValue(who, out var place)) { gone(); return; }
        t.Awaits.Remove(who);
        if (t.Judge.Returned(place) is { } round) ToAll(t, new NetMessage.BackIn(t.Id, place, round));
        else
        {
            if (t.Judge.Forget(place)) ToAll(t, new NetMessage.Retract(t.Id, place, 0));       // the others see their pick no more
            ToAll(t, new NetMessage.Away(t.Id, place, 0));
        }
        var past = t.Past.Concat(t.Awaits.Select(a => new NetMessage.Away(t.Id, t.Seats[a.Key], Left(a.Value)))).ToArray();
        line.Send(new NetMessage.CareerStart(t.Id, t.Fight, place, past));
        t.Lines[who] = line;
    });

    /// <summary>Somebody left the world for good.</summary>
    public void Left(int fight, int who) => Post(() =>
    {
        if (!_tables.TryGetValue(fight, out var t)) return;
        t.Lines.Remove(who);
        t.Awaits.Remove(who);
        t.Fled.Add(who);
        t.Speeds.Look();
        GoneFrom(t, who, fled: true);
    });

    /// <summary>Somebody's line was lost: the fight waits for them.</summary>
    public void Lost(int fight, int who) => Post(() =>
    {
        if (!_tables.TryGetValue(fight, out var t) || !t.Lines.Remove(who)) return;
        if (t.Over || t.Fled.Contains(who)) { Look(t); return; }
        t.Speeds.Look();
        t.Awaits[who] = DateTime.UtcNow + Waits;
        ToAll(t, new NetMessage.Away(t.Id, t.Seats[who], Left(t.Awaits[who])));
        if (t.SatOut.TryGetValue(t.Seats[who], out int round)) SitOut(t, t.Seats[who], round);
    });

    /// <summary>What the host's own player says about the speed of a fight.</summary>
    public void Say(int fight, NetMessage message) => Post(() => _tables.GetValueOrDefault(fight)?.Speeds.Take(0, message));

    // ---- from a line ----

    public void Take(int fight, int who, Peer from, NetMessage message) => Post(() =>
    {
        if (!_tables.TryGetValue(fight, out var t) || t.Lines.GetValueOrDefault(who) != from) return;
        var place = t.Seats[who];
        if (t.Speeds.Take(who, message)) return;
        switch (message)
        {
            case NetMessage.Tentative m: Judged(t, place, from, m with { Place = place }); break;
            case NetMessage.Retract m: Judged(t, place, from, m with { Place = place }); break;
            case NetMessage.Choice m: ToAll(t, m with { Place = place }, from); break;
            case NetMessage.Print m: ToAll(t, m with { Place = place }, from); break;
            case NetMessage.Disagree: ToAll(t, message, from); break;
            case NetMessage.Gone m:
                t.Fled.Add(who);
                t.Speeds.Look();
                ToAll(t, m with { Place = place, Fled = true }, from);
                JudgeLeft(t, place);
                break;
        }
    });

    /// <summary>Which fight a message of a duel belongs to, or null when it is none. Not what the host says about the speed: that is for the screen.</summary>
    public static int? FightOf(NetMessage message) => message switch
    {
        NetMessage.Choice m => m.Duel, NetMessage.Gone m => m.Duel, NetMessage.Print m => m.Duel, NetMessage.Disagree m => m.Duel, NetMessage.Tentative m => m.Duel, NetMessage.Retract m => m.Duel,
        NetMessage.Locked m => m.Duel, NetMessage.Away m => m.Duel, NetMessage.BackIn m => m.Duel, NetMessage.TakeBackRefused m => m.Duel, NetMessage.TakeBackTaken m => m.Duel,
        NetMessage.CareerJoin m => m.Duel, NetMessage.SpeedShown m => m.Duel, NetMessage.SpeedPick m => m.Duel, NetMessage.SpeedWish m => m.Duel, NetMessage.SpeedVote m => m.Duel, _ => null,
    };

    // ---- inside ----

    private static int Left(DateTime until) => Math.Max(1, (int)Math.Ceiling((until - DateTime.UtcNow).TotalSeconds));

    private void Own(Table t, Seat mine, NetMessage message)
    {
        if (message is NetMessage.Tentative or NetMessage.Retract) { Judged(t, mine, null, message); return; }
        foreach (var line in t.Lines.Values) line.Send(message);
        Keep(t, message);
        if (message is not NetMessage.Gone) return;
        t.Fled.Add(0);
        t.Speeds.Look();
        JudgeLeft(t, mine);
    }

    private static void Keep(Table t, NetMessage message)
    {
        if (message is NetMessage.Choice or NetMessage.Gone or NetMessage.BackIn or NetMessage.Locked or NetMessage.CareerJoin) t.Past.Add(message);
    }

    private static void ToAll(Table t, NetMessage message, Peer? except = null)
    {
        foreach (var line in t.Lines.Values) if (line != except) line.Send(message);
        t.Here?.Take(message);
        Keep(t, message);
    }

    private void GoneFrom(Table t, int who, bool fled)
    {
        ToAll(t, new NetMessage.Gone(t.Id, t.Seats[who], fled));
        JudgeLeft(t, t.Seats[who]);
        Look(t);
    }

    private void Judged(Table t, Seat place, Peer? from, NetMessage message)
    {
        foreach (var line in t.Lines.Values) if (line != from) line.Send(message);
        if (t.Here is { } here && place != here.Own) here.Take(message);

        var verdict = message is NetMessage.Tentative pick ? t.Judge.Tentative(place, pick.Round, pick.What) : t.Judge.Retract(place, ((NetMessage.Retract)message).Round);
        NetMessage? answer = verdict.Refused is { } refused ? new NetMessage.TakeBackRefused(t.Id, refused) : message is NetMessage.Retract ? new NetMessage.TakeBackTaken(t.Id, place) : null;
        if (answer is not null)
        {
            if (from is not null) from.Send(answer); else t.Here?.Take(answer);
        }
        Locks(t, verdict);
    }

    private void Locks(Table t, DuelJudge.Verdict verdict)
    {
        if (verdict.Lock is { } team) ToAll(t, new NetMessage.Locked(t.Id, team, verdict.Round, verdict.Picks));
    }

    private void SitOut(Table t, Seat place, int round) => Locks(t, t.Judge.Tentative(place, round, null));

    private void JudgeLeft(Table t, Seat place) => Locks(t, t.Judge.Left(place));

    private void Look(Table t)
    {
        if (t.Lines.Count > 0 || t.Awaits.Count > 0 || t.Here is not null) return;
        _tables.Remove(t.Id);
        Empty?.Invoke(t.Id);
    }

    public void Dispose() => _work.CompleteAdding();
}
