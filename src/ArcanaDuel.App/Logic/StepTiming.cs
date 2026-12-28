using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic;

/// <summary>
/// How long the screen lingers on each kind of step. Normal pace from app2d-spec §2: a cast 3.3 s (its number included; 2.2 s until 0.8.2, when the user
/// found it too fast "even in normal mode"), a pip or draw 0.25 s, an over-time tick 0.7 s, a pass 0.8 s; all of it an eighth quicker since
/// 2026-12-25 (<see cref="Normal"/>; "just a tiny bit"). Fast is three times quicker, a cast two and a half;
/// Instant shows no motion. The end of a duel always stays 1.5 s, so the last hit can be seen (user, 2026-12-05). The opening of a duel takes no time:
/// it starts with the first turn (<see cref="IsOpening"/>).
/// A <see cref="DuelStep.ChoosePrompt"/> has no delay: it flips the input gate on at once and then the screen waits for a
/// click, not a clock. Pure: no WPF types, unit-tested in ArcanaDuel.Play.Tests.
/// </summary>
public static class StepTiming
{
    /// <summary>How far through a cast it lands. Until then everybody still looks as before.</summary>
    public const double Contact = 0.60;

    public static TimeSpan Duration(DuelStep step, PlaySpeed speed)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (step is DuelStep.DuelOver) return TimeSpan.FromMilliseconds(EndMilliseconds);
        if (speed == PlaySpeed.Instant) return TimeSpan.Zero;
        double ms = BaseMilliseconds(step);
        ms *= speed == PlaySpeed.Normal ? Normal : 1;
        if (speed == PlaySpeed.Fast) ms /= step switch { DuelStep.Cast => 2.5, DuelStep.Planned => 2.0, _ => 3.0 };
        return TimeSpan.FromMilliseconds(ms);
    }

    /// <summary>How long a teammate's chosen spell shows in PvP before it is cast (user, 2026-12-05: "a second or two"). Fast: half.</summary>
    public const double PlannedMilliseconds = 1500;

    /// <summary>How long the end of a duel stays, at every speed.</summary>
    public const double EndMilliseconds = 1500;

    /// <summary>A step of the opening: until the first turn these take no time and make no sound but the start of the duel (user, 2026-12-05:
    /// "It should just start with whoever is going first's turn").</summary>
    public static bool IsOpening(DuelStep step) => step is DuelStep.DuelStarted or DuelStep.RoundStarted or DuelStep.PipGained or DuelStep.PipTurned
        or DuelStep.PipSchoolChosen or DuelStep.CardsDrawn or DuelStep.TreasureDrawn or DuelStep.ShadowPipGained;

    /// <summary>How long a boss's words stay over it (playtest of 0.8.4.4: 2.2 s was too short to read them): 2 s and 0.3 s a word, 5 to 10 s, two thirds of that at Fast.
    /// Instant shows none. Only the words stay: the step's dwell (<see cref="Duration"/>) is as it was, so the duel does not wait for them.</summary>
    public static TimeSpan MessageTime(string words, PlaySpeed speed)
    {
        ArgumentNullException.ThrowIfNull(words);
        if (speed == PlaySpeed.Instant) return TimeSpan.Zero;
        double ms = Math.Clamp(2000 + 300 * words.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 5000, 10000);
        return TimeSpan.FromMilliseconds(speed == PlaySpeed.Fast ? ms * 2 / 3 : ms);
    }

    /// <summary>The part of the base times that Normal takes. Fast goes by the base times as before.</summary>
    public const double Normal = .88;

    /// <summary>The base, in milliseconds.</summary>
    public static double BaseMilliseconds(DuelStep step) => step switch
    {
        DuelStep.ChoosePrompt => 0,
        DuelStep.Planned p => p.After.Format == DuelFormat.PvE ? 0 : PlannedMilliseconds,      // PvP: a moment to see what a teammate casts
        DuelStep.Cast => 3300,
        DuelStep.PipGained => 250,
        DuelStep.PipReturned => 250,
        DuelStep.PipTurned => 150,
        DuelStep.PipSchoolChosen => 0,
        DuelStep.CardsDrawn => 250,
        DuelStep.TreasureDrawn => 250,
        DuelStep.CardDiscarded => 250,
        DuelStep.CardEnchanted => 250,
        DuelStep.CardsFused => 350,
        DuelStep.OverTimeTicked => 700,
        DuelStep.Passed => 800,
        DuelStep.Reshuffled => 500,
        DuelStep.StunBlocked => 700,
        DuelStep.Defeated => 900,
        DuelStep.Revived => 700,
        DuelStep.AuraEnded => 400,
        DuelStep.ShadowPipGained => 400,
        DuelStep.PactTurned => 700,
        DuelStep.ShapeEnded => 700,
        DuelStep.MinionCame or DuelStep.Arrived => 900,
        DuelStep.MinionLeft => 600,
        DuelStep.PersonLeft or DuelStep.PersonBack => 900,
        DuelStep.BossSays => 1800,
        DuelStep.SpellChanged => 1100,
        DuelStep.RoundStarted => 600,
        DuelStep.DuelStarted => 800,
        DuelStep.DuelOver => EndMilliseconds,
        _ => 300,
    };
}

