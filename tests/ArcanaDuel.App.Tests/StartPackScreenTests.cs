using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// E3 W4 (0.8.4.3), WPF screens. U21: a new run shows its START PACK (a pack offer with no kind choice, Kind Word last and once) BEFORE the map, saves the run only when it is taken, and puts nothing
/// but those cards in the collection. U20: a pack page names the real count of the pack on show ("A pack of 4 cards" for a victory pack, "A pack of 5 cards" for a start/dungeon pack), never a fixed number.
/// </summary>
public sealed class StartPackScreenTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-w4-" + Guid.NewGuid().ToString("N"));
    private static ContentPack Pack => SampleContent.StarterPack;

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); } finally { Sketch.Answer = null; }
    });

    private MainWindow Open(bool addWon)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        if (!File.Exists(Path.Combine(_root, Settings.FileName))) new Settings { Speed = PlaySpeed.Instant, AddWonCardsToDeck = addWon }.Save(_root);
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
        var b = Sta.Descendants(page).OfType<FrameworkElement>().Single(x => AutomationProperties.GetAutomationId(x) == id);
        Assert.True(b.IsEnabled, $"{id}: {b.ToolTip}");
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    /// <summary>Signs in and starts a new storm run, stopping right after "Start the run" (NOT taking the start pack).</summary>
    private static void StartRunOnly(MainWindow window)
    {
        Sta.Descendants(Page<SignInPage>(window)).OfType<TextBox>().Single().Text = "Tester";
        Press(window, "SignIn");
        Press(window, "Menu");
        Press(window, "TitlePlay");
        Page<ModesPage>(window).Select(GameModes.Roguelike);
        Press(window, "ModesGo");
        Page<RunStartPage>(window).ChooseSchool("storm");
        Press(window, "RunStart");
    }

    [Fact]
    public void ANewRun_ShowsTheStartPack_BeforeTheMap_WithKindWordLastAndOnce_AndNoKindChoice() => Quiet(() =>
    {
        var window = Open(addWon: false);
        StartRunOnly(window);

        // The start pack is on screen, not the map; the run exists but is NOT saved yet (it is saved when the pack is taken).
        var page = Page<RewardPickPage>(window);
        Assert.False(window.Rogue.Exists("Tester"));
        Assert.True(page.IsPack);
        Assert.Null(page.ChosenKind);                                                                           // no kind choice on the start pack (U26 exception)
        Assert.DoesNotContain(Sta.Descendants(page).OfType<FrameworkElement>(), b => (AutomationProperties.GetAutomationId(b) ?? "").StartsWith("RewardPack_"));

        // The cards are the Play rule's cards for this run (seed 11, floor 1), Kind Word last and exactly once, the page title names the real count.
        var fresh = Runs.New(11, "storm", 1, Pack);
        var expected = Rewards.StartPack(fresh, Pack, RunSeeds.For(11, 1, 0, "start-pack")).Select(c => c.Id).ToArray();
        Assert.Equal(expected, page.Cards.Select(c => c.Id).ToArray());
        Assert.Equal(Rewards.KindWordId, page.Cards[^1].Id);
        Assert.Equal(1, page.Cards.Count(c => c.Id == Rewards.KindWordId));
        Assert.Equal(RunRewards.PackTitle(page.Cards.Count), page.Title);
        Assert.Empty(window.CurrentRun!.Collection);                                                            // nothing owned until it is taken

        // Take it (collection only): the map follows, the run is saved, and the collection holds exactly those cards once each — ONE Kind Word, none from anywhere else.
        page.ChooseDestination(CardDestination.Collection);
        Press(window, "RewardTakeAll");
        Page<RunMapPage>(window);
        Assert.True(window.Rogue.Exists("Tester"));
        var run = window.CurrentRun!;
        Assert.Equal(expected.Order().ToArray(), run.Collection.Keys.Order().ToArray());
        foreach (string id in expected.Distinct())          // once each, one more than the start deck holds of it
            Assert.Equal(DeckRules.Copies(run.Deck!, id, false) + DeckRules.Copies(run.Deck!, id, true) + expected.Count(x => x == id), run.Collection[id]);
        Assert.Equal(1, run.Collection[Rewards.KindWordId]);                                                    // CONTROL: exactly one Kind Word
    });

    [Fact]
    public void TheStartPackPage_OffersTheThreeDestinations_StartingAsTheSettingSays() => Quiet(() =>
    {
        var window = Open(addWon: true);
        StartRunOnly(window);
        var page = Page<RewardPickPage>(window);
        Assert.Equal(CardDestination.MainDeck, page.Destination);                                               // setting on: starts at Main deck
        foreach (var id in new[] { "RewardDest_Collection", "RewardDest_MainDeck", "RewardDest_Treasure" })
            Assert.Contains(Sta.Descendants(page).OfType<FrameworkElement>(), b => AutomationProperties.GetAutomationId(b) == id);
    });

    // ---- U20: the count on the pack page is the pack's own ----

    private static string[] Texts(FrameworkElement page) => Sta.Words(page).ToArray();

    [Fact]
    public void APackPage_NamesTheRealCardCount_4ForAVictoryPack_5ForAFivePack_NotAFixedNumber() => Quiet(() =>
    {
        var cards = Pack.Spells.Where(s => s.GoesInDecks && s.Level is >= 1).Take(5).ToArray();
        var five = new RewardPickPage(new RewardOffer(true, cards, null), 10);
        var four = new RewardPickPage(new RewardOffer(true, cards.Take(4).ToArray(), null), 10);
        var three = new RewardPickPage(new RewardOffer(true, cards.Take(3).ToArray(), null), 10);
        Sta.Layout(five, 1280, 720); Sta.Layout(four, 1280, 720); Sta.Layout(three, 1280, 720);
        Assert.Equal("A pack of 5 cards", five.Title);
        Assert.Equal("A pack of 4 cards", four.Title);
        Assert.Equal("A pack of 3 cards", three.Title);                                                         // CONTROL: the number follows the pack
        Assert.Contains("A pack of 5 cards", Texts(five));                                                      // and it is what is drawn
        Assert.Contains("A pack of 4 cards", Texts(four));
        Assert.DoesNotContain("A pack of 5 cards", Texts(four));
        if (!ArcanaDuel.Art.NewLook.On) Assert.DoesNotContain("A pack of cards", Texts(five));                                                  // the old count-less title is gone
    });

    [Fact]
    public void AVictoryPackPage_NamesFour_WhateverKindIsChosen_AndNotAPick() => Quiet(() =>
    {
        // The offer a win builds (a choice of kinds, each the 4-card layout): the title names 4 before and after a kind is chosen.
        var run = Runs.New(7, "storm", 2, Pack);
        var node = run.Map.Nodes.First();
        var win = new StepResult(run, RunOver: false, OffersReward: true);
        RewardOffer? victory = null;
        for (int seed = 1; seed <= 400 && victory is null; seed++)
        {
            var r = run with { Seed = seed, Level = 60 };       // level 60: a pack can drop (PackFromLevel 10), and a few seeds drop one
            victory = RunRewards.For(node, win with { Run = r }, Pack).FirstOrDefault(o => o.IsPack && o.PackChoices is not null);
        }
        Assert.NotNull(victory);
        var page = new RewardPickPage(victory!, 60);
        Sta.Layout(page, 1280, 720);
        Assert.Equal("A pack of 4 cards", page.Title);
        page.ChoosePackKind("universal");
        Assert.Equal(RunRewards.PackTitle(page.Cards.Count), page.Title);
        Assert.Equal("A pack of 4 cards", page.Title);                                                          // the victory layout is 4 cards
        // CONTROL: a plain pick is no pack, and its title says nothing of a pack.
        var pick = new RewardPickPage(new RewardOffer(false, victory!.PackChoices![0].Cards, null), 60);
        Assert.Equal("Victory", pick.Title);
    });
}
