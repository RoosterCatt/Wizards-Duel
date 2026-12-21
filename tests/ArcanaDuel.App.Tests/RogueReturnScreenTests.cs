using System.IO;
using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>[task 7.7] The line of one window is cut in the middle of an online roguelike run: the page that says so, the way back (by itself, by the button, from the page to join others) and the pages after it.</summary>
public sealed partial class RogueMultiplayerScreenTests
{
    private const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

    private static LineLostPage CutTheLine(MainWindow w)
    {
        var line = typeof(GuestLobby).GetField("_line", Hidden)!.GetValue(w.Lobby)!;
        line.GetType().GetMethod("Cut", Hidden)!.Invoke(line, null);
        Assert.True(Sta.Pump(() => w.Content is LineLostPage, Wait), $"the page of a lost line: {w.Content.GetType().Name}");
        Assert.Null(w.Lobby);
        return Page<LineLostPage>(w);
    }

    /// <summary>What the clock of the page does on a real window.</summary>
    private static bool BackByItself(MainWindow w) => Sta.Pump(() => { (w.Content as LineLostPage)?.Look(); return w.InMultiRun; }, Wait);

    private static string[] News(MainWindow w)
    {
        var page = (FrameworkElement)Field("_lobbyScreen").GetValue(w)!;
        Sta.Layout(page, 1280, 720);
        return Words(page);
    }

