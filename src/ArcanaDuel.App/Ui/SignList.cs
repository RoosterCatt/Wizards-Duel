using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>What every sign on the cards means, and how to read them together.</summary>
internal sealed class SignList : Border
{
    // Read out with the signs themselves. The numbers are made up.
    internal static readonly (string Short, string Words)[] Examples =
    {
        ("540 {fire}{damage}", "540 Fire damage"),
        ("435 {fire}{dot} (3{round})", "435 Fire damage over 3 rounds"),
        ("{self}: +40% {ice}{blade}", "You get a blade: +40% to your next Ice hit"),
        ("2× Clear {ward} → 400 {heal}", "Removes up to 2 shields and heals 400 for each"),
        ("or Clear 4 {crack} → 1300 {storm}{damage}", "With 4 traps there: removes them and does this instead"),
        ("+30% {trap} per {charm}{enemy} (max 3)", "A +30% trap for each blade they have, 3 at most"),
        ("{picked}: 340/255/190/140 {death}{damage}", "340 to one enemy, or 255 to each of 2, 190 to each of 3, 140 to each of 4"),
    };

    public SignList()
    {
        (Background, BorderBrush, BorderThickness) = (Theme.Brush("#e6d6ad"), Theme.Brush("#3a2412"), new Thickness(2));
        (CornerRadius, Padding) = (new CornerRadius(14), new Thickness(26, 16, 26, 16));
        (HorizontalAlignment, VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);

        var all = new StackPanel();
        all.Children.Add(Words("What the signs on the cards mean", 24, bold: true, Theme.Heading));
        var schools = new WrapPanel { Margin = new Thickness(0, 8, 0, 4), MaxWidth = 1100 };
        foreach (string school in Palette.SchoolOrder.Concat(new[] { "star", "sun", "moon", "shadow" }))
            schools.Children.Add(Row("{" + school + "}", 30, Palette.SchoolName(school), 0));
        all.Children.Add(schools);

        const int columns = 3;
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 4) };
        for (int c = 0; c < columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        int rows = (CardSigns.Legend.Count + columns - 1) / columns;
        for (int r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < CardSigns.Legend.Count; i++)
        {
            var row = Row("{" + CardSigns.Legend[i].Sign + "}", 30, CardSigns.Legend[i].Meaning, 0);
            Grid.SetColumn(row, i / rows);
            Grid.SetRow(row, i % rows);
            grid.Children.Add(row);
        }
        all.Children.Add(grid);

        foreach (var (text, words) in Examples) all.Children.Add(Row(text, 300, words, 1));
        all.Children.Add(Words("The tooltip of a card says everything in words. Click or press Esc to go back.", 15, bold: false, Theme.Body, 8));
        Child = all;
    }

    private static StackPanel Row(string signs, double width, string words, double space)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, space, 22, space) };
        row.Children.Add(new SignText { Text = signs, FontSize = 18, Colour = "#2a1b10", Width = width, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(Words(words, 16, bold: false, Theme.Body, left: 8));
        return row;
    }

    private static TextBlock Words(string text, double size, bool bold, System.Windows.Media.FontFamily font, double top = 0, double left = 0)
    {
        var t = Theme.Label(text, size, font, "#2a1b10", bold);
        (t.TextWrapping, t.VerticalAlignment, t.Margin) = (TextWrapping.NoWrap, VerticalAlignment.Center, new Thickness(left, top, 0, 0));
        return t;
    }
}
