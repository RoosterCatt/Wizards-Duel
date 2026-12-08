using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// Item 12a part (a) (Coordinator, 2026-12-07): in a MULTIPLAYER PvE duel the people on a side choose at the same time, and the person here is
/// planned before the people at other computers. So a teammate's pick can arrive (<see cref="DuelSession.Feed"/>) while the person here is still
/// in their ChoosePrompt. It is then shown on the teammate's plate through <see cref="DuelSession.LivePreviews"/>. The preview is VIEW ONLY: it
/// never adds a move, a step or a dice draw, so the duel is unchanged (asserted below via the replay record, and guarded by SharedDuelTests).
/// Each test names its control.
/// </summary>
[Collection(Alone.Name)]
public sealed class TeammatePreviewTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static readonly Seat Local = new(0, 0);
    private static readonly Seat Mate = new(0, 1);

    /// <summary>A 2-against-2 plan with the two named places played by people (the rest computers).</summary>
    private static DuelPlan Plan(DuelFormat format, int seed, int? startingTeam, params Seat[] people)
    {
        SeatPlan[] Side(int team) => Enumerable.Range(0, 2)
            .Select(i => people.Contains(new Seat(team, i)) ? new SeatPlan(null, $"Player{team}{i}") : new SeatPlan(null)).ToArray();
        return new DuelPlan(format, seed, Side(0), Side(1)) { StartingTeam = startingTeam };
    }

    [Fact]
    public void A_remote_teammate_pick_shows_on_their_plate_while_the_person_here_is_still_choosing()
    {
        const int seed = 23;
        var plan = Plan(DuelFormat.PvE, seed, startingTeam: null, Local, Mate);

        // The teammate's own session, only to learn the card id + spell it would play (its hand is the same here as in the person's engine,
        // because card ids are built deterministically from the seed and the place on every computer).
        using var mate = DuelSession.Start(Pack, plan, Mate, link: null);
        AdvanceToChoose(mate);
        var mateCard = mate.View.Hand.FirstOrDefault();
        Assert.NotNull(mateCard);

        using var me = DuelSession.Start(Pack, plan, Local, link: null);
        AdvanceToChoose(me);
        int movesBefore = me.Record("t", "0").Moves.Count;

        // Control part: the path has already run on the way in (RefreshLivePreviews), but with no teammate pick arrived nothing is shown.
        Assert.Empty(me.LivePreviews);

        // The teammate picks at their computer; it arrives here while the person here is still choosing.
        me.Feed(Mate, new SeatChoice(ChoiceKind.Cast, mateCard!.Id));
        var sw = Stopwatch.StartNew();
        while (me.LivePreviews.Count == 0 && sw.Elapsed < TimeSpan.FromSeconds(3)) me.WaitForWork(25);

        Assert.True(me.IsChoosing, "the person here should still be choosing when the teammate's pick arrives.");
        var preview = Assert.Single(me.LivePreviews);
        Assert.Equal(Mate, preview.Seat);
        Assert.Equal(mateCard.Spell.Id, preview.Spell.Id);

        // VIEW ONLY: the arrival is kept as a move to feed the engine later, but no extra engine move/step was invented by the preview itself —
        // the record grew by exactly the one choice that was fed, nothing more.
        Assert.Equal(movesBefore + 1, me.Record("t", "0").Moves.Count);

        me.Flee();
        mate.Flee();
    }

    [Fact]
    public void Outside_PvE_no_live_preview_is_built()
    {
        // CONTROL: the live-preview path is gated to PvE (DuelSession.PreviewsRemotes). In a PvP duel the same feed must leave LivePreviews empty
        // — the path is disabled. (Reverting the PvE gate would make this fail by showing a preview.) Team 0 starts so the person here is asked
        // first and the prompt is reached without waiting on a remote.
        var plan = Plan(DuelFormat.PvPAlternating, seed: 23, startingTeam: 0, Local, Mate, new Seat(1, 0), new Seat(1, 1));
        using var me = DuelSession.Start(Pack, plan, Local, link: null);
        AdvanceToChoose(me);

        me.Feed(Mate, new SeatChoice(ChoiceKind.Cast, me.View.Hand.FirstOrDefault()?.Id ?? 1));
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromMilliseconds(400)) me.WaitForWork(25);

        Assert.Empty(me.LivePreviews);

        me.Flee();
    }

    // ---- helpers ----

    private static void AdvanceToChoose(DuelSession s)
    {
        var sw = Stopwatch.StartNew();
        while (!s.IsChoosing)
        {
            var step = s.TryTake();
            if (step is not null) { s.Finished(step); continue; }
            if (s.Error is not null) throw new InvalidOperationException("engine error", s.Error);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), "never reached a player prompt.");
            s.WaitForWork(25);
        }
    }
}
