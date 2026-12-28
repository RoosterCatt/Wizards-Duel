using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Sockets;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>The own wizard in a friend's world. The world is what the host sends; the wizard, its spells, gear, gold and what counts at home stay here and are written into the own slot after every step. When the line is
/// lost the game comes back by itself, also into a running fight.</summary>
public sealed class GuestCareer : SlotCareer
{
    private readonly ConcurrentQueue<Action> _came = new();
    private readonly string _host, _address;
    private readonly int _port;
    private readonly CareerDress _dress;
    private readonly string? _pools;
    private readonly FriendSteps _steps = new();
    private readonly ContentPack _worldPack;
    private readonly CancellationTokenSource _end = new();
    private Peer? _line;                        // null while it is lost
    private volatile NetDuel? _duel;            // the fight with others that is on
    private readonly string _secret;
    private readonly int _id;
    private Career _world;
    private string _at;
    private readonly Dictionary<string, double> _seen = new();
    private IReadOnlyList<CareerFriend> _people = Array.Empty<CareerFriend>();
    private IReadOnlyList<RunningFight> _fights = Array.Empty<RunningFight>();
    private bool _shared;                       // others are or were in the fight that is on
    private NetMessage.CareerWalks? _told;
    private NetMessage.CareerDone? _owes;       // a fight that ended while the line was lost
    private long _toldAt, _askedAt;
    private MarketCard? _buys;                  // the host has been asked for it
    private int _fightId;
    private bool _closed;
    private string? _closing;                   // the world is gone; a fight the wizard is alone in is still fought to its end

    /// <summary>The waits between the tries to come back.</summary>
    internal IReadOnlyList<TimeSpan> Waits { get; set; } = Tries;
    /// <summary>[ours] As in a run with others at first, then every 15 seconds: two to four minutes in all, because Hamachi can be away for longer than a minute. <see cref="HostCareer.KeepsPlace"/> has to be longer.</summary>
    internal static readonly IReadOnlyList<TimeSpan> Tries = KeptPlace.Waits.Concat(Enumerable.Repeat(TimeSpan.FromSeconds(15), 7)).ToArray();

    private GuestCareer(Opened slot, ContentPack pack, ContentPack worldPack, string? pools, Entry entry, string host, int port, CareerDress dress) : base(slot, pack)
    {
        (_worldPack, _pools, _address, _port, _dress) = (worldPack, pools, host, port, dress);
        (_id, _secret, _host, _world, _at) = (entry.Welcome.You, entry.Welcome.Secret, entry.Welcome.Host, entry.Welcome.World, entry.Welcome.At);
        Mine = CareerRules.ToSquare(Mine);
        Walker = new Walker { Totems = Numbers.Totems };       // the host's numbers
        PutIn(CareerMap.Square);
        Use(entry);
        Change(Mine);
    }

    // ---- joining ----

    /// <summary>A line on which the host has said yes, before anybody listens to it: what comes meanwhile waits.</summary>
    private sealed class Entry
    {
        private readonly object _gate = new();
        private readonly Queue<NetMessage?> _early = new();
        private Action<NetMessage?>? _to;
        private readonly Dictionary<int, string> _chunks = new();
        public readonly TaskCompletionSource<string?> Answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public NetMessage.CareerWelcome Welcome = null!;
        public required Peer Line { get; set; }

        public byte[]? Pools(int chunks) => RoguePoolChunks.Reassemble(_chunks, chunks);

        /// <summary>On the line's thread; null: the line is gone.</summary>
        public void Heard(NetMessage? message)
        {
            if (!Answer.Task.IsCompleted)
                switch (message)
                {
                    case NetMessage.RoguePool part when _chunks.Count < 4000: _chunks[part.Chunk] = part.Data; return;
                    case NetMessage.CareerWelcome w: Welcome = w; Answer.TrySetResult(null); return;
                    case NetMessage.Refused no: Answer.TrySetResult(no.Why); return;
                    case null: Answer.TrySetResult("The line was cut before the host answered."); return;
                    default: return;
                }
            lock (_gate)
            {
                if (_to is null) { _early.Enqueue(message); return; }
            }
            _to(message);
        }

