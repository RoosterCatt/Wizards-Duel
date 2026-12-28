using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// [F3 part 2, Wave 2, 0.8.4.4] The online run's reward pipeline, save/resume and badges on the 2D screens (G1, G10..G15, G20, G21, G24, G25). Two kinds of test: the REAL window over a real lobby and a real session
/// (which Lobby seam each click calls, proved by the run that results), and the window fed a LobbyEvent built by hand (the order the pages follow). Every test names its control. No test reads the Documents folder.
/// </summary>
public sealed partial class CoopF2ScreenTests
{
    /// <summary>Tells the window a lobby event exactly as its lobby pump would (the window's own handler, called by name so a test also compiles against a handler that is not public).</summary>
    private static void Tell(MainWindow window, LobbyEvent e) =>
        typeof(MainWindow).GetMethod("OnRogueEvent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.Invoke(window, new object[] { e });

    /// <summary>One host window alone in a co-op lobby on the roguelike page (a listening socket, no guest): its lobby is real, so a click's call on it is real.</summary>
    private MainWindow Hosted(string name = "RoosterCat", string computer = "solo", bool? addWon = null)
    {
        if (addWon is { } on)
        {
            Directory.CreateDirectory(Path.Combine(_root, computer));
            new Settings { Speed = PlaySpeed.Instant, AddWonCardsToDeck = on }.Save(Path.Combine(_root, computer));      // the "Add won cards to my deck" switch as this computer's settings file says
        }
        var host = Open(computer);
        All<TextBox>(Page<SignInPage>(host)).Single().Text = name;
        Press(host, "SignIn");
        Press(host, "Menu"); Page<TitleScreen>(host); Press(host, "PlayWithOthers"); Page<OthersPage>(host);
        Press(host, "OpenLobby");
        Page<ModesPage>(host);
        TapOn(host, "Mode_roguelike");
        Press(host, "ModesGo");
        Assert.True(Sta.Pump(() => host.Content is RogueLobbyScreen, Wait), "the host is on the roguelike page");
        TapOn(host, "Rogue_Coop");
        Assert.True(Sta.Pump(() => host.Lobby!.State.Roguelike == RoguelikeMode.Coop, Wait));
        return host;
    }

    /// <summary>A view with its own offer list: <paramref name="picks"/> single-card offers made of cards the pack has (a new list each call, as Play makes one for each node).</summary>
    private static RogueView WithOffers(RogueView view, int picks, int skip = 0)
    {
        var cards = SampleContent.StarterPack.Spells.Where(s => s.GoesInDecks && s.VersionOf is null).Skip(skip).Take(picks * 3).ToArray();
        var offers = Enumerable.Range(0, picks).Select(i => new RewardOffer(false, cards.Skip(i * 3).Take(3).ToArray(), null)).ToArray();
        return view with { Rewards = offers };
    }

    // ---------------------------------------------------------------- G14: the walk over a node's offers starts again for a new node

    [Fact]
    public void G14_a_new_nodes_offers_are_all_reachable_even_when_the_last_nodes_picks_were_as_many_or_more() => Sta.Run(() =>
    {
        var host = Hosted();
        try
        {
            var coop = RogueShots.CoopView();
            var options = Runs.NextNodes(coop.Me);
            // A fight's two picks (a win and a level): both pages come, then the map.
            Tell(host, new LobbyEvent.RoguePathVote(options, WithOffers(coop, 2)));
            Page<RewardPickPage>(host).Take(0);
            Page<RewardPickPage>(host).Take(0);
            Page<RunMapPage>(host);

            // The NEXT node's offer list is a new list of ONE offer (a chest's or a story's pick): it is reachable. Before the fix the walk's place (2) was kept and the offer was skipped.
            var next = WithOffers(coop, 1, skip: 6);
            Tell(host, new LobbyEvent.RoguePathVote(options, next));
            var page = Page<RewardPickPage>(host);
            Assert.Equal(next.Rewards[0].Cards, page.Cards);
            page.Take(0);
            Page<RunMapPage>(host);

            // CONTROL: the SAME list told again (a redraw of the same node: a vote came in) is NOT walked again, so a taken offer does not come back.
            Tell(host, new LobbyEvent.RoguePathVote(options, next));
            Page<RunMapPage>(host);
        }
        finally { host.SaveAndClose(); }
    });

    // ---------------------------------------------------------------- G1 + G13: the start pack, before the first vote, with the 3-way destination

    private const int StartSeed = 11;

    /// <summary>Starts the host's co-op run of one wizard (the host's own pool, as a real Start does) and waits for the first page.</summary>
    private static void BeginRun(MainWindow host, int seed = StartSeed)
    {
        Assert.Null(((HostLobby)host.Lobby!).StartRoguelike(host.RoguePoolBytes, seed));
        Assert.True(Sta.Pump(() => host.Content is RewardPickPage or RunMapPage, Wait), "the run's first page is on the screen");
    }

    private static (int Main, int Side, int Owned) Piles(MainWindow host)
    {
        var run = host.Lobby!.RogueState!.RunOf(0);
        return (run.Deck!.Cards.Count, run.Deck.SideCards.Count, run.Collection.Values.Sum());
    }

    [Fact]
    public void G1_G13_the_start_pack_comes_before_the_first_vote_and_each_destination_puts_its_cards_where_the_page_says() => Sta.Run(() =>
    {
        var piles = new Dictionary<CardDestination, (int Main, int Side, int Owned)>();
        MainWindow? firstHost = null;
        foreach (var dest in new[] { CardDestination.Collection, CardDestination.MainDeck, CardDestination.Treasure })
        {
            var host = Hosted(computer: "dest-" + dest, addWon: false);
            try
            {
                firstHost ??= host;
                BeginRun(host);
                var page = Page<RewardPickPage>(host);                       // G1: the pack page, not the map: no vote until it is taken
                Assert.True(page.IsPack);
                Assert.Equal(5, page.Cards.Count);
                Assert.Equal(CardDestination.Collection, page.Destination);   // the setting is off: it starts at the collection
                var before = Piles(host);
                page.ChooseDestination(dest);
                Press(host, "RewardTakeAll");
                Page<RunMapPage>(host);                                      // taken: the road is open
                piles[dest] = Piles(host);
                Assert.Equal(before.Owned + 5, piles[dest].Owned);            // every destination keeps the 5 cards
            }
            finally { host.SaveAndClose(); }
        }
        // The deck piles moved only where the page said (CONTROL: Collection moves neither, so a screen that always sent one destination fails one of these).
        Assert.Equal(piles[CardDestination.Collection].Main, piles[CardDestination.Treasure].Main);
        Assert.Equal(piles[CardDestination.Collection].Side, piles[CardDestination.MainDeck].Side);
        Assert.True(piles[CardDestination.MainDeck].Main > piles[CardDestination.Collection].Main, "Main deck: cards joined the main pile");
        Assert.True(piles[CardDestination.Treasure].Side > piles[CardDestination.Collection].Side, "Treasure: cards joined the treasure pile");
    });

    [Fact]
    public void G13_the_add_won_cards_setting_picks_the_destination_a_reward_page_starts_at() => Sta.Run(() =>
    {
        foreach (bool on in new[] { true, false })
        {
            var host = Hosted(computer: "addwon-" + on, addWon: on);
            try
            {
                BeginRun(host);
                Assert.Equal(on ? CardDestination.MainDeck : CardDestination.Collection, Page<RewardPickPage>(host).Destination);
            }
            finally { host.SaveAndClose(); }
        }
    });

    // ---------------------------------------------------------------- finding a road to a node, and driving the real window along it

    private static readonly (int Id, string Name, string? School)[] SoloRoster = { (0, "RoosterCat", null) };
    private static ContentPack? _defaultRunPack;
    /// <summary>The pack a run on the embedded default pool plays on (what the host's lobby builds from the same bytes).</summary>
    private static ContentPack DefaultRunPack => _defaultRunPack ??= RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;

    private static RogueSession Fresh(int seed) => RogueSession.StartCoop(1, seed, DefaultRunPack, SoloRoster, 0);

    /// <summary>Votes for a node and plays what comes the way the window does: every fight (a dungeon's three) is won. Returns the session where the party then stands.</summary>
    private static RogueSession Arrive(RogueSession s, int nodeId)
    {
        foreach (int id in s.PartyIds) s.VotePath(id, nodeId);
        s.MoveTo(s.ResolvePath()!.Value);
        while (s.Phase is RoguePhase.Fighting or RoguePhase.BeforeFight)
        {
            PassPages(s);
            s.ApplyFightResult(partyWon: true, NoEnds);
        }
        return s;
    }

    /// <summary>A node left behind: a non-fight node is left by the wizard and finished.</summary>
    private static bool Leave(RogueSession s)
    {
        if (s.Phase == RoguePhase.AtNode) { foreach (int id in s.PartyIds) s.LeaveNode(id); if (!s.NodeGateReady) return false; s.FinishNode(); }
        return s.Phase == RoguePhase.Choosing;
    }

    /// <summary>The lowest seed and the road (node ids, at most <paramref name="depth"/> long, the last one the node itself) after which <paramref name="arrived"/> says yes of the view of the wizard at the node. Worked out on a local session
    /// with the same Play calls the window makes, so the window then walks the very same road.</summary>
    private static (int Seed, int[] Path) FindArrival(Func<RogueView, bool> arrived, int depth = 3, int maxSeed = 500)
    {
        RogueSession After(int seed, IEnumerable<int> prefix)
        {
            var s = Fresh(seed);
            foreach (int node in prefix) { Arrive(s, node); Assert.True(Leave(s)); }
            return s;
        }
        int[]? Search(int seed, List<int> prefix, int left)
        {
            var legal = After(seed, prefix).LegalNodes().Select(n => n.Id).ToArray();
            foreach (int id in legal)
            {
                var t = Arrive(After(seed, prefix), id);
                if (t.Phase != RoguePhase.Over && arrived(t.ViewFor(0))) return prefix.Append(id).ToArray();
            }
            if (left <= 1) return null;
            foreach (int id in legal)
            {
                var t = Arrive(After(seed, prefix), id);
                if (t.Phase == RoguePhase.Over || !Leave(t)) continue;
                if (Search(seed, prefix.Append(id).ToList(), left - 1) is { } found) return found;
            }
            return null;
        }
        for (int seed = 1; seed <= maxSeed; seed++)
            if (Search(seed, new List<int>(), depth) is { } found) return (seed, found);
        throw new InvalidOperationException("no seed has such a node within the first rows");
    }

    private static bool Waiting(MainWindow w) => w.Content is RogueBoardPage { Title: "Your vote is in" or "The fight is over" or "The run begins" };

    /// <summary>Takes the offer on a reward page the way a player does: a pack of kinds picks its first kind, a pack is taken whole, a card pick takes its first card.</summary>
    private static void TakeOffer(MainWindow w)
    {
        var page = Page<RewardPickPage>(w);
        if (page.IsPack)
        {
            if (All<ButtonBase>(page).FirstOrDefault(b => Id(b).StartsWith("RewardPack_", StringComparison.Ordinal)) is { } kind) Click(kind);      // a pack of kinds: the first kind
            Press(w, "RewardTakeAll");
            return;
        }
        if (page.Cards.Count == 0) { Press(w, "RewardContinue"); return; }
        page.Take(0);
    }

    /// <summary>Plays the window on until it stands on something that is the player's to decide: a fight is won as the screen ends it; with <paramref name="takeOffers"/> every offer is taken. Stops at the map, a reward page (when not
    /// taking), a node page or the end page.</summary>
    private static void Settle(MainWindow w, bool takeOffers)
    {
        for (int guard = 0; guard < 300; guard++)
        {
            Assert.True(Sta.Pump(() => !Waiting(w) && !(w.Content is DuelScreen && w.Session is null), Wait), "the window settles on a page");
            if (PressedFight(w)) { Assert.True(Sta.Pump(() => w.Content is DuelScreen, Wait)); continue; }
            if (w.Content is DuelScreen)
            {
                var session = w.Session!;
                var shown = w.Content;
                w.Lobby!.RogueDone(new DuelStep.DuelOver(0, 3, false) { Before = session.View, After = session.View });
                Assert.True(Sta.Pump(() => !ReferenceEquals(w.Content, shown), Wait));          // the next page: a dungeon's next fight is another duel screen
                continue;
            }
            if (takeOffers && w.Content is RewardPickPage) { TakeOffer(w); continue; }
            return;
        }
        throw new InvalidOperationException("the window did not settle");
    }

    /// <summary>Plays the window on, taking every offer and leaving every non-fight node, until it stands on the map.</summary>
    private static void ToMap(MainWindow w)
    {
        for (int guard = 0; guard < 300; guard++)
        {
            Settle(w, takeOffers: true);
            if (w.Content is RunMapPage) return;
            if (w.Content is RogueBoardPage && w.MultiView!.Phase == RoguePhase.AtNode) { Choose(w); Press(w, "NodeLeave"); continue; }
            throw new InvalidOperationException("the window stands on " + w.Content?.GetType().Name);
        }
    }

    /// <summary>Walks the window along a road: each node is voted, its fights won, its offers taken and a non-fight node left, except the LAST node, where the window is left standing on what it shows first (its offers not yet taken).</summary>
    private static void DriveTo(MainWindow w, int[] path)
    {
        for (int i = 0; i < path.Length; i++)
        {
            ToMap(w);
            Tap(Page<RunMapPage>(w).Nodes.First(n => n.Node.Id == path[i]).Element);
            if (i == path.Length - 1) { Settle(w, takeOffers: false); return; }
        }
    }

    // ---------------------------------------------------------------- G10: the chest's level-up card picks

    [Fact]
    public void G10_a_chest_that_levels_the_wizard_up_shows_the_chest_then_its_card_picks_and_the_pick_lands_where_the_page_says() => Sta.Run(() =>
    {
        var (seed, path) = FindArrival(v => v.NodeKind == EventKind.Treasure && v.Rewards.Count > 0 && v.Chest!.GearPicks.Count > 0, maxSeed: 3000);
        var host = Hosted(addWon: false);
        try
        {
            BeginRun(host, seed);
            DriveTo(host, path);
            var offers = host.MultiView!.Rewards;
            Assert.NotEmpty(offers);
            Assert.All(offers, o => Assert.NotNull(o.ForLevel));                            // a level-up pick, not a win's
            // [task 7.9] As in a solo run the chest itself comes first; once its piece is taken the picks follow.
            Assert.Equal("Chest", Page<RogueBoardPage>(host).Title);
            Press(host, $"TakeGear_{host.MultiView!.Chest!.GearPicks[0]}");
            Assert.True(Sta.Pump(() => host.Content is RewardPickPage, Wait), "the picks follow the gear");
            for (int i = 0; i < offers.Count; i++)
            {
                var page = Page<RewardPickPage>(host);
                Assert.Equal(offers[i].Cards, page.Cards);
                var run = host.Lobby!.RogueState!.RunOf(0);
                var card = page.Cards[0];
                int had = run.Collection.GetValueOrDefault(card.Id), main = run.Deck!.Cards.Count;
                Assert.Equal(i == 0 ? CardDestination.Collection : CardDestination.MainDeck, page.Destination);     // [user 2026-12-22] the place picked on the page before stays
                page.ChooseDestination(i == 0 ? CardDestination.MainDeck : CardDestination.Collection);              // a pick sent with its destination
                page.Take(0);
                Assert.True(Sta.Pump(() => host.Lobby.RogueState!.RunOf(0).Collection.GetValueOrDefault(card.Id) == had + 1, Wait), "the chest's pick is in the collection (TakeChestCard)");
                if (i == 0) Assert.True(host.Lobby.RogueState!.RunOf(0).Deck!.Cards.Count > main, "and, with Main deck chosen, in the main pile");
                else Assert.Equal(main, host.Lobby.RogueState!.RunOf(0).Deck!.Cards.Count);   // CONTROL: Collection picked here: the deck did not grow
            }
            var chest = Page<RogueBoardPage>(host);
            Assert.Equal("Chest", chest.Title);
            Assert.True(Btn(chest, "NodeLeave").IsEnabled);                                 // everything is chosen: the road on
        }
        finally { host.SaveAndClose(); }
    });

    // ---------------------------------------------------------------- G11 + G13: a dungeon's level-up picks, then its prize with the pack's destination

    [Fact]
    public void G11_G13_a_dungeon_shows_the_prize_then_its_level_up_picks_and_the_prize_pack_goes_where_the_page_says() => Sta.Run(() =>
    {
        var (seed, path) = FindArrival(v => v.NodeKind == EventKind.Dungeon && v.Rewards.Count > 0 && v.DungeonPrize is { Packs.Count: > 0 }, depth: 5, maxSeed: 60);
        var host = Hosted(addWon: false);
        try
        {
            BeginRun(host, seed);
            DriveTo(host, path);
            var offers = host.MultiView!.Rewards;
            Assert.All(offers, o => Assert.NotNull(o.ForLevel));
            var prize = Page<RogueBoardPage>(host);
            Assert.Equal("Dungeon", prize.Title);
            Assert.Equal(new[] { "PackDest_Collection", "PackDest_MainDeck", "PackDest_Treasure" }, Ids(prize, "PackDest_"));      // G13: the 3-way destination of the pack
            // The pack goes where the page says: Main deck, then the pack's kind button.
            var pack = host.MultiView!.DungeonPrize!.Packs[0];
            var run = host.Lobby!.RogueState!.RunOf(0);
            int main = run.Deck!.Cards.Count, owned = run.Collection.Values.Sum();
            Press(host, "PackDest_MainDeck");
            Press(host, $"Pack_{pack.Kind}");
            Assert.Equal(owned, host.Lobby.RogueState!.RunOf(0).Collection.Values.Sum());      // [task 7.9] shown, not taken yet
            foreach (var list in host.MultiView.DungeonPrize.GearPicks.Where(l => l.Count > 0)) Press(host, $"TakeGear_{list[0]}");
            Press(host, "TakePrize");
            Assert.True(Sta.Pump(() => host.Lobby.RogueState!.RunOf(0).Collection.Values.Sum() > owned, Wait), "the pack's cards are owned");
            Assert.True(host.Lobby.RogueState!.RunOf(0).Deck!.Cards.Count > main, "and Main deck put them in the main pile (TakePack with the page's destination)");
            Assert.True(Sta.Pump(() => host.Content is RewardPickPage, Wait), "the level picks follow the prize");
            for (int i = 0; i < offers.Count; i++)                                           // G11: a pick page for each level the three fights reached, after the prize
            {
                var page = Page<RewardPickPage>(host);
                Assert.Equal(offers[i].Cards, page.Cards);
                Assert.Equal(CardDestination.MainDeck, page.Destination);                   // [user 2026-12-22] where the prize went
                var card = page.Cards[0];
                int had = host.Lobby!.RogueState!.RunOf(0).Collection.GetValueOrDefault(card.Id);
                page.Take(0);
                Assert.True(Sta.Pump(() => host.Lobby.RogueState!.RunOf(0).Collection.GetValueOrDefault(card.Id) == had + 1, Wait), "the dungeon's pick is in the collection (TakeReward)");
            }
        }
        finally { host.SaveAndClose(); }
    });

    // ---------------------------------------------------------------- G15: a story's pack, with its kind and destination

    [Fact]
    public void G15_a_story_that_gives_a_pack_shows_the_kind_choice_and_the_destination_and_sends_both() => Sta.Run(() =>
    {
        int PackChoice(RogueView v) => Enumerable.Range(0, v.Story!.Choices.Count).FirstOrDefault(i => v.Story.Choices[i].Reward.Kind == StoryRewardKind.Pack, -1);
        var (seed, path) = FindArrival(v => v.NodeKind == EventKind.Mystery && v.Story is not null && PackChoice(v) >= 0 && RunRewards.StoryPackChoices(v.Me, v.Me.Map.Nodes.First(n => n.Id == v.Me.At!.Value), DefaultRunPack) is { Count: > 0 }, depth: 4, maxSeed: 200);
        var host = Hosted(addWon: false);
        try
        {
            BeginRun(host, seed);
            DriveTo(host, path);
            Page<RogueBoardPage>(host);
            int choice = PackChoice(host.MultiView!);
            Press(host, $"Story_{choice}");
            Assert.True(Sta.Pump(() => host.Content is RewardPickPage, Wait), "the story's pack comes as a kind choice");
            var page = Page<RewardPickPage>(host);
            Assert.True(page.IsPack);
            Assert.Null(page.ChosenKind);                                                      // nothing is chosen for the player
            Assert.Contains(All<FrameworkElement>(page), b => Id(b).StartsWith("RewardPack_", StringComparison.Ordinal));
            var kind = host.MultiView!.Rewards[0].PackChoices![^1];
            static int Copies(Deck deck, string id) => DeckRules.Copies(deck, id, false) + DeckRules.Copies(deck, id, true);          // a won copy is one more than the deck holds
            var run = host.Lobby!.RogueState!.RunOf(0);
            int side = run.Deck!.SideCards.Count;
            page.ChoosePackKind(kind.Kind);
            page.ChooseDestination(CardDestination.Treasure);
            Press(host, "RewardTakeAll");
            Assert.True(Sta.Pump(() => kind.Cards.GroupBy(c => c.Id).All(g => host.Lobby.RogueState!.RunOf(0).Collection.GetValueOrDefault(g.Key) == Math.Max(run.Collection.GetValueOrDefault(g.Key), Copies(run.Deck!, g.Key)) + g.Count()), Wait), "the chosen kind's cards are owned (TakePack)");
            Assert.True(host.Lobby.RogueState!.RunOf(0).Deck!.SideCards.Count > side, "and Treasure put them in the treasure pile");
            Assert.IsType<RogueBoardPage>(host.Content);                                     // back at the story, which tells what it gave
        }
        finally { host.SaveAndClose(); }
    });

    // ---------------------------------------------------------------- G12: the boss's rewards before the end page

    /// <summary>The road a whole floor is played on: the boss when it is open, else a duel, else any other node. Two kinds of node are never chosen, both Play faults reported to the supervisor (not this screen's): a question mark that
    /// rolls a duel EVENT (<c>RunCoop.CoopForMystery</c> throws "Event outcome is not a fight of its own" when the party enters it) and a dungeon (its prize's gear, once worn, makes the next fight's <c>NetDuel</c> throw "No gear ... in content
    /// pack 'starter'": the lobby seats the duel on its own pack, not the run's). Null when only such nodes are open.</summary>
    private static MapNode? FloorRoad(IReadOnlyList<MapNode> open, Run me)
    {
        var ok = open.Where(n => n.Kind != EventKind.Dungeon && !(n.Kind == EventKind.Mystery && Mystery.Roll(me, n) is { Kind: MysteryKind.Event, Event: EventKind.Duel or EventKind.PvPDuel })).ToArray();
        return ok.FirstOrDefault(n => n.Kind == EventKind.Boss) ?? ok.FirstOrDefault(n => n.Kind == EventKind.Duel) ?? ok.FirstOrDefault();
    }

    /// <summary>The lowest seed whose floor <see cref="FloorRoad"/> plays to the boss's fall (worked out on a local session with the same Play calls).</summary>
    private static int FloorSeed()
    {
        for (int seed = 1; seed < 300; seed++)
        {
            var s = Fresh(seed);
            for (int step = 0; step < 60 && s.Phase is not (RoguePhase.Over or RoguePhase.FloorCleared); step++)
            {
                if (s.Phase == RoguePhase.AtNode) { Leave(s); continue; }
                if (FloorRoad(s.LegalNodes(), s.RunOf(0)) is not { } pick) break;
                Arrive(s, pick.Id);
            }
            if (s.Phase == RoguePhase.FloorCleared) return seed;
        }
        throw new InvalidOperationException("no seed plays to the boss on the chosen road");
    }

    /// <summary>Plays a whole floor in the window to its end on <see cref="FloorRoad"/>: each node left (a dungeon's prize taken), every fight won. Stops when the lobby says the floor is cleared.</summary>
    private static void PlayToTheEnd(MainWindow w)
    {
        for (int guard = 0; guard < 400; guard++)
        {
            Settle(w, takeOffers: false);
            if (w.MultiView!.Phase is RoguePhase.Over or RoguePhase.FloorCleared) return;
            switch (w.Content)
            {
                case RewardPickPage: TakeOffer(w); break;
                case RunMapPage map:
                    var open = map.Nodes.Where(n => n.Clickable).Select(n => n.Node).ToArray();
                    Tap(map.Nodes.First(n => n.Node.Id == FloorRoad(open, w.MultiView.Me)!.Id).Element);
                    break;
                case RogueBoardPage:
                    Choose(w);
                    Press(w, "NodeLeave");
                    break;
                default: throw new InvalidOperationException("the window stands on " + w.Content?.GetType().Name);
            }
        }
        throw new InvalidOperationException("the floor did not end");
    }

    [Fact]
    public void G12_the_bosses_reward_picks_are_made_before_the_end_page_and_a_lost_run_with_none_goes_straight_to_it() => Sta.Run(() =>
    {
        var host = Hosted(addWon: false);
        try
        {
            BeginRun(host, FloorSeed());
            PlayToTheEnd(host);
            var view = host.MultiView!;
            Assert.Equal(RoguePhase.FloorCleared, view.Phase);                               // [task 7.2] the party goes on after floor 1, so this is the page of the cleared floor
            Assert.NotEmpty(view.Rewards);                                                   // the boss win's offers are still carried at the end
            int taken = 0;
            int owned = host.Lobby!.RogueState!.RunOf(0).Collection.Values.Sum();
            while (host.Content is RewardPickPage)                                           // every one of them is a page BEFORE the end page
            {
                taken++;
                TakeOffer(host);
                Assert.True(Sta.Pump(() => host.Content is not RewardPickPage || host.Content is RewardPickPage, Wait));
            }
            Assert.Equal(view.Rewards.Count, taken);
            Assert.True(host.Lobby.RogueState!.RunOf(0).Collection.Values.Sum() > owned, "the boss's picks are the wizard's");
            Assert.IsType<RunOverPage>(host.Content);
        }
        finally { host.SaveAndClose(); }

        // CONTROL: an end with no offer left (nothing carried) is the end page at once.
        var other = Hosted(computer: "lost", addWon: false);
        try
        {
            BeginRun(other);
            Tell(other, new LobbyEvent.RogueRunOver(other.MultiView! with { Phase = RoguePhase.Over, Cleared = false, Rewards = Array.Empty<RewardOffer>() }));
            Assert.Equal("The run is over", Assert.IsType<RogueBoardPage>(other.Content).Title);
        }
        finally { other.SaveAndClose(); }
    });

    // ---------------------------------------------------------------- G20: the online store, Resume, and a real "Saved."

    private string OnlineFolder(string computer) => Path.Combine(_root, computer, "online-runs");

    /// <summary>A saved co-op run for "RoosterCat" (the first node played and left), written into this computer's online store the way the host's lobby writes it.</summary>
    private Run SaveARun(string computer, int seed)
    {
        var s = Fresh(seed);
        int first = s.LegalNodes()[0].Id;
        Arrive(s, first);
        Assert.True(Leave(s) || s.Phase == RoguePhase.Choosing);
        var run = s.RunOf(0);
        Assert.True(new RunStore(OnlineFolder(computer)).Save("RoosterCat", run));
        return run;
    }

    [Fact]
    public void G20_the_host_can_resume_a_saved_coop_run_from_the_roguelike_page_and_with_no_save_the_button_is_off_and_says_why() => Sta.Run(() =>
    {
        // CONTROL: no save on this computer: the Resume button is there but off, and says why.
        var bare = Hosted(computer: "nosave");
        try
        {
            var page = Page<RogueLobbyScreen>(bare);
            Assert.NotNull(page.ResumeButton);
            Assert.Equal(Visibility.Visible, page.ResumeButton!.Visibility);
            Assert.False(page.ResumeButton.IsEnabled);
            Assert.Contains("no saved run", (string)page.ResumeButton.ToolTip, StringComparison.OrdinalIgnoreCase);
        }
        finally { bare.SaveAndClose(); }

        var saved = SaveARun("withsave", StartSeed);
        var host = Hosted(computer: "withsave");
        try
        {
            var page = Page<RogueLobbyScreen>(host);
            Assert.True(page.ResumeButton!.IsEnabled);
            Press(host, "ResumeRun");
            Assert.True(Sta.Pump(() => host.Content is RunMapPage, Wait), "the saved run's map is on the screen (no start pack again)");
            var run = host.Lobby!.RogueState!.RunOf(0);
            Assert.Equal(saved.At, run.At);                                               // back at the node of the last finished step
            Assert.Equal(saved.Collection.Values.Sum(), run.Collection.Values.Sum());
            Assert.Equal(saved.Seed, run.Seed);
            // CONTROL: a plain Start of the same lobby (no resume) is a new run at the start with its start pack: the saved node is not there.
        }
        finally { host.SaveAndClose(); }
        var fresh = Hosted(computer: "withsave2");
        try
        {
            BeginRun(fresh, StartSeed);
            Assert.IsType<RewardPickPage>(fresh.Content);
            Assert.NotEqual(saved.At, fresh.Lobby!.RogueState!.RunOf(0).At);
        }
        finally { fresh.SaveAndClose(); }
    });

    [Fact]
    public void G20_a_competitive_lobby_offers_no_resume() => Sta.Run(() =>
    {
        var host = Hosted(computer: "comp");
        try
        {
            TapOn(host, "Rogue_Competitive");
            Assert.True(Sta.Pump(() => host.Lobby!.State.Roguelike == RoguelikeMode.Competitive, Wait));
            Sta.Pump(() => Page<RogueLobbyScreen>(host).ResumeButton!.Visibility == Visibility.Collapsed, Wait);
            Assert.Equal(Visibility.Collapsed, Page<RogueLobbyScreen>(host).ResumeButton!.Visibility);
            TapOn(host, "Rogue_Coop");
            Assert.True(Sta.Pump(() => Page<RogueLobbyScreen>(host).ResumeButton!.Visibility == Visibility.Visible, Wait));       // CONTROL: co-op shows it
        }
        finally { host.SaveAndClose(); }
    });

    [Fact]
    public void G20_a_finished_step_is_saved_to_the_online_store_never_over_the_solo_save_and_the_Save_tab_says_what_is_true() => Sta.Run(() =>
    {
        string computer = "savetab";
        // The player's own SOLO save is there before the run: it must be exactly as it was after.
        var soloStore = new RunStore(Path.Combine(_root, computer, "players"));
        var soloRun = Fresh(5).RunOf(0);
        Assert.True(soloStore.Save("RoosterCat", soloRun));
        string soloFile = Directory.GetFiles(Path.Combine(_root, computer, "players"), "rogue-*.json").Single();
        string soloBefore = File.ReadAllText(soloFile);

        var host = Hosted(computer: computer);
        try
        {
            BeginRun(host, StartSeed);
            TakeOffer(host);                                                               // the start pack
            var map = Page<RunMapPage>(host);
            map.OpenBackpack(BackpackPopup.Tab.Save);
            Sta.Layout(map, 1280, 720);
            Assert.Contains(RunWords.OnlineSave(coop: true, host: true), Words(map));      // [task 7.9] nobody saves by hand there: the tab says who saves, and has one button
            Assert.Empty(Ids(map, "BackpackSave"));
            Assert.Single(Ids(map, "BackpackLeaveRun"));
            Assert.False(new RunStore(OnlineFolder(computer)).Exists("RoosterCat"));
            Press(host, "BackpackClose");

            // A step is finished (the first fight won, its offers taken): the host's store holds the run and the tab says so.
            Tap(map.Nodes.First(n => n.Clickable).Element);
            ToMap(host);
            Assert.True(new RunStore(OnlineFolder(computer)).Exists("RoosterCat"), "the finished step was saved (HostLobby.RunSaves is the online store)");
            Assert.Equal(soloBefore, File.ReadAllText(soloFile));                          // the solo save was not touched by the online run
        }
        finally { host.SaveAndClose(); }
    });

    // ---------------------------------------------------------------- G21: badges, on this computer, for this wizard

    /// <summary>A co-op run of the wizard played to the boss's fall on <see cref="FloorRoad"/> (a local session, the same Play calls).</summary>
    private static Run ClearedRun()
    {
        var s = Fresh(FloorSeed());
        for (int step = 0; step < 80 && s.Phase is not (RoguePhase.Over or RoguePhase.FloorCleared); step++)
        {
            if (s.Phase == RoguePhase.AtNode) { Leave(s); continue; }
            Arrive(s, FloorRoad(s.LegalNodes(), s.RunOf(0))!.Id);
        }
        Assert.Equal(RoguePhase.FloorCleared, s.Phase);
        Assert.True(Runs.IsFloorCleared(s.RunOf(0)));
        return s.RunOf(0);
    }

    [Fact]
    public void G21_a_cleared_floor_is_credited_to_the_local_player_at_a_finished_step_and_at_the_end_of_the_run() => Sta.Run(() =>
    {
        var cleared = ClearedRun();
        Assert.True(new RunStore(OnlineFolder("badges")).Save("RoosterCat", cleared));
        var host = Hosted(computer: "badges");
        try
        {
            Assert.Equal(0, host.Player!.RogueFloorsCleared);                              // CONTROL: nothing credited before the run is on
            Press(host, "ResumeRun");                                                      // the saved run is the cleared floor: the first step told is a finished one
            Assert.True(Sta.Pump(() => host.Player!.RogueFloorsCleared >= cleared.Arc, Wait), "the cleared floor is credited at the step");
            Assert.Equal(cleared.Arc, host.Player!.RogueFloorsCleared);
            Assert.Equal(cleared.Arc, new PlayerStore(Path.Combine(_root, "badges", "players")).Find("RoosterCat")!.RogueFloorsCleared);      // and written with the player

            // The run's end credits it too: a player who has not got it yet (a fresh file) gets it when the lobby tells the end.
            var other = new PlayerStore(Path.Combine(_root, "badges", "players")).SignIn("Zed", out _)!;
            typeof(MainWindow).GetField("_player", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(host, other);
            Assert.Equal(0, host.Player!.RogueFloorsCleared);
            Tell(host, new LobbyEvent.RogueRunOver(host.MultiView! with { Phase = RoguePhase.Over, Cleared = true }));
            Assert.Equal(cleared.Arc, host.Player!.RogueFloorsCleared);
        }
        finally { host.SaveAndClose(); }
    });

    [Fact]
    public void G21_a_run_that_has_not_cleared_its_floor_credits_nothing() => Sta.Run(() =>
    {
        var host = Hosted(computer: "nobadge", addWon: false);
        try
        {
            BeginRun(host, StartSeed);
            TakeOffer(host);
            Tap(Page<RunMapPage>(host).Nodes.First(n => n.Clickable).Element);
            ToMap(host);
            Assert.Equal(0, host.Player!.RogueFloorsCleared);                              // CONTROL: a finished step of an unfinished floor credits no floor
        }
        finally { host.SaveAndClose(); }
    });

    // ---------------------------------------------------------------- G24: a competitive step's picks follow the pool's level-up settings

    [Fact]
    public void G24_a_competitive_steps_level_up_picks_follow_the_pools_reward_every_N_and_match_what_the_fight_step_used()
    {
        ContentPack WithLevelUps(string levelUps) => RunPools.Apply(Pack with { }, RunPools.Parse(
            "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":{\"universal\":{},\"pools\":{}},\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},\"gear\":{\"pools\":{}},\"levelUps\":" + levelUps + "}")!);
        var run = Fresh(3).RunOf(0);
        var node = run.Map.Nodes.First(n => n.Kind == EventKind.Duel);
        var step = new StepResult(run, RunOver: false, OffersReward: false) { LevelsReached = new[] { 2, 3 } };
        var every2 = WithLevelUps("{\"rewardEvery\":2}");
        // A pool that gives a pick every 2nd level: level 2 only.
        var picks = MainWindow.MultiOffers(every2, node, step).Where(o => o.ForLevel is not null).Select(o => o.ForLevel!.Value).ToArray();
        Assert.Equal(new[] { 2 }, picks);
        // The same count the solo path gives on that pool (RunRewards.For with the pool's settings).
        Assert.Equal(RunRewards.For(node, step, every2, RunPools.Of(every2)!.LevelUps).Count, MainWindow.MultiOffers(every2, node, step).Count);
        // CONTROL: the pick count really depends on the pool: every level on the built-in rule gives both picks, and the old call (no settings) gave both on this pool too.
        Assert.Equal(new[] { 2, 3 }, MainWindow.MultiOffers(Pack, node, step).Where(o => o.ForLevel is not null).Select(o => o.ForLevel!.Value).ToArray());
        Assert.Equal(2, RunRewards.For(node, step, every2).Count(o => o.ForLevel is not null));
        // A pool whose rule skips both levels offers none.
        Assert.DoesNotContain(MainWindow.MultiOffers(WithLevelUps("{\"rewardEvery\":5}"), node, step), o => o.ForLevel is not null);
    }

    // ---------------------------------------------------------------- the competitive run: two real windows (G21, G24, G25)

    /// <summary>A host and a guest in one competitive lobby on the roguelike page, the run started and both start packs taken: each window stands on its map. <paramref name="poolFile"/>: a pool file the host plays on (instead of the embedded default).</summary>
    private (MainWindow Host, MainWindow Guest) CompetitiveOnTheMap(string tag, string? poolFile = null)
    {
        var (host, guest) = (Open(tag + "-one"), Open(tag + "-two"));
        host.PoolFileForTest = poolFile;
        All<TextBox>(Page<SignInPage>(host)).Single().Text = "RoosterCat";
        Press(host, "SignIn");
        All<TextBox>(Page<SignInPage>(guest)).Single().Text = "Ben";
        Press(guest, "SignIn");
        foreach (var w in new[] { host, guest }) { Press(w, "Menu"); Page<TitleScreen>(w); Press(w, "PlayWithOthers"); Page<OthersPage>(w); }
        Press(host, "OpenLobby");
        Page<ModesPage>(host);
        Page<OthersPage>(guest).Address = $"127.0.0.1:{((HostLobby)host.Lobby!).Port}";
        Press(guest, "Join");
        Assert.True(Sta.Pump(() => guest.Content is ModesPage, Wait), "Ben is in the lobby");
        Assert.True(Sta.Pump(() => host.Lobby!.State.People.Count == 2, Wait), "the host sees Ben");
        TapOn(host, "Mode_roguelike");
        Press(host, "ModesGo");
        Assert.True(Sta.Pump(() => host.Content is RogueLobbyScreen && guest.Content is RogueLobbyScreen, Wait), "both are on the roguelike page");
        Assert.True(Sta.Pump(() => guest.Lobby!.State.Roguelike == RoguelikeMode.Competitive, Wait));
        Press(host, "StartRun");
        Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait), "each wizard opens with their own start pack");
        Press(host, "RewardTakeAll");
        Press(guest, "RewardTakeAll");
        Page<RunMapPage>(host);
        Page<RunMapPage>(guest);
        return (host, guest);
    }

    private static void Reflect(MainWindow w, string method, params object[] args) =>
        typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(w, args);

    [Fact]
    public void G25_the_backpack_switches_of_a_competitive_run_are_remembered_with_the_settings()
    {
        Sta.Run(() =>
        {
            var (host, guest) = CompetitiveOnTheMap("g25");
            try
            {
                string folder = Path.Combine(_root, "g25-one");
                Assert.True(Settings.Load(folder).AddWonCardsToDeck);                      // CONTROL: the three switches start as the file has them (the defaults: won cards on, gear on, copies off)
                Assert.True(Settings.Load(folder).EquipNewGear);
                Assert.False(Settings.Load(folder).KeepRunSaveCopyAtEveryRewardPick);
                var map = Page<RunMapPage>(host);
                map.OpenBackpack(BackpackPopup.Tab.Settings);
                Sta.Layout(map, 1280, 720);
                foreach (string id in new[] { "BackpackAddWon_Off", "BackpackEquipGear_Off", "BackpackKeepCopy_On" })
                {
                    Sta.Layout(map, 1280, 720);                                            // the tab is built again after each tap
                    Tap(All<FrameworkElement>(map).Single(e => Id(e) == id));
                }
                var saved = Settings.Load(folder);
                Assert.False(saved.AddWonCardsToDeck);                                     // each switch is saved the moment it is tapped, as solo saves it
                Assert.False(saved.EquipNewGear);
                Assert.True(saved.KeepRunSaveCopyAtEveryRewardPick);
                Assert.True(Settings.Load(Path.Combine(_root, "g25-two")).AddWonCardsToDeck);      // the other computer's file is its own
            }
            finally { guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    [Fact]
    public void G21_a_competitive_wizard_whose_floor_is_cleared_has_it_credited_when_their_run_ends()
    {
        Sta.Run(() =>
        {
            var (host, guest) = CompetitiveOnTheMap("g21c");
            try
            {
                var cleared = ClearedRun();
                Assert.Equal(0, host.Player!.RogueFloorsCleared);                          // CONTROL: nothing credited yet, on either computer
                Assert.Equal(0, guest.Player!.RogueFloorsCleared);
                Reflect(host, "MultiRunEnded", cleared.Map.Nodes.First(n => n.Kind == EventKind.Boss), cleared, false);
                Assert.Equal(cleared.Arc, host.Player!.RogueFloorsCleared);                // this computer's wizard
                Assert.Equal(0, guest.Player!.RogueFloorsCleared);                         // and only theirs
            }
            finally { guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    /// <summary>[N-q16, user 2026-12-18] Online too a fled fight scores nothing and a fled boss stays. CONTROL: the same fight won scores its point.</summary>
    [Fact]
    public void A_fled_fight_of_a_competitive_run_scores_nothing_and_a_fled_boss_stays()
    {
        Sta.Run(() =>
        {
            var (host, guest) = CompetitiveOnTheMap("q16");
            Sketch.Answer = _ => true;
            try
            {
                var field = typeof(MainWindow).GetField("_mRun", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Run Mine() => (Run)field.GetValue(host)!;
                int Score() => ((PlayerScore)typeof(MainWindow).GetField("_mScore", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!).Total;
                void FleeFrom(MapNode node)
                {
                    Reflect(host, "MultiEnterNode", node);
                    var duel = Page<DuelScreen>(host);
                    All<CombatButton>(duel).Single(b => b.Text == "Flee").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Assert.True(Sta.Pump(() => host.Content is RunMapPage, Wait), "back on the map");
                }

                var first = Runs.NextNodes(Mine())[0];
                FleeFrom(first);
                Assert.Equal(new[] { first.Id }, Mine().Done);                              // an ordinary room is finished all the same
                Assert.Equal(0, Score());
                Reflect(host, "MultiAfterStep", first, new StepResult(Mine(), RunOver: false, OffersReward: false) { Won = true });
                Assert.Equal(1, Score());                                                  // CONTROL

                var run = Mine() with { Level = 45, Health = 1000 };
                while (Runs.NextNodes(run)[0].Kind != EventKind.Boss) run = RunEvents.Finished(run, Runs.NextNodes(run)[0]);
                field.SetValue(host, run);
                var boss = Runs.NextNodes(run)[0];
                for (int attempt = 1; attempt <= 2; attempt++)
                {
                    FleeFrom(boss);
                    Assert.Equal(boss.Id, Runs.NextNodes(Mine())[0].Id);
                    Assert.Equal(attempt, Mine().FightTries[boss.Id]);                     // fresh dice each time
                }
                Assert.Equal(1, Score());
            }
            finally { Sketch.Answer = null; guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }

    /// <summary>A pool file of the embedded default's content whose level-up rule gives a card pick only every <paramref name="rewardEvery"/> levels.</summary>
    private string PoolFileWithRewardEvery(string tag, int rewardEvery)
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(SampleContent.DefaultRoguePoolBytes)!.AsObject();
        root["levelUps"] = new System.Text.Json.Nodes.JsonObject { ["rewardEvery"] = rewardEvery };
        Directory.CreateDirectory(Path.Combine(_root, tag));
        string path = Path.Combine(_root, tag, "pool.json");
        File.WriteAllText(path, root.ToJsonString());
        return path;
    }

    [Fact]
    public void G24_the_competitive_step_of_a_real_window_offers_as_many_picks_as_the_hosts_pool_says()
    {
        Sta.Run(() =>
        {
            // The step: a win that reached levels 2 and 3. On the default rule that is three pick pages (the win's and a pick for each level); on a pool that gives a pick every 1000 levels, the win's alone.
            int Pages(string tag, string? poolFile)
            {
                var (host, guest) = CompetitiveOnTheMap(tag, poolFile);
                try
                {
                    var run = host.MultiView!.Me;
                    var node = run.Map.Nodes.First(n => n.Kind == EventKind.Duel);
                    Assert.Equal(poolFile is null ? LevelUps.BuiltIn : new LevelUps(poolFile is null ? 1 : 1000, 0), RunPools.Of(host.MultiPack) is { } p ? p.LevelUps : LevelUps.BuiltIn);
                    Assert.False(new RunStore(OnlineFolder(tag + "-one")).Exists("RoosterCat"));          // CONTROL: no step has finished yet: nothing is saved
                    Reflect(host, "MultiAfterStep", node, new StepResult(run, RunOver: false, OffersReward: true) { LevelsReached = new[] { 2, 3 } });
                    int pages = 0;
                    while (host.Content is RewardPickPage) { pages++; TakeOffer(host); }
                    Assert.True(Sta.Pump(() => new RunStore(OnlineFolder(tag + "-one")).Exists("RoosterCat"), Wait), "the finished step is saved by the host's lobby into the online store (G20, competitive)");
                    return pages;
                }
                finally { guest.SaveAndClose(); host.SaveAndClose(); }
            }
            Assert.Equal(3, Pages("g24-default", null));                                   // CONTROL: no rule of the pool: every level gives its pick
            Assert.Equal(1, Pages("g24-every", PoolFileWithRewardEvery("g24-every", 1000)));
        });
    }
}
