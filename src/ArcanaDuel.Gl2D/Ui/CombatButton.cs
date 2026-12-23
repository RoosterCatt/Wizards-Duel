using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using System;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// What one can do in a duel (Pass, Draw, Flee, Cast, Cancel), the Gl2D twin of the WPF <c>CombatButton</c>: a small board of brown wood with a thin yellow rim and
/// fat yellow capitals. When it cannot be used the wood is dark, the rim dull and the letters grey; under the mouse it is brighter; pressed it sits a little lower.
/// The wood has dry-brush stains in the same places every time and a darker rim round its edge.
/// </summary>
public sealed class CombatButton : ActionButton
{
    /// <summary>The board of Pass, Draw and Flee.</summary>
    public const double BoardWidth = 176, BoardHeight = 50;

    private readonly double height;

    public CombatButton(string text, double height = BoardHeight) : base("", false, board: false)
    {
        this.height = height;
        Padding = new Thickness(0);
        Focusable = true;
        Text = text;
    }

    /// <summary>Why not, on the hover. The board says by itself that it is off, so it is not made pale besides.</summary>
    public override void SetReason(string? reason)
    {
        base.SetReason(reason);
        Opacity = 1;
    }

    private Lettering Words => Lettering.Of(Text, height * 0.5, 1.12);

    // As wide as the three of the picture, wider only for a longer word.
    protected override Size MeasureOverride(Size available) => new(Math.Max(height * BoardWidth / BoardHeight, Words.Width + height * 0.9), height);

    public override void OnRender(DrawingContext dc)
    {
        var b = RenderBounds;
        double w = b.Width, h = b.Height;
        if (w <= 0 || h <= 0) return;
        bool on = IsEnabled, over = IsOver;
        if (NewLook.On)
        {
            DuelLook.Button(new LookBoard(dc, b), Text, w, h, DuelLook.ButtonColour(Text), on, over, on && IsPressed);
            return;
        }
        double rim = h * 0.055, down = on && IsPressed ? h * 0.04 : 0;

        dc.PushTransform(Matrix2D.Translate((float)b.X, (float)(b.Y + down)));
        dc.DrawRectangle(GlTheme.Brush("#1d0f05"), null, new Rect(0, 0, w, h));
        dc.DrawRectangle(GlTheme.Brush(on ? over ? "#fff06a" : "#ecd21e" : "#7d6c1c"), null, new Rect(rim * 0.6, rim * 0.6, w - rim * 1.2, h - rim * 1.2));
        var wood = new Rect(rim * 1.7, rim * 1.7, w - rim * 3.4, h - rim * 3.4);
        dc.DrawRectangle(on ? over ? WoodOver : Wood : WoodOff, null, wood);
        dc.DrawRectangle(on ? Edges : EdgesOff, null, wood);
        // Stains, always in the same places.
        dc.PushClip(wood);
        for (int i = 0; i < 16; i++)
        {
            double x = wood.X + wood.Width * Frac(i * 0.618 + 0.07), y = wood.Y + wood.Height * (i % 2 == 0 ? Frac(i * 0.37) * 0.25 : 1 - Frac(i * 0.41) * 0.25);
            dc.DrawEllipse(Stain, null, new Point(x, y), h * (0.05 + 0.09 * Frac(i * 0.77)), h * (0.04 + 0.06 * Frac(i * 0.53)));
        }
        dc.Pop();

        var letters = Words;
        if (!letters.IsEmpty)
        {
            double x0 = (w - Math.Min(letters.Width, w - h * 0.4)) / 2, y0 = (h - letters.Height) / 2;
            letters.Draw(dc, x0, y0, GlTheme.Brush(on ? over ? "#fffbb0" : "#ffee00" : "#a9afa4"), GlTheme.Brush(on ? "#5a2c07" : "#1f130b"), h * 0.07, w - h * 0.4);
        }
        dc.Pop();
    }

    private static double Frac(double x) => x - Math.Floor(x);

    private static readonly Brush Wood = Across("#a35a14", "#c8761a", "#a85c14"), WoodOver = Across("#bb6c1c", "#e08c26", "#bd6e1c"), WoodOff = Across("#43291a", "#55331f", "#43291a"),
        Edges = Vignette(0.5), EdgesOff = Vignette(0.4), Stain = ChromeKit.Radial("#1e0c02", 0.26, "#1e0c02", 0);

    private static Brush Across(string a, string b, string c) => ChromeKit.Across(a, b, c, new Point(0, 0.1), new Point(1, 0.9), 0.45);

    private static Brush Vignette(double most)
    {
        var g = new RadialGradientBrush { RadiusX = 0.62, RadiusY = 0.85 };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 40, 18, 4), 0.55));
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * most), 40, 18, 4), 1));
        return g;
    }
}
