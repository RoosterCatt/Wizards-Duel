using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Shared base of the input event args: a <see cref="Handled"/> flag that stops the toolkit routing the event further.</summary>
public abstract class RoutedEventArgs
{
    /// <summary>Set true to say the event was dealt with (routing stops).</summary>
    public bool Handled { get; set; }
}

/// <summary>A mouse move/enter/leave, as WPF <c>MouseEventArgs</c>: the mouse position in the element's root coordinates.</summary>
public class MouseEventArgs : RoutedEventArgs
{
    public Point Position { get; }
    public MouseEventArgs(Point position) => Position = position;
}

/// <summary>A mouse button press/release, as WPF <c>MouseButtonEventArgs</c>.</summary>
public sealed class MouseButtonEventArgs : MouseEventArgs
{
    public MouseButton Button { get; }
    public MouseButtonEventArgs(Point position, MouseButton button) : base(position) => Button = button;
}

/// <summary>A mouse-wheel turn, as WPF <c>MouseWheelEventArgs</c>: <see cref="Delta"/> notches (+ up, - down).</summary>
public sealed class MouseWheelEventArgs : MouseEventArgs
{
    public int Delta { get; }
    public MouseWheelEventArgs(Point position, int delta) : base(position) => Delta = delta;
}

/// <summary>A key press, as WPF <c>KeyEventArgs</c>.</summary>
public sealed class KeyEventArgs : RoutedEventArgs
{
    public Key Key { get; }
    public KeyEventArgs(Key key) => Key = key;
}

/// <summary>A typed character, as WPF <c>TextCompositionEventArgs</c>: one UTF-16 code unit (never a control character).</summary>
public sealed class TextInputEventArgs : RoutedEventArgs
{
    public char Char { get; }
    public TextInputEventArgs(char c) => Char = c;
}
