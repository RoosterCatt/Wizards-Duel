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

namespace ArcanaDuel.App.Tests;

/// <summary>P1 note 5 (user 2026-12-09): the Clear button of the saved-deck editor and of the backpack's Deck tab, and the guard that a run fight never starts with an empty deck. The screens
/// only ask and call <see cref="Runs.ClearDeck"/> / <see cref="DeckRules.Clear"/> (their rules are in Play's <c>ClearDeckTests</c>); what is pinned here is that the button is there, that it
/// asks ONCE (every question is recorded through <see cref="Sketch.Answer"/>, so no real window is shown), that no empties the deck of nothing, that yes empties main, treasure and item cards,
/// and that the map stops a fight with an empty deck and says why. Every window has a folder of its own under the temp folder.</summary>
public sealed class ClearDeckScreenTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-clear-" + Guid.NewGuid().ToString("N"));
    private static ContentPack Pack => SampleContent.StarterPack;

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    /// <summary>Runs the body on its own STA thread; every question is recorded in <paramref name="asked"/> and answered with <see cref="Answer"/> (thread-static, reset after).</summary>
    private static void Quiet(List<string> asked, Func<bool> answer, Action body) => Sta.Run(() =>
    {
        Sketch.Answer = text => { asked.Add(text); return answer(); };
        try { body(); }
        finally { Sketch.Answer = null; }
    });

    private static ButtonBase Btn(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);

    private static void Click(FrameworkElement page, string id)
    {
        var b = Btn(page, id);
        Assert.True(b.IsEnabled, $"{id}: {b.ToolTip}");
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Tap(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

    private static Run Geared()
    {
        var run = Runs.New(7, "fire", 2, Pack);
        var treasure = run.Deck!.Cards[0].SpellId;
        return run with { Deck = run.Deck with { SideCards = new[] { new DeckCard(treasure, 3) } } };
    }

    private static DeckGear Hold(Func<Run> read, Action<Run> write) =>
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
            Sta.Layout(editor, 1280, 720);
            Assert.Contains(Sta.Descendants(editor).OfType<TextBlock>(), t => t.Text == $"{DeckRules.Count(deck, false)} of {DeckRules.MaxCards} cards");
            Assert.True(Btn(editor, "ClearDeck").IsEnabled);                                           // CONTROL: cards to clear

            Click(editor, "ClearDeck");                                                                // "Keep it"
            Assert.Single(asked);
            Assert.Same(deck, editor.Deck);                                                            // CONTROL: the question really decides
            Assert.Empty(saved);

            yes = true;
            Click(editor, "ClearDeck");
            Assert.Equal(2, asked.Count);                                                              // asked again, once
            Assert.Equal((0, 0), (DeckRules.Count(editor.Deck, false), DeckRules.Count(editor.Deck, true)));
            Assert.Equal(deck.Name, editor.Deck.Name);
            Assert.Equal(0, DeckRules.Count(saved[^1], false));                                        // saved at once, as every change of the editor is
            Sta.Layout(editor, 1280, 720);
            Assert.False(Btn(editor, "ClearDeck").IsEnabled);                                          // nothing left to clear: dimmed
            Assert.Equal("There is nothing in the deck to clear.", Btn(editor, "ClearDeck").ToolTip);
            editor.ClearAll();
            Assert.Equal(2, asked.Count);                                                              // (the dimmed button never asks)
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
            Sta.Layout(editor, 1280, 720);
            Assert.True(editor.ItemTiles.Sum(t => t.Copies) > 0 && DeckRules.Count(deck, true) == 3);  // CONTROL: item cards and treasure cards to clear

            Click(editor, "ClearDeck");
            Assert.Single(asked);
            Assert.Contains("item cards", asked[0], StringComparison.Ordinal);                         // the question names what goes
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
    public void Backpack_DeckTab_Clear_AsksOnce_NoKeepsTheRun_YesEmptiesTheDeckAndTellsTheWindow()
    {
        var asked = new List<string>();
        bool yes = false;
        Quiet(asked, () => yes, () =>
        {
            var run = Geared();
            var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Deck, Pack);
            var changed = new List<Run>();
            popup.RunChanged += changed.Add;
            Sta.Layout(popup, 1280, 720);
            Assert.True(Btn(popup, "BackpackClearDeck").IsEnabled);                                    // CONTROL

            Click(popup, "BackpackClearDeck");                                                         // no
            Assert.Single(asked);
            Assert.Empty(changed);

            yes = true;
            Click(popup, "BackpackClearDeck");
            Assert.Equal(2, asked.Count);
            var after = Assert.Single(changed);
            Assert.True(Runs.DeckIsEmpty(after, Pack));
            Assert.Equal((0, 0), (DeckRules.Count(after.Deck!, false), DeckRules.Count(after.Deck!, true)));
            Assert.Empty(RunGear.ItemCards(after, Pack));
            Assert.Equal(run.GearWorn, after.GearWorn);                                                // the gear stays worn
            Assert.Equal(run.GearBag, after.GearBag);
            Assert.True(Runs.DeckIsEmpty(after, Pack) && !Runs.DeckIsEmpty(run, Pack));
            Sta.Layout(popup, 1280, 720);
            Assert.False(Btn(popup, "BackpackClearDeck").IsEnabled);                                   // shown again, empty: nothing to clear
            Assert.Contains(Sta.Descendants(popup).OfType<TextBlock>(), t => t.Text.StartsWith("Your deck is empty", StringComparison.Ordinal));
        });
    }

    // ---- the guard: a run fight never starts with an empty deck ----

    private MainWindow Open(string computer = "here")
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        if (!File.Exists(Path.Combine(_root, Settings.FileName))) new Settings { Speed = PlaySpeed.Instant }.Save(_root);
        return new MainWindow(_root, title: false) { HostPort = 0, NewRunSeed = () => 11 };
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
        Click(page, id);
    }

    private static RunMapPage NewRun(MainWindow window)
    {
        if (window.Content is SignInPage)                                                              // a second window of the test finds the player signed in already
        {
            Sta.Descendants(Page<SignInPage>(window)).OfType<TextBox>().Single().Text = "Tester";
            Press(window, "SignIn");
        }
        Press(window, "Menu");
        Press(window, "TitlePlay");
        Page<ModesPage>(window).Select(GameModes.Roguelike);
        Press(window, "ModesGo");
        Page<RunStartPage>(window).ChooseSchool("ice");
        Press(window, "RunStart");
        // U21: a new run opens with its start pack; these tests are about what comes after, so take it into the collection only.
        Page<RewardPickPage>(window).ChooseDestination(CardDestination.Collection);
        Press(window, "RewardTakeAll");
        return Page<RunMapPage>(window);
    }

    [Fact]
    public void Map_AClearedDeck_BlocksTheFight_SaysWhy_AndStaysOnTheMap_WhileTheSameRunWithItsDeckFights()
    {
        var asked = new List<string>();
        Quiet(asked, () => true, () =>
        {
            var window = Open();
            var map = NewRun(window);
            var node = Runs.NextNodes(window.CurrentRun!)[0];
            Assert.True(Runs.LeadsToFight(window.CurrentRun!, node));

            // The deck is cleared through the backpack's Deck tab (the real path), then the first node is tapped.
            map.OpenBackpack(BackpackPopup.Tab.Deck);
            Press(window, "BackpackClearDeck");
            Assert.Single(asked);                                                                      // the Clear question
            Assert.True(Runs.DeckIsEmpty(window.CurrentRun!, Pack));
            asked.Clear();
            Press(window, "BackpackClose");
            Tap(map.Nodes.Single(n => n.Node.Id == node.Id).Element);
            Assert.Equal(new[] { Runs.EmptyDeckWhy }, asked);                                          // said why, once
            Assert.Same(map, window.Content);                                                          // still on the map
            Assert.Null(window.Session);                                                               // no fight started

            // CONTROL: the same run (a new one, the store of the test is shared), its deck kept, the same first node starts the duel and says nothing.
            Assert.True(window.Rogue.Delete("Tester"));
            asked.Clear();
            var control = Open("there");
            var map2 = NewRun(control);
            Assert.Equal(node.Id, Runs.NextNodes(control.CurrentRun!)[0].Id);
            Assert.False(Runs.DeckIsEmpty(control.CurrentRun!, Pack));
            Tap(map2.Nodes.Single(n => n.Node.Id == node.Id).Element);
            Page<DuelScreen>(control);
            Assert.NotNull(control.Session);
            Assert.Empty(asked);
        });
    }
}
