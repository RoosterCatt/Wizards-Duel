using System.IO;
using System.Windows;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// A roguelike run played with others (0.8.4.3, E9, P5b), driven from the screens over the lobby. The window only DRAWS what the lobby tells it (<see cref="LobbyEvent"/>s carrying a
/// <see cref="RogueView"/>) and sends choices back through the <see cref="Lobby"/>; every multiplayer rule (the scoreboard, the PvP gate and pairing, the boon award, the co-op vote,
/// the knock-out, the points of a step) is in Play. What this file holds is the LOCAL part of a competitive run — each player's own PvE run on this computer (the solo pages, with the boon
/// in) — and the order the pages follow. It never touches the player's solo save (no <c>SaveRun</c>, <c>EndRun</c> or <c>AbandonRun</c> in here).
/// </summary>
internal sealed partial class MainWindow
{
    private RunStore? _online;
    /// <summary>[F3/G20] Where the HOST keeps the saved runs of a run with others: a folder of its own, never the player files' folder, so an online run can not replace a player's solo save (both are one file a player name).</summary>
    private RunStore OnlineRunStore => _online ??= new RunStore(Path.Combine(_folder, "online-runs"));

    private RogueView? _mView;              // the newest view the lobby told (null: no run with others is on)
    private Run? _mRun;                     // competitive: this player's own run as it stands between steps (co-op reads view.Me)
    private PlayerScore _mScore = new();    // competitive: the fights, bosses and floors of this player (the PvP wins are the contest's, taken from the view)
    private bool _mAtGate;                  // competitive: this player has reported arriving at a PvP round and waits for it (and its boons) to be over
    private bool _mGateSeen;           // competitive: the lobby has told the gate or a round since this player arrived (a later quiet update then means the round is over)
    private bool _mOver;                    // competitive: this player's own run has ended (they wait for the others)
    private int _mRewardIdx;                // co-op: how many of view.Rewards this player has already picked
    private IReadOnlyList<RewardOffer>? _mRewardSet;   // [F3/G14] the offer list _mRewardIdx walks: a NEW list (the offers of a new node) starts the walk again from its first offer
    private RewardOffer? _mRewardShown;     // [F3] the offer the pick page on show is for, so a redraw of the run does not rebuild a page (and lose its destination) the wizard is on
    private CoopNodeState _mNodeUi = NewNodeUi(true, false); // [F2/V7] co-op: what the page of the node on show remembers between its redraws (the gear taken here); fresh for each stop on the road
    private bool _mBoonChanging;            // [F2/V4] competitive: the player pressed Back on the boon page, so their made choices are open to change until they choose again
    private RunMapPage? _mMap;              // the map on the screen, to redraw its side when the lobby tells news
    private Func<UIElement>? _mBuild;       // the board on the screen (not the map), to build it again from a newer view
    private UIElement? _mShown;

    /// <summary>True while a run with others is on (a test reads it).</summary>
    internal bool InMultiRun => _mView is not null;
    internal RogueView? MultiView => _mView;

    /// <summary>[F3/G19] A fresh page state for a stop on the road: its Equip tick starts as the "Equip new gear" setting says. [F3/G13] The dungeon pack's destination starts as "Add won cards to my deck" says.</summary>
    private static CoopNodeState NewNodeUi(bool equipNewGear, bool addWonCards) => new() { EquipDefault = equipNewGear, PackDest = Runs.DefaultDestination(addWonCards) };

    private int MyId => _lobby!.Me.Id;
    internal ContentPack MultiPack => _lobby!.RunCards;      // [F1] the RUN's pack (the host's pools) while a run is live, else the built-in one

    private void ResetMultiRun()
    {
        (_mView, _mRun, _mScore, _mAtGate, _mGateSeen, _mOver, _mRewardIdx, _mMap, _mBuild, _mShown) = (null, null, new PlayerScore(), false, false, false, 0, null, null, null);
        (_mNodeUi, _mBoonChanging) = (NewNodeUi(_settings.EquipNewGear, _settings.AddWonCardsToDeck), false);
        (_mRewardSet, _mRewardShown) = (null, null);
    }