        public void Listen(Action<NetMessage?> to)
        {
            lock (_gate)
            {
                while (_early.TryDequeue(out var m)) to(m);
                _to = to;
            }
        }
    }

    private static async Task<(Entry? Entry, string? WhyNot)> Enter(string host, int port, string player, CareerVisitor visitor, CareerDress dress, string? secret, TimeSpan patience, CancellationToken cancel)
    {
        var client = new TcpClient(AddressFamily.InterNetwork);
        try
        {
            using var clock = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            clock.CancelAfter(patience);
            await client.ConnectAsync(host, port, clock.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or InvalidOperationException)
        {
            client.Dispose();
            cancel.ThrowIfCancellationRequested();
            return (null, ex is SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData } ? $"There is no computer called {host}."
                : $"Nobody answers at {host}. Is your friend's world open, are you both in the same Hamachi network, and did they let WizardsDuel through the Windows firewall?");
        }
        Entry? entry = null;
        var line = new Peer(client, (_, m) => entry!.Heard(m), _ => entry!.Heard(null)) { Name = host };
        entry = new Entry { Line = line };
        line.Open();
        line.Send(new NetMessage.Hello(GameStamp.Value, player, visitor.Wizard.School, dress.Badge) { Place = secret, Career = visitor });
        string? why;
        try { why = await entry.Answer.Task.WaitAsync(patience, cancel).ConfigureAwait(false); }
        catch (TimeoutException) { why = "The other computer answers, but not as a WizardsDuel host."; }
        catch (OperationCanceledException) { line.Dispose(); throw; }
        if (why is null) return (entry, null);
        line.Dispose();
        return (null, why);
    }

    /// <summary>Goes to a friend's world with the wizard of a slot. Gives the game, or the reason in plain words. Throws only when <paramref name="cancel"/> says so.</summary>
    public static async Task<(GuestCareer? Game, string? WhyNot)> Join(CareerStore store, string player, int slot, ContentPack pack, byte[]? poolBytes, string address, CareerDress? dress = null,
        CancellationToken cancel = default, TimeSpan? patience = null)
    {
        if (PlayerName.Clean(player, out string? why) is not { } name) return (null, why);
        if (GuestLobby.ParseAddress(address, out why) is not { } at) return (null, why);
        (var opened, why) = Take(store, player, slot);
        if (opened is null) return (null, why);
        bool keeps = false;
        try
        {
            var made = poolBytes is null ? null : RunPools.FromBytes(poolBytes);
            var worldPack = made?.RunPack ?? pack;
            (var entry, why) = await Enter(at.Host, at.Port, name, new CareerVisitor(CareerRules.ToSquare(opened.Career).Wizard, dress?.Look, made?.Hash), dress ?? new CareerDress(), null, patience ?? TimeSpan.FromSeconds(10), cancel)
                .ConfigureAwait(false);
            if (entry is null) return (null, why);
            var w = entry.Welcome;
            if (w.World is null || CareerStore.Broken(w.World) is not null || !CareerMap.Knows(w.At)) why = "The host's world could not be read.";
            else if (w.Chunks > 0)
            {
                if (entry.Pools(w.Chunks) is { } bytes && RunPools.FromBytes(bytes) is { } theirs && theirs.Hash == w.Hash) worldPack = theirs.RunPack;
                else why = "The cards of the host's game could not be read.";
            }
            if (why is not null) { entry.Line.Dispose(); return (null, why); }
            keeps = true;
            return (new GuestCareer(opened, pack, worldPack, made?.Hash, entry, at.Host, at.Port, dress ?? new CareerDress()), null);
        }
        finally { if (!keeps) opened.Held.Dispose(); }
    }

    /// <summary>What to ask before the wizard steps into a world that is further along than its own, or null.</summary>
    public string? Further => CareerMap.All.LastOrDefault(p => p.Kind != PlaceKind.Square && CareerMap.IsOpen(_world, p.Id) && !CareerMap.IsOpen(Mine, p.Id)) is { } place ? CareerRules.JoinWarning(Mine, _world, place.Id) : null;

