using System;
using System.IO;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Windowing;
using GL = ArcanaDuel.Render.Gl.Gl;

namespace ArcanaDuel.Render.Draw2D;

/// <summary>
/// Draw with a <see cref="Canvas2D"/> into an off-screen image and read the pixels back (Windows: a hidden
/// <see cref="GlContext"/>). Used for tests and the <c>--shot</c> pictures. It has its own GL context, so it must not be
/// called while another GL context is current on the same thread (that context would be left unselected).
/// The context stays for the next picture of the same thread: making one takes 100 to 300 ms, a picture about 3 ms.
/// </summary>
public static unsafe class Draw2DSurface
{
    private const int Samples = 4;

    [ThreadStatic] private static GlContext? t_kept;
    /// <summary>How many contexts were made, for the tests.</summary>
    internal static int Made;

    /// <summary>The kept context of this thread, or a new one; a picture inside a picture gets one of its own.</summary>
    private static GlContext Take()
    {
        var kept = t_kept;
        t_kept = null;
        if (kept is not null)
        {
            if (kept.Take()) return kept;
            kept.Dispose();
        }
        System.Threading.Interlocked.Increment(ref Made);
        return new GlContext(debug: false);
    }

    /// <summary>
    /// Draw <paramref name="draw"/> on a transparent <paramref name="w"/> x <paramref name="h"/> surface (4x multisampled, resolved) and return
    /// <b>straight-alpha RGBA8, top-down</b> (row 0 is the top row). The canvas is flushed after the callback returns.
    /// </summary>
    public static byte[] RenderRgba(int w, int h, Action<Canvas2D> draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        if (w <= 0 || h <= 0) throw new ArgumentOutOfRangeException(nameof(w), "Size must be positive.");

        var ctx = Take();
        bool well = false;
        uint msaaFbo = 0, msaaRb = 0, resFbo = 0, resTex = 0;
        try
        {
            GL.glGenRenderbuffers(1, &msaaRb);
            GL.glBindRenderbuffer(GL.RENDERBUFFER, msaaRb);
            GL.glRenderbufferStorageMultisample(GL.RENDERBUFFER, Samples, GL.RGBA8, w, h);
            GL.glGenFramebuffers(1, &msaaFbo);
            GL.glBindFramebuffer(GL.FRAMEBUFFER, msaaFbo);
            GL.glFramebufferRenderbuffer(GL.FRAMEBUFFER, GL.COLOR_ATTACHMENT0, GL.RENDERBUFFER, msaaRb);
            CheckComplete("multisampled");

            GL.glGenTextures(1, &resTex);
            GL.glBindTexture(GL.TEXTURE_2D, resTex);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, (int)GL.NEAREST);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, (int)GL.NEAREST);
            GL.glTexImage2D(GL.TEXTURE_2D, 0, (int)GL.RGBA8, w, h, 0, GL.RGBA, GL.UNSIGNED_BYTE, null);
            GL.glGenFramebuffers(1, &resFbo);
            GL.glBindFramebuffer(GL.FRAMEBUFFER, resFbo);
            GL.glFramebufferTexture2D(GL.FRAMEBUFFER, GL.COLOR_ATTACHMENT0, GL.TEXTURE_2D, resTex, 0);
            CheckComplete("resolve");

            GL.glBindFramebuffer(GL.FRAMEBUFFER, msaaFbo);
            GL.glViewport(0, 0, w, h);
            GL.glDisable(GL.SCISSOR_TEST);
            GL.glClearColor(0f, 0f, 0f, 0f);
            GL.glClear(GL.COLOR_BUFFER_BIT);
            while (GL.glGetError() != GL.NO_ERROR) { } // forget anything left over from context set-up

            using (var canvas = new Canvas2D(w, h))
            {
                draw(canvas);
                canvas.Flush();
            }

            GL.glDisable(GL.SCISSOR_TEST);
            GL.glBindFramebuffer(GL.READ_FRAMEBUFFER, msaaFbo);
            GL.glBindFramebuffer(GL.DRAW_FRAMEBUFFER, resFbo);
            GL.glBlitFramebuffer(0, 0, w, h, 0, 0, w, h, GL.COLOR_BUFFER_BIT, GL.NEAREST);

            GL.glBindFramebuffer(GL.FRAMEBUFFER, resFbo);
            GL.glReadBuffer(GL.COLOR_ATTACHMENT0);
            GL.glPixelStorei(GL.PACK_ALIGNMENT, 1);
            byte[] bottomUp = new byte[w * h * 4];
            fixed (byte* p = bottomUp)
                GL.glReadPixels(0, 0, w, h, GL.RGBA, GL.UNSIGNED_BYTE, p);
            uint error = GL.glGetError();
            if (error != GL.NO_ERROR)
                throw new InvalidOperationException($"Draw2D render failed (GL error 0x{error:X4}).");

            well = true;
            return ToTopDownStraight(bottomUp, w, h);
        }
        finally
        {
            GL.glBindFramebuffer(GL.FRAMEBUFFER, 0);
            if (resFbo != 0) GL.glDeleteFramebuffers(1, &resFbo);
            if (resTex != 0) GL.glDeleteTextures(1, &resTex);
            if (msaaFbo != 0) GL.glDeleteFramebuffers(1, &msaaFbo);
            if (msaaRb != 0) GL.glDeleteRenderbuffers(1, &msaaRb);
            // After a picture that failed nobody knows what is left in the context: the next one begins with a new one.
            if (well && t_kept is null) { GlContext.LetGo(); t_kept = ctx; }
            else ctx.Dispose();
        }
    }

    /// <summary>Same as <see cref="RenderRgba"/>, written as a PNG file (folders are made as needed).</summary>
    public static void RenderPng(string path, int w, int h, Action<Canvas2D> draw)
    {
        byte[] rgba = RenderRgba(w, h, draw);
        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        PngWriter.WriteFile(path, rgba, w, h);
    }

    private static void CheckComplete(string what)
    {
        uint status = GL.glCheckFramebufferStatus(GL.FRAMEBUFFER);
        if (status != GL.FRAMEBUFFER_COMPLETE)
            throw new InvalidOperationException($"The {what} off-screen framebuffer is incomplete (0x{status:X4}).");
    }

    /// <summary>GL reads rows bottom-up and the framebuffer holds premultiplied colour; return top-down straight alpha.</summary>
    private static byte[] ToTopDownStraight(byte[] bottomUp, int w, int h)
    {
        int row = w * 4;
        byte[] o = new byte[bottomUp.Length];
        for (int y = 0; y < h; y++)
        {
            int src = (h - 1 - y) * row, dst = y * row;
            for (int x = 0; x < row; x += 4)
            {
                int a = bottomUp[src + x + 3];
                if (a == 0) continue; // leave 0,0,0,0
                o[dst + x] = Unpremultiply(bottomUp[src + x], a);
                o[dst + x + 1] = Unpremultiply(bottomUp[src + x + 1], a);
                o[dst + x + 2] = Unpremultiply(bottomUp[src + x + 2], a);
                o[dst + x + 3] = (byte)a;
            }
        }
        return o;
    }

    private static byte Unpremultiply(byte c, int a) => (byte)Math.Min(255, (c * 255 + a / 2) / a);
}
