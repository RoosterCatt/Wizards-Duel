using System.IO;
using System.Reflection;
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

/// <summary>U36 (user 0.8.4.3): every card reward page offers a 3-way destination — Collection only / Main deck / Treasure — starting as the "Add won cards to my deck"
/// setting says, choosing one does NOT change the setting, and a card that cannot reach the chosen pile stays in the collection and the page says why. WPF screens.</summary>
public sealed class RewardDestinationChoiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-u36-" + Guid.NewGuid().ToString("N"));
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

    private static void NewRun(MainWindow window)
    {
        Sta.Descendants(Page<SignInPage>(window)).OfType<TextBox>().Single().Text = "Tester";
        Press(window, "SignIn");
        Press(window, "Menu");
        Press(window, "TitlePlay");
        Page<ModesPage>(window).Select(GameModes.Roguelike);
        Press(window, "ModesGo");
        Page<RunStartPage>(window).ChooseSchool("storm");
        Press(window, "RunStart");
        // U21: a new run opens with its start pack; these tests are about what comes after, so take it into the collection only, and forget that place (it is remembered, WonCardsToDeck tests).
        Page<RewardPickPage>(window).ChooseDestination(CardDestination.Collection);
        Press(window, "RewardTakeAll");
        var kept = typeof(MainWindow).GetField("_settings", BindingFlags.Instance | BindingFlags.NonPublic)!;
        kept.SetValue(window, (Settings)kept.GetValue(window)! with { LastCardPlace = null });
        Page<RunMapPage>(window);
    }

    private static void Invoke(MainWindow window, string name, params object?[] args) =>
        window.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, args);

    private static Spell KindWord => Pack.Spell("life.kind-word");

    [Theory]
    [InlineData(true, CardDestination.MainDeck)]       // setting on  -> starts at Main deck
    [InlineData(false, CardDestination.Collection)]    // setting off -> starts at Collection only
    public void TheRewardPage_StartsAtTheSettingsDestination_AndShowsTheThreeChoices(bool setting, CardDestination start) => Quiet(() =>
    {
        var window = Open(setting);
        NewRun(window);
        Invoke(window, "ShowRewards", new List<RewardOffer> { new(false, new[] { KindWord }, null) }, 0);
        var page = Page<RewardPickPage>(window);
        Assert.Equal(start, page.Destination);
        foreach (var id in new[] { "RewardDest_Collection", "RewardDest_MainDeck", "RewardDest_Treasure" })
            Assert.Contains(Sta.Descendants(page).OfType<FrameworkElement>(), b => AutomationProperties.GetAutomationId(b) == id);
    });

    [Theory]
    [InlineData(CardDestination.Collection, 0, 0)]
    [InlineData(CardDestination.MainDeck, 1, 0)]
    [InlineData(CardDestination.Treasure, 0, 1)]
    public void ChoosingADestination_RoutesTheTakenCard_AndNeverChangesTheSetting(CardDestination dest, int mainCopies, int treasureCopies) => Quiet(() =>
    {
        var window = Open(addWon: true);
        NewRun(window);
        Invoke(window, "ShowRewards", new List<RewardOffer> { new(false, new[] { KindWord }, null) }, 0);
        string button = dest switch { CardDestination.Collection => "RewardDest_Collection", CardDestination.MainDeck => "RewardDest_MainDeck", _ => "RewardDest_Treasure" };
        Press(window, button);
        Press(window, "RewardTake_0");

        var run = window.CurrentRun!;
        Assert.Equal(1 + 1, run.Collection.GetValueOrDefault(KindWord.Id));                           // the collection always keeps a copy (plus the start pack's own Kind Word, U21)
        Assert.Equal(mainCopies, DeckRules.Copies(run.Deck!, KindWord.Id, false));
        Assert.Equal(treasureCopies, DeckRules.Copies(run.Deck!, KindWord.Id, true));
        Assert.True(Settings.Load(_root).AddWonCardsToDeck);                                          // the choice did NOT change the saved setting
    });

    [Fact]
    public void ACardThatDoesNotFitTheChosenPile_StaysInTheCollection_AndThePageSaysWhy() => Quiet(() =>
    {
        var window = Open(addWon: true);
        NewRun(window);
        // Kind Word is off-school for storm: the main deck holds four. Take it four times into the deck.
        for (int i = 0; i < 4; i++)
        {
            Invoke(window, "ShowRewards", new List<RewardOffer> { new(false, new[] { KindWord }, null) }, 0);
            Press(window, "RewardTake_0");
            Page<RunMapPage>(window);
        }
        Assert.Equal(4, DeckRules.Copies(window.CurrentRun!.Deck!, KindWord.Id, false));              // deck full of Kind Word

        // A fifth pick aimed at the main deck cannot fit: the page says why; the card still lands in the collection.
        Invoke(window, "ShowRewards", new List<RewardOffer> { new(false, new[] { KindWord }, null) }, 0);
        var page = Page<RewardPickPage>(window);
        page.ChooseDestination(CardDestination.MainDeck);
        Assert.NotEqual("", page.WhyNote);
        Assert.Contains("collection", page.WhyNote);
        // CONTROL: aimed at the collection, there is no "stays" note (it always fits).
        page.ChooseDestination(CardDestination.Collection);
        Assert.Equal("", page.WhyNote);

        page.ChooseDestination(CardDestination.MainDeck);
        Press(window, "RewardTake_0");
        var run = window.CurrentRun!;
        Assert.Equal(5 + 1, run.Collection.GetValueOrDefault(KindWord.Id));                           // owned five, plus the start pack's own Kind Word (U21)
        Assert.Equal(4, DeckRules.Copies(run.Deck!, KindWord.Id, false));                             // but the deck stays at its limit of four
    });
}
