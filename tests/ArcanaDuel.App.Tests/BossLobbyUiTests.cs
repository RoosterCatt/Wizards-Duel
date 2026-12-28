using System.Windows.Input;
using System.Windows.Threading;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Tests;

/// <summary>The boss fight chosen in the online duel lobby (boss-4v8.md): the host goes to the Bosses page from the modes page (0.8.4.2; before, the
/// Boss fights tab, 0.8.4.1 item 1), chooses Standard or Challenge in the list that opens, the lobby becomes a boss fight that travels to every guest, and both the host's and the guest's
/// <see cref="LobbyScreen"/> show the eight bosses on the other side and read as a boss fight. Built over real lobbies on this computer, as the lane O tests are.</summary>
public sealed class BossLobbyUiTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Tap(System.Windows.UIElement element) =>
        Sta.Tap(element, MouseButton.Left);

    /// <summary>Opens the list (it is open already on a Bosses page with no fight yet, else the "Change fight" button), then Standard or Challenge,
    /// then the fight: what a host does.</summary>
    private static void ChooseBoss(LobbyScreen page, BossMode mode)
    {
        if (page.OpenBossList is null) Tap(Sta.Descendants(page).OfType<System.Windows.FrameworkElement>().Single(e => System.Windows.Automation.AutomationProperties.GetAutomationId(e) == "ChangeBossFight"));
        var list = page.OpenBossList!;
        Assert.NotNull(list);
        Sta.Layout(page, 1280, 720);
        Tap(list.ModePicks.Single(p => p.Mode == mode).Pick);
        var (_, choose) = Assert.Single(list.Entries);
        choose.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    private static HostLobby Host(string name = "Hosty")
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, Difficulty = Difficulty.Easy, PlayerSchool = "fire", Level = 20 }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        return lobby!;
    }

    private static GuestLobby Guest(HostLobby host, string name, string? school)
    {
        var task = GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(Sta.Pump(() => task.IsCompleted, TimeSpan.FromSeconds(15)), "the guest joined");
        var (lobby, why) = task.Result;
        Assert.True(lobby is not null, why);
        return lobby!;
    }

    /// <summary>[0.8.4.4] What is said after a watched duel is read from its first word, and its button is on the page.</summary>
    [Fact]
    public void A_long_line_of_news_wraps_beside_its_button() => Sta.Run(() =>
    {
        using var host = Host();
        var page = new LobbyScreen(host);
        for (int i = 0; i < 3; i++) page.AddNews(Replay.WonLine("Ben against a computer wizard with a very long name indeed", 1), ("Save replay", () => "Saved"));
        Sta.Layout(page, 1280, 720);
        var buttons = Sta.Descendants(page).OfType<System.Windows.Controls.Primitives.ButtonBase>().Where(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "NewsAction").ToArray();
        const string Line = "A computer wizard with a very long name indeed won the duel you watched.";
        var lines = Sta.Descendants(page).OfType<System.Windows.Controls.TextBlock>().Where(t => t.Text == Line).ToArray();
        Assert.Equal((3, 3), (buttons.Length, Sta.Words(page).Count(t => t == Line)));
        Assert.All(buttons.Concat<System.Windows.FrameworkElement>(lines), e =>
        {
            Assert.Null(System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(e));
            var at = e.TransformToAncestor(page).TransformBounds(new System.Windows.Rect(e.RenderSize));
            Assert.True(at.Left > 0 && at.Right <= 1280, $"{at}");
        });
    });

    /// <summary>The page is that of an ordinary duel: its rules can be changed; in the new look the places across are there to sit on.</summary>
    private static bool Ordinary(LobbyScreen page) => ArcanaDuel.Art.NewLook.On ? Sta.Ids(page, "Place1").Length > 0 : page.OrdinaryRulesShown;

    [Fact]
    public void A_host_goes_to_the_Bosses_page_then_Standard_then_Challenge_then_Duel_and_the_lobby_and_screen_follow() => Sta.Run(() =>
    {
        using var host = Host();
        var ordinary = new LobbyScreen(host);
        Sta.Layout(ordinary, 1280, 720);
        string ordinaryRules = ordinary.RulesText;                     // "PvP, 2 a side, level 20, easy computer wizards"
        Assert.Null(ordinary.OpenBossList);                            // CONTROL: the Duel page never opens the list by itself
        Assert.True(Ordinary(ordinary));

        host.GoTo(LobbyStep.Bosses);                                   // what the host's Go on the modes page does
        var page = new LobbyScreen(host);
        Sta.Layout(page, 1280, 720);
        Assert.Null(host.State.Boss);
        Assert.NotNull(page.OpenBossList);                             // the list opens by itself on the Bosses page; opening it changes nothing yet
        if (!ArcanaDuel.Art.NewLook.On) Assert.False(Ordinary(page));               // in the new look the places are still there, under the list
        Assert.Equal("Boss fights: the host is choosing one.", page.RulesText);
        Assert.Equal("Choose a boss fight first.", page.HintText);
        Assert.Empty(page.BossSideIds);
        // The old Off / Standard / Challenge row of the lobby is gone (0.8.4.1, item 1): the list has them now. The three tabs are gone too (0.8.4.2).
        Assert.DoesNotContain(Sta.Descendants(page).OfType<System.Windows.FrameworkElement>(),
            e => System.Windows.Automation.AutomationProperties.GetAutomationId(e) is "LobbyBossOff" or "LobbyBossStandard" or "LobbyBossChallenge" or "ModeDuels" or "ModeTournament" or "ModeBossFights");

        // Standard: the choice in the list calls SetBoss (the lobby becomes a boss fight), and Refresh reflects it.
        ChooseBoss(page, BossMode.Standard);
        Assert.Equal(BossMode.Standard, host.State.Boss);              // CONTROL: the choice really calls SetBoss (else this stays null)
        Assert.Null(page.OpenBossList);                                // and the list closes
        page.Refresh();
        Sta.Layout(page, 1280, 720);
        Assert.Equal("Boss fight (Standard), 4 wizards vs 8 bosses, level 150", page.RulesText);
        Assert.NotEqual(ordinaryRules, page.RulesText);               // CONTROL: Refresh does not ignore state.Boss
        Assert.Equal(8, page.BossSideIds.Count);
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}"), page.BossSideIds);
        Assert.All(page.BossSideIds, id => Assert.DoesNotContain(".challenge", id));
        Sta.Layout(page, 1280, 720);
        Assert.False(Ordinary(page));                                 // the ordinary-rules groups hide
        Assert.Equal("Nobody has joined yet.", page.HintText);        // the start hint still reads sensibly (a boss lobby needs a guest)

        // Challenge: the same eight, now the challenge ids.
        ChooseBoss(page, BossMode.Challenge);
        Assert.Equal(BossMode.Challenge, host.State.Boss);
        page.Refresh();
        Assert.Equal("Boss fight (Challenge), 4 wizards vs 8 bosses, level 150", page.RulesText);
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}.challenge"), page.BossSideIds);
        Assert.All(page.BossSideIds, id => Assert.EndsWith(".challenge", id));

        // Back to the Duel page: an ordinary lobby again.
        host.GoTo(LobbyStep.Duel);
        Assert.Null(host.State.Boss);
        var again = new LobbyScreen(host);
        Sta.Layout(again, 1280, 720);
        Assert.DoesNotContain("Boss fight", again.RulesText);         // an ordinary lobby again (SetBoss(null) clears the boss but keeps PvE/4)
        Assert.True(Ordinary(again));
        Assert.Empty(again.BossSideIds);
        Assert.Null(again.OpenBossList);

        // The Tournament page leaves a boss fight too (a boss lobby is never a tournament), and the Duel page leaves the tournament.
        host.GoTo(LobbyStep.Bosses);
        var bosses = new LobbyScreen(host);
        Sta.Layout(bosses, 1280, 720);
        ChooseBoss(bosses, BossMode.Standard);
        Assert.NotNull(host.State.Boss);
        host.GoTo(LobbyStep.Tournament);
        Assert.Null(host.State.Boss);
        Assert.NotNull(host.State.Tournament);
        host.GoTo(LobbyStep.Duel);
        Assert.Null(host.State.Tournament);
    });

    [Fact]
    public void The_list_in_the_lobby_closes_unchosen_as_Back_and_cannot_pick_bosses_the_card_file_lacks() => Sta.Run(() =>
    {
        using var host = Host();
        host.GoTo(LobbyStep.Bosses);
        var page = new LobbyScreen(host);
        Sta.Layout(page, 1280, 720);
        bool back = false;
        page.BackWanted += () => back = true;
        var close = Sta.Descendants(page).OfType<System.Windows.Controls.Primitives.ButtonBase>().Single(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "BossListClose");
        close.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Null(page.OpenBossList);
        Assert.Null(host.State.Boss);                                  // closing is not choosing
        Assert.True(back);                                             // with no fight chosen it is the host's Back: everybody returns to the modes page

        // A card file with the standard bosses only: Challenge is dimmed and cannot be picked, so Choose with it picked stays off.
        var bare = Pack with { Characters = Pack.Characters.Where(c => !c.Id.EndsWith(".challenge", StringComparison.Ordinal)).ToArray() };
        var list = new BossList(bare, inLobby: true);
        Sta.Layout(list, 1280, 720);
        Tap(list.ModePicks.Single(p => p.Mode == BossMode.Challenge).Pick);
        Assert.Equal(BossMode.Standard, list.Mode);                    // CONTROL: with the full pack the same tap picks Challenge (next lines)
        Sta.Layout(list, 1280, 720);
        Assert.True(list.ModePicks.Single(p => p.Mode == BossMode.Challenge).Pick is var pick && (pick.Opacity < 1 || !pick.IsEnabled));
        var whole = new BossList(Pack, inLobby: true);
        Sta.Layout(whole, 1280, 720);
        Tap(whole.ModePicks.Single(p => p.Mode == BossMode.Challenge).Pick);
        Assert.Equal(BossMode.Challenge, whole.Mode);
    });

    [Fact]
    public void More_than_four_people_in_the_lobby_the_boss_list_says_why_and_chooses_nothing() => Sta.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using var host = Host();
        var guests = new[] { "Ben", "Cleo", "Odo", "Pip" }.Select(n => Guest(host, n, "storm")).ToArray();
        try
        {
            Assert.True(Sta.Pump(() => host.State.People.Count == 5, TimeSpan.FromSeconds(10)), "five people");
            host.GoTo(LobbyStep.Bosses);
            var page = new LobbyScreen(host);
            Sta.Layout(page, 1280, 720);
            var list = page.OpenBossList!;
            Assert.NotNull(list.Blocked);
            Assert.Contains("room for 4 wizards", list.Blocked);
            Assert.Contains("5 people", list.Blocked);
            Assert.Contains(Sta.Words(list), t => t == list.Blocked);     // said plainly in the list, not only in a tip
            Assert.All(list.Entries, e => Assert.False(e.Choose.IsEnabled));
            Assert.Equal(list.Blocked, Assert.Single(list.Entries).Choose.ToolTip);
            Assert.Contains("5 people are here", page.HintText);
            Assert.Null(host.State.Boss);

            // CONTROL: four people can fight the bosses together; the same list lets the fight be chosen.
            guests[3].Dispose();
            Assert.True(Sta.Pump(() => host.State.People.Count == 4, TimeSpan.FromSeconds(10)), "four people");
            page.Refresh();
            Assert.Null(page.OpenBossList!.Blocked);
            Assert.All(page.OpenBossList.Entries, e => Assert.True(e.Choose.IsEnabled));
            ChooseBoss(page, BossMode.Standard);
            Assert.Equal(BossMode.Standard, host.State.Boss);
        }
        finally { foreach (var g in guests) g.Dispose(); }
    });

    [Fact]
    public void A_guest_sees_the_boss_fight_the_host_chose_and_sits_on_team_zero() => Sta.Run(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using var host = Host();
        using var guest = Guest(host, "Ben", "storm");
        Assert.True(Sta.Pump(() => host.State.People.Count == 2 && guest.State.People.Count == 2, TimeSpan.FromSeconds(10)), "both see two people");

        host.SetBoss(BossMode.Challenge);
        Assert.True(Sta.Pump(() => guest.State.Boss == BossMode.Challenge, TimeSpan.FromSeconds(10)), "the boss mode travels to the guest");

        var guestPage = new LobbyScreen(guest);                        // a guest page: no host controls
        Sta.Layout(guestPage, 1280, 720);
        Assert.DoesNotContain(Sta.Descendants(guestPage).OfType<System.Windows.FrameworkElement>(),
            e => System.Windows.Automation.AutomationProperties.GetAutomationId(e) == "ChangeBossFight");      // a guest has no host controls
        Assert.Null(guestPage.OpenBossList);
        Assert.Equal("Boss fight (Challenge), 4 wizards vs 8 bosses, level 150", guestPage.RulesText);
        Assert.Equal(8, guestPage.BossSideIds.Count);
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}.challenge"), guestPage.BossSideIds);
        Assert.Equal(0, guest.Me.Place.Team);                          // a boss lobby seats everyone on team 0

        // CONTROL: back to an ordinary lobby, the guest's screen stops reading as a boss fight.
        host.SetBoss(null);
        Assert.True(Sta.Pump(() => guest.State.Boss is null, TimeSpan.FromSeconds(10)), "the guest hears it is ordinary again");
        var ordinary = new LobbyScreen(guest);
        Sta.Layout(ordinary, 1280, 720);
        Assert.Empty(ordinary.BossSideIds);
        Assert.DoesNotContain("Boss fight", ordinary.RulesText);
    });
}
