using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// Phase E, the online path end to end: the GL game (an <see cref="AppRouter"/>, its LobbyScreen and DuelScreen) hosts a real net duel
/// on a real localhost socket and a guest from the Play layer (<see cref="GuestLobby"/> driven by <see cref="AutoPlayer"/>, the very
/// object a WPF-side guest wraps) plays it against it to the END with the same seed. Both sides must see the duel finish, fought and
/// counted (no <see cref="NetMessage.Disagree"/>, which would end it OutOfStep), with the same winner and the same number of rounds.
/// This proves the GL online PATH works end to end. It is NOT a check that a Windows and a Linux build can duel: in one process both
/// sides share one set of loaded assemblies, so the GameStamp is trivially equal here (the cross-OS stamp is compared on the published
/// builds by tools, not by this test).
/// </summary>
[Collection("GlSounds")]
public class CrossPlayTests : IDisposable
{
    private const int W = 1280, H = 720;
    private const double StepMs = 17;
    private const int Seed = 61;
    private static ContentPack Pack => SampleContent.StarterPack;

    private readonly ITestOutputHelper output;
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wd-xplay-" + Guid.NewGuid().ToString("N"));
    private DateTime now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    public CrossPlayTests(ITestOutputHelper output) => this.output = output;

    public void Dispose()
    {
        Sketch.Answer = null;
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (IOException) { }
    }

    // ---------------------------------------------------------------- helpers (the same hands-on pattern as AppRouterRoutingTests)

