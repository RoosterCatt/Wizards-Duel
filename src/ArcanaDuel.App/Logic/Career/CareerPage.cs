using ArcanaDuel.Art.Look;

namespace ArcanaDuel.App.Logic.Career;

public enum CareerKey { Left, Right, Up, Down, Use, Back, Map, Friends, Spells, Stats, Bag, Mark, Recall, Home }

/// <summary>A page of career mode without its window: the window gives it a board to draw on, the mouse, the keys and the time. The same class runs in both versions.</summary>
internal abstract class CareerPage
{
    private readonly HashSet<CareerKey> _held = new();
    private Hot? _pressed;

    public CareerKit Kit { get; } = new();

    /// <summary>One step of time. Gives true when it has to be drawn again.</summary>
    public virtual bool Tick(double seconds)
    {
        Kit.Time += seconds;
        return true;
    }

    public void Paint(IWideBoard on, double width, double height)
    {
        if (width < 2 || height < 2) return;
        Kit.Fit(width, height);
        Kit.Begin(on);
        on.Push(0, 0, Kit.Scale);
        Draw();
        on.Pop();
        Kit.End();
    }

    protected abstract void Draw();

    /// <summary>What the mouse is over can be clicked (for the hand of the pointer).</summary>
    public bool OnSomething => Kit.Over is not null;

    public void Move(double x, double y) => (Kit.MouseX, Kit.MouseY) = (x / Kit.Scale, y / Kit.Scale);

    public void Press(double x, double y)
    {
        Move(x, y);
        Kit.Down = true;
        _pressed = Kit.Over;
        if (_pressed is null) PressedNothing(Kit.MouseX, Kit.MouseY);
    }

    public void Release(double x, double y)
    {
        Move(x, y);
        Kit.Down = false;
        var was = _pressed;
        _pressed = null;
        if (was is not null && Kit.Over?.Id == was.Id) Kit.Over!.Click();
    }

    /// <summary>The ground was clicked.</summary>
    protected virtual void PressedNothing(double x, double y) { }

    public virtual void Wheel(int notches) { }

    /// <summary>The mouse was moved with its right button down, in units of the page.</summary>
    public virtual void Drag(double right, double down) { }

    /// <summary>The left button went down on the place itself or on somebody in it, not on a board or a sheet, and is still down.</summary>
    public bool OnGround => Kit.Down && (_pressed is null || _pressed.Id.StartsWith("Spot_", StringComparison.Ordinal));
    /// <summary>What went down as a click became something else: letting go does nothing.</summary>
    public void NoClick() => _pressed = null;
    /// <summary>The mouse was moved with the left button down on the ground, in units of the page. True when the view turned.</summary>
    public virtual bool Orbit(double right, double down) => false;
    public virtual bool Orbiting { set { } }
    /// <summary>Both buttons of the mouse are down: the wizard runs forward (user, 2026-12-27).</summary>
    public bool BothDown { get; set; }

    public void Key(CareerKey key, bool down)
    {
        if (!down) { _held.Remove(key); return; }
        if (_held.Add(key)) KeyPressed(key);
    }

    /// <summary>Lets go of all keys: the window lost them, or something was laid over the page.</summary>
    public void LetGo()
    {
        _held.Clear();
        BothDown = false;
    }
    protected bool Holds(CareerKey key) => _held.Contains(key);
    protected virtual void KeyPressed(CareerKey key) { }

    /// <summary>Clicks something by its name; for the tests and the pictures. False when it is not there.</summary>
    internal bool Click(string id)
    {
        if (Kit.Hots.LastOrDefault(h => h.Id == id) is not { } hot) return false;
        hot.Click();
        return true;
    }
}
