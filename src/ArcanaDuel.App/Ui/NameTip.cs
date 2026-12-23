using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.App.Ui;

/// <summary>What the mouse on a name plate shows: on parchment, who it is and everything on them, the same ones once with "x2"
/// (user, 2026-12-05, item 2: "+35% to ice, x2").</summary>
internal static class NameTip
{
    private const string Ink = "#2a1b10", Faint = "#6b4f2a";

    public static ToolTip For(WizardChrome w, string who)
    {
        var all = new StackPanel { MaxWidth = 360 };
        all.Children.Add(Text(w.Name, 17, bold: true, Theme.Heading));
        all.Children.Add(Text(who.StartsWith(w.Name + ", ", StringComparison.Ordinal) ? who[(w.Name.Length + 2)..] : who, 13, bold: false, Theme.Body, Faint));
        foreach (string weak in w.Weaknesses) all.Children.Add(Text(weak, 14, bold: true, Theme.Body, top: 4));
        foreach (string line in w.TipLines) all.Children.Add(Text(line, 14, bold: true, Theme.Body, top: 4));
        var groups = DisplayModels.Grouped(w.Effects);
        if (groups.Count == 0) all.Children.Add(Text("Nothing on them.", 13, bold: false, Theme.Body, Faint, top: 6));
        Section(all, "Helping them", groups.Where(g => g.Chip.IsBuff && !g.Chip.IsDebuff));
        Section(all, "Against them", groups.Where(g => g.Chip.IsDebuff));
        Section(all, "Also", groups.Where(g => !g.Chip.IsBuff && !g.Chip.IsDebuff));
        return new ToolTip
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), HasDropShadow = true,
            Content = new Border
            {
                Child = all, Background = CardStuff.Painted("#ead8a6"), BorderBrush = Theme.Brush("#5a3a16"), BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 10),
            },
        };
    }

    private static void Section(StackPanel into, string title, IEnumerable<(EffectChip Chip, int Count)> groups)
    {
        var list = groups.ToArray();
        if (list.Length == 0) return;
        into.Children.Add(Text(title, 13, bold: true, Theme.Heading, Faint, top: 7));
        foreach (var (chip, count) in list)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
            var glyph = new Path { Data = Theme.Glyph(chip.Icon), Fill = Theme.Brush(chip.ColourHex), Stroke = Theme.Brush(Ink), StrokeThickness = 0.6, Stretch = Stretch.Uniform, Width = 15, Height = 15, Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Top };
            row.Children.Add(glyph);
            var words = new StackPanel();
            words.Children.Add(Text(DisplayModels.Counted(chip, count), 14, bold: true, Theme.Body));
            words.Children.Add(Text(chip.Sentence, 12, bold: false, Theme.Body, Faint));
            row.Children.Add(words);
            into.Children.Add(row);
        }
    }

    private static TextBlock Text(string text, double size, bool bold, FontFamily font, string colour = Ink, double top = 0)
    {
        var t = Theme.Label(text, size, font, colour, bold);
        t.TextWrapping = TextWrapping.Wrap;
        t.Margin = new Thickness(0, top, 0, 0);
        return t;
    }
}
