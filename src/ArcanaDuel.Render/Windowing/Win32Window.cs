using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ArcanaDuel.Render.Windowing;

/// <summary>
/// A visible Win32 window with a 4.5 core GL context, or 3.3 on an older card (made as in <see cref="GlContext"/>).
/// Lets the GL 2D game run and be tried on Windows; Linux has <see cref="Linux.X11Window"/>.
/// </summary>
internal sealed unsafe class Win32Window : IGameWindow
{
    private const string ClassName = "ArcanaDuelGameWindow";
    private static readonly object ClassLock = new();
    private static bool _classRegistered;

    // Messages arrive through one static window procedure; it finds the window by its handle.
    private static readonly Dictionary<nint, Win32Window> Open = new();

    private nint _hwnd;
    private nint _hdc;
    private nint _hglrc;
    private readonly List<WindowEvent> _pending = new();
    private bool _disposed;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool IsOpen { get; private set; } = true;
    public string Kind => "Win32 + WGL";

    private HeldPointer? _held;           // in pixels of the screen
    public bool PointerHidden
    {
        get => _held is not null;
        set
        {
            if (value == PointerHidden) return;
            if (value)
            {
                Win32.GetCursorPos(out var at);
                _held = new HeldPointer(at.x, at.y);
                Win32.SetCapture(_hwnd);                 // the button is heard wherever it is let go
                Win32.SetCursor(0);
                return;
            }
            var was = _held!.At;
            _held = null;
            Win32.SetCursorPos(was.X, was.Y);
            Win32.ReleaseCapture();
            Win32.SetCursor(Win32.LoadCursorW(0, Win32.IDC_ARROW));
            var here = new Win32.POINT { x = was.X, y = was.Y };
            Win32.ScreenToClient(_hwnd, ref here);
            _pending.Add(new WindowEvent(WindowEventKind.MouseMove, here.x, here.y));
        }
    }

    public Win32Window(string title, int width, int height)
    {
        EnsureClassRegistered();

        var rect = new Win32.RECT { left = 0, top = 0, right = width, bottom = height };
        Win32.AdjustWindowRect(ref rect, Win32.WS_OVERLAPPEDWINDOW, false);

        nint hInstance = Win32.GetModuleHandleW(0);
        _hwnd = Win32.CreateWindowExW(
            0, ClassName, title, Win32.WS_OVERLAPPEDWINDOW,
            Win32.CW_USEDEFAULT, Win32.CW_USEDEFAULT, rect.right - rect.left, rect.bottom - rect.top,
            0, 0, hInstance, 0);
        if (_hwnd == 0)
            throw new InvalidOperationException($"CreateWindowExW failed (Win32 error {Marshal.GetLastWin32Error()}).");
        lock (Open) Open[_hwnd] = this;

        _hdc = Win32.GetDC(_hwnd);
        if (_hdc == 0)
            throw new InvalidOperationException("GetDC returned null for the game window.");

        GlContext.SetBasicPixelFormat(_hdc);
        _hglrc = GlContext.CreateCoreContext(_hdc, debug: false);

        nint opengl32 = Win32.LoadLibraryW("opengl32.dll");
        if (opengl32 == 0)
            throw new InvalidOperationException("LoadLibraryW(opengl32.dll) failed.");
        Gl.Gl.Load(name => GlContext.ResolveEntryPoint(opengl32, name));

        Win32.ShowWindow(_hwnd, Win32.SW_SHOW);
        Win32.GetClientRect(_hwnd, out var client);
        Width = client.right - client.left;
        Height = client.bottom - client.top;
    }

