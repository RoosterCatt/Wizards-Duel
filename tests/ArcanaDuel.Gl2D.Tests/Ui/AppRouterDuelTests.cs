using System.Diagnostics;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Round 4: the router plays the whole spine, title to the end screen, with the duel against the computer in the middle; and the program's <c>--autoplay</c> and <c>--shot</c>.</summary>
[Collection("GlSounds")]
public class AppRouterDuelTests : IDisposable
{
    private const int W = 1280, H = 720;
    private const double StepMs = 17;
    private readonly ITestOutputHelper output;
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wd-r4-" + Guid.NewGuid().ToString("N"));

    public AppRouterDuelTests(ITestOutputHelper output) => this.output = output;

    public void Dispose()
    {
        Sketch.Answer = null;
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (IOException) { }
    }

    private static DuelChoices Pve(int seed) => new() { Seed = seed, Format = DuelFormat.PvE, SideSize = 1 };

    /// <summary>A router with somebody signed in, on the start screen, whose duel screens run on a clock of hand and at the given speed.</summary>
    private (AppRouter Router, Func<DateTime> Now, Action Advance) Signed(PlaySpeed speed = PlaySpeed.Instant)
    {
        var store = new PlayerStore(Path.Combine(folder, "players"));
        new Settings { LastPlayer = store.SignIn("Morgana", out _)!.Name, Speed = speed }.Save(folder);
        var now = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var router = new AppRouter(folder, title: false) { DuelClock = () => now };
        router.Host.Layout(W, H);
        return (router, () => now, () => now = now.AddMilliseconds(StepMs));
    }

    /// <summary>One frame: the clock goes on, the host is ticked (the duel screen's pump with it).</summary>
    private static void Frame(AppRouter router, Action advance)
    {
        advance();
        router.Tick(StepMs / 1000);
        if (router.Current is DuelScreen) router.Host.Layout(W, H);         // a screen on the host takes the keys and its timer is ticked once laid out
    }