    // ---- what the lobby tells ----

    internal void OnRogueEvent(LobbyEvent e)
    {
        switch (e)
        {
            case LobbyEvent.RogueRunStarted s:
                ResetMultiRun();
                TakeView(s.View);
                if (s.View.Mode == RoguelikeMode.Competitive) { _mRun = s.View.Me; ShowMultiStartPack(); }
                else ShowMulti(() => RogueScreens.CoopWait(_mView!, MyId, "The run begins", "Waiting for the party to be ready."));
                break;
            case LobbyEvent.RogueFightStarting f:
                _mRewardIdx = 0;
                _mNodeUi = NewNodeUi(_settings.EquipNewGear, _settings.AddWonCardsToDeck);
                _mMap = null;
                DisposeSession();
                ShowRogueDuel(f.Session);
                break;
            case LobbyEvent.RoguePathVote v:
                TakeView(v.View);
                RecordRunBadges();          // [F3/G21] a step is finished: a full school set worn by this wizard's own run counts for them, on this computer
                ShowCoopStep(v.Options);
                break;
            case LobbyEvent.RogueChanged c: Update(c.View); OnMultiChanged(); break;
            case LobbyEvent.RogueGate g: Update(g.View); OnMultiGate(); break;
            case LobbyEvent.RogueBoonOffer b: Update(b.View); OnMultiBoons(); break;
            case LobbyEvent.RogueRunOver o: Update(o.View); OnMultiOver(); break;
            case LobbyEvent.RogueAborted a:         // [F1] the host's pools could not be shared and verified: no run began, so say why and stay on the roguelike page
                Sketch.Ask(this, "The run did not start", a.Why);
                BackToRogueLobby();
                break;
        }
    }

    /// <summary>[F3/G14] The newest view the lobby told. A view whose <see cref="RogueView.Rewards"/> is a NEW list (the offers of a new node: Play replaces the list, it never reuses it) starts the walk over its
    /// offers from the first one again; the same list (every redraw of one node) keeps the place. Before this the index was only reset when a fight began, so a chest, story or dungeon whose offers were no more
    /// than the last fight's picks was skipped.</summary>
    private void TakeView(RogueView view)
    {
        _mView = view;
        if (ReferenceEquals(view.Rewards, _mRewardSet)) return;
        _mRewardSet = view.Rewards;
        _mRewardIdx = 0;
        _mRewardShown = null;
    }

    private void Update(RogueView view)
    {
        TakeView(view);
        if (view.Mode == RoguelikeMode.Competitive && view.Scores.FirstOrDefault(s => s.Id == MyId) is { } mine)
            _mScore = _mScore with { PvPWins = mine.Score.PvPWins };      // the PvP wins are the contest's: a report must not wipe them
        RecordRunBadges();          // [task 6.1] gear bought or won counts as found at once, as in the Linux version
    }

    /// <summary>The page on the screen builds again from the newest view (the scoreboard moved), or the map redraws its side.</summary>
    private void RefreshMulti()
    {
        if (_mMap is not null && ReferenceEquals(Content, _mMap))
        {
            if (_mView is { Mode: RoguelikeMode.Coop } coop) { _mMap.ShowRun(coop.Me); _mMap.ShowVotes(coop, MyId); }      // [F2/V9] the party map and its backpack read the run the lobby last told; [P1] and who voted for which room
            else _mMap.ReloadSide();
        }
        else if (_mBuild is not null && ReferenceEquals(Content, _mShown)) ShowMulti(_mBuild);
    }

    private void ShowMulti(Func<UIElement> build)
    {
        _mMap = null;
        _mBuild = build;
        _mShown = build();
        Content = _mShown;
    }

