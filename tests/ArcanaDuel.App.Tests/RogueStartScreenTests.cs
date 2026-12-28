using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>[task 7.8, user 2026-12-21: "you should be able to also spend points in multiplayer roguelike lobbies", "online should let you start on reached floors too"] Two windows joined for real: the floor and the
/// upgrades in the lobby, the picks at the start, what it costs, and the way back in between.</summary>
public sealed partial class RogueMultiplayerScreenTests
{
    private PlayerStore FilesOf(string computer) => new(Path.Combine(_root, computer, "players"));

    /// <summary>A player with 300 points (60 of score), this stash and these floors cleared, before the game opens.</summary>
    private void Rich(string computer, string name, int stash, int cleared)
    {
        var files = FilesOf(computer);
        var me = files.AddOnce(files.SignIn(name, out _)!, RunRecord.Of(Runs.New(99, "fire", 1, Pack) with { Score = new PlayerScore(Fights: 60), Stashed = stash }, false, DateTime.UtcNow));
        files.SetRogueFloors(me, cleared, out _);
    }
    private (int Points, int Stash) Has(string computer, string name) => FilesOf(computer).Find(name) is { } p ? (p.RunPoints, p.StashGold) : default;

    /// <summary>Every offer of the start until the map: the first kind of a pack to choose, all cards of the others. Gives how many there were.</summary>
    private int TakePacks(MainWindow w)
    {
        int taken = 0;
        for (; w.Content is RewardPickPage page && taken < 5; taken++)
        {
            Sta.Layout(page, 1280, 720);
            if (All<ButtonBase>(page).FirstOrDefault(b => Id(b).StartsWith("RewardPack_", StringComparison.Ordinal)) is { } kind) Click(kind);
            Press(w, "RewardTakeAll");
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(80));
        }
        return taken;
    }

    [Theory]
    [InlineData(RoguelikeMode.Coop)]
    [InlineData(RoguelikeMode.Competitive)]
    public void The_lobby_has_the_floor_and_the_upgrades_and_the_run_begins_with_what_each_bought(RoguelikeMode mode) => Sta.Run(() =>
    {
        Rich("one", "RoosterCat", stash: 0, cleared: 3);
        Rich("two", "Ben", stash: 150, cleared: 1);
        var (host, guest) = JoinedOnTheRoguelikePage(mode);
        try
        {
            // The floor: the host picks, up to the floor both have reached, and the page says whose floor it is not.
            var page = Page<RogueLobbyScreen>(host);
            Assert.Contains("Floor 3 is closed: Ben has not reached it.", page.FloorLine);
            Assert.Equal(new[] { true, true, false, false, false }, page.FloorButtons.Select(f => f.Pick.IsEnabled));
            TapOn(host, "RogueFloor_2");
            page.PickFloor(3);
            Assert.Equal(2, host.Lobby!.State.StartFloor);
            Assert.True(Sta.Pump(() => guest.Lobby!.State.StartFloor == 2, Wait));
            Assert.True(Sta.Pump(() => Sta.On(Page<RogueLobbyScreen>(guest).FloorButtons[1].Pick), Wait), "the guest sees the floor");
            Assert.All(Page<RogueLobbyScreen>(guest).FloorButtons, f => Assert.False(f.Pick.IsEnabled));          // and only looks

            // Ben buys all, RoosterCat the cards.
            Assert.Contains("You have 300 points.", Words(Page<RogueLobbyScreen>(guest)));
            foreach (string id in new[] { "RunUpgradeGear", "RunUpgradeCards" }) TapOn(guest, id);
            Press(guest, "RunGoldMost");
            Assert.Equal(new RunUpgrades(true, true, 150), Page<RogueLobbyScreen>(guest).Upgrades.Upgrades);
            TapOn(host, "RunUpgradeCards");
            int ben = guest.Lobby!.Me.Id;
            Assert.True(Sta.Pump(() => host.Lobby.State.People.Single(p => p.Id == ben).Take == new RunUpgrades(true, true, 150), Wait));
            Assert.Equal((300, 150), Has("two", "Ben"));                                                             // CONTROL: nothing is paid in the lobby

            Press(host, "StartRun");
            Assert.True(Sta.Pump(() => host.Content is RewardPickPage && guest.Content is StartGearPage, Wait), $"{host.Content.GetType().Name} / {guest.Content.GetType().Name}");
            Assert.Equal((100, 0), Has("two", "Ben"));
            Assert.Equal((200, 0), Has("one", "RoosterCat"));
            Assert.Equal((2, 150), (guest.MultiView!.Me.Arc, guest.MultiView.Me.Gold));
            Assert.True(Sta.Pump(() => host.Lobby.State.People.All(p => p.Take is null), Wait), "the next run starts with nothing bought");

            // The line goes before he picked: he is back at the same pick.
            CutTheLine(guest);
            Assert.True(BackByItself(guest));
            Assert.True(Sta.Pump(() => guest.Content is StartGearPage, Wait), $"the pick is still there: {guest.Content.GetType().Name}");
            string piece = Page<StartGearPage>(guest).Pieces[0];
            Press(guest, "StartGear_0");
            Assert.True(Sta.Pump(() => guest.Content is RewardPickPage, Wait), $"then the packs: {guest.Content.GetType().Name}");
            Assert.Equal(2, TakePacks(guest));
            Assert.Equal(2, TakePacks(host));
            Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait), $"{host.Content.GetType().Name} / {guest.Content.GetType().Name}");
            var mine = mode == RoguelikeMode.Coop ? host.Lobby!.RogueState!.RunOf(ben) : (Run)Field("_mRun").GetValue(guest)!;
            Assert.True(Sta.Pump(() => mode == RoguelikeMode.Competitive || host.Lobby!.RogueState!.RunOf(ben).ToPick is null, Wait));
            if (mode == RoguelikeMode.Coop) mine = host.Lobby!.RogueState!.RunOf(ben);
            Assert.Contains(piece, RunGear.Worn(mine, guest.MultiPack).Select(g => g.Id));
            Assert.Null(mine.ToPick);
            Assert.Equal((100, 0), Has("two", "Ben"));                                                               // the return cost nothing
            if (mode == RoguelikeMode.Coop) return;          // the bazaar of a party: CoopF3ScreenTests

            // A bazaar of the competitive run has the stash too, and the run goes on with what he put in.
            typeof(MainWindow).GetMethod("MultiEnterNode", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(guest, new object[] { mine.Map.Nodes.First(n => n.Row == 1) with { Kind = EventKind.Bazaar } });
            int gold = mine.Gold;
            Press(guest, "BazaarTab_Stash");
            Press(guest, "StashPut_50");
            Page<RunEventPage>(guest).Leave();
            Assert.True(Sta.Pump(() => guest.Content is RunMapPage, Wait), guest.Content.GetType().Name);
            var after = (Run)Field("_mRun").GetValue(guest)!;
            Assert.Equal((gold - 50, 50), (after.Gold, after.Stashed));
        }
        finally { guest.SaveAndClose(); host.SaveAndClose(); }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Points_that_are_gone_stop_the_start_say_so_and_the_choice_is_dropped(bool hosts) => Sta.Run(() =>
    {
        Rich("one", "RoosterCat", stash: 0, cleared: 0);
        Rich("two", "Ben", stash: 0, cleared: 0);
        var (host, guest) = JoinedOnTheRoguelikePage(RoguelikeMode.Coop);
        var (who, computer, name) = hosts ? (host, "one", "RoosterCat") : (guest, "two", "Ben");
        try
        {
            TapOn(who, "RunUpgradeGear");
            Assert.True(Sta.Pump(() => host.Lobby!.State.People.Count(p => p.Take is not null) == 1, Wait));
            FilesOf(computer).Spend(FilesOf(computer).Find(name)!, new RunUpgrades(true, true), 1, out _);
            FilesOf(computer).Spend(FilesOf(computer).Find(name)!, new RunUpgrades(true), 1, out _);
            var told = new List<string>();
            Sketch.Answer = text => { told.Add(text); return true; };
            Press(host, "StartRun");
            Assert.True(Sta.Pump(() => who.Content is RogueLobbyScreen s && !s.Upgrades.Upgrades.Gear && (hosts || told.Count == 2), Wait), string.Join(" | ", told));
            var page = Page<RogueLobbyScreen>(who);
            Assert.Null(who.Lobby!.Me.Take);
            Assert.Contains("You have 0 points.", Words(page));
            if (hosts) Assert.Contains(RunBankText.YouCanNotPay, Words(page)); else Assert.True(told.Any(t => t.Contains(RunBankText.YouCanNotPay)) && told.Any(t => t.Contains(RunBankText.CanNotPay("Ben"))), string.Join(" | ", told));
            Assert.Equal((0, 0), Has(computer, name));
            Assert.False(host.InMultiRun || guest.InMultiRun);
        }
        finally { Sketch.Answer = null; guest.SaveAndClose(); host.SaveAndClose(); }
    });

    [Fact]
    public void Who_sits_a_run_out_is_told_so_and_buys_nothing() => Sta.Run(() =>
    {
        using var host = Host();
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        var guests = Enumerable.Range(1, 4).Select(i => Guest(host, $"Guest{i}")).ToArray();
        try
        {
            Assert.True(Sta.Pump(() => guests[3].State.People.Count == 5 && guests[3].State.Roguelike == RoguelikeMode.Coop, Wait));
            foreach (var (lobby, plays) in new[] { ((Lobby)guests[3], false), (guests[0], true) })
            {
                var page = new RogueLobbyScreen(lobby);
                page.ShowPurse((300, 0));
                if (ArcanaDuel.Art.NewLook.On)
                {
                    Sta.Layout(page, 1280, 720);
                    Assert.Equal(plays, Sta.Ids(page, "RunUpgrade").Length > 0);
                    Assert.Equal(!plays, Sta.Words(page).Contains(RunBankText.SitsOut));
                    continue;
                }
                Assert.Equal(plays ? Visibility.Visible : Visibility.Collapsed, page.Upgrades.Visibility);
                Assert.Equal(!plays, All<TextBlock>(page).Single(t => t.Text == RunBankText.SitsOut).Visibility == Visibility.Visible);
            }
        }
        finally { foreach (var g in guests) g.Dispose(); }
    });
}