    private (MainWindow Host, MainWindow Guest) RunBegun(RoguelikeMode mode)
    {
        var (host, guest) = JoinedOnTheRoguelikePage(mode);
        Press(host, "StartRun");
        Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is RewardPickPage, Wait));
        foreach (var w in new[] { host, guest }) Press(w, "RewardTakeAll");
        Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait));
        return (host, guest);
    }

    [Fact]
    public void A_lost_line_in_a_coop_run_says_so_and_the_game_comes_back_by_itself_onto_the_map() => Sta.Run(() =>
    {
        var (host, guest) = RunBegun(RoguelikeMode.Coop);
        try
        {
            int id = guest.Lobby!.Me.Id;
            var lost = CutTheLine(guest);
            Assert.StartsWith("The line was lost|Your place in the run with RoosterCat is kept", lost.Words);
            Assert.Contains("The computer plays your wizard until you are back.", lost.Words);
            Assert.True(Sta.Pump(() => host.Lobby!.RogueState!.IsLeft(id), Wait));
            Assert.True(BackByItself(guest), "back without a press");
            Assert.True(Sta.Pump(() => guest.Content is RunMapPage, Wait), $"on the map: {guest.Content.GetType().Name}");
            Assert.Equal(id, guest.Lobby!.Me.Id);
            Assert.True(Sta.Pump(() => !host.Lobby!.RogueState!.IsLeft(id) && News(host).Any(t => t.Contains("Ben is back.")), Wait), string.Join("|", News(host)));

            // They vote together again, and the fight is on both screens: he plays it himself.
            Assert.True(Sta.Pump(() => host.Content is RunMapPage, Wait));
            int room = Page<RunMapPage>(host).Nodes.First(n => n.Clickable).Node.Id;
            Tap(Page<RunMapPage>(host).Nodes.First(n => n.Node.Id == room).Element);
            Assert.True(Sta.Pump(() => host.Content is RogueBoardPage, Wait), "the host waits for his vote");
            Tap(Page<RunMapPage>(guest).Nodes.First(n => n.Node.Id == room).Element);
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen { IsWatching: false }, Wait), "the party's fight");

            // Lost again, in the fight: back, he watches the rest of it.
            CutTheLine(guest);
            Assert.True(BackByItself(guest));
            Assert.True(Sta.Pump(() => guest.Content is DuelScreen { IsWatching: true }, Wait), $"he watches: {guest.Content.GetType().Name}");
            Press(guest, "StopWatching");
            var wait = Page<RogueBoardPage>(guest);
            Assert.Equal("You are back", wait.Title);
            Assert.Contains(ReturnTries.BackInFight, Words(wait));
        }
        finally { guest.SaveAndClose(); host.SaveAndClose(); }
    });

    [Fact]
    public void In_a_competitive_run_what_was_done_since_the_last_report_is_still_there_after_the_return() => Sta.Run(() =>
    {
        var (host, guest) = RunBegun(RoguelikeMode.Competitive);
        try
        {
            int id = guest.Lobby!.Me.Id;
            var mine = guest.MultiView!.Me with { Gold = 77, At = 1, Done = new[] { 1 }, Score = new PlayerScore(Fights: 1) };
            Field("_mRun").SetValue(guest, mine);
            Field("_mScore").SetValue(guest, mine.Score);
            Assert.NotEqual(77, host.Lobby!.ContestState!.RunOf(id).Gold);                                 // CONTROL: the host has not heard of it
            Assert.Contains("PvP rounds that start now go on without you.", CutTheLine(guest).Words);
            Assert.True(Sta.Pump(() => host.Lobby!.ContestState!.IsLeft(id), Wait));
            Press(guest, "ComeBack");                                                                      // not waiting for the clock
            Assert.True(Sta.Pump(() => guest.Content is RunMapPage, Wait));
            Assert.Equal(77, ((Run)Field("_mRun").GetValue(guest)!).Gold);
            Assert.True(Sta.Pump(() => host.Lobby!.ContestState!.RunOf(id).Gold == 77 && !host.Lobby.ContestState.IsLeft(id), Wait), "the others know it now");
            Assert.Empty(guest.Player!.Runs);                                                              // nothing was paid or recorded
        }
        finally { guest.SaveAndClose(); host.SaveAndClose(); }
    });

    [Fact]
    public void The_page_to_join_others_offers_the_way_back_also_after_a_restart_and_an_ended_run_only_watches() => Sta.Run(() =>
    {
        var (host, guest) = RunBegun(RoguelikeMode.Competitive);
        MainWindow? again = null;
        try
        {
            EndRun(guest, 2);
            Assert.True(Sta.Pump(() => host.Lobby!.ContestState!.HasEnded(guest.Lobby!.Me.Id), Wait));
            CutTheLine(guest);
            Press(guest, "LineLostMenu");
            Press(guest, "PlayWithOthers");
            Assert.Contains("Go back to your run with RoosterCat", All<Button>(Page<OthersPage>(guest)).Where(b => Id(b) == "GoBackToRun").Select(b => LetteredWords(b)));
            guest.SaveAndClose();

            again = Open("two");
            Press(again, "Menu");
            Press(again, "PlayWithOthers");
            Press(again, "GoBackToRun");
            Assert.True(Sta.Pump(() => again.InMultiRun, Wait));
            Assert.Equal("You are back", Page<RogueBoardPage>(again).Title);
            Assert.Contains(ReturnTries.Ended, Shown(again));
            Assert.Equal((10, 1), (again.Player!.RunPoints, again.Player.Runs.Count));                     // paid once, when it ended
        }
        finally { again?.SaveAndClose(); host.SaveAndClose(); }
    });

    private static string LetteredWords(Button b) => b.Content as string ?? System.Windows.Automation.AutomationProperties.GetName(b);

    [Fact]
    public void When_the_host_is_gone_the_page_says_that_the_run_is_over_and_the_place_is_forgotten() => Sta.Run(() =>
    {
        var (host, guest) = RunBegun(RoguelikeMode.Coop);
        try
        {
            CutTheLine(guest);
            host.SaveAndClose();
            Press(guest, "ComeBack");
            Assert.True(Sta.Pump(() => Page<LineLostPage>(guest).Words.StartsWith("The run is over", StringComparison.Ordinal), Wait), Page<LineLostPage>(guest).Words);
            Assert.Contains("RoosterCat's game is not open any more, so the run is over.", Page<LineLostPage>(guest).Words);
            Assert.Equal(Visibility.Collapsed, All<Button>(Page<LineLostPage>(guest)).Single(b => Id(b) == "ComeBack").Visibility);
            Press(guest, "LineLostMenu");
            Press(guest, "PlayWithOthers");
            Assert.DoesNotContain(All<Button>(Page<OthersPage>(guest)), b => Id(b) == "GoBackToRun");
        }
        finally { guest.SaveAndClose(); }
    });
}
