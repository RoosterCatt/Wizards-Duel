using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>A pack of cards of a draft, drawn as a foil pack with crimped ends (user, 2026-12-05: "visuals for each pack"). Our own drawing:
/// the colour and emblem of its kind, its name across the bottom. The mouse on it shows five cards it can hold.</summary>
internal sealed class PackArt : Grid
{
    public const double PackWidth = 92, PackHeight = 132;

    public PackArt(PackKind kind, double scale = 1)
    {
        Kind = kind;
        Width = PackWidth * scale;
        Height = PackHeight * scale;
        Children.Add(new PackFoil(kind));
        if (kind.Theme == PackTheme.School)
        {
            var mark = CardBrowser.SchoolMark(kind.School!, 40 * scale);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            mark.VerticalAlignment = VerticalAlignment.Top;
            mark.Margin = new Thickness(0, 34 * scale, 0, 0);
            mark.IsHitTestVisible = false;
            Children.Add(mark);
        }
        var name = new TextBlock
        {
            Text = Short(kind), FontFamily = Theme.Heading, FontWeight = FontWeights.Bold, FontSize = 13 * scale, Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6 * scale, 0, 6 * scale, 22 * scale), IsHitTestVisible = false,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 0, ShadowDepth = 1.4, Opacity = 0.9 },
        };
        if (!NewLook.On) Children.Add(name);       // the new pack has its name in our own letters
        AutomationProperties.SetName(this, kind.Name);
    }

    public PackKind Kind { get; }

    /// <summary>The words on the pack: the school, or the kind without "pack".</summary>
    internal static string Short(PackKind kind) => kind.Theme switch
    {
        PackTheme.School => $"{Palette.SchoolName(kind.School)} {kind.Level}",
        _ => kind.Name.Replace(" pack", "", StringComparison.Ordinal),
    };

    /// <summary>Shows a few cards the pack can hold while the mouse rests on it; made only when first shown.</summary>
    public PackArt WithPreview(ContentPack pack, int level)
    {
        var tip = new ToolTip { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), HasDropShadow = false };
        ToolTip = tip;
        ToolTipService.SetInitialShowDelay(this, 250);
        ToolTipService.SetShowDuration(this, int.MaxValue);
        ToolTipService.SetPlacement(this, System.Windows.Controls.Primitives.PlacementMode.Bottom);
        ToolTipOpening += (_, _) => tip.Content ??= Preview(pack, Kind, level);
        Cursor = System.Windows.Input.Cursors.Help;
        return this;
    }

    /// <summary>Five cards that can be in a pack of this kind, on a board with its name.</summary>
    internal static FrameworkElement Preview(ContentPack pack, PackKind kind, int level)
    {
        var all = new StackPanel();
        all.Children.Add(Theme.Label(kind.Name, 18, Theme.Heading, Palette.Paper, bold: true));
        all.Children.Add(Theme.Label("It can hold cards like these:", 14, Theme.Body, "#cfe0d8").With(t => t.Margin = new Thickness(0, 2, 0, 6)));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var spell in Draft.Preview(pack, kind, level))
        {
            var card = new CardControl { IsHitTestVisible = false, Margin = new Thickness(3), LayoutTransform = new ScaleTransform(0.6, 0.6) };
            card.Update(DisplayModels.Face(new CardView(0, spell, false, true), level), selected: false);
            row.Children.Add(card);
        }
        all.Children.Add(row);
        return new Border
        {
            Child = all, Background = Theme.Felt, BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(12),
        };
    }

    /// <summary>The emblem of its kind for <see cref="PackLook"/>.</summary>
    internal static string Emblem(PackKind kind) => kind.Theme == PackTheme.AllCards ? "all" : kind.Theme.ToString().ToLowerInvariant();

    internal static string Colour(PackKind kind) => kind.Theme switch
    {
        PackTheme.School => Palette.SchoolColour(kind.School!),
        PackTheme.Shadow => "#4a3a78",
        PackTheme.Fusion => "#c4672b",
        PackTheme.Minion => "#4f8f3c",
        PackTheme.Enchant => "#2e7fae",
        PackTheme.AllCards => "#b98a22",
        PackTheme.Support => "#8a3b52",
        PackTheme.Universal => "#c9b037",
        _ => "#6f8483",
    };
}

/// <summary>The foil of a pack: a body in the colour of its kind, crimped ends, a shine and, for a pack of a theme, its emblem.</summary>
internal sealed class PackFoil : FrameworkElement
{
    private readonly PackKind _kind;

