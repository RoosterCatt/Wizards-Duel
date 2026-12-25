using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The caches a <see cref="DrawingContext"/> keeps between frames: the rasterised masks for geometries/strokes (by shape identity, device scale and pen),
/// the GL textures those masks were uploaded to, the gradient composites, and the small paths of lines, ellipses and rounded rectangles. Tied to one
/// <see cref="Canvas2D"/>; when the canvas changes (a new GL context) the textures are dropped.
/// <para>Every cache is <b>bounded</b> (least recently used goes first), so a long duel that keeps drawing new sizes and places does not grow without end. A mask that is
/// dropped takes its GL texture with it, and a gradient composite likewise. <see cref="MaskCount"/>, <see cref="TextureCount"/> and the others say how much is held.</para>
/// </summary>
public sealed class DrawResources
{
    public const int DefaultMaxGradients = 1024;
    public const long DefaultMaxGradientBytes = 128L * 1024 * 1024;
    public const int DefaultMaxTemplates = 4096;

    private readonly MaskCache masks;
    private readonly Dictionary<CoverageMask, int> textures = new(ReferenceEqualityComparer.Instance);
    private readonly LruMap<GradientKey, (int Tex, long Bytes)> gradients;
    private readonly LruMap<ShapeKey, ShapeTemplate> templates = new(DefaultMaxTemplates);
    private readonly List<CoverageMask> doomedMasks = new();
    private readonly List<int> doomedTextures = new();
    private Canvas2D? boundCanvas;

    public DrawResources() : this(MaskCache.DefaultMaxEntries, MaskCache.DefaultMaxBytes, DefaultMaxGradients, DefaultMaxGradientBytes) { }

    /// <summary>Caches with the bounds given (tests use small ones to watch the eviction).</summary>
    public DrawResources(int maxMasks, long maxMaskBytes, int maxGradients, long maxGradientBytes)
    {
        masks = new MaskCache(maxMasks, maxMaskBytes);
        masks.Evicted += m => { lock (doomedMasks) doomedMasks.Add(m); };
        gradients = new LruMap<GradientKey, (int Tex, long Bytes)>(maxGradients, maxGradientBytes, v => v.Bytes);
        gradients.Evicted += (_, v) => doomedTextures.Add(v.Tex);
    }

    public MaskCache Masks => masks;

    /// <summary>How many masks are cached.</summary>
    public int MaskCount => masks.Count;

    /// <summary>How many gradient composites are cached.</summary>
    public int GradientCount => gradients.Count;

    /// <summary>How many GL textures this holds in all (mask textures + gradient textures) on the current canvas.</summary>
    public int TextureCount => textures.Count + gradients.Count;

    /// <summary>How many small shape paths (lines, ellipses, rounded rectangles) are kept.</summary>
    public int TemplateCount => templates.Count;

    /// <summary>How many GL textures have been made and deleted since this was made (a count of the churn: made minus deleted is what is alive).</summary>
    public int TexturesCreated { get; private set; }
    public int TexturesDeleted { get; private set; }

    private void Bind(Canvas2D canvas)
    {
        if (!ReferenceEquals(boundCanvas, canvas))
        {
            boundCanvas = canvas; // textures of an old canvas are gone with its context
            textures.Clear();
            gradients.Clear();
            doomedTextures.Clear();
            lock (doomedMasks) doomedMasks.Clear();
        }
        else Reap(canvas);
    }

    /// <summary>Delete the GL textures of everything the caches have dropped since the last draw.</summary>
    private void Reap(Canvas2D canvas)
    {
        CoverageMask[] gone;
        lock (doomedMasks)
        {
            if (doomedMasks.Count == 0 && doomedTextures.Count == 0) return;
            gone = doomedMasks.ToArray();
            doomedMasks.Clear();
        }
        foreach (var m in gone)
            if (textures.Remove(m, out int tex)) { canvas.DeleteTexture(tex); TexturesDeleted++; }
        foreach (int tex in doomedTextures) { canvas.DeleteTexture(tex); TexturesDeleted++; }
        doomedTextures.Clear();
    }

    /// <summary>The cached GL texture for a mask on <paramref name="canvas"/> (uploaded once; dropped when the canvas changes or the mask is evicted).</summary>
    public int TextureFor(Canvas2D canvas, CoverageMask mask)
    {
        Bind(canvas);
        if (!textures.TryGetValue(mask, out int tex))
            { textures[mask] = tex = canvas.CreateTexture(mask.Alpha, mask.Width, mask.Height, alphaOnly: true); TexturesCreated++; }
        return tex;
    }

