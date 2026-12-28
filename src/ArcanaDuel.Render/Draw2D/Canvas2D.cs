using System;
using System.Collections.Generic;
using ArcanaDuel.Render.Gl;
using GL = ArcanaDuel.Render.Gl.Gl;

namespace ArcanaDuel.Render.Draw2D;

/// <summary>
/// A batched 2D drawing surface on the current OpenGL context: triangles in <b>pixel coordinates, origin top-left, y down</b>,
/// drawn into whatever framebuffer is bound (viewport set to 0,0,width,height at every <see cref="Flush"/>).
/// <para>
/// Colours given to every method are <see cref="ColorF"/> = <b>straight (non-premultiplied) alpha</b>, 0..1. Inside, the canvas
/// premultiplies them and blends with <c>glBlendFunc(GL_ONE, GL_ONE_MINUS_SRC_ALPHA)</c>, so the framebuffer holds
/// premultiplied colour. RGBA textures given to <see cref="CreateTexture"/> are straight-alpha and are premultiplied on upload.
/// </para>
/// <para>
/// One GLSL 330 core program does everything. Rectangles, rounded rectangles, rings and ellipses get a 1-pixel antialiased
/// edge from a signed distance function in the fragment shader. Draws are queued and sent in as few GL calls as the clip
/// and texture allow; call <see cref="Flush"/> when the frame is done (and before reading pixels or drawing with other GL code).
/// Needs a current GL context on the calling thread; <see cref="Dispose"/> must run on that same thread with the context still current.
/// </para>
/// </summary>
public sealed unsafe class Canvas2D : IDisposable
{
    // ---- vertex layout: pos(2) uv+local(4) colour(4) shape(4) mode(4) = 18 floats ----
    private const int Stride = 18;
    private const int MaxVerts = 6 * 8192;
    private const int RampWidth = 256;
    private const int RampRows = 256;

    private const float SrcSolid = 0f, SrcTexture = 1f, SrcMask = 2f, SrcLinear = 3f, SrcRadial = 4f;
    private const float CovNone = 0f, CovRoundRect = 1f, CovEllipse = 2f, CovRing = 3f;

    private const string VertexSource = @"#version 330 core
layout(location = 0) in vec2 aPos;
layout(location = 1) in vec4 aUVP;
layout(location = 2) in vec4 aColor;
layout(location = 3) in vec4 aShape;
layout(location = 4) in vec4 aMode;
uniform vec2 uView;
out vec4 vUVP;
out vec4 vColor;
flat out vec4 vShape;
flat out vec4 vMode;
void main()
{
    vUVP = aUVP;
    vColor = aColor;
    vShape = aShape;
    vMode = aMode;
    gl_Position = vec4(aPos.x * 2.0 / uView.x - 1.0, 1.0 - aPos.y * 2.0 / uView.y, 0.0, 1.0);
}
";

