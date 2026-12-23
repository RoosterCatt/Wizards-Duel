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

/// <summary>U31 (0.8.4.3, E4, W3), the Gl2D twin of the WPF <c>BazaarDeckEditTests</c>: at the bazaar the player can look at the deck, take a card out of it and sell the card. The bazaar page has an
/// Edit deck board that opens the SAME deck editor the backpack opens (the router shows it over the page's own run) and returns to the bazaar, not to the map; a card taken out is a free copy of the
/// collection, so the existing "Sell your cards" list sells it at <see cref="Bazaar.SpellSellPrice(RogueRun, ContentPack, Spell)"/> (rule 5). The screens decide nothing: every price asserted is read
/// from <see cref="Bazaar"/>. Layout was checked by structure only, never by looking at a picture. Runs serial with the rest of the suite (the GL atlas is shared).</summary>
[Collection("GlSounds")]
public sealed class BazaarDeckEditGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-bazaar-deck-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();
    private DateTime _now = new(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    private static void Quiet(Action body)
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    }

    private AppRouter Router()
    {
        string at = Path.Combine(_root, "here");
        new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn("Tester", out _)!.Name }.Save(at);
        var router = new AppRouter(at, title: true) { DuelClock = () => _now, HostPort = 0, NewRunSeed = () => 11 };
        router.Host.Layout(W, H);
        _routers.Add(router);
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

    private static void ClickId(AppRouter router, RunEventPage page, string id)
    {
        var b = page.Button(id) ?? throw new InvalidOperationException($"no board '{id}' on the bazaar");
        Assert.True(b.IsEnabled, $"{id}: {b.ToolTip}");
        ClickElement(router, b);
    }

    private static T Expect<T>(AppRouter router, AppRouter.Route route) where T : ScreenPage
    {
        router.Host.Layout(W, H);
        Assert.Equal(route, router.CurrentRoute);
        return Assert.IsType<T>(router.Current);
    }

    private static UiHost Mount(Element page)
    {
        var host = new UiHost(Fonts) { Root = page };
        Draw2DSurface.RenderRgba(W, H, c => { host.Layout(W, H); host.Render(c); });
        return host;
    }

    private static void Press(RunEventPage page, string id) => page.Button(id)!.OnKeyDown(new KeyEventArgs(Key.Enter));

    /// <summary>A school card the run does not hold yet that fits its deck (so a pick into the main deck lands), the first by id.</summary>
    private static Spell Newcomer(RogueRun run) =>
        Pack.Spells.Where(s => s.SchoolId == run.School && s.Level is int l && l <= run.Level && s.GoesInDecks && s.VersionOf is null)
            .OrderBy(s => s.Id, StringComparer.Ordinal)
            .First(s => DeckRules.Copies(run.Deck!, s.Id, false) + DeckRules.Copies(run.Deck!, s.Id, true) == 0 && DeckRules.WhyNotAdd(run.Deck!, s, false, RunGear.Limits(run, Pack)) is null);

    /// <summary>A saved run standing in front of a bazaar node: a won card is in the collection AND in the main deck (so none of its copies is free to sell yet), and 900 gold.</summary>
    private static (RogueRun Run, MapNode Bazaar, Spell Card) RunAtABazaar()
    {
        for (int seed = 1; seed < 200; seed++)
        {
            var run = Runs.New(seed, "fire", 2, Pack) with { Gold = 900 };
            var node = run.Map.Nodes.FirstOrDefault(n => n.Kind == EventKind.Bazaar);
            if (node is null) continue;
            run = Runs.WithDeck(run, DeckRules.Remove(run.Deck!, run.Deck!.Cards[0].SpellId, false));     // the start deck is full (60): make room for one more card
            var card = Newcomer(run);
            run = Runs.GainCards(run, new[] { card }, Pack, CardDestination.MainDeck);
            Assert.Equal(1, DeckRules.Copies(run.Deck!, card.Id, false));                       // the premise: the won card is in the deck ...
            Assert.Equal(1, run.Collection[card.Id]);                                           // ... and owned
            Assert.Equal(0, Runs.FreeCopies(run, card.Id));                                     // ... so none of it is free to sell
            if (node.Row == 1) return (run, node, card);
            var before = run.Map.Nodes.FirstOrDefault(p => p.Next.Contains(node.Id));
            if (before is null) continue;
            return (run with { At = before.Id, Done = new[] { before.Id } }, node, card);
        }
        throw new InvalidOperationException("no seed has a bazaar node the run can reach");
    }

    private AppRouter ToTheBazaar(RogueRun run, MapNode node, out RunEventPage page)
    {
        var router = Router();
        ClickButton(router, "Play");
        Expect<ModesPage>(router, AppRouter.Route.Modes);
        Assert.True(router.Rogue.Save("Tester", run));
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
        var map = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        map.Nodes.Single(n => n.Node.Id == node.Id).Element.Tap();
        page = Expect<RunEventPage>(router, AppRouter.Route.RunEvent);
        return router;
    }

    [Fact]
    public void EditDeck_InTheRealRouter_OpensTheEditorOverThePagesRun_TakesACardOut_ReturnsToTheSameBazaar_SellsItAtRule5_AndTheRunKeepsAllOfIt() => Quiet(() =>
    {
        var (run, node, card) = RunAtABazaar();
        var router = ToTheBazaar(run, node, out var page);
        Assert.True(page.Run.Gold >= 900);
        Assert.Equal(1, DeckRules.Copies(page.Run.Deck!, card.Id, false));
        page.ChooseSellTab(SellTab.MainDeck);
        Assert.NotNull(page.Button($"BazaarSell_{card.Id}"));                                   // N-bazaar item 3: a card that is only in the deck IS listed now (its Sell asks first)

        // The deck is reachable from the bazaar: the Edit deck board opens the deck editor, over the page's own run (its gold after arriving, not the saved run's).
        page.ChooseBazaarTab("Cards");
        router.Host.Layout(1280, 720);
        ClickId(router, page, "BazaarEditDeck");
        var editor = Expect<DeckEditor>(router, AppRouter.Route.DeckEditor);
        Assert.Equal(page.Run.Gold, router.CurrentRun!.Gold);
        Assert.Equal(page.Run.Level, router.CurrentRun.Level);
        Assert.Equal(page.Run.Deck, router.CurrentRun.Deck);

        // The editor's own remove (a right click on the card), with the run's limits.
        editor.RightClick(Pack.Spell(card.Id));
        Assert.Equal(0, DeckRules.Copies(router.CurrentRun!.Deck!, card.Id, false));
        ClickButton(router, "Done");

        // Done goes back to the bazaar page it came from (not the map), and the page now holds the edited run.
        Assert.Same(page, Expect<RunEventPage>(router, AppRouter.Route.RunEvent));
        Assert.Equal(0, DeckRules.Copies(page.Run.Deck!, card.Id, false));
        Assert.Equal(1, Runs.FreeCopies(page.Run, card.Id));
        page.ChooseSellTab(SellTab.Collection);
        int price = Bazaar.SpellSellPrice(page.Run, Pack, card);
        Assert.True(price > 0);
        Assert.Equal($"Sell {price}", page.Button($"BazaarSell_{card.Id}")!.Text);              // rule 5, read from Bazaar

        int gold = page.Run.Gold;
        ClickId(router, page, $"BazaarSell_{card.Id}");
        Assert.Equal(gold + price, page.Run.Gold);
        Assert.False(page.Run.Collection.ContainsKey(card.Id));
        Assert.Null(page.Button($"BazaarSell_{card.Id}"));

        // Leaving the bazaar finishes the node; the step saves the run: the deck edit and the sale are in the file.
        ClickId(router, page, "BazaarLeave");
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        Assert.True(router.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal(0, DeckRules.Copies(saved!.Deck!, card.Id, false));
        Assert.False(saved.Collection.ContainsKey(card.Id));
        Assert.Equal(gold + price, saved.Gold);
        Assert.Contains(node.Id, saved.Done);
    });

    [Fact]
    public void EditDeck_AfterBuyingSomething_KeepsThePurchaseAndTheShelves_BecauseTheEditorGetsThePagesRunNotTheSavedOne() => Quiet(() =>
    {
        var (run, node, _) = RunAtABazaar();
        var router = ToTheBazaar(run, node, out var page);
        var offer = page.Stock.Spells[0];
        int before = page.Run.Gold;
        page.Buy(0);                                                                            // gold and a card the SAVED run (and the router's own run) do not have yet
        int gold = page.Run.Gold;
        Assert.Equal(before - offer.Price, gold);
        var shelves = page.Stock;                                                               // what is left on the shelves after the buy
        page.ChooseBazaarTab("Cards");
        router.Host.Layout(1280, 720);
        ClickId(router, page, "BazaarEditDeck");
        Expect<DeckEditor>(router, AppRouter.Route.DeckEditor);
        Assert.Equal(gold, router.CurrentRun!.Gold);                                            // the editor works on the page's run: the buy is not lost
        Assert.True(router.CurrentRun.Collection.ContainsKey(offer.Spell.Id));
        ClickButton(router, "Done");
        Assert.Same(page, Expect<RunEventPage>(router, AppRouter.Route.RunEvent));
        Assert.Equal(gold, page.Run.Gold);
        Assert.True(page.Run.Collection.ContainsKey(offer.Spell.Id));
        Assert.Same(shelves, page.Stock);                                                       // the shelves are the same ones: the editor does not re-stock the bazaar
    });

    // ---- the page alone, with a pool file in play (the rule-5 price is then a school-lane price, not the plain one) ----

    [Fact]
    public void EditDeckBoard_AsksTheRouter_AndDeckEdited_MakesTheTakenOutCardSellableAtTheFilePrice_AndTheSaleCreditsExactlyThat() => Quiet(() =>
    {
        var (pack, school, _, _) = BazaarTabsGlTests.FilePack();
        var card = pack.Spell(school[0]);
        var start = Runs.New(7, "fire", 2) with { Gold = 900, Deck = DeckRules.New("run.fire", "My deck", "fire") };       // no start deck: the card is the only one in it
        var run = Runs.GainCards(start, new[] { card }, pack, CardDestination.MainDeck);
        Assert.Equal(1, DeckRules.Copies(run.Deck!, card.Id, false));
        var page = new RunEventPage(run, BazaarTabsGlTests.At(), pack);
        var host = Mount(page);
        int asked = 0;
        page.DeckEditWanted += () => asked++;
        page.ChooseSellTab(SellTab.MainDeck);
        Assert.Null(page.Button($"BazaarSell_{card.Id}"));                                      // CONTROL: the last card of the deck, not for sale
        page.ChooseBazaarTab("Cards");
        Press(page, "BazaarEditDeck");
        Assert.Equal(1, asked);                                                                 // the board asks the router; it does not change the run itself
        Assert.Equal(1, DeckRules.Copies(page.Run.Deck!, card.Id, false));

        page.DeckEdited(Runs.WithDeck(page.Run, DeckRules.Remove(page.Run.Deck!, card.Id, false)));      // what the router hands back after the editor took the card out
        page.ChooseSellTab(SellTab.Collection);
        host.Layout(W, H);
        int price = Bazaar.SpellSellPrice(page.Run, pack, card);
        Assert.NotEqual(Bazaar.SpellSellPrice(card), price);                                    // the file price is not the plain one, so a plain-price sale would be seen
        Assert.Equal($"Sell {price}", page.Button($"BazaarSell_{card.Id}")!.Text);
        int gold = page.Run.Gold;
        Press(page, $"BazaarSell_{card.Id}");
        Assert.Equal(gold + price, page.Run.Gold);

        StepResult? step = null;
        page.Finished += s => step = s;
        page.LeaveBazaar();
        Assert.Equal(gold + price, step!.Run.Gold);                                             // the step the router saves carries the edit and the sale
        Assert.Equal(0, DeckRules.Copies(step.Run.Deck!, card.Id, false));
    });

    // ---- E4e (user 2026-12-13: "the starting cards should be able to be sold"): a START card taken out in either editor is owned, sellable, and never doubled ----

    /// <summary>A fresh saved run (the start deck in the deck only, an empty collection: also exactly what an existing save looks like) standing in front of a bazaar node, and 900 gold.</summary>
    private static (RogueRun Run, MapNode Bazaar) FreshRunAtABazaar()
    {
        for (int seed = 1; seed < 200; seed++)
        {
            var run = Runs.New(seed, "fire", 2, Pack) with { Gold = 900 };
            var node = run.Map.Nodes.FirstOrDefault(n => n.Kind == EventKind.Bazaar);
            if (node is null) continue;
            if (node.Row == 1) return (run, node);
            var before = run.Map.Nodes.FirstOrDefault(p => p.Next.Contains(node.Id));
            if (before is null) continue;
            return (run with { At = before.Id, Done = new[] { before.Id } }, node);
        }
        throw new InvalidOperationException("no seed has a bazaar node the run can reach");
    }

    [Fact]
    public void E4e_AStartCard_TakenOutAtTheBazaarsEditor_IsSoldThere_AndIsGoneFromTheSave() => Quiet(() =>
    {
        var (run, node) = FreshRunAtABazaar();
        Assert.Empty(run.Collection);                                                           // the premise: the start cards are in the deck only
        string id = run.Deck!.Cards[0].SpellId;
        int copies = DeckRules.Copies(run.Deck, id, false) + DeckRules.Copies(run.Deck, id, true);
        var router = ToTheBazaar(run, node, out var page);
        page.ChooseSellTab(SellTab.MainDeck);
        Assert.NotNull(page.Button($"BazaarSell_{id}"));                                        // N-bazaar item 3: a start card in the deck IS listed now (its Sell asks first)

        page.ChooseBazaarTab("Cards");
        router.Host.Layout(1280, 720);
        ClickId(router, page, "BazaarEditDeck");
        var editor = Expect<DeckEditor>(router, AppRouter.Route.DeckEditor);
        editor.RightClick(Pack.Spell(id));
        Assert.Equal(copies - 1, DeckRules.Copies(router.CurrentRun!.Deck!, id, false) + DeckRules.Copies(router.CurrentRun.Deck!, id, true));
        ClickButton(router, "Done");

        Assert.Same(page, Expect<RunEventPage>(router, AppRouter.Route.RunEvent));
        Assert.Equal(copies, page.Run.Collection[id]);                                          // not lost: owned as many times as before
        Assert.Equal(1, Runs.FreeCopies(page.Run, id));
        page.ChooseSellTab(SellTab.Collection);
        var spell = Pack.Spell(id);
        int price = Bazaar.SpellSellPrice(page.Run, Pack, spell);
        Assert.Equal($"Sell {price}", page.Button($"BazaarSell_{id}")!.Text);                   // rule 5, read from Bazaar
        int gold = page.Run.Gold;
        ClickId(router, page, $"BazaarSell_{id}");
        Assert.Equal(gold + price, page.Run.Gold);
        Assert.Equal(0, Runs.FreeCopies(page.Run, id));                                         // sold: gone, not for sale twice (as a free copy)
        Assert.Null(page.Button($"BazaarSell_{id}"));                                           // no free copy left
        page.ChooseSellTab(SellTab.MainDeck);
        Assert.Equal(copies > 1, page.Button($"BazaarSell_{id}") is not null);                  // N-bazaar item 3: the copies still in the deck stay listed (a sale of one of them asks first); a card that had one copy is gone

        ClickId(router, page, "BazaarLeave");
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        Assert.True(router.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal(copies - 1, Runs.DeckPool(saved!, saved!.Deck!)[id]);                       // owned once less than at the start: the sold copy is gone, the rest are kept
        Assert.Equal(0, Runs.FreeCopies(saved, id));
        Assert.Equal(gold + price, saved.Gold);
    });

    [Fact]
    public void E4e_AStartCard_TakenOutBackInAndOutInTheBackpacksEditor_IsOwnedOnceFreeAndNeverDoubled() => Quiet(() =>
    {
        var (run, _) = FreshRunAtABazaar();
        string id = run.Deck!.Cards[0].SpellId;
        int copies = DeckRules.Copies(run.Deck, id, false) + DeckRules.Copies(run.Deck, id, true);
        int owned = Runs.DeckPool(run, run.Deck).Values.Sum();
        var router = Router();
        ClickButton(router, "Play");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        Assert.True(router.Rogue.Save("Tester", run));
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
        var map = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        map.OpenBackpack(BackpackPopup.Tab.Deck);
        ClickElement(router, map.Popup!.EditDeckButton!);
        var editor = Expect<DeckEditor>(router, AppRouter.Route.DeckEditor);

        var spell = Pack.Spell(id);
        editor.RightClick(spell);                                                               // out (the editor saves at every change) ...
        editor.Click(spell);                                                                    // ... back in ...
        Assert.Equal(copies, DeckRules.Copies(router.CurrentRun!.Deck!, id, false) + DeckRules.Copies(router.CurrentRun.Deck!, id, true));
        editor.RightClick(spell);                                                               // ... and out again
        ClickButton(router, "Done");
        var map2 = Expect<RunMapPage>(router, AppRouter.Route.RunMap);
        var after = router.CurrentRun!;
        Assert.Equal(copies, after.Collection[id]);                                             // owned exactly as many times as at the start, never more
        Assert.Equal(1, Runs.FreeCopies(after, id));                                            // the copy out of the deck is free to sell
        Assert.Equal(owned, Runs.DeckPool(after, after.Deck!).Values.Sum());                    // nothing else appeared or went

        map2.OpenBackpack(BackpackPopup.Tab.Save);                                              // Done may come back with the backpack open at Deck: then switch its tab
        map2.Popup!.Show(BackpackPopup.Tab.Save);
        router.Host.Layout(W, H);
        ClickElement(router, map2.Popup!.SaveButton!);
        Assert.True(router.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal(copies, saved!.Collection[id]);
        Assert.Equal(1, Runs.FreeCopies(saved, id));
    });
}
