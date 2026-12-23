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
/// in) — and the order the pages follow. It never touches the player's solo save (no <c>SaveRun</c>, <c>EndRun</c> or <c>AbandonRun</c> in here). What a floor paid goes into the player's own file, as in a
/// solo run (<see cref="RunBank.Record(PlayerStore, Player, Run)"/>).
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
    private bool _mOver;                    // competitive: this player's own run has ended (they may watch the PvP duels of the others)
    private (string Title, string Lead) _mEnd;      // competitive: how it ended, for the page they see then
    private bool _lineLost;                 // the lobby closed because the line was lost, not because the host closed it
    private int _mRewardIdx;                // co-op: how many of view.Rewards this player has already picked
    private IReadOnlyList<RewardOffer>? _mRewardSet;   // [F3/G14] the offer list _mRewardIdx walks: a NEW list (the offers of a new node) starts the walk again from its first offer
    private RewardOffer? _mRewardShown;     // [F3] the offer the pick page on show is for, so a redraw of the run does not rebuild a page (and lose its destination) the wizard is on
    private bool _mGearTaken;               // [task 7.8] co-op: the bought starting piece is taken (the lobby tells the run without it a moment later)
    private CoopNodeState _mNodeUi = NewNodeUi(true, false); // [F2/V7] co-op: what the page of the node on show remembers between its redraws (the gear taken here); fresh for each stop on the road
    private bool _mBoonChanging;            // [F2/V4] competitive: the player pressed Back on the boon page, so their made choices are open to change until they choose again
    private RunMapPage? _mMap;              // the map on the screen, to redraw its side when the lobby tells news
    private Func<UIElement>? _mBuild;       // the board on the screen (not the map), to build it again from a newer view
    private UIElement? _mShown;
    private RogueView? _mRoomView;          // co-op: the view the page of the room was last built from; null = another page or a fight came since

    /// <summary>True while a run with others is on (a test reads it).</summary>
    internal bool InMultiRun => _mView is not null;
    internal RogueView? MultiView => _mView;

    /// <summary>[F3/G19] A fresh page state for a stop on the road: its Equip tick starts as the "Equip new gear" setting says. [F3/G13] The dungeon pack's destination starts as "Add won cards to my deck" says.</summary>
    private static CoopNodeState NewNodeUi(bool equipNewGear, bool addWonCards) => new() { EquipDefault = equipNewGear, PackDest = Runs.DefaultDestination(addWonCards), CombineDest = Runs.DefaultDestination(addWonCards), BoughtTo = Runs.DefaultDestination(addWonCards) };

    private int MyId => _lobby!.Me.Id;
    internal ContentPack MultiPack => _lobby!.RunCards;      // [F1] the RUN's pack (the host's pools) while a run is live, else the built-in one

    private void ResetMultiRun()
    {
        (_mView, _mRun, _mScore, _mAtGate, _mGateSeen, _mOver, _mRewardIdx, _mMap, _mBuild, _mShown) = (null, null, new PlayerScore(), false, false, false, 0, null, null, null);
        (_mNodeUi, _mBoonChanging) = (NewNodeUi(_settings.EquipNewGear, _settings.AddWonCardsToDeck), false);
        (_mRewardSet, _mRewardShown, _mRoomView) = (null, null, null);
        (_mBefore, _mAgain, _mRound, _mGearTaken) = (null, null, -1, false);
    }

    // ---- what the lobby tells ----

    internal void OnRogueEvent(LobbyEvent e)
    {
        // [task 7.7] A competitive run that was over goes on because somebody came back, and this player had left its last page: they watch again. When it is still over there is nothing more to show.
        var told = e switch { LobbyEvent.RogueChanged c => c.View, LobbyEvent.RogueGate g => g.View, LobbyEvent.RogueBoonOffer b => b.View, _ => null };
        if (_mView is null && told is { Mode: RoguelikeMode.Competitive }) { ComeBack(told); return; }
        if (_mView is { Mode: RoguelikeMode.Coop } && e is not LobbyEvent.RogueChanged { View.Phase: RoguePhase.Fighting }) StopWatched();          // [task 7.7] the party's fight is over: they were back during it, and take over
        switch (e)
        {
            case LobbyEvent.RogueReturned r: ComeBack(r.View); break;
            case LobbyEvent.RogueRunStarted s:
                ResetMultiRun();
                TakeView(s.View);
                TakePaid();
                RecordRunBadges();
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

    /// <summary>[task 7.8] The run has begun and Play has paid what this player bought out of their file: it is read again. The host has taken the choice off, so the next run in this lobby starts with nothing bought.</summary>
    private void TakePaid()
    {
        _player = _players.Find(_player!.Name) ?? _player;
    }

    /// <summary>[F3/G14] The newest view the lobby told. A view whose <see cref="RogueView.Rewards"/> is a NEW list (the offers of a new node: Play replaces the list, it never reuses it) starts the walk over its
    /// offers from the first one again; the same list (every redraw of one node) keeps the place. Before this the index was only reset when a fight began, so a chest, story or dungeon whose offers were no more
    /// than the last fight's picks was skipped.</summary>
    private void TakeView(RogueView view)
    {
        _mView = view;
        if (ReferenceEquals(view.Rewards, _mRewardSet)) return;
        _mRewardSet = view.Rewards;
        _mRewardIdx = view.RewardsTaken;          // 0 for new offers; somebody who came back goes on after what they took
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
        if (build != _mBuild) _mStandings = false;
        _mBuild = build;
        _mRoomView = null;
        _mShown = build();
        Content = _mShown;
    }

    private void OnMultiChanged()
    {
        var view = _mView!;
        if (_mOver) { WatchOn(); return; }
        if (view.Mode == RoguelikeMode.Coop)
        {
            if (view.Phase == RoguePhase.AtNode) { if (!OnlyOthersChanged()) ShowCoopNode(); }
            else if (view.Phase == RoguePhase.BeforeFight) { _mNodeUi = NewNodeUi(_settings.EquipNewGear, _settings.AddWonCardsToDeck); ShowMulti(() => RogueScreens.CoopFight(_mView!, MyId, _lobby!, MultiPack)); }
            else if (view.Phase == RoguePhase.FloorCleared) ShowCoopFloor();
            else RefreshMulti();
            return;
        }
        if (view.Contest == ContestPhase.Dueling && InRound && !_mInDuel) { _mAtGate = _mGateSeen = true; ShowMulti(() => RogueScreens.Wait(_mView!, MyId, "The PvP round", "The duels of the round are on. Your own comes next.")); return; }
        if (!RoundIsOver()) RefreshMulti();
    }

    /// <summary>At a room of a co-op run: only a friend did something (a deal, Move on). The page this player is on stays, with its open popup and where it is scrolled to (or the deck editor over it), and only the party
    /// list is drawn again.</summary>
    private bool OnlyOthersChanged()
    {
        if (_mRoomView is not { } built || !_mView!.IsSameRoomFor(MyId, built)) return false;
        if (ReferenceEquals(Content, _mShown)) (_mShown as RogueBoardPage)?.ShowParty?.Invoke(_mView!);
        return true;
    }

    /// <summary>The round this player was in is over and its boons are on: back to the run. [task 7.7] Somebody who came back may be at the next round already, so its number says so and not an empty gate.</summary>
    private bool RoundIsOver()
    {
        var view = _mView!;
        if (_mInDuel || !_mAtGate || view.Contest != ContestPhase.Running || view.Round < _mRound) return false;
        _mAtGate = _mGateSeen = false;
        _mBoonChanging = false;
        _mRun = view.Me;
        MultiAfterRound(view.PvPPay);
        return true;
    }

    /// <summary>The page of somebody whose own run has ended, from the newest view. [task 7.7] The standings go away again when somebody who came back plays on.</summary>
    private void WatchOn()
    {
        if (_mStandings && _mView!.Contest != ContestPhase.Over) ShowMultiSpectator(); else RefreshMulti();
    }

    private bool _mStandings;       // competitive: the standings are the page on show

    private void OnMultiGate()
    {
        if (_mOver) { WatchOn(); return; }
        if (RoundIsOver()) return;
        if (_mAtGate) _mGateSeen = true;
        if (_mAtGate) ShowMulti(() => RogueScreens.Wait(_mView!, MyId, "Waiting at the PvP round", "The round starts when every wizard is here."));
        else RefreshMulti();
    }

    private void OnMultiBoons()
    {
        if (_mOver) { WatchOn(); return; }
        if (!InRound) { RefreshMulti(); return; }
        if (_mInDuel)
        {
            if (_session is { IsOtherSideGone: false }) return;           // the other computer was done with the duel first: this player sees its end, then the boons come (ShowRogueDuel)
            _mInDuel = false;               // the other one left it: nothing more is to be seen, and the lobby hears that this player is back
            DisposeSession();
            _lobby?.DuelDone();
        }
        _mAtGate = _mGateSeen = true;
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
        if (_mRun is null && _mView!.Mode == RoguelikeMode.Competitive) { ResetMultiRun(); return; }          // they had left its last page
        _mInDuel = false;
        StopWatched();              // nobody plays any more: the standings come, whatever is on the screen
        var view = _mView!;
        RecordRunBadges();          // [F3/G21] the run is over: a cleared floor counts for this wizard (and a set worn), on this computer
        if (view.Mode == RoguelikeMode.Competitive) ShowStandings();
        else if (!ShowCoopReward(ShowCoopOver)) ShowCoopOver();      // [F3/G12] the boss's (and a level's) reward picks are made BEFORE the end page, as solo pays them before its end
    }

    private void ShowCoopOver() => ShowMulti(() => RogueScreens.CoopOver(_mView!, MyId, BackToRogueLobby, _mView!.Cleared || _mView.Fell ? Paid(_mView.Me) : null));

    private void ShowStandings()
    {
        ShowMulti(() => RogueScreens.Standings(_mView!, MyId, BackToRogueLobby, Paid(_mRun!)));
        _mStandings = true;
    }

    /// <summary>The lines of what the last floor of a run paid.</summary>
    private IReadOnlyList<string> Paid(Run run) => _player is { } me ? RunBankText.Ended(run, me.RunPoints, me.StashGold) : Array.Empty<string>();

    /// <summary>[user 2026-12-21: "they can just spectate"] The page after the end of this player's own run, also after a watched duel (<paramref name="news"/>: how that ended).</summary>
    private void ShowMultiSpectator(string? news = null)
    {
        if (_mView!.Contest == ContestPhase.Over) ShowStandings();
        else ShowMulti(() =>
        {
            double at = (_mShown as RogueBoardPage)?.Scroll.VerticalOffset ?? 0;          // the page is built again with every report of the others: it stays where the player scrolled to
            var page = RogueScreens.Spectator(_mView!, MyId, _lobby!, _lobby!.State, _mEnd.Title, _mEnd.Lead, Paid(_mRun!), news, LeaveMultiRun);
            page.Scroll.ScrollToVerticalOffset(at);
            return page;
        });
    }

    /// <summary>[user 2026-12-21] Out of the lobby in the middle of a competitive run: it can not be continued, so it ends here with what it has, for the others and in this player's file. A line that was LOST ends
    /// nothing: the run is not reported as ended and pays nothing.</summary>
    private void EndMultiRunHere()
    {
        if (_lobby is null || _player is null || _mRun is null || _mOver || _lineLost || _mView is not { Mode: RoguelikeMode.Competitive, Contest: not ContestPhase.Over }) return;
        _lobby.ReportProgress(-1, _mScore, _mRun, runOver: true);
        _player = RunBank.Record(_players, _player, _mRun);
    }

    /// <summary>[F3/G21] Records THIS wizard's badges for their own run on this computer (Play's <see cref="Lobby.RecordLocalRunBadges"/>: the full gear set worn, and the floor when it is cleared) and keeps the player as it
    /// returns. Idempotent, so it is called after every finished step and at the run's end. Never touches a solo save. [user 2026-12-21] And what the floors of a co-op run paid, each floor once.</summary>
    private void RecordRunBadges()
    {
        if (_lobby is null || _player is null) return;
        _player = _lobby.RecordLocalRunBadges(_players, _player, MultiPack);
        if (_mView is { } view) _player = RunBank.Record(_players, _player, view);
    }

    /// <summary>The run's end screen is done: back to the roguelike page of the lobby (the host may start another run).</summary>
    private void BackToRogueLobby()
    {
        ResetMultiRun();
        _mInDuel = false;
        if (_lobby is null) { ShowModes(); return; }
        ShowLobby();
    }

    /// <summary>Leaving a run with others (the menu, Escape): the player leaves the lobby. In co-op the computer plays their wizard on; a competitive run ends for them. Their own solo save is never touched.</summary>
    private void LeaveMultiRun()
    {
        if (!Sketch.Ask(this, "Leave the run", RunBankText.LeaveQuestion(_mView!, MyId), "Leave", "Stay")) return;
        LeaveLobby(null);
    }

    // ---- a duel of a run with others (a shared co-op fight or a PvP duel): the ordinary duel screen, and the result goes to the lobby ----

    private bool _mInDuel;

    private void ShowRogueDuel(DuelSession session)
    {
        _mInDuel = true;
        _mRoomView = null;
        _session = session;
        var duel = _duel = new DuelScreen { FleeWords = _mView is { Mode: RoguelikeMode.Coop } ? RunEvents.PartyFleeWords : "Leave this fight? It counts as lost for you." };
        bool ended = false;
        duel.Ended += over =>
        {
            if (ended) return;
            ended = true;
            _mInDuel = false;
            DisposeSession();
            ShowMulti(() => RogueScreens.Wait(_mView!, MyId, "The fight is over", "Waiting for the others and the result."));
            _lobby?.RogueDone(over);
            if (_lobbyClosed is { } why) { LeaveLobby(why); return; }
            if (_mView is { Mode: RoguelikeMode.Competitive, Contest: ContestPhase.Awarding }) OnMultiBoons();          // they came while the duel was on
            else if (_mView is { Mode: RoguelikeMode.Competitive }) RoundIsOver();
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
        _mAgain = ShowMultiStartPack;
        if (RunBank.OpenGear(_mRun!, pack) is { Count: > 0 } pieces)          // [task 7.8] the bought piece, the bought pack, then the pack every run has, as in a solo run
        {
            var gear = new StartGearPage(_mRun!, pieces, pack);
            gear.Taken += id =>
            {
                _mRun = RunBank.Picked(RunBank.WearStartGear(_mRun!, pack, id), RunBank.PickGear);
                ShowMultiStartPack();
            };
            gear.Closed += LeaveMultiRun;
            _mMap = null;
            _mBuild = null;
            Content = gear;
            return;
        }
        if (RunBank.OpenPacks(_mRun!, pack) is not [{ } offer, ..]) { ShowMultiMap(); return; }
        var page = new RewardPickPage(offer, _mRun!.Level, _mRun, pack, Runs.DefaultDestination(_settings.AddWonCardsToDeck));
        page.Taken += cards =>
        {
            _mRun = RunBank.Picked(Runs.GainCards(_mRun!, cards, pack, page.Destination), _mRun!.ToPick?.Contains(RunBank.PickCards) == true ? RunBank.PickCards : RunBank.PickStart);
            KeepMultiCopy();
            if (_mRun.ToPick is null) ShowMultiMap(); else ShowMultiStartPack();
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
        (_mBefore, _mAgain) = (null, null);
        var page = new RunMapPage(_mRun!, _settings.Speed, MultiPack, _settings.AddWonCardsToDeck, _settings.KeepRunSaveCopyAtEveryRewardPick, _settings.EquipNewGear, MultiSide) { Online = RunWords.OnlineSave(coop: false, host: false) };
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
            var edited = _run!;
            _run = null;
            _lobby!.EditRun(view.Me, edited);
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
        if (Runs.LeadsToFight(_mRun!, node))
        {
            _mRun = Runs.CountFightTry(_mRun!, node);          // a fled boss is fought again with fresh dice, as in a solo run
            _lobby!.ReportProgress(-1, _mScore, _mRun);          // [task 7.7] also after the line was lost and the game was closed
        }
        _mBefore = _mRun;
        if (node.Kind is EventKind.Duel or EventKind.PvPDuel or EventKind.Boss)
        {
            PlayRunFight(RunDuels.Duel(_mRun!, node, pack, boon), node, () => _mRun!, step => MultiAfterStep(node, step), boon, pack);
            return;
        }
        var page = new RunEventPage(_mRun!, node, pack, boon, stash: true) { AddWonCardsToDeck = _settings.AddWonCardsToDeck, EquipNewGear = _settings.EquipNewGear };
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
        _mBefore = null;
        if (step.RunOver) { MultiRunEnded(node, step.Run, fell: true); return; }
        _mRun = RunBank.Scored(step, node);                           // what this floor pays in the end, as in a solo run
        _mScore = RunContest.ScoreStep(_mScore, step, node);          // the points of a won fight (Play's rule), on the scoreboard of the whole run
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

    /// <summary>[task 7.9] The switch "Keep a copy of the run save at every reward pick" in a competitive run: as in a solo run (U40), in the folder of the runs with others.</summary>
    private void KeepMultiCopy()
    {
        if (_settings.KeepRunSaveCopyAtEveryRewardPick && _player is not null) OnlineRunStore.SaveCopy(_player.Name, _mRun!);
    }

    private void MultiRewards(IReadOnlyList<RewardOffer> offers, int at, Action done)
    {
        if (at >= offers.Count) { done(); return; }
        _mAgain = () => MultiRewards(offers, at, done);
        var pack = MultiPack;
        RewardPickPage? page = null;
        page = new RewardPickPage(offers[at], _mRun!.Level, _mRun, pack, Runs.DefaultDestination(_settings.AddWonCardsToDeck), () => { _mRun = RunPotion.Drink(_mRun!, pack); page!.ShowRun(_mRun); });
        page.Taken += cards =>
        {
            _mRun = Runs.GainCards(_mRun!, cards, pack, page.Destination);
            KeepMultiCopy();
            MultiRewards(offers, at + 1, done);
        };
        page.Closed += LeaveMultiRun;
        Content = page;
    }

    /// <summary>A node is done and its rewards are taken: the report to the lobby and then the map, the wait at a PvP round's gate, or the end of this player's run.</summary>
    private void MultiFinishStep(MapNode node)
    {
        bool cleared = Runs.IsFloorCleared(_mRun!);
        _mAgain = cleared ? () => MultiFinishStep(node) : null;
        if (cleared && Runs.NextFloor(_mRun!) is { } next)          // [task 7.2] the run goes on past the boss: the points of the floor are on the board at once, and this player goes on or stops
        {
            _lobby!.ReportProgress(-1, _mScore, _mRun!);
            RecordRunBadges();
            _player = RunBank.Record(_players, _player!, _mRun!);
            ShowMulti(() =>
            {
                var page = new RunOverPage(_mRun!, true, _player!.RogueFloorsCleared, _player, next, pack: MultiPack, others: RunBankText.Alone(_mRun!, next));
                page.Continued += () =>
                {
                    _mRun = next;
                    _lobby!.ReportProgress(-1, _mScore, next);
                    ShowMultiMap();
                };
                page.Closed += () => { if (Sketch.Ask(this, "Stop here", RunBankText.StopAloneQuestion, "Stop", "Stay")) MultiRunEnded(node, _mRun!, fell: false); };
                return page;
            });
            return;
        }
        if (cleared) { MultiRunEnded(node, _mRun!, fell: false); return; }
        int round = RunContest.RoundAfter(_mRun!.Arc, node.Row) ?? -1;
        if (round <= _mView!.Round) round = -1;          // [task 7.7] it was fought while this player was away: past it, nobody waits there
        _lobby!.ReportProgress(round, _mScore, _mRun!);
        RecordRunBadges();          // [F3/G21] a finished step: the gear set this wizard wears counts, as it does in a solo save
        if (round >= 0)
        {
            _mAtGate = true;
            _mGateSeen = false;
            _mRound = round;
            ShowMulti(() => RogueScreens.Wait(_mView!, MyId, "Waiting at the PvP round", "The round starts when every wizard is here."));
        }
        else ShowMultiMap();
    }

    /// <summary>This player's own run has ended: a fallen wizard, the last floor's boss down, or stopped after a floor. The final report (their run is over) and its record; then they may watch the others, and the standings come when all are done.</summary>
    private void MultiRunEnded(MapNode node, Run run, bool fell)
    {
        _mOver = true;
        if (fell) run = run with { Health = 0 };         // the run is still that from before the lost fight: nobody may see a fallen wizard in full health
        _mRun = run;
        _lobby!.ReportProgress(-1, _mScore, run, runOver: true);
        RecordRunBadges();          // [F3/G21] this wizard's run is over: a cleared floor counts for them (and a set worn)
        _player = RunBank.Record(_players, _player!, run);
        bool stopped = !fell && Runs.NextFloor(run) is not null;          // [task 7.2] a floor cleared and another to come: they pressed "Stop here"
        string lead = fell ? RunBankText.FellAlone : stopped ? RunBankText.StoppedAlone : $"{RunBankText.Cleared(run, null)} The standings come when every wizard is done.";
        _mEnd = (fell || stopped ? "Your run is over" : "Floor cleared", lead);
        ShowMultiSpectator();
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
        if (_mRewardShown is not null && ReferenceEquals(_mRewardShown, offer) && Content is RewardPickPage shown) { shown.ShowRun(view.Me); return true; }
        var page = new RewardPickPage(offer, view.Me.Level, view.Me, MultiPack, Runs.DefaultDestination(_settings.AddWonCardsToDeck), () => _lobby!.DrinkPotion());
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

    /// <summary>[task 7.2] The boss of a floor is down and the party goes on: the boss's card picks first, then the page of the cleared floor, built again each time somebody goes on or leaves. The lobby tells the
    /// road of the next floor when everybody has pressed Continue.</summary>
    private void ShowCoopFloor()
    {
        if (ShowCoopReward(ShowCoopFloor)) return;
        ShowMulti(CoopFloorPage);
    }

    private UIElement CoopFloorPage()
    {
        var view = _mView!;
        var next = Runs.NextFloor(view.Me)!;
        var page = new RunOverPage(view.Me, true, _player!.RogueFloorsCleared, _player, next, pack: MultiPack, others: RunBankText.Together(view, MyId, next));
        page.Continued += () => _lobby!.NextFloor();
        page.Closed += () => { if (Sketch.Ask(this, "Stop here", RunBankText.StopTogether(_lobby is HostLobby), "Stop", "Stay")) LeaveLobby(null); };
        return page;
    }

    /// <summary>[F3] The page of the non-fight node the party is at: its level-up and story offers first (a pick page for each, G10/G11/G15), then the node page.</summary>
    private void ShowCoopNode()
    {
        if (_mView!.OpenChoice is null && ShowCoopReward(ShowCoopNode)) return;          // the room's own choice first, then the card picks of its levels, as in a solo run
        ShowMulti(() => RogueScreens.CoopNode(_mRoomView = _mView!, MyId, _lobby!, MultiPack, _mNodeUi, () => CoopEditDeck(ShowCoopNode)));
    }

    private void ShowCoopStep(IReadOnlyList<MapNode> options, BackpackPopup.Tab? backpack = null)
    {
        _mNodeUi = NewNodeUi(_settings.EquipNewGear, _settings.AddWonCardsToDeck);
        var view = _mView!;
        if (!_mGearTaken && _mView!.StartGear is { Count: > 0 } pieces)          // [task 7.8] the piece this player bought for the run, before the packs
        {
            var gear = new StartGearPage(_mView!.Me, pieces, MultiPack);
            gear.Taken += id =>
            {
                _mGearTaken = true;
                _lobby!.TakeGear(id);
                ShowCoopStep(options);
            };
            gear.Closed += LeaveMultiRun;
            _mMap = null;
            _mBuild = null;
            Content = gear;
            return;
        }
        if (ShowCoopReward(() => ShowCoopStep(options))) return;      // the road is not voted until every offer of the last node is taken (the start pack too)
        // [F2/V9] The backpack opens as in a solo run (deck, gear, stats), reading the wizard's own run; only the road is shared. Putting a piece on or taking it off travels through the lobby; the deck is read-only here.
        var map = new RunMapPage(view.Me, _settings.Speed, MultiPack, _settings.AddWonCardsToDeck, false, _settings.EquipNewGear, () => RogueScreens.Party(_mView!, MyId, 262),
            new PartyBackpack(id => _lobby!.EquipGear(id), id => _lobby!.UnequipGear(id), id => _lobby!.SellGear(id), (was, now) => _lobby!.EditRun(was, now), () => _lobby!.DrinkPotion())) { Online = RunWords.OnlineSave(coop: true, _lobby is HostLobby) };
        map.NodeChosen += node =>
        {
            if (Runs.WhyNoFight(_mView!.Me, node, MultiPack) is {} why) { Sketch.Ask(this, "Empty deck", why); return; }
            _lobby!.VotePath(node.Id);
            // [F2/V4] Back returns to the map, so the vote can be changed until the party's road is taken; the new vote travels the same way.
            ShowMulti(() => RogueScreens.CoopWait(_mView!, MyId, "Your vote is in", "Waiting for the rest of the party. The road with the most votes is taken. Press Back to change your vote.", () => ShowCoopStep(options), () => _lobby!.DrinkPotion(), MultiPack));
        };
        map.ShowVotes(view, MyId);          // [P1] a vote already in (a friend was quicker) is on the map at once
        map.Closed += LeaveMultiRun;
        map.SaveQuitWanted += LeaveMultiRun;
        map.EndRunWanted += LeaveMultiRun;
        map.DeckEditWanted += () => CoopEditDeck(() => ShowCoopStep(options, BackpackPopup.Tab.Deck));      // [F3/G7] the backpack's Deck tab edits; it comes back open at the Deck tab
        map.AddWonChosen += on => Remember(_settings with { AddWonCardsToDeck = on });
        map.EquipGearChosen += on => Remember(_settings with { EquipNewGear = on });
        map.SpeedChosen += speed => Remember(_settings with { Speed = speed });
        _mMap = map;
        _mBuild = null;
        Content = map;
        if (backpack is { } tab) map.OpenBackpack(tab);
    }
}
