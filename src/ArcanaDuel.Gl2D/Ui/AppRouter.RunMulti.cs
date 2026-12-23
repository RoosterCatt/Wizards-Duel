using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A roguelike run played with others (0.8.4.3, E9, P5c), driven from the router over the lobby: the Gl2D twin of the WPF <c>MainWindow.RunMulti.cs</c>. The router only DRAWS what the lobby
/// tells it (<see cref="LobbyEvent"/>s carrying a <see cref="RogueView"/>) and sends choices back through the <see cref="Lobby"/>; every multiplayer rule (the scoreboard, the PvP gate and
/// pairing, the boon award, the co-op vote, the knock-out, the points of a step) is in Play. What this file holds is the LOCAL part of a competitive run — each player's own PvE run on this
/// computer (the solo pages, with the boon in) — and the order the pages follow. It never touches the player's solo save (no <c>SaveRun</c>, <c>EndRun</c> or <c>AbandonRun</c> in here).
/// What a floor paid goes into the player's own file, as in a solo run (<see cref="RunBank.Record(PlayerStore, Player, RogueRun)"/>).
/// </summary>
public sealed partial class AppRouter
{
    private RogueView? mView;               // the newest view the lobby told (null: no run with others is on)
    private RogueRun? mRun;                 // competitive: this player's own run as it stands between steps (co-op reads view.Me)
    private PlayerScore mScore = new();     // competitive: the fights, bosses and floors of this player (the PvP wins are the contest's, taken from the view)
    private bool mAtGate;                   // competitive: this player has reported arriving at a PvP round and waits for it (and its boons) to be over
    private bool mGateSeen;                 // competitive: the lobby has told the gate or a round since this player arrived (a later quiet update then means the round is over)
    private bool mOver;                     // competitive: this player's own run has ended (they may watch the PvP duels of the others)
    private (string Title, string Lead) mEnd;       // competitive: how it ended, for the page they see then
    private bool lineLost;                  // the lobby closed because the line was lost, not because the host closed it
    private int mRewardIdx;                 // co-op: how many of view.Rewards this player has already picked (of THE set below; a new set starts again at 0, [F3/G14])
    private bool mGearTaken;                // [task 7.8] co-op: the bought starting piece is taken (the lobby tells the run without it a moment later)
    private IReadOnlyList<RewardOffer>? mRewardSet;      // [F3/G14] co-op: the set of offers mRewardIdx counts in (Play makes a new list for each node's offers, so a different list is a new set)
    private RewardPickPage? mRewardPage;    // [F3] co-op: the reward page on the screen, so a view that comes while the player picks does not draw it again
    private RunMapPage? mMap;               // the map on the screen, to redraw its side when the lobby tells news
    private Func<ScreenPage>? mBuild;       // the board on the screen (not the map), to build it again from a newer view
    private ScreenPage? mShown;
    private RogueView? mRoomView;           // co-op: the view the page of the room was last built from; null = another page or a fight came since
    private bool mInDuel;                   // the duel on the screen is a shared co-op fight or a PvP duel of a run with others
    private bool mBoonChanging;             // [F2/V4] competitive: the player pressed Back on the boon page to change a choice already made
    private CoopNodeState mNode = new();    // [F2] co-op: what the player did at the node they are at (a gear taken, the tab shown), so a page drawn again keeps it
    private BackpackPopup.Tab? mReopenBackpack;     // [F3/G7] co-op: the backpack tab to open again on the map once Play has applied a deck edit (the popup holds its own copy of the run)

    /// <summary>True while a run with others is on (a test reads it).</summary>
    internal bool InMultiRun => mView is not null;
    internal RogueView? MultiView => mView;
    /// <summary>The player's own run of a competitive run with others, as it stands between steps (a test reads it).</summary>
    internal RogueRun? MultiRun => mRun;

    private int MyId => lobby!.Me.Id;
    internal ContentPack MultiPack => lobby!.RunCards;       // [F1] the RUN's pack (the host's pools) while a run is live, else the built-in one

    private void ResetMultiRun()
    {
        (mView, mRun, mScore, mAtGate, mGateSeen, mOver, mRewardIdx, mMap, mBuild, mShown) = (null, null, new PlayerScore(), false, false, false, 0, null, null, null);
        (mBoonChanging, mNode, mReopenBackpack, mRewardSet, mRewardPage, mRoomView) = (false, new CoopNodeState(), null, null, null, null);
        (mBefore, mAgain, mRound, mGearTaken) = (null, null, -1, false);
    }

    // ---- what the lobby tells ----

