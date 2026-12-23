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
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.App.Tests;

/// <summary>U31 (0.8.4.3, E4, W3): at the bazaar the player can look at the deck, take a card out of it and sell the card. The bazaar page has an Edit deck button that opens the SAME deck editor the
/// backpack opens (the window shows it over the page's own run) and returns to the bazaar, not to the map; a card taken out is a free copy of the collection, so the existing "Sell your cards" list
/// sells it at <see cref="Bazaar.SpellSellPrice(Run, ContentPack, Spell)"/> (rule 5). The screens decide nothing: every price asserted is read from <see cref="Bazaar"/>. Layout was checked by
/// structure only, never by looking at a picture.</summary>
public sealed class BazaarDeckEditTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-bazaar-deck-" + Guid.NewGuid().ToString("N"));
    private static ContentPack Pack => SampleContent.StarterPack;

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private MainWindow Open()
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string folder = Path.Combine(_root, "here");
        if (!File.Exists(Path.Combine(folder, Settings.FileName))) new Settings { Speed = PlaySpeed.Instant }.Save(folder);
        return new MainWindow(folder, title: false) { HostPort = 0, NewRunSeed = () => 11 };
    }

    private static T Page<T>(MainWindow window) where T : FrameworkElement
    {
        var page = Assert.IsType<T>(window.Content);
        Sta.Layout(page, 1280, 720);
        return page;
    }

    private static ButtonBase Btn(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);

    private static bool Has(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Any(b => AutomationProperties.GetAutomationId(b) == id);

    private static void Click(FrameworkElement page, string id)
    {
        Sta.Layout(page, 1280, 720);
        var button = Btn(page, id);
        Assert.True(button.IsEnabled, $"{id}: {button.ToolTip}");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Tap(UIElement element, MouseButton button = MouseButton.Left) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button) { RoutedEvent = Mouse.MouseDownEvent });

    private static void TapCard(DeckEditor editor, string spell, MouseButton button)
    {
        Sta.Descendants(editor).OfType<TextBox>().Last().Text = Pack.Spell(spell).Name;       // the search box: so that the card is in view
        Sta.Layout(editor, 1280, 720);
        Tap(editor.Browser.Live.Single(l => l.Spell.Id == spell).Control, button);
    }

    /// <summary>A school card the run does not hold yet that fits its deck (so a pick into the main deck lands), the first by id.</summary>
    private static Spell Newcomer(Run run) =>
        Pack.Spells.Where(s => s.SchoolId == run.School && s.Level is int l && l <= run.Level && s.GoesInDecks && s.VersionOf is null)
            .OrderBy(s => s.Id, StringComparer.Ordinal)
            .First(s => DeckRules.Copies(run.Deck!, s.Id, false) + DeckRules.Copies(run.Deck!, s.Id, true) == 0 && DeckRules.WhyNotAdd(run.Deck!, s, false, RunGear.Limits(run, Pack)) is null);

    /// <summary>A saved run standing in front of a bazaar node: a won card is in the collection AND in the main deck (so none of its copies is free to sell yet), and 900 gold.</summary>
    private static (Run Run, MapNode Bazaar, Spell Card) RunAtABazaar()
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

    private MainWindow ToTheBazaar(Run run, MapNode node, out RunEventPage page)
    {
        var window = Open();
        Sta.Descendants(Page<SignInPage>(window)).OfType<TextBox>().Single().Text = "Tester";
        Click(Page<SignInPage>(window), "SignIn");
        Click((FrameworkElement)window.Content, "Menu");
        Click((FrameworkElement)window.Content, "TitlePlay");
        Assert.True(window.Rogue.Save("Tester", run));
        Page<ModesPage>(window).Select(GameModes.Roguelike);
        Click((FrameworkElement)window.Content, "ModesGo");
        var map = Page<RunMapPage>(window);
        Tap(map.Nodes.Single(n => n.Node.Id == node.Id).Element);
        page = Page<RunEventPage>(window);
        return window;
    }

    [Fact]
    public void EditDeck_InTheRealWindow_OpensTheEditorOverThePagesRun_TakesACardOut_ReturnsToTheSameBazaar_SellsItAtRule5_AndTheRunKeepsAllOfIt() => Quiet(() =>
    {
        var (run, node, card) = RunAtABazaar();
        var window = ToTheBazaar(run, node, out var page);
        Assert.True(page.Run.Gold >= 900);
        Assert.Equal(1, DeckRules.Copies(page.Run.Deck!, card.Id, false));
        page.ChooseSellTab(SellTab.MainDeck);
        Sta.Layout(page, 1280, 720);
        Assert.Contains($"{card.Name} x1", Sta.Descendants(page).OfType<TextBlock>().Select(t => t.Text));       // N-bazaar item 3: a card that is only in the deck IS listed now, with how many are in the deck

        // The deck is reachable from the bazaar: the Edit deck button opens the deck editor, over the page's own run (its gold after arriving, not the saved run's).
        page.ChooseBazaarTab("Cards");
        Click(page, "BazaarEditDeck");
        var editor = Page<DeckEditor>(window);
        Assert.Equal(page.Run.Gold, window.CurrentRun!.Gold);
        Assert.Equal(page.Run.Level, window.CurrentRun.Level);
        Assert.Equal(page.Run.Deck, window.CurrentRun.Deck);

        // Right click: the card leaves the deck (the editor's own remove, with the run's limits).
        TapCard(editor, card.Id, MouseButton.Right);
        Assert.Equal(0, DeckRules.Copies(window.CurrentRun!.Deck!, card.Id, false));
        Click(editor, "Done");

        // Done goes back to the bazaar page it came from (not the map), and the page now holds the edited run.
        Assert.Same(page, window.Content);
        Assert.Equal(0, DeckRules.Copies(page.Run.Deck!, card.Id, false));
        Assert.Equal(1, Runs.FreeCopies(page.Run, card.Id));
        page.ChooseSellTab(SellTab.Collection);
        Sta.Layout(page, 1280, 720);
        int price = Bazaar.SpellSellPrice(page.Run, Pack, card);
        Assert.True(price > 0);
        Assert.Equal($"Sell {price}", Btn(page, $"BazaarSell_{card.Id}").Content);              // rule 5, read from Bazaar

        int gold = page.Run.Gold;
        Click(page, $"BazaarSell_{card.Id}");
        Assert.Equal(gold + price, page.Run.Gold);
        Assert.False(page.Run.Collection.ContainsKey(card.Id));
        Assert.False(Has(page, $"BazaarSell_{card.Id}"));

        // Leaving the bazaar finishes the node; the step saves the run: the deck edit and the sale are in the file.
        Click(page, "BazaarLeave");
        Assert.True(Sta.Pump(() => window.Content is RunMapPage, TimeSpan.FromSeconds(15)));
        Assert.True(window.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal(0, DeckRules.Copies(saved!.Deck!, card.Id, false));
        Assert.False(saved.Collection.ContainsKey(card.Id));
        Assert.Equal(gold + price, saved.Gold);
        Assert.Contains(node.Id, saved.Done);
    });

    [Fact]
    public void EditDeck_AfterBuyingSomething_KeepsThePurchaseAndTheShelves_BecauseTheEditorGetsThePagesRunNotTheSavedOne() => Quiet(() =>
    {
        var (run, node, card) = RunAtABazaar();
        var window = ToTheBazaar(run, node, out var page);
        var offer = page.Stock.Spells[0];
        int before = page.Run.Gold;
        page.Buy(0);                                                                            // gold and a card the SAVED run (and the window's own run) do not have yet
        int gold = page.Run.Gold;
        Assert.Equal(before - offer.Price, gold);
        var shelves = page.Stock;                                                               // what is left on the shelves after the buy
        page.ChooseBazaarTab("Cards");
        Click(page, "BazaarEditDeck");
        var editor = Page<DeckEditor>(window);
        Assert.Equal(gold, window.CurrentRun!.Gold);                                            // the editor works on the page's run: the buy is not lost
        Assert.True(window.CurrentRun.Collection.ContainsKey(offer.Spell.Id));
        Click(editor, "Done");
        Assert.Same(page, window.Content);
        Assert.Equal(gold, page.Run.Gold);
        Assert.True(page.Run.Collection.ContainsKey(offer.Spell.Id));
        Assert.Same(shelves, page.Stock);                                                       // the shelves are the same ones: the editor does not re-stock the bazaar
    });

    // ---- the page alone, with a pool file in play (the rule-5 price is then a school-lane price, not the plain one) ----

    [Fact]
    public void EditDeckButton_AsksTheWindow_AndDeckEdited_MakesTheTakenOutCardSellableAtTheFilePrice_AndTheSaleCreditsExactlyThat() => Quiet(() =>
    {
        var (pack, school, _, _) = BazaarTabsScreenTests.FilePack();
        var card = pack.Spell(school[0]);
        var start = Runs.New(7, "fire", 2) with { Gold = 900, Deck = DeckRules.New("run.fire", "My deck", "fire") };       // no start deck: the card is the only one in it
        var run = Runs.GainCards(start, new[] { card }, pack, CardDestination.MainDeck);
        Assert.Equal(1, DeckRules.Copies(run.Deck!, card.Id, false));
        var page = new RunEventPage(run, BazaarTabsScreenTests.At(), pack);
        Sta.Layout(page, 1280, 720);
        int asked = 0;
        page.DeckEditWanted += () => asked++;
        page.ChooseSellTab(SellTab.MainDeck);
        Sta.Layout(page, 1280, 720);
        Assert.False(Has(page, $"BazaarSell_{card.Id}"));                                       // CONTROL: the last card of the deck, not for sale
        page.ChooseBazaarTab("Cards");
        Click(page, "BazaarEditDeck");
        Assert.Equal(1, asked);                                                                 // the button asks the window; it does not change the run itself
        Assert.Equal(1, DeckRules.Copies(page.Run.Deck!, card.Id, false));

        page.DeckEdited(Runs.WithDeck(page.Run, DeckRules.Remove(page.Run.Deck!, card.Id, false)));      // what the window hands back after the editor took the card out
        page.ChooseSellTab(SellTab.Collection);
        Sta.Layout(page, 1280, 720);
        int price = Bazaar.SpellSellPrice(page.Run, pack, card);
        Assert.NotEqual(Bazaar.SpellSellPrice(card), price);                                    // the file price is not the plain one, so a plain-price sale would be seen
        Assert.Equal($"Sell {price}", Btn(page, $"BazaarSell_{card.Id}").Content);
        int gold = page.Run.Gold;
        Click(page, $"BazaarSell_{card.Id}");
        Assert.Equal(gold + price, page.Run.Gold);

        StepResult? step = null;
        page.Finished += s => step = s;
        page.Leave();
        Assert.Equal(gold + price, step!.Run.Gold);                                             // the step the window saves carries the edit and the sale
        Assert.Equal(0, DeckRules.Copies(step.Run.Deck!, card.Id, false));
    });

    // ---- E4e (user 2026-12-13: "the starting cards should be able to be sold"): a START card taken out in either editor is owned, sellable, and never doubled ----

    /// <summary>A fresh saved run (the start deck in the deck only, an empty collection: also exactly what an existing save looks like) standing in front of a bazaar node, and 900 gold.</summary>
    private static (Run Run, MapNode Bazaar) FreshRunAtABazaar()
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
        var window = ToTheBazaar(run, node, out var page);
        page.ChooseSellTab(SellTab.MainDeck);
        Sta.Layout(page, 1280, 720);
        Assert.True(Has(page, $"BazaarSell_{id}"));                                             // N-bazaar item 3: a start card in the deck IS listed now (asks before it is sold out of the deck)

        page.ChooseBazaarTab("Cards");
        Click(page, "BazaarEditDeck");
        var editor = Page<DeckEditor>(window);
        TapCard(editor, id, MouseButton.Right);
        Assert.Equal(copies - 1, DeckRules.Copies(window.CurrentRun!.Deck!, id, false) + DeckRules.Copies(window.CurrentRun.Deck!, id, true));
        Click(editor, "Done");

        Assert.Same(page, window.Content);
        Assert.Equal(copies, page.Run.Collection[id]);                                          // not lost: owned as many times as before
        Assert.Equal(1, Runs.FreeCopies(page.Run, id));
        page.ChooseSellTab(SellTab.Collection);
        Sta.Layout(page, 1280, 720);
        var spell = Pack.Spell(id);
        int price = Bazaar.SpellSellPrice(page.Run, Pack, spell);
        Assert.Equal($"Sell {price}", Btn(page, $"BazaarSell_{id}").Content);                  // rule 5, read from Bazaar
        int gold = page.Run.Gold;
        Click(page, $"BazaarSell_{id}");
        Assert.Equal(gold + price, page.Run.Gold);
        Assert.Equal(0, Runs.FreeCopies(page.Run, id));                                         // sold: gone, not for sale twice (as a free copy)
        Sta.Layout(page, 1280, 720);                                                            // the list is in a ScrollViewer: it is only in the tree after a layout
        Assert.False(Has(page, $"BazaarSell_{id}"));                                            // no free copy left
        page.ChooseSellTab(SellTab.MainDeck);
        Sta.Layout(page, 1280, 720);
        Assert.Equal(copies > 1, Has(page, $"BazaarSell_{id}"));                                // N-bazaar item 3: the copies still in the deck stay listed (a sale of one of them asks first); a card that had one copy is gone

        Click(page, "BazaarLeave");
        Assert.True(Sta.Pump(() => window.Content is RunMapPage, TimeSpan.FromSeconds(15)));
        Assert.True(window.Rogue.TryLoad("Tester", out var saved, out _));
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
        var window = Open();
        Sta.Descendants(Page<SignInPage>(window)).OfType<TextBox>().Single().Text = "Tester";
        Click(Page<SignInPage>(window), "SignIn");
        Click((FrameworkElement)window.Content, "Menu");
        Click((FrameworkElement)window.Content, "TitlePlay");
        Assert.True(window.Rogue.Save("Tester", run));
        Page<ModesPage>(window).Select(GameModes.Roguelike);
        Click((FrameworkElement)window.Content, "ModesGo");
        var map = Page<RunMapPage>(window);
        map.OpenBackpack(BackpackPopup.Tab.Deck);
        Click(map, "BackpackEditDeck");
        var editor = Page<DeckEditor>(window);

        TapCard(editor, id, MouseButton.Right);                                                 // out (the editor saves at every change) ...
        TapCard(editor, id, MouseButton.Left);                                                  // ... back in ...
        Assert.Equal(copies, DeckRules.Copies(window.CurrentRun!.Deck!, id, false) + DeckRules.Copies(window.CurrentRun.Deck!, id, true));
        TapCard(editor, id, MouseButton.Right);                                                 // ... and out again
        Click(editor, "Done");
        var map2 = Page<RunMapPage>(window);
        var after = window.CurrentRun!;
        Assert.Equal(copies, after.Collection[id]);                                             // owned exactly as many times as at the start, never more
        Assert.Equal(1, Runs.FreeCopies(after, id));                                            // the copy out of the deck is free to sell
        Assert.Equal(owned, Runs.DeckPool(after, after.Deck!).Values.Sum());                    // nothing else appeared or went

        Tap(Sta.Descendants(map2).OfType<FrameworkElement>().First(b => AutomationProperties.GetAutomationId(b) == "BackpackTab_Save"));   // Done came back with the backpack open at Deck
        Click(map2, "BackpackSave");
        Assert.True(window.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal(copies, saved!.Collection[id]);
        Assert.Equal(1, Runs.FreeCopies(saved, id));
    });
}
