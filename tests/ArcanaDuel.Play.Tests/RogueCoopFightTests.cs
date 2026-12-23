using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [E9 P5a, W7] The CO-OP run SPINE over REAL loopback sockets: the party reaches a fight node, the host seats it as a networked PvE duel, both computers FIGHT the same
/// deterministic duel to the end, and each applies the SAME post-fight run step from its own finished duel (no new wire message) — so the host and the guest agree on every
/// player's run state afterwards. Plus the per-player reward relay (ruling E9-q18): a pick is attributed to the right player and applied on every computer. Each test names its control.
/// </summary>
[Collection(Alone.Name)]
public sealed class RogueCoopFightTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(60);
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private HostLobby Host()
    {
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby!;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name, string school)
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 20)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}");
            await Task.Delay(5);
        }
    }

    private static List<LobbyEvent> Drain(Lobby lobby)
    {
        var list = new List<LobbyEvent>();
        while (lobby.TryTake() is { } e) list.Add(e);
        return list;
    }

    /// <summary>Awaits this computer's "the shared co-op fight begins" event and its live duel session.</summary>
    private static async Task<LobbyEvent.RogueFightStarting> FightStart(Lobby lobby)
    {
        LobbyEvent.RogueFightStarting? found = null;
        await Until(() => (found = Drain(lobby).OfType<LobbyEvent.RogueFightStarting>().FirstOrDefault() ?? found) is not null, "the co-op fight starts");
        return found!;
    }

    private static Task<DuelStep.DuelOver> Play(LobbyEvent.RogueFightStarting fight, int seed) =>
        Task.Factory.StartNew(() => new AutoPlayer(fight.Session, AutoPlayer.Policy.Random, seed).Run(Long), TaskCreationOptions.LongRunning);

    /// <summary>The end state both computers see (per-seat health on both teams); the same string means the very same duel ended.</summary>
    private static string EndSig(DuelStep.DuelOver over) =>
        $"winner={over.Winner};" + string.Join(",", over.After.Wizards
            .OrderBy(w => w.Seat.Team).ThenBy(w => w.Seat.Position).Select(w => $"{w.Seat.Team}.{w.Seat.Position}:{w.Health}/{w.Mana}"));

    /// <summary>The run state of a party, as one string, so two computers compare directly: each player's node/level/xp/gold/health, the phase and whether the run cleared.</summary>
    private static string RunSig(RogueSession s) =>
        $"phase={s.Phase};cleared={s.Cleared};fighting={s.FightingAt?.Id};" + string.Join("|", s.PartyIds.Select(id =>
        {
            var r = s.RunOf(id);
            return $"{id}:at={r.At},lvl={r.Level},xp={r.Xp},gold={r.Gold},hp={r.Health},mana={r.Mana}";
        }));

    /// <summary>Takes the host and a guest to a started co-op run, votes the first-row node (always a Duel fight) unanimously, and returns both parties at Phase Fighting.</summary>
    private async Task<(HostLobby Host, GuestLobby Ben, int FightNode)> ToFight(int seed)
    {
        var host = Host();
        var ben = await Guest(host, "Ben", "ice");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Coop, "Ben sees co-op");
        Assert.Null(host.StartRoguelike(null, seed: seed));
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "both build a run session");

        int node = host.RogueState!.LegalNodes()[0].Id;
        Assert.Equal(EventKind.Duel, host.RogueState!.LegalNodes()[0].Kind);   // row 1 is always a fight (MapMaker)
        host.VotePath(node);
        ben.VotePath(node);
        await Until(() => host.RogueState!.FightingAt?.Id == node && ben.RogueState!.FightingAt?.Id == node, "both parties are fighting the node");
        Assert.Equal(RoguePhase.Fighting, host.RogueState!.Phase);
        Assert.Equal(RoguePhase.Fighting, ben.RogueState!.Phase);
        return (host, ben, node);
    }

    // ---- A: the shared fight, driven to the end over sockets, with both computers agreeing on the post-fight run ----

    /// <summary>The party reaches a fight node; the host seats a networked PvE duel (the party on team 0 against the scaled enemies); both computers FIGHT the same duel to the
    /// end and reach the SAME end state; each applies its own finished duel's result to the run; and the host and the guest end with an IDENTICAL run (every player's node, level,
    /// xp, gold, health, and the phase). CONTROL: the two run states, compared as one string, are equal — a divergence (a different outcome fed on one side) would differ.</summary>
    [Fact]
    public async Task Coop_Fight_DrivenOverSockets_BothComputersAgreeOnThePostFightRun()
    {
        var (host, ben, node) = await ToFight(5150);

        var (fa, fb) = (await FightStart(host), await FightStart(ben));
        // The plan both computers received is the party on team 0 (two named wizards) against computer enemies on team 1.
        Assert.Equal(new[] { "Hosty", "Ben" }, fa.Plan.SideA.Select(s => s.Person).ToArray());
        Assert.Equal(fa.Plan.SideB.Count, fb.Plan.SideB.Count);
        Assert.All(fa.Plan.SideB, s => Assert.Null(s.Person));             // the enemies are computers
        Assert.Equal(new Seat(0, 0), fa.Own);                              // the host is party seat 0
        Assert.Equal(new Seat(0, 1), fb.Own);                              // Ben is party seat 1

        var (seenA, seenB) = (Play(fa, 1), Play(fb, 2));
        await Task.WhenAll(seenA, seenB);
        var (overA, overB) = (await seenA, await seenB);
        Assert.Equal(DuelEnding.Fought, overA.Ending);                     // fought to the end, not broken off
        Assert.True(overA.Counts);                                         // a real result (the two did NOT diverge)
        Assert.Equal(EndSig(overA), EndSig(overB));                        // both computers fought the very same duel

        host.RogueDone(overA);
        ben.RogueDone(overB);

        // The shared fight is torn down exactly like any duel: nobody is left flagged in a duel (the standard Done/SetBack path ran on both computers).
        await Until(() => host.State.People.All(p => !p.InDuel), "everybody is back from the shared fight");

        // Both computers applied the SAME post-fight run step from their own finished duel: identical run state for every player.
        Assert.Equal(RunSig(host.RogueState!), RunSig(ben.RogueState!));

        bool won = overA.Winner == 0;
        Assert.True(won, "the fight is lost: another seed is needed, or the mana is not looked at");
        if (won)
        {
            Assert.Equal(RoguePhase.Choosing, host.RogueState!.Phase);     // a win returns the party to choosing the next node
            Assert.Null(host.RogueState!.FightingAt);
            Assert.Equal(node, host.RogueState!.RunOf(0).At);              // the fight node is finished (the party advanced onto it)
            Assert.True(host.RogueState!.RunOf(0).Xp > 0, "the party gained XP for the won fight");
            // 0.8.4.4: each wizard's mana is what this duel left it, and what a level added; both computers were compared above.
            for (int i = 0; i < 2; i++)
            {
                var run = host.RogueState!.RunOf(i);
                int left = overB.After.Wizards.First(w => w.Seat == new Seat(0, i)).Mana!.Value;
                Assert.True(left < 15, "a fight without a spell proves nothing");
                Assert.Equal(left + 1 >= 15 ? null : left + 1 + WizardLevels.Mana(run.Level) - 15, run.Mana);        // 1 of 15 comes back (user 2026-12-22); back to the most is full
            }
        }
        else
        {
            Assert.Equal(RoguePhase.Over, host.RogueState!.Phase);         // a wipe ends the run
            Assert.False(host.RogueState!.Cleared);
        }
    }

    // ---- B: the per-player reward relay (ruling E9-q18) ----

    /// <summary>After a won fight each surviving player has its own reward offers; the host picks a card for itself and the guest picks a card for itself; each pick is attributed to
    /// the RIGHT player and applied on BOTH computers. CONTROL: the host's card lands only on player 0 and the guest's only on the guest — neither pick bleeds onto the other player.</summary>
    [Fact]
    public async Task Coop_RewardPick_IsAttributedToTheRightPlayer_OnEveryComputer()
    {
        var (host, ben, _) = await ToFight(5150);
        var (fa, fb) = (await FightStart(host), await FightStart(ben));
        var (seenA, seenB) = (Play(fa, 1), Play(fb, 2));
        await Task.WhenAll(seenA, seenB);
        var (overA, overB) = (await seenA, await seenB);
        host.RogueDone(overA);
        ben.RogueDone(overB);
        Assert.Equal(0, overA.Winner);                                     // this seed's fight is a party win, so there are rewards to pick (pinned)

        int benId = ben.MyId;
        string hostCard = FirstOfferedCard(host.RogueState!, 0);
        string benCard = FirstOfferedCard(ben.RogueState!, benId);
        Assert.NotEqual(hostCard, benCard);                                // two distinct cards so attribution is observable

        host.PickReward(RogueChoiceKind.Reward, hostCard);                 // the host's own pick (player 0)
        ben.PickReward(RogueChoiceKind.Reward, benCard);                   // the guest's own pick (player benId)

        // Each pick reaches every computer and lands on the picker's own run.
        await Until(() => Got(host, 0, hostCard) && Got(ben, 0, hostCard), "the host's card is on player 0 everywhere");
        await Until(() => Got(host, benId, benCard) && Got(ben, benId, benCard), "the guest's card is on the guest everywhere");

        // CONTROL: no cross-contamination — the host's card never lands on the guest, nor the guest's on the host, on either computer.
        Assert.False(Got(host, benId, hostCard));
        Assert.False(Got(ben, benId, hostCard));
        Assert.False(Got(host, 0, benCard));
        Assert.False(Got(ben, 0, benCard));
    }

    private static string FirstOfferedCard(RogueSession s, int playerId)
    {
        var offer = s.ViewFor(playerId).Rewards.FirstOrDefault(o => !o.IsPack && o.Cards.Count > 0);
        Assert.True(offer is not null, $"player {playerId} has a card reward offer after the won fight");
        return offer!.Cards[0].Id;
    }

    private static bool Got(Lobby lobby, int playerId, string cardId) =>
        lobby.RogueState is { } s && s.PartyIds.Contains(playerId) && s.RunOf(playerId).NewCardIds.Contains(cardId);

    // ---- the loss/win mapping on every computer (isolated: the AI cannot be made to lose on demand) ----

    /// <summary>A fight whose result is a party LOSS ends the run on BOTH computers; the SAME setup with a WIN does NOT end it (it advances). This isolates the duel-result→run-step
    /// mapping of the live layer over the real sockets (a real end-to-end fight is the test above). CONTROL: the loss ends the run (Over, not Cleared) while the win keeps it going.</summary>
    [Fact]
    public async Task Coop_FightResult_LossEndsTheRun_WinAdvances_OnBothComputers()
    {
        var empty = new DuelView(0, 0, DuelFormat.PvE, Array.Empty<Seat>(), null, Array.Empty<WizardView>(), Array.Empty<CardView>(), 0, 0);
        DuelStep.DuelOver Result(int winner) => new(winner, Rounds: 1, Fled: false) { Before = empty, After = empty };

        // A loss (the enemies, team 1, won): the run ends on both computers.
        var (lostHost, lostBen, _) = await ToFight(5150);
        lostHost.RogueDone(Result(1));
        lostBen.RogueDone(Result(1));
        await Until(() => lostHost.RogueState!.Phase == RoguePhase.Over && lostBen.RogueState!.Phase == RoguePhase.Over, "a lost fight ends the run on both");
        Assert.False(lostHost.RogueState!.Cleared);
        Assert.False(lostBen.RogueState!.Cleared);

        // CONTROL: a win (the party, team 0, won) with the SAME path does NOT end the run — it returns to choosing, with the fight node finished.
        var (wonHost, wonBen, node) = await ToFight(5150);
        wonHost.RogueDone(Result(0));
        wonBen.RogueDone(Result(0));
        await Until(() => wonHost.RogueState!.RunOf(0).At == node && wonBen.RogueState!.RunOf(0).At == node, "a won fight finishes the node on both");
        Assert.Equal(RoguePhase.Choosing, wonHost.RogueState!.Phase);
        Assert.Equal(RoguePhase.Choosing, wonBen.RogueState!.Phase);
        Assert.Equal(RunSig(wonHost.RogueState!), RunSig(wonBen.RogueState!));
    }
}
