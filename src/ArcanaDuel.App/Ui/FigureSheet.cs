using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;

namespace ArcanaDuel.App.Ui;

/// <summary>Renders one review picture, <c>figure-sheet.png</c>: every school's wizard figure in both facings and all
/// four poses, laid out as a labelled grid on a neutral dark-teal field, so the figures can be judged at full size away
/// from the duel scene. Off-screen, with the same <see cref="RenderTargetBitmap"/> technique as the shot renderer.</summary>
public static class FigureSheet
{
    private const double Cell = 230;      // cell width
    private const double FigH = 300;      // figure height
    private const double LabelH = 26;
    private const double Pad = 18;

    /// <summary>Renders the sheet into <paramref name="folder"/> as <c>figure-sheet.png</c>. Returns 0 on success.</summary>
    public static int Run(string folder)
    {
        Directory.CreateDirectory(folder);
        _ = Application.Current ?? new Application();

        var facings = new[] { Facing.Toward, Facing.Away };
        var poses = new[] { Pose.Stand, Pose.Cast, Pose.Hit, Pose.Down };
        int cols = facings.Length * poses.Length;   // 8
        var schools = Palette.SchoolOrder;           // 7
        double cellH = FigH + LabelH + Pad;

        double width = Pad + cols * Cell + Pad;
        double height = Pad + 40 + schools.Count * cellH + Pad;

        var root = new Canvas { Width = width, Height = height, Background = Theme.Brush("#12302f") };

        var heading = Theme.Label("ArcanaDuel — wizard figure sheet (7 schools × 2 facings × 4 poses)",
            20, Theme.Heading, Palette.Paper, bold: true);
        Canvas.SetLeft(heading, Pad);
        Canvas.SetTop(heading, Pad);
        root.Children.Add(heading);

        double y0 = Pad + 40;
        for (int r = 0; r < schools.Count; r++)
        {
            string school = schools[r];
            string colour = Palette.SchoolColour(school);
            double rowTop = y0 + r * cellH;

            int col = 0;
            foreach (var facing in facings)
                foreach (var pose in poses)
                {
                    double cx = Pad + col * Cell;
                    bool alt = (r + col) % 2 == 0;
                    var tile = new System.Windows.Shapes.Rectangle
                    {
                        Width = Cell - 6, Height = cellH - 6,
                        Fill = Theme.Brush(alt ? "#163837" : "#133130"),
                        Stroke = Theme.Brush("#1d4645"), StrokeThickness = 1,
                        RadiusX = 8, RadiusY = 8,
                    };
                    Canvas.SetLeft(tile, cx + 3);
                    Canvas.SetTop(tile, rowTop + 3);
                    root.Children.Add(tile);

                    var fig = new WizardFigure { Width = FigH * 0.625, Height = FigH };
                    fig.Set(school, colour, facing, pose);
                    Canvas.SetLeft(fig, cx + (Cell - FigH * 0.625) / 2);
                    Canvas.SetTop(fig, rowTop + 4);
                    root.Children.Add(fig);

                    var label = Theme.Label($"{Palette.SchoolName(school)}  ·  {facing}  ·  {pose}",
                        13, Theme.Body, "#cfe6da", bold: true);
                    label.TextAlignment = TextAlignment.Center;
                    label.Width = Cell - 12;
                    Canvas.SetLeft(label, cx + 6);
                    Canvas.SetTop(label, rowTop + FigH + 6);
                    root.Children.Add(label);

                    col++;
                }
        }

        Save(root, width, height, folder, "figure-sheet.png");
        Minions(folder);
        Bosses(folder);
        BossSpells(folder);
        Foes(folder);
        return 0;
    }

    /// <summary>The enemies of a run as they stand in the fight (their drawing <c>foe.&lt;slug&gt;</c>, a variant in its own school's colours), arc by arc, and the queen's three
    /// other forms: name, drawing and school (the Gl2D sheet lists the same).</summary>
    private static IReadOnlyList<(string Name, string Drawing, string School)> FoeList(ArcanaDuel.Content.ContentPack pack) =>
        pack.Characters.Where(c => c.Roguelike is not null).OrderBy(c => c.Roguelike!.Arc)
            .Select(c => (c.Build.Name, ArcanaDuel.Play.Roguelike.RunFoes.DrawingOf(c.Id, c.Roguelike!.Looks), c.Build.SchoolId))
            .Concat(new[] { "ice", "storm", "balance" }.Select(s => ($"Queen Spindle-Silk, {s} form", $"foe.queen-spindle-silk-{s}", s))).ToArray();

