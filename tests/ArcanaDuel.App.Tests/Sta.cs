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
                ArcanaDuel.App.Ui.RunParts.ShiftDown ??= () => false;           // never the real keyboard: somebody may play a game while the tests run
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

    /// <summary>All words to read on a screen, in either look: the text parts, and what a page of the new look has drawn on its paper (its boards too).</summary>
    public static IEnumerable<string> Words(DependencyObject root) => Descendants(root).SelectMany(d => d switch
    {
        System.Windows.Controls.TextBlock t => new[] { t.Text },
        ArcanaDuel.App.Ui.PaperView.Back paper => paper.Words,
        _ => Array.Empty<string>(),
    });

    private static readonly bool Started = ArcanaDuel.Art.NewLook.On;

    /// <summary><c>WIZARDSDUEL_NEW_LOOK=1</c> runs the tests in the new look. There a test sees the finished pictures: nobody waits here for a painter beside the screen.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void AsStarted() => (ArcanaDuel.Art.NewLook.On, ArcanaDuel.Art.NewLook.Wait) = (Started, Started);

    /// <summary>For a test about the parts or the paint of the old look: it has that look until this is disposed of.</summary>
    public static IDisposable OldLook() => Look(false, false);
    /// <summary>For a test about the new look, with its pictures finished.</summary>
    public static IDisposable NewOne() => Look(true, true);

    private static IDisposable Look(bool on, bool wait)
    {
        var had = (ArcanaDuel.Art.NewLook.On, ArcanaDuel.Art.NewLook.Wait);
        (ArcanaDuel.Art.NewLook.On, ArcanaDuel.Art.NewLook.Wait) = (on, wait);
        return new Back(() => (ArcanaDuel.Art.NewLook.On, ArcanaDuel.Art.NewLook.Wait) = had);
    }

    private sealed class Back(Action back) : IDisposable { public void Dispose() => back(); }

    /// <summary>The part of a screen with this automation id, in either look; null when there is none.</summary>
    public static FrameworkElement? Part(DependencyObject root, string id) =>
        Descendants(root).OfType<FrameworkElement>().FirstOrDefault(e => System.Windows.Automation.AutomationProperties.GetAutomationId(e) == id);

    /// <summary>All automation ids of a screen that begin so, in their order.</summary>
    public static string[] Ids(DependencyObject root, string begin) => Descendants(root).OfType<FrameworkElement>()
        .Select(System.Windows.Automation.AutomationProperties.GetAutomationId).Where(id => id.StartsWith(begin, StringComparison.Ordinal)).ToArray();

    /// <summary>What a part says, in either look: a board its letters; a place of a page of the new look the words drawn in it; anything else the words below it.</summary>
    public static string Said(DependencyObject? part) => part switch
    {
        null => "",
        ArcanaDuel.App.Ui.PaperButton board => board.Text,
        ArcanaDuel.App.Ui.PaperSpot spot when VisualTreeHelper.GetParent(spot) is System.Windows.Controls.Canvas { Children: [ArcanaDuel.App.Ui.PaperView.Back paper, ..] } => string.Join("\n", paper.WordsIn(spot)),
        System.Windows.Controls.TextBlock t => t.Text,
        System.Windows.Controls.ContentControl { Content: string text } => text,
        _ => string.Join("\n", Words(part)),
    };

    /// <summary>The ids of the pieces of gear whose picture is on a part of a screen, in either look.</summary>
    public static string[] Pictured(DependencyObject part) => part is ArcanaDuel.App.Ui.PaperSpot spot
        ? spot.Parent is System.Windows.Controls.Canvas { Children: [ArcanaDuel.App.Ui.PaperView.Back paper, ..] } ? paper.PiecesIn(spot).ToArray() : Array.Empty<string>()
        : Descendants(part).SelectMany(d => d switch
        {
            ArcanaDuel.App.Ui.PaperView.Back all => all.Pieces,
            ArcanaDuel.App.Ui.CardPicture p when System.Windows.Automation.AutomationProperties.GetAutomationId(p) is var id && id.StartsWith("GearPicture_", StringComparison.Ordinal) => new[] { id["GearPicture_".Length..] },
            _ => (IEnumerable<string>)Array.Empty<string>(),
        }).ToArray();

    /// <summary>What is worn in a place of the backpack, "Hat: Grand Plain Helm" or "Hat: nothing", in either look. In the new one the piece's name stands in its place, and an empty one says so.</summary>
    public static string Worn(DependencyObject popup, string slot)
    {
        var place = Part(popup, "GearWorn_" + slot) ?? throw new InvalidOperationException($"no place for a {slot}");
        if (!ArcanaDuel.Art.NewLook.On) return System.Windows.Automation.AutomationProperties.GetName(place);
        string name = ArcanaDuel.Play.Roguelike.GearText.SlotName(slot);
        return $"{name}: {string.Join(' ', Said(place).Split('\n').Where(w => w != name))}";
    }

    /// <summary>What must hold for a page of the new look: every board, card and place is inside the window, no board or card lies on another one, and no words of the page begin under one.
    /// What stands in a list is left out: the list itself may scroll. With <paramref name="only"/> just that part of the screen is looked at. The twin of the Linux <c>Seen.EverythingHasItsRoom</c>.</summary>
    public static void EverythingHasItsRoom(FrameworkElement page, double w, double h, string what, FrameworkElement? only = null)
    {
        static bool InList(DependencyObject? e) { for (; e is not null; e = VisualTreeHelper.GetParent(e)) if (e is System.Windows.Controls.ScrollViewer) return true; return false; }
        var papers = Descendants(only ?? page).OfType<ArcanaDuel.App.Ui.PaperView.Back>().Where(p => !InList(p)).ToArray();
        Xunit.Assert.NotEmpty(papers);
        foreach (var paper in papers)
        {
            var sheet = (System.Windows.Controls.Canvas)VisualTreeHelper.GetParent(paper);
            var all = Box(page, sheet);
            double k = all.Width / sheet.Width;
            string Name(FrameworkElement e) => e is ArcanaDuel.App.Ui.CardControl card ? "card " + card.Title : System.Windows.Automation.AutomationProperties.GetAutomationId(e);
            var parts = Descendants(sheet).OfType<FrameworkElement>().Where(e => e is ArcanaDuel.App.Ui.PaperButton or ArcanaDuel.App.Ui.PaperSpot or ArcanaDuel.App.Ui.CardControl)
                .Where(e => !InList(e)).Select(e => (Name: Name(e), Box: Box(page, e), Board: e is not ArcanaDuel.App.Ui.PaperSpot)).ToArray();
            foreach (var (name, box, _) in parts)
                Xunit.Assert.True(box.Left >= -.5 && box.Top >= -.5 && box.Right <= w + .5 && box.Bottom <= h + .5, $"{what}, {w}x{h}: {name} {box} is not inside the window");
            var boards = parts.Where(p => p.Board).ToArray();
            for (int i = 0; i < boards.Length; i++)
            {
                var a = boards[i].Box;
                foreach (var b in boards.Skip(i + 1))
                    Xunit.Assert.False(a.Left < b.Box.Right - .5 && b.Box.Left < a.Right - .5 && a.Top < b.Box.Bottom - .5 && b.Box.Top < a.Bottom - .5, $"{what}, {w}x{h}: {boards[i].Name} {a} and {b.Name} {b.Box} are on top of each other");
                var place = new FrameworkElement { Width = a.Width / k, Height = a.Height / k };
                System.Windows.Controls.Canvas.SetLeft(place, (a.X - all.X) / k);
                System.Windows.Controls.Canvas.SetTop(place, (a.Y - all.Y) / k);
                var under = paper.WordsIn(place);
                Xunit.Assert.True(under.Count == 0, $"{what}, {w}x{h}: {boards[i].Name} covers '{string.Join("', '", under)}'");
            }
        }
    }

    /// <summary>The boxes of parts of a page, where they stand on it.</summary>
    public static Rect Box(FrameworkElement page, FrameworkElement part) => part.TransformToAncestor(page).TransformBounds(new Rect(part.RenderSize));

    /// <summary>The one of a row that is chosen, in either look.</summary>
    public static bool On(DependencyObject? part) => part switch
    {
        ArcanaDuel.App.Ui.PaperButton board => board.On,
        ArcanaDuel.App.Ui.PaperSpot { On: { } on } => on,
        ArcanaDuel.App.Ui.ActionButton board => board.Picked,
        ArcanaDuel.App.Ui.StartScreen.PickButton pick => pick.On,
        ArcanaDuel.App.Ui.StartScreen.SchoolTile tile => tile.On,
        System.Windows.Controls.CheckBox tick => tick.IsChecked == true,
        _ => throw new InvalidOperationException($"{part?.GetType().Name ?? "nothing"} is nothing to choose"),
    };

    /// <summary>Sets a tick: the box of the old look, the On and Off boards of a page of the new one.</summary>
    public static void Tick(DependencyObject root, string id, bool on)
    {
        if (Part(root, id) is System.Windows.Controls.CheckBox box) box.IsChecked = on;
        else Tap(Part(root, on ? id : id + "Off") ?? throw new InvalidOperationException($"no {id} on the page"));
    }

    /// <summary>A click on it does something. A place of a page of the new look with nothing to do is only there to be read.</summary>
    public static bool Works(UIElement part) => part.IsEnabled && (part is not ArcanaDuel.App.Ui.PaperSpot || part.Focusable);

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
