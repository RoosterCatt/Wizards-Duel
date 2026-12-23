using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ArcanaDuel.Render.Windowing;
using ArcanaDuel.Render.Windowing.Linux;

namespace ArcanaDuel.Render.Tests.Windowing;

/// <summary>
/// The Linux window can not be run here, so the Xlib structs it hands over are pinned to their sizes and places in
/// Xlib.h on 64-bit Linux (long and the ids are 8 bytes, int is 4, and C pads each field to its own size).
/// A wrong place would read the wrong numbers or overwrite memory there.
/// </summary>
public class X11LayoutTests
{
    [Fact]
    public void XVisualInfo_is_64_bytes_with_the_depth_at_20()
    {
        Assert.Equal(64, Unsafe.SizeOf<X11.XVisualInfo>());
        Assert.Equal(0, (int)Marshal.OffsetOf<X11.XVisualInfo>(nameof(X11.XVisualInfo.visual)));
        Assert.Equal(20, (int)Marshal.OffsetOf<X11.XVisualInfo>(nameof(X11.XVisualInfo.depth)));
        Assert.Equal(32, (int)Marshal.OffsetOf<X11.XVisualInfo>(nameof(X11.XVisualInfo.red_mask)));
    }

    [Fact]
    public void XSetWindowAttributes_is_112_bytes_with_its_mask_and_colormap_in_place()
    {
        Assert.Equal(112, Unsafe.SizeOf<X11.XSetWindowAttributes>());
        Assert.Equal(8, (int)Marshal.OffsetOf<X11.XSetWindowAttributes>(nameof(X11.XSetWindowAttributes.background_pixel)));
        Assert.Equal(24, (int)Marshal.OffsetOf<X11.XSetWindowAttributes>(nameof(X11.XSetWindowAttributes.border_pixel)));
        Assert.Equal(48, (int)Marshal.OffsetOf<X11.XSetWindowAttributes>(nameof(X11.XSetWindowAttributes.backing_planes)));
        Assert.Equal(72, (int)Marshal.OffsetOf<X11.XSetWindowAttributes>(nameof(X11.XSetWindowAttributes.event_mask)));
        Assert.Equal(96, (int)Marshal.OffsetOf<X11.XSetWindowAttributes>(nameof(X11.XSetWindowAttributes.colormap)));
    }

    [Fact]
    public void XEvent_is_24_longs_and_the_fields_read_are_where_Xlib_puts_them()
    {
        Assert.Equal(192, Unsafe.SizeOf<X11.XEvent>());
        Assert.Equal(32, (int)Marshal.OffsetOf<X11.XEvent>(nameof(X11.XEvent.window)));
        Assert.Equal(56, (int)Marshal.OffsetOf<X11.XEvent>(nameof(X11.XEvent.configureWidth)));   // XConfigureEvent.width
        Assert.Equal(60, (int)Marshal.OffsetOf<X11.XEvent>(nameof(X11.XEvent.configureHeight)));
        Assert.Equal(56, (int)Marshal.OffsetOf<X11.XEvent>(nameof(X11.XEvent.clientData0)));      // XClientMessageEvent.data.l[0]
        Assert.Equal(64, (int)Marshal.OffsetOf<X11.XEvent>(nameof(X11.XEvent.x)));                // XButtonEvent.x
        Assert.Equal(68, (int)Marshal.OffsetOf<X11.XEvent>(nameof(X11.XEvent.y)));
        Assert.Equal(80, (int)Marshal.OffsetOf<X11.XEvent>(nameof(X11.XEvent.state)));            // XMotionEvent.state
        Assert.Equal(84, (int)Marshal.OffsetOf<X11.XEvent>(nameof(X11.XEvent.button)));           // XButtonEvent.button
    }

    [Fact]
    public void XLookupString_needs_no_new_XEvent_offset_the_key_event_it_reads_is_unchanged()
    {
        // XLookupString(XKeyEvent*, ...) reads the XEvent we pass, as a XKeyEvent: type 0, window 32, x 64, y 68,
        // state 80, keycode 84 on 64-bit Linux. We name no new field for it; this guards the ones it relies on.
        Assert.Equal(192, Unsafe.SizeOf<X11.XEvent>());
        Assert.Equal(0, (int)Marshal.OffsetOf<X11.XEvent>(nameof(X11.XEvent.type)));
        Assert.Equal(84, (int)Marshal.OffsetOf<X11.XEvent>(nameof(X11.XEvent.button)));           // XKeyEvent.keycode
    }

    [Theory]
    [InlineData(120, 1)]
    [InlineData(-120, -1)]
    [InlineData(240, 2)]
    [InlineData(-360, -3)]
    [InlineData(30, 1)]     // a finer wheel still moves one notch
    [InlineData(-30, -1)]
    [InlineData(0, 0)]
    public void Win32_wheel_delta_in_the_high_word_becomes_notches(int delta, int notches)
    {
        // wParam: wheel delta in the high word, key state (here Ctrl 0x0008) in the low word.
        nint wParam = (nint)(((delta & 0xFFFF) << 16) | 0x0008);
        Assert.Equal(notches, Win32Window.WheelNotches(wParam));
    }

    [Fact]
    public void XErrorEvent_has_the_error_code_at_32()
    {
        Assert.Equal(32, (int)Marshal.OffsetOf<X11.XErrorEvent>(nameof(X11.XErrorEvent.error_code)));
    }

    [Fact]
    public void Control_a_struct_with_int_ids_would_be_too_small()
    {
        // Shows the tests can fail: with 4-byte ids (a 32-bit Xlib, or int instead of nuint) the layout is wrong.
        Assert.NotEqual(Unsafe.SizeOf<X11.XSetWindowAttributes>(), Unsafe.SizeOf<WrongAttributes>());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WrongAttributes
    {
        public uint background_pixmap, background_pixel, border_pixmap, border_pixel;
        public int bit_gravity, win_gravity, backing_store;
        public uint backing_planes, backing_pixel;
        public int save_under, event_mask, do_not_propagate_mask, override_redirect;
        public uint colormap, cursor;
    }
}
