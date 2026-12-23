using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>What the review before 0.8.4.4 found: a watched fight that stood still, and a run that could never start.</summary>
public sealed partial class RogueCoopFleeTests
{
    /// <summary>Who fled a fight of the party watches the rest of it, to its real end (the same duel they stood in: its moves went to their old part of it). 0 = the host fled, 1 = a guest.</summary>
    [Theory, InlineData(1), InlineData(0)]
    public async Task Who_fled_sees_the_rest_of_the_fight(int fleer)
    {
        var all = await InAFight(3, s => Strong(s, EventKind.Duel));
        var plays = all.Select((l, i) => Play(l, 1, i == fleer ? 1 : 0)).ToArray();
        all[fleer].RogueDone(await plays[fleer]);
        int rounds = 0;
        for (int i = 0; i < 3; i++) if (i != fleer) rounds = (await plays[i]).Rounds;
        Assert.Equal(rounds, await RoundsWatched(all[fleer]));
    }

    /// <summary>Who comes back during a fight that began without them is in it from then on: the computer played their wizard, and now they do.</summary>
    [Fact]
    public async Task Who_comes_back_joins_a_fight_that_began_without_them()
    {
        var all = await Start(3, s => Strong(s, EventKind.Duel));
        await Lost(all[2], all[0], all[1]);
        var two = new[] { all[0], all[1] };
        await Vote(two);
        await PastThePage.IfThere(two);
        await Until(() => two.All(l => Fights(l) == 1), "the two are in the fight");
        all[2] = await Back(all[0], all[2]);
        await Until(() => Fights(all[2]) == 1, "he is in it too");
        var ends = await Task.WhenAll(all.Select(l => Play(l, 1)));
        Assert.Single(ends.Select(e => (e.Rounds, e.Winner)).Distinct());
    }

    /// <summary>The host is out of the last fight and a guest is not yet: no new run starts, the host is told who it waits for, and once the guest is back it starts.</summary>
    [Fact]
    public async Task A_new_run_waits_for_who_still_reads_the_end_of_the_last_fight()
    {
        var all = await InAFight(2, s => Strong(s, EventKind.Duel));
        var host = (HostLobby)all[0];
        var lost = Won with { Winner = 1 };
        host.RogueDone(lost);
        await Until(() => host.RogueState!.Phase == RoguePhase.Over, "the run is over for the host");

        string who = host.State.People.Single(p => p.InDuel).Name;
        Assert.Equal($"{who} is still in the last duel.", host.State.WhyNotStartRun(RoguelikeMode.Coop));
        Assert.Equal($"{who} is still in the last duel.", host.StartRoguelike(null, seed: 1));

        int before = host.RogueState!.Run;
        all[1].RogueDone(lost);
        await Until(() => host.State.People.All(p => !p.InDuel), "everybody is back");
        Assert.Null(host.StartRoguelike(null, seed: 2));
        await Until(() => all.All(l => l.RogueState is { Phase: RoguePhase.Choosing } r && r.Run != before), "the new run has begun on both computers");
    }

    /// <summary>The round in which the watched fight ends on this computer.</summary>
    private async Task<int> RoundsWatched(Lobby who)
    {
        await Until(() => Events(who).OfType<LobbyEvent.Watching>().Any(), "they watch");
        var session = Events(who).OfType<LobbyEvent.Watching>().Last().Session;
        DuelStep.DuelOver? over = null;
        await Task.Run(() => new AutoPlayer(session, AutoPlayer.Policy.Sensible, 1).Run(TimeSpan.FromSeconds(20), s => over = s as DuelStep.DuelOver ?? over));
        Assert.True(over is not null, $"the watched fight stands still in round {session.View.Round}");
        return over!.Rounds;
    }
}
