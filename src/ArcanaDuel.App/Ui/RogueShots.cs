using System.Windows;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>The pages of a roguelike run with others (0.8.4.3, E9, P5b) for <c>--shot</c> and the render tests: the lobby page, the competitive waits, boons, votes and standings, the co-op party map and
/// node pages. Every view is made by Play (a <see cref="ContestSession"/>, a <see cref="RogueSession"/>), never drawn by hand; only a knocked-out wizard is set on a co-op view with <c>with</c>.</summary>
internal static class RogueShots
{
    private static readonly (int Id, string Person, string? School)[] Field =
    {
        (0, "RoosterCat", "fire"), (1, "Ben", "storm"), (2, "Cleo", "ice"), (3, "Odo", "myth"), (4, "Wren", "life"),
    };

    /// <summary>The competitive contest at a stage: 0 = running (scores on the board), 1 = at the gate (two have arrived), 2 = boons being awarded, 3 = over.</summary>
    internal static (ContestSession Contest, int Me) Contest(int stage, int me = 0)
    {
        var pack = SampleContent.StarterPack;
        var c = ContestSession.StartContest(1, 4242, pack, Field, 0);
        var scores = new[] { new PlayerScore(5, 3, 0, 0), new PlayerScore(7, 0, 0, 0), new PlayerScore(4, 3, 0, 0), new PlayerScore(6, 0, 0, 0), new PlayerScore(3, 0, 0, 0) };
        for (int i = 0; i < Field.Length; i++)
        {
            var run = c.RunOf(Field[i].Id);
            run = RunEvents.Finished(run, Runs.NextNodes(run)[0]);
            if (stage == 1) { if (i < 2) c.ReportProgress(Field[i].Id, 0, scores[i], run); else c.ReportProgress(Field[i].Id, -1, scores[i], run); }
            else c.ReportProgress(Field[i].Id, stage == 0 ? -1 : 0, scores[i], run, runOver: stage == 3);
        }
        if (stage == 2)
        {
            var pairing = c.OpenRound()!;
            foreach (var d in pairing.Duels) c.RecordDuel(d.A, d.B);
            if (pairing.OddOneOut is { } odd) c.RecordOdd(true);
        }
        return (c, me);
    }

    /// <summary>The player of the stage-2 contest who owes the most decisions (a pick and a vote), so the picture shows both.</summary>
    internal static int Chooser(ContestSession c) => Field.Select(f => f.Id).OrderByDescending(id => c.ViewFor(id).Decisions.Count).First();

    internal static RogueView CoopView()
    {
        var pack = SampleContent.StarterPack;
        var s = RogueSession.StartCoop(1, 4242, pack, new[] { (0, "RoosterCat", (string?)"fire"), (1, "Ben", "storm"), (2, "Cleo", "ice") }, 0);
        var view = s.ViewFor(0);
        return view with { Party = view.Party.Select(m => m.Id == 2 ? m with { Down = true, Health = 0 } : m.Id == 1 ? m with { Health = m.MaxHealth / 2 } : m).ToArray() };
    }

    /// <summary>[P1] The co-op view while the party votes: each (player, row-1 room index) vote is cast on the Play session, so the markers come from the real vote table (a room the first row lacks is clamped to its last).</summary>
    internal static RogueView CoopVoteView(params (int Player, int Room)[] votes)
    {
        var s = RogueSession.StartCoop(1, 4242, SampleContent.StarterPack, new[] { (0, "RoosterCat", (string?)"fire"), (1, "Ben", "storm"), (2, "Cleo", "ice") }, 0);
        var legal = s.LegalNodes();
        foreach (var (player, room) in votes) s.VotePath(player, legal[Math.Min(room, legal.Count - 1)].Id);
        return s.ViewFor(0);
    }

    public static void Pages(Action<string, FrameworkElement> page)
    {
        var pack = SampleContent.StarterPack;
        var choices = new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating, Level = 60 };
        var addresses = Array.Empty<LocalAddress>();

        // the lobby page: alone (one wizard: a competitive run cannot start), then with two guests for each mode
        using (var alone = HostLobby.Alone(pack, "RoosterCat", choices, out _)!)
        {
            alone.GoTo(LobbyStep.Roguelike);
            page("rogue-lobby-alone-competitive", new RogueLobbyScreen(alone));
            alone.SetRoguelike(RoguelikeMode.Coop);
            page("rogue-lobby-alone-coop", new RogueLobbyScreen(alone));
        }
        using (var host = HostLobby.Open(pack, "RoosterCat", choices, out string? why, port: 0) ?? throw new InvalidOperationException(why))
        {
            host.GoTo(LobbyStep.Roguelike);
            using var ben = Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", "Ben", "storm")).Result.Lobby!;
            using var cleo = Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", "Cleo", "ice")).Result.Lobby!;
            Thread.Sleep(400);
            page("rogue-lobby-host-competitive", new RogueLobbyScreen(host));
            page("rogue-lobby-guest-competitive", new RogueLobbyScreen(ben));
            host.SetRoguelike(RoguelikeMode.Coop);
            Thread.Sleep(400);
            page("rogue-lobby-host-coop", new RogueLobbyScreen(host));
        }

