using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using Xunit.Abstractions;
using Color = ArcanaDuel.Gl2D.Ui.Color;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The proof picture of the leaf duel parts: a hand bar with cards, a duel log with coloured lines and a card tooltip, an end screen, a fast-PvP surge, a version
/// choice and a minion-spells panel, in one off-screen render (written when WD_LANED2_PNG names a file; the picture is checked for each part either way).</summary>
public class DuelPartsProofTests
{
    private const int W = 1600, H = 1400;
    private readonly ITestOutputHelper output;
    public DuelPartsProofTests(ITestOutputHelper output) => this.output = output;

    private static T At<T>(Canvas on, T e, double x, double y, double? w = null, double? h = null) where T : Element
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        if (w is { } width) e.Width = width;
        if (h is { } height) e.Height = height;
        on.Children.Add(e);
        return e;
    }

    private static TextBlock Caption(Canvas on, string text, double x, double y) =>
        At(on, new TextBlock { Text = text, FontSize = 15, FontWeight = FontWeight.Bold, Foreground = GlTheme.Brush("#ffd84a") }, x, y);

    private static byte[] Frame(UiHost host, string? path)
    {
        byte[] img = default!;
        void Draw(Canvas2D canvas)
        {
            canvas.Clear(Color.Parse(Palette.Felt).ToColorF());
            host.Render(canvas);
        }
        host.Layout(W, H);
        img = Draw2DSurface.RenderRgba(W, H, Draw);
        if (!string.IsNullOrEmpty(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Draw2DSurface.RenderPng(path, W, H, Draw);
        }
        return img;
    }

    [Fact]
    public void All_six_parts_in_one_picture()
    {
        var spells = SampleContent.StarterPack.Spells;
        var fire = spells.First(s => s.SchoolId == "fire" && s.Effects.Count > 0);
        var summoner = spells.First(s => s.Summons.Any());
        var page = new Canvas();

        // 1. The hand bar: five cards (one picked up, one treasure, one that cannot be paid for, a minion card), the deck, the three boards.
        Caption(page, "HandBar", 10, 2);
        var bar = At(page, new HandBar(new ActionButton("Pass"), new ActionButton("Draw"), new ActionButton("Flee")), 0, 22);
        var hand = new[]
        {
            new CardView(1, spells[0], false, true), new CardView(2, fire, false, true), new CardView(3, summoner, false, true),
            new CardView(4, spells[3], true, true), new CardView(5, spells[4], false, false),
        };
        var view = DuelPartsTests.OneVOne(hand);
        bar.DeckName = "Fire starter";
        bar.Show(view, selectedId: 2);

        // 2. The log: every role, a spell with its card in the tooltip.
        Caption(page, "LogPanel (+ the card of a spell under the mouse)", 1030, 372);
        var log = At(page, new LogPanel { Level = 50 }, 1030, 394, 560, 300);
        var lines = new List<LogLine>
        {
            new(new[] { new LogPart("Round 3", LogRole.Emphasis) }),
            new(new[] { new LogPart("Aric Emberkin", LogRole.PlayerName), new LogPart(" casts ", LogRole.Plain), new LogPart(fire.Name, LogRole.Spell) { Card = fire }, new LogPart(" at ", LogRole.Plain), new LogPart("Bryn Frostvar", LogRole.EnemyName), new LogPart(".", LogRole.Plain) }),
            new(new[] { new LogPart("Bryn Frostvar", LogRole.EnemyName), new LogPart(" takes ", LogRole.Plain), new LogPart("418", LogRole.Damage), new LogPart(" ", LogRole.Plain), new LogPart("fire", LogRole.School), new LogPart(" damage and is left with 1,031 health, a very long line that has to wrap over two rows.", LogRole.Plain) }),
            new(new[] { new LogPart("Dara Galecrest", LogRole.PlayerName), new LogPart(" heals ", LogRole.Plain), new LogPart("Aric Emberkin", LogRole.PlayerName), new LogPart(" for ", LogRole.Plain), new LogPart("260", LogRole.Heal), new LogPart(".", LogRole.Plain) }),
            new(new[] { new LogPart("Fenn Grimmel", LogRole.EnemyName), new LogPart(" passes.", LogRole.Plain) }),
        };
        lines.AddRange(Enumerable.Range(1, 6).Select(i => LogLine.Plain($"Earlier line {i}: the duel goes on and on.")));
        log.Append(lines);

        // 3. The end screen, the circle's place held by two figures (the circle comes with the duel screen).
        Caption(page, "EndScreen (scene slot: stand-in figures)", 10, 372);
        var over = new DuelStep.DuelOver(0, 6, false) { Before = view, After = view };
        var end = At(page, new EndScreen(over, note: "A gold star for you."), 10, 394, 990, 560);
        var scene = new Canvas();
        At(scene, FigureOf("fire", Pose.Cast), 330, 10, 150, 200);
        At(scene, FigureOf("ice", Pose.Down), 500, 100, 150, 200);
        end.Scene = scene;

        // 4. The surge, held.
        Caption(page, "FastSurge (held)", 1030, 712);
        At(page, new Border { Background = GlTheme.Brush("#3b6f55") }, 1030, 734, 560, 200);
        var surge = At(page, new FastSurge { Scale = 1 }, 1030, 734, 560, 200);
        surge.Show(30);
        surge.Hold();

        // 5. The minion spells panel.
        Caption(page, "MinionSpells.Panel", 10, 976);
        var minions = MinionSpells.Panel(summoner.Summons, 50)!;
        At(page, minions, 10, 998);

        // 6. The version choice (over its own box, as over the duel's middle).
        Caption(page, "VersionChoice (badge on the first version)", 690, 976);
        var choice = At(page, new VersionChoice(), 690, 998, 900, 370);
        var three = spells.Where(s => s.SchoolId == "fire").Take(3).ToArray();
        choice.Open(three, three[0].Name, "Click the version you want to make. It does not use your turn.", 50);
        choice.SetBadges(s => s.Id == three[0].Id ? "2" : null);

        var host = new UiHost { Root = page };
        host.Layout(W, H);

        // The mouse rests on the spell's name in the log: its card shows to the left, as in the duel.
        var place = log.Lines[1].SpellPlaces[0];
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)place.X + 3, (int)place.Y + 5));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)place.X + 4, (int)place.Y + 5));
        host.Tick(0.6);

        string? path = Environment.GetEnvironmentVariable("WD_LANED2_PNG");
        var img = Frame(host, path);
        output.WriteLine($"proof picture {(string.IsNullOrEmpty(path) ? "(not written)" : path)}");

        // Each part is on the picture: look in its own box for what it draws.
        int Ink(int x0, int y0, int x1, int y1, string? notThis = null)
        {
            var bg = Color.Parse(notThis ?? Palette.Felt);
            int n = 0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    var (r, g, b) = DuelPartsTests.Px(img, W, x, y);
                    if (Math.Abs(r - bg.R) + Math.Abs(g - bg.G) + Math.Abs(b - bg.B) > 40) n++;
                }
            return n;
        }
        var ink = new Dictionary<string, int>
        {
            ["hand bar"] = Ink(0, 22, 1494, 340), ["log"] = Ink(1030, 394, 1590, 694), ["end screen"] = Ink(10, 394, 1000, 954),
            ["surge words"] = Ink(1030, 734, 1590, 934, "#3b6f55"), ["minion spells"] = Ink(10, 998, 670, 1320), ["version choice"] = Ink(690, 998, 1590, 1368),
        };
        foreach (var (part, n) in ink) output.WriteLine($"{part}: {n} non-felt pixels");
        Assert.True(ink["hand bar"] > 200000, "hand bar");
        Assert.True(ink["log"] > 25000, "log");
        Assert.True(ink["end screen"] > 100000, "end screen");
        Assert.True(ink["surge words"] > 3000, "surge words");
        Assert.True(ink["minion spells"] > 30000, "minion spells");
        Assert.True(ink["version choice"] > 150000, "version choice");
        // The tooltip card of the log's spell stands to the left of the log, over the empty page: 176 wide, next to the log's left edge.
        var card = log.Lines[1].Tip!.Content!.RenderBounds;
        output.WriteLine($"log tooltip card {card}");
        Assert.True(card.Right <= place.X + 0.5);
    }

    private static WizardFigure FigureOf(string school, Pose pose)
    {
        var figure = new WizardFigure();
        figure.Set(school, Palette.SchoolColour(school), Facing.Toward, pose);
        return figure;
    }
}