    private void OnRogueEvent(LobbyEvent e)
    {
        // [task 7.7] A competitive run that was over goes on because somebody came back, and this player had left its last page: they watch again. When it is still over there is nothing more to show.
        var told = e switch { LobbyEvent.RogueChanged c => c.View, LobbyEvent.RogueGate g => g.View, LobbyEvent.RogueBoonOffer b => b.View, _ => null };
        if (mView is null && told is { Mode: RoguelikeMode.Competitive }) { ComeBack(told); return; }
        if (mView is { Mode: RoguelikeMode.Coop } && e is not LobbyEvent.RogueChanged { View.Phase: RoguePhase.Fighting }) StopWatched();          // [task 7.7] the party's fight is over: they were back during it, and take over
        switch (e)
        {
            case LobbyEvent.RogueReturned r: ComeBack(r.View); break;
            case LobbyEvent.RogueRunStarted s:
                ResetMultiRun();
                mView = s.View;
                TakePaid();
                RecordRunBadges();
                if (s.View.Mode == RoguelikeMode.Competitive) { mRun = s.View.Me; ShowMultiStartPack(); }
                else ShowMulti(() => RogueScreens.CoopWait(mView!, MyId, "The run begins", "Waiting for the party to be ready."));
                break;
            case LobbyEvent.RogueFightStarting f:
                mRewardIdx = 0;
                mMap = null;
                DisposeSession();
                ShowRogueDuel(f.Session);
                break;
            case LobbyEvent.RoguePathVote v:
                mView = v.View;
                mNode.Observe(v.View);
                RecordRunBadges();                      // [F3/G21] a step has finished: a full gear set worn now counts
                ShowCoopStep(v.Options);
                break;
            case LobbyEvent.RogueChanged c: UpdateMulti(c.View); OnMultiChanged(); break;
            case LobbyEvent.RogueGate g: UpdateMulti(g.View); OnMultiGate(); break;
            case LobbyEvent.RogueBoonOffer b: UpdateMulti(b.View); OnMultiBoons(); break;
            case LobbyEvent.RogueRunOver o: UpdateMulti(o.View); OnMultiOver(); break;
            case LobbyEvent.RogueAborted a:         // [F1] the host's pools could not be shared and verified: no run began, so say why and stay on the roguelike page
                Sketch.Ask(root, "The run did not start", a.Why, answered: _ => BackToRogueLobby());
                break;
        }
    }

    private void UpdateMulti(RogueView view)
    {
        mView = view;
        mNode.Observe(view);                                                  // [F2] the node page keeps what was done at it (a gear taken, the rerolls made) while the views come
        if (view.Contest != ContestPhase.Awarding) mBoonChanging = false;     // [F2/V4] "change my choice" lasts only while the boons are being awarded
        if (view.Mode == RoguelikeMode.Competitive && view.Scores.FirstOrDefault(s => s.Id == MyId) is { } mine)
            mScore = mScore with { PvPWins = mine.Score.PvPWins };      // the PvP wins are the contest's: a report must not wipe them
        RecordRunBadges();                                                    // [F3/G21] Play's run of the local player is the truth: a set worn or a floor cleared is credited when a view says so
    }

    /// <summary>[F3/G21] Credits the local player's badges for their run in Play (<see cref="Lobby.RecordLocalRunBadges"/>: the gear set worn and, at the end, the floors cleared) and keeps the player as it comes back.
    /// Idempotent in Play, so it can be called after every finished step and at the run's end, co-op and competitive alike. [user 2026-12-21] And what the floors of a co-op run paid, each floor once.</summary>
    private void RecordRunBadges()
    {
        if (lobby is null || player is null) return;
        player = lobby.RecordLocalRunBadges(players, player, MultiPack);
        if (mView is { } view) player = RunBank.Record(players, player, view);
    }

    /// <summary>The page on the screen builds again from the newest view (the scoreboard moved), or the map redraws its side.</summary>
    private void RefreshMulti()
    {
        if (mMap is not null && ReferenceEquals(current, mMap))
        {
            if (mView is { Mode: RoguelikeMode.Coop } coop) { mMap.SyncRun(coop.Me); mMap.ShowVotes(coop, MyId); }          // [F2/V9] the party map's backpack opens on the wizard as Play has it now; [P1] and who voted for which room
            mMap.ReloadSide();
            if (mReopenBackpack is { } tab && !mMap.BackpackOpen) { mReopenBackpack = null; mMap.OpenBackpack(tab); }      // [F3/G7] the edited deck is Play's now: the backpack opens on it
        }
        else if (mBuild is not null && ReferenceEquals(current, mShown)) ShowMulti(mBuild);
    }

    private void ShowMulti(Func<ScreenPage> build)
    {
        mMap = null;
        if (build != mBuild) mStandings = false;
        mBuild = build;
        mRoomView = null;
        mShown = build();
        Show(mShown);
    }