    private void OnMultiChanged()
    {
        var view = _mView!;
        if (view.Mode == RoguelikeMode.Coop)
        {
            if (view.Phase == RoguePhase.AtNode) ShowCoopNode();
            else RefreshMulti();
            return;
        }
        if (view.Contest == ContestPhase.Dueling && !_mInDuel) { _mAtGate = _mGateSeen = true; ShowMulti(() => RogueScreens.Wait(_mView!, MyId, "The PvP round", "The duels of the round are on. Your own comes next.")); return; }
        if (_mAtGate && _mGateSeen && view.Contest == ContestPhase.Running && view.Waiting.Count == 0)      // the round is over, its boons are on: back to the run
        {
            _mAtGate = _mGateSeen = false;
            _mBoonChanging = false;
            _mRun = view.Me;
            if (_mOver) ShowMulti(() => RogueScreens.Wait(_mView!, MyId, "Your run is over", "Waiting for the others to finish. The standings come then."));
            else MultiAfterRound(view.PvPPay);
            return;
        }
        RefreshMulti();
    }

    private void OnMultiGate()
    {
        if (_mAtGate) _mGateSeen = true;
        if (_mAtGate) ShowMulti(() => RogueScreens.Wait(_mView!, MyId, "Waiting at the PvP round", "The round starts when every wizard is here."));
        else RefreshMulti();
    }

    private void OnMultiBoons()
    {
        _mAtGate = _mGateSeen = true;
        _mInDuel = false;
        ShowMulti(() => RogueScreens.BoonAward(_mView!, MyId,
            (recipient, id, voting) =>
            {
                _mBoonChanging = false;                                    // [F2/V4] a new pick shuts the page again; Play keeps the last pick until the award settles
                if (voting) _lobby!.VoteBoon(recipient, id); else _lobby!.PickBoon(id);
                RefreshMulti();
            },
            changeChoice: () => { _mBoonChanging = true; RefreshMulti(); }, changing: _mBoonChanging));
    }

    private void OnMultiOver()
    {
        _mInDuel = false;
        var view = _mView!;
        RecordRunBadges();          // [F3/G21] the run is over: a cleared floor counts for this wizard (and a set worn), on this computer
        if (view.Mode == RoguelikeMode.Competitive) ShowMulti(() => RogueScreens.Standings(_mView!, MyId, BackToRogueLobby));
        else if (!ShowCoopReward(ShowCoopOver)) ShowCoopOver();      // [F3/G12] the boss's (and a level's) reward picks are made BEFORE the end page, as solo pays them before its end
    }

    private void ShowCoopOver() => ShowMulti(() => RogueScreens.CoopOver(_mView!, MyId, BackToRogueLobby));

    /// <summary>[F3/G21] Records THIS wizard's badges for their own run on this computer (Play's <see cref="Lobby.RecordLocalRunBadges"/>: the full gear set worn, and the floor when it is cleared) and keeps the player as it
    /// returns. Idempotent, so it is called after every finished step and at the run's end. Never touches a solo save.</summary>
    private void RecordRunBadges()
    {
        if (_lobby is null || _player is null) return;
        _player = _lobby.RecordLocalRunBadges(_players, _player, MultiPack);
    }

    /// <summary>The run's end screen is done: back to the roguelike page of the lobby (the host may start another run).</summary>
    private void BackToRogueLobby()
    {
        ResetMultiRun();
        _mInDuel = false;
        if (_lobby is null) { ShowModes(); return; }
        ShowLobby();
    }

    /// <summary>Leaving a run with others (the menu, Escape): the player leaves the lobby. The computer plays their wizard on (Play's leaver rules). Their own solo save is never touched.</summary>
    private void LeaveMultiRun()
    {
        if (!Sketch.Ask(this, "Leave the run", "Leave this run and the lobby? The others go on without you; the computer plays your wizard.", "Leave", "Stay")) return;
        LeaveLobby(null);
    }

    // ---- a duel of a run with others (a shared co-op fight or a PvP duel): the ordinary duel screen, and the result goes to the lobby ----

    private bool _mInDuel;