    public void PollEvents(List<WindowEvent> into)
    {
        while (Win32.PeekMessageW(out var msg, 0, 0, 0, Win32.PM_REMOVE))
        {
            Win32.TranslateMessage(in msg);
            Win32.DispatchMessageW(in msg);
        }
        if (_held is { } held && Win32.GetCursorPos(out var now) && held.Moved(now.x, now.y) is { } to)
        {
            var at = new Win32.POINT { x = to.X, y = to.Y };
            Win32.ScreenToClient(_hwnd, ref at);
            _pending.Add(new WindowEvent(WindowEventKind.MouseMove, at.x, at.y));
            Win32.SetCursorPos(held.At.X, held.At.Y);
        }
        into.AddRange(_pending);
        _pending.Clear();
    }

    public void Present() => Win32.SwapBuffers(_hdc);

    private nint Handle(uint msg, nint wParam, nint lParam)
    {
        int lo = (short)(lParam & 0xFFFF), hi = (short)((lParam >> 16) & 0xFFFF);
        switch (msg)
        {
            case Win32.WM_CLOSE:
                IsOpen = false;
                _pending.Add(new WindowEvent(WindowEventKind.Closed));
                return 0; // Dispose destroys the window.
            case Win32.WM_ERASEBKGND:
                return 1; // GL paints all of it.
            case Win32.WM_SIZE:
                Width = lo & 0xFFFF; Height = hi & 0xFFFF;
                _pending.Add(new WindowEvent(WindowEventKind.Resized, Width, Height));
                return 0;
            case Win32.WM_KEYDOWN:
            case Win32.WM_KEYUP:
                var kind = msg == Win32.WM_KEYDOWN ? WindowEventKind.KeyDown : WindowEventKind.KeyUp;
                _pending.Add(new WindowEvent(kind, Key: KeyOf((int)wParam)));
                return 0;
            case Win32.WM_CHAR:
                // wParam is one UTF-16 code unit. Control characters (below space, and DEL) are skipped: Backspace,
                // Enter, Tab and Escape already arrive as KeyDown, and Ctrl+letter would only add noise.
                if (wParam == 0x16) foreach (char c in Clipboard.Typed()) _pending.Add(new WindowEvent(WindowEventKind.TextInput, Char: c));       // Ctrl+V types what was copied
                if (wParam >= 0x20 && wParam != 0x7F)
                    _pending.Add(new WindowEvent(WindowEventKind.TextInput, Char: (char)(wParam & 0xFFFF)));
                return 0;
            case Win32.WM_MOUSEWHEEL:
                // lParam is in SCREEN coordinates, unlike the other mouse messages.
                var point = new Win32.POINT { x = lo, y = hi };
                Win32.ScreenToClient(_hwnd, ref point);
                _pending.Add(new WindowEvent(WindowEventKind.MouseWheel, point.x, point.y, Wheel: WheelNotches(wParam)));
                return 0;
            case Win32.WM_KILLFOCUS when _held is not null:           // another window came to the front with the button down
                PointerHidden = false;
                _pending.Add(new WindowEvent(WindowEventKind.MouseUp, lo, hi, Button: MouseButton.Right));
                break;
            case Win32.WM_MOUSEMOVE when _held is not null: return 0;       // told once in every look, see PollEvents
            case Win32.WM_MOUSEMOVE:
                _pending.Add(new WindowEvent(WindowEventKind.MouseMove, lo, hi, Shift: (wParam & 0x4) != 0));
                return 0;
            case Win32.WM_LBUTTONDOWN: _pending.Add(new WindowEvent(WindowEventKind.MouseDown, lo, hi, Button: MouseButton.Left)); return 0;
            case Win32.WM_LBUTTONUP: _pending.Add(new WindowEvent(WindowEventKind.MouseUp, lo, hi, Button: MouseButton.Left)); return 0;
            case Win32.WM_RBUTTONDOWN: _pending.Add(new WindowEvent(WindowEventKind.MouseDown, lo, hi, Button: MouseButton.Right)); return 0;
            case Win32.WM_RBUTTONUP: _pending.Add(new WindowEvent(WindowEventKind.MouseUp, lo, hi, Button: MouseButton.Right)); return 0;
            case Win32.WM_MBUTTONDOWN: _pending.Add(new WindowEvent(WindowEventKind.MouseDown, lo, hi, Button: MouseButton.Middle)); return 0;
            case Win32.WM_MBUTTONUP: _pending.Add(new WindowEvent(WindowEventKind.MouseUp, lo, hi, Button: MouseButton.Middle)); return 0;
        }
        return Win32.DefWindowProcW(_hwnd, msg, wParam, lParam);
    }

