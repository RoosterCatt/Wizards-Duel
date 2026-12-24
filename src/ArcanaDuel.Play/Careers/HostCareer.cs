using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>A career whose world is open to up to three friends. This computer keeps the world: who is beaten, who may go where, and who meets whom; touches are taken one after the other in the order they came. Friends keep
/// their own wizards at their own computers and send them along. All of it happens in <see cref="Pump"/>; only the choices of a running fight are passed on without it (<see cref="CareerFights"/>).</summary>
public sealed class HostCareer : SoloCareer
{
    public const int MaxPeople = RunCoop.MaxPlayers;
    private const int MaxLines = 12;

    private sealed class Friend
    {
        public required int Id { get; init; }
        public required string Name { get; init; }
        public required string Secret { get; init; }
        public required Run Wizard { get; set; }
        public string? Badge, Look;
        public Peer? Line;
        public DateTime LostSince;
        public string At = CareerMap.Square;
        public NetMessage.CareerWalks Walk = new(520, CareerWalk.Road, false, false, false);
        public OnFight? In;
    }

    /// <summary>A fight that is on in this world.</summary>
    private sealed class OnFight
    {
        public required CareerFight Fight { get; init; }
        public required int Visit { get; init; }
        public required HashSet<int> In { get; init; }          // who has not come back
        public required List<CoopPlayer> Party { get; init; }   // everybody who is or was in it, by their place
        public required (double X, double Z) Where { get; init; }
        public required int Enemies { get; set; }
        public int Id;                                          // 0: only the host is in it
        public bool? Won;
        public bool Closed;                                     // whoever was alone in it lost the line and fights on without it
    }

    private readonly ConcurrentQueue<Action> _came = new();
    private readonly CareerFights _fights;
    private readonly TcpListener _door;
    private readonly byte[]? _poolBytes;
    private readonly string? _pools;
    private readonly CareerDress _dress;
    private readonly List<Friend> _friends = new();
    private readonly List<OnFight> _on = new();
    private readonly HashSet<Peer> _silent = new();             // lines that have not said who they are; guarded by itself
    private readonly FriendSteps _steps = new();
    private IReadOnlyList<CareerFriend> _told = Array.Empty<CareerFriend>();
    private long _toldAt;
    private int _lastId;
    private volatile bool _closed;

    /// <summary>How long the place of somebody whose line was lost is kept.</summary>
    internal TimeSpan KeepsPlace { get; set; } = TimeSpan.FromSeconds(75);
    /// <summary>How long a fight waits for them.</summary>
    internal TimeSpan FightWaits { get => _fights.Waits; set => _fights.Waits = value; }

    private HostCareer(Opened slot, ContentPack pack, byte[]? poolBytes, string? pools, TcpListener door, CareerDress dress) : base(slot, pack)
    {
        (_poolBytes, _pools, _door, _dress) = (poolBytes, pools, door, dress);
        Port = ((IPEndPoint)door.LocalEndpoint).Port;
        _fights = new CareerFights(pack);
        _fights.Empty += id => _came.Enqueue(() => IsEmpty(id));
        _fights.SpeedSaid += (id, message) => _came.Enqueue(() => { if (OnNow?.Id == id) HeardSpeed(message); });
        _fights.Failed += ex => _came.Enqueue(() => Trouble = $"A fight with friends broke off: {ex.Message}");
        new Thread(Accept) { IsBackground = true, Name = "WizardsDuel career door" }.Start();
    }

