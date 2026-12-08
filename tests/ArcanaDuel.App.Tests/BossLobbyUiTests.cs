using System.Windows.Input;
using System.Windows.Threading;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Tests;

/// <summary>The boss fight chosen in the online duel lobby (boss-4v8.md): the host picks the Boss fights tab (0.8.4.1, item 1), chooses Standard or
/// Challenge in the list that opens, the lobby becomes a boss fight that travels to every guest, and both the host's and the guest's
/// <see cref="LobbyScreen"/> show the eight bosses on the other side and read as a boss fight. Built over real lobbies on this computer, as the lane O tests are.</summary>
public sealed class BossLobbyUiTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Tap(System.Windows.UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

    /// <summary>Picks the Boss fights tab, then Standard or Challenge in the list, then the fight: what a host does.</summary>
    private static void ChooseBoss(LobbyScreen page, BossMode mode)
    {
        Tap(page.ModePicks.Single(p => p.Id == "BossFights").Pick);
        var list = page.OpenBossList!;
        Assert.NotNull(list);
        Sta.Layout(page, 1280, 720);
        Tap(list.ModePicks.Single(p => p.Mode == mode).Pick);
        var (_, choose) = Assert.Single(list.Entries);
        choose.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    private static HostLobby Host(string name = "Hosty")
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, EasyOpponent = true, PlayerSchool = "fire", Level = 20 }, out string? why, port: 0);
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

    [Fact]
    public void A_host_picks_the_Boss_fights_tab_then_Standard_then_Challenge_then_Duels_and_the_lobby_and_screen_follow() => Sta.Run(() =>
    {
        using var host = Host();
        var page = new LobbyScreen(host);
        Sta.Layout(page, 1280, 720);
        string ordinaryRules = page.RulesText;                         // "PvP, 2 a side, level 20, gentle computer wizards"

        Assert.Null(host.State.Boss);
        Assert.True(page.OrdinaryRulesShown);
        Assert.Empty(page.BossSideIds);
        Assert.Equal(new[] { "Duels", "Tournament", "BossFights" }, page.ModePicks.Select(p => p.Id));
        Assert.True(page.ModePicks.Single(p => p.Id == "Duels").Pick.On);   // Duels is on at the start
        // The old Off / Standard / Challenge row of the lobby is gone (0.8.4.1, item 1): the list has them now.
        Assert.DoesNotContain(Sta.Descendants(page).OfType<System.Windows.FrameworkElement>(),
            e => System.Windows.Automation.AutomationProperties.GetAutomationId(e) is "LobbyBossOff" or "LobbyBossStandard" or "LobbyBossChallenge");

        // The tab opens the list; opening it changes nothing yet.
        Tap(page.ModePicks.Single(p => p.Id == "BossFights").Pick);
        Assert.NotNull(page.OpenBossList);
        Assert.Null(host.State.Boss);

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
        Assert.False(page.OrdinaryRulesShown);                        // the ordinary-rules groups hide
        Assert.True(page.ModePicks.Single(p => p.Id == "BossFights").Pick.On);
        Assert.False(page.ModePicks.Single(p => p.Id == "Duels").Pick.On);
        Assert.Equal("Nobody has joined yet.", page.HintText);        // the start hint still reads sensibly (a boss lobby needs a guest)

        // Challenge: the same eight, now the challenge ids.
        ChooseBoss(page, BossMode.Challenge);
        Assert.Equal(BossMode.Challenge, host.State.Boss);
        page.Refresh();
        Assert.Equal("Boss fight (Challenge), 4 wizards vs 8 bosses, level 150", page.RulesText);
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}.challenge"), page.BossSideIds);
        Assert.All(page.BossSideIds, id => Assert.EndsWith(".challenge", id));

        // Duels: an ordinary lobby again.
        Tap(page.ModePicks.Single(p => p.Id == "Duels").Pick);
        Assert.Null(host.State.Boss);
        page.Refresh();
        Assert.DoesNotContain("Boss fight", page.RulesText);          // an ordinary lobby again (SetBoss(null) clears the boss but keeps PvE/4)
        Assert.True(page.OrdinaryRulesShown);
        Assert.Empty(page.BossSideIds);
        Assert.True(page.ModePicks.Single(p => p.Id == "Duels").Pick.On);

        // The Tournament tab leaves a boss fight too (a boss lobby is never a tournament), and Duels leaves the tournament.
        ChooseBoss(page, BossMode.Standard);
        Tap(page.ModePicks.Single(p => p.Id == "Tournament").Pick);
        Assert.Null(host.State.Boss);
        Assert.NotNull(host.State.Tournament);
        Tap(page.ModePicks.Single(p => p.Id == "Duels").Pick);
        Assert.Null(host.State.Tournament);
    });

    [Fact]
    public void The_list_in_the_lobby_closes_unchosen_and_cannot_pick_bosses_the_card_file_lacks() => Sta.Run(() =>
    {
        using var host = Host();
        var page = new LobbyScreen(host);
        Sta.Layout(page, 1280, 720);
        Tap(page.ModePicks.Single(p => p.Id == "BossFights").Pick);
        var close = Sta.Descendants(page).OfType<System.Windows.Controls.Primitives.ButtonBase>().Single(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "BossListClose");
        close.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Null(page.OpenBossList);
        Assert.Null(host.State.Boss);                                  // closing is not choosing

        // A card file with the standard bosses only: Challenge is dimmed and cannot be picked, so Choose with it picked stays off.
        var bare = Pack with { Characters = Pack.Characters.Where(c => !c.Id.EndsWith(".challenge", StringComparison.Ordinal)).ToArray() };
        var list = new BossList(bare, inLobby: true);
        Sta.Layout(list, 1280, 720);
        Tap(list.ModePicks.Single(p => p.Mode == BossMode.Challenge).Pick);
        Assert.Equal(BossMode.Standard, list.Mode);                    // CONTROL: with the full pack the same tap picks Challenge (next lines)
        Assert.True(list.ModePicks.Single(p => p.Mode == BossMode.Challenge).Pick.Opacity < 1);
        var whole = new BossList(Pack, inLobby: true);
        Tap(whole.ModePicks.Single(p => p.Mode == BossMode.Challenge).Pick);
        Assert.Equal(BossMode.Challenge, whole.Mode);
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
        Assert.Empty(guestPage.ModePicks);                             // a guest has no tabs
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