    public PackFoil(PackKind kind) => _kind = kind;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        if (NewLook.On)
        {
            PackLook.Draw(new LookBoard(dc, this), w / PackLook.W, PackArt.Colour(_kind), PackArt.Emblem(_kind), PackArt.Short(_kind));
            return;
        }
        var colour = (Color)ColorConverter.ConvertFromString(PackArt.Colour(_kind));
        Color Shade(double f) => Color.FromRgb((byte)Math.Clamp(colour.R * f, 0, 255), (byte)Math.Clamp(colour.G * f, 0, 255), (byte)Math.Clamp(colour.B * f, 0, 255));
        var ink = new Pen(new SolidColorBrush(Color.FromRgb(0x2a, 0x1b, 0x10)), 1.6);
        double crimp = h * 0.1;

        // The body.
        var body = new LinearGradientBrush(Shade(1.25), Shade(0.7), new Point(0, 0), new Point(1, 1));
        dc.DrawRoundedRectangle(body, ink, new Rect(1, crimp - 2, w - 2, h - 2 * crimp + 4), 4, 4);

        // Crimped ends: a band with teeth.
        foreach (bool top in new[] { true, false })
        {
            double y0 = top ? 1 : h - crimp - 1;
            var band = new StreamGeometry();
            using (var g = band.Open())
            {
                int teeth = 9;
                double step = (w - 2) / teeth, edge = top ? y0 : y0 + crimp, inner = top ? y0 + crimp : y0;
                g.BeginFigure(new Point(1, inner), true, true);
                for (int i = 0; i < teeth; i++)
                {
                    g.LineTo(new Point(1 + step * (i + 0.5), edge), true, false);
                    g.LineTo(new Point(1 + step * (i + 1), edge + (top ? 3 : -3)), true, false);
                }
                g.LineTo(new Point(w - 1, inner), true, false);
            }
            band.Freeze();
            dc.DrawGeometry(new SolidColorBrush(Shade(0.85)), ink, band);
            for (double x = 6; x < w - 4; x += 5)
                dc.DrawLine(new Pen(new SolidColorBrush(Shade(0.6)), 1), new Point(x, y0 + crimp * 0.3), new Point(x, y0 + crimp * 0.8));
        }

        // A shine across the foil.
        var shine = new StreamGeometry();
        using (var g = shine.Open())
        {
            g.BeginFigure(new Point(w * 0.15, crimp), true, true);
            g.LineTo(new Point(w * 0.42, crimp), true, false);
            g.LineTo(new Point(w * 0.05, h * 0.62), true, false);
            g.LineTo(new Point(1, h * 0.62), true, false);
            g.LineTo(new Point(1, h * 0.36), true, false);
        }
        shine.Freeze();
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)), null, shine);

        // The emblem of a theme, in a pale disc; a school pack shows its school mark over this instead.
        var centre = new Point(w / 2, crimp + 20 + h * 0.13);
        double r = Math.Min(w, h) * 0.22;
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(_kind.Theme == PackTheme.School ? (byte)0 : (byte)210, 0xf4, 0xe8, 0xc8)), _kind.Theme == PackTheme.School ? null : ink, centre, r, r);
        var mark = new SolidColorBrush(Shade(0.75));
        var line = new Pen(mark, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        switch (_kind.Theme)
        {
            case PackTheme.Shadow:          // a crescent
                var moon = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(centre, r * 0.65, r * 0.65),
                    new EllipseGeometry(new Point(centre.X + r * 0.35, centre.Y - r * 0.2), r * 0.55, r * 0.55));
                dc.DrawGeometry(mark, null, moon);
                break;
            case PackTheme.Fusion:          // two rings that meet
                dc.DrawEllipse(null, line, new Point(centre.X - r * 0.25, centre.Y), r * 0.42, r * 0.42);
                dc.DrawEllipse(null, line, new Point(centre.X + r * 0.25, centre.Y), r * 0.42, r * 0.42);
                break;
            case PackTheme.Minion:          // a little helper: a head with two eyes
                dc.DrawEllipse(mark, null, new Point(centre.X, centre.Y + r * 0.1), r * 0.5, r * 0.45);
                dc.DrawEllipse(Brushes.White, null, new Point(centre.X - r * 0.18, centre.Y), r * 0.12, r * 0.12);
                dc.DrawEllipse(Brushes.White, null, new Point(centre.X + r * 0.18, centre.Y), r * 0.12, r * 0.12);
                dc.DrawLine(line, new Point(centre.X - r * 0.3, centre.Y - r * 0.3), new Point(centre.X - r * 0.45, centre.Y - r * 0.65));
                dc.DrawLine(line, new Point(centre.X + r * 0.3, centre.Y - r * 0.3), new Point(centre.X + r * 0.45, centre.Y - r * 0.65));
                break;
            case PackTheme.Enchant:         // a sparkle
                for (int i = 0; i < 4; i++)
                {
                    double a = i * Math.PI / 4;
                    double len = i % 2 == 0 ? r * 0.7 : r * 0.4;
                    dc.DrawLine(line, new Point(centre.X - Math.Cos(a) * len, centre.Y - Math.Sin(a) * len), new Point(centre.X + Math.Cos(a) * len, centre.Y + Math.Sin(a) * len));
                }
                break;
            case PackTheme.Support:         // a shield with a sword up the middle
            {
                var shield = new StreamGeometry();
                using (var g = shield.Open())
                {
                    g.BeginFigure(new Point(centre.X - r * 0.48, centre.Y - r * 0.5), true, true);
                    g.LineTo(new Point(centre.X + r * 0.48, centre.Y - r * 0.5), true, false);
                    g.LineTo(new Point(centre.X + r * 0.44, centre.Y + r * 0.05), true, false);
                    g.QuadraticBezierTo(new Point(centre.X + r * 0.3, centre.Y + r * 0.45), new Point(centre.X, centre.Y + r * 0.66), true, false);
                    g.QuadraticBezierTo(new Point(centre.X - r * 0.3, centre.Y + r * 0.45), new Point(centre.X - r * 0.44, centre.Y + r * 0.05), true, false);
                }
                shield.Freeze();
                dc.DrawGeometry(null, line, shield);
                dc.DrawLine(line, new Point(centre.X, centre.Y - r * 0.78), new Point(centre.X, centre.Y + r * 0.42));
                dc.DrawLine(line, new Point(centre.X - r * 0.2, centre.Y - r * 0.3), new Point(centre.X + r * 0.2, centre.Y - r * 0.3));
                break;
            }
            case PackTheme.Universal:       // a five-pointed star
            {
                var star = new StreamGeometry();
                using (var g = star.Open())
                    for (int i = 0; i < 10; i++)
                    {
                        double rad = i % 2 == 0 ? r * 0.72 : r * 0.3;
                        double a = -Math.PI / 2 + i * Math.PI / 5;
                        var pt = new Point(centre.X + Math.Cos(a) * rad, centre.Y + Math.Sin(a) * rad);
                        if (i == 0) g.BeginFigure(pt, true, true);
                        else g.LineTo(pt, true, false);
                    }
                star.Freeze();
                dc.DrawGeometry(mark, null, star);
                break;
            }
            case PackTheme.AllCards:        // three cards in a fan
            case PackTheme.Basic:           // one plain card
                int cards = _kind.Theme == PackTheme.Basic ? 1 : 3;
                for (int i = 0; i < cards; i++)
                {
                    double angle = cards == 1 ? 0 : (i - 1) * 18;
                    dc.PushTransform(new RotateTransform(angle, centre.X, centre.Y + r * 0.5));
                    dc.DrawRoundedRectangle(Brushes.White, new Pen(mark, 1.6), new Rect(centre.X - r * 0.32, centre.Y - r * 0.5, r * 0.64, r * 0.95), 2, 2);
                    dc.Pop();
                }
                break;
        }
    }
}

