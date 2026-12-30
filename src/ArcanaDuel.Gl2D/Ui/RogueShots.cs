using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The pages of a roguelike run with others (0.8.4.3, E9, P5c) for <c>--shot</c> and the render tests: the lobby page, the competitive waits, boons, votes and standings, the co-op party
/// map and node pages. The same names and states as the WPF <c>RogueShots</c>. Every view is made by Play (a <see cref="ContestSession"/>, a <see cref="RogueSession"/>), never drawn by hand;
/// only a knocked-out wizard is set on a co-op view with <c>with</c>.</summary>
internal static class RogueShots
{
    private static readonly (int Id, string Person, string? School)[] Field =
    {
        (0, "RoosterCat", "fire"), (1, "Ben", "storm"), (2, "Cleo", "ice"), (3, "Odo", "myth"), (4, "Wren", "life"),
    };

    /// <summary>The competitive contest at a stage: 0 = running (scores on the board), 1 = at the gate (two have arrived), 2 = boons being awarded, 3 = over.</summary>
    internal static (ContestSession Contest, int Me) Contest(int stage, int me = 0)
    {
        var pack = SampleContent.StarterPack;
        var c = ContestSession.StartContest(1, 4242, pack, Field, 0);
        var scores = new[] { new PlayerScore(5, 3, 0, 0), new PlayerScore(7, 0, 0, 0), new PlayerScore(4, 3, 0, 0), new PlayerScore(6, 0, 0, 0), new PlayerScore(3, 0, 0, 0) };
        for (int i = 0; i < Field.Length; i++)
        {
            var run = c.RunOf(Field[i].Id);
            run = RunEvents.Finished(run, Runs.NextNodes(run)[0]);
            if (stage == 1) { if (i < 2) c.ReportProgress(Field[i].Id, 0, scores[i], run); else c.ReportProgress(Field[i].Id, -1, scores[i], run); }
            else c.ReportProgress(Field[i].Id, stage == 0 ? -1 : 0, scores[i], run, runOver: stage == 3);
        }
        if (stage == 2)
        {
            var pairing = c.OpenRound()!;
            foreach (var d in pairing.Duels) c.RecordDuel(d.A, d.B);
            if (pairing.OddOneOut is not null) c.RecordOdd(true);
        }
        return (c, me);
    }

    /// <summary>The player of the stage-2 contest who owes the most decisions (a pick and a vote), so the picture shows both.</summary>
    internal static int Chooser(ContestSession c) => Field.Select(f => f.Id).OrderByDescending(id => c.ViewFor(id).Decisions.Count).First();

    /// <summary>Task 7.1: the run with a card in all three piles (main deck, treasure cards, one free copy) and two cards more in the collection.</summary>
    internal static RogueRun Selling(RogueRun run, ContentPack pack)
    {
        var spell = run.Deck!.Cards.First(c => c.Copies >= 2 && pack.Spell(c.SpellId).Level is not null).SpellId;
        var more = pack.Spells.Where(s => s.Level is not null && s.GoesInDecks && s.VersionOf is null && s.SchoolId == run.School && run.Deck.Cards.All(c => c.SpellId != s.Id)).Take(2);
        var owned = more.ToDictionary(s => s.Id, _ => 2);
        owned[spell] = DeckRules.Copies(run.Deck, spell, false) + 2;
        return run with { Deck = run.Deck with { SideCards = new[] { new DeckCard(spell, 1) } }, Collection = owned };
    }

    /// <summary>[task 7.6] The page of a wizard whose own run has ended, in a field of <paramref name="players"/>: with the duels of a round being fought now, or between two rounds. In a field of eight one wizard is away.</summary>
    internal static RogueBoardPage Spectator(int players, bool fighting, Lobby lobby)
    {
        var field = Field.Concat(new[] { (5, "Mabel", (string?)"death"), (6, "Quill", "balance"), (7, "Tobias", "storm") }).Take(players).ToArray();
        var c = ContestSession.StartContest(1, 4242, SampleContent.StarterPack, field, 0);
        foreach (var (id, _, _) in field)
        {
            var run = RunEvents.Finished(c.RunOf(id), Runs.NextNodes(c.RunOf(id))[0]) with { Score = new PlayerScore(Fights: 3 + id) };
            c.ReportProgress(id, id > 0 && fighting ? 0 : -1, run.Score, run, runOver: id == 0);
        }
        if (players == 8) c.SetLeft(7, true);
        var live = new List<LiveDuel>();
        if (fighting && c.OpenRound() is { } pair)
            foreach (int id in pair.Duels.Select(d => Math.Min(d.A, d.B)).Concat(pair.OddOneOut is { } odd ? new[] { odd } : Array.Empty<int>())) live.Add(new LiveDuel(live.Count + 1, Replay.TitleOf(c.PvPPlanFor(id))));
        var view = c.ViewFor(0);
        return RogueScreens.Spectator(view, 0, lobby, lobby.State with { Live = live }, "Your run is over", RunBankText.FellAlone, RunBankText.Ended(view.Me, 85, 0), players == 5 ? "Ben won the duel you watched." : null, () => { });
    }