    private void OnMultiChanged()
    {
        var view = mView!;
        if (mOver) { WatchOn(); return; }
        if (view.Mode == RoguelikeMode.Coop)
        {
            if (view.Phase == RoguePhase.AtNode) { if (!OnlyOthersChanged()) ShowCoopNode(); }
            else if (view.Phase == RoguePhase.BeforeFight) ShowMulti(CoopFightPage);
            else if (view.Phase == RoguePhase.FloorCleared) ShowCoopFloor();
            else RefreshMulti();
            return;
        }
        if (view.Contest == ContestPhase.Dueling && InRound && !mInDuel) { mAtGate = mGateSeen = true; ShowMulti(() => RogueScreens.Wait(mView!, MyId, "The PvP round", "The duels of the round are on. Your own comes next.")); return; }
        if (!RoundIsOver()) RefreshMulti();
    }

    /// <summary>At a room of a co-op run: only a friend did something (a deal, Move on). The page this player is on stays, with its open popup and where it is scrolled to (or the deck editor over it), and only the party
    /// list is drawn again.</summary>
    private bool OnlyOthersChanged()
    {
        if (mRoomView is not { } built || !mView!.IsSameRoomFor(MyId, built)) return false;
        if (ReferenceEquals(current, mShown)) (mShown as RogueBoardPage)?.ShowParty?.Invoke(mView!);
        return true;
    }

    /// <summary>The round this player was in is over and its boons are on: back to the run. [task 7.7] Somebody who came back may be at the next round already, so its number says so and not an empty gate.</summary>
    private bool RoundIsOver()
    {
        var view = mView!;
        if (mInDuel || !mAtGate || view.Contest != ContestPhase.Running || view.Round < mRound) return false;
        mAtGate = mGateSeen = false;
        mRun = view.Me;
        MultiAfterRound(view.PvPPay);
        return true;
    }

    /// <summary>The page of somebody whose own run has ended, from the newest view. [task 7.7] The standings go away again when somebody who came back plays on.</summary>
    private void WatchOn()
    {
        if (mStandings && mView!.Contest != ContestPhase.Over) ShowMultiSpectator(); else RefreshMulti();
    }

    private bool mStandings;        // competitive: the standings are the page on show

    /// <summary>[F3] The page of the non-fight node a co-op party is at, built from the newest view. Edit deck opens the solo deck editor over this wizard's deck; the edited deck goes through <see cref="Lobby.EditDeck"/>.</summary>
    private ScreenPage CoopNodePage()
    {
        (mNode.CardPlace, mNode.PlaceChosen) = (settings.LastCardPlace, KeepCardPlace);
        return RogueScreens.CoopNode(mRoomView = mView!, MyId, lobby!, MultiPack, mNode, RefreshMulti, () => CoopEditDeck(() => ShowMulti(CoopNodePage)), settings.EquipNewGear, settings.AddWonCardsToDeck);
    }

    /// <summary>[F3/G7] The deck editor of the solo run over the co-op wizard's deck (on the lobby's pack). When it is closed a changed deck travels as one choice (<see cref="Lobby.EditDeck"/>; Play refuses an illegal one)
    /// and <paramref name="back"/> shows the page it came from; the screen's own copy of the run is thrown away, so what the page shows next is what Play holds.</summary>
    private void CoopEditDeck(Action back)
    {
        var before = mView!.Me;
        run = before;
        ShowRunDeckFrom(() =>
        {
            var edited = run!;
            run = null;
            lobby?.EditRun(before, edited);
            back();
        }, MultiPack);
    }

    private void OnMultiGate()
    {
        if (mOver) { WatchOn(); return; }
        if (RoundIsOver()) return;
        if (mAtGate) mGateSeen = true;
        if (mAtGate) ShowMulti(() => RogueScreens.Wait(mView!, MyId, "Waiting at the PvP round", "The round starts when every wizard is here."));
        else RefreshMulti();
    }

    private void OnMultiBoons()
    {
        if (mOver) { WatchOn(); return; }
        if (!InRound) { RefreshMulti(); return; }
        if (mInDuel)
        {
            if (session is { IsOtherSideGone: false }) return;           // the other computer was done with the duel first: this player sees its end, then the boons come (ShowRogueDuel)
            mInDuel = false;                // the other one left it: nothing more is to be seen, and the lobby hears that this player is back
            DisposeSession();
            lobby?.DuelDone();
        }
        mAtGate = mGateSeen = true;
        ShowMulti(BoonPage);
    }

    /// <summary>[F2/V4] The boon page: a choice already made can be changed until the award is over. Back lets the player pick again; the new pick or vote travels like the first (Play keeps the newest).</summary>
    private ScreenPage BoonPage() => RogueScreens.BoonAward(mView!, MyId,
        (recipient, id, voting) =>
        {
            mBoonChanging = false;
            if (voting) lobby!.VoteBoon(recipient, id); else lobby!.PickBoon(id);
        },
        changing: mBoonChanging,
        change: () => { mBoonChanging = true; RefreshMulti(); });