    /// <summary>
    /// The cached GL texture of a gradient-filled shape on <paramref name="canvas"/>: the straight-alpha RGBA the gradient gives, times the shape's coverage
    /// (built by <paramref name="make"/> once per key, uploaded once; dropped when the canvas changes or the least recently used one is pushed out).
    /// </summary>
    internal int GradientTextureFor(Canvas2D canvas, GradientKey key, Func<byte[]> make, int width, int height)
    {
        Bind(canvas);
        if (gradients.TryGet(key, out var hit)) return hit.Tex;
        int tex = canvas.CreateTexture(make(), width, height, alphaOnly: false);
        TexturesCreated++;
        gradients.Set(key, (tex, (long)width * height * 4));
        Reap(canvas);
        return tex;
    }

    /// <summary>The kept path of a small shape (made once per key).</summary>
    internal ShapeTemplate Template(ShapeKey key, Func<ShapeTemplate> make)
    {
        if (templates.TryGet(key, out var t)) return t;
        t = make();
        templates.Set(key, t);
        return t;
    }
}

/// <summary>A small shape known by what it is, not by an object made for the call: a line by its run (dx, dy), an ellipse by its radii, a rounded rectangle by its size and radius.
/// Two lines of the same run anywhere on the screen, or in any frame, share one key (and so one mask).</summary>
internal readonly record struct ShapeKey(string Kind, double A, double B, double C);

/// <summary>The path of a <see cref="ShapeKey"/> in its own space, and its bounds there.</summary>
internal sealed record ShapeTemplate(PathGeometry Path, RectF Bounds);

/// <summary>The id a fill mask is kept under: the shape and the rule it was filled by.</summary>
internal readonly record struct FillId(object Shape, FillRule Rule);

/// <summary>The id a mask cut by a rounded clip is kept under: the shape's id and where it lands against the clips in force (<see cref="Sig"/>).</summary>
internal readonly record struct ClippedId(object Shape, string Sig);

/// <summary>What a cached gradient composite is made from: the shape (its id), the stroke pen when it is a stroke, the device scale, the brush by value (kind, points, stops) and,
/// when a rounded clip cut it, where. A brush built afresh every frame still hits. The brush's own <see cref="Brush.Opacity"/> is not in the key: it tints the draw.</summary>
internal readonly record struct GradientKey(object Shape, float Scale, string Brush, StrokePen? Pen, string? Clip);

/// <summary>
/// A per-frame drawing surface over a <see cref="Canvas2D"/> and an <see cref="IFontProvider"/>, shaped like WPF's <c>DrawingContext</c>:
/// draws run in the current coordinate space (double coordinates, mapped to the canvas's float pixels), and <see cref="PushTransform"/> /
/// <see cref="PushOpacity"/> / <see cref="PushClip(Rect)"/> stack in lockstep with the canvas. Rectangles, rounded rectangles, ellipses and gradients
/// go straight to the canvas's antialiased shapes; lines, arbitrary geometries, gradient pens and everything under a rounded clip are rasterised by
/// <see cref="Raster"/> (cached) and drawn as masks; text goes through the font provider's <see cref="GlyphAtlas"/>.
/// </summary>
public sealed class DrawingContext
{
    private readonly record struct Frame(Matrix2D Device, int Rounds);
    private readonly record struct RoundClip(Rect Local, double Radius, Matrix2D Dev, Matrix2D Inv, float Scale);

    private readonly Canvas2D canvas;
    private readonly IFontProvider fonts;
    private readonly DrawResources res;
    private readonly Stack<Frame> devStack = new();
    private readonly List<RoundClip> rounds = new();
    private Matrix2D device = Matrix2D.Identity;

    public DrawingContext(Canvas2D canvas, IFontProvider fonts, DrawResources resources)
    {
        this.canvas = canvas ?? throw new ArgumentNullException(nameof(canvas));
        this.fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
        res = resources ?? throw new ArgumentNullException(nameof(resources));
    }

    /// <summary>The canvas being drawn into (for the rare case an element needs it; prefer the methods here).</summary>
    public Canvas2D Canvas => canvas;
    public IFontProvider Fonts => fonts;

    // ---------------------------------------------------------------- state stack (in lockstep with the canvas)

    /// <summary>Apply <paramref name="m"/> (first, then the transform already in force) to everything drawn until the matching <see cref="Pop"/>.</summary>
    public void PushTransform(Matrix2D m)
    {
        devStack.Push(new Frame(device, rounds.Count));
        canvas.PushTransform(m);
        device = Matrix2D.Multiply(m, device);
    }

    /// <summary>Multiply the alpha of everything drawn until the matching <see cref="Pop"/> by <paramref name="opacity"/> (0..1).</summary>
    public void PushOpacity(double opacity)
    {
        devStack.Push(new Frame(device, rounds.Count));
        canvas.PushOpacity((float)opacity);
    }

    /// <summary>Clip everything drawn until the matching <see cref="Pop"/> to <paramref name="clip"/> (current coordinates). An axis-aligned scissor: the fast path.</summary>
    public void PushClip(Rect clip)
    {
        devStack.Push(new Frame(device, rounds.Count));
        canvas.PushClip(clip.ToRectF());
    }

