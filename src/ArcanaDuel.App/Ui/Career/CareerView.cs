using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic.Career;

namespace ArcanaDuel.App.Ui;

/// <summary>A page of career mode in the window: it draws itself on every frame and gets the mouse and the keys. All of the page is in <see cref="CareerPage"/>.</summary>
internal sealed class CareerView : FrameworkElement
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _last;

    public CareerView(CareerPage page)
    {
        Page = page;
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        Loaded += (_, _) => { CompositionTarget.Rendering += Frame; _last = _clock.Elapsed.TotalSeconds; Focus(); };
        Unloaded += (_, _) => { CompositionTarget.Rendering -= Frame; Page.LetGo(); };
    }

    public CareerPage Page { get; }

    private void Frame(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds, gone = now - _last;
        if (gone < .001) return;                // WPF says some frames twice
        _last = now;
        if (Page.Tick(Math.Min(.1, gone))) InvalidateVisual();
        Cursor = Page.OnSomething ? Cursors.Hand : null;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Black, null, new Rect(RenderSize));
        Page.Paint(new LookBoard(dc, this) { Moves = true }, ActualWidth, ActualHeight);
    }

    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    protected override void OnMouseMove(MouseEventArgs e) => Page.Move(e.GetPosition(this).X, e.GetPosition(this).Y);
    protected override void OnMouseLeave(MouseEventArgs e) => Page.Move(-1, -1);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        CaptureMouse();
        Page.Press(e.GetPosition(this).X, e.GetPosition(this).Y);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ReleaseMouseCapture();
        Page.Release(e.GetPosition(this).X, e.GetPosition(this).Y);
        e.Handled = true;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e) => Page.Wheel(Math.Sign(e.Delta));

    internal static CareerKey? KeyOf(Key key) => key switch
    {
        Key.Left or Key.A => CareerKey.Left, Key.Right or Key.D => CareerKey.Right, Key.Up or Key.W => CareerKey.Up, Key.Down or Key.S => CareerKey.Down, Key.X or Key.Enter or Key.Space => CareerKey.Use, Key.Escape => CareerKey.Back,
        // As in the game they know: P the spells, C the numbers, B the backpack, N or M the map, F the friends.
        Key.N or Key.M => CareerKey.Map, Key.F => CareerKey.Friends, Key.P => CareerKey.Spells, Key.C => CareerKey.Stats, Key.B => CareerKey.Bag,
        Key.PageDown => CareerKey.Mark, Key.PageUp => CareerKey.Recall, Key.Home => CareerKey.Home, _ => null,
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (KeyOf(e.Key) is not { } key) return;
        Page.Key(key, true);
        e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (KeyOf(e.Key) is { } key) Page.Key(key, false);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => Page.LetGo();
}
