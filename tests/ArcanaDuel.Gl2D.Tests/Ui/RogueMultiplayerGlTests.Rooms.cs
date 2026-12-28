using System.Reflection;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>[task 7.9] The rooms, the page before a fight, fleeing, the room pictures and the save copies of a run with others, on the OpenGL screens.</summary>
public sealed partial class RogueMultiplayerGlTests
{
    /// <summary>Host and guest in a co-op run whose first row has such a room, both votes on it.</summary>
    private (AppRouter Host, AppRouter Guest, int Room) InTheFirstRoom(Func<RogueRun, MapNode, bool> wanted)
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        Pump(() => false, 0.3, host, guest);
        var roster = host.Lobby!.State.RunRoster(RoguelikeMode.Coop).Select(p => (p.Id, p.Name, (string?)p.School)).ToArray();
        for (int seed = 1; seed < 4000; seed++)
        {
            var s = RogueSession.StartCoop(1, seed, Pack, roster);
            if (s.LegalNodes().FirstOrDefault(n => wanted(s.RunOf(0), n)) is not { } room) continue;
            Assert.Null(((HostLobby)host.Lobby!).StartRoguelike(host.RoguePoolBytes, seed));
            TakeStartPacks(host, guest);
            Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest));
            host.Lobby.VotePath(room.Id);
            guest.Lobby!.VotePath(room.Id);
            return (host, guest, room.Id);
        }
        throw new InvalidOperationException("no such first room");
    }

    /// <summary>One flees and watches; when the other flees too both are on the map and the room is behind them.</summary>
    [Fact]
    public void One_flees_and_watches_and_when_all_have_fled_the_party_is_on_the_map()
    {
        var (host, guest, room) = InTheFirstRoom((_, n) => n.Kind == EventKind.Duel);
        Assert.True(Pump(() => host.Current is DuelScreen && guest.Current is DuelScreen && host.Session is not null && guest.Session is not null, host, guest), "the fight");
        guest.Session!.Flee();
        Assert.True(Pump(() => guest.Current is DuelScreen { IsWatching: true }, host, guest), $"Ben watches: {guest.CurrentRoute}");
        Assert.True(host.Current is DuelScreen { IsWatching: false });                 // CONTROL: the other fights on
        host.Session!.Flee();
        Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest), $"{host.CurrentRoute} / {guest.CurrentRoute}");
        Assert.Equal(new[] { room }, host.MultiView!.Me.Done);
        Assert.Equal(new[] { room }, guest.MultiView!.Me.Done);
    }

    /// <summary>The page before a "?" fight: whoever pressed Fight waits for the others by name, and then the fight begins.</summary>
    [Fact]
    public void The_page_before_a_question_marks_fight_waits_for_everybody()
    {
        int ambush = -1;
        var (host, guest, _) = InTheFirstRoom((run, n) =>
        {
            if (n.Kind != EventKind.Duel) return false;
            var s = RogueSession.StartCoop(1, run.Seed, Pack, new[] { (0, "RoosterCat", (string?)run.School), (1, "Ben", "fire") });
            foreach (int id in s.PartyIds) s.VotePath(id, n.Id);
            s.MoveTo(n.Id);
            s.ApplyFightResult(partyWon: true, new Dictionary<int, int>());
            ambush = s.LegalNodes().FirstOrDefault(m => m.Kind == EventKind.Mystery && Mystery.Roll(s.RunOf(0), m).Kind == MysteryKind.Ambush)?.Id ?? -1;
            return ambush >= 0;
        });
        Assert.True(Pump(() => host.Current is DuelScreen && guest.Current is DuelScreen && host.Session is not null && guest.Session is not null, host, guest), "the first fight");
        foreach (var r in new[] { host, guest }) r.Lobby!.RogueDone(new DuelStep.DuelOver(0, 3, false) { Before = r.Session!.View, After = r.Session.View });
        foreach (var r in new[] { host, guest })
            while (Pump(() => r.Current is RewardPickPage or RunMapPage, host, guest) && r.Current is RewardPickPage pick)
            {
                if (pick.IsPack) ClickButton(r, "Take them all"); else pick.Take(0);
                Pump(() => false, 0.1, host, guest);
            }
        Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest));
        foreach (var r in new[] { host, guest }) r.Lobby!.VotePath(ambush);
        static bool Ahead(AppRouter r) => r.Current is RogueBoardPage p && p.Buttons.ContainsKey("EventFight");
        Assert.True(Pump(() => Ahead(host) && Ahead(guest), host, guest), $"{host.CurrentRoute} / {guest.CurrentRoute}");
        Assert.Equal(RunWords.Before(host.MultiView!.Ahead!).Title, ((RogueBoardPage)host.Current).Title);
        ClickElement(host, ((RogueBoardPage)host.Current).Buttons["EventFight"]);
        Assert.True(Pump(() => Ahead(host) && !((RogueBoardPage)host.Current).Buttons["EventFight"].IsEnabled, host, guest));
        Assert.Contains("Ben", ((RogueBoardPage)host.Current).Buttons["EventFight"].ToolTip?.ToString());
        Assert.True(Ahead(guest));
        ClickElement(guest, ((RogueBoardPage)guest.Current).Buttons["EventFight"]);
        Assert.True(Pump(() => host.Current is DuelScreen && guest.Current is DuelScreen, host, guest), "the fight begins");
    }

    /// <summary>The backpack of a solo run opens on the Save tab, and the tab can be drawn again.</summary>
    [Fact]
    public void A_solo_backpack_opens_on_the_save_tab()
    {
        var map = new RunMapPage(RogueShots.CoopView().Me, PlaySpeed.Normal, Pack, false, false, false);
        Mount(map);
        map.OpenBackpack(BackpackPopup.Tab.Save);
        map.Popup!.Show(BackpackPopup.Tab.Save);
        Assert.NotNull(map.Popup.SaveQuitButton);
        Assert.Null(map.Popup.Online);
    }

    /// <summary>In a low window the settings scroll: nothing of them lies outside the board, and the last switch can be reached.</summary>
    [Fact]
    public void The_backpacks_settings_fit_a_low_window()
    {
        var coop = RogueShots.CoopView();
        var map = RogueShots.MapWith(coop.Me, coop, 0, competitive: true);
        Mount(map);
        map.OpenBackpack(BackpackPopup.Tab.Settings);
        Mount(map);
        if (Seen.New)          // the page is made to fit the window as a whole: nothing scrolls, everything is on it
        {
            Assert.Empty(All<ScrollViewer>(map.Popup!));
            Seen.EverythingHasItsRoom(map.Popup!, W, H, "settings");
            Assert.All(new[] { "BackpackSpeed_Normal", "BackpackAddWon_On", "BackpackEquipGear_On", "BackpackKeepCopy_On" }, id => Assert.True(HoverTip.OnScreen(Seen.The(map.Popup!, id)).Height >= 20, id));
            Assert.Contains(Words(map.Popup!), w => w.Contains("online-runs", StringComparison.Ordinal));
            return;
        }
        var box = All<ScrollViewer>(map.Popup!).Single();
        Assert.True(box.RenderBounds.Bottom <= H - 30, $"{box.RenderBounds} in {map.Popup!.RenderBounds}, height {box.Height}");
        box.ScrollToVerticalOffset(9999);
        Mount(map);
        Assert.True(box.VerticalOffset > 0);
        Assert.Contains(Words(map.Popup!), w => w.Contains("online-runs", StringComparison.Ordinal));
    }

    /// <summary>A choice is asked for before the way on, and a dungeon somebody fled from has no prize and no choice.</summary>
    [Fact]
    public void A_room_with_an_open_choice_shuts_the_way_on()
    {
        var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        _open.Add(lobby);
        var pools = RunPools.Parse(System.Text.Encoding.UTF8.GetString(ArcanaDuel.Content.SampleContent.DefaultRoguePoolBytes))!;
        foreach (var (name, view, pack) in RogueShots.Rooms(RogueShots.CoopView(), RunPools.Apply(Pack, pools)).Where(r => r.View.Ahead is null))
        {
            var page = RogueScreens.CoopNode(view, 0, lobby, pack, new CoopNodeState());
            Mount(page);
            bool open = name is "dungeon-prize-taken" or "dungeon-fled" or "story-chosen";
            Assert.True(open == page.Buttons[name == "dungeon-prize" ? "TakePrize" : "NodeLeave"].IsEnabled, name);
            if (name == "dungeon-fled") Assert.Contains(Words(page), w => w.Contains("no prize for you", StringComparison.Ordinal));
            if (name == "chest") Assert.Contains(Words(page), w => w.Contains($"You gain {RunEvents.ChestXp(25)} XP.", StringComparison.Ordinal));
            if (name == "story") Assert.Contains(RunWords.StorySurprise, Words(page));
        }
    }

    /// <summary>The list of the room pictures opens in the place of the others' board and closes again, in both kinds of run. A solo map shows it always.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_room_pictures_open_on_the_map_of_a_run_with_others(bool competitive)
    {
        var coop = RogueShots.CoopView() with { Mode = competitive ? RoguelikeMode.Competitive : RoguelikeMode.Coop };
        var map = RogueShots.MapWith(coop.Me, coop, 0, competitive);
        string kind = Seen.New ? "Rest or train" : RunParts.KindName(EventKind.Campfire);
        var ui = Mount(map);
        if (Seen.New && !competitive)          // there is room for both beside the map of a party
        {
            Assert.Contains(kind, Words(map));
            Assert.Null(map.PicturesButton);
            Seen.EverythingHasItsRoom(map, W, H, "map");
            return;
        }
        Assert.DoesNotContain(kind, Words(map));
        Click(ui, map.PicturesButton!);
        Frame(ui);
        Assert.Contains(kind, Words(map));
        Click(ui, map.PicturesButton!);
        Frame(ui);
        Assert.DoesNotContain(kind, Words(map));
        var solo = new RunMapPage(coop.Me, PlaySpeed.Normal, Pack, false, false, false);
        Mount(solo);
        Assert.Contains(kind, Words(solo));
        Assert.Null(solo.PicturesButton);
    }

    /// <summary>"Keep a copy of the run save at every reward pick" in a competitive run: a copy per pick, in the folder of the runs with others. Off: none.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_competitive_pick_keeps_a_copy_of_the_run(bool keep)
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        var settings = typeof(AppRouter).GetField("settings", BindingFlags.Instance | BindingFlags.NonPublic)!;
        settings.SetValue(host, ((Settings)settings.GetValue(host)!) with { KeepRunSaveCopyAtEveryRewardPick = keep });
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.Current is RewardPickPage && guest.Current is RewardPickPage, host, guest));
        foreach (var r in new[] { host, guest }) ClickButton(r, "Take them all");
        string copies = Path.Combine(_root, "one", "online-runs", RunStore.CopiesFolder);
        int Count() => Directory.Exists(copies) ? Directory.GetFiles(copies, "*.json").Length : 0;
        Assert.Equal(keep ? 1 : 0, Count());                                          // the start pack
        var run = host.MultiRun!;
        typeof(AppRouter).GetMethod("MultiAfterStep", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(host, new object[] { Runs.NextNodes(run)[0], new StepResult(run, RunOver: false, OffersReward: true) { Won = true } });
        Assert.True(Pump(() => host.Current is RewardPickPage, host, guest));
        var page = (RewardPickPage)host.Current;
        if (page.IsPack) ClickButton(host, "Take them all"); else page.Take(0);
        Assert.Equal(keep ? 2 : 0, Count());
    }
}