/// <summary>A number with a round minus and plus, as the level of the duels.</summary>
internal sealed class NumberPick : StackPanel
{
    private readonly TextBlock _number = Theme.Label("", 18, Theme.Heading, Sketch.Letters, bold: true);
    private readonly int _min, _max;
    private int _value;

    public event Action<int>? Changed;

    public NumberPick(int value, int min, int max, string id, string tip)
    {
        (_min, _max, _value) = (min, max, Math.Clamp(value, min, max));
        Orientation = Orientation.Horizontal;
        Background = Brushes.Transparent;
        ToolTip = tip;
        var lower = new StartScreen.PickButton("−", 38, "Fewer");
        var higher = new StartScreen.PickButton("+", 38, "More");
        foreach (var round in new[] { lower, higher }) { round.CornerRadius = new CornerRadius(19); round.Height = 38; round.Padding = new Thickness(0, 4, 0, 5); }
        AutomationProperties.SetAutomationId(lower, id + "Lower");
        AutomationProperties.SetAutomationId(higher, id + "Higher");
        lower.Tapped += () => Pick(_value - 1);
        higher.Tapped += () => Pick(_value + 1);
        // The wheel must never change the value, only scroll the page (user, 0.8.4.1, item 13): no MouseWheel handler, so it bubbles to the ScrollViewer.
        _number.Width = 40;
        _number.TextAlignment = TextAlignment.Center;
        _number.VerticalAlignment = VerticalAlignment.Center;
        _number.Margin = new Thickness(0, 0, 6, 0);
        Children.Add(lower);
        Children.Add(_number);
        Children.Add(higher);
        _number.Text = $"{_value}";
    }

    public int Value => _value;

    private void Pick(int value)
    {
        value = Math.Clamp(value, _min, _max);
        if (value == _value) return;
        _value = value;
        _number.Text = $"{value}";
        Changed?.Invoke(value);
    }
}