    /// <summary>The player of the pictures of a paid floor, after it.</summary>
    private static readonly Player Paid = new("RoosterCat", default, Array.Empty<DuelRecord>()) { RunPoints = 125 };

    internal static RogueView CoopView()
    {
        var pack = SampleContent.StarterPack;
        var s = RogueSession.StartCoop(1, 4242, pack, new[] { (0, "RoosterCat", (string?)"fire"), (1, "Ben", "storm"), (2, "Cleo", "ice") }, 0);
        var view = s.ViewFor(0);
        return view with { Party = view.Party.Select(m => m.Id == 2 ? m with { Down = true, Health = 0 } : m.Id == 1 ? m with { Health = m.MaxHealth / 2 } : m).ToArray() };
    }

    private static readonly KeptPlace Place = new() { Address = "25.12.34.56", Run = 1, Secret = new string('a', 32), Host = "Zed", Player = "RoosterCat" };

    /// <summary>[task 7.7] The page of a lost line after some tries that did not work.</summary>
    private static ReturnTries Failed(string why, int times, bool isOver)
    {
        var tries = new ReturnTries(Place, false, DateTime.UtcNow);
        for (int i = 0; i < times; i++) { tries.Begin(DateTime.UtcNow); tries.Failed(why, isOver, DateTime.UtcNow); }
        return tries;
    }

    /// <summary>[P1] The co-op view while the party votes: each (player, row-1 room index) vote is cast on the Play session, so the markers come from the real vote table (a room the first row lacks is clamped to its last).</summary>
    internal static RogueView CoopVoteView(params (int Player, int Room)[] votes)
    {
        var s = RogueSession.StartCoop(1, 4242, SampleContent.StarterPack, new[] { (0, "RoosterCat", (string?)"fire"), (1, "Ben", "storm"), (2, "Cleo", "ice") }, 0);
        var legal = s.LegalNodes();
        foreach (var (player, room) in votes) s.VotePath(player, legal[Math.Min(room, legal.Count - 1)].Id);
        return s.ViewFor(0);
    }

    private static CoopNodeState Remembered(RogueView view)
    {
        var state = new CoopNodeState { PackKind = view.DungeonPrize?.Packs[0].Kind };
        state.Remember(view);
        return state;
    }

