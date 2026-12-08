using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>Brushes, fonts and glyph geometries for the whole app, from the pure <see cref="Palette"/>. The one place a
/// hex string becomes a WPF brush, so the palette stays WPF-free and testable.</summary>
internal static class Theme
{
    public static readonly FontFamily Heading = new("Trebuchet MS, Candara, Segoe UI");
    public static readonly FontFamily Body = new("Candara, Segoe UI");

    private static readonly Dictionary<string, SolidColorBrush> BrushCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<IconKind, Geometry> GeometryCache = new();

    public static SolidColorBrush Brush(string hex)
    {
        if (BrushCache.TryGetValue(hex, out var b)) return b;
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        BrushCache[hex] = brush;
        return brush;
    }

    public static SolidColorBrush Blend(string hex, string onto, double amount)
    {
        var a = (Color)ColorConverter.ConvertFromString(hex);
        var b = (Color)ColorConverter.ConvertFromString(onto);
        byte Mix(byte x, byte y) => (byte)Math.Round(x * amount + y * (1 - amount));
        var c = Color.FromRgb(Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B));
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }

    public static Geometry Glyph(IconKind kind)
    {
        if (GeometryCache.TryGetValue(kind, out var g)) return g;
        var geo = Geometry.Parse(IconGeometry.Path(kind));
        geo.Freeze();
        GeometryCache[kind] = geo;
        return geo;
    }

    // Shared brushes.
    public static SolidColorBrush Felt => Brush(Palette.Felt);
    public static SolidColorBrush Felt2 => Brush(Palette.Felt2);
    public static SolidColorBrush FeltDeep => Brush(Palette.FeltDeep);
    public static SolidColorBrush Paper => Brush(Palette.Paper);
    public static SolidColorBrush Ink => Brush(Palette.Ink);
    public static SolidColorBrush Gold => Brush(Palette.Gold);
    public static SolidColorBrush Muted => Brush(Palette.Muted);

    /// <summary>The words of the menu pages a little larger, as in the menus of Wizard101 (user, 2026-12-05). Used by <see cref="PageParts.Text"/>;
    /// the duel and the card pages keep their sizes, they are laid out to the pixel.</summary>
    public const double TextScale = 1.12;

    public static TextBlock Label(string text, double size, FontFamily? family = null, string? colour = null, bool bold = false)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontFamily = family ?? Body,
            Foreground = Brush(colour ?? Palette.Paper),
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
        };
        TextOptions.SetTextFormattingMode(tb, TextFormattingMode.Ideal);
        Typography.SetNumeralStyle(tb, FontNumeralStyle.Lining);   // lining figures everywhere (app2d-spec §3)
        return tb;
    }
}