        // competitive
        var (running, _) = Contest(0);
        var (gate, _) = Contest(1);
        var (award, _) = Contest(2);
        var (over, _) = Contest(3);
        var boonRun = running.ViewFor(0) with { MyBoon = Boons.All.First(b => b.Kind == BoonKind.Good) };
        var pvpWait = gate.ViewFor(0);
        page("rogue-comp-map", MapWith(running.ViewFor(0).Me, boonRun, 0, competitive: true));
        page("rogue-comp-wait-gate", RogueScreens.Wait(pvpWait, 0, "Waiting at the PvP round", "The round starts when every wizard is here."));
        page("rogue-comp-wait-gate-late", RogueScreens.Wait(gate.ViewFor(3), 3, "Waiting at the PvP round", "The round starts when every wizard is here."));
        int chooser = Chooser(award);
        page("rogue-comp-boons", RogueScreens.BoonAward(award.ViewFor(chooser), chooser, (_, _, _) => { }));
        if (Field.Select(f => f.Id).FirstOrDefault(id => award.ViewFor(id).Decisions.Count == 0, -1) is var idle and >= 0)
            page("rogue-comp-boons-nothing", RogueScreens.BoonAward(award.ViewFor(idle), idle, (_, _, _) => { }));
        page("rogue-comp-standings", RogueScreens.Standings(over.ViewFor(0), 0, () => { }));
        page("rogue-comp-wait-done", RogueScreens.Wait(over.ViewFor(0) with { Contest = ContestPhase.Running }, 0, "Your run is over", "Waiting for the others to finish. The standings come then."));

        // co-op
        var coop = CoopView();
        page("rogue-coop-map", MapWith(coop.Me, coop, 0, competitive: false));
        page("rogue-coop-wait-vote", RogueScreens.CoopWait(coop, 0, "Your vote is in", "Waiting for the rest of the party. The road with the most votes is taken."));
        var voted = CoopVoteView((0, 0), (1, 1));            // [P1] two votes, two different rooms: a head and a name under each room
        page("rogue-coop-map-votes", MapWith(voted.Me, voted, 0, competitive: false).With(m => m.ShowVotes(voted, 0)));
        var stacked = CoopVoteView((0, 0), (1, 0), (2, 1));  // [P1] two voters on one room stack
        page("rogue-coop-map-votes-stacked", MapWith(stacked.Me, stacked, 1, competitive: false).With(m => m.ShowVotes(stacked, 1)));
        page("rogue-coop-wait-vote-votes", RogueScreens.CoopWait(voted, 0, "Your vote is in", "Waiting for the rest of the party. The road with the most votes is taken."));
        page("rogue-coop-reward", new RewardPickPage(RunRewards.StartPackOffer(coop.Me, pack)!, coop.Me.Level, null, null));
        var node = Runs.NextNodes(coop.Me)[0];
        using var lobby = HostLobby.Alone(pack, "RoosterCat", choices, out _)!;
        var richer = coop.Me with { Gold = 400 };
        page("rogue-coop-node-bazaar", RogueScreens.CoopNode(coop with { Me = richer, Phase = RoguePhase.AtNode, NodeKind = EventKind.Bazaar, Shop = Bazaar.Stock(richer, node, pack) }, 0, lobby, pack));
        var chest = RunEvents.Chest(coop.Me, node, pack);
        page("rogue-coop-node-chest", RogueScreens.CoopNode(coop with { Phase = RoguePhase.AtNode, NodeKind = EventKind.Treasure, Chest = chest }, 0, lobby, pack));
        var story = Stories.All[0];
        page("rogue-coop-node-story", RogueScreens.CoopNode(coop with { Phase = RoguePhase.AtNode, NodeKind = EventKind.Mystery, Story = story }, 0, lobby, pack));
        page("rogue-coop-node-campfire", RogueScreens.CoopNode(coop with { Phase = RoguePhase.AtNode, NodeKind = EventKind.Campfire, Done = new[] { 1 } }, 0, lobby, pack));
        page("rogue-coop-over-fell", RogueScreens.CoopOver(coop with { Phase = RoguePhase.Over, Cleared = false }, 0, () => { }));
        page("rogue-coop-over-cleared", RogueScreens.CoopOver(coop with { Phase = RoguePhase.Over, Cleared = true }, 0, () => { }));
    }

    /// <summary>The map as the window shows it in a run with others: the wizard's numbers, the scoreboard and boon (competitive) or the party (co-op) under them.</summary>
    internal static RunMapPage MapWith(Run run, RogueView view, int myId, bool competitive) =>
        new(run, PlaySpeed.Normal, SampleContent.StarterPack, false, false, false,
            competitive ? () => RogueScreens.CompetitiveSide(view, myId) : () => RogueScreens.Party(view, myId, 262),
            competitive ? null : new PartyBackpack(_ => { }, _ => { }));
}
