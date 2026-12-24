using System;
using System.IO;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Render.Tests.Draw2D;

/// <summary>
/// Smoke tests that run the real GL batcher off screen (hidden context, 4x MSAA surface) and check pixels at hand-worked places.
/// Pixel (x, y) has its centre at (x + 0.5, y + 0.5); readback is straight-alpha RGBA8, row 0 = top.
/// </summary>
public sealed class Canvas2DSmokeTests
{
    private static readonly ColorF Red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF Green = new(0f, 1f, 0f, 1f);
    private static readonly ColorF Blue = new(0f, 0f, 1f, 1f);
    private static readonly ColorF White = new(1f, 1f, 1f, 1f);

    private static void Px(byte[] img, int w, int x, int y, int r, int g, int b, int a, int tol = 1)
    {
        int i = (y * w + x) * 4;
        string got = $"({img[i]},{img[i + 1]},{img[i + 2]},{img[i + 3]})";
        string want = $"({r},{g},{b},{a})";
        Assert.True(Math.Abs(img[i] - r) <= tol && Math.Abs(img[i + 1] - g) <= tol
                    && Math.Abs(img[i + 2] - b) <= tol && Math.Abs(img[i + 3] - a) <= tol,
                    $"pixel ({x},{y}) is {got}, expected {want} +/-{tol}");
    }

    private static void Clear(byte[] img, int w, int x, int y) => Px(img, w, x, y, 0, 0, 0, 0, 0);

    private static int Alpha(byte[] img, int w, int x, int y) => img[(y * w + x) * 4 + 3];

    [Fact]
    public void FillRect_Is_Exact_Top_Down_And_Fractional_Edges_Blend()
    {
        const int W = 64, H = 64;
        byte[] img = Draw2DSurface.RenderRgba(W, H, c =>
        {
            c.FillRect(new RectF(10, 10, 30, 20), Red);     // pixels x 10..39, y 10..29
            c.FillRect(new RectF(50.5f, 10, 6, 6), White);  // left edge splits pixel column 50 in half
        });

        Px(img, W, 25, 20, 255, 0, 0, 255, 0);       // centre of the red rect
        Px(img, W, 10, 10, 255, 0, 0, 255, 0);       // first inside pixel (top-left)
        Px(img, W, 39, 29, 255, 0, 0, 255, 0);       // last inside pixel (bottom-right)
        Clear(img, W, 9, 10);                        // one left of the rect
        Clear(img, W, 40, 29);                       // one right of the rect
        Clear(img, W, 25, 30);                       // one below the rect
        Clear(img, W, 25, 9);                        // one above
        Clear(img, W, 5, 5);                         // far corner: background
        Clear(img, W, 25, 50);                       // y is not flipped: the bottom half is empty
        Px(img, W, 50, 12, 255, 255, 255, 128, 2);   // half-covered column: alpha 0.5
        Px(img, W, 53, 12, 255, 255, 255, 255, 0);   // fully inside
    }

    [Fact]
    public void FillRoundedRect_Cuts_The_Corner_With_An_Antialiased_Edge()
    {
        const int W = 64, H = 64;
        byte[] img = Draw2DSurface.RenderRgba(W, H, c => c.FillRoundedRect(new RectF(10, 10, 40, 40), 15f, Green));

        Px(img, W, 30, 30, 0, 255, 0, 255, 0);   // centre
        Px(img, W, 30, 10, 0, 255, 0, 255, 1);   // middle of the top edge: d = -0.5, coverage 1
        Clear(img, W, 10, 10);                   // the corner pixel is cut away (distance 5.5 outside)
        // Pixel (14,14): centre (14.5,14.5) is 14.849 from the corner circle centre (25,25) of radius 15: d = -0.151, coverage 0.651.
        int a = Alpha(img, W, 14, 14);
        Assert.InRange(a, 160, 172);
        Px(img, W, 14, 14, 0, 255, 0, a, 1);     // straight colour stays pure green while alpha is partial
    }

