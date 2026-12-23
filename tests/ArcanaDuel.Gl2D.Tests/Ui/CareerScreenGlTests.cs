using System.Diagnostics;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Career mode in the Linux window: slots, the world with its keys and mouse, a whole fight, the bazaar and the deck editor.</summary>
[Collection("GlSounds")]
public sealed class CareerScreenGlTests : IDisposable
{
    private const int W = 1280, H = 720;
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wd-career-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();
    private DateTime _now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }

    private AppRouter Router()
    {
        Sketch.Answer = _ => true;
        if (!Directory.Exists(_root)) new Settings { Speed = PlaySpeed.Instant, LastPlayer = new PlayerStore(Path.Combine(_root, "players")).SignIn("Tester", out _)!.Name }.Save(_root);
        var router = new AppRouter(_root, title: true) { DuelClock = () => _now, HostPort = 0, NewRunSeed = () => 11 };
        router.Host.Layout(W, H);
        _routers.Add(router);
        return router;
    }

    private static T Find<T>(Element e, Func<T, bool>? where = null) where T : Element => Look(e, where) ?? throw new InvalidOperationException("no " + typeof(T).Name);

    private static T? Look<T>(Element e, Func<T, bool>? where) where T : Element
    {
        if (e is T t && (where is null || where(t))) return t;
        foreach (var c in e.VisualChildren)
            if (Look(c, where) is { } hit) return hit;
        return null;
    }

    private static void Click(AppRouter router, string text)
    {
        router.Host.Layout(W, H);
        var r = HoverTip.OnScreen(Find<ActionButton>(router.Root, b => b.Text == text));
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        router.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static CareerHome Home(AppRouter router)
    {
        Click(router, "Play");
        Assert.IsType<ModesPage>(router.Current).Select(GameModes.Career);
        Click(router, "Go");
        Assert.Equal(AppRouter.Route.Careers, router.CurrentRoute);
        return Assert.IsType<CareerHomePage>(router.Current).Home;
    }

    private static CareerScreen World(AppRouter router)
    {
        router.Host.Layout(W, H);
        return Assert.IsType<CareerScreen>(router.Current);
    }

    /// <summary>One picture of the window: a page takes the keys when it is first drawn.</summary>
    private static void Draw(AppRouter router) => Draw2DSurface.RenderRgba(W, H, router.Render);

    private static CareerScreen Start(AppRouter router, string school)
    {
        CareerShots.After(Home(router), "New_1", "School_" + school, "NewStart");
        return World(router);
    }

    [Fact]
    public void TheKeysWalk_AndLettingGoStops()
    {
        var router = Router();
        var world = Start(router, "storm");
        Draw(router);
        double from = world.World.Game.Walker.X;
        router.Dispatch(new WindowEvent(WindowEventKind.KeyDown, 0, 0, Key: Key.D));
        for (int i = 0; i < 20; i++) router.Tick(.05);
        double there = world.World.Game.Walker.X;
        Assert.True(there > from + 100, $"{from} to {there}");
        router.Dispatch(new WindowEvent(WindowEventKind.KeyUp, 0, 0, Key: Key.D));
        for (int i = 0; i < 20; i++) router.Tick(.05);
        Assert.InRange(world.World.Game.Walker.X, there - 1, there + 60);
        router.SaveAndClose();

        var again = Router();
        CareerShots.After(Home(again), "Continue_1");
        Assert.InRange(World(again).World.Game.Walker.X, there - 1, there + 60);
    }

    [Fact]
    public void AWholeFight_ComesBackToTheWorld()
    {
        var router = Router();
        var game = Start(router, "fire").World.Game;
        Assert.Null(game.Travel("toaster-peak"));
        var first = CareerWalk.Spots("toaster-peak").First(s => s.Kind == SpotKind.Enemy);
        Assert.Null(game.Fight(first));
        Assert.Equal(AppRouter.Route.Duel, router.CurrentRoute);
        var wall = Stopwatch.StartNew();
        while (router.CurrentRoute == AppRouter.Route.Duel && wall.Elapsed.TotalSeconds < 60)
        {
            if (router.Current is DuelScreen { InputShown: true } && router.Session is { IsChoosing: true } session) Choose(session);
            _now = _now.AddMilliseconds(100);
            router.Tick(.1);
            if (router.Current is DuelScreen) router.Host.Layout(W, H);
        }
        var world = World(router);
        Assert.True(world.World.IsBusy);
        bool won = game.Mine.At == "toaster-peak";
        Assert.Equal(won, game.Mine.StateOf("toaster-peak").Beaten.Any());
        Assert.Equal(won, game.Mine.Wizard.Gold > 0);
        world.World.Tick(.1);
        CareerShots.After(world.World, "WonOn");
    }

    private static void Choose(DuelSession session)
    {
        var view = session.View;
        foreach (var card in view.Hand.Where(c => c.CanPay && !c.Spell.IsEnchant).OrderByDescending(c => c.Spell.PipCost))
        {
            var options = Targeting.For(view, card);
            Seat? target = options.NeedsChoice ? options.Choices.Cast<Seat?>().FirstOrDefault() : null;
            if ((options.NeedsChoice && target is null) || WhyNot.Cast(view, card.Id, true) is not null) continue;
            if (session.Cast(card.Id, target).Accepted) return;
        }
        session.Pass();
    }

    [Fact]
    public void FleeingLosesTheFight_AndTheDoorsComeBack()
    {
        var router = Router();
        var world = Start(router, "life");
        var game = world.World.Game;
        game.Change(game.Mine with { Wizard = game.Mine.Wizard with { Gold = 500 } });
        Assert.Null(game.Bet(50, true));
        Assert.Equal(CareerWords.FleeBet, Assert.IsType<DuelScreen>(router.Current).FleeWords);
        router.GoToMenu();
        for (int i = 0; i < 200 && router.CurrentRoute == AppRouter.Route.Duel; i++) { _now = _now.AddMilliseconds(100); router.Tick(.1); Thread.Sleep(5); }
        world = World(router);
        Assert.Equal(450, game.Mine.Wizard.Gold);
        world.World.Tick(.1);
        CareerShots.After(world.World, "WonOn");

        world.World.Use(CareerWalk.Spots("square").First(s => s.Kind == SpotKind.Potions));
        Assert.Equal(AppRouter.Route.RunEvent, router.CurrentRoute);
        Click(router, "Leave the bazaar");
        world = World(router);
        world.OpenBackpack(BackpackPopup.Tab.Gear);
        Assert.True(world.World.Paused);
        Click(router, "Close");
        Assert.False(world.World.Paused);
        world.OpenBackpack(BackpackPopup.Tab.Deck);
        Click(router, "Edit deck");
        Assert.Equal(AppRouter.Route.DeckEditor, router.CurrentRoute);
        Click(router, "Done");
        Assert.False(World(router).World.Paused);
    }
}
