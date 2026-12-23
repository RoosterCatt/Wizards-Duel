using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The Gl2D twin of the WPF <c>NameTip</c>: what the mouse on a name plate shows, on parchment: who it is and everything on them, the same ones once with
/// "x2" (user, 2026-12-05, item 2: "+35% to ice, x2"). <see cref="For"/> gives the card as an element; its <c>ToString()</c> is the same
/// in one line, so it also works as a tooltip of the host that shows only text (<see cref="Element.ToolTip"/>).
/// </summary>
public static class NameTip
{
    internal const string Ink = "#2a1b10", Faint = "#6b4f2a";

    /// <summary>The card for <paramref name="w"/>; <paramref name="who"/> is the line under the name ("Fire wizard, level 50: 2 pips").</summary>
    public static NameTipCard For(WizardChrome w, string who)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(who);
        var all = new StackPanel { MaxWidth = 360 };
        var plain = new List<string>();
        string line = who.StartsWith(w.Name + ", ", StringComparison.Ordinal) ? who[(w.Name.Length + 2)..] : who;
        all.Children.Add(Text(w.Name, 17, bold: true, Ink));
        all.Children.Add(Text(line, 13, bold: false, Faint));
        plain.Add($"{w.Name}, {line}");
        foreach (string weak in w.Weaknesses)
        {
            all.Children.Add(Text(weak, 14, bold: true, Ink, top: 4));
            plain.Add(weak);
        }
        foreach (string extra in w.TipLines)
        {
            all.Children.Add(Text(extra, 14, bold: true, Ink, top: 4));
            plain.Add(extra);
        }
        var groups = DisplayModels.Grouped(w.Effects);
        if (groups.Count == 0) all.Children.Add(Text("Nothing on them.", 13, bold: false, Faint, top: 6));
        Section(all, plain, "Helping them", groups.Where(g => g.Chip.IsBuff && !g.Chip.IsDebuff));
        Section(all, plain, "Against them", groups.Where(g => g.Chip.IsDebuff));
        Section(all, plain, "Also", groups.Where(g => !g.Chip.IsBuff && !g.Chip.IsDebuff));
        return new NameTipCard(all, string.Join("; ", plain));
    }

    private static void Section(StackPanel into, List<string> plain, string title, IEnumerable<(EffectChip Chip, int Count)> groups)
    {
        var list = groups.ToArray();
        if (list.Length == 0) return;
        into.Children.Add(Text(title, 13, bold: true, Faint, top: 7));
        foreach (var (chip, count) in list)
        {
            var words = new StackPanel();
            string counted = DisplayModels.Counted(chip, count);
            words.Children.Add(Text(counted, 14, bold: true, Ink));
            words.Children.Add(Text(chip.Sentence, 12, bold: false, Faint));
            var glyph = new GlyphView
            {
                Data = GlTheme.Glyph(chip.Icon), Fill = GlTheme.Brush(chip.ColourHex), Stroke = GlTheme.Brush(Ink), StrokeThickness = 0.6,
                Width = 15, Height = 15, Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Top,
            };
            into.Children.Add(new GlyphRow(glyph, words) { Margin = new Thickness(0, 2, 0, 0) });
            plain.Add($"{counted}: {chip.Sentence}");
        }
    }

    private static TextBlock Text(string text, double size, bool bold, string colour, double top = 0) => new()
    {
        Text = text, FontSize = size, FontWeight = bold ? FontWeight.Bold : FontWeight.Normal, Foreground = GlTheme.Brush(colour),
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0),
    };
}

/// <summary>
/// The parchment card of <see cref="NameTip.For"/>: a sheet of the colour of <c>Sketch.TipLook</c> (#ead8a6) with the dry-brush streaks of the WPF
/// <c>CardStuff.Painted</c>, a brown edge of two pixels, round corners. <see cref="ToString"/> is the whole tip as one line.
/// </summary>
public sealed class NameTipCard : Border
{
    private readonly string plain;

    internal NameTipCard(Element content, string plain)
    {
        this.plain = plain;
        Child = content;
        Background = GlTheme.Brush("#ead8a6");
        BorderBrush = GlTheme.Brush("#5a3a16");
        BorderThickness = new Thickness(2);
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(12, 8, 12, 10);
    }

    /// <summary>Who it is and what is on them, in one line.</summary>
    public override string ToString() => plain;