    /// <summary>The player's commands: cast what can be paid (the dearest first) at the first target, else pass; the same as the rig of the screen tests.</summary>
    private static void CommandDriver(AppRouter router)
    {
        if (router.Current is not DuelScreen { InputShown: true } || router.Session is not { IsChoosing: true } session) return;
        var view = session.View;
        foreach (var card in view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant).OrderByDescending(c => c.Spell.PipCost))
        {
            var options = Targeting.For(view, card);
            Seat? target = options.NeedsChoice ? options.Choices.Cast<Seat?>().FirstOrDefault() : null;
            if (options.NeedsChoice && target is null) continue;
            if (WhyNot.Cast(view, card.Id, true) is not null) continue;
            if ((options.Several && options.Choices.Count > 1 ? session.CastOn(card.Id, new[] { options.Choices[0] }) : session.Cast(card.Id, target)).Accepted) { Confirm(session); return; }
        }
        session.Pass();
        Confirm(session);
    }

    /// <summary>U32 (update 0.8.4.3): a team battle has no Confirm step — a single-player pick commits at once, so there is nothing for a driver to
    /// confirm. Kept as a no-op at the old call sites so the driving flow reads unchanged.</summary>
    private static void Confirm(DuelSession session) { }

    /// <summary>Plays until the end screen is up (false when it was not within the wall seconds).</summary>
    private static bool PlayToEnd(AppRouter router, Action advance, double seconds = 90)
    {
        var wall = Stopwatch.StartNew();
        while (router.CurrentRoute != AppRouter.Route.End)
        {
            if (wall.Elapsed.TotalSeconds > seconds || router.CurrentRoute != AppRouter.Route.Duel) return false;
            CommandDriver(router);
            Frame(router, advance);
        }
        return true;
    }

    private static T? Find<T>(Element e, Func<T, bool>? where = null) where T : Element
    {
        if (e is T t && (where is null || where(t))) return t;
        foreach (var c in e.VisualChildren)
            if (Find(c, where) is { } hit) return hit;
        return null;
    }

    private static void ClickButton(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var b = Find<ActionButton>(router.Root, x => x.Text == text) ?? throw new InvalidOperationException($"no board '{text}' on {router.CurrentRoute}");
        var r = HoverTip.OnScreen(b);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    // ---------------------------------------------------------------- the whole spine

    [Fact]
    public void Start_screen_to_a_whole_duel_to_the_end_screen()
    {
        var (router, _, advance) = Signed();
        Assert.Equal(AppRouter.Route.Start, router.CurrentRoute);
        router.StartDuel(Pve(21));
        Assert.Equal(AppRouter.Route.Duel, router.CurrentRoute);
        Assert.IsType<DuelScreen>(router.Current);
        Assert.NotNull(router.Session);
        Assert.Equal(21, router.Session!.Seed);

        Assert.True(PlayToEnd(router, advance), "the duel did not reach its end screen");
        Assert.Null(router.Current as DuelScreen);                           // the duel screen is gone ...
        var end = Assert.IsType<EndScreen>(router.End);                      // ... the end screen is up, with the circle behind it
        Assert.NotNull(end.Scene);
        Assert.Contains(end.Headline, new[] { "You win!", "You lost", "The duel is a draw" });
        Assert.Contains("rounds", string.Join(" ", end.Lines));
        output.WriteLine($"seed 21 -> {end.Headline}; {string.Join(" / ", end.Lines)}");

        // The end screen is on the host and draws.
        router.Host.Layout(W, H);
        Assert.True(end.RenderBounds.Width > 1000);
        Assert.True(end.PlayAgainButton.RenderBounds.Width > 50);
    }

    [Fact]
    public void The_same_seed_ends_the_same_way_every_time()
    {
        string Play()
        {
            var (router, _, advance) = Signed();
            router.StartDuel(Pve(21));
            Assert.True(PlayToEnd(router, advance));
            string told = $"{router.End!.Headline}|{string.Join("|", router.End.Lines)}";
            router.GoToMenu();
            return told;
        }
        string first = Play();
        Directory.Delete(folder, true);
        Assert.Equal(first, Play());
        output.WriteLine(first);
    }

    [Fact]
    public void The_end_screen_buttons_go_where_WPF_goes()
    {
        var (router, _, advance) = Signed();
        router.StartDuel(Pve(5));
        Assert.True(PlayToEnd(router, advance));

        ClickButton(router, "Play again");                                   // the same choices, a new duel
        Assert.Equal(AppRouter.Route.Duel, router.CurrentRoute);
        Assert.Equal(5, router.Session!.Seed);
        Assert.True(PlayToEnd(router, advance));

        ClickButton(router, "Change wizards");
        Assert.Equal(AppRouter.Route.Start, router.CurrentRoute);
        Assert.Null(router.End);

        router.StartDuel(Pve(5));
        Assert.True(PlayToEnd(router, advance));
        ClickButton(router, "Menu");                                         // the Menu board: the main screen
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);

        router.StartDuel(Pve(5));
        Assert.True(PlayToEnd(router, advance));
        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));      // Esc does the same
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);
    }

    [Fact]
    public void The_menu_in_a_duel_asks_first_and_fleeing_ends_it_as_lost()
    {
        var (router, _, advance) = Signed(PlaySpeed.Normal);
        router.StartDuel(Pve(21));
        var screen = Assert.IsType<DuelScreen>(router.Current);
        var session = router.Session!;
        for (int i = 0; i < 30; i++) Frame(router, advance);

        string? asked = null;
        Sketch.Answer = text => { asked = text; return false; };            // Stay
        router.GoToMenu();
        Assert.Equal("Go to the menu? You flee this duel, so it counts as lost.", asked);
        Assert.Equal(AppRouter.Route.Duel, router.CurrentRoute);
        Assert.False(screen.Paused);                                         // paused while asked, going on after Stay

        asked = null;
        Sketch.Answer = text => { asked = text; return true; };             // Flee
        router.GoToMenu();
        Assert.NotNull(asked);
        Assert.Equal(AppRouter.Route.Title, router.CurrentRoute);
        Assert.Null(router.Session);                                         // the session is let go of
        Assert.True(session.Error is null);
    }

    [Fact]
    public void Changing_the_speed_in_the_duel_is_remembered()
    {
        var (router, _, advance) = Signed(PlaySpeed.Normal);
        router.StartDuel(Pve(21));
        for (int i = 0; i < 5; i++) Frame(router, advance);
        ClickButton(router, "Fast");
        Assert.Equal(PlaySpeed.Fast, router.Settings.Speed);
        Assert.Equal(PlaySpeed.Fast, Settings.Load(folder).Speed);
    }

    // ---------------------------------------------------------------- the program: --autoplay and --shot

    private static (int Exit, string Out) Run(params string[] args)
    {
        var old = Console.Out;
        var text = new StringWriter();
        Console.SetOut(text);
        var look = (ArcanaDuel.Art.NewLook.On, ArcanaDuel.Art.NewLook.Wait);
        try { return (Program.Main(args), text.ToString()); }
        finally { Console.SetOut(old); (ArcanaDuel.Art.NewLook.On, ArcanaDuel.Art.NewLook.Wait) = look; }
    }

    [Fact]
    public void Autoplay_plays_a_whole_duel_with_no_window_and_the_same_seed_gives_the_same_line()
    {
        var (exit, line) = Run("--autoplay", "21");
        output.WriteLine(line);
        Assert.Equal(0, exit);
        Assert.Equal($"Duel over after 10 rounds (seed 21): the other side won.{Environment.NewLine}", line);
        Assert.Equal(line, Run("--autoplay", "21").Out);                      // deterministic

        var (exit2, line2) = Run("--autoplay");                               // no seed: a duel of its own seed, it still ends
        Assert.Equal(0, exit2);
        Assert.StartsWith("Duel over after ", line2);
    }

    /// <summary>One size at a time: all three together came to the 5 minutes a test may take (tests/hang.runsettings).</summary>
    [Theory]
    [InlineData(0), InlineData(1), InlineData(2)]
    public void Shot_writes_every_duel_state_and_the_end_screen_at_the_three_sizes(int which)
    {
        Assert.Equal(3, DuelShots.Sizes.Length);
        var (w, h) = DuelShots.Sizes[which];
        string target = Path.Combine(folder, "shots");
        var was = ArcanaDuel.App.Ui.ShotStates.Only;
        var (exit, said) = (-1, "");
        try { (exit, said) = Run("--shot", target, "--old-look", "--only", $"_{w}x{h}$"); }      // the new look has to paint every page and takes minutes
        finally { ArcanaDuel.App.Ui.ShotStates.Only = was; }
        output.WriteLine(said);
        Assert.Equal(0, exit);
        Assert.Contains(target, said);

        var duel = DuelShots.Names().ToArray();
        Assert.Equal(28, duel.Length);                                        // 13 crafted states + the end screen + the C3 pictures (the vote on one speed for all, report, held pick, speed vote — U32: the single held-pick picture, Take back only) + the three C5 ones (Myth minions, pets 4v4 and 8v8) + a run's fight of arc 2 and one of arc 5 (task 5.2) + the Moon Hamster with two wizards as creatures, him in a costume, the queen with a form (task 5.4)
        var names = duel.Concat(PageShots.Names).ToArray();                   // Phase D: --shot also writes the page states
        var expected = names.Select(n => $"{n}_{w}x{h}.png").Order().ToArray();
        var written = Directory.GetFiles(target).Select(Path.GetFileName).Order().ToArray();
        Assert.Equal(expected, written!);

        foreach (string file in Directory.GetFiles(target))
        {
            byte[] png = File.ReadAllBytes(file);
            Assert.True(png.Length > 2000, $"{Path.GetFileName(file)} is {png.Length} bytes");
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);       // a PNG
            string size = Path.GetFileNameWithoutExtension(file).Split('_')[^1];                            // the PNG header says the size the name says
            Assert.Equal(size, $"{png[16] << 24 | png[17] << 16 | png[18] << 8 | png[19]}x{png[20] << 24 | png[21] << 16 | png[22] << 8 | png[23]}");
        }
        Assert.NotEqual(File.ReadAllBytes(Path.Combine(target, $"start-of-duel-1v1_{w}x{h}.png")), File.ReadAllBytes(Path.Combine(target, $"three-v-three_{w}x{h}.png")));
    }

    [Fact]
    public void Shot_without_a_folder_says_how_to_use_it()
    {
        var old = Console.Error;
        var text = new StringWriter();
        Console.SetError(text);
        var look = (ArcanaDuel.Art.NewLook.On, ArcanaDuel.Art.NewLook.Wait);
        try { Assert.Equal(64, Program.Main(new[] { "--shot" })); }
        finally { Console.SetError(old); (ArcanaDuel.Art.NewLook.On, ArcanaDuel.Art.NewLook.Wait) = look; }
        Assert.Contains("Usage: WizardsDuelGL --shot <folder>", text.ToString());
    }

    [Fact]
    public void The_shot_pictures_are_not_empty_felt()
    {
        var rgba = DuelShots.Render(DuelShots.Snapshot(ShotStates.Fresh1v1()), 640, 360);
        Assert.Equal(640 * 360 * 4, rgba.Length);
        var felt = (R: rgba[0], G: rgba[1], B: rgba[2]);
        int marks = 0;
        for (int i = 0; i < rgba.Length; i += 4)
            if (Math.Abs(rgba[i] - felt.R) + Math.Abs(rgba[i + 1] - felt.G) + Math.Abs(rgba[i + 2] - felt.B) > 40) marks++;
        output.WriteLine($"{marks} of {rgba.Length / 4} pixels are not felt");
        Assert.True(marks > 20000);
    }
}
