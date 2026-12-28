using System.IO;
using System.Reflection;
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

/// <summary>[U37] The real run deck editor marks the tiles of the cards gained since the editor was last left with a star, and leaving it (Done) clears the marks in the run (and in the save written next).
/// The run is the window's own: a win pick goes through <see cref="Runs.GainCards"/>, the editor opens through the Deck tab's wiring. The picture is not checked here (E8 renders it); what is checked
/// is which tiles carry the star. Linux twin: NewCardStarGlTests.</summary>
public sealed class NewCardStarScreenTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wizardsduel-newstar-" + Guid.NewGuid().ToString("N"));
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
        Page<RewardPickPage>(window).ChooseDestination(CardDestination.Collection);      // the start pack: gained like any win pick
        Press(window, "RewardTakeAll");
        Page<RunMapPage>(window);
    }

    private static object? Invoke(MainWindow window, string name, params object?[] args) =>
        window.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, args);

    /// <summary>Opens the run's deck editor the way the Deck tab does, laid out tall enough that every tile is on the sheet.</summary>
    private static DeckEditor OpenEditor(MainWindow window)
    {
        Invoke(window, "ShowRunDeck");
        var editor = Page<DeckEditor>(window);
        Sta.Layout(editor, 1280, 8000);
        return editor;
    }

    private static string[] StarredFamilies(DeckEditor editor)
    {
        // A page of the new look is fitted to the window, so not every card is in view: those in view carry the star they should, and that is asked of all.
        Assert.NotEmpty(editor.Browser.Live);
        Assert.All(editor.Browser.Live.Where(l => editor.Browser.IsStarred(l.Spell)), l => Assert.True(editor.Browser.StarOf!(l.Spell)));
        if (ArcanaDuel.Art.NewLook.On)
        {
            var shown = editor.Browser.Shown.Where(editor.Browser.StarOf!).ToArray();
            if (shown.Length > 0)
            {
                editor.Browser.ShowSchools(shown[0].SchoolId);
                Sta.Layout(editor, 1280, 720);
                Assert.Contains(editor.Browser.Live, l => editor.Browser.IsStarred(l.Spell));          // and one is really drawn
            }
            return shown.Select(s => s.Family).Distinct().Order().ToArray();
        }
        return editor.Browser.Live.Where(l => editor.Browser.IsStarred(l.Spell)).Select(l => l.Spell.Family).Distinct().Order().ToArray();
    }

    private static string[] FamiliesOf(IEnumerable<string> ids) => ids.Select(id => Pack.Spell(id).Family).Distinct().Order().ToArray();

    private static void Gain(MainWindow window, Spell card)
    {
        Invoke(window, "ShowRewards", new List<RewardOffer> { new(false, new[] { card }, null) }, 0);
        Press(window, "RewardTake_0");
        Page<RunMapPage>(window);
    }

    [Fact]
    public void The_tiles_of_the_cards_gained_since_the_editor_was_left_carry_a_star_and_leaving_clears_them() => Quiet(() =>
    {
        var window = Open();
        RunRogue(window);

        // First open: the start pack was gained since the editor was last left, so exactly its families are starred (and the editor shows other tiles too).
        var start = window.CurrentRun!.NewCardIds;
        Assert.NotEmpty(start);
        var editor = OpenEditor(window);
        Assert.Equal(FamiliesOf(start), StarredFamilies(editor));
        Assert.True(editor.Browser.Live.Count() > StarredFamilies(editor).Length || editor.Browser.Live.All(l => editor.Browser.IsStarred(l.Spell)));

        // Leaving the editor (Done) clears the list in the run; the save written next has none; the next open has no star at all.
        Press(window, "Done");
        Page<RunMapPage>(window);
        Assert.Empty(window.CurrentRun!.NewCardIds);
        Invoke(window, "SaveRun");
        Assert.True(window.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Empty(saved!.NewCardIds);
        editor = OpenEditor(window);
        Assert.NotEmpty(editor.Browser.Live);
        Assert.Empty(StarredFamilies(editor));
        Press(window, "Done");
        Page<RunMapPage>(window);

        // A card gained after the close is starred on the next open, and only it: the other tiles are not.
        var owned = window.CurrentRun!.Collection;
        var gained = Pack.Spells.First(s => s.GoesInDecks && !s.ItemOnly && s.Version is null && s.Level == 1 && !owned.ContainsKey(s.Id));
        Gain(window, gained);
        Assert.Equal(new[] { gained.Id }, window.CurrentRun!.NewCardIds);
        editor = OpenEditor(window);
        Assert.Equal(new[] { gained.Family }, StarredFamilies(editor));
        Assert.True(editor.Browser.Live.Count() > 1);                                        // CONTROL: there are tiles without a star beside it
        Press(window, "Done");
        Page<RunMapPage>(window);
        Assert.Empty(window.CurrentRun!.NewCardIds);
    });
}