    public override void OnRender(DrawingContext dc)
    {
        var b = RenderBounds;
        double r = CornerRadius.Max;
        dc.DrawRoundedRectangle(Background, null, b, r, r);

        // CardStuff.Painted: 90 streaks, a little darker (#12060a at 15%) and lighter (white at 10%) than the sheet, laid over a 168 x 256 sheet
        // that is stretched to fill the card. The same seed, so the same streaks every time.
        var dark = new SolidColorBrush(Color.Parse("#12060a")) { Opacity = 0.15 };
        var light = new SolidColorBrush(Color.Parse("#ffffff")) { Opacity = 0.10 };
        var rng = new Random(11);
        double sx = b.Width / 168, sy = b.Height / 256;
        dc.PushClip(b.Deflate(new Thickness(BorderThickness.Left)));
        for (int i = 0; i < 90; i++)
        {
            double x = rng.NextDouble() * 168, y = rng.NextDouble() * 300 - 60, w = 1 + rng.NextDouble() * 3.4, h = 24 + rng.NextDouble() * 110;
            dc.DrawRectangle(i % 2 == 0 ? dark : light, null, new Rect(b.X + x * sx, b.Y + y * sy, w * sx, h * sy));
        }
        dc.Pop();

        double t = BorderThickness.Left;
        var inner = b.Deflate(new Thickness(t / 2));
        dc.DrawRoundedRectangle(null, new Pen(BorderBrush, t), inner, Math.Max(0, r - t / 2), Math.Max(0, r - t / 2));
    }
}

/// <summary>A glyph (a path in any box) or a sign, stretched evenly to the size of the element and centred: as a WPF <c>Path</c> with <c>Stretch.Uniform</c>.</summary>
internal sealed class GlyphView : Element
{
    public Geometry? Data { get; set; }
    public Brush? Fill { get; set; }
    public Brush? Stroke { get; set; }
    public double StrokeThickness { get; set; }

    public GlyphView() => IsHitTestVisible = false;

    public override void OnRender(DrawingContext dc)
    {
        if (Data is null) return;
        var box = Data.Path.Bounds(ArcanaDuel.Render.Draw2D.Matrix2D.Identity);
        if (box.IsEmpty) return;
        double s = Math.Min(RenderBounds.Width / box.W, RenderBounds.Height / box.H);
        if (!(s > 0)) return;
        double x = RenderBounds.X + (RenderBounds.Width - box.W * s) / 2 - box.X * s;
        double y = RenderBounds.Y + (RenderBounds.Height - box.H * s) / 2 - box.Y * s;
        dc.PushTransform(ArcanaDuel.Render.Draw2D.Matrix2D.Multiply(ArcanaDuel.Render.Draw2D.Matrix2D.Scale((float)s, (float)s), ArcanaDuel.Render.Draw2D.Matrix2D.Translate((float)x, (float)y)));
        // The pen is in the glyph's own units, so it is made as thick (in pixels) as asked for.
        var pen = Stroke is not null && StrokeThickness > 0 ? new Pen(Stroke, StrokeThickness / s, ArcanaDuel.Render.Draw2D.LineCap.Round, ArcanaDuel.Render.Draw2D.LineJoin.Round) : null;
        dc.DrawGeometry(Fill, pen, Data);
        dc.Pop();
    }
}

/// <summary>A glyph with words to the right of it, the words taking the width that is left (the WPF <c>DockPanel</c> of a tip's rows).</summary>
internal sealed class GlyphRow : Element
{
    private readonly Element glyph, words;

    public GlyphRow(Element glyph, Element words)
    {
        this.glyph = glyph;
        this.words = words;
        AddChild(glyph);
        AddChild(words);
    }

    protected override Size MeasureOverride(Size available)
    {
        glyph.Measure(available);
        words.Measure(new Size(Math.Max(0, available.Width - glyph.DesiredSize.Width), available.Height));
        return new Size(glyph.DesiredSize.Width + words.DesiredSize.Width, Math.Max(glyph.DesiredSize.Height, words.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double gw = glyph.DesiredSize.Width;
        glyph.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, gw, finalSize.Height));
        words.Arrange(new Rect(RenderBounds.X + gw, RenderBounds.Y, Math.Max(0, finalSize.Width - gw), finalSize.Height));
        return finalSize;
    }
}
