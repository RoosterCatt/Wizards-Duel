using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Renders <c>card-sheet.png</c> off screen: every card of the starter pack as the real <see cref="CardControl"/>, one block for each school, after a
/// first block of the odd states (unaffordable, treasure, picked, empty slot). The GL twin of the WPF <c>--cardsheet</c>: the same blocks, the same
/// headings, the same 8 columns, so the two pictures can be put side by side. With <c>newest</c> only the last n cards of the pack.
/// </summary>
public static class CardSheet
{
    private const int Columns = 8;
    private const double Gap = 12;
    private const double Margin = 24;

    /// <summary>The tallest picture one pass is drawn in (a taller sheet is drawn in bands and joined, so no GL limit on the target is met).</summary>
    private const int Band = 8192;

    /// <summary>Draw the sheet and write <c>card-sheet.png</c> into <paramref name="folder"/> (made if it is missing). 0 when it is written, 1 when something failed.</summary>
    public static int Run(string folder) => Run(folder, 0);

    /// <summary>The same, with only the last <paramref name="newest"/> cards of the pack when that is more than 0.</summary>
    public static int Run(string folder, int newest)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.GetFullPath(Path.Combine(folder, "card-sheet.png"));
            var (rgba, w, h) = Render(newest);
            PngWriter.WriteFile(path, rgba, w, h);
            Console.WriteLine($"Wrote {path}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    /// <summary>The width of the sheet in pixels.</summary>
    public static int SheetWidth => (int)Math.Ceiling(Columns * (CardControl.CardWidth + Gap) + 2 * Margin);

    /// <summary>The sheet as a tree of elements, so a test can build it without writing a file.</summary>
    public static Element Build(int newest = 0)
    {
        var pack = SampleContent.StarterPack;
        var root = new StackPanel { Background = GlTheme.Brush("#143a3a") };
        var inner = new StackPanel { Margin = new Thickness(Margin) };
        root.Children.Add(inner);

        inner.Children.Add(Heading($"WizardsDuel: all {pack.Spells.Count(s => s.Version is null)} cards and {pack.Spells.Count(s => s.Version is not null)} other versions of them (B and C)", 26));

        // The odd states first, built from real cards so they show the same wording.
        var sample = pack.Spells.First(s => s.SchoolId == "fire" && s.Effects.Count > 0 && s.PipCost >= 3);
        var heal = pack.Spells.First(s => s.SchoolId == "life");
        var states = new List<Element>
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

    /// <summary>Build the sheet, lay it out and draw it: straight-alpha top-down RGBA and its size. Makes its own GL context (see <see cref="Draw2DSurface"/>).</summary>
    public static (byte[] Rgba, int Width, int Height) Render(int newest = 0)
    {
        var sheet = Build(newest);
        int w = SheetWidth;
        sheet.Measure(new Size(w, double.PositiveInfinity));
        int h = (int)Math.Ceiling(sheet.DesiredSize.Height);
        var host = new UiHost { Root = sheet };
        host.Layout(w, h);
        return (RenderBands(host, w, h), w, h);
    }

    /// <summary>Draw a laid-out host into one picture, in bands of at most <see cref="Band"/> rows when it is taller than that.</summary>
    internal static byte[] RenderBands(UiHost host, int w, int h)
    {
        if (h <= Band) return Draw2DSurface.RenderRgba(w, h, canvas => host.Render(canvas));
        var all = new byte[w * h * 4];
        for (int y0 = 0; y0 < h; y0 += Band)
        {
            int rows = Math.Min(Band, h - y0);
            int top = y0;
            byte[] part = Draw2DSurface.RenderRgba(w, rows, canvas =>
            {
                canvas.PushTransform(Matrix2D.Translate(0, -top));
                host.Render(canvas);
                canvas.Pop();
            });
            Buffer.BlockCopy(part, 0, all, y0 * w * 4, part.Length);
        }
        return all;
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

    private static WrapPanel Wrap(IEnumerable<Element> items)
    {
        var wrap = new WrapPanel { Width = Columns * (CardControl.CardWidth + Gap), HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var item in items)
        {
            if (item is not CardControl) item.Margin = new Thickness(0, 0, Gap, Gap);
            wrap.Children.Add(item);
        }
        return wrap;
    }

    private static TextBlock Heading(string text, double size) => new()
    {
        Text = text, FontSize = size, FontWeight = FontWeight.Bold, Foreground = GlTheme.Brush(Palette.Paper), TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, size > 20 ? 14 : 8, 0, 8),
    };
}
