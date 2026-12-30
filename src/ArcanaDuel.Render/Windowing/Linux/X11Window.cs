using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace ArcanaDuel.Render.Windowing.Linux;

/// <summary>
/// A window on a Linux desktop: X11 (also under Wayland, through XWayland) with an OpenGL core context by GLX.
/// Asks for GL 4.5 core and takes 3.3 core when the driver has no 4.5: the 2D game needs no more than 3.3.
/// </summary>
internal sealed unsafe class X11Window : IGameWindow
{
    private static readonly (int Major, int Minor)[] Versions = { (4, 5), (3, 3) };

    private nint _display;
    private nuint _window;
    private nuint _colormap;
    private nint _context;
    private nuint _wmDeleteWindow;
    private bool _disposed;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool IsOpen { get; private set; } = true;
    public string Kind { get; }

    private HeldPointer? _held;           // in pixels of the window
    private (int X, int Y)? _back;        // where the pointer is shown again
    private nuint _noCursor;

    public bool PointerHidden
    {
        get => _held is not null;
        set
        {
            if (value == PointerHidden) return;
            if (value)
            {
                var (x, y) = Pointer();
                _held = new HeldPointer(x, y);
                X11.XDefineCursor(_display, _window, NoCursor());
                return;
            }
            _back = _held!.At;
            _held = null;
            X11.XWarpPointer(_display, 0, _window, 0, 0, 0, 0, _back.Value.X, _back.Value.Y);
            X11.XUndefineCursor(_display, _window);
        }
    }

    private (int X, int Y) Pointer()
    {
        nuint root, child;
        int rootX, rootY, x, y;
        uint mask;
        X11.XQueryPointer(_display, _window, &root, &child, &rootX, &rootY, &x, &y, &mask);
        return (x, y);
    }

    /// <summary>A cursor of one dot that is not drawn.</summary>
    private nuint NoCursor()
    {
        if (_noCursor != 0) return _noCursor;
        byte none = 0;
        byte* colour = stackalloc byte[16];
        new Span<byte>(colour, 16).Clear();
        nuint dot = X11.XCreateBitmapFromData(_display, _window, &none, 1, 1);
        _noCursor = X11.XCreatePixmapCursor(_display, dot, dot, colour, colour, 0, 0);
        X11.XFreePixmap(_display, dot);
        return _noCursor;
    }

