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

/// <summary>P1 note 7 (user 2026-12-09), the WPF screens: the setting "Add won cards to my deck" (ON by default) in the backpack's Settings tab, saved with the settings, and honoured by the window
/// where a won card is taken (a reward pick) and by the bazaar. The rules (limits, where a card lands) are Play's <c>WonCardsToDeckTests</c>; here the switch is there, it is saved, and the real window
/// reads it. Every window has a folder of its own under the temp folder; no real window is shown.</summary>
public sealed class WonCardsToDeckScreenTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-wondeck-" + Guid.NewGuid().ToString("N"));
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

    private static void Tap(UIElement element) =>
        Sta.Tap(element, MouseButton.Left);

    private static FrameworkElement ById(FrameworkElement page, string id) =>
        Sta.Descendants(page).OfType<FrameworkElement>().Single(e => AutomationProperties.GetAutomationId(e) == id);

    private static void TapId(FrameworkElement page, string id) { Sta.Layout(page, 1280, 720); Tap(ById(page, id)); }

    private static void Click(FrameworkElement page, string id)
    {
        var b = Sta.Descendants(page).OfType<FrameworkElement>().Single(x => AutomationProperties.GetAutomationId(x) == id);
        Assert.True(b.IsEnabled, $"{id}: {b.ToolTip}");
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private MainWindow Open(bool? addWon = null)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        if (!File.Exists(Path.Combine(_root, Settings.FileName)))
            (addWon is { } w ? new Settings { Speed = PlaySpeed.Instant, AddWonCardsToDeck = w } : new Settings { Speed = PlaySpeed.Instant }).Save(_root);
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
        if (window.Content is SignInPage)
        {
            Sta.Descendants(Page<SignInPage>(window)).OfType<TextBox>().Single().Text = "Tester";
            Press(window, "SignIn");
        }
        Press(window, "Menu");
        Press(window, "TitlePlay");
        Page<ModesPage>(window).Select(GameModes.Roguelike);
        Press(window, "ModesGo");
        if (window.Content is RunStartPage)                                                                   // a saved run of this folder is taken up instead
        {
            Page<RunStartPage>(window).ChooseSchool("ice");
            Press(window, "RunStart");
            // U21: a new run opens with its start pack; it goes where the setting says (a place picked here would be remembered).
            Press(window, "RewardTakeAll");
        }
        return Page<RunMapPage>(window);
    }

    private static T Private<T>(object window, string name, params object?[] args) =>
        (T)window.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, args)!;

    private static void SetRun(MainWindow window, Func<Run, Run> change)
    {
        var field = typeof(MainWindow).GetField("_run", BindingFlags.Instance | BindingFlags.NonPublic)!;
        field.SetValue(window, change((Run)field.GetValue(window)!));
    }

    /// <summary>An ice card the new run's deck has no copy of, at or below level 1.</summary>
    private static Spell Fresh(Run run) =>
        Pack.Spells.First(s => s.SchoolId == "ice" && s.GoesInDecks && !s.ItemOnly && s.Level is >= 1 and <= 1 && DeckRules.FamilyCopies(run.Deck!, s.Family, false) == 0);

    // ---- the Settings tab ----

    [Fact]
    public void BackpackSettings_HasTheSwitch_OnByDefault_AndEachButtonSaysWhatWasChosen()
    {
        Quiet(() =>
        {
            var popup = new BackpackPopup(Runs.New(5, "fire", 1, Pack), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack);
            Sta.Layout(popup, 1280, 720);
            Assert.Contains("Add won cards to my deck", string.Join("|", Sta.Words(popup)));
            Assert.True(popup.AddWonToDeck);                                                                   // ON by default
            var chosen = new List<bool>();
            popup.AddWonChosen += chosen.Add;
            TapId(popup, "BackpackAddWon_Off");
            Assert.Equal(new[] { false }, chosen);
            Assert.False(popup.AddWonToDeck);
            TapId(popup, "BackpackAddWon_On");
            Assert.Equal(new[] { false, true }, chosen);
            Assert.True(popup.AddWonToDeck);

            // CONTROL: a popup made with the setting off shows it off (the buttons follow the value, they are not always "On").
            var off = new BackpackPopup(Runs.New(5, "fire", 1, Pack), PlaySpeed.Normal, BackpackPopup.Tab.Settings, Pack, addWonToDeck: false);
            Sta.Layout(off, 1280, 720);
            Assert.False(off.AddWonToDeck);
        });
    }

    [Fact]
    public void TheSwitch_IsSavedWithTheSettings_AndTheNextWindowStartsWithIt()
    {
        Quiet(() =>
        {
            var window = Open();
            var map = NewRun(window);
            Assert.True(Settings.Load(_root).AddWonCardsToDeck);                                               // CONTROL: on before the tap
            map.OpenBackpack(BackpackPopup.Tab.Settings);
            TapId(map, "BackpackAddWon_Off");
            Assert.False(Settings.Load(_root).AddWonCardsToDeck);                                              // saved with the other settings at once

            var again = Open();                                                                                // a new window reads it back
            var map2 = NewRun(again);
            map2.OpenBackpack(BackpackPopup.Tab.Settings);
            Sta.Layout(map2, 1280, 720);
            Assert.False(map2.Popup!.AddWonToDeck);
        });
    }

    // ---- the window honours it ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARewardPick_GoesToTheDeckWhenItIsOn_AndToTheCollectionOnlyWhenItIsOff(bool on)
    {
        Quiet(() =>
        {
            var window = Open(addWon: on);
            NewRun(window);
            var card = Fresh(window.CurrentRun!);
            int before = DeckRules.Count(window.CurrentRun!.Deck!, false), held = window.CurrentRun!.Collection.GetValueOrDefault(card.Id, DeckRules.Copies(window.CurrentRun!.Deck!, card.Id, false) + DeckRules.Copies(window.CurrentRun!.Deck!, card.Id, true));

            Private<object?>(window, "ShowRewards", new[] { new RewardOffer(false, new[] { card }, null) }.ToList(), 0);      // the pick the window shows after a win
            Press(window, "RewardTake_0");

            var run = window.CurrentRun!;
            Assert.Equal(held + 1, run.Collection[card.Id]);                                                          // owned either way
            Assert.Equal(on ? 1 : 0, DeckRules.Copies(run.Deck!, card.Id, false));                              // CONTROL: flipping the setting flips where it lands
            Assert.Equal(before + (on ? 1 : 0), DeckRules.Count(run.Deck!, false));
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADungeonPrize_FollowsTheSetting(bool on)
    {
        Quiet(() =>
        {
            var run = Runs.New(3, "fire", 1, Pack) with { Level = 12 };
            int before = DeckRules.Count(run.Deck!, false);
            var page = new RunEventPage(run, new MapNode(40, 5, 2, EventKind.Dungeon, 12, Array.Empty<int>()), Pack) { AddWonCardsToDeck = on };
            page.FightWanted += (_, _) => { };
            StepResult? step = null;
            page.Finished += s => step = s;
            for (int fight = 0; fight < 3; fight++)
            {
                Sta.Layout(page, 1280, 720);
                Click(page, "EventFight");
                page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
            }
            Sta.Layout(page, 1280, 720);
            var gear = page.Prize!.GearPicks;
            for (int k = 0; k < gear.Count; k++) { Click(page, $"DungeonGear_{k}_{gear[k][0]}"); Sta.Layout(page, 1280, 720); }
            Click(page, $"DungeonPack_{page.Prize.Packs[0].Kind}");
            Sta.Layout(page, 1280, 720);
            Click(page, "EventTakePrize");
            var after = step!.Run;
            Assert.True(after.Collection.Values.Sum() >= 1);                                                   // the prize cards are owned either way
            Assert.Equal(on, DeckRules.Count(after.Deck!, false) > before);                                    // CONTROL: flipping the setting flips whether any went into the deck
            if (!on) Assert.Equal(before, DeckRules.Count(after.Deck!, false));
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABazaarBuy_FollowsTheSetting(bool on)
    {
        Quiet(() =>
        {
            var window = Open(addWon: on);
            NewRun(window);
            SetRun(window, r => r with { Gold = 100000 });
            var node = new MapNode(40, 5, 2, EventKind.Bazaar, 1, Array.Empty<int>());
            Private<object?>(window, "EnterNode", node);
            var page = Page<RunEventPage>(window);
            var offer = Bazaar.Stock(window.CurrentRun!, node, Pack).Spells.First(o => DeckRules.WhyNotAdd(window.CurrentRun!.Deck!, o.Spell, false, RunGear.Limits(window.CurrentRun!, Pack)) is null);
            int index = Bazaar.Stock(window.CurrentRun!, node, Pack).Spells.ToList().FindIndex(o => o.Spell.Id == offer.Spell.Id);
            int had = DeckRules.Copies(page.Run.Deck!, offer.Spell.Id, false);

            page.Buy(index);

            Assert.True(page.Run.Collection[offer.Spell.Id] >= 1);                                             // owned either way
            Assert.Equal(had + (on ? 1 : 0), DeckRules.Copies(page.Run.Deck!, offer.Spell.Id, false));
        });
    }

    // ---- the place picked last ----

    [Fact]
    public void ThePlaceOfTheCards_StaysAsPicked_OnTheNextPages_AndInTheNextWindow_UntilTheSwitchIsUsed()
    {
        Quiet(() =>
        {
            var window = Open();
            NewRun(window);
            RewardPickPage Offer()
            {
                Private<object?>(window, "ShowRewards", new[] { new RewardOffer(false, new[] { Fresh(window.CurrentRun!) }, null) }.ToList(), 0);
                return Page<RewardPickPage>(window);
            }
            Assert.Equal(CardDestination.MainDeck, Offer().Destination);                                        // CONTROL: as the switch says, while nothing was picked
            Press(window, "RewardDest_Treasure");
            Press(window, "RewardTake_0");
            Assert.Equal(CardDestination.Treasure, Offer().Destination);
            Assert.Equal(CardDestination.Treasure, Settings.Load(_root).LastCardPlace);
            Assert.True(Settings.Load(_root).AddWonCardsToDeck);                                               // the switch is another setting: what is bought still goes by it

            // The combine board and a dungeon's prize of a room start there too, and a pick there counts as well.
            Private<object?>(window, "EnterNode", new MapNode(40, 5, 2, EventKind.Campfire, 12, Array.Empty<int>()));
            var room = Page<RunEventPage>(window);
            Assert.Equal((CardDestination.Treasure, CardDestination.Treasure), (room.CombineDestination, room.PrizeDestination));
            room.ChooseCombineDestination(CardDestination.Collection);
            Assert.Equal(CardDestination.Collection, Offer().Destination);

            var again = Open();
            var map = NewRun(again);
            Assert.Equal(CardDestination.Collection, Settings.Load(_root).CardPlace);
            map.OpenBackpack(BackpackPopup.Tab.Settings);
            TapId(map, "BackpackAddWon_Off");
            TapId(map, "BackpackAddWon_On");
            Assert.Null(Settings.Load(_root).LastCardPlace);
            Assert.Equal(CardDestination.MainDeck, Settings.Load(_root).CardPlace);
        });
    }
}
