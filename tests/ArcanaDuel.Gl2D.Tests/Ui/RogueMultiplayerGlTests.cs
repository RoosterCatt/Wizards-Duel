using System.Diagnostics;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// The roguelike run with others (0.8.4.3, E9, P5c) in the OpenGL toolkit, the Gl2D twin of the WPF <c>RogueMultiplayerScreenTests</c>: the lobby page where the host picks Competitive or
/// Co-op, and the pages of both runs, built over real Play sessions and real lobbies on this computer; then two real <see cref="AppRouter"/>s over a real lobby. Every page is also drawn at
/// three window sizes; set <c>WIZARDSDUEL_ROGUE_SHOTS</c> to a folder to have the test write the pictures there. Each test has a CONTROL line that shows its check can tell.
/// </summary>
[Collection("GlSounds")]
public sealed partial class RogueMultiplayerGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly (int W, int H)[] Sizes = { (1280, 720), (1920, 1080), (2560, 1040) };
    private static readonly IReadOnlyList<LocalAddress> Found = new[] { new LocalAddress("192.168.1.20", false, "Ethernet") };
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-roguemp-" + Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _open = new();
    private readonly List<AppRouter> _routers = new();
    private DateTime _now = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    // ---------------------------------------------------------------- the harness

    private static T? Find<T>(Element e, Func<T, bool>? where = null) where T : Element
    {
        if (e is T t && (where is null || where(t))) return t;
        foreach (var c in e.VisualChildren)
            if (Find(c, where) is { } hit) return hit;
        return null;
    }

    private static List<T> All<T>(Element e) where T : Element
    {
        var found = new List<T>();
        void Walk(Element x)
        {
            if (x is T t) found.Add(t);
            foreach (var c in x.VisualChildren) Walk(c);
        }
        Walk(e);
        return found;
    }

    private static string[] Words(Element e) => Seen.Words(e).Where(t => t.Length > 0).ToArray();

    /// <summary>The board of a page that has another id in the new look.</summary>
    private static string Key(string old) => !Seen.New ? old : old is "VoteBack" or "BoonBack" ? "Back" : old.StartsWith("Gear_", StringComparison.Ordinal) ? "Take" + old : old.StartsWith("BuyGear_", StringComparison.Ordinal) ? "Bazaar" + old : old;
    /// <summary>The board that buys the card at a place of a shelf: the new look names it by its card.</summary>
    private static string Buys(string tab, int at, IReadOnlyList<BazaarOffer> shelf) => Seen.New ? $"Buy_{shelf[at].Spell.Id}" : $"Buy_{tab}_{at}";
    private static string Reroll(int gold) => Seen.New ? $"New goods: {gold} gold" : $"Reroll the shelves ({gold} gold)";
    private static string TooDear(int price, int gold) => Seen.New ? $"New goods cost {price} gold." : $"A reroll costs {price} gold and you have {gold}.";
    /// <summary>The tabs of the bazaar from left to right, then those of its shelves.</summary>
    private static IEnumerable<string> TabKeys(RogueBoardPage page) => page.Buttons.Where(b => b.Key.StartsWith("BazaarTab_", StringComparison.Ordinal))
        .OrderBy(b => b.Key is "BazaarTab_School" or "BazaarTab_Universal" or "BazaarTab_Other").ThenBy(b => Seen.New ? HoverTip.OnScreen(b.Value).X : 0).Select(b => b.Key);
    private static bool SaysNoBoon(Element page) => Words(page).Any(w => w.EndsWith("none until the next PvP round.", StringComparison.OrdinalIgnoreCase));
    private static string Board => Seen.New ? "The race" : "Scoreboard";
    /// <summary>The wizards of a scoreboard from the top down.</summary>
    private static string[] Ranked(Element page, RogueView view)
    {
        if (Seen.New) return Seen.Ids(page, "Score_").Select(i => RogueScreens.NameOf(view, int.Parse(i["Score_".Length..]))).ToArray();
        var names = view.Party.Select(m => m.Name).ToHashSet();
        return Words(page).Where(names.Contains).ToArray();
    }
    /// <summary>Turns the wheel once over the list of a page.</summary>
    /// <returns>How far down it is now.</returns>
    private static double Wheel(RogueBoardPage page, Action lay)
    {
        page.Scroll.OnMouseWheel(new MouseWheelEventArgs(new Point(0, 0), -1));
        lay();
        Assert.True(page.Scroll.VerticalOffset > 0, "the list is long enough to scroll");
        return page.Scroll.VerticalOffset;
    }

    private static UiHost Mount(Element page, int w = W, int h = H)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host, w, h);
        return host;
    }

    private static void Frame(UiHost host, int w = W, int h = H) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static void Click(UiHost host, Element e)
    {
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static bool Wait(Func<bool> until, double seconds = 15)
    {
        var wall = Stopwatch.StartNew();
        while (!until())
        {
            if (wall.Elapsed.TotalSeconds > seconds) return false;
            Thread.Sleep(5);
        }
        return true;
    }

    private HostLobby Host(string name = "Zed")
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private GuestLobby Guest(HostLobby host, string name, string? school = "storm")
    {
        var (lobby, why) = GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school).GetAwaiter().GetResult();
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    // ---------------------------------------------------------------- the lobby page

    [Fact]
    public void The_roguelike_page_lets_the_host_pick_competitive_or_coop_and_start_and_tells_a_guest_what_was_picked()
    {
        var host = Host();
        host.GoTo(LobbyStep.Roguelike);
        var page = new RogueLobbyScreen(host, () => Found);
        var ui = Mount(page);

        // Alone: competitive needs two, so Start is off and says why (the words Play gives the host).
        string? why = host.State.WhyNotStartRun(RoguelikeMode.Competitive);
        Assert.False(string.IsNullOrEmpty(why));
        Assert.Contains("2 wizards", why);
        Assert.Equal(RoguelikeMode.Competitive, page.Mode);
        Assert.False(page.GoButton.IsEnabled);
        Assert.Equal(why, page.HintText);
        Assert.Equal(why, page.GoButton.ToolTip);
        Assert.Contains("2 to 8 wizards", page.LimitText);
        // CONTROL: the same lobby in co-op may start (a party of one plays as a solo run), and the limit line changes.
        page.ModeButtons.Single(m => m.Mode == RoguelikeMode.Coop).Pick.Tap();
        Assert.Equal(RoguelikeMode.Coop, host.State.Roguelike);
        page.Refresh();
        Frame(ui);
        Assert.True(page.GoButton.IsEnabled);
        Assert.Contains("Up to 4 wizards", page.LimitText);

        var ben = Guest(host, "Ben");
        Assert.True(Wait(() => host.State.People.Count == 2 && ben.State.Roguelike == RoguelikeMode.Coop));
        var guestPage = new RogueLobbyScreen(ben, () => Found);
        Mount(guestPage);
        Assert.Equal(RoguelikeMode.Coop, guestPage.Mode);                                  // the guest sees the host's pick
        Assert.False(guestPage.GoButton.IsEnabled);                                        // and cannot start it
        Assert.Contains("Zed", (string)guestPage.GoButton.ToolTip!);
        Assert.Equal("Waiting for the host", guestPage.GoButton.Text);
        guestPage.ModeButtons.Single(m => m.Mode == RoguelikeMode.Competitive).Pick.Tap();  // nor change it
        Thread.Sleep(150);
        Assert.Equal(RoguelikeMode.Coop, host.State.Roguelike);
        page.Refresh();
        Assert.Equal(new[] { "Zed", "Ben" }, page.Players);                                // who plays, in join order

        // Back to competitive: with two it can start.
        page.ModeButtons.Single(m => m.Mode == RoguelikeMode.Competitive).Pick.Tap();
        Assert.Equal(RoguelikeMode.Competitive, host.State.Roguelike);
        page.Refresh();
        Assert.True(page.GoButton.IsEnabled);
        Assert.Equal("Start the run", page.GoButton.Text);
    }

    [Fact]
    public void A_fifth_wizard_in_a_coop_lobby_is_shown_sitting_the_run_out_and_competitive_takes_them()
    {
        var host = Host();
        host.GoTo(LobbyStep.Roguelike);
        foreach (var n in new[] { "Ben", "Cleo", "Dov", "Eli" }) Guest(host, n);
        Assert.True(Wait(() => host.State.People.Count == 5));
        host.SetRoguelike(RoguelikeMode.Coop);
        var page = new RogueLobbyScreen(host, () => Found);
        Mount(page);
        Assert.Equal(new[] { "Zed", "Ben", "Cleo", "Dov" }, page.Players);              // four play
        Assert.Contains(Words(page), w => w.StartsWith("Sitting this run out (1)", StringComparison.Ordinal));
        Assert.Contains(Words(page), w => w.Contains("Eli", StringComparison.Ordinal));
        host.SetRoguelike(RoguelikeMode.Competitive);
        page.Refresh();
        Assert.Equal(5, page.Players.Count);                                           // CONTROL: competitive takes all five, nobody sits out
        Assert.DoesNotContain(Words(page), w => w.StartsWith("Sitting this run out", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- the competitive pages

    [Fact]
    public void The_scoreboard_orders_by_points_and_the_wait_page_says_who_has_not_arrived()
    {
        var (gate, _) = RogueShots.Contest(1);
        var view = gate.ViewFor(0);
        Assert.Equal(new[] { 2, 3, 4 }, view.Waiting.OrderBy(i => i));
        var page = RogueScreens.Wait(view, 0, "Waiting at the PvP round", "The round starts when every wizard is here.");
        Mount(page);
        // RoosterCat 5+3*3=14, Cleo 4+9=13, Ben 7, Odo 6, Wren 3: best first.
        Assert.Equal(new[] { "RoosterCat", "Cleo", "Ben", "Odo", "Wren" }, Ranked(page, view));
        Assert.Contains("At the gate, waiting", Words(page));                                  // two have arrived
        Assert.Equal(3, Words(page).Count(w => w == "Still on the way"));                      // three have not
        // CONTROL: with nobody waiting (a quiet running view), nobody is "still on the way".
        var quiet = RogueScreens.Wait(RogueShots.Contest(0).Contest.ViewFor(0), 0, "x", "y");
        Mount(quiet);
        Assert.DoesNotContain("Still on the way", Words(quiet));
    }

    /// <summary>[2026-12-25] Every boon there is can be offered, and the page draws a sign for it: Resist asked for a sign that does not exist, and the game stopped with the first Resist boon in the new look.</summary>
    [Fact]
    public void The_boon_page_draws_every_boon_there_is()
    {
        using var look = Seen.NewOne();
        var (award, _) = RogueShots.Contest(2);
        int chooser = RogueShots.Chooser(award);
        var view = award.ViewFor(chooser);
        foreach (var boon in Boons.All)
        {
            var page = RogueScreens.BoonAward(view with { Decisions = view.Decisions.Select(d => d with { Offers = new[] { boon, boon, boon } }).ToArray() }, chooser, (_, _, _) => { });
            Assert.Null(Record.Exception(() => Frame(Mount(page))));
            Assert.Contains(Boons.Describe(boon), Words(page));
        }
    }

    [Fact]
    public void The_boon_page_offers_three_for_each_decision_and_sends_the_choice_and_a_made_one_is_shut()
    {
        var (award, _) = RogueShots.Contest(2);
        int chooser = RogueShots.Chooser(award);
        var view = award.ViewFor(chooser);
        Assert.NotEmpty(view.Decisions);
        var sent = new List<(int Recipient, string Boon, bool Voting)>();
        var page = RogueScreens.BoonAward(view, chooser, (r, b, v) => sent.Add((r, b, v)));
        var ui = Mount(page);
        Assert.Equal(view.Decisions.Count * 3, page.Buttons.Keys.Count(k => k.StartsWith("Boon_", StringComparison.Ordinal)));                            // three offers a decision
        foreach (var d in view.Decisions)
        {
            Assert.Equal(3, d.Offers.Count);
            Assert.All(d.Offers, o => Assert.Contains(Boons.Describe(o), Words(page)));       // every offer shows Play's plain line
        }
        var first = view.Decisions[0];
        var pick = page.Buttons[$"Boon_{first.Recipient}_{first.Offers[1].Id}"];
        Assert.True(pick.IsEnabled);
        Click(ui, pick);
        Assert.Equal((first.Recipient, first.Offers[1].Id, first.Voting), Assert.Single(sent));
        // After the choice is in, Play says it is made and the same page shuts its buttons.
        award.PickBoon(chooser, first.Recipient, first.Offers[1].Id);
        var after = award.ViewFor(chooser);
        if (!first.Voting)
        {
            Assert.True(after.Decisions.First(d => d.Recipient == first.Recipient).Made);
            var shut = RogueScreens.BoonAward(after, chooser, (r, b, v) => sent.Add((r, b, v)));
            Mount(shut);
            Assert.Equal($"Boon_{first.Recipient}_{first.Offers[1].Id}", Assert.Single(shut.Buttons, b => b.Value.Text == "Your choice").Key);          // and which one was chosen
            Assert.All(shut.Buttons.Where(b => b.Key.StartsWith($"Boon_{first.Recipient}_", StringComparison.Ordinal)), b => Assert.False(b.Value.IsEnabled));
        }
        // CONTROL: a decision still owed has live buttons, and the page for a wizard owing nothing says so.
        Assert.All(view.Decisions.Where(d => !d.Made).SelectMany(d => d.Offers.Select(o => page.Buttons[$"Boon_{d.Recipient}_{o.Id}"])), b => Assert.True(b.IsEnabled));
    }

    [Fact]
    public void The_standings_page_orders_by_the_final_standings_and_names_the_winner()
    {
        var (over, _) = RogueShots.Contest(3);
        var view = over.ViewFor(0);
        Assert.Equal(ContestPhase.Over, view.Contest);
        bool back = false;
        var page = RogueScreens.Standings(view, 0, () => back = true);
        var ui = Mount(page);
        var expected = RunContest.FinalStandings(view.Scores.Select(s => (s.Id, s.Score)), view.Me.Seed).Select(s => RogueScreens.NameOf(view, s.Id)).ToArray();
        Assert.Equal(expected, Ranked(page, view));
        Assert.Equal("You won the run!", page.Lead);                                           // RoosterCat has the most points
        Click(ui, page.Buttons["StandingsBack"]);
        Assert.True(back);
        // CONTROL: seen from another wizard the winner is named instead.
        var other = RogueScreens.Standings(over.ViewFor(1), 1, () => { });
        Assert.Equal("RoosterCat won the run.", other.Lead);
    }

    [Fact]
    public void The_active_boon_is_shown_on_the_map_side_and_none_says_so_and_a_solo_map_has_no_such_board()
    {
        var (running, _) = RogueShots.Contest(0);
        var good = Boons.All.First(b => b.Kind == BoonKind.Good);
        var view = running.ViewFor(0) with { MyBoon = good };
        var map = RogueShots.MapWith(view.Me, view, 0, competitive: true);
        Mount(map);
        Assert.Contains(Words(map), w => w.EndsWith(good.Name, StringComparison.Ordinal));
        Assert.Contains(Words(map), w => w.StartsWith(Boons.Describe(good), StringComparison.Ordinal));
        Assert.Contains(Board, Words(map));
        // CONTROL: no boon.
        var none = RogueShots.MapWith(running.ViewFor(0).Me, running.ViewFor(0), 0, competitive: true);
        Mount(none);
        Assert.True(SaysNoBoon(none));
        Assert.DoesNotContain(Words(none), w => w.EndsWith(good.Name, StringComparison.Ordinal));
        // CONTROL: a solo map (no extra board) is as it was: the list of the kinds of place, no scoreboard.
        var solo = new RunMapPage(view.Me, PlaySpeed.Normal, Pack);
        Mount(solo);
        Assert.DoesNotContain(Board, Words(solo));
        Assert.Contains(Seen.New ? "Anything" : "Mystery", Words(solo));
        Assert.True(solo.BackpackButton.IsEnabled);
    }

    // ---------------------------------------------------------------- the co-op pages

    [Fact]
    public void The_party_shows_every_wizard_and_says_who_is_knocked_out_and_the_backpack_is_open_in_a_party_run()
    {
        var coop = RogueShots.CoopView();
        var party = RogueScreens.Party(coop, 0);
        Mount(party);
        var names = new[] { "RoosterCat, level", "Ben, level", "Cleo, level" };
        Assert.All(names, n => Assert.Contains(Words(party), w => w.StartsWith(n, StringComparison.Ordinal)));
        Assert.Single(Words(party), w => w.StartsWith("Knocked out", StringComparison.Ordinal));      // Cleo is down
        // CONTROL: with nobody down no wizard is called knocked out.
        var well = RogueScreens.Party(coop with { Party = coop.Party.Select(m => m with { Down = false, Health = m.MaxHealth }).ToArray() }, 0);
        Mount(well);
        Assert.DoesNotContain(Words(well), w => w.StartsWith("Knocked out", StringComparison.Ordinal));

        var map = RogueShots.MapWith(coop.Me, coop, 0, competitive: false);
        Mount(map);
        Assert.True(map.BackpackButton.IsEnabled);                                            // [F2/V9] it was shut ("the party shares one road"); now it opens: only the road is shared
        Assert.Single(Words(map), w => w.StartsWith("Knocked out", StringComparison.Ordinal));
    }

    [Fact]
    public void The_coop_node_page_sends_the_players_own_choices_and_a_wizard_who_pressed_Move_on_waits()
    {
        var coop = RogueShots.CoopView();
        var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        _open.Add(lobby);
        var node = Runs.NextNodes(coop.Me)[0];
        var rich = coop.Me with { Gold = 400 };
        CoopNodeState Cards() { var ui = new CoopNodeState(); ui.Tab.Choose("Cards"); return ui; }
        var shop = RogueScreens.CoopNode(coop with { Me = rich, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(rich, node, Pack) }, 0, lobby, Pack, Cards());
        Mount(shop);
        var buys = shop.Buttons.Where(b => b.Key.StartsWith("Buy_", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(buys);
        Assert.All(buys, b => Assert.True(b.Value.IsEnabled));                                 // 400 gold buys any shelf card
        Assert.Equal("Move on", shop.Buttons["NodeLeave"].Text);
        Assert.Contains("Everybody has to press Move on. Still missing: you, Ben and Cleo.", Words(shop));
        Assert.True(shop.Buttons["NodeLeave"].IsEnabled);
        // CONTROL: with no gold nothing can be bought, and a wizard who has pressed Move on waits.
        var poor = coop.Me with { Gold = 0 };
        var broke = RogueScreens.CoopNode(coop with { Me = poor, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(poor, node, Pack), Done = new[] { 0 } }, 0, lobby, Pack, Cards());
        Mount(broke);
        Assert.All(broke.Buttons.Where(b => b.Key.StartsWith("Buy_", StringComparison.Ordinal)), b => Assert.False(b.Value.IsEnabled));
        Assert.False(broke.Buttons["NodeLeave"].IsEnabled);
        Assert.StartsWith("Waiting", broke.Buttons["NodeLeave"].Text);
        // Every node kind has its own buttons: a chest takes gear, a story chooses, a campfire only moves on.
        var geared = Runs.New(7, "fire", 2, Pack);                                              // level 50: the chest has gear for it
        var chestNode = node with { Level = geared.Level };
        var chest = RogueScreens.CoopNode(coop with { Me = geared, Phase = RoguePhase.AtNode, NodeKind = EventKind.Treasure, Node = chestNode, Chest = RunEvents.Chest(geared, chestNode, Pack) }, 0, lobby, Pack);
        Assert.Contains(chest.Buttons.Keys, k => k.StartsWith(Key("Gear_"), StringComparison.Ordinal));
        var story = RogueScreens.CoopNode(coop with { Phase = RoguePhase.AtNode, NodeKind = EventKind.Mystery, Story = Stories.All[0] }, 0, lobby, Pack);
        Assert.Contains("Story_0", Seen.New ? Seen.Ids(story) : story.Buttons.Keys);
        var fire = RogueScreens.CoopNode(coop with { Phase = RoguePhase.AtNode, NodeKind = EventKind.Campfire, Node = node }, 0, lobby, Pack);
        Assert.Equal(new[] { "CampFill", "CampRest", "CampStrengthen", "NodeLeave", "Potion" }, fire.Buttons.Keys.Concat(Seen.Ids(fire, "Potion")).Where(k => k is not ("Menu" or "Cog")).Order(StringComparer.Ordinal));          // [F3/G9] a campfire has its three choices, then the bottles and Move on
    }

    // ---------------------------------------------------------------- the boon in the solo pages

    [Fact]
    public void The_boon_reaches_the_bazaar_prices_and_the_campfire_rest_and_no_boon_is_the_solo_page()
    {
        var run = Runs.New(7, "fire", 1, Pack);
        var node = new MapNode(40, 5, 2, EventKind.Bazaar, run.Level, Array.Empty<int>());
        var plain = new RunEventPage(run, node, Pack);
        var cheap = new RunEventPage(run, node, Pack, Boons.ById("G11"));
        var dear = new RunEventPage(run, node, Pack, Boons.ById("B9"));
        int first(RunEventPage p) => p.Stock.Spells[0].Price;
        Assert.True(first(cheap) < first(plain), $"Friendly Merchant: {first(cheap)} against {first(plain)}");
        Assert.True(first(dear) > first(plain), $"Price Gouger: {first(dear)} against {first(plain)}");
        Assert.Equal(first(plain), first(new RunEventPage(run, node, Pack, Boons.ById("G1"))));       // CONTROL: a boon of another kind leaves the shelves alone

        // The campfire: Deep Rest mends more than the plain rest, Restless Night less.
        var hurt = run with { Health = 1 };
        var fireNode = node with { Kind = EventKind.Campfire };
        int Healed(Boon? boon)
        {
            var page = new RunEventPage(hurt, fireNode, Pack, boon);
            StepResult? step = null;
            page.Finished += s => step = s;
            var ui = Mount(page);
            Click(ui, page.Button("CampRest")!);
            return step!.Run.Health;
        }
        int none = Healed(null);
        Assert.True(Healed(Boons.ById("G12")) > none);
        Assert.True(Healed(Boons.ById("B10")) < none);
    }

    // ---------------------------------------------------------------- every page drawn

    [Fact]
    public void Every_new_page_is_drawn_at_three_window_sizes_and_fits()
    {
        string? folder = Environment.GetEnvironmentVariable("WIZARDSDUEL_ROGUE_SHOTS");
        if (folder is not null) Directory.CreateDirectory(folder);
        var names = new List<string>();
        foreach (var (name, page) in RogueShots.Pages(Found, (pack, choices) => Host2(pack, choices)))
        {
            names.Add(name);
            foreach (var (w, h) in Sizes)
            {
                var rgba = ChromeSheet.Render(page, w, h);
                Assert.True(rgba.Length == w * h * 4 && DistinctColours(rgba) > 40, $"{name} at {w}x{h} came out blank");
                if (folder is not null) PngWriter.WriteFile(Path.Combine(folder, $"{name}_{w}x{h}.png"), rgba, w, h);
                // Nothing on show hangs out of the window: every word lies inside it, unless it is in a scroller (which scrolls it) or a shrunk side board.
                foreach (var t in All<TextBlock>(page).Where(t => t.Text.Length > 0 && !InsideScroll(t) && !t.Text.StartsWith("Lv ", StringComparison.Ordinal) && !(page is RunMapPage && InsideVote(t))))     // a map's places (and the vote markers under them) scroll in their own view
                {
                    var box = HoverTip.OnScreen(t);
                    if (Seen.New && box.IsEmpty) continue;                 // a part of a card of the old look, not shown
                    Assert.True(box.Right <= w + 1 && box.Bottom <= h + 1 && box.X >= -1 && box.Y >= -1, $"{name} at {w}x{h}: \"{t.Text}\" lies outside the window at {box}");
                }
            }
        }
        Assert.True(names.Count >= 20, $"only {names.Count} pages: {string.Join(", ", names)}");
        Assert.Equal(names.Count, names.Distinct().Count());
        // CONTROL: a page with a word far below the window is caught by the same check.
        var low = new Grid();
        low.Children.Add(new TextBlock { Text = "below", Margin = new Thickness(10, 3000, 0, 0) });
        ChromeSheet.Render(low, W, H);
        Assert.True(HoverTip.OnScreen(All<TextBlock>(low)[0]).Bottom > H + 1);
    }

    private HostLobby Host2(ContentPack pack, DuelChoices choices)
    {
        var lobby = HostLobby.Open(pack, "RoosterCat", choices, out string? why, port: 0) ?? throw new InvalidOperationException(why);
        _open.Add(lobby);
        return lobby;
    }

    private static int DistinctColours(byte[] rgba, int cap = 200)
    {
        var seen = new HashSet<uint>();
        for (int i = 0; i + 3 < rgba.Length && seen.Count < cap; i += 4) seen.Add((uint)(rgba[i] | rgba[i + 1] << 8 | rgba[i + 2] << 16 | rgba[i + 3] << 24));
        return seen.Count;
    }

    private static bool InsideVote(Element e)
    {
        for (var p = e.Parent; p is not null; p = p.Parent) if (p is VoteMarker) return true;
        return false;
    }

    private static bool InsideScroll(Element e)
    {
        for (var p = e.Parent; p is not null; p = p.Parent) if (p is ScrollViewer) return true;
        return false;
    }

    // ---------------------------------------------------------------- the router, over real lobbies

    private AppRouter Router(string computer, string who, Func<Settings, Settings>? tweak = null)
    {
        string at = Path.Combine(_root, computer);
        var start = new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn(who, out _)!.Name };
        (tweak?.Invoke(start) ?? start).Save(at);
        var router = new AppRouter(at, title: true) { DuelClock = () => _now, HostPort = 0 };
        router.Host.Layout(W, H);
        _routers.Add(router);
        return router;
    }

    /// <summary>Presses the board of a place of the bazaar and returns the page that shows it.</summary>
    private RogueBoardPage OpenPlace(AppRouter host, string place)
    {
        ClickElement(host, ((RogueBoardPage)host.Current).Buttons[$"BazaarTab_{place}"]);
        Assert.True(Pump(() => host.Current is RogueBoardPage p && p.Buttons[$"BazaarTab_{place}"].On(), host), place);
        return (RogueBoardPage)host.Current;
    }

    private static void ClickElement(AppRouter router, Element e)
    {
        router.Host.Layout(W, H);
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static void ClickButton(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var b = Find<ActionButton>(router.Root, x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}");
        Assert.True(b.IsEnabled, $"{text}: {b.ToolTip}");
        ClickElement(router, b);
    }

    private void Frame(AppRouter router, double seconds = 0.05)
    {
        _now = _now.AddMilliseconds(seconds * 1000);
        router.Tick(seconds);
        router.Host.Layout(W, H);
    }

    private bool Pump(Func<bool> until, params AppRouter[] routers) => Pump(until, 15, routers);

    private bool Pump(Func<bool> until, double wallSeconds, params AppRouter[] routers)
    {
        var wall = Stopwatch.StartNew();
        while (!until())
        {
            if (wall.Elapsed.TotalSeconds > wallSeconds) return false;
            foreach (var r in routers) Frame(r);
            Thread.Sleep(5);
        }
        return true;
    }

    /// <summary>[F3/G1] A co-op run opens with every wizard's start pack on the screen before the first road vote: each takes it whole (the board the solo start page has).</summary>
    private void TakeStartPacks(params AppRouter[] routers)
    {
        Assert.True(Pump(() => routers.All(r => r.Current is RewardPickPage), routers), $"each wizard opens with the start pack: {string.Join(" / ", routers.Select(r => r.CurrentRoute))}");
        foreach (var r in routers) ClickButton(r, "Take them all");
        // The router's view of the wizard catches up with Play's (the pack's cards arrive with the next view) before a test goes on to edit the deck from it.
        Assert.True(Pump(() => routers.All(r => TotalCards(r.MultiView!.Me) == TotalCards(StateOf(r.Lobby!).RunOf(r.Lobby!.Me.Id))), routers), "the screen's wizard is Play's wizard");
    }

    private static bool OnBoard(AppRouter router) => router.CurrentRoute == AppRouter.Route.RogueBoard;

    /// <summary>A host router and a guest router in one lobby, on the roguelike page in the mode asked.</summary>
    private (AppRouter Host, AppRouter Guest) OnTheRoguelikePage(RoguelikeMode mode)
    {
        var host = Router("one", "RoosterCat");
        var guest = Router("two", "Ben");
        ClickButton(host, "Play with others");
        ClickButton(host, "Open a lobby");
        Assert.Equal(AppRouter.Route.Modes, host.CurrentRoute);
        ClickButton(guest, "Play with others");
        var others = Assert.IsType<OthersPage>(guest.Current);
        others.Address = $"127.0.0.1:{((HostLobby)host.Lobby!).Port}";
        ClickButton(guest, "Join");
        Assert.True(Pump(() => guest.Lobby is not null && guest.CurrentRoute == AppRouter.Route.Modes, host, guest), $"the guest did not get into the lobby: {guest.CurrentRoute}");
        Assert.True(Pump(() => host.Lobby!.State.People.Count == 2, host, guest));
        ((ModesPage)host.Current).ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        host.Host.Layout(W, H);
        ClickButton(host, "Go");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RogueLobby && guest.CurrentRoute == AppRouter.Route.RogueLobby, host, guest), $"{host.CurrentRoute} / {guest.CurrentRoute}");
        if (mode == RoguelikeMode.Coop) ((RogueLobbyScreen)host.Current).ModeButtons.Single(m => m.Mode == RoguelikeMode.Coop).Pick.Tap();
        Assert.True(Pump(() => guest.Lobby!.State.Roguelike == mode, host, guest));
        return (host, guest);
    }

    [Fact]
    public void A_competitive_run_starts_on_both_routers_and_each_player_gets_their_own_start_pack_then_the_map_with_the_scoreboard()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunReward && guest.CurrentRoute == AppRouter.Route.RunReward, host, guest), "each wizard opens with their own start pack");
        Assert.True(host.InMultiRun && guest.InMultiRun);
        Assert.Equal(RoguelikeMode.Competitive, host.MultiView!.Mode);
        Assert.Equal(host.MultiView.Me.Seed, guest.MultiView!.Me.Seed);                     // one shared run seed
        Assert.Null(host.CurrentRun);                                                       // the solo run slot is untouched
        foreach (var r in new[] { host, guest }) { ClickButton(r, "Collection only"); ClickButton(r, "Take them all"); }
        Assert.Equal(AppRouter.Route.RunMap, host.CurrentRoute);
        Assert.Equal(AppRouter.Route.RunMap, guest.CurrentRoute);
        var map = Assert.IsType<RunMapPage>(host.Current);
        Assert.Contains(Board, Words(map));                                          // the live scoreboard is in the side
        Assert.Contains("RoosterCat", Words(map));
        Assert.Contains("Ben", Words(map));
        Assert.True(SaysNoBoon(map));
        Assert.Null(host.CurrentRun);
        Assert.False(host.Rogue.Exists("RoosterCat"), "no solo run save was written");

        // Both wizards report that they reached PvP round 0: the host seats the duels and both routers show the duel screen.
        host.Lobby!.ReportProgress(0, new PlayerScore(5), host.MultiRun!);
        guest.Lobby!.ReportProgress(0, new PlayerScore(4), guest.MultiRun!);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, host, guest), $"the PvP duel is on both screens: {host.CurrentRoute} / {guest.CurrentRoute}");
    }

    /// <summary>[user 2026-12-18] From row 3 only PvP rooms are open; the first wizard to enter one waits, and when the other enters theirs the two fight each other. CONTROL: alone at the gate there is no duel yet.</summary>
    [Fact]
    public void In_a_competitive_run_every_room_of_the_4th_row_is_the_pvp_duel_against_the_other_player()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunReward && guest.CurrentRoute == AppRouter.Route.RunReward, host, guest));
        foreach (var r in new[] { host, guest }) { ClickButton(r, "Collection only"); ClickButton(r, "Take them all"); }
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (var r in new[] { host, guest })                                            // both stand on row 3 now
        {
            var run = r.MultiRun!;
            typeof(AppRouter).GetField("mRun", Hidden)!.SetValue(r, run with { At = run.Map.Nodes.First(n => n.Row == 3).Id });
            typeof(AppRouter).GetMethod("ShowMultiMap", Hidden)!.Invoke(r, new object?[] { null });
            var open = Assert.IsType<RunMapPage>(r.Current).Nodes.Where(n => n.Clickable).ToArray();
            Assert.NotEmpty(open);
            Assert.All(open, n => Assert.Equal((4, EventKind.PvPDuel), (n.Node.Row, n.Node.Kind)));
        }
        void Enter(AppRouter r) => typeof(AppRouter).GetMethod("MultiEnterNode", Hidden)!.Invoke(r, new object[] { ((RunMapPage)r.Current).Nodes.First(n => n.Clickable).Node });
        Enter(host);
        Pump(() => false, 0.5, host, guest);
        Assert.Equal(AppRouter.Route.RogueBoard, host.CurrentRoute);                        // waiting at the round, no fight against a computer
        Assert.Contains("Waiting at the PvP round", Words(host.Current));
        Enter(guest);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, host, guest), $"the two meet: {host.CurrentRoute} / {guest.CurrentRoute}");
        var plan = host.Session!.Plan;
        Assert.Equal(new[] { "Ben", "RoosterCat" }, plan.SideA.Concat(plan.SideB).Select(s => s.Person).Order().ToArray());
        Assert.Equal(0, host.MultiView!.Scores.Sum(s => s.Score.Total));                    // entering the room gave no point

        // The room pays its winner like a normal duel: gold, XP and a card pick before the map. CONTROL: the loser goes straight to the map with nothing.
        Sketch.Answer = _ => true;
        var before = host.MultiRun!;
        Assert.True(Pump(() => ((DuelScreen)host.Current).InputShown || ((DuelScreen)guest.Current).InputShown, host, guest));
        var (loser, winner) = ((DuelScreen)host.Current).InputShown ? (host, guest) : (guest, host);
        ClickElement(loser, ((DuelScreen)loser.Current).FleeButton);
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Boons for the round" } && guest.Current is RogueBoardPage { Title: "Boons for the round" }, host, guest));
        // The boons do not cut off the duel of whoever sees its end a little later: both have told that they are back, or a guest would be thrown out at the next round.
        Assert.True(Pump(() => new[] { host, guest }.All(r => r.Lobby!.State is { Live: null or { Count: 0 } } s && s.People.All(p => !p.InDuel)), 3, host, guest), "nobody is still in the duel");
        ClickElement(winner, ((RogueBoardPage)winner.Current).Buttons.First(b => b.Key.StartsWith("Boon_", StringComparison.Ordinal)).Value);
        Pump(() => false, 0.3, host, guest);
        ClickElement(loser, ((RogueBoardPage)loser.Current).Buttons.First(b => b.Key.StartsWith("Boon_", StringComparison.Ordinal)).Value);
        Assert.True(Pump(() => winner.Current is RewardPickPage && loser.Current is RunMapPage, host, guest), $"the winner picks a card: {winner.CurrentRoute} / {loser.CurrentRoute}");
        Assert.True(winner.MultiRun!.Gold > 0 && winner.MultiRun.Level > before.Level);
        Assert.Equal((0, before.Level), (loser.MultiRun!.Gold, loser.MultiRun.Level));
        for (int guard = 0; winner.Current is RewardPickPage page && guard < 30; guard++)
        {
            if (page.IsPack) { page.ChoosePackKind(page.PackKindButtons.Keys.First()); ClickElement(winner, page.ContinueButton!); }
            else if (page.Cards.Count == 0) ClickElement(winner, page.ContinueButton!);
            else page.Take(0);
        }
        Assert.Equal(AppRouter.Route.RunMap, winner.CurrentRoute);                           // back on the map, not at the gate again
        int id = winner.Lobby!.Me.Id;
        Assert.True(Pump(() => winner.MultiView!.Me.Collection.Values.Sum() == winner.MultiRun!.Collection.Values.Sum(), host, guest), "the picked cards are in the run the lobby holds");
        Assert.Equal((winner.MultiRun!.Gold, winner.MultiRun.Level), loser.MultiView!.Party.Where(m => m.Id == id).Select(m => (m.Gold, m.Level)).Single());      // and the other computer sees the same pay
        Assert.Equal(ContestPhase.Running, winner.MultiView!.Contest);
    }

    /// <summary>[0.8.4.4] The other computer is done with the duel first and its result brings the boons: whoever still sees the end of the duel sees it out, gets the boon page then, and has told that they are back. Before, the
    /// boon page cut the duel off, the lobby kept them in it for ever, and a guest was thrown out when the next round's duel came.</summary>
    [Fact]
    public void The_boons_wait_for_whoever_still_sees_the_end_of_the_pvp_duel()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunReward && guest.CurrentRoute == AppRouter.Route.RunReward, host, guest));
        foreach (var r in new[] { host, guest }) { ClickButton(r, "Collection only"); ClickButton(r, "Take them all"); }
        host.Lobby!.ReportProgress(0, new PlayerScore(5), host.MultiRun!);
        guest.Lobby!.ReportProgress(0, new PlayerScore(4), guest.MultiRun!);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, host, guest));
        host.Lobby.RogueDone(new DuelStep.DuelOver(1, 1, true) { Before = null!, After = null! });
        Assert.True(Pump(() => guest.MultiView!.Contest == ContestPhase.Awarding, host, guest), "the boons are on");
        Pump(() => false, 0.5, host, guest);
        Assert.Equal(AppRouter.Route.Duel, guest.CurrentRoute);
        Assert.False(guest.Session!.IsOtherSideGone);
        foreach (var r in new[] { host, guest }) r.Session!.Flee();                 // each sees an end of its own
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Boons for the round" } && guest.Current is RogueBoardPage { Title: "Boons for the round" }, host, guest), "both get the boon page");
        Assert.True(Pump(() => new[] { host, guest }.All(r => r.Lobby!.State is { Live: null or { Count: 0 } } s && s.People.All(p => !p.InDuel)), host, guest), "nobody is still in the duel");
    }

    [Fact]
    public void A_competitive_pvp_duel_ends_into_the_boon_award_and_back_to_the_run()
    {
        Sketch.Answer = _ => true;
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunReward && guest.CurrentRoute == AppRouter.Route.RunReward, host, guest));
        foreach (var r in new[] { host, guest }) { ClickButton(r, "Collection only"); ClickButton(r, "Take them all"); }
        Assert.All(new[] { host, guest }, r => Assert.True(SaysNoBoon(r.Current)));      // CONTROL: before the round neither wears a boon
        host.Lobby!.ReportProgress(0, new PlayerScore(5), host.MultiRun!);
        guest.Lobby!.ReportProgress(0, new PlayerScore(4), guest.MultiRun!);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, host, guest));
        // Whoever may choose first flees the PvP duel (the Flee board), so the other wins it. Both duels end, the result goes to the lobby, and both see the boon award.
        var hostDuel = Assert.IsType<DuelScreen>(host.Current);
        var guestDuel = Assert.IsType<DuelScreen>(guest.Current);
        Assert.True(Pump(() => hostDuel.InputShown || guestDuel.InputShown, host, guest), "the PvP duel waits for a choice");
        var (loser, winner) = hostDuel.InputShown ? (host, guest) : (guest, host);
        ClickElement(loser, ((DuelScreen)loser.Current).FleeButton);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RogueBoard && guest.CurrentRoute == AppRouter.Route.RogueBoard, host, guest), $"after the duel: {host.CurrentRoute} / {guest.CurrentRoute}");
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Boons for the round" } && guest.Current is RogueBoardPage { Title: "Boons for the round" }, host, guest), "both wizards get the boon page");
        // Each owes one pick for the other: the winner picks the loser's BAD boon, the loser picks the winner's GOOD one (Play's rule); each page offers three, for the other wizard.
        var (winnerBoons, loserBoons) = ((RogueBoardPage)winner.Current, (RogueBoardPage)loser.Current);
        Assert.Equal(3, winnerBoons.Buttons.Keys.Count(k => k is not ("Menu" or "Cog")));
        Assert.Equal(3, loserBoons.Buttons.Keys.Count(k => k is not ("Menu" or "Cog")));
        Assert.All(winnerBoons.Buttons.Keys.Where(k => k is not ("Menu" or "Cog")), k => Assert.StartsWith($"Boon_{loser.Lobby!.Me.Id}_", k));
        Assert.All(loserBoons.Buttons.Keys.Where(k => k is not ("Menu" or "Cog")), k => Assert.StartsWith($"Boon_{winner.Lobby!.Me.Id}_", k));
        Assert.Contains(Words(winnerBoons), w => Seen.New ? w.StartsWith("Choose for ", StringComparison.Ordinal) : w.StartsWith("Choose ", StringComparison.Ordinal) && w.EndsWith("boon", StringComparison.Ordinal));
        ClickElement(winner, winnerBoons.Buttons.First(b => b.Key is not ("Menu" or "Cog")).Value);
        Assert.True(Pump(() => winner.Current is RogueBoardPage { Title: "Boons for the round" }, host, guest));
        ClickElement(loser, loserBoons.Buttons.First(b => b.Key is not ("Menu" or "Cog")).Value);
        // The round is over: both are back on their maps, the loser wears a BAD boon (on the map side) and the winner a GOOD one.
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunMap && guest.CurrentRoute == AppRouter.Route.RunMap, host, guest), $"back to the run: {host.CurrentRoute} / {guest.CurrentRoute}");
        Assert.Equal(BoonKind.Bad, loser.MultiView!.MyBoon!.Kind);
        Assert.Equal(BoonKind.Good, winner.MultiView!.MyBoon!.Kind);
        Assert.Contains(Seen.New ? $"Your boon: {loser.MultiView.MyBoon.Name}" : loser.MultiView.MyBoon.Name, Words(loser.Current));                // the boon is on the map side
        Assert.Contains(Seen.New ? $"Your boon: {winner.MultiView.MyBoon.Name}" : winner.MultiView.MyBoon.Name, Words(winner.Current));
    }

    [Fact]
    public void A_coop_run_starts_on_both_routers_with_the_party_map_a_vote_and_a_shared_fight()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        TakeStartPacks(host, guest);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunMap && guest.CurrentRoute == AppRouter.Route.RunMap, host, guest), $"both show the party's map: {host.CurrentRoute} / {guest.CurrentRoute}");
        var map = Assert.IsType<RunMapPage>(host.Current);
        Assert.Contains("The party", Words(map));                                           // the party in the side
        Assert.Contains(Words(map), w => Seen.New ? w == "Ben" : w.StartsWith("Ben, level", StringComparison.Ordinal));
        Assert.True(map.BackpackButton.IsEnabled);                                            // [F2/V9] it was shut ("the party shares one road"); now it opens: only the road is shared
        var open = map.Nodes.First(n => n.Clickable);
        int id = open.Node.Id;
        // Each player votes for the same open place: the vote is sent and the router waits for the party.
        open.Element.Tap();
        Assert.True(Pump(() => OnBoard(host), host, guest), "the voter waits for the rest");
        Assert.Equal("Your vote is in", ((RogueBoardPage)host.Current).Title);
        Assert.Equal(AppRouter.Route.RunMap, guest.CurrentRoute);
        Assert.IsType<RunMapPage>(guest.Current).Nodes.First(n => n.Node.Id == id).Element.Tap();
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, host, guest), $"the party's fight is on both screens: {host.CurrentRoute} / {guest.CurrentRoute}");
        // [F2/V3] The online fight has the turn clock: whoever is to choose sees the seconds run (it was 0 before the plans carried the 30 seconds).
        var (hostDuel, guestDuel) = (Assert.IsType<DuelScreen>(host.Current), Assert.IsType<DuelScreen>(guest.Current));
        Assert.True(Pump(() => hostDuel.InputShown || guestDuel.InputShown, host, guest), "someone is asked to choose");
        var choosing = hostDuel.InputShown ? hostDuel : guestDuel;
        Assert.True(Pump(() => choosing.TurnClockShown.Seconds > 0, host, guest), "the clock runs");
        Assert.InRange(choosing.TurnClockShown.Seconds, 1, 30);
    }

    [Fact]
    public void Leaving_a_run_with_others_asks_first_and_leaves_the_lobby_and_the_solo_save_is_never_touched()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        TakeStartPacks(host, guest);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunMap && guest.CurrentRoute == AppRouter.Route.RunMap, host, guest));
        var asked = new List<string>();
        Sketch.Answer = text => { asked.Add(text); return false; };
        guest.GoToMenu();                                                                    // Menu / Esc: asked, and the answer "Stay"
        Assert.Single(asked);
        Assert.Equal(AppRouter.Route.RunMap, guest.CurrentRoute);
        Assert.NotNull(guest.Lobby);
        Sketch.Answer = text => { asked.Add(text); return true; };
        guest.GoToMenu();                                                                    // the answer "Leave"
        Assert.Equal(2, asked.Count);
        Assert.Equal(AppRouter.Route.Title, guest.CurrentRoute);
        Assert.Null(guest.Lobby);
        Assert.False(guest.InMultiRun);
        Assert.False(guest.Rogue.Exists("Ben"));
        Assert.Null(guest.CurrentRun);
    }

    // ---------------------------------------------------------------- [F1/W2] the host's pool file drives the online run

    // A pool fixture that MOVES a real card off its shipped lane and carries a gear pool row: RunPools.Of(pack).HasGearPools is true (the built-in Pack has neither).
    private const string PoolFixture = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{"death":{"7":["death.three-day-flu"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},
         "gear":{"pools":{"fire":{"5":["custom.gear.flametest"]}}}}
        """;

    private string WritePool(string name, string text)
    {
        Directory.CreateDirectory(_root);
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void The_host_seam_gives_the_pool_files_bytes_and_the_embedded_default_when_there_is_no_usable_file()
    {
        var router = Router("seam", "RoosterCat");
        // NO seam and a test folder: nothing is read from Documents, the host still has the embedded default (online ALWAYS has a pool).
        Assert.Equal(SampleContent.DefaultRoguePoolBytes, router.RoguePoolBytes);
        // A fixture file: its bytes, byte for byte.
        router.PoolFileForTest = WritePool("fixture.json", PoolFixture);
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes(PoolFixture), router.RoguePoolBytes);
        Assert.NotEqual(SampleContent.DefaultRoguePoolBytes, router.RoguePoolBytes);     // CONTROL: the file, not the default
        // A missing file and a broken one both fall to the default, never to nothing.
        router.PoolFileForTest = Path.Combine(_root, "missing.json");
        Assert.Equal(SampleContent.DefaultRoguePoolBytes, router.RoguePoolBytes);
        router.PoolFileForTest = WritePool("broken.json", "{ this is not json");
        Assert.Equal(SampleContent.DefaultRoguePoolBytes, router.RoguePoolBytes);
    }

    [Fact]
    public void An_online_run_started_by_a_host_with_a_pool_file_plays_on_that_files_pack_on_both_routers_and_the_lobby_pack_stays_built_in()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        host.PoolFileForTest = WritePool("host-pool.json", PoolFixture);
        Pump(() => false, 0.3, host, guest);
        // CONTROL (before the run): the run pack is still the built-in pack with no pools on both, and so is MultiPack.
        Assert.Null(RunPools.Of(host.Lobby!.RunCards));
        Assert.Null(RunPools.Of(guest.Lobby!.RunCards));
        Assert.Null(RunPools.Of(host.MultiPack));

        ClickButton(host, "Start the run");
        TakeStartPacks(host, guest);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunMap && guest.CurrentRoute == AppRouter.Route.RunMap, host, guest), $"both show the party's map: {host.CurrentRoute} / {guest.CurrentRoute}");
        foreach (var r in new[] { host, guest })
        {
            var pools = RunPools.Of(r.MultiPack);
            Assert.NotNull(pools);                                                       // this FAILS without W2: MultiPack was the lobby's built-in pack, RunPools.Of null
            Assert.True(pools!.HasGearPools);
            Assert.Same(r.Lobby!.RunCards, r.MultiPack);                                 // MultiPack reads the RUN pack
            Assert.Null(RunPools.Of(r.Lobby.Cards));                                     // the lobby (PvP/draft) pack is untouched
        }
        Assert.Equal(7, host.MultiPack.Spell("death.three-day-flu").Level);              // the host's file moved the card; the guest got it over the wire, not from a file
        Assert.Equal(7, guest.MultiPack.Spell("death.three-day-flu").Level);
        Assert.NotEqual(7, SampleContent.StarterPack.Spell("death.three-day-flu").Level);
    }

    [Fact]
    public void A_guest_that_cannot_read_the_hosts_pools_is_told_and_no_run_begins_on_either_router()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        var asked = new List<string>();
        Sketch.Answer = text => { asked.Add(text); return true; };
        host.PoolFileForTest = WritePool("host-pool.json", PoolFixture);
        Pump(() => false, 0.3, host, guest);
        // Play's test seam (internal to Play, so reached by reflection here): the guest RECEIVES corrupt chunks while the host stamps the real hash.
        typeof(HostLobby).GetField("ManglePoolBytesForTest", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(host.Lobby, new Func<byte[], byte[]>(bytes => { var bad = (byte[])bytes.Clone(); bad[bad.Length / 2] ^= 0x55; return bad; }));
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => asked.Any(a => a.Contains("could not be read")) && asked.Any(a => a.Contains("could not be shared")), host, guest), "the guest and the host were told: " + string.Join(" | ", asked));
        Pump(() => false, 0.3, host, guest);
        Assert.False(host.InMultiRun || guest.InMultiRun);                                // nobody began
        Assert.Equal(AppRouter.Route.RogueLobby, host.CurrentRoute);                      // both are back on the roguelike page
        Assert.Equal(AppRouter.Route.RogueLobby, guest.CurrentRoute);
        Assert.Null(RunPools.Of(guest.Lobby!.RunCards));                                  // and the run pack is still the built-in one
        Assert.Single(asked, a => a.Contains("could not be read"));                       // the guest is told what happened to it (its own words)
        Assert.Contains(asked, a => a.Contains("could not be shared"));                   // the host is told why the run did not start (Play also relays that note to the guest)
    }

    // ---------------------------------------------------------------- [F2] the co-op bug list on the OpenGL screens (V3 V4 V5 V7 V8 V9)

    /// <summary>The first fight of a co-op run as Play builds it for the online party: the plan the host seats (30 seconds a turn), as a party of one.</summary>
    private static ArcanaDuel.Play.Roguelike.RunDuelPlan OnlineFightPlan(int seed = 1)
    {
        for (; seed < 200; seed++)
        {
            var s = RogueSession.StartCoop(1, seed, Pack, new[] { (0, "Zed", (string?)"fire") });
            if (s.LegalNodes().FirstOrDefault(n => n.Kind == EventKind.Duel) is not { } node) continue;
            s.VotePath(0, node.Id);
            s.MoveTo(s.ResolvePath()!.Value);
            return s.FightPlan();
        }
        throw new InvalidOperationException("no seed has a duel on its first row");
    }

    /// <summary>What a duel screen over this plan shows as the time left on the turn clock once the player is to choose (0 = no clock), with the clock of hand.</summary>
    private static int ClockSeconds(ArcanaDuel.Play.Roguelike.RunDuelPlan plan)
    {
        var now = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);
        using var session = DuelSession.Start(Pack, plan);
        var screen = new DuelScreen { Clock = () => now };
        var host = new UiHost { Root = screen };
        host.Layout(W, H);
        screen.Begin(session, PlaySpeed.Instant);
        host.Layout(W, H);
        var wall = Stopwatch.StartNew();
        while (!(screen.InputShown && session.IsChoosing) && wall.Elapsed.TotalSeconds < 30)
        {
            now = now.AddMilliseconds(50);
            host.Tick(0.05);
            if (screen.ActiveStep is null && !screen.InputShown) Thread.Sleep(0);
        }
        Assert.True(screen.InputShown && session.IsChoosing, "the player was never asked to choose");
        for (int i = 0; i < 4; i++) { now = now.AddMilliseconds(50); host.Tick(0.05); }       // a few frames: the clock is drawn from the session's own time to choose
        int seconds = screen.TurnClockShown.Seconds;
        screen.Stop();
        return seconds;
    }

    [Fact]
    public void F2_V3_an_online_coop_fight_shows_the_30_second_turn_clock_and_a_plan_without_one_shows_none()
    {
        var plan = OnlineFightPlan();
        Assert.Equal(Runs.OnlineTurnSeconds, plan.Plan.TurnSeconds);                       // Play stamps the online fight with the clock
        int shown = ClockSeconds(plan);
        Assert.InRange(shown, 28, 30);                                                     // the screen counts it down from the 30 seconds
        // CONTROL: the same fight with no time to choose (what the plan was before the fix) shows no clock, so this check can tell.
        Assert.Equal(0, ClockSeconds(plan with { Plan = plan.Plan with { TurnSeconds = 0 } }));
    }

    [Fact]
    public void F2_V4_the_coop_wait_page_has_a_Back_button_that_takes_the_player_back_to_the_map()
    {
        var coop = RogueShots.CoopView();
        bool back = false;
        var page = RogueScreens.CoopWait(coop, 0, "Your vote is in", "Waiting.", back: () => back = true);
        var ui = Mount(page);
        Assert.Equal("Back", page.Buttons[Key("VoteBack")].Text);
        Click(ui, page.Buttons[Key("VoteBack")]);
        Assert.True(back);
        // CONTROL: the wait pages that are no vote (the run begins, the fight is over) have no Back.
        Assert.DoesNotContain(RogueScreens.CoopWait(coop, 0, "The fight is over", "Waiting.").Buttons.Keys, k => k is not ("Menu" or "Cog"));
    }

    [Fact]
    public void F2_V4_a_coop_player_who_goes_Back_and_votes_again_changes_the_road_the_party_takes()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        TakeStartPacks(host, guest);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunMap && guest.CurrentRoute == AppRouter.Route.RunMap, host, guest));
        var map = Assert.IsType<RunMapPage>(host.Current);
        var open = map.Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).ToArray();
        Assert.True(open.Length >= 3);
        int first = open[^1], second = open[1];                                            // not the lowest id: a tie that falls to the host's vote would pick `first`
        map.Nodes.First(n => n.Node.Id == first).Element.Tap();
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Your vote is in" }, host, guest));
        var wait = (RogueBoardPage)host.Current;
        Assert.Contains("Back", wait.Buttons.Keys.Select(k => wait.Buttons[k].Text));
        ClickElement(host, wait.Buttons[Key("VoteBack")]);
        Assert.Equal(AppRouter.Route.RunMap, host.CurrentRoute);                           // back on the map, to pick again
        var again = Assert.IsType<RunMapPage>(host.Current);
        again.Nodes.First(n => n.Node.Id == second).Element.Tap();                         // the new vote travels to the host's session
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Your vote is in" }, host, guest));
        Assert.IsType<RunMapPage>(guest.Current).Nodes.First(n => n.Node.Id == second).Element.Tap();
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, host, guest), $"{host.CurrentRoute} / {guest.CurrentRoute}");
        // The party took the second road. Had the first vote stayed, the two votes would tie and the host's own vote (`first`) would win.
        Assert.Equal(second, FightingAt(host));
        Assert.NotEqual(first, FightingAt(host));
    }

    private static int? FightingAt(AppRouter router)
    {
        var state = typeof(Lobby).GetProperty("RogueState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(router.Lobby) as RogueSession;
        return state?.FightingAt?.Id;
    }

    [Fact]
    public void F2_V4_the_boon_page_has_Back_to_change_a_choice_that_is_in_and_the_new_one_is_sent()
    {
        var (award, _) = RogueShots.Contest(2);
        int chooser = RogueShots.Chooser(award);
        var first = award.ViewFor(chooser).Decisions.First(d => !d.Voting);
        award.PickBoon(chooser, first.Recipient, first.Offers[0].Id);
        var made = award.ViewFor(chooser);
        Assert.True(made.Decisions.First(d => d.Recipient == first.Recipient).Made);
        var sent = new List<(int Recipient, string Boon, bool Voting)>();
        bool backPressed = false;
        // The choice is in: its boards are shut and Back is there.
        var shut = RogueScreens.BoonAward(made, chooser, (r, b, v) => sent.Add((r, b, v)), changing: false, change: () => backPressed = true);
        var ui = Mount(shut);
        Assert.All(shut.Buttons.Where(b => b.Key.StartsWith($"Boon_{first.Recipient}_", StringComparison.Ordinal)), b => Assert.False(b.Value.IsEnabled));
        Click(ui, shut.Buttons[Key("BoonBack")]);
        Assert.True(backPressed);
        // Back pressed: the same page drawn in "changing" mode has the boards live again and no Back; the new pick goes out.
        var open = RogueScreens.BoonAward(made, chooser, (r, b, v) => sent.Add((r, b, v)), changing: true, change: () => backPressed = true);
        var ui2 = Mount(open);
        Assert.False(open.Buttons.ContainsKey(Key("BoonBack")));
        var pick = open.Buttons[$"Boon_{first.Recipient}_{first.Offers[2].Id}"];
        Assert.True(pick.IsEnabled);
        Click(ui2, pick);
        Assert.Equal((first.Recipient, first.Offers[2].Id, false), Assert.Single(sent));
        // CONTROL: with no choice made there is nothing to take back, so no Back.
        var (fresh, _) = RogueShots.Contest(2);
        Assert.False(RogueScreens.BoonAward(fresh.ViewFor(chooser), chooser, (_, _, _) => { }, change: () => { }).Buttons.ContainsKey(Key("BoonBack")));
    }

    [Fact]
    public void F2_V4_a_competitive_player_who_goes_Back_on_the_boon_page_changes_the_boon_the_other_wizard_gets()
    {
        Sketch.Answer = _ => true;
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunReward && guest.CurrentRoute == AppRouter.Route.RunReward, host, guest));
        foreach (var r in new[] { host, guest }) { ClickButton(r, "Collection only"); ClickButton(r, "Take them all"); }
        host.Lobby!.ReportProgress(0, new PlayerScore(5), host.MultiRun!);
        guest.Lobby!.ReportProgress(0, new PlayerScore(4), guest.MultiRun!);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, host, guest));
        var hostDuel = Assert.IsType<DuelScreen>(host.Current);
        var guestDuel = Assert.IsType<DuelScreen>(guest.Current);
        Assert.True(Pump(() => hostDuel.InputShown || guestDuel.InputShown, host, guest));
        var (loser, winner) = hostDuel.InputShown ? (host, guest) : (guest, host);
        ClickElement(loser, ((DuelScreen)loser.Current).FleeButton);
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Boons for the round" } && guest.Current is RogueBoardPage { Title: "Boons for the round" }, host, guest));
        var page = (RogueBoardPage)winner.Current;
        var keys = page.Buttons.Keys.Where(k => k.StartsWith("Boon_", StringComparison.Ordinal)).ToArray();
        string firstKey = keys[0], secondKey = keys[2];
        Assert.NotEqual(firstKey, secondKey);
        ClickElement(winner, page.Buttons[firstKey]);                                       // the winner picks the loser's boon...
        Assert.True(Pump(() => winner.Current is RogueBoardPage { } p && p.Buttons.ContainsKey(Key("BoonBack")), host, guest), "a choice that is in shows Back");
        ClickElement(winner, ((RogueBoardPage)winner.Current).Buttons[Key("BoonBack")]);        // ...changes their mind...
        Assert.True(((RogueBoardPage)winner.Current).Buttons[secondKey].IsEnabled, "Back opens the boards again");
        ClickElement(winner, ((RogueBoardPage)winner.Current).Buttons[secondKey]);         // ...and picks another
        var loserPage = (RogueBoardPage)loser.Current;
        ClickElement(loser, loserPage.Buttons.First(b => b.Key.StartsWith("Boon_", StringComparison.Ordinal)).Value);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunMap && guest.CurrentRoute == AppRouter.Route.RunMap, host, guest));
        string wanted = secondKey[(secondKey.LastIndexOf('_') + 1)..], notWanted = firstKey[(firstKey.LastIndexOf('_') + 1)..];
        Assert.Equal(wanted, loser.MultiView!.MyBoon!.Id);                                  // the loser got the SECOND pick
        Assert.NotEqual(notWanted, loser.MultiView.MyBoon.Id);
    }

    // ---- V5: the bazaar's reroll, shown (price, the reason when it is too dear) and the shelves drawn again

    [Fact]
    public void F2_V5_the_reroll_board_says_what_it_costs_and_why_it_is_shut_when_there_is_too_little_gold()
    {
        var coop = RogueShots.CoopView();
        var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        _open.Add(lobby);
        var node = Runs.NextNodes(coop.Me)[0];
        var rich = coop.Me with { Gold = 400 };
        var view = coop with { Me = rich, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(rich, node, Pack) };
        var state = new CoopNodeState();
        state.Observe(view);
        var open = RogueScreens.CoopNode(view, 0, lobby, Pack, state);
        Mount(open);
        Assert.Equal(Reroll(20), open.Buttons["RerollShelves"].Text);
        Assert.True(open.Buttons["RerollShelves"].IsEnabled);
        // [F3/G5] A reroll: Play reseeds the shelves, takes the gold and counts it in the view (Rerolls); the next one costs 20 more, read from that count.
        var again = view with { Me = rich with { Gold = 380 }, Shop = Bazaar.Stock(rich, node, Pack, 1), Rerolls = 1 };
        Assert.NotEqual(view.Shop!.Spells.Select(o => o.Spell.Id), again.Shop!.Spells.Select(o => o.Spell.Id));
        state.Observe(again);
        Assert.Equal(Reroll(40), RogueScreens.CoopNode(again, 0, lobby, Pack, state).Buttons["RerollShelves"].Text);
        // A buy only takes a card off the shelf: the count is Play's, so it stays 1.
        var bought = again with { Me = rich with { Gold = 350 }, Shop = new BazaarStock(again.Shop!.Spells.Skip(1).ToArray(), again.Shop.Gear) };
        state.Observe(bought);
        Assert.Equal(Reroll(40), RogueScreens.CoopNode(bought, 0, lobby, Pack, state).Buttons["RerollShelves"].Text);
        // ...and a reroll after a buy is one more.
        Assert.Equal(Reroll(60), RogueScreens.CoopNode(bought with { Rerolls = 2 }, 0, lobby, Pack, state).Buttons["RerollShelves"].Text);
        // Too little gold: the board is shut and says what it costs and what the wizard has.
        var poor = again with { Me = rich with { Gold = 30 }, Rerolls = 2 };
        var shut = RogueScreens.CoopNode(poor, 0, lobby, Pack, state);
        var ui = Mount(shut);
        Assert.False(shut.Buttons["RerollShelves"].IsEnabled);
        Assert.Equal(TooDear(60, 30), shut.Buttons["RerollShelves"].ToolTip);
        // CONTROL: the same page with the gold to pay has the board live and no reason.
        var able = RogueScreens.CoopNode(poor with { Me = rich with { Gold = 60 } }, 0, lobby, Pack, state);
        Assert.True(able.Buttons["RerollShelves"].IsEnabled);
        Assert.Null(able.Buttons["RerollShelves"].ToolTip);
    }

    private static void Drive(DuelSession session)
    {
        if (!session.IsChoosing || session.HasHeldPick) return;
        var view = session.View;
        foreach (var card in view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant).OrderByDescending(c => c.Spell.PipCost))
        {
            var options = Targeting.For(view, card);
            Seat? target = options.NeedsChoice ? options.Choices.Cast<Seat?>().FirstOrDefault() : null;
            if (options.NeedsChoice && target is null) continue;
            if (WhyNot.Cast(view, card.Id, true) is not null) continue;
            if ((options.Several && options.Choices.Count > 1 ? session.CastOn(card.Id, new[] { options.Choices[0] }) : session.Cast(card.Id, target)).Accepted) return;
        }
        session.Pass();
    }

    private static bool WinsAlone(int seed, int fight)
    {
        var s = RogueSession.StartCoop(1, seed, Pack, new[] { (0, "RoosterCat", (string?)"fire") });
        s.VotePath(0, fight);
        s.MoveTo(s.ResolvePath()!.Value);
        using var duel = DuelSession.Start(Pack, s.FightPlan());
        var wall = Stopwatch.StartNew();
        while (wall.Elapsed.TotalSeconds < 20)
        {
            if (duel.TryTake() is { } step) { duel.Finished(step); if (step is DuelStep.DuelOver over) return over.Winner == 0; continue; }
            if (duel.Error is not null) return false;
            if (duel.IsChoosing && !duel.HasHeldPick) Drive(duel); else Thread.Sleep(1);
        }
        return false;
    }

    /// <summary>A seed whose row-1 fight a lone wizard WINS (with <see cref="Drive"/>) and whose row 2 has a place of <paramref name="kind"/> behind it.</summary>
    private static (int Seed, int Fight, int Node) SeedWinningTo(EventKind kind)
    {
        for (int seed = 1; seed < 3000; seed++)
        {
            var s = RogueSession.StartCoop(1, seed, Pack, new[] { (0, "RoosterCat", (string?)"fire") });
            var run = s.RunOf(0);
            var map = run.Map.Nodes.ToDictionary(n => n.Id);
            foreach (var n1 in s.LegalNodes().Where(n => Runs.LeadsToFight(run, n)))
                foreach (int n2 in n1.Next)
                    if (map[n2].Kind == kind && !Runs.LeadsToFight(run, map[n2]) && WinsAlone(seed, n1.Id)) return (seed, n1.Id, n2);
        }
        throw new InvalidOperationException($"no seed wins to a row-2 {kind}");
    }

    private void DriveScreen(AppRouter router)
    {
        if (router.Current is DuelScreen { InputShown: true } && router.Session is { } session) Drive(session);
    }

    private int _lastFightPicks;       // how many card picks the first fight of CoopAloneAtNode showed

    /// <summary>A lone host in a co-op run on <paramref name="seed"/>: the first fight won, the way to the row-2 place voted, and the page of that place on the screen.</summary>
    private AppRouter CoopAloneAtNode(int seed, int fight, int node, Func<RogueRun, RogueRun>? beforeNode = null, bool withPool = false)
    {
        var host = Router("one", "RoosterCat");
        ClickButton(host, "Play with others");
        ClickButton(host, "Open a lobby");
        ((ModesPage)host.Current).ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        host.Host.Layout(W, H);
        ClickButton(host, "Go");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RogueLobby, host));
        ((RogueLobbyScreen)host.Current).ModeButtons.Single(m => m.Mode == RoguelikeMode.Coop).Pick.Tap();
        Assert.True(Pump(() => host.Lobby!.State.Roguelike == RoguelikeMode.Coop, host));
        Assert.Null(((HostLobby)host.Lobby!).StartRoguelike(withPool ? host.RoguePoolBytes : null, seed));
        TakeStartPacks(host);
        Assert.True(Pump(() => host.Current is RunMapPage, host), $"{host.CurrentRoute}");
        ((RunMapPage)host.Current).Nodes.First(n => n.Node.Id == fight).Element.Tap();
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel, host));
        Assert.True(Pump(() => { DriveScreen(host); return host.CurrentRoute != AppRouter.Route.Duel; }, 60, host), "the fight ends");
        _lastFightPicks = 0;
        for (int i = 0; i < 6 && host.Current is not RunMapPage; i++)
        {                                                                                    // the fight's card pick (a level-up or a win), as a player takes it
            Assert.True(Pump(() => host.Current is RunMapPage || host.Current is RewardPickPage, host), $"after the fight: {host.CurrentRoute}");
            if (host.Current is RewardPickPage reward)
            {
                _lastFightPicks++;
                if (reward.IsPack) { reward.ChoosePackKind(reward.PackKindButtons.Keys.First()); ClickElement(host, reward.ContinueButton!); }
                else reward.Take(0);
                Pump(() => false, 0.2, host);
            }
        }
        var map = Assert.IsType<RunMapPage>(host.Current);
        if (beforeNode is not null) SetRun(host, 0, beforeNode);
        map.Nodes.First(n => n.Node.Id == node).Element.Tap();
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: not "Your vote is in" } || (host.Current is RewardPickPage && host.MultiView is { Phase: RoguePhase.AtNode }), host), $"at the node: {host.CurrentRoute}");     // [F3] a node that brings card picks shows them first
        return host;
    }

    /// <summary>Test seam: the run of a party member on THIS computer's session (Play keeps one session a computer; a lone host has the only one). Reached by reflection because Play does not offer it.</summary>
    private static void SetRun(AppRouter router, int playerId, Func<RogueRun, RogueRun> change)
    {
        var session = typeof(Lobby).GetProperty("RogueState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(router.Lobby) as RogueSession
            ?? throw new InvalidOperationException("no run session on this computer");
        var party = (System.Collections.IEnumerable)typeof(RogueSession).GetField("_party", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(session)!;
        foreach (object member in party)
        {
            var (id, run) = (member.GetType().GetProperty("Id")!, member.GetType().GetProperty("Run")!);
            if ((int)id.GetValue(member)! == playerId) run.SetValue(member, change((RogueRun)run.GetValue(member)!));
        }
    }

    [Fact]
    public void F2_V5_V8_a_wizard_too_poor_to_reroll_at_a_real_online_bazaar_sees_whole_cards_and_a_shut_Reroll_that_says_why()
    {
        var (seed, fight, node) = SeedWinningTo(EventKind.Bazaar);
        var host = CoopAloneAtNode(seed, fight, node);
        var page = (RogueBoardPage)host.Current;
        Assert.Equal("Bazaar", page.Title);
        var view = host.MultiView!;
        Assert.Equal(EventKind.Bazaar, view.NodeKind);
        Assert.NotEmpty(view.Shop!.Spells);
        // V8: every shelf is the whole card, as in the solo bazaar (a card face, and the Buy board under it).
        Assert.Equal(view.Shop.Spells.Count, All<CardControl>(page).Count);
        Assert.Equal(view.Shop.Spells.Count, page.Buttons.Keys.Count(k => k.StartsWith("Buy_", StringComparison.Ordinal)));
        Assert.Equal(view.Shop.Spells.Select((_, i) => Buys("flat", i, view.Shop.Spells)), page.Buttons.Keys.Where(k => k.StartsWith("Buy_", StringComparison.Ordinal)));      // [F3/G4] no pool file: the flat list, by place
        // V5: the first fight paid too little for a reroll (20 gold): the board is shut and says what it costs and what the wizard has, instead of doing nothing.
        Assert.True(view.Me.Gold is > 0 and < 20, $"gold after the first fight: {view.Me.Gold}");
        var reroll = page.Buttons["RerollShelves"];
        Assert.Equal(Reroll(20), reroll.Text);
        Assert.False(reroll.IsEnabled);
        Assert.Equal(TooDear(20, view.Me.Gold), reroll.ToolTip);
    }

    [Fact]
    public void F2_V5_at_a_real_online_bazaar_a_reroll_draws_new_shelves_at_a_dearer_price_until_the_gold_is_spent_and_then_says_why_not()
    {
        var (seed, fight, node) = SeedWinningTo(EventKind.Bazaar);
        var host = CoopAloneAtNode(seed, fight, node, run => run with { Gold = 100 });
        var page = (RogueBoardPage)host.Current;
        var shelves0 = host.MultiView!.Shop!.Spells.Select(o => o.Spell.Id).ToArray();
        Assert.Equal(100, host.MultiView.Me.Gold);
        Assert.Equal(Reroll(20), page.Buttons["RerollShelves"].Text);
        Assert.True(page.Buttons["RerollShelves"].IsEnabled);                               // CONTROL: with the gold it is live and says nothing against
        // Press Reroll: the session takes the gold and reseeds the shelves, and the page is drawn again from them.
        ClickElement(host, page.Buttons["RerollShelves"]);
        Assert.True(Pump(() => host.MultiView!.Me.Gold == 80, host), "the 20 gold were taken");
        Assert.True(Pump(() => host.Current is RogueBoardPage p && !ReferenceEquals(p, page), host), "the page was built again");
        var after = (RogueBoardPage)host.Current;
        var shelves1 = host.MultiView!.Shop!.Spells.Select(o => o.Spell.Id).ToArray();
        Assert.NotEqual(shelves0, shelves1);                                                 // new cards (or the same cards in a new order) on the shelves...
        Assert.Equal(shelves1.Select((id, i) => Seen.New ? $"Buy_{id}" : $"Buy_flat_{i}"), after.Buttons.Keys.Where(k => k.StartsWith("Buy_", StringComparison.Ordinal)));      // ...and the page shows them, in that order
        Assert.Equal(Reroll(40), after.Buttons["RerollShelves"].Text);   // the next one costs 20 more
        ClickElement(host, after.Buttons["RerollShelves"]);
        Assert.True(Pump(() => host.MultiView!.Me.Gold == 40, host), "the 40 gold were taken");
        Assert.True(Pump(() => host.Current is RogueBoardPage { } p && p.Buttons["RerollShelves"].Text == Reroll(60), host), "the price went up again");
        // 40 gold left, a reroll is 60: shut, with the reason.
        var broke = ((RogueBoardPage)host.Current).Buttons["RerollShelves"];
        Assert.False(broke.IsEnabled);
        Assert.Equal(TooDear(60, 40), broke.ToolTip);
    }

    // ---- V7 + V8: the chest's gear

    [Fact]
    public void F2_V7_taking_a_chests_gear_says_so_on_the_board_and_shuts_the_other_piece_and_keeps_saying_so_when_the_page_is_drawn_again()
    {
        var coop = RogueShots.CoopView();
        var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        _open.Add(lobby);
        var node = Runs.NextNodes(coop.Me)[0];
        var geared = Runs.New(7, "fire", 2, Pack);
        var view = coop with { Me = geared, Phase = RoguePhase.AtNode, NodeKind = EventKind.Treasure, Node = node, Chest = RunEvents.Chest(geared, node with { Level = geared.Level }, Pack) };
        Assert.Equal(RunEvents.ChestGearChoices, view.Chest!.GearPicks.Count);
        var state = new CoopNodeState();
        var page = RogueScreens.CoopNode(view, 0, lobby, Pack, state);
        var ui = Mount(page);
        string a = view.Chest.GearPicks[0], b = view.Chest.GearPicks[1];
        // CONTROL (before the click): both boards say Take and are live, and nothing has been taken.
        Assert.All(new[] { a, b }, id => { Assert.Equal("Take", page.Buttons[Key($"Gear_{id}")].Text); Assert.True(page.Buttons[Key($"Gear_{id}")].IsEnabled); });
        Assert.DoesNotContain(Words(page), w => w.StartsWith("You took", StringComparison.Ordinal));
        Click(ui, page.Buttons[Key($"Gear_{a}")]);
        Assert.Equal("Taken", page.Buttons[Key($"Gear_{a}")].Text);                               // feedback on the board that was pressed
        Assert.False(page.Buttons[Key($"Gear_{a}")].IsEnabled);
        Assert.False(page.Buttons[Key($"Gear_{b}")].IsEnabled);                                   // the chest gives ONE piece: the other is shut and says why
        Assert.Equal(Seen.New ? "You took another piece from this list." : "You already took one from here.", page.Buttons[Key($"Gear_{b}")].ToolTip);
        Frame(ui);
        if (Seen.New) Assert.Equal("You took this one.", page.Buttons[Key($"Gear_{a}")].ToolTip);
        else Assert.Contains(Words(page), w => w.StartsWith($"You took {Pack.Gear.First(g => g.Id == a).Name}.", StringComparison.Ordinal));
        // Drawn again from a newer view (the router does so at every news): the same state, so it still says so.
        var redrawn = RogueScreens.CoopNode(view, 0, lobby, Pack, state);
        Mount(redrawn);
        Assert.Equal("Taken", redrawn.Buttons[Key($"Gear_{a}")].Text);
        Assert.False(redrawn.Buttons[Key($"Gear_{b}")].IsEnabled);
    }

    [Fact]
    public void F2_V8_the_chest_shows_each_piece_as_the_solo_tile_with_its_stats_and_a_tip_and_an_empty_chest_shows_none()
    {
        var coop = RogueShots.CoopView();
        var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        _open.Add(lobby);
        var node = Runs.NextNodes(coop.Me)[0];
        var geared = Runs.New(7, "fire", 2, Pack);
        var chest = RunEvents.Chest(geared, node with { Level = geared.Level }, Pack);
        var page = RogueScreens.CoopNode(coop with { Me = geared, Phase = RoguePhase.AtNode, NodeKind = EventKind.Treasure, Node = node, Chest = chest }, 0, lobby, Pack);
        Mount(page);
        foreach (string id in chest.GearPicks)
        {
            var piece = Pack.Gear.First(g => g.Id == id);
            Assert.Contains(piece.Name, Words(page));
            Assert.Contains(Words(page), w => w.StartsWith($"{GearText.SlotName(piece.Slot)}, level {piece.Level}", StringComparison.Ordinal));      // slot and level, as the solo tile
            foreach (var stat in GearText.Stats(piece).Take(1)) Assert.Contains($"{stat.Label} {stat.Text}", Words(page));                             // and its stats (a piece may have none, only an item card)
        }
        // The tile also holds ALL its stats for the mouse to rest on (a tip), as the solo chest does.
        Assert.Equal(chest.GearPicks.Count, All<Element>(page).Count(t => t is StickerBorder or PaperSpot && t.ToolTip is HoverTip));
        // CONTROL: an empty chest shows no tile and no board.
        var empty = RogueScreens.CoopNode(coop with { Phase = RoguePhase.AtNode, NodeKind = EventKind.Treasure, Node = node, Chest = new ChestResult(chest.Step, Array.Empty<string>()) }, 0, lobby, Pack);
        Mount(empty);
        Assert.DoesNotContain(empty.Buttons.Keys, k => k.StartsWith(Key("Gear_"), StringComparison.Ordinal));
        Assert.Equal(0, All<Element>(empty).Count(t => t is StickerBorder or PaperSpot && t.ToolTip is HoverTip));
    }

    // ---- V9: the backpack opens in a party run

    [Fact]
    public void F2_V9_the_party_map_has_the_backpack_open_with_gear_stats_and_an_editable_deck_and_no_text_says_it_is_shut()
    {
        var coop = RogueShots.CoopView();
        var map = RogueShots.MapWith(coop.Me, coop, 0, competitive: false);
        var ui = Mount(map);
        Assert.True(map.BackpackButton.IsEnabled);
        Assert.Null(map.BackpackButton.ToolTip);
        Assert.DoesNotContain(Words(map), w => w.Contains("shut", StringComparison.Ordinal));
        Click(ui, map.BackpackButton);
        Assert.True(map.BackpackOpen);
        var popup = map.Popup!;
        Frame(ui);
        Assert.Equal(8, popup.WornLines.Count);                                                // the gear tab: a line for each slot
        popup.Show(BackpackPopup.Tab.Stats);
        Assert.Equal(5, popup.StatsSummary.Count);
        Assert.Equal(coop.Me.Level.ToString(), popup.StatsSummary.First(s => s.Label == "Level").Text);
        popup.Show(BackpackPopup.Tab.Deck);
        Assert.NotNull(popup.EditDeckButton);                                                  // [F3/G7] the party deck is edited now (the edit travels through Lobby.EditDeck)
        Assert.NotNull(popup.ClearDeckButton);                                                 // [task 7.9] Clear travels too, as in a solo run
        Assert.DoesNotContain(Words(popup), w => w.Contains("can only be looked at", StringComparison.Ordinal));
        Assert.Contains(Words(popup), w => Seen.New ? w.EndsWith(" treasure cards", StringComparison.Ordinal) : w.StartsWith("Your deck:", StringComparison.Ordinal));
        // CONTROL: a solo map's deck tab keeps its Edit deck board.
        var solo = new RunMapPage(coop.Me, PlaySpeed.Normal, Pack);
        var soloUi = Mount(solo);
        solo.OpenBackpack(BackpackPopup.Tab.Deck);
        Assert.NotNull(solo.Popup!.EditDeckButton);
    }

    [Fact]
    public void F2_V9_a_piece_put_on_in_the_party_backpack_travels_to_the_session_and_is_worn_there_and_gear_is_not_sold()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        TakeStartPacks(host, guest);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunMap && guest.CurrentRoute == AppRouter.Route.RunMap, host, guest));
        int gid = guest.Lobby!.Me.Id;                                                          // test seam: a wizard of a level that can wear gear (both computers know their copy of the guest's run)
        SetRun(host, gid, r => r with { Level = 50 });
        SetRun(guest, gid, r => r with { Level = 50 });
        var me = guest.MultiView!.Me with { Level = 50 };
        var piece = Pack.Gear.First(g => RunGear.CanWear(me, g));
        // A piece in the bag (a chest or a dungeon gives it so; Play's take is now guarded by the offer [F3/G17], so the bag is filled here, on both computers, as the level above was).
        SetRun(host, gid, r => r with { GearBag = r.GearBag.Append(piece.Id).ToArray() });
        SetRun(guest, gid, r => r with { GearBag = r.GearBag.Append(piece.Id).ToArray() });
        Pump(() => false, 0.3, host, guest);
        guest.Lobby!.EquipGear("none");                                                         // any travelling choice: makes the lobby tell the view again
        Assert.True(Pump(() => guest.MultiView!.Me.GearBag.Contains(piece.Id), host, guest), "the piece is in the bag");
        var map = Assert.IsType<RunMapPage>(guest.Current);
        map.OpenBackpack(BackpackPopup.Tab.Gear);
        var popup = map.Popup!;
        guest.Host.Layout(W, H);
        Assert.Contains(piece.Id, popup.Bag);                                                  // the bag shows what was taken at the chest (V7)
        Assert.True(popup.SellButton(piece.Id)!.IsEnabled);                                    // [user 2026-12-21] gear is sold from the backpack in a party run too
        Assert.True(popup.WearButton(piece.Id)!.IsEnabled);
        ClickElement(guest, popup.WearButton(piece.Id)!);
        // The choice went through the lobby: Play's view (built on THIS computer from the host's relay) now has it worn, which a change made only in the popup could not do.
        Assert.True(Pump(() => guest.MultiView!.Me.GearWorn.Contains(piece.Id) && !guest.MultiView!.Me.GearBag.Contains(piece.Id), host, guest), "the equip travelled and Play applied it");
        Assert.DoesNotContain(piece.Id, host.MultiView!.Me.GearWorn);                          // CONTROL: the other wizard's own gear is theirs: nothing of it came to the host's wizard
        // And back off: it travels too.
        Assert.True(Pump(() => popup.TakeOffButton(piece.Slot) is not null, host, guest));
        ClickElement(guest, popup.TakeOffButton(piece.Slot)!);
        Assert.True(Pump(() => guest.MultiView!.Me.GearBag.Contains(piece.Id) && !guest.MultiView!.Me.GearWorn.Contains(piece.Id), host, guest), "the take-off travelled");
    }

    // ---- V5 (the tabs): the online bazaar's spell shelves are tabs when the stock came from a pool file, as in the solo bazaar

    /// <summary>[F3/G4] The spells a page's Buy boards stand for: each board is "Buy_&lt;tab&gt;_&lt;index&gt;", so its spell is read from the view's own list of that tab.</summary>
    private static IEnumerable<string> BuyIds(RogueBoardPage page, RogueView view) => page.Buttons.Keys.Where(k => k.StartsWith("Buy_", StringComparison.Ordinal)).Select(k =>
    {
        if (Seen.New) return k["Buy_".Length..];
        var parts = k.Split('_');
        var list = parts[1] switch { "school" => view.Shop!.SchoolSpells, "universal" => view.Shop!.UniversalSpells, "other" => view.Shop!.OtherSpells, _ => view.Shop!.Spells };
        return list[int.Parse(parts[2])].Spell.Id;
    });

    [Fact]
    public void F2_V5_a_coop_bazaar_with_pool_stock_shows_the_three_spell_tabs_and_each_tab_lists_its_own_spells_and_a_flat_stock_shows_none()
    {
        var (file, _, _, _) = BazaarTabsGlTests.FilePack();
        var lobby = HostLobby.Alone(file, "Zed", new DuelChoices(), out _)!;
        _open.Add(lobby);
        var run = Runs.New(7, "fire", 2, file) with { Gold = 5000 };
        var node = BazaarTabsGlTests.At();
        var stock = Bazaar.Stock(run, node, file);
        Assert.NotEmpty(stock.SchoolSpells);
        Assert.NotEmpty(stock.UniversalSpells);
        Assert.NotEmpty(stock.OtherSpells);
        var view = RogueShots.CoopView() with { Me = run, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = stock };
        var state = new CoopNodeState();
        state.Observe(view);                                                                 // the router tells the state of each view it gets, before the page is made
        state.Tab.Choose("School");
        int redraws = 0;
        var page = RogueScreens.CoopNode(view, 0, lobby, file, state, () => redraws++);
        var ui = Mount(page);
        // The three spell tabs, the school's picked first; its spells are on the shelves and no other tab's.
        Assert.Equal(new[] { "Gear", "Cards", "Potions", "Sell", "Stash", "School", "Universal", "Other" }.Select(k => $"BazaarTab_{k}"), TabKeys(page));
        Assert.Equal(new[] { "Gear", "Your school", "Universal", "Other schools" }, new[] { "BazaarTab_Gear", "BazaarTab_School", "BazaarTab_Universal", "BazaarTab_Other" }.Select(k => page.Buttons[k].Text));
        Assert.True(page.Buttons["BazaarTab_School"].On());
        Assert.False(page.Buttons["BazaarTab_Other"].On());
        Assert.Equal(stock.SchoolSpells.Select(o => o.Spell.Id), BuyIds(page, view));
        Assert.DoesNotContain(Words(page), w => w.Contains("not bought", StringComparison.Ordinal));      // [F3/G2] the old note is gone: gear is bought on the Gear tab
        // Pressing a tab changes only what this screen shows: the screen asks to be drawn again and the page built from the state shows that list.
        Click(ui, page.Buttons["BazaarTab_Universal"]);
        if (Seen.New) Assert.Equal(stock.UniversalSpells.Select(o => o.Spell.Id), BuyIds(page, view));      // this page draws itself again
        else Assert.Equal(1, redraws);
        Assert.Equal("Universal", state.Tab.Shown);
        var universal = RogueScreens.CoopNode(view, 0, lobby, file, state);
        Assert.Equal(stock.UniversalSpells.Select(o => o.Spell.Id), BuyIds(universal, view));
        Assert.True(universal.Buttons["BazaarTab_Universal"].On());
        Assert.False(universal.Buttons["BazaarTab_School"].On());
        state.Tab.Choose("Other");
        var other = RogueScreens.CoopNode(view, 0, lobby, file, state);
        Assert.Equal(stock.OtherSpells.Select(o => o.Spell.Id), BuyIds(other, view));
        // A tab keeps its whole card (the V8 card face per spell) and its Buy board.
        Mount(other);
        Assert.Equal(stock.OtherSpells.Count, All<CardControl>(other).Count);
        // A reroll (the shelves drawn again, 20 gold less) keeps the tab the wizard was on and the board live.
        var again = view with { Me = run with { Gold = 4980 }, Shop = Bazaar.Stock(run, node, file, 1), Rerolls = 1 };
        state.Observe(again);
        Assert.Equal("Other", state.Tab.Shown);
        var afterReroll = RogueScreens.CoopNode(again, 0, lobby, file, state);
        Assert.Equal(again.Shop!.OtherSpells.Select(o => o.Spell.Id), BuyIds(afterReroll, again));
        Assert.Equal(Reroll(40), afterReroll.Buttons["RerollShelves"].Text);
        Assert.True(afterReroll.Buttons["RerollShelves"].IsEnabled);
        // Leaving the node puts the next bazaar back on the school's tab.
        state.Observe(RogueShots.CoopView());
        Assert.Equal("Gear", state.Tab.Shown);
        // CONTROL: the flat stock (no pool file: no tab lists) has one list, and every spell is on the shelves at once.
        var flatState = new CoopNodeState();
        flatState.Tab.Choose("Cards");
        var flatRun = Runs.New(7, "fire", 2, Pack) with { Gold = 5000 };
        var flatStock = Bazaar.Stock(flatRun, BazaarTabsGlTests.At(), Pack);
        Assert.Empty(flatStock.SchoolSpells.Concat(flatStock.UniversalSpells).Concat(flatStock.OtherSpells));
        var flat = RogueScreens.CoopNode(view with { Me = flatRun, Shop = flatStock }, 0, lobby, Pack, flatState);
        Assert.DoesNotContain("BazaarTab_School", flat.Buttons.Keys);
        Assert.Equal(flatStock.Spells.Select(o => o.Spell.Id), BuyIds(flat, view with { Me = flatRun, Shop = flatStock }));
    }

    [Fact]
    public void F2_V5_at_a_real_online_bazaar_on_the_default_pool_the_tabs_are_there_and_a_tab_press_draws_the_page_again_on_that_tab()
    {
        var (seed, fight, node) = SeedWinningTo(EventKind.Bazaar);
        var host = CoopAloneAtNode(seed, fight, node, run => run with { Gold = 100 }, withPool: true);       // the pool the host always has online (the embedded default)
        var page = (RogueBoardPage)host.Current;
        var stock = host.MultiView!.Shop!;
        Assert.NotEmpty(stock.SchoolSpells.Concat(stock.UniversalSpells).Concat(stock.OtherSpells));
        Assert.Empty(stock.Gear);                                                            // the first bazaar of a run has no gear yet, so it opens on the cards
        Assert.Equal(new[] { "Gear", "Cards", "Potions", "Sell", "Stash", "School", "Universal", "Other" }.Select(k => $"BazaarTab_{k}"), TabKeys(page));
        Assert.True(page.Buttons["BazaarTab_School"].On());
        ClickElement(host, page.Buttons["BazaarTab_Other"]);
        Assert.True(Pump(() => host.Current is RogueBoardPage p && (Seen.New ? p.Buttons["BazaarTab_Other"].On() : !ReferenceEquals(p, page)), host), "the page was drawn again");
        var after = (RogueBoardPage)host.Current;
        Assert.True(after.Buttons["BazaarTab_Other"].On());
        Assert.Equal(stock.OtherSpells.Select(o => o.Spell.Id), BuyIds(after, host.MultiView!));
        Assert.NotEmpty(stock.OtherSpells);
        // A real reroll on that tab: the gold is taken, the shelves are drawn again from Play's new stock, and the wizard is still on the Other tab with the dearer price on the board.
        ClickElement(host, after.Buttons["RerollShelves"]);
        Assert.True(Pump(() => host.MultiView!.Me.Gold == 80, host), "the 20 gold were taken");
        Assert.True(Pump(() => host.Current is RogueBoardPage p && !ReferenceEquals(p, after) && p.Buttons["RerollShelves"].Text == Reroll(40), host), "the page was drawn again");
        var rerolled = (RogueBoardPage)host.Current;
        Assert.True(rerolled.Buttons["BazaarTab_Other"].On());
        Assert.Equal(host.MultiView!.Shop!.OtherSpells.Select(o => o.Spell.Id), BuyIds(rerolled, host.MultiView!));
    }

    /// <summary>[task 7.2] A wizard one step before the boss of <paramref name="floor"/>.</summary>
    private static RogueRun BeforeTheBoss(RogueRun run, int floor)
    {
        var made = Runs.New(run.Seed, run.School, floor);
        var boss = made.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        return made with { FloorsBefore = run.FloorsBefore, Health = 7, Gold = 90, At = made.Map.Nodes.First(n => n.Next.Contains(boss.Id)).Id };
    }

    /// <summary>[task 7.2] The party of this computer beats the boss of a floor (the same calls on every computer, as after a fight they all played), with no card picks waiting.</summary>
    private static void BeatTheBoss(Lobby lobby, int floor)
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var s = (RogueSession)typeof(Lobby).GetProperty("RogueState", hidden | System.Reflection.BindingFlags.Public)!.GetValue(lobby)!;
        lock (typeof(Lobby).GetField("Gate", hidden)!.GetValue(lobby)!)
        {
            s.RestoreRuns(s.PartyIds.ToDictionary(id => id, id => BeforeTheBoss(s.RunOf(id), floor)));
            s.MoveTo(s.RunOf(0).Map.Nodes.Single(n => n.Kind == EventKind.Boss).Id);
            s.ApplyFightResult(true, new Dictionary<int, int>());
            ((System.Collections.IDictionary)typeof(RogueSession).GetField("_rewards", hidden)!.GetValue(s)!).Clear();
            typeof(Lobby).GetMethod("OfferRogueStep", hidden)!.Invoke(lobby, null);
        }
    }

    [Fact]
    public void After_a_floors_boss_both_routers_show_the_cleared_floor_say_who_is_waited_for_and_go_on_together()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        ClickButton(host, "Start the run");
        TakeStartPacks(host, guest);
        Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest));
        foreach (var r in new[] { host, guest }) BeatTheBoss(r.Lobby!, 1);
        Assert.True(Pump(() => host.Current is RunOverPage && guest.Current is RunOverPage, host, guest), "both show the cleared floor");
        Assert.Equal("Everybody has to press Continue. Still missing: you and Ben.", ((RunOverPage)host.Current).WaitLine!.Text);      // said before anybody has pressed (2026-12-22)
        Assert.All(new[] { host, guest }, r => Assert.Equal("You earned 40 points (score 8 x 5). You now have 40.", ((RunOverPage)r.Current).BankLines.Single()));      // [task 7.6] in the words of a solo run

        ClickButton(host, "Continue to floor 2");
        Assert.True(Pump(() => host.Current is RunOverPage { ContinueButton: null } && guest.Current is RunOverPage { WaitLine.Text: "Everybody has to press Continue. Still missing: you." }, host, guest));
        Assert.Equal("Everybody has to press Continue. Still missing: Ben.", ((RunOverPage)host.Current).WaitLine!.Text);
        Assert.Equal("Everybody has to press Continue. Still missing: you.", ((RunOverPage)guest.Current).WaitLine!.Text);
        Assert.StartsWith("\"Stop and save\" stops the run for everybody.", ((RunOverPage)host.Current).SaveLine!.Text);
        Assert.EndsWith("only the host sees it, under Co-op.", ((RunOverPage)guest.Current).SaveLine!.Text);
        Assert.Null(((RunOverPage)host.Current).ContinueButton);                               // pressed once is enough

        ClickButton(guest, "Continue to floor 2");
        Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest), "both show the map of floor 2");
        Assert.Equal((2, 2), (host.MultiView!.Me.Arc, guest.MultiView!.Me.Arc));

        foreach (var r in new[] { host, guest }) BeatTheBoss(r.Lobby!, 5);                     // CONTROL: after the last floor there is nothing to go on to
        Assert.True(Pump(() => host.Current is RogueBoardPage && guest.Current is RogueBoardPage, host, guest), "the run is complete");
        Assert.True(host.MultiView!.Cleared);
        Assert.All(new[] { host, guest }, r =>
        {
            Assert.Contains("You earned 40 points (score 8 x 5). You now have 80.", Words(r.Current!));
            Assert.Equal((80, 2), (r.Player!.RunPoints, r.Player.Runs.Count));                     // every page was shown more than once, each floor is paid once
        });
    }

    [Fact]
    public void Stop_and_save_asks_and_the_guest_who_stops_is_not_waited_for()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        ClickButton(host, "Start the run");
        TakeStartPacks(host, guest);
        Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest));
        foreach (var r in new[] { host, guest }) BeatTheBoss(r.Lobby!, 1);
        Assert.True(Pump(() => host.Current is RunOverPage && guest.Current is RunOverPage, host, guest));
        ClickButton(host, "Continue to floor 2");
        var asked = new List<string>();
        try
        {
            Sketch.Answer = text => { asked.Add(text); return false; };
            ClickButton(guest, "Stop and save");
            Assert.Equal(RunBankText.StopTogether(host: false), asked.Single());
            Pump(() => false, 0.3, host, guest);
            Assert.IsType<RunOverPage>(host.Current);                                          // CONTROL: "Stay" changes nothing
            Assert.NotNull(guest.Lobby);
            Sketch.Answer = _ => true;
            ClickButton(guest, "Stop and save");
            Assert.True(Pump(() => guest.Lobby is null, host, guest), "the guest is out");
        }
        finally { Sketch.Answer = null; }
        Assert.True(Pump(() => host.Current is RunMapPage, host), "the host goes on alone");
        Assert.Equal(2, host.MultiView!.Me.Arc);
    }

    [Fact]
    public void In_a_competitive_run_each_wizard_goes_on_or_stops_alone()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunReward && guest.CurrentRoute == AppRouter.Route.RunReward, host, guest));
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var field = typeof(AppRouter).GetField("mRun", hidden)!;
        foreach (var r in new[] { host, guest })
        {
            ClickButton(r, "Take them all");
            var run = r.MultiView!.Me;
            var boss = run.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
            field.SetValue(r, run with { At = boss.Id, Done = new[] { boss.Id }, Health = 7 });
            typeof(AppRouter).GetMethod("MultiFinishStep", hidden)!.Invoke(r, new object[] { boss });
            Assert.IsType<RunOverPage>(r.Current);
            Assert.True(Pump(() => r.Player!.RogueFloorsCleared == 1, host, guest), "the floor counts for this wizard");
        }
        ClickButton(host, "Continue to floor 2");
        Assert.IsType<RunMapPage>(host.Current);
        Assert.Equal(2, ((RogueRun)field.GetValue(host)!).Arc);
        try { Sketch.Answer = _ => true; ClickButton(guest, "Stop here"); }
        finally { Sketch.Answer = null; }
        Assert.True(Pump(() => guest.Current is RogueBoardPage { Title: "Your run is over" }, host, guest));
        Assert.IsType<RunMapPage>(host.Current);
    }

    private const System.Reflection.BindingFlags Inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

    private static ContestSession? ContestOf(Lobby lobby) => (ContestSession?)typeof(Lobby).GetProperty("ContestState", Inside)!.GetValue(lobby);

    private static void EndRun(AppRouter r, int fights)
    {
        var run = r.MultiView!.Me with { Score = new PlayerScore(Fights: fights) };
        typeof(AppRouter).GetField("mScore", Inside)!.SetValue(r, run.Score);
        typeof(AppRouter).GetMethod("MultiRunEnded", Inside)!.Invoke(r, new object[] { run, true });
    }

    private static bool CanWatch(AppRouter r) => Find<ActionButton>(r.Current!, b => b.Text == "Watch") is not null;

    /// <summary>[task 7.6, user 2026-12-21: "they can just spectate"] Two of four have fallen. Their page shows what the run paid, the scoreboard and, once the others meet, their duel with a Watch button; one watches and
    /// stops, back on the page; the other still watches when nobody plays any more, and both see the standings.</summary>
    [Fact]
    public void Whose_run_has_ended_watches_the_duels_of_the_others_and_comes_back()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        var (cleo, dee) = (Guest((HostLobby)host.Lobby!, "Cleo"), Guest((HostLobby)host.Lobby!, "Dee"));
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.Current is RewardPickPage && guest.Current is RewardPickPage && ContestOf(cleo) is not null && ContestOf(dee) is not null, host, guest));
        foreach (var r in new[] { host, guest }) ClickButton(r, "Take them all");
        foreach (var r in new[] { host, guest })
        {
            EndRun(r, 2);
            Assert.True(Pump(() => r.MultiView!.Me.Health == 0 && (Seen.New || Words(r.Current!).Any(t => t.StartsWith("Health 0 of ", StringComparison.Ordinal))), host, guest), "no health left");          // the wizard fell
            Assert.Equal("Your run is over", Assert.IsType<RogueBoardPage>(r.Current).Title);
            Assert.Contains(RunBankText.NoDuels, Words(r.Current!));                               // CONTROL: nobody fights yet
            Assert.Contains("You earned 10 points (score 2 x 5). You now have 10.", Words(r.Current!));
            Assert.Contains(RunBankText.BoardOnly, Words(r.Current!));
        }
        foreach (var l in new[] { cleo, dee }) l.ReportProgress(0, new PlayerScore(3), ContestOf(l)!.RunOf(l.Me.Id));
        Assert.True(Pump(() => CanWatch(host) && CanWatch(guest), host, guest), "the duel of the others is on both pages");
        Assert.DoesNotContain(RunBankText.NoDuels, Words(host.Current!));
        Assert.Contains(Words(host.Current!), t => t.StartsWith("Run over. 2 fights", StringComparison.Ordinal));
        foreach (var r in new[] { host, guest })
        {
            ClickButton(r, "Watch");
            Assert.True(Pump(() => r.Current is DuelScreen { IsWatching: true }, host, guest), "watching");
        }
        ClickButton(guest, "Stop watching");
        Assert.Equal("Your run is over", Assert.IsType<RogueBoardPage>(guest.Current).Title);
        Assert.True(CanWatch(guest));                                                              // and may watch again
        var before = (RogueBoardPage)guest.Current!;
        before.List?.ScrollToVerticalOffset(20);
        typeof(AppRouter).GetMethod("RefreshMulti", Inside)!.Invoke(guest, null);
        Assert.NotSame(before, guest.Current);
        if (Seen.New) Assert.Null(((RogueBoardPage)guest.Current!).List);                          // all has its place there: nothing to scroll
        else Assert.Equal(20, ((RogueBoardPage)guest.Current!).Scroll.VerticalOffset, 1);               // a report of the others does not scroll the page back to the top
        cleo.Dispose();
        dee.Dispose();
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Final standings" } && guest.Current is RogueBoardPage { Title: "Final standings" }, host, guest), "the standings come, also over a watched duel");
        Assert.Contains("You earned 10 points (score 2 x 5). You now have 10.", Words(host.Current!));
        Assert.All(new[] { host, guest }, r => Assert.Equal((10, 1), (r.Player!.RunPoints, r.Player.Runs.Count)));
    }

    /// <summary>[task 7.6] Out of a competitive run on purpose (or because the host closed the lobby) the run ends with its points and its record; a line that was lost ends nothing and pays nothing.</summary>
    [Theory]
    [InlineData("leaves", 15)]
    [InlineData("host closes", 15)]
    [InlineData("line lost", 0)]
    public void Leaving_a_competitive_run_ends_it_and_a_lost_line_does_not(string how, int points)
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.Current is RewardPickPage && guest.Current is RewardPickPage, host, guest));
        foreach (var r in new[] { host, guest }) ClickButton(r, "Take them all");
        typeof(AppRouter).GetField("mRun", Inside)!.SetValue(guest, guest.MultiView!.Me with { At = 1, Done = new[] { 1 }, Score = new PlayerScore(Fights: 3) });
        int id = guest.Lobby!.Me.Id;
        var contest = ContestOf(host.Lobby!)!;
        var asked = new List<string>();
        Sketch.Answer = text => { asked.Add(text); return true; };
        if (how == "leaves")
        {
            typeof(AppRouter).GetMethod("LeaveMultiRun", Inside)!.Invoke(guest, null);
            Assert.Contains(asked, t => t.Contains("Your run ends now with the points you have"));
            Assert.True(Pump(() => contest.HasEnded(id) && contest.IsLeft(id), host, guest), "the others know that the run has ended");
        }
        else if (how == "host closes") host.SaveAndClose();
        else
        {
            var line = typeof(GuestLobby).GetField("_line", Inside)!.GetValue(guest.Lobby)!;
            line.GetType().GetMethod("Cut", Inside)!.Invoke(line, null);
            Assert.True(Pump(() => contest.IsLeft(id), host, guest));
            Assert.False(contest.HasEnded(id));                                                    // away is not ended
        }
        Assert.True(Pump(() => guest.Lobby is null, guest), "out of the lobby");
        Assert.Equal((points, points > 0 ? 1 : 0), (guest.Player!.RunPoints, guest.Player.Runs.Count));
        Assert.All(guest.Player.Runs, r => Assert.False(r.Cleared));
    }
}
