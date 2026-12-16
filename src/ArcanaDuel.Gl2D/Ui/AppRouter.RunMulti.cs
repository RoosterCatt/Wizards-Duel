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
/// </summary>
public sealed partial class AppRouter
{
    private RogueView? mView;               // the newest view the lobby told (null: no run with others is on)
    private RogueRun? mRun;                 // competitive: this player's own run as it stands between steps (co-op reads view.Me)
    private PlayerScore mScore = new();     // competitive: the fights, bosses and floors of this player (the PvP wins are the contest's, taken from the view)
    private bool mAtGate;                   // competitive: this player has reported arriving at a PvP round and waits for it (and its boons) to be over
    private bool mGateSeen;                 // competitive: the lobby has told the gate or a round since this player arrived (a later quiet update then means the round is over)
    private bool mOver;                     // competitive: this player's own run has ended (they wait for the others)
    private int mRewardIdx;                 // co-op: how many of view.Rewards this player has already picked
    private RunMapPage? mMap;               // the map on the screen, to redraw its side when the lobby tells news
    private Func<ScreenPage>? mBuild;       // the board on the screen (not the map), to build it again from a newer view
    private ScreenPage? mShown;
    private bool mInDuel;                   // the duel on the screen is a shared co-op fight or a PvP duel of a run with others
    private bool mBoonChanging;             // [F2/V4] competitive: the player pressed Back on the boon page to change a choice already made
    private CoopNodeState mNode = new();    // [F2] co-op: what the player did at the node they are at (a gear taken, the rerolls made), so a page drawn again keeps it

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
        (mBoonChanging, mNode) = (false, new CoopNodeState());
    }

    // ---- what the lobby tells ----

    private void OnRogueEvent(LobbyEvent e)
    {
        switch (e)
        {
            case LobbyEvent.RogueRunStarted s:
                ResetMultiRun();
                mView = s.View;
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
    }

    /// <summary>The page on the screen builds again from the newest view (the scoreboard moved), or the map redraws its side.</summary>
    private void RefreshMulti()
    {
        if (mMap is not null && ReferenceEquals(current, mMap))
        {
            if (mView is { Mode: RoguelikeMode.Coop } coop) mMap.SyncRun(coop.Me);          // [F2/V9] the party map's backpack opens on the wizard as Play has it now
            mMap.ReloadSide();
        }
        else if (mBuild is not null && ReferenceEquals(current, mShown)) ShowMulti(mBuild);
    }

    private void ShowMulti(Func<ScreenPage> build)
    {
        mMap = null;
        mBuild = build;
        mShown = build();
        Show(mShown);
    }

    private void OnMultiChanged()
    {
        var view = mView!;
        if (view.Mode == RoguelikeMode.Coop)
        {
            if (view.Phase == RoguePhase.AtNode) ShowMulti(() => RogueScreens.CoopNode(mView!, MyId, lobby!, MultiPack, mNode, RefreshMulti));
            else RefreshMulti();
            return;
        }
        if (view.Contest == ContestPhase.Dueling && !mInDuel) { mAtGate = mGateSeen = true; ShowMulti(() => RogueScreens.Wait(mView!, MyId, "The PvP round", "The duels of the round are on. Your own comes next.")); return; }
        if (mAtGate && mGateSeen && view.Contest == ContestPhase.Running && view.Waiting.Count == 0)      // the round is over, its boons are on: back to the run
        {
            mAtGate = mGateSeen = false;
            mRun = view.Me;
            if (mOver) ShowMulti(() => RogueScreens.Wait(mView!, MyId, "Your run is over", "Waiting for the others to finish. The standings come then."));
            else ShowMultiMap();
            return;
        }
        RefreshMulti();
    }

    private void OnMultiGate()
    {
        if (mAtGate) mGateSeen = true;
        if (mAtGate) ShowMulti(() => RogueScreens.Wait(mView!, MyId, "Waiting at the PvP round", "The round starts when every wizard is here."));
        else RefreshMulti();
    }

    private void OnMultiBoons()
    {
        mAtGate = mGateSeen = true;
        mInDuel = false;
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
        mInDuel = false;
        var view = mView!;
        if (view.Mode == RoguelikeMode.Competitive) ShowMulti(() => RogueScreens.Standings(mView!, MyId, BackToRogueLobby));
        else ShowMulti(() => RogueScreens.CoopOver(mView!, MyId, BackToRogueLobby));
    }

    /// <summary>The run's end screen is done: back to the roguelike page of the lobby (the host may start another run).</summary>
    private void BackToRogueLobby()
    {
        ResetMultiRun();
        mInDuel = false;
        if (lobby is null) { ShowModes(); return; }
        ShowLobby();
    }

    /// <summary>Leaving a run with others (a Back or the backpack's quit): the player leaves the lobby, after being asked. The computer plays their wizard on (Play's leaver rules). Their own
    /// solo save is never touched.</summary>
    private void LeaveMultiRun()
    {
        Sketch.Ask(root, "Leave the run", "Leave this run and the lobby? The others go on without you; the computer plays your wizard.", "Leave", "Stay", answered: yes => { if (yes && lobby is not null) LeaveLobby(null); });
    }

    // ---- a duel of a run with others (a shared co-op fight or a PvP duel): the ordinary duel screen, and the result goes to the lobby ----

    private void ShowRogueDuel(DuelSession started)
    {
        mInDuel = true;
        session = started;
        var screen = duel = new DuelScreen { FleeWords = "Leave this fight? It counts as lost for you." };
        if (DuelClock is { } clock) screen.Clock = clock;
        if (mView?.Me is { } me) screen.PlayerGear = RunGear.Worn(me, MultiPack).Select(g => g.Look).ToArray();
        bool ended = false;
        screen.Ended += over =>
        {
            if (ended) return;
            ended = true;
            mInDuel = false;
            DisposeSession();
            ShowMulti(() => RogueScreens.Wait(mView!, MyId, "The fight is over", "Waiting for the others and the result."));
            lobby?.RogueDone(over);
            if (lobbyClosed is { } why) LeaveLobby(why);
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
        if (RunRewards.StartPackOffer(mRun!, pack) is not { } offer) { ShowMultiMap(); return; }
        var page = new RewardPickPage(offer, mRun!.Level, mRun, pack, Runs.DefaultDestination(settings.AddWonCardsToDeck));
        page.Taken += cards =>
        {
            mRun = Runs.GainCards(mRun!, cards, pack, page.Destination);
            ShowMultiMap();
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
        var page = new RunMapPage(mRun!, settings.Speed, MultiPack, settings.AddWonCardsToDeck, false, settings.EquipNewGear, MultiSide) { Save = () => true };
        page.NodeChosen += MultiEnterNode;
        page.RunChanged += changed => mRun = changed;
        page.Closed += LeaveMultiRun;
        page.SaveQuitWanted += LeaveMultiRun;
        page.EndRunWanted += LeaveMultiRun;
        page.DeckEditWanted += () => MultiEditDeck();
        page.SpeedChosen += speed => Remember(settings with { Speed = speed });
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
        if (node.Kind is EventKind.Duel or EventKind.PvPDuel or EventKind.Boss)
        {
            PlayRunFight(RunDuels.Duel(mRun!, node, pack, boon), node, () => mRun!, step => MultiAfterStep(node, step), boon, pack);
            return;
        }
        var page = new RunEventPage(mRun!, node, pack, boon) { AddWonCardsToDeck = settings.AddWonCardsToDeck, EquipNewGear = settings.EquipNewGear };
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
        if (step.RunOver) { MultiRunEnded(step.Run, fell: true); return; }
        mRun = step.Run;
        MultiRewards(RunRewards.For(node, step, MultiPack), 0, node);
    }

    private void MultiRewards(IReadOnlyList<RewardOffer> offers, int at, MapNode node)
    {
        if (at >= offers.Count) { MultiFinishStep(node); return; }
        var pack = MultiPack;
        var page = new RewardPickPage(offers[at], mRun!.Level, mRun, pack, Runs.DefaultDestination(settings.AddWonCardsToDeck));
        page.Taken += cards =>
        {
            mRun = Runs.GainCards(mRun!, cards, pack, page.Destination);
            MultiRewards(offers, at + 1, node);
        };
        page.Closed += LeaveMultiRun;
        Show(page);
    }

    /// <summary>A node is done and its rewards are taken: the points (Play's rule), the report to the lobby and then the map, the wait at a PvP round's gate, or the end of this player's run.</summary>
    private void MultiFinishStep(MapNode node)
    {
        bool cleared = Runs.IsFloorCleared(mRun!);
        mScore = RunContest.ScoreStep(mScore, node.Kind, cleared);
        if (cleared) { MultiRunEnded(mRun!, fell: false); return; }
        int round = RunContest.RoundAfter(mRun!.Arc, node.Row) ?? -1;
        lobby!.ReportProgress(round, mScore, mRun!);
        if (round >= 0)
        {
            mAtGate = true;
            mGateSeen = false;
            ShowMulti(() => RogueScreens.Wait(mView!, MyId, "Waiting at the PvP round", "The round starts when every wizard is here."));
        }
        else ShowMultiMap();
    }

    /// <summary>This player's own run has ended: a fallen wizard, or the floor's boss down. The final report (their run is over), then they wait for the others; the standings come when all are done.</summary>
    private void MultiRunEnded(RogueRun ended, bool fell)
    {
        mOver = true;
        mRun = ended;
        lobby!.ReportProgress(-1, mScore, ended, runOver: true);
        string lead = fell ? "Your wizard fell. Your points stay on the board; the standings come when every wizard is done." : "The floor's boss is down. The standings come when every wizard is done.";
        ShowMulti(() => RogueScreens.Wait(mView!, MyId, fell ? "Your run is over" : "Floor cleared", lead));
    }

    // ---- co-op: one shared run, voted road, fights together ----

    private void ShowCoopStep(IReadOnlyList<MapNode> options)
    {
        var view = mView!;
        if (view.Rewards.Count > mRewardIdx)
        {
            var page = new RewardPickPage(view.Rewards[mRewardIdx], view.Me.Level, null, null);
            page.Taken += cards =>
            {
                foreach (var card in cards) lobby!.PickReward(RogueChoiceKind.Reward, card.Id);
                mRewardIdx++;
                ShowCoopStep(options);
            };
            page.Closed += LeaveMultiRun;
            mMap = null;
            mBuild = null;
            Show(page);
            return;
        }
        // [F2/V9] The backpack opens on the wizard of the view (deck, gear, stats) as in a solo run; only the road is shared. A piece put on or taken off travels (Lobby.EquipGear / UnequipGear) and applies on every computer.
        var party = new BackpackPopup.Party(id => lobby!.EquipGear(id), id => lobby!.UnequipGear(id));
        var map = new RunMapPage(view.Me, settings.Speed, MultiPack, false, false, false, () => RogueScreens.Party(mView!, MyId, 262), party) { Save = () => true };
        map.NodeChosen += node =>
        {
            lobby!.VotePath(node.Id);
            // [F2/V4] Back returns to the map so the vote can change: the new vote travels like the first (Play keeps only a player's newest vote until the road is taken).
            ShowMulti(() => RogueScreens.CoopWait(mView!, MyId, "Your vote is in", "Waiting for the rest of the party. The road with the most votes is taken. Press Back to pick another road.", back: () => ShowCoopStep(options)));
        };
        map.Closed += LeaveMultiRun;
        map.SaveQuitWanted += LeaveMultiRun;
        map.EndRunWanted += LeaveMultiRun;
        map.SpeedChosen += speed => Remember(settings with { Speed = speed });
        mMap = map;
        mBuild = null;
        Show(map);
    }
}
