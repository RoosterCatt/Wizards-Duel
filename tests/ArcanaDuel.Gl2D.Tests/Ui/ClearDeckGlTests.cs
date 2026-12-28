using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>P1 note 5 (user 2026-12-09), the Gl2D twin of the WPF <c>ClearDeckScreenTests</c>: the Clear button of the saved-deck editor and of the backpack's Deck tab, and the guard that a run
/// fight never starts with an empty deck. The rules are in Play's <c>ClearDeckTests</c>; here the button is there, it asks ONCE (every question is recorded through <see cref="Sketch.Answer"/>,
/// answered at once, so no parchment is raised), no keeps the deck, yes empties main, treasure and item cards, and the map stops a fight with an empty deck and says why.</summary>
[Collection("GlSounds")]
public sealed class ClearDeckGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-clear-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();
    private DateTime _now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    private static void Quiet(List<string> asked, Func<bool> answer, Action body)
    {
        Sketch.Answer = text => { asked.Add(text); return answer(); };
        try { body(); }
        finally { Sketch.Answer = null; }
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

    private static string Words(Element e) => string.Join("|", Seen.Words(e));

    private static RogueRun Geared()
    {
        var run = Runs.New(7, "fire", 2, Pack);
        var treasure = run.Deck!.Cards[0].SpellId;
        return run with { Deck = run.Deck with { SideCards = new[] { new DeckCard(treasure, 3) } } };
    }

    private static DeckGear Hold(Func<RogueRun> read, Action<RogueRun> write) =>
        new(() => RunGear.Limits(read(), Pack), () => RunGear.ItemCardSources(read(), Pack), (piece, card) => write(RunGear.SwitchItemCard(read(), Pack, piece, card)),
            Clear: () => write(Runs.ClearDeck(read(), Pack)), IsOff: (piece, card) => RunGear.IsItemCardOff(read(), piece, card));

    // ---- the saved-deck editor ----

    [Fact]
    public void Editor_Clear_AsksOnce_NoKeepsTheDeck_YesTakesEveryCardOut()
    {
        var asked = new List<string>();
        bool yes = false;
        Quiet(asked, () => yes, () =>
        {
            var deck = Geared().Deck!;
            var saved = new List<Deck>();
            var editor = new DeckEditor(Pack, deck, 50, Runs.DeckPool(Geared(), deck), saved.Add);     // a saved deck: no gear, no run
            var host = Mount(editor);
            Assert.True(editor.ClearButton!.IsEnabled);                                                // CONTROL: cards to clear

            Click(host, editor.ClearButton);                                                           // "Keep it"
            Assert.Single(asked);
            Assert.Same(deck, editor.Deck);                                                            // CONTROL: the question really decides
            Assert.Empty(saved);

            yes = true;
            Click(host, editor.ClearButton);
            Assert.Equal(2, asked.Count);
            Assert.Equal((0, 0), (DeckRules.Count(editor.Deck, false), DeckRules.Count(editor.Deck, true)));
            Assert.Equal(deck.Name, editor.Deck.Name);
            Assert.Equal(0, DeckRules.Count(saved[^1], false));                                        // saved at once
            Frame(host);
            Assert.False(editor.ClearButton!.IsEnabled);                                               // nothing left to clear: dimmed
            editor.AskClear();
            Assert.Equal(2, asked.Count);                                                              // and it never asks about nothing
        });
    }

    [Fact]
    public void Editor_Clear_InARun_EmptiesMainTreasureAndItemCards_BackToTheCollectionAndTheGearStaysWorn()
    {
        var asked = new List<string>();
        Quiet(asked, () => true, () =>
        {
            var current = Geared();
            var before = current;
            var deck = current.Deck!;
            var editor = new DeckEditor(Pack, deck, 50, Runs.DeckPool(current, deck), _ => { }, schoolLocked: true, gear: Hold(() => current, r => current = r));
            var host = Mount(editor);
            Assert.True(editor.ItemTiles.Sum(t => t.Copies) > 0 && DeckRules.Count(deck, true) == 3);  // CONTROL: item cards and treasure cards to clear

            Click(host, editor.ClearButton!);
            Assert.Single(asked);
            Assert.Contains("item cards", asked[0], StringComparison.Ordinal);
            Assert.Equal((0, 0), (DeckRules.Count(editor.Deck, false), DeckRules.Count(editor.Deck, true)));
            Assert.NotEmpty(editor.ItemTiles);                                                         // the item-card row is still there (the gear is worn), every tile switched off
            Assert.All(editor.ItemTiles, t => Assert.True(RunGear.IsItemCardOff(current, t.Piece.Id, t.Spell.Id)));
            Assert.False(editor.HasCards);                                                             // nothing left to clear: the off cards do not count
            Assert.True(Runs.DeckIsEmpty(current, Pack));
            Assert.Contains("gear stays worn", asked[0], StringComparison.Ordinal);                    // and the question says the gear is kept
            Assert.Equal(before.GearWorn, current.GearWorn);                                           // user 2026-12-18: the gear stays worn, not moved to the bag
            Assert.Equal(before.GearBag, current.GearBag);
            Assert.NotEmpty(RunGear.ItemCardSources(current, Pack));                                   // CONTROL: the pieces still bring cards, all switched off
            Assert.All(RunGear.ItemCardSources(current, Pack), s => Assert.True(RunGear.IsItemCardOff(current, s.Piece.Id, s.Spell.Id)));
            foreach (var c in deck.Cards) Assert.True(current.Collection[c.SpellId] >= DeckRules.Copies(deck, c.SpellId, false) + DeckRules.Copies(deck, c.SpellId, true));
        });
    }

    // ---- the backpack's Deck tab ----

    [Fact]
    public void Backpack_DeckTab_Clear_AsksOnce_NoKeepsTheRun_YesEmptiesTheDeckAndTellsTheRouter()
    {
        var asked = new List<string>();
        bool yes = false;
        Quiet(asked, () => yes, () =>
        {
            var run = Geared();
            var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Deck, Pack);
            var changed = new List<RogueRun>();
            popup.RunChanged += changed.Add;
            var host = Mount(popup);
            Assert.True(popup.ClearDeckButton!.IsEnabled);                                             // CONTROL

            Click(host, popup.ClearDeckButton);                                                        // no
            Assert.Single(asked);
            Assert.Empty(changed);

            yes = true;
            Click(host, popup.ClearDeckButton);
            Assert.Equal(2, asked.Count);
            var after = Assert.Single(changed);
            Assert.True(Runs.DeckIsEmpty(after, Pack) && !Runs.DeckIsEmpty(run, Pack));
            Assert.Equal((0, 0), (DeckRules.Count(after.Deck!, false), DeckRules.Count(after.Deck!, true)));
            Assert.Empty(RunGear.ItemCards(after, Pack));
            Assert.Equal(run.GearWorn, after.GearWorn);                                                // the gear stays worn
            Assert.Equal(run.GearBag, after.GearBag);
            Frame(host);
            Assert.False(popup.ClearDeckButton!.IsEnabled);                                            // shown again, empty: nothing to clear
            Assert.Contains("Your deck is empty", Words(popup), StringComparison.Ordinal);
        });
    }

    // ---- the guard: a run fight never starts with an empty deck ----

    private AppRouter Router(string computer)
    {
        string at = Path.Combine(_root, computer);
        new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn("Tester", out _)!.Name }.Save(at);
        var router = new AppRouter(at, title: true) { DuelClock = () => _now, HostPort = 0, NewRunSeed = () => 11 };
        router.Host.Layout(W, H);
        _routers.Add(router);
        return router;
    }

    private static void ClickButton(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var b = All<ActionButton>(router.Root).FirstOrDefault(x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}");
        Assert.True(b.IsEnabled, $"{text}: {b.ToolTip}");
        var r = HoverTip.OnScreen(b);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static T Expect<T>(AppRouter router, AppRouter.Route route) where T : ScreenPage
    {
        router.Host.Layout(W, H);
        Assert.Equal(route, router.CurrentRoute);
        return Assert.IsType<T>(router.Current);
    }

    private static RunMapPage NewRun(AppRouter router)
    {
        ClickButton(router, "Play");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
        Expect<RunStartPage>(router, AppRouter.Route.RunStart).ChooseSchool("ice");
        ClickButton(router, "Start the run");
        // U21: a new run opens with its start pack; these tests are about what comes after, so take it into the collection only.
        ClickButton(router, "Collection only");
        ClickButton(router, "Take them all");
        return Expect<RunMapPage>(router, AppRouter.Route.RunMap);
    }

    [Fact]
    public void Map_AClearedDeck_BlocksTheFight_SaysWhy_AndStaysOnTheMap_WhileTheSameRunWithItsDeckFights()
    {
        var asked = new List<string>();
        Quiet(asked, () => true, () =>
        {
            var router = Router("here");
            var map = NewRun(router);
            var node = Runs.NextNodes(router.CurrentRun!)[0];
            Assert.True(Runs.LeadsToFight(router.CurrentRun!, node));

            // The deck is cleared through the backpack's Deck tab (the real path), then the first node is tapped.
            map.OpenBackpack(BackpackPopup.Tab.Deck);
            router.Host.Layout(W, H);
            Click(router.Host, map.Popup!.ClearDeckButton!);
            Assert.Single(asked);                                                                      // the Clear question
            Assert.True(Runs.DeckIsEmpty(router.CurrentRun!, Pack));
            asked.Clear();
            router.Host.Layout(W, H);                                                                 // the page was made again
            Click(router.Host, map.Popup!.CloseButton);
            Assert.False(map.BackpackOpen);
            map.Nodes.Single(n => n.Node.Id == node.Id).Element.Tap();
            Assert.Equal(new[] { Runs.EmptyDeckWhy }, asked);                                          // said why, once
            Assert.Equal(AppRouter.Route.RunMap, router.CurrentRoute);                                 // still on the map
            Assert.Null(router.Session);                                                               // no fight started

            // CONTROL: the same run on another computer, its deck kept: the same first node starts the duel and says nothing.
            asked.Clear();
            var control = Router("there");
            var map2 = NewRun(control);
            Assert.Equal(node.Id, Runs.NextNodes(control.CurrentRun!)[0].Id);
            Assert.False(Runs.DeckIsEmpty(control.CurrentRun!, Pack));
            map2.Nodes.Single(n => n.Node.Id == node.Id).Element.Tap();
            Expect<DuelScreen>(control, AppRouter.Route.Duel);
            Assert.NotNull(control.Session);
            Assert.Empty(asked);
        });
    }
}