    /// <summary>
    /// The notches of a WM_MOUSEWHEEL: the signed high word of <paramref name="wParam"/> over <see cref="Win32.WHEEL_DELTA"/>
    /// (positive up). A finer wheel (a delta below one notch, not 0) still counts as one notch in its direction.
    /// </summary>
    internal static int WheelNotches(nint wParam)
    {
        int delta = (short)((wParam >> 16) & 0xFFFF);
        int notches = delta / Win32.WHEEL_DELTA;
        return notches == 0 && delta != 0 ? Math.Sign(delta) : notches;
    }

    private static Key KeyOf(int vk) => vk switch
    {
        0x1B => Key.Escape,
        0x0D => Key.Enter,
        0x20 => Key.Space,
        0x08 => Key.Backspace,
        0x09 => Key.Tab,
        0x25 => Key.Left,
        0x26 => Key.Up,
        0x27 => Key.Right,
        0x28 => Key.Down,
        0x2E => Key.Delete,      // VK_DELETE
        0x13 => Key.Pause,       // VK_PAUSE
        0x10 => Key.Shift,       // VK_SHIFT, both
        0x57 => Key.W, 0x41 => Key.A, 0x53 => Key.S, 0x44 => Key.D,      // the letters of walking
        0x58 => Key.X, 0x42 => Key.B, 0x43 => Key.C, 0x46 => Key.F, 0x4D => Key.M, 0x4E => Key.N, 0x50 => Key.P,      // and of the books
        0x21 => Key.PageUp, 0x22 => Key.PageDown, 0x24 => Key.Home,
        0x70 => Key.F1,          // VK_F1: the settings
        >= 0x31 and <= 0x36 => Key.D1 + (vk - 0x31),          // the cards of a hand in Monster Lanes
        _ => Key.Other,
    };

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        Win32Window? window;
        lock (Open) Open.TryGetValue(hWnd, out window);
        return window is null ? Win32.DefWindowProcW(hWnd, msg, wParam, lParam) : window.Handle(msg, wParam, lParam);
    }

    private static void EnsureClassRegistered()
    {
        lock (ClassLock)
        {
            if (_classRegistered) return;

            // Lives as long as the process: the class is never unregistered.
            nint classNamePtr = Marshal.StringToHGlobalUni(ClassName);
            var wc = default(Win32.WNDCLASSEXW);
            wc.cbSize = (uint)Unsafe.SizeOf<Win32.WNDCLASSEXW>();
            wc.style = Win32.CS_OWNDC | Win32.CS_HREDRAW | Win32.CS_VREDRAW;
            wc.lpfnWndProc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&WndProc;
            wc.hInstance = Win32.GetModuleHandleW(0);
            wc.hCursor = Win32.LoadCursorW(0, Win32.IDC_ARROW);
            wc.lpszClassName = classNamePtr;

            if (Win32.RegisterClassExW(ref wc) == 0)
            {
                Marshal.FreeHGlobal(classNamePtr);
                throw new InvalidOperationException($"RegisterClassExW failed (Win32 error {Marshal.GetLastWin32Error()}).");
            }
            _classRegistered = true;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsOpen = false;

        Win32.wglMakeCurrent(0, 0);
        if (_hglrc != 0) { Win32.wglDeleteContext(_hglrc); _hglrc = 0; }
        if (_hdc != 0) { Win32.ReleaseDC(_hwnd, _hdc); _hdc = 0; }
        if (_hwnd != 0)
        {
            Win32.DestroyWindow(_hwnd);
            lock (Open) Open.Remove(_hwnd);
            _hwnd = 0;
        }
    }
}
