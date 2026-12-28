using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// [F2, 0.8.4.4] The co-op / online roguelike screens, played over REAL lobbies on this computer (a host window and a guest window, each with its own session, as two computers have):
/// V3 the turn clock of an online fight, V4 the Back buttons of both votes, V5 the reroll (its reason when broke, new shelves when not), V7 the chest take with feedback, V8 the
/// details of bazaar and chest items, V9 the co-op backpack. A run's map is shared by seed, so a test picks a seed whose first row holds the node it wants. Every test names its control.
/// </summary>
public sealed partial class CoopF2ScreenTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-coopf2-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static string Id(DependencyObject e) => AutomationProperties.GetAutomationId(e);
    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject => Sta.Descendants(root).OfType<T>();
    private static string[] Words(DependencyObject root) => Sta.Words(root).Where(t => t.Length > 0).ToArray();
    private static void Tap(UIElement e) => Sta.Tap(e, MouseButton.Left);
    private static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    private static ButtonBase Btn(DependencyObject page, string id) => All<ButtonBase>(page).Single(b => Id(b) == id);
    private static bool Has(DependencyObject page, string id) => All<FrameworkElement>(page).Any(e => Id(e) == id);

    // ---------------------------------------------------------------- the windows

    private MainWindow Open(string computer)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string folder = Path.Combine(_root, computer);
        if (!File.Exists(Path.Combine(folder, Settings.FileName))) new Settings { Speed = PlaySpeed.Instant }.Save(folder);
        return new MainWindow(folder, title: false) { HostPort = 0 };
    }

    private static T Page<T>(MainWindow window) where T : FrameworkElement
    {
        var page = Assert.IsType<T>(window.Content);
        Sta.Layout(page, 1280, 720);
        return page;
    }

    private static void Press(MainWindow window, string id)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        var button = All<ButtonBase>(page).Single(b => Id(b) == id);
        Assert.True(button.IsEnabled, $"{id}: {button.ToolTip}");
        if (button.Command is RoutedCommand command) command.Execute(button.CommandParameter, button);
        else Click(button);
    }

    private static void TapOn(MainWindow window, string id)
    {
        var page = (FrameworkElement)window.Content;
        Sta.Layout(page, 1280, 720);
        Tap(All<FrameworkElement>(page).Single(b => Id(b) == id));
        Sta.Pump(() => false, TimeSpan.FromMilliseconds(120));
    }

    /// <summary>A host and a guest in one co-op lobby, both on the roguelike page.</summary>
    private (MainWindow Host, MainWindow Guest) Joined()
    {
        var (host, guest) = (Open("one"), Open("two"));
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
        TapOn(host, "Rogue_Coop");
        Assert.True(Sta.Pump(() => guest.Lobby!.State.Roguelike == RoguelikeMode.Coop, Wait));
        return (host, guest);
    }

    /// <summary>The lowest seed whose first row holds a node of the kind asked for, for the party this lobby seats (a run is built from the seed alone, on every computer).</summary>
    private static int SeedWith(MainWindow host, EventKind kind)
    {
        var roster = host.Lobby!.State.RunRoster(RoguelikeMode.Coop).Select(p => (p.Id, p.Name, (string?)p.School)).ToArray();
        for (int seed = 1; seed < 4000; seed++)
            if (RogueSession.StartCoop(1, seed, Pack, roster, 0).LegalNodes().Any(n => n.Kind == kind)) return seed;
        throw new InvalidOperationException($"no seed has a {kind} in its first row");
    }


    private static readonly IReadOnlyDictionary<int, int> NoEnds = new Dictionary<int, int>();

    /// <summary>[task 7.9] Everybody presses Fight on the page before a "?" fight or a dungeon's fight.</summary>
    private static void PassPages(RogueSession s)
    {
        if (s.Phase != RoguePhase.BeforeFight) return;
        foreach (int id in s.PartyIds) s.LeaveNode(id);
        s.PassGates();
    }

    /// <summary>[task 7.9] The first of what the room asks this player to choose, as a player presses it; the level card picks that follow are taken too.</summary>
    private static void Choose(MainWindow w)
    {
        while (w.Content is RewardPickPage) TakeOffer(w);
        if (w.MultiView!.OpenChoice is null) return;
        string[] ids = w.MultiView.NodeKind switch
        {
            EventKind.Campfire => new[] { "CampRest" },
            EventKind.Mystery => new[] { "Story_0" },
            EventKind.Treasure => new[] { $"TakeGear_{w.MultiView.Chest!.GearPicks[0]}" },
            _ => w.MultiView.DungeonPrize!.GearPicks.Where(l => l.Count > 0).Select(l => $"TakeGear_{l[0]}")
                .Concat(w.MultiView.DungeonPrize.Packs.Take(1).Select(p => $"Pack_{p.Kind}")).Append("TakePrize").ToArray(),
        };
        foreach (string id in ids)
        {
            Sta.Layout((FrameworkElement)w.Content, 1280, 720);
            if (Has((DependencyObject)w.Content, id)) Press(w, id);
        }
        Assert.True(Sta.Pump(() => w.MultiView!.OpenChoice is null, Wait), $"the choice is made: {w.MultiView!.NodeKind}, {w.MultiView.OpenChoice}, took {string.Join(",", w.MultiView.Took)}, wanted {string.Join(",", ids)}, {w.Content}");
        Sta.Pump(() => false, TimeSpan.FromMilliseconds(120));
        while (w.Content is RewardPickPage) TakeOffer(w);
    }

    /// <summary>[task 7.9] Presses Fight when this window stands on the page before a fight.</summary>
    private static bool PressedFight(MainWindow w)
    {
        if (w.MultiView?.Phase != RoguePhase.BeforeFight || w.Content is not RogueBoardPage page) return false;
        Sta.Layout(page, 1280, 720);
        if (!Has(page, "EventFight") || !Btn(page, "EventFight").IsEnabled) return false;
        Press(w, "EventFight");
        return true;
    }

    /// <summary>Enters a node on a local session the way the windows do (the same Play calls): a fight is won, a non-fight node is left by everybody and finished. False when the node needs more than that (a dungeon).</summary>
    private static bool Enter(RogueSession s, int nodeId)
    {
        foreach (int id in s.PartyIds) s.VotePath(id, nodeId);
        s.MoveTo(s.ResolvePath()!.Value);
        PassPages(s);
        if (s.Phase == RoguePhase.Fighting)
        {
            if (s.FightingAt?.Kind == EventKind.Dungeon) return false;
            s.ApplyFightResult(partyWon: true, NoEnds);
        }
        else if (s.Phase == RoguePhase.AtNode)
        {
            foreach (int id in s.PartyIds) s.LeaveNode(id);
            if (!s.NodeGateReady) return false;
            s.FinishNode();
        }
        return s.Phase == RoguePhase.Choosing;
    }

    /// <summary>A seed and a walk of node ids that ends at a node showing <paramref name="kind"/> (a bazaar, a chest ...). Every node before it is a fight the party wins or a node it leaves (the first row is always a fight).
    /// Worked out on local sessions with the same Play calls the windows make, so the windows then walk the very same road.</summary>
    private static (int Seed, int[] Path) PathTo(MainWindow host, EventKind kind, Func<RogueView, bool>? also = null)
    {
        var roster = host.Lobby!.State.RunRoster(RoguelikeMode.Coop).Select(p => (p.Id, p.Name, (string?)p.School)).ToArray();
        RogueSession After(int seed, IEnumerable<int> prefix)
        {
            var s = RogueSession.StartCoop(1, seed, Pack, roster, 0);
            foreach (int node in prefix) Assert.True(Enter(s, node));
            return s;
        }
        int[]? Search(int seed, List<int> prefix, int depth)
        {
            var legal = After(seed, prefix).LegalNodes().Select(n => n.Id).ToArray();
            foreach (int id in legal)
            {
                var t = After(seed, prefix);
                foreach (int p in t.PartyIds) t.VotePath(p, id);
                t.MoveTo(t.ResolvePath()!.Value);
                if (t.Phase == RoguePhase.AtNode && t.ViewFor(0) is var there && there.NodeKind == kind && also?.Invoke(there) != false) return prefix.Append(id).ToArray();
            }
            if (depth >= 3) return null;
            foreach (int id in legal)
            {
                if (!Enter(After(seed, prefix), id)) continue;
                var path = prefix.Append(id).ToList();
                if (Search(seed, path, depth + 1) is { } found) return found;
            }
            return null;
        }
        for (int seed = 1; seed < 400; seed++)
            if (Search(seed, new List<int>(), 0) is { } found) return (seed, found);
        throw new InvalidOperationException($"no seed walks to a {kind}");
    }

    /// <summary>Both windows walk the road: vote each node together; a fight is won (ended with a win as the screen ends it, then the reward cards are taken), a node on the way is left.</summary>
    private static void Walk(MainWindow host, MainWindow guest, int[] path)
    {
        for (int i = 0; i < path.Length; i++)
        {
            Vote(host, path[i]);
            Vote(guest, path[i]);
            Assert.True(Sta.Pump(() => (host.Content is DuelScreen && guest.Content is DuelScreen)
                || (host.Content is RogueBoardPage { Title: not "Your vote is in" } or RewardPickPage && guest.Content is RogueBoardPage { Title: not "Your vote is in" } or RewardPickPage), Wait), $"both windows are at node {path[i]}");
            if (PressedFight(host) & PressedFight(guest)) Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, Wait), "the fight after its page");
            if (host.Content is DuelScreen)
            {
                foreach (var w in new[] { host, guest }) w.Lobby!.RogueDone(new DuelStep.DuelOver(0, 3, false) { Before = w.Session!.View, After = w.Session.View });
                foreach (var w in new[] { host, guest })
                    while (Sta.Pump(() => w.Content is RewardPickPage || w.Content is RunMapPage, Wait) && w.Content is RewardPickPage reward)
                    { if (reward.IsPack) Press(w, "RewardTakeAll"); else reward.Take(0); }
                Assert.True(host.Content is RunMapPage && guest.Content is RunMapPage, "the party is back on the map after the fight");
                continue;
            }
            // [F3 part 2, G10/G11/G15] A node that levels a wizard up shows that wizard's card picks before the node's own page: they are taken here, as a player takes them.
            foreach (var w in new[] { host, guest }) while (w.Content is RewardPickPage) TakeOffer(w);
            if (i == path.Length - 1) break;
            foreach (var w in new[] { host, guest }) Choose(w);
            Press(host, "NodeLeave");
            Press(guest, "NodeLeave");
            Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait), "the party is back on the map");
        }
    }

    /// <summary>Both windows on the shared map of a run begun with <paramref name="seed"/> (the host's own default pool, as a real Start does).</summary>
    private (MainWindow Host, MainWindow Guest) Started(int seed, MainWindow host, MainWindow guest)
    {
        Assert.Null(((HostLobby)host.Lobby!).StartRoguelike(host.RoguePoolBytes, seed));
        // [F3 part 2, G1] A co-op run opens with each wizard's start pack, taken before the first vote (as solo): the windows take it, then show the party's map.
        Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait), "both windows open with the start pack");
        foreach (var w in new[] { host, guest }) Press(w, "RewardTakeAll");
        Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait), "both windows show the party's map");
        return (host, guest);
    }

    private static void Vote(MainWindow window, int nodeId)
    {
        var map = Page<RunMapPage>(window);
        Tap(map.Nodes.First(n => n.Node.Id == nodeId).Element);
    }

    private static void GiveGold(MainWindow a, MainWindow b, int gold)
    {
        foreach (var w in new[] { a, b })
            foreach (int id in new[] { 0, 1 }) w.Lobby!.RogueState!.GiveGoldForTest(id, gold);       // each computer runs the whole session, so each is given the same gold
    }

    private static bool OnPage(MainWindow w, string title) => w.Content is RogueBoardPage p && p.Title == title;

    private static void Finish(params MainWindow[] windows)
    {
        foreach (var w in windows) w.SaveAndClose();
    }

    // ---------------------------------------------------------------- V3: the clock of an online fight

    [Fact]
    public void V3_an_online_coop_fight_shows_the_turn_clock_and_a_fight_with_no_seconds_shows_none() => Sta.Run(() =>
    {
        var (host0, guest0) = Joined();
        var (host, guest) = (host0, guest0);
        try
        {
            int seed = SeedWith(host, EventKind.Duel);
            Started(seed, host, guest);
            int node = Page<RunMapPage>(host).Nodes.First(n => n.Clickable && n.Node.Kind == EventKind.Duel).Node.Id;
            Vote(host, node);
            Vote(guest, node);
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, Wait), "the party's fight is on both screens");
            foreach (var w in new[] { host, guest })
            {
                var duel = (DuelScreen)w.Content;
                Sta.Layout(duel, 1280, 720);
                Assert.True(Sta.Pump(() => duel.TurnClockShown.Seconds > 0, Wait), "the clock shows seconds while this wizard chooses");
                Assert.InRange(duel.TurnClockShown.Seconds, 1, Runs.OnlineTurnSeconds);
                Assert.Equal("Your turn", duel.TurnClockShown.Words);
            }
        }
        finally { Finish(guest, host); }

        // CONTROL: the very same screen over a fight whose plan has no seconds (what a roguelike online duel was before) shows no clock.
        using var session = DuelSession.Start(Pack, new DuelChoices { Seed = 21, Format = DuelFormat.PvE, SideSize = 1, Rules = new GameRules { PvESeconds = 0 } });
        Assert.Equal(0, session.TurnSeconds);
        var plain = new DuelScreen();
        plain.Begin(session, PlaySpeed.Instant);
        Sta.Layout(plain, 1280, 720);
        Assert.True(Sta.Pump(() => session.IsChoosing, Wait));
        Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
        Assert.Equal(0, plain.TurnClockShown.Seconds);
        plain.Stop();
    });

    // ---------------------------------------------------------------- V4: Back on the votes

    [Fact]
    public void V4_the_coop_vote_page_has_Back_and_a_changed_vote_is_the_one_the_party_travels()
    {
        Sta.Run(() =>
        {
            var (host, guest) = Joined();
            try
            {
                // The first row is all fights, so the road the party takes is the fight it is seated in (FightingAt).
                Started(1, host, guest);
                var open = Page<RunMapPage>(host).Nodes.Where(n => n.Clickable).Select(n => n.Node).ToArray();
                Assert.True(open.Length >= 2, "two open places to choose between");
                var (a, b) = (open[0], open[1]);

                Vote(host, a.Id);
                Assert.True(Sta.Pump(() => host.Content is RogueBoardPage, Wait), "the voter waits for the rest");
                Assert.True(Has((DependencyObject)host.Content, "Back"), "the page that waits for the party has a Back button");
                Press(host, "Back");
                var map = Page<RunMapPage>(host);                                   // back on the map, with the open places again
                Assert.Contains(map.Nodes, n => n.Clickable && n.Node.Id == b.Id);
                Vote(host, b.Id);                                                   // the host changes their vote
                Assert.True(Sta.Pump(() => host.Content is RogueBoardPage, Wait));
                Vote(guest, b.Id);                                                  // the guest votes b: the party agrees on b
                Assert.True(Sta.Pump(() => host.Lobby!.RogueState!.FightingAt is not null, Wait), "the vote resolved");
                Assert.Equal(b.Id, host.Lobby!.RogueState!.FightingAt!.Id);            // the changed vote won: with the first vote kept, host=a and guest=b would tie and the host's own a would win
                Assert.True(Sta.Pump(() => guest.Lobby!.RogueState!.FightingAt?.Id == b.Id, Wait));
            }
            finally { Finish(guest, host); }
        });
    }

    [Fact]
    public void V4_the_boon_page_has_Back_once_a_choice_is_in_and_Back_opens_the_choice_again_and_the_new_pick_is_sent() => Sta.Run(() =>
    {
        var (award, _) = RogueShots.Contest(2);
        int chooser = RogueShots.Chooser(award);
        var first = award.ViewFor(chooser).Decisions[0];
        Assert.False(first.Made);

        // Nothing chosen yet: no Back (there is nothing to go back to).
        var sent = new List<(int Recipient, string Boon, bool Voting)>();
        var fresh = RogueScreens.BoonAward(award.ViewFor(chooser), chooser, (r, b, v) => sent.Add((r, b, v)), changeChoice: () => { });
        Sta.Layout(fresh, 1280, 720);
        Assert.False(Has(fresh, "Back"));

        // A choice is in (Play says Made): the page offers Back, and while shut the made decision's buttons are off.
        if (first.Voting) award.VoteBoon(chooser, first.Offers[0].Id); else award.PickBoon(chooser, first.Recipient, first.Offers[0].Id);
        var made = award.ViewFor(chooser);
        Assert.True(made.Decisions.First(d => d.Recipient == first.Recipient && d.Voting == first.Voting).Made);
        bool wentBack = false;
        var shut = RogueScreens.BoonAward(made, chooser, (r, b, v) => sent.Add((r, b, v)), changeChoice: () => wentBack = true);
        Sta.Layout(shut, 1280, 720);
        Assert.True(Has(shut, "Back"), "a made choice can be taken back");
        Assert.All(All<FrameworkElement>(shut).Where(b => Id(b).StartsWith($"Boon_{first.Recipient}_", StringComparison.Ordinal)), b => Assert.False(b.IsEnabled));
        Click(Btn(shut, "Back"));
        Assert.True(wentBack);

        // The page the window then builds ("changing"): the made decision's buttons are on again and a different pick is sent.
        var open = RogueScreens.BoonAward(made, chooser, (r, b, v) => sent.Add((r, b, v)), changeChoice: () => { }, changing: true);
        Sta.Layout(open, 1280, 720);
        var other = Btn(open, $"Boon_{first.Recipient}_{first.Offers[1].Id}");
        Assert.True(other.IsEnabled);
        Click(other);
        Assert.Equal((first.Recipient, first.Offers[1].Id, first.Voting), Assert.Single(sent));
    });

    // ---------------------------------------------------------------- V5 + V8: the bazaar

    private static IEnumerable<string> BuyIds(DependencyObject page) => All<ButtonBase>(page).Select(Id).Where(i => i.StartsWith("Buy_", StringComparison.Ordinal)).OrderBy(i => i, StringComparer.Ordinal);

    [Fact]
    public void V5_a_reroll_with_gold_shows_new_shelves_on_both_windows_and_V8_the_shelves_are_the_cards_themselves()
    {
        Sta.Run(() =>
        {
            var (host, guest) = Joined();
            try
            {
                var (seed, path) = PathTo(host, EventKind.Bazaar);
                Started(seed, host, guest);
                GiveGold(host, guest, 500);
                Walk(host, guest, path);
                Assert.True(Sta.Pump(() => OnPage(host, "Bazaar") && OnPage(guest, "Bazaar"), Wait), "both windows are at the bazaar");
                foreach (var w in new[] { host, guest })
                {
                    Press(w, "BazaarTab_Cards");
                    var page = Page<RogueBoardPage>(w);
                    var shop = w.MultiView!.Shop!;
                    // V8: every shelf card is drawn as the card (the same card the solo bazaar shows), and its Buy button is named for its spell.
                    var titles = All<CardControl>(page).Select(c => c.Title).ToArray();
                    Assert.Equal(shop.SchoolSpells.Count, titles.Length);          // the list that opens first
                    Assert.All(shop.SchoolSpells, o => Assert.Contains(o.Spell.Name, titles));
                    Assert.Contains($"Buy_{shop.SchoolSpells[0].Spell.Id}", BuyIds(page));
                }

                var before = BuyIds(Page<RogueBoardPage>(host)).ToArray();
                int guestGold = guest.MultiView!.Me.Gold;
                var goldBefore = host.MultiView!.Me.Gold;
                Press(host, "RerollShelves");
                Assert.True(Sta.Pump(() => host.MultiView!.Me.Gold < goldBefore, Wait), "the reroll was paid for");
                Assert.True(Sta.Pump(() => !BuyIds(Page<RogueBoardPage>(host)).SequenceEqual(before), Wait), "the page shows new shelves");
                Assert.Equal(goldBefore - Bazaar.RerollPrice(0), host.MultiView!.Me.Gold);
                var after = Page<RogueBoardPage>(host);
                Assert.All(host.MultiView!.Shop!.SchoolSpells, o => Assert.Contains($"Buy_{o.Spell.Id}", BuyIds(after)));      // the new page is the new stock, not the old one
                // The guest's own shelves are its own: the host's reroll did not touch them (CONTROL: only the one who rerolled gets new shelves).
                Assert.Equal(before.Length, BuyIds(Page<RogueBoardPage>(guest)).Count());
                Assert.Equal(guestGold, guest.MultiView!.Me.Gold);
                // The next reroll costs more, and the button says so.
                Assert.Contains($"{Bazaar.RerollPrice(1)} gold", Sta.Said(Btn(Page<RogueBoardPage>(host), "RerollShelves")));
            }
            finally { Finish(guest, host); }
        });
    }

    private static RogueView BazaarView(int gold, int rerolls)
    {
        var coop = RogueShots.CoopView();
        var node = Runs.NextNodes(coop.Me)[0];
        var me = coop.Me with { Gold = gold };           // Run.At is still the road behind while the party is at a node, as in a real run
        return coop with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(me, node, Pack, rerolls), Rerolls = rerolls };      // [F3/G5] the view carries the count
    }

    [Fact]
    public void V5_a_reroll_the_wizard_cannot_pay_for_is_off_and_says_the_price_and_a_paid_one_is_on() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        // Broke on the first reroll: 20 gold, the wizard has 5.
        var broke = RogueScreens.CoopNode(BazaarView(5, 0), 0, lobby, Pack);
        Sta.Layout(broke, 1280, 720);
        var off = Btn(broke, "RerollShelves");
        Assert.False(off.IsEnabled);
        Assert.Contains($"{Bazaar.RerollPrice(0)} gold", (string)off.ToolTip);
        if (!ArcanaDuel.Art.NewLook.On) Assert.Contains("5", (string)off.ToolTip);
        Assert.Contains(Words(broke), w => ArcanaDuel.Art.NewLook.On ? w == "5" : w.Contains("5 gold", StringComparison.Ordinal));          // the page says what the wizard has
        // The price climbs with each reroll the shelves have had (here the third): 60 gold, and 50 is not enough.
        var third = RogueScreens.CoopNode(BazaarView(50, 2), 0, lobby, Pack, new CoopNodeState());
        Sta.Layout(third, 1280, 720);
        Assert.False(Btn(third, "RerollShelves").IsEnabled);
        Assert.Contains($"{Bazaar.RerollPrice(2)} gold", (string)Btn(third, "RerollShelves").ToolTip);
        // CONTROL: with enough gold the same button is on, with no reason.
        var rich = RogueScreens.CoopNode(BazaarView(Bazaar.RerollPrice(2), 2), 0, lobby, Pack, new CoopNodeState());
        Sta.Layout(rich, 1280, 720);
        Assert.True(Btn(rich, "RerollShelves").IsEnabled);
        Assert.Null(Btn(rich, "RerollShelves").ToolTip);
    });

    [Fact]
    public void V5_a_bazaar_with_the_hosts_pool_shows_the_three_spell_tabs_and_each_tab_shows_its_own_list_and_a_flat_stock_shows_no_tabs() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var pack = RunPools.Apply(Pack with { Gear = Pack.Gear.ToArray() }, RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!);
        var coop = RogueShots.CoopView();
        var me = coop.Me with { Gold = 900, Level = 20 };
        var node = Runs.NextNodes(me)[0];
        var stock = Bazaar.Stock(me, node, pack);
        Assert.NotEmpty(stock.SchoolSpells);
        Assert.NotEmpty(stock.UniversalSpells);
        var view = coop with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = stock };
        var ui = new CoopNodeState();
        var page = RogueScreens.CoopNode(view, 0, lobby, pack, ui);
        Sta.Layout(page, 1280, 720);
        Click(Btn(page, "BazaarTab_Cards"));
        Sta.Layout(page, 1280, 720);
        Assert.Equal(new[] { "Gear", "Cards", "Potions", "Sell", "Stash", "School", "Universal", "Other" }.Select(t => "BazaarTab_" + t).Order(), All<ButtonBase>(page).Select(Id).Where(i => i.StartsWith("BazaarTab_", StringComparison.Ordinal)).Order());          // the open one is drawn last
        // Each list shows exactly its own cards, and only itself.
        var lists = new Dictionary<string, IReadOnlyList<BazaarOffer>> { ["School"] = stock.SchoolSpells, ["Universal"] = stock.UniversalSpells, ["Other"] = stock.OtherSpells };
        foreach (var (name, offers) in lists)
        {
            Click(Btn(page, $"BazaarTab_{name}"));
            Sta.Layout(page, 1280, 720);
            if (ArcanaDuel.Art.NewLook.On) Assert.Equal((true, 1), (Sta.On(Sta.Part(page, $"BazaarTab_{name}")), lists.Keys.Count(l => Sta.On(Sta.Part(page, $"BazaarTab_{l}")))));
            else Assert.Equal($"BazaarShelf_{name}", Assert.Single(Sta.Ids(page, "BazaarShelf_")));
            Assert.Equal(offers.Select(o => o.Spell.Name), All<CardControl>(page).Select(c => c.Title));
            Assert.Equal(name, ui.Tab.Shown);
        }
        // The tab survives the page being built again, and the reroll button prices from the count the VIEW carries (F3/G5).
        var again = RogueScreens.CoopNode(view with { Rerolls = 1 }, 0, lobby, pack, ui);
        Sta.Layout(again, 1280, 720);
        if (ArcanaDuel.Art.NewLook.On) Assert.True(Sta.On(Sta.Part(again, "BazaarTab_Other")));
        else Assert.Single(All<FrameworkElement>(again), w => Id(w) == "BazaarShelf_Other");
        Assert.Contains($"{Bazaar.RerollPrice(1)} gold", Sta.Said(Btn(again, "RerollShelves")));
        // CONTROL: a stock without lists (no pool) is the one flat list, with no boards for lists.
        var flat = RogueScreens.CoopNode(view with { Shop = Bazaar.Stock(me, node, Pack) }, 0, lobby, Pack);
        Sta.Layout(flat, 1280, 720);
        Click(Btn(flat, "BazaarTab_Cards"));
        Sta.Layout(flat, 1280, 720);
        Assert.False(Has(flat, "BazaarTab_School"));
        if (ArcanaDuel.Art.NewLook.On) Assert.NotEmpty(Sta.Ids(flat, "Buy_"));
        else Assert.Single(All<FrameworkElement>(flat), w => Id(w) == "BazaarShelf_Flat");
    });

    // ---------------------------------------------------------------- V7 + V8: the chest, and V9: the backpack with what was taken

    private static void AssertTip(FrameworkElement on, string id, ContentPack pack)
    {
        var piece = pack.GearById(id);
        var tip = Assert.IsType<ToolTip>(on.ToolTip);
        var card = Assert.IsAssignableFrom<DependencyObject>(tip.Content);
        Assert.Equal($"GearTip_{id}", AutomationProperties.GetAutomationId((UIElement)card));
        var said = Words(card).ToArray();
        Assert.Contains(piece.Name, said);
        foreach (var s in GearText.Stats(piece)) Assert.Contains($"{s.Label} {s.Text}", said);
    }

    [Fact]
    public void V7_the_chest_shows_each_piece_with_its_details_and_a_take_says_Taken_and_the_piece_is_in_the_bag_that_the_backpack_shows()
    {
        Sta.Run(() =>
        {
            var (host, guest) = Joined();
            try
            {
                var (seed, path) = PathTo(host, EventKind.Treasure);
                Started(seed, host, guest);
                Walk(host, guest, path);
                Assert.True(Sta.Pump(() => OnPage(host, "Chest") && OnPage(guest, "Chest"), Wait), "both windows are at the chest");
                var picks = host.MultiView!.Chest!.GearPicks.ToArray();
                Assert.True(picks.Length >= 2, "the chest holds at least two pieces to choose from");
                var page = Page<RogueBoardPage>(host);

                // V8: each piece is a tile with its details on hover, as the solo chest shows them.
                var tiles = All<FrameworkElement>(page).Where(t => Id(t).StartsWith("Gear_", StringComparison.Ordinal)).ToArray();
                Assert.Equal(picks.Length, tiles.Length);
                foreach (string id in picks) AssertTip(tiles.Single(t => Id(t) == $"Gear_{id}"), id, host.MultiPack);

                // V7: before the take, every Take is on.
                Assert.All(picks, id => Assert.Equal("Take", Sta.Said(Btn(page, $"TakeGear_{id}"))));
                string chosen = picks[1];
                Sta.Tick(page, "EquipGear", false);      // [F3/G19] the tick is on by default and would put the piece on; this test is about the bag
                Click(Btn(page, $"TakeGear_{chosen}"));
                // The piece reaches the bag on this computer (the choice travelled and was applied) ...
                Assert.True(Sta.Pump(() => host.MultiView!.Me.GearBag.Contains(chosen), Wait), "the piece is in the bag");
                // ... and the page says so: the piece's button reads Taken, the others are off (one piece to a chest).
                while (host.Content is RewardPickPage) TakeOffer(host);          // [task 7.9] the level picks follow the piece, as in a solo run
                var after = Page<RogueBoardPage>(host);
                Assert.Equal("Taken", Sta.Said(Btn(after, $"TakeGear_{chosen}")));
                Assert.False(Btn(after, $"TakeGear_{chosen}").IsEnabled);
                foreach (string other in picks.Where(p => p != chosen)) Assert.False(Btn(after, $"TakeGear_{other}").IsEnabled);
                Assert.Single(host.MultiView!.Me.GearBag, id => id == chosen);                 // taken once
                // The guest's computer carries the same piece in the host's bag (it travelled to everyone).
                Assert.True(Sta.Pump(() => guest.Lobby!.RogueState!.RunOf(0).GearBag.Contains(chosen), Wait));
                // CONTROL: the guest has taken nothing: its own chest page still offers every piece.
                Assert.All(guest.MultiView!.Chest!.GearPicks, id => Assert.True(Btn(Page<RogueBoardPage>(guest), $"TakeGear_{id}").IsEnabled));      // (each wizard's chest is their own: the guest's pieces are the guest's)

                // The rest of the page works: both press Move on, and the map comes back with the piece in the backpack (V9).
                Assert.False(Btn(Page<RogueBoardPage>(guest), "NodeLeave").IsEnabled);          // [task 7.9] the guest has not chosen
                foreach (var w in new[] { host, guest }) Choose(w);
                Press(host, "NodeLeave");
                Press(guest, "NodeLeave");
                Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait), "the party is on the road again");
                var map = Page<RunMapPage>(host);
                Press(host, "Backpack");
                Assert.True(map.BackpackOpen, "the backpack opens in a party run");
                var popup = map.Popup!;
                Sta.Layout(popup, 1280, 720);
                Assert.Contains(chosen, popup.Bag);
                Assert.True(Has(popup, $"GearBag_{chosen}"));
                // Its tabs: Gear, Stats and Deck all show the wizard (the deck as a read), and no "shut" words anywhere.
                foreach (var tab in new[] { BackpackPopup.Tab.Stats, BackpackPopup.Tab.Deck, BackpackPopup.Tab.Gear })
                {
                    popup.Show(tab);
                    Sta.Layout(popup, 1280, 720);
                    Assert.DoesNotContain(Words(map), w => w.Contains("is shut", StringComparison.Ordinal));
                }
                popup.Show(BackpackPopup.Tab.Stats);
                Sta.Layout(popup, 1280, 720);
                Assert.Equal(7, popup.StatsTable.Count);
                popup.Show(BackpackPopup.Tab.Deck);
                Sta.Layout(popup, 1280, 720);
                Assert.True(Has(popup, "BackpackEditDeck"), "[F3/G7] the deck can be edited in a party run");
                Assert.True(Has(popup, "BackpackClearDeck"));          // [task 7.9] as in a solo run
                Assert.Contains(Words(popup), w => w.StartsWith("Clear empties the deck", StringComparison.Ordinal));
            }
            finally { Finish(guest, host); }
        });
    }

    [Fact]
    public void V7_the_dungeon_prize_shows_each_piece_with_its_details_and_a_take_locks_its_list_and_a_pack_locks_the_others() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        // The pack a real online run plays on: the built-in one with the default pool (it places the gear a wizard is offered).
        var pack = RunPools.Apply(Pack with { Gear = Pack.Gear.ToArray() }, RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!);
        var coop = RogueShots.CoopView();
        var me = coop.Me with { Level = 20 };
        var node = Runs.NextNodes(me)[0] with { Kind = EventKind.Dungeon, Level = 20 };
        var prize = RunEvents.DungeonRewards(me, node, pack);
        var lists = prize.GearPicks.Where(l => l.Count > 0).ToArray();
        Assert.True(lists.Length >= 2 && prize.Packs.Count >= 2, $"a prize with two lists of gear and a choice of packs: {prize.GearPicks.Count} lists, {lists.Length} not empty, {prize.Packs.Count} packs");
        var view = coop with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Dungeon, DungeonPrize = prize };
        var ui = new CoopNodeState();
        var page = RogueScreens.CoopNode(view, 0, lobby, pack, ui);
        Sta.Layout(page, 1280, 720);
        var tiles = All<FrameworkElement>(page).Where(x => Id(x).StartsWith("Gear_", StringComparison.Ordinal)).ToArray();
        Assert.Equal(lists.Sum(l => l.Count), tiles.Length);
        foreach (string id in lists.SelectMany(l => l)) AssertTip(tiles.Single(x => Id(x) == $"Gear_{id}"), id, pack);       // V8: every stat on hover
        Assert.All(lists.SelectMany(l => l), id => Assert.True(Btn(page, $"TakeGear_{id}").IsEnabled));
        // Take one piece of the first list: it reads Taken at once, its list's other pieces go off, the second list is untouched.
        string took = lists[0][0];
        Click(Btn(page, $"TakeGear_{took}"));
        Assert.Equal("Taken", Sta.Said(Btn(page, $"TakeGear_{took}")));
        Assert.All(lists[0].Where(i => i != took), id => Assert.False(Btn(page, $"TakeGear_{id}").IsEnabled));
        Assert.All(lists[1], id => Assert.True(Btn(page, $"TakeGear_{id}").IsEnabled));                                         // CONTROL: the other list still takes one
        // The page built again from a newer view (as the window does on every change) still says so, from what it remembered.
        var again = RogueScreens.CoopNode(view, 0, lobby, pack, ui);
        Sta.Layout(again, 1280, 720);
        Assert.Equal("Taken", Sta.Said(Btn(again, $"TakeGear_{took}")));
        // [task 7.9] A pack: its cards are shown and another kind can still be chosen, as in a solo run; once the prize is taken the kinds go off.
        foreach (var option in prize.Packs.Take(2))
        {
            Click(Btn(again, $"Pack_{option.Kind}"));
            Sta.Layout(again, 1280, 720);
            Assert.Equal(prize.CardsFor(option.Kind).Count, All<CardControl>(again).Count());
        }
        Assert.All(prize.Packs, p => Assert.True(Btn(again, $"Pack_{p.Kind}").IsEnabled));
        var taken = RogueScreens.CoopNode(view with { Took = new[] { took, "pack:" + prize.Packs[1].Kind } }, 0, lobby, pack, ui);
        Sta.Layout(taken, 1280, 720);
        Assert.All(prize.Packs, p => Assert.False(Btn(taken, $"Pack_{p.Kind}").IsEnabled));
        Assert.False(Has(taken, "TakePrize"));
    });

    [Fact]
    public void V9_in_the_coop_backpack_Wear_and_Take_off_travel_to_every_computer_and_the_other_wizards_gear_never_moves()
    {
        Sta.Run(() =>
        {
            var (host, guest) = Joined();
            try
            {
                // A piece into the bag first: the host takes one from a chest (a new wizard wears nothing).
                var (seed, path) = PathTo(host, EventKind.Treasure);
                Started(seed, host, guest);
                Walk(host, guest, path);
                Assert.True(Sta.Pump(() => OnPage(host, "Chest") && OnPage(guest, "Chest"), Wait));
                string piece = host.MultiView!.Chest!.GearPicks[0];
                Sta.Tick(Page<RogueBoardPage>(host), "EquipGear", false);      // [F3/G19] the tick would wear it at once; this test wears it from the backpack
                Click(Btn(Page<RogueBoardPage>(host), $"TakeGear_{piece}"));
                Assert.True(Sta.Pump(() => host.MultiView!.Me.GearBag.Contains(piece), Wait));
                foreach (var w in new[] { host, guest }) Choose(w);
                Press(host, "NodeLeave");
                Press(guest, "NodeLeave");
                Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait));

                var map = Page<RunMapPage>(host);
                Assert.Null(All<FrameworkElement>(map).Single(b => Id(b) == "Backpack").ToolTip);          // the Backpack button is not shut
                Press(host, "Backpack");
                var popup = map.Popup!;
                Sta.Layout(popup, 1280, 720);
                var guestBefore = host.Lobby!.RogueState!.RunOf(1);
                var wearer = Btn(popup, $"GearEquip_{piece}");
                Assert.True(wearer.IsEnabled, $"the piece can be worn: {wearer.ToolTip}");
                // Wear it: worn on the host's session AND on the guest's own session (the choice travelled), and out of the bag.
                host.Lobby.RogueState!.GiveGoldForTest(0, 77);        // the session moves on beside the page (gold the page did not cause), so what the backpack shows must come from the lobby's run, not only from its own change
                Click(wearer);
                Assert.True(Sta.Pump(() => host.Lobby.RogueState.RunOf(0).GearWorn.Contains(piece) && !host.Lobby.RogueState.RunOf(0).GearBag.Contains(piece), Wait), "worn on the host");
                Assert.True(Sta.Pump(() => guest.Lobby!.RogueState!.RunOf(0).GearWorn.Contains(piece) && !guest.Lobby.RogueState.RunOf(0).GearBag.Contains(piece), Wait), "worn on the guest's computer too");
                Assert.True(Sta.Pump(() => popup.Run.GearWorn.Contains(piece), Wait), "the backpack shows it worn");
                Assert.True(Sta.Pump(() => popup.Run.Gold == host.Lobby.RogueState.RunOf(0).Gold, Wait), "the backpack shows the run the lobby told (its gold too)");
                // Take it off again: back in the bag on both.
                Sta.Layout(popup, 1280, 720);
                Click(Btn(popup, $"GearTakeOff_{host.MultiPack.GearById(piece).Slot}"));
                Assert.True(Sta.Pump(() => !host.Lobby.RogueState.RunOf(0).GearWorn.Contains(piece) && host.Lobby.RogueState.RunOf(0).GearBag.Contains(piece), Wait), "taken off on the host");
                Assert.True(Sta.Pump(() => !guest.Lobby!.RogueState!.RunOf(0).GearWorn.Contains(piece) && guest.Lobby.RogueState.RunOf(0).GearBag.Contains(piece), Wait), "taken off on the guest's computer too");
                // CONTROL: the guest's own wizard never moved (only this player's choice travelled): it holds what it held, on both computers.
                Assert.Equal(guestBefore.GearBag, host.Lobby.RogueState.RunOf(1).GearBag);
                Assert.Equal(guestBefore.GearWorn, host.Lobby.RogueState.RunOf(1).GearWorn);
                Assert.Equal(host.Lobby.RogueState.RunOf(1).GearWorn, guest.Lobby!.RogueState!.RunOf(1).GearWorn);
                Assert.Equal(host.Lobby.RogueState.RunOf(1).GearBag, guest.Lobby.RogueState.RunOf(1).GearBag);
            }
            finally { Finish(guest, host); }
        });
    }
}
