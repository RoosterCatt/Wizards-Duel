using System.Collections;
using System.Reflection;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// [F3 Part 2, Gl2D] The online reward pipeline, save and resume, badges and the competitive hooks on the OpenGL screens (G1, G10-G15, G20, G21, G24, G25). The router is driven over a REAL lobby with a REAL
/// run session and real boards are pressed; what a test reads is what Play did. Where a state could not be reached by playing (a boss win, a story pack), <see cref="Force"/> puts the session in the state Play
/// itself would leave and tells the lobby's screen, exactly as the next step would. Each test has a CONTROL that fails when the rule breaks.
/// </summary>
public sealed partial class RogueMultiplayerGlTests
{
    private static int TotalCards(RogueRun run) => run.Collection.Values.Sum();

    /// <summary>Test seam: changes this computer's run session and then offers the lobby's step again (the screen hears it as it hears Play's own next step). The session's fields are private to Play.</summary>
    private static void Force(AppRouter router, Action<RogueSession> change)
    {
        var lobby = router.Lobby!;
        object gate = typeof(Lobby).GetField("Gate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(lobby)!;
        lock (gate)
        {
            change(StateOf(lobby));
            typeof(Lobby).GetMethod("OfferRogueStep", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(lobby, null);
        }
    }

    private static void SetOver(RogueSession s, bool cleared)
    {
        typeof(RogueSession).GetProperty("Phase")!.SetValue(s, RoguePhase.Over);
        typeof(RogueSession).GetProperty("Cleared")!.SetValue(s, cleared);
    }

    private static void SetOffers(RogueSession s, params RewardOffer[] offers)
    {
        ((IDictionary)PrivateMap(s, "_rewards"))[0] = offers;
        ((IDictionary)PrivateMap(s, "_tookReward")).Remove(0);
    }

    /// <summary>A lone host in a co-op run (settings tweaked), the start pack taken, on the map.</summary>
    private AppRouter LoneCoopOnTheMap(int seed, Func<Settings, Settings>? tweak = null, string computer = "one", bool withPool = false)
    {
        var host = Router(computer, "RoosterCat", tweak);
        ClickButton(host, "Play with others");
        ClickButton(host, "Open a lobby");
        ((ModesPage)host.Current).ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        host.Host.Layout(W, H);
        ClickButton(host, "Go");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RogueLobby, host));
        ((RogueLobbyScreen)host.Current).ModeButtons.Single(m => m.Mode == RoguelikeMode.Coop).Pick.Tap();
        Assert.True(Pump(() => host.Lobby!.State.Roguelike == RoguelikeMode.Coop, host));
        Assert.Null(((HostLobby)host.Lobby!).StartRoguelike(withPool ? host.RoguePoolBytes : null, seed));
        TakeStartPacks(host);
        Assert.True(Pump(() => host.Current is RunMapPage, host), $"{host.CurrentRoute}");
        return host;
    }

    // ---------------------------------------------------------------- G1 + G13: the start pack, and where a taken card goes

