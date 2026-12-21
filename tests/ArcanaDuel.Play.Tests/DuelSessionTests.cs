using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Play.Tests;

/// <summary>Tests with a time budget: they run while nothing else does, so that they measure the game and not the other tests.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class Alone
{
    public const string Name = "alone";
}

/// <summary>
/// Threading, correctness and the 200-duel stress test for <see cref="DuelSession"/>. Every hand-worked
/// test carries a control assertion that fails if the rule it guards breaks.
/// </summary>
[Collection(Alone.Name)]
public sealed class DuelSessionTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static DuelChoices Choices(DuelFormat format = DuelFormat.PvE, int side = 1, int seed = 1,
        string? player = null, string? opp = null) =>
        new() { Format = format, SideSize = side, Seed = seed, Difficulty = Difficulty.Easy, PlayerSchool = player, OpponentSchool = opp };

    // ============================ names ============================

    [Fact]
    public void Every_wizard_in_a_duel_has_its_own_first_name_and_the_player_keeps_theirs()
    {
        bool sawRepeat = false;
        for (int seed = 1; seed <= 60; seed++)
        {
            using var s = DuelSession.Start(Pack, Choices(DuelFormat.PvPAlternating, 4, seed));
            var wizards = s.View.Wizards;
            Assert.Equal(8, wizards.Select(w => SeatMap.FirstName(w.Name)).Distinct().Count());
            Assert.Equal(Pack.Characters.First(c => c.Build.Level == 50 && c.Build.SchoolId == s.View.Player.SchoolId).Build.Name, s.View.Player.Name);
            sawRepeat |= wizards.Select(w => w.SchoolId).Distinct().Count() < 8;
        }
        Assert.True(sawRepeat);   // control: schools did repeat, so the spare names were needed
        // The worst case: all sixteen of one school needs every spare name, and none clashes with a wizard in the pack.
        var firsts = Pack.Characters.Select(c => c.Build.Name).Distinct().Concat(SeatMap.SpareNames).Select(SeatMap.FirstName).ToList();   // a titled name ("The Great Pickle") counts whole, as the plates show it
        Assert.Equal(firsts.Count, firsts.Distinct().Count());
        Assert.Equal(32, SeatMap.SpareNames.Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Gentle_makes_only_the_other_side_simple(bool easy)
    {
        var built = DuelSetup.Build(Pack, Choices(side: 4) with { Difficulty = easy ? Difficulty.Easy : Difficulty.Medium }, new GreedyAiController(Array.Empty<Spell>()));
        Assert.All(built.State.TeamA.Skip(1), c => Assert.IsType<DuelistAiController>(built.Controllers[c]));
        Assert.All(built.State.TeamB, c => Assert.Equal(easy, built.Controllers[c] is GreedyAiController));
        Assert.Equal(easy ? "greedy" : "duelist", built.OpponentKind);
    }

    // ============================ the 200-duel stress test ============================

    [Fact]
    public void Stress_AtLeast200Duels_BothFormats_EverySize_FinishCleanly()
    {
        var formats = new[] { DuelFormat.PvE, DuelFormat.PvPAlternating };
        var sw = Stopwatch.StartNew();
        int duels = 0, seed = 1000;

        for (int rep = 0; rep < 25; rep++)
            foreach (var fmt in formats)
                for (int side = 1; side <= 4; side++)
                {
                    seed++;
                    using var s = DuelSession.Start(Pack, Choices(fmt, side, seed));
                    var auto = new AutoPlayer(s, AutoPlayer.Policy.Random, seed);
                    var paid = new Queue<int>();
                    var over = auto.Run(TimeSpan.FromSeconds(20), step => CheckInvariants(step, paid));
                    Assert.Empty(paid);
                    Assert.True(over.Winner is null or 0 or 1);
                    Assert.False(over.Fled);
                    Assert.True(WaitNotRunning(s, 1000), $"engine thread leaked (seed {seed}).");
                    duels++;
                }

        sw.Stop();
        Assert.True(duels >= 200, $"ran only {duels} duels.");
        Assert.True(sw.Elapsed.TotalSeconds < 60, $"stress run took {sw.Elapsed.TotalSeconds:F1}s (budget 60s).");
    }

    /// <summary>Asserts the view invariants the spec lists: hand, main/side counts and every health in
    /// <see cref="DuelStep.After"/> match what the step says. Damage/healing come from Core's cast result,
    /// so the health reconciliation is independent of how the views were built. <paramref name="paid"/>: what wizards lost in a cast because
    /// they made a new pact before the old one was over. The step that says so comes after the cast.</summary>
    private static void CheckInvariants(DuelStep step, Queue<int> paid)
    {
        var before = step.Before;
        var after = step.After;
        Assert.NotNull(before);
        Assert.NotNull(after);

        foreach (var w in after.Wizards)
        {
            Assert.InRange(w.Health, 0, w.MaxHealth);
            Assert.True(w.PlainPips + w.PowerPips <= PipPool.MaxPips);
        }
        Assert.True(after.Hand.Count <= CardPiles.MaxHand);

        // Any wizard the step does not touch keeps exactly its health.
        var involved = InvolvedSeats(step);
        // Somebody new is a minion that came with exactly this step; somebody gone is a minion that left with it.
        Assert.Equal(step is DuelStep.MinionCame came ? [came.Seat] : [], after.Wizards.Select(w => w.Seat).Except(before.Wizards.Select(w => w.Seat)));
        Assert.Equal(step is DuelStep.MinionLeft left ? [left.Seat] : [], before.Wizards.Select(w => w.Seat).Except(after.Wizards.Select(w => w.Seat)));
        foreach (var w in after.Wizards)
            if (step is DuelStep.MinionCame c && c.Seat == w.Seat) Assert.True(w.Health > 0 && w.Minion is not null);
            else if (!involved.Contains(w.Seat))
                Assert.Equal(before[w.Seat].Health, w.Health);

        switch (step)
        {
            case DuelStep.CardsDrawn { CardIds: { } ids } cd:
                Assert.Equal(before.MainCount - cd.Count, after.MainCount);
                Assert.Equal(before.Hand.Count + cd.Count, after.Hand.Count);
                foreach (var id in ids) Assert.Contains(after.Hand, c => c.Id == id);
                break;

            case DuelStep.CardDiscarded { CardId: int id }:
                Assert.Contains(before.Hand, c => c.Id == id);
                Assert.DoesNotContain(after.Hand, c => c.Id == id);
                Assert.Equal(before.Hand.Count - 1, after.Hand.Count);
                Assert.Equal(before.MainCount, after.MainCount);
                break;

            case DuelStep.TreasureDrawn { CardId: int id }:
                Assert.Contains(after.Hand, c => c.Id == id);
                Assert.DoesNotContain(before.Hand, c => c.Id == id);
                Assert.Equal(before.SideCount - 1, after.SideCount);
                Assert.Equal(before.Hand.Count + 1, after.Hand.Count);
                break;

            case DuelStep.OverTimeTicked ot:
            {
                int b = before[ot.Seat].Health, a = after[ot.Seat].Health, max = after[ot.Seat].MaxHealth;
                Assert.Equal(ot.IsHeal ? Math.Min(max, b + ot.Amount) : Math.Max(0, b - ot.Amount), a);
                break;
            }

            case DuelStep.PactTurned pact:
                if (pact.Turn == PactTurn.Replaced && pact.Damage > 0)
                {
                    Assert.True(paid.TryDequeue(out int lost), $"{pact} at {before[pact.Maker].Health}");
                    Assert.True(lost == pact.Damage || (lost < pact.Damage && after[pact.Maker].Health == 0), $"lost {lost}, said {pact.Damage} at {after[pact.Maker].Health}");
                }
                Assert.Equal(Math.Max(0, before[pact.Maker].Health - (pact.Turn == PactTurn.Replaced ? 0 : pact.Damage)), after[pact.Maker].Health);
                break;

            case DuelStep.ShapeEnded shape:
                Assert.Equal((shape.Was, null), (before[shape.Seat].Shape?.Kind, after[shape.Seat].Shape));
                Assert.InRange((double)after[shape.Seat].Health / after[shape.Seat].MaxHealth - (double)before[shape.Seat].Health / before[shape.Seat].MaxHealth, -0.01, 0.01);
                break;

            case DuelStep.Cast cast:
                CheckCast(before, after, cast, paid);
                break;
        }
    }

    private static void CheckCast(DuelView before, DuelView after, DuelStep.Cast cast, Queue<int> paid)
    {
        var targets = cast.Hits.Select(h => h.Target).ToHashSet();
        bool newPact = cast.Outcome == CastOutcome.Resolved && cast.Spell.Effects.Concat(cast.Spell.CasterEffects).Any(e => e is PactEffect)
            && before[cast.Caster].Effects.Any(e => e.Kind == CombatantEffectKind.Pact || e is { Kind: CombatantEffectKind.Contract, ByOther: false });
        foreach (var h in cast.Hits)
        {
            int b = before[h.Target].Health, a = after[h.Target].Health, max = after[h.Target].MaxHealth;
            if (h.Damage > 0 && h.Healing > 0) continue;
            int expected = h.Damage > 0 ? Math.Max(0, b - h.Damage) : Math.Min(max, b + h.Healing);
            if (newPact && h.Target == cast.Caster && a < expected) paid.Enqueue(expected - a);
            else if (h.Damage + h.Healing > 0) Assert.Equal(expected, a);
        }
        if (!targets.Contains(cast.Caster) && after[cast.Caster].Shape is null)
        {
            int b = before[cast.Caster].Health, a = after[cast.Caster].Health, max = after[cast.Caster].MaxHealth;
            int expected = cast.CasterHealing > 0 ? Math.Min(max, b + cast.CasterHealing) : b;
            if (newPact && a < expected) paid.Enqueue(expected - a); else Assert.Equal(expected, a);
        }
    }

    private static HashSet<Seat> InvolvedSeats(DuelStep step) => step switch
    {
        DuelStep.Cast c => c.Hits.Select(h => h.Target).Append(c.Caster).ToHashSet(),
        DuelStep.OverTimeTicked ot => new HashSet<Seat> { ot.Seat },
        DuelStep.PipGained pg => new HashSet<Seat> { pg.Seat },
        DuelStep.PipReturned pr => new HashSet<Seat> { pr.Seat },
        DuelStep.CardsDrawn cd => new HashSet<Seat> { cd.Seat },
        DuelStep.CardDiscarded dc => new HashSet<Seat> { dc.Seat },
        DuelStep.TreasureDrawn td => new HashSet<Seat> { td.Seat },
        DuelStep.Reshuffled rs => new HashSet<Seat> { rs.Seat },
        DuelStep.Passed p => new HashSet<Seat> { p.Seat },
        DuelStep.StunBlocked sb => new HashSet<Seat> { sb.Seat },
        DuelStep.OutOfCards oc => new HashSet<Seat> { oc.Seat },       // the knockout is made before this step is sent: its health change shows here
        DuelStep.Defeated d => new HashSet<Seat> { d.Seat },
        DuelStep.Revived r => new HashSet<Seat> { r.Seat },
        DuelStep.AuraEnded a => new HashSet<Seat> { a.Seat },
        DuelStep.PactTurned p => new HashSet<Seat> { p.Maker },
        DuelStep.ShapeEnded s => new HashSet<Seat> { s.Seat },
        _ => new HashSet<Seat>(),
    };

    // ============================ placeholder decks are legal ============================

    [Theory]
    [InlineData(DuelFormat.PvE)]
    [InlineData(DuelFormat.PvPAlternating)]
    public void EverySchool_FormsALegalPlaceholderDeck(DuelFormat fmt)
    {
        foreach (var school in new[] { "fire", "ice", "storm", "myth", "life", "death", "balance" })
        {
            using var s = DuelSession.Start(Pack, Choices(fmt, side: 1, seed: 1, player: school, opp: school));
            Assert.True(s.SetupWarnings.Count == 0, $"{school} ({fmt}): {string.Join("; ", s.SetupWarnings)}");
            s.Flee();
        }
    }

    // ============================ (a) no lost step ============================

    [Fact]
    public void NoLostStep_EveryEnqueuedStepTakenOnceInOrder()
    {
        using var s = DuelSession.Start(Pack, Choices(DuelFormat.PvE, side: 2, seed: 42));
        var taken = new List<DuelStep>();
        var seen = new HashSet<DuelStep>(ReferenceEqualityComparer.Instance);
        int lastRound = 0;

        var auto = new AutoPlayer(s, AutoPlayer.Policy.Random, 42);
        var over = auto.Run(TimeSpan.FromSeconds(20), step =>
        {
            Assert.True(seen.Add(step), "a step was taken twice.");
            if (step is DuelStep.RoundStarted rs) { Assert.True(rs.Round >= lastRound); lastRound = rs.Round; }
            taken.Add(step);
        });

        Assert.IsType<DuelStep.DuelStarted>(taken[0]);
        Assert.Same(over, taken[^1]);
        // Control: a dropped or duplicated step would make these counts disagree.
        Assert.Equal(s.EnqueuedStepCount, taken.Count);
    }

    // ============================ (b) seats correct ============================

    [Fact]
    public void Seats_PlayerIsTeam0Pos0_CastSeatsNameRealWizards()
    {
        using var s = DuelSession.Start(Pack, Choices(DuelFormat.PvPAlternating, side: 2, seed: 7));
        var auto = new AutoPlayer(s, AutoPlayer.Policy.Random, 7);

        auto.Run(TimeSpan.FromSeconds(20), step =>
        {
            var p = step.After.Player;
            Assert.Equal(new Seat(0, 0), p.Seat);
            Assert.True(p.IsPlayer);
            // Control: IsPlayer is true for exactly the (0,0) seat — a broken mapping flips this.
            Assert.All(step.After.Wizards, w => Assert.Equal(w.Seat == new Seat(0, 0), w.IsPlayer));

            if (step is DuelStep.Cast c)
            {
                Assert.Contains(step.After.Wizards, w => w.Seat == c.Caster);
                foreach (var h in c.Hits)
                    Assert.Contains(step.After.Wizards, w => w.Seat == h.Target);
            }
        });
    }

    // ============================ (c) no leaked thread ============================

    [Fact]
    public void Dispose_EndsThreadWithinOneSecond()
    {
        var s = DuelSession.Start(Pack, Choices(seed: 3));
        var first = WaitTake(s);
        Assert.NotNull(first);
        s.Finished(first!);
        Assert.True(s.IsRunning);   // control: the thread really was alive before Dispose.
        s.Dispose();
        Assert.True(WaitNotRunning(s, 1000), "engine thread still alive one second after Dispose.");
    }

    [Fact]
    public void Flee_EndsThreadWithinOneSecond()
    {
        using var s = DuelSession.Start(Pack, Choices(seed: 4));
        var first = WaitTake(s);
        s.Finished(first!);
        Assert.True(s.IsRunning);
        s.Flee();
        DrainToDuelOver(s, TimeSpan.FromSeconds(2));
        Assert.True(WaitNotRunning(s, 1000), "engine thread still alive one second after Flee.");
    }

    // ============================ (d) a card cannot move twice ============================

    [Fact]
    public void DiscardedCard_LeavesTheHand_AndCannotBeDiscardedAgain()
    {
        using var s = DuelSession.Start(Pack, Choices(DuelFormat.PvE, side: 1, seed: 11, player: "fire", opp: "ice"));
        AdvanceToChoose(s);
        Assert.NotEmpty(s.View.Hand);

        int id = s.View.Hand[0].Id;
        Assert.True(s.Discard(id).Accepted);
        var discarded = AdvanceUntil(s, st => st is DuelStep.CardDiscarded dc && dc.CardId == id);
        Assert.IsType<DuelStep.CardDiscarded>(discarded);
        Assert.DoesNotContain(s.View.Hand, c => c.Id == id);

        var again = s.Discard(id);
        Assert.False(again.Accepted);                       // gone: cannot be shown moved twice.

        // Control: a different card that IS still in hand discards fine.
        int other = s.View.Hand[0].Id;
        Assert.True(s.Discard(other).Accepted);
        s.Flee();
    }

    // ============================ (e) a refused command changes nothing ============================

    [Fact]
    public void IllegalCast_IsRefused_AndChangesNothing()
    {
        using var s = DuelSession.Start(Pack, Choices(DuelFormat.PvE, side: 1, seed: 13, player: "fire", opp: "ice"));
        AdvanceToChoose(s);

        var before = s.View;
        long enqueuedBefore = s.EnqueuedStepCount;

        var refused = s.Cast(cardId: -999, target: null);   // no such card in hand
        Assert.False(refused.Accepted);
        Assert.False(string.IsNullOrWhiteSpace(refused.Reason));
        Assert.Same(before, s.View);                        // the view did not move
        Assert.Equal(enqueuedBefore, s.EnqueuedStepCount);  // no step was produced

        // Control: a legal Pass on the same prompt IS accepted.
        Assert.True(s.Pass().Accepted);
        s.Flee();
    }

    // ============================ (f) flee during a pending step ============================

    [Fact]
    public void Flee_WhilePendingStep_UnblocksAndEndsFled()
    {
        using var s = DuelSession.Start(Pack, Choices(DuelFormat.PvE, side: 2, seed: 5));
        var pending = WaitTake(s);                           // take a step but DO NOT finish it
        Assert.NotNull(pending);

        s.Flee();                                            // engine is blocked on the pending step
        var over = DrainToDuelOver(s, TimeSpan.FromSeconds(2));

        Assert.True(over.Fled);
        Assert.Equal(1, over.Winner);                        // the player's side (team 0) loses
        Assert.True(WaitNotRunning(s, 1000));
    }

    [Fact]
    public void SensiblePolicy_AlsoDrivesADuelToCompletion()
    {
        using var s = DuelSession.Start(Pack, Choices(DuelFormat.PvE, side: 2, seed: 99, player: "fire", opp: "life"));
        var auto = new AutoPlayer(s, AutoPlayer.Policy.Sensible, 99);
        int damageCasts = 0, defeats = 0;
        var over = auto.Run(TimeSpan.FromSeconds(20), step =>
        {
            if (step is DuelStep.Cast c && c.Hits.Any(h => h.Damage > 0)) damageCasts++;
            if (step is DuelStep.Defeated) defeats++;
        });
        Assert.True(over.Winner is null or 0 or 1);
        Assert.False(over.Fled);
        // Real combat happened, not a trivial all-pass draw.
        Assert.True(damageCasts > 0, "no damaging cast occurred.");
        Assert.True(defeats > 0, "no wizard was defeated.");
    }

    // ============================ helpers ============================

    private static DuelStep? WaitTake(DuelSession s)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(5))
        {
            var step = s.TryTake();
            if (step is not null) return step;
            if (s.Error is not null) throw new InvalidOperationException("engine error", s.Error);
            s.WaitForWork(25);
        }
        return null;
    }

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

    private static DuelStep AdvanceUntil(DuelSession s, Func<DuelStep, bool> pred)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(5))
        {
            var step = s.TryTake();
            if (step is not null) { s.Finished(step); if (pred(step)) return step; continue; }
            if (s.Error is not null) throw new InvalidOperationException("engine error", s.Error);
            s.WaitForWork(25);
        }
        throw new TimeoutException("expected step never arrived.");
    }

    private static DuelStep.DuelOver DrainToDuelOver(DuelSession s, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            var step = s.TryTake();
            if (step is not null)
            {
                s.Finished(step);
                if (step is DuelStep.DuelOver over) return over;
                continue;
            }
            s.WaitForWork(25);
        }
        throw new TimeoutException("DuelOver never arrived.");
    }

    private static bool WaitNotRunning(DuelSession s, int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            if (!s.IsRunning) return true;
            Thread.Sleep(5);
        }
        return !s.IsRunning;
    }
}