/// <summary>The packs of a draft on a stack, all torn open at once (user, 2026-12-05): the crimped tops fly off, the packs drop away and the
/// cards fan up. Lies over the page that holds the cards; a click ends it, and it ends by itself.</summary>
internal sealed class PackRip : Grid
{
    public const double Seconds = 1.9;
    private readonly DispatcherTimer _end = new() { Interval = TimeSpan.FromSeconds(Seconds + 0.25) };

    /// <summary>It has ended and taken itself off the page.</summary>
    public event Action? Done;

    public PackRip(IReadOnlyList<PackKind> kinds)
    {
        Background = new SolidColorBrush(Color.FromArgb(0xd8, 0x08, 0x14, 0x12));
        Cursor = System.Windows.Input.Cursors.Hand;
        var stage = new Canvas { Width = 600, Height = 420, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Children.Add(new Viewbox { Child = stage, StretchDirection = StretchDirection.DownOnly });
        var words = Theme.Label($"Opening {PageParts.Count(kinds.Count, "pack")}...", 26, Theme.Heading, Palette.Paper, bold: true);
        words.HorizontalAlignment = HorizontalAlignment.Center;
        words.VerticalAlignment = VerticalAlignment.Bottom;
        words.Margin = new Thickness(0, 0, 0, 40);
        Children.Add(words);

        double scale = 1.6, pw = PackArt.PackWidth * scale, ph = PackArt.PackHeight * scale;
        double x0 = 300 - pw / 2, y0 = 150 - ph / 2 + kinds.Count * 2.5;
        var rip = TimeSpan.FromSeconds(0.55);
        // Card backs that fan up out of the stack.
        for (int i = 0; i < Math.Min(9, kinds.Count * Draft.CardsInPack); i++)
        {
            var back = new Border
            {
                Width = 64, Height = 92, CornerRadius = new CornerRadius(6), Background = Theme.Brush("#2c3f7a"), BorderBrush = Theme.Brush("#e9d39a"),
                BorderThickness = new Thickness(2.5), Opacity = 0, RenderTransformOrigin = new Point(0.5, 1),
            };
            Canvas.SetLeft(back, 300 - 32);
            Canvas.SetTop(back, 150);
            stage.Children.Add(back);
            var turn = new RotateTransform(0);
            var lift = new TranslateTransform(0, 0);
            back.RenderTransform = new TransformGroup { Children = { turn, lift } };
            double angle = (i - 4) * 13;
            var at = TimeSpan.FromSeconds(0.75 + i * 0.04);
            back.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.2)) { BeginTime = at });
            turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, angle, TimeSpan.FromSeconds(0.6)) { BeginTime = at, EasingFunction = new BackEase { Amplitude = 0.4 } });
            lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -120, TimeSpan.FromSeconds(0.6)) { BeginTime = at, EasingFunction = new CubicEase() });
        }
        // The stack, the bottom pack first. Every pack is two parts: its top, torn off, and the rest.
        for (int i = kinds.Count - 1; i >= 0; i--)
        {
            double x = x0 + (i % 2 == 0 ? -1 : 1) * Math.Min(i, 6) * 1.5, y = y0 - i * 5;
            var tear = ph * 0.2;
            var rest = new PackArt(kinds[i], scale) { Clip = new RectangleGeometry(new Rect(0, tear, pw, ph - tear)) };
            var top = new PackArt(kinds[i], scale) { Clip = new RectangleGeometry(new Rect(0, 0, pw, tear)), RenderTransformOrigin = new Point(0.9, 0.1) };
            foreach (var part in new FrameworkElement[] { rest, top })
            {
                Canvas.SetLeft(part, x);
                Canvas.SetTop(part, y);
                stage.Children.Add(part);
            }
            var fly = new TranslateTransform();
            var spin = new RotateTransform();
            top.RenderTransform = new TransformGroup { Children = { spin, fly } };
            fly.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, 160 + i * 9, rip) { EasingFunction = new QuadraticEase() });
            fly.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -140 - i * 6, rip) { EasingFunction = new QuadraticEase() });
            spin.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 40 + i * 5, rip));
            top.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, rip) { BeginTime = TimeSpan.FromSeconds(0.25) });
            var drop = new TranslateTransform();
            rest.RenderTransform = drop;
            drop.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 220, TimeSpan.FromSeconds(0.7)) { BeginTime = TimeSpan.FromSeconds(0.6), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
            rest.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.5)) { BeginTime = TimeSpan.FromSeconds(0.85) });
        }
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.3)) { BeginTime = TimeSpan.FromSeconds(Seconds - 0.3) });
        MouseLeftButtonDown += (_, e) => { End(); e.Handled = true; };
        _end.Tick += (_, _) => End();
        _end.Start();
    }

    /// <summary>Ends now and takes itself off the page.</summary>
    public void End()
    {
        _end.Stop();
        if (Parent is Panel panel) panel.Children.Remove(this);
        Done?.Invoke();
        Done = null;
    }
}
