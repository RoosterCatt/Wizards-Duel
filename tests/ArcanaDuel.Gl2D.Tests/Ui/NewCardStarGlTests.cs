using System.Reflection;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>[U37] The Linux twin of the WPF <c>NewCardStarScreenTests</c>: the real run deck editor marks the tiles of the cards gained since the editor was last left with a star, and leaving it (Done)
/// clears the marks in the run (and in the save written next). The run is the router's own: a win pick goes through <c>Runs.GainCards</c>, the editor opens through the Deck tab's wiring. The picture is
/// not checked here (E8 renders it); what is checked is which tiles carry the star. Serial with the other router tests (their folders and the speaker).</summary>
[Collection("GlSounds")]
public sealed class NewCardStarGlTests : IDisposable
{
    private const int W = 1280, H = 720, Tall = 2400;
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-newstar-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    private static void Click(UiHost host, Element e)
    {
        host.Layout(W, H);
        var r = HoverTip.OnScreen(e);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static List<T> All<T>(Element e) where T : Element
    {
        var found = new List<T>();
        void Walk(Element x) { if (x is T t) found.Add(t); foreach (var c in x.VisualChildren) Walk(c); }
        Walk(e);
        return found;
    }

    private AppRouter Router()
    {
        string at = Path.Combine(_root, "here");
        new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn("Tester", out _)!.Name }.Save(at);
        var router = new AppRouter(at, title: true) { HostPort = 0, NewRunSeed = () => 11 };
        router.Host.Layout(W, H);
        _routers.Add(router);
        return router;
    }

    private static void ClickButton(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var b = All<ActionButton>(router.Root).First(x => x.Text == text);
        Assert.True(b.IsEnabled, $"{text}: {b.ToolTip}");
        Click(router.Host, b);
    }

    private static T Expect<T>(AppRouter router, AppRouter.Route route) where T : ScreenPage
    {
        router.Host.Layout(W, H);
        Assert.Equal(route, router.CurrentRoute);
        return Assert.IsType<T>(router.Current);
    }

    private static void NewRun(AppRouter router)
    {
        ClickButton(router, "Play");
        var modes = Expect<ModesPage>(router, AppRouter.Route.Modes);
        modes.ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        router.Host.Layout(W, H);
        ClickButton(router, modes.GoButton.Text);
        Expect<RunStartPage>(router, AppRouter.Route.RunStart).ChooseSchool("storm");
        ClickButton(router, "Start the run");
        ClickButton(router, "Collection only");              // the start pack: gained like any win pick
        ClickButton(router, "Take them all");
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
    }

    private static object? Invoke(AppRouter router, string name, params object?[] args) =>
        router.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(router, args);

    private static void Gain(AppRouter router, Spell card)
    {
        Invoke(router, "ShowRewards", new List<RewardOffer> { new(false, new[] { card }, null) }, 0);
        var page = Expect<RewardPickPage>(router, AppRouter.Route.RunReward);
        Click(router.Host, page.TakeButtons[0]);
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
    }

    /// <summary>Opens the run's deck editor the way the Deck tab does and draws it on a sheet tall enough that every tile is on it.</summary>
    private static DeckEditor OpenEditor(AppRouter router)
    {
        Invoke(router, "ShowRunDeck");
        var editor = Expect<DeckEditor>(router, AppRouter.Route.DeckEditor);
        Draw2DSurface.RenderRgba(W, Tall, c => { router.Host.Layout(W, Tall); router.Host.Render(c); });
        return editor;
    }

    /// <summary>Goes through the whole list: the page of the new look has not the room to show every tile at once, however high the window.</summary>
    private static string[] StarredFamilies(DeckEditor editor)
    {
        var found = new HashSet<string>();
        editor.Browser.ScrollBy(-editor.Browser.Offset);
        for (double before = -1; editor.Browser.Offset > before; editor.Browser.ScrollBy(200))
        {
            before = editor.Browser.Offset;
            foreach (var (spell, _) in editor.Browser.Live) if (editor.Browser.IsStarred(spell)) found.Add(spell.Family);
        }
        editor.Browser.ScrollBy(-editor.Browser.Offset);
        return found.Order().ToArray();
    }

    private static string[] FamiliesOf(IEnumerable<string> ids) => ids.Select(id => Pack.Spell(id).Family).Distinct().Order().ToArray();

    private static void Leave(AppRouter router, DeckEditor editor)
    {
        Click(router.Host, editor.DoneButton);
        Expect<RunMapPage>(router, AppRouter.Route.RunMap);
    }

    [Fact]
    public void The_tiles_of_the_cards_gained_since_the_editor_was_left_carry_a_star_and_leaving_clears_them()
    {
        Sketch.Answer = _ => true;
        var router = Router();
        NewRun(router);

        // First open: the start pack was gained since the editor was last left, so exactly its families are starred (and the editor shows other tiles too).
        var start = router.CurrentRun!.NewCardIds;
        Assert.NotEmpty(start);
        var editor = OpenEditor(router);
        Assert.Equal(FamiliesOf(start), StarredFamilies(editor));
        Assert.NotEmpty(editor.Browser.Live);

        // Leaving the editor (Done) clears the list in the run; the save written next has none; the next open has no star at all.
        Leave(router, editor);
        Assert.Empty(router.CurrentRun!.NewCardIds);
        Invoke(router, "SaveRun");
        Assert.True(router.Rogue.TryLoad("Tester", out var saved, out _));
        Assert.Empty(saved!.NewCardIds);
        editor = OpenEditor(router);
        Assert.NotEmpty(editor.Browser.Live);
        Assert.Empty(StarredFamilies(editor));
        Leave(router, editor);

        // A card gained after the close is starred on the next open, and only it: the other tiles are not.
        var owned = router.CurrentRun!.Collection;
        var gained = Pack.Spells.First(s => s.GoesInDecks && !s.ItemOnly && s.Version is null && s.Level == 1 && !owned.ContainsKey(s.Id));
        Gain(router, gained);
        Assert.Equal(new[] { gained.Id }, router.CurrentRun!.NewCardIds);
        editor = OpenEditor(router);
        Assert.Equal(new[] { gained.Family }, StarredFamilies(editor));
        Assert.True(editor.Browser.Live.Count() > 1);                                        // CONTROL: there are tiles without a star beside it
        Leave(router, editor);
        Assert.Empty(router.CurrentRun!.NewCardIds);
    }
}