    private void OnMultiOver()
    {
        if (mRun is null && mView!.Mode == RoguelikeMode.Competitive) { ResetMultiRun(); return; }          // they had left its last page
        mInDuel = false;
        StopWatched();              // nobody plays any more: the standings come, whatever is on the screen
        var view = mView!;
        if (view.Mode == RoguelikeMode.Competitive) ShowStandings();
        else ShowCoopRewards(() => ShowMulti(() => RogueScreens.CoopOver(mView!, MyId, BackToRogueLobby, mView!.Cleared || mView.Fell ? Paid(mView.Me) : null)));      // [F3/G12] the boss's (or the last fight's) card picks come BEFORE the end page, as in a solo run
    }

    private void ShowStandings()
    {
        ShowMulti(() => RogueScreens.Standings(mView!, MyId, BackToRogueLobby, Paid(mRun!)));
        mStandings = true;
    }

    /// <summary>The lines of what the last floor of a run paid.</summary>
    private IReadOnlyList<string> Paid(RogueRun ended) => player is { } me ? RunBankText.Ended(ended, me.RunPoints, me.StashGold) : Array.Empty<string>();

    /// <summary>[user 2026-12-21: "they can just spectate"] The page after the end of this player's own run, also after a watched duel (<paramref name="news"/>: how that ended).</summary>
    private void ShowMultiSpectator(string? news = null)
    {
        if (mView!.Contest == ContestPhase.Over) ShowStandings();
        else ShowMulti(() =>
        {
            var at = (mShown as RogueBoardPage)?.Scroll.VerticalOffset ?? 0;          // the page is built again with every report of the others: it stays where the player scrolled to
            var page = RogueScreens.Spectator(mView!, MyId, lobby!, lobby!.State, mEnd.Title, mEnd.Lead, Paid(mRun!), news, LeaveMultiRun);
            page.Scroll.ScrollToVerticalOffset(at);
            return page;
        });
    }

    /// <summary>[user 2026-12-21] Out of the lobby in the middle of a competitive run: it can not be continued, so it ends here with what it has, for the others and in this player's file. A line that was LOST ends
    /// nothing: the run is not reported as ended and pays nothing.</summary>
    private void EndMultiRunHere()
    {
        if (lobby is null || player is null || mRun is null || mOver || lineLost || mView is not { Mode: RoguelikeMode.Competitive, Contest: not ContestPhase.Over }) return;
        lobby.ReportProgress(-1, mScore, mRun, runOver: true);
        player = RunBank.Record(players, player, mRun);
    }

    /// <summary>[task 7.8] The run has begun and Play has paid what this player bought out of their file: it is read again. The host has taken the choice off, so the next run in this lobby starts with nothing bought.</summary>
    private void TakePaid()
    {
        player = players.Find(player!.Name) ?? player;
    }

    /// <summary>The run's end screen is done: back to the roguelike page of the lobby (the host may start another run).</summary>
    private void BackToRogueLobby()
    {
        ResetMultiRun();
        mInDuel = false;
        if (lobby is null) { ShowModes(); return; }
        ShowLobby();
    }

    /// <summary>Leaving a run with others (a Back or the backpack's quit): the player leaves the lobby, after being asked. In co-op the computer plays their wizard on; a competitive run ends for them. Their own
    /// solo save is never touched.</summary>
    private void LeaveMultiRun()
    {
        Sketch.Ask(root, "Leave the run", RunBankText.LeaveQuestion(mView!, MyId), "Leave", "Stay", answered: yes => { if (yes && lobby is not null) LeaveLobby(null); });
    }

    // ---- a duel of a run with others (a shared co-op fight or a PvP duel): the ordinary duel screen, and the result goes to the lobby ----

    private void ShowRogueDuel(DuelSession started)
    {
        mInDuel = true;
        mRoomView = null;
        session = started;
        var screen = duel = new DuelScreen { FleeWords = mView is { Mode: RoguelikeMode.Coop } ? RunEvents.PartyFleeWords : "Leave this fight? It counts as lost for you." };
        if (DuelClock is { } clock) screen.Clock = clock;
        bool ended = false;
        screen.Ended += over =>
        {
            if (ended) return;
            ended = true;
            mInDuel = false;
            DisposeSession();
            ShowMulti(() => RogueScreens.Wait(mView!, MyId, "The fight is over", "Waiting for the others and the result."));
            lobby?.RogueDone(over);
            if (lobbyClosed is { } why) { LeaveLobby(why); return; }
            if (mView is { Mode: RoguelikeMode.Competitive, Contest: ContestPhase.Awarding }) OnMultiBoons();          // they came while the duel was on
            else if (mView is { Mode: RoguelikeMode.Competitive }) RoundIsOver();
        };
        screen.Failed += ex => Fail("The fight hit an unexpected error.", ex);
        screen.SpeedChanged += speed => Remember(settings with { Speed = speed });
        screen.SpeedWanted += speed => lobby?.ProposeSpeed(speed);
        screen.SpeedAnswered += yes => lobby?.VoteSpeed(yes);
        Show(screen);
        screen.Begin(started, settings.Speed);
        screen.ShowChat(lobby);
    }

