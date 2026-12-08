using System;

namespace ArcanaDuel.Render.Windowing;

/// <summary>
/// The first public drawing calls for the GL 2D game: clear the window, read a pixel back, say which OpenGL runs.
/// Works on the context of the window opened last on this thread (<see cref="GameWindow.Open"/>).
/// </summary>
public static unsafe class GlScreen
{
    /// <summary>Paint the whole drawing area of a <paramref name="width"/> x <paramref name="height"/> window in one colour (0 to 255).</summary>
    public static void Clear(byte r, byte g, byte b, int width, int height)
    {
        Gl.Gl.glViewport(0, 0, width, height);
        Gl.Gl.glClearColor(r / 255f, g / 255f, b / 255f, 1f);
        Gl.Gl.glClear(Gl.Gl.COLOR_BUFFER_BIT);
    }

    /// <summary>The colour of one pixel of what is drawn but not yet shown; (0, 0) is the bottom left, as in GL.</summary>
    public static (byte R, byte G, byte B) ReadPixel(int x, int y)
    {
        byte* rgba = stackalloc byte[4];
        Gl.Gl.glPixelStorei(Gl.Gl.PACK_ALIGNMENT, 1);
        Gl.Gl.glReadPixels(x, y, 1, 1, Gl.Gl.RGBA, Gl.Gl.UNSIGNED_BYTE, rgba);
        uint error = Gl.Gl.glGetError();
        if (error != Gl.Gl.NO_ERROR) throw new InvalidOperationException($"glReadPixels failed (GL error 0x{error:X4}).");
        return (rgba[0], rgba[1], rgba[2]);
    }

    public static string Version => Gl.Gl.GetStringValue(Gl.Gl.VERSION);
    public static string Renderer => Gl.Gl.GetStringValue(Gl.Gl.RENDERER);
    public static string Vendor => Gl.Gl.GetStringValue(Gl.Gl.VENDOR);
}
