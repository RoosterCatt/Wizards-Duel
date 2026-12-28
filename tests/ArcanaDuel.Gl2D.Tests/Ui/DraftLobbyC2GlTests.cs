using System.Diagnostics;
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
/// Update 0.8.4.1, campaign C2 "draft and lobby", the Gl2D (Linux) side: the mouse wheel only scrolls (item 13), the host's scroll survives a lobby change (item 5), Back then
/// "Look at your packs and deck" keeps the packs and the deck (item 6), the draft-Ready step and the one start for all (item 7), the "Are you sure?" popup of Done (item 7a), the rules
/// locked once the draft is open (item 14) and the starting pip school of a deck (item 15). The twin of the App's draft tests, over the real Gl2D pages, the real
/// <see cref="AppRouter"/> and real lobbies on this computer. Each test says its control.
/// </summary>
[Collection("GlSounds")]
public sealed class DraftLobbyC2GlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wd-c2-" + Guid.NewGuid().ToString("N"));
    private readonly string guestFolder = Path.Combine(Path.GetTempPath(), "wd-c2-g-" + Guid.NewGuid().ToString("N"));
    private DateTime now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        Sketch.AnswerOption = null;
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

    /// <summary>The wheel turned over the middle of the element, as it is on the screen now (notches: - is down).</summary>
    private static void Wheel(UiHost host, Element e, int notches, int w = W, int h = H)
    {
        Frame(host, w, h);
        var r = HoverTip.OnScreen(e);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2)));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseWheel, (int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2), Wheel: notches));
        Frame(host, w, h);
    }

    private static bool InView(Element e) { var r = HoverTip.OnScreen(e); return r.Y >= 120 && r.Bottom <= H - 100; }
    private static bool InAbove(Element e) => HoverTip.OnScreen(e).Y < 120;

    private static string[] Words(Element root) => All(root).SelectMany(e => e switch
    {
        TextBlock t => new[] { t.Text },
        PaperView.Back paper => paper.Words.ToArray(),
        ActionButton b => new[] { b.Text },
        PickButton p => new[] { p.Text },
        _ => Array.Empty<string>(),
    }).ToArray();

    private HostLobby Alone(int size = 1, string name = "Hosty", int level = 20)
    {
        var lobby = HostLobby.Alone(Pack, name, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = size, Difficulty = Difficulty.Easy, Level = level }, out string? why);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private HostLobby OpenHost(int side = 2)
    {
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = side, Difficulty = Difficulty.Easy, PlayerSchool = "fire", Level = 20 }, out string? why, port: 0);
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

    private static readonly IReadOnlyList<string?> None = new string?[3];

    private static DraftRules Rules(int packs = 6, int minutes = 20, bool picks = false) =>
        new(packs, minutes, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion), new PackKind(PackTheme.School, "fire", 50) }, 7) { PlayersPick = picks };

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

    private static void Draw(AppRouter router) => Draw2DSurface.RenderRgba(W, H, c => { router.Host.Layout(W, H); router.Render(c); });

    private static void ClickElement(AppRouter router, Element e)
    {
        Draw(router);                                  // a page inside a scaled box is only placed once it has been drawn
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static void ClickButton(AppRouter router, string text)
    {
        Draw(router);
        var b = Find<ActionButton>(router.Root, x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}");
        ClickElement(router, b);
    }

    private static void WheelAt(AppRouter router, int x, int y, int notches)
    {
        Draw(router);
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseWheel, x, y, Wheel: notches));
        Draw(router);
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

    /// <summary>A board of the router's page that is there and can be used.</summary>
    private static bool Shows(AppRouter router, params string[] texts) => Find<ActionButton>(router.Root, b => b.IsEnabled && texts.Contains(b.Text)) is not null;

    /// <summary>From the tournament page of a draft: ready up when the page asks for it (0.8.4.1, item 7), wait for the packs to open, then open them.</summary>
    private void OpenPacks(AppRouter router, params AppRouter[] others)
    {
        var all = others.Prepend(router).Distinct().ToArray();
        if (Find<ActionButton>(router.Root, b => b.Text == "Ready to open the packs") is not null)
        {
            Assert.True(Pump(() => Shows(router, "Ready to open the packs"), 10, all), "the ready board never became usable");
            ClickButton(router, "Ready to open the packs");
        }
        Assert.True(Pump(() => Shows(router, "Open your packs", "Look at your packs and deck"), 10, all), $"the packs never opened: {string.Join(" | ", Words(router.Root))}");
        ClickButton(router, Find<ActionButton>(router.Root, b => b.Text == "Open your packs") is not null ? "Open your packs" : "Look at your packs and deck");
    }

    /// <summary>Picks every pack of a draft where each player picks, by clicking the kinds on offer.</summary>
    private void PickPacks(AppRouter router, TournamentScreen page, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Draw(router);
            var tile = page.Shown.OfType<TournamentScreen.PackTile>().Skip(page.DraftPicks.Count).First();
            ClickElement(router, tile);
            Frame(router);
            Draw(router);
        }
        Assert.Equal(count, page.DraftPicks.Count);
    }

    private static IEnumerable<(string, int)> Cards(Deck d) => d.Cards.Select(c => (c.SpellId, c.Copies));

    /// <summary>Clicks cards of the pool, one copy each, round after round, until what is in the deck can be played.</summary>
    private static void FillUntilPlayable(DeckEditor editor, DraftWork work, DuelFormat format, int level)
    {
        var spells = work.Pool.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(Pack.Spell).Where(s => s.GoesInDecks && DeckRules.IsAllowed(s, format, level)).ToArray();
        for (int round = 0; round < 3 && !DeckRules.CanBePlayed(Pack, editor.Deck, format, level); round++)
            foreach (var spell in spells)
            {
                if (DeckRules.CanBePlayed(Pack, editor.Deck, format, level)) break;
                if (DeckRules.Copies(editor.Deck, spell.Id, false) < work.Pool[spell.Id]) editor.Click(spell);
            }
        Assert.True(DeckRules.CanBePlayed(Pack, editor.Deck, format, level));
    }

    /// <summary>A router with a host alone in a tournament with this draft, on the tournament page.</summary>
    private (AppRouter Router, HostLobby Host, TournamentScreen Page) AloneInDraft(DraftRules draft)
    {
        var router = Router("Merlin", folder, title: false);
        ClickButton(router, "Back");                // 0.8.4.2: Tournament is on the modes page now
        ClickElement(router, Seen.Mode(router.Current, GameModes.Tournament));
        ClickButton(router, "Go");
        var page = Expect<TournamentScreen>(router, AppRouter.Route.Tournament);
        var host = (HostLobby)router.Lobby!;
        host.SetTournament(new TournamentRules(1) { Draft = draft });
        Assert.True(Pump(() => Find<ActionButton>(router.Root, b => b.Text is "Open your packs" or "Ready to open the packs") is not null, 10, router), "the pump never showed the draft");
        return (router, host, page);
    }

    // ================================================================ item 13: the wheel never changes a value

    [Fact]
    public void The_mouse_wheel_scrolls_the_tournament_page_but_never_changes_a_pack_count_or_a_level()
    {
        // User, 0.8.4.1, item 13. REPRODUCED on the baseline: a wheel turned over the pack counter or a level pick stepped its value (and ate the wheel, so the page did not scroll).
        // CONTROL: restore CountPick.OnMouseWheel / LevelPick.OnMouseWheel: the values change and this test fails. The + board still steps (the other half of the control).
        var alone = Alone(level: 20);
        alone.SetTournament(new TournamentRules(1) { Draft = Rules(6, 20) });
        var page = new TournamentScreen(alone, None, () => Array.Empty<LocalAddress>());
        var host = Mount(page);
        if (Seen.New)              // all rules lie on the page at once here: nothing scrolls, and the wheel over a number changes nothing
        {
            Seen.EverythingHasItsRoom(page, W, H, "a draft's rules");
            var said = new[] { "PacksNow", "LevelNow", "PackLevelNow" }.ToDictionary(id => id, id => Seen.Said(Seen.The(page, id)));
            Assert.Equal("6", said["PacksNow"]);
            Assert.Equal("20", said["LevelNow"]);
            var rules = alone.State.Tournament;
            foreach (string id in said.Keys.SelectMany(k => new[] { k, k.Replace("Now", "Lower"), k.Replace("Now", "Higher") }))
                foreach (int way in new[] { 1, -1 }) Wheel(host, Seen.The(page, id), way);
            page.Refresh(); Frame(host);
            Assert.All(said, was => Assert.Equal(was.Value, Seen.Said(Seen.The(page, was.Key))));
            Assert.Equal(rules, alone.State.Tournament);
            Assert.Equal(20, alone.State.Level);
            Click(host, Seen.The(page, "PacksHigher"));          // CONTROL: the board does
            Assert.Equal(7, alone.State.Tournament!.Draft!.Packs);
            return;
        }
        Assert.NotNull(page.PackCount);
        int packs = page.PackCount!.Value;
        var levels = page.Shown.OfType<LevelPick>().ToList();
        Assert.Equal(2, levels.Count);              // the level of the school packs, and the level of the duels
        var before = levels.Select(l => l.Level).ToList();

        Assert.Equal(0, page.ScrollOffset);
        Wheel(host, page.PackCount, -1);
        Assert.Equal(packs, page.PackCount.Value);
        Assert.Equal(packs, alone.State.Tournament!.Draft!.Packs);       // nothing was sent to the lobby either
        Assert.True(page.ScrollOffset > 0, "the wheel over the pack counter did not scroll the page");

        // Over each level pick the wheel scrolls the page up and down too (the page is a screen and a bit long: bring the pick into view first, by the wheel over the counter).
        foreach (var level in levels)
        {
            for (int i = 0; i < 40 && !InView(level); i++) Wheel(host, page.PackCount, InAbove(level) ? 1 : -1);
            Assert.True(InView(level), "the level pick can not be brought into view");
            double top = page.ScrollOffset;
            Wheel(host, level, 1);
            Assert.True(page.ScrollOffset < top, $"the wheel up over a level pick did not scroll up ({top} -> {page.ScrollOffset})");
            double up = page.ScrollOffset;
            Wheel(host, level, -1);
            Assert.True(page.ScrollOffset > up, $"the wheel down over a level pick did not scroll down ({up} -> {page.ScrollOffset})");
        }
        Assert.Equal(before, page.Shown.OfType<LevelPick>().Select(l => l.Level).ToList());

        // The control: the boards of the counter still step it.
        Click(host, page.PackCount.Higher);
        Assert.Equal(packs + 1, alone.State.Tournament.Draft!.Packs);
    }

    // ================================================================ item 5: the host's scroll survives a lobby change

    [Fact]
    public void The_hosts_scroll_position_in_the_tournament_page_survives_a_lobby_change()
    {
        // User, 0.8.4.1, item 5. REPRODUCED on the baseline: every lobby change refreshed the page into a fresh scroller, so the host had to scroll down again after
        // "each player chooses packs" (a change) or when the window lost focus (changes batched).
        // CONTROL: make Show build a new scroller again (PageParts.Scroll each time): the offset falls back to 0 and this test fails.
        var (router, host, page) = AloneInDraft(Rules(6, 20));
        if (Seen.New)              // only the list of the players scrolls here
        {
            host.SetTournamentSize(32);
            ScrollViewer? List() => Seen.Parts(page).OfType<ScrollViewer>().FirstOrDefault(s => s.Content!.DesiredSize.Height > s.RenderBounds.Height + 1);
            Assert.True(Pump(() => { Draw(router); return List() is not null; }, 10, router), "32 players do not scroll");
            var at = Seen.Middle(List()!);
            WheelAt(router, (int)at.X, (int)at.Y, -2);
            double down = List()!.VerticalOffset;
            Assert.True(down > 0, "the list did not scroll at all");
            host.SetTournament(new TournamentRules(1) { Draft = Rules(6, 30) });
            Assert.True(Pump(() => Seen.The(page, "Minutes30").On(), 10, router));
            Draw(router);
            Assert.Equal(down, List()!.VerticalOffset);
            return;
        }
        WheelAt(router, W / 2, H / 2, -4);
        double was = page.ScrollOffset;
        Assert.True(was > 0, "the page did not scroll at all");

        host.SetTournament(new TournamentRules(1) { Draft = Rules(6, 30) });               // a change of the lobby: the router takes it and refreshes the page
        Assert.True(Pump(() => page.PageWords.Contains("A draft: 6 packs, 30 minutes to build") || page.Shown.OfType<PickButton>().Any(p => p.Text == "30" && p.On), 10, router));
        Draw(router);
        Assert.Equal(was, page.ScrollOffset);
    }

    // ================================================================ item 6: Back then re-open keeps the packs and the deck

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_building_a_draft_deck_going_Back_and_reopening_keeps_the_same_packs_and_deck(bool eachPlayerPicks)
    {
        // User, 0.8.4.1, item 6: "Back" then "Look at your packs and deck" must show the same packs and the deck that was built, alone (and in a lobby: see the guest test).
        // CONTROL: make ShowDraft build a new DraftWork every time: the work, the deck and the tearing differ and this test fails.
        var (router, host, page) = AloneInDraft(Rules(3, 10, eachPlayerPicks));
        if (eachPlayerPicks) PickPacks(router, page, 3);
        OpenPacks(router);
        var draft = Expect<DraftPage>(router, AppRouter.Route.Draft);
        var picked = page.DraftPicks.ToList();
        Draw(router);
        Assert.True(Pump(() => draft.Rip is null, 20, router), "the packs were never torn open");
        ClickButton(router, "Create deck");
        var editor = Assert.IsType<DeckEditor>(draft.Editor);
        FillUntilPlayable(editor, draft.Work, host.State.Format, host.State.Level);
        ClickElement(router, editor.DoneButton);
        var built = draft.Work.Deck!;
        Assert.NotNull(built);
        string kinds = string.Join("|", draft.Work.Kinds.Select(k => k.Name));

        ClickButton(router, "Back");
        Assert.Same(page, Expect<TournamentScreen>(router, AppRouter.Route.Tournament));
        Assert.True(Pump(() => Shows(router, "Look at your packs and deck"), 10, router), string.Join(" | ", Words(router.Root)));
        ClickButton(router, "Look at your packs and deck");
        var again = Expect<DraftPage>(router, AppRouter.Route.Draft);
        Assert.Same(draft.Work, again.Work);                                  // the same draft, not a fresh one (a fresh one has no deck)
        Assert.Null(again.Rip);                                               // the packs are not torn open a second time
        Assert.Equal(Cards(built), Cards(again.Work.Deck!));
        Assert.Equal(kinds, string.Join("|", again.Work.Kinds.Select(k => k.Name)));
        if (eachPlayerPicks) Assert.Equal(picked, page.DraftPicks);           // the picks were kept too
    }

    // ================================================================ item 7: the draft-Ready step, one start for everybody

    [Fact]
    public async Task The_packs_open_for_everybody_at_once_when_the_last_player_is_ready_and_not_before()
    {
        // User, 0.8.4.1, item 7. The page of each player has a "Ready to open the packs" board (disabled with a reason until every pack is picked) and no way to open the packs; the
        // packs open only when EVERY player is draft-ready, and the host's one stamp (DraftStartUtc) is what shows the "Open your packs" board on both pages.
        // CONTROL: show the "Open your packs" board whatever DraftStartUtc says (TournamentScreen.Before): the first Null asserts fail.
        var host = OpenHost(2);
        var guest = await JoinAs(host, "Ben", "storm");
        host.SetRules(DuelFormat.PvPAlternating, 1, Difficulty.Easy);
        var rules = new TournamentRules(1) { Draft = Rules(3, 10, picks: true) };
        host.SetTournament(rules);
        await Until(() => guest.State.Tournament?.Draft is not null, "the guest sees the draft");
        var hostPage = new TournamentScreen(host, None, () => Array.Empty<LocalAddress>());
        var guestPage = new TournamentScreen(guest, None, () => Array.Empty<LocalAddress>());
        var hostUi = Mount(hostPage);
        var guestUi = Mount(guestPage);

        // Nothing is picked: the ready board is there but disabled, with the reason as its tip; no way to open the packs.
        Assert.False(hostPage.DraftReadyBoard!.IsEnabled);
        Assert.Contains("more pack", hostPage.DraftReadyBoard.ToolTip!.ToString());
        Assert.Null(hostPage.OpenPacks);
        Assert.Null(guestPage.OpenPacks);
        Assert.Contains("When everybody is ready, all your packs open at once and the timer starts.", hostPage.PageWords);

        // The guest picks all three packs and readies up: one of two is ready, so nothing opens.
        for (int i = 0; i < 3; i++)
        {
            Click(guestUi, guestPage.Shown.OfType<TournamentScreen.PackTile>().Skip(guestPage.DraftPicks.Count).First());
            Frame(guestUi);
        }
        Assert.True(guestPage.DraftReadyBoard!.IsEnabled);
        Click(guestUi, guestPage.DraftReadyBoard);
        await Until(() => host.State.People.Any(p => p.Name == "Ben" && p.DraftReady), "the host sees the guest ready");
        hostPage.Refresh(); guestPage.Refresh(); Frame(hostUi); Frame(guestUi);
        Assert.Null(host.State.DraftStartUtc);
        Assert.Null(hostPage.OpenPacks);
        Assert.Null(guestPage.OpenPacks);
        Assert.Equal("I am not ready", guestPage.DraftReadyBoard!.Text);                    // it toggles
        Assert.Contains("Waiting for everybody: 1 of 2 ready. The packs open for all of you together.", guestPage.PageWords);
        Assert.False(hostPage.DraftReadyBoard!.IsEnabled);                                    // the host still has packs to pick

        // The host picks and readies: now everybody is ready and the packs open, for both, by the host's one stamp.
        for (int i = 0; i < 3; i++)
        {
            Click(hostUi, hostPage.Shown.OfType<TournamentScreen.PackTile>().Skip(hostPage.DraftPicks.Count).First());
            Frame(hostUi);
        }
        Assert.True(hostPage.DraftReadyBoard!.IsEnabled);
        Click(hostUi, hostPage.DraftReadyBoard);
        await Until(() => guest.State.DraftStartUtc is not null, "the guest sees the packs open");
        Assert.Equal(host.State.DraftStartUtc, guest.State.DraftStartUtc);
        hostPage.Refresh(); guestPage.Refresh(); Frame(hostUi); Frame(guestUi);
        Assert.Null(hostPage.DraftReadyBoard);
        Assert.Equal("Open your packs", hostPage.OpenPacks!.Text);
        Assert.Equal("Open your packs", guestPage.OpenPacks!.Text);
        Assert.True(hostPage.OpenPacks.IsEnabled);
    }

    [Fact]
    public async Task Taking_a_ready_back_or_changing_the_packs_keeps_the_packs_shut()
    {
        // User, 0.8.4.1, item 7. "I am not ready" takes the ready back; picking another pack also clears it (the packs changed), so the host can not open them under somebody.
        // CONTROL: make the board always say SetDraftReady(true): the first Assert on Me.DraftReady false fails.
        var host = OpenHost(2);
        var guest = await JoinAs(host, "Ben", "storm");
        host.SetTournament(new TournamentRules(1) { Draft = Rules(3, 10, picks: false) });
        await Until(() => guest.State.Tournament?.Draft is not null, "the guest sees the draft");
        var page = new TournamentScreen(guest, None, () => Array.Empty<LocalAddress>());
        var ui = Mount(page);
        Assert.True(page.DraftReadyBoard!.IsEnabled);                                         // packs are given in turn: nothing to pick
        Click(ui, page.DraftReadyBoard);
        await Until(() => guest.Me.DraftReady, "ready");
        page.Refresh(); Frame(ui);
        Click(ui, page.DraftReadyBoard!);                                                     // "I am not ready"
        await Until(() => !guest.Me.DraftReady, "ready taken back");
        await Until(() => host.State.People.All(p => !p.DraftReady), "the host sees it");
        Assert.Null(host.State.DraftStartUtc);

        // Both ready, but the host is not: the packs stay shut (the last one in opens them).
        guest.SetDraftReady(true);
        await Until(() => host.State.People.Any(p => p.DraftReady), "the guest's ready arrived");
        Assert.Null(host.State.DraftStartUtc);
        host.SetDraftReady(true);
        await Until(() => host.State.DraftStartUtc is not null, "the host's ready opens the packs");
    }

    [Fact]
    public void The_countdown_starts_when_this_computer_first_saw_the_open_signal_not_at_the_hosts_own_time()
    {
        // User, 0.8.4.1, item 7 (BI): the host stamps one start into the shared state as the SIGNAL; every computer counts from the moment it first saw it (no clock sync, nothing
        // that decides a duel). Here the signal comes at t0 and this computer sees it 1.5 s later: its draft ends at (that moment + the minutes), not at (t0 + the minutes).
        // CONTROL: pass of.State.DraftStartUtc to the DraftWork instead of draftStartLocal (AppRouter.ShowDraft): the difference is exactly the minutes and this test fails.
        var (router, host, page) = AloneInDraft(Rules(3, 10));
        Assert.Null(host.State.DraftStartUtc);
        // Stop ticking: the lobby has the stamp, this computer has not looked yet.
        host.SetDraftReady(true);
        Assert.NotNull(host.State.DraftStartUtc);
        var stamped = host.State.DraftStartUtc!.Value;
        Thread.Sleep(1500);
        Assert.True(Pump(() => Shows(router, "Open your packs"), 10, router));
        ClickButton(router, "Open your packs");
        var draft = Expect<DraftPage>(router, AppRouter.Route.Draft);
        var minutes = TimeSpan.FromMinutes(10);
        Assert.True(draft.Work.EndsUtc - stamped >= minutes + TimeSpan.FromSeconds(1.4), $"it ends {draft.Work.EndsUtc - stamped} after the host's stamp: the host's raw clock was used");
        Assert.True(draft.Work.EndsUtc - DateTime.UtcNow <= minutes && draft.Work.EndsUtc - DateTime.UtcNow > minutes - TimeSpan.FromSeconds(30), "it ends the minutes from now");
    }

    // ================================================================ item 7a: "Are you sure?" on Done

    [Fact]
    public void Done_in_a_draft_asks_are_you_sure_with_the_box_in_the_same_popup_and_locks_the_deck_only_after_yes()
    {
        // User, 0.8.4.1, item 7a. The REAL popup (no Sketch.Answer): "Are you sure?" with a "Do not show this again" box in the SAME scroll and two boards. "Keep building" leaves the draft
        // open (and a ticked box still turns the warning off); "Yes, I am done" finishes and locks the deck.
        // CONTROL: make OnDone call Finish at once: no popup is found and the first assert fails.
        var start = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var work = new DraftWork(Pack, Rules(3, 10), "Merlin", 50, start) { Ripped = true };
        work.Deck = Draft.Build(Pack, work.Pool, Draft.BestSchool(Pack, work.Pool), DuelFormat.PvPAlternating, 50, "My draft");
        bool turnedOff = false;
        Deck? finished = null;
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating, warnOnDone: true, dontWarnAgain: () => turnedOff = true) { Now = () => start.AddMinutes(1) };
        page.Finished += d => finished = d;
        var ui = Mount(page);
        var before = Words(page);
        Assert.DoesNotContain("Are you sure?", before);

        Click(ui, page.DoneButton);
        Assert.Contains("Are you sure?", Words(page));
        Assert.Contains("You won't be able to edit your deck again in this draft.", Words(page));
        var option = Find<Sketch.OptionBox>(page)!;
        Assert.NotNull(option);                                                                // the box is IN the popup: it is a part of the page now, with the boards
        Assert.Contains("Do not show this again", Words(option));
        Assert.False(option.IsOn);
        Assert.False(work.Done);
        Assert.Null(finished);

        // Tick the box, then Keep building: the deck is not locked, the popup is gone, the warning is off for next time.
        Click(ui, option);
        Assert.True(option.IsOn);
        Click(ui, Find<ActionButton>(page, b => b.Text == "Keep building")!);
        Assert.False(work.Done);
        Assert.Null(finished);
        Assert.True(turnedOff);
        Assert.Null(Find<Sketch.OptionBox>(page));
        Assert.DoesNotContain("Are you sure?", Words(page));

        // Done again: the popup comes again (this page was built to warn), and Yes finishes: the deck is locked.
        Click(ui, page.DoneButton);
        Assert.NotNull(Find<Sketch.OptionBox>(page));
        Assert.False(Find<Sketch.OptionBox>(page)!.IsOn);                                    // a new popup, a new box
        Click(ui, Find<ActionButton>(page, b => b.Text == "Yes, I am done")!);
        Assert.True(work.Done);
        Assert.NotNull(finished);
        Assert.Null(Find<Sketch.OptionBox>(page));
    }

    [Fact]
    public void A_deck_of_a_draft_that_is_done_is_locked_when_the_page_is_opened_again()
    {
        // User, 0.8.4.1, item 7a. After Yes the deck can not be changed in this draft: the packs page shows the lock and no Done / Change boards, and Build does nothing.
        // CONTROL: drop the `_work.Done` branch of Packs(): the boards are back and this test fails.
        var start = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var work = new DraftWork(Pack, Rules(3, 10), "Merlin", 50, start) { Ripped = true, Done = true };
        work.Deck = Draft.Build(Pack, work.Pool, Draft.BestSchool(Pack, work.Pool), DuelFormat.PvPAlternating, 50, "My draft");
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating, warnOnDone: true) { Now = () => start.AddMinutes(1) };
        Mount(page);
        Assert.Null(page.EditButton);
        Assert.Null(page.DoneButton);
        Assert.Contains(Words(page), w => w.StartsWith("Your deck is locked:", StringComparison.Ordinal));
        var was = work.Deck;
        page.SchoolPicks.First(p => p.School != work.Deck.School).Pick.Tap();       // a school board does not rebuild the deck or open the editor either
        Assert.Null(page.Editor);
        Assert.Same(was, work.Deck);
    }

    [Fact]
    public void The_router_saves_that_the_warning_is_off_and_the_next_draft_page_skips_the_popup()
    {
        // User, 0.8.4.1, item 7a: the box is saved in the player's settings (WarnOnDraftDone) and the next Done goes straight through. Settings are written under a temp folder.
        // CONTROL: drop `() => Remember(settings with { WarnOnDraftDone = false })` in AppRouter.ShowDraft: the saved file still says true and this test fails.
        var (router, host, tournament) = AloneInDraft(Rules(3, 10));
        Assert.True(Settings.Load(folder).WarnOnDraftDone);                                    // the default: warn
        OpenPacks(router);
        var draft = Expect<DraftPage>(router, AppRouter.Route.Draft);
        Draw(router);
        Assert.True(Pump(() => draft.Rip is null, 20, router));
        ClickButton(router, "Create deck");
        FillUntilPlayable(Assert.IsType<DeckEditor>(draft.Editor), draft.Work, host.State.Format, host.State.Level);
        ClickElement(router, draft.Editor!.DoneButton);
        ClickButton(router, "Done, enter with this deck");
        var option = Find<Sketch.OptionBox>(router.Root);
        Assert.NotNull(option);                                                                // the real popup is up in the router's page
        ClickElement(router, option!);
        ClickButton(router, "Yes, I am done");
        Assert.True(draft.Work.Done);
        Expect<TournamentScreen>(router, AppRouter.Route.Tournament);
        Assert.False(Settings.Load(folder).WarnOnDraftDone);                                   // saved at once

        // A page built next time does not warn: its Done finishes at once.
        var again = new DraftPage(Pack, new DraftWork(Pack, Rules(3, 10), "Merlin", 50, now) { Ripped = true, Deck = draft.Work.Deck }, 50, DuelFormat.PvPAlternating, Settings.Load(folder).WarnOnDraftDone);
        Deck? finished = null;
        again.Finished += d => finished = d;
        var ui = Mount(again);
        Click(ui, again.DoneButton);
        Assert.NotNull(finished);
        Assert.Null(Find<Sketch.OptionBox>(again));
    }

    // ================================================================ item 14: the rules are locked once the draft is open

    [Fact]
    public void Once_the_draft_is_open_the_host_sees_the_rules_as_a_read_only_list_and_the_lobby_ignores_a_change()
    {
        // User, 0.8.4.1, item 14. Before: the host edits the rules (boards). When the packs open the page shows the read-only list with "locked until the tournament is over", and the
        // real guard in the host lobby (shared code) ignores SetTournament / SetRules. CONTROL: take `&& !state.RulesLocked` out of TournamentScreen.Before: the boards stay and this test fails.
        var alone = Alone(1);
        var rules = new TournamentRules(1) { Draft = Rules(3, 10) };
        alone.SetTournament(rules);
        var page = new TournamentScreen(alone, None, () => Array.Empty<LocalAddress>());
        var ui = Mount(page);
        Assert.Contains("Lives", page.PageWords);                                            // the group captions of the editable list
        Assert.Contains(page.Shown, e => e is PickButton { Text: "Draft" } || Seen.New && ReferenceEquals(e, Seen.The(page, "WizardsDraft")));
        if (Seen.New) Assert.NotNull(Seen.Part(page, "LevelNow"));
        Assert.DoesNotContain("The rules are locked until the tournament is over.", page.PageWords);

        alone.SetDraftReady(true);                                                            // alone: everybody ready, the packs open
        Assert.NotNull(alone.State.DraftStartUtc);
        page.Refresh(); Frame(ui);
        Assert.Contains("The rules are locked until the tournament is over.", page.PageWords);
        Assert.Contains("A draft: 3 packs, 10 minutes to build", page.PageWords);             // the read-only list says what they are
        Assert.DoesNotContain("Lives", page.PageWords);
        Assert.DoesNotContain(page.Shown, e => e is PickButton { Text: "Draft" } or LevelPick);
        foreach (string id in new[] { "WizardsDraft", "LevelNow", "LevelHigher", "PacksHigher", "Lives3" }) Assert.Null(Seen.Part(page, id));
        alone.SetTournament(new TournamentRules(3));                                           // the guard is in the host, not in the greying
        Assert.Equal(1, alone.State.Tournament!.Lives);
        Assert.Equal(rules.Draft, alone.State.Tournament.Draft);
    }

    // ================================================================ item 15: the starting pip school of a deck

    [Fact]
    public void The_own_deck_editor_picks_the_starting_pip_school_keeps_it_on_the_deck_and_the_school_row_still_works()
    {
        // User, 0.8.4.1, item 15: "Starting pip school" and the seven school boards, in the player's own deck editor; the choice is saved with the deck (read again from the file),
        // the chosen one clicked again clears it, and the C1 "Your wizard" school row (SchoolsChangeable) keeps working beside it.
        // CONTROL: stop PickPipSchool toggling (always set): the "clicked again clears it" asserts fail; remove the Take(): the deck on file keeps no school and the reload assert fails.
        var book = new DeckBook(Pack, folder, "RoosterCat");
        var deck = book.Create("fire", "Pips");
        book.Update(deck);
        var editor = new DeckEditor(book, Pack, deck, 50);
        var ui = Mount(editor);
        Assert.True(editor.GrantsSchoolPips);
        Assert.Equal(Palette.SchoolOrder, editor.PipSchoolBoards.Select(b => b.School).ToArray());
        Assert.Equal(7, editor.PipSchoolBoards.Count);
        Assert.Contains("Starting pip school: picked for you from your cards. Click one to choose it yourself.", editor.PipSchoolWords);
        Assert.Null(editor.Deck.FirstPipSchool);

        Click(ui, editor.PipSchoolBoards.First(b => b.School == "storm").Pick);
        Assert.Equal("storm", editor.Deck.FirstPipSchool);
        Assert.Equal("You start collecting Storm pips. The pip button in the duel still changes it.", editor.PipSchoolWords);
        Assert.Equal(new[] { "storm" }, editor.PipSchoolBoards.Where(b => b.Pick.On()).Select(b => b.School).ToArray());
        Assert.Equal("storm", new DeckBook(Pack, folder, "RoosterCat").Own("fire").Single(d => d.Id == deck.Id).FirstPipSchool);      // on file, not only in the editor

        Click(ui, editor.PipSchoolBoards.First(b => b.School == "ice").Pick);               // another one replaces it
        Assert.Equal("ice", editor.Deck.FirstPipSchool);
        Click(ui, editor.PipSchoolBoards.First(b => b.School == "ice").Pick);               // the chosen one again clears it
        Assert.Null(editor.Deck.FirstPipSchool);
        Assert.DoesNotContain(editor.PipSchoolBoards, b => b.Pick.On());
        Assert.Null(new DeckBook(Pack, folder, "RoosterCat").Own("fire").Single(d => d.Id == deck.Id).FirstPipSchool);

        // The school of the wizard (a different thing) is still changed by its own row, and it keeps the pip school.
        Click(ui, editor.PipSchoolBoards.First(b => b.School == "death").Pick);
        Assert.True(editor.SchoolsChangeable);
        editor.ChangeSchool("storm");
        Assert.Equal("storm", editor.Deck.School);
        Assert.Equal("death", editor.Deck.FirstPipSchool);
    }

    [Fact]
    public void The_draft_deck_editor_picks_the_starting_pip_school_and_hands_it_on_with_the_deck()
    {
        // User, 0.8.4.1, item 15, in a draft: the editor over the player's packs has the same picker and every change goes to the draft's save callback, so the deck the player
        // enters with carries it. CONTROL: make DraftPage's save lose it (copy the cards only): the saved deck has no pip school and this test fails.
        var saved = new List<Deck>();
        var pool = new Dictionary<string, int> { ["fire.spark"] = 3 };
        var editor = new DeckEditor(Pack, DeckRules.New("draft.fire", "Draft", "fire"), 50, pool, saved.Add);
        var ui = Mount(editor);
        Assert.Equal(7, editor.PipSchoolBoards.Count);
        Click(ui, editor.PipSchoolBoards.First(b => b.School == "balance").Pick);
        Assert.Equal("balance", editor.Deck.FirstPipSchool);
        Assert.Equal("balance", saved.Last().FirstPipSchool);
        Assert.True(editor.SchoolsChangeable);                                                // the school row is there too
        editor.Click(Pack.Spell("fire.spark"));                                               // a card added later keeps it
        Assert.Equal("balance", saved.Last().FirstPipSchool);
        Assert.Equal(1, DeckRules.Copies(saved.Last(), "fire.spark", false));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(50)]
    [InlineData(100)]
    public void The_pip_school_picker_is_there_at_every_level_as_in_the_other_game(int level)
    {
        // Banked as BJ: archmastery is never 0, so the picker is shown at every level, as in the WPF editor. CONTROL: `GrantsSchoolPips => false` and every row of this test fails.
        var pool = new Dictionary<string, int> { ["fire.spark"] = 3 };
        var editor = new DeckEditor(Pack, DeckRules.New("draft.fire", "Draft", "fire"), level, pool, _ => { });
        Mount(editor);
        Assert.True(editor.GrantsSchoolPips);
        Assert.Equal(7, editor.PipSchoolBoards.Count);
    }

    [Fact]
    public void The_pip_school_chosen_in_the_drafts_editor_is_on_the_deck_the_player_enters_with()
    {
        // User, 0.8.4.1, item 15, through the real draft page: "Create deck", pick the pip school in the editor, Done, and the deck the page hands on (what the player fights with) has it.
        // CONTROL: in DeckEditor.Take, drop `_save?.Invoke(deck)`: the work's deck never gets the school and this test fails.
        var start = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var work = new DraftWork(Pack, Rules(3, 10), "Merlin", 50, start) { Ripped = true };
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating) { Now = () => start.AddMinutes(1) };
        Deck? entered = null;
        page.Finished += d => entered = d;
        var ui = Mount(page);
        Click(ui, page.DoneButton);                                                           // "Create deck": the editor over their packs
        var editor = Assert.IsType<DeckEditor>(page.Editor);
        FillUntilPlayable(editor, work, DuelFormat.PvPAlternating, 50);
        Click(ui, editor.PipSchoolBoards.First(b => b.School == "myth").Pick);
        Click(ui, editor.DoneButton);
        Assert.Equal("myth", work.Deck!.FirstPipSchool);
        Click(ui, page.DoneButton);                                                           // "Done, enter with this deck" (no popup: this page was built not to warn)
        Assert.Equal("myth", entered!.FirstPipSchool);
    }
}
