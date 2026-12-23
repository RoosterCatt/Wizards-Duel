using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;

namespace ArcanaDuel.App.Ui;

/// <summary>What one can do in a duel, as Wizard101 shows it (the user's picture of Pass, Draw and Flee): a small board of brown wood with a thin yellow rim and
/// fat yellow capitals. When it cannot be used the wood is dark, the rim dull and the letters grey. Drawn by us, see <see cref="Lettering"/>.</summary>
internal sealed class CombatButton : ActionButton
{
    /// <summary>The board of Pass, Draw and Flee.</summary>
    public const double BoardWidth = 176, BoardHeight = 50;

    private readonly Face _face;

    public CombatButton(string text, double height = BoardHeight) : base("", false, board: false)
    {
        _face = new Face { Height = height };
        Content = _face;
        Padding = new Thickness(0);
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        FocusVisualStyle = null;
        Text = text;
        ToolTipService.SetShowOnDisabled(this, true);
        IsEnabledChanged += (_, _) => _face.InvalidateVisual();
    }

    public string Text
    {
        get => _face.Text;
        set
        {
            if (_face.Text == value) return;
            _face.Text = value;
            AutomationProperties.SetName(this, value);
        }
    }

    /// <summary>Why not, on the hover. The board says by itself that it is off, so it is not made pale besides.</summary>
    public override void SetReason(string? reason)
    {
        base.SetReason(reason);
        Opacity = 1;
    }

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); _face.InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); _face.InvalidateVisual(); }
    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e) { base.OnIsPressedChanged(e); _face.InvalidateVisual(); }

    private sealed class Face : FrameworkElement
    {
        private string _text = "";
        private Lettering? _letters;

        public string Text
        {
            get => _text;
            set
            {
                _text = value;
                _letters = null;
                InvalidateMeasure();
                InvalidateVisual();
            }
        }

        private Lettering Letters => _letters ??= new Lettering(_text, Height * 0.5, 1.12);

        // As wide as the three of the picture, wider only for a longer word.
        protected override Size MeasureOverride(Size available) => new(Math.Max(Height * BoardWidth / BoardHeight, Letters.Width + Height * 0.9), Height);

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            var button = (CombatButton)((FrameworkElement)VisualTreeHelper.GetParent(this)).TemplatedParent;
            bool on = button.IsEnabled, over = on && button.IsMouseOver;
            if (NewLook.On)
            {
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
                DuelLook.Button(new LookBoard(dc, this), _text, w, h, DuelLook.ButtonColour(_text), on, over, on && button.IsPressed);
                return;
            }
            double rim = h * 0.055, down = on && button.IsPressed ? h * 0.04 : 0;

            dc.PushTransform(new TranslateTransform(0, down));
            dc.DrawRectangle(Theme.Brush("#1d0f05"), null, new Rect(0, 0, w, h));
            dc.DrawRectangle(Theme.Brush(on ? over ? "#fff06a" : "#ecd21e" : "#7d6c1c"), null, new Rect(rim * 0.6, rim * 0.6, w - rim * 1.2, h - rim * 1.2));
            var wood = new Rect(rim * 1.7, rim * 1.7, w - rim * 3.4, h - rim * 3.4);
            dc.DrawRectangle(on ? over ? WoodOver : Wood : WoodOff, null, wood);
            dc.DrawRectangle(on ? Edges : EdgesOff, null, wood);
            // Stains, always in the same places.
            dc.PushClip(new RectangleGeometry(wood));
            for (int i = 0; i < 16; i++)
            {
                double x = wood.X + wood.Width * Frac(i * 0.618 + 0.07), y = wood.Y + wood.Height * (i % 2 == 0 ? Frac(i * 0.37) * 0.25 : 1 - Frac(i * 0.41) * 0.25);
                dc.DrawEllipse(Stain, null, new Point(x, y), h * (0.05 + 0.09 * Frac(i * 0.77)), h * (0.04 + 0.06 * Frac(i * 0.53)));
            }
            dc.Pop();

            double x0 = (w - Math.Min(Letters.Width, w - h * 0.4)) / 2, y0 = (h - Letters.Height) / 2;
            var edge = new Pen(Theme.Brush(on ? "#5a2c07" : "#1f130b"), h * 0.07) { LineJoin = PenLineJoin.Round };
            edge.Freeze();
            Letters.Draw(dc, x0, y0, Theme.Brush(on ? over ? "#fffbb0" : "#ffee00" : "#a9afa4"), edge, w - h * 0.4);
            dc.Pop();
        }

        private static double Frac(double x) => x - Math.Floor(x);

        private static readonly Brush Wood = Across("#a35a14", "#c8761a", "#a85c14"), WoodOver = Across("#bb6c1c", "#e08c26", "#bd6e1c"), WoodOff = Across("#43291a", "#55331f", "#43291a"),
            Edges = Vignette(0.5), EdgesOff = Vignette(0.4), Stain = Dark(0.13);

        private static Brush Across(string a, string b, string c)
        {
            Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0.1), EndPoint = new Point(1, 0.9) };
            g.GradientStops.Add(new GradientStop(C(a), 0)); g.GradientStops.Add(new GradientStop(C(b), 0.45)); g.GradientStops.Add(new GradientStop(C(c), 1));
            g.Freeze();
            return g;
        }

        private static Brush Vignette(double most)
        {
            var g = new RadialGradientBrush { RadiusX = 0.62, RadiusY = 0.85 };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 40, 18, 4), 0.55)); g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * most), 40, 18, 4), 1));
            g.Freeze();
            return g;
        }

        private static Brush Dark(double most)
        {
            var g = new RadialGradientBrush(Color.FromArgb((byte)(255 * most * 2), 30, 12, 2), Color.FromArgb(0, 30, 12, 2));
            g.Freeze();
            return g;
        }
    }
}
