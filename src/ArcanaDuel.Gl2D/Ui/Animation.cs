using System;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Something the <see cref="UiHost"/> advances each frame; returns false when it is finished and may be dropped.</summary>
internal interface ITickable
{
    bool Advance(double seconds);
}

/// <summary>A timer that raises <see cref="Tick"/> every <see cref="Interval"/>, as WPF's <c>DispatcherTimer</c>. Driven by the host frame clock
/// (register it with <see cref="UiHost.Run(DispatcherTimer)"/>). <see cref="Start"/>/<see cref="Stop"/> toggle it.</summary>
public sealed class DispatcherTimer : ITickable
{
    private double elapsed;

    public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(16);
    public bool IsEnabled { get; private set; }

    /// <summary>Tick in every frame, for as long as the frame took, instead of every <see cref="Interval"/>. With steps of 16 ms and frames of 16.7 something that moves stands still in one frame and goes twice as far in
    /// another. A long frame is cut into even steps of at most 1/30 of a second.</summary>
    public bool EveryFrame { get; init; }
    /// <summary>How long the step is that <see cref="Tick"/> is raised for, in seconds.</summary>
    public double Step { get; private set; }

    /// <summary>Raised once per elapsed <see cref="Interval"/>, or as <see cref="EveryFrame"/> says.</summary>
    public event Action? Tick;

    public void Start() { IsEnabled = true; elapsed = 0; }
    public void Stop() => IsEnabled = false;

    bool ITickable.Advance(double seconds)
    {
        if (!IsEnabled) return true; // keep it registered; it may be started again
        if (EveryFrame)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(seconds * 30 - 1e-6));
            Step = seconds / steps;
            for (int i = 0; i < steps && IsEnabled && seconds > 0; i++) Tick?.Invoke();
            return true;
        }
        double interval = Step = Math.Max(1e-4, Interval.TotalSeconds);
        elapsed += seconds;
        int guard = 0;
        while (elapsed >= interval && IsEnabled && guard++ < 1000)
        {
            elapsed -= interval;
            Tick?.Invoke();
        }
        return true;
    }
}

/// <summary>How many times an animation repeats, as WPF's <c>RepeatBehavior</c>: a fixed count or forever.</summary>
public readonly record struct RepeatBehavior(double Count, bool IsForever)
{
    public static RepeatBehavior Forever => new(0, true);
    public static RepeatBehavior Times(double count) => new(Math.Max(1, count), false);
    public static RepeatBehavior Once => new(1, false);
}

/// <summary>
/// A tween of one double from <see cref="From"/> to <see cref="To"/> over <see cref="Duration"/>, applied to a setter, as WPF's
/// <c>DoubleAnimation</c>. <see cref="AutoReverse"/> plays it back after each forward run; <see cref="RepeatBehavior"/> repeats it.
/// Register it with <see cref="UiHost.Run(DoubleAnimation)"/>; the host advances it on the frame clock.
/// </summary>
public sealed class DoubleAnimation : ITickable
{
    private double time;
    private double done; // completed forward+back cycles

    public double From { get; set; }
    public double To { get; set; }
    public TimeSpan Duration { get; set; } = TimeSpan.FromSeconds(1);
    public bool AutoReverse { get; set; }
    public RepeatBehavior RepeatBehavior { get; set; } = RepeatBehavior.Once;

    /// <summary>Where each frame's value goes (a property setter).</summary>
    public Action<double>? Setter { get; set; }

    /// <summary>Raised once when the animation finishes (never for a Forever one).</summary>
    public event Action? Completed;

    public DoubleAnimation() { }

    public DoubleAnimation(double from, double to, TimeSpan duration, Action<double> setter)
    {
        From = from; To = to; Duration = duration; Setter = setter;
    }

    bool ITickable.Advance(double seconds)
    {
        double dur = Math.Max(1e-4, Duration.TotalSeconds);
        double span = AutoReverse ? dur * 2 : dur;
        time += seconds;
        while (time >= span)
        {
            time -= span;
            done += 1;
        }

        double value;
        if (AutoReverse)
        {
            double t = time / dur;
            double f = t <= 1 ? t : 2 - t;
            value = From + (To - From) * f;
        }
        else value = From + (To - From) * (time / dur);

        bool finished = !RepeatBehavior.IsForever && done >= RepeatBehavior.Count;
        if (finished) value = AutoReverse ? From : To;
        Setter?.Invoke(value);
        if (finished) { Completed?.Invoke(); return false; }
        return true;
    }
}