    public string Host => _host;
    public override ContentPack WorldPack => _worldPack;
    public override Career World
    {
        get
        {
            var state = _world.StateOf(_at);
            return (_world with { At = _at, X = 0, Z = 0 }).With(_at, state with { Seen = Math.Max(state.Seen, _seen.GetValueOrDefault(_at)) });
        }
    }
    public override bool OwnsWorld => false;
    public override IReadOnlyList<CareerFriend> Friends => _steps.Show(_people);
    public override IReadOnlyList<RunningFight> Running => _fights;
    /// <summary>The line is lost, and the game tries to come back.</summary>
    public bool IsAway => _line is null && _closing is null && !_closed;

    /// <summary>The world is closed for this wizard, with the reason: the host left, or the line did not come back. The career is written down.</summary>
    public event Action<string>? Left;
    /// <summary>The line was lost in a fight with others: the duel here can not go on. It is taken up again when the game is back.</summary>
    public event Action? FightBroken;
    /// <summary>A fight the wizard was in was ended by the others while its line was lost.</summary>
    public event Action<CareerResult, CareerFight>? Settled;

    // ---- the line ----

    private void Use(Entry entry)
    {
        _line = entry.Line;
        entry.Listen(m => Heard(entry.Line, m));
    }

    /// <summary>On the line's thread. A fight begins and its choices go on here at once; everything else waits for <see cref="Pump"/>.</summary>
    private void Heard(Peer line, NetMessage? message)
    {
        if (message is NetMessage.CareerStart { Fight.Duel.Plan: not null } start) { Begins(line, start); return; }
        if (message is not null && CareerFights.FightOf(message) is { } id)
        {
            if (_duel is { } duel && duel.Id == id) duel.Take(message);
            return;
        }
        _came.Enqueue(() => { if (line == _line) Take(message); });
    }

    private void Begins(Peer line, NetMessage.CareerStart start)
    {
        if (_owes?.Duel == start.Duel) return;           // over here already; the host hears how it ended in a moment
        try
        {
            var duel = new NetDuel(_worldPack, start.Duel, start.Fight.Duel.Plan, start.You, line.Send, inStep: true, past: start.Past, isReturn: start.Past is not null, open: true);
            _duel = duel;
            _came.Enqueue(() =>
            {
                if (_closed || line != _line) { duel.Session.Dispose(); return; }
                if (InFight) FightBroken?.Invoke();         // somebody had joined it when the line was lost: it goes on with them
                (Fighting, _fightId, _askedAt, _shared) = (start.Fight, start.Duel, 0, false);
                WantFight(start.Fight, duel.Session);
            });
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException)
        {
            line.Send(new NetMessage.Gone(start.Duel, start.You, Fled: true));
            line.Send(new NetMessage.CareerDone(start.Duel, Won: false, Counts: false));
            _came.Enqueue(() => { _at = CareerMap.Square; Trouble = $"A fight could not start here: {ex.Message}"; });
        }
    }

    public override void Pump()
    {
        while (!_closed && _came.TryDequeue(out var work)) work();
        if (_closing is { } why && (!InFight || HasOthers)) Close(why);
        if (_closed || _line is not { } line || Stopwatch.GetElapsedTime(_toldAt) < CareerNet.WalkEvery) return;
        var now = new NetMessage.CareerWalks(Math.Round(Walker.X), Math.Round(Walker.Z), Walker.LooksLeft, Walker.Walks, Busy || InFight);
        if (now == _told) return;
        (_told, _toldAt) = (now, Stopwatch.GetTimestamp());
        line.Send(now);
    }

