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
/// FIX 1, "Create deck" of the draft page, for a GUEST: two routers (a host and a guest, joined over a real localhost lobby) play a draft tournament. The guest clicks "Create deck", the
/// editor opens over the GUEST'S OWN packs (not the host's), the guest puts in a deck of their own, and that deck, as built, is the one the guest fights the duel with. The host, who never
/// builds one, still gets the deck that is built out of their packs (the fallback). Controls: the deck the guest built differs from the one built for a player with no deck, and the
/// editor refuses a card that only the host has, so a guest's deck coming from the host's pool or from the auto-build would fail the asserts.
/// </summary>
[Collection("GlSounds")]
public class DraftCreateDeckGuestTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _host = Path.Combine(Path.GetTempPath(), "wd-draft-h-" + Guid.NewGuid().ToString("N"));
    private readonly string _guest = Path.Combine(Path.GetTempPath(), "wd-draft-g-" + Guid.NewGuid().ToString("N"));
    private DateTime _now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (string f in new[] { _host, _guest })
            try { if (Directory.Exists(f)) Directory.Delete(f, true); } catch (IOException) { }
    }

    private AppRouter Router(string who, string at)
    {
        var settings = new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn(who, out _)!.Name };
        settings.Save(at);
        var router = new AppRouter(at, true) { DuelClock = () => _now, HostPort = 0 };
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

    /// <summary>One frame drawn: a board takes the mouse only once it has been drawn.</summary>
    private static void Draw(AppRouter router)
    {
        router.Host.Layout(W, H);
        Draw2DSurface.RenderRgba(W, H, c => router.Render(c));
    }

    private static void ClickElement(AppRouter router, Element e)
    {
        Draw(router);
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static void ClickButton(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        ClickElement(router, Find<ActionButton>(router.Root, x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}"));
    }

    private void Frame(AppRouter router, double seconds)
    {
        _now = _now.AddMilliseconds(seconds * 1000);
        router.Tick(seconds);
        router.Host.Layout(W, H);
    }

    private bool Pump(Func<bool> until, double wallSeconds, params AppRouter[] routers)
    {
        var wall = Stopwatch.StartNew();
        while (!until())
        {
            if (wall.Elapsed.TotalSeconds > wallSeconds) return false;
            foreach (var r in routers) Frame(r, 0.05);
            Thread.Sleep(5);
        }
        return true;
    }

    private static IEnumerable<string> Words(Element root)
    {
        if (root is TextBlock t) yield return t.Text;
        foreach (var c in root.VisualChildren)
            foreach (var w in Words(c)) yield return w;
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

    /// <summary>Cards of the pool that still have a copy left that the deck may take.</summary>
    private static IEnumerable<Spell> SpellsLeft(DraftWork work, Deck deck, DuelFormat format, int level) =>
        work.Pool.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(Pack.Spell)
            .Where(s => s.GoesInDecks && DeckRules.IsAllowed(s, format, level) && DeckRules.Copies(deck, s.Id, false) < work.Pool[s.Id]
                && DeckRules.WhyNotAdd(deck, s, false) is null);

    [Fact]
    public void A_guest_clicks_Create_deck_builds_their_own_deck_from_their_own_packs_and_fights_the_duel_with_it()
    {
        var host = Router("Merlin", _host);
        var guest = Router("Ben", _guest);
        try
        {
            // The lobby: Merlin hosts, Ben joins, then the host plays a two-player draft tournament.
            ClickButton(host, "Play with others");
            ClickButton(host, "Open a lobby");
            ClickButton(host, "Go");              // 0.8.4.2: a lobby opens on the modes page; Go on the Duel takes everybody to the duel page
            Assert.IsType<LobbyScreen>(host.Current);
            var hostLobby = (HostLobby)host.Lobby!;
            ClickButton(guest, "Play with others");
            var others = Assert.IsType<OthersPage>(guest.Current);
            others.Address = $"127.0.0.1:{hostLobby.Port}";
            ClickButton(guest, "Join");
            Assert.True(Pump(() => guest.CurrentRoute == AppRouter.Route.Lobby, 15, host, guest), $"the guest did not join: {guest.CurrentRoute} {others.Problem}");

            hostLobby.SetRules(DuelFormat.PvPAlternating, 1, difficulty: Difficulty.Easy);
            var rules = new TournamentRules { Draft = new DraftRules(3, 10, new[] { new PackKind(PackTheme.School, "fire") }, 7) };
            hostLobby.GoTo(LobbyStep.Tournament);
            hostLobby.SetTournament(rules);
            Assert.True(Pump(() => Find<ActionButton>(guest.Root, b => b.Text == "Ready to open the packs") is not null && guest.Lobby!.State.SideSize == 1
                && Find<ActionButton>(host.Root, b => b.Text == "Ready to open the packs") is not null, 10, host, guest), $"the guest never saw the draft: {guest.CurrentRoute}");
            var state = guest.Lobby!.State;

            // Item 7 (0.8.4.1): the packs open for everybody at once, once everybody is ready. The guest readies up: nothing opens, there is no board to open the packs yet.
            ClickButton(guest, "Ready to open the packs");
            Assert.True(Pump(() => guest.Lobby!.Me.DraftReady && host.Lobby!.State.People.Any(p => p.DraftReady), 10, host, guest), "the guest's ready never reached the host");
            Assert.Null(host.Lobby!.State.DraftStartUtc);
            Assert.Null(Find<ActionButton>(guest.Root, b => b.Text == "Open your packs"));
            ClickButton(host, "Ready to open the packs");                       // the last one ready: the host stamps ONE start for everybody
            Assert.True(Pump(() => Find<ActionButton>(guest.Root, b => b.Text == "Open your packs") is not null && Find<ActionButton>(host.Root, b => b.Text == "Open your packs") is not null, 10, host, guest),
                "the packs never opened for both");
            Assert.NotNull(host.Lobby.State.DraftStartUtc);
            Assert.Equal(host.Lobby.State.DraftStartUtc, guest.Lobby!.State.DraftStartUtc);      // the same signal on both computers
            Sketch.Answer = _ => true;                                           // the "Are you sure?" of Done (item 7a) is answered yes

            // The guest opens THEIR packs: the cards are the ones the draft gives the name Ben, and they are not the host's.
            ClickButton(guest, "Open your packs");
            var page = Assert.IsType<DraftPage>(guest.Current);
            var benPool = Draft.Pool(Draft.Open(Pack, rules.Draft!, "Ben", state.Level));
            var merlinPool = Draft.Pool(Draft.Open(Pack, rules.Draft!, "Merlin", state.Level));
            Assert.Equal(benPool.OrderBy(p => p.Key, StringComparer.Ordinal), page.Work.Pool.OrderBy(p => p.Key, StringComparer.Ordinal));
            string onlyHosts = merlinPool.Keys.OrderBy(k => k, StringComparer.Ordinal).First(id => !benPool.ContainsKey(id));      // the control: a card the host has and the guest has not
            Draw(guest);
            Assert.True(Pump(() => page.Rip is null, 20, guest), "the packs were never torn open");

            // "Create deck" opens the editor (it does not build a deck and leave) for the guest, with nothing in it.
            Assert.Equal("Create deck", page.DoneButton.Text);
            ClickButton(guest, "Create deck");
            var editor = Assert.IsType<DeckEditor>(page.Editor);
            Assert.Same(page, guest.Current);                                          // still on the draft page: nothing finished
            Assert.False(page.Work.Done);
            Assert.Empty(editor.Deck.Cards);

            // The editor holds the guest's pool: a card that only the host got is refused ("only 0 of this card").
            editor.Click(Pack.Spell(onlyHosts));
            Assert.Empty(editor.Deck.Cards);
            Assert.Contains("only 0", editor.Hint);

            FillUntilPlayable(editor, page.Work, state.Format, state.Level);
            var built = editor.Deck;
            Assert.True(Draft.Fits(built, benPool));
            var autoBuilt = Draft.Build(Pack, benPool, built.School, state.Format, state.Level, "Ben's draft");
            Assert.NotEqual(Cards(autoBuilt), Cards(built));                            // the control: the deck built for a player with none is another deck
            ClickElement(guest, editor.DoneButton);
            Assert.Null(page.Editor);
            Assert.Equal("Done, enter with this deck", page.DoneButton.Text);
            Assert.False(page.Work.Done);
            ClickButton(guest, "Done, enter with this deck");
            Assert.True(page.Work.Done);                                         // item 7a: the deck is locked once they are done
            var tournament = Assert.IsType<TournamentScreen>(guest.Current);
            Assert.Equal(Cards(built), Cards(tournament.DraftDeck!));

            // The host says something (the guest says they are ready): the guest gets a NEW lobby state, with a new list of kinds in the draft rules.
            ClickButton(guest, "I am ready");
            var hostPage = Assert.IsType<TournamentScreen>(host.Current);
            Assert.True(Pump(() => hostPage.HintText == "Everybody is ready.", 10, host, guest), hostPage.HintText);
            Assert.NotSame(state.Tournament!.Draft!.Kinds, guest.Lobby!.State.Tournament!.Draft!.Kinds);    // the premise, measured: it is another list
            Assert.Equal(state.Tournament.Draft, guest.Lobby.State.Tournament.Draft);                         // with the same rules in it

            // The guest looks at their packs and deck again: it is the SAME draft, the deck they built is still there, and it is locked (item 7a: no edit after Done).
            ClickButton(guest, "Look at your packs and deck");
            var again = Assert.IsType<DraftPage>(guest.Current);
            Assert.True(Pump(() => hostPage.HintText != "Everybody is ready.", 10, host, guest), "opening the draft makes the guest not ready");
            Assert.Same(page.Work, again.Work);                                         // not a new draft (a new one has no deck and starts its clock again)
            Assert.Null(again.Rip);                                                     // the packs are not torn open a second time
            Assert.Equal(Cards(built), Cards(again.Work.Deck!));
            Assert.Null(again.DoneButton);                                              // locked: no Done and no "Change your deck" boards
            Assert.Null(again.EditButton);
            Assert.Contains(Words(again), w => w.StartsWith("Your deck is locked", StringComparison.Ordinal));
            Assert.NotEmpty(SpellsLeft(page.Work, built, state.Format, state.Level));   // the control: there WAS something left to change, it is the lock that stops it
            ClickButton(guest, "Back");
            tournament = Assert.IsType<TournamentScreen>(guest.Current);
            Assert.Equal(Cards(built), Cards(tournament.DraftDeck!));

            // Ready, the host starts the tournament and the round; the host built nothing.
            ClickButton(guest, "I am ready");
            Assert.True(Pump(() => hostPage.HintText == "Everybody is ready.", 10, host, guest), hostPage.HintText);
            ClickButton(host, "Start the tournament");
            Assert.True(Pump(() => host.Lobby!.State.Standing is not null && guest.Lobby!.State.Standing is not null, 10, host, guest));
            Assert.True(Pump(() => host.Lobby!.State.WhyNotNextRound() is null, 10, host, guest), host.Lobby!.State.WhyNotNextRound());
            ClickButton(host, "Start round 1");
            Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.Duel && guest.CurrentRoute == AppRouter.Route.Duel, 20, host, guest),
                $"host {host.CurrentRoute}, guest {guest.CurrentRoute}");

            // The deck the guest fights with, on the guest's own computer and on the host's, is the deck the guest built, as built.
            foreach (var plan in new[] { guest.Session!.Plan, host.Session!.Plan })
            {
                var ben = plan.SideA.Concat(plan.SideB).Single(s => s.Person == "Ben").Deck!;
                Assert.Equal(built.School, ben.School);
                Assert.Equal(Cards(built), Cards(ben));
                Assert.NotEqual(Cards(autoBuilt), Cards(ben));
                Assert.True(DeckRules.CanBePlayed(Pack, ben, state.Format, state.Level));
                Assert.True(Draft.Fits(ben, benPool));
                // The host never built one: their deck is what is built out of their own packs, the fallback that stays.
                var merlin = plan.SideA.Concat(plan.SideB).Single(s => s.Person == "Merlin").Deck!;
                Assert.True(Draft.Fits(merlin, merlinPool));
                Assert.True(DeckRules.CanBePlayed(Pack, merlin, state.Format, state.Level));
            }
        }
        finally { host.SaveAndClose(); guest.SaveAndClose(); }
    }
}