    // ---- competitive: this player's own PvE run, here ----

    private void ShowMultiStartPack()
    {
        var pack = MultiPack;
        mAgain = ShowMultiStartPack;
        if (RunBank.OpenGear(mRun!, pack) is { Count: > 0 } pieces)          // [task 7.8] the bought piece, the bought pack, then the pack every run has, as in a solo run
        {
            var gear = new StartGearPage(mRun!, pieces, pack);
            gear.Taken += id =>
            {
                mRun = RunBank.Picked(RunBank.WearStartGear(mRun!, pack, id), RunBank.PickGear);
                ShowMultiStartPack();
            };
            gear.Closed += LeaveMultiRun;
            mMap = null;
            mBuild = null;
            Show(gear);
            return;
        }
        if (RunBank.OpenPacks(mRun!, pack) is not [{ } offer, ..]) { ShowMultiMap(); return; }
        var page = new RewardPickPage(offer, mRun!.Level, mRun, pack, settings.CardPlace);
        page.PlaceChosen += KeepCardPlace;
        page.Taken += cards =>
        {
            mRun = RunBank.Picked(Runs.GainCards(mRun!, cards, pack, page.Destination), mRun!.ToPick?.Contains(RunBank.PickCards) == true ? RunBank.PickCards : RunBank.PickStart);
            KeepMultiCopy();
            if (mRun.ToPick is null) ShowMultiMap(); else ShowMultiStartPack();
        };
        page.Closed += LeaveMultiRun;
        mMap = null;
        mBuild = null;
        Show(page);
    }

    private Element MultiSide() => mView is { } view ? RogueScreens.CompetitiveSide(view, MyId) : new StackPanel();

    private void ShowMultiMap(BackpackPopup.Tab? backpack = null)
    {
        DisposeSession();
        (mBefore, mAgain) = (null, null);
        var page = new RunMapPage(mRun!, settings.Speed, MultiPack, settings.AddWonCardsToDeck, settings.KeepRunSaveCopyAtEveryRewardPick, settings.EquipNewGear, MultiSide) { Online = RunWords.OnlineSave(coop: false, host: false) };
        page.NodeChosen += MultiEnterNode;
        page.RunChanged += changed => mRun = changed;
        page.Closed += LeaveMultiRun;
        page.SaveQuitWanted += LeaveMultiRun;
        page.EndRunWanted += LeaveMultiRun;
        page.DeckEditWanted += () => MultiEditDeck();
        page.SpeedChosen += speed => Remember(settings with { Speed = speed });
        page.AddWonChosen += on => Remember(settings with { AddWonCardsToDeck = on, LastCardPlace = null });                    // [F3/G25] the backpack's switches are remembered, as in a solo run
        page.KeepCopyChosen += on => Remember(settings with { KeepRunSaveCopyAtEveryRewardPick = on });
        page.EquipGearChosen += on => Remember(settings with { EquipNewGear = on });
        mMap = page;
        mBuild = null;
        Show(page);
        if (backpack is { } tab) page.OpenBackpack(tab);
    }

    /// <summary>The deck editor over the run (borrowing the solo editor page, which works on <c>run</c>; the solo field is empty while a run with others is on, and is emptied again after).</summary>
    private void MultiEditDeck(RogueRun? from = null, Action? back = null)
    {
        run = from ?? mRun;
        ShowRunDeckFrom(() => { mRun = run; run = null; if (back is not null) back(); else ShowMultiMap(BackpackPopup.Tab.Deck); });
    }

    private void MultiEnterNode(MapNode node)
    {
        var pack = MultiPack;
        var boon = mView?.MyBoon;
        if (Runs.WhyNoFight(mRun!, node, pack) is { } why) { Sketch.Ask(root, "Empty deck", why); return; }
        if (RunContest.IsPvPRoom(mRun!, node))          // [user 2026-12-18] a PvP room is the round against another player: no fight of its own, straight to the gate
        {
            mRun = RunEvents.Finished(mRun!, node);
            MultiFinishStep(node);
            return;
        }
        if (Runs.LeadsToFight(mRun!, node))
        {
            mRun = Runs.CountFightTry(mRun!, node);          // a fled boss is fought again with fresh dice, as in a solo run
            lobby!.ReportProgress(-1, mScore, mRun);          // [task 7.7] also after the line was lost and the game was closed
        }
        mBefore = mRun;
        if (node.Kind is EventKind.Duel or EventKind.PvPDuel or EventKind.Boss)
        {
            PlayRunFight(RunDuels.Duel(mRun!, node, pack, boon), node, () => mRun!, step => MultiAfterStep(node, step), boon, pack);
            return;
        }
        var page = new RunEventPage(mRun!, node, pack, boon, stash: true) { CardPlace = settings.CardPlace, AddWonCardsToDeck = settings.AddWonCardsToDeck, EquipNewGear = settings.EquipNewGear };
        page.PlaceChosen += KeepCardPlace;
        page.FightWanted += (plan, at) => PlayRunFight(plan, at, () => page.Run, step => { Show(page); page.FightEnded(step); }, boon, pack);
        page.DeckEditWanted += () => MultiEditDeck(page.Run, () => { Show(page); page.DeckEdited(mRun!); });
        page.Finished += step => MultiAfterStep(node, step);
        page.Closed += LeaveMultiRun;
        mMap = null;
        mBuild = null;
        Show(page);
    }

