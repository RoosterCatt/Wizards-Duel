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
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, EasyOpponent = true, PlayerSchool = "fire", Level = 20 }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private HostLobby Alone()
    {
        var lobby = HostLobby.Alone(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, EasyOpponent = true, PlayerSchool = "fire", Level = 20 }, out string? why);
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
        var p = new Point(e.RenderBounds.X + e.RenderBounds.Width / 2, e.RenderBounds.Y + e.RenderBounds.Height / 2);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: MouseButton.Left));
    }

    [Fact]
    public void A_host_picks_the_Boss_fights_tab_then_Standard_then_Challenge_then_Duels_and_the_lobby_and_screen_follow()
    {
        var host = Host();             // the tabs are for a lobby others can join (a lobby alone has none)
        var page = new LobbyScreen(host);
        var ui = Mount(page);
        string ordinaryRules = page.RulesText;                         // "PvP, 2 a side, level 20, gentle computer wizards"

        Assert.Null(host.State.Boss);
        Assert.True(page.OrdinaryRulesShown);
        Assert.Empty(page.BossSideIds);
        Assert.Equal(new[] { "Duels", "Tournament", "BossFights" }, page.ModePicks.Select(m => m.Id));     // the third tab (0.8.4.1, item 1)
        Assert.True(page.ModePicks.Single(p => p.Id == "Duels").Pick.On);
        Assert.Null(page.OpenBossList);

        // Boss fights opens the list; Standard is inside it and Fight this together makes the lobby that fight: the click calls SetBoss and Refresh reflects it.
        Click(ui, page.ModePicks.Single(p => p.Id == "BossFights").Pick);
        Assert.NotNull(page.OpenBossList);
        Assert.Null(host.State.Boss);                                  // opening the list changes nothing yet
        Frame(ui);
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
        Assert.True(page.ModePicks.Single(p => p.Id == "BossFights").Pick.On);        // the tab is lit while the lobby is a boss fight
        Assert.False(page.ModePicks.Single(p => p.Id == "Duels").Pick.On);
        Assert.Equal("Nobody has joined yet.", page.HintText);

        // Challenge: the challenge ids (the list opens on the mode the lobby has).
        Click(ui, page.ModePicks.Single(p => p.Id == "BossFights").Pick);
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

        // The Duels tab: an ordinary lobby again.
        Click(ui, page.ModePicks.Single(p => p.Id == "Duels").Pick);
        Assert.Null(host.State.Boss);
        page.Refresh();
        Frame(ui);
        Assert.DoesNotContain("Boss fight", page.RulesText);          // an ordinary lobby again (SetBoss(null) clears the boss but keeps PvE/4)
        Assert.True(page.OrdinaryRulesShown);
        Assert.Empty(page.BossSideIds);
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
        Assert.Empty(guestPage.ModePicks);                             // a guest has no tabs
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
