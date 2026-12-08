using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A line of the game's own hand-cut capitals (<see cref="Letters"/>), as the WPF <c>LetteredText</c>: each letter's path strings are
/// <b>stroked</b> with a broad flat-cap, miter-join pen (the stroke is the letter, as a hand-drawn glyph), with a darker edge drawn behind.
/// The pen is as broad on a small letter as on a capital, so it reads as cut by hand. This is what the demo's button words are drawn with.
/// </summary>
public sealed class LetteredText : Element
{
    /// <summary>The cap height of a capital, in device-independent units.</summary>
    public double LetterHeight { get; set; } = 16;

    /// <summary>How broad the pen is against the usual one (the WPF element uses 1.15).</summary>
    public double Heavy { get; set; } = 1.15;

    public string Text { get; set; } = "";
    public Brush Foreground { get; set; } = SolidColorBrush.Hex("#fbeed2");

    /// <summary>The dark edge drawn behind the fill; null for none.</summary>
    public Brush? EdgeBrush { get; set; } = SolidColorBrush.Hex("#2a0a0a");

    private string built = "\u0000";
    private double builtHeight;
    private readonly List<Geometry> glyphs = new();
    private double contentWidth;

    private void Build()
    {
        if (built == Text && builtHeight == LetterHeight) return;
        built = Text;
        builtHeight = LetterHeight;
        glyphs.Clear();
        contentWidth = 0;
        if (string.IsNullOrEmpty(Text) || !Letters.CanWrite(Text)) return;

        double k = LetterHeight / 10.0;
        var (placed, width) = Letters.Set(Text);
        contentWidth = width * k;
        foreach (var (x, size, lines) in placed)
        {
            // Map the 10-high letter box into element-local units: scale by k*size, shift small letters down to sit on the baseline.
            var m = new Matrix2D((float)(k * size), 0, 0, (float)(k * size), (float)(x * k), (float)((1 - size) * LetterHeight));
            glyphs.Add(new Geometry(Transform(PathGeometry.Parse(lines), m)));
        }
    }

    private double PenWidth => Letters.Pen * Heavy * (LetterHeight / 10.0);

    protected override Size MeasureOverride(Size availableSize)
    {
        Build();
        if (glyphs.Count == 0 && Text.Length > 0) return Size.Empty;
        double pad = PenWidth + 2;
        return new Size(contentWidth + pad, LetterHeight + pad);
    }

    protected override Size ArrangeOverride(Size finalSize) => finalSize;

    public override void OnRender(DrawingContext dc)
    {
        Build();
        if (glyphs.Count == 0) return;
        double half = PenWidth * 0.5 + 1.5;
        dc.PushTransform(Matrix2D.Translate((float)(RenderBounds.X + half), (float)(RenderBounds.Y + half)));
        foreach (var g in glyphs)
        {
            if (EdgeBrush is not null)
                dc.DrawGeometry(null, new Pen(EdgeBrush, PenWidth + 2.2, LineCap.Flat, LineJoin.Miter, 2.2), g);
            dc.DrawGeometry(null, new Pen(Foreground, PenWidth, LineCap.Flat, LineJoin.Miter, 2.2), g);
        }
        dc.Pop();
    }

    // A copy of the path with every point run through the affine (curves kept; PathGeometry has no transform of its own).
    private static PathGeometry Transform(PathGeometry src, Matrix2D m)
    {
        var g = new PathGeometry();
        foreach (var sp in src.SubPaths)
        {
            var s = Apply(m, sp.Start);
            g.MoveTo(s.X, s.Y);
            foreach (var seg in sp.Segments)
            {
                var e = Apply(m, seg.End);
                switch (seg.Kind)
                {
                    case SegmentKind.Line: g.LineTo(e.X, e.Y); break;
                    case SegmentKind.Quad:
                        var c = Apply(m, seg.C1);
                        g.QuadTo(c.X, c.Y, e.X, e.Y);
                        break;
                    default:
                        var a = Apply(m, seg.C1);
                        var b = Apply(m, seg.C2);
                        g.CubicTo(a.X, a.Y, b.X, b.Y, e.X, e.Y);
                        break;
                }
            }
            if (sp.Closed) g.Close();
        }
        return g;
    }

    private static PointD Apply(Matrix2D m, PointD p)
        => new(p.X * m.M11 + p.Y * m.M21 + m.Dx, p.X * m.M12 + p.Y * m.M22 + m.Dy);
}
