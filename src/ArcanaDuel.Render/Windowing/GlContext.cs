using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Windowing;

/// <summary>
/// A hidden Win32 window plus an OpenGL 4.5 (or else 3.3) core context, made current on the
/// creating thread. Offscreen only: nothing is ever shown. Dispose on the same thread.
/// </summary>
/// <remarks>
/// Bootstrap: a GL context is needed before <c>wglGetProcAddress</c> returns anything,
/// so a legacy context is created first to obtain <c>wglCreateContextAttribsARB</c>,
/// then the real core context is created and the legacy one deleted.
/// </remarks>
public sealed unsafe class GlContext : IDisposable
{
    private const string ClassName = "ArcanaDuelHiddenGL";
    private static readonly object ClassLock = new();
    private static bool _classRegistered;

    private const int WGL_CONTEXT_MAJOR_VERSION_ARB = 0x2091;
    private const int WGL_CONTEXT_MINOR_VERSION_ARB = 0x2092;
    private const int WGL_CONTEXT_FLAGS_ARB = 0x2094;
    private const int WGL_CONTEXT_PROFILE_MASK_ARB = 0x9126;
    private const int WGL_CONTEXT_CORE_PROFILE_BIT_ARB = 0x00000001;
    private const int WGL_CONTEXT_DEBUG_BIT_ARB = 0x00000001;
    private const int WGL_CONTEXT_FORWARD_COMPATIBLE_BIT_ARB = 0x00000002;

    /// <summary>What is asked for, the best first. The 2D game and the walk of career mode need no more than 3.3 (their shaders are all 330); a laptop with an older card has no 4.5.</summary>
    private static readonly (int Major, int Minor)[] Versions = { (4, 5), (3, 3) };

    /// <summary>For trying it out: versions that are taken as missing on this thread. The variable WIZARDSDUEL_GL33 does the same for the whole program.</summary>
    [ThreadStatic] internal static Func<(int Major, int Minor), bool>? Lacks;
    private static readonly bool Only33 = Environment.GetEnvironmentVariable("WIZARDSDUEL_GL33") == "1";

    private nint _hwnd;
    private nint _hdc;
    private nint _hglrc;
    private nint _opengl32;
    private bool _disposed;

    public string VersionString { get; private set; } = "";
    public string RendererString { get; private set; } = "";

    public GlContext(bool debug = true)
    {
        EnsureClassRegistered();

        nint hInstance = Win32.GetModuleHandleW(0);
        _hwnd = Win32.CreateWindowExW(
            0, ClassName, "ArcanaDuel", Win32.WS_OVERLAPPEDWINDOW,
            0, 0, 16, 16, 0, 0, hInstance, 0);
        if (_hwnd == 0)
            throw new InvalidOperationException($"CreateWindowExW failed (Win32 error {Marshal.GetLastWin32Error()}).");

        _hdc = Win32.GetDC(_hwnd);
        if (_hdc == 0)
            throw new InvalidOperationException("GetDC returned null for the hidden window.");

        SetBasicPixelFormat(_hdc);
        _hglrc = CreateCoreContext(_hdc, debug);

        _opengl32 = Win32.LoadLibraryW("opengl32.dll");
        if (_opengl32 == 0)
            throw new InvalidOperationException("LoadLibraryW(opengl32.dll) failed.");

        nint opengl32 = _opengl32;
        Gl.Gl.Load(name => ResolveEntryPoint(opengl32, name));

        VersionString = Gl.Gl.GetStringValue(Gl.Gl.VERSION);
        RendererString = Gl.Gl.GetStringValue(Gl.Gl.RENDERER);
    }

    /// <summary>
    /// Make a 4.5 core context, or else a 3.3 one, on <paramref name="hdc"/> (whose pixel format is set) and make it current.
    /// A legacy context is made first, only to get <c>wglCreateContextAttribsARB</c>. Used by the hidden
    /// context here and by the visible <see cref="Win32Window"/>.
    /// </summary>
    internal static nint CreateCoreContext(nint hdc, bool debug)
    {
        nint legacy = Win32.wglCreateContext(hdc);
        if (legacy == 0)
            throw new InvalidOperationException($"wglCreateContext (legacy) failed (Win32 error {Marshal.GetLastWin32Error()}).");
        if (!Win32.wglMakeCurrent(hdc, legacy))
            throw new InvalidOperationException("wglMakeCurrent on the legacy context failed.");

        nint createAttribsPtr = Win32.wglGetProcAddress("wglCreateContextAttribsARB");
        string has = $"This computer has: {Said(Gl.Gl.RENDERER)}, OpenGL {Said(Gl.Gl.VERSION)}. A newer graphics driver from the maker of the card or the laptop may help.";
        if (createAttribsPtr == 0)
        {
            Win32.wglMakeCurrent(0, 0);
            Win32.wglDeleteContext(legacy);
            throw new InvalidOperationException("OpenGL 3.3 is needed, and the graphics driver gives no modern OpenGL at all (no wglCreateContextAttribsARB). " + has);
        }

        var createAttribs = (delegate* unmanaged[Stdcall]<nint, nint, int*, nint>)createAttribsPtr;

        int flags = WGL_CONTEXT_FORWARD_COMPATIBLE_BIT_ARB;
        if (debug) flags |= WGL_CONTEXT_DEBUG_BIT_ARB;

        int* attribs = stackalloc int[]
        {
            WGL_CONTEXT_MAJOR_VERSION_ARB, 0,
            WGL_CONTEXT_MINOR_VERSION_ARB, 0,
            WGL_CONTEXT_PROFILE_MASK_ARB, WGL_CONTEXT_CORE_PROFILE_BIT_ARB,
            WGL_CONTEXT_FLAGS_ARB, flags,
            0
        };

        nint hglrc = 0;
        foreach (var version in Versions)
        {
            if (Lacks?.Invoke(version) == true || Only33 && version.Major > 3) continue;
            (attribs[1], attribs[3]) = version;
            hglrc = createAttribs(hdc, 0, attribs);
            if (hglrc != 0) break;
        }
        Win32.wglMakeCurrent(0, 0);
        Win32.wglDeleteContext(legacy);

        if (hglrc == 0)
            throw new InvalidOperationException("OpenGL 3.3 is needed, and the graphics driver gives neither 4.5 nor 3.3. " + has);
        if (!Win32.wglMakeCurrent(hdc, hglrc))
            throw new InvalidOperationException("wglMakeCurrent on the core context failed.");
        return hglrc;
    }

