using ArcanaDuel.Art.Look;

namespace ArcanaDuel.App.Logic.Career;

public enum CareerKey { Left, Right, Up, Down, Use, Back }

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

    public void Key(CareerKey key, bool down)
    {
        if (!down) { _held.Remove(key); return; }
        if (_held.Add(key)) KeyPressed(key);
    }

    /// <summary>Lets go of all keys: the window lost them, or something was laid over the page.</summary>
    public void LetGo() => _held.Clear();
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