    private void ShowRogueDuel(DuelSession session)
    {
        _mInDuel = true;
        _session = session;
        var duel = _duel = new DuelScreen { FleeWords = "Leave this fight? It counts as lost for you." };
        if (_mView?.Me is { } me) duel.PlayerGear = RunGear.Worn(me, MultiPack).Select(g => g.Look).ToArray();
        bool ended = false;
        duel.Ended += over =>
        {
            if (ended) return;
            ended = true;
            _mInDuel = false;
            DisposeSession();
            ShowMulti(() => RogueScreens.Wait(_mView!, MyId, "The fight is over", "Waiting for the others and the result."));
            _lobby?.RogueDone(over);
            if (_lobbyClosed is { } why) LeaveLobby(why);
        };
        duel.Failed += ex => Fail("The fight hit an unexpected error.", ex);
        duel.SpeedChanged += speed => Remember(_settings with { Speed = speed });
        duel.SpeedWanted += speed => _lobby?.ProposeSpeed(speed);
        duel.SpeedAnswered += yes => _lobby?.VoteSpeed(yes);
        Content = duel;
        duel.Begin(session, _settings.Speed);
        duel.ShowChat(_lobby);
    }

    // ---- competitive: this player's own PvE run, here ----

    private void ShowMultiStartPack()
    {
        var pack = MultiPack;
        if (RunRewards.StartPackOffer(_mRun!, pack) is not { } offer) { ShowMultiMap(); return; }
        var page = new RewardPickPage(offer, _mRun!.Level, _mRun, pack, Runs.DefaultDestination(_settings.AddWonCardsToDeck));
        page.Taken += cards =>
        {
            _mRun = Runs.GainCards(_mRun!, cards, pack, page.Destination);
            ShowMultiMap();
        };
        page.Closed += LeaveMultiRun;
        _mMap = null;
        _mBuild = null;
        Content = page;
    }

    private UIElement MultiSide() => _mView is { } view ? RogueScreens.CompetitiveSide(view, MyId) : new System.Windows.Controls.StackPanel();

    private void ShowMultiMap(BackpackPopup.Tab? backpack = null)
    {
        DisposeSession();
        var page = new RunMapPage(_mRun!, _settings.Speed, MultiPack, _settings.AddWonCardsToDeck, _settings.KeepRunSaveCopyAtEveryRewardPick, _settings.EquipNewGear, MultiSide) { Save = OnlineSaved };
        page.NodeChosen += MultiEnterNode;
        page.RunChanged += run => _mRun = run;
        page.Closed += LeaveMultiRun;
        page.SaveQuitWanted += LeaveMultiRun;
        page.EndRunWanted += LeaveMultiRun;
        page.DeckEditWanted += () => MultiEditDeck();
        page.SpeedChosen += speed => Remember(_settings with { Speed = speed });
        page.AddWonChosen += on => Remember(_settings with { AddWonCardsToDeck = on });      // [F3/G25] the backpack's switches are remembered with the settings, as solo remembers them
        page.KeepCopyChosen += on => Remember(_settings with { KeepRunSaveCopyAtEveryRewardPick = on });
        page.EquipGearChosen += on => Remember(_settings with { EquipNewGear = on });
        _mMap = page;
        _mBuild = null;
        Content = page;
        if (backpack is { } tab) page.OpenBackpack(tab);
    }

    /// <summary>[F3/G20] The backpack's Save tab in a run with others: "Saved." only when the host's online run store really holds the run (Play saves after every finished step; a guest saves nothing here). It
    /// writes nothing itself, so it can never claim a save that is not on disk.</summary>
    private bool OnlineSaved() => _lobby is HostLobby host && host.RogueSaveExists(OnlineRunStore);

    /// <summary>The deck editor over the run (borrowing the solo editor page, which works on <c>_run</c>; the solo field is empty while a run with others is on, and is emptied again after).</summary>
    private void MultiEditDeck(Run? from = null, Action? back = null)
    {
        _run = from ?? _mRun;
        ShowRunDeckFrom(() => { _mRun = _run; _run = null; if (back is not null) back(); else ShowMultiMap(BackpackPopup.Tab.Deck); });
    }

