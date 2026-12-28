using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// Update 0.8.4.1, campaign C1 "menus", the Gl2D (Linux) side: Change player on the title (item 2), Sandbox Options out of the title and into the lobby, read-only for a guest (item 3),
/// the boss fights list from the duel screen and the lobby's third tab (item 1), and the computer wizards the player sets: a boss fight's helpers and the computer places of a lobby
/// (item 11). The twin of the App's <c>MenusC1Tests</c>, over the real Gl2D pages, the real <see cref="AppRouter"/> and real lobbies on this computer. Each test says its control.
/// </summary>
[Collection("GlSounds")]
public sealed class MenusC1GlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wd-c1-" + Guid.NewGuid().ToString("N"));
    private readonly string guestFolder = Path.Combine(Path.GetTempPath(), "wd-c1-g-" + Guid.NewGuid().ToString("N"));
    private DateTime now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        foreach (string f in new[] { folder, guestFolder })
            try { if (Directory.Exists(f)) Directory.Delete(f, true); } catch (IOException) { }
    }

    // ---------------------------------------------------------------- helpers

    private static IEnumerable<Element> All(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in All(c)) yield return d;
    }

    private static UiHost Mount(Element page, int w = W, int h = H)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host, w, h);
        return host;
    }

    private static void Frame(UiHost host, int w = W, int h = H) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    /// <summary>A real click in the middle of the element as it is on the screen (a scaled box moves it).</summary>
    private static void Click(UiHost host, Element e, int w = W, int h = H)
    {
        Frame(host, w, h);
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
        Frame(host, w, h);
    }

    private static void ClickAt(UiHost host, Rect r)
    {
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    /// <summary>The disc of a place of the ring where it is seen: the ring may be drawn smaller than it was laid out.</summary>
    private static Rect Disc(BackdropRing ring, Seat seat)
    {
        var (d, laid, seen) = (ring.DiscOf(seat), ring.RenderBounds, HoverTip.OnScreen(ring));
        double k = seen.Width / laid.Width;
        return new Rect(seen.X + (d.X - laid.X) * k, seen.Y + (d.Y - laid.Y) * k, d.Width * k, d.Height * k);
    }

    private static string[] Words(Element root) => All(root).SelectMany(e => e switch
    {
        TextBlock t => new[] { t.Text },
        PaperView.Back paper => paper.Words.ToArray(),
        ActionButton b => new[] { b.Text },
        PickButton p => new[] { p.Text },
        _ => Array.Empty<string>(),
    }).ToArray();

    private HostLobby OpenHost(int side = 2, DuelFormat format = DuelFormat.PvPAlternating)
    {
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = format, SideSize = side, Difficulty = Difficulty.Easy, PlayerSchool = "fire", Level = 20 }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private async Task<GuestLobby> JoinAs(HostLobby host, string name, string? school)
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}");
            await Task.Delay(5);
        }
    }

    // The router, as the other router tests make it.

    private AppRouter Router(string? who, string at, bool title = true)
    {
        var settings = new Settings { Speed = PlaySpeed.Instant };
        if (who is not null) settings = settings with { LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn(who, out _)!.Name };
        settings.Save(at);
        var router = new AppRouter(at, title) { DuelClock = () => now, HostPort = 0 };
        router.Host.Layout(W, H);
        return router;
    }

    private static T? Find<T>(Element e, Func<T, bool>? where = null) where T : Element
    {
        if (e is T t && (where is null || where(t))) return t;
        foreach (var c in e.VisualChildren)
            if (Find(c, where) is { } hit) return hit;
        return null;
    }

    private static void ClickElement(AppRouter router, Element e)
    {
        Draw2DSurface.RenderRgba(W, H, c => { router.Host.Layout(W, H); router.Render(c); });      // a page inside a scaled box is only placed once it has been drawn
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static void ClickButton(AppRouter router, string text)
    {
        Draw2DSurface.RenderRgba(W, H, c => { router.Host.Layout(W, H); router.Render(c); });
        var b = Find<ActionButton>(router.Root, x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}");
        ClickElement(router, b);
    }

    private static T Expect<T>(AppRouter router, AppRouter.Route route) where T : ScreenPage
    {
        Assert.Equal(route, router.CurrentRoute);
        return Assert.IsType<T>(router.Current);
    }

    private void Frame(AppRouter router, double seconds = 0.05)
    {
        now = now.AddMilliseconds(seconds * 1000);
        router.Tick(seconds);
        router.Host.Layout(W, H);
    }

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

    // ================================================================ item 2 and item 3: Change player and Sandbox Options

    [Fact]
    public void Change_player_is_a_board_of_the_title_and_the_start_screen_has_none()
    {
        // CONTROL: break it by putting "Sandbox Options" back in the title's row in place of "Change player", and by giving the start screen a "Change player" board again: both asserts fail.
        var title = new TitleScreen("0.8.4.1");
        var host = Mount(title);
        var heard = new List<string>();
        title.PlayerWanted += () => heard.Add("player");
        var board = Assert.Single(title.Others, b => b.Text == "Change player");
        Click(host, board);
        Assert.Equal(new[] { "player" }, heard);

        var start = new StartScreen(new DuelChoices(), new PlayerStore(Path.Combine(folder, "players")).SignIn("Morgana", out _), null, Pack);
        Mount(start);
        Assert.DoesNotContain("Change player", Words(start));
        Assert.Contains("Sandbox Options", Words(start));
    }

    [Fact]
    public void The_title_has_no_Sandbox_Options_and_the_start_screen_keeps_it()
    {
        // CONTROL: break it by putting the Sandbox Options entry back in TitleScreen's row: the first assert fails; by dropping the StartScreen board: the second fails.
        var title = new TitleScreen("0.8.4.1");
        Mount(title);
        Assert.DoesNotContain("Sandbox Options", Words(title));
        Assert.Equal(new[] { "Play with others", "Schools", "Change player", "Quit" }, title.Others.Select(b => b.Text));

        var start = new StartScreen(new DuelChoices());
        var host = Mount(start);
        var heard = 0;
        start.RulesWanted += () => heard++;
        Click(host, start.RulesButton);
        Assert.Equal(1, heard);
    }

    [Fact]
    public void A_read_only_rules_page_shows_the_hosts_rules_and_changes_nothing()
    {
        // CONTROL: break it by ignoring readOnly in RulesPage (the picks, the sliders and Reset all work again): the guest half fails, the editable half is the proof the clicks would count.
        var rules = new GameRules { PvPSeconds = 45, PvESeconds = 0, FastPvP = true, Stats = new WizardStats { Health = 120 } };

        // An editable page: the same clicks do change things (this is what the read-only half must NOT see).
        var editable = new RulesPage(rules);
        var raised = new List<GameRules>();
        editable.Changed += raised.Add;
        var ui = Mount(editable);
        Click(ui, editable.SecondsPick(pve: true, 30));
        Click(ui, editable.FastPick(on: false));
        Assert.Equal(2, raised.Count);
        Assert.Equal(30, raised[0].PvESeconds);
        Assert.False(editable.IsReadOnly);
        Assert.Null(editable.HostSays);

        // The read-only page shows what the lobby has, and nothing it does changes anything or raises Changed.
        var page = new RulesPage(rules, readOnly: true);
        var seen = new List<GameRules>();
        page.Changed += seen.Add;
        var host = Mount(page);
        Assert.True(page.IsReadOnly);
        Assert.Equal("The host sets these. You can look, not change.", page.HostSays);
        Assert.True(page.SecondsPick(pve: false, 45).On());                           // it shows the host's pick
        Assert.True(page.SecondsPick(pve: true, 0).On());
        Assert.True(page.FastPick(on: true).On());
        Click(host, page.SecondsPick(pve: true, 30));
        Click(host, page.FastPick(on: false));
        page.ShowTab(stats: true);
        Frame(host);
        var slider = page.SliderFor("Health");
        Assert.Equal(120, slider.Value);
        slider.Focus();
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Right));
        slider.Nudge(+1);
        slider.Move(150);
        page.ResetStats();
        if (Seen.New) Assert.Null(Seen.Part(page, "ResetStats"));
        else Assert.Equal(Visibility.Collapsed, page.ResetButton.Visibility);
        Assert.Empty(seen);
        Assert.Equal(rules, page.Rules);
        page.ShowTab(stats: false);
        Frame(host);
        Assert.True(page.SecondsPick(pve: true, 0).On());                             // and still shows the host's rules
        Assert.True(page.FastPick(on: true).On());
        Assert.Equal(120, slider.Value);
    }

    [Fact]
    public void In_the_lobby_the_host_edits_the_sandbox_options_and_the_guest_only_looks()
    {
        // CONTROL: break it by dropping the host.SetGameRules(rules) line of AppRouter.ShowLobbyRules (the host's guest never hears it), and by making the guest's page editable (readOnly: false).
        var host = Router("Merlin", folder);
        var guest = Router("Ben", guestFolder);
        ClickButton(host, "Play with others");
        ClickButton(host, "Open a lobby");
        ClickButton(host, "Go");              // 0.8.4.2: a lobby opens on the modes page; Go on the Duel takes everybody to the duel page
        var hostPage = Expect<LobbyScreen>(host, AppRouter.Route.Lobby);
        int port = ((HostLobby)host.Lobby!).Port;
        ClickButton(guest, "Play with others");
        var others = Expect<OthersPage>(guest, AppRouter.Route.Others);
        others.Address = $"127.0.0.1:{port}";
        ClickButton(guest, "Join");
        Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Lobby, 15, host, guest), "the guest did not get into the lobby");
        Assert.True(Pump(() => host.Lobby!.State.People.Count == 2, 10, host, guest), "the host never saw Ben");
        var guestPage = Expect<LobbyScreen>(guest, AppRouter.Route.Lobby);

        // The host: the board of the lobby head opens the editable page, a pick changes the lobby's rules (and is remembered as the host's own), Back is the same lobby.
        Assert.NotNull(hostPage.RulesButton);
        ClickElement(host, hostPage.RulesButton);
        var rules = Expect<RulesPage>(host, AppRouter.Route.Rules);
        Assert.False(rules.IsReadOnly);
        ClickElement(host, rules.SecondsPick(pve: true, 45));
        Assert.True(Pump(() => host.Lobby!.State.Rules.PvESeconds == 45, 5, host, guest), "the lobby did not get the host's pick ");
        Assert.Equal(45, host.Lobby!.State.Rules.PvESeconds);                       // CONTROL: the lobby really got it
        Assert.Equal(45, host.Settings.Rules.PvESeconds);
        ClickElement(host, rules.FastPick(on: true));
        Assert.True(Pump(() => host.Lobby.State.Rules.FastPvP, 5, host, guest), "Fast PvP did not reach the lobby");
        ClickButton(host, "Back");
        Assert.Same(hostPage, Expect<LobbyScreen>(host, AppRouter.Route.Lobby));

        // The guest hears it, looks at it read only, and nothing it clicks reaches the lobby or its own settings.
        Assert.True(Pump(() => guest.Lobby!.State.Rules.PvESeconds == 45 && guest.Lobby.State.Rules.FastPvP, 10, host, guest), "the guest never heard the host's rules");
        var before = guest.Settings.Rules;
        ClickElement(guest, guestPage.RulesButton);
        var look = Expect<RulesPage>(guest, AppRouter.Route.Rules);
        Assert.True(look.IsReadOnly);
        Assert.True(look.SecondsPick(pve: true, 45).On());                            // it shows the host's rules
        Assert.True(look.FastPick(on: true).On());
        ClickElement(guest, look.SecondsPick(pve: true, 10));
        ClickElement(guest, look.FastPick(on: false));
        Pump(() => false, 0.3, host, guest);
        Assert.Equal(45, host.Lobby.State.Rules.PvESeconds);                        // CONTROL: the host's lobby is as it was
        Assert.True(host.Lobby.State.Rules.FastPvP);
        Assert.Equal(before, guest.Settings.Rules);
        ClickButton(guest, "Back");
        Assert.Same(guestPage, Expect<LobbyScreen>(guest, AppRouter.Route.Lobby));
    }

    // ================================================================ item 1: the boss fights list

    [Fact]
    public void The_list_of_boss_fights_shows_each_fight_with_its_eight_bosses()
    {
        // CONTROL: break it by cutting BossFights.List's fight to four bosses (Play test pins the list too): the medallion count fails.
        var duelScreen = new BossList(Pack, inLobby: false);
        var ui = Mount(duelScreen);
        var entry = Assert.Single(duelScreen.Entries);
        Assert.Equal(BossFights.List.Single(), entry.Fight);
        Assert.Equal("Choose", entry.Choose.Text);
        Assert.Empty(duelScreen.ModePicks);                                         // the duel screen picks Standard or Challenge on the boss page
        var words = Words(duelScreen);
        Assert.Contains(BossFights.List[0].Title, words);
        Assert.Contains(BossFights.List[0].About, words);
        if (Seen.New) Assert.Equal(8, Seen.Ids(duelScreen, "BossOf").Count(i => Seen.The(duelScreen, i).ToolTip is string t && t.EndsWith(" boss", StringComparison.Ordinal)));
        else Assert.Equal(8, All(duelScreen).OfType<Border>().Count(b => b.ToolTip is string t && t.EndsWith(" boss", StringComparison.Ordinal)));      // the eight medallions

        var lobby = new BossList(Pack, inLobby: true, BossMode.Challenge);
        Mount(lobby);
        Assert.Equal(new[] { BossMode.Standard, BossMode.Challenge }, lobby.ModePicks.Select(m => m.Mode));
        Assert.True(lobby.ModePicks.Single(m => m.Mode == BossMode.Challenge).Pick.On());
        Assert.Equal("Fight this together", lobby.Entries.Single().Choose.Text);
        Assert.Equal(BossMode.Challenge, lobby.Mode);
        var chosen = new List<(string, BossMode)>();
        lobby.Chosen += (f, m) => chosen.Add((f.Id, m));
        var host = Mount(lobby);
        Click(host, lobby.Entries.Single().Choose);
        Assert.Equal(new[] { ("4v8", BossMode.Challenge) }, chosen);
        _ = ui;
    }

    [Fact]
    public void A_list_of_boss_fights_closes_unchosen_and_a_mode_the_card_file_lacks_cannot_be_picked()
    {
        // CONTROL: break it by letting Close raise Chosen: the first part fails; by dropping the Ready() guard of the mode pick: the second part fails.
        var list = new BossList(Pack, inLobby: true);
        var ui = Mount(list);
        int chosen = 0, closed = 0;
        list.Chosen += (_, _) => chosen++;
        list.Closed += () => closed++;
        Click(ui, list.Close);
        Assert.Equal((0, 1), (chosen, closed));

        var bare = SampleContent.StarterPack with { Characters = Pack.Characters.Where(c => !c.Id.EndsWith(".challenge", StringComparison.Ordinal)).ToArray() };
        Assert.False(BossFights.IsReady(bare, BossMode.Challenge));                  // the stand-in card file lacks the challenge bosses
        var lacking = new BossList(bare, inLobby: true);
        var host = Mount(lacking);
        Click(host, lacking.ModePicks.Single(m => m.Mode == BossMode.Challenge).Pick);
        Assert.Equal(BossMode.Standard, lacking.Mode);                               // the click was not taken
        Assert.True(lacking.ModePicks.Single(m => m.Mode == BossMode.Standard).Pick.On());
    }

    [Fact]
    public void The_list_is_opened_by_the_modes_pages_Go_on_Boss_fights_and_leads_to_the_boss_page_with_the_helpers_that_were_set()
    {
        // CONTROL: break it by calling BossesChosen straight from Go (no list): the list asserts fail; by dropping the helpers from BossPage.Choices(): the plan assert fails.
        var router = Router("RoosterCat", folder, title: false);
        Expect<StartScreen>(router, AppRouter.Route.Start);
        ClickButton(router, "Back");                                                  // the start screen's Back is the modes page (0.8.4.2)
        var start = Expect<ModesPage>(router, AppRouter.Route.Modes);
        start.Select(GameModes.Bosses);
        ClickButton(router, "Go");
        Assert.True(start.BossListOpen);
        Assert.Equal(AppRouter.Route.Modes, router.CurrentRoute);
        ClickButton(router, "Close");
        Assert.False(start.BossListOpen);
        ClickButton(router, "Go");
        ClickButton(router, "Choose");
        Assert.False(start.BossListOpen);
        var page = Expect<BossPage>(router, AppRouter.Route.Bosses);
        Assert.Equal(new Seat(0, 1), page.ChosenHelper);

        page.Choose(new Seat(0, 2));
        ClickElement(router, page.HelperPanel.Tiles.Single(t => t.School == "storm").Tile);
        page.Choose(new Seat(0, 1));
        ClickElement(router, page.HelperPanel.Tiles.Single(t => t.School == "life").Tile);
        ClickButton(router, "Fight");
        Assert.True(Pump(() => router.Session is { IsChoosing: true } || router.CurrentRoute == AppRouter.Route.Duel, 30, router), "the boss fight did not start");
        var plan = router.Session!.Plan;
        Assert.Equal(("life", "storm"), (plan.SideA[1].School, plan.SideA[2].School));
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}"), plan.SideB.Select(b => b.Character));
    }

    // ================================================================ item 11: the boss helpers

    [Fact]
    public void The_boss_helpers_are_set_by_clicking_them_in_the_ring_and_reach_the_plan()
    {
        // CONTROL: break it by letting Choose() take any seat (a boss or your own wizard): the "changed nothing" asserts fail; by dropping the Helpers line of Choices(): the plan asserts fail.
        var page = new BossPage(Pack, new BossChoices { School = "fire", Seed = 5 });
        var ui = Mount(page, 1280, 1500);
        Assert.Empty(page.HelperPanel.PlayPicks);                                   // the helpers always play well: no Gentle or Hard
        Assert.Equal(new Seat(0, 1), page.ChosenHelper);

        // A real click on a helper's disc in the ring chooses it; your own wizard and a boss do nothing.
        Frame(ui, 1280, 1500);
        ClickAt(ui, Disc(page.Ring, new Seat(0, 2)));
        Assert.Equal(new Seat(0, 2), page.ChosenHelper);
        ClickAt(ui, Disc(page.Ring, new Seat(0, 0)));
        ClickAt(ui, Disc(page.Ring, new Seat(1, 3)));
        page.Choose(new Seat(1, 5));
        Assert.Equal(new Seat(0, 2), page.ChosenHelper);                            // CONTROL: those did nothing, the first one did
        Assert.Equal("Helper 2", page.HelperPanel.Who);

        // School, then a deck of it.
        Click(ui, page.HelperPanel.Tiles.Single(t => t.School == "storm").Tile, 1280, 1500);
        var decks = page.HelperPanel.DeckChoices();
        Assert.True(decks.Count > 1, "the ready-made decks of the school are on the list");
        Click(ui, page.HelperPanel.DeckBoard, 1280, 1500);
        Assert.True(page.HelperPanel.Layer.IsOpen);                                 // the list of decks opens beside the board
        decks = page.HelperPanel.DeckChoices();
        var picked = decks[1];
        picked.Text.ToString();
        Frame(ui, 1280, 1500);
        Click(ui, picked, 1280, 1500);
        Assert.False(page.HelperPanel.Layer.IsOpen);
        var set = Assert.Single(page.Choices().Helpers!);
        Assert.Equal((new Seat(0, 2), "storm"), (set.Seat, set.School));
        Assert.NotNull(set.Deck);

        // Another helper Random (a school and a deck drawn at the start): it sets nothing, so it is not in the choices.
        page.Choose(new Seat(0, 3));
        Click(ui, page.HelperPanel.Tiles.Single(t => t.School == "ice").Tile, 1280, 1500);
        Assert.Equal(2, page.Choices().Helpers!.Count);
        Click(ui, page.HelperPanel.Tiles.Single(t => t.School is null).Tile, 1280, 1500);
        Assert.Equal(new[] { new Seat(0, 2) }, page.Choices().Helpers!.Select(h => h.Seat));

        // What was set reaches the plan of the fight, and comes back when the page is built again from its choices (Play again, the decks).
        var choices = page.Choices() with { Seed = 5 };
        var plan = BossFights.PlanFor(Pack, choices);
        Assert.Equal(("storm", set.Deck!.Id), (plan.SideA[2].School, plan.SideA[2].Deck!.Id));
        var again = new BossPage(Pack, choices);
        Assert.Equal("storm", again.HelperAt(new Seat(0, 2)).School);
        Assert.Null(again.HelperAt(new Seat(0, 3)).School);
    }

    // ================================================================ item 11: the lobby's computer wizards

    [Fact]
    public async Task The_host_sets_a_computer_wizard_in_the_lobby_and_a_guest_cannot()
    {
        // CONTROL: break it by dropping the "_host is null" guard of EditComputer (the guest opens it), and by adding the Set board to a guest's rows: the guest asserts fail.
        var host = OpenHost(side: 2);
        var guest = await JoinAs(host, "Ben", "ice");
        await Until(() => host.State.People.Count == 2 && guest.State.People.Count == 2, "both see two people");
        Assert.Equal(new Seat(1, 0), guest.Me.Place);                               // the free places are (0, 1) and (1, 1)

        var page = new LobbyScreen(host);
        var ui = Mount(page);
        var guestPage = new LobbyScreen(guest);
        Mount(guestPage);
        Assert.Equal(new[] { new Seat(0, 1), new Seat(1, 1) }, page.SetButtons.Select(b => b.Place).OrderBy(x => x.Team).ThenBy(x => x.Position));
        Assert.Empty(guestPage.SetButtons);                                         // CONTROL: the host's page has them, the guest's does not
        guestPage.EditComputer(new Seat(0, 1));
        Assert.Null(guestPage.EditingComputer);                                     // and a guest can not open the editor any other way

        // The set board of a row does not sit the host down, it opens the editor.
        var place = host.Me.Place;
        Click(ui, page.SetButtons.Single(b => b.Place == new Seat(0, 1)).Button);
        Assert.Equal(new Seat(0, 1), page.EditingComputer);
        Assert.Equal(place, host.Me.Place);

        // A school, how it plays, a deck, then Random.
        Click(ui, page.ComputerEditor.Tiles.Single(t => t.School == "storm").Tile);
        Assert.Equal(("storm", new Seat(0, 1)), (host.State.Computers![0].School, host.State.Computers[0].Seat));
        Click(ui, page.ComputerEditor.PlayPicks.Single(p => p.Difficulty == Difficulty.Medium).Pick);
        Assert.Equal(Difficulty.Medium, host.State.Computers[0].Difficulty);
        var deck = page.ComputerEditor.DeckChoices().Skip(1).First();
        Click(ui, page.ComputerEditor.DeckBoard);
        Click(ui, page.ComputerEditor.DeckChoices().Skip(1).First());
        Assert.NotNull(host.State.Computers[0].Deck);
        Assert.Equal(deck.Text, host.State.Computers[0].Deck!.Name);
        page.Refresh();
        Assert.Contains("Storm computer", page.ColumnWords);

        // The guest sees what the host set.
        await Until(() => guest.State.Computers is { Count: 1 }, "the guest sees the computer");
        guestPage.Refresh();
        Assert.Contains("Storm computer", guestPage.ColumnWords);

        // Random clears the school and the deck (a deck belongs to its school), Hard off clears the rest: the place is as if never set.
        Click(ui, page.ComputerEditor.Tiles.Single(t => t.School is null).Tile);
        Assert.Null(host.State.Computers![0].School);
        Assert.Null(host.State.Computers[0].Deck);
        Click(ui, page.ComputerEditor.PlayPicks.Single(p => p.Difficulty == Difficulty.Medium).Pick);
        Assert.Null(host.State.Computers);

        // Somebody sits on the place while the host edits it: the editor closes.
        Click(ui, page.ComputerEditor.Tiles.Single(t => t.School == "fire").Tile);
        Assert.NotNull(host.State.Computers);
        guest.PickPlace(new Seat(0, 1));
        await Until(() => host.State.At(new Seat(0, 1)) is not null, "Ben sat down");
        page.Refresh();
        Assert.Null(page.EditingComputer);
        Click(ui, page.SetButtons.Single(b => b.Place == new Seat(1, 1)).Button);
        Assert.Equal(new Seat(1, 1), page.EditingComputer);
        Click(ui, page.DoneButton!);
        Assert.Null(page.EditingComputer);
    }

    [Fact]
    public async Task In_a_boss_lobby_the_computer_editor_offers_no_Gentle_or_Hard_and_in_a_duel_lobby_it_does()
    {
        // CONTROL: break it by forcing "_computer.PlaysShown = true" in ShowComputerEditor: the boss half fails.
        var host = OpenHost(side: 2);
        var guest = await JoinAs(host, "Ben", "ice");
        await Until(() => host.State.People.Count == 2, "Ben is in");
        var page = new LobbyScreen(host);
        var ui = Mount(page);

        page.EditComputer(new Seat(0, 1));
        Assert.True(page.ComputerEditor.PlaysShown);                                // a duel lobby: Gentle and Hard are there
        Assert.Equal(3, page.ComputerEditor.PlayPicks.Count);

        host.SetBoss(BossMode.Standard);
        await Until(() => guest.State.Boss is not null, "the boss fight reaches Ben");
        page.Refresh();
        Frame(ui);
        // Ben stands somewhere in the boss lobby; the places that are still free are the ones with a Set board.
        Assert.NotEmpty(page.SetButtons);
        page.EditComputer(page.SetButtons[0].Place);
        Assert.NotNull(page.EditingComputer);
        Assert.False(page.ComputerEditor.PlaysShown);                               // a boss lobby: school and deck only, the helpers always play well

        host.SetBoss(null);
        await Until(() => guest.State.Boss is null, "the duel lobby reaches Ben");
        page.Refresh();
        page.EditComputer(page.SetButtons[0].Place);
        Assert.NotNull(page.EditingComputer);
        Assert.True(page.ComputerEditor.PlaysShown);                                // back to duels: they come back
    }

    [Fact]
    public async Task A_computer_the_host_set_shows_its_school_in_the_row_and_in_the_ring()
    {
        // CONTROL: break it by dropping the ComputerAt(...) term of ShowScene: the ring assert fails; by dropping the `set?.School` of PlaceRow: the row asserts fail.
        var host = OpenHost(side: 2);
        host.SetComputer(new Seat(0, 1), new ComputerPick(new Seat(0, 1), "ice"));
        await Task.CompletedTask;
        var page = new LobbyScreen(host);
        Mount(page);
        Assert.Contains("Ice computer", page.ColumnWords);
        Assert.Contains("Computer", page.ColumnWords);                              // the other free place is still plain
        Assert.Equal("ice", page.Scene.Seats.Single(s => s.Seat == new Seat(0, 1)).School);
        Assert.Equal(SchoolTile.RandomId, page.Scene.Seats.Single(s => s.Seat == new Seat(1, 1)).School);
    }

    // ================================================================ the pictures

    [Fact]
    public void The_shot_set_has_the_new_pages_and_they_come_out_drawn()
    {
        foreach (string name in new[] { "rules-read-only", "rules-stats-read-only", "boss-page", "boss-list-modes", "lobby-boss-list", "lobby-boss-computer-editor", "lobby-computers", "lobby-computer-editor" })
            Assert.Contains(name, PageShots.Names);
    }
}