    private AppRouter HostRouter()
    {
        var settings = new Settings { Speed = PlaySpeed.Instant };
        settings = settings with { LastPlayer = new PlayerStore(Path.Combine(folder, "players")).SignIn("Merlin", out _)!.Name };
        settings.Save(folder);
        var router = new AppRouter(folder, true) { DuelClock = () => now, HostPort = 0 };       // port 0: any free port
        router.Host.Layout(W, H);
        return router;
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

    private void Frame(AppRouter router, double seconds = StepMs / 1000)
    {
        now = now.AddMilliseconds(seconds * 1000);
        router.Tick(seconds);
        router.Host.Layout(W, H);
    }

    private bool Pump(AppRouter router, Func<bool> until, double wallSeconds)
    {
        var wall = Stopwatch.StartNew();
        while (!until())
        {
            if (wall.Elapsed.TotalSeconds > wallSeconds) return false;
            Frame(router, 0.05);                                     // more than the pump's 40 ms, so every frame takes the lobby events
            Thread.Sleep(5);
        }
        return true;
    }

    /// <summary>The host's own seat, played through the same public session commands the GL DuelScreen's buttons use.</summary>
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
            if ((options.Several && options.Choices.Count > 1 ? session.CastOn(card.Id, new[] { options.Choices[0] }) : session.Cast(card.Id, target)).Accepted) return;
        }
        session.Pass();
    }

    // ---------------------------------------------------------------- the duel

    [Fact]
    public async Task The_GL_host_and_a_Play_guest_play_a_real_net_duel_to_its_end_and_agree_on_the_winner()
    {
        var router = HostRouter();
        GuestLobby? guest = null;
        try
        {
            // The GL host: Play with others -> Open a lobby (a HostLobby on a free localhost port, behind the GL LobbyScreen).
            ClickButton(router, "Play with others");
            ClickButton(router, "Open a lobby");
            ClickButton(router, "Go");              // 0.8.4.2: a lobby opens on the modes page; Go on the Duel takes everybody to the duel page
            Assert.Equal(AppRouter.Route.Lobby, router.CurrentRoute);
            var lobby = Assert.IsType<HostLobby>(router.Lobby);
            var hostPage = Assert.IsType<LobbyScreen>(router.Current);

            // The Play guest joins over the real socket.
            var joining = Task.Run(() => GuestLobby.Join(Pack, $"127.0.0.1:{lobby.Port}", "Ben", "ice"));
            Assert.True(Pump(router, () => joining.IsCompleted, 15), "the guest never finished joining");
            var (joined, why) = await joining;
            guest = joined;
            Assert.True(guest is not null, why);

            lobby.SetRules(DuelFormat.PvPAlternating, 1, difficulty: Difficulty.Medium);
            Assert.True(Pump(router, () => guest.State.SideSize == 1 && guest.State.Format == DuelFormat.PvPAlternating, 10), "the guest never got the rules");
            hostPage.PickSchool("fire");
            guest.PickPlace(new Seat(1, 0));
            guest.SetReady(true);
            Assert.True(Pump(router, () => lobby.State.WhyNotStart() is null, 10), $"{lobby.State.WhyNotStart()}");
            Assert.Null(lobby.StartDuel(Seed));

            // The duel reaches the GL host's DuelScreen through the lobby pump, and the guest's DuelStarted through its own lobby.
            Assert.True(Pump(router, () => router.CurrentRoute == AppRouter.Route.Duel, 20), $"host stayed on {router.CurrentRoute}");
            var screen = Assert.IsType<DuelScreen>(router.Current);
            var hostOwn = router.Session!.Own;
            DuelStep.DuelOver? hostOver = null;
            var hostSteps = new List<DuelStep>();
            screen.StepBegun += hostSteps.Add;
            screen.Ended += over => hostOver = over;

            LobbyEvent.DuelStarted? started = null;
            var wait = Stopwatch.StartNew();
            while (started is null && wait.Elapsed.TotalSeconds < 20)
            {
                started = guest.TryTake() as LobbyEvent.DuelStarted ?? started;
                if (started is null) { Frame(router, 0.05); Thread.Sleep(5); }
            }
            Assert.NotNull(started);
            var guestSteps = new List<DuelStep>();
            var guestPlay = Task.Factory.StartNew(
                () => new AutoPlayer(started!.Session, AutoPlayer.Policy.Sensible, 2).Run(TimeSpan.FromSeconds(80), guestSteps.Add),
                TaskCreationOptions.LongRunning);

            // The GL host plays its seat frame by frame until its end screen is up.
            var wall = Stopwatch.StartNew();
            while (router.CurrentRoute == AppRouter.Route.Duel && wall.Elapsed.TotalSeconds < 90)
            {
                CommandDriver(router);
                Frame(router);
            }
            Assert.Equal(AppRouter.Route.End, router.CurrentRoute);
            var guestOver = await guestPlay.WaitAsync(TimeSpan.FromSeconds(30));

            // Both sides saw the duel finish, fought and counted: a Disagree would have ended it OutOfStep and it would not count.
            Assert.NotNull(hostOver);
            Assert.IsType<DuelStep.DuelOver>(guestSteps[^1]);
            Assert.IsType<DuelStep.DuelOver>(hostSteps[^1]);
            foreach (var over in new[] { hostOver!, guestOver })
            {
                Assert.Equal(DuelEnding.Fought, over.Ending);
                Assert.True(over.Counts);
                Assert.False(over.Fled);
            }
            // DuelOver.Winner is the team as the viewer sees it (0 = the viewer's own team), so it is put on one scale first: the lobby's team numbers.
            static int? Absolute(DuelStep.DuelOver over, Seat own) => over.Winner is { } w ? (own.Team == 0 ? w : 1 - w) : null;
            var (hostWon, guestWon) = (Absolute(hostOver!, hostOwn), Absolute(guestOver, started!.Own));
            Assert.NotEqual(hostOwn.Team, started.Own.Team);                      // really two sides
            Assert.Equal(hostWon, guestWon);
            Assert.Equal(hostOver.Rounds, guestOver.Rounds);
            Assert.True(hostOver.Rounds > 0);
            output.WriteLine($"cross-play duel over: winning team {(hostWon?.ToString() ?? "none (draw)")} (host view {hostOver.Winner}, guest view {guestOver.Winner}), {hostOver.Rounds} rounds, host steps {hostSteps.Count}, guest steps {guestSteps.Count}");
        }
        finally
        {
            guest?.Dispose();
            router.SaveAndClose();
        }
    }
}