    /// <summary>[F3/G7] The deck editor over this wizard's own run in a party run (the bazaar's Edit deck and the backpack's): the solo editor, on the run's pack. When it is closed an edited deck is SENT
    /// (<see cref="Lobby.EditDeck"/>: Play refuses an illegal one and changes nothing) and <paramref name="back"/> shows the page it came from, built again from the newest view (the lobby tells the new deck).</summary>
    private void CoopEditDeck(Action back)
    {
        var view = _mView!;
        _run = view.Me;
        ShowRunDeckFrom(() =>
        {
            var edited = _run?.Deck;
            _run = null;
            if (edited is not null && !ReferenceEquals(edited, view.Me.Deck)) _lobby!.EditDeck(edited);
            back();
        }, MultiPack);
    }

    private void MultiEnterNode(MapNode node)
    {
        var pack = MultiPack;
        var boon = _mView?.MyBoon;
        if (Runs.WhyNoFight(_mRun!, node, pack) is { } why) { Sketch.Ask(this, "Empty deck", why); return; }
        if (RunContest.IsPvPRoom(_mRun!, node))          // [user 2026-12-18] a PvP room is the round against another player: no fight of its own, straight to the gate
        {
            _mRun = RunEvents.Finished(_mRun!, node);
            MultiFinishStep(node);
            return;
        }
        if (Runs.LeadsToFight(_mRun!, node)) _mRun = Runs.CountFightTry(_mRun!, node);          // a fled boss is fought again with fresh dice, as in a solo run
        if (node.Kind is EventKind.Duel or EventKind.PvPDuel or EventKind.Boss)
        {
            PlayRunFight(RunDuels.Duel(_mRun!, node, pack, boon), node, () => _mRun!, step => MultiAfterStep(node, step), boon, pack);
            return;
        }
        var page = new RunEventPage(_mRun!, node, pack, boon) { AddWonCardsToDeck = _settings.AddWonCardsToDeck, EquipNewGear = _settings.EquipNewGear };
        page.FightWanted += (plan, at) => PlayRunFight(plan, at, () => page.Run, step => { Content = page; page.FightEnded(step); }, boon, pack);
        page.DeckEditWanted += () =>
        {
            MultiEditDeck(page.Run, () => { Content = page; page.DeckEdited(_mRun!); });
        };
        page.Finished += step => MultiAfterStep(node, step);
        page.Closed += LeaveMultiRun;
        _mMap = null;
        _mBuild = null;
        Content = page;
    }

    private void MultiAfterStep(MapNode node, StepResult step)
    {
        if (step.RunOver) { MultiRunEnded(node, step.Run, fell: true); return; }
        _mRun = step.Run;
        _mScore = RunContest.ScoreStep(_mScore, step, node);          // the points of a won fight (Play's rule)
        MultiRewards(MultiOffers(MultiPack, node, step), 0, () => MultiFinishStep(node));
    }

    /// <summary>[user 2026-12-18] The PvP round is over and its boons are on: the winner's card picks first (a PvP room pays like a normal duel; Play has added the XP and the gold to the run already), then the map.</summary>
    private void MultiAfterRound(StepResult? pay)
    {
        if (pay is null) { ShowMultiMap(); return; }
        var room = _mRun!.Map.Nodes.First(n => n.Id == _mRun.At);
        MultiRewards(MultiOffers(MultiPack, room, pay), 0, () =>
        {
            _lobby!.ReportProgress(-1, _mScore, _mRun!);          // the picked cards are in the run every computer holds
            RecordRunBadges();
            ShowMultiMap();
        });
    }

    /// <summary>[F3/G24] The reward offers of a finished step of a competitive run: <see cref="RunRewards.For"/> with the pool's level-up settings (<see cref="RunPools.Of"/>), the same ones the fight step used for its
    /// health, so a pool that gives a pick only every N levels offers the same number of picks here as in a solo run on that pool.</summary>
    internal static IReadOnlyList<RewardOffer> MultiOffers(ContentPack pack, MapNode node, StepResult step) =>
        RunRewards.For(node, step, pack, RunPools.Of(pack)?.LevelUps ?? LevelUps.BuiltIn);