/// <summary>Where a boss's words go in a circle <c>areaW</c> x <c>areaH</c>: at (x, y) when that is free, else just under or over words that are still there, the
/// nearest free such spot; inside the circle in any case (with no free spot they overlap).</summary>
public static class MessagePlace
{
    private const double Edge = 4, Gap = 3;

    public static (double X, double Y) Of(double x, double y, double w, double h, double areaW, double areaH, IReadOnlyList<(double X, double Y, double W, double H)> taken)
    {
        ArgumentNullException.ThrowIfNull(taken);
        double left = Math.Clamp(x, Edge, Math.Max(Edge, areaW - w - Edge)), lowest = Math.Max(Edge, areaH - h - Edge), wanted = Math.Clamp(y, Edge, lowest);
        bool Free(double top) => taken.All(t => left >= t.X + t.W || t.X >= left + w || top >= t.Y + t.H || t.Y >= top + h);
        foreach (var top in taken.SelectMany(t => new[] { t.Y + t.H + Gap, t.Y - h - Gap }).Prepend(wanted).Where(v => v >= Edge && v <= lowest).OrderBy(v => Math.Abs(v - wanted)))
            if (Free(top)) return (left, top);
        return (left, wanted);
    }
}

/// <summary>
/// The clock for one step: how far through its dwell time it is, whether it is done, and a click that finishes it at
/// once. Drives the fade/float of the WPF layer, but holds no WPF types itself, so the timing is unit-tested directly.
/// </summary>
public sealed class StepAnimator
{
    private double _elapsedMs;
    private double _durationMs;

    public PlaySpeed Speed { get; set; } = PlaySpeed.Normal;
    public DuelStep? Current { get; private set; }

    /// <summary>Starts dwelling on a step. Its duration is fixed from the speed at that moment.</summary>
    /// <param name="quick">It takes no time, whatever the speed: a step of the opening.</param>
    public void Begin(DuelStep step, bool quick = false)
    {
        Current = step ?? throw new ArgumentNullException(nameof(step));
        _elapsedMs = 0;
        _durationMs = quick ? 0 : StepTiming.Duration(step, Speed).TotalMilliseconds;
    }

    /// <summary>Advances by <paramref name="deltaMs"/> and returns whether the current step is now done.</summary>
    public bool Advance(double deltaMs)
    {
        if (Current is null) return false;
        _elapsedMs += Math.Max(0, deltaMs);
        return IsDone;
    }

    /// <summary>A click or Space: the current step finishes this instant.</summary>
    public void Skip() => _elapsedMs = _durationMs;

    /// <summary>True once the dwell time has elapsed (true at once for a zero-length step).</summary>
    public bool IsDone => Current is not null && _elapsedMs >= _durationMs;

    /// <summary>0 to 1 through the dwell time (1 for a zero-length step).</summary>
    public double Progress => _durationMs <= 0 ? 1.0 : Math.Clamp(_elapsedMs / _durationMs, 0.0, 1.0);

    /// <summary>Clears the current step after it has been handed back as finished.</summary>
    public void Clear()
    {
        Current = null;
        _elapsedMs = _durationMs = 0;
    }
}
