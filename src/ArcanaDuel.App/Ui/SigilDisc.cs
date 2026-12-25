using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Media;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.App.Ui;

/// <summary>One round sigil disc laid into the ring, the wizard stands on it. It carries an engraved mark of our own and
/// the sign of the place, and along its near (front) arc the wizard's pips (<see cref="PipOrb"/>). The disc lights gold when its wizard is acting and glows when it may be targeted. Drawn
/// squashed (in perspective) with <see cref="DrawingContext"/>.</summary>
internal sealed class SigilDisc : FrameworkElement
{
    private string _colour = "#c8452b";
    private int _team, _mark = 1;
    private IReadOnlyList<PipMark> _pips = Array.Empty<PipMark>();
    private bool _acting, _targetable, _defeated, _picked, _isSet;

    public SigilDisc() => IsHitTestVisible = false;

    public void Set(string colourHex, int team, int mark, IReadOnlyList<PipMark> pips, bool acting, bool targetable, bool defeated, bool picked = false)
    {
        if (_isSet && (_colour, _team, _mark, _acting, _targetable, _defeated, _picked) == (colourHex, team, mark, acting, targetable, defeated, picked) && _pips.SequenceEqual(pips)) return;
        _isSet = true;
        _colour = colourHex;
        _team = team;
        _mark = mark;
        _pips = pips;
        _acting = acting;
        _targetable = targetable;
        _defeated = defeated;
        _picked = picked;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        if (NewLook.On)
        {
            DuelLook.Disc(new LookBoard(dc, this), w, h, _colour, _pips, new Marked(_acting, _targetable, _picked), _defeated);
            return;
        }
        var c = new Point(w / 2, h / 2);
        double rx = w / 2 - 2, ry = h / 2 - 2;

        // Shadow, then the stone disc tinted a little toward the school.
        double pen = Math.Clamp(ry / 14, 1.4, 3.2);
        dc.DrawGeometry(Theme.Brush(DoodlePart.Ink), DoodlePart.RoundPen(DoodlePart.Ink, pen), DoodlePart.Wobbly(new Point(c.X, c.Y + ry * 0.10), rx - pen, ry * 0.92 - pen, _mark, 0.01));
        dc.DrawGeometry(Theme.Brush(Mix(_colour, "#f3e6c8", 0.42)), DoodlePart.RoundPen(DoodlePart.Ink, pen), DoodlePart.Wobbly(c, rx - pen, ry - pen, _mark, 0.01));

        // Target glow (outer) and acting gold / quiet rim.
        if (_picked)
        {
            dc.DrawEllipse(Fill(Palette.Gold, 0.55), null, c, rx, ry);
            dc.DrawGeometry(null, DoodlePart.RoundPen(Palette.Gold, 7), DoodlePart.Wobbly(c, rx - 1, ry - 1, _mark, 0.01));
        }
        else if (_targetable) dc.DrawEllipse(null, new Pen(Fill(Palette.Gold, 0.85), 4) { DashStyle = new DashStyle(new double[] { 2, 1.6 }, 0) }, c, rx, ry);
        if (_acting) dc.DrawGeometry(null, DoodlePart.RoundPen(Palette.Gold, 4), DoodlePart.Wobbly(c, rx - 1, ry - 1, _mark, 0.01));

        // Engraved sigil ring + the sign of the place.
        var ink = Fill(DoodlePart.Ink, 0.45);
        dc.DrawGeometry(null, new Pen(ink, 1.3), DoodlePart.Wobbly(c, rx * 0.62, ry * 0.62, _mark + 2, 0.012));
        for (int i = 0; i < 12; i++)
        {
            double a = i * Math.PI / 6;
            var p0 = new Point(c.X + rx * 0.72 * Math.Cos(a), c.Y + ry * 0.72 * Math.Sin(a));
            var p1 = new Point(c.X + rx * 0.84 * Math.Cos(a), c.Y + ry * 0.84 * Math.Sin(a));
            dc.DrawLine(new Pen(ink, 1.1), p0, p1);
        }
        PlaceSign.Draw(dc, PlaceSign.Name(_team, _mark), c, Math.Max(8, rx * 0.36), ink, ink, 0.5);

        if (_defeated) { dc.DrawEllipse(Fill("#0b1c1d", 0.4), null, c, rx, ry); return; }

        // Pips as gems along the near (front) arc: as on the plate.
        int n = _pips.Count;
        if (n == 0) return;
        double spread = Math.Min(1.3, 0.34 * n);
        for (int i = 0; i < n; i++)
        {
            double t = n == 1 ? 0 : (i / (double)(n - 1) - 0.5) * 2;   // -1..1
            double a = Math.PI / 2 + t * spread;                       // centred on the bottom
            var p = new Point(c.X + rx * 0.9 * Math.Cos(a), c.Y + ry * 0.9 * Math.Sin(a));
            PipOrb.Draw(dc, this, p, Math.Max(3.6, ry * 0.16), _pips[i]);
        }
    }

    private static SolidColorBrush Fill(string hex, double opacity)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    private static string Mix(string hex, string onto, double amount)
    {
        var a = (Color)ColorConverter.ConvertFromString(hex);
        var b = (Color)ColorConverter.ConvertFromString(onto);
        byte M(byte x, byte y) => (byte)Math.Round(x * amount + y * (1 - amount));
        return $"#{M(a.R, b.R):X2}{M(a.G, b.G):X2}{M(a.B, b.B):X2}";
    }
}
