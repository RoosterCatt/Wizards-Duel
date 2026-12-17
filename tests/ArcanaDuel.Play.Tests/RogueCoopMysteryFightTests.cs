using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [bugfix] A co-op "?" (Mystery) node whose outcome rolls an Event-kind FIGHT (Event → Duel or PvPDuel) used to crash: <see cref="Runs.LeadsToFight"/> sent the node into
/// <see cref="RoguePhase.Fighting"/>, then <see cref="RogueSession.FightPlan"/> routed the still-Mystery node to <see cref="RunCoop.CoopForMystery"/>, whose Event arm throws.
/// Solo never hit it because <c>RunEventPage</c> rewrites the node to the event kind and calls <see cref="RunDuels.Duel"/>. These tests drive a real <see cref="RogueSession"/>
/// to such a node and seat the fight; each names its control.
/// </summary>
public sealed class RogueCoopMysteryFightTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static (int, string, string?)[] Party(int n) =>
        n == 1 ? new[] { (0, "Hosty", (string?)"fire") }
               : new[] { (0, "Hosty", (string?)"fire"), (1, "Ben", (string?)"ice") };

    /// <summary>A seed whose row-1 Duel leads to a row-2 "?" node that <see cref="Mystery.Roll"/> resolves to <c>Event:eventKind</c> (a fight), with the row-1 and row-2 node ids.
    /// Mystery.Roll's Kind/Event depend only on (seed, arc, node id), not the party or level, so the fresh run's roll equals the roll after the row-1 win.</summary>
    private static (int Seed, int Row1, int Myst) FindMysteryEventFight(EventKind eventKind, int party)
    {
        for (int seed = 1; seed < 60000; seed++)
        {
            var s = RogueSession.StartCoop(1, seed, Pack, Party(party));
            var run = s.RunOf(0);
            var map = run.Map.Nodes.ToDictionary(n => n.Id);
            foreach (var n1 in s.LegalNodes().Where(n => n.Kind == EventKind.Duel))
                foreach (int n2 in n1.Next)
                {
                    if (!map.TryGetValue(n2, out var node2) || node2.Kind != EventKind.Mystery) continue;
                    var o = Mystery.Roll(run, node2);
                    if (o.Kind == MysteryKind.Event && o.Event == eventKind) return (seed, n1.Id, n2);
                }
        }
        throw new InvalidOperationException($"No seed < 60000 reaches a row-2 Mystery rolling Event:{eventKind} for a party of {party}.");
    }

    /// <summary>Starts the run, wins the row-1 fight (applied directly, no sockets), votes/moves onto the row-2 "?" node, and returns the session at <see cref="RoguePhase.Fighting"/>
    /// plus the Mystery node it is fighting.</summary>
    private static RogueSession ToMysteryFight(int seed, int row1, int myst, int party, out MapNode mysteryNode)
    {
        var s = RogueSession.StartCoop(1, seed, Pack, Party(party));
        s.MoveTo(row1);
        Assert.Equal(RoguePhase.Fighting, s.Phase);
        var hp = s.PartyIds.ToDictionary(id => id, id => s.RunOf(id).Health);
        s.ApplyFightResult(partyWon: true, hp);
        Assert.Equal(RoguePhase.Choosing, s.Phase);

        mysteryNode = s.LegalNodes().First(n => n.Id == myst);
        Assert.Equal(EventKind.Mystery, mysteryNode.Kind);
        s.MoveTo(myst);
        Assert.Equal(RoguePhase.Fighting, s.Phase);
        Assert.Equal(myst, s.FightingAt!.Id);
        return s;
    }

    /// <summary>A "?" that rolls Event → Duel seats a co-op PvE fight (the whole party on side A), exactly as a plain Duel node does. Before the fix <see cref="RogueSession.FightPlan"/>
    /// threw (the Mystery node was routed to CoopForMystery's Event arm). CONTROL: the plan is PvE with every party member on side A — a still-routed-as-Mystery node would throw instead.</summary>
    [Fact]
    public void Coop_MysteryRollsEventDuel_SeatsAPvEFight()
    {
        var (seed, row1, myst) = FindMysteryEventFight(EventKind.Duel, party: 2);
        var s = ToMysteryFight(seed, row1, myst, party: 2, out _);

        var plan = s.FightPlan();
        Assert.Equal(DuelFormat.PvE, plan.Plan.Format);
        Assert.Equal(new[] { "Hosty", "Ben" }, plan.Plan.SideA.Select(seat => seat.Person).ToArray());
        Assert.All(plan.Plan.SideB, seat => Assert.Null(seat.Person));

        // The after-fight path reads the REWRITTEN (event-kind) node, exactly as solo: a won fight pays XP and finishes the node, returning the party to Choosing.
        var hp = s.PartyIds.ToDictionary(id => id, id => s.RunOf(id).Health);
        s.ApplyFightResult(partyWon: true, hp);
        Assert.Equal(RoguePhase.Choosing, s.Phase);
        Assert.Equal(myst, s.RunOf(0).At);
        Assert.True(s.RunOf(0).Xp > 0, "the party gained XP for the won mystery fight");
    }

    /// <summary>A "?" that rolls Event → PvPDuel seats a PvPAlternating fight (an equal match). Before the fix FightPlan threw. CONTROL: the format is PvPAlternating (not PvE) —
    /// the Mystery routing would have thrown.</summary>
    [Fact]
    public void Coop_MysteryRollsEventPvPDuel_SeatsAPvPAlternatingFight()
    {
        var (seed, row1, myst) = FindMysteryEventFight(EventKind.PvPDuel, party: 2);
        var s = ToMysteryFight(seed, row1, myst, party: 2, out _);

        var plan = s.FightPlan();
        Assert.Equal(DuelFormat.PvPAlternating, plan.Plan.Format);
    }

    /// <summary>A party of ONE at a "?" that rolls Event → Duel seats a fight byte-identical to the SOLO <see cref="RunDuels.Duel"/> on the SAME run and the node rewritten to the event
    /// kind (the exact solo path): same format, same duel seed, same side sizes, one wizard on side A. CONTROL: the solo plan is derived independently from RunDuels.Duel, so a divergent
    /// co-op seating would mismatch.</summary>
    [Fact]
    public void Coop_PartyOfOne_MysteryEventDuel_IsByteParityWithSolo()
    {
        var (seed, row1, myst) = FindMysteryEventFight(EventKind.Duel, party: 1);
        var s = ToMysteryFight(seed, row1, myst, party: 1, out var mysteryNode);

        var run = s.RunOf(0);                                   // the exact run CoopDuel seats from (party[0].Run)
        var plan = s.FightPlan();
        var solo = RunDuels.Duel(run, mysteryNode with { Kind = EventKind.Duel }, Pack);

        Assert.Single(plan.Plan.SideA);
        Assert.Equal(solo.Plan.Format, plan.Plan.Format);
        Assert.Equal(solo.Plan.Seed, plan.Plan.Seed);
        Assert.Equal(solo.Plan.SideA.Count, plan.Plan.SideA.Count);
        Assert.Equal(solo.Plan.SideB.Count, plan.Plan.SideB.Count);
        Assert.Equal(solo.Plan.SideB.Select(seat => seat.School).ToArray(), plan.Plan.SideB.Select(seat => seat.School).ToArray());
    }

    /// <summary>A party of ONE at a "?" that rolls Event → PvPDuel seats a single opponent in PvPAlternating, exactly like solo (one opponent). CONTROL: side B has exactly one seat —
    /// solo's PvPDuel is 1-v-1.</summary>
    [Fact]
    public void Coop_PartyOfOne_MysteryEventPvPDuel_IsOneOpponentLikeSolo()
    {
        var (seed, row1, myst) = FindMysteryEventFight(EventKind.PvPDuel, party: 1);
        var s = ToMysteryFight(seed, row1, myst, party: 1, out var mysteryNode);

        var run = s.RunOf(0);
        var plan = s.FightPlan();
        var solo = RunDuels.Duel(run, mysteryNode with { Kind = EventKind.PvPDuel }, Pack);

        Assert.Equal(DuelFormat.PvPAlternating, plan.Plan.Format);
        Assert.Single(plan.Plan.SideB);
        Assert.Equal(solo.Plan.SideB.Count, plan.Plan.SideB.Count);
    }
}
