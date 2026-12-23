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

    private static DuelSession SessionOf(DuelScreen screen) => (DuelSession)typeof(DuelScreen).GetField("_session", Hidden)!.GetValue(screen)!;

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

    /// <summary>[2026-12-22] Two real games in one co-op run, the way two players lost their cards: the guest clears the deck in the deck editor, the host with the button of the backpack. The cards of the start are
    /// in the collection afterwards, in both games, and stay there when the deck is built and cleared again.</summary>
    [Fact]
    public void A_deck_cleared_online_keeps_its_cards_in_both_games() => Sta.Run(() =>
    {
        var (host, guest) = RunBegun(RoguelikeMode.Coop);
        Sketch.Answer = _ => true;
        try
        {
            Run RunIn(MainWindow w, int player) => w.Lobby!.RogueState!.RunOf(player);
            void Clear(MainWindow w, bool inTheEditor)
            {
                int me = w.Lobby!.MyId;
                var before = RunIn(w, me);
                var had = before.Deck!.Cards.Concat(before.Deck.SideCards).GroupBy(c => c.SpellId).ToDictionary(g => g.Key, g => g.Sum(c => c.Copies));
                Assert.NotEmpty(had);
                Assert.Contains(had, c => before.Collection.GetValueOrDefault(c.Key) < c.Value);            // CONTROL: without the fix these are gone
                Page<RunMapPage>(w).OpenBackpack(BackpackPopup.Tab.Deck);
                if (inTheEditor)
                {
                    Press(w, "BackpackEditDeck");
                    Press(w, "ClearDeck");
                    Press(w, "Done");
                }
                else Press(w, "BackpackClearDeck");
                foreach (var game in new[] { host, guest })
                {
                    Assert.True(Sta.Pump(() => RunIn(game, me).Deck!.Cards.Count == 0, Wait), "the deck is empty in both games");
                    Assert.All(had, c => Assert.True(RunIn(game, me).Collection.GetValueOrDefault(c.Key) >= c.Value, $"{c.Key}: {RunIn(game, me).Collection.GetValueOrDefault(c.Key)} of {c.Value}"));
                }
                // The deck goes together again and is cleared once more: no card more and none less.
                var kept = RunIn(w, me).Collection.OrderBy(c => c.Key).ToArray();
                w.Lobby.EditDeck(before.Deck);
                Assert.True(Sta.Pump(() => new[] { host, guest }.All(g => RunIn(g, me).Deck!.Cards.Count == before.Deck.Cards.Count), Wait), "the same deck can be built again");
                w.Lobby.EditDeck(DeckRules.Clear(before.Deck));
                Assert.True(Sta.Pump(() => new[] { host, guest }.All(g => RunIn(g, me).Deck!.Cards.Count == 0), Wait));
                foreach (var game in new[] { host, guest }) Assert.Equal(kept, RunIn(game, me).Collection.OrderBy(c => c.Key));
            }
            Clear(guest, inTheEditor: true);
            Clear(host, inTheEditor: false);
        }
        finally { Sketch.Answer = null; guest.SaveAndClose(); host.SaveAndClose(); }
    });

    /// <summary>[2026-12-22] The host does not answer: the page says so and takes no clicks. The line goes: the page of a lost line names what may be lost, and after the return the player hears what they have to do again.</summary>
    [Fact]
    public void What_the_host_did_not_answer_locks_the_page_and_is_not_lost_without_a_word() => Sta.Run(() =>
    {
        var (host, guest) = RunBegun(RoguelikeMode.Coop);
        try
        {
            var open = (OpenChoices)typeof(GuestLobby).GetField("_open", Hidden)!.GetValue(guest.Lobby)!;
            var gear = guest.MultiPack.Gear[0];
            var sale = new OpenChoice(RogueChoiceKind.Bazaar, RogueSession.BazaarSellGear + gear.Id);
            Assert.True(open.Add(sale));
            Assert.Null(guest.Banner);                                                  // CONTROL: a moment is nothing to speak of
            Assert.True(Sta.Pump(() => guest.Banner is not null, Wait));
            Assert.Equal("Not sent yet: the host does not answer. Wait a moment.", guest.Banner);
            Assert.False(((FrameworkElement)guest.Content).IsEnabled);
            Assert.Null(host.Banner);
            open.Take(sale);
            Assert.True(Sta.Pump(() => guest.Banner is null && ((FrameworkElement)guest.Content).IsEnabled, Wait), "all is well again");

            Assert.True(open.Add(sale));
            var lost = CutTheLine(guest);
            Assert.Contains($"Perhaps lost: the sale of {gear.Name}.", lost.Words);
            Assert.True(BackByItself(guest));
            Assert.True(Sta.Pump(() => guest.Banner is not null, Wait));
            Assert.Equal($"The host never heard of the sale of {gear.Name}. Do it again if you still want it.", guest.Banner);
            Assert.True(((FrameworkElement)guest.Content).IsEnabled);
        }
        finally { guest.SaveAndClose(); host.SaveAndClose(); }
    });

    [Fact]
    public void A_lost_line_in_a_coop_run_says_so_and_the_game_comes_back_by_itself_onto_the_map() => Sta.Run(() =>
    {
        var (host, guest) = RunBegun(RoguelikeMode.Coop);
        try
        {
            int id = guest.Lobby!.Me.Id;
            var lost = CutTheLine(guest);
            Assert.StartsWith("The line was lost|Your place in the run with RoosterCat is kept", lost.Words);
            Assert.Contains("In a fight the others wait for you for up to a minute. Then the computer plays your wizard until you are back.", lost.Words);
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

            // Lost again, in the fight: the host sees that it waits for him, and he is back in the same fight with his own hand.
            var first = (DuelScreen)guest.Content;
            CutTheLine(guest);
            Assert.True(Sta.Pump(() => Words(host.Content is DuelScreen d ? d : first).Any(t => t.StartsWith("Ben lost the line. The fight waits: ")), Wait), "the host sees it");
            Assert.True(BackByItself(guest));
            Assert.True(Sta.Pump(() => guest.Content is DuelScreen { IsWatching: false } again && again != first, Wait), $"in the fight again: {guest.Content.GetType().Name}");
            var fight = SessionOf((DuelScreen)guest.Content);
            Assert.True(Sta.Pump(() => fight.IsChoosing && !((DuelScreen)guest.Content).CatchingUp, Wait), "he chooses");
            Assert.True(Sta.Pump(() => !Words((DuelScreen)host.Content).Any(t => t.Contains("lost the line")), Wait), "nobody waits any more");

            // He flees it, and the line is lost once more: now he can only watch.
            guest.Lobby!.RogueDone(new DuelStep.DuelOver(1, 1, Fled: true) { Before = fight.View, After = fight.View });
            Assert.True(Sta.Pump(() => host.Lobby!.State.People.Any(p => p.Id == id && !p.InDuel), Wait), "the host heard it");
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
