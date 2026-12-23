using System.Windows;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>[task 7.7, user 2026-12-21: "a player should be able to reconnect if disconnected and maintain their spot"] A line lost in a run with others, and the way back into it. Whose place it is, what the run is and
/// what counts of what was done here is in Play (<see cref="KeptPlace"/>, <see cref="RunReturn"/>); this file only keeps the player's own pages and puts them on the screen again.</summary>
internal sealed partial class MainWindow
{
    private Run? _mBefore;          // competitive: the own run as the event on the screen began (null between two events): what a lost line leaves of it
    private Action? _mAgain;        // competitive: puts the page between two events on the screen again (card picks, a cleared floor, the pack of the start); null = the map
    private int _mRound = -1;       // competitive: the PvP round this player waits at

    /// <summary>What was on this screen when the line went. It is lost when the game closes; the place itself is in the player's folder.</summary>
    private sealed record Away(KeptPlace Place, bool Coop, OwnRun? Own, Action? Again, LostChoices? Lost = null, string NotSent = "");
    private Away? _away;

    private PlaceStore Places => new(_folder);

    /// <summary>The line to the host is gone in the middle of a run: whatever is on the screen goes, also a fight (in co-op the computer plays on for this wizard; an own fight is a new try after the return).</summary>
    private void LoseLine(KeptPlace place)
    {
        if (_mView is { } view)
            _away = view.Mode == RoguelikeMode.Coop || _mRun is null ? new Away(place, view.Mode == RoguelikeMode.Coop, null, null, (_lobby as GuestLobby)?.Lost, OpenChoice.List((_lobby as GuestLobby)?.Lost?.Open ?? Array.Empty<OpenChoice>(), MultiPack))
                : new Away(place, false, new OwnRun(_mBefore ?? _mRun, _mScore, _mAtGate, _mOver), _mAgain);
        else if (_away?.Place.Secret != place.Secret) _away = new Away(place, false, null, null);
        _run = null;            // the deck editor borrows it
        _mInDuel = false;
        DisposeSession();
        CloseLobby();
        ShowLineLost(_away!);
    }

    private void ShowLineLost(Away away)
    {
        var tries = new ReturnTries(away.Place, away.Coop, DateTime.UtcNow, away.NotSent);
        var page = new LineLostPage(tries);
        page.ComeBackWanted += async () =>
        {
            if (tries.IsTrying) return;
            tries.Begin(DateTime.UtcNow);
            page.Refresh();
            await JoinAt(away.Place.Address, away.Place, why =>
            {
                tries.Failed(why, isOver: Places.Find(away.Place.Player) is null, DateTime.UtcNow);
                page.Refresh();
            });
        };
        page.Closed += () =>
        {
            _joining?.Cancel();
            ShowTitle();
        };
        Content = page;
    }

    /// <summary>The place to ask for when this player joins at an address: the one that is kept, when it is there.</summary>
    private KeptPlace? PlaceAt(string address) => Places.Find(_player!.Name) is { } place && string.Equals(place.Address, address.Trim(), StringComparison.OrdinalIgnoreCase) ? place : null;

    /// <summary>The lobby gave the place back, and this is the run as it stands. In co-op the next step comes right after it.</summary>
    private void ComeBack(RogueView view)
    {
        var away = _away?.Place.Secret == (_lobby as GuestLobby)?.Kept?.Secret ? _away : null;
        _away = null;
        StopWatched();
        ResetMultiRun();
        TakeView(view);
        if (view.Mode == RoguelikeMode.Competitive) { ComeBackAlone(view, away); return; }
        if (away?.Lost is { } lost && _lobby is GuestLobby guest && OpenChoice.List(guest.TakeUp(lost), MultiPack) is { Length: > 0 } again)
            (_notice, _noticeUntil) = (ReturnTries.DoAgain(again), DateTime.UtcNow.AddSeconds(12));
        _mNodeUi.Remember(view);
        RecordRunBadges();
        ShowMulti(() => RogueScreens.CoopWait(_mView!, MyId, ReturnTries.BackTitle, _mView!.Phase == RoguePhase.Fighting ? ReturnTries.BackInFight : ReturnTries.BackLead));
    }

    private void ComeBackAlone(RogueView view, Away? away)
    {
        var into = RunReturn.Into(view, MyId, away?.Own, MultiPack);
        (_mRun, _mScore, _mAtGate, _mRound, _mOver) = (into.Mine, into.Score, into.AtGate, into.Round, into.Ended);
        if (into.IsOwn) _lobby!.ReportProgress(into.Round, into.Score, into.Mine, into.Ended);
        RecordRunBadges();
        if (into.Ended)
        {
            _player = RunBank.Record(_players, _player!, into.Mine);
            _mEnd = (ReturnTries.BackTitle, ReturnTries.Ended);
            ShowMultiSpectator();
        }
        else if (into.AtGate) ShowGate();
        else if (into.StartPack) ShowMultiStartPack();
        else if (into.IsOwn && away?.Again is { } again) again();
        else if (!into.IsOwn && view.PvPPay is { } pay) MultiAfterRound(pay);
        else if (Runs.IsFloorCleared(into.Mine)) MultiFinishStep(into.Mine.Map.Nodes.First(n => n.Id == into.Mine.At));
        else ShowMultiMap();
    }

    private void ShowGate() => ShowMulti(() => _mView!.Contest == ContestPhase.Dueling ? RogueScreens.Wait(_mView, MyId, "The PvP round", "The duels of the round are on.")
        : RogueScreens.Wait(_mView, MyId, "Waiting at the PvP round", "The round starts when every wizard is here."));

    /// <summary>This player is in the PvP round that is on. Somebody who came back during it is not: they go on with their own run.</summary>
    private bool InRound => _mView?.PvP is { } round && (round.OddOneOut == MyId || round.OpponentOf(MyId) is not null);
}