    /// <summary>
    /// Clip to <paramref name="clip"/> with its corners rounded by <paramref name="radius"/> (0 or less: the plain scissor of <see cref="PushClip(Rect)"/>).
    /// Everything that is cut out as a mask (geometries, strokes, lines, gradient fills, and the rectangles and ellipses that reach a rounded corner) is clipped to
    /// the antialiased rounded shape, exactly, under any transform. <b>Text and images are cut to the rectangle only</b> (the canvas has no rounded clip of its own).
    /// </summary>
    public void PushClip(Rect clip, double radius)
    {
        PushClip(clip);
        if (!(radius > 0) || clip.IsEmpty || !device.TryInvert(out var inv)) return;
        rounds.Add(new RoundClip(clip, Math.Min(radius, Math.Min(clip.Width, clip.Height) / 2), device, inv, MathF.Sqrt(MathF.Abs(device.Determinant))));
    }

    /// <summary>Undo the latest push.</summary>
    public void Pop()
    {
        canvas.Pop();
        var f = devStack.Pop();
        device = f.Device;
        if (rounds.Count > f.Rounds) rounds.RemoveRange(f.Rounds, rounds.Count - f.Rounds);
    }

    // ---------------------------------------------------------------- shapes

    /// <summary>Fill and/or outline a rectangle. The pen is centred on the edge (WPF behaviour); for an inside border shrink the rectangle by half the thickness.</summary>
    public void DrawRectangle(Brush? fill, Pen? pen, Rect rect) => DrawRoundedRectangle(fill, pen, rect, 0, 0);

    /// <summary>
    /// Fill and/or outline a rounded rectangle. Only one corner radius is drawn (the renderer's shape takes a single radius); the smaller of the two is used.
    /// A <see cref="PaintBrush"/> fill paints itself clipped to the rectangle. A gradient pen is laid over the stroke.
    /// </summary>
    public void DrawRoundedRectangle(Brush? fill, Pen? pen, Rect rect, double radiusX, double radiusY)
    {
        var r = rect.ToRectF();
        float radius = (float)Math.Min(radiusX, radiusY);
        bool penned = pen is { Brush: not null } && pen.Thickness > 0;
        bool viaMask = UnderRoundedClip(rect, penned ? pen!.Thickness / 2 + 1 : 1);
        if (fill is PaintBrush paint)
        {
            PushClip(rect, radius);
            paint.Paint(this, rect);
            Pop();
        }
        else if (fill is not null)
        {
            if (viaMask || NeedsMask(fill)) FillTemplate(RRect(rect.Width, rect.Height, radius), rect.X, rect.Y, fill);
            else FillRect(r, radius, fill);
        }
        if (penned)
        {
            if (viaMask || pen!.Brush is GradientBrush { GradientStops.Count: > 0 }) StrokeTemplate(RRect(rect.Width, rect.Height, radius), rect.X, rect.Y, pen!);
            else canvas.StrokeRoundedRect(r, radius, (float)pen.Thickness, SolidOf(pen.Brush!));
        }
    }

    /// <summary>Fill and/or outline an ellipse centred on <paramref name="center"/> with radii <paramref name="radiusX"/>, <paramref name="radiusY"/>.</summary>
    public void DrawEllipse(Brush? fill, Pen? pen, Point center, double radiusX, double radiusY)
    {
        var box = new Rect(center.X - radiusX, center.Y - radiusY, 2 * radiusX, 2 * radiusY);
        if (fill is not null and not PaintBrush && radiusX > 0 && radiusY > 0)
        {
            bool viaMask = UnderRoundedClip(box, 1);
            if (viaMask || NeedsMask(fill) || (fill is GradientBrush { GradientStops.Count: > 0 } && radiusX != radiusY))
                FillTemplate(Ellipse(radiusX, radiusY), center.X, center.Y, fill);
            else if (fill is GradientBrush { GradientStops.Count: > 0 } gb)
                FillRect(box.ToRectF(), (float)radiusX, gb);        // a circle is a rounded rectangle of half its side: the canvas's own gradient shape, exact and no texture
            else canvas.FillEllipse((float)center.X, (float)center.Y, (float)radiusX, (float)radiusY, SolidOf(fill));
        }
        if (pen is { Brush: not null } && pen.Thickness > 0 && radiusX > 0 && radiusY > 0)
            StrokeTemplate(Ellipse(radiusX, radiusY), center.X, center.Y, pen);
    }

    /// <summary>Draw a straight line from <paramref name="p0"/> to <paramref name="p1"/> with the pen. A line of the same run (p1 - p0) shares one cut-out mask wherever it is and however often it is drawn.</summary>
    public void DrawLine(Pen pen, Point p0, Point p1)
    {
        ArgumentNullException.ThrowIfNull(pen);
        if (pen.Brush is null || !(pen.Thickness > 0)) return;
        StrokeTemplate(new ShapeKey("line", p1.X - p0.X, p1.Y - p0.Y, 0), p0.X, p0.Y, pen);
    }