    private const string FragmentSource = @"#version 330 core
in vec4 vUVP;
in vec4 vColor;
flat in vec4 vShape;
flat in vec4 vMode;
uniform sampler2D uTex;
uniform sampler2D uRamp;
layout(location = 0) out vec4 oColor;

float sdRoundRect(vec2 p, vec2 h, float r)
{
    vec2 q = abs(p) - h + r;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

float sdEllipse(vec2 p, vec2 r)
{
    float k0 = length(p / r);
    if (k0 < 1e-6) return -min(r.x, r.y);
    float k1 = length(p / (r * r));
    return k0 * (k0 - 1.0) / k1;
}

void main()
{
    int src = int(vMode.x + 0.5);
    int cov = int(vMode.y + 0.5);
    float c = 1.0;
    if (cov != 0)
    {
        vec2 p = vUVP.zw;
        float d;
        if (cov == 1) d = sdRoundRect(p, vShape.xy, vShape.z);
        else if (cov == 2) d = sdEllipse(p, vShape.xy);
        else d = abs(sdRoundRect(p, vShape.xy, vShape.z)) - 0.5 * vMode.z;
        c = clamp(0.5 - d * vShape.w, 0.0, 1.0);
    }
    vec4 s;
    if (src == 0) s = vec4(1.0);
    else if (src == 1) s = textureLod(uTex, vUVP.xy, 0.0);
    else if (src == 2) s = vec4(textureLod(uTex, vUVP.xy, 0.0).r);
    else
    {
        float t = (src == 3) ? vUVP.x : length(vUVP.xy);
        t = clamp(t, 0.0, 1.0);
        s = textureLod(uRamp, vec2((t * 255.0 + 0.5) / 256.0, vMode.w), 0.0);
    }
    oColor = s * vColor * c;
}
";

    private readonly record struct TexInfo(int W, int H, bool AlphaOnly);

    private struct State
    {
        public Matrix2D T;
        public float Opacity;
        public bool Clipped;
        public int CX0, CY0, CX1, CY1; // device pixels, top-left origin, right/bottom exclusive
    }

    private struct Seg
    {
        public int First, Count, Tex;
        public bool Clip;
        public int X0, Y0, X1, Y1;
    }

    private struct Corner
    {
        public float X, Y, U, V, P, Q;
        public Corner(float x, float y, float u, float v, float p, float q) { X = x; Y = y; U = u; V = v; P = p; Q = q; }
    }

    private struct Style
    {
        public float R, G, B, A;          // premultiplied colour (already times opacity)
        public float Sx, Sy, Sr, Ss;      // shape: half extents, radius, device pixels per local unit
        public float Src, Cov, Th, Row;   // mode: colour source, coverage kind, ring thickness, ramp row
    }

    private struct Grad
    {
        public float Kind, A, B, C, D; // 0 none; 3 linear (A,B origin; C,D = dir/len^2); 4 radial (A,B centre; C,D = 1/radius)
    }

    private readonly GlProgram _prog;
    private readonly int _uView;
    private uint _vao, _vbo, _ramp;
    private int _width, _height;
    private bool _disposed;

    /// <summary>The canvas goes away while its GL context is still there: whoever keeps things on the graphics card for it lets them go now.</summary>
    public event Action? Ended;

    private State _s;
    private readonly Stack<State> _stack = new();
    private Style _st;

    private readonly float[] _v = new float[MaxVerts * Stride];
    private int _vCount;
    private Seg[] _segs = new Seg[64];
    private int _segCount;
    private int _rampRow;

    private readonly Dictionary<int, TexInfo> _tex = new();

    /// <summary>Make a canvas for a framebuffer of <paramref name="width"/> x <paramref name="height"/> pixels on the current GL context.</summary>
    public Canvas2D(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "Canvas size must be positive.");
        _width = width;
        _height = height;
        _s = new State { T = Matrix2D.Identity, Opacity = 1f };

        _prog = new GlProgram(VertexSource, FragmentSource);
        _uView = _prog.UniformLocation("uView");
        _prog.Use();
        GL.glUniform1i(_prog.UniformLocation("uTex"), 0);
        GL.glUniform1i(_prog.UniformLocation("uRamp"), 1);

        uint vao, vbo;
        GL.glGenVertexArrays(1, &vao);
        GL.glGenBuffers(1, &vbo);
        _vao = vao;
        _vbo = vbo;
        GL.glBindVertexArray(_vao);
        GL.glBindBuffer(GL.ARRAY_BUFFER, _vbo);
        int bytes = Stride * sizeof(float);
        GL.glEnableVertexAttribArray(0);
        GL.glVertexAttribPointer(0, 2, GL.FLOAT, 0, bytes, (void*)0);
        for (uint a = 1; a <= 4; a++)
        {
            GL.glEnableVertexAttribArray(a);
            GL.glVertexAttribPointer(a, 4, GL.FLOAT, 0, bytes, (void*)((2 + (a - 1) * 4) * sizeof(float)));
        }
        GL.glBindVertexArray(0);

        uint ramp;
        GL.glGenTextures(1, &ramp);
        _ramp = ramp;
        GL.glActiveTexture(GL.TEXTURE0 + 1);
        GL.glBindTexture(GL.TEXTURE_2D, _ramp);
        SetSampling();
        GL.glTexImage2D(GL.TEXTURE_2D, 0, (int)GL.RGBA8, RampWidth, RampRows, 0, GL.RGBA, GL.UNSIGNED_BYTE, null);
        GL.glActiveTexture(GL.TEXTURE0);
    }

    /// <summary>Width of the target in pixels.</summary>
    public int Width => _width;

    /// <summary>Height of the target in pixels.</summary>
    public int Height => _height;

