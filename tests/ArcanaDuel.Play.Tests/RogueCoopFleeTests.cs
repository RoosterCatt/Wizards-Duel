using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.9, user 2026-12-21: fleeing "keeps your wounds and the run goes on"] Co-op, over real loopback sockets, the duels really played by the computer. "The same" is the whole state of the session on every
/// computer (<see cref="ReturnParts.All"/>).</summary>
[Collection(Alone.Name)]
public sealed partial class RogueCoopFleeTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly DuelStep.DuelOver Won = new(Winner: 0, Rounds: 1, Fled: false) { Before = null!, After = null! };
    private static readonly (string Name, string School)[] People = { ("Hosty", "fire"), ("Ben", "ice"), ("Cy", "life"), ("Dee", "storm") };
    private readonly List<IDisposable> _open = new();
    private readonly Dictionary<Lobby, List<LobbyEvent>> _seen = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wd-coop-flee-" + Guid.NewGuid().ToString("N"));
    private RunStore Store => new(_folder);
    private PlaceStore Places => new(_folder);

    public void Dispose()
    {
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 30)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}"); await Task.Delay(3); }
    }

    private List<LobbyEvent> Events(Lobby lobby)
    {
        if (!_seen.TryGetValue(lobby, out var l)) _seen[lobby] = l = new List<LobbyEvent>();
        while (lobby.TryTake() is { } e) l.Add(e);
        return l;
    }

    private int Fights(Lobby l) => Events(l).OfType<LobbyEvent.RogueFightStarting>().Count();

    /// <summary>A run whose first rooms are all of this kind (a question mark: a story).</summary>
    private static Run First(string school, EventKind kind)
    {
        for (int seed = 4711; ; seed++)
        {
            var run = Runs.New(seed, school, 1, Pack);
            int row = run.Map.Nodes.Min(n => n.Row);
            run = run with { Gold = 5000, Map = run.Map with { Nodes = run.Map.Nodes.Select(n => n.Row == row ? n with { Kind = kind } : n).ToArray() } };
            if (kind != EventKind.Mystery || run.Map.Nodes.Where(n => n.Row == row).All(n => Mystery.Roll(run, n).Kind == MysteryKind.Story)) return run;
        }
    }

    private static Run BeforeTheBoss(string school, int floor)
    {
        var run = Runs.New(4711, school, floor, Pack);
        var boss = run.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        var last = run.Map.Nodes.First(n => n.Next.Contains(boss.Id));
        return run with { Health = 7, Mana = 1, At = last.Id, Done = new[] { last.Id }, Deck = Runs.New(4711, school, 1, Pack).Deck };
    }

    private async Task<Lobby> Join(HostLobby host, string name, string? school = null, KeptPlace? back = null, int? port = null)
    {
        var (guest, no) = await GuestLobby.Join(Pack, $"127.0.0.1:{port ?? host.Port}", name, school, back: back, places: Places);
        Assert.True(guest is not null, no);
        _open.Add(guest!);
        return guest!;
    }

    private async Task<Lobby[]> Start(int players, Func<string, Run>? runOf = null, Func<HostLobby, int, int>? portOf = null, byte[]? pool = null, bool resume = false)
    {
        if (runOf is not null) foreach (var (name, school) in People.Take(players)) Assert.True(Store.Save(name, runOf(school)));
        var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(host is not null, why);
        _open.Add(host!);
        host!.RunSaves = Store;
        var all = new List<Lobby> { host };
        for (int i = 1; i < players; i++) all.Add(await Join(host, People[i].Name, People[i].School, port: portOf?.Invoke(host, i)));
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => all.All(l => l.State.Roguelike == RoguelikeMode.Coop), "everybody sees the co-op page");
        Assert.Null(runOf is null && !resume ? host.StartRoguelike(pool, seed: 4711) : host.ResumeRoguelike(Store, pool));
        await Until(() => all.All(l => l.RogueState is not null), "every computer has the run");
        return all.ToArray();
    }

    private static async Task Same(Lobby[] all, string what, RoguePhase? phase = null)
    {
        var sw = Stopwatch.StartNew();
        while (true)
        {
            bool there = phase is null || all[0].RogueState!.Phase == phase;      // looked at first: a host that goes on between the two looks must not count
            var states = all.Select(ReturnParts.All).ToArray();
            if (states.Distinct().Count() == 1 && there) return;
            Assert.True(sw.Elapsed.TotalSeconds < 20, $"Not the same: {what}; {string.Join(" ", all.Select(l => l.RogueState!.Phase))}; {ReturnParts.Differs(states)}");
            await Task.Delay(5);
        }
    }

    private static async Task Lost(Lobby gone, params Lobby[] rest)
    {
        int id = gone.MyId;
        ReturnParts.Cut(gone);
        await Until(() => rest.All(l => l.RogueState!.IsLeft(id) && l.State.People.All(p => p.Id != id)), "the others know");
    }

    /// <summary>The same player at the same computer: the lobby object is a new one, the place is the kept one.</summary>
    private async Task<Lobby> Back(Lobby host, Lobby gone, KeptPlace? place = null)
    {
        var kept = place ?? ((GuestLobby)gone).Kept;
        Assert.NotNull(kept);
        var back = (GuestLobby)await Join((HostLobby)host, kept!.Player, back: kept);
        Assert.True(back.IsBack);
        await Until(() => Events(back).OfType<LobbyEvent.RogueReturned>().Count() == 1, "the run is there again");
        return back;
    }

    /// <summary>Those who have a seat in the fight that is on end it as won.</summary>
    private async Task Fight(Lobby[] seated, Dictionary<Lobby, int> had, int? fled = null)
    {
        await PastThePage.IfThere(seated);
        foreach (var l in seated)
        {
            await Until(() => Fights(l) > had.GetValueOrDefault(l), $"the fight starts at {l.Me.Name}; {string.Join(" | ", Events(l).TakeLast(6).Select(e => e is LobbyEvent.Closed c ? c.Why : e.GetType().Name))}; {l.RogueState!.Phase} {l.RogueState.FightingAt}", 5);
            had[l] = had.GetValueOrDefault(l) + 1;
            Events(l).OfType<LobbyEvent.RogueFightStarting>().Last().Session.Dispose();
        }
        foreach (var l in seated)
        {
            WizardView Gone(int id) => Events(l).OfType<LobbyEvent.RogueFightStarting>().Last().Session.View.Wizards.First(w => w.Seat == new Seat(0, id));
            l.RogueDone(fled is { } f ? Won with { Fleers = new[] { Gone(f) } } : Won);
        }
    }

    /// <summary>Everybody walks on: one room, with its fights and its leaving; a cleared floor is left too.</summary>
    private async Task Step(Lobby[] all)
    {
        await Same(all, "before a step");
        if (all[0].RogueState!.Phase == RoguePhase.FloorCleared)
        {
            foreach (var l in all) l.NextFloor();
            await Same(all, "the next floor", RoguePhase.Choosing);
            return;
        }
        var had = all.ToDictionary(l => l, Fights);
        int room = all[0].RogueState!.LegalNodes()[0].Id;
        foreach (var l in all) l.VotePath(room);
        await Until(() => all.All(l => l.RogueState!.Phase != RoguePhase.Choosing), "the party is in the room");
        while (all[0].RogueState!.Phase is RoguePhase.Fighting or RoguePhase.BeforeFight)
        {
            await Fight(all, had);
            await Until(() => all.All(l => l.RogueState!.Phase != RoguePhase.Fighting), "the fight is over");
        }
        if (all[0].RogueState!.Phase == RoguePhase.AtNode) await Leave(all);
        await Same(all, "after a step");
    }

    private static async Task Leave(Lobby[] all)
    {
        await Same(all, "in the room", RoguePhase.AtNode);
        foreach (var l in all) l.LeaveNode();
        await Same(all, "the room is left", RoguePhase.Choosing);
    }

    // ---- playing a fight ----

    /// <summary>Plays the fight that is on at this computer to its end there: with everybody else's, or until its own player flees on their turn number <paramref name="fleeAt"/>.</summary>
    private Task<DuelStep.DuelOver> Play(Lobby l, int fight, int fleeAt = 0)
    {
        var session = Events(l).OfType<LobbyEvent.RogueFightStarting>().ElementAt(fight - 1).Session;
        return Task.Factory.StartNew(() =>
        {
            DuelStep.DuelOver? over = null;
            int turns = 0;
            new AutoPlayer(session, AutoPlayer.Policy.Sensible, 5 + l.MyId).Run(TimeSpan.FromSeconds(60), step =>
            {
                if (step is DuelStep.ChoosePrompt && ++turns == fleeAt) session.Flee();
                if (step is DuelStep.DuelOver end) over = end;
            });
            return over ?? throw new TimeoutException($"{l.Me.Name}: the duel did not end.");
        }, TaskCreationOptions.LongRunning);
    }

    private async Task<Lobby[]> InAFight(int players, Func<string, Run> runOf)
    {
        var all = await Start(players, runOf);
        await Vote(all);
        await PastThePage.IfThere(all);
        await Until(() => all.All(l => Fights(l) == 1), "the fight");
        return all;
    }

    private static async Task Vote(Lobby[] all)
    {
        await Same(all, "before the vote", RoguePhase.Choosing);
        int room = all[0].RogueState!.LegalNodes()[0].Id;
        foreach (var l in all) l.VotePath(room);
        await Until(() => all.All(l => l.RogueState!.Phase != RoguePhase.Choosing), "the road vote ends");
    }

    private static Run Strong(string school, EventKind kind) => First(school, kind) with { Health = 60, Mana = 9 };

    /// <summary>One flees on their first turn, the others win: nobody waits for ever, who fled has their wounds and nothing else, and the party goes on together.</summary>
    [Theory]
    [InlineData(2, 1)]
    [InlineData(2, 0)]
    [InlineData(3, 2)]
    [InlineData(4, 0)]
    public async Task One_flees_and_the_others_win(int players, int fleer)
    {
        var all = await InAFight(players, s => Strong(s, EventKind.Duel));
        int id = all[fleer].MyId, room = all[0].RogueState!.FightingAt!.Id;
        var before = all[0].RogueState!.RunOf(id);
        var plays = all.Select((l, i) => Play(l, 1, i == fleer ? 1 : 0)).ToArray();
        var fled = await plays[fleer];
        Assert.True(fled.Fled);
        all[fleer].RogueDone(fled);
        for (int i = 0; i < all.Length; i++) if (i != fleer) { var over = await plays[i]; Assert.Equal(0, over.Winner); all[i].RogueDone(over); }
        await Same(all, "after the fight", RoguePhase.Choosing);
        foreach (var l in all)
        {
            var run = all[0].RogueState!.RunOf(l.MyId);
            Assert.Contains(room, run.Done);
            Assert.Equal(l.MyId != id, run.Xp > before.Xp);
            Assert.Equal(l.MyId != id, run.Gold > before.Gold);                                      // CONTROL: the others are paid
            Assert.Equal(l.MyId != id, l.RogueState!.ViewFor(l.MyId).Rewards.Count > 0);
            Assert.Equal(l.MyId == id ? 0 : 1, run.Score.Fights);
        }
        Assert.Equal(fled.After.Wizards.Single(w => w.Seat == new Seat(0, fleer)).Health, all[0].RogueState!.RunOf(id).Health);
        await Vote(all);
    }

    /// <summary>[update 0.8.4.4] A fight won as a shape: the run keeps the health of the wizard, whatever the shape had.</summary>
    [Fact]
    public async Task A_shape_at_the_end_is_not_the_wizard()
    {
        var all = await InAFight(2, s => Strong(s, EventKind.Duel) with { Health = 700 });
        var plays = all.Select(l => Play(l, 1, 0)).ToArray();
        for (int i = 0; i < all.Length; i++)
        {
            var over = await plays[i];
            all[i].RogueDone(over with { After = over.After with { Wizards = over.After.Wizards.Select(w => w.Seat == new Seat(0, 1) ? w with { Health = 333, OwnHealth = 44 } : w).ToArray() } });
        }
        await Same(all, "after the fight", RoguePhase.Choosing);
        Assert.InRange(all[0].RogueState!.RunOf(all[1].MyId).Health, 44, 200);      // a level-up may add some
    }

    /// <summary>Everybody flees: the party keeps its wounds, nobody is paid, the room is done, and the run goes on. One of them flees first, the others after a turn more.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task All_flee(int players)
    {
        var all = await InAFight(players, s => Strong(s, EventKind.Duel));
        var before = all.Select(l => all[0].RogueState!.RunOf(l.MyId)).ToArray();
        int room = all[0].RogueState!.FightingAt!.Id;
        var overs = await Task.WhenAll(all.Select(l => Play(l, 1, 1)));
        for (int i = 0; i < all.Length; i++) { Assert.True(overs[i].Fled); all[i].RogueDone(overs[i]); }
        await Same(all, "after the fight", RoguePhase.Choosing);
        for (int i = 0; i < all.Length; i++)
        {
            var run = all[0].RogueState!.RunOf(i);
            Assert.Equal((before[i].Xp, before[i].Gold, 0), (run.Xp, run.Gold, run.Score.Fights));
            Assert.Equal((60, room), (run.Health, run.At));
            Assert.Empty(all[i].RogueState!.ViewFor(i).Rewards);
        }
        await Vote(all);
    }

    /// <summary>A boss that was fled or fought to a draw stays on the map: the same room is the only way on, with new dice, and nobody is paid.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_boss_stays_on_the_map(bool draw)
    {
        var all = await InAFight(2, s => BeforeTheBoss(s, 1) with { Health = 70 });
        int boss = all[0].RogueState!.FightingAt!.Id, seed = all[0].RogueState!.FightPlan().Plan.Seed;
        var overs = await Task.WhenAll(all.Select(l => Play(l, 1, 1)));
        for (int i = 0; i < 2; i++) all[i].RogueDone(draw ? new DuelStep.DuelOver(null, 100, false) { Before = overs[i].Before, After = overs[i].After } : overs[i]);
        await Same(all, "after the fight", RoguePhase.Choosing);
        Assert.Equal(boss, Assert.Single(all[0].RogueState!.LegalNodes()).Id);
        Assert.All(all, l => Assert.Equal((70, 0), (all[0].RogueState!.RunOf(l.MyId).Health, all[0].RogueState!.RunOf(l.MyId).Score.Bosses)));
        await Vote(all);
        Assert.Equal(RoguePhase.Fighting, all[0].RogueState!.Phase);
        Assert.NotEqual(seed, all[0].RogueState!.FightPlan().Plan.Seed);
    }

    /// <summary>The others beat the boss that Ben fled: the floor is cleared for all, but the boss's pay and score are theirs alone.</summary>
    [Fact]
    public async Task The_others_beat_the_boss()
    {
        var all = await InAFight(3, s => BeforeTheBoss(s, 1));
        all[1].RogueDone(await Play(all[1], 1, 1));
        var had = all.ToDictionary(l => l, _ => 0);
        await Fight(new[] { all[0], all[2] }, had, fled: 1);
        await Same(all, "the boss is down", RoguePhase.FloorCleared);
        Assert.Equal(new[] { 1, 0, 1 }, all.Select(l => all[0].RogueState!.RunOf(l.MyId).Score.Bosses));
        Assert.Empty(all[1].RogueState!.ViewFor(1).Rewards);
        Assert.NotEmpty(all[2].RogueState!.ViewFor(2).Rewards);
        foreach (var l in all) l.NextFloor();
        await Same(all, "the next floor", RoguePhase.Choosing);
        await Vote(all);
    }

    /// <summary>A dungeon: Ben flees its first fight, stands in the second and the third again, and gets their XP but no prize.</summary>
    [Fact]
    public async Task A_dungeon_fight_is_fled()
    {
        var all = await InAFight(2, s => Strong(s, EventKind.Dungeon));
        all[1].RogueDone(await Play(all[1], 1, 1));
        var had = all.ToDictionary(l => l, _ => 0);
        await Fight(new[] { all[0] }, had, fled: 1);
        had[all[1]] = 1;
        await PastThePage.IfThere(all);
        await Until(() => all.All(l => Fights(l) == 2), "both are in the second fight");
        long xp = all[0].RogueState!.RunOf(1).Xp;
        await Fight(all, had);
        await Fight(all, had);
        await Same(all, "the prize", RoguePhase.AtNode);
        Assert.Null(all[1].RogueState!.ViewFor(1).DungeonPrize);
        Assert.NotNull(all[0].RogueState!.ViewFor(0).DungeonPrize);
        Assert.True(all[0].RogueState!.RunOf(1).Xp > xp);
        Assert.Equal((1, 0), (all[0].RogueState!.RunOf(0).Score.Fights, all[0].RogueState!.RunOf(1).Score.Fights));
        await Leave(all);
        await Vote(all);
    }

    /// <summary>The whole party flees a dungeon's second fight: the dungeon is over, without its prize, as alone.</summary>
    [Fact]
    public async Task A_dungeon_is_fled()
    {
        var all = await InAFight(2, s => Strong(s, EventKind.Dungeon));
        await Fight(all, all.ToDictionary(l => l, _ => 0));
        await PastThePage.IfThere(all);
        await Until(() => all.All(l => Fights(l) == 2), "the second fight");
        foreach (var over in (await Task.WhenAll(all.Select(l => Play(l, 2, 1)))).Zip(all)) over.Second.RogueDone(over.First);
        await Same(all, "after the dungeon", RoguePhase.Choosing);
        Assert.All(all, l => Assert.Equal(0, all[0].RogueState!.RunOf(l.MyId).Score.Fights));
        await Vote(all);
    }

    /// <summary>Who fled is not safe: when the others then lose the fight, the run is over for all, or one could always go first and no run would ever end.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task The_others_fall(int fleer)
    {
        var all = await InAFight(2, s => Strong(s, EventKind.Duel));
        all[fleer].RogueDone(await Play(all[fleer], 1, 1));
        Events(all[1 - fleer]).OfType<LobbyEvent.RogueFightStarting>().Last().Session.Dispose();
        all[1 - fleer].RogueDone(new DuelStep.DuelOver(1, 9, false) { Before = null!, After = null! });
        await Same(all, "the party fell", RoguePhase.Over);
        Assert.True(all[fleer].RogueState!.Fell);
    }

    /// <summary>The host fled, and then the line of the last one who fought is lost: the fight waits for him a while, then nobody is in it any more, so the party fled it. He comes back and goes on with them.</summary>
    [Fact]
    public async Task The_last_one_in_the_fight_is_lost()
    {
        var all = await InAFight(2, s => Strong(s, EventKind.Duel));
        all[0].RogueDone(await Play(all[0], 1, 1));
        Assert.Equal(RoguePhase.Fighting, all[0].RogueState!.Phase);
        ((HostLobby)all[0]).FightWaits = TimeSpan.FromMilliseconds(300);
        await Lost(all[1], all[0]);
        Assert.Equal(RoguePhase.Fighting, all[0].RogueState!.Phase);
        await Until(() => all[0].RogueState!.Phase == RoguePhase.Choosing, "the fight is over");
        all[1] = await Back(all[0], all[1]);
        await Same(all, "he is back", RoguePhase.Choosing);
        await Vote(all);
    }

    /// <summary>Ben flees, loses his line, comes back while Hosty and Cy still fight, and hears the end; then a resumed run is the same at all three.</summary>
    [Fact]
    public async Task Who_fled_comes_back_during_the_fight()
    {
        var all = await InAFight(3, s => Strong(s, EventKind.Duel));
        all[1].RogueDone(await Play(all[1], 1, 1));
        await Until(() => Events(all[1]).OfType<LobbyEvent.Watching>().Any(), "he watches the rest");
        await Lost(all[1], all[0], all[2]);
        all[1] = await Back(all[0], all[1]);
        await Same(all, "in the fight", RoguePhase.Fighting);
        await Fight(new[] { all[0], all[2] }, all.ToDictionary(l => l, _ => 0), fled: 1);
        await Same(all, "after the fight", RoguePhase.Choosing);
        await Step(all);
        string runs = string.Join("|", all.Select(l => System.Text.Json.JsonSerializer.Serialize(all[0].RogueState!.RunOf(l.MyId))));
        foreach (var l in all) l.Dispose();
        all = await Start(3, resume: true);
        await Same(all, "resumed", RoguePhase.Choosing);
        Assert.Equal(runs, string.Join("|", all.Select(l => System.Text.Json.JsonSerializer.Serialize(all[0].RogueState!.RunOf(l.MyId)))));
    }

    /// <summary>The others are quicker: their fight has ended when Ben still reads that he fled. He hears the end when he is done.</summary>
    [Fact]
    public async Task Who_fled_is_late()
    {
        var all = await InAFight(2, s => Strong(s, EventKind.Duel));
        var mine = Play(all[0], 1);
        var fled = await Play(all[1], 1, 1);
        all[0].RogueDone(await mine);
        await Until(() => all[0].RogueState!.Phase == RoguePhase.Choosing, "the host is on the map");
        Assert.Equal(RoguePhase.Fighting, all[1].RogueState!.Phase);
        all[1].RogueDone(fled);
        await Same(all, "he is there too", RoguePhase.Choosing);
        await Vote(all);
    }

    /// <summary>What a guest says about a fight is looked at: nobody ends the fight of a host who is in it, and numbers no wizard can have are cut.</summary>
    [Fact]
    public async Task A_false_report()
    {
        var all = await InAFight(3, s => Strong(s, EventKind.Duel));
        void Say(Lobby l, object said) { var line = typeof(GuestLobby).GetField("_line", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(l)!; line.GetType().GetMethod("Send")!.Invoke(line, new[] { said }); }
        NetMessage.RogueFight Report(int run) => new(run, true, new Dictionary<int, int> { [0] = 999999, [2] = 999999, [77] = 5 }, new Dictionary<int, int> { [2] = -5 }, false) { Fled = new[] { 77 } };
        Say(all[1], Report(all[0].RogueState!.Run));
        Say(all[1], Report(all[0].RogueState!.Run + 5));
        await Task.Delay(200);
        Assert.Equal(RoguePhase.Fighting, all[0].RogueState!.Phase);
        all[0].RogueDone(await Play(all[0], 1, 1));                       // now what Ben saw counts
        await Until(() => all[0].RogueState!.Phase == RoguePhase.Choosing, "ended");
        var cy = all[0].RogueState!.RunOf(2);
        Assert.InRange(cy.Health, 1, RunGear.MaxHealth(cy));
        Assert.InRange(RunGear.ManaOf(cy, Pack), 0, RunGear.MaxMana(cy, Pack));
    }

    /// <summary>[user 2026-12-21] What a solo player does in the backpack and the deck editor on the map: a piece is sold, an item card is taken out of the deck, the deck is cleared, the stars go. It travels, for this player only.</summary>
    [Fact]
    public async Task The_backpack_on_the_map()
    {
        var piece = Pack.Gear.First(g => RunGear.IsReal(g) && RunGear.FitsSchool(g, "ice") && g.ItemCards.Count > 0 && g.Level <= 50);
        var bag = Pack.Gear.First(g => RunGear.IsReal(g) && g.Id != piece.Id).Id;
        var all = await Start(3, s => First(s, EventKind.Duel) with { Level = 50, GearWorn = new[] { piece.Id }, GearBag = new[] { bag }, NewCardIds = new[] { "x" } });
        Run Ben() => all[0].RogueState!.RunOf(1);
        var was = Ben();
        var others = System.Text.Json.JsonSerializer.Serialize(all[0].RogueState!.RunOf(2));
        all[1].SellGear(bag);
        await Until(() => Ben().GearBag.Count == 0, "the piece is sold");
        Assert.Equal(was.Gold + Bazaar.GearSellPrice(RunGear.Price(Pack.GearById(bag))), Ben().Gold);
        all[1].EditRun(Ben(), Runs.ClearNewCards(Runs.ClearDeck(Ben(), Pack)));
        await Until(() => Ben().NewCardIds.Count == 0, "the stars are gone");
        Assert.True(Runs.DeckIsEmpty(Ben(), Pack));
        Assert.NotEmpty(Ben().ItemCardsOff);
        all[1].PickReward(RogueChoiceKind.ItemCards, "nonsense|card\n" + Ben().ItemCardsOff[0] + "\n" + Ben().ItemCardsOff[0]);        // only cards of the worn gear, each once
        all[1].SellWorn(piece.Id);
        await Until(() => Ben().GearWorn.Count == 0, "the worn piece is sold");
        Assert.Equal(others, System.Text.Json.JsonSerializer.Serialize(all[0].RogueState!.RunOf(2)));                                    // CONTROL
        await Lost(all[1], all[0], all[2]);
        all[1] = await Back(all[0], all[1]);
        await Same(all, "after a return", RoguePhase.Choosing);
    }

    /// <summary>[user 2026-12-22] A worn piece is sold and the best one of the bag takes its place. "Equip new gear" is a setting of one computer, so what it says travels with the sale.</summary>
    [Fact]
    public async Task Selling_a_worn_piece_puts_on_the_best_of_the_bag_on_every_computer()
    {
        var hats = Pack.Gear.Where(g => RunGear.IsReal(g) && g.Slot == "hat" && RunGear.FitsSchool(g, "ice") && g.Level <= 50).OrderBy(g => g.Level).ToArray();
        var (low, mid, worn) = (hats[0], hats.First(g => g.Level > hats[0].Level), hats[^1]);
        var all = await Start(3, s => First(s, EventKind.Duel) with { Level = 50, GearWorn = new[] { worn.Id }, GearBag = new[] { low.Id, mid.Id } });
        Run Ben(Lobby l) => l.RogueState!.RunOf(1);
        int gold = Ben(all[0]).Gold;
        all[1].SellWorn(worn.Id, equip: true);
        await Until(() => all.All(l => Ben(l).Gold > gold), "sold on all three");
        Assert.All(all, l => Assert.Equal((mid.Id, low.Id), (Ben(l).GearWorn.Single(), Ben(l).GearBag.Single())));
        Assert.Equal($"You sold {worn.Name} for {Bazaar.GearSellPrice(RunGear.Price(worn))} gold and put on {mid.Name}.", all[1].RogueState!.ViewFor(1).Said);
        // CONTROL: with the setting off the slot stays empty, everywhere.
        all[1].SellWorn(mid.Id);
        await Until(() => all.All(l => Ben(l).GearWorn.Count == 0), "off on all three");
        Assert.All(all, l => Assert.Equal(low.Id, Ben(l).GearBag.Single()));
        await Same(all, "after both sales", RoguePhase.Choosing);
    }
}
