using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The Gl2D twin of the WPF <c>FigureSheet</c> (<c>--figuresheet</c>): <c>figure-sheet.png</c>, every school's wizard figure in both facings and all four poses,
/// laid out as a labelled grid on a neutral dark-teal field, so the figures can be judged at full size away from the duel scene; also
/// <c>minion-sheet.png</c> (every minion and shape, some in the other poses) and <c>boss-sheet.png</c> (the bosses both ways round with a wizard beside them).
/// Drawn off screen through <see cref="Draw2DSurface"/> (its own hidden GL context: do not call while a window's context is current).
/// </summary>
public static class FigureSheet
{
    private const double Cell = 230;      // cell width
    private const double FigH = 300;      // figure height
    private const double LabelH = 26;
    private const double Pad = 18;
    private const string Field = "#12302f", LabelColour = "#cfe6da";

    /// <summary>The size of <c>figure-sheet.png</c>.</summary>
    public static (int Width, int Height) SheetSize
    {
        get
        {
            double cellH = FigH + LabelH + Pad;
            return ((int)(Pad + 8 * Cell + Pad), (int)(Pad + 40 + Palette.SchoolOrder.Count * cellH + Pad));
        }
    }

    /// <summary>Renders the sheets into <paramref name="folder"/>. Returns 0 on success.</summary>
    public static int Run(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        Save(BuildFigures(), folder, "figure-sheet.png");
        Save(BuildMinions(), folder, "minion-sheet.png");
        Save(BuildBosses(), folder, "boss-sheet.png");
        Save(BuildSpellPictures(), folder, "boss-spell-sheet.png");
        var foes = BuildFoes();
        for (int i = 0; i < foes.Count; i++) Save(foes[i], folder, $"foe-sheet-{i + 1}.png");
        return 0;
    }

    /// <summary>The trees of <c>foe-sheet-1.png</c> and on (the WPF <c>FigureSheet.Foes</c>): twelve enemies of a run a sheet as they stand in the fight, facing left, a wizard of the first
    /// one's school at the start of each row for size. One without a drawing stands as a wizard and says so.</summary>
    public static IReadOnlyList<Element> BuildFoes()
    {
        const int cols = 6, rows = 2;
        const double cell = 230, tall = 300;
        var foes = ArcanaDuel.Content.SampleContent.StarterPack.Characters.Where(c => c.Roguelike is not null).OrderBy(c => c.Roguelike!.Arc)
            .Select(c => (c.Build.Name, Drawing: ArcanaDuel.Play.Roguelike.RunFoes.DrawingOf(c.Id, c.Roguelike!.Looks), School: c.Build.SchoolId))
            .Concat(new[] { "ice", "storm", "balance" }.Select(s => ($"Queen Spindle-Silk, {s} form", $"foe.queen-spindle-silk-{s}", s))).ToArray();
        var sheets = new List<Element>();
        for (int sheet = 0; sheet * cols * rows < foes.Length; sheet++)
        {
            var root = new Canvas { Width = (cols + 1) * cell, Height = rows * tall, Background = GlTheme.Brush(Field) };
            for (int i = 0; i < cols * rows && sheet * cols * rows + i < foes.Length; i++)
            {
                var (name, drawing, school) = foes[sheet * cols * rows + i];
                int col = i % cols + 1, row = i / cols;
                if (i % cols == 0)
                {
                    var size = new WizardFigure { Width = 150, Height = 240 };
                    size.Set(school, Palette.SchoolColour(school), Facing.Toward, Pose.Stand);
                    Place(root, size, (cell - size.Width) / 2, row * tall + 10);
                }
                var fig = new WizardFigure { Width = 150, Height = 240 };
                fig.Set(school, Palette.SchoolColour(school), Facing.Toward, Pose.Stand, drawing, true);
                Place(root, fig, col * cell + (cell - fig.Width) / 2, row * tall + 10);
                Place(root, new CentredLabel(fig.Minion is null ? $"{name} (no drawing yet)" : name, 14, LabelColour) { Width = cell, Height = 22 }, col * cell, row * tall + 258);
            }
            sheets.Add(root);
        }
        return sheets;
    }