    public X11Window(string title, int width, int height)
    {
        Width = width;
        Height = height;
        try
        {
            X11.XInitThreads();
            _display = X11.XOpenDisplay(null);
            if (_display == 0)
                throw new InvalidOperationException(
                    "Cannot open the X display. Start the game from the desktop (DISPLAY must be set; on Wayland, XWayland must be on).");

            int glxMajor, glxMinor;
            if (Glx.glXQueryVersion(_display, &glxMajor, &glxMinor) == 0 || glxMajor < 1 || (glxMajor == 1 && glxMinor < 3))
                throw new InvalidOperationException($"GLX 1.3 or newer is needed; this system has {glxMajor}.{glxMinor}.");
            Kind = $"X11 + GLX {glxMajor}.{glxMinor}";

            int screen = X11.XDefaultScreen(_display);
            nuint root = X11.XRootWindow(_display, screen);
            nint config = ChooseConfig(screen);

            X11.XVisualInfo* visual = Glx.glXGetVisualFromFBConfig(_display, config);
            if (visual == null) throw new InvalidOperationException("GLX found no X visual for the chosen frame buffer.");
            try
            {
                _colormap = X11.XCreateColormap(_display, root, visual->visual, X11.AllocNone);
                var attributes = new X11.XSetWindowAttributes
                {
                    colormap = _colormap,
                    background_pixel = 0,
                    border_pixel = 0,
                    event_mask = X11.KeyPressMask | X11.KeyReleaseMask | X11.ButtonPressMask | X11.ButtonReleaseMask
                        | X11.PointerMotionMask | X11.ExposureMask | X11.StructureNotifyMask,
                };
                _window = X11.XCreateWindow(_display, root, 0, 0, (uint)width, (uint)height, 0,
                    visual->depth, X11.InputOutput, visual->visual,
                    X11.CWBackPixel | X11.CWBorderPixel | X11.CWColormap | X11.CWEventMask, &attributes);
            }
            finally { X11.XFree(visual); }
            if (_window == 0) throw new InvalidOperationException("XCreateWindow failed.");

            fixed (byte* name = Utf8(title)) X11.XStoreName(_display, _window, name);
            fixed (byte* atom = Utf8("WM_DELETE_WINDOW")) _wmDeleteWindow = X11.XInternAtom(_display, atom, 0);
            nuint protocol = _wmDeleteWindow;
            X11.XSetWMProtocols(_display, _window, &protocol, 1);
            X11.XkbSetDetectableAutoRepeat(_display, 1, null);       // walking with a key held down
            X11.XMapWindow(_display, _window);

            _context = CreateContext(config);
            if (Glx.glXMakeCurrent(_display, _window, _context) == 0)
                throw new InvalidOperationException("glXMakeCurrent failed.");

            NativeLibrary.TryLoad(Glx.Lib, out nint libGl);
            Gl.Gl.Load(name =>
            {
                nint p = Glx.GetProc(name);
                if (p == 0 && libGl != 0) NativeLibrary.TryGetExport(libGl, name, out p);
                return p;
            });

            TurnOnVSync(screen);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private nint ChooseConfig(int screen)
    {
        int* attributes = stackalloc int[]
        {
            Glx.GLX_X_RENDERABLE, Glx.True,
            Glx.GLX_DRAWABLE_TYPE, Glx.GLX_WINDOW_BIT,
            Glx.GLX_RENDER_TYPE, Glx.GLX_RGBA_BIT,
            Glx.GLX_X_VISUAL_TYPE, Glx.GLX_TRUE_COLOR,
            Glx.GLX_RED_SIZE, 8, Glx.GLX_GREEN_SIZE, 8, Glx.GLX_BLUE_SIZE, 8, Glx.GLX_ALPHA_SIZE, 8,
            Glx.GLX_DEPTH_SIZE, 24, Glx.GLX_STENCIL_SIZE, 8,
            Glx.GLX_DOUBLEBUFFER, Glx.True,
            Glx.None,
        };
        int count;
        nint* configs = Glx.glXChooseFBConfig(_display, screen, attributes, &count);
        if (configs == null || count == 0)
            throw new InvalidOperationException("GLX has no frame buffer with 8-bit colour, depth, stencil and double buffering.");
        nint first = configs[0]; // the configs live on after the list is freed
        X11.XFree(configs);
        return first;
    }

    /// <summary>
    /// GL 4.5 core, else 3.3 core. A version the driver lacks is an X error, which by default ends the program:
    /// an error handler of ours catches it while we ask.
    /// </summary>
    private nint CreateContext(nint config)
    {
        nint createPtr = Glx.GetProc("glXCreateContextAttribsARB");
        if (createPtr == 0)
            throw new InvalidOperationException("The OpenGL driver has no glXCreateContextAttribsARB (GLX_ARB_create_context).");
        var create = (delegate* unmanaged<nint, nint, nint, int, int*, nint>)createPtr;

        int* attributes = stackalloc int[]
        {
            Glx.GLX_CONTEXT_MAJOR_VERSION_ARB, 0,
            Glx.GLX_CONTEXT_MINOR_VERSION_ARB, 0,
            Glx.GLX_CONTEXT_PROFILE_MASK_ARB, Glx.GLX_CONTEXT_CORE_PROFILE_BIT_ARB,
            Glx.GLX_CONTEXT_FLAGS_ARB, Glx.GLX_CONTEXT_FORWARD_COMPATIBLE_BIT_ARB,
            Glx.None,
        };
        nint before = X11.XSetErrorHandler((nint)(delegate* unmanaged<nint, X11.XErrorEvent*, int>)&OnXError);
        try
        {
            foreach (var (major, minor) in Versions)
            {
                attributes[1] = major;
                attributes[3] = minor;
                _lastXError = 0;
                nint context = create(_display, config, 0, Glx.True, attributes);
                X11.XSync(_display, 0);
                if (context != 0 && _lastXError == 0) return context;
                if (context != 0) Glx.glXDestroyContext(_display, context);
            }
        }
        finally { X11.XSetErrorHandler(before); }
        throw new InvalidOperationException("The OpenGL driver gives neither a 4.5 nor a 3.3 core context. OpenGL 3.3 is needed.");
    }

    [ThreadStatic] private static int _lastXError;

    [UnmanagedCallersOnly]
    private static int OnXError(nint display, X11.XErrorEvent* error)
    {
        _lastXError = error->error_code == 0 ? -1 : error->error_code;
        return 0;
    }

    /// <summary>Wait for the screen at each swap when the driver offers it; the game also keeps its own pace.</summary>
    private void TurnOnVSync(int screen)
    {
        byte* extensions = Glx.glXQueryExtensionsString(_display, screen);
        string names = extensions == null ? "" : Marshal.PtrToStringUTF8((nint)extensions) ?? "";
        if (names.Contains("GLX_EXT_swap_control", StringComparison.Ordinal))
        {
            var swapInterval = (delegate* unmanaged<nint, nuint, int, void>)Glx.GetProc("glXSwapIntervalEXT");
            if (swapInterval != null) swapInterval(_display, _window, 1);
        }
        else if (names.Contains("GLX_MESA_swap_control", StringComparison.Ordinal))
        {
            var swapInterval = (delegate* unmanaged<uint, int>)Glx.GetProc("glXSwapIntervalMESA");
            if (swapInterval != null) swapInterval(1);
        }
    }

    public void PollEvents(List<WindowEvent> into)
    {
        X11.XEvent ev;
        while (X11.XPending(_display) > 0)
        {
            X11.XNextEvent(_display, &ev);
            switch (ev.type)
            {
                case X11.ClientMessage when (nuint)ev.clientData0 == _wmDeleteWindow:
                case X11.DestroyNotify:
                    if (IsOpen) into.Add(new WindowEvent(WindowEventKind.Closed));
                    IsOpen = false;
                    break;
                case X11.ConfigureNotify:
                    if (ev.configureWidth != Width || ev.configureHeight != Height)
                    {
                        Width = ev.configureWidth;
                        Height = ev.configureHeight;
                        into.Add(new WindowEvent(WindowEventKind.Resized, Width, Height));
                    }
                    break;
                case X11.KeyPress:
                case X11.KeyRelease:
                    var kind = ev.type == X11.KeyPress ? WindowEventKind.KeyDown : WindowEventKind.KeyUp;
                    into.Add(new WindowEvent(kind, Key: KeyOf(X11.XLookupKeysym(&ev, 0))));
                    if (ev.type == X11.KeyPress) AddText(&ev, into);
                    break;
                case X11.ButtonPress:
                case X11.ButtonRelease:
                    var button = ev.button switch { 1 => MouseButton.Left, 2 => MouseButton.Middle, 3 => MouseButton.Right, _ => MouseButton.None };
                    if (button == MouseButton.None)
                    {
                        // 4 and 5 are the wheel: one notch on the press (up = 4), nothing on the release.
                        if (ev.type == X11.ButtonPress && (ev.button == 4 || ev.button == 5))
                            into.Add(new WindowEvent(WindowEventKind.MouseWheel, ev.x, ev.y, Wheel: ev.button == 4 ? 1 : -1));
                        break;
                    }
                    into.Add(new WindowEvent(ev.type == X11.ButtonPress ? WindowEventKind.MouseDown : WindowEventKind.MouseUp,
                        ev.x, ev.y, Button: button));
                    break;
                case X11.MotionNotify when _held is not null: break;           // told once in every look, below
                case X11.MotionNotify:
                    into.Add(new WindowEvent(WindowEventKind.MouseMove, ev.x, ev.y, Shift: (ev.state & 1) != 0));
                    break;
            }
        }
        if (_back is { } back) { into.Add(new WindowEvent(WindowEventKind.MouseMove, back.X, back.Y)); _back = null; }
        if (_held is not { } held) return;
        var (x, y) = Pointer();
        if (held.Moved(x, y) is not { } to) return;
        into.Add(new WindowEvent(WindowEventKind.MouseMove, to.X, to.Y));
        X11.XWarpPointer(_display, 0, _window, 0, 0, 0, 0, held.At.X, held.At.Y);
    }

    /// <summary>
    /// The text of a key press as TextInput events. <c>XLookupString</c> (no input method, so no IME or dead-key
    /// compose: deferred) gives plain ASCII for the ASCII keys, which is what Phase A needs. Its bytes are read as UTF-8
    /// when they are valid UTF-8 and as Latin-1 otherwise, so ASCII is the same either way. Control characters
    /// (below space, DEL, the C1 range) are left out, as on Windows.
    /// </summary>
    private static void AddText(X11.XEvent* keyEvent, List<WindowEvent> into)
    {
        byte* buffer = stackalloc byte[32];
        int count = X11.XLookupString(keyEvent, buffer, 32, null, null);
        if (count <= 0) return;
        if (count > 32) count = 32;

        var bytes = new ReadOnlySpan<byte>(buffer, count);
        string text = System.Text.Unicode.Utf8.IsValid(bytes) ? Encoding.UTF8.GetString(bytes) : Encoding.Latin1.GetString(bytes);
        foreach (char c in text)
            if (c >= 0x20 && c != 0x7F && (c < 0x80 || c > 0x9F))
                into.Add(new WindowEvent(WindowEventKind.TextInput, Char: c));
    }

    public void Present() => Glx.glXSwapBuffers(_display, _window);

    private static Key KeyOf(nuint keysym) => keysym switch
    {
        X11.XK_Escape => Key.Escape,
        X11.XK_Return or X11.XK_KP_Enter => Key.Enter,
        X11.XK_space => Key.Space,
        X11.XK_BackSpace => Key.Backspace,
        X11.XK_Tab => Key.Tab,
        X11.XK_Left => Key.Left,
        X11.XK_Up => Key.Up,
        X11.XK_Right => Key.Right,
        X11.XK_Down => Key.Down,
        X11.XK_Delete or X11.XK_KP_Delete => Key.Delete,
        X11.XK_Pause => Key.Pause,
        X11.XK_Shift_L or X11.XK_Shift_R => Key.Shift,
        0x77 or 0x57 => Key.W, 0x61 or 0x41 => Key.A, 0x73 or 0x53 => Key.S, 0x64 or 0x44 => Key.D,      // the letters of walking, small and capital
        0x78 or 0x58 => Key.X, 0x62 or 0x42 => Key.B, 0x63 or 0x43 => Key.C, 0x66 or 0x46 => Key.F, 0x6D or 0x4D => Key.M, 0x6E or 0x4E => Key.N, 0x70 or 0x50 => Key.P,
        0xff55 or 0xff9a => Key.PageUp, 0xff56 or 0xff9b => Key.PageDown, 0xff50 or 0xff95 => Key.Home,      // the second ones on the block of numbers
        X11.XK_F1 => Key.F1,      // the settings
        >= 0x31 and <= 0x36 => Key.D1 + (int)(keysym - 0x31),      // the cards of a hand in Monster Lanes
        _ => Key.Other,
    };

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + "\0");

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        IsOpen = false;
        if (_display == 0) return;

        if (_context != 0)
        {
            Glx.glXMakeCurrent(_display, 0, 0);
            Glx.glXDestroyContext(_display, _context);
            _context = 0;
        }
        if (_noCursor != 0) { X11.XFreeCursor(_display, _noCursor); _noCursor = 0; }
        if (_window != 0) { X11.XDestroyWindow(_display, _window); _window = 0; }
        if (_colormap != 0) { X11.XFreeColormap(_display, _colormap); _colormap = 0; }
        X11.XCloseDisplay(_display);
        _display = 0;
    }
}
