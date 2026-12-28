namespace ArcanaDuel.Render.Windowing;

/// <summary>
/// The mouse while it is hidden (<see cref="IGameWindow.PointerHidden"/>): the window puts it back to where it was hidden after every look, so it never reaches the edge of the screen,
/// and tells of a place that goes on without an end.
/// </summary>
internal sealed class HeldPointer(int x, int y)
{
    private int _x = x, _y = y;

    /// <summary>Where the pointer is kept.</summary>
    public (int X, int Y) At { get; } = (x, y);

    /// <summary>The pointer was found there: the place to tell, or null when it was not moved. The window puts it back to <see cref="At"/>.</summary>
    public (int X, int Y)? Moved(int toX, int toY)
    {
        if (toX == At.X && toY == At.Y) return null;
        return (_x += toX - At.X, _y += toY - At.Y);
    }
}
