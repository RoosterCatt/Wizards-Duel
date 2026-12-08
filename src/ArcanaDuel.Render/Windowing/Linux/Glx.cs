using System;
using System.Runtime.InteropServices;

namespace ArcanaDuel.Render.Windowing.Linux;

/// <summary>Our own binding to the GLX calls that put an OpenGL context on an X11 window (libGL.so.1).</summary>
internal static unsafe partial class Glx
{
    public const string Lib = "libGL.so.1";

    public const int None = 0;
    public const int True = 1;

    // glXChooseFBConfig attributes.
    public const int GLX_DOUBLEBUFFER = 5;
    public const int GLX_RED_SIZE = 8, GLX_GREEN_SIZE = 9, GLX_BLUE_SIZE = 10, GLX_ALPHA_SIZE = 11;
    public const int GLX_DEPTH_SIZE = 12, GLX_STENCIL_SIZE = 13;
    public const int GLX_X_VISUAL_TYPE = 0x22, GLX_TRUE_COLOR = 0x8002;
    public const int GLX_DRAWABLE_TYPE = 0x8010, GLX_WINDOW_BIT = 0x1;
    public const int GLX_RENDER_TYPE = 0x8011, GLX_RGBA_BIT = 0x1;
    public const int GLX_X_RENDERABLE = 0x8012;

    // GLX_ARB_create_context.
    public const int GLX_CONTEXT_MAJOR_VERSION_ARB = 0x2091;
    public const int GLX_CONTEXT_MINOR_VERSION_ARB = 0x2092;
    public const int GLX_CONTEXT_FLAGS_ARB = 0x2094;
    public const int GLX_CONTEXT_PROFILE_MASK_ARB = 0x9126;
    public const int GLX_CONTEXT_CORE_PROFILE_BIT_ARB = 0x1;
    public const int GLX_CONTEXT_FORWARD_COMPATIBLE_BIT_ARB = 0x2;

    [LibraryImport(Lib)] public static partial int glXQueryVersion(nint display, int* major, int* minor);
    [LibraryImport(Lib)] public static partial nint* glXChooseFBConfig(nint display, int screen, int* attributes, int* count);
    [LibraryImport(Lib)] public static partial X11.XVisualInfo* glXGetVisualFromFBConfig(nint display, nint config);
    [LibraryImport(Lib)] public static partial byte* glXQueryExtensionsString(nint display, int screen);
    [LibraryImport(Lib)] public static partial nint glXGetProcAddressARB(byte* name);
    [LibraryImport(Lib)] public static partial int glXMakeCurrent(nint display, nuint drawable, nint context);
    [LibraryImport(Lib)] public static partial void glXSwapBuffers(nint display, nuint drawable);
    [LibraryImport(Lib)] public static partial void glXDestroyContext(nint display, nint context);

    /// <summary><c>glXGetProcAddressARB</c> for a managed name; 0 when GLX has no such name.</summary>
    public static nint GetProc(string name)
    {
        nint utf8 = Marshal.StringToCoTaskMemUTF8(name);
        try { return glXGetProcAddressARB((byte*)utf8); }
        finally { Marshal.FreeCoTaskMem(utf8); }
    }
}
