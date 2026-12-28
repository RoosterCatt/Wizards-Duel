using System;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A page of career mode in the window: it draws itself on every frame and gets the mouse and the keys. All of the page is in <see cref="CareerPage"/>.</summary>
internal sealed class CareerView : Element
{
    private readonly DispatcherTimer timer = new() { EveryFrame = true };
    private bool started;

    public CareerView(CareerPage page)
    {
        Page = page;
        Focusable = true;
        // The window's clock goes on for a page that was left. Two pages would walk the same wizard, one with no key down: that made it slow after every fight.
        timer.Tick += () => { if (IsShown()) Page.Tick(timer.Step); else Stop(); };
    }

    public CareerPage Page { get; }

    /// <summary>Whether this page is the one on the screen.</summary>
    private bool IsShown()
    {
        if (OwnerHost?.Root is not { } root) return false;
        Element top = this;
        while (top.Parent is { } up) top = up;
        return ReferenceEquals(top, root);
    }

    /// <summary>The page is left: time stands still.</summary>
    public void Stop() { timer.Stop(); Page.LetGo(); Turning(null); Orbiting(null); left = false; }

    public override void OnRender(DrawingContext dc)
    {
        if (OwnerHost is { } host && (!started || !timer.IsEnabled)) { host.Run(timer); started = true; }
        Page.Paint(new LookBoard(dc, RenderBounds), RenderBounds.Width, RenderBounds.Height);
    }

    private Point? drag;                // where the mouse was, with its right button down

    public override void OnMouseMove(MouseEventArgs e)
    {
        if (drag is { } was)
        {
            Page.Drag((e.Position.X - was.X) / Page.Kit.Scale, (e.Position.Y - was.Y) / Page.Kit.Scale);
            drag = e.Position;
        }
        else if (orbit is { } from)
        {
            // A click may shake a little; from there on the mouse is hidden and turns the view round the wizard.
            if (orbits || Math.Abs(e.Position.X - from.X) + Math.Abs(e.Position.Y - from.Y) > 5)
            {
                if (Page.Orbit((e.Position.X - from.X) / Page.Kit.Scale, (e.Position.Y - from.Y) / Page.Kit.Scale) && !orbits)
                {
                    orbits = true;
                    Page.NoClick();
                    if (OwnerHost is { } host && IsShown()) host.PointerHidden = true;
                }
                orbit = e.Position;
            }
        }
        Page.Move(e.Position.X - RenderBounds.X, e.Position.Y - RenderBounds.Y);
    }

    /// <summary>The right button goes down there, or up (null). While it turns the view the mouse is not to be seen.</summary>
    private void Turning(Point? at)
    {
        drag = at;
        if (OwnerHost is { } host && IsShown()) host.PointerHidden = at is not null && CareerWalk.Deep && Page is CareerWorld;
    }

    private Point? orbit;               // where the mouse was, with its left button down on the ground
    private bool orbits, left;

    /// <summary>The left button goes down there on the ground, or up (null).</summary>
    private void Orbiting(Point? at)
    {
        orbit = at;
        Page.Orbiting = at is not null;
        if (at is null && orbits && OwnerHost is { } host && IsShown()) host.PointerHidden = drag is not null;
        orbits = false;
    }

    public override void OnMouseLeave(MouseEventArgs e) => Page.Move(-1, -1);

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button == MouseButton.Right)
        {
            bool both = left && orbit is not null;
            if (both) Orbiting(null);
            Turning(e.Position);
            Page.BothDown = both && CareerWalk.Deep;
            e.Handled = true;
        }
        if (e.Button != MouseButton.Left) return;
        left = true;
        Focus();
        // With the right button down the mouse is hidden and turns the wizard: the left one makes it run, it clicks on nothing.
        if (drag is not null && CareerWalk.Deep && Page is CareerWorld) { Page.BothDown = true; e.Handled = true; return; }
        Page.Press(e.Position.X - RenderBounds.X, e.Position.Y - RenderBounds.Y);
        if (Page.OnGround) Orbiting(e.Position);
        e.Handled = true;
    }

    public override void OnMouseUp(MouseButtonEventArgs e)
    {
        bool ran = Page.BothDown;
        if (e.Button is MouseButton.Right or MouseButton.Left) Page.BothDown = false;
        if (e.Button == MouseButton.Right) { Turning(null); e.Handled = true; }
        if (e.Button != MouseButton.Left) return;
        left = false;
        if (ran) { Page.NoClick(); e.Handled = true; }
        Orbiting(null);
        Page.Release(e.Position.X - RenderBounds.X, e.Position.Y - RenderBounds.Y);
        e.Handled = true;
    }

    public override void OnMouseWheel(MouseWheelEventArgs e) => Page.Wheel(Math.Sign(e.Delta));

    internal static CareerKey? KeyOf(Key key) => key switch
    {
        Key.Left or Key.A => CareerKey.Left, Key.Right or Key.D => CareerKey.Right, Key.Up or Key.W => CareerKey.Up, Key.Down or Key.S => CareerKey.Down, Key.X or Key.Enter or Key.Space => CareerKey.Use, Key.Escape => CareerKey.Back,
        // As in the game they know: P the spells, C the numbers, B the backpack, N or M the map, F the friends.
        Key.N or Key.M => CareerKey.Map, Key.F => CareerKey.Friends, Key.P => CareerKey.Spells, Key.C => CareerKey.Stats, Key.B => CareerKey.Bag,
        Key.PageDown => CareerKey.Mark, Key.PageUp => CareerKey.Recall, Key.Home => CareerKey.Home, _ => null,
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
