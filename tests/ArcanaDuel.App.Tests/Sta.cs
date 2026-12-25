using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace ArcanaDuel.App.Tests;

/// <summary>Runs a test body on a fresh single-threaded-apartment thread, as WPF needs, and rethrows what it threw. Its windows open on a desktop of their own that nobody sees,
/// so a test never shows on the player's screen and never takes the focus from what they are doing (user 2026-12-23).</summary>
internal static class Sta
{
    internal const string DesktopName = "ArcanaDuelTests";
    private static readonly nint Hidden = CreateDesktopW(DesktopName, 0, 0, 0, 0x10000000, 0);      // GENERIC_ALL; opens it when another test program has made it

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetThreadDesktop(nint desktop);
    private delegate uint ThreadStart(nint nothing);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint CreateThread(nint security, nint stack, ThreadStart start, nint parameter, uint flags, nint id);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(nint what, uint milliseconds);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint what);
    [DllImport("ole32.dll")] private static extern int OleInitialize(nint nothing);
    [DllImport("ole32.dll")] private static extern void OleUninitialize();

    public static void Run(Action body)
    {
        ExceptionDispatchInfo? failure = null;
        // Not a Thread of .NET: that one has a window of its own (from the apartment) before its first line runs, and then it can not change its desktop any more.
        ThreadStart start = _ =>
        {
            bool ole = false;
            try
            {
                if (Hidden == 0 || !SetThreadDesktop(Hidden)) throw new InvalidOperationException($"No hidden desktop for the windows of the tests (error {Marshal.GetLastWin32Error()}).");
                Marshal.ThrowExceptionForHR(OleInitialize(0));
                ole = true;
                body();
            }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
                if (ole) OleUninitialize();
            }
            return 0;
        };
        nint thread = CreateThread(0, 0, start, 0, 0, 0);
        if (thread == 0) throw new InvalidOperationException($"No thread for the test (error {Marshal.GetLastWin32Error()}).");
        bool done = WaitForSingleObject(thread, 5 * 60 * 1000) == 0;
        if (done) CloseHandle(thread);
        else GCHandle.Alloc(start);         // it still runs
        GC.KeepAlive(start);
        if (!done) throw new TimeoutException("The STA test body did not finish in 5 minutes.");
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

    /// <summary>A click on a part of a screen. A part of a page of the new look is a real button.</summary>
    public static void Tap(UIElement on, System.Windows.Input.MouseButton button = System.Windows.Input.MouseButton.Left)
    {
        if (on is ArcanaDuel.App.Ui.PaperButton or ArcanaDuel.App.Ui.PaperSpot && button == System.Windows.Input.MouseButton.Left)
        {
            if (on.IsEnabled) on.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
        else on.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, button) { RoutedEvent = System.Windows.Input.Mouse.MouseDownEvent });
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

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetThreadDesktop(uint thread);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformationW(nint what, int index, System.Text.StringBuilder into, int size, out int needed);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, nint process);

    [Fact]
    public void A_shown_window_is_on_the_hidden_desktop_and_not_on_the_players_screen() => Sta.Run(() =>
    {
        var window = new Window { Width = 200, Height = 100, ShowInTaskbar = false };
        window.Show();
        try
        {
            var name = new System.Text.StringBuilder(64);
            Assert.True(GetUserObjectInformationW(GetThreadDesktop(GetWindowThreadProcessId(new System.Windows.Interop.WindowInteropHelper(window).Handle, 0)), 2, name, 128, out _));
            Assert.Equal(Sta.DesktopName, name.ToString());
            Assert.True(window.IsVisible);
        }
        finally { window.Close(); }
    });

    [Fact]
    public void The_body_really_runs_on_an_sta_thread()
    {
        ApartmentState? state = null;
        Sta.Run(() => state = Thread.CurrentThread.GetApartmentState());
        Assert.Equal(ApartmentState.STA, state);
    }
}
