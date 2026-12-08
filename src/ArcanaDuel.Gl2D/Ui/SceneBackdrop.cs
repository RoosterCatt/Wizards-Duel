using System;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Helpers for showing the duel's circle as a quiet backdrop on the start and end screens (the Gl2D twin of the WPF <c>SceneBackdrop</c>). The gutter fitting
/// and the strip's growth that WPF does there with <c>SizeChanged</c> and a <c>LayoutTransform</c> are done by the page's own layout (<see cref="StartScreen"/>).</summary>
public static class SceneBackdrop
{
    /// <summary>The look of a column that sits in a side gutter of the circle scene.</summary>
    public static void StylePanel(StickerBorder panel, HorizontalAlignment side)
    {
        panel.HorizontalAlignment = side;
        panel.VerticalAlignment = VerticalAlignment.Center;
        panel.Margin = new Thickness(10);
        panel.Padding = new Thickness(7, 7, 7, 8);
        panel.CornerRadius = new CornerRadius(10);
        panel.Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9);
        panel.BorderBrush = GlTheme.Brush(Sketch.RimDull);
        panel.BorderThickness = new Thickness(2);
    }

    /// <summary>A small round medallion with a school's emblem on it (the school's colour; grey for Random).</summary>
    public static Border Medallion(string? schoolId, double size)
    {
        string colour = Palette.SchoolColour(schoolId);
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), BorderThickness = new Thickness(2),
            Background = GlTheme.Blend(colour, "#0e2426", 0.5), BorderBrush = GlTheme.Brush(colour),
            Padding = new Thickness(0),
            Child = new SchoolMarkGlyph(schoolId ?? "random", GlTheme.Blend(colour, Palette.Paper, 0.38).Color) { Margin = new Thickness(size * 0.17) },
        };
    }
}
