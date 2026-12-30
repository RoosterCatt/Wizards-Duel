using System;
using System.Runtime.InteropServices;

namespace ArcanaDuel.Render.Windowing.Linux;

/// <summary>
/// Our own binding to the few Xlib calls a game window needs (libX11.so.6, 64-bit Linux).
/// Xlib's <c>long</c> and the ids <c>Window</c>, <c>Atom</c>, <c>Colormap</c> are 8 bytes there: <c>nint</c>/<c>nuint</c> here.
/// The struct layouts are pinned by <c>X11LayoutTests</c>.
/// </summary>
internal static unsafe partial class X11
{
    private const string Lib = "libX11.so.6";

    public const int InputOutput = 1;
    public const int AllocNone = 0;

    // Window attribute bits (XCreateWindow valuemask).
    public const nuint CWBackPixel = 1 << 1;
    public const nuint CWBorderPixel = 1 << 3;
    public const nuint CWEventMask = 1 << 11;
    public const nuint CWColormap = 1 << 13;

    // Event masks.
    public const nint KeyPressMask = 1 << 0;
    public const nint KeyReleaseMask = 1 << 1;
    public const nint ButtonPressMask = 1 << 2;
    public const nint ButtonReleaseMask = 1 << 3;
    public const nint PointerMotionMask = 1 << 6;
    public const nint ExposureMask = 1 << 15;
    public const nint StructureNotifyMask = 1 << 17;

    // Event types.
    public const int KeyPress = 2, KeyRelease = 3, ButtonPress = 4, ButtonRelease = 5, MotionNotify = 6,
        Expose = 12, DestroyNotify = 17, ConfigureNotify = 22, ClientMessage = 33;

    // Key symbols.
    public const nuint XK_Escape = 0xff1b, XK_Return = 0xff0d, XK_KP_Enter = 0xff8d, XK_space = 0x20,
        XK_BackSpace = 0xff08, XK_Tab = 0xff09, XK_Left = 0xff51, XK_Up = 0xff52, XK_Right = 0xff53, XK_Down = 0xff54,
        XK_Delete = 0xffff, XK_KP_Delete = 0xff9f, XK_Pause = 0xff13, XK_Shift_L = 0xffe1, XK_Shift_R = 0xffe2, XK_F1 = 0xffbe;

    [StructLayout(LayoutKind.Sequential)]
    public struct XVisualInfo
    {
        public nint visual;
        public nuint visualid;
        public int screen;
        public int depth;
        public int c_class;
        public nuint red_mask, green_mask, blue_mask;
        public int colormap_size;
        public int bits_per_rgb;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XSetWindowAttributes
    {
        public nuint background_pixmap;
        public nuint background_pixel;
        public nuint border_pixmap;
        public nuint border_pixel;
        public int bit_gravity;
        public int win_gravity;
        public int backing_store;
        public nuint backing_planes;
        public nuint backing_pixel;
        public int save_under;
        public nint event_mask;
        public nint do_not_propagate_mask;
        public int override_redirect;
        public nuint colormap;
        public nuint cursor;
    }

