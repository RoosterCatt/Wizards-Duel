using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;

namespace ArcanaDuel.App.Ui;

/// <summary>[P4.2] <c>--gearsheet &lt;folder&gt;</c>: one picture of every gear piece, <c>gear-&lt;id&gt;.png</c> (the id as it is, 480 x 360, the 120 x 90 frame four times over on a clear ground),
/// and <c>gear-sheet.png</c>, all of them side by side with their names, to look at together. Each is drawn by <see cref="Doodles.GearFor"/> through the same <see cref="CardPicture"/> a
/// tile uses. The GL game has the same command (<c>Gl2D.Ui.GearSheet</c>) and the two pictures of a piece should match.</summary>
internal static class GearSheet
{
    /// <summary>The contact sheet: 24 columns of cells, each a picture 90 x 68 with a name under it, so all the pieces fit a picture under 8192 high. The files are the frame four times over.</summary>
    private const int Columns = 24, FileW = 480, FileH = 360;
    private const double CellW = 100, CellH = 84, Margin = 12, PictureW = 90, PictureH = 68;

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
            _ = Application.Current ?? new Application();
            foreach (var piece in pieces)
                Save(RenderPicture(piece), Path.Combine(folder, $"gear-{piece.Id}.png"));
            Save(Render(Build(pieces)), Path.Combine(folder, "gear-sheet.png"));
            Console.WriteLine($"Wrote {pieces.Count} gear pictures and gear-sheet.png in {folder}");
            return 0;
        }
        catch (Exception ex)
        {
            AppPaths.LogError("--gearsheet", ex);
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    /// <summary>The picture of a piece as the element a tile uses, at the size given.</summary>
    internal static CardPicture Picture(Gear piece, double width, double height)
    {
        var picture = new CardPicture { Width = width, Height = height };
        picture.Set(Doodles.GearFor(GearPictures.PartsOf(piece)));
        return picture;
    }

    /// <summary>One piece drawn <see cref="FileW"/> x <see cref="FileH"/> on a clear ground (what <c>gear-&lt;id&gt;.png</c> holds).</summary>
    internal static BitmapSource RenderPicture(Gear piece) => Render(Picture(piece, FileW, FileH));

    /// <summary>The sheet as a visual tree: a grid of the pieces' pictures, each with its name, on a dark-teal field.</summary>
    internal static FrameworkElement Build(IReadOnlyList<Gear> pieces)
    {
        var wrap = new WrapPanel { Width = Columns * CellW, Margin = new Thickness(Margin) };
        foreach (var piece in pieces)
        {
            var cell = new StackPanel { Width = CellW, Height = CellH };
            cell.Children.Add(Picture(piece, PictureW, PictureH).With(p => p.HorizontalAlignment = HorizontalAlignment.Center));
            var name = Theme.Label(GearPictures.ShortName(piece), 9, Theme.Body, Palette.Paper);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(name);
            wrap.Children.Add(cell);
        }
        return new Border { Background = Theme.Brush("#143a3a"), Child = wrap };
    }

    private static BitmapSource Render(FrameworkElement element)
    {
        double width = Columns * CellW + 2 * Margin;
        element.Measure(new Size(width, double.PositiveInfinity));
        int w = (int)Math.Ceiling(width), h = (int)Math.Ceiling(element.DesiredSize.Height);
        element.Arrange(new Rect(0, 0, w, h));
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        return bitmap;
    }

    private static BitmapSource Render(CardPicture picture)
    {
        picture.Measure(new Size(picture.Width, picture.Height));
        picture.Arrange(new Rect(0, 0, picture.Width, picture.Height));
        picture.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)picture.Width, (int)picture.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(picture);
        return bitmap;
    }

    private static void Save(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