    /// <summary>Fill and/or outline an arbitrary geometry (letters, card frames). The fill uses the geometry's <see cref="Geometry.FillRule"/>.</summary>
    public void DrawGeometry(Brush? fill, Pen? pen, Geometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var path = geometry.Path;
        bool filled = fill is not null and not PaintBrush;
        bool stroked = pen is { Brush: not null } && pen.Thickness > 0 && !path.IsEmpty;   // a flat (axis-aligned) path still has a real stroke; only a truly empty path draws nothing
        if (!filled && !stroked) return;
        var b = path.Bounds(Matrix2D.Identity);
        if (filled) FillShape(path, path, b, geometry.FillRule, 0, 0, fill!);
        if (stroked) StrokeShape(path, path, b, pen!, 0, 0);
    }

    // ---------------------------------------------------------------- text

    /// <summary>
    /// Draw one line of text with its top-left at <paramref name="origin"/> (as WPF <c>DrawText</c>). <paramref name="pixelSize"/> is the em height in pixels,
    /// <paramref name="bold"/> picks the weight, <paramref name="foreground"/> is a solid brush. Kerning on.
    /// </summary>
    public void DrawText(string text, bool bold, double pixelSize, Brush foreground, Point origin)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0) return;
        var atlas = fonts.Atlas(bold, pixelSize);
        canvas.PushTransform(Matrix2D.Identity); // no-op, keeps symmetry with atlas's own whole-pixel rounding
        atlas.Draw(canvas, text, (float)origin.X, (float)(origin.Y + atlas.Ascent), SolidOf(foreground), kern: true);
        canvas.Pop();
    }

    /// <summary>Draw an RGBA texture (made by <see cref="Canvas2D.CreateTexture"/>) stretched over <paramref name="rect"/>.</summary>
    public void DrawImage(int texture, Rect rect) =>
        canvas.DrawTexturedQuad(rect.ToRectF(), new RectF(0, 0, 1, 1), texture, ColorF.White);

    // ---------------------------------------------------------------- internals: canvas shapes

    private void FillRect(RectF r, float radius, Brush fill)
    {
        if (fill is GradientBrush gb && gb.GradientStops.Count > 0)
        {
            var stops = gb.ToRenderStops();
            if (gb is LinearGradientBrush lg)
            {
                float x0 = r.X + (float)lg.StartPoint.X * r.W, y0 = r.Y + (float)lg.StartPoint.Y * r.H;
                float x1 = r.X + (float)lg.EndPoint.X * r.W, y1 = r.Y + (float)lg.EndPoint.Y * r.H;
                canvas.FillRectLinearGradient(r, x0, y0, x1, y1, stops, radius);
                return;
            }
            if (gb is RadialGradientBrush rg)
            {
                float cx = r.X + (float)rg.Center.X * r.W, cy = r.Y + (float)rg.Center.Y * r.H;
                canvas.FillRectRadialGradient(r, cx, cy, (float)rg.RadiusX * r.W, (float)rg.RadiusY * r.H, stops, radius);
                return;
            }
        }
        canvas.FillRoundedRect(r, radius, SolidOf(fill));
    }

    /// <summary>True for a brush the canvas's own shapes cannot paint: a radial gradient whose origin is not its centre.</summary>
    private static bool NeedsMask(Brush brush) => brush is RadialGradientBrush { HasOwnOrigin: true, GradientStops.Count: > 0 };

    // ---------------------------------------------------------------- internals: small shapes kept by value

    private static ShapeKey RRect(double w, double h, double radius) => new("rrect", w, h, Math.Clamp(radius, 0, Math.Min(w, h) / 2));
    private static ShapeKey Ellipse(double rx, double ry) => new("ellipse", rx, ry, 0);

    private static ShapeTemplate BuildTemplate(ShapeKey k)
    {
        var g = new PathGeometry();
        switch (k.Kind)
        {
            case "ellipse":
                g.MoveTo(-k.A, 0).ArcTo(k.A, k.B, 0, false, true, k.A, 0).ArcTo(k.A, k.B, 0, false, true, -k.A, 0).Close();
                return new ShapeTemplate(g, new RectF((float)-k.A, (float)-k.B, (float)(2 * k.A), (float)(2 * k.B)));
            case "line":
                g.MoveTo(0, 0).LineTo(k.A, k.B);
                return new ShapeTemplate(g, g.Bounds(Matrix2D.Identity));
            default:
            {
                double w = k.A, h = k.B, r = k.C;
                if (r > 0)
                {
                    g.MoveTo(r, 0).LineTo(w - r, 0).ArcTo(r, r, 0, false, true, w, r).LineTo(w, h - r).ArcTo(r, r, 0, false, true, w - r, h)
                     .LineTo(r, h).ArcTo(r, r, 0, false, true, 0, h - r).LineTo(0, r).ArcTo(r, r, 0, false, true, r, 0).Close();
                }
                else g.MoveTo(0, 0).LineTo(w, 0).LineTo(w, h).LineTo(0, h).Close();
                return new ShapeTemplate(g, new RectF(0, 0, (float)w, (float)h));
            }
        }
    }

    private void FillTemplate(ShapeKey key, double ox, double oy, Brush fill)
    {
        var t = res.Template(key, () => BuildTemplate(key));
        FillShape(key, t.Path, t.Bounds, FillRule.NonZero, ox, oy, fill);
    }

    private void StrokeTemplate(ShapeKey key, double ox, double oy, Pen pen)
    {
        var t = res.Template(key, () => BuildTemplate(key));
        StrokeShape(key, t.Path, t.Bounds, pen, ox, oy);
    }

    // ---------------------------------------------------------------- internals: masks

    /// <summary>
    /// Fill a shape (identified by <paramref name="id"/>, its outline <paramref name="path"/> with bounds <paramref name="b"/> in its own space, placed so its own origin is at
    /// <paramref name="ox"/>, <paramref name="oy"/>): the coverage is cut once per (shape, rule, scale), then painted as a solid, or with a gradient laid over the bounds.
    /// </summary>
    private void FillShape(object id, PathGeometry path, RectF b, FillRule rule, double ox, double oy, Brush fill)
    {
        if (b.IsEmpty) return;
        float s = CutScale();
        if (!(s > 1e-6f)) return;
        var sid = new FillId(id, rule);
        var mask = res.Masks.GetOrAdd(sid, s, null, () =>
        {
            int w = (int)MathF.Ceiling(b.W * s) + 2, h = (int)MathF.Ceiling(b.H * s) + 2;
            var mr = Matrix2D.Multiply(Matrix2D.Translate(-b.X, -b.Y), Matrix2D.Scale(s, s));
            return Raster.Fill(path, rule, w, h, mr);
        });
        PaintMask(mask, sid, null, ox + b.X, oy + b.Y, s, fill, b.W, b.H, 0, 0);
    }

    /// <summary>Stroke a shape with the pen; a gradient pen is laid over the stroke's coverage (the brush runs over the geometry's bounds, as WPF maps a pen's brush).</summary>
    private void StrokeShape(object id, PathGeometry path, RectF b, Pen pen, double ox, double oy)
    {
        float s = CutScale();
        if (!(s > 1e-6f)) return;
        var sp = pen.ToStrokePen();
        double half = pen.Thickness * 0.5 + 1;
        double bx = b.X - half, by = b.Y - half, bw = b.W + 2 * half, bh = b.H + 2 * half;
        var mask = res.Masks.GetOrAdd(id, s, sp, () =>
        {
            int w = (int)MathF.Ceiling((float)bw * s) + 2, h = (int)MathF.Ceiling((float)bh * s) + 2;
            var mr = Matrix2D.Multiply(Matrix2D.Translate((float)-bx, (float)-by), Matrix2D.Scale(s, s));
            return Raster.Stroke(path, sp, w, h, mr);
        });
        PaintMask(mask, id, sp, ox + bx, oy + by, s, pen.Brush!, b.W, b.H, -half, -half);
    }

    /// <summary>
    /// Paint a coverage mask whose pixel (0,0) lies at (<paramref name="rx"/>, <paramref name="ry"/>) in the current space: cut by the rounded clips in force, then
    /// as a solid tint or, for a gradient, as the cached gradient composite. (<paramref name="gox"/>, <paramref name="goy"/>) is where the mask's origin lies against the
    /// brush's box (<paramref name="bw"/> x <paramref name="bh"/>).
    /// </summary>
    private void PaintMask(CoverageMask mask, object id, StrokePen? pen, double rx, double ry, float s, Brush brush, double bw, double bh, double gox, double goy)
    {
        if (mask.IsEmpty) return;
        string? clip = null;
        if (rounds.Count > 0)
        {
            mask = ClipMask(mask, id, pen, rx, ry, s, out clip);
            if (mask.IsEmpty) return;
        }
        if (brush is GradientBrush { GradientStops.Count: > 0 } gb) DrawGradientMask(id, pen, clip, mask, rx, ry, gox, goy, bw, bh, s, gb);
        else BlitMask(mask, rx, ry, s, SolidOf(brush));
    }

    private void BlitMask(CoverageMask mask, double originX, double originY, float s, ColorF tint)
    {
        if (mask.IsEmpty) return;
        int tex = res.TextureFor(canvas, mask);
        float lx = (float)(originX + mask.OffsetX / s);
        float ly = (float)(originY + mask.OffsetY / s);
        float lw = mask.Width / s, lh = mask.Height / s;
        canvas.DrawMask(tex, new RectF(lx, ly, lw, lh), new RectF(0, 0, 1, 1), tint);
    }

    // ---------------------------------------------------------------- internals: rounded clips

    /// <summary>The signed distance (clip units, negative inside) of a point from a rounded rectangle.</summary>
    private static double RoundedDistance(Rect r, double radius, double x, double y)
    {
        double hx = r.Width / 2, hy = r.Height / 2;
        double qx = Math.Abs(x - (r.X + hx)) - hx + radius, qy = Math.Abs(y - (r.Y + hy)) - hy + radius;
        double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
        return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - radius;
    }

    /// <summary>How much of the device pixel centred on (<paramref name="dx"/>, <paramref name="dy"/>) a clip lets through (0..1, antialiased).</summary>
    private static double ClipCoverage(RoundClip c, double dx, double dy)
    {
        var (lx, ly) = c.Inv.TransformPoint((float)dx, (float)dy);
        return Math.Clamp(0.5 - RoundedDistance(c.Local, c.Radius, lx, ly) * c.Scale, 0, 1);
    }

    /// <summary>True when every point of the current-space rectangle is at least a pixel inside every rounded clip (a rounded rectangle is convex: its corners say).</summary>
    private bool InsideRounds(double x0, double y0, double x1, double y1)
    {
        foreach (var c in rounds)
        {
            foreach (var (px, py) in new[] { (x0, y0), (x1, y0), (x0, y1), (x1, y1) })
            {
                var (dx, dy) = device.TransformPoint((float)px, (float)py);
                var (lx, ly) = c.Inv.TransformPoint(dx, dy);
                if (RoundedDistance(c.Local, c.Radius, lx, ly) * c.Scale > -1) return false;
            }
        }
        return true;
    }

    /// <summary>True when a rounded clip is in force and a shape in <paramref name="box"/> (grown by <paramref name="grow"/>) may reach outside it.</summary>
    private bool UnderRoundedClip(Rect box, double grow) =>
        rounds.Count > 0 && !InsideRounds(box.X - grow, box.Y - grow, box.Right + grow, box.Bottom + grow);

    /// <summary>The mask cut by the rounded clips in force (itself when it lies wholly inside them). Cached by where it lands, so a still shape under a still clip is cut once.</summary>
    private CoverageMask ClipMask(CoverageMask mask, object id, StrokePen? pen, double rx, double ry, float s, out string? sig)
    {
        double x0 = rx + mask.OffsetX / s, y0 = ry + mask.OffsetY / s;
        if (InsideRounds(x0, y0, x0 + mask.Width / s, y0 + mask.Height / s)) { sig = null; return mask; }
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append(inv, $"{rx:R},{ry:R}|{Mx(device)}");
        foreach (var c in rounds) sb.Append(inv, $"|{c.Local.X:R},{c.Local.Y:R},{c.Local.Width:R},{c.Local.Height:R},{c.Radius:R},{Mx(c.Dev)}");
        string made = sb.ToString();
        sig = made;
        return res.Masks.GetOrAdd(new ClippedId(id, made), s, pen, () => Multiply(mask, rx, ry, s));
    }

    private static string Mx(Matrix2D m) => string.Create(CultureInfo.InvariantCulture, $"{m.M11:R},{m.M12:R},{m.M21:R},{m.M22:R},{m.Dx:R},{m.Dy:R}");

    private CoverageMask Multiply(CoverageMask mask, double rx, double ry, float s)
    {
        var alpha = new byte[mask.Alpha.Length];
        for (int j = 0; j < mask.Height; j++)
            for (int i = 0; i < mask.Width; i++)
            {
                byte a = mask.Alpha[j * mask.Width + i];
                if (a == 0) continue;
                double lx = rx + (mask.OffsetX + i + 0.5) / s, ly = ry + (mask.OffsetY + j + 0.5) / s;
                var (dx, dy) = device.TransformPoint((float)lx, (float)ly);
                double cov = 1;
                foreach (var c in rounds)
                {
                    cov *= ClipCoverage(c, dx, dy);
                    if (cov <= 0) break;
                }
                alpha[j * mask.Width + i] = (byte)Math.Round(a * cov);
            }
        return new CoverageMask(alpha, mask.Width, mask.Height, mask.OffsetX, mask.OffsetY);
    }

    // ---------------------------------------------------------------- internals: gradients over a mask

    /// <summary>
    /// Draw a coverage mask filled with a gradient: the RGBA texture (gradient per pixel x coverage) is built once per (shape, pen, scale, brush, clip) and
    /// drawn as a textured quad. The brush is laid over a box of <paramref name="bw"/> x <paramref name="bh"/> whose top-left is (<paramref name="gox"/>, <paramref name="goy"/>)
    /// from the mask's origin; the brush's Opacity tints the draw.
    /// </summary>
    private void DrawGradientMask(object shape, StrokePen? pen, string? clip, CoverageMask mask, double rx, double ry, double gox, double goy, double bw, double bh, float s, GradientBrush gb)
    {
        var key = new GradientKey(shape, s, GradientSignature(gb), pen, clip);
        int tex = res.GradientTextureFor(canvas, key, () => GradientPixels(mask, gox, goy, bw, bh, s, gb), mask.Width, mask.Height);
        float lx = (float)(rx + mask.OffsetX / s);
        float ly = (float)(ry + mask.OffsetY / s);
        float o = (float)Math.Clamp(gb.Opacity, 0, 1);
        canvas.DrawTexturedQuad(new RectF(lx, ly, mask.Width / s, mask.Height / s), new RectF(0, 0, 1, 1), tex, new ColorF(1, 1, 1, o));
    }

    private static string GradientSignature(GradientBrush gb)
    {
        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        if (gb is LinearGradientBrush lg) sb.Append(inv, $"L{lg.StartPoint.X},{lg.StartPoint.Y},{lg.EndPoint.X},{lg.EndPoint.Y}");
        else if (gb is RadialGradientBrush rg) sb.Append(inv, $"R{rg.Center.X},{rg.Center.Y},{rg.RadiusX},{rg.RadiusY},{rg.GradientOrigin.X},{rg.GradientOrigin.Y}");
        foreach (var st in gb.GradientStops) sb.Append(inv, $"|{st.Offset}:{st.Color.R},{st.Color.G},{st.Color.B},{st.Color.A}");
        return sb.ToString();
    }

    /// <summary>
    /// Straight-alpha RGBA8 (top row first) for <paramref name="mask"/>: each pixel's centre is put in the brush's 0..1 space over the box
    /// <paramref name="bw"/> x <paramref name="bh"/> (the mask's origin lies at (<paramref name="gox"/>, <paramref name="goy"/>) in the box's units; linear: the projection on
    /// Start to End; radial: the distance from Center in units of RadiusX/RadiusY, as the canvas's own rectangle gradients, or - when the brush has its own
    /// <see cref="RadialGradientBrush.GradientOrigin"/> - the share of the way from that origin out to the ellipse, as WPF); the stops are read as the canvas does (sorted,
    /// ends extended, straight colours mixed); alpha is multiplied by the coverage.
    /// </summary>
    private static byte[] GradientPixels(CoverageMask mask, double gox, double goy, double bw, double bh, float s, GradientBrush gb)
    {
        var stops = new (float Offset, ColorF Color)[gb.GradientStops.Count];
        for (int i = 0; i < stops.Length; i++) stops[i] = ((float)gb.GradientStops[i].Offset, gb.GradientStops[i].Color.ToColorF());
        for (int i = 1; i < stops.Length; i++) // stable insertion sort by offset, as the canvas does
        {
            var k = stops[i];
            int j = i - 1;
            while (j >= 0 && stops[j].Offset > k.Offset) { stops[j + 1] = stops[j]; j--; }
            stops[j + 1] = k;
        }

        var lin = gb as LinearGradientBrush;
        var rad = gb as RadialGradientBrush;
        double sx = lin?.StartPoint.X ?? 0, sy = lin?.StartPoint.Y ?? 0;
        double ex = lin?.EndPoint.X ?? 0, ey = lin?.EndPoint.Y ?? 0;
        double ldx = ex - sx, ldy = ey - sy, len2 = ldx * ldx + ldy * ldy;
        double cx = rad?.Center.X ?? 0, cy = rad?.Center.Y ?? 0;
        double rrx = rad?.RadiusX ?? 1, rry = rad?.RadiusY ?? 1;
        bool origin = rad is { HasOwnOrigin: true } && rrx > 0 && rry > 0;
        double ou = 0, ov = 0;
        if (origin)
        {
            ou = (rad!.GradientOrigin.X - cx) / rrx;
            ov = (rad.GradientOrigin.Y - cy) / rry;
            double len = Math.Sqrt(ou * ou + ov * ov);
            if (len > 0.999) { ou *= 0.999 / len; ov *= 0.999 / len; }      // an origin on or beyond the ellipse is held just inside it
        }

        var rgba = new byte[mask.Width * mask.Height * 4];
        for (int j = 0; j < mask.Height; j++)
        {
            double y = bh > 0 ? (goy + (mask.OffsetY + j + 0.5) / s) / bh : 0;
            for (int i = 0; i < mask.Width; i++)
            {
                byte cov = mask.Alpha[j * mask.Width + i];
                if (cov == 0) continue;
                double x = bw > 0 ? (gox + (mask.OffsetX + i + 0.5) / s) / bw : 0;
                double t;
                if (lin is not null) t = len2 > 1e-12 ? ((x - sx) * ldx + (y - sy) * ldy) / len2 : 0;
                else if (origin) t = FromOrigin((x - cx) / rrx, (y - cy) / rry, ou, ov);
                else t = rrx > 0 && rry > 0 ? Math.Sqrt(((x - cx) / rrx) * ((x - cx) / rrx) + ((y - cy) / rry) * ((y - cy) / rry)) : 1;
                var c = StopColor(stops, (float)Math.Clamp(t, 0, 1));
                int o = (j * mask.Width + i) * 4;
                rgba[o] = ToByte(c.R);
                rgba[o + 1] = ToByte(c.G);
                rgba[o + 2] = ToByte(c.B);
                rgba[o + 3] = ToByte(Math.Clamp(c.A, 0f, 1f) * (cov / 255f));
            }
        }
        return rgba;
    }

    /// <summary>The share (0 at the origin, 1 on the unit circle) of the way along the ray from the origin (<paramref name="ou"/>, <paramref name="ov"/>) through the point (u, v) to the circle.</summary>
    private static double FromOrigin(double u, double v, double ou, double ov)
    {
        double dx = u - ou, dy = v - ov, dd = dx * dx + dy * dy;
        if (dd < 1e-12) return 0;
        double od = ou * dx + ov * dy, oo = ou * ou + ov * ov;
        double k = (-od + Math.Sqrt(Math.Max(0, od * od - dd * (oo - 1)))) / dd;       // the point on the circle is origin + k * (p - origin)
        return k > 1e-12 ? 1.0 / k : 1;
    }

    private static ColorF StopColor((float Offset, ColorF Color)[] st, float t)
    {
        if (t <= st[0].Offset) return st[0].Color;
        for (int k = 1; k < st.Length; k++)
        {
            if (t > st[k].Offset) continue;
            float span = st[k].Offset - st[k - 1].Offset;
            float f = span > 1e-6f ? (t - st[k - 1].Offset) / span : 1f;
            var a = st[k - 1].Color;
            var c = st[k].Color;
            return new ColorF(a.R + (c.R - a.R) * f, a.G + (c.G - a.G) * f, a.B + (c.B - a.B) * f, a.A + (c.A - a.A) * f);
        }
        return st[^1].Color;
    }

    private static byte ToByte(float v) => (byte)(Math.Clamp(v, 0f, 1f) * 255f + 0.5f);

    /// <summary>The device-pixels-per-unit of the current transform (for rasterising masks at the right resolution).</summary>
    public float Scale() => MathF.Sqrt(MathF.Abs(device.Determinant));

    /// <summary>What is drawn now grows, shrinks or turns: its shapes are cut out at a few sizes only and the graphics card makes them fit. Cut out at each size on the way, every frame would
    /// cut all of them anew, and a big duel would not come near 60 frames a second.</summary>
    public bool Moves { get; set; }

    /// <summary>Draws a picture that is made once for its <paramref name="id"/> and size and then kept: <paramref name="make"/> is asked for its pixels (as <see cref="Lettering.Paint"/>) at so
    /// many a unit. False under a rounded clip, which cuts shapes only: nothing was drawn.</summary>
    internal bool DrawKept(object id, Rect rect, Func<float, int, int, byte[]> make)
    {
        if (rounds.Count > 0) return false;
        float s = CutScale();
        if (!(s > 1e-6f)) return true;
        int w = (int)Math.Ceiling(rect.Width * s), h = (int)Math.Ceiling(rect.Height * s);
        int tex = res.GradientTextureFor(canvas, new GradientKey(id, s, "", null, null), () => make(s, w, h), w, h);
        double x = rect.X, y = rect.Y;
        if (!Moves && device is { M12: 0, M21: 0, M11: > 0, M22: > 0 })       // what stands still lies on whole pixels: sharp
        {
            var (dx, dy) = device.TransformPoint((float)x, (float)y);
            (x, y) = (x + (MathF.Round(dx) - dx) / device.M11, y + (MathF.Round(dy) - dy) / device.M22);
        }
        DrawImage(tex, new Rect(x, y, w / s, h / s));
        return true;
    }

    /// <summary>The size a shape is cut out at.</summary>
    private float CutScale() => Moves ? (float)PaintedArt.StepAbove(Scale()) : Scale();

    private static ColorF SolidOf(Brush brush)
    {
        double o = Math.Clamp(brush.Opacity, 0, 1);
        if (brush is SolidColorBrush s)
        {
            var c = s.Color.ToColorF();
            return new ColorF(c.R, c.G, c.B, c.A * (float)o);
        }
        if (brush is GradientBrush gb && gb.GradientStops.Count > 0)
        {
            // A gradient used where only a solid will do (text): the middle stop, a fair stand-in.
            var c = gb.GradientStops[gb.GradientStops.Count / 2].Color.ToColorF();
            return new ColorF(c.R, c.G, c.B, c.A * (float)o);
        }
        return ColorF.Transparent;
    }
}