    /// <summary>Opens the world of a slot for friends, or says why not.</summary>
    /// <param name="poolBytes">The pool file of this game: friends with another one get it, so everybody meets the same creatures.</param>
    /// <param name="port">0 = any free one, only for this computer (tests).</param>
    public static (HostCareer? Game, string? WhyNot) Open(CareerStore store, string player, int slot, ContentPack pack, byte[]? poolBytes, int port = Lobby.DefaultPort, CareerDress? dress = null, bool onlyHere = false)
    {
        if (PlayerName.Clean(player, out string? why) is null) return (null, why);
        string? pools = null;
        if (poolBytes is not null && RunPools.FromBytes(poolBytes) is { } made) (pack, pools) = made;
        var door = new TcpListener(onlyHere || port == 0 ? IPAddress.Loopback : IPAddress.Any, port) { ExclusiveAddressUse = true };
        try { door.Start(); }
        catch (SocketException ex)
        {
            return (null, ex.SocketErrorCode == SocketError.AddressAlreadyInUse
                ? $"Port {port} is in use. Is the game already hosting in another window?" : $"This computer does not allow hosting: {ex.Message}");
        }
        (var opened, why) = Take(store, player, slot);
        if (opened is not null) return (new HostCareer(opened, pack, pools is null ? null : poolBytes, pools, door, dress ?? new CareerDress()), null);
        door.Stop();
        return (null, why);
    }

    public int Port { get; }
    /// <summary>Which level an island gets when it is first visited: the average of everybody in the world, or the host's.</summary>
    public PartyLevel Choice { get; set; } = PartyLevel.Average;

    public override IReadOnlyList<CareerFriend> Friends => _steps.Show(_friends.Select(Shown).ToArray());

    private CareerFriend Shown(Friend f) => new(f.Id, f.Name, f.Wizard.School, f.Wizard.Level, f.At, f.Walk.X, f.Walk.Z, f.Walk.LooksLeft, f.Walk.Walks, f.In is not null, CareerNet.Wearing(f.Wizard))
        { IsAway = f.Line is null };

    private CareerFriend Me() => new(0, Player, Mine.School, Mine.Level, Mine.At, Math.Round(Walker.X), Math.Round(Walker.Z), Walker.LooksLeft, Walker.Walks, InFight, CareerNet.Wearing(Mine.Wizard));

    // ---- the lines ----

