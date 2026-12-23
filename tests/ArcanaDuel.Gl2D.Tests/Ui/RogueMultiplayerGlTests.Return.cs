using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Render.Windowing;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>[task 7.7] The line of one router is cut in the middle of an online roguelike run: the page that says so, the way back (by itself, by the button, from the page to join others) and the pages after it.</summary>
public sealed partial class RogueMultiplayerGlTests
{
    private LineLostPage CutTheLine(AppRouter guest, AppRouter host)
    {
        var line = typeof(GuestLobby).GetField("_line", Inside)!.GetValue(guest.Lobby)!;
        line.GetType().GetMethod("Cut", Inside)!.Invoke(line, null);
        Assert.True(Pump(() => guest.Current is LineLostPage, host, guest), $"the page of a lost line: {guest.CurrentRoute}");
        Assert.Null(guest.Lobby);
        return (LineLostPage)guest.Current!;
    }

    private static object? Of(AppRouter r, string field) => typeof(AppRouter).GetField(field, Inside)!.GetValue(r);
    private static void Put(AppRouter r, string field, object value) => typeof(AppRouter).GetField(field, Inside)!.SetValue(r, value);

    private (AppRouter Host, AppRouter Guest) RunBegun(RoguelikeMode mode)
    {
        var (host, guest) = OnTheRoguelikePage(mode);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.Current is RewardPickPage && guest.Current is RewardPickPage, host, guest));
        foreach (var r in new[] { host, guest }) ClickButton(r, "Take them all");
        Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest));
        return (host, guest);
    }

    private sealed class Glass : Element
    {
        public int Presses { get; private set; }
        public override void OnMouseDown(MouseButtonEventArgs e) => Presses++;
    }

    /// <summary>[2026-12-22] The host does not answer: the page says so and takes no clicks. The line goes: the page of a lost line names what may be lost, and after the return the player hears what they have to do again.</summary>
    [Fact]
    public void What_the_host_did_not_answer_locks_the_page_and_is_not_lost_without_a_word()
    {
        var (host, guest) = RunBegun(RoguelikeMode.Coop);
        var open = (OpenChoices)typeof(GuestLobby).GetField("_open", Inside)!.GetValue(guest.Lobby)!;
        var gear = guest.MultiPack.Gear[0];
        var sale = new OpenChoice(RogueChoiceKind.Bazaar, RogueSession.BazaarSellGear + gear.Id);
        var glass = new Glass();                                                        // over the page: it counts the presses that come through
        guest.Root.Children.Add(glass);
        guest.Host.Layout(1280, 720);
        void Click() => guest.Dispatch(new WindowEvent(WindowEventKind.MouseDown, 640, 400, Button: MouseButton.Left));
        Click();
        Assert.Equal(1, glass.Presses);                                                 // CONTROL
        Assert.True(open.Add(sale));
        Assert.Null(guest.Banner);                                                      // CONTROL: a moment is nothing to speak of
        Assert.True(Pump(() => guest.Banner is not null, host, guest));
        Assert.Equal("Not sent yet: the host does not answer. Wait a moment.", guest.Banner);
        Click();
        Assert.Equal(1, glass.Presses);
        Assert.Null(host.Banner);
        open.Take(sale);
        Assert.True(Pump(() => guest.Banner is null, host, guest), "all is well again");
        Click();
        Assert.Equal(2, glass.Presses);

        Assert.True(open.Add(sale));
        var lost = CutTheLine(guest, host);
        Assert.Contains($"Perhaps lost: the sale of {gear.Name}.", lost.Words);
        Assert.True(Pump(() => guest.InMultiRun, host, guest));
        Assert.True(Pump(() => guest.Banner is not null, host, guest));
        Assert.Equal($"The host never heard of the sale of {gear.Name}. Do it again if you still want it.", guest.Banner);
    }

    [Fact]
    public void A_lost_line_in_a_coop_run_says_so_and_the_game_comes_back_by_itself_onto_the_map()
    {
        var (host, guest) = RunBegun(RoguelikeMode.Coop);
        int id = guest.Lobby!.Me.Id;
        var lost = CutTheLine(guest, host);
        Assert.StartsWith("The line was lost|Your place in the run with RoosterCat is kept", lost.Words);
        Assert.Contains("In a fight the others wait for you for up to a minute. Then the computer plays your wizard until you are back.", lost.Words);
        Assert.True(Pump(() => StateOf(host.Lobby!).IsLeft(id), host, guest));
        Assert.True(Pump(() => guest.InMultiRun, host, guest), "back without a press");
        Assert.True(Pump(() => guest.Current is RunMapPage, host, guest), $"on the map: {guest.CurrentRoute}");
        Assert.Equal(id, guest.Lobby!.Me.Id);
        Assert.True(Pump(() => !StateOf(host.Lobby!).IsLeft(id) && Words((Element)Of(host, "lobbyScreen")!).Any(t => t.Contains("Ben is back.")), host, guest), string.Join("|", Words((Element)Of(host, "lobbyScreen")!)));

        // They vote together again, and the fight is on both screens: he plays it himself.
        Assert.True(Pump(() => host.Current is RunMapPage, host, guest));
        int room = Assert.IsType<RunMapPage>(host.Current).Nodes.First(n => n.Clickable).Node.Id;
        Assert.IsType<RunMapPage>(host.Current).Nodes.First(n => n.Node.Id == room).Element.Tap();
        Assert.True(Pump(() => host.Current is RogueBoardPage, host, guest), "the host waits for his vote");
        Assert.IsType<RunMapPage>(guest.Current).Nodes.First(n => n.Node.Id == room).Element.Tap();
        Assert.True(Pump(() => host.Current is DuelScreen && guest.Current is DuelScreen { IsWatching: false }, host, guest), "the party's fight");

        // Lost again, in the fight: the host sees that it waits for him, and he is back in the same fight with his own hand.
        var first = guest.Current;
        CutTheLine(guest, host);
        Assert.True(Pump(() => Words(host.Current!).Any(t => t.StartsWith("Ben lost the line. The fight waits: ")), host, guest), "the host sees it");
        Assert.True(Pump(() => guest.InMultiRun, host, guest));
        Assert.True(Pump(() => guest.Current is DuelScreen { IsWatching: false } again && again != first, host, guest), $"in the fight again: {guest.CurrentRoute}");
        var fight = (DuelSession)typeof(DuelScreen).GetField("_session", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(guest.Current)!;
        Assert.True(Pump(() => fight.IsChoosing && guest.Current is DuelScreen { CatchingUp: false }, host, guest), "he chooses");
        Assert.True(Pump(() => !Words(host.Current!).Any(t => t.Contains("lost the line")), host, guest), "nobody waits any more");

        // He flees it, and the line is lost once more: now he can only watch.
        guest.Lobby!.RogueDone(new DuelStep.DuelOver(1, 1, Fled: true) { Before = fight.View, After = fight.View });
        Assert.True(Pump(() => host.Lobby!.State.People.Any(p => p.Id == id && !p.InDuel), host, guest), "the host heard it");
        CutTheLine(guest, host);
        Assert.True(Pump(() => guest.InMultiRun, host, guest));
        Assert.True(Pump(() => guest.Current is DuelScreen { IsWatching: true }, host, guest), $"he watches: {guest.CurrentRoute}");
        ClickButton(guest, "Stop watching");
        var wait = Assert.IsType<RogueBoardPage>(guest.Current);
        Assert.Equal("You are back", wait.Title);
        Assert.Contains(ReturnTries.BackInFight, Words(wait));
    }

    [Fact]
    public void In_a_competitive_run_what_was_done_since_the_last_report_is_still_there_after_the_return()
    {
        var (host, guest) = RunBegun(RoguelikeMode.Competitive);
        int id = guest.Lobby!.Me.Id;
        var mine = guest.MultiView!.Me with { Gold = 77, At = 1, Done = new[] { 1 }, Score = new PlayerScore(Fights: 1) };
        Put(guest, "mRun", mine);
        Put(guest, "mScore", mine.Score);
        Assert.NotEqual(77, ContestOf(host.Lobby!)!.RunOf(id).Gold);                                 // CONTROL: the host has not heard of it
        Assert.Contains("PvP rounds that start now go on without you.", CutTheLine(guest, host).Words);
        Assert.True(Pump(() => ContestOf(host.Lobby!)!.IsLeft(id), host, guest));
        ClickButton(guest, "Come back");                                                                      // not waiting for the clock
        Assert.True(Pump(() => guest.Current is RunMapPage, host, guest));
        Assert.Equal(77, ((RogueRun)Of(guest, "mRun")!).Gold);
        Assert.True(Pump(() => ContestOf(host.Lobby!)!.RunOf(id).Gold == 77 && !ContestOf(host.Lobby!)!.IsLeft(id), host, guest), "the others know it now");
        Assert.Empty(guest.Player!.Runs);                                                              // nothing was paid or recorded
    }

    [Fact]
    public void The_page_to_join_others_offers_the_way_back_also_after_a_restart_and_an_ended_run_only_watches()
    {
        var (host, guest) = RunBegun(RoguelikeMode.Competitive);
        EndRun(guest, 2);
        Assert.True(Pump(() => ContestOf(host.Lobby!)!.HasEnded(guest.Lobby!.Me.Id), host, guest));
        CutTheLine(guest, host);
        ClickButton(guest, "To the menu");
        ClickButton(guest, "Play with others");
        Assert.Equal("Go back to your run with RoosterCat", Assert.IsType<OthersPage>(guest.Current).GoBackButton!.Text);
        guest.SaveAndClose();

        var again = Router("two", "Ben");
        ClickButton(again, "Play with others");
        ClickButton(again, "Go back to your run with RoosterCat");
        Assert.True(Pump(() => again.InMultiRun, host, again));
        Assert.Equal("You are back", Assert.IsType<RogueBoardPage>(again.Current).Title);
        Assert.Contains(ReturnTries.Ended, Words(again.Current!));
        Assert.Equal((10, 1), (again.Player!.RunPoints, again.Player.Runs.Count));                     // paid once, when it ended
    }

    [Fact]
    public void When_the_host_is_gone_the_page_says_that_the_run_is_over_and_the_place_is_forgotten()
    {
        var (host, guest) = RunBegun(RoguelikeMode.Coop);
        CutTheLine(guest, host);
        host.SaveAndClose();
        ClickButton(guest, "Come back");
        Assert.True(Pump(() => ((LineLostPage)guest.Current!).Words.StartsWith("The run is over", StringComparison.Ordinal), guest), Assert.IsType<LineLostPage>(guest.Current).Words);
        Assert.Contains("RoosterCat's game is not open any more, so the run is over.", Assert.IsType<LineLostPage>(guest.Current).Words);
        Assert.Equal(Visibility.Collapsed, ((LineLostPage)guest.Current!).BackButton.Visibility);
        ClickButton(guest, "To the menu");
        ClickButton(guest, "Play with others");
        Assert.Null(Assert.IsType<OthersPage>(guest.Current).GoBackButton);
    }
}
