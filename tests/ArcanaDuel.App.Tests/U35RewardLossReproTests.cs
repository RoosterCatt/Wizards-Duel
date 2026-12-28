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

/// <summary>U35 (user 0.8.4.3): a pick taken several times ended as x1 in the collection. Reproduces the reward loop at the screen layer, taking the SAME
/// repeatable card across a win pick and several level-up picks in one step, and asserts the collection holds one copy per pick.</summary>
public sealed class U35RewardLossReproTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-u35-" + Guid.NewGuid().ToString("N"));
    private static ContentPack Pack => SampleContent.StarterPack;

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    private static void Quiet(Action body) => Sta.Run(() =>
    {
        Sketch.Answer = _ => true;
        try { body(); } finally { Sketch.Answer = null; }
    });

    private MainWindow Open()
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
        var b = Sta.Descendants(page).OfType<FrameworkElement>().Single(x => AutomationProperties.GetAutomationId(x) == id);
        Assert.True(b.IsEnabled, $"{id}: {b.ToolTip}");
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void RunRogue(MainWindow window)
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

    [Fact]
    public void Taking_the_same_card_on_every_pick_of_a_step_owns_one_copy_per_pick() => Quiet(() =>
    {
        var window = Open();
        RunRogue(window);

        // A repeatable Universal card (Kind Word): the same card offered as the win pick AND two level-up picks, all in one step.
        var card = Pack.Spell("life.kind-word");
        int baseKw = window.CurrentRun!.Collection.GetValueOrDefault(card.Id);      // U21: the start pack already holds the run's one Kind Word
        int picks = 3;
        var offers = Enumerable.Range(0, picks)
            .Select(i => new RewardOffer(false, new[] { card }, i == 0 ? (int?)null : 6 + i))
            .ToList();

        Invoke(window, "ShowRewards", offers, 0);
        for (int i = 0; i < picks; i++)
            Press(window, "RewardTake_0");      // take Kind Word on each successive reward page

        var run = window.CurrentRun!;
        Assert.Equal(baseKw + picks, run.Collection.GetValueOrDefault(card.Id));   // one owned copy per pick taken
        // Auto-add is ON by default; Kind Word is off-school (limit 4) so every pick should also land in the deck.
        Assert.Equal(picks, DeckRules.Copies(run.Deck!, card.Id, false));
    });

    [Fact]
    public void Taking_the_same_card_across_several_steps_accumulates_in_collection_and_on_disk() => Quiet(() =>
    {
        var window = Open();
        RunRogue(window);
        var card = Pack.Spell("life.kind-word");
        int baseKw = window.CurrentRun!.Collection.GetValueOrDefault(card.Id);      // U21: the start pack already holds the run's one Kind Word

        for (int step = 1; step <= 3; step++)
        {
            // One win pick of Kind Word; the window's reward loop then FinishStep-saves and returns to the map.
            Invoke(window, "ShowRewards", new List<RewardOffer> { new(false, new[] { card }, null) }, 0);
            Press(window, "RewardTake_0");
            Page<RunMapPage>(window);

            Assert.Equal(baseKw + step, window.CurrentRun!.Collection.GetValueOrDefault(card.Id));
            Assert.True(window.Rogue.TryLoad("Tester", out var saved, out _));
            Assert.Equal(baseKw + step, saved!.Collection.GetValueOrDefault(card.Id));       // the save on disk holds every pick so far
        }
    });

    [Fact]
    public void A_fight_inside_a_run_event_page_grants_picks_on_the_post_fight_run_not_a_stale_field() => Quiet(() =>
    {
        // The path the user flagged hardest: a mystery/dungeon RunEventPage holds its own page.Run while the window field (_run) is the pre-event copy.
        // The window wires page.Finished -> AfterStep, which must set _run from the fight's step BEFORE ShowRewards applies the level-up picks. If the field
        // were left stale, the picks (and the save) would be built on the pre-fight run.
        var window = Open();
        RunRogue(window);

        // Open a mystery node through the real window wiring (EnterNode sets page.Finished -> AfterStep; the window field stays at the pre-event run).
        int baseLevel = window.CurrentRun!.Level;
        var node = new MapNode(99, 0, 0, EventKind.Mystery, baseLevel, Array.Empty<int>());
        Invoke(window, "EnterNode", node);
        var page = Assert.IsType<RunEventPage>(window.Content);
        int baseColl = page.Run.Collection.Values.Sum();

        // A fight ended inside the page: the step is built from page.Run (mirrors PlayRunFight's `() => page.Run` base), carrying three new levels and a run
        // that has advanced three levels. Three levels -> three level-up card picks (no win pack, to keep every page a plain card pick).
        var afterFight = page.Run with { Level = baseLevel + 3 };
        var step = new StepResult(afterFight, RunOver: false, OffersReward: false)
        { LevelsReached = new[] { baseLevel + 1, baseLevel + 2, baseLevel + 3 } };
        typeof(RunEventPage).GetField("_fighting", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(page, true);   // EventFight would set this; the fight itself is synthesized for determinism
        page.FightEnded(step);          // mystery fight -> Finished(step) -> window.AfterStep -> _run = step.Run -> ShowRewards

        // Take the LEFT card on each of the three level-up pick pages.
        int picks = 0;
        while (window.Content is RewardPickPage) { Press(window, "RewardTake_0"); picks++; }
        Page<RunMapPage>(window);
        Assert.Equal(3, picks);

        var run = window.CurrentRun!;
        Assert.Equal(baseLevel + 3, run.Level);                               // the field adopted the post-fight run, not the stale pre-event copy
        Assert.Equal(baseColl + 3, run.Collection.Values.Sum());             // one owned card per pick, none lost before GainCards
        Assert.True(window.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal(baseLevel + 3, saved!.Level);                           // and the save on disk is the post-fight run with every pick
        Assert.Equal(baseColl + 3, saved.Collection.Values.Sum());
    });

    [Fact]
    public void Editing_the_deck_between_reward_steps_does_not_drop_earlier_picks() => Quiet(() =>
    {
        var window = Open();
        RunRogue(window);
        var card = Pack.Spell("life.kind-word");
        int baseKw = window.CurrentRun!.Collection.GetValueOrDefault(card.Id);      // U21: the start pack already holds the run's one Kind Word

        // Step 1: take Kind Word, back to map, save KW=1.
        Invoke(window, "ShowRewards", new List<RewardOffer> { new(false, new[] { card }, null) }, 0);
        Press(window, "RewardTake_0");
        Page<RunMapPage>(window);
        Assert.Equal(baseKw + 1, window.CurrentRun!.Collection.GetValueOrDefault(card.Id));

        // Open the run deck editor and make an edit (the stale-copy suspect: a WithDeck write-back between picks).
        Invoke(window, "ShowRunDeck");
        var editor = Page<DeckEditor>(window);
        var deckCard = Pack.Spells.First(s => s.SchoolId == "ice" && s.GoesInDecks && !s.ItemOnly && s.Level == 1);
        editor.Click(deckCard);
        editor.Click(deckCard);
        Press(window, "Done");          // the editor's Done button: back to the map
        Page<RunMapPage>(window);
        Assert.Equal(baseKw + 1, window.CurrentRun!.Collection.GetValueOrDefault(card.Id));   // the edit kept the earlier pick

        // Step 2: take Kind Word again.
        Invoke(window, "ShowRewards", new List<RewardOffer> { new(false, new[] { card }, null) }, 0);
        Press(window, "RewardTake_0");
        Page<RunMapPage>(window);
        Assert.Equal(baseKw + 2, window.CurrentRun!.Collection.GetValueOrDefault(card.Id));
        Assert.True(window.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Equal(baseKw + 2, saved!.Collection.GetValueOrDefault(card.Id));
    });
}
