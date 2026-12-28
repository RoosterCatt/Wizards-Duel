using System.Reflection;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>0.8.4.4, task 6.4: the twin of the WPF <c>DuelGearScreenTests</c>: the two gear switches, what the router gives a duel, a boss fight and a tournament, and what a lobby page says.</summary>
[Collection("GlSounds")]
public sealed class DuelGearGlTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wd-duelgear-gl-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (IOException) { } }

    private const int W = 1280, H = 1700;           // high enough for the whole rules page without scrolling
    private static IEnumerable<Element> All(Element e) => e.VisualChildren.SelectMany(All).Prepend(e);
    private static string[] Texts(Element page) { Mount(page); return Seen.Words(page).ToArray(); }

    private static UiHost Mount(Element page)
    {
        var ui = new UiHost(UiFonts.Lato()) { Root = page };
        Frame(ui);
        return ui;
    }

    private static void Frame(UiHost ui) => Draw2DSurface.RenderRgba(W, H, c => { ui.Layout(W, H); ui.Render(c); });

    private static void Click(UiHost ui, Element pick)
    {
        Frame(ui);
        var r = HoverTip.OnScreen(pick);
        var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
        ui.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        ui.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        ui.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    [Fact]
    public void The_rules_page_has_the_two_gear_switches_and_a_guest_only_reads_them()
    {
        var page = new RulesPage(new GameRules());
        var ui = Mount(page);
        Assert.Contains("Gear", Texts(page));
        Assert.Contains("Gear for computer wizards", Texts(page));
        Assert.True(page.GearPick(on: true).On() && page.ComputerGearPick(on: false).On());
        ui = Mount(page);
        Click(ui, page.GearPick(on: false));
        Click(ui, page.ComputerGearPick(on: true));
        Assert.Equal((false, true), (page.Rules.Gear, page.Rules.ComputerGear));

        var look = new RulesPage(new GameRules(), readOnly: true);
        ui = Mount(look);
        Click(ui, look.GearPick(on: false));
        Click(ui, look.ComputerGearPick(on: true));
        Assert.Equal((true, false), (look.Rules.Gear, look.Rules.ComputerGear));
    }

    [Fact]
    public void The_lobby_pages_say_that_gear_is_off()
    {
        using var host = HostLobby.Open(SampleContent.StarterPack, "Hosty", new DuelChoices { SideSize = 1, PlayerSchool = "fire" }, out _, port: 0)!;
        var page = new LobbyScreen(host);
        Assert.DoesNotContain(Texts(page), t => t.Contains("Gear is off"));
        host.SetGameRules(host.State.Rules with { Gear = false });
        page.Refresh();
        Assert.Contains(Texts(page), t => t == "Gear is off: nobody wears any.");
        if (!Seen.New) Assert.Equal("Gear is off: nobody wears any.", page.GearText);
        host.SetTournament(new TournamentRules());
        Assert.Contains(Texts(new TournamentScreen(host, new string?[] { "fire" })), t => t == "Gear is off: nobody wears any.");
    }

    /// <summary>The host's row of rules with the longest usual words beside the board: inside the window at 1280 x 720, and at 1920 x 1080 as large as before (1.3).</summary>
    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    public async Task The_hosts_row_fits_the_window(int width, int height)
    {
        using var host = HostLobby.Open(SampleContent.StarterPack, "Hosty", new DuelChoices { SideSize = 2, PlayerSchool = "fire" }, out _, port: 0)!;
        using var guest = (await GuestLobby.Join(SampleContent.StarterPack, $"127.0.0.1:{host.Port}", "Bartholomew_Oaks", "ice")).Lobby!;
        host.SetGameRules(host.State.Rules with { Gear = false });
        var page = new LobbyScreen(host);
        var ui = new UiHost(UiFonts.Lato()) { Root = page };
        Draw2DSurface.RenderRgba(width, height, c => { ui.Layout(width, height); ui.Render(c); });
        Assert.StartsWith("Bartholomew", page.HintText);
        var picks = page.FormatPicks.Select(p => p.Pick).Concat(page.SizePicks.Select(p => p.Pick)).Concat(page.PlayPicks.Select(p => p.Pick)).ToArray();
        Assert.Equal(10, picks.Length);
        if (Seen.New) Assert.Empty(Seen.NameProblems(page, new[] { page.HintText.Split(' ')[0] }));
        var hint = Seen.New ? page.Go : (Element)All(page).OfType<TextBlock>().Single(t => t.Text == page.HintText);
        Assert.All(picks.Cast<Element>().Append(hint), e =>
        {
            var b = HoverTip.OnScreen(e);
            Assert.True(b.Left >= 16 && b.Right <= width - 16 && b.Bottom <= height - 8, $"{b}");
        });
        if (Seen.New) Seen.EverythingHasItsRoom(page, width, height, "the host's lobby");
        else if (width == 1920) Assert.Equal(1.3, HoverTip.OnScreen(picks[0]).Width / picks[0].RenderBounds.Width, 2);
    }

    [Fact]
    public void The_router_gives_the_players_gear_to_a_duel_a_boss_fight_and_a_tournament()
    {
        var hat = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack.Gear.First(g => RunGear.IsReal(g) && g is { Slot: "hat", Level: 50, SchoolOnly: false } && SampleContent.StarterPack.Gear.All(x => x.Id != g.Id));
        var store = new PlayerStore(Path.Combine(folder, "players"));
        var me = store.Found(store.SignIn("Tester", out _)!, new[] { hat.Id }, out _);
        store.SaveGearSet(me, new GearSet("fire", 50, new Dictionary<string, string> { ["hat"] = hat.Id }), out _);
        new Settings { LastPlayer = "Tester", Speed = PlaySpeed.Instant }.Save(folder);
        string pools = Path.Combine(folder, "pools.json");               // a router with a folder of its own reads no other pool file
        File.WriteAllBytes(pools, SampleContent.DefaultRoguePoolBytes);
        var router = new AppRouter(folder, title: false) { PoolFileForTest = pools };
        router.Host.Layout(1280, 720);
        void Call(string method, params object?[] with) => typeof(AppRouter).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(router, with);

        router.StartDuel(new DuelChoices { PlayerSchool = "fire", Level = 50, Seed = 3 });
        Assert.Equal(new[] { hat.Id }, router.Session!.Plan.SideA[0].GearIds);
        Call("StartBoss", new BossChoices { School = "fire", Seed = 3 });
        Assert.Equal(new[] { hat.Id }, router.Session!.Plan.SideA[0].GearIds);
        Call("ShowTournament");
        var alone = Assert.IsType<HostLobby>(router.Lobby);
        alone.PickWizards(new[] { new WizardChoice("fire") });
        Assert.Null(alone.StartTournament(2));
        Assert.Null(alone.NextRound());
        LobbyEvent.DuelStarted? started = null;
        while (alone.TryTake() is { } e) started = e as LobbyEvent.DuelStarted ?? started;
        Assert.Equal(new[] { hat.Id }, started!.Plan.At(started.Own).GearIds);
        started.Session.Flee();
        router.SaveAndClose();
    }
}