    private void MultiAfterStep(MapNode node, StepResult step)
    {
        mBefore = null;
        if (step.RunOver) { MultiRunEnded(step.Run, fell: true); return; }
        mRun = RunBank.Scored(step, node);                          // what this floor pays in the end, as in a solo run
        mScore = RunContest.ScoreStep(mScore, step, node);          // the points of a won fight (Play's rule), on the scoreboard of the whole run
        MultiRewards(MultiOffers(node, step), 0, () => MultiFinishStep(node));
    }

    /// <summary>[user 2026-12-18] The PvP round is over and its boons are on: the winner's card picks first (a PvP room pays like a normal duel; Play has added the XP and the gold to the run already), then the map.</summary>
    private void MultiAfterRound(StepResult? pay)
    {
        if (pay is null) { ShowMultiMap(); return; }
        var room = mRun!.Map.Nodes.First(n => n.Id == mRun.At);
        MultiRewards(MultiOffers(room, pay), 0, () =>
        {
            lobby!.ReportProgress(-1, mScore, mRun!);          // the picked cards are in the run every computer holds
            RecordRunBadges();
            ShowMultiMap();
        });
    }

    /// <summary>[F3/G24] The reward offers of a finished step on the RUN's pack, with the pool's level-up settings (a pick only for the levels its "reward every" says), as the solo run's fight step has them.</summary>
    internal IReadOnlyList<RewardOffer> MultiOffers(MapNode node, StepResult step) =>
        RunRewards.For(node, step, MultiPack, RunPools.Of(MultiPack)?.LevelUps ?? LevelUps.BuiltIn);

    /// <summary>[task 7.9] The switch "Keep a copy of the run save at every reward pick" in a competitive run: as in a solo run (U40), in the folder of the runs with others.</summary>
    private void KeepMultiCopy()
    {
        if (settings.KeepRunSaveCopyAtEveryRewardPick && player is not null) OnlineRuns.SaveCopy(player.Name, mRun!);
    }

    private void MultiRewards(IReadOnlyList<RewardOffer> offers, int at, Action done)
    {
        if (at >= offers.Count) { done(); return; }
        mAgain = () => MultiRewards(offers, at, done);
        var pack = MultiPack;
        RewardPickPage? page = null;
        page = new RewardPickPage(offers[at], mRun!.Level, mRun, pack, settings.CardPlace, () => { mRun = RunPotion.Drink(mRun!, pack); page!.ShowRun(mRun); });
        page.PlaceChosen += KeepCardPlace;
        page.Taken += cards =>
        {
            mRun = Runs.GainCards(mRun!, cards, pack, page.Destination);
            KeepMultiCopy();
            MultiRewards(offers, at + 1, done);
        };
        page.Closed += LeaveMultiRun;
        Show(page);
    }

    /// <summary>A node is done and its rewards are taken: the report to the lobby and then the map, the wait at a PvP round's gate, or the end of this player's run.</summary>
    private void MultiFinishStep(MapNode node)
    {
        bool cleared = Runs.IsFloorCleared(mRun!);
        mAgain = cleared ? () => MultiFinishStep(node) : null;
        if (cleared && Runs.NextFloor(mRun!) is { } next)          // [task 7.2] the run goes on past the boss: the points of the floor are on the board at once, and this player goes on or stops
        {
            lobby!.ReportProgress(-1, mScore, mRun!);
            RecordRunBadges();
            player = RunBank.Record(players, player!, mRun!);
            ShowMulti(() =>
            {
                var page = new RunOverPage(mRun!, true, player!.RogueFloorsCleared, player, next, pack: MultiPack, others: RunBankText.Alone(mRun!, next));
                page.Continued += () =>
                {
                    mRun = next;
                    lobby!.ReportProgress(-1, mScore, next);
                    ShowMultiMap();
                };
                page.Closed += () => Sketch.Ask(root, "Stop here", RunBankText.StopAloneQuestion, "Stop", "Stay", answered: yes => { if (yes) MultiRunEnded(mRun!, fell: false); });
                return page;
            });
            return;
        }
        if (cleared) { MultiRunEnded(mRun!, fell: false); return; }
        int round = RunContest.RoundAfter(mRun!.Arc, node.Row) ?? -1;
        if (round <= mView!.Round) round = -1;          // [task 7.7] it was fought while this player was away: past it, nobody waits there
        lobby!.ReportProgress(round, mScore, mRun!);
        RecordRunBadges();                                                         // [F3/G21] the report has made this run the contest's: a set worn counts
        if (round >= 0)
        {
            mAtGate = true;
            mGateSeen = false;
            mRound = round;
            ShowMulti(() => RogueScreens.Wait(mView!, MyId, "Waiting at the PvP round", "The round starts when every wizard is here."));
        }
        else ShowMultiMap();
    }

