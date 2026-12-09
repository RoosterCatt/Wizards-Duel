using System.Diagnostics;
using System.Reflection;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// Update 0.8.4.1, campaign C3 "duels with others", the Gl2D (Linux) side: the finished tournament duel (item 10), the battle report on the end screen and its Sandbox option (10a),
/// the catch-up of a watched duel (9), taking a pick back (12, single-player and multiplayer), the teammates' picks shown while choosing (12a), the speed vote (9a) and the Sandbox
/// Options that open read-only for the host too while the rules are locked (BK). The twin of the App's C3 tests, over the real Gl2D pages and screen, the real <see cref="AppRouter"/>
/// and real lobbies on this computer (a host and a guest on localhost): what the WPF tests stage by hand (an internal link) is here a real net duel, because Play is final and
/// does not show its internals to this project. Each test says its control; the ones marked RUN were made to fail by breaking the code, seen to fail, and restored.
/// </summary>
[Collection("GlSounds")]
public sealed class DuelsWithOthersGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private const double StepMs = 17;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wd-c3-" + Guid.NewGuid().ToString("N"));
    private DateTime now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (IOException) { }
    }

    // ---------------------------------------------------------------- helpers

    private static IEnumerable<Element> All(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in All(c)) yield return d;
    }

    private static T? Find<T>(Element e, Func<T, bool>? where = null) where T : Element
    {
        if (e is T t && (where is null || where(t))) return t;
        foreach (var c in e.VisualChildren)
            if (Find(c, where) is { } hit) return hit;
        return null;
    }

    private static string[] Words(Element root) => All(root).SelectMany(e => e switch
    {
        TextBlock t => new[] { t.Text },
        ActionButton b => new[] { b.Text },
        PickButton p => new[] { p.Text },
        _ => Array.Empty<string>(),
    }).ToArray();

    private static UiHost Mount(Element page, int w = W, int h = H)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host, w, h);
        return host;
    }

    private static void Frame(UiHost host, int w = W, int h = H) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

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

    // ---------------------------------------------------------------- the router, and a guest at another computer

    private AppRouter Router(string at, string who, PlaySpeed speed = PlaySpeed.Normal, GameRules? rules = null, bool title = true)
    {
        var settings = new Settings { Speed = speed, Rules = rules ?? new GameRules() };
        settings = settings with { LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn(who, out _)!.Name };
        settings.Save(at);
        var router = new AppRouter(at, title) { DuelClock = () => now, HostPort = 0 };
        router.Host.Layout(W, H);
        return router;
    }

    private static void ClickElement(AppRouter router, Element e)
    {
        Draw2DSurface.RenderRgba(W, H, c => { router.Host.Layout(W, H); router.Render(c); });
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

    private void Frame(AppRouter router, double seconds = StepMs / 1000)
    {
        now = now.AddMilliseconds(seconds * 1000);
        router.Tick(seconds);
        router.Host.Layout(W, H);
    }

    private bool Pump(Func<bool> until, double wallSeconds, AppRouter router, Action? alongside = null, double frame = 0.05)
    {
        var wall = Stopwatch.StartNew();
        while (!until())
        {
            if (wall.Elapsed.TotalSeconds > wallSeconds) return false;
            Frame(router, frame);                                       // more than the pump's 40 ms, so every frame takes the lobby events
            alongside?.Invoke();
            Thread.Sleep(2);
        }
        return true;
    }

    /// <summary>A person at another computer: a real <see cref="GuestLobby"/>. It takes its lobby events and shows the steps of its own duel (nothing is drawn), and the test plays its seat.</summary>
    private sealed class Guest
    {
        public readonly GuestLobby Lobby;
        public DuelSession? Session;
        public readonly List<LobbyEvent> Events = new();

        public Guest(GuestLobby lobby) => Lobby = lobby;

        public void Pump()
        {
            while (Lobby.TryTake() is { } e)
            {
                Events.Add(e);
                if (e is LobbyEvent.DuelStarted d) Session = d.Session;
            }
            if (Session is { } s)
                while (s.TryTake() is { } step) s.Finished(step);
        }

        public bool Choosing => Session is { IsChoosing: true };

        /// <summary>The first card that can be paid and cast without a target to pick (else null).</summary>
        public CardView? Castable()
        {
            var view = Session!.View;
            foreach (var card in view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant && c.Spell.Mode == TargetMode.SingleEnemy).OrderByDescending(c => c.Spell.PipCost))
                if (Targeting.For(view, card).Choices.Count > 0 && WhyNot.Cast(view, card.Id, true) is null) return card;
            return null;
        }
    }

    /// <summary>The GL game hosts a real duel on a localhost socket and a Play guest takes the other place. PvE: two people on one side against computers; PvP: one against one.</summary>
    private async Task<(AppRouter Router, HostLobby Lobby, Guest Guest, DuelScreen Screen)> StartWithOthers(bool pve, string at, PlaySpeed speed = PlaySpeed.Normal)
    {
        var router = Router(at, "Merlin", speed);
        ClickButton(router, "Play with others");
        ClickButton(router, "Open a lobby");
        ClickButton(router, "Go");              // 0.8.4.2: a lobby opens on the modes page; Go on the Duel takes everybody to the duel page
        var lobby = Assert.IsType<HostLobby>(router.Lobby);
        var page = Assert.IsType<LobbyScreen>(router.Current);
        var joining = Task.Run(() => GuestLobby.Join(Pack, $"127.0.0.1:{lobby.Port}", "Ben", "ice"));
        Assert.True(Pump(() => joining.IsCompleted, 15, router), "the guest never finished joining");
        var (joined, why) = await joining;
        Assert.True(joined is not null, why);
        _open.Add(joined!);
        var guest = new Guest(joined!);
        lobby.SetRules(pve ? DuelFormat.PvE : DuelFormat.PvPAlternating, pve ? 2 : 1, easy: true);
        Assert.True(Pump(() => joined!.State.SideSize == (pve ? 2 : 1), 10, router, guest.Pump), "the guest never got the rules");
        page.PickSchool("fire");
        joined!.PickPlace(pve ? new Seat(0, 1) : new Seat(1, 0));
        joined.SetReady(true);
        Assert.True(Pump(() => lobby.State.WhyNotStart() is null, 10, router, guest.Pump), $"{lobby.State.WhyNotStart()}");
        Assert.Null(lobby.StartDuel(61));
        Assert.True(Pump(() => router.CurrentRoute == AppRouter.Route.Duel && guest.Session is not null, 20, router, guest.Pump), $"host stayed on {router.CurrentRoute}");
        var screen = Assert.IsType<DuelScreen>(router.Current);
        return (router, lobby, guest, screen);
    }

    // ================================================================ item 10a: the battle report on the end screen

    [Fact]
    public void The_end_screen_shows_the_battle_report_and_Hide_report_toggles_it()
    {
        // RUN control: in EndScreen change `report is { Done: true, Wizards.Count: > 0 }` to `false`: the report half fails. The report-less halves are the built-in control.
        var (over, report) = DuelShots.PlayForReport();
        Assert.True(report.Done && report.Wizards.Count > 0);

        var plain = EndScene.WithCircle(new EndScreen(over));
        Assert.Null(plain.Report);                                                  // no report given: no panel, no board
        Assert.Null(plain.ReportToggle);
        Assert.DoesNotContain("Battle report", Words(plain));
        var notOver = EndScene.WithCircle(new EndScreen(over, report: new BattleReport()));      // a report that is not done is none
        Assert.Null(notOver.Report);

        var end = EndScene.WithCircle(new EndScreen(over, report: report));
        var ui = Mount(end);
        Assert.NotNull(end.Report);
        Assert.True(end.ReportShown);
        Assert.Contains("Battle report", Words(end));
        var top = report.Wizards.First(w => w.Seat == report.MostDamage);
        Assert.Contains($"{top.Name} did the most damage ({top.DamageDealt}).", Words(end));
        Assert.Equal(report.Wizards.Count, end.ReportRows.Count);                   // one row for each wizard of both sides
        foreach (var w in report.Wizards)
        {
            string row = end.ReportRows.Single(r => r.Contains($"| {w.DamageDealt} | {w.DamageTaken} | {w.Healing} | {w.Casts} | {w.Knockouts} |", StringComparison.Ordinal) && r.StartsWith(w.Name[..Math.Min(w.Name.Length, 20)], StringComparison.Ordinal));
            Assert.NotNull(row);
        }
        Assert.True(end.Report!.RenderBounds.Width > 600 && end.Report.RenderBounds.Height > 150);      // it is drawn over the stage

        Assert.Equal("Hide report", end.ReportToggle!.Text);
        Click(ui, end.ReportToggle);
        Assert.False(end.ReportShown);
        Assert.Equal("Show report", end.ReportToggle.Text);
        Click(ui, end.ReportToggle);
        Assert.True(end.ReportShown);
    }

    [Fact]
    public void The_sandbox_rules_page_has_the_battle_report_toggle_and_a_read_only_page_ignores_it()
    {
        // RUN control: make the Tapped handler of the Battle report picks return at once: the editable half fails (Changed never comes).
        var rules = new GameRules();
        Assert.True(rules.ShowBattleReport);                                        // on by default

        var page = new RulesPage(rules);
        var raised = new List<GameRules>();
        page.Changed += raised.Add;
        var ui = Mount(page);
        Assert.Contains("Battle report", Words(page));
        Assert.True(page.ReportPick(on: true).On);
        Click(ui, page.ReportPick(on: false));
        Assert.False(page.Rules.ShowBattleReport);
        Assert.True(page.ReportPick(on: false).On);
        var change = Assert.Single(raised);
        Assert.False(change.ShowBattleReport);
        Click(ui, page.ReportPick(on: true));
        Assert.True(page.Rules.ShowBattleReport);

        var look = new RulesPage(new GameRules { ShowBattleReport = false }, readOnly: true);
        var seen = new List<GameRules>();
        look.Changed += seen.Add;
        var host = Mount(look);
        Assert.True(look.ReportPick(on: false).On);                                 // it shows the host's pick ...
        Click(host, look.ReportPick(on: true));                                     // ... and a click changes nothing
        Assert.False(look.Rules.ShowBattleReport);
        Assert.Empty(seen);
    }

    [Fact]
    public void The_sandbox_rules_page_has_the_pet_places_toggle_and_a_read_only_page_ignores_it()
    {
        // 0.8.4.1 item 8a. RUN control: make the Tapped handler of the Minion places picks return at once: the editable half fails.
        Assert.False(new GameRules().PetPlaces);                                    // off by default
        var page = new RulesPage(new GameRules());
        var raised = new List<GameRules>();
        page.Changed += raised.Add;
        var ui = Mount(page);
        Assert.Contains("Minion places", Words(page));                              // question BK default (0.8.4.2): the heading says minion; the saved key PetPlaces stays
        Assert.DoesNotContain("Pet places", Words(page));                           // control: the old heading is gone
        Assert.True(page.PetPick(on: false).On);
        Click(ui, page.PetPick(on: true));
        Assert.True(page.Rules.PetPlaces);
        Assert.True(page.PetPick(on: true).On);
        Assert.True(Assert.Single(raised).PetPlaces);

        var look = new RulesPage(new GameRules { PetPlaces = true }, readOnly: true);
        var seen = new List<GameRules>();
        look.Changed += seen.Add;
        var host = Mount(look);
        Assert.True(look.PetPick(on: true).On);
        Click(host, look.PetPick(on: false));
        Assert.True(look.Rules.PetPlaces);
        Assert.Empty(seen);
    }

    /// <summary>The player's commands through the session, confirmed as the Confirm board does (the router holds a single-player pick).</summary>
    private static void CommandDriver(AppRouter router)
    {
        if (router.Current is not DuelScreen { InputShown: true } || router.Session is not { IsChoosing: true } session) return;
        var view = session.View;
        foreach (var card in view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant).OrderByDescending(c => c.Spell.PipCost))
        {
            var options = Targeting.For(view, card);
            Seat? target = options.NeedsChoice ? options.Choices.Cast<Seat?>().FirstOrDefault() : null;
            if (options.NeedsChoice && target is null) continue;
            if (WhyNot.Cast(view, card.Id, true) is not null) continue;
            if ((options.Several && options.Choices.Count > 1 ? session.CastOn(card.Id, new[] { options.Choices[0] }) : session.Cast(card.Id, target)).Accepted)
            {
                if (session.CanTakeBack) session.Confirm();
                return;
            }
        }
        session.Pass();
        if (session.CanTakeBack) session.Confirm();
    }

    private bool PlayToEnd(AppRouter router, double seconds = 90)
    {
        var wall = Stopwatch.StartNew();
        while (router.CurrentRoute != AppRouter.Route.End)
        {
            if (wall.Elapsed.TotalSeconds > seconds || router.CurrentRoute != AppRouter.Route.Duel) return false;
            CommandDriver(router);
            Frame(router);
        }
        return true;
    }

    [Fact]
    public void A_duel_that_counts_ends_with_the_report_unless_the_sandbox_option_is_off()
    {
        // RUN control: in AppRouter.BeginDuel drop `settings.Rules.ShowBattleReport &&` from the Ended handler: the Off half fails (the report is shown anyway).
        string on = Path.Combine(folder, "on"), off = Path.Combine(folder, "off");
        var withReport = Router(on, "Morgana", PlaySpeed.Instant, new GameRules { ShowBattleReport = true }, title: false);
        withReport.StartDuel(new DuelChoices { Seed = 21, Format = DuelFormat.PvE, SideSize = 1 });
        Assert.True(PlayToEnd(withReport), "the duel did not reach its end screen");
        Assert.NotNull(withReport.End!.Report);
        Assert.True(withReport.End.ReportShown);
        Assert.Equal(2, withReport.End.ReportRows.Count);                           // the player and the computer wizard

        var without = Router(off, "Morgana", PlaySpeed.Instant, new GameRules { ShowBattleReport = false }, title: false);
        without.StartDuel(new DuelChoices { Seed = 21, Format = DuelFormat.PvE, SideSize = 1 });
        Assert.True(PlayToEnd(without));
        Assert.Null(without.End!.Report);                                           // the same duel, the option off: no report, no board
        Assert.Null(without.End.ReportToggle);
        Assert.Equal(withReport.End.Headline, without.End.Headline);                // and it is the same duel
    }

    // ================================================================ item 10: a finished tournament duel

    [Fact]
    public void A_finished_duel_in_the_lobby_says_finished_and_has_no_Watch_board()
    {
        // RUN control: in LobbyPage.Watchable change `if (duel.Over)` to `if (false)`: the finished row gets its Watch board and the "finished" word goes.
        using var alone = HostLobby.Alone(Pack, "RoosterCat", new DuelChoices { SideSize = 2, Format = DuelFormat.PvPAlternating }, out _)!;
        var state = alone.State with { Live = new[] { new LiveDuel(1, "Aric against Bryn"), new LiveDuel(2, "Dara against Ezren", Over: true) } };
        var panel = LobbyPage.Watchable(alone, state)!;
        Assert.NotNull(panel);
        var ui = Mount(panel);
        string[] words = Words(panel);
        Assert.Contains("Aric against Bryn", words);
        Assert.Contains("Dara against Ezren", words);
        Assert.Single(words, w => w == "Watch");                                    // one board: for the duel that still runs
        Assert.Single(words, w => w == "finished");                                 // one word: for the duel that is over
        // The board and the word stand in the rows they belong to: the "finished" word is level with the finished duel, the board with the running one.
        double RowY(string text) => HoverTip.OnScreen(All(panel).OfType<TextBlock>().First(t => t.Text == text)).Y;
        var watch = Find<ActionButton>(panel, b => b.Text == "Watch")!;
        var done = All(panel).OfType<TextBlock>().First(t => t.Text == "finished");
        Assert.True(Math.Abs(HoverTip.OnScreen(watch).Y - RowY("Aric against Bryn")) < 30);
        Assert.True(Math.Abs(HoverTip.OnScreen(done).Y - RowY("Dara against Ezren")) < 30);
        Frame(ui);

        // Nothing over: both rows have their board (the Over flag is all that differs).
        var running = LobbyPage.Watchable(alone, alone.State with { Live = new[] { new LiveDuel(1, "One"), new LiveDuel(2, "Two") } })!;
        Mount(running);
        Assert.Equal(2, Words(running).Count(w => w == "Watch"));
        Assert.DoesNotContain("finished", Words(running));
    }

    // ================================================================ item BK: Sandbox Options read-only for the host while the rules are locked

    [Fact]
    public async Task While_the_rules_are_locked_the_hosts_sandbox_options_open_read_only()
    {
        // RUN control: in AppRouter.ShowLobbyRules drop `|| of.State.RulesLocked` from readOnly: the locked half fails (the host's page is editable).
        var router = Router(folder, "Merlin", PlaySpeed.Instant);
        ClickButton(router, "Play with others");
        ClickButton(router, "Open a lobby");
        ClickButton(router, "Go");              // 0.8.4.2: a lobby opens on the modes page; Go on the Duel takes everybody to the duel page
        var host = Assert.IsType<HostLobby>(router.Lobby);
        host.GoTo(LobbyStep.Tournament);                                    // 0.8.4.2: the page follows the host's step
        host.SetTournament(new TournamentRules(3) { Draft = new DraftRules(6, 20, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Basic) }, 7) });
        Assert.True(Pump(() => router.Current is TournamentScreen, 5, router));
        Assert.False(host.State.RulesLocked);

        // Before the packs open the host's board is editable.
        ClickElement(router, ((TournamentScreen)router.Current!).RulesButton);
        var open = Assert.IsType<RulesPage>(router.Current);
        Assert.False(open.IsReadOnly);
        Assert.Null(open.HostSays);
        ClickButton(router, "Back");
        Assert.IsType<TournamentScreen>(router.Current);                            // back to the lobby page (the tournament's)

        // The packs open (everybody ready): the rules are locked, and the same board opens greyed and does nothing, for the host too.
        host.SetDraftReady(true);
        Assert.True(Pump(() => host.State.RulesLocked, 10, router), "the rules were not locked");
        var tournament = Assert.IsType<TournamentScreen>(router.Current);
        ClickElement(router, tournament.RulesButton);
        var locked = Assert.IsType<RulesPage>(router.Current);
        Assert.True(locked.IsReadOnly);
        Assert.NotNull(locked.HostSays);
        var before = host.State.Rules;
        ClickElement(router, locked.SecondsPick(pve: true, 10));
        ClickElement(router, locked.ReportPick(on: false));
        Assert.Equal(before, host.State.Rules);
        await Task.CompletedTask;
    }

    // ================================================================ item 9: a watched duel is caught up to the live edge

    private static Replay RecordDuel(int seed)
    {
        using var live = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, Seed = seed, EasyOpponent = true });
        new AutoPlayer(live, AutoPlayer.Policy.Sensible, seed).Run(TimeSpan.FromSeconds(25));
        return live.Record("Watched", "test");
    }

    /// <summary>A screen on a host with a clock of hand; ticks it frame by frame.</summary>
    private sealed class Watcher : IDisposable
    {
        public readonly DuelScreen Screen = new();
        public readonly UiHost Host = new();
        public DuelStep.DuelOver? Over;
        public int Ticks;
        private DateTime clock = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

        public Watcher()
        {
            Screen.Clock = () => clock;
            Screen.Ended += o => Over = o;
            Host.Root = Screen;
            Host.Layout(W, H);
        }

        public void Tick(double ms = StepMs)
        {
            clock = clock.AddMilliseconds(ms);
            Host.Tick(ms / 1000);
            Ticks++;
        }

        /// <summary>Ticks until done. The engine thread makes the steps in wall time, so a frame also waits a little (a millisecond), and the frames are counted as the clock of hand sees them.</summary>
        public bool RunUntil(Func<bool> done, int maxTicks, double wallSeconds = 30)
        {
            var wall = Stopwatch.StartNew();
            while (!done())
            {
                if (Ticks >= maxTicks || wall.Elapsed.TotalSeconds > wallSeconds) return false;
                Tick();
                Thread.Sleep(1);
            }
            return true;
        }

        public void Dispose() => Screen.Stop();
    }

    [Fact]
    public void Watching_a_duel_fast_forwards_its_backlog_to_the_end_instead_of_replaying_it_from_the_start()
    {
        // RUN control: in DuelScreen.Watch set `_catchUp = true` to `false`: the watch half fails (it cannot finish in the frames it has at Normal speed).
        var replay = RecordDuel(7);

        // The built-in control: the same duel shown as an ordinary duel at Normal speed is far from finished in 600 frames (10 s of its clock).
        using (var slow = new Watcher())
        using (var plain = replay.Play(Pack))
        {
            slow.Screen.Begin(plain, PlaySpeed.Normal);
            slow.Host.Layout(W, H);
            Assert.False(slow.RunUntil(() => slow.Over is not null, maxTicks: 600), "the control finished by itself: the budget proves nothing");
        }

        using var fast = new Watcher();
        using var session = replay.Play(Pack);                                      // the whole duel is the backlog
        fast.Screen.Watch(session, PlaySpeed.Normal, "Watched", () => { });
        fast.Host.Layout(W, H);
        Assert.True(fast.Screen.CatchingUp);
        Assert.True(fast.RunUntil(() => fast.Over is not null, maxTicks: 600), "the backlog was not fast-forwarded to the end");
        Assert.False(fast.Screen.CatchingUp);
    }

    [Fact]
    public void A_duel_that_is_still_going_is_caught_up_to_its_live_edge_and_then_left_to_play()
    {
        // RUN control: in DuelScreen.CatchUp end the catch-up at the FIRST empty TryTake (the literal rule, racing the engine thread): the round count falls short.
        var full = RecordDuel(9);
        var partial = full with { Moves = full.Moves.Take(Math.Max(2, full.Moves.Count / 2)).ToArray() };
        using var w = new Watcher();
        using var session = partial.Play(Pack);                                     // resolves the moves it has, then waits at the live edge for the rest
        w.Screen.Watch(session, PlaySpeed.Normal, "Watched", () => { });
        w.Host.Layout(W, H);
        Assert.True(w.RunUntil(() => !w.Screen.CatchingUp, maxTicks: 900), "the catch-up never reached the live edge");
        for (int i = 0; i < 60; i++) { w.Tick(); Thread.Sleep(1); }
        Assert.True(w.Screen.IsWatching);
        Assert.Null(w.Over);                                                         // not finished: it stopped at the edge, still running
        Assert.True(session.IsRunning);
        Assert.True(session.View.Round >= 2, $"the backlog did not advance (round {session.View.Round})");
        Assert.NotNull(session.WaitingFor);                                          // the edge: the engine waits for the next choice
    }

    // ================================================================ item 12: taking a pick back, single-player

    /// <summary>One person against one computer, the hold on as the router sets it for single-player. <paramref name="sideSize"/>: take back needs 2 or more
    /// wizards on the person's side (P1 note 4), so the default is two (the person and a computer ally); 1 is the lone wizard whose pick locks on the click.</summary>
    private sealed class HeldRig : IDisposable
    {
        public readonly DuelScreen Screen = new();
        public readonly UiHost Host = new();
        public readonly DuelSession Session;
        public readonly List<DuelStep> Steps = new();
        private DateTime clock = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

        public HeldRig(bool hold, int sideSize = 2)
        {
            Session = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = sideSize, Seed = 13, EasyOpponent = true, PlayerSchool = "fire", OpponentSchool = "ice" });
            Session.HoldPicks = hold;
            Screen.Clock = () => clock;
            Screen.StepBegun += Steps.Add;
            Host.Root = Screen;
            Host.Layout(W, H);
            Screen.Begin(Session, PlaySpeed.Fast);
            Host.Layout(W, H);
        }

        public void Tick(double ms = StepMs)
        {
            clock = clock.AddMilliseconds(ms);
            Host.Tick(ms / 1000);
            Host.Layout(W, H);
        }

        public bool RunUntil(Func<bool> done, double wallSeconds = 30, double ms = StepMs)
        {
            var wall = Stopwatch.StartNew();
            while (!done())
            {
                if (wall.Elapsed.TotalSeconds > wallSeconds) return false;
                Tick(ms);
                Thread.Sleep(1);
            }
            return true;
        }

        public bool OwnPassed => Steps.OfType<DuelStep.Passed>().Any(p => p.Seat == new Seat(0, 0));
        public bool MyTurn => Screen.InputShown && Session.IsChoosing && !Screen.HeldPick;

        public void Click(Element e)
        {
            Host.Layout(W, H);                                                      // a board that was just shown is only placed by a layout
            var r = HoverTip.OnScreen(e);
            var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
            Host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
            Host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
            Host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
        }

        public void Dispose()
        {
            Screen.Stop();
            Session.Dispose();
        }
    }

    [Fact]
    public void A_single_player_pick_is_held_with_Confirm_and_Take_back_and_the_input_is_guarded()
    {
        // RUN control: in DuelScreen.OnCardPicked drop `|| _heldPick` from its first guard: the typed "1" picks a card while the pick is held (the guard half fails).
        using var rig = new HeldRig(hold: true);
        Assert.True(rig.RunUntil(() => rig.MyTurn), "it never became the person's turn");
        Assert.False(rig.Screen.ConfirmShown || rig.Screen.TakeBackShown);          // nothing held yet: the ordinary boards

        rig.Click(rig.Screen.PassButton);                                           // a real click on Pass
        Assert.True(rig.Screen.HeldPick);
        Assert.True(rig.Screen.ConfirmShown && rig.Screen.TakeBackShown);
        Assert.False(rig.Screen.CastShown || rig.Screen.CancelShown);               // Cast and Cancel are hidden while a pick is held
        Assert.StartsWith("You will pass.", rig.Screen.InfoText);
        Assert.False(rig.OwnPassed);                                                // held: nothing resolved

        // The input is guarded: a card cannot be picked and treasure cannot be drawn while a pick is held.
        rig.Host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: '1'));
        Assert.Null(rig.Screen.SelectedCard);
        rig.Host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: 't'));
        Assert.True(rig.Screen.HeldPick);

        // Take back: choosing again, the boards gone.
        rig.Click(rig.Screen.TakeBackButton);
        Assert.False(rig.Screen.HeldPick);
        Assert.False(rig.Screen.ConfirmShown || rig.Screen.TakeBackShown);
        Assert.True(rig.Session.IsChoosing);
        Assert.StartsWith("Your turn", rig.Screen.InfoText);
        Assert.False(rig.OwnPassed);

        // A card can be picked again (the control that the guard was the held state and not a dead screen).
        rig.Host.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: '1'));
        Assert.NotNull(rig.Screen.SelectedCard);
        rig.Host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
        Assert.Null(rig.Screen.SelectedCard);

        // Pass again and Confirm: it resolves.
        rig.Click(rig.Screen.PassButton);
        Assert.True(rig.Screen.HeldPick);
        rig.Click(rig.Screen.ConfirmButton);
        Assert.False(rig.Screen.HeldPick);
        Assert.True(rig.RunUntil(() => rig.OwnPassed), "the confirmed pass never resolved");
    }

    [Fact]
    public void The_router_holds_the_picks_of_a_single_player_duel_and_of_no_other()
    {
        // RUN control: drop `started.HoldPicks = started.CanPause;` from AppRouter.BeginDuel: the pick commits at once and the held half fails.
        var router = Router(Path.Combine(folder, "hold"), "Morgana", PlaySpeed.Fast, title: false);
        router.StartDuel(new DuelChoices { Seed = 13, Format = DuelFormat.PvE, SideSize = 2, EasyOpponent = true });     // two wizards on the side: take back exists (P1 note 4)
        var screen = Assert.IsType<DuelScreen>(router.Current);
        var wall = Stopwatch.StartNew();
        while (!(screen.InputShown && router.Session!.IsChoosing))
        {
            Assert.True(wall.Elapsed.TotalSeconds < 20, "it never became the person's turn");
            Frame(router);
            Thread.Sleep(1);
        }
        Assert.True(router.Session!.HoldPicks);
        Assert.True(router.Session.CanTakeBack);
        ClickButton(router, "Pass");
        Assert.True(screen.HeldPick);
        Assert.True(screen.ConfirmShown && screen.TakeBackShown);
    }

    [Fact]
    public void The_router_gives_a_lone_wizard_no_take_back_the_pick_locks_on_the_click()
    {
        // P1 note 4 (and note 1 for duels). RUN control: drop `&& OwnSideWizards >= 2` from DuelSession.CanTakeBack: the Pass is held and the Confirm and Take back boards show.
        var router = Router(Path.Combine(folder, "lone"), "Morgana", PlaySpeed.Fast, title: false);
        router.StartDuel(new DuelChoices { Seed = 13, Format = DuelFormat.PvE, SideSize = 1, EasyOpponent = true });
        var screen = Assert.IsType<DuelScreen>(router.Current);
        var wall = Stopwatch.StartNew();
        while (!(screen.InputShown && router.Session!.IsChoosing))
        {
            Assert.True(wall.Elapsed.TotalSeconds < 20, "it never became the person's turn");
            Frame(router);
            Thread.Sleep(1);
        }
        Assert.True(router.Session!.HoldPicks);                                      // the router asks for the hold as before (a duel with nobody else)...
        Assert.False(router.Session.CanTakeBack);                                    // ...and the lone wizard is not given one
        ClickButton(router, "Pass");
        Assert.False(screen.HeldPick);
        Assert.False(screen.ConfirmShown || screen.TakeBackShown);                   // no dead Confirm or Take back control
        Assert.False(router.Session.HasHeldPick);
    }

    [Fact]
    public void A_lone_wizards_pick_locks_on_the_click_with_no_Confirm_and_no_Take_back()
    {
        // P1 note 4. The CONTROL is the two-wizard test above (same screen, same flags, same click: held with Confirm and Take back).
        using var rig = new HeldRig(hold: true, sideSize: 1);
        Assert.True(rig.RunUntil(() => rig.MyTurn), "it never became the person's turn");
        rig.Click(rig.Screen.PassButton);                                           // a real click on Pass
        Assert.False(rig.Screen.HeldPick);
        Assert.False(rig.Screen.ConfirmShown || rig.Screen.TakeBackShown);
        Assert.False(rig.Session.HasHeldPick);
        Assert.True(rig.RunUntil(() => rig.OwnPassed), "the pass did not lock and resolve on the click");
    }

    [Fact]
    public void Without_the_hold_a_pick_commits_at_once_and_is_never_held()
    {
        // The control of the hold: the same click with HoldPicks off (as every duel but the single-player one) resolves on its own, nothing to confirm or take back.
        using var rig = new HeldRig(hold: false);
        Assert.True(rig.RunUntil(() => rig.MyTurn));
        rig.Click(rig.Screen.PassButton);
        Assert.False(rig.Screen.HeldPick);
        Assert.False(rig.Screen.ConfirmShown || rig.Screen.TakeBackShown);
        Assert.True(rig.RunUntil(() => rig.OwnPassed), "the pass did not resolve on its own");
    }

    [Fact]
    public void The_turn_clock_stands_still_while_a_pick_is_held_and_the_timeout_pass_is_confirmed()
    {
        // RUN control: in DuelScreen.TickClock drop `&& !_heldPick` from `running`: the held pick times out (re-passes and is confirmed), so the "still held" half fails.
        using (var rig = new HeldRig(hold: true))
        {
            Assert.True(rig.RunUntil(() => rig.MyTurn));
            Assert.True(rig.Session.TurnSeconds > 0);
            rig.Click(rig.Screen.PassButton);
            Assert.True(rig.Screen.HeldPick);
            for (int i = 0; i < 60; i++) { rig.Tick(1000); Thread.Sleep(1); }       // a minute of the clock, twice the time to choose
            Assert.True(rig.Screen.HeldPick, "the held pick timed out");
            Assert.True(rig.Session.IsChoosing);
            Assert.False(rig.OwnPassed);
        }

        // Not held and not chosen: the time runs out, the screen passes for the person and CONFIRMS it, never leaving it held.
        using var late = new HeldRig(hold: true);
        Assert.True(late.RunUntil(() => late.MyTurn));
        for (int i = 0; i < 40 && !late.OwnPassed; i++) { late.Tick(1000); Thread.Sleep(5); }
        Assert.True(late.RunUntil(() => late.OwnPassed, ms: 1000), "the timeout pass never resolved");
        Assert.False(late.Screen.HeldPick);
    }

    // ================================================================ item 12 (multiplayer) and 12a: a duel with other people

    [Fact]
    public async Task In_a_duel_with_others_a_held_pick_shows_Take_back_only_and_the_hosts_lock_clears_it()
    {
        // RUN control: in DuelScreen.RenderHeld pass `true` for confirmable (the single-player chrome): the Take-back-only half fails.
        var (router, _, guest, screen) = await StartWithOthers(pve: true, Path.Combine(folder, "mp"));
        var session = router.Session!;
        Assert.True(Pump(() => screen.InputShown && session.IsChoosing, 20, router, guest.Pump), "it never became the host's turn");
        Assert.False(session.CanTakeBack);                                          // other people here: the hold is the host-judge's, with nothing to confirm
        Assert.True(session.CanHoldPick);

        ClickElement(router, screen.PassButton);
        Assert.True(screen.HeldPick);
        Assert.True(screen.TakeBackShown);
        Assert.False(screen.ConfirmShown);                                          // the host judges the lock: no Confirm
        Assert.False(screen.CastShown || screen.CancelShown);
        Assert.Contains("Waiting for your team", screen.InfoText, StringComparison.Ordinal);

        // A take-back that lost the race to the lock was refused: the person is told their pick stands (the count is the host's word, raised by the session).
        typeof(DuelSession).GetMethod("NoteTakeBackRefused", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(session, null);
        Assert.True(Pump(() => screen.InfoText.StartsWith("Too late", StringComparison.Ordinal), 5, router, guest.Pump), "the person was not told");

        // Take back: choosing again.
        ClickElement(router, screen.TakeBackButton);
        Assert.False(screen.HeldPick);
        Assert.True(Pump(() => session.IsChoosing && !screen.TakeBackShown, 5, router, guest.Pump));

        // Pass again, and the guest passes too: the host locks the side and the screen lets go of the hold.
        ClickElement(router, screen.PassButton);
        Assert.True(screen.HeldPick);
        Assert.True(Pump(() => guest.Choosing, 15, router, guest.Pump), "the guest never got to choose");
        guest.Session!.Pass();
        Assert.True(Pump(() => !screen.HeldPick && !screen.TakeBackShown, 20, router, guest.Pump), "the lock did not clear the held pick");
        Assert.True(Pump(() => router.Session!.View.Round >= 1 && !session.IsChoosing, 20, router, guest.Pump));
    }

    [Fact]
    public async Task A_teammates_pick_shows_on_their_plate_while_the_person_here_is_still_choosing()
    {
        // RUN control: in DuelScreen.ShowRing pass null instead of the live previews (and in RefreshPreviews): the plate stays empty and the final assert fails.
        var (router, _, guest, screen) = await StartWithOthers(pve: true, Path.Combine(folder, "mp2"));
        var session = router.Session!;
        var mate = new Seat(0, 1);
        Assert.True(Pump(() => screen.InputShown && session.IsChoosing && guest.Choosing, 20, router, guest.Pump), "both did not get to choose");
        Assert.Null(screen.Circle.ChromeOf(mate)?.Chosen);                          // control: nothing picked, nothing on the plate

        var card = guest.Castable();
        Assert.NotNull(card);
        var options = Targeting.For(guest.Session!.View, card!);
        Assert.True(guest.Session.Cast(card!.Id, options.Choices[0]).Accepted);     // the guest picks: it travels to the host as a tentative

        Assert.True(Pump(() => screen.Circle.ChromeOf(mate)?.Chosen is not null, 10, router, guest.Pump), "the teammate's pick never showed on their plate");
        Assert.Equal(card.Spell.Id, screen.Circle.ChromeOf(mate)!.Chosen!.Spell.Id);
        Assert.True(session.IsChoosing);                                            // and the person here is still choosing
        Assert.Single(session.LivePreviews);
    }

    [Fact]
    public void A_live_preview_fills_a_plate_with_no_plan_and_a_planned_seat_keeps_its_own()
    {
        // RUN control: in CircleView.Show use `view.Plans` alone (drop the extraPlans overlay): the first assert fails.
        using var s = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, Seed = 5, EasyOpponent = true });
        var wall = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            if (s.TryTake() is { } step) { s.Finished(step); continue; }
            Assert.True(wall.Elapsed.TotalSeconds < 10, "never reached a prompt");
            Thread.Sleep(2);
        }
        var view = s.View;
        var free = view.Wizards.Select(w => w.Seat).First(seat => view.Plans.All(p => p.Seat != seat));
        var spell = Pack.Spells.First(sp => sp.GoesInDecks);
        var circle = new CircleView();
        Mount(circle);

        circle.Show(view, 2, Array.Empty<Seat>(), view.Player.Seat);
        Assert.Null(circle.ChromeOf(free)?.Chosen);                                 // control: no extra plans, no spell on that plate
        circle.Show(view, 2, Array.Empty<Seat>(), view.Player.Seat, null, new[] { new PlanView(free, spell, Array.Empty<Seat>()) });
        Assert.Equal(spell.Id, circle.ChromeOf(free)?.Chosen?.Spell.Id);

        Assert.NotEmpty(view.Plans);                                                // the computer ally has planned already: its plan wins over an overlay
        var planned = view.Plans[0];
        var other = Pack.Spells.First(sp => sp.GoesInDecks && sp.Id != planned.Spell.Id);
        circle.Show(view, 2, Array.Empty<Seat>(), view.Player.Seat, null, new[] { new PlanView(planned.Seat, other, Array.Empty<Seat>()) });
        Assert.Equal(planned.Spell.Id, circle.ChromeOf(planned.Seat)?.Chosen?.Spell.Id);
        s.Flee();
    }

    // ================================================================ item 9a: the speed vote

    [Fact]
    public void Alone_a_speed_board_changes_the_speed_at_once_and_never_proposes()
    {
        // The control of the vote: no other person here, so the old instant change.
        var router = Router(Path.Combine(folder, "solo"), "Morgana", PlaySpeed.Normal, title: false);
        router.StartDuel(new DuelChoices { Seed = 21, Format = DuelFormat.PvE, SideSize = 1 });
        for (int i = 0; i < 5; i++) Frame(router);
        var screen = Assert.IsType<DuelScreen>(router.Current);
        Assert.False(router.Session!.OthersHere);
        ClickButton(router, "Fast");
        Assert.Equal(PlaySpeed.Fast, router.Settings.Speed);
        Assert.False(screen.SpeedPromptShown);
    }

    [Fact]
    public async Task A_speed_board_in_a_duel_with_another_person_proposes_it_and_the_vote_decides()
    {
        // RUN control: in DuelScreen.PickSpeed make the `OthersHere` test false (always the instant change): the "not applied yet" asserts fail.
        var (router, _, guest, screen) = await StartWithOthers(pve: false, Path.Combine(folder, "vote"));
        Assert.True(router.Session!.OthersHere);
        Assert.Equal(PlaySpeed.Normal, router.Settings.Speed);

        // Yes: the host proposes Fast, the guest is asked and agrees, then it applies for the host (and was not applied before).
        ClickButton(router, "Fast");
        Assert.Equal(PlaySpeed.Normal, router.Settings.Speed);                      // a proposal, not a change
        Assert.True(screen.SpeedPromptShown);
        Assert.False(screen.SpeedYesShown);                                         // the proposer sees that it waits, no Yes / No
        Assert.Contains("Waiting for the others to agree to Fast speed", screen.SpeedPromptText, StringComparison.Ordinal);
        Assert.True(Pump(() => guest.Events.OfType<LobbyEvent.SpeedProposed>().Any(), 10, router, guest.Pump), "the guest was never asked");
        var asked = guest.Events.OfType<LobbyEvent.SpeedProposed>().First();
        Assert.Equal(("Merlin", PlaySpeed.Fast), (asked.From, asked.Speed));
        guest.Lobby.VoteSpeed(yes: true);
        Assert.True(Pump(() => router.Settings.Speed == PlaySpeed.Fast, 10, router, guest.Pump), "the agreed speed did not apply");
        Assert.False(screen.SpeedPromptShown);                                      // and the banner is gone
        Assert.True(Pump(() => guest.Events.OfType<LobbyEvent.SpeedSettled>().Any(), 10, router, guest.Pump), "the guest never heard the first outcome");   // the host applies before the guest has heard: wait, or that late news lands after the Clear below

        // No: the guest proposes Instant, the host's screen shows the Yes / No prompt, the host says No, the speed stays.
        guest.Events.Clear();
        guest.Lobby.ProposeSpeed(PlaySpeed.Instant);
        Assert.True(Pump(() => screen.SpeedPromptShown, 10, router, guest.Pump), "the host was never asked");
        Assert.True(screen.SpeedYesShown);
        Assert.Equal("Ben wants Instant speed. Agree?", screen.SpeedPromptText);

        // The prompt does not pause or cover the duel: it is a small banner, the Pass board under the mouse is still the one that is hit.
        Assert.False(screen.Paused);
        router.Host.Layout(W, H);
        var pass = HoverTip.OnScreen(screen.PassButton);
        var banner = HoverTip.OnScreen(screen.SpeedYesButton);
        Assert.False(banner.X < pass.Right && pass.X < banner.Right && banner.Y < pass.Bottom && pass.Y < banner.Bottom);
        var at = router.Host.HitAt(new ArcanaDuel.Gl2D.Ui.Point(pass.X + pass.Width / 2, pass.Y + pass.Height / 2));
        Assert.True(ReferenceEquals(at, screen.PassButton) || (at is not null && All(screen.PassButton).Contains(at)), "the prompt covers the duel");

        ClickElement(router, screen.SpeedNoButton);
        Assert.False(screen.SpeedPromptShown);
        Assert.True(Pump(() => guest.Events.OfType<LobbyEvent.SpeedSettled>().Any(), 10, router, guest.Pump), "the guest never heard the outcome");
        Assert.Null(guest.Events.OfType<LobbyEvent.SpeedSettled>().Last().Applied);  // one No keeps the old speed (the only outcome since the Clear)
        Pump(() => false, 0.3, router, guest.Pump);
        Assert.Equal(PlaySpeed.Fast, router.Settings.Speed);                        // still the speed the first vote gave
    }
}
