using System;
using System.Collections.Concurrent;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The Gl2D twin of the WPF game's <c>Theme</c> (brushes and glyph geometries from the pure <see cref="Palette"/> and <see cref="IconGeometry"/>): the
/// one place a hex string becomes a <see cref="SolidColorBrush"/> and an <see cref="IconKind"/> becomes a <see cref="Geometry"/>. Fonts are not here (see <see cref="UiFonts"/>).
/// <para>The brushes and geometries handed out are shared and cached: read them, never change one (set <see cref="Brush.Opacity"/> or a colour on a brush of your own).</para>
/// </summary>
public static class GlTheme
{
    private static readonly ConcurrentDictionary<string, SolidColorBrush> BrushCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<IconKind, Geometry> GeometryCache = new();

    /// <summary>The shared solid brush of a WPF-style colour string (<c>#rgb</c>, <c>#argb</c>, <c>#rrggbb</c>, <c>#aarrggbb</c>), cached by the string (case-insensitive).</summary>
    public static SolidColorBrush Brush(string hex) => BrushCache.GetOrAdd(hex, h => SolidColorBrush.Hex(h));

    /// <summary>A new solid brush that is <paramref name="amount"/> of <paramref name="hex"/> over <paramref name="onto"/> (per channel, rounded; opaque), as the WPF theme's blend.</summary>
    public static SolidColorBrush Blend(string hex, string onto, double amount)
    {
        var a = Color.Parse(hex);
        var b = Color.Parse(onto);
        byte Mix(byte x, byte y) => (byte)Math.Round(x * amount + y * (1 - amount));
        return new SolidColorBrush(Color.FromRgb(Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B)));
    }

    /// <summary>The shared geometry of an icon's glyph (0..100 box, even-odd), cut from <see cref="IconGeometry.Path"/>.</summary>
    public static Geometry Glyph(IconKind kind) => GeometryCache.GetOrAdd(kind, k => ParseGeometry(IconGeometry.Path(k)));

    /// <summary>
    /// A geometry from a WPF path string, including its optional leading fill-rule command: <c>F0</c> is even-odd, <c>F1</c> non-zero (the default).
    /// <see cref="Geometry.Parse"/> alone does not know that command, and the game's glyph and sign paths start with it.
    /// </summary>
    public static Geometry ParseGeometry(string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        string s = data.TrimStart();
        var rule = ArcanaDuel.Render.Draw2D.FillRule.NonZero;
        if (s.Length >= 2 && s[0] == 'F' && (s[1] == '0' || s[1] == '1'))
        {
            rule = s[1] == '0' ? ArcanaDuel.Render.Draw2D.FillRule.EvenOdd : ArcanaDuel.Render.Draw2D.FillRule.NonZero;
            s = s[2..];
        }
        var g = Geometry.Parse(s);
        g.FillRule = rule;
        return g;
    }

    // Shared brushes, as the WPF theme has them.
    public static SolidColorBrush Felt => Brush(Palette.Felt);
    public static SolidColorBrush Felt2 => Brush(Palette.Felt2);
    public static SolidColorBrush FeltDeep => Brush(Palette.FeltDeep);
    public static SolidColorBrush Paper => Brush(Palette.Paper);
    public static SolidColorBrush Ink => Brush(Palette.Ink);
    public static SolidColorBrush Gold => Brush(Palette.Gold);
    public static SolidColorBrush Muted => Brush(Palette.Muted);
}
