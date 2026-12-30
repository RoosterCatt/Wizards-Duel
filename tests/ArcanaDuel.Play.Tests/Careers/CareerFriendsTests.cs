using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Careers;

/// <summary>A career world with friends, over real sockets on this computer: each player has a thread of its own that does what the window does.</summary>
[Collection(Alone.Name)]
public sealed class CareerFriendsTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private const string Fire = "toaster-peak";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-career-friends-" + Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _open = new();

    public void Dispose()
    {
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 20)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}"); await Task.Delay(3); }
    }

    /// <summary>One player at a computer: pumps the game, plays its fights and tells their ends.</summary>
    private sealed class Seated : IDisposable
    {
        private readonly ConcurrentQueue<Action> _do = new();
        private readonly Thread _hand;
        private volatile bool _stop;
        public SlotCareer Game { get; }
        public volatile DuelSession? Duel, Last;
        public volatile CareerFight? Fight;
        public volatile bool Holds;                 // looks at the fight and does not choose
        public volatile string? Left;
        public volatile Exception? Error;
        public int Broken, Settled, Fights;
        public readonly ConcurrentQueue<(CareerResult Result, CareerFight Fight)> Ends = new();
        public readonly ConcurrentQueue<string> Said = new();
        public readonly List<string> Steps = new();
        public readonly ConcurrentQueue<LobbyEvent> Speeds = new();

        public Seated(SlotCareer game, int seed)
        {
            Game = game;
            game.SpeedSaid += Speeds.Enqueue;
            game.FightWanted += fight =>
            {
                Duel?.Dispose();
                (Fight, Duel) = (fight, game.Session ?? DuelSession.Start(game.Pack, fight.Duel));
                Last = Duel;
                lock (Steps) Steps.Clear();
                Interlocked.Increment(ref Fights);
            };
            if (game is GuestCareer guest)
            {
                guest.Left += why => Left = why;
                guest.FightBroken += () => { Duel?.Dispose(); Duel = null; Broken++; };
                guest.Settled += (r, f) => { Ends.Enqueue((r, f)); Settled++; };
            }
            _hand = new Thread(() => { try { Run(seed); } catch (Exception ex) { Error = ex; } }) { IsBackground = true };
            _hand.Start();
        }

        private void Run(int seed)
        {
            while (!_stop)
            {
                while (_do.TryDequeue(out var work)) work();
                Game.Pump();
                if (Game.Trouble is { } t) { Said.Enqueue(t); Game.Trouble = null; }
                if (Duel is not { } duel) { Thread.Sleep(2); continue; }
                if (duel.Error is { } wrong) throw wrong;
                if (duel.TryTake() is { } step)
                {
                    if (step is not (DuelStep.ChoosePrompt or DuelStep.Planned)) lock (Steps) Steps.Add(SharedDuelTests.Neutral(step, 0));
                    duel.Finished(step);
                    if (step is not DuelStep.DuelOver over) continue;
                    Duel = null;
                    var fight = Fight!;
                    Ends.Enqueue((Game.Ended(CareerDuels.IsWon(over), over.After.Player.HealthLeft, over.After.Player.ManaLeft, over.Counts && !over.Fled), fight));
                    duel.Dispose();
                }
                else if (!Holds && duel.IsChoosing && !duel.HasHeldPick) new AutoPlayer(duel, AutoPlayer.Policy.Sensible, seed++).ActOnce(duel.View);
                else duel.WaitForWork(3);
            }
        }

        public T Do<T>(Func<T> work)
        {
            var done = new TaskCompletionSource<T>();
            _do.Enqueue(() => { try { done.SetResult(work()); } catch (Exception ex) { done.SetException(ex); } });
            Assert.True(done.Task.Wait(10000), $"The game stands still. {Error}");
            return done.Task.Result;
        }

        public string[] Seen { get { lock (Steps) return Steps.ToArray(); } }
        public CareerFriend? Friend(string name) => Do(() => Game.Friends.FirstOrDefault(f => f.Name == name));
        public void Goes(string place) => Assert.Null(Do(() => Game.Travel(place)));
        public string? Touch(int spot) => Do(() => Game.Fight(EnemyAt(spot)));
        private WalkSpot EnemyAt(int number) => CareerWalk.Spots(Game.World.At).First(s => s.Kind == SpotKind.Enemy && s.Number == number);
        public void StandAt(double x) => Do(() => { Game.Walker.Put(x); return 0; });

        public void Dispose()
        {
            _stop = true;
            _hand.Join();
            Duel?.Dispose();
            Game.Dispose();
        }
    }

    private Career Wizard(string school, int level, int seed = 7, params string[] cleared)
    {
        var c = Career.New(Guid.NewGuid(), seed, school, Pack);
        c = c with { Wizard = c.Wizard with { Level = level, Health = WizardLevels.Exact(school, level).Health } };
        if (level >= 50) c = c with { Wizard = c.Wizard with { Deck = Pack.Decks.First(d => d.Id == $"deck.wizard-{school}") } };
        return cleared.Aggregate(c, (now, p) => now.With(p, PlaceState.New with { Level = 5, Cleared = true, Visit = 1 }));
    }

    /// <summary>A world whose first island has enemies of level 1, so a grown wizard wins there for sure.</summary>
    private Career Easy(int level = 60) => Wizard("fire", level).With(Fire, PlaceState.New with { Level = 1 });

    private CareerStore Store(string who) => new(Path.Combine(_folder, who));

    private Seated Host(Career career, byte[]? pools = null)
    {
        Assert.True(Store("Hosty").Save("Hosty", 1, career));
        var (game, why) = HostCareer.Open(Store("Hosty"), "Hosty", 1, Pack, pools, port: 0);
        Assert.True(game is not null, why);
        return Kept(new Seated(game!, 1));
    }

    private Seated Kept(Seated seat) { _open.Add(seat); return seat; }

    private async Task<(Seated? Seat, string? Why)> TryJoin(int port, string name, Career career, byte[]? pools = null)
    {
        Assert.True(Store(name).Save(name, 2, career));
        var (game, why) = await GuestCareer.Join(Store(name), name, 2, Pack, pools, $"127.0.0.1:{port}");
        if (game is null) return (null, why);
        game.Waits = Enumerable.Repeat(TimeSpan.FromMilliseconds(120), 20).ToArray();
        return (Kept(new Seated(game, name.Length)), null);
    }

    private async Task<Seated> Join(Seated host, string name, Career career, byte[]? pools = null, int? port = null)
    {
        var (seat, why) = await TryJoin(port ?? PortOf(host), name, career, pools);
        Assert.True(seat is not null, why);
        await Until(() => host.Friend(name) is not null && seat!.Friend("Hosty") is not null, $"{name} and the host see each other");
        return seat!;
    }

    private static int PortOf(Seated host) => ((HostCareer)host.Game).Port;

    private static void Cut(Seated guest)
    {
        var line = typeof(GuestCareer).GetField("_line", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(guest.Game)!;
        line.GetType().GetMethod("Cut", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(line, null);
    }

    private static async Task Ends(int count, params Seated[] all)
    {
        await Until(() => all.All(s => s.Ends.Count >= count || s.Error is not null), "everybody's fight ends", 90);
        foreach (var s in all) Assert.Null(s.Error);
    }

    // ---- being in one world ----

    [Fact]
    public async Task Friends_SeeEachOtherWalk_AndTheIslandHasItsSetLevel()
    {
        var host = Host(Wizard("fire", 10));
        var ben = await Join(host, "Ben", Wizard("ice", 21));
        ben.Goes(Fire);
        await Until(() => host.Friend("Ben")!.At == Fire, "the host sees Ben on the island");
        Assert.Equal(1, host.Do(() => host.Game.World.StateOf(Fire).Level));        // whoever comes
        await Until(() => ben.Do(() => ben.Game.World.StateOf(Fire).Level) == 1, "Ben has the level too");
        ben.StandAt(900);
        await Until(() => Math.Abs(host.Friend("Ben")!.X - 900) < 2, "the host sees where Ben stands");
        host.Goes(Fire);
        Assert.Equal(1, host.Do(() => host.Game.World.StateOf(Fire).Visit));        // somebody is there: the same visit
        host.Goes(CareerMap.Square);
        ben.Goes(CareerMap.Square);
        await Until(() => host.Friend("Ben")!.At == CareerMap.Square, "Ben is back");
        host.Goes(Fire);
        Assert.Equal((2, 1), host.Do(() => (host.Game.World.StateOf(Fire).Visit, host.Game.World.StateOf(Fire).Level)));      // it was empty: the enemies are back, the level stays
        Assert.Equal(0, ben.Do(() => ben.Game.Mine.StateOf(Fire).Level));           // at home nobody has been there
    }

    [Fact]
    public async Task EverybodySeesTheSameEnemies_AlsoWithAnotherCardFileAtHome()
    {
        var host = Host(Wizard("fire", 10), SampleContent.DefaultRoguePoolBytes);
        var ben = await Join(host, "Ben", Wizard("ice", 12));                       // plays with the plain pack
        host.Goes(Fire);
        ben.Goes(Fire);
        await Until(() => ben.Do(() => ben.Game.World.StateOf(Fire).Visit) == 1, "Ben has the world");
        for (int i = 0; i < CareerLevels.PathSpots; i++)
        {
            int spot = i;
            Assert.Equal(host.Do(() => host.Game.LeadOf(CareerWalk.Spots(Fire).First(s => s.Kind == SpotKind.Enemy && s.Number == spot))),
                ben.Do(() => ben.Game.LeadOf(CareerWalk.Spots(Fire).First(s => s.Kind == SpotKind.Enemy && s.Number == spot))));
        }
        Assert.NotSame(ben.Game.Pack, ben.Game.WorldPack);
    }

    // ---- fights ----

    [Fact]
    public async Task ATouch_PullsFriendsCloseBy_EverybodyIsPaidAtHome_AndTheEnemyIsGoneForAll()
    {
        var host = Host(Easy());
        var ben = await Join(host, "Ben", Wizard("ice", 60));
        var cy = await Join(host, "Cy", Wizard("storm", 60));
        foreach (var s in new[] { host, ben, cy }) s.Goes(Fire);
        cy.StandAt(4000);                                                           // far away
        await Until(() => Math.Abs(host.Friend("Cy")!.X - 4000) < 2 && host.Friend("Ben")!.At == Fire, "they stand where they stand");
        long before = ben.Do(() => ben.Game.Mine.Wizard.Gold);
        Assert.Null(ben.Touch(0));
        await Ends(1, host, ben);
        Assert.Equal(host.Seen, ben.Seen);                                          // one fight, the same on both computers
        host.Ends.TryPeek(out var end);
        Assert.Equal(new[] { "Hosty", "Ben" }, end.Fight.Duel.Plan.SideA.Select(s => s.Person));
        Assert.Equal(0, cy.Fights);
        Assert.All(new[] { host, ben }, s => Assert.True(s.Ends.First().Result.Won));
        Assert.True(ben.Do(() => ben.Game.Mine.Wizard.Gold) > before);
        await Until(() => cy.Do(() => cy.Game.World.StateOf(Fire).Beaten.Contains(0)), "Cy sees that they are beaten");
        Assert.Contains(0, host.Do(() => host.Game.World.StateOf(Fire).Beaten));
        Assert.Equal(ben.Do(() => ben.Game.Mine.Wizard.Gold), Store("Ben").Load("Ben", 2).Career!.Wizard.Gold);                  // written down at home
        Assert.Equal(CareerMap.Square, Store("Ben").Load("Ben", 2).Career!.At);
        await Until(() => !host.Friend("Ben")!.InFight, "Ben is free again");
    }

    [Fact]
    public async Task DifferentSpeeds_AreVotedOnAtTheStart_AndInTheMiddleAllMustAgree()
    {
        var host = Host(Easy());
        var ben = await Join(host, "Ben", Wizard("ice", 60));
        host.Holds = ben.Holds = true;
        foreach (var s in new[] { host, ben }) s.Goes(Fire);
        await Until(() => host.Friend("Ben")!.At == Fire, "both are there");
        Assert.Null(ben.Touch(0));
        await Until(() => host.Duel is not null && ben.Duel is not null, "the fight is on");
        void Say(Seated who, Action<ISpeedVotes> what) => who.Do(() => { what(who.Game); return 0; });
        async Task<T> Next<T>(Seated who) where T : LobbyEvent
        {
            T? got = null;
            await Until(() => { while (got is null && who.Speeds.TryDequeue(out var e)) got = e as T; return got is not null; }, $"{who.Game.Player} hears {typeof(T).Name}");
            return got!;
        }

        Say(host, g => g.ShowsAt(PlaySpeed.Instant));
        Say(ben, g => g.ShowsAt(PlaySpeed.Fast));
        foreach (var s in new[] { host, ben }) Assert.Equal(new[] { "Ben", "Hosty" }, (await Next<LobbyEvent.SpeedsDiffer>(s)).People.Select(p => p.Name).Order());
        Say(ben, g => g.PickSpeed(PlaySpeed.Fast));
        Say(host, g => g.PickSpeed(PlaySpeed.Normal));
        foreach (var s in new[] { host, ben }) Assert.Equal(PlaySpeed.Normal, (await Next<LobbyEvent.SpeedSettled>(s)).Applied);

        Say(ben, g => g.ProposeSpeed(PlaySpeed.Instant));
        Assert.Equal(("Ben", PlaySpeed.Instant), await Next<LobbyEvent.SpeedProposed>(host) is var asked ? (asked.From, asked.Speed) : default);
        Say(host, g => g.VoteSpeed(true));
        foreach (var s in new[] { host, ben }) Assert.Equal(PlaySpeed.Instant, (await Next<LobbyEvent.SpeedSettled>(s)).Applied);
        host.Holds = ben.Holds = false;
        await Ends(1, host, ben);
        Assert.Equal(host.Seen, ben.Seen);                                          // the votes changed nothing in the fight
    }

    [Fact]
    public async Task TwoTouchesAtTheSameMoment_AreTakenOneAfterTheOther_NobodyIsStuck()
    {
        var host = Host(Easy());
        var ben = await Join(host, "Ben", Wizard("ice", 60));
        var cy = await Join(host, "Cy", Wizard("storm", 60));
        foreach (var s in new[] { ben, cy }) s.Goes(Fire);
        await Until(() => host.Friend("Ben")!.At == Fire && host.Friend("Cy")!.At == Fire, "both are there");
        // Close together: the first touch takes both along, the second one comes too late.
        Parallel.Invoke(() => ben.Touch(0), () => cy.Touch(1));
        await Ends(1, ben, cy);
        Assert.Equal((1, 1), (ben.Fights, cy.Fights));
        Assert.Equal(ben.Seen, cy.Seen);
        await Until(() => !host.Friend("Ben")!.InFight && !host.Friend("Cy")!.InFight, "both are free");
        // Far apart: two fights side by side. The same enemies: the second one is told so.
        ben.StandAt(700);
        cy.StandAt(4000);
        await Until(() => Math.Abs(host.Friend("Cy")!.X - 4000) < 2 && Math.Abs(host.Friend("Ben")!.X - 700) < 2, "they stand apart");
        (ben.Holds, cy.Holds) = (true, true);
        Parallel.Invoke(() => ben.Touch(4), () => cy.Touch(4));
        await Until(() => ben.Fights + cy.Fights == 3, "one of them fights");
        var late = ben.Fights == 1 ? ben : cy;
        await Until(() => late.Said.Any(t => t.Contains("fighting them already")), "the other one hears why not");
        Assert.Null(late.Touch(8));
        await Until(() => late.Fights == 2, "and fights somebody else meanwhile");
        (ben.Holds, cy.Holds) = (false, false);
        await Ends(2, ben, cy);
        await Until(() => host.Do(() => host.Game.World.StateOf(Fire).Beaten.Count) == 3, "all three fights counted");
    }

    [Fact]
    public async Task WhoIsBusy_IsLeftAlone_AndALostFightEndsInTheSquare()
    {
        var host = Host(Wizard("fire", 1));
        var ben = await Join(host, "Ben", Wizard("ice", 1));
        ben.Do(() => ben.Game.Busy = true);
        host.Goes(Fire);
        ben.Goes(Fire);
        await Until(() => host.Friend("Ben")!.At == Fire, "Ben is there");
        await Task.Delay(300);
        host.Holds = true;                          // else the fight may be over before it flees
        Assert.Null(host.Touch(0));
        await Until(() => host.Fights == 1, "the host fights");
        Assert.Equal(0, ben.Fights);
        host.Do(() => { host.Duel!.Flee(); return 0; });
        await Ends(1, host);
        Assert.False(host.Ends.First().Result.Won);
        Assert.Equal(CareerMap.Square, host.Do(() => host.Game.World.At));
        await Until(() => ben.Friend("Hosty")!.At == CareerMap.Square, "Ben sees the host in the square");
    }

    // ---- lines ----

    /// <summary>A line over Hamachi can be away for longer than a minute (2026-12-27): the game tries for some minutes, and the host keeps the place until the last try is over.</summary>
    [Fact]
    public void TheGameTriesForMinutes_AndTheHostKeepsThePlaceLonger()
    {
        var host = Host(Easy());
        var waits = GuestCareer.Tries;
        var quickest = waits.Aggregate(TimeSpan.Zero, (sum, wait) => sum + wait);
        Assert.InRange(quickest, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(4));
        Assert.True(((HostCareer)host.Game).KeepsPlace > quickest + waits.Count * KeptPlace.Patience, "the last try still finds the place");
    }

    [Fact]
    public async Task ALineLostInABossFight_ComesBackIntoIt_AndTheWinCounts()
    {
        var done = PlaceState.New with { Level = 1, Visit = 1, Rooms = CareerLevels.DungeonRooms, Beaten = Enumerable.Range(0, CareerLevels.PathSpots).ToArray() };
        var host = Host(Easy());
        var ben = await Join(host, "Ben", Wizard("ice", 60));
        host.Goes(Fire);
        ben.Goes(Fire);
        host.Do(() => { host.Game.Change(host.Game.Mine.With(Fire, done)); host.Game.Walker.Put(5200); return 0; });
        ben.StandAt(5200);
        await Until(() => Math.Abs(host.Friend("Ben")!.X - 5200) < 2 && ben.Do(() => ben.Game.World.StateOf(Fire).Rooms) == 3, "both stand before the boss");
        ben.Holds = true;
        Assert.Null(host.Do(() => host.Game.Fight(CareerWalk.Spots(Fire).First(s => s.Kind == SpotKind.Boss))));
        await Until(() => ben.Fights == 1 && host.Fights == 1 && ben.Duel is { IsChoosing: true }, "both are in the fight");
        Cut(ben);
        await Until(() => ben.Broken == 1, "Ben's line is lost");
        await Until(() => ben.Fights == 2, "Ben is back in the fight");
        Assert.True(ben.Duel!.IsReturn);
        ben.Holds = false;
        await Ends(1, host, ben);
        Assert.Equal(host.Seen, ben.Seen);
        Assert.All(new[] { host, ben }, s => Assert.True(s.Ends.First().Result is { Won: true, Cleared: true, Counts: true }));
        Assert.True(Store("Ben").Load("Ben", 2).Career!.IsCleared(Fire));
        await Until(() => host.Do(() => host.Game.Mine.IsCleared(Fire)), "cleared at the host's too");
    }

    [Fact]
    public async Task WhoComesBackAfterTheEnd_GetsTheWinToo()
    {
        var host = Host(Easy());
        host.Do(() => ((HostCareer)host.Game).FightWaits = TimeSpan.FromMilliseconds(200));
        var ben = await Join(host, "Ben", Wizard("ice", 60));
        ((GuestCareer)ben.Game).Waits = new[] { TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(6) };
        host.Goes(Fire);
        ben.Goes(Fire);
        await Until(() => host.Friend("Ben")!.At == Fire, "Ben is there");
        ben.Holds = true;
        Assert.Null(host.Touch(0));
        await Until(() => ben.Fights == 1 && host.Fights == 1, "both fight");
        Cut(ben);
        await Ends(1, host);
        Assert.True(host.Ends.First().Result.Won);
        await Until(() => ben.Settled + ben.Ends.Count > 0, "Ben hears how it ended", 40);
        await Ends(1, ben);
        Assert.True(ben.Ends.First().Result.Won);
        await Until(() => host.Friend("Ben") is { InFight: false, IsAway: false }, "Ben is back and free");
    }

    [Fact]
    public async Task AFightAlone_GoesOnWithoutTheLine_AndIsToldAfterwards()
    {
        var host = Host(Easy());
        var ben = await Join(host, "Ben", Wizard("ice", 60));
        ben.Goes(Fire);
        await Until(() => host.Friend("Ben")!.At == Fire, "Ben is there");
        Assert.Null(ben.Touch(0));
        await Until(() => ben.Fights == 1, "Ben fights");
        Cut(ben);
        await Ends(1, ben);
        Assert.Equal((0, 1), (ben.Broken, ben.Fights));
        await Until(() => host.Do(() => host.Game.World.StateOf(Fire).Beaten.Contains(0)), "the host hears of the win");
        await Until(() => host.Friend("Ben") is { InFight: false, IsAway: false }, "Ben is back and free");
    }

    /// <summary>Walks from far away into the circle of the fight that is on, as with the keys.</summary>
    private static async Task WalksIn(Seated who)
    {
        await Until(() => who.Do(() => who.Game.Running.Count == 1), "the circle is seen");
        who.Do(() =>
        {
            var fight = who.Game.Running[0];
            who.Game.Walker.Put(fight.X + CareerWalk.Circle + 60, fight.Z);
            who.Game.Step(.016, 0, 0);
            for (int i = 0; i < 60 && !who.Game.InFight; i++) who.Game.Step(.016, -1, 0);
            return 0;
        });
    }

    /// <summary>Passes this round, so the fight can not be won before the others are in it.</summary>
    private static void Passes(Seated who) => Assert.True(who.Do(() => who.Duel!.Pass().Accepted));

    private static void SameFight(params Seated[] all)
    {
        // Whoever comes later sees themselves in the pictures from the start, so the same from the last arrival on.
        static string[] After(Seated s) => s.Seen[Array.FindLastIndex(s.Seen, t => t.StartsWith("Arrived", StringComparison.Ordinal))..];
        foreach (var s in all.Skip(1)) Assert.Equal(After(all[0]), After(s));
        Assert.Contains(all[0].Seen, t => t.Contains("Arrived"));
        Assert.All(all, s => Assert.True(s.Ends.First().Result.Won));
        // The recording knows who came when: written, read and played again it is the same fight.
        string folder = Path.Combine(Path.GetTempPath(), "wizardsduel-join-" + Guid.NewGuid().ToString("N"));
        try
        {
            var live = all[0].Last!;
            string path = new ReplayBook(folder).Save(live.Record("Joined", "0.8.5"));
            var replay = Replay.Load(all[0].Game.Pack, path, out string? whyNot);
            Assert.Null(whyNot);
            Assert.NotEmpty(replay!.Joins!);
            using var again = replay.Play(all[0].Game.Pack);
            DuelStep.DuelOver? over = null;
            Assert.True(SpinWait.SpinUntil(() => { while (again.TryTake() is { } step) { over = step as DuelStep.DuelOver ?? over; again.Finished(step); } return over is not null || again.Error is not null; }, 8000), $"it ends: round {again.View.Round} of {live.View.Round}, acting {again.View.Acting}; joins {string.Join(' ', replay.Joins!.Select(j => $"{j.Place}@{j.Round}"))}; moves {string.Join(' ', replay.Moves.Select(m => $"{m.Place.Position}:{m.Choice?.Kind}{(m.Gone ? "gone" : "")}{m.BackFrom}"))}");
            Assert.Null(again.Error);
            static string End(DuelSession d) => $"{d.View.Round} " + string.Join(' ', d.View.Wizards.Select(w => $"{w.Seat} {w.Name} {w.Health}"));
            Assert.Equal(0, over!.Winner);
            Assert.Equal(End(live), End(again));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task SomebodyFarAway_JoinsARunningFightByWalkingIntoItsCircle(bool hostJoins)
    {
        var host = Host(Easy());
        var ben = await Join(host, "Ben", Wizard("ice", 60));
        var cy = await Join(host, "Cy", Wizard("storm", 60));
        foreach (var s in new[] { host, ben, cy }) s.Goes(Fire);
        await Until(() => host.Friend("Ben")!.At == Fire && host.Friend("Cy")!.At == Fire, "all are there");
        var (first, late) = hostJoins ? (ben, host) : (host, cy);
        foreach (var s in new[] { host, ben, cy }.Where(s => s != first)) s.StandAt(4000);
        await Until(() => host.Friend("Cy")!.X == 4000 && (!hostJoins || host.Do(() => host.Game.Walker.X) == 4000), "they stand far away");
        first.Holds = true;
        Assert.Null(first.Touch(0));
        await Until(() => first.Fights == 1 && first.Duel is { IsChoosing: true }, "the first one fights alone");
        Assert.Equal(0, late.Fights);
        await WalksIn(late);
        await Until(() => late.Fights == 1, "the other one is in it");
        Assert.True(host.Do(() => host.Game.Running[0].CanJoin));
        Passes(first);
        first.Holds = false;
        await Ends(1, first, late);
        SameFight(first, late);
        Assert.Equal((false, true), (first.Do(() => first.Game.Mine.WonLate), late.Do(() => late.Game.Mine.WonLate)));          // for the badge "Fashionably Late"
        await Until(() => host.Do(() => host.Game.World.StateOf(Fire).Beaten.Contains(0)), "they are beaten");
        await Until(() => cy.Do(() => cy.Game.Running.Count == 0), "the circle is gone");
    }

    [Fact]
    public async Task ThreeJoinOneAfterTheOther_AndTheFightIsFull()
    {
        var host = Host(Easy());
        var all = new List<Seated> { host };
        foreach (var (name, school) in new[] { ("Ben", "ice"), ("Cy", "storm"), ("Dee", "life") }) all.Add(await Join(host, name, Wizard(school, 60)));
        foreach (var s in all) { s.Goes(Fire); if (s != all[1]) s.StandAt(4000); }
        await Until(() => host.Do(() => host.Game.Friends.All(f => f.At == Fire && (f.Name == "Ben" || f.X == 4000))), "all stand there");
        foreach (var s in all) s.Holds = true;
        Assert.Null(all[1].Touch(0));
        await Until(() => all[1].Duel is { IsChoosing: true }, "Ben fights");
        foreach (var s in new[] { host, all[2], all[3] })
        {
            await WalksIn(s);
            await Until(() => s.Fights == 1, "one more is in it");
        }
        Assert.False(host.Do(() => host.Game.Running[0].CanJoin));
        Passes(all[1]);
        foreach (var s in all) s.Holds = false;
        await Ends(1, all.ToArray());
        SameFight(all.ToArray());
        Assert.True(host.Seen.Count(t => t.Contains("Arrived")) >= 3);
    }

    [Fact]
    public async Task WhoJoined_AndLostTheLine_ComesBackIntoTheFight()
    {
        var host = Host(Easy());
        var ben = await Join(host, "Ben", Wizard("ice", 60));
        foreach (var s in new[] { host, ben }) s.Goes(Fire);
        ben.StandAt(4000);
        await Until(() => host.Friend("Ben") is { X: 4000, At: Fire }, "Ben stands far away");
        (host.Holds, ben.Holds) = (true, true);
        Assert.Null(host.Touch(0));
        await Until(() => host.Duel is { IsChoosing: true }, "the host fights");
        await WalksIn(ben);
        await Until(() => ben.Fights == 1, "Ben is in it");
        Cut(ben);
        await Until(() => ben.Fights == 2, "Ben is back in it");
        Passes(host);
        (host.Holds, ben.Holds) = (false, false);
        await Ends(1, host, ben);
        SameFight(host, ben);
    }

    [Fact]
    public async Task WhoFightsAlone_AndLostTheLine_GoesOnAndNobodyJoins()
    {
        var host = Host(Easy());
        var ben = await Join(host, "Ben", Wizard("ice", 60));
        foreach (var s in new[] { host, ben }) s.Goes(Fire);
        host.StandAt(4000);
        await Until(() => host.Friend("Ben")!.At == Fire, "Ben is there");
        ben.Holds = true;
        Assert.Null(ben.Touch(0));
        await Until(() => ben.Duel is { IsChoosing: true }, "Ben fights");
        Cut(ben);
        await Until(() => host.Do(() => host.Game.Running is [{ CanJoin: false }]), "the circle is closed");
        await WalksIn(host);
        await Until(() => host.Said.Contains("Nobody can join this fight."), "the host hears why not");
        ben.Holds = false;
        await Ends(1, ben);
        Assert.Equal((0, 1, 0), (ben.Broken, ben.Fights, host.Fights));
        await Until(() => host.Do(() => host.Game.World.StateOf(Fire).Beaten.Contains(0)), "the host hears of the win");
    }

    [Fact]
    public async Task WhoLeavesAFight_IsPlayedByTheComputer_AndTheHostCanClose()
    {
        var host = Host(Easy());
        var ben = await Join(host, "Ben", Wizard("ice", 60));
        var cy = await Join(host, "Cy", Wizard("storm", 60));
        foreach (var s in new[] { host, ben, cy }) s.Goes(Fire);
        await Until(() => host.Friend("Ben")!.At == Fire && host.Friend("Cy")!.At == Fire, "all are there");
        cy.Holds = true;
        Assert.Null(host.Touch(0));
        await Until(() => cy.Fights == 1 && ben.Fights == 1 && host.Fights == 1, "all fight");
        cy.Dispose();
        await Ends(1, host, ben);
        Assert.True(ben.Ends.First().Result.Won);
        await Until(() => host.Friend("Cy") is null, "Cy is gone");
        Assert.Equal(0, Store("Cy").Load("Cy", 2).Career!.Fights);
        host.Dispose();
        await Until(() => ben.Left is not null, "Ben hears that the world is closed");
        Assert.Contains("closed their world", ben.Left);
        using var free = Store("Ben").Hold("Ben", 2);
        Assert.NotNull(free);                                // the slot is free again
    }

    [Fact]
    public async Task TheLineDoesNotComeBack_TheWizardIsSaved()
    {
        var host = Host(Wizard("fire", 5));
        var ben = await Join(host, "Ben", Wizard("ice", 5));
        ((GuestCareer)ben.Game).Waits = new[] { TimeSpan.FromMilliseconds(50) };
        _open.Remove(host);
        ((TcpListener)typeof(HostCareer).GetField("_door", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host.Game)!).Stop();
        Cut(ben);
        await Until(() => ben.Left is not null, "Ben gives up");
        Assert.Contains("did not come back", ben.Left);
        Assert.Equal(5, Store("Ben").Load("Ben", 2).Career!.Level);
        host.Dispose();
    }

    // ---- who may come in ----

    [Fact]
    public async Task NobodyIsLetInTwice_NorIntoAFullWorld_NorWithAnotherVersion()
    {
        var host = Host(Wizard("fire", 5));
        var c = Wizard("ice", 5);
        await Join(host, "Ben", c);
        Assert.Contains("already in this world", await AsName(host, "Ben"));
        await Join(host, "Cy", c);
        await Join(host, "Dee", c);
        Assert.Contains("full", (await TryJoin(PortOf(host), "Eve", c)).Why);
        Assert.Contains("another version", await Ask(PortOf(host), new NetMessage.Hello("0123456789ABCDEF", "Old", "ice")));
        Assert.Contains("a career world open, not a lobby", await Ask(PortOf(host), new NetMessage.Hello(GameStamp.Value, "Lob", "ice")));
        using var lobby = HostLobby.Open(Pack, "Lobby", new DuelChoices(), out _, port: 0)!;
        Assert.Contains("not a career world", (await TryJoin(lobby.Port, "Fay", c)).Why);
    }

    private static Task<string> AsName(Seated host, string name) => Ask(PortOf(host), new NetMessage.Hello(GameStamp.Value, name, "ice") { Career = new CareerVisitor(Career.New(Guid.NewGuid(), 3, "ice", Pack).Wizard, null, null) });

    /// <summary>Says one thing to a host and gives the reason it is refused with.</summary>
    private static async Task<string> Ask(int port, NetMessage hello)
    {
        var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        using var line = new Peer(client, (_, m) => answer.TrySetResult(m is NetMessage.Refused no ? no.Why : m.ToString()!), _ => answer.TrySetResult("nothing"));
        line.Open();
        line.Send(hello);
        return await answer.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task AWorldFurtherAlong_WarnsBefore_AndItsPlacesStayToBeDoneAtHome()
    {
        var host = Host(Wizard("fire", 50, 7, Fire, "freezer-fjord", CareerMap.ArcId(1)));
        var ben = await Join(host, "Ben", Wizard("ice", 50));
        string why = ((GuestCareer)ben.Game).Further!;
        Assert.Contains("further along than yours", why);
        ben.Goes("bathtub-bay");
        await Until(() => host.Friend("Ben")!.At == "bathtub-bay", "Ben may go where the world lets them");
        var cy = await Join(host, "Cy", Wizard("ice", 50, 7, Fire, "freezer-fjord", CareerMap.ArcId(1)));
        Assert.Null(((GuestCareer)cy.Game).Further);
        Assert.Contains("Clear", ben.Do(() => ben.Game.Travel(CareerMap.ArcId(2))));
    }
}