    /// <summary><c>foe-sheet-1.png</c> and on: twelve enemies a sheet as they stand in the fight (facing left, as on the other side), a wizard of the first one's school
    /// at the start of each row for size. One without a drawing stands as a wizard and says so.</summary>
    private static void Foes(string folder)
    {
        const int cols = 6, rows = 2;
        const double cell = 230, tall = 300;
        var foes = FoeList(ArcanaDuel.Content.SampleContent.StarterPack);
        for (int sheet = 0; sheet * cols * rows < foes.Count; sheet++)
        {
            var root = new Canvas { Width = (cols + 1) * cell, Height = rows * tall, Background = Theme.Brush("#12302f") };
            for (int i = 0; i < cols * rows && sheet * cols * rows + i < foes.Count; i++)
            {
                var (name, drawing, school) = foes[sheet * cols * rows + i];
                int col = i % cols + 1, row = i / cols;
                if (i % cols == 0)
                {
                    var size = new WizardFigure { Width = 150, Height = 240 };
                    size.Set(school, Palette.SchoolColour(school), Facing.Toward, Pose.Stand);
                    Canvas.SetLeft(size, (cell - size.Width) / 2);
                    Canvas.SetTop(size, row * tall + 10);
                    root.Children.Add(size);
                }
                var fig = new WizardFigure { Width = 150, Height = 240 };
                fig.Set(school, Palette.SchoolColour(school), Facing.Toward, Pose.Stand, drawing, true);
                Canvas.SetLeft(fig, col * cell + (cell - fig.Width) / 2);
                Canvas.SetTop(fig, row * tall + 10);
                root.Children.Add(fig);
                var label = Theme.Label(fig.Minion is null ? $"{name} (no drawing yet)" : name, 14, Theme.Body, "#cfe6da", bold: true);
                label.Width = cell;
                label.TextAlignment = TextAlignment.Center;
                label.TextWrapping = TextWrapping.Wrap;
                Canvas.SetLeft(label, col * cell);
                Canvas.SetTop(label, row * tall + 252);
                root.Children.Add(label);
            }
            Save(root, root.Width, root.Height, folder, $"foe-sheet-{sheet + 1}.png");
        }
    }

    /// <summary><c>minion-sheet.png</c>: every minion and every shape of a polymorph as it stands in the ring, some in the other poses, and the pictures of their own spells.</summary>
    private static void Minions(string folder)
    {
        const int cols = 8;
        const double cell = 230, tall = 270;
        var pack = ArcanaDuel.Content.SampleContent.StarterPack;
        var tiles = pack.Minions.Select(m => (m.Name, m.Id, m.SchoolId, Pose: Pose.Stand, Figure: true))
            .Concat(pack.Shapes.Select(s => (s.Name, s.Id, s.SchoolId, Pose.Stand, true)))
            .Concat(pack.Minions.Take(3).SelectMany(m => new[] { Pose.Cast, Pose.Hit, Pose.Down }.Select(pose => ($"{m.Name}, {pose}", m.Id, m.SchoolId, pose, true))))
            .Concat(pack.MinionSpells.Select(s => (s.Name, s.Id, s.SchoolId, Pose.Stand, false))).ToArray();
        double width = cols * cell, height = (tiles.Length + cols - 1) / cols * tall;
        var root = new Canvas { Width = width, Height = height, Background = Theme.Brush("#12302f") };
        for (int i = 0; i < tiles.Length; i++)
        {
            var (name, id, school, pose, figure) = tiles[i];
            string colour = Palette.SchoolColour(school);
            FrameworkElement shown;
            if (figure)
            {
                var fig = new WizardFigure { Width = 150, Height = 240 };
                fig.Set(school, colour, Facing.Away, pose, id);
                shown = fig;
            }
            else
            {
                var picture = new CardPicture { Width = 210, Height = 160 };
                picture.Set(Doodles.For(id, colour));
                shown = picture;
            }
            Canvas.SetLeft(shown, i % cols * cell + (cell - shown.Width) / 2);
            Canvas.SetTop(shown, i / cols * tall + (figure ? -4 : 40));
            root.Children.Add(shown);
            var label = Theme.Label(name, 14, Theme.Body, "#cfe6da", bold: true);
            label.Width = cell;
            label.TextAlignment = TextAlignment.Center;
            Canvas.SetLeft(label, i % cols * cell);
            Canvas.SetTop(label, i / cols * tall + 240);
            root.Children.Add(label);
        }
        Save(root, width, height, folder, "minion-sheet.png");
    }