    /// <summary>This player's own run has ended: a fallen wizard, the last floor's boss down, or stopped after a floor. The final report (their run is over), then they wait for the others; the standings come when all are done.</summary>
    private void MultiRunEnded(RogueRun ended, bool fell)
    {
        mOver = true;
        if (fell) ended = ended with { Health = 0 };         // the run is still that from before the lost fight: nobody may see a fallen wizard in full health
        mRun = ended;
        lobby!.ReportProgress(-1, mScore, ended, runOver: true);
        RecordRunBadges();                                                         // [F3/G21] the run is over: a floor cleared is credited
        player = RunBank.Record(players, player!, ended);
        bool stopped = !fell && Runs.NextFloor(ended) is not null;          // [task 7.2] a floor cleared and another to come: they pressed "Stop here"
        string lead = fell ? RunBankText.FellAlone : stopped ? RunBankText.StoppedAlone : $"{RunBankText.Cleared(ended, null)} The standings come when every wizard is done.";
        mEnd = (fell || stopped ? "Your run is over" : "Floor cleared", lead);
        ShowMultiSpectator();
    }

    // ---- co-op: one shared run, voted road, fights together ----

    /// <summary>The path vote of a co-op run: first the card picks the finished step left (they gate the vote, [F3/G1, G10-G15]), then the map.</summary>
    private void ShowCoopStep(IReadOnlyList<MapNode> options)
    {
        if (!mGearTaken && mView!.StartGear is { Count: > 0 } pieces)          // [task 7.8] the piece this player bought for the run, before the packs
        {
            var gear = new StartGearPage(mView!.Me, pieces, MultiPack);
            gear.Taken += id =>
            {
                mGearTaken = true;
                lobby!.TakeGear(id);
                ShowCoopStep(options);
            };
            gear.Closed += LeaveMultiRun;
            mMap = null;
            mBuild = null;
            Show(gear);
            return;
        }
        ShowCoopRewards(() => ShowCoopMap(options));
    }

    /// <summary>[F3/G14] The offers the local player still has to take: the view's list read from the front, but the count starts again at 0 whenever the list is a NEW one (Play builds a list for each node's
    /// offers, so a story's or a chest's picks are never skipped for the picks the fight before gave).</summary>
    private RewardOffer? PendingCoopReward(RogueView view)
    {
        if (!ReferenceEquals(view.Rewards, mRewardSet)) { mRewardSet = view.Rewards; mRewardIdx = view.RewardsTaken; }          // 0 for new offers; somebody who came back goes on after what they took
        return mRewardIdx < view.Rewards.Count ? view.Rewards[mRewardIdx] : null;
    }

    /// <summary>[F3/G1, G10-G15] Shows the co-op player's offers one after the other (a start pack, a fight's, chest's, dungeon's or story's card picks, a boss's victory pack), each on the solo reward page with the 3-way
    /// destination (starting as "Add won cards to my deck" says); a take is one call on the lobby (<see cref="Lobby.TakeReward"/> and its kin) and the next offer follows. Then <paramref name="next"/>.</summary>
    private void ShowCoopRewards(Action next)
    {
        var view = mView!;
        if (PendingCoopReward(view) is not { } offer) { mRewardPage = null; next(); return; }
        var page = new RewardPickPage(offer, view.Me.Level, view.Me, MultiPack, settings.CardPlace, () => lobby!.DrinkPotion());
        page.PlaceChosen += KeepCardPlace;
        page.Taken += cards =>
        {
            TakeCoopOffer(offer, page, cards);
            mRewardIdx++;
            ShowCoopRewards(next);
        };
        page.Closed += LeaveMultiRun;
        mRewardPage = page;
        mMap = null;
        mBuild = null;
        Show(page);
    }

