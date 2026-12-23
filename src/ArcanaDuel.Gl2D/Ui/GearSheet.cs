using System;
using System.Collections.Generic;
using System.IO;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// [P4.2] <c>--gearsheet &lt;folder&gt;</c>, the GL twin of the WPF <c>GearSheet</c>: one picture of every gear piece, <c>gear-&lt;id&gt;.png</c> (the id as it is, 480 x 360: the 120 x 90 frame four times
/// over, on a clear ground), and <c>gear-sheet.png</c>, all of them side by side with their names. Each is drawn by <see cref="CardArt.GearFor"/> through the same <see cref="CardPicture"/> a tile
/// uses, so a piece looks the same here as in the WPF game. Drawn off screen through <see cref="Draw2DSurface"/> (its own hidden GL context: do not call while a window's context is current).
/// </summary>
public static class GearSheet
{
    /// <summary>The contact sheet: 24 columns of cells, each a picture 90 x 68 with a name under it. The files are the frame four times over.</summary>
    private const int Columns = 24, FileW = 480, FileH = 360;
    private const double CellW = 100, CellH = 84, Margin = 12, PictureW = 90, PictureH = 68;

    /// <summary>Draws the pictures and the sheet into <paramref name="folder"/> (made if it is missing). 0 when they are written, 1 when something failed.</summary>
    /// <param name="few">0 = every piece, else about so many of them, spread over all slots and schools.</param>
    public static int Run(string folder, int few = 0)
    {
        var all = GearPictures.SheetPieces();
        int step = few <= 0 ? 1 : Math.Max(1, all.Count / few);
        return Run(folder, all.Where((_, i) => i % step == 0).ToList());
    }

    /// <summary>The same for the pieces given (a test draws a few).</summary>
    internal static int Run(string folder, IReadOnlyList<Gear> pieces)
    {
        try
        {
            folder = Path.GetFullPath(folder);
            Directory.CreateDirectory(folder);
            foreach (var piece in pieces)
                PngWriter.WriteFile(Path.Combine(folder, $"gear-{piece.Id}.png"), RenderPicture(piece), FileW, FileH);
            var (rgba, w, h) = Render(pieces);
            PngWriter.WriteFile(Path.Combine(folder, "gear-sheet.png"), rgba, w, h);
            Console.WriteLine($"Wrote {pieces.Count} gear pictures and gear-sheet.png in {folder}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    /// <summary>The picture of a piece as the element a tile uses, at the size given.</summary>
    internal static CardPicture Picture(Gear piece, double width, double height)
    {
        var picture = new CardPicture { Width = width, Height = height };
        picture.Set(CardArt.GearFor(GearPictures.PartsOf(piece)));
        return picture;
    }

    /// <summary>One piece drawn <see cref="FileW"/> x <see cref="FileH"/>: straight-alpha top-down RGBA on a clear ground.</summary>
    internal static byte[] RenderPicture(Gear piece)
    {
        var host = new UiHost { Root = Picture(piece, FileW, FileH) };
        host.Layout(FileW, FileH);
        return Draw2DSurface.RenderRgba(FileW, FileH, canvas => host.Render(canvas));
    }

    /// <summary>The sheet as a tree of elements: a grid of the pieces' pictures, each with its name, on a dark-teal field.</summary>
    internal static Element Build(IReadOnlyList<Gear> pieces)
    {
        var wrap = new WrapPanel { Width = Columns * CellW, Margin = new Thickness(Margin) };
        foreach (var piece in pieces)
        {
            var cell = new StackPanel { Width = CellW, Height = CellH };
            var picture = Picture(piece, PictureW, PictureH);
            picture.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(picture);
            cell.Children.Add(new TextBlock
            {
                Text = GearPictures.ShortName(piece), FontSize = 9, Foreground = GlTheme.Brush(Palette.Paper), HorizontalAlignment = HorizontalAlignment.Center,
            });
            wrap.Children.Add(cell);
        }
        return new Border { Background = GlTheme.Brush("#143a3a"), Child = wrap };
    }

    /// <summary>Build the sheet, lay it out and draw it: straight-alpha top-down RGBA and its size.</summary>
    internal static (byte[] Rgba, int Width, int Height) Render(IReadOnlyList<Gear> pieces)
    {
        var sheet = Build(pieces);
        int w = (int)Math.Ceiling(Columns * CellW + 2 * Margin);
        sheet.Measure(new Size(w, double.PositiveInfinity));
        int h = (int)Math.Ceiling(sheet.DesiredSize.Height);
        var host = new UiHost { Root = sheet };
        host.Layout(w, h);
        return (CardSheet.RenderBands(host, w, h), w, h);
    }
}