    /// <summary>The tree of <c>figure-sheet.png</c> (7 schools x 2 facings x 4 poses), sized <see cref="SheetSize"/>.</summary>
    public static Element BuildFigures()
    {
        var facings = new[] { Facing.Toward, Facing.Away };
        var poses = new[] { Pose.Stand, Pose.Cast, Pose.Hit, Pose.Down };
        int cols = facings.Length * poses.Length;   // 8
        var schools = Palette.SchoolOrder;           // 7
        double cellH = FigH + LabelH + Pad;
        var (width, height) = SheetSize;
        var root = new Canvas { Width = width, Height = height, Background = GlTheme.Brush(Field) };

        var heading = new TextBlock
        {
            Text = "ArcanaDuel — wizard figure sheet (7 schools × 2 facings × 4 poses)", FontSize = 20, FontWeight = FontWeight.Bold,
            Foreground = GlTheme.Brush(Palette.Paper),
        };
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
                    var tile = new Border
                    {
                        Width = Cell - 6, Height = cellH - 6,
                        Background = GlTheme.Brush(alt ? "#163837" : "#133130"),
                        BorderBrush = GlTheme.Brush("#1d4645"), BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(8),
                    };
                    Place(root, tile, cx + 3, rowTop + 3);

                    var fig = new WizardFigure { Width = FigH * 0.625, Height = FigH };
                    fig.Set(school, colour, facing, pose);
                    Place(root, fig, cx + (Cell - FigH * 0.625) / 2, rowTop + 4);

                    Place(root, new CentredLabel($"{Palette.SchoolName(school)}  ·  {facing}  ·  {pose}", 13, LabelColour) { Width = Cell - 12, Height = 20 }, cx + 6, rowTop + FigH + 6);
                    col++;
                }
        }
        return root;
    }

    /// <summary>The tree of <c>minion-sheet.png</c>: every minion and every shape of a polymorph as it stands in the ring, and three minions in the other poses.</summary>
    public static Element BuildMinions()
    {
        const int cols = 8;
        const double cell = 230, tall = 270;
        var pack = ArcanaDuel.Content.SampleContent.StarterPack;
        var tiles = pack.Minions.Select(m => (m.Name, m.Id, m.SchoolId, Pose: Pose.Stand))
            .Concat(pack.Shapes.Select(s => (s.Name, s.Id, s.SchoolId, Pose.Stand)))
            .Concat(pack.Minions.Take(3).SelectMany(m => new[] { Pose.Cast, Pose.Hit, Pose.Down }.Select(pose => ($"{m.Name}, {pose}", m.Id, m.SchoolId, pose)))).ToArray();
        double width = cols * cell, height = (tiles.Length + cols - 1) / cols * tall;
        var root = new Canvas { Width = width, Height = height, Background = GlTheme.Brush(Field) };
        for (int i = 0; i < tiles.Length; i++)
        {
            var (name, id, school, pose) = tiles[i];
            var fig = new WizardFigure { Width = 150, Height = 240 };
            fig.Set(school, Palette.SchoolColour(school), Facing.Away, pose, id);
            Place(root, fig, i % cols * cell + (cell - fig.Width) / 2, i / cols * tall - 4);
            Place(root, new CentredLabel(name, 14, LabelColour) { Width = cell, Height = 22 }, i % cols * cell, i / cols * tall + 240);
        }
        return root;
    }

    /// <summary>The tree of <c>boss-spell-sheet.png</c> (the WPF one of that name): every spell only bosses have as its picture, then the pictures of the spells only
    /// minions and shapes have (on the WPF minion sheet), so the card pictures drawn for them can be looked at in this game too (task 5.4).</summary>
    public static Element BuildSpellPictures()
    {
        const int cols = 6;
        const double cell = 230, tall = 200;
        var pack = ArcanaDuel.Content.SampleContent.StarterPack;
        var spells = pack.BossSpells.Concat(pack.MinionSpells).ToArray();
        var root = new Canvas { Width = cols * cell, Height = (spells.Length + cols - 1) / cols * tall, Background = GlTheme.Brush(Field) };
        for (int i = 0; i < spells.Length; i++)
        {
            var picture = new CardPicture { Width = 210, Height = 160 };
            picture.Set(CardArt.For(spells[i].Id, Palette.SchoolColour(spells[i].SchoolId)));
            Place(root, picture, i % cols * cell + (cell - picture.Width) / 2, i / cols * tall + 6);
            Place(root, new CentredLabel(spells[i].Name, 14, LabelColour) { Width = cell, Height = 22 }, i % cols * cell, i / cols * tall + 170);
        }
        return root;
    }

    /// <summary>The tree of <c>boss-sheet.png</c>: the eight bosses as they stand in the ring, both ways round, with a wizard of their school beside them for size.</summary>
    public static Element BuildBosses()
    {
        const double cell = 230, tall = 300;
        var schools = ArcanaDuel.Play.BossFights.Schools;
        var pack = ArcanaDuel.Content.SampleContent.StarterPack;
        double width = 3 * cell, height = schools.Count * tall;
        var root = new Canvas { Width = width, Height = height, Background = GlTheme.Brush(Field) };
        for (int r = 0; r < schools.Count; r++)
        {
            string school = schools[r], colour = Palette.SchoolColour(school), id = $"boss.{school}";
            var looks = new (Facing Facing, string? Picture)[] { (Facing.Away, id), (Facing.Toward, id), (Facing.Away, null) };
            for (int c = 0; c < looks.Length; c++)
            {
                var fig = new WizardFigure { Width = 150, Height = 240 };
                fig.Set(school, colour, looks[c].Facing, Pose.Stand, looks[c].Picture, looks[c].Picture is not null);
                Place(root, fig, c * cell + (cell - fig.Width) / 2, r * tall + 10);
            }
            string name = pack.Characters.FirstOrDefault(ch => ch.Id == id)?.Build.Name ?? id;
            Place(root, new CentredLabel($"{name} ({Palette.SchoolName(school)})", 14, LabelColour) { Width = 2 * cell, Height = 22 }, 0, r * tall + 258);
        }
        return root;
    }

    private static void Place(Canvas root, Element e, double left, double top)
    {
        Canvas.SetLeft(e, left);
        Canvas.SetTop(e, top);
        root.Children.Add(e);
    }

    /// <summary>Lay out a tree at its own size and draw it off screen: top-down straight-alpha RGBA of <paramref name="width"/> x <paramref name="height"/>.</summary>
    public static byte[] Render(Element root, int width, int height)
    {
        var host = new UiHost { Root = root };
        return Draw2DSurface.RenderRgba(width, height, canvas =>
        {
            canvas.Clear(Color.Parse(Field).ToColorF());
            host.Layout(width, height);
            host.Render(canvas);
        });
    }

    private static void Save(Element root, string folder, string file)
    {
        int width = (int)root.Width, height = (int)root.Height;
        string path = Path.Combine(folder, file);
        PngWriter.WriteFile(path, Render(root, width, height), width, height);
        Console.WriteLine($"Wrote {path}");
    }

    /// <summary>One line of text centred across the width of the element (a <see cref="TextBlock"/> has no alignment of its own).</summary>
    private sealed class CentredLabel : Element
    {
        private readonly string text;
        private readonly double size;
        private readonly SolidColorBrush colour;

        public CentredLabel(string text, double size, string colour)
        {
            (this.text, this.size, this.colour) = (text, size, GlTheme.Brush(colour));
            IsHitTestVisible = false;
        }

        public override void OnRender(DrawingContext dc)
        {
            double w = dc.Fonts.Atlas(true, size).Measure(text, kern: true).Width;
            dc.DrawText(text, bold: true, size, colour, new Point(RenderBounds.X + (RenderBounds.Width - w) / 2, RenderBounds.Y));
        }
    }
}
