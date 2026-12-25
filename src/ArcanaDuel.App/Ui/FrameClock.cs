using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Threading;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The clock of a page that moves: one <see cref="Tick"/> for every picture the screen shows. A <see cref="DispatcherTimer"/> can not do that: it asks for 16 ms and gets
/// 31 or 47, so a duel moved about 22 times a second. The timer is only the spare one, for a window that gets no frames (put away).
/// </summary>
internal sealed class FrameClock
{
    /// <summary>So long without a frame, and the spare timer takes over.</summary>
    private static readonly TimeSpan Silence = TimeSpan.FromMilliseconds(100);

    private readonly DispatcherTimer _spare = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
    /// <summary>So many frames the page still waits for its pictures: the first one is whole.</summary>
    private const int Opening = 30;

    private long _lastFrame;
    private int _frames;
    private TimeSpan _shown;

    public FrameClock() => _spare.Tick += (_, _) => { if (Stopwatch.GetElapsedTime(_lastFrame) > Silence) Tick?.Invoke(); };

    public event Action? Tick;

    public bool IsEnabled { get; private set; }

    /// <summary>False for a test of the spare timer.</summary>
    internal bool Frames { get; init; } = true;

    public void Start()
    {
        if (IsEnabled) return;
        (IsEnabled, _frames) = (true, 0);
        if (Frames) CompositionTarget.Rendering += OnFrame;
        _spare.Start();
    }

    /// <summary>Must be called when the page goes: until then the frames hold on to it.</summary>
    public void Stop()
    {
        if (IsEnabled) Doodles.Moving = false;
        IsEnabled = false;
        CompositionTarget.Rendering -= OnFrame;
        _spare.Stop();
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        // WPF may tell the same frame twice (when something was laid out in between).
        if (e is RenderingEventArgs { RenderingTime: var at } && at == _shown) return;
        _shown = ((RenderingEventArgs)e).RenderingTime;
        _lastFrame = Stopwatch.GetTimestamp();
        if (++_frames == Opening) Doodles.Moving = true;
        Tick?.Invoke();
    }
}