    private void MultiRewards(IReadOnlyList<RewardOffer> offers, int at, Action done)
    {
        if (at >= offers.Count) { done(); return; }
        var pack = MultiPack;
        var page = new RewardPickPage(offers[at], _mRun!.Level, _mRun, pack, Runs.DefaultDestination(_settings.AddWonCardsToDeck));
        page.Taken += cards =>
        {
            _mRun = Runs.GainCards(_mRun!, cards, pack, page.Destination);
            MultiRewards(offers, at + 1, done);
        };
        page.Closed += LeaveMultiRun;
        Content = page;
    }

    /// <summary>A node is done and its rewards are taken: the report to the lobby and then the map, the wait at a PvP round's gate, or the end of this player's run.</summary>
    private void MultiFinishStep(MapNode node)
    {
        bool cleared = Runs.IsFloorCleared(_mRun!);
        if (cleared) { MultiRunEnded(node, _mRun!, fell: false); return; }
        int round = RunContest.RoundAfter(_mRun!.Arc, node.Row) ?? -1;
        _lobby!.ReportProgress(round, _mScore, _mRun!);
        RecordRunBadges();          // [F3/G21] a finished step: the gear set this wizard wears counts, as it does in a solo save
        if (round >= 0)
        {
            _mAtGate = true;
            _mGateSeen = false;
            ShowMulti(() => RogueScreens.Wait(_mView!, MyId, "Waiting at the PvP round", "The round starts when every wizard is here."));
        }
        else ShowMultiMap();
    }

    /// <summary>This player's own run has ended: a fallen wizard, or the floor's boss down. The final report (their run is over), then they wait for the others; the standings come when all are done.</summary>
    private void MultiRunEnded(MapNode node, Run run, bool fell)
    {
        _mOver = true;
        _mRun = run;
        _lobby!.ReportProgress(-1, _mScore, run, runOver: true);
        RecordRunBadges();          // [F3/G21] this wizard's run is over: a cleared floor counts for them (and a set worn)
        string lead = fell ? "Your wizard fell. Your points stay on the board; the standings come when every wizard is done." : "The floor's boss is down. The standings come when every wizard is done.";
        ShowMulti(() => RogueScreens.Wait(_mView!, MyId, fell ? "Your run is over" : "Floor cleared", lead));
    }

    // ---- co-op: one shared run, voted road, fights together ----

    /// <summary>[F3/G1, G10..G13, G15] Shows the next reward offer the lobby still holds for this wizard (<see cref="RogueView.Rewards"/>, walked by <see cref="_mRewardIdx"/>) on the solo pick page, with the solo 3-way
    /// destination (Collection / Main deck / Treasure, starting as "Add won cards to my deck" says), and sends the pick (<see cref="SendCoopPick"/>). When every offer is taken, <paramref name="whenDone"/> runs.
    /// False (nothing shown) when no offer is waiting. Used at the road vote (a fight's picks and the start pack), at a node (a chest's or a dungeon's level-up picks, a story's card or pack) and at the run's end
    /// (the boss's picks). A page already on screen for the offer is left alone, so a redraw of the run does not lose what the wizard has clicked on it.</summary>
    private bool ShowCoopReward(Action whenDone)
    {
        var view = _mView!;
        if (view.Rewards.Count <= _mRewardIdx) return false;
        var offer = view.Rewards[_mRewardIdx];
        if (_mRewardShown is not null && ReferenceEquals(_mRewardShown, offer) && Content is RewardPickPage) return true;
        var page = new RewardPickPage(offer, view.Me.Level, view.Me, MultiPack, Runs.DefaultDestination(_settings.AddWonCardsToDeck));
        page.Taken += cards =>
        {
            SendCoopPick(offer, page, cards);
            _mRewardIdx++;
            _mRewardShown = null;
            if (!ShowCoopReward(whenDone)) whenDone();
        };
        page.Closed += LeaveMultiRun;
        _mMap = null;
        _mBuild = null;
        _mRewardShown = offer;
        Content = page;
        return true;
    }

