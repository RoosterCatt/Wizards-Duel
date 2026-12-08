using System;
using System.Collections.Generic;
using System.IO;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Renders <c>chrome-sheet.png</c> off screen: the combat chrome (the boards Pass, Draw, Flee in four states and the menu boards, the name plates, the health ball
/// at several levels, the eight place signs of both sides, the turn clock) each in its relevant states, on the felt of the duel. For judging the parts against
/// the WPF screens (<c>--shot</c>) away from a whole duel. Drawn through <see cref="Draw2DSurface"/> (its own hidden GL context: do not call while a window's context is current).
/// </summary>
public static class ChromeSheet
{
    /// <summary>The size of <c>chrome-sheet.png</c>.</summary>
    public const int SheetWidth = 1300, SheetHeight = 1000;

    private const string LabelColour = "#cfe6da";

    /// <summary>Draw the sheet and write <c>chrome-sheet.png</c> into <paramref name="folder"/> (made if it is missing). 0 when it is written, 1 when something failed.</summary>
    public static int Run(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        try
        {
            folder = Path.GetFullPath(folder);
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "chrome-sheet.png");
            PngWriter.WriteFile(path, Render(Build(), SheetWidth, SheetHeight), SheetWidth, SheetHeight);
            Console.WriteLine($"Wrote {path}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    /// <summary>Lay a tree out at a size and draw it off screen on the felt: top-down straight-alpha RGBA of <paramref name="width"/> x <paramref name="height"/>.</summary>
    public static byte[] Render(Element root, int width, int height)
    {
        var host = new UiHost { Root = root };
        return Draw2DSurface.RenderRgba(width, height, canvas =>
        {
            canvas.Clear(Color.Parse(Palette.Felt).ToColorF());
            host.Layout(width, height);
            host.Render(canvas);
        });
    }

    // ---- what the sheet is made of (also what the tests build parts from) ----

    /// <summary>A wizard as the duel gives it to a screen (what <c>--shot</c> builds its states from).</summary>
    public static WizardView Wizard(int team, int pos, string name, string school, int hp, int max, int plain, int power, bool player = false, params string[] schoolPips) =>
        new(new Seat(team, pos), name, school, 50, hp, max, plain, power, Array.Empty<CombatantEffect>(), hp <= 0, player) { SchoolPips = schoolPips };

    /// <summary>A plate, set to show somebody, 300 wide.</summary>
    public static NamePlate Plate(WizardView w, string? name = null, string note = "", bool acting = false, bool targetable = false, bool picked = false, int sideSize = 4, double width = 300)
    {
        var p = new NamePlate { Width = width };
        p.Set(DisplayModels.Chrome(w, sideSize), name ?? w.Name, note, acting, targetable, picked, 1);
        return p;
    }

    /// <summary>A ball showing somebody at once.</summary>
    public static HealthBall Ball(WizardView me)
    {
        var b = new HealthBall { Width = HealthBall.FrameWidth, Height = HealthBall.FrameHeight };
        b.Show(me, atOnce: true);
        for (int i = 0; i < 12; i++) b.Tick(100);
        return b;
    }

    /// <summary>The whole sheet as a tree of elements, sized <see cref="SheetWidth"/> x <see cref="SheetHeight"/>.</summary>
    public static Element Build()
    {
        var root = new Canvas { Width = SheetWidth, Height = SheetHeight };
        Put(root, new Tag("Wizard's Duel - combat chrome (Gl2D): boards, plates, health ball, place signs, turn clock", 18, "#f3f5ee") { Width = 1200, Height = 26 }, 20, 8);

        // The boards of a duel: enabled, under the mouse, pressed, off.
        Put(root, new Tag("CombatButton: enabled / hover / pressed / disabled (with a reason)", 13) { Width = 800, Height = 18 }, 20, 40);
        var states = new (string Text, ActionButton.ButtonPreview Look, string? Reason)[]
        {
            ("Pass", ActionButton.ButtonPreview.None, null), ("Draw", ActionButton.ButtonPreview.Hover, null),
            ("Flee", ActionButton.ButtonPreview.Pressed, null), ("Pass", ActionButton.ButtonPreview.None, "You have already chosen."),
        };
        for (int i = 0; i < states.Length; i++)
        {
            var b = new CombatButton(states[i].Text) { Width = CombatButton.BoardWidth, Height = CombatButton.BoardHeight, Preview = states[i].Look };
            b.SetReason(states[i].Reason);
            Put(root, b, 20 + i * 200, 62);
        }

        // The menu boards (ActionButton): red wood, the one to press wider, picked and not picked of a choice, the plain ones.
        Put(root, new Tag("ActionButton: board / primary / picked / not picked / hover / disabled / plain / plain primary", 13) { Width = 900, Height = 18 }, 20, 126);
        var menu = new List<ActionButton>
        {
            new("Menu"), new("Start duel", primary: true), new("Normal") { Picked = true }, new("Fast") { Picked = false },
            new("Show log") { Preview = ActionButton.ButtonPreview.Hover },
        };
        var off = new ActionButton("Sound: loud");
        off.SetReason("Not now.");
        menu.Add(off);
        double mx = 20;
        foreach (var b in menu)
        {
            b.Measure(new Size(10000, 10000));
            Put(root, b, mx, 148);
            mx += b.DesiredSize.Width + 6;
        }

        // The plates of the people of a duel.
        Put(root, new Tag("NamePlate: yours (pips below, badge below) / theirs (pips above) / acting / targetable / picked / low health / a minion with its note / seven pips / a long name", 13) { Width = 1200, Height = 18 }, 20, 205);
        var plates = new List<(NamePlate Plate, double X, double Y)>
        {
            (Plate(Wizard(0, 0, "Aric", "fire", 1493, 1493, 2, 1, true, "fire"), acting: true), 20, 230),
            (Plate(Wizard(1, 0, "Bryn", "ice", 2019, 2019, 1, 0), targetable: true), 340, 230),
            (Plate(Wizard(1, 1, "Fenn Grimmel", "death", 540, 1774, 1, 0), picked: true), 660, 230),
            (Plate(Wizard(0, 1, "Dara", "storm", 120, 1200, 0, 2)), 980, 230),
            (Plate(Wizard(0, 2, "Ezren Thornbrook", "life", 1500, 1980, 1, 1, false, "life", "ice")), 20, 320),
            (Plate(Wizard(1, 2, "Gale", "balance", 1853, 1853, 0, 0), note: "2 spells left"), 340, 320),
            (Plate(Wizard(1, 3, "Sir Reginald von Longname", "myth", 900, 1000, 6, 1)), 660, 320),
            (Plate(Wizard(0, 3, "Ivo", "storm", 700, 1200, 7, 0)), 980, 320),
        };
        foreach (var (plate, x, y) in plates) Put(root, plate, x, y);

        // The health ball at several levels: full, three quarters, half, just above the crack, cracked, empty.
        Put(root, new Tag("HealthBall: 100% with pips / 67% / 47% worried / 27% / 20% cracked / empty", 13) { Width = 900, Height = 18 }, 20, 400);
        var balls = new[]
        {
            Wizard(0, 0, "Aric", "fire", 1493, 1493, 2, 2, true, "fire"), Wizard(0, 0, "Aric", "fire", 1000, 1493, 3, 0, true),
            Wizard(0, 0, "Aric", "fire", 700, 1493, 1, 1, true), Wizard(0, 0, "Aric", "fire", 400, 1493, 0, 0, true),
            Wizard(0, 0, "Aric", "fire", 300, 1493, 4, 0, true), Wizard(0, 0, "Aric", "fire", 0, 1493, 0, 0, true),
        };
        for (int i = 0; i < balls.Length; i++) Put(root, Ball(balls[i]), 20 + i * 210, 422);

        // The eight places of both sides, as they stand in the diamond of a plate.
        Put(root, new Tag("PlaceSign: your side (sun, eye, star, moon, leaf, bell, cloud, heart) and the other (dagger, key, ruby, spiral, crown, anchor, flame, bolt)", 13) { Width = 1200, Height = 18 }, 20, 634);
        for (int team = 0; team < 2; team++)
            for (int m = 1; m <= 8; m++)
            {
                double x = 20 + (m - 1) * 150, y = 656 + team * 96;
                Put(root, new SignSwatch(team, m) { Width = 70, Height = 70 }, x, y);
                Put(root, new Tag(PlaceSign.Name(team, m), 13) { Width = 70, Height = 18 }, x + 76, y + 26);
            }

        // The clock: beside the words, hurrying, the dial over the words, the dial alone.
        Put(root, new Tag("TurnClock: Your turn + dial / the last ten seconds / stacked / dial only / words only", 13) { Width = 900, Height = 18 }, 20, 850);
        var clocks = new List<(TurnClock Clock, double X, double Y, double W)>();
        TurnClock Clock(string words, int left, int total, bool stacked = false) { var c = new TurnClock { Stacked = stacked }; c.Show(words, left, total); return c; }
        clocks.Add((Clock("Your turn", 23, 30), 20, 872, 700));
        clocks.Add((Clock("Your turn", 7, 30), 20, 936, 700));
        clocks.Add((Clock("Your turn", 23, 30, stacked: true), 760, 872, 0));
        clocks.Add((Clock("", 4, 30, stacked: true), 960, 872, 0));
        clocks.Add((Clock("Their turn", 0, 0, stacked: true), 1100, 890, 0));
        foreach (var (clock, x, y, w) in clocks)
        {
            if (w > 0) { clock.Width = w; clock.Height = 70; }
            Put(root, clock, x, y);
        }
        return root;
    }

    private static void Put(Canvas root, Element e, double left, double top)
    {
        Canvas.SetLeft(e, left);
        Canvas.SetTop(e, top);
        root.Children.Add(e);
    }

    /// <summary>A line of small words (a <see cref="TextBlock"/> has no colour tint of its own that fits the felt as this does).</summary>
    private sealed class Tag : Element
    {
        private readonly string text;
        private readonly double size;
        private readonly SolidColorBrush colour;

        public Tag(string text, double size, string colour = LabelColour)
        {
            (this.text, this.size, this.colour) = (text, size, GlTheme.Brush(colour));
            IsHitTestVisible = false;
        }

        public override void OnRender(DrawingContext dc) => dc.DrawText(text, bold: true, size, colour, new Point(RenderBounds.X, RenderBounds.Y));
    }

    /// <summary>A place sign in the diamond of a plate, drawn larger so it can be seen well.</summary>
    private sealed class SignSwatch : Element
    {
        private readonly int team, mark;

        public SignSwatch(int team, int mark)
        {
            (this.team, this.mark) = (team, mark);
            IsHitTestVisible = false;
        }

        public override void OnRender(DrawingContext dc)
        {
            var c = new Point(35, 35);
            double k = 35 / 27.5;
            Geometry Of(double r) => CardStuff.Shape(true, (c.X, c.Y - r * k), (c.X + r * k, c.Y), (c.X, c.Y + r * k), (c.X - r * k, c.Y));
            dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));
            string sign = PlaceSign.Name(team, mark), colour = PlaceSign.Colour(team, mark);
            dc.DrawGeometry(GlTheme.Brush("#140c06"), null, Of(27.5));
            dc.DrawGeometry(GlTheme.Brush("#2a1608"), null, Of(21));
            dc.DrawGeometry(GlTheme.Brush(colour), null, Of(19));
            PlaceSign.Draw(dc, sign, new Point(c.X + 1, c.Y + 1.3), 11.5 * k, GlTheme.Brush("#2a1608"), GlTheme.Brush("#2a1608"));
            PlaceSign.Draw(dc, sign, c, 11.5 * k, GlTheme.Brush("#ffedb8"), GlTheme.Brush("#6a3c10"));
            dc.Pop();
        }
    }
}