    /// <summary>[task 7.9] The rooms with something to choose, and the pages before a fight: name, view, the run's pack.</summary>
    internal static IEnumerable<(string Name, RogueView View, ContentPack Pack)> Rooms(RogueView coop, ContentPack pooled)
    {
        RogueRun Of(string school) => Runs.New(7, school, 2, pooled) with { Level = 25, Health = 900, Gold = 900 };
        var me = Of("fire");
        var view = coop with { Me = me, Party = coop.Party.Select(m => m with { Level = 25 }).ToArray(), Phase = RoguePhase.AtNode };
        MapNode Room(EventKind kind) => new(40, 5, 2, kind, 25, Array.Empty<int>());
        var prize = view with { NodeKind = EventKind.Dungeon, Node = Room(EventKind.Dungeon), DungeonPrize = RunEvents.DungeonRewards(me, Room(EventKind.Dungeon), pooled) };
        yield return ("dungeon-prize", prize, pooled);
        yield return ("dungeon-prize-taken", prize with { Took = prize.DungeonPrize!.GearPicks.Select(l => l[0]).Append("pack:" + prize.DungeonPrize.Packs[0].Kind).ToArray() }, pooled);
        yield return ("dungeon-fled", prize with { DungeonPrize = null }, pooled);
        var chest = RunEvents.Chest(me, Room(EventKind.Treasure), pooled);
        yield return ("chest", view with { NodeKind = EventKind.Treasure, Node = Room(EventKind.Treasure), Chest = chest }, pooled);
        var story = view with { NodeKind = EventKind.Mystery, Node = Room(EventKind.Mystery), Story = Stories.All[0], StorySeed = 1 };
        yield return ("story", story, pooled);
        yield return ("story-chosen", story with { Took = new[] { RogueView.StoryTook + "1" }, StoryTaken = new StoryResult(new StepResult(me, false, false), Stories.All[0].Choices[1].Result, Array.Empty<ArcanaDuel.Core.Spell>()) }, pooled);
        yield return ("campfire", view with { Me = me with { Health = 300, Bottles = 4, FullBottles = 1 }, NodeKind = EventKind.Campfire, Node = Room(EventKind.Campfire), Done = new[] { 1 } }, pooled);

        CoopPlayer[] Side(int players) => new[] { "fire", "storm", "ice", "life" }.Take(players).Select(s => new CoopPlayer(Of(s), s)).ToArray();
        RogueView Before(int players, MapNode room, RunDuelPlan plan, int fight, MysteryOutcome? rolled) => view with
        {
            Party = view.Party.Append(new RogueMember(3, "Zed the Unbreakable", "life", 25, 900, 1000, 40, false, false, 60, 90) { Badge = "Notorious Noisemaker" }).Take(players).ToArray(),
            Phase = RoguePhase.BeforeFight, Done = new[] { 1 }, Ahead = new FightAhead(plan, room, fight, rolled),
        };
        foreach (var (name, players, rolled) in new[]
        {
            ("before-ambush", 4, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 4 }), ("before-team", 2, new MysteryOutcome(MysteryKind.Team) { TeamSize = 4 }), ("before-miniboss", 3, new MysteryOutcome(MysteryKind.Miniboss)),
        })
            yield return (name, Before(players, Room(EventKind.Mystery), RunCoop.CoopForMystery(Side(players), Room(EventKind.Mystery), pooled, rolled), 0, rolled), pooled);
        foreach (int fight in new[] { 1, 3 })
            yield return ($"before-dungeon-{fight}", Before(4, Room(EventKind.Dungeon), RunCoop.CoopDungeonFight(Side(4), Room(EventKind.Dungeon), pooled, fight - 1), fight, null) with { Done = fight == 3 ? new[] { 0, 1 } : new[] { 1 } }, pooled);
    }

    /// <summary>The map as the router shows it in a run with others: the wizard's numbers, the scoreboard and boon (competitive) or the party (co-op) under them.</summary>
    internal static RunMapPage MapWith(RogueRun run, RogueView view, int myId, bool competitive) =>
        new(run, PlaySpeed.Normal, SampleContent.StarterPack, false, false, false,
            competitive ? () => RogueScreens.CompetitiveSide(view, myId) : () => RogueScreens.Party(view, myId, 262),
            competitive ? null : new BackpackPopup.Party(_ => { }, _ => { })) { Online = RunWords.OnlineSave(!competitive, host: true), Others = () => (view, myId) };

    /// <summary>The pages, built lazily: each is drawn by the caller before the next is built (a lobby changes between two of them). <paramref name="addresses"/> are the lobby pages' fixed ones.</summary>
    public static IEnumerable<(string Name, Element Page)> Pages(IReadOnlyList<LocalAddress> addresses, Func<ContentPack, DuelChoices, HostLobby> openHost)
    {
        var pack = SampleContent.StarterPack;
        var choices = new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating, Level = 60 };

        // the lobby page: alone (one wizard: a competitive run cannot start), then with two guests for each mode
        using (var alone = HostLobby.Alone(pack, "RoosterCat", choices, out _)!)
        {
            alone.GoTo(LobbyStep.Roguelike);
            yield return ("rogue-lobby-alone-competitive", new RogueLobbyScreen(alone, () => addresses));
            alone.SetRoguelike(RoguelikeMode.Coop);
            yield return ("rogue-lobby-alone-coop", new RogueLobbyScreen(alone, () => addresses));
        }
        using (var host = openHost(pack, choices))
        {
            host.GoTo(LobbyStep.Roguelike);
            using var ben = Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", "Ben", "storm")).Result.Lobby!;
            using var cleo = Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", "Cleo", "ice")).Result.Lobby!;
            for (int i = 0; i < 300 && !(host.State.People.Count == 3 && ben.State.People.Count == 3 && ben.State.Roguelike is not null); i++) Thread.Sleep(10);
            yield return ("rogue-lobby-host-competitive", new RogueLobbyScreen(host, () => addresses));
            yield return ("rogue-lobby-guest-competitive", new RogueLobbyScreen(ben, () => addresses));
            host.SetRoguelike(RoguelikeMode.Coop);
            for (int i = 0; i < 300 && ben.State.Roguelike != RoguelikeMode.Coop; i++) Thread.Sleep(10);
            yield return ("rogue-lobby-host-coop", new RogueLobbyScreen(host, () => addresses));
        }

        // [task 7.8] the start floor and the upgrades: a floor closed by friends with long names and everything bought, a friend's page, no points, somebody who sits out
        using (var host = openHost(pack, choices))
        {
            host.SetReached(5);
            host.GoTo(LobbyStep.Roguelike);
            host.SetRoguelike(RoguelikeMode.Coop);
            var friends = new List<GuestLobby>();
            try
            {
                foreach (var (name, school, reached) in new[] { ("Bartholomew-Bold", "storm", 4), ("Wilhelmina-Moon1", "ice", 3), ("Marguerite-Marsh", "death", 3), ("Dan", "myth", 5), ("Eve", "life", 5), ("Flo", "balance", 5), ("Gus", "fire", 5) })
                {
                    friends.Add(Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", name, school, reached: reached)).Result.Lobby!);
                    for (int i = 0; i < 300 && host.State.People.Count < friends.Count + 1; i++) Thread.Sleep(10);
                }
                RogueLobbyScreen Lobby(Lobby of, int points, int stash, RunUpgrades take)
                {
                    if (of == host) of.SetUpgrades(take);
                    return new RogueLobbyScreen(of, () => addresses, purse: (points, stash));
                }
                // What a guest takes goes to the host and comes back in every later state. It is taken before the change the loops wait for, so nothing old is on its way when a guest's page is drawn.
                friends[0].SetUpgrades(new RunUpgrades(true));
                for (int i = 0; i < 300 && host.State.People.All(p => p.Take is null); i++) Thread.Sleep(10);
                host.SetStartFloor(3);
                for (int i = 0; i < 300 && !friends.All(f => f.State.StartFloor == 3 && f.State.People.Count == 8); i++) Thread.Sleep(10);
                yield return ("rogue-lobby-floor-coop-host-all-bought", Lobby(host, 1235, 12500, new RunUpgrades(true, true, 300)));
                yield return ("rogue-lobby-floor-coop-guest", Lobby(friends[0], 235, 900, new RunUpgrades(true)));
                yield return ("rogue-lobby-floor-no-points", Lobby(friends[1], 0, 0, new RunUpgrades()));
                yield return ("rogue-lobby-floor-sits-out", Lobby(friends[6], 0, 0, new RunUpgrades()));
                host.SetRoguelike(RoguelikeMode.Competitive);
                for (int i = 0; i < 300 && !friends.All(f => f.State.Roguelike == RoguelikeMode.Competitive); i++) Thread.Sleep(10);
                yield return ("rogue-lobby-floor-competitive-host-all-bought", Lobby(host, 1235, 12500, new RunUpgrades(true, true, 300)));
                yield return ("rogue-lobby-floor-competitive-guest", Lobby(friends[0], 235, 900, new RunUpgrades(true)));
            }
            finally { foreach (var f in friends) f.Dispose(); }
        }

        // competitive
        var (running, _) = Contest(0);
        var (gate, _) = Contest(1);
        var (award, _) = Contest(2);
        var (over, _) = Contest(3);
        var boonRun = running.ViewFor(0) with { MyBoon = Boons.All.First(b => b.Kind == BoonKind.Good) };
        yield return ("rogue-comp-map", MapWith(running.ViewFor(0).Me, boonRun, 0, competitive: true));
        yield return ("rogue-comp-wait-gate", RogueScreens.Wait(gate.ViewFor(0), 0, "Waiting at the PvP round", "The round starts when every wizard is here."));
        yield return ("rogue-comp-wait-gate-late", RogueScreens.Wait(gate.ViewFor(3), 3, "Waiting at the PvP round", "The round starts when every wizard is here."));
        int chooser = Chooser(award);
        yield return ("rogue-comp-boons", RogueScreens.BoonAward(award.ViewFor(chooser), chooser, (_, _, _) => { }));
        int idle = Field.Select(f => f.Id).FirstOrDefault(id => award.ViewFor(id).Decisions.Count == 0, -1);
        yield return ("rogue-comp-boons-nothing", RogueScreens.BoonAward(award.ViewFor(idle >= 0 ? idle : 0), idle >= 0 ? idle : 0, (_, _, _) => { }));
        yield return ("rogue-comp-standings", RogueScreens.Standings(over.ViewFor(0), 0, () => { }, RunBankText.Ended(over.ViewFor(0).Me with { Score = new PlayerScore(Fights: 5) }, 85, 0)));
        using (var watched = HostLobby.Alone(pack, "RoosterCat", choices, out _)!)
        {
            yield return ("rogue-comp-spectator-none", Spectator(4, false, watched));
            yield return ("rogue-comp-spectator-two", Spectator(5, true, watched));
            yield return ("rogue-comp-spectator-eight", Spectator(8, true, watched));
        }

        // co-op
        var coop = CoopView();
        yield return ("rogue-coop-map", MapWith(coop.Me, coop, 0, competitive: false));
        yield return ("rogue-coop-wait-vote", RogueScreens.CoopWait(coop, 0, "Your vote is in", "Waiting for the rest of the party. The road with the most votes is taken."));
        yield return ("rogue-coop-back-in-fight", RogueScreens.CoopWait(coop, 0, ReturnTries.BackTitle, ReturnTries.BackInFight));
        yield return ("rogue-line-lost", new LineLostPage(new ReturnTries(Place, true, DateTime.UtcNow)));
        yield return ("rogue-line-lost-again", new LineLostPage(Failed("Nobody answers at 25.12.34.56. Is the host's lobby open, are you both in the same Hamachi network, and did the host let WizardsDuel through the Windows firewall?", 5, false)));
        yield return ("rogue-line-lost-over", new LineLostPage(Failed("Zed's game is not open any more, so the run is over.", 1, true)));
        yield return ("rogue-others-place", new OthersPage("RoosterCat", "25.12.34.56", place: Place));
        var voted = CoopVoteView((0, 0), (1, 1));            // [P1] two votes, two different rooms: a head and a name under each room
        var votedMap = MapWith(voted.Me, voted, 0, competitive: false);
        votedMap.ShowVotes(voted, 0);
        yield return ("rogue-coop-map-votes", votedMap);
        var stacked = CoopVoteView((0, 0), (1, 0), (2, 1));  // [P1] two voters on one room stack
        var stackedMap = MapWith(stacked.Me, stacked, 1, competitive: false);
        stackedMap.ShowVotes(stacked, 1);
        yield return ("rogue-coop-map-votes-stacked", stackedMap);
        yield return ("rogue-coop-wait-vote-votes", RogueScreens.CoopWait(voted, 0, "Your vote is in", "Waiting for the rest of the party. The road with the most votes is taken."));
        yield return ("rogue-coop-reward", new RewardPickPage(RunRewards.StartPackOffer(coop.Me, pack)!, coop.Me.Level, null, null));
        var node = Runs.NextNodes(coop.Me)[0];
        using var lobby = HostLobby.Alone(pack, "RoosterCat", choices, out _)!;
        var richer = coop.Me with { Gold = 400, Stashed = 1250 };
        yield return ("rogue-coop-node-bazaar", RogueScreens.CoopNode(coop with { Me = richer, StashedBefore = 1200, Said = "You bought Wand of the Burning Sky, put it on and sold Apprentice's Oaken Wand for 45 gold.", Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(richer, node, pack) }, 0, lobby, pack));
        var geared = Runs.New(7, "fire", 2, pack);
        // [F3] The pool's bazaar (Gear tab and a spell tab, sell and combine lists) and a cleared dungeon's prize, on the embedded default pool at a deeper level.
        var pools = RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!;
        var pooled = RunPools.Apply(SampleContent.PackWithLanes(pools.CardLanes()), pools);
        var deep = Runs.New(7, "fire", 2, pooled) with { Level = 25, Gold = 900 };
        var deepNode = new MapNode(40, 5, 2, EventKind.Bazaar, 25, Array.Empty<int>());
        var shopView = coop with { Me = deep, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(deep, deepNode, pooled) };
        CoopNodeState Open(string place, SellTab tab = SellTab.Gear) { var ui = new CoopNodeState { SellTab = tab }; ui.Tab.Choose(place); return ui; }
        foreach (var place in new[] { "Cards", "Potions", "Stash" })
            yield return ($"rogue-coop-node-bazaar-{place.ToLowerInvariant()}", RogueScreens.CoopNode(shopView, 0, lobby, pooled, Open(place)));
        // Task 7.1: the sell list of the party bazaar, a tab at a time
        var selling = Selling(geared with { Gold = 400 }, pack);
        foreach (var tab in SellList.Tabs)
        {
            var open = RogueScreens.CoopNode(coop with { Me = selling, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(selling, node, pack) }, 0, lobby, pack, Open("Sell", tab));
            yield return ($"rogue-coop-node-bazaar-sell-{tab.ToString().ToLowerInvariant()}", open);
        }
        yield return ("rogue-coop-node-bazaar-gear", RogueScreens.CoopNode(shopView, 0, lobby, pooled));
        foreach (var (name, view, cards) in Rooms(coop, pooled))
            yield return ($"rogue-coop-{(view.Ahead is null ? "node-" : "")}{name}", view.Ahead is null ? RogueScreens.CoopNode(view, 0, lobby, cards, Remembered(view)) : RogueScreens.CoopFight(view, 0, lobby, cards));
        foreach (bool party in new[] { true, false })
        {
            string of = party ? "rogue-coop" : "rogue-comp";
            var pictures = MapWith(coop.Me, party ? coop : boonRun, 0, competitive: !party);
            pictures.ShowPictures();
            yield return (of + "-map-pictures", pictures);
            foreach (var tab in new[] { BackpackPopup.Tab.Gear, BackpackPopup.Tab.Settings, BackpackPopup.Tab.Save })
            {
                var open = MapWith(deep, party ? coop : boonRun, 0, competitive: !party);
                open.OpenBackpack(tab);
                yield return ($"{of}-backpack-{tab.ToString().ToLowerInvariant()}", open);
            }
        }
        yield return ("rogue-coop-fled", RogueScreens.Wait(coop, 0, "The fight is over", "Waiting for the others and the result."));
        var fledFight = ShotStates.FledFight(pack);
        using (var seen = fledFight.Play(pack))
        {
            var watching = new DuelScreen();
            watching.Watch(seen, PlaySpeed.Instant, fledFight.Title, () => { });
            yield return ("rogue-coop-watching", watching);
            watching.Stop();
        }
        // [task 7.2] the page of a cleared floor: before this wizard goes on, while they wait, and in a competitive run
        var boss = coop.Me.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        var beaten = coop.Me with { At = boss.Id, Done = new[] { boss.Id }, Health = 210, Gold = 240, Level = 11, Score = new PlayerScore(Fights: 9, Bosses: 1, ArcsCleared: 1) };
        var next = Runs.NextFloor(beaten)!;
        var floor = coop with { Me = beaten, Phase = RoguePhase.FloorCleared, Done = new[] { 1 } };
        yield return ("rogue-coop-floor-cleared", new RunOverPage(beaten, true, 1, Paid, next, pack: pack, others: RunBankText.Together(floor, 0, next)));
        yield return ("rogue-coop-floor-wait", new RunOverPage(beaten, true, 1, Paid, next, pack: pack, others: RunBankText.Together(floor with { Done = new[] { 0, 2 } }, 0, next)));
        yield return ("rogue-comp-floor-cleared", new RunOverPage(beaten, true, 1, Paid, next, pack: pack, others: RunBankText.Alone(beaten, next)));
        yield return ("rogue-coop-over-fell", RogueScreens.CoopOver(coop with { Phase = RoguePhase.Over, Cleared = false, Fell = true }, 0, () => { }, RunBankText.Ended(coop.Me with { Score = new PlayerScore(Fights: 4) }, 85, 0)));
        yield return ("rogue-coop-over-cleared", RogueScreens.CoopOver(coop with { Me = coop.Me with { Arc = 5 }, Phase = RoguePhase.Over, Cleared = true }, 0, () => { }, RunBankText.Ended(beaten, 125, 0)));
    }
}