    /// <summary>What the driver says about itself, before any function of it is loaded: glGetString is in opengl32.dll itself.</summary>
    private static string Said(uint what)
    {
        nint dll = Win32.LoadLibraryW("opengl32.dll"), get = dll == 0 ? 0 : Win32.GetProcAddress(dll, "glGetString");
        return get == 0 ? "?" : Marshal.PtrToStringAnsi(((delegate* unmanaged[Stdcall]<uint, nint>)get)(what)) ?? "?";
    }

    /// <summary>
    /// Resolve a GL entry point: wglGetProcAddress first (4.x names), falling back to
    /// GetProcAddress on opengl32.dll for the GL 1.1 names the driver does not export via WGL.
    /// </summary>
    internal static nint ResolveEntryPoint(nint opengl32, string name)
    {
        nint p = Win32.wglGetProcAddress(name);
        // wglGetProcAddress returns 0 or a few sentinel values for unsupported names.
        if (p == 0 || p == 1 || p == 2 || p == 3 || p == -1)
            p = Win32.GetProcAddress(opengl32, name);
        return p;
    }

    internal static void SetBasicPixelFormat(nint hdc)
    {
        var pfd = default(Win32.PIXELFORMATDESCRIPTOR);
        pfd.nSize = (ushort)Unsafe.SizeOf<Win32.PIXELFORMATDESCRIPTOR>();
        pfd.nVersion = 1;
        pfd.dwFlags = Win32.PFD_DRAW_TO_WINDOW | Win32.PFD_SUPPORT_OPENGL | Win32.PFD_DOUBLEBUFFER;
        pfd.iPixelType = Win32.PFD_TYPE_RGBA;
        pfd.cColorBits = 32;
        pfd.cDepthBits = 24;
        pfd.cStencilBits = 8;
        pfd.iLayerType = unchecked((byte)Win32.PFD_MAIN_PLANE);

        int format = Win32.ChoosePixelFormat(hdc, ref pfd);
        if (format == 0)
            throw new InvalidOperationException("ChoosePixelFormat found no suitable pixel format.");
        if (!Win32.SetPixelFormat(hdc, format, ref pfd))
            throw new InvalidOperationException("SetPixelFormat failed on the hidden window DC.");
    }

    private static void EnsureClassRegistered()
    {
        lock (ClassLock)
        {
            if (_classRegistered) return;

            nint classNamePtr = Marshal.StringToHGlobalUni(ClassName);
            var wc = default(Win32.WNDCLASSEXW);
            wc.cbSize = (uint)Unsafe.SizeOf<Win32.WNDCLASSEXW>();
            wc.style = Win32.CS_OWNDC;
            wc.lpfnWndProc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&WndProc;
            wc.hInstance = Win32.GetModuleHandleW(0);
            wc.lpszClassName = classNamePtr;

            ushort atom = Win32.RegisterClassExW(ref wc);
            // The class name pointer must stay alive while the class is registered;
            // this process-lifetime class is never unregistered, so the leak is intentional.
            if (atom == 0)
            {
                Marshal.FreeHGlobal(classNamePtr);
                throw new InvalidOperationException(
                    $"RegisterClassExW failed (Win32 error {Marshal.GetLastWin32Error()}).");
            }
            _classRegistered = true;
        }
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
        => Win32.DefWindowProcW(hWnd, msg, wParam, lParam);

    /// <summary>Makes this context the thread's own again after <see cref="LetGo"/>. Only on the thread that made it; false when that does not work any more.</summary>
    internal bool Take() => !_disposed && Win32.wglMakeCurrent(_hdc, _hglrc);

    /// <summary>The thread has no context any more, but this one stays for later.</summary>
    internal static void LetGo() => Win32.wglMakeCurrent(0, 0);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        Win32.wglMakeCurrent(0, 0);
        if (_hglrc != 0) { Win32.wglDeleteContext(_hglrc); _hglrc = 0; }
        if (_hdc != 0) { Win32.ReleaseDC(_hwnd, _hdc); _hdc = 0; }
        if (_hwnd != 0) { Win32.DestroyWindow(_hwnd); _hwnd = 0; }
    }
}