    /// <summary><c>boss-sheet.png</c>: the eight bosses of the 4 against 8 fight (boss-4v8.md) as they stand in the ring, both ways round,
    /// with a wizard of their school beside them for size.</summary>
    private static void Bosses(string folder)
    {
        const double cell = 230, tall = 300;
        var schools = ArcanaDuel.Play.BossFights.Schools;
        var pack = ArcanaDuel.Content.SampleContent.StarterPack;
        double width = 3 * cell, height = schools.Count * tall;
        var root = new Canvas { Width = width, Height = height, Background = Theme.Brush("#12302f") };
        for (int r = 0; r < schools.Count; r++)
        {
            string school = schools[r], colour = Palette.SchoolColour(school), id = $"boss.{school}";
            var looks = new (Facing Facing, string? Picture)[] { (Facing.Away, id), (Facing.Toward, id), (Facing.Away, null) };
            for (int c = 0; c < looks.Length; c++)
            {
                var fig = new WizardFigure { Width = 150, Height = 240 };
                fig.Set(school, colour, looks[c].Facing, Pose.Stand, looks[c].Picture, looks[c].Picture is not null);
                Canvas.SetLeft(fig, c * cell + (cell - fig.Width) / 2);
                Canvas.SetTop(fig, r * tall + 10);
                root.Children.Add(fig);
            }
            string name = pack.Characters.FirstOrDefault(ch => ch.Id == id)?.Build.Name ?? id;
            var label = Theme.Label($"{name} ({Palette.SchoolName(school)})", 14, Theme.Body, "#cfe6da", bold: true);
            label.Width = 2 * cell;
            label.TextAlignment = TextAlignment.Center;
            Canvas.SetTop(label, r * tall + 258);
            root.Children.Add(label);
        }
        Save(root, width, height, folder, "boss-sheet.png");
    }

    /// <summary><c>boss-spell-sheet.png</c>: every spell only bosses have, their cheats' spells too, as their pictures.</summary>
    private static void BossSpells(string folder)
    {
        const int cols = 6;
        const double cell = 230, tall = 200;
        var spells = ArcanaDuel.Content.SampleContent.StarterPack.BossSpells;
        double width = cols * cell, height = (spells.Count + cols - 1) / cols * tall;
        var root = new Canvas { Width = width, Height = height, Background = Theme.Brush("#12302f") };
        for (int i = 0; i < spells.Count; i++)
        {
            var picture = new CardPicture { Width = 210, Height = 160 };
            picture.Set(Doodles.For(spells[i].Id, Palette.SchoolColour(spells[i].SchoolId)));
            Canvas.SetLeft(picture, i % cols * cell + (cell - picture.Width) / 2);
            Canvas.SetTop(picture, i / cols * tall + 6);
            root.Children.Add(picture);
            var label = Theme.Label(spells[i].Name, 14, Theme.Body, "#cfe6da", bold: true);
            label.Width = cell;
            label.TextAlignment = TextAlignment.Center;
            Canvas.SetLeft(label, i % cols * cell);
            Canvas.SetTop(label, i / cols * tall + 170);
            root.Children.Add(label);
        }
        Save(root, width, height, folder, "boss-spell-sheet.png");
    }

    private static void Save(Canvas root, double width, double height, string folder, string file)
    {
        var size = new Size(width, height);
        for (int i = 0; i < 2; i++)
        {
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
        }

        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string path = Path.Combine(folder, file);
        using var stream = File.Create(path);
        encoder.Save(stream);
        Console.WriteLine($"Wrote {path}");
    }
}