    private void Take(NetMessage? message)
    {
        switch (message)
        {
            case null: LineLost(); break;
            case NetMessage.Bye:
                if (_line is { } line) ThreadPool.QueueUserWorkItem(_ => line.Dispose());
                (_line, _closing) = (null, $"{_host} closed their world. Your wizard is saved.");
                break;
            case NetMessage.CareerWorldIs { World: { } world } when CareerStore.Broken(world) is null: _world = world; break;
            case NetMessage.CareerPeople { People: { } people, Fights: { } fights }:
                _fights = fights.Where(f => f is { Who: not null } && CareerMap.Knows(f.Place)).ToArray();
                _people = people.Where(p => p is not null && p.Id != _id && CareerMap.Knows(p.At)).Take(HostCareer.MaxPeople).ToArray(); 
                break;
            case NetMessage.CareerNo no:
                _askedAt = 0;
                Trouble = no.Why;
                if (no.At != _at && CareerMap.Knows(no.At)) Put(no.At);
                break;
            case NetMessage.CareerBought got when _buys is { } card && card.Id == got.Card:
                _buys = null;
                if (!got.There) { Trouble = CareerWords.CardGone; break; }
                _world = CareerMarket.Take(_world, card.Id);
                Change(CareerMarket.Pay(Mine, card.Spell, CareerMarket.BuyPrice(Mine, Pack, Pack.AnySpell(card.Spell)!)));
                break;
            case NetMessage.SpeedAsked m when InFight && m.Duel == _fightId: HeardSpeed(m); break;
            case NetMessage.SpeedSettled m when InFight && m.Duel == _fightId: HeardSpeed(m); break;
            case NetMessage.SpeedsDiffer m when InFight && m.Duel == _fightId: HeardSpeed(m); break;
            case NetMessage.CareerSettled done when Fighting is { } fight && done.Duel == _fightId:
                var result = Finish(fight, done.Won, null, null);
                Settled?.Invoke(result, fight);
                break;
        }
    }

    private bool HasOthers => Fighting is { Kind: not CareerFightKind.Bet } && (_shared |= _duel is { Session.OthersHere: true });

    private protected override void AboutSpeed(Func<int, NetMessage> says)
    {
        if (HasOthers) _line?.Send(says(_fightId));
    }


    private void LineLost()
    {
        _line = null;
        (_told, _askedAt, _buys) = (null, 0, null);
        (_people, _fights) = (Array.Empty<CareerFriend>(), Array.Empty<RunningFight>());
        Trouble = $"The line to {_host} was lost. Trying to come back.";
        if (HasOthers) { _duel = null; FightBroken?.Invoke(); }
        else _duel?.LineLost();             // alone in it: it goes on here
        _ = ComeBack();
    }

    private async Task ComeBack()
    {
        string? why = null;
        try
        {
            foreach (var wait in Waits)
            {
                await Task.Delay(wait, _end.Token).ConfigureAwait(false);
                var visitor = new CareerVisitor(Mine.Wizard, _dress.Look, _pools);
                (var entry, why) = await Enter(_address, _port, Player, visitor, _dress, _secret, KeptPlace.Patience, _end.Token).ConfigureAwait(false);
                if (entry is null) continue;
                _came.Enqueue(() => IsBack(entry));
                return;
            }
        }
        catch (OperationCanceledException) { return; }
        _came.Enqueue(() => _closing = $"The line to {_host} did not come back. Your wizard is saved. ({why})");
    }

    private void IsBack(Entry entry)
    {
        if (_closed || _closing is not null || entry.Welcome is not { Back: true, World: not null } w || CareerStore.Broken(w.World) is not null)
        {
            ThreadPool.QueueUserWorkItem(_ => entry.Line.Dispose());
            _closing = $"{_host}'s world has gone on without you. Your wizard is saved. You can join again.";
            return;
        }
        _world = w.World;
        if (!InFight && CareerMap.Knows(w.At) && w.At != _at) Put(w.At);
        Trouble = $"You are back in {_host}'s world.";
        Use(entry);
        _line!.Send(new NetMessage.CareerMine(Mine.Wizard));
        if (_owes is { } owed) _line.Send(owed);
    }

    private void Close(string why)
    {
        if (_closed) return;
        Dispose();
        Left?.Invoke(why);
    }

    // ---- what the wizard does ----

    private void Put(string place, bool through = false)
    {
        _at = place;
        PutIn(place, through);
    }

    public override void Keep()
    {
        Mine = Mine with { At = CareerMap.Square, X = 0, Z = 0 };         // alone it goes on in its own square
        Save();
    }

    public override void Change(Career mine)
    {
        base.Change(mine);
        _line?.Send(new NetMessage.CareerMine(Mine.Wizard));
    }

    protected override void SeenTo(double x) => _seen[_at] = x;

