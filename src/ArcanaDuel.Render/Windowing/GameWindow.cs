using System;
using System.Collections.Generic;

namespace ArcanaDuel.Render.Windowing;

/// <summary>
/// A window on the screen with an OpenGL context of its own, current on the thread that opened it.
/// The same game code runs in it on Windows (<see cref="Win32Window"/>, Win32 + WGL) and on Linux
/// (<see cref="Linux.X11Window"/>, X11 + GLX). Use it and dispose it on one thread.
/// </summary>
public interface IGameWindow : IDisposable
{
    /// <summary>The size of the drawing area in pixels (without the frame).</summary>
    int Width { get; }
    int Height { get; }

    /// <summary>False once the player closed the window.</summary>
    bool IsOpen { get; }

    /// <summary>What the window is made of, e.g. "X11 + GLX 1.4", for the check report.</summary>
    string Kind { get; }

    /// <summary>Everything that happened since the last call, oldest first, added to <paramref name="into"/>.</summary>
    void PollEvents(List<WindowEvent> into);

    /// <summary>The mouse can not be seen and stays where it is, while its moves go on being told: for turning a view with a button held down. Shown again, it is where it was.</summary>
    bool PointerHidden { get; set; }

    /// <summary>Show what was drawn (swap the buffers).</summary>
    void Present();
}

/// <summary>
/// What happened. <see cref="TextInput"/> and <see cref="MouseWheel"/> were added after the first seven kinds
/// (the first seven keep their values).
/// </summary>
public enum WindowEventKind
{
    Closed, Resized, KeyDown, KeyUp, MouseDown, MouseUp, MouseMove,
    /// <summary>A character was typed: see <see cref="WindowEvent.Char"/>.</summary>
    TextInput,
    /// <summary>The mouse wheel turned: see <see cref="WindowEvent.Wheel"/>; <c>X</c>, <c>Y</c> is the mouse place.</summary>
    MouseWheel,
}

/// <summary>The keys the game asks about; every other key is <see cref="Other"/>.</summary>
/// <remarks>Delete and Pause were added after the first ten (those keep their values). End is no key here yet (question AQ).</remarks>
public enum Key { Other, Escape, Enter, Space, Backspace, Tab, Left, Right, Up, Down, Delete, Pause, Shift, W, A, S, D, X, B, C, F, M, N, P, PageUp, PageDown, Home, F1, D1, D2, D3, D4, D5, D6 }

public enum MouseButton { None, Left, Middle, Right }

/// <summary>
/// One thing that happened to a window. <see cref="X"/>, <see cref="Y"/> are the mouse place in pixels from the
/// top left of the drawing area, or the new size for <see cref="WindowEventKind.Resized"/>; for
/// <see cref="WindowEventKind.MouseWheel"/> they are the mouse place too.
/// <para><see cref="Char"/> is the typed UTF-16 code unit of a <see cref="WindowEventKind.TextInput"/> (never a control
/// character: nothing below U+0020, no U+007F; a letter outside the BMP arrives as two events, high then low surrogate).
/// <see cref="Wheel"/> is the notches of a <see cref="WindowEventKind.MouseWheel"/>: positive up (away from the player),
/// negative down. <see cref="Shift"/> is whether Shift is held at a <see cref="WindowEventKind.MouseMove"/>.</para>
/// </summary>
public readonly record struct WindowEvent(
    WindowEventKind Kind, int X = 0, int Y = 0, Key Key = Key.Other, MouseButton Button = MouseButton.None,
    char Char = '\0', int Wheel = 0, bool Shift = false);

/// <summary>Opens the window of this system.</summary>
public static class GameWindow
{
    /// <summary>
    /// Open a window of <paramref name="width"/> x <paramref name="height"/> drawing pixels with its GL context current.
    /// Throws with a plain message when the system has no window or no usable OpenGL.
    /// </summary>
    public static IGameWindow Open(string title, int width, int height)
    {
        if (OperatingSystem.IsWindows()) return new Win32Window(title, width, height);
        if (OperatingSystem.IsLinux()) return new Linux.X11Window(title, width, height);
        throw new PlatformNotSupportedException("Wizard's Duel opens a window only on Windows and Linux.");
    }
}
