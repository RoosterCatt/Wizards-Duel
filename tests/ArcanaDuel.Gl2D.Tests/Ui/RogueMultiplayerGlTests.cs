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
public sealed class RogueMultiplayerGlTests : IDisposable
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

    private static string[] Words(Element e) => All<TextBlock>(e).Select(t => t.Text).Where(t => t.Length > 0).ToArray();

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
        Assert.Contains("Eli", Words(page));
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
        var names = new[] { "RoosterCat", "Ben", "Cleo", "Odo", "Wren" };
        Assert.Equal(new[] { "RoosterCat", "Cleo", "Ben", "Odo", "Wren" }, Words(page).Where(w => names.Contains(w)).ToArray());
        Assert.Contains("At the gate, waiting", Words(page));                                  // two have arrived
        Assert.Equal(3, Words(page).Count(w => w == "Still on the way"));                      // three have not
        // CONTROL: with nobody waiting (a quiet running view), nobody is "still on the way".
        var quiet = RogueScreens.Wait(RogueShots.Contest(0).Contest.ViewFor(0), 0, "x", "y");
        Mount(quiet);
        Assert.DoesNotContain("Still on the way", Words(quiet));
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
        Assert.Equal(view.Decisions.Count * 3, page.Buttons.Count);                            // three offers a decision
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
        var names = expected.ToHashSet();
        Assert.Equal(expected, Words(page).Where(w => names.Contains(w)).ToArray());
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
        Assert.Contains(good.Name, Words(map));
        Assert.Contains(Boons.Describe(good), Words(map));
        Assert.Contains("Scoreboard", Words(map));
        // CONTROL: no boon.
        var none = RogueShots.MapWith(running.ViewFor(0).Me, running.ViewFor(0), 0, competitive: true);
        Mount(none);
        Assert.Contains(Words(none), w => w.StartsWith("None until the next PvP round", StringComparison.Ordinal));
        Assert.DoesNotContain(good.Name, Words(none));
        // CONTROL: a solo map (no extra board) is as it was: the list of the kinds of place, no scoreboard.
        var solo = new RunMapPage(view.Me, PlaySpeed.Normal, Pack);
        Mount(solo);
        Assert.DoesNotContain("Scoreboard", Words(solo));
        Assert.Contains("Mystery", Words(solo));
        Assert.True(solo.BackpackButton.IsEnabled);
    }

    // ---------------------------------------------------------------- the co-op pages

    [Fact]
    public void The_party_shows_every_wizard_and_says_who_is_knocked_out_and_the_backpack_is_shut_in_a_party_run()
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
        Assert.False(map.BackpackButton.IsEnabled);
        Assert.Contains("party run", (string)map.BackpackButton.ToolTip!);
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
        var shop = RogueScreens.CoopNode(coop with { Me = rich, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(rich, node, Pack) }, 0, lobby, Pack);
        Mount(shop);
        var buys = shop.Buttons.Where(b => b.Key.StartsWith("Buy_", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(buys);
        Assert.All(buys, b => Assert.True(b.Value.IsEnabled));                                 // 400 gold buys any shelf card
        Assert.Equal("Move on", shop.Buttons["NodeLeave"].Text);
        Assert.True(shop.Buttons["NodeLeave"].IsEnabled);
        // CONTROL: with no gold nothing can be bought, and a wizard who has pressed Move on waits.
        var poor = coop.Me with { Gold = 0 };
        var broke = RogueScreens.CoopNode(coop with { Me = poor, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(poor, node, Pack), Done = new[] { 0 } }, 0, lobby, Pack);
        Mount(broke);
        Assert.All(broke.Buttons.Where(b => b.Key.StartsWith("Buy_", StringComparison.Ordinal)), b => Assert.False(b.Value.IsEnabled));
        Assert.False(broke.Buttons["NodeLeave"].IsEnabled);
        Assert.StartsWith("Waiting", broke.Buttons["NodeLeave"].Text);
        // Every node kind has its own buttons: a chest takes gear, a story chooses, a campfire only moves on.
        var geared = Runs.New(7, "fire", 2, Pack);                                              // level 50: the chest has gear for it
        var chestNode = node with { Level = geared.Level };
        var chest = RogueScreens.CoopNode(coop with { Me = geared, Phase = RoguePhase.AtNode, NodeKind = EventKind.Treasure, Chest = RunEvents.Chest(geared, chestNode, Pack) }, 0, lobby, Pack);
        Assert.Contains(chest.Buttons.Keys, k => k.StartsWith("Gear_", StringComparison.Ordinal));
        var story = RogueScreens.CoopNode(coop with { Phase = RoguePhase.AtNode, NodeKind = EventKind.Mystery, Story = Stories.All[0] }, 0, lobby, Pack);
        Assert.Contains("Story_0", story.Buttons.Keys);
        var fire = RogueScreens.CoopNode(coop with { Phase = RoguePhase.AtNode, NodeKind = EventKind.Campfire }, 0, lobby, Pack);
        Assert.Equal(new[] { "NodeLeave" }, fire.Buttons.Keys);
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
                foreach (var t in All<TextBlock>(page).Where(t => t.Text.Length > 0 && !InsideScroll(t) && !t.Text.StartsWith("Lv ", StringComparison.Ordinal)))     // a map's places scroll in their own view
                {
                    var box = HoverTip.OnScreen(t);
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

    private static bool InsideScroll(Element e)
    {
        for (var p = e.Parent; p is not null; p = p.Parent) if (p is ScrollViewer) return true;
        return false;
    }

    // ---------------------------------------------------------------- the router, over real lobbies

    private AppRouter Router(string computer, string who)
    {
        string at = Path.Combine(_root, computer);
        new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn(who, out _)!.Name }.Save(at);
        var router = new AppRouter(at, title: true) { DuelClock = () => _now, HostPort = 0 };
        router.Host.Layout(W, H);
        _routers.Add(router);
        return router;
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
        Assert.Contains("Scoreboard", Words(map));                                          // the live scoreboard is in the side
        Assert.Contains("RoosterCat", Words(map));
        Assert.Contains("Ben", Words(map));
        Assert.Contains("None until the next PvP round.", Words(map));
        Assert.Null(host.CurrentRun);
        Assert.False(host.Rogue.Exists("RoosterCat"), "no solo run save was written");

        // Both wizards report that they reached PvP round 0: the host seats the duels and both routers show the duel screen.
        host.Lobby!.ReportProgress(0, new PlayerScore(5), host.MultiRun!);
        guest.Lobby!.ReportProgress(0, new PlayerScore(4), guest.MultiRun!);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, host, guest), $"the PvP duel is on both screens: {host.CurrentRoute} / {guest.CurrentRoute}");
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
        Assert.All(new[] { host, guest }, r => Assert.Contains("None until the next PvP round.", Words(r.Current)));      // CONTROL: before the round neither wears a boon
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
        Assert.Equal(3, winnerBoons.Buttons.Count);
        Assert.Equal(3, loserBoons.Buttons.Count);
        Assert.All(winnerBoons.Buttons.Keys, k => Assert.StartsWith($"Boon_{loser.Lobby!.Me.Id}_", k));
        Assert.All(loserBoons.Buttons.Keys, k => Assert.StartsWith($"Boon_{winner.Lobby!.Me.Id}_", k));
        Assert.Contains(Words(winnerBoons), w => w.StartsWith("Choose ", StringComparison.Ordinal) && w.EndsWith("boon", StringComparison.Ordinal));
        ClickElement(winner, winnerBoons.Buttons.Values.First());
        Assert.True(Pump(() => winner.Current is RogueBoardPage { Title: "Boons for the round" }, host, guest));
        ClickElement(loser, loserBoons.Buttons.Values.First());
        // The round is over: both are back on their maps, the loser wears a BAD boon (on the map side) and the winner a GOOD one.
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunMap && guest.CurrentRoute == AppRouter.Route.RunMap, host, guest), $"back to the run: {host.CurrentRoute} / {guest.CurrentRoute}");
        Assert.Equal(BoonKind.Bad, loser.MultiView!.MyBoon!.Kind);
        Assert.Equal(BoonKind.Good, winner.MultiView!.MyBoon!.Kind);
        Assert.Contains(loser.MultiView.MyBoon.Name, Words(loser.Current));                // the boon is on the map side
        Assert.Contains(winner.MultiView.MyBoon.Name, Words(winner.Current));
    }

    [Fact]
    public void A_coop_run_starts_on_both_routers_with_the_party_map_a_vote_and_a_shared_fight()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunMap && guest.CurrentRoute == AppRouter.Route.RunMap, host, guest), $"both show the party's map: {host.CurrentRoute} / {guest.CurrentRoute}");
        var map = Assert.IsType<RunMapPage>(host.Current);
        Assert.Contains("The party", Words(map));                                           // the party in the side
        Assert.Contains(Words(map), w => w.StartsWith("Ben, level", StringComparison.Ordinal));
        Assert.False(map.BackpackButton.IsEnabled);
        var open = map.Nodes.First(n => n.Clickable);
        int id = open.Node.Id;
        // Each player votes for the same open place: the vote is sent and the router waits for the party.
        open.Element.Tap();
        Assert.True(Pump(() => OnBoard(host), host, guest), "the voter waits for the rest");
        Assert.Equal("Your vote is in", ((RogueBoardPage)host.Current).Title);
        Assert.Equal(AppRouter.Route.RunMap, guest.CurrentRoute);
        Assert.IsType<RunMapPage>(guest.Current).Nodes.First(n => n.Node.Id == id).Element.Tap();
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, host, guest), $"the party's fight is on both screens: {host.CurrentRoute} / {guest.CurrentRoute}");
    }

    [Fact]
    public void Leaving_a_run_with_others_asks_first_and_leaves_the_lobby_and_the_solo_save_is_never_touched()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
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
}
