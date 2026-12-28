using System.IO;
using System.Reflection;
using System.Windows;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>[task 7.9] The rooms, the page before a fight, fleeing, the room pictures and the save copies of a run with others, in the real windows.</summary>
public sealed partial class CoopF2ScreenTests
{
    /// <summary>A seed, a duel of its first row and, after it is won, a "?" that is an ambush.</summary>
    private static (int Seed, int Duel, int Ambush) DuelThenAmbush(MainWindow host)
    {
        var roster = host.Lobby!.State.RunRoster(RoguelikeMode.Coop).Select(p => (p.Id, p.Name, (string?)p.School)).ToArray();
        for (int seed = 1; seed < 4000; seed++)
        {
            var s = RogueSession.StartCoop(1, seed, Pack, roster, 0);
            if (s.LegalNodes().FirstOrDefault(n => n.Kind == EventKind.Duel) is not { } duel || !Enter(s, duel.Id)) continue;
            if (s.LegalNodes().FirstOrDefault(n => n.Kind == EventKind.Mystery && Mystery.Roll(s.RunOf(0), n).Kind == MysteryKind.Ambush) is { } ambush) return (seed, duel.Id, ambush.Id);
        }
        throw new InvalidOperationException("no such road");
    }

    /// <summary>A seed whose first row leads to a room of this sort, and that room.</summary>
    private static (int Seed, int Room) FirstRoom(MainWindow host, Func<Run, MapNode, bool> wanted)
    {
        var roster = host.Lobby!.State.RunRoster(RoguelikeMode.Coop).Select(p => (p.Id, p.Name, (string?)p.School)).ToArray();
        for (int seed = 1; seed < 4000; seed++)
        {
            var s = RogueSession.StartCoop(1, seed, Pack, roster, 0);
            if (s.LegalNodes().FirstOrDefault(n => wanted(s.RunOf(0), n)) is { } room) return (seed, room.Id);
        }
        throw new InvalidOperationException("no such first room");
    }

