using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ArcanaDuel.App.Tests;

/// <summary>Runs a test body on a fresh single-threaded-apartment thread, as WPF needs, and rethrows what it threw.</summary>
internal static class Sta
{
    public static void Run(Action body)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { body(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromMinutes(5)))
            throw new TimeoutException("The STA test body did not finish in 5 minutes.");
        failure?.Throw();
    }

    /// <summary>Measures and arranges an element at a window size, twice so size-driven parts settle (as --shot does).</summary>
    public static void Layout(FrameworkElement element, double width, double height)
    {
        var size = new Size(width, height);
        for (int i = 0; i < 2; i++)
        {
            element.Measure(size);
            element.Arrange(new Rect(size));
            element.UpdateLayout();
        }
    }

    /// <summary>Every visual below (and including) a root, depth first.</summary>
    public static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
            foreach (var d in Descendants(VisualTreeHelper.GetChild(root, i)))
                yield return d;
    }

    /// <summary>Runs the dispatcher until <paramref name="done"/> is true or the time is up; returns whether it was done.</summary>
    public static bool Pump(Func<bool> done, TimeSpan limit)
    {
        var frame = new DispatcherFrame();
        var started = DateTime.UtcNow;
        var poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(2) };
        poll.Tick += (_, _) =>
        {
            if (done() || DateTime.UtcNow - started > limit) frame.Continue = false;
        };
        poll.Start();
        Dispatcher.PushFrame(frame);
        poll.Stop();
        return done();
    }
}

/// <summary>Control: the harness itself must hand a failure on the STA thread back to the test, or every smoke test is blind.</summary>
public class StaHarnessTests
{
    [Fact]
    public void An_exception_on_the_sta_thread_fails_the_test()
    {
        Assert.Throws<InvalidOperationException>(() => Sta.Run(() => throw new InvalidOperationException("boom")));
    }

    [Fact]
    public void The_body_really_runs_on_an_sta_thread()
    {
        ApartmentState? state = null;
        Sta.Run(() => state = Thread.CurrentThread.GetApartmentState());
        Assert.Equal(ApartmentState.STA, state);
    }
}
