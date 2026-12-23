using System;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A page of career mode in the window: it draws itself on every frame and gets the mouse and the keys. All of the page is in <see cref="CareerPage"/>.</summary>
internal sealed class CareerView : Element
{
    private readonly DispatcherTimer timer = new();
    private bool started;

    public CareerView(CareerPage page)
    {
        Page = page;
        Focusable = true;
        timer.Tick += () => Page.Tick(timer.Interval.TotalSeconds);
    }

    public CareerPage Page { get; }

    /// <summary>The page is left: time stands still.</summary>
    public void Stop() { timer.Stop(); Page.LetGo(); }

    public override void OnRender(DrawingContext dc)
    {
        if (OwnerHost is { } host && (!started || !timer.IsEnabled)) { host.Run(timer); started = true; }
        Page.Paint(new LookBoard(dc, RenderBounds), RenderBounds.Width, RenderBounds.Height);
    }

    public override void OnMouseMove(MouseEventArgs e) => Page.Move(e.Position.X - RenderBounds.X, e.Position.Y - RenderBounds.Y);
    public override void OnMouseLeave(MouseEventArgs e) => Page.Move(-1, -1);

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left) return;
        Focus();
        Page.Press(e.Position.X - RenderBounds.X, e.Position.Y - RenderBounds.Y);
        e.Handled = true;
    }

    public override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left) return;
        Page.Release(e.Position.X - RenderBounds.X, e.Position.Y - RenderBounds.Y);
        e.Handled = true;
    }

    public override void OnMouseWheel(MouseWheelEventArgs e) => Page.Wheel(Math.Sign(e.Delta));

    private static CareerKey? KeyOf(Key key) => key switch
    {
        Key.Left or Key.A => CareerKey.Left, Key.Right or Key.D => CareerKey.Right, Key.Up or Key.W => CareerKey.Up, Key.Down or Key.S => CareerKey.Down, Key.Enter or Key.Space => CareerKey.Use, Key.Escape => CareerKey.Back, _ => null,
    };

    public override void OnKeyDown(KeyEventArgs e)
    {
        if (KeyOf(e.Key) is not { } key) return;
        Page.Key(key, true);
        e.Handled = true;
    }

    public override void OnKeyUp(KeyEventArgs e)
    {
        if (KeyOf(e.Key) is { } key) Page.Key(key, false);
    }

    public override void OnLostFocus() => Page.LetGo();
}