    [Fact]
    public void FillEllipse_Is_Antialiased_And_Round_On_A_Circle()
    {
        const int W = 64, H = 64;
        byte[] img = Draw2DSurface.RenderRgba(W, H, c =>
        {
            c.FillEllipse(32, 32, 20, 10, Blue);
            c.FillEllipse(50, 50, 8, 8, Red);
        });

        Px(img, W, 32, 32, 0, 0, 255, 255, 0);       // centre
        Assert.True(Alpha(img, W, 32, 22) >= 250);   // d = -0.4994: just inside the top
        Assert.True(Alpha(img, W, 32, 21) <= 3);     // d = +0.4999: just outside
        Clear(img, W, 5, 32);
        // Circle: pixel (57,52) centre is 7.906 from (50,50): d = -0.094, coverage 0.594, alpha ~151.
        Assert.InRange(Alpha(img, W, 57, 52), 147, 156);
        Px(img, W, 50, 50, 255, 0, 0, 255, 0);
    }

    [Fact]
    public void StrokeRoundedRect_Is_Centred_On_The_Edge()
    {
        const int W = 50, H = 50;
        byte[] img = Draw2DSurface.RenderRgba(W, H, c => c.StrokeRoundedRect(new RectF(10, 10, 30, 30), 0f, 4f, Red));

        Px(img, W, 9, 25, 255, 0, 0, 255, 0);   // outer half of the ring: x 8..11
        Px(img, W, 11, 25, 255, 0, 0, 255, 0);
        Clear(img, W, 12, 25);                  // hole starts at x = 12
        Clear(img, W, 25, 25);
        Clear(img, W, 7, 25);
        Px(img, W, 41, 25, 255, 0, 0, 255, 0);  // right side: x 38..41
        Clear(img, W, 42, 25);
    }

    [Fact]
    public void LinearGradient_Interpolates_Red_To_Blue()
    {
        const int W = 100, H = 20;
        var stops = new[] { new GradientStop(0f, Red), new GradientStop(1f, Blue) };
        byte[] img = Draw2DSurface.RenderRgba(W, H, c => c.FillRectLinearGradient(new RectF(10, 0, 80, 20), 10, 0, 90, 0, stops));

        // Pixel 50 centre 50.5: t = 40.5/80 = 0.50625 -> red 125.9, blue 129.1.
        Px(img, W, 50, 10, 126, 0, 129, 255, 2);
        Px(img, W, 10, 10, 253, 0, 2, 255, 3);   // t = 0.00625
        Px(img, W, 89, 10, 2, 0, 253, 255, 3);   // t = 0.99375
        Clear(img, W, 5, 10);
        Clear(img, W, 95, 10);
    }

    [Fact]
    public void RadialGradient_With_Rounded_Corners_Clamps_Outside_The_Radius()
    {
        const int W = 100, H = 100;
        var stops = new[] { new GradientStop(0f, White), new GradientStop(1f, ColorF.Black) };
        byte[] img = Draw2DSurface.RenderRgba(W, H, c =>
            c.FillRectRadialGradient(new RectF(0, 0, 100, 100), 50, 50, 40, 40, stops, cornerRadius: 20f));

        Px(img, W, 50, 50, 250, 250, 250, 255, 3);   // t = 0.018
        Px(img, W, 80, 50, 60, 60, 60, 255, 3);      // t = 30.504/40 = 0.7626 -> 60.5
        Px(img, W, 95, 50, 0, 0, 0, 255, 0);         // beyond the radius: end colour
        Clear(img, W, 0, 0);                         // rounded corner (radius 20) is cut
    }

    [Fact]
    public void DrawMask_Uses_The_Texel_As_Alpha_And_The_Tint_As_Colour()
    {
        const int W = 16, H = 16;
        byte[] mask = new byte[16];
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++) mask[y * 4 + x] = (byte)(x * 80);   // 0, 80, 160, 240 across, same in each row
        byte[] img = Draw2DSurface.RenderRgba(W, H, c =>
        {
            int tex = c.CreateTexture(mask, 4, 4, alphaOnly: true);
            c.DrawMask(tex, new RectF(2, 2, 4, 4), Blue);
            c.DrawMask(tex, new RectF(8, 2, 4, 4), new ColorF(0f, 0f, 1f, 0.5f));
        });