    /// <summary>The target framebuffer changed size (a window resize). Queued draws are flushed at the old size first.</summary>
    public void Resize(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "Canvas size must be positive.");
        Flush();
        _width = width;
        _height = height;
    }

    // ------------------------------------------------------------------ state stack

    /// <summary>Draw everything after this inside <paramref name="m"/> (applied first, then the transform already in force). Undo with <see cref="Pop"/>.</summary>
    public void PushTransform(Matrix2D m)
    {
        _stack.Push(_s);
        _s.T = Matrix2D.Multiply(m, _s.T);
    }

    /// <summary>
    /// Clip everything after this to <paramref name="r"/> (in the current transform's coordinates), intersected with the clip already in force.
    /// The clip is an axis-aligned scissor rectangle: under a rotation it becomes the bounding box, edges round outward to whole pixels. Undo with <see cref="Pop"/>.
    /// </summary>
    public void PushClip(RectF r)
    {
        _stack.Push(_s);
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        Span<float> xs = stackalloc float[] { r.X, r.Right, r.X, r.Right };
        Span<float> ys = stackalloc float[] { r.Y, r.Y, r.Bottom, r.Bottom };
        for (int i = 0; i < 4; i++)
        {
            var (x, y) = _s.T.TransformPoint(xs[i], ys[i]);
            minX = MathF.Min(minX, x); maxX = MathF.Max(maxX, x);
            minY = MathF.Min(minY, y); maxY = MathF.Max(maxY, y);
        }
        int x0 = (int)Math.Clamp(MathF.Floor(minX), 0f, _width);
        int y0 = (int)Math.Clamp(MathF.Floor(minY), 0f, _height);
        int x1 = (int)Math.Clamp(MathF.Ceiling(maxX), 0f, _width);
        int y1 = (int)Math.Clamp(MathF.Ceiling(maxY), 0f, _height);
        if (_s.Clipped)
        {
            x0 = Math.Max(x0, _s.CX0); y0 = Math.Max(y0, _s.CY0);
            x1 = Math.Min(x1, _s.CX1); y1 = Math.Min(y1, _s.CY1);
        }
        if (x1 < x0) x1 = x0;
        if (y1 < y0) y1 = y0;
        _s.Clipped = true;
        _s.CX0 = x0; _s.CY0 = y0; _s.CX1 = x1; _s.CY1 = y1;
    }

    /// <summary>Multiply the alpha of everything drawn after this by <paramref name="a"/> (0..1, on top of the opacity in force). Undo with <see cref="Pop"/>.</summary>
    public void PushOpacity(float a)
    {
        _stack.Push(_s);
        _s.Opacity *= Math.Clamp(a, 0f, 1f);
    }

    /// <summary>Undo the latest <see cref="PushTransform"/>, <see cref="PushClip"/> or <see cref="PushOpacity"/>.</summary>
    public void Pop()
    {
        if (_stack.Count == 0) throw new InvalidOperationException("Pop without a matching Push.");
        _s = _stack.Pop();
    }

    // ------------------------------------------------------------------ draws

    /// <summary>Fill the whole target (queued draws are flushed first) with <paramref name="c"/>, ignoring clip, transform and opacity. A transparent clear is (0,0,0,0).</summary>
    public void Clear(ColorF c)
    {
        Flush();
        float a = Math.Clamp(c.A, 0f, 1f);
        GL.glDisable(GL.SCISSOR_TEST);
        GL.glClearColor(c.R * a, c.G * a, c.B * a, a);
        GL.glClear(GL.COLOR_BUFFER_BIT);
    }

    /// <summary>Fill a rectangle. Edges are antialiased by coverage, so a pixel-aligned rectangle is exact and a fractional edge blends.</summary>
    public void FillRect(RectF r, ColorF color) => FillRoundedRect(r, 0f, color);

    /// <summary>Fill a rectangle with rounded corners (radius clamped to half the shorter side), antialiased by a signed distance function.</summary>
    public void FillRoundedRect(RectF r, float radius, ColorF color)
    {
        if (r.IsEmpty || !SetColor(color) || !Scales(out float s, out float pad)) return;
        float hx = r.W * 0.5f, hy = r.H * 0.5f;
        EmitSdf(r.X + hx, r.Y + hy, hx, hy, pad, ClampRadius(radius, hx, hy), CovRoundRect, 0f, s, SrcSolid, 0f, default);
    }

    /// <summary>
    /// Draw the outline of a rounded rectangle, <paramref name="thickness"/> wide and <b>centred on the rectangle's edge</b>
    /// (half of it outside <paramref name="r"/>, half inside). Antialiased. For a WPF-style inside border, shrink <paramref name="r"/> by half the thickness.
    /// </summary>
    public void StrokeRoundedRect(RectF r, float radius, float thickness, ColorF color)
    {
        if (r.IsEmpty || !(thickness > 0f) || !SetColor(color) || !Scales(out float s, out float pad)) return;
        float hx = r.W * 0.5f, hy = r.H * 0.5f;
        EmitSdf(r.X + hx, r.Y + hy, hx, hy, pad + thickness * 0.5f, ClampRadius(radius, hx, hy), CovRing, thickness, s, SrcSolid, 0f, default);
    }

    /// <summary>Fill an ellipse with centre (<paramref name="cx"/>, <paramref name="cy"/>) and radii <paramref name="rx"/>, <paramref name="ry"/>, antialiased.</summary>
    public void FillEllipse(float cx, float cy, float rx, float ry, ColorF color)
    {
        if (!(rx > 0f) || !(ry > 0f) || !SetColor(color) || !Scales(out float s, out float pad)) return;
        EmitSdf(cx, cy, rx, ry, pad, 0f, CovEllipse, 0f, s, SrcSolid, 0f, default);
    }

    /// <summary>
    /// Fill a rectangle (optionally with rounded corners) with a linear gradient along the line (<paramref name="x0"/>, <paramref name="y0"/>)
    /// to (<paramref name="x1"/>, <paramref name="y1"/>), given in the current transform's coordinates. Stops are straight-alpha colours,
    /// interpolated before premultiplying (as WPF does); outside the line the end colours extend.
    /// </summary>
    public void FillRectLinearGradient(RectF r, float x0, float y0, float x1, float y1, ReadOnlySpan<GradientStop> stops, float cornerRadius = 0f)
    {
        float dx = x1 - x0, dy = y1 - y0;
        float len2 = dx * dx + dy * dy;
        var g = len2 > 1e-12f
            ? new Grad { Kind = SrcLinear, A = x0, B = y0, C = dx / len2, D = dy / len2 }
            : new Grad { Kind = SrcLinear, A = x0, B = y0, C = 0f, D = 0f }; // degenerate: everything at offset 0
        GradientRect(r, cornerRadius, stops, g);
    }

    /// <summary>
    /// Fill a rectangle (optionally with rounded corners) with a radial gradient centred on (<paramref name="cx"/>, <paramref name="cy"/>)
    /// with radii <paramref name="rx"/>, <paramref name="ry"/> (offset 0 at the centre, 1 on the ellipse). Same colour rules as the linear one.
    /// </summary>
    public void FillRectRadialGradient(RectF r, float cx, float cy, float rx, float ry, ReadOnlySpan<GradientStop> stops, float cornerRadius = 0f)
    {
        if (!(rx > 0f) || !(ry > 0f)) return;
        GradientRect(r, cornerRadius, stops, new Grad { Kind = SrcRadial, A = cx, B = cy, C = 1f / rx, D = 1f / ry });
    }

    /// <summary>
    /// Draw part of an RGBA texture (made by <see cref="CreateTexture"/> with <c>alphaOnly: false</c>) into <paramref name="dst"/>.
    /// <paramref name="srcUV"/> is in 0..1 texture coordinates with (0,0) the first (top) row and left column of the pixels uploaded.
    /// <paramref name="tint"/> multiplies the texel (white = unchanged; its alpha is an opacity). Edges are not antialiased; filtering is bilinear.
    /// </summary>
    public void DrawTexturedQuad(RectF dst, RectF srcUV, int tex, ColorF tint)
    {
        RequireTexture(tex, alphaOnly: false);
        if (dst.IsEmpty || !SetColor(tint)) return;
        EmitTextured(dst, srcUV, tex, SrcTexture);
    }

    /// <summary>Draw a whole alpha-only texture (<c>alphaOnly: true</c>) as a coverage mask tinted with <paramref name="tint"/> into <paramref name="dst"/>.</summary>
    public void DrawMask(int tex, RectF dst, ColorF tint) => DrawMask(tex, dst, new RectF(0f, 0f, 1f, 1f), tint);

    /// <summary>Draw part of an alpha-only texture (<paramref name="srcUV"/> 0..1, as in <see cref="DrawTexturedQuad"/>) as a coverage mask tinted with <paramref name="tint"/>: the texel is the alpha. For glyph atlases and rasterised path masks.</summary>
    public void DrawMask(int tex, RectF dst, RectF srcUV, ColorF tint)
    {
        RequireTexture(tex, alphaOnly: true);
        if (dst.IsEmpty || !SetColor(tint)) return;
        EmitTextured(dst, srcUV, tex, SrcMask);
    }

    // ------------------------------------------------------------------ textures

    /// <summary>
    /// Upload a texture and return its handle (a GL texture name, never 0). <paramref name="alphaOnly"/> false: <paramref name="pixels"/> is
    /// <c>width*height*4</c> straight-alpha RGBA8 bytes, row 0 = top (premultiplied on upload). True: <c>width*height</c> single-channel bytes
    /// (an R8 texture) for <see cref="DrawMask"/>. An empty span makes a fully transparent texture to fill later with <see cref="UpdateTexture"/>.
    /// Linear filtering, clamped edges. Textures still alive at <see cref="Dispose"/> are deleted.
    /// </summary>
    public int CreateTexture(ReadOnlySpan<byte> pixels, int width, int height, bool alphaOnly)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "Texture size must be positive.");
        CheckLength(pixels, width, height, alphaOnly);
        uint t;
        GL.glGenTextures(1, &t);
        GL.glActiveTexture(GL.TEXTURE0);
        GL.glBindTexture(GL.TEXTURE_2D, t);
        SetSampling();
        Upload(create: true, 0, 0, width, height, pixels, alphaOnly);
        _tex[(int)t] = new TexInfo(width, height, alphaOnly);
        return (int)t;
    }

    /// <summary>Replace the pixels of the rectangle (<paramref name="x"/>, <paramref name="y"/>, <paramref name="w"/>, <paramref name="h"/>) of a texture; <paramref name="pixels"/> has the texture's format (see <see cref="CreateTexture"/>) and exactly that rectangle's size.</summary>
    public void UpdateTexture(int tex, int x, int y, int w, int h, ReadOnlySpan<byte> pixels)
    {
        if (!_tex.TryGetValue(tex, out var info)) throw new ArgumentException("Not a texture of this canvas.", nameof(tex));
        if (w <= 0 || h <= 0 || x < 0 || y < 0 || x + w > info.W || y + h > info.H)
            throw new ArgumentOutOfRangeException(nameof(x), "Update rectangle is outside the texture.");
        if (pixels.IsEmpty) throw new ArgumentException("No pixels given.", nameof(pixels));
        CheckLength(pixels, w, h, info.AlphaOnly);
        GL.glActiveTexture(GL.TEXTURE0);
        GL.glBindTexture(GL.TEXTURE_2D, (uint)tex);
        Upload(create: false, x, y, w, h, pixels, info.AlphaOnly);
    }

    /// <summary>Replace a whole RGBA texture by a picture without holes: blue, green, red and 255 for every point, sent as it is.</summary>
    public void UpdateSolid(int tex, byte[] bgra)
    {
        RequireTexture(tex, alphaOnly: false);
        var info = _tex[tex];
        if (bgra.Length != info.W * info.H * 4) throw new ArgumentException("Not the size of the texture.", nameof(bgra));
        GL.glActiveTexture(GL.TEXTURE0);
        GL.glBindTexture(GL.TEXTURE_2D, (uint)tex);
        GL.glPixelStorei(GL.UNPACK_ALIGNMENT, 1);
        fixed (byte* p = bgra) GL.glTexSubImage2D(GL.TEXTURE_2D, 0, 0, 0, info.W, info.H, GL.BGRA, GL.UNSIGNED_BYTE, p);
    }

    /// <summary>Delete a texture made by <see cref="CreateTexture"/>. Draws already queued with it are flushed first.</summary>
    public void DeleteTexture(int tex)
    {
        if (!_tex.Remove(tex)) return;
        Flush();
        uint t = (uint)tex;
        GL.glDeleteTextures(1, &t);
    }

    // ------------------------------------------------------------------ flush / dispose

    /// <summary>Send every queued draw to the GPU. Leaves blending on and the scissor test off.</summary>
    public void Flush()
    {
        if (_vCount == 0) return;

        _prog.Use();
        GL.glUniform2f(_uView, _width, _height);
        GL.glViewport(0, 0, _width, _height);
        GL.glDisable(GL.DEPTH_TEST);
        GL.glDisable(GL.CULL_FACE);
        GL.glEnable(GL.BLEND);
        GL.glBlendFunc(GL.ONE, GL.ONE_MINUS_SRC_ALPHA);
        GL.glActiveTexture(GL.TEXTURE0 + 1);
        GL.glBindTexture(GL.TEXTURE_2D, _ramp);
        GL.glActiveTexture(GL.TEXTURE0);

        GL.glBindVertexArray(_vao);
        GL.glBindBuffer(GL.ARRAY_BUFFER, _vbo);
        int used = _vCount * Stride * sizeof(float);
        int cap = 1 << 16;
        while (cap < used) cap <<= 1;
        GL.glBufferData(GL.ARRAY_BUFFER, cap, null, GL.DYNAMIC_DRAW); // orphan, so the GPU is never stalled on the old data
        fixed (float* p = _v)
            GL.glBufferSubData(GL.ARRAY_BUFFER, 0, used, p);

        bool scissorOn = false;
        for (int i = 0; i < _segCount; i++)
        {
            ref Seg g = ref _segs[i];
            GL.glBindTexture(GL.TEXTURE_2D, (uint)g.Tex);
            if (g.Clip)
            {
                if (!scissorOn) { GL.glEnable(GL.SCISSOR_TEST); scissorOn = true; }
                GL.glScissor(g.X0, _height - g.Y1, g.X1 - g.X0, g.Y1 - g.Y0); // GL scissor origin is bottom-left
            }
            else if (scissorOn)
            {
                GL.glDisable(GL.SCISSOR_TEST);
                scissorOn = false;
            }
            GL.glDrawArrays(GL.TRIANGLES, g.First, g.Count);
        }
        if (scissorOn) GL.glDisable(GL.SCISSOR_TEST);
        GL.glBindVertexArray(0);

        _vCount = 0;
        _segCount = 0;
        _rampRow = 0;
    }

    /// <summary>Delete the canvas's GL objects and every texture it made. Queued draws are dropped. The GL context must still be current.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Ended?.Invoke();
        _prog.Dispose();
        uint vao = _vao, vbo = _vbo, ramp = _ramp;
        GL.glDeleteVertexArrays(1, &vao);
        GL.glDeleteBuffers(1, &vbo);
        GL.glDeleteTextures(1, &ramp);
        foreach (int t in _tex.Keys)
        {
            uint u = (uint)t;
            GL.glDeleteTextures(1, &u);
        }
        _tex.Clear();
    }

    // ------------------------------------------------------------------ internals

    private static void SetSampling()
    {
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, (int)GL.LINEAR);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, (int)GL.LINEAR);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_S, (int)GL.CLAMP_TO_EDGE);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_T, (int)GL.CLAMP_TO_EDGE);
    }

    private static float ClampRadius(float radius, float hx, float hy)
        => Math.Clamp(radius, 0f, MathF.Min(hx, hy));

    private static void CheckLength(ReadOnlySpan<byte> pixels, int w, int h, bool alphaOnly)
    {
        int needed = w * h * (alphaOnly ? 1 : 4);
        if (!pixels.IsEmpty && pixels.Length < needed)
            throw new ArgumentException($"Texture of {w}x{h} needs {needed} bytes, got {pixels.Length}.", nameof(pixels));
    }

    private void RequireTexture(int tex, bool alphaOnly)
    {
        if (!_tex.TryGetValue(tex, out var info)) throw new ArgumentException("Not a texture of this canvas.", nameof(tex));
        if (info.AlphaOnly != alphaOnly)
            throw new ArgumentException(alphaOnly ? "DrawMask needs an alpha-only texture." : "DrawTexturedQuad needs an RGBA texture.", nameof(tex));
    }

    /// <summary>Upload to the texture bound on unit 0: whole (glTexImage2D) when <paramref name="create"/>, else a sub-rectangle.</summary>
    private static void Upload(bool create, int x, int y, int w, int h, ReadOnlySpan<byte> px, bool alphaOnly)
    {
        GL.glPixelStorei(GL.UNPACK_ALIGNMENT, 1);
        uint fmt = alphaOnly ? GL.RED : GL.RGBA;
        int internalFmt = (int)(alphaOnly ? GL.R8 : GL.RGBA8);
        if (alphaOnly && !px.IsEmpty)
        {
            fixed (byte* p = px) Send(p);
            return;
        }
        byte[] data = px.IsEmpty ? new byte[w * h * (alphaOnly ? 1 : 4)] : Premultiply(px, w * h);
        fixed (byte* p = data) Send(p);

        void Send(byte* p)
        {
            if (create) GL.glTexImage2D(GL.TEXTURE_2D, 0, internalFmt, w, h, 0, fmt, GL.UNSIGNED_BYTE, p);
            else GL.glTexSubImage2D(GL.TEXTURE_2D, 0, x, y, w, h, fmt, GL.UNSIGNED_BYTE, p);
        }
    }

    private static byte[] Premultiply(ReadOnlySpan<byte> rgba, int pixels)
    {
        var o = new byte[pixels * 4];
        for (int i = 0; i < pixels * 4; i += 4)
        {
            int a = rgba[i + 3];
            o[i] = (byte)((rgba[i] * a + 127) / 255);
            o[i + 1] = (byte)((rgba[i + 1] * a + 127) / 255);
            o[i + 2] = (byte)((rgba[i + 2] * a + 127) / 255);
            o[i + 3] = (byte)a;
        }
        return o;
    }

    /// <summary>Premultiply <paramref name="c"/> by its alpha and the opacity in force into the style. False when nothing would show.</summary>
    private bool SetColor(ColorF c)
    {
        float a = Math.Clamp(c.A, 0f, 1f) * _s.Opacity;
        if (!(a > 0f)) return false;
        _st.R = c.R * a; _st.G = c.G * a; _st.B = c.B * a; _st.A = a;
        return true;
    }

    /// <summary>Device pixels per local unit (for the distance function) and the quad padding that keeps the 1px edge ramp inside the quad.</summary>
    private bool Scales(out float s, out float pad)
    {
        var t = _s.T;
        float sx = MathF.Sqrt(t.M11 * t.M11 + t.M12 * t.M12);
        float sy = MathF.Sqrt(t.M21 * t.M21 + t.M22 * t.M22);
        s = MathF.Sqrt(MathF.Abs(t.Determinant));
        float sMin = MathF.Min(sx, sy);
        pad = sMin > 1e-6f ? 1.5f / sMin : 0f;
        return s > 1e-6f && sMin > 1e-6f;
    }

    /// <summary>Make room for one quad (6 vertices) under the clip and texture in force. False when the clip is empty.</summary>
    private bool Begin(int tex)
    {
        if (_s.Clipped && (_s.CX1 <= _s.CX0 || _s.CY1 <= _s.CY0)) return false;
        if (_vCount + 6 > MaxVerts) Flush();
        if (_segCount > 0)
        {
            ref Seg g = ref _segs[_segCount - 1];
            bool sameClip = g.Clip == _s.Clipped
                && (!g.Clip || (g.X0 == _s.CX0 && g.Y0 == _s.CY0 && g.X1 == _s.CX1 && g.Y1 == _s.CY1));
            if (sameClip && (tex == 0 || g.Tex == 0 || g.Tex == tex))
            {
                if (g.Tex == 0) g.Tex = tex;
                g.Count += 6;
                return true;
            }
        }
        if (_segCount == _segs.Length) Array.Resize(ref _segs, _segs.Length * 2);
        _segs[_segCount++] = new Seg
        {
            First = _vCount, Count = 6, Tex = tex,
            Clip = _s.Clipped, X0 = _s.CX0, Y0 = _s.CY0, X1 = _s.CX1, Y1 = _s.CY1,
        };
        return true;
    }

    private void Vtx(in Corner c)
    {
        var (x, y) = _s.T.TransformPoint(c.X, c.Y);
        int o = _vCount * Stride;
        float[] a = _v;
        a[o] = x; a[o + 1] = y;
        a[o + 2] = c.U; a[o + 3] = c.V; a[o + 4] = c.P; a[o + 5] = c.Q;
        a[o + 6] = _st.R; a[o + 7] = _st.G; a[o + 8] = _st.B; a[o + 9] = _st.A;
        a[o + 10] = _st.Sx; a[o + 11] = _st.Sy; a[o + 12] = _st.Sr; a[o + 13] = _st.Ss;
        a[o + 14] = _st.Src; a[o + 15] = _st.Cov; a[o + 16] = _st.Th; a[o + 17] = _st.Row;
        _vCount++;
    }

    private void Quad(in Corner tl, in Corner tr, in Corner bl, in Corner br)
    {
        Vtx(tl); Vtx(tr); Vtx(bl);
        Vtx(tr); Vtx(br); Vtx(bl);
    }

    private void EmitTextured(RectF dst, RectF uv, int tex, float src)
    {
        if (!Begin(tex)) return;
        _st.Sx = _st.Sy = _st.Sr = _st.Ss = 0f;
        _st.Src = src; _st.Cov = CovNone; _st.Th = 0f; _st.Row = 0f;
        float x0 = dst.X, y0 = dst.Y, x1 = dst.Right, y1 = dst.Bottom;
        float u0 = uv.X, v0 = uv.Y, u1 = uv.Right, v1 = uv.Bottom;
        Quad(new Corner(x0, y0, u0, v0, 0f, 0f), new Corner(x1, y0, u1, v0, 0f, 0f),
             new Corner(x0, y1, u0, v1, 0f, 0f), new Corner(x1, y1, u1, v1, 0f, 0f));
    }

    private void EmitSdf(float cx, float cy, float hx, float hy, float pad, float radius, float cov, float thick, float scale,
                         float src, float row, in Grad g)
    {
        if (!Begin(0)) return;
        _st.Sx = hx; _st.Sy = hy; _st.Sr = radius; _st.Ss = scale;
        _st.Src = src; _st.Cov = cov; _st.Th = thick; _st.Row = row;
        float ex = hx + pad, ey = hy + pad;
        Quad(SdfCorner(cx, cy, -ex, -ey, g), SdfCorner(cx, cy, ex, -ey, g),
             SdfCorner(cx, cy, -ex, ey, g), SdfCorner(cx, cy, ex, ey, g));
    }

    private static Corner SdfCorner(float cx, float cy, float ox, float oy, in Grad g)
    {
        float lx = cx + ox, ly = cy + oy, u = 0f, v = 0f;
        if (g.Kind == SrcLinear) u = (lx - g.A) * g.C + (ly - g.B) * g.D;
        else if (g.Kind == SrcRadial) { u = (lx - g.A) * g.C; v = (ly - g.B) * g.D; }
        return new Corner(lx, ly, u, v, ox, oy);
    }

    private void GradientRect(RectF r, float cornerRadius, ReadOnlySpan<GradientStop> stops, in Grad g)
    {
        if (stops.IsEmpty) throw new ArgumentException("A gradient needs at least one stop.", nameof(stops));
        if (r.IsEmpty || !SetColor(new ColorF(1f, 1f, 1f, 1f)) || !Scales(out float s, out float pad)) return;
        if (_s.Clipped && (_s.CX1 <= _s.CX0 || _s.CY1 <= _s.CY0)) return;

        // Reserve room first: a flush after the ramp row is written would let a later gradient overwrite it before this quad is drawn.
        if (_vCount + 6 > MaxVerts || _rampRow >= RampRows) Flush();
        int row = _rampRow++;
        UploadRamp(row, stops);

        float hx = r.W * 0.5f, hy = r.H * 0.5f;
        EmitSdf(r.X + hx, r.Y + hy, hx, hy, pad, ClampRadius(cornerRadius, hx, hy), CovRoundRect, 0f, s,
                g.Kind, (row + 0.5f) / RampRows, g);
    }

    private void UploadRamp(int row, ReadOnlySpan<GradientStop> stops)
    {
        var st = stops.ToArray();
        for (int i = 1; i < st.Length; i++) // stable insertion sort by offset
        {
            var k = st[i];
            int j = i - 1;
            while (j >= 0 && st[j].Offset > k.Offset) { st[j + 1] = st[j]; j--; }
            st[j + 1] = k;
        }

        var data = new byte[RampWidth * 4];
        for (int i = 0; i < RampWidth; i++)
        {
            float t = i / (float)(RampWidth - 1);
            ColorF c = st[^1].Color;
            if (t <= st[0].Offset) c = st[0].Color;
            else
            {
                for (int k = 1; k < st.Length; k++)
                {
                    if (t > st[k].Offset) continue;
                    float span = st[k].Offset - st[k - 1].Offset;
                    float f = span > 1e-6f ? (t - st[k - 1].Offset) / span : 1f;
                    var a = st[k - 1].Color;
                    var b = st[k].Color;
                    c = new ColorF(a.R + (b.R - a.R) * f, a.G + (b.G - a.G) * f, a.B + (b.B - a.B) * f, a.A + (b.A - a.A) * f);
                    break;
                }
            }
            float al = Math.Clamp(c.A, 0f, 1f);
            data[i * 4] = ToByte(c.R * al);
            data[i * 4 + 1] = ToByte(c.G * al);
            data[i * 4 + 2] = ToByte(c.B * al);
            data[i * 4 + 3] = ToByte(al);
        }

        GL.glPixelStorei(GL.UNPACK_ALIGNMENT, 1);
        GL.glActiveTexture(GL.TEXTURE0 + 1);
        GL.glBindTexture(GL.TEXTURE_2D, _ramp);
        fixed (byte* p = data)
            GL.glTexSubImage2D(GL.TEXTURE_2D, 0, 0, row, RampWidth, 1, GL.RGBA, GL.UNSIGNED_BYTE, p);
        GL.glActiveTexture(GL.TEXTURE0);
    }

    private static byte ToByte(float v) => (byte)(Math.Clamp(v, 0f, 1f) * 255f + 0.5f);
}
