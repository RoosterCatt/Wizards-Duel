using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// One round sigil disc laid into the ring, the wizard stands on it. It carries an engraved mark of our own and the sign of the place, and along its near
/// (front) arc the wizard's pips (<see cref="PipOrb"/>). The disc lights gold when its wizard is acting and glows when it may be targeted. Drawn squashed
/// (in perspective). The Gl2D twin of the WPF <c>SigilDisc</c>.
/// <para>The mouse: the disc is hit where it is drawn (the ellipse), not in its whole box, and only once <see cref="Element.IsHitTestVisible"/> is switched
/// on (as the WPF ring does). <see cref="Clicked"/>, <see cref="MouseEntered"/> and <see cref="MouseLeft"/> stand for WPF's <c>MouseLeftButtonDown</c>,
/// <c>MouseEnter</c> and <c>MouseLeave</c>. The dashed ring of a disc that may be targeted is made of separate dashes (the toolkit's pen has no dash style).</para>
/// </summary>
public sealed class SigilDisc : Element
{
    private string colour = "#c8452b";
    private int team, mark = 1;
    private IReadOnlyList<PipMark> pips = Array.Empty<PipMark>();
    private bool acting, targetable, defeated, picked;

    private static readonly SolidColorBrush Shade = Faded(DoodleRender.Ink, 0.45), GoldGlow = Faded(Palette.Gold, 0.55), GoldDash = Faded(Palette.Gold, 0.85), Dark = Faded("#0b1c1d", 0.4);

    /// <summary>The shapes that depend on the size and the place's mark, kept until either changes.</summary>
    private sealed record Shapes(double W, double H, int Mark, double Pen, Geometry Shadow, Geometry Disc, Geometry Rim, Geometry Dashes, Geometry Engraving, Geometry Ticks);
    private Shapes? shapes;

    public SigilDisc() => IsHitTestVisible = false;

    /// <summary>The disc was clicked (the left button went down on it).</summary>
    public event Action? Clicked;
    public event Action? MouseEntered;
    public event Action? MouseLeft;

    public void Set(string colourHex, int team, int mark, IReadOnlyList<PipMark> pips, bool acting, bool targetable, bool defeated, bool picked = false)
    {
        colour = colourHex;
        this.team = team;
        this.mark = mark;
        this.pips = pips;
        this.acting = acting;
        this.targetable = targetable;
        this.defeated = defeated;
        this.picked = picked;
    }

    protected override bool HitSelf(Point p)
    {
        var b = RenderBounds;
        if (b.Width <= 0 || b.Height <= 0) return false;
        double dx = (p.X - (b.X + b.Width / 2)) / (b.Width / 2), dy = (p.Y - (b.Y + b.Height / 2)) / (b.Height / 2);
        return dx * dx + dy * dy <= 1;
    }

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != ArcanaDuel.Render.Windowing.MouseButton.Left) return;
        Clicked?.Invoke();
        e.Handled = true;
    }

    public override void OnMouseEnter(MouseEventArgs e) => MouseEntered?.Invoke();
    public override void OnMouseLeave(MouseEventArgs e) => MouseLeft?.Invoke();

    public override void OnRender(DrawingContext dc)
    {
        double w = RenderBounds.Width, h = RenderBounds.Height;
        if (w <= 0 || h <= 0) return;
        if (NewLook.On)
        {
            DuelLook.Disc(new LookBoard(dc, RenderBounds), w, h, colour, pips, new Marked(acting, targetable, picked), defeated);
            return;
        }
        if (shapes is not { } s || s.W != w || s.H != h || s.Mark != mark) shapes = s = Cut(w, h, mark);
        var c = new Point(w / 2, h / 2);
        double rx = w / 2 - 2, ry = h / 2 - 2, pen = s.Pen;
        dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));

        // Shadow, then the stone disc tinted a little toward the school.
        var ink = CardShapes.RoundPen(DoodleRender.Ink, pen);
        dc.DrawGeometry(GlTheme.Ink, ink, s.Shadow);
        dc.DrawGeometry(GlTheme.Blend(colour, "#f3e6c8", 0.42), ink, s.Disc);

        // Target glow (outer) and acting gold / quiet rim.
        if (picked)
        {
            dc.DrawEllipse(GoldGlow, null, c, rx, ry);
            dc.DrawGeometry(null, CardShapes.RoundPen(Palette.Gold, 7), s.Rim);
        }
        else if (targetable) dc.DrawGeometry(null, new Pen(GoldDash, 4, LineCap.Flat, LineJoin.Miter), s.Dashes);
        if (acting) dc.DrawGeometry(null, CardShapes.RoundPen(Palette.Gold, 4), s.Rim);

        // Engraved sigil ring + the sign of the place.
        dc.DrawGeometry(null, new Pen(Shade, 1.3), s.Engraving);
        dc.DrawGeometry(null, new Pen(Shade, 1.1), s.Ticks);
        PlaceSign.Draw(dc, PlaceSign.Name(team, mark), c, Math.Max(8, rx * 0.36), Shade, Shade, 0.5);

        if (defeated) { dc.DrawEllipse(Dark, null, c, rx, ry); dc.Pop(); return; }

        // Pips as gems along the near (front) arc: as on the plate.
        int n = pips.Count;
        if (n > 0)
        {
            double spread = Math.Min(1.3, 0.34 * n);
            for (int i = 0; i < n; i++)
            {
                double t = n == 1 ? 0 : (i / (double)(n - 1) - 0.5) * 2;   // -1..1
                double a = Math.PI / 2 + t * spread;                       // centred on the bottom
                var p = new Point(c.X + rx * 0.9 * Math.Cos(a), c.Y + ry * 0.9 * Math.Sin(a));
                PipOrb.Draw(dc, p, Math.Max(3.6, ry * 0.16), pips[i]);
            }
        }
        dc.Pop();
    }

    private static Shapes Cut(double w, double h, int mark)
    {
        var c = new Point(w / 2, h / 2);
        double rx = w / 2 - 2, ry = h / 2 - 2;
        double pen = Math.Clamp(ry / 14, 1.4, 3.2);
        var ticks = new PathGeometry();
        for (int i = 0; i < 12; i++)
        {
            double a = i * Math.PI / 6;
            ticks.MoveTo(c.X + rx * 0.72 * Math.Cos(a), c.Y + ry * 0.72 * Math.Sin(a)).LineTo(c.X + rx * 0.84 * Math.Cos(a), c.Y + ry * 0.84 * Math.Sin(a));
        }
        return new Shapes(w, h, mark, pen,
            RingPieces.Wobbly(new Point(c.X, c.Y + ry * 0.10), rx - pen, ry * 0.92 - pen, mark, 0.01),
            RingPieces.Wobbly(c, rx - pen, ry - pen, mark, 0.01),
            RingPieces.Wobbly(c, rx - 1, ry - 1, mark, 0.01),
            RingPieces.DashedEllipse(c, rx, ry, 2 * 4, 1.6 * 4),
            RingPieces.Wobbly(c, rx * 0.62, ry * 0.62, mark + 2, 0.012),
            new Geometry(ticks));
    }

    private static SolidColorBrush Faded(string hex, double opacity) => new(Color.Parse(hex)) { Opacity = opacity };
}