        Clear(img, W, 2, 3);                          // texel 0
        Px(img, W, 3, 3, 0, 0, 255, 80, 1);
        Px(img, W, 4, 4, 0, 0, 255, 160, 1);
        Px(img, W, 5, 5, 0, 0, 255, 240, 1);
        Clear(img, W, 6, 3);                          // outside the quad
        Px(img, W, 11, 3, 0, 0, 255, 120, 1);         // 240 * 0.5
    }

    [Fact]
    public void DrawTexturedQuad_Premultiplies_Straight_Rgba_And_Applies_The_Tint()
    {
        const int W = 16, H = 16;
        byte[] rgba =
        {
            255, 0, 0, 255,     0, 255, 0, 255,    // red, green (opaque)
            0, 0, 255, 128,     255, 255, 255, 0,  // half-transparent blue, fully transparent white
        };
        byte[] img = Draw2DSurface.RenderRgba(W, H, c =>
        {
            int tex = c.CreateTexture(rgba, 2, 2, alphaOnly: false);
            c.DrawTexturedQuad(new RectF(8, 8, 2, 2), new RectF(0, 0, 1, 1), tex, White);
            c.DrawTexturedQuad(new RectF(12, 8, 2, 2), new RectF(0, 0, 1, 1), tex, new ColorF(1f, 1f, 1f, 0.5f));
        });

        Px(img, W, 8, 8, 255, 0, 0, 255, 0);
        Px(img, W, 9, 8, 0, 255, 0, 255, 0);
        Px(img, W, 8, 9, 0, 0, 255, 128, 1);
        Clear(img, W, 9, 9);
        Px(img, W, 12, 8, 255, 0, 0, 128, 1);         // tint alpha 0.5 over opaque red
        Clear(img, W, 7, 8);
    }

    [Fact]
    public void UpdateTexture_Changes_Only_Its_Rectangle()
    {
        const int W = 8, H = 8;
        byte[] img = Draw2DSurface.RenderRgba(W, H, c =>
        {
            int tex = c.CreateTexture(ReadOnlySpan<byte>.Empty, 2, 2, alphaOnly: true);   // all transparent
            c.UpdateTexture(tex, 1, 1, 1, 1, new byte[] { 200 });
            c.DrawMask(tex, new RectF(0, 0, 2, 2), White);
        });

        Px(img, W, 1, 1, 255, 255, 255, 200, 1);
        Clear(img, W, 0, 0);
        Clear(img, W, 1, 0);
        Clear(img, W, 0, 1);
    }

    [Fact]
    public void Clip_Is_A_Nested_Intersection_And_Pop_Restores()
    {
        const int W = 40, H = 40;
        byte[] img = Draw2DSurface.RenderRgba(W, H, c =>
        {
            c.PushClip(new RectF(10, 10, 10, 10));
            c.FillRect(new RectF(0, 0, 40, 40), Red);
            c.Pop();
            c.PushClip(new RectF(0, 20, 40, 20));
            c.PushClip(new RectF(30, 0, 10, 40));
            c.FillRect(new RectF(0, 0, 40, 40), Green);
            c.Pop();
            c.Pop();
            c.FillRect(new RectF(0, 0, 4, 4), Blue);       // after the pops: no clip
        });

        Px(img, W, 15, 15, 255, 0, 0, 255, 0);
        Px(img, W, 10, 10, 255, 0, 0, 255, 0);
        Px(img, W, 19, 19, 255, 0, 0, 255, 0);
        Clear(img, W, 9, 10);
        Clear(img, W, 20, 19);
        Clear(img, W, 5, 5 + 30);                           // outside both clips
        Px(img, W, 35, 25, 0, 255, 0, 255, 0);             // inside both
        Clear(img, W, 35, 10);                             // inside the second clip only
        Clear(img, W, 25, 25);                             // inside the first clip only
        Px(img, W, 1, 1, 0, 0, 255, 255, 0);
    }

    [Fact]
    public void Transform_Order_Opacity_And_Rotation()
    {
        const int W = 40, H = 40;
        byte[] img = Draw2DSurface.RenderRgba(W, H, c =>
        {
            c.PushTransform(Matrix2D.Translate(10, 10));   // outer
            c.PushTransform(Matrix2D.Scale(2, 2));         // inner: applied first
            c.FillRect(new RectF(0, 0, 5, 5), Red);        // -> 0..10 -> 10..20
            c.Pop();
            c.Pop();

            c.PushOpacity(0.5f);
            c.FillRect(new RectF(22, 0, 6, 6), White);     // alpha 0.5
            c.PushOpacity(0.5f);
            c.FillRect(new RectF(30, 0, 6, 6), White);     // alpha 0.25
            c.Pop();
            c.Pop();

            c.PushTransform(Matrix2D.Translate(20, 25));   // outer
            c.PushTransform(Matrix2D.RotateDegrees(90));   // inner: (x,y) -> (-y, x)
            c.FillRect(new RectF(0, 0, 10, 5), Green);     // x' in [-5,0], y' in [0,10] -> x 15..20 (+20 -5), y 25..35
            c.Pop();
            c.Pop();
        });

        Px(img, W, 15, 15, 255, 0, 0, 255, 0);
        Px(img, W, 10, 10, 255, 0, 0, 255, 0);
        Px(img, W, 19, 19, 255, 0, 0, 255, 0);
        Clear(img, W, 9, 15);
        Clear(img, W, 20, 15);
        Px(img, W, 24, 3, 255, 255, 255, 128, 1);
        Px(img, W, 33, 3, 255, 255, 255, 64, 1);
        Px(img, W, 17, 30, 0, 255, 0, 255, 0);
        Clear(img, W, 22, 30);
        Clear(img, W, 17, 37);
    }

    [Fact]
    public void RenderPng_Writes_A_Png_File()
    {
        string path = Path.Combine(Path.GetTempPath(), "arcanaduel-draw2d-smoke", "smoke.png");
        if (File.Exists(path)) File.Delete(path);
        Draw2DSurface.RenderPng(path, 32, 32, c => c.FillRoundedRect(new RectF(4, 4, 24, 24), 8f, Red));
        byte[] bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length > 60);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8]);
        File.Delete(path);
    }

    [Fact]
    public void Matrix2D_Multiply_Applies_Left_First_And_Inverts()
    {
        var m = Matrix2D.Multiply(Matrix2D.Scale(2, 3), Matrix2D.Translate(10, 20));   // scale first, then move
        var (x, y) = m.TransformPoint(1, 1);
        Assert.Equal(12f, x, 4);
        Assert.Equal(23f, y, 4);

        var r = Matrix2D.RotateDegrees(90).TransformPoint(1, 0);                       // (1,0) -> (0,1): clockwise on screen
        Assert.Equal(0f, r.X, 4);
        Assert.Equal(1f, r.Y, 4);

        var general = Matrix2D.Multiply(Matrix2D.RotateDegrees(30), Matrix2D.Multiply(Matrix2D.Scale(2, 0.5f), Matrix2D.Translate(7, -3)));
        Assert.True(general.TryInvert(out var inv));
        var p = general.TransformPoint(4, 9);
        var back = inv.TransformPoint(p.X, p.Y);
        Assert.Equal(4f, back.X, 3);
        Assert.Equal(9f, back.Y, 3);
        Assert.False(Matrix2D.Scale(0, 1).TryInvert(out _));
    }

    [Fact]
    public void Pictures_of_one_thread_share_a_context_and_come_out_the_same()
    {
        static void Draw(Canvas2D c) => c.FillRect(new RectF(4, 4, 20, 12), ColorF.White);
        byte[] first = Draw2DSurface.RenderRgba(40, 30, Draw);
        int made = Draw2DSurface.Made;
        Draw2DSurface.RenderRgba(120, 90, c => { c.PushClip(new RectF(10, 10, 50, 50)); c.FillRect(new RectF(0, 0, 120, 90), ColorF.White); });      // another size, and a clip left open
        Assert.Equal(first, Draw2DSurface.RenderRgba(40, 30, Draw));
        Assert.Equal(made, Draw2DSurface.Made);

        // One that fails does not spoil the next.
        Assert.Throws<InvalidOperationException>(() => Draw2DSurface.RenderRgba(40, 30, c => { Draw(c); throw new InvalidOperationException("boom"); }));
        Assert.Equal(first, Draw2DSurface.RenderRgba(40, 30, Draw));
        Assert.Equal(made + 1, Draw2DSurface.Made);
    }
}
