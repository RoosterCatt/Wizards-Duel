using ArcanaDuel.Art;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>Renders <c>card-sheet.png</c> off-screen: every card of the starter pack as the real <see cref="CardControl"/>,
/// one block for each school, after a first block of the odd states (unaffordable, treasure, picked, empty slot). Used to
/// look at every card at full size (<c>--cardsheet &lt;folder&gt; [n]</c>; with a number only the last n cards of the pack).</summary>
internal static class CardSheet
{
    private const int Columns = 8;
    private const double Gap = 12;
    private const double Margin = 24;

    public static int Run(string folder, int newest = 0)
    {
        try
        {
            Directory.CreateDirectory(folder);
            _ = Application.Current ?? new Application();
            string path = Path.Combine(folder, "card-sheet.png");
            Render(path, newest);
            Console.WriteLine($"Wrote {path}");
            return 0;
        }
        catch (Exception ex)
        {
            AppPaths.LogError("--cardsheet", ex);
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    /// <summary>The sheet as a visual tree, so a test can build it without writing a file.</summary>
    internal static FrameworkElement Build(int newest = 0)
    {
        var pack = SampleContent.StarterPack;
        var root = new StackPanel { Background = Theme.Brush("#143a3a"), Margin = new Thickness(0) };
        var inner = new StackPanel { Margin = new Thickness(Margin) };
        root.Children.Add(inner);

        inner.Children.Add(Heading($"WizardsDuel: all {pack.Spells.Count(s => s.Version is null)} cards and {pack.Spells.Count(s => s.Version is not null)} other versions of them (B and C)", 26));

        // The odd states first, built from real cards so they show the same wording.
        var sample = pack.Spells.First(s => s.SchoolId == "fire" && s.Effects.Count > 0 && s.PipCost >= 3);
        var heal = pack.Spells.First(s => s.SchoolId == "life");
        var states = new List<FrameworkElement>
        {
            Card(new CardView(1, sample, false, true), false),
            Card(new CardView(2, sample, false, false), false),
            Card(new CardView(3, heal, true, true), false),
            Card(new CardView(4, sample, false, true), true),
            CardControl.EmptySlot(),
        };
        inner.Children.Add(Heading("States: normal, cannot pay, treasure, picked, empty slot", 18));
        inner.Children.Add(Wrap(states));
        if (NewLook.On)
        {
            inner.Children.Add(Heading("With a sun card that adds damage, the weakest first; made out of two", 18));
            inner.Children.Add(Wrap(DisplayModels.NewLookStates(pack.Spells, sample).Select(CardOf)));
        }

        var shown = newest > 0 ? pack.Spells.Skip(pack.Spells.Count - newest).ToList() : pack.Spells.ToList();
        foreach (var school in SchoolsInOrder(shown.Select(s => s.SchoolId)))
        {
            var cards = shown.Where(s => s.SchoolId == school).OrderBy(s => s.PipCost).ThenBy(s => s.Name).ThenBy(s => s.Version).ToList();
            inner.Children.Add(Heading($"{Palette.SchoolName(school)}: {cards.Count} cards", 22));
            int id = 100;
            inner.Children.Add(Wrap(cards.Select(s => Card(new CardView(id++, s, false, true), false))));
        }
        // The cards that enchants turn others into: in nobody's card list, but they stand in a hand and fly across the ring.
        var changed = shown.SelectMany(s => s.Effects).OfType<EnchantEffect>().Where(e => e.Into is not null).Select(e => e.Into!).ToList();
        if (changed.Count > 0)
        {
            inner.Children.Add(Heading($"What other cards turn into: {changed.Count} cards", 22));
            int id = 900;
            inner.Children.Add(Wrap(changed.Select(s => Card(new CardView(id++, s, false, true), false))));
        }
        // The spells only bosses have (0.8.3): in no card list, but the bosses cast them.
        if (pack.BossSpells.Count > 0)
        {
            inner.Children.Add(Heading($"Spells only bosses have: {pack.BossSpells.Count}", 22));
            int id = 950;
            inner.Children.Add(Wrap(pack.BossSpells.Select(s => Card(new CardView(id++, s, false, true), false))));
        }
        return root;
    }

    private static IEnumerable<string> SchoolsInOrder(IEnumerable<string> ids)
    {
        var present = ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return Palette.SchoolOrder.Where(present.Contains).Concat(present.Except(Palette.SchoolOrder).OrderBy(s => s));
    }

    private static CardControl Card(CardView view, bool selected) => CardOf(DisplayModels.Face(view, WizardLevels.Default), selected);

    private static CardControl CardOf(CardFace face) => CardOf(face, false);

    private static CardControl CardOf(CardFace face, bool selected)
    {
        var card = new CardControl { Margin = new Thickness(0, 0, Gap, Gap) };
        card.Update(face, selected);
        return card;
    }

    private static WrapPanel Wrap(IEnumerable<FrameworkElement> items)
    {
        var wrap = new WrapPanel { Width = Columns * (CardControl.CardWidth + Gap), HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var item in items)
        {
            if (item is not CardControl) item.Margin = new Thickness(0, 0, Gap, Gap);
            wrap.Children.Add(item);
        }
        return wrap;
    }

    private static TextBlock Heading(string text, double size)
    {
        var tb = Theme.Label(text, size, Theme.Heading, Palette.Paper, bold: true);
        tb.Margin = new Thickness(0, size > 20 ? 14 : 8, 0, 8);
        return tb;
    }

    private static void Render(string path, int newest)
    {
        var sheet = Build(newest);
        double width = Columns * (CardControl.CardWidth + Gap) + 2 * Margin;
        sheet.Measure(new Size(width, double.PositiveInfinity));
        int height = (int)Math.Ceiling(sheet.DesiredSize.Height);
        int w = (int)Math.Ceiling(width);
        sheet.Arrange(new Rect(0, 0, w, height));
        sheet.UpdateLayout();

        var bitmap = new RenderTargetBitmap(w, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(sheet);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