    public override WalkSpot? Step(double seconds, int right, int down)
    {
        var met = base.Step(seconds, right, down);
        _seen[_at] = Walker.Seen(World).StateOf(_at).Seen;
        return met;
    }

    private string NoLine => $"The line to {_host} is lost. Wait until it is back.";

    public override string? Travel(string place)
    {
        if (_line is null) return NoLine;
        if (CareerRules.WhyNotEnter(_world, place) is { } why) return why;
        if (place == CareerMap.Square) Change(CareerRules.ToSquare(Mine));
        else if (place != _at) Change(Mine with { Trips = Mine.Trips + 1, Rerolls = 0 });
        Put(place, through: true);
        _line?.Send(new NetMessage.CareerGo(place));
        return null;
    }

    public override string? Buy(MarketCard card)
    {
        if (_line is not { } line) return NoLine;
        if (_buys is not null) return "One at a time.";
        if (CareerMarket.WhyNotPay(Mine, CareerMarket.BuyPrice(Mine, Pack, Pack.AnySpell(card.Spell)!)) is { } why) return why;
        _buys = card;
        line.Send(new NetMessage.CareerBuys(card.Id));
        return null;
    }

    public override string? Sell(string spell)
    {
        if (_line is not { } line) return NoLine;
        if (CareerMarket.WhyNotSell(Mine, spell, Pack) is { } why) return why;
        Change(CareerMarket.Sell(Mine, spell, Pack));
        line.Send(new NetMessage.CareerSells(spell));
        return null;
    }

    public override string? Fight(WalkSpot spot)
    {
        if (InFight) return "";
        if (_line is not { } line) return NoLine;
        if (CareerWalk.FightOf(World, spot) is not var (kind, number)) return "Nobody is there.";
        if (CareerRules.WhyNotFight(_world, Mine.Level, _at, kind, number, NameAt) is { } why) return why;
        if (Runs.DeckIsEmpty(Mine.Wizard, Pack)) return Runs.EmptyDeckWhy;
        if (_askedAt != 0 && Stopwatch.GetElapsedTime(_askedAt) < TimeSpan.FromSeconds(3)) return null;      // the host has not answered yet
        _askedAt = Stopwatch.GetTimestamp();
        line.Send(new NetMessage.CareerWalks(Math.Round(Walker.X), Math.Round(Walker.Z), Walker.LooksLeft, false, Busy));
        line.Send(new NetMessage.CareerTouch(kind, number));
        return null;
    }

    public override string? Join(RunningFight fight)
    {
        if (InFight) return "";
        if (_line is not { } line) return NoLine;
        if (Runs.DeckIsEmpty(Mine.Wizard, Pack)) return Runs.EmptyDeckWhy;
        if (_askedAt != 0 && Stopwatch.GetElapsedTime(_askedAt) < TimeSpan.FromSeconds(3)) return null;
        _askedAt = Stopwatch.GetTimestamp();
        line.Send(new NetMessage.CareerWantsIn(fight.Id));
        return null;
    }

    public override CareerResult Ended(bool won, int? healthLeft, int? manaLeft, bool counts = true)
    {
        var fight = Fighting ?? throw new InvalidOperationException("There is no fight.");
        if (fight.Kind != CareerFightKind.Bet)
        {
            var done = new NetMessage.CareerDone(_fightId, won, counts);
            _owes = done;               // told again after a lost line: it may have died with this message in it
            _line?.Send(done);
        }
        return Finish(fight, won, healthLeft, manaLeft);
    }

    private CareerResult Finish(CareerFight fight, bool won, int? health, int? mana)
    {
        (Fighting, _duel) = (null, null);
        bool bet = fight.Kind == CareerFightKind.Bet;
        if (won && !bet) _world = CareerRules.Beat(_world, fight);        // the host says the same in a moment
        var result = CareerRules.After(Mine, fight, won, health, mana, Pack, Numbers);
        if (bet || !won) { Put(CareerMap.Square); PutHome(fight); }
        Change(result.Career);
        return result with { Career = Mine };
    }

    public override void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _end.Cancel();
        base.Dispose();
        if (_line is not { } line) return;
        line.Send(new NetMessage.Bye());
        line.Dispose();
    }
}
