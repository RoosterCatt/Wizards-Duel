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

    private static void Tap(UIElement e) => e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
    private static StartScreen.PickButton Pick(DependencyObject root, string id) => Sta.Descendants(root).OfType<StartScreen.PickButton>().Single(b => AutomationProperties.GetAutomationId(b) == id);
    private static string[] Texts(FrameworkElement page) { Sta.Layout(page, 1280, 720); return Sta.Descendants(page).OfType<TextBlock>().Select(t => t.Text).ToArray(); }

    [Fact]
    public void The_rules_page_has_the_two_gear_switches_and_a_guest_only_reads_them() => Sta.Run(() =>
    {
        var page = new RulesPage(new GameRules());
        Assert.Contains("Gear", Texts(page));
        Assert.Contains("Gear for computer wizards", Texts(page));
        Assert.True(page.GearPick(on: true).On && page.ComputerGearPick(on: false).On);
        Tap(Pick(page, "GearOff"));
        Tap(Pick(page, "ComputerGearOn"));
        Assert.Equal((false, true), (page.Rules.Gear, page.Rules.ComputerGear));
        Assert.True(page.GearPick(on: false).On && page.ComputerGearPick(on: true).On);

        var ro = new RulesPage(new GameRules(), readOnly: true);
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
        Assert.Equal("Gear is off: nobody wears any.", page.GearText);
        host.SetTournament(new TournamentRules());
        Assert.Contains(Texts(new TournamentScreen(host, new string?[] { "fire" })), t => t == "Gear is off: nobody wears any.");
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
        Sta.Descendants(sign).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == "SignIn").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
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