    /// <summary>One flees and watches, with nothing to press but the way out of watching; when the other flees too both are on the map and the room is behind them.</summary>
    [Fact]
    public void One_flees_and_watches_and_when_all_have_fled_the_party_is_on_the_map() => Sta.Run(() =>
    {
        var (host, guest) = Joined();
        try
        {
            var (seed, room) = FirstRoom(host, (_, n) => n.Kind == EventKind.Duel);
            Started(seed, host, guest);
            Vote(host, room);
            Vote(guest, room);
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen && host.Session is not null && guest.Session is not null, Wait), "the fight");
            guest.Session!.Flee();
            Assert.True(Sta.Pump(() => guest.Content is DuelScreen { IsWatching: true }, Wait), $"Ben watches: {guest.Content}");
            Assert.True(host.Content is DuelScreen { IsWatching: false });                 // CONTROL: the other fights on
            host.Session!.Flee();
            Assert.True(Sta.Pump(() => host.Content is RunMapPage && guest.Content is RunMapPage, Wait), $"{host.Content} / {guest.Content}");
            Assert.Equal(new[] { room }, host.MultiView!.Me.Done);
            Assert.Equal(new[] { room }, guest.MultiView!.Me.Done);
        }
        finally { guest.SaveAndClose(); host.SaveAndClose(); }
    });

    /// <summary>The page before a "?" fight: the enemies and "An ambush!" are said, whoever pressed Fight waits for the others by name, and then the fight begins.</summary>
    [Fact]
    public void The_page_before_a_question_marks_fight_waits_for_everybody() => Sta.Run(() =>
    {
        var (host, guest) = Joined();
        try
        {
            var (seed, duel, room) = DuelThenAmbush(host);
            Started(seed, host, guest);
            Walk(host, guest, new[] { duel });
            Vote(host, room);
            Vote(guest, room);
            Assert.True(Sta.Pump(() => host.MultiView!.Phase == RoguePhase.BeforeFight && guest.MultiView!.Phase == RoguePhase.BeforeFight, Wait));
            Sta.Pump(() => false, TimeSpan.FromMilliseconds(120));
            var page = Page<RogueBoardPage>(host);
            Assert.Equal(RunWords.Before(host.MultiView!.Ahead!).Title, page.Title);
            Press(host, "EventFight");
            Assert.True(Sta.Pump(() => host.Content is RogueBoardPage p && !Btn(p, "EventFight").IsEnabled, Wait));
            Assert.Contains("Ben", Btn(Page<RogueBoardPage>(host), "EventFight").ToolTip?.ToString());
            Assert.IsNotType<DuelScreen>(guest.Content);
            Press(guest, "EventFight");
            Assert.True(Sta.Pump(() => host.Content is DuelScreen && guest.Content is DuelScreen, Wait), "the fight begins");
        }
        finally { guest.SaveAndClose(); host.SaveAndClose(); }
    });

    /// <summary>The backpack of a solo run opens on the Save tab, and the tab can be drawn again.</summary>
    [Fact]
    public void A_solo_backpack_opens_on_the_save_tab() => Sta.Run(() =>
    {
        var map = new RunMapPage(RogueShots.CoopView().Me, PlaySpeed.Normal, Pack, false, false, false);
        map.OpenBackpack(BackpackPopup.Tab.Save);
        map.Popup!.Show(BackpackPopup.Tab.Save);
        Sta.Layout(map, 1280, 720);
        Assert.True(Has(map, "BackpackSaveQuit"));
        Assert.False(Has(map, "BackpackLeaveRun"));
    });

    /// <summary>In a low window the settings scroll, so the last switch can be reached.</summary>
    [Fact]
    public void The_backpacks_settings_fit_a_low_window() => Sta.Run(() =>
    {
        var coop = RogueShots.CoopView();
        var map = RogueShots.MapWith(coop.Me, coop, 0, competitive: true);
        map.OpenBackpack(BackpackPopup.Tab.Settings);
        Sta.Layout(map, 1280, 720);
        if (ArcanaDuel.Art.NewLook.On)          // the page is fitted to the window: every switch is on it
        {
            var all = All<System.Windows.Controls.Primitives.ButtonBase>(map.Popup!).ToArray();
            Assert.True(all.Length >= 5, $"{all.Length} boards");
            Assert.All(all, b => Assert.InRange(b.TranslatePoint(new Point(0, b.ActualHeight), map).Y, 0, 720));
        }
        else
        {
            var box = All<System.Windows.Controls.ScrollViewer>(map.Popup!).Single();
            Assert.True(box.ScrollableHeight > 0);
            Assert.True(box.TranslatePoint(new Point(0, box.ActualHeight), map).Y < 700);
        }
        Assert.Contains(Words(map.Popup!), w => w.Contains("online-runs", StringComparison.Ordinal));
        Assert.DoesNotContain(Words(map.Popup!), w => w.Contains("beside your saved run", StringComparison.Ordinal));
    });

    /// <summary>Every room of the pictures: a choice is asked for before the way on, and a dungeon somebody fled from has no prize and no choice.</summary>
    [Fact]
    public void A_room_with_an_open_choice_shuts_the_way_on() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        foreach (var (name, view, pack) in RogueShots.Rooms(RogueShots.CoopView(), PooledPack()).Where(r => r.View.Ahead is null))
        {
            var page = RogueScreens.CoopNode(view, 0, lobby, pack, new CoopNodeState());
            Sta.Layout(page, 1280, 720);
            string id = name == "dungeon-prize" ? "TakePrize" : "NodeLeave";
            bool open = name is "dungeon-prize-taken" or "dungeon-fled" or "story-chosen";
            Assert.True(open == Btn(page, id).IsEnabled, name);
            if (name == "dungeon-fled") Assert.Contains(Words(page), w => w.Contains("no prize for you", StringComparison.Ordinal));
            if (name == "chest") Assert.Contains(Words(page), w => w.Contains($"You gain {RunEvents.ChestXp(25)} XP.", StringComparison.Ordinal));
            if (name == "story") Assert.Contains(RunWords.StorySurprise, Words(page));
        }
    });

    /// <summary>The list of the room pictures opens in the place of the others' board and closes again, in both kinds of run. A solo map shows it always.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_room_pictures_open_on_the_map_of_a_run_with_others(bool competitive) => Sta.Run(() =>
    {
        var coop = RogueShots.CoopView();
        if (ArcanaDuel.Art.NewLook.On && competitive) coop = coop with { Mode = RoguelikeMode.Competitive };          // the new map asks the run which kind it is
        var map = RogueShots.MapWith(coop.Me, coop, 0, competitive);
        string kind = RunParts.KindName(EventKind.Campfire), other = coop.Party[1].Name;
        Sta.Layout(map, 1280, 720);
        if (ArcanaDuel.Art.NewLook.On)
        {
            kind = "Rest or train";                  // what the campfire is for, beside its picture
            if (!competitive) { Assert.Contains(kind, Words(map)); Assert.False(Has(map, "MapPictures")); return; }          // the map of a party has room for both
        }
        Assert.DoesNotContain(kind, Words(map));
        Click(Btn(map, "MapPictures"));
        Sta.Layout(map, 1280, 720);
        Assert.Contains(kind, Words(map));
        if (!competitive) Assert.DoesNotContain(Words(map), w => w.StartsWith(other, StringComparison.Ordinal));
        Click(Btn(map, "MapPictures"));
        Sta.Layout(map, 1280, 720);
        Assert.DoesNotContain(kind, Words(map));
        var solo = new RunMapPage(coop.Me, PlaySpeed.Normal, Pack, false, false, false);
        Sta.Layout(solo, 1280, 720);
        Assert.Contains(kind, Words(solo));
        Assert.False(Has(solo, "MapPictures"));
    });

    /// <summary>"Keep a copy of the run save at every reward pick" in a competitive run: a copy per pick that opens as a run, in the folder of the runs with others. Off: none.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_competitive_pick_keeps_a_copy_of_the_run(bool keep)
    {
        Sta.Run(() =>
        {
            string tag = "copy" + keep, folder = Path.Combine(_root, tag + "-one");
            Directory.CreateDirectory(folder);
            new Settings { Speed = PlaySpeed.Instant, KeepRunSaveCopyAtEveryRewardPick = keep }.Save(folder);
            var (host, guest) = CompetitiveOnTheMap(tag);
            try
            {
                string copies = Path.Combine(folder, "online-runs", RunStore.CopiesFolder);
                int Count() => Directory.Exists(copies) ? Directory.GetFiles(copies, "*.json").Length : 0;
                Assert.Equal(keep ? 1 : 0, Count());                                          // the start pack
                var run = (Run)typeof(MainWindow).GetField("_mRun", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
                var first = Runs.NextNodes(run)[0];
                Reflect(host, "MultiAfterStep", first, new StepResult(run, RunOver: false, OffersReward: true) { Won = true });
                Assert.True(Sta.Pump(() => host.Content is RewardPickPage, Wait));
                TakeOffer(host);
                Assert.Equal(keep ? 2 : 0, Count());
                if (!keep) return;
                string back = Path.Combine(_root, tag + "-back");
                Directory.CreateDirectory(back);
                File.Copy(Directory.GetFiles(copies, "*.json").Order(StringComparer.Ordinal).Last(), Path.Combine(back, "rogue-roostercat.json"));
                Assert.True(new RunStore(back).TryLoad("RoosterCat", out var held, out _));
                Assert.Equal(run.Seed, held!.Seed);
                Assert.True(held.Collection.Values.Sum() > run.Collection.Values.Sum(), "with the card just picked");
            }
            finally { guest.SaveAndClose(); host.SaveAndClose(); }
        });
    }
}