    [Fact]
    public void F3_G1_G13_a_coop_run_opens_with_each_wizards_start_pack_before_the_vote_and_each_card_goes_where_its_wizard_chose()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.Current is RewardPickPage && guest.Current is RewardPickPage, host, guest), $"{host.CurrentRoute} / {guest.CurrentRoute}");
        var (hp, gp) = ((RewardPickPage)host.Current, (RewardPickPage)guest.Current);
        Assert.True(hp.IsPack && gp.IsPack);
        Assert.True(hp.Cards.Count > 0);
        Assert.Equal(3, hp.DestinationButtons.Count);                                           // the solo page's 3-way choice, not the old "no run, no choice"
        // CONTROL (the gate): no map and no vote while the pack is not taken, and nothing is in the collection yet.
        Assert.False(host.Current is RunMapPage || guest.Current is RunMapPage);
        var (hostRun, guestRun) = (host.MultiView!.Me, guest.MultiView!.Me);
        var pack = host.MultiPack;
        var hostCards = hp.Cards.ToArray();
        var guestCards = gp.Cards.ToArray();
        var hostMain = Runs.GainCards(hostRun, hostCards, pack, CardDestination.MainDeck);
        var hostColl = Runs.GainCards(hostRun, hostCards, pack, CardDestination.Collection);
        Assert.NotEqual(DeckRules.Count(hostColl.Deck!, false), DeckRules.Count(hostMain.Deck!, false));      // the two choices differ for this wizard, so the test can tell them apart
        // The host wants the cards in the main deck, the guest only in the collection.
        ClickElement(host, hp.DestinationButtons[CardDestination.MainDeck]);
        ClickElement(guest, gp.DestinationButtons[CardDestination.Collection]);
        ClickButton(host, "Take them all");
        ClickButton(guest, "Take them all");
        Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest), $"{host.CurrentRoute} / {guest.CurrentRoute}");
        Assert.True(Pump(() => TotalCards(host.MultiView!.Me) == TotalCards(hostRun) + hostCards.Length && TotalCards(guest.MultiView!.Me) == TotalCards(guestRun) + guestCards.Length, host, guest), "the cards reached both wizards");
        Assert.Equal(DeckRules.Count(hostMain.Deck!, false), DeckRules.Count(host.MultiView!.Me.Deck!, false));      // the host's went into the deck
        Assert.Equal(DeckRules.Count(guestRun.Deck!, false), DeckRules.Count(guest.MultiView!.Me.Deck!, false));      // the guest's stayed out of it
    }

    [Theory]
    [InlineData(true, CardDestination.MainDeck)]
    [InlineData(false, CardDestination.Collection)]
    public void F3_G13_the_destination_starts_as_the_per_player_add_won_cards_setting_says(bool addWon, CardDestination expected)
    {
        var host = Router("one", "RoosterCat", s => s with { AddWonCardsToDeck = addWon });
        ClickButton(host, "Play with others");
        ClickButton(host, "Open a lobby");
        ((ModesPage)host.Current).ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        host.Host.Layout(W, H);
        ClickButton(host, "Go");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RogueLobby, host));
        ((RogueLobbyScreen)host.Current).ModeButtons.Single(m => m.Mode == RoguelikeMode.Coop).Pick.Tap();
        Assert.True(Pump(() => host.Lobby!.State.Roguelike == RoguelikeMode.Coop, host));
        Assert.Null(((HostLobby)host.Lobby!).StartRoguelike(null, 4242));
        Assert.True(Pump(() => host.Current is RewardPickPage, host));
        Assert.Equal(expected, ((RewardPickPage)host.Current).Destination);                    // the two settings give two starts, so the test fails if the page ignores the setting
    }

    // ---------------------------------------------------------------- G14: the offer index starts again for each new set of offers

    [Fact]
    public void F3_G14_every_offer_of_a_new_node_is_put_on_the_screen_though_the_fight_before_took_picks_too()
    {
        var (seed, fight, node) = SeedWinningTo(EventKind.Campfire);
        var host = CoopAloneAtNode(seed, fight, node);
        int fightPicks = _lastFightPicks;
        Assert.True(fightPicks >= 1, "the fight before gave a card pick");
        var session = StateOf(host.Lobby!);
        var page = (RogueBoardPage)host.Current;
        Assert.Empty(host.MultiView!.Rewards);                                                   // arriving at the fire: nothing waits
        int before = TotalCards(session.RunOf(0));
        ClickElement(host, page.Buttons["CampStrengthen"]);
        Assert.True(Pump(() => host.MultiView!.Rewards.Count > 0, host), "Strengthen brought levels, and Play offers a card pick for each");
        int offered = host.MultiView!.Rewards.Count;
        Assert.True(offered >= 1);
        // Every offer of this NEW set is put on the screen, one after the other. Before the fix the screen's index still stood at the fight's picks, so the first ones were skipped (or all of them, when the fight had as many).
        int shown = 0;
        while (shown < offered && Pump(() => host.Current is RewardPickPage, 3, host))
        {
            ((RewardPickPage)host.Current).Take(0);
            shown++;
            Pump(() => false, 0.1, host);
        }
        Assert.Equal(offered, shown);
        Assert.True(Pump(() => TotalCards(session.RunOf(0)) == before + offered, host), "every pick reached the wizard's collection");
    }

    // ---------------------------------------------------------------- G10: the chest's level-up picks

    /// <summary>Test seam: the session is at a chest whose XP tipped the wizard over two levels, as <c>RogueSession.EnterNode</c> leaves it (no seed has a chest on the second row): the chest's own result in the
    /// session, the wizard as the chest left it, and the level-up offers Play makes for the levels reached.</summary>
    private static int PutAtLevelingChest(AppRouter host)
    {
        var lobby = host.Lobby!;
        var session = StateOf(lobby);
        var node = (MapNode)typeof(RogueSession).GetField("_atNode", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!;
        var run = session.RunOf(0) with { Xp = RunLevels.XpFor(session.RunOf(0).Level) + RunLevels.XpFor(session.RunOf(0).Level + 1) };
        var chest = RunEvents.Chest(run, node, lobby.RunCards);
        Assert.True(chest.Step.LevelsReached.Count >= 2, "the chest's XP gives two levels");
        var offers = RunRewards.For(node, chest.Step, lobby.RunCards).Where(o => o.ForLevel is not null).ToArray();
        Force(host, s =>
        {
            typeof(RogueSession).GetField("_atKind", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(s, EventKind.Treasure);
            ((IDictionary)PrivateMap(s, "_chest"))[0] = chest;
            SetRunOn(lobby, 0, _ => chest.Step.Run);
            SetOffers(s, offers);
        });
        return offers.Length;
    }

    [Fact]
    public void F3_G10_a_chest_that_levels_the_wizard_up_shows_its_card_picks_before_the_gear_and_each_goes_to_the_collection()
    {
        var (seed, fight, node) = SeedWinningTo(EventKind.Campfire);
        var host = CoopAloneAtNode(seed, fight, node);
        var session = StateOf(host.Lobby!);
        int before = TotalCards(session.RunOf(0));
        int offered = PutAtLevelingChest(host);
        Assert.True(offered >= 2, "Play offers a card pick for each level the chest gave");
        // CONTROL: while the picks wait, the chest's gear page is NOT what is on the screen.
        Assert.True(Pump(() => host.Current is RewardPickPage, host), $"{host.CurrentRoute}");
        Assert.StartsWith("Level ", ((RewardPickPage)host.Current).Title);
        for (int i = 0; i < offered; i++)
        {
            Assert.True(Pump(() => host.Current is RewardPickPage, 3, host), $"pick {i + 1} of {offered}: {host.CurrentRoute}");
            ((RewardPickPage)host.Current).Take(0);
            Pump(() => false, 0.1, host);
        }
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Chest" }, host), $"then the chest: {host.Current.GetType().Name}");
        Assert.Equal(before + offered, TotalCards(session.RunOf(0)));
    }

    // ---------------------------------------------------------------- G12 + G15: rewards before the end page, and the kind of a story pack

    private static IReadOnlyList<PackKindOption> PackChoicesOf(AppRouter router)
    {
        var run = router.MultiView!.Me;
        var node = run.Map.Nodes.First();
        var choices = RunRewards.StoryPackChoices(run, node, router.MultiPack);
        Assert.NotEmpty(choices);
        return choices;
    }

    [Fact]
    public void F3_G12_a_run_that_ends_with_picks_waiting_shows_them_first_and_the_end_page_only_after_the_last()
    {
        var host = LoneCoopOnTheMap(4242);
        var session = StateOf(host.Lobby!);
        var choices = PackChoicesOf(host);
        int before = TotalCards(session.RunOf(0));
        // CONTROL (no picks): the end of a run with nothing waiting is the end page at once.
        // (checked below on a second run); here the party has just won the floor with a victory pack and a level pick waiting.
        var levelPick = new RewardOffer(false, choices[0].Cards.Take(3).ToArray(), 7);
        Force(host, s => { SetOver(s, cleared: true); SetOffers(s, new RewardOffer(true, Array.Empty<Spell>(), null) { PackChoices = choices }, levelPick); });
        Assert.True(Pump(() => host.Current is RewardPickPage, host), $"{host.CurrentRoute}");
        var pack = (RewardPickPage)host.Current;
        Assert.NotEmpty(pack.PackKindButtons);                                                 // the victory pack asks for its kind
        Assert.False(host.Current is RogueBoardPage);                                          // not the end page yet
        string kind = choices[0].Kind;
        pack.ChoosePackKind(kind);
        ClickButton(host, "Take them all");
        Assert.True(Pump(() => host.Current is RewardPickPage p && !p.IsPack, host), $"the level pick follows: {host.CurrentRoute}");
        ((RewardPickPage)host.Current).Take(0);
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Floor cleared" }, host), $"then the end page: {host.CurrentRoute}");
        Assert.True(Pump(() => TotalCards(session.RunOf(0)) == before + choices[0].Cards.Count + 1, host), "the pack and the pick both reached the wizard");
    }

    [Fact]
    public void F3_G12_a_run_that_ends_with_nothing_waiting_goes_straight_to_the_end_page()
    {
        var host = LoneCoopOnTheMap(4242);
        Force(host, s => SetOver(s, cleared: false));
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "The run is over" }, host), $"{host.CurrentRoute}");
    }

    [Fact]
    public void F3_G15_a_story_pack_asks_for_its_kind_and_destination_and_the_chosen_kind_reaches_the_wizard()
    {
        var (seed, fight, node) = SeedWinningTo(EventKind.Campfire);
        var host = CoopAloneAtNode(seed, fight, node);
        var session = StateOf(host.Lobby!);
        var choices = PackChoicesOf(host);
        int before = TotalCards(session.RunOf(0));
        Force(host, s => SetOffers(s, new RewardOffer(true, Array.Empty<Spell>(), null) { PackChoices = choices }));
        Assert.True(Pump(() => host.Current is RewardPickPage, host), $"{host.CurrentRoute}");
        var page = (RewardPickPage)host.Current;
        Assert.Equal(choices.Select(c => c.Kind).Order(), page.PackKindButtons.Keys.Order());  // a chip for every kind Play offers
        var chosen = choices[^1];
        page.ChoosePackKind(chosen.Kind);
        Assert.Equal(3, page.DestinationButtons.Count);                                          // and, once a kind is on show, the destination
        ClickElement(host, page.DestinationButtons[CardDestination.Collection]);
        ClickButton(host, "Take them all");
        Assert.True(Pump(() => TotalCards(session.RunOf(0)) == before + chosen.Cards.Count, host), "the cards of the CHOSEN kind reached the wizard");
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Campfire" }, host), $"back on the node: {host.CurrentRoute}");
        // CONTROL: a second take of the same offer is not offered again (the screen's count moved on and Play marked it taken).
        Assert.Equal(before + chosen.Cards.Count, TotalCards(session.RunOf(0)));
    }

    // ---------------------------------------------------------------- G11: the dungeon's level-up picks beside its prize

    [Fact]
    public void F3_G11_a_cleared_dungeon_shows_its_level_up_picks_before_the_prize_and_each_goes_to_the_collection()
    {
        var (seed, fight, node) = SeedWinningTo(EventKind.Campfire);
        var host = CoopAloneAtNode(seed, fight, node);
        var lobby = host.Lobby!;
        var session = StateOf(lobby);
        var at = (MapNode)typeof(RogueSession).GetField("_atNode", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!;
        var run = session.RunOf(0);
        var prize = RunEvents.DungeonRewards(run, at, lobby.RunCards);
        // The three fights gave the wizard two levels (the picks Play makes for them, as EnterDungeonPrize does).
        var offers = RunRewards.For(at, new StepResult(run, RunOver: false, OffersReward: false) { LevelsReached = new[] { run.Level + 1, run.Level + 2 } }, lobby.RunCards).Where(o => o.ForLevel is not null).ToArray();
        Assert.Equal(2, offers.Length);
        int before = TotalCards(run);
        Force(host, s =>
        {
            typeof(RogueSession).GetField("_atKind", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(s, EventKind.Dungeon);
            ((IDictionary)PrivateMap(s, "_prize"))[0] = prize;
            SetOffers(s, offers);
        });
        // CONTROL: the picks are asked for BEFORE the prize page, which is not on the screen while they wait.
        Assert.True(Pump(() => host.Current is RewardPickPage, host), $"{host.CurrentRoute}");
        for (int i = 0; i < offers.Length; i++)
        {
            Assert.True(Pump(() => host.Current is RewardPickPage, 3, host), $"pick {i + 1}: {host.CurrentRoute}");
            ((RewardPickPage)host.Current).Take(0);
            Pump(() => false, 0.1, host);
        }
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Dungeon" }, host), $"then the prize: {host.CurrentRoute}");
        Assert.Equal(before + offers.Length, TotalCards(session.RunOf(0)));
        Assert.Contains(((RogueBoardPage)host.Current).Buttons.Keys, k => k.StartsWith("Pack_", StringComparison.Ordinal));      // the prize's pack kinds are there
    }

    // ---------------------------------------------------------------- G20: the online save, resume and the real "Saved."

    private const string OnlineSaveMissing = "The run could not be saved.";

    [Fact]
    public void F3_G20_a_run_that_has_taken_no_step_is_not_saved_and_the_backpack_says_so_and_a_finished_step_is_saved_in_the_online_store_and_not_the_solo_one()
    {
        var (seed, fight, node) = SeedWinningTo(EventKind.Campfire);
        var host = CoopAloneAtNode(seed, fight, node);                      // one fight is won: a step has finished
        Assert.True(host.OnlineRuns.Exists("RoosterCat"), "the finished step was saved for the host's wizard");
        Assert.False(host.Rogue.Exists("RoosterCat"), "the player's own solo save is never written by a run with others");
        Assert.True(host.OnlineRuns.TryLoad("RoosterCat", out var saved, out _));
        Assert.Equal(StateOf(host.Lobby!).RunOf(0).Done.Count, saved!.Done.Count);
        // On the map after the node the backpack's Save is true.
        ClickElement(host, ((RogueBoardPage)host.Current).Buttons["CampRest"]);
        ClickElement(host, ((RogueBoardPage)host.Current).Buttons["NodeLeave"]);
        Assert.True(Pump(() => host.Current is RunMapPage, host), $"{host.CurrentRoute}");
        var map = (RunMapPage)host.Current;
        map.OpenBackpack(BackpackPopup.Tab.Save);
        host.Host.Layout(W, H);
        ClickElement(host, map.Popup!.SaveButton!);
        Assert.Equal("Saved.", map.Popup.SaveNote);
        // CONTROL: the same board on a map whose run holds no saved step says so. Take the saved file away and press again.
        File.Delete(Path.Combine(_root, "one", "online-runs", Directory.GetFiles(Path.Combine(_root, "one", "online-runs"), "rogue-*.json").Select(Path.GetFileName).Single()!));
        ClickElement(host, map.Popup.SaveButton!);
        Assert.Equal(OnlineSaveMissing, map.Popup.SaveNote);
    }

    [Fact]
    public void F3_G20_the_backpack_of_a_fresh_run_does_not_claim_a_save()
    {
        var host = LoneCoopOnTheMap(4242);
        Assert.False(host.OnlineRuns.Exists("RoosterCat"));                  // nothing was saved yet
        var map = (RunMapPage)host.Current;
        map.OpenBackpack(BackpackPopup.Tab.Save);
        host.Host.Layout(W, H);
        ClickElement(host, map.Popup!.SaveButton!);
        Assert.Equal(OnlineSaveMissing, map.Popup.SaveNote);                 // it used to say "Saved." whatever was true
    }

    [Fact]
    public void F3_G20_only_the_host_holds_the_save_so_a_guests_backpack_never_says_Saved_even_when_the_hosts_store_has_the_run()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        TakeStartPacks(host, guest);
        Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest));
        // The host's store holds a run for every wizard seated (what Play writes after a finished step).
        host.OnlineRuns.Save("RoosterCat", host.MultiView!.Me);
        host.OnlineRuns.Save("Ben", guest.MultiView!.Me);
        string Pressed(AppRouter router)
        {
            var map = (RunMapPage)router.Current;
            map.OpenBackpack(BackpackPopup.Tab.Save);
            router.Host.Layout(W, H);
            ClickElement(router, map.Popup!.SaveButton!);
            return map.Popup.SaveNote;
        }
        Assert.Equal("Saved.", Pressed(host));                      // CONTROL: the host with saves for everyone is told so
        Assert.Equal(OnlineSaveMissing, Pressed(guest));            // the guest keeps no save, so it is not told one was made
    }

    [Fact]
    public void F3_G20_the_host_can_resume_a_saved_run_from_the_roguelike_page_and_comes_back_to_where_it_was()
    {
        var (seed, fight, node) = SeedWinningTo(EventKind.Campfire);
        var host = CoopAloneAtNode(seed, fight, node);
        var session = StateOf(host.Lobby!);
        ClickElement(host, ((RogueBoardPage)host.Current).Buttons["CampRest"]);
        ClickElement(host, ((RogueBoardPage)host.Current).Buttons["NodeLeave"]);
        Assert.True(Pump(() => host.Current is RunMapPage, host));
        var saved = session.RunOf(0);
        Assert.True(saved.Done.Count >= 2);
        // The run ends (the floor is over for the party) and the host is back on the roguelike page.
        Force(host, s => SetOver(s, cleared: false));
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "The run is over" }, host));
        ClickButton(host, "Back to the lobby");
        Assert.True(Pump(() => host.Current is RogueLobbyScreen, host), $"{host.CurrentRoute}");
        var lobbyPage = (RogueLobbyScreen)host.Current;
        Assert.Equal(Visibility.Visible, lobbyPage.ResumeButton.Visibility);       // a saved run is there
        ClickElement(host, lobbyPage.ResumeButton);
        Assert.True(Pump(() => host.Current is RunMapPage, host), $"{host.CurrentRoute}");
        var back = host.MultiView!.Me;
        Assert.Equal(saved.Done.Count, back.Done.Count);                           // the run is where it was, not a new one
        Assert.Equal(saved.Level, back.Level);
        Assert.Equal(saved.Seed, back.Seed);
        Assert.Equal(TotalCards(saved), TotalCards(back));
    }

    [Fact]
    public void F3_G20_a_competitive_lobby_shows_no_resume_board_even_when_every_seated_wizard_has_a_save_and_a_coop_lobby_with_the_same_saves_does()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        Pump(() => false, 0.3, host, guest);
        foreach (var name in new[] { "RoosterCat", "Ben" })
            Assert.True(host.OnlineRuns.Save(name, Runs.New(7, "fire", 1, host.Lobby!.RunCards)));            // a saved run for everybody seated
        var page = (RogueLobbyScreen)host.Current;
        page.Refresh();
        Assert.True(((HostLobby)host.Lobby!).RogueSaveExists(host.OnlineRuns));                                // the saves are there, so only the mode can hide the board
        Assert.Equal(Visibility.Collapsed, page.ResumeButton.Visibility);                                       // competitive: no Resume (it would reset the scores and the PvP rounds)
        // CONTROL: the same saves in Co-op show the board.
        page.ModeButtons.Single(m => m.Mode == RoguelikeMode.Coop).Pick.Tap();
        Assert.True(Pump(() => host.Lobby!.State.Roguelike == RoguelikeMode.Coop, host, guest));
        ((RogueLobbyScreen)host.Current).Refresh();
        Assert.Equal(Visibility.Visible, ((RogueLobbyScreen)host.Current).ResumeButton.Visibility);
    }

    [Fact]
    public void F3_G20_the_resume_board_is_hidden_when_nothing_is_saved_and_says_why_when_it_cannot_resume()
    {
        var host = Router("one", "RoosterCat");
        ClickButton(host, "Play with others");
        ClickButton(host, "Open a lobby");
        ((ModesPage)host.Current).ModeButtons.Single(m => m.Mode.Id == GameModes.Roguelike).Pick.Tap();
        host.Host.Layout(W, H);
        ClickButton(host, "Go");
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RogueLobby, host));
        var page = (RogueLobbyScreen)host.Current;
        Assert.Equal(Visibility.Collapsed, page.ResumeButton.Visibility);          // nothing saved: no Resume
        page.ResumeRun();                                                          // pressed anyway: Play gives the reason, the page shows it and no run begins
        Assert.NotEqual("", page.HintText);
        Assert.False(host.InMultiRun);
    }

    // ---------------------------------------------------------------- G21: badges

    [Fact]
    public void F3_G21_a_party_wizard_who_wears_a_full_gear_set_or_clears_the_floor_gets_the_badges_on_this_computer()
    {
        var host = LoneCoopOnTheMap(4242);
        var store = new PlayerStore(Path.Combine(_root, "one", "players"));
        Assert.Empty(store.Find("RoosterCat")!.GearSetsWorn ?? Array.Empty<string>());
        Assert.Equal(0, store.Find("RoosterCat")!.RogueFloorsCleared);
        string school = host.MultiView!.Me.School;
        var pack = host.MultiPack;
        var set = RunGear.Slots.Select(slot => pack.Gear.First(g => RunGear.IsReal(g) && g.SchoolOnly && g.Level == 50 && g.Slot == slot && string.Equals(g.School, school, StringComparison.OrdinalIgnoreCase)).Id).ToArray();
        // CONTROL: one piece short of a set records nothing.
        SetRunOn(host.Lobby!, 0, r => r with { GearWorn = set.Skip(1).ToArray() });
        Force(host, _ => { });
        Pump(() => false, 0.2, host);
        Assert.Empty(store.Find("RoosterCat")!.GearSetsWorn ?? Array.Empty<string>());
        // The full set, worn when a step finishes (the path vote after it): the set is recorded.
        SetRunOn(host.Lobby!, 0, r => r with { GearWorn = set });
        Force(host, _ => { });
        Assert.True(Pump(() => (store.Find("RoosterCat")!.GearSetsWorn ?? Array.Empty<string>()).Contains($"{school}.50"), host), "the set worn was recorded");
        Assert.True(set.ToHashSet().SetEquals(store.Find("RoosterCat")!.GearFound));      // task 6.1: and the pieces are on the list of found gear
        // The boss of the floor down: the run is over and the floor is credited.
        var boss = host.MultiView!.Me.Map.Nodes.First(n => n.Kind == EventKind.Boss);
        SetRunOn(host.Lobby!, 0, r => r with { Done = r.Done.Append(boss.Id).ToArray() });
        Force(host, s => SetOver(s, cleared: true));
        Assert.True(Pump(() => store.Find("RoosterCat")!.RogueFloorsCleared == 1, host), "the floor cleared was credited at the end of the run");
        Assert.Empty(store.Find("RoosterCat")!.Runs ?? Array.Empty<RunRecord>());      // item 14, CONTROL: a run with others ended and cleared, and the solo run record is not written for it
    }

    [Fact]
    public void F3_G21_a_competitive_wizard_whose_run_ends_with_the_floor_cleared_is_credited_and_the_other_is_not()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.Current is RewardPickPage && guest.Current is RewardPickPage, host, guest));
        foreach (var r in new[] { host, guest }) { ClickButton(r, "Collection only"); ClickButton(r, "Take them all"); }
        Assert.True(Pump(() => host.Current is RunMapPage && guest.Current is RunMapPage, host, guest));
        var hostPlayers = new PlayerStore(Path.Combine(_root, "one", "players"));
        var guestPlayers = new PlayerStore(Path.Combine(_root, "two", "players"));
        Assert.Equal(0, hostPlayers.Find("RoosterCat")!.RogueFloorsCleared);
        var ended = host.MultiRun!;
        var boss = ended.Map.Nodes.First(n => n.Kind == EventKind.Boss);
        ended = ended with { Done = ended.Done.Append(boss.Id).ToArray() };
        typeof(AppRouter).GetMethod("MultiRunEnded", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(host, new object[] { ended, false });
        Assert.True(Pump(() => hostPlayers.Find("RoosterCat")!.RogueFloorsCleared == 1, host, guest), "the host's floor was credited");
        Pump(() => false, 0.3, host, guest);
        Assert.Equal(0, guestPlayers.Find("Ben")!.RogueFloorsCleared);               // each computer records only its own wizard
        Assert.Empty(hostPlayers.Find("RoosterCat")!.Runs ?? Array.Empty<RunRecord>());      // item 14, CONTROL: no solo run record for a run with others, credited or not
        Assert.Empty(guestPlayers.Find("Ben")!.Runs ?? Array.Empty<RunRecord>());
    }

    /// <summary>[N-q16, user 2026-12-18] Online too a fled fight scores nothing and a fled boss stays. CONTROL: the same fight won scores its point.</summary>
    [Fact]
    public void A_fled_fight_of_a_competitive_run_scores_nothing_and_a_fled_boss_stays()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.Current is RewardPickPage && guest.Current is RewardPickPage, host, guest));
        foreach (var r in new[] { host, guest }) { ClickButton(r, "Collection only"); ClickButton(r, "Take them all"); }
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        void Call(string method, params object[] args) => typeof(AppRouter).GetMethod(method, hidden)!.Invoke(host, args);
        int Score() => ((PlayerScore)typeof(AppRouter).GetField("mScore", hidden)!.GetValue(host)!).Total;
        void FleeFrom(MapNode node)
        {
            Call("MultiEnterNode", node);
            Assert.IsType<DuelScreen>(host.Current);
            ((Action)typeof(AppRouter).GetField("runFlee", hidden)!.GetValue(host)!)();
            Assert.True(Pump(() => host.Current is RunMapPage, host, guest), "back on the map");
        }

        var first = Runs.NextNodes(host.MultiRun!)[0];
        FleeFrom(first);
        Assert.Equal(new[] { first.Id }, host.MultiRun!.Done);                        // an ordinary room is finished all the same
        Assert.Equal(0, Score());
        Call("MultiAfterStep", first, new StepResult(host.MultiRun!, RunOver: false, OffersReward: false) { Won = true });
        Assert.Equal(1, Score());                                                     // CONTROL

        var run = host.MultiRun! with { Level = 45, Health = 1000 };
        while (Runs.NextNodes(run)[0].Kind != EventKind.Boss) run = RunEvents.Finished(run, Runs.NextNodes(run)[0]);
        typeof(AppRouter).GetField("mRun", hidden)!.SetValue(host, run);
        var boss = Runs.NextNodes(run)[0];
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            FleeFrom(boss);
            Assert.Equal(boss.Id, Runs.NextNodes(host.MultiRun!)[0].Id);
            Assert.Equal(attempt, host.MultiRun!.FightTries[boss.Id]);                // fresh dice each time
        }
        Assert.Equal(1, Score());
    }

    // ---------------------------------------------------------------- G24: the pool's "reward every N" in a competitive run

    private const string PoolEveryTwo = """
        {"format":"wizardsduel-roguelike-pools","version":1,
         "spells":{"universal":{},"pools":{"death":{"7":["death.three-day-flu"]}}},
         "bazaar":{"universal":{},"pools":{},"prices":{}},
         "gear":{"pools":{"fire":{"5":["custom.gear.flametest"]}}},
         "levelUps":{"rewardEvery":2,"healPercent":0}}
        """;

    [Fact]
    public void F3_G24_a_competitive_step_offers_a_level_pick_only_for_the_levels_the_pools_reward_every_says()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        host.PoolFileForTest = WritePool("every-two.json", PoolEveryTwo);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.Current is RewardPickPage && guest.Current is RewardPickPage, host, guest));
        foreach (var r in new[] { host, guest }) { ClickButton(r, "Collection only"); ClickButton(r, "Take them all"); }
        foreach (var r in new[] { host, guest })
        {
            Assert.Equal(2, RunPools.Of(r.MultiPack)!.LevelUps.RewardEvery);
            var node = r.MultiRun!.Map.Nodes.First();
            var step = new StepResult(r.MultiRun, RunOver: false, OffersReward: false) { LevelsReached = new[] { 2, 3 } };
            var offers = r.MultiOffers(node, step);
            Assert.Single(offers);                                                        // level 2 gives a pick, level 3 does not
            Assert.Equal(2, offers[0].ForLevel);
            Assert.Equal(2, RunRewards.For(node, step, r.MultiPack).Count);               // CONTROL: the call the router made before (no level-up settings) gives a pick for both
        }
    }

    // ---------------------------------------------------------------- G25: the competitive backpack's switches are remembered

    [Fact]
    public void F3_G25_the_competitive_backpacks_settings_switches_are_remembered_like_a_solo_runs()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Competitive);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        Assert.True(Pump(() => host.Current is RewardPickPage && guest.Current is RewardPickPage, host, guest));
        foreach (var r in new[] { host, guest }) { ClickButton(r, "Collection only"); ClickButton(r, "Take them all"); }
        var map = Assert.IsType<RunMapPage>(host.Current);
        var folder = Path.Combine(_root, "one");
        var start = Settings.Load(folder);
        Assert.True(start.AddWonCardsToDeck);                                             // CONTROL: the three start at their defaults on disk
        Assert.True(start.EquipNewGear);
        Assert.False(start.KeepRunSaveCopyAtEveryRewardPick);
        map.OpenBackpack(BackpackPopup.Tab.Settings);
        host.Host.Layout(W, H);
        map.Popup!.AddWonButton(false).Tap();
        map.Popup.EquipGearButton(false).Tap();
        map.Popup.KeepCopyButton(true).Tap();
        var now = Settings.Load(folder);
        Assert.False(now.AddWonCardsToDeck);
        Assert.False(now.EquipNewGear);
        Assert.True(now.KeepRunSaveCopyAtEveryRewardPick);
    }
}