    /// <summary>
    /// <c>XEvent</c> is a union of 24 longs. Only the fields we read are named, at their place in the member
    /// structs (XKeyEvent, XButtonEvent, XMotionEvent, XConfigureEvent, XClientMessageEvent).
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 192)]
    public struct XEvent
    {
        [FieldOffset(0)] public int type;
        [FieldOffset(32)] public nuint window;          // XAnyEvent.window, XClientMessageEvent.window
        [FieldOffset(56)] public int configureWidth;    // XConfigureEvent.width
        [FieldOffset(60)] public int configureHeight;   // XConfigureEvent.height
        [FieldOffset(56)] public nint clientData0;      // XClientMessageEvent.data.l[0]
        [FieldOffset(64)] public int x;                 // XKeyEvent / XButtonEvent / XMotionEvent .x
        [FieldOffset(68)] public int y;
        [FieldOffset(80)] public uint state;            // XKeyEvent / XButtonEvent / XMotionEvent .state (bit 0 = Shift)
        [FieldOffset(84)] public uint button;           // XButtonEvent.button (XKeyEvent.keycode is here too)
    }

    /// <summary><c>XErrorEvent</c>, as handed to the error handler.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct XErrorEvent
    {
        public int type;
        public nint display;
        public nuint resourceid;
        public nuint serial;
        public byte error_code;
        public byte request_code;
        public byte minor_code;
    }

    [LibraryImport(Lib)] public static partial int XInitThreads();
    [LibraryImport(Lib)] public static partial nint XOpenDisplay(byte* name);
    [LibraryImport(Lib)] public static partial int XCloseDisplay(nint display);
    [LibraryImport(Lib)] public static partial int XDefaultScreen(nint display);
    [LibraryImport(Lib)] public static partial nuint XRootWindow(nint display, int screen);
    [LibraryImport(Lib)] public static partial nuint XCreateColormap(nint display, nuint window, nint visual, int alloc);
    [LibraryImport(Lib)] public static partial int XFreeColormap(nint display, nuint colormap);

    [LibraryImport(Lib)]
    public static partial nuint XCreateWindow(
        nint display, nuint parent, int x, int y, uint width, uint height, uint borderWidth,
        int depth, uint windowClass, nint visual, nuint valueMask, XSetWindowAttributes* attributes);

    [LibraryImport(Lib)] public static partial int XDestroyWindow(nint display, nuint window);
    [LibraryImport(Lib)] public static partial int XMapWindow(nint display, nuint window);
    [LibraryImport(Lib)] public static partial int XStoreName(nint display, nuint window, byte* name);
    [LibraryImport(Lib)] public static partial nuint XInternAtom(nint display, byte* name, int onlyIfExists);
    [LibraryImport(Lib)] public static partial int XSetWMProtocols(nint display, nuint window, nuint* protocols, int count);
    /// <summary>A key held down then comes as presses only, as on Windows, not as releases and presses in turn.</summary>
    [LibraryImport(Lib)] public static partial int XkbSetDetectableAutoRepeat(nint display, int detectable, int* supported);
    [LibraryImport(Lib)] public static partial nuint XCreateBitmapFromData(nint display, nuint drawable, byte* data, uint width, uint height);
    [LibraryImport(Lib)] public static partial int XFreePixmap(nint display, nuint pixmap);
    /// <param name="foreground">An <c>XColor</c> (16 bytes): not looked at when the mask is empty.</param>
    [LibraryImport(Lib)] public static partial nuint XCreatePixmapCursor(nint display, nuint source, nuint mask, void* foreground, void* background, uint x, uint y);
    [LibraryImport(Lib)] public static partial int XFreeCursor(nint display, nuint cursor);
    [LibraryImport(Lib)] public static partial int XDefineCursor(nint display, nuint window, nuint cursor);
    [LibraryImport(Lib)] public static partial int XUndefineCursor(nint display, nuint window);
    [LibraryImport(Lib)] public static partial int XWarpPointer(nint display, nuint from, nuint to, int fromX, int fromY, uint fromWidth, uint fromHeight, int x, int y);
    [LibraryImport(Lib)] public static partial int XQueryPointer(nint display, nuint window, nuint* root, nuint* child, int* rootX, int* rootY, int* x, int* y, uint* mask);
    [LibraryImport(Lib)] public static partial int XPending(nint display);
    [LibraryImport(Lib)] public static partial int XNextEvent(nint display, XEvent* ev);
    [LibraryImport(Lib)] public static partial nuint XLookupKeysym(XEvent* keyEvent, int index);
    /// <summary>
    /// The text a key press makes. Reads the XKeyEvent through the XEvent (keycode at 84, state at 80: nothing new in
    /// <see cref="XEvent"/>). <paramref name="status"/> may be null: we keep no XComposeStatus.
    /// </summary>
    [LibraryImport(Lib)] public static partial int XLookupString(XEvent* keyEvent, byte* buffer, int bytes, nuint* keysymReturn, void* status);
    [LibraryImport(Lib)] public static partial int XSync(nint display, int discard);
    [LibraryImport(Lib)] public static partial int XFree(void* data);
    [LibraryImport(Lib)] public static partial nint XSetErrorHandler(nint handler);
}