    private void Accept()
    {
        while (!_closed)
        {
            TcpClient client;
            try { client = _door.AcceptTcpClient(); }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                if (_closed || ex is not SocketException) return;
                Thread.Sleep(50);
                continue;
            }
            try
            {
                var line = new Peer(client, Heard, Closed);
                lock (_silent)
                {
                    if (_closed || _silent.Count >= MaxLines) { client.Close(); continue; }
                    _silent.Add(line);
                }
                line.Open();
                // Whoever never says who they are is sent away.
                _ = Task.Delay(TimeSpan.FromSeconds(10)).ContinueWith(_ => { bool still; lock (_silent) still = _silent.Contains(line); if (still) line.Dispose(); }, TaskScheduler.Default);
            }
            catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException) { client.Close(); }
        }
    }

    private readonly ConcurrentDictionary<Peer, (int Who, int Fight)> _seated = new();      // which fight a line's choices belong to, for the lines' own threads

    /// <summary>On a line's thread. Choices of a fight go straight to it; everything else waits for <see cref="Pump"/>.</summary>
    private void Heard(Peer from, NetMessage message)
    {
        if (CareerFights.FightOf(message) is { } fight)
        {
            if (_seated.TryGetValue(from, out var at) && at.Fight == fight) _fights.Take(fight, at.Who, from, message);
            return;
        }
        _came.Enqueue(() => Take(from, message));
    }

    private void Closed(Peer line)
    {
        lock (_silent) _silent.Remove(line);
        _came.Enqueue(() => LineLost(line));
    }

    // ---- everything below: only the window's thread ----

    public override void Pump()
    {
        while (!_closed && _came.TryDequeue(out var work)) work();
        if (_closed) return;
        foreach (var f in _friends.Where(f => f.Line is null && DateTime.UtcNow - f.LostSince > KeepsPlace).ToArray()) Remove(f);
        _on.RemoveAll(o => o.In.Count == 0);
        TellPeople();
    }

    private void TellPeople()
    {
        if (_friends.Count == 0 || Stopwatch.GetElapsedTime(_toldAt) < CareerNet.WalkEvery) return;
        var now = _friends.Select(Shown).Prepend(Me()).ToArray();
        string fights = string.Join('|', Running.Select(f => $"{f.Id} {f.CanJoin} {string.Join(',', f.Who)}"));
        if (now.SequenceEqual(_told) && fights == _toldFights) return;
        (_told, _toldFights, _toldAt) = (now, fights, Stopwatch.GetTimestamp());
        ToAll(new NetMessage.CareerPeople(now, Running));
    }

    private string _toldFights = "";

    public override IReadOnlyList<RunningFight> Running => _on.Where(o => o is { Won: null, Id: > 0 } && o.In.Count > 0)
        .Select(o => new RunningFight(o.Id, o.Fight.Place, o.Where.X, o.Where.Z, o.In.Select(NameOf).ToArray(), !o.Closed && o.Party.Count < MaxPeople)).ToArray();

    private void ToAll(NetMessage message)
    {
        foreach (var f in _friends) f.Line?.Send(message);
    }

    /// <summary>The world as friends get it. What the host's own wizard carries is nobody's business, only its school, its level and the dice of the world count.</summary>
    private Career Sent() => Mine with { Wizard = Mine.Wizard with { Collection = new Dictionary<string, int>(), Deck = null, GearBag = Array.Empty<string>(), NewCardIds = Array.Empty<string>(), Gold = 0, Stashed = 0 }, Cards = new Dictionary<string, int>(), Totems = new Dictionary<string, int>(), Bought = Array.Empty<int>() };

    public override void Keep()
    {
        base.Keep();
        if (_friends is { Count: > 0 }) ToAll(new NetMessage.CareerWorldIs(Sent()));
    }

    private void Take(Peer from, NetMessage message)
    {
        if (message is NetMessage.Hello hello) { Join(from, hello); return; }
        if (_friends.FirstOrDefault(f => f.Line == from) is not { } friend) return;
        switch (message)
        {
            case NetMessage.CareerMine { Wizard: { } wizard } when IsFine(wizard) && wizard.School == friend.Wizard.School: friend.Wizard = wizard; break;
            case NetMessage.CareerWalks w when double.IsFinite(w.X) && double.IsFinite(w.Z):
                friend.Walk = w with { X = Math.Clamp(w.X, CareerWalk.Left, CareerWalk.Right), Z = Math.Clamp(w.Z, CareerWalk.Near, CareerWalk.Far) };
                break;
            case NetMessage.CareerSells { Spell: { } spell } when Pack.AnySpell(spell) is { Level: not null }:
                Change(CareerMarket.Put(Mine, spell, friend.Name));
                break;
            case NetMessage.CareerBuys buys:
                bool there = Mine.Market.Any(m => m.Id == buys.Card);
                friend.Line!.Send(new NetMessage.CareerBought(buys.Card, there));
                if (there) Change(CareerMarket.Take(Mine, buys.Card));
                break;
            case NetMessage.CareerGo go: Went(friend, go.Place); break;
            case NetMessage.CareerTouch touch when friend.In is null:
                if (Meet(friend.Id, touch.Kind, touch.Number) is { } why) friend.Line!.Send(new NetMessage.CareerNo(why, friend.At));
                break;
            case NetMessage.CareerWantsIn wants when friend.In is null:
                if (JoinIn(friend.Id, wants.Duel) is { } whyNot) friend.Line!.Send(new NetMessage.CareerNo(whyNot, friend.At));
                break;
            case NetMessage.CareerDone done when friend.In is { } on && on.Id == done.Duel: CameBack(friend, on, done.Won, done.Counts); break;
            case NetMessage.Bye: Remove(friend); break;
        }
    }

    private static bool IsFine(Run wizard)
    {
        try { return RunStore.Whole(wizard) is null && DuelSetup.IsMainSchool(wizard.School); }
        catch (Exception ex) when (ex is NullReferenceException or ArgumentException) { return false; }      // a part is missing
    }

    private void Join(Peer from, NetMessage.Hello hello)
    {
        lock (_silent) _silent.Remove(from);
        if (_friends.Any(f => f.Line == from)) return;
        string? why = null;
        if (hello.Stamp != GameStamp.Value) why = "The host has another version of WizardsDuel. Both of you need the same one.";
        else if (hello.Career is not { } visitor) why = $"{Player} has a career world open, not a lobby. Go there from Career, with a wizard of yours.";
        else if (_friends.FirstOrDefault(f => KeptPlace.IsRight(hello.Place, f.Secret)) is { } back) { Return(from, back, visitor); return; }
        else if (PlayerName.Clean(hello.Name, out why) is { } name)
        {
            // The same name without the secret, after its line was lost: the game was started anew. The old place is given up.
            if (_friends.FirstOrDefault(f => PlayerName.Same(f.Name, name) && f.Line is null) is { } old) Remove(old);
            if (PlayerName.Same(name, Player) || _friends.Any(f => PlayerName.Same(f.Name, name))) why = $"Somebody called {name} is already in this world. If that was you, try again in half a minute.";
            else if (_friends.Count + 1 >= MaxPeople) why = $"This world is full: {MaxPeople} wizards are in it.";
            else if (visitor.Wizard is null || !IsFine(visitor.Wizard)) why = "The host could not read your wizard.";
            else
            {
                var friend = new Friend { Id = ++_lastId, Name = name, Secret = KeptPlace.NewSecret(), Wizard = visitor.Wizard, Badge = hello.Badge is { Length: > 0 and <= 40 } b ? b : null, Look = visitor.Look, Line = from };
                from.Name = name;
                Welcome(friend, visitor, isBack: false);
                _friends.Add(friend);
                Trouble = $"{name} is in your world now.";
                return;
            }
        }
        from.Send(new NetMessage.Refused(why!));
        ThreadPool.QueueUserWorkItem(_ => from.Dispose());
    }

    private void Welcome(Friend friend, CareerVisitor visitor, bool isBack)
    {
        var chunks = _poolBytes is { } bytes && visitor.Pools != _pools ? RoguePoolChunks.Make(0, bytes) : Array.Empty<NetMessage.RoguePool>();
        foreach (var chunk in chunks) friend.Line!.Send(chunk);
        friend.Line!.Send(new NetMessage.CareerWelcome(friend.Id, friend.Secret, Player, Sent(), friend.At, _pools, chunks.Count, isBack));
        _told = Array.Empty<CareerFriend>();
    }

    private void Return(Peer from, Friend friend, CareerVisitor visitor)
    {
        if (friend.Line is { } old)         // the host has not noticed yet that the old line is dead
        {
            friend.Line = null;
            Unseat(friend, old, isLost: true);
            ThreadPool.QueueUserWorkItem(_ => old.Dispose());
        }
        friend.Line = from;
        from.Name = friend.Name;
        if (visitor.Wizard is { } wizard && IsFine(wizard) && wizard.School == friend.Wizard.School) friend.Wizard = wizard;
        Welcome(friend, visitor, isBack: true);
        Trouble = $"{friend.Name} is back.";
        if (friend.In is not { } on || on.Party.Count < 2) return;      // alone in a fight they fought on without the line, and tell how it ended
        if (on.Won is { } won) { Settled(friend, on, won); return; }
        _seated[from] = (friend.Id, on.Id);
        _fights.Back(on.Id, friend.Id, from, gone: () => _came.Enqueue(() => Settled(friend, on, on.Won ?? false)));
    }

    /// <summary>Somebody came back after the others had ended the fight: what they did there counts.</summary>
    private void Settled(Friend friend, OnFight on, bool won)
    {
        if (friend.In != on) return;
        (friend.In, _) = (null, on.In.Remove(friend.Id));
        if (!won) friend.At = CareerMap.Square;
        friend.Line?.Send(new NetMessage.CareerSettled(on.Id, won));
    }

    private void Unseat(Friend friend, Peer line, bool isLost)
    {
        _seated.TryRemove(line, out _);
        if (friend.In is not { Id: > 0 } on) return;
        if (!isLost) _fights.Left(on.Id, friend.Id);
        else if (on.Party.Count > 1) _fights.Lost(on.Id, friend.Id);
        else on.Closed = true;
    }

    private void LineLost(Peer line)
    {
        _seated.TryRemove(line, out _);
        if (_friends.FirstOrDefault(f => f.Line == line) is not { } friend) return;
        (friend.Line, friend.LostSince) = (null, DateTime.UtcNow);
        friend.Walk = friend.Walk with { Walks = false };
        Unseat(friend, line, isLost: true);
        Trouble = $"The line to {friend.Name} was lost.";
    }

    private void Remove(Friend friend)
    {
        _friends.Remove(friend);
        if (friend.Line is { } line)
        {
            Unseat(friend, line, isLost: false);
            ThreadPool.QueueUserWorkItem(_ => line.Dispose());
            Trouble = $"{friend.Name} left your world.";
        }
        else if (friend.In is { Won: null, Id: > 0 } on) _fights.Left(on.Id, friend.Id);
        friend.In?.In.Remove(friend.Id);
        friend.In = null;
    }

    // ---- places ----

    /// <summary>Somebody walks into a place. Nobody there: the enemies are back, and an island nobody has seen gets its level.</summary>
    private Career Entered(int who, string place)
    {
        if (place == CareerMap.Square) return Mine;
        bool empty = (who == 0 || Mine.At != place) && _friends.All(f => f.Id == who || f.At != place) && _on.All(o => o.Fight.Place != place || o.Won is not null || o.In.All(i => i == who));
        if (!empty) return Mine;
        var levels = _friends.Where(f => f.Line is not null).Select(f => f.Wizard.Level).Prepend(Mine.Level).ToArray();
        return Mine with { Places = CareerRules.Enter(Mine, place, levels, Choice).Places };
    }

    private protected override Career Enter(string place)
    {
        if (place == CareerMap.Square) return base.Enter(place);
        var world = Entered(0, place);
        return world with { At = place, Trips = world.Trips + 1, Rerolls = 0, X = 0, Z = 0 };
    }

    private void Went(Friend friend, string place)
    {
        if (friend.In is not null) return;
        if (!CareerMap.Knows(place) || CareerRules.WhyNotEnter(Mine, place) is not null)
        {
            friend.At = CareerMap.Square;
            friend.Line!.Send(new NetMessage.CareerNo("Nobody can go there yet.", friend.At));
            return;
        }
        if (friend.At != place) Mine = Entered(friend.Id, place);
        friend.At = place;
        friend.Walk = friend.Walk with { X = place == CareerMap.Square ? 520 : 260, Z = CareerWalk.Road, Walks = false };
        Keep();
    }

    // ---- fights ----

    public override string? Fight(WalkSpot spot) => InFight ? "" : CareerWalk.FightOf(Mine, spot) is var (kind, number) ? Meet(0, kind, number) : "Nobody is there.";

    /// <summary>Somebody touched enemies: whoever is free and close by fights along. Gives why nothing happens, or null.</summary>
    private string? Meet(int who, CareerFightKind kind, int number)
    {
        var by = _friends.FirstOrDefault(f => f.Id == who);
        var (place, level, x, wizard) = by is null ? (Mine.At, Mine.Level, Walker.X, Mine.Wizard) : (by.At, by.Wizard.Level, by.Walk.X, by.Wizard);
        if (CareerRules.WhyNotFight(Mine, level, place, kind, number) is { } why) return why;
        if (_on.FirstOrDefault(o => o.Won is null && o.Fight.Place == place && o.Fight.Kind == kind && o.Fight.Number == number) is { } same)
            return $"{CareerRules.And(same.In.Select(NameOf))} {(same.In.Count == 1 ? "is" : "are")} fighting them already.";
        if (Runs.DeckIsEmpty(wizard, Pack)) return Runs.EmptyDeckWhy;

        bool Near(double at) => Math.Abs(at - x) <= CareerNet.CloseBy;
        var party = new List<(int Id, CoopPlayer Player)>();
        if (who == 0 || Mine.At == place && !InFight && !Busy && Near(Walker.X) && !Runs.DeckIsEmpty(Mine.Wizard, Pack)) party.Add((0, new CoopPlayer(Mine.Wizard, Player) { Badge = _dress.Badge, Look = _dress.Look }));
        foreach (var f in _friends)
            if (f.Id == who || f.Line is not null && f.In is null && !f.Walk.Busy && f.At == place && Near(f.Walk.X) && !Runs.DeckIsEmpty(f.Wizard, Pack))
                party.Add((f.Id, new CoopPlayer(f.Wizard, f.Name) { Badge = f.Badge, Look = f.Look }));

        var spot = CareerWalk.Spots(place, Numbers.Totems).Where(s => CareerWalk.FightOf(Mine with { At = place }, s) == (kind, number)).Select(s => (s.X, s.Z)).FirstOrDefault((x, CareerWalk.Road));
        CareerFight fight;
        try { fight = CareerDuels.Fight(Mine, party.Select(p => p.Player).ToArray(), place, kind, number, Pack); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException) { return $"This fight could not start: {ex.Message}"; }
        if (party.Count > 1) fight = fight with { Duel = fight.Duel with { Plan = fight.Duel.Plan with { TurnSeconds = Runs.OnlineTurnSeconds } } };
        var on = new OnFight { Fight = fight, Visit = Mine.StateOf(place).Visit, In = party.Select(p => p.Id).ToHashSet(), Party = party.Select(p => p.Player).ToList(), Where = spot, Enemies = fight.Duel.Plan.SideB.Count };
        _on.Add(on);
        Mine = CareerRules.Started(Mine);
        if (on.In.Contains(0)) Fighting = fight;
        if (_friends.Count > 0)             // also alone: others may walk into it
        {
            var seats = party.Select((p, i) => (p.Id, Seat: new Seat(0, i))).ToDictionary(p => p.Id, p => p.Seat);
            var lines = _friends.Where(f => on.In.Contains(f.Id)).ToDictionary(f => f.Id, f => f.Line!);
            on.Id = _fights.Next();
            foreach (var f in _friends.Where(f => on.In.Contains(f.Id)))
            {
                f.In = on;
                _seated[f.Line!] = (f.Id, on.Id);
            }
            _fights.Begin(on.Id, fight, seats, lines, NamesOf(party.Select(p => p.Id)), session => _came.Enqueue(() => WantFight(fight, session)));
        }
        Keep();
        if (on.Id == 0) WantFight(fight);
        return null;
    }

    public override string? Join(RunningFight fight) => InFight ? "" : JoinIn(0, fight.Id);

    /// <summary>Somebody walks into the circle of a running fight. With them comes the enemy a party one larger would have met. Gives why not, or null.</summary>
    private string? JoinIn(int who, int id)
    {
        if (_on.FirstOrDefault(o => o.Id == id) is not { Won: null } on || on.In.Count == 0) return "This fight is over.";
        var by = _friends.FirstOrDefault(f => f.Id == who);
        var (at, level, player) = by is null ? (Mine.At, Mine.Level, new CoopPlayer(Mine.Wizard, Player) { Badge = _dress.Badge, Look = _dress.Look })
            : (by.At, by.Wizard.Level, new CoopPlayer(by.Wizard, by.Name) { Badge = by.Badge, Look = by.Look });
        if (at != on.Fight.Place) return "This fight is somewhere else.";
        if (on.Closed) return "Nobody can join this fight.";
        if (on.Party.Count >= MaxPeople) return "No place is free in this fight.";
        if (on.Party.Any(p => PlayerName.Same(p.Person, player.Person))) return "You were in this fight already.";
        if (CareerRules.WhyNotFight(Mine, level, at, on.Fight.Kind, on.Fight.Number) is { } why) return why;
        if (Runs.DeckIsEmpty(player.Run, Pack)) return Runs.EmptyDeckWhy;
        SeatPlan wizard;
        SeatPlan? enemy;
        try
        {
            var plan = CareerDuels.Fight(Mine, on.Party.Append(player).ToArray(), at, on.Fight.Kind, on.Fight.Number, Pack).Duel.Plan;
            wizard = plan.SideA[^1];
            enemy = plan.SideB.Count > on.Enemies ? plan.SideB[on.Enemies] : null;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException) { return $"You could not join: {ex.Message}"; }
        var place = new Seat(0, on.Party.Count);
        on.Party.Add(player);
        on.In.Add(who);
        if (enemy is not null) on.Enemies++;
        void Gone() => _came.Enqueue(() =>
        {
            on.In.Remove(who);
            if (by is null) { if (ReferenceEquals(Fighting, on.Fight)) Fighting = null; Trouble = "This fight is over."; return; }
            if (by.In != on) return;
            by.In = null;
            by.Line?.Send(new NetMessage.CareerNo("This fight is over.", by.At));
        });
        if (by is null) Fighting = on.Fight;
        else
        {
            by.In = on;
            _seated[by.Line!] = (by.Id, on.Id);
        }
        _fights.Join(on.Id, who, wizard, enemy, Runs.OnlineTurnSeconds, place, by?.Line, session => _came.Enqueue(() => WantFight(on.Fight, session)), Gone);
        return null;
    }

    private string NameOf(int who) => who == 0 ? Player : _friends.FirstOrDefault(f => f.Id == who)?.Name ?? "Somebody";

    /// <summary>The names as they are now, for the thread of the fights.</summary>
    private Func<int, string> NamesOf(IEnumerable<int> who)
    {
        var names = who.ToDictionary(id => id, NameOf);
        return id => names.GetValueOrDefault(id, "Somebody");
    }

    /// <summary>The fight with friends the host is in.</summary>
    private OnFight? OnNow => Fighting is { } mine ? _on.FirstOrDefault(o => o.Id > 0 && ReferenceEquals(o.Fight, mine)) : null;

    private protected override void AboutSpeed(Func<int, NetMessage> says)
    {
        if (OnNow is { } on) _fights.Say(on.Id, says(on.Id));
    }

    /// <summary>The first end that counts is the end: everybody's computer fights the same fight.</summary>
    private void Result(OnFight on, bool won)
    {
        if (on.Won is not null) return;
        on.Won = won;
        if (on.Id > 0) _fights.Over(on.Id);
        if (won && Mine.StateOf(on.Fight.Place).Visit == on.Visit) Mine = CareerRules.Beat(Mine, on.Fight);
    }

    private void CameBack(Friend friend, OnFight on, bool won, bool counts)
    {
        if (counts) Result(on, won);
        on.In.Remove(friend.Id);
        friend.In = null;
        if (friend.Line is { } line) _seated.TryRemove(line, out _);
        if (on.Id > 0) _fights.Done(on.Id, friend.Id);
        if (!won) friend.At = CareerMap.Square;
        Keep();
    }

    /// <summary>Nobody is in the fight any more and it has no end: it was not won.</summary>
    private void IsEmpty(int id)
    {
        if (_on.FirstOrDefault(o => o.Id == id) is { Won: null } on) on.Won = false;
    }

    public override CareerResult Ended(bool won, int? healthLeft, int? manaLeft, bool counts = true)
    {
        var fight = Fighting ?? throw new InvalidOperationException("There is no fight.");
        if (fight.Kind != CareerFightKind.Bet && _on.FirstOrDefault(o => ReferenceEquals(o.Fight, fight)) is { } on)
        {
            on.In.Remove(0);
            if (counts) Result(on, won);
            if (on.Id > 0) _fights.Done(on.Id, 0);
        }
        return base.Ended(won, healthLeft, manaLeft, counts);
    }

    public override void Dispose()
    {
        if (_closed) return;
        base.Dispose();
        _closed = true;
        _door.Stop();
        Peer[] lines;
        lock (_silent) lines = _silent.Concat(_friends.Select(f => f.Line).OfType<Peer>()).ToArray();
        foreach (var line in lines) line.Send(new NetMessage.Bye());
        if (lines.Length > 0) Parallel.ForEach(lines, line => line.Dispose());
        _fights.Dispose();
    }
}
