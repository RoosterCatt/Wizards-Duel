using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The boss fight chosen in the online duel lobby (boss-4v8.md): the host picks Off / Standard / Challenge, the lobby becomes a boss fight that
/// travels to every guest, and both the host's and the guest's <see cref="LobbyScreen"/> show the eight bosses on the other side and read as a boss
/// fight. The Gl2D twin of the App's <c>BossLobbyUiTests</c>, over real lobbies on this computer as lane O does.</summary>
public sealed class BossLobbyUiTests : IDisposable
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();

    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private HostLobby Host()
    {
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, Difficulty = Difficulty.Easy, PlayerSchool = "fire", Level = 20 }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private HostLobby Alone()
    {
        var lobby = HostLobby.Alone(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, Difficulty = Difficulty.Easy, PlayerSchool = "fire", Level = 20 }, out string? why);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name, string? school)
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}");
            await Task.Delay(5);
        }
    }

    private static UiHost Mount(Element page, int w = 1280, int h = 720)
    {
        var host = new UiHost(Fonts) { Root = page };
        Frame(host, w, h);
        return host;
    }

    private static void Frame(UiHost host, int w = 1280, int h = 720) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static void Click(UiHost host, Element e)
    {
        if (Seen.New) Frame(host);                 // a page that has just changed is drawn before anybody can click on it
        var p = Seen.Middle(e);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: MouseButton.Left));
    }

    [Fact]
    public void A_host_goes_to_the_Bosses_page_then_Standard_then_Challenge_then_Duel_and_the_lobby_and_screen_follow()
    {
        var host = Host();             // 0.8.4.2: the host's Go on the modes page is GoTo; the head has no tabs any more
        var ordinary = new LobbyScreen(host);
        Mount(ordinary);
        string ordinaryRules = ordinary.RulesText;                     // "PvP, 2 a side, level 20, easy computer wizards"
        Assert.Null(host.State.Boss);
        Assert.True(ordinary.OrdinaryRulesShown);
        Assert.Empty(ordinary.BossSideIds);
        Assert.Null(ordinary.OpenBossList);                            // CONTROL: the Duel page never opens the list by itself
        Assert.Null(ordinary.ChangeFightButton);

        host.GoTo(LobbyStep.Bosses);
        var page = new LobbyScreen(host);
        var ui = Mount(page);
        Assert.NotNull(page.OpenBossList);                             // the list opens by itself on the Bosses page; opening it changes nothing yet
        Assert.Null(host.State.Boss);
        Assert.False(page.OrdinaryRulesShown);
        Assert.Equal("Boss fights: the host is choosing one.", page.RulesText);
        Assert.Equal("Choose a boss fight first.", page.HintText);
        Assert.Empty(page.BossSideIds);

        // Standard is inside the list and Fight this together makes the lobby that fight: the click calls SetBoss and Refresh reflects it.
        var list = page.OpenBossList!;
        Click(ui, list.ModePicks.Single(p => p.Mode == BossMode.Standard).Pick);
        Click(ui, list.Entries.Single().Choose);
        Assert.Null(page.OpenBossList);                                // chosen: the list goes
        Assert.Equal(BossMode.Standard, host.State.Boss);              // CONTROL: the choice really calls SetBoss
        page.Refresh();
        Frame(ui);
        Assert.Equal("Boss fight (Standard), 4 wizards vs 8 bosses, level 150", page.RulesText);
        Assert.NotEqual(ordinaryRules, page.RulesText);               // CONTROL: Refresh does not ignore state.Boss
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}"), page.BossSideIds);
        Assert.All(page.BossSideIds, id => Assert.DoesNotContain(".challenge", id));
        Assert.False(page.OrdinaryRulesShown);
        Assert.Equal("Nobody has joined yet.", page.HintText);

        // Challenge: the Change fight board opens the list again, on the mode the lobby has.
        Click(ui, page.ChangeFightButton!);
        Frame(ui);
        list = page.OpenBossList!;
        Assert.Equal(BossMode.Standard, list.Mode);
        Click(ui, list.ModePicks.Single(p => p.Mode == BossMode.Challenge).Pick);
        Click(ui, list.Entries.Single().Choose);
        Assert.Equal(BossMode.Challenge, host.State.Boss);
        page.Refresh();
        Frame(ui);
        Assert.Equal("Boss fight (Challenge), 4 wizards vs 8 bosses, level 150", page.RulesText);
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}.challenge"), page.BossSideIds);
        Assert.All(page.BossSideIds, id => Assert.EndsWith(".challenge", id));

        // Back to the Duel page: an ordinary lobby again.
        host.GoTo(LobbyStep.Duel);
        Assert.Null(host.State.Boss);
        var again = new LobbyScreen(host);
        Mount(again);
        Assert.DoesNotContain("Boss fight", again.RulesText);         // an ordinary lobby again (SetBoss(null) clears the boss but keeps PvE/4)
        Assert.True(again.OrdinaryRulesShown);
        Assert.Empty(again.BossSideIds);
        Assert.Null(again.OpenBossList);

        // The Tournament page leaves a boss fight too (a boss lobby is never a tournament), and the Duel page leaves the tournament.
        host.GoTo(LobbyStep.Bosses);
        host.SetBoss(BossMode.Standard);
        Assert.NotNull(host.State.Boss);
        host.GoTo(LobbyStep.Tournament);
        Assert.Null(host.State.Boss);
        Assert.NotNull(host.State.Tournament);
        host.GoTo(LobbyStep.Duel);
        Assert.Null(host.State.Tournament);
    }

    [Fact]
    public void The_list_on_the_Bosses_page_closes_unchosen_as_Back_and_with_more_than_four_people_says_why_and_chooses_nothing()
    {
        var host = Host();
        host.GoTo(LobbyStep.Bosses);
        var page = new LobbyScreen(host);
        var ui = Mount(page);
        bool back = false;
        page.BackWanted += () => back = true;
        Click(ui, page.OpenBossList!.Close);
        Assert.Null(page.OpenBossList);
        Assert.Null(host.State.Boss);                                  // closing is not choosing
        Assert.True(back);                                             // with no fight chosen it is the host's Back: everybody returns to the modes page

        // CONTROL: with room (one person) the list has no reason and its Choose board is on.
        var open = new LobbyScreen(host);
        var openUi = Mount(open);
        Assert.Null(open.OpenBossList!.Blocked);
        Assert.True(open.OpenBossList.Entries.Single().Choose.IsEnabled);
    }

    [Fact]
    public async Task With_more_than_four_people_the_Bosses_list_says_why_and_choosing_changes_nothing()
    {
        var host = Host();
        var guests = new List<GuestLobby>();
        foreach (string n in new[] { "Ben", "Cleo", "Odo", "Pip" }) guests.Add(await Guest(host, n, "storm"));
        await Until(() => host.State.People.Count == 5, "five people");
        host.GoTo(LobbyStep.Bosses);
        var page = new LobbyScreen(host);
        var ui = Mount(page);
        var list = page.OpenBossList!;
        Assert.Contains("room for 4 wizards", list.Blocked);            // the reason is in the list
        Assert.False(list.Entries.Single().Choose.IsEnabled);
        Assert.Contains("room for 4 wizards", page.HintText);           // and the page repeats it
        Click(ui, list.Entries.Single().Choose);                         // a click on the dimmed board changes nothing
        Assert.Null(host.State.Boss);
    }

    [Fact]
    public async Task A_guest_sees_the_boss_fight_the_host_chose_and_sits_on_team_zero()
    {
        var host = Host();
        var guest = await Guest(host, "Ben", "storm");
        await Until(() => host.State.People.Count == 2 && guest.State.People.Count == 2, "both see two people");

        host.SetBoss(BossMode.Challenge);
        await Until(() => guest.State.Boss == BossMode.Challenge, "the boss mode travels to the guest");

        var guestPage = new LobbyScreen(guest);
        Mount(guestPage);
        Assert.Equal("Leave", guestPage.LeaveButton.Text);              // a guest has Leave (the host has Back), and no tabs
        Assert.Equal("Boss fight (Challenge), 4 wizards vs 8 bosses, level 150", guestPage.RulesText);
        Assert.Equal(BossFights.Schools.Select(s => $"boss.{s}.challenge"), guestPage.BossSideIds);
        Assert.Equal(0, guest.Me.Place.Team);

        // CONTROL: ordinary again, the guest's screen stops reading as a boss fight.
        host.SetBoss(null);
        await Until(() => guest.State.Boss is null, "the guest hears it is ordinary again");
        var ordinary = new LobbyScreen(guest);
        Mount(ordinary);
        Assert.Empty(ordinary.BossSideIds);
        Assert.DoesNotContain("Boss fight", ordinary.RulesText);
    }
}
