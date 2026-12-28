using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>0.8.4.4, task 6.4: the two gear switches of the Sandbox Options, what the window gives a duel, a boss fight and a tournament, and what a lobby page says. The Gl2D twin is <c>DuelGearGlTests</c>.</summary>
public sealed class DuelGearScreenTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-duelgearui-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    /// <summary>The pool file of the game itself, in the folder of the test: a window with a folder of its own reads no other.</summary>
    private string PoolFile()
    {
        string path = Path.Combine(_folder, "pools.json");
        File.WriteAllBytes(path, SampleContent.DefaultRoguePoolBytes);
        return path;
    }

    private static void Tap(UIElement e) => Sta.Tap(e, MouseButton.Left);
    private static FrameworkElement Pick(DependencyObject root, string id) => Sta.Descendants(root).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == id);
    private static string[] Texts(FrameworkElement page) { Sta.Layout(page, 1280, 720); return Sta.Words(page).ToArray(); }

    [Fact]
    public void The_rules_page_has_the_two_gear_switches_and_a_guest_only_reads_them() => Sta.Run(() =>
    {
        var page = new RulesPage(new GameRules());
        Assert.Contains("Gear", Texts(page));
        Assert.Contains("Gear for computer wizards", Texts(page));
        Assert.True(Sta.On(page.GearPick(on: true)) && Sta.On(page.ComputerGearPick(on: false)));
        Tap(Pick(page, "GearOff"));
        Sta.Layout(page, 1280, 720);
        Tap(Pick(page, "ComputerGearOn"));
        Assert.Equal((false, true), (page.Rules.Gear, page.Rules.ComputerGear));
        Assert.True(Sta.On(page.GearPick(on: false)) && Sta.On(page.ComputerGearPick(on: true)));

        var ro = new RulesPage(new GameRules(), readOnly: true);
        Sta.Layout(ro, 1280, 720);
        Tap(Pick(ro, "GearOff"));
        Tap(Pick(ro, "ComputerGearOn"));
        Assert.Equal((true, false), (ro.Rules.Gear, ro.Rules.ComputerGear));
    });

    [Fact]
    public void The_lobby_pages_say_that_gear_is_off() => Sta.Run(() =>
    {
        using var host = HostLobby.Open(SampleContent.StarterPack, "Hosty", new DuelChoices { SideSize = 1, PlayerSchool = "fire" }, out _, port: 0)!;
        var page = new LobbyScreen(host);
        Assert.DoesNotContain(Texts(page), t => t.Contains("Gear is off"));
        host.SetGameRules(host.State.Rules with { Gear = false });
        page.Refresh();
        Assert.Contains(Texts(page), t => t == "Gear is off: nobody wears any.");
        if (!ArcanaDuel.Art.NewLook.On) Assert.Equal("Gear is off: nobody wears any.", page.GearText);
        host.SetTournament(new TournamentRules());
        Assert.Contains(Texts(new TournamentScreen(host, new string?[] { "fire" })), t => t == "Gear is off: nobody wears any.");
    });

    /// <summary>The host's row of rules with the longest usual words beside the button: inside the window at 1280 x 720, and at 1920 x 1080 as large as the school tiles over it.</summary>
    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    public void The_hosts_row_fits_the_window(double width, double height) => Sta.Run(() =>
    {
        using var host = HostLobby.Open(SampleContent.StarterPack, "Hosty", new DuelChoices { SideSize = 2, PlayerSchool = "fire" }, out _, port: 0)!;
        var join = GuestLobby.Join(SampleContent.StarterPack, $"127.0.0.1:{host.Port}", "Bartholomew_Oaks", "ice");
        Assert.True(Sta.Pump(() => join.IsCompleted && host.State.People.Count == 2, TimeSpan.FromSeconds(10)));
        using var guest = join.Result.Lobby!;
        host.SetGameRules(host.State.Rules with { Gear = false });
        var page = new LobbyScreen(host);
        Sta.Layout(page, width, height);
        Assert.StartsWith("Bartholomew", page.HintText);
        Rect Box(FrameworkElement e) => e.TransformToAncestor(page).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight));
        var picks = Sta.Descendants(page).OfType<FrameworkElement>().Where(b => AutomationProperties.GetAutomationId(b) is var id && id.StartsWith("Lobby") && id is not ("LobbyChat" or "LobbySandboxOptions" or "LobbyAllCards")).ToArray();
        Assert.Equal(10, picks.Length);
        if (ArcanaDuel.Art.NewLook.On)
        {
            Assert.Contains(Sta.Words(page), t => t.StartsWith("Bartholomew", StringComparison.Ordinal));
            Sta.EverythingHasItsRoom(page, width, height, "the host's lobby");
            return;
        }
        var hint = Sta.Descendants(page).OfType<TextBlock>().Single(t => t.Text == page.HintText);
        Assert.All(picks.Cast<FrameworkElement>().Append(hint), e => Assert.True(Box(e) is var b && b.Left >= 16 && b.Right <= width - 16 && b.Bottom <= height - 8, $"{Box(e)}"));
        var row = (FrameworkElement)hint.Parent;
        Assert.Null(LayoutInformation.GetLayoutClip(row));       // what is cut off at a side loses the lower edge of its boards too
        if (width == 1920) Assert.Equal(1.3, Box(picks[0]).Width / picks[0].ActualWidth, 2);
    });

    [Fact]
    public void The_window_gives_the_players_gear_to_a_duel_a_boss_fight_and_a_tournament() => Sta.Run(() =>
    {
        var hat = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack.Gear.First(g => RunGear.IsReal(g) && g is { Slot: "hat", Level: 50, SchoolOnly: false } && SampleContent.StarterPack.Gear.All(x => x.Id != g.Id));
        var store = new PlayerStore(Path.Combine(_folder, "players"));
        var me = store.Found(store.SignIn("Tester", out _)!, new[] { hat.Id }, out _);
        store.SaveGearSet(me, new GearSet("fire", 50, new Dictionary<string, string> { ["hat"] = hat.Id }), out _);
        new Settings { Speed = PlaySpeed.Instant }.Save(_folder);
        var window = new MainWindow(_folder) { HostPort = 0, PoolFileForTest = PoolFile() };
        var sign = (FrameworkElement)window.Content;
        Sta.Layout(sign, 1280, 720);
        Sta.Descendants(sign).OfType<TextBox>().Single().Text = "Tester";
        Sta.Descendants(sign).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == "SignIn").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal("Tester", window.Player?.Name);
        void Call(string method, params object?[] with) => typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, with);

        Call("StartDuel", new DuelChoices { PlayerSchool = "fire", Level = 50, Seed = 3 });
        Assert.Equal(new[] { hat.Id }, window.Session!.Plan.SideA[0].GearIds);
        Call("StartBoss", new BossChoices { School = "fire", Seed = 3 });
        Assert.Equal(new[] { hat.Id }, window.Session!.Plan.SideA[0].GearIds);
        Call("ShowTournament");
        var alone = Assert.IsType<HostLobby>(window.Lobby);
        alone.PickWizards(new[] { new WizardChoice("fire") });
        Assert.Null(alone.StartTournament(2));
        Assert.Null(alone.NextRound());
        LobbyEvent.DuelStarted? started = null;
        while (alone.TryTake() is { } e) started = e as LobbyEvent.DuelStarted ?? started;
        Assert.Equal(new[] { hat.Id }, started!.Plan.At(started.Own).GearIds);
        started.Session.Flee();
        window.SaveAndClose();
    });
}