    /// <summary>One take of a co-op offer: a pack to choose a kind of (a boss's, a story's) is taken by its kind, a flat pack (the start pack) whole, a single card by its id; each with the destination of the page.</summary>
    private void TakeCoopOffer(RewardOffer offer, RewardPickPage page, IReadOnlyList<Spell> cards)
    {
        var dest = page.Destination;
        if (offer.PackChoices is not null) { if (page.ChosenKind is { } kind) lobby!.TakePack(kind, dest); }
        else if (offer.IsPack) { if (cards.Count > 0) lobby!.TakeStartPack(dest); }
        else
            foreach (var card in cards)
                if (mView is { Phase: RoguePhase.AtNode, NodeKind: EventKind.Treasure }) lobby!.TakeChestCard(card.Id, dest);
                else lobby!.TakeReward(card.Id, dest);
    }

    /// <summary>[task 7.2] The boss of a floor is down and the party goes on: the boss's card picks first, then the page of the cleared floor, built again each time somebody goes on or leaves. The lobby tells the
    /// road of the next floor when everybody has pressed Continue.</summary>
    private void ShowCoopFloor()
    {
        if (PendingCoopReward(mView!) is not null)
        {
            if (mRewardPage is null || !ReferenceEquals(current, mRewardPage)) ShowCoopRewards(ShowCoopFloor); else mRewardPage.ShowRun(mView!.Me);
            return;
        }
        ShowMulti(CoopFloorPage);
    }

    private ScreenPage CoopFloorPage()
    {
        var view = mView!;
        var next = Runs.NextFloor(view.Me)!;
        var page = new RunOverPage(view.Me, true, player!.RogueFloorsCleared, player, next, pack: MultiPack, others: RunBankText.Together(view, MyId, next));
        page.Continued += () => lobby!.NextFloor();
        page.Closed += () => Sketch.Ask(root, "Stop here", RunBankText.StopTogether(lobby is HostLobby), "Stop", "Stay", answered: yes => { if (yes && lobby is not null) LeaveLobby(null); });
        return page;
    }

    /// <summary>[F3] A non-fight node of a co-op run: the card picks that came with it (a chest's or a dungeon's level-up picks, a story's card or pack, a campfire's Strengthen) first, then the node's own page. A view
    /// that comes while the player is choosing does not draw the reward page again.</summary>
    private void ShowCoopNode()
    {
        if (mView!.OpenChoice is null && PendingCoopReward(mView!) is not null)          // the room's own choice first, then the card picks of its levels, as in a solo run
        {
            if (mRewardPage is null || !ReferenceEquals(current, mRewardPage)) ShowCoopRewards(() => ShowMulti(CoopNodePage)); else mRewardPage.ShowRun(mView!.Me);
            return;
        }
        ShowMulti(CoopNodePage);
    }

    private ScreenPage CoopFightPage() => RogueScreens.CoopFight(mView!, MyId, lobby!, MultiPack);

    private void ShowCoopMap(IReadOnlyList<MapNode> options)
    {
        var view = mView!;
        // [F2/V9] The backpack opens on the wizard of the view (deck, gear, stats) as in a solo run; only the road is shared. A piece put on or taken off travels (Lobby.EquipGear / UnequipGear) and applies on every computer.
        var party = new BackpackPopup.Party(id => lobby!.EquipGear(id), id => lobby!.UnequipGear(id), id => lobby!.SellGear(id), (was, now) => lobby!.EditRun(was, now), () => lobby!.DrinkPotion());
        var map = new RunMapPage(view.Me, settings.Speed, MultiPack, settings.AddWonCardsToDeck, false, settings.EquipNewGear, () => RogueScreens.Party(mView!, MyId, 262), party) { Online = RunWords.OnlineSave(coop: true, lobby is HostLobby) };
        map.NodeChosen += node =>
        {
            if (Runs.WhyNoFight(mView!.Me, node, MultiPack) is {} why) { Sketch.Ask(root, "Empty deck", why); return; }
            lobby!.VotePath(node.Id);
            // [F2/V4] Back returns to the map so the vote can change: the new vote travels like the first (Play keeps only a player's newest vote until the road is taken).
            ShowMulti(() => RogueScreens.CoopWait(mView!, MyId, "Your vote is in", "Waiting for the rest of the party. The road with the most votes is taken. Press Back to pick another road.", back: () => ShowCoopStep(options), () => lobby!.DrinkPotion(), MultiPack));
        };
        map.ShowVotes(view, MyId);          // [P1] a vote already in (a friend was quicker) is on the map at once
        map.Closed += LeaveMultiRun;
        map.SaveQuitWanted += LeaveMultiRun;
        map.EndRunWanted += LeaveMultiRun;
        map.AddWonChosen += on => Remember(settings with { AddWonCardsToDeck = on, LastCardPlace = null });
        map.EquipGearChosen += on => Remember(settings with { EquipNewGear = on });
        map.SpeedChosen += speed => Remember(settings with { Speed = speed });
        map.DeckEditWanted += () => CoopEditDeck(() => { mReopenBackpack = BackpackPopup.Tab.Deck; ShowCoopStep(options); });      // [F3/G7] the party backpack's Deck tab edits too
        mMap = map;
        mBuild = null;
        Show(map);
    }
}