    /// <summary>[F3/G1, G10..G13, G15] What a taken offer sends: a flat pack (the start pack) is <see cref="Lobby.TakeStartPack"/>, a pack with a kind to choose (a victory's or a story's) is <see cref="Lobby.TakePack"/> with the
    /// kind picked on the page, a card pick at a chest is <see cref="Lobby.TakeChestCard"/> and anywhere else <see cref="Lobby.TakeReward"/>, each with the destination picked on the page. Play checks every one against what was offered.</summary>
    private void SendCoopPick(RewardOffer offer, RewardPickPage page, IReadOnlyList<Spell> cards)
    {
        var dest = page.Destination;
        if (offer.IsPack)
        {
            if (offer.PackChoices is not null) { if (page.ChosenKind is { } kind) _lobby!.TakePack(kind, dest); }
            else if (cards.Count > 0) _lobby!.TakeStartPack(dest);
            return;
        }
        bool atChest = _mView is { Phase: RoguePhase.AtNode, NodeKind: EventKind.Treasure };
        foreach (var card in cards)
            if (atChest) _lobby!.TakeChestCard(card.Id, dest); else _lobby!.TakeReward(card.Id, dest);
    }

    /// <summary>[F3] The page of the non-fight node the party is at: its level-up and story offers first (a pick page for each, G10/G11/G15), then the node page.</summary>
    private void ShowCoopNode()
    {
        if (ShowCoopReward(ShowCoopNode)) return;
        ShowMulti(() => RogueScreens.CoopNode(_mView!, MyId, _lobby!, MultiPack, _mNodeUi, () => CoopEditDeck(ShowCoopNode)));
    }

    private void ShowCoopStep(IReadOnlyList<MapNode> options, BackpackPopup.Tab? backpack = null)
    {
        _mNodeUi = NewNodeUi(_settings.EquipNewGear, _settings.AddWonCardsToDeck);
        var view = _mView!;
        if (ShowCoopReward(() => ShowCoopStep(options))) return;      // the road is not voted until every offer of the last node is taken (the start pack too)
        // [F2/V9] The backpack opens as in a solo run (deck, gear, stats), reading the wizard's own run; only the road is shared. Putting a piece on or taking it off travels through the lobby; the deck is read-only here.
        var map = new RunMapPage(view.Me, _settings.Speed, MultiPack, false, false, false, () => RogueScreens.Party(_mView!, MyId, 262),
            new PartyBackpack(id => _lobby!.EquipGear(id), id => _lobby!.UnequipGear(id))) { Save = OnlineSaved };
        map.NodeChosen += node =>
        {
            _lobby!.VotePath(node.Id);
            // [F2/V4] Back returns to the map, so the vote can be changed until the party's road is taken; the new vote travels the same way.
            ShowMulti(() => RogueScreens.CoopWait(_mView!, MyId, "Your vote is in", "Waiting for the rest of the party. The road with the most votes is taken. Press Back to change your vote.", () => ShowCoopStep(options)));
        };
        map.ShowVotes(view, MyId);          // [P1] a vote already in (a friend was quicker) is on the map at once
        map.Closed += LeaveMultiRun;
        map.SaveQuitWanted += LeaveMultiRun;
        map.EndRunWanted += LeaveMultiRun;
        map.DeckEditWanted += () => CoopEditDeck(() => ShowCoopStep(options, BackpackPopup.Tab.Deck));      // [F3/G7] the backpack's Deck tab edits; it comes back open at the Deck tab
        map.SpeedChosen += speed => Remember(_settings with { Speed = speed });
        _mMap = map;
        _mBuild = null;
        Content = map;
        if (backpack is { } tab) map.OpenBackpack(tab);
    }
}
